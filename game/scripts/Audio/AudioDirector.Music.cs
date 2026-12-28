using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace DmGame.Audio;

public partial class AudioDirector
{
    // ---- data (assets/audio/music.json) ---------------------------------------------------------------------
    sealed record TrackDef(string Id, string File, bool Loop, string Title, string Credit);
    sealed record LayerDef(string Track, float MinIntensity, float Db);
    sealed class MoodDef
    {
        public string Id = "";
        public List<string> Tracks = new();
        public List<LayerDef> Layers = new();
        public float GapMinS, GapMaxS, Db, FadeS = 2.5f;
        public bool Once;
        public string? Then;
    }
    sealed record StingerDef(string File, float DuckDb);

    readonly Dictionary<string, TrackDef> _tracks = new();
    readonly Dictionary<string, MoodDef> _moods = new();
    readonly Dictionary<string, StingerDef> _stingers = new();

    public IEnumerable<string> MoodKeys => _moods.Keys;
    public IEnumerable<string> StingerKeys => _stingers.Keys;
    public IEnumerable<string> MusicFiles => _tracks.Values.Select(t => t.File).Concat(_stingers.Values.Select(s => s.File));
    public IEnumerable<string> TracksOf(string mood) => _moods.TryGetValue(mood, out var m) ? m.Tracks.Concat(m.Layers.Select(l => l.Track)) : Enumerable.Empty<string>();
    public IEnumerable<string> MainTracksOf(string mood) => _moods.TryGetValue(mood, out var m) ? m.Tracks : Enumerable.Empty<string>();
    /// <summary>Intensity layers of a mood as "track (from intensity x)".</summary>
    public IEnumerable<string> LayersOf(string mood) => _moods.TryGetValue(mood, out var m)
        ? m.Layers.Select(l => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{l.Track} (from intensity {l.MinIntensity:0.0#})")) : Enumerable.Empty<string>();
    public bool HasTrack(string id) => _tracks.ContainsKey(id);
    public readonly SortedSet<string> UnknownMoods = new();
    public readonly SortedSet<string> UnknownStingers = new();

    void InitMusic()
    {
        _moods["silence"] = new MoodDef { Id = "silence", FadeS = 3f };
        const string path = SfxTable.Root + "music.json";
        if (!FileAccess.FileExists(path)) { GD.PushWarning($"[audio] {path} not found; music disabled"); }
        else
        {
            try
            {
                using var doc = JsonDocument.Parse(FileAccess.GetFileAsString(path));
                var root = doc.RootElement;
                foreach (var p in root.GetProperty("tracks").EnumerateObject())
                    _tracks[p.Name] = new TrackDef(p.Name, p.Value.GetProperty("file").GetString() ?? "", p.Value.TryGetProperty("loop", out var lp) && lp.GetBoolean(), Str(p.Value, "title") ?? p.Name, Str(p.Value, "credit") ?? "");
                foreach (var p in root.GetProperty("moods").EnumerateObject())
                {
                    var o = p.Value;
                    var m = new MoodDef { Id = p.Name, GapMinS = F(o, "gapMinS", 0), GapMaxS = F(o, "gapMaxS", 0), Db = F(o, "volumeDb", 0), FadeS = F(o, "fadeS", 2.5f), Once = o.TryGetProperty("once", out var on) && on.GetBoolean(), Then = Str(o, "then") };
                    if (o.TryGetProperty("tracks", out var ts)) m.Tracks = ts.EnumerateArray().Select(x => x.GetString() ?? "").Where(_tracks.ContainsKey).ToList();
                    if (o.TryGetProperty("layers", out var ls)) foreach (var l in ls.EnumerateArray()) m.Layers.Add(new LayerDef(l.GetProperty("track").GetString() ?? "", F(l, "minIntensity", 0), F(l, "volumeDb", -6)));
                    _moods[p.Name] = m;
                }
                foreach (var p in root.GetProperty("stingers").EnumerateObject())
                    _stingers[p.Name] = new StingerDef(p.Value.GetProperty("file").GetString() ?? "", F(p.Value, "duckDb", -6));
            }
            catch (Exception ex) { GD.PushError($"[audio] cannot parse {path}: {ex.Message}"); }
        }
        for (int i = 0; i < 2; i++)
        {
            var p = new AudioStreamPlayer { Name = "Stinger_" + i, Bus = AudioBuses.Music };
            AddChild(p);
            _stingerPlayers.Add(p);
        }
    }

    // ---- state ---------------------------------------------------------------------------------------------
    string _mood = "silence", _returnMood = "explore_calm";
    float _intensity = 0.5f;
    Fader? _main;
    string? _mainTrack, _lastTrack;
    double _nextTrackAt = -1;
    readonly List<Fader> _musicOut = new();
    readonly Dictionary<string, Fader> _layerFaders = new();
    readonly Dictionary<string, (string track, float pos, double when)> _resume = new();
    readonly List<AudioStreamPlayer> _stingerPlayers = new();
    int _stingerNext;

    /// <summary>Scales the silence between tracks (1 = as authored; above 1 = sparser music). Tests set it near 0.</summary>
    public float MusicGapScale { get; set; } = 1f;
    public string CurrentMood => _mood;
    public float MusicIntensity => _intensity;
    /// <summary>Id of the track that is playing, or null during a silence gap.</summary>
    public string? CurrentTrack => _main != null ? _mainTrack : null;
    /// <summary>Title and author of the playing track, for a credits or "now playing" line.</summary>
    public string? CurrentTrackCredit => _main != null && _mainTrack != null && _tracks.TryGetValue(_mainTrack, out var t) ? $"{t.Title} — {t.Credit}" : null;
    public IEnumerable<string> ActiveMusicLayers => _layerFaders.Where(kv => kv.Value.Target > 0f).Select(kv => kv.Key);
    /// <summary>Order in which tracks were started, newest last (kept short; used by the lab to check for repeats).</summary>
    public readonly List<string> TrackHistory = new();

    /// <summary>
    /// Choose the musical mood: explore_calm, explore_tense, town, tavern, mystery, sacred, dread, combat, combat_boss,
    /// victory, defeat, title, or "silence". Moods crossfade. <paramref name="intensity"/> (0..1) raises the level a
    /// little, shortens the silence between tracks and brings in the mood's extra layer above its threshold.
    /// Calling again with the same mood only updates intensity. "victory" plays once and returns to the mood that
    /// was playing before combat; "defeat" plays once and ends in silence.
    /// </summary>
    public void SetMusicMood(string mood, float intensity)
    {
        Init();
        mood = (mood ?? "silence").Trim().ToLowerInvariant();
        if (!_moods.ContainsKey(mood))
        {
            if (UnknownMoods.Add(mood)) GD.Print($"[audio] unknown music mood '{mood}'; using explore_calm");
            mood = _moods.ContainsKey("explore_calm") ? "explore_calm" : "silence";
        }
        _intensity = Mathf.Clamp(intensity, 0f, 1f);
        if (mood == _mood) { ApplyMoodLevels(); return; }

        var old = _moods[_mood];
        var def = _moods[mood];
        double now = NowS;
        if (_main != null && _mainTrack != null && !old.Once) _resume[_mood] = (_mainTrack, _main.Started ? _main.P.GetPlaybackPosition() : _main.From, now);
        if (!old.Once && !_mood.StartsWith("combat") && _mood != "silence") _returnMood = _mood;
        _mood = mood;
        _nextTrackAt = -1;

        if (_main != null && _mainTrack != null && def.Tracks.Contains(_mainTrack))
        {
            // the new mood uses the track that is already playing: keep it
            SetLoop(_main.P.Stream, _tracks[_mainTrack].Loop && def.Tracks.Count == 1);
            _main.FadeS = def.FadeS;
        }
        else
        {
            if (_main != null) { _main.Target = 0f; _main.FadeS = Mathf.Max(def.FadeS, 0.3f); _musicOut.Add(_main); _main = null; }
            StartNextTrack(def.FadeS, true);
        }
        ApplyMoodLevels();
    }

    public void SetMusicMood(string mood) => SetMusicMood(mood, _intensity);

    /// <summary>Fade the music out and stay silent until the next <see cref="SetMusicMood(string, float)"/>.</summary>
    public void StopMusic() => SetMusicMood("silence", _intensity);

    float MoodDb(MoodDef d) => d.Db + Mathf.Lerp(-3f, 0f, _intensity);

    void ApplyMoodLevels()
    {
        var def = _moods[_mood];
        if (_main != null) _main.BaseDbTarget = MoodDb(def);
        foreach (var l in def.Layers)
        {
            bool on = _intensity >= l.MinIntensity && l.Track != _mainTrack && _tracks.ContainsKey(l.Track);
            if (on && !_layerFaders.ContainsKey(l.Track))
            {
                var stream = SfxTable.LoadStream(_tracks[l.Track].File);
                if (stream == null) continue;
                SetLoop(stream, true);
                _layerFaders[l.Track] = NewFader(l.Track, stream, AudioBuses.Music, l.Db, Mathf.Max(def.FadeS, 2f));
            }
            if (_layerFaders.TryGetValue(l.Track, out var f)) { f.Target = on ? 1f : 0f; f.BaseDbTarget = l.Db; }
        }
        foreach (var (track, f) in _layerFaders)
            if (def.Layers.All(l => l.Track != track)) { f.Target = 0f; f.FadeS = Mathf.Max(def.FadeS, 1.5f); }
    }

    void StartNextTrack(float fadeS, bool moodChange)
    {
        var def = _moods[_mood];
        _main = null; _mainTrack = null;
        if (def.Tracks.Count == 0) return;
        string track; float from = 0f;
        if (moodChange && _resume.TryGetValue(_mood, out var r) && NowS - r.when < 300 && def.Tracks.Contains(r.track))
        {
            track = r.track; from = r.pos;   // coming back within five minutes: pick the piece up where it stopped
        }
        else
        {
            var pool = def.Tracks.Count > 1 ? def.Tracks.Where(t => t != _lastTrack).ToList() : def.Tracks;
            track = pool[_rng.Next(pool.Count)];
        }
        _resume.Remove(_mood);
        var stream = SfxTable.LoadStream(_tracks[track].File);
        if (stream == null)
        {
            if (Sfx.MissingFiles.Add(_tracks[track].File)) GD.PushWarning($"[audio] missing music file {_tracks[track].File}");
            return;
        }
        SetLoop(stream, _tracks[track].Loop && def.Tracks.Count == 1);
        float len = (float)stream.GetLength();
        if (from > len - 8f) from = 0f;
        _main = NewFader(track, stream, AudioBuses.Music, MoodDb(def), fadeS, from);
        if (fadeS <= 0.05f) _main.Gain = 1f;
        _mainTrack = track; _lastTrack = track;
        TrackHistory.Add(track);
        if (TrackHistory.Count > 64) TrackHistory.RemoveAt(0);
        // a layer that just became the main track must not double it
        if (_layerFaders.TryGetValue(track, out var lf)) lf.Target = 0f;
    }

    /// <summary>End the current track now (debugging and tests); the mood's normal gap and next-track logic follow.</summary>
    public void SkipTrack()
    {
        if (_main == null) return;
        _main.Target = 0f; _main.FadeS = 0.4f; _musicOut.Add(_main); _main = null;
        OnMainEnded();
    }

    void OnMainEnded()
    {
        var def = _moods[_mood];
        _main = null;
        if (def.Once)
        {
            SetMusicMood(def.Then == "previous" ? _returnMood : "silence", _intensity);
            return;
        }
        float gap = Mathf.Lerp(def.GapMaxS, def.GapMinS, _intensity) * Rand(0.8f, 1.2f);
        if (def.Tracks.Count == 1) gap = Mathf.Max(gap, 8f);   // a lone track never restarts straight away
        gap *= MusicGapScale;
        _nextTrackAt = NowS + gap;
    }

    void UpdateMusic(float dt)
    {
        if (_main != null)
        {
            _main.Step(dt, _duckDb);
            if (_main.Ended)
            {
                _main.P.QueueFree();
                OnMainEnded();
            }
        }
        else if (_nextTrackAt >= 0 && NowS >= _nextTrackAt)
        {
            _nextTrackAt = -1;
            StartNextTrack(0.6f, false);
            ApplyMoodLevels();
        }
        for (int i = _musicOut.Count - 1; i >= 0; i--)
        {
            var f = _musicOut[i];
            f.Step(dt, _duckDb);
            if (f.Done || f.Ended) { f.P.Stop(); f.P.QueueFree(); _musicOut.RemoveAt(i); }
        }
        List<string>? dead = null;
        foreach (var (track, f) in _layerFaders)
        {
            f.Step(dt, _duckDb);
            if (f.Done) { f.P.Stop(); f.P.QueueFree(); (dead ??= new()).Add(track); }
        }
        if (dead != null) foreach (var t in dead) _layerFaders.Remove(t);
    }

    /// <summary>
    /// Play a short musical phrase over the music: discovery, danger, quest, level_up, death, roll_success,
    /// roll_failure, crit. The music dips under it and comes back. Unknown ids play a synthesised placeholder.
    /// </summary>
    public void PlayStinger(string id, float volumeDb = 0f)
    {
        Init();
        if (!IsInsideTree()) { _whenInTree.Add(() => PlayStinger(id, volumeDb)); return; }
        AudioStream? stream = null; float duck = -6f;
        if (_stingers.TryGetValue(id ?? "", out var def)) { stream = SfxTable.LoadStream(def.File); duck = def.DuckDb; }
        if (stream == null)
        {
            if (UnknownStingers.Add(id ?? "")) GD.Print($"[audio] stinger '{id}' has no sample; synthesised placeholder");
            stream = ProcSynth.For("stinger." + id);
            volumeDb -= 6f;
        }
        var p = _stingerPlayers[_stingerNext++ % _stingerPlayers.Count];
        p.Stream = stream;
        p.VolumeDb = volumeDb + (_narrationDucks > 0 ? _narrationDuckDb * 0.5f : 0f);
        p.Play();
        _stingerDuckDb = duck;
        _stingerDuckUntil = NowS + Math.Max(0.3, stream.GetLength() - 0.5);
    }
}
