using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace DmGame.Audio;

public partial class AudioDirector
{
    // ---- data (assets/audio/ambience.json) ----------------------------------------------------------------
    sealed record AmbLayer(string File, float Db, string? When);
    sealed record AmbSpot(string Sfx, float MinS, float MaxS, float Db, string? When);
    sealed class AmbDef
    {
        public List<AmbLayer> Layers = new();
        public List<AmbSpot> Spots = new();
        public float BedDb;
        public bool SuppressBirds;
    }
    sealed record EmitterDef(string File, float Db, float UnitSize, float MaxDistance);

    readonly Dictionary<string, AmbDef> _beds = new(), _weather = new();
    readonly Dictionary<string, string> _bedAliases = new(), _manualFiles = new(), _emitterAliases = new();
    readonly Dictionary<string, EmitterDef> _emitterDefs = new();
    string _fallbackOutdoors = "wind", _fallbackIndoors = "interior";

    /// <summary>Beds whose reverb is the large underground one, and where weather cannot be heard.</summary>
    static readonly HashSet<string> Underground = new() { "cave", "dungeon", "crypt", "mine", "sewer" };

    public IEnumerable<string> BedKeys => _beds.Keys;
    public IEnumerable<string> WeatherKeys => _weather.Keys;
    public IEnumerable<string> EmitterKinds => _emitterDefs.Keys;
    public IEnumerable<string> ManualLayerKeys => _manualFiles.Keys;
    /// <summary>Every ambience file the data names (beds, weather, manual layers, emitters), for verification.</summary>
    public IEnumerable<string> AmbienceFiles =>
        _beds.Values.Concat(_weather.Values).SelectMany(d => d.Layers.Select(l => l.File)).Concat(_manualFiles.Values).Concat(_emitterDefs.Values.Select(e => e.File)).Distinct();
    /// <summary>Every sfx id the ambience data schedules as a spot sound.</summary>
    public IEnumerable<string> AmbienceSpotIds => _beds.Values.Concat(_weather.Values).SelectMany(d => d.Spots.Select(s => s.Sfx)).Distinct();
    /// <summary>Sound-bed keys that were requested but unknown (played as the fallback bed).</summary>
    public readonly SortedSet<string> UnknownBeds = new();
    public readonly SortedSet<string> UnknownEmitters = new();

    void InitAmbience()
    {
        const string path = SfxTable.Root + "ambience.json";
        if (!FileAccess.FileExists(path)) { GD.PushWarning($"[audio] {path} not found; ambience disabled"); return; }
        try
        {
            using var doc = JsonDocument.Parse(FileAccess.GetFileAsString(path));
            var root = doc.RootElement;
            ReadDefs(root.GetProperty("beds"), _beds);
            ReadDefs(root.GetProperty("weather"), _weather);
            foreach (var p in root.GetProperty("bedAliases").EnumerateObject()) _bedAliases[p.Name] = p.Value.GetString() ?? "";
            foreach (var p in root.GetProperty("manualLayers").EnumerateObject()) _manualFiles[p.Name] = p.Value.GetString() ?? "";
            foreach (var p in root.GetProperty("emitterAliases").EnumerateObject()) _emitterAliases[p.Name] = p.Value.GetString() ?? "";
            foreach (var p in root.GetProperty("emitters").EnumerateObject())
                _emitterDefs[p.Name] = new EmitterDef(p.Value.GetProperty("file").GetString() ?? "", F(p.Value, "volumeDb", 0), F(p.Value, "unitSize", 5), F(p.Value, "maxDistance", 28));
            if (root.TryGetProperty("fallbackOutdoors", out var fo)) _fallbackOutdoors = fo.GetString() ?? _fallbackOutdoors;
            if (root.TryGetProperty("fallbackIndoors", out var fi)) _fallbackIndoors = fi.GetString() ?? _fallbackIndoors;
        }
        catch (Exception ex) { GD.PushError($"[audio] cannot parse {path}: {ex.Message}"); }
    }

    static float F(JsonElement o, string key, float dflt) => o.TryGetProperty(key, out var v) ? v.GetSingle() : dflt;
    static string? Str(JsonElement o, string key) => o.TryGetProperty(key, out var v) ? v.GetString() : null;

    static void ReadDefs(JsonElement obj, Dictionary<string, AmbDef> into)
    {
        foreach (var p in obj.EnumerateObject())
        {
            var d = new AmbDef { BedDb = F(p.Value, "bedDb", 0), SuppressBirds = p.Value.TryGetProperty("suppressBirds", out var sb) && sb.GetBoolean() };
            foreach (var l in p.Value.GetProperty("layers").EnumerateArray()) d.Layers.Add(new AmbLayer(l.GetProperty("file").GetString() ?? "", F(l, "volumeDb", 0), Str(l, "when")));
            foreach (var s in p.Value.GetProperty("spots").EnumerateArray()) d.Spots.Add(new AmbSpot(s.GetProperty("sfx").GetString() ?? "", F(s, "minS", 10), F(s, "maxS", 30), F(s, "volumeDb", 0), Str(s, "when")));
            into[p.Name] = d;
        }
    }

    // ---- state ----------------------------------------------------------------------------------------------
    /// <summary>Seconds for one ambience layer to fade in or out.</summary>
    public float AmbienceFadeS { get; set; } = 2.5f;
    public string CurrentBed { get; private set; } = "";
    public string CurrentWeather { get; private set; } = "clear";
    public string CurrentTimeOfDay { get; private set; } = "day";
    public bool CurrentOutdoors { get; private set; } = true;
    bool _ambienceOn;
    readonly Dictionary<string, float> _manualLevels = new();
    readonly List<Fader> _ambLayers = new();
    readonly List<(AmbSpot spot, double next)> _spots = new();
    /// <summary>Layers that are playing or fading, as "file@bus".</summary>
    public IEnumerable<string> ActiveAmbienceLayers => _ambLayers.Where(f => f.Target > 0f).Select(f => f.Key);

    /// <summary>
    /// Set the ambient sound for a location; layers crossfade. <paramref name="soundBed"/> is the map catalog key
    /// (forest, cave, tavern, wind, crypt, village, swamp, river, dungeon, camp, sewer, mine, temple, road; aliases
    /// such as "town" or "inn" are accepted). <paramref name="weather"/>: clear, overcast, rain, storm, fog, snow.
    /// <paramref name="timeOfDay"/>: dawn, day, dusk, night (dusk and night bring crickets and owls instead of birds).
    /// Indoors, weather is heard muffled; underground it is not heard at all. Also selects the reverb preset.
    /// </summary>
    public void SetAmbience(string soundBed, string weather, string timeOfDay, bool outdoors)
    {
        Init();
        string bed = (soundBed ?? "").Trim().ToLowerInvariant();
        if (_bedAliases.TryGetValue(bed, out var al) && al.Length > 0) bed = al;
        if (!_beds.ContainsKey(bed))
        {
            if (bed.Length > 0 && UnknownBeds.Add(bed)) GD.Print($"[audio] unknown sound bed '{bed}'; using the {(outdoors ? "outdoor" : "indoor")} fallback");
            bed = outdoors ? _fallbackOutdoors : _fallbackIndoors;
        }
        string w = (weather ?? "clear").Trim().ToLowerInvariant();
        if (!_weather.ContainsKey(w)) w = "clear";
        CurrentBed = bed; CurrentWeather = w; CurrentOutdoors = outdoors;
        CurrentTimeOfDay = (timeOfDay ?? "day").Trim().ToLowerInvariant();
        _ambienceOn = true;
        RebuildAmbience();
        AudioBuses.SetEnvironment(Underground.Contains(bed) ? (bed == "cave" || bed == "mine" ? "cave" : "dungeon")
            : bed == "temple" ? "hall" : outdoors ? "outdoors" : "interior");
    }

    /// <summary>
    /// Add or change an extra looping layer on top of the bed: "fire", "rain", "rain_light", "storm", "crickets", "wind",
    /// "drips", "crowd", "water", "birds". <paramref name="level"/> is linear 0..1; 0 removes the layer.
    /// </summary>
    public void SetAmbienceLayer(string layer, float level)
    {
        Init();
        if (!_manualFiles.ContainsKey(layer)) { GD.PushWarning($"[audio] unknown ambience layer '{layer}'"); return; }
        if (level <= 0.001f) _manualLevels.Remove(layer); else _manualLevels[layer] = Mathf.Clamp(level, 0f, 1.5f);
        _ambienceOn = true;
        RebuildAmbience();
    }

    /// <summary>Fade all ambience out (title screen, cutscene). Emitters are untouched.</summary>
    public void StopAmbience(float fadeS = 2.5f)
    {
        _ambienceOn = false;
        _manualLevels.Clear();
        foreach (var f in _ambLayers) { f.Target = 0f; f.FadeS = fadeS; }
        _spots.Clear();
    }

    void RebuildAmbience()
    {
        var want = new Dictionary<string, (string file, string bus, float db)>();
        void Want(string file, string bus, float db)
        {
            string key = file + "@" + bus;
            if (!want.TryGetValue(key, out var cur) || db > cur.db) want[key] = (file, bus, db);
        }
        bool night = CurrentTimeOfDay is "night" or "dusk";
        bool Match(string? when) => when switch { "day" => !night, "night" => night, "outdoors" => CurrentOutdoors, "indoors" => !CurrentOutdoors, _ => true };

        _spots.Clear();
        double now = NowS;
        if (_beds.TryGetValue(CurrentBed, out var bed))
        {
            _weather.TryGetValue(CurrentWeather, out var wx);
            bool hearWeather = wx != null && (CurrentOutdoors || !Underground.Contains(CurrentBed));
            foreach (var l in bed.Layers)
            {
                if (!Match(l.When)) continue;
                float db = l.Db + (hearWeather ? wx!.BedDb : 0f);
                if (l.File.Contains("birds"))
                {
                    if (hearWeather && wx!.SuppressBirds) continue;
                    if (CurrentWeather == "rain") db -= 6f;
                    if (CurrentTimeOfDay == "dawn") db += 2f;
                }
                Want(l.File, AudioBuses.Ambience, db);
            }
            foreach (var s in bed.Spots) if (Match(s.When)) _spots.Add((s, now + Rand(s.MinS, s.MaxS) * Rand(0.2f, 1f)));
            if (hearWeather)
            {
                foreach (var l in wx!.Layers)
                    if (Match(l.When)) Want(l.File, CurrentOutdoors ? AudioBuses.Ambience : AudioBuses.AmbienceMuffled, l.Db + (CurrentOutdoors ? 0f : -5f));
                foreach (var s in wx.Spots) if (Match(s.When)) _spots.Add((s with { Db = s.Db + (CurrentOutdoors ? 0f : -8f) }, now + Rand(s.MinS, s.MaxS) * Rand(0.2f, 1f)));
            }
        }
        foreach (var (name, level) in _manualLevels) Want(_manualFiles[name], AudioBuses.Ambience, Mathf.LinearToDb(level));

        foreach (var f in _ambLayers)
        {
            if (want.Remove(f.Key, out var w)) { f.Target = 1f; f.BaseDbTarget = w.db; f.FadeS = AmbienceFadeS; }
            else { f.Target = 0f; f.FadeS = AmbienceFadeS; }
        }
        foreach (var (key, w) in want)
        {
            var stream = SfxTable.LoadStream(w.file);
            if (stream == null)
            {
                if (Sfx.MissingFiles.Add(w.file)) GD.PushWarning($"[audio] missing ambience file {w.file}; synthesised noise instead");
                stream = ProcSynth.NoiseLoop(w.file);
            }
            SetLoop(stream, true);
            // start somewhere inside the loop so layers never line up the same way twice
            float len = (float)stream.GetLength();
            _ambLayers.Add(NewFader(key, stream, w.bus, w.db, AmbienceFadeS, len > 1f ? Rand(0f, len - 0.5f) : 0f));
        }
    }

    void UpdateAmbience(float dt)
    {
        // narration ducks the world a little too, so words stay clear over rain or a tavern
        float duck = _duckDb * 0.35f;
        for (int i = _ambLayers.Count - 1; i >= 0; i--)
        {
            var f = _ambLayers[i];
            f.Step(dt, duck);
            if (f.Done) { f.P.Stop(); f.P.QueueFree(); _ambLayers.RemoveAt(i); }
        }
        if (_ambienceOn)
        {
            double now = NowS;
            for (int i = 0; i < _spots.Count; i++)
            {
                var (spot, next) = _spots[i];
                if (now < next) continue;
                var s = Sfx.Resolve(spot.Sfx);
                float range = s.RangeM ?? DefaultRangeM;
                float a = Rand(0f, Mathf.Tau), d = range > 60f ? range * Rand(0.2f, 0.45f) : Rand(7f, 22f);
                PlaySfx(spot.Sfx, ListenerFocus + new Vector3(Mathf.Cos(a) * d, 0.5f, Mathf.Sin(a) * d), spot.Db, 0.1f);
                _spots[i] = (spot, now + Rand(spot.MinS, spot.MaxS));
            }
        }
        UpdateEmitters(dt);
    }

    // ---- positional emitters ---------------------------------------------------------------------------------
    /// <summary>How many emitters may sound at once; the nearest to the listener focus win.</summary>
    public int MaxAudibleEmitters { get; set; } = 8;

    sealed class Emitter
    {
        public int Id;
        public Vector3 Pos;
        public string Kind = "";
        public EmitterDef Def = null!;
        public float Db, Gain;
        public AudioStreamPlayer3D? P;
        public bool Audible;
    }

    readonly Dictionary<int, Emitter> _emitters = new();
    int _nextEmitterId = 1;
    float _emitterScan;
    public int EmitterCount => _emitters.Count;
    public int AudibleEmitterCount => _emitters.Values.Count(e => e.P != null);

    /// <summary>
    /// Place a looping positional source: "fire" (also campfire, fireplace, brazier), "torch", "water" (fountain, well),
    /// "stream" (river, waterfall), "forge" (anvil), "crowd" (murmur, market), "drip". Returns a handle for
    /// <see cref="RemoveEmitter"/>. Only the nearest <see cref="MaxAudibleEmitters"/> in range actually play.
    /// </summary>
    public int AddEmitter(Vector3 pos, string kind) => AddEmitter(pos, kind, 0f);

    public int AddEmitter(Vector3 pos, string kind, float volumeDb)
    {
        Init();
        string k = (kind ?? "").Trim().ToLowerInvariant();
        if (_emitterAliases.TryGetValue(k, out var al)) k = al;
        if (!_emitterDefs.TryGetValue(k, out var def))
        {
            if (UnknownEmitters.Add(k)) GD.Print($"[audio] unknown emitter kind '{k}'; synthesised noise loop instead");
            def = new EmitterDef("", -10f, 4f, 20f);
        }
        var e = new Emitter { Id = _nextEmitterId++, Pos = pos, Kind = k, Def = def, Db = def.Db + volumeDb };
        _emitters[e.Id] = e;
        _emitterScan = 0f;
        return e.Id;
    }

    public void MoveEmitter(int handle, Vector3 pos)
    {
        if (!_emitters.TryGetValue(handle, out var e)) return;
        e.Pos = pos;
        if (e.P != null && e.P.IsInsideTree()) e.P.GlobalPosition = pos;
    }

    public void RemoveEmitter(int handle)
    {
        if (!_emitters.Remove(handle, out var e)) return;
        e.P?.QueueFree();
    }

    /// <summary>Remove every emitter (call when the level is unloaded).</summary>
    public void ClearEmitters()
    {
        foreach (var e in _emitters.Values) e.P?.QueueFree();
        _emitters.Clear();
    }

    void UpdateEmitters(float dt)
    {
        _emitterScan -= dt;
        if (_emitterScan <= 0f)
        {
            _emitterScan = 0.25f;
            var focus = ListenerFocus;
            var near = _emitters.Values.Where(e => e.Pos.DistanceTo(focus) <= e.Def.MaxDistance * 1.1f)
                .OrderBy(e => e.Pos.DistanceSquaredTo(focus)).Take(MaxAudibleEmitters).ToHashSet();
            foreach (var e in _emitters.Values) e.Audible = near.Contains(e);
        }
        foreach (var e in _emitters.Values)
        {
            if (e.Audible && e.P == null)
            {
                AudioStream? stream = e.Def.File.Length > 0 ? SfxTable.LoadStream(e.Def.File) : null;
                stream ??= ProcSynth.NoiseLoop("emitter." + e.Kind);
                SetLoop(stream, true);
                e.P = new AudioStreamPlayer3D
                {
                    Stream = stream, Bus = AudioBuses.Ambience, VolumeDb = -80f,
                    AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
                    UnitSize = e.Def.UnitSize, MaxDistance = e.Def.MaxDistance, PanningStrength = 0.7f,
                    AttenuationFilterCutoffHz = 7000f, AttenuationFilterDb = -12f,
                };
                AddChild(e.P);
                if (e.P.IsInsideTree()) e.P.GlobalPosition = e.Pos; else e.P.Position = e.Pos;
                float len = (float)stream.GetLength();
                e.P.Play(len > 1f ? Rand(0f, len - 0.5f) : 0f);
                e.Gain = 0f;
            }
            if (e.P == null) continue;
            e.Gain = Mathf.MoveToward(e.Gain, e.Audible ? 1f : 0f, dt / 0.8f);
            e.P.VolumeDb = Mathf.Max(-80f, e.Db + FadeDb(e.Gain) + _duckDb * 0.35f);
            if (!e.Audible && e.Gain <= 0f) { e.P.QueueFree(); e.P = null; }
        }
    }
}
