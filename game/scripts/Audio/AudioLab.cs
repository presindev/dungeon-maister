using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Dm.Core.Rules;
using Godot;

namespace DmGame.Audio;

/// <summary>
/// Verification scene for the audio layer. Runs headless (dummy audio driver) or in a window:
/// <code>"$GODOT" --path game --headless res://scenes/lab/AudioLab.tscn</code>
/// It resolves and plays every id, exercises ambience, music, stingers, emitters, ducking, the voice pool and
/// settings, cross-checks every file against the offline peak/loudness analysis and writes
/// <c>docs/gallery/audio-report.md</c>. Exit code 1 if any check fails.
/// <para>Environment: <c>DM_OUT</c> report folder; <c>DM_AUDIO_LISTEN=1</c> audition mode (plays each id slowly, with a
/// real audio device, and prints what is playing; <c>DM_AUDIO_FILTER=spell.</c> limits it to ids with that prefix).</para>
/// </summary>
public partial class AudioLab : Node3D
{
    AudioDirector _a = null!;
    readonly List<(string name, bool ok, string detail)> _checks = new();
    readonly Dictionary<string, FileInfo> _analysis = new();
    readonly List<string> _eventRows = new();
    readonly List<string> _bedRows = new();
    readonly List<string> _log = new();

    sealed record FileInfo(string Category, float Duration, float PeakDb, float Loudness, string Unit, long Bytes, bool Synth, string[] Sources, string Process);

    public override async void _Ready()
    {
        try
        {
            AudioSettings.Path = "user://settings.audiolab.cfg";   // never the player's real settings
            var cam = new Camera3D { Position = new Vector3(0, 14, 12) };
            AddChild(cam);
            cam.LookAt(Vector3.Zero);
            cam.MakeCurrent();
            _a = AudioDirector.Ensure(this);
            await Frames(3);
            if (OS.GetEnvironment("DM_AUDIO_LISTEN") == "1") { await Audition(); GetTree().Quit(0); return; }
            await RunAll();
        }
        catch (Exception ex)
        {
            Check("lab ran to completion", false, ex.ToString());
        }
        int failed = _checks.Count(c => !c.ok);
        try { WriteReport(); } catch (Exception ex) { GD.PrintErr("report failed: " + ex); failed++; }
        foreach (var c in _checks.Where(c => !c.ok)) GD.PrintErr($"FAIL {c.name}: {c.detail}");
        GD.Print($"AUDIOLAB {(failed == 0 ? "PASS" : "FAIL")}: {_checks.Count - failed}/{_checks.Count} checks passed");
        DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(AudioSettings.Path));
        GetTree().Quit(failed == 0 ? 0 : 1);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Wait(float s) => await ToSignal(GetTree().CreateTimer(s, true, false, true), SceneTreeTimer.SignalName.Timeout);
    void Check(string name, bool ok, string detail = "") { _checks.Add((name, ok, detail)); if (!ok) _log.Add("FAIL " + name + ": " + detail); }

    // =========================================================================================== audition (for ears)
    async Task Audition()
    {
        string filter = OS.GetEnvironment("DM_AUDIO_FILTER");
        foreach (var id in _a.Sfx.Ids.OrderBy(x => x, StringComparer.Ordinal))
        {
            if (filter.Length > 0 && !id.StartsWith(filter)) continue;
            var s = _a.Sfx.Resolve(id);
            for (int v = 0; v < Math.Min(3, s.Streams.Length); v++)
            {
                GD.Print($"{id}  [{v + 1}/{s.Streams.Length}]");
                _a.PlaySfx(id);
                await Wait(Mathf.Clamp((float)s.Streams[v].GetLength() + 0.35f, 0.5f, 4f));
            }
        }
        if (filter.Length == 0)
        {
            foreach (var st in _a.StingerKeys) { GD.Print("stinger " + st); _a.PlayStinger(st); await Wait(5f); }
            foreach (var bed in _a.BedKeys) { GD.Print("ambience " + bed); _a.SetAmbience(bed, "clear", "day", true); await Wait(8f); }
            _a.StopAmbience();
            _a.MusicGapScale = 0.05f;
            foreach (var mood in _a.MoodKeys) { GD.Print("music " + mood); _a.SetMusicMood(mood, 0.8f); await Wait(15f); }
        }
    }

    // =========================================================================================== checks
    async Task RunAll()
    {
        LoadAnalysis();
        CheckBuses();
        CheckTable();
        CheckRequiredIds();
        await PlayEveryId();
        await CheckVoicePool();
        await CheckSynthFallback();
        await CheckAmbience();
        await CheckEmitters();
        await CheckMusic();
        await CheckStingersAndDucking();
        await CheckEnvironment();
        CheckSettings();
        CheckEventMap();
        CheckAnalysis();
    }

    void LoadAnalysis()
    {
        const string path = SfxTable.Root + "analysis.json";
        if (!FileAccess.FileExists(path)) { Check("analysis.json present", false, path); return; }
        using var doc = JsonDocument.Parse(FileAccess.GetFileAsString(path));
        foreach (var p in doc.RootElement.GetProperty("files").EnumerateObject())
        {
            var o = p.Value;
            _analysis[p.Name] = new FileInfo(o.GetProperty("category").GetString() ?? "", o.GetProperty("duration").GetSingle(), o.GetProperty("peakDb").GetSingle(),
                o.GetProperty("loudness").GetSingle(), o.GetProperty("loudnessUnit").GetString() ?? "", o.GetProperty("bytes").GetInt64(), o.GetProperty("synthesised").GetBoolean(),
                o.GetProperty("sources").EnumerateArray().Select(x => x.GetString() ?? "").ToArray(), o.GetProperty("process").GetString() ?? "");
        }
        Check("analysis.json present", _analysis.Count > 0, $"{_analysis.Count} files");
    }

    void CheckBuses()
    {
        foreach (var b in new[] { AudioBuses.Master, AudioBuses.Music, AudioBuses.Ambience, AudioBuses.Sfx, AudioBuses.Ui, AudioBuses.Voice, AudioBuses.AmbienceMuffled })
            Check("bus " + b, AudioServer.GetBusIndex(b) >= 0);
        Check("SFX bus has low-pass + reverb", AudioServer.GetBusEffectCount(AudioServer.GetBusIndex(AudioBuses.Sfx)) == 2);
        Check("Ambience bus has low-pass + reverb", AudioServer.GetBusEffectCount(AudioServer.GetBusIndex(AudioBuses.Ambience)) == 2);
    }

    void CheckTable()
    {
        var t = _a.Sfx;
        Check("sfx.json loaded", t.Count > 200, $"{t.Count} ids");
        var bad = new List<string>();
        foreach (var id in t.Ids)
        {
            var e = t.Entry(id)!;
            var s = t.Resolve(id);
            if (s.Origin != SfxOrigin.Table) { bad.Add($"{id}: {s.Origin}"); continue; }
            if (e.Files.Length > 0 && s.Streams.Length != e.Files.Length) bad.Add($"{id}: {s.Streams.Length}/{e.Files.Length} files load");
            if (s.Streams.Any(st => st.GetLength() <= 0.01)) bad.Add($"{id}: zero-length stream");
            if (AudioServer.GetBusIndex(s.Bus) < 0) bad.Add($"{id}: unknown bus {s.Bus}");
        }
        Check("every table id resolves to existing, non-empty streams", bad.Count == 0, string.Join("; ", bad.Take(12)));
        Check("no missing files", t.MissingFiles.Count == 0, string.Join(", ", t.MissingFiles.Take(12)));
    }

    /// <summary>The ids the design asks for, spelled out so a table regression cannot hide behind the fallbacks.</summary>
    static IEnumerable<string> RequiredIds()
    {
        foreach (var s in new[] { "stone", "wood", "grass", "dirt", "mud", "water", "snow", "sand", "gravel", "leaves" })
            foreach (var g in new[] { "walk", "run", "sneak" }) yield return $"footstep.{s}.{g}";
        foreach (var w in new[] { "blade", "blunt", "pierce", "unarmed" })
        {
            yield return "melee.swing." + w;
            foreach (var arm in new[] { "flesh", "leather", "metal", "bone" }) yield return $"melee.hit.{w}.{arm}";
        }
        foreach (var x in new[] { "bow.release", "crossbow.release", "arrow.impact.flesh", "arrow.impact.leather", "arrow.impact.metal", "arrow.impact.bone", "arrow.impact", "shield.block", "melee.miss" }) yield return x;
        foreach (var f in new[] { "fire", "frost", "radiant", "necrotic", "thunder", "force", "healing", "buff", "debuff", "teleport" })
            foreach (var ph in new[] { "cast", "release", "impact" }) yield return $"spell.{f}.{ph}";
        foreach (var c in new[] { "wolf", "rat", "spider", "zombie", "skeleton", "goblin" })
            foreach (var ph in new[] { "idle", "attack", "hurt", "death" }) yield return $"creature.{c}.{ph}";
        foreach (var d in new[] { "wood", "iron", "portcullis" })
            foreach (var ph in new[] { "open", "close", "locked" }) yield return $"door.{d}.{ph}";
        foreach (var x in new[] { "chest.open", "lever", "coins", "item.pickup", "item.equip", "potion.drink", "torch.ignite", "book.open", "book.page", "dice.roll", "dice.settle",
                     "ui.hover", "ui.click", "ui.confirm", "ui.cancel", "ui.panel_open", "ui.panel_close", "ui.message", "ui.type", "level_up", "death.thud", "heartbeat" }) yield return x;
    }

    void CheckRequiredIds()
    {
        var missing = RequiredIds().Where(id => !_a.Sfx.Has(id)).ToList();
        Check($"all {RequiredIds().Count()} required ids are in the table", missing.Count == 0, string.Join(", ", missing));
    }

    async Task PlayEveryId()
    {
        // ids sharing a source row share a cooldown, so play one id per source per pass
        var remaining = _a.Sfx.Ids.OrderBy(x => x, StringComparer.Ordinal).ToList();
        var failed = new List<string>();
        int peakVoices = 0, passes = 0;
        while (remaining.Count > 0 && passes < 12)
        {
            passes++;
            var seen = new HashSet<string>(); var next = new List<string>(); int waitMs = 60;
            foreach (var id in remaining)
            {
                var s = _a.Sfx.Resolve(id);
                if (!seen.Add(s.SourceId)) { next.Add(id); waitMs = Math.Max(waitMs, s.CooldownMs + 40); continue; }
                bool positional = s.Bus != AudioBuses.Ui;
                if (!_a.PlaySfx(id, positional ? new Vector3(2, 0, 1) : null)) failed.Add(id);
                peakVoices = Math.Max(peakVoices, _a.VoicesInUse);
                // keep the pool from filling up: this pass tests that each id can play, not who wins a full pool
                if (seen.Count % 8 == 0) { await Frames(1); _a.StopAllSfx(); }
            }
            remaining = next;
            await Wait(waitMs / 1000f);
        }
        Check("every id plays through the director", failed.Count == 0 && remaining.Count == 0, string.Join(", ", failed.Concat(remaining).Take(12)));
        Check("voices report playing", peakVoices > 0, $"peak voices in use {peakVoices}");
        Check("voice pool never exceeds its size", peakVoices <= AudioDirector.Voices3D + AudioDirector.Voices2D, peakVoices.ToString());
        _a.StopAllSfx();
        await Frames(2);
        Check("StopAllSfx frees every voice", _a.VoicesInUse == 0, _a.VoicesInUse.ToString());
        // a short one-shot must end by itself (also proves the audio clock advances under this driver)
        _a.PlaySfx("ui.click");
        await Wait(1.2f);
        Check("a one-shot ends on its own", _a.VoicesInUse == 0, $"voices in use after 1.2 s: {_a.VoicesInUse} (driver {AudioServer.GetDriverName()})");
    }

    async Task CheckVoicePool()
    {
        _a.StopAllSfx();
        await Wait(0.3f);
        var pos = new Vector3(1, 0, 1);
        // same sound hammered in one frame: capped by maxInstances / cooldown
        int ok = 0;
        for (int i = 0; i < 40; i++) if (_a.PlaySfx("melee.hit.blade.flesh", pos)) ok++;
        Check("same-id spam is limited by cooldown", ok == 1, $"{ok} of 40 accepted in one frame");
        _a.StopAllSfx();
        await Wait(0.3f);
        // fill the positional pool with low-priority sounds, then ask for an important one
        var low = _a.Sfx.Ids.Where(id => _a.Sfx.Resolve(id) is { Origin: SfxOrigin.Table, Priority: <= 35, Bus: AudioBuses.Sfx } s && s.Streams[0].GetLength() > 0.3).OrderBy(x => x, StringComparer.Ordinal).ToList();
        int filled = 0;
        for (int round = 0; round < 4 && _a.VoicesInUse < AudioDirector.Voices3D; round++)
        {
            foreach (var id in low) { if (_a.VoicesInUse >= AudioDirector.Voices3D) break; if (_a.PlaySfx(id, pos)) filled++; }
            await Wait(0.32f);
        }
        int before = _a.SfxStolen;
        bool full = _a.VoicesInUse >= AudioDirector.Voices3D;
        bool important = _a.PlaySfx("spell.fire.impact", pos);
        Check("a high-priority sound steals a voice from a full pool", !full || (important && _a.SfxStolen == before + 1), $"pool full={full} filled={filled} accepted={important}");
        Check("pool stays within its size", _a.VoicesInUse <= AudioDirector.Voices3D + AudioDirector.Voices2D);
        // fill the pool with important sounds: a footstep must then be refused rather than cut a spell off
        _a.StopAllSfx();
        await Wait(0.3f);
        var high = _a.Sfx.Ids.Where(id => _a.Sfx.Resolve(id) is { Origin: SfxOrigin.Table, Priority: >= 55, Bus: AudioBuses.Sfx } s && s.SourceId == id && s.Streams.All(st => st.GetLength() > 0.6)).OrderBy(x => x, StringComparer.Ordinal).ToList();
        foreach (var id in high) { if (_a.VoicesInUse >= AudioDirector.Voices3D) break; _a.PlaySfx(id, pos); }
        bool fullHigh = _a.VoicesInUse >= AudioDirector.Voices3D;
        int dropped = _a.SfxDropped;
        bool lowAccepted = _a.PlaySfx("footstep.stone", pos);
        Check("a low-priority sound is refused when every voice holds something more important", fullHigh && !lowAccepted && _a.SfxDropped == dropped + 1, $"pool full={fullHigh} ({high.Count} candidates) footstep accepted={lowAccepted}");
        _a.StopAllSfx();
        await Frames(1);
        Check("a sound beyond its range is skipped", !_a.PlaySfx("melee.hit.blunt.metal", new Vector3(500, 0, 0)));
        _a.PlaySfxDelayed("coins", 0.2f, pos);
        int played = _a.SfxPlayed;
        await Wait(0.45f);
        Check("delayed sounds fire", _a.SfxPlayed == played + 1);
        _a.SetLowHealth(1f);
        played = _a.SfxPlayed;
        await Wait(1.6f);
        _a.SetLowHealth(0f);
        Check("low-health heartbeat repeats", _a.SfxPlayed - played >= 2, $"{_a.SfxPlayed - played} beats in 1.6 s");
        _a.StopAllSfx();
    }

    async Task CheckSynthFallback()
    {
        var cases = new[] { "creature.dragon.attack", "ui.bogus", "totally.unknown.thing", "spell.chrono.cast", "footstepz" };
        foreach (var id in cases)
        {
            var s = _a.Sfx.Resolve(id);
            float peak = ProcSynth.Peak(ProcSynth.Render(id));
            Check($"unknown id '{id}' is synthesised, not silent", s.Origin == SfxOrigin.Synthesised && s.Streams.Length == 1 && s.Streams[0].GetLength() > 0.01 && _a.PlaySfx(id), s.Origin.ToString());
            Check($"synth '{id}' peak within -6 dBFS", peak <= ProcSynth.PeakCeiling + 1e-3f && peak > 0.05f, peak.ToString("0.000", CultureInfo.InvariantCulture));
            await Frames(1);
        }
        var parent = _a.Sfx.Resolve("footstep.lava.walk");
        Check("unknown leaf id falls back to its parent row", parent.Origin == SfxOrigin.ParentFallback && parent.SourceId == "footstep.stone", $"{parent.Origin} via {parent.SourceId}");
        var parent2 = _a.Sfx.Resolve("melee.hit.blade.crystal");
        Check("unknown armour falls back to the weapon class", parent2.Origin == SfxOrigin.ParentFallback, $"{parent2.Origin} via {parent2.SourceId}");
        Check("synthesised ids are logged", cases.All(_a.Sfx.SynthesisedIds.Contains));
        _a.StopAllSfx();
    }

    async Task CheckAmbience()
    {
        var missing = _a.AmbienceFiles.Where(f => SfxTable.LoadStream(f) == null).ToList();
        Check("every ambience file loads", missing.Count == 0 && _a.AmbienceFiles.Any(), string.Join(", ", missing));
        var badSpots = _a.AmbienceSpotIds.Where(id => _a.Sfx.Resolve(id).Origin != SfxOrigin.Table).ToList();
        Check("every ambience spot id is in the table", badSpots.Count == 0, string.Join(", ", badSpots));
        var required = new[] { "forest", "cave", "tavern", "wind", "crypt", "village", "swamp", "river", "dungeon", "camp", "sewer", "mine", "temple", "road" };
        Check("all map-catalog sound beds exist", required.All(_a.BedKeys.Contains), string.Join(", ", required.Where(k => !_a.BedKeys.Contains(k))));

        _a.AmbienceFadeS = 0.25f;
        var empty = new List<string>();
        foreach (var bed in _a.BedKeys.OrderBy(x => x, StringComparer.Ordinal))
        {
            bool outdoors = bed is not ("cave" or "tavern" or "crypt" or "dungeon" or "sewer" or "mine" or "temple" or "interior");
            var cells = new List<string>();
            foreach (var (wx, tod) in new[] { ("clear", "day"), ("clear", "night"), ("rain", "day"), ("storm", "night") })
            {
                _a.SetAmbience(bed, wx, tod, outdoors);
                await Frames(2);
                var layers = _a.ActiveAmbienceLayers.Select(k => k.Replace("ambience/", "").Replace(".ogg", "").Replace("@AmbienceMuffled", " (muffled)").Replace("@Ambience", "")).ToList();
                if (layers.Count == 0) empty.Add($"{bed}/{wx}/{tod}");
                cells.Add(string.Join(" + ", layers));
            }
            _bedRows.Add($"| `{bed}` | {(outdoors ? "outdoors" : "indoors")} | {AudioBuses.Environment} | {cells[0]} | {cells[1]} | {cells[2]} | {cells[3]} |");
        }
        Check("every bed has at least one layer in every weather/time", empty.Count == 0, string.Join(", ", empty));

        _a.SetAmbience("forest", "clear", "day", true);
        await Wait(0.6f);
        var forest = _a.ActiveAmbienceLayers.ToList();
        _a.SetAmbience("cave", "clear", "day", false);
        await Frames(2);
        int during = GetAmbiencePlayerCount();
        await Wait(0.8f);
        var cave = _a.ActiveAmbienceLayers.ToList();
        Check("beds crossfade (old and new layers overlap, then the old ones are freed)", during > cave.Count && GetAmbiencePlayerCount() == cave.Count && !cave.Intersect(forest).Any(),
            $"during={during} after={GetAmbiencePlayerCount()} cave={cave.Count}");
        Check("cave selects the cave reverb", AudioBuses.Environment == "cave");

        _a.SetAmbience("forest", "storm", "night", true);
        await Frames(2);
        var storm = _a.ActiveAmbienceLayers.ToList();
        Check("storm at night: heavy rain and crickets, no birds", storm.Any(k => k.Contains("rain_heavy")) && storm.Any(k => k.Contains("crickets")) && !storm.Any(k => k.Contains("birds")), string.Join(", ", storm));
        _a.SetAmbience("tavern", "rain", "night", false);
        await Frames(2);
        Check("rain indoors goes through the muffled bus", _a.ActiveAmbienceLayers.Any(k => k.Contains("rain") && k.EndsWith("@" + AudioBuses.AmbienceMuffled)), string.Join(", ", _a.ActiveAmbienceLayers));
        _a.SetAmbience("dungeon", "storm", "night", false);
        await Frames(2);
        Check("no weather underground", !_a.ActiveAmbienceLayers.Any(k => k.Contains("rain")), string.Join(", ", _a.ActiveAmbienceLayers));

        _a.SetAmbience("moonbase", "clear", "day", true);
        await Frames(2);
        Check("unknown bed falls back and is logged", _a.CurrentBed == "wind" && _a.UnknownBeds.Contains("moonbase") && _a.ActiveAmbienceLayers.Any());
        _a.SetAmbience("town", "clear", "day", true);
        Check("bed aliases resolve (town → village)", _a.CurrentBed == "village");

        foreach (var layer in _a.ManualLayerKeys.ToList())
        {
            _a.SetAmbienceLayer(layer, 0.8f);
        }
        await Frames(2);
        int withManual = _a.ActiveAmbienceLayers.Count();
        foreach (var layer in _a.ManualLayerKeys.ToList()) _a.SetAmbienceLayer(layer, 0f);
        await Frames(2);
        Check("manual layers (fire, rain, storm, crickets…) add and remove", withManual > _a.ActiveAmbienceLayers.Count() && withManual >= 8, $"{withManual} → {_a.ActiveAmbienceLayers.Count()}");

        _a.StopAmbience(0.2f);
        await Wait(0.6f);
        Check("StopAmbience frees every layer", GetAmbiencePlayerCount() == 0, GetAmbiencePlayerCount().ToString());
        _a.AmbienceFadeS = 2.5f;
    }

    int GetAmbiencePlayerCount() => _a.GetChildren().OfType<AudioStreamPlayer>().Count(p => p.Bus == AudioBuses.Ambience || p.Bus == AudioBuses.AmbienceMuffled);

    async Task CheckEmitters()
    {
        foreach (var kind in _a.EmitterKinds.ToList()) _a.AddEmitter(new Vector3(Random.Shared.Next(-6, 6), 0, Random.Shared.Next(-6, 6)), kind);
        int known = _a.EmitterCount;
        foreach (var alias in new[] { "campfire", "fountain", "anvil", "crowd murmur", "fire crackle" }) _a.AddEmitter(Vector3.Zero, alias);
        Check("emitter aliases map to known kinds", _a.UnknownEmitters.Count == 0, string.Join(", ", _a.UnknownEmitters));
        for (int i = 0; i < 30; i++) _a.AddEmitter(new Vector3(i * 2, 0, 3), "torch");
        int far = _a.AddEmitter(new Vector3(900, 0, 0), "fire");
        int odd = _a.AddEmitter(new Vector3(1, 0, 1), "volcano");
        await Wait(0.6f);
        Check("emitters: only the nearest play", _a.AudibleEmitterCount == _a.MaxAudibleEmitters, $"{_a.AudibleEmitterCount} audible of {_a.EmitterCount}");
        Check("unknown emitter kind is logged and still sounds", _a.UnknownEmitters.Contains("volcano"));
        _a.RemoveEmitter(far); _a.RemoveEmitter(odd);
        _a.ClearEmitters();
        await Frames(3);
        Check("ClearEmitters removes all", _a.EmitterCount == 0 && _a.GetChildren().OfType<AudioStreamPlayer3D>().Count(p => p.Bus == AudioBuses.Ambience && !p.IsQueuedForDeletion()) == 0);
        Check("emitter kinds present", new[] { "fire", "water", "forge", "crowd" }.All(_a.EmitterKinds.Contains) && known >= 4);
    }

    async Task CheckMusic()
    {
        var missing = _a.MusicFiles.Where(f => SfxTable.LoadStream(f) is not { } s || s.GetLength() < 0.5).ToList();
        Check("every music and stinger file loads", missing.Count == 0 && _a.MusicFiles.Any(), string.Join(", ", missing));
        var required = new[] { "explore_calm", "explore_tense", "town", "tavern", "mystery", "sacred", "dread", "combat", "combat_boss", "victory", "defeat", "title" };
        Check("all moods exist", required.All(_a.MoodKeys.Contains), string.Join(", ", required.Where(k => !_a.MoodKeys.Contains(k))));
        Check("every mood has at least one track", required.All(m => _a.TracksOf(m).Any(_a.HasTrack)), string.Join(", ", required.Where(m => !_a.TracksOf(m).Any())));

        _a.MusicGapScale = 0.01f;
        var wrong = new List<string>();
        foreach (var mood in required)
        {
            _a.SetMusicMood(mood, 0.5f);
            await Frames(3);
            if (_a.CurrentTrack == null || !_a.TracksOf(mood).Contains(_a.CurrentTrack)) wrong.Add($"{mood}→{_a.CurrentTrack ?? "nothing"}");
        }
        Check("each mood starts one of its own tracks", wrong.Count == 0, string.Join(", ", wrong));

        // no immediate repeats within a multi-track mood
        _a.SetMusicMood("tavern", 0.5f);
        await Frames(2);
        _a.TrackHistory.Clear();
        for (int i = 0; i < 10; i++)
        {
            _a.SkipTrack();
            for (int f = 0; f < 60 && _a.CurrentTrack == null; f++) await Frames(1);
        }
        bool repeats = false;
        for (int i = 1; i < _a.TrackHistory.Count; i++) if (_a.TrackHistory[i] == _a.TrackHistory[i - 1]) repeats = true;
        Check("no track restarts back-to-back", !repeats && _a.TrackHistory.Count >= 8, string.Join(" > ", _a.TrackHistory));

        // silence gap between tracks
        _a.MusicGapScale = 1f;
        _a.SetMusicMood("explore_calm", 0.2f);
        await Frames(2);
        _a.SkipTrack();
        await Wait(1.0f);
        Check("a silence gap follows a finished track", _a.CurrentTrack == null && _a.CurrentMood == "explore_calm");
        _a.MusicGapScale = 0.01f;

        // intensity layer
        _a.SetMusicMood("combat", 0.9f);
        await Frames(2);
        bool layerOn = _a.ActiveMusicLayers.Contains("dread_drone");
        _a.SetMusicMood("combat", 0.2f);
        await Frames(2);
        Check("combat intensity brings the extra layer in and out", layerOn && !_a.ActiveMusicLayers.Contains("dread_drone"));

        // shared track survives a mood change; victory returns to the pre-combat mood
        _a.SetMusicMood("town", 0.5f);
        await Frames(2);
        _a.SetMusicMood("combat_boss", 1f);
        await Frames(2);
        string? boss = _a.CurrentTrack;
        _a.SetMusicMood("combat", 0.7f);
        await Frames(2);
        Check("a track shared by two moods keeps playing across the change", boss == "war_drums" && _a.CurrentTrack == "war_drums" && _a.TrackHistory.Last() == "war_drums" && _a.TrackHistory.Count(t => t == "war_drums") >= 1);
        _a.SetMusicMood("victory", 0.5f);
        await Frames(2);
        Check("victory plays the victory theme", _a.CurrentTrack == "victory");
        _a.SkipTrack();
        await Frames(3);
        Check("after victory the music returns to the pre-combat mood", _a.CurrentMood == "town", _a.CurrentMood);
        _a.SetMusicMood("defeat", 0.5f);
        await Frames(2);
        _a.SkipTrack();
        await Frames(3);
        Check("after defeat the music goes silent", _a.CurrentMood == "silence" && _a.CurrentTrack == null, _a.CurrentMood);
        _a.SetMusicMood("no_such_mood", 0.5f);
        Check("unknown mood falls back and is logged", _a.CurrentMood == "explore_calm" && _a.UnknownMoods.Contains("no_such_mood"));
        _a.StopMusic();
        await Wait(0.2f);
        _a.MusicGapScale = 1f;
    }

    async Task CheckStingersAndDucking()
    {
        var required = new[] { "discovery", "danger", "quest", "level_up", "death", "roll_success", "roll_failure", "crit" };
        Check("all stingers exist", required.All(_a.StingerKeys.Contains), string.Join(", ", required.Where(k => !_a.StingerKeys.Contains(k))));
        _a.SetMusicMood("explore_calm", 0.5f);
        await Frames(2);
        float deepest = 0f;
        foreach (var st in required)
        {
            _a.PlayStinger(st);
            await Frames(4);
            deepest = Mathf.Min(deepest, _a.DuckDb);
        }
        await Wait(0.3f);
        deepest = Mathf.Min(deepest, _a.DuckDb);
        Check("stingers duck the music", deepest < -2f, deepest.ToString("0.0", CultureInfo.InvariantCulture) + " dB");
        _a.PlayStinger("fanfare_of_nothing");
        Check("unknown stinger is synthesised and logged", _a.UnknownStingers.Contains("fanfare_of_nothing"));

        await Wait(6.5f);   // let the longest stinger's duck release
        float rest = _a.DuckDb;
        _a.BeginNarrationDuck();
        _a.BeginNarrationDuck();
        await Wait(0.5f);
        float down = _a.DuckDb;
        _a.EndNarrationDuck();
        await Wait(0.3f);
        float stillDown = _a.DuckDb;
        _a.EndNarrationDuck();
        await Wait(1.3f);
        Check("narration duck lowers music, nests, and releases", Mathf.Abs(rest) < 0.1f && down < -8.5f && stillDown < -8.5f && Mathf.Abs(_a.DuckDb) < 0.1f,
            string.Create(CultureInfo.InvariantCulture, $"rest {rest:0.0}, ducked {down:0.0}, nested {stillDown:0.0}, released {_a.DuckDb:0.0} dB"));
        _a.StopMusic();
    }

    async Task CheckEnvironment()
    {
        _a.SetAmbience("cave", "clear", "day", false);
        await Wait(1.2f);
        float caveWet = AudioBuses.ReverbWet;
        _a.SetAmbience("tavern", "clear", "day", false);
        await Wait(1.0f);
        float roomWet = AudioBuses.ReverbWet; string roomEnv = AudioBuses.Environment;
        _a.SetAmbience("forest", "clear", "day", true);
        await Wait(1.0f);
        Check("reverb follows the environment (cave large, interior small, outdoors none)", caveWet > 0.2f && roomEnv == "interior" && roomWet is > 0.05f and < 0.2f && AudioBuses.ReverbWet < 0.01f,
            string.Create(CultureInfo.InvariantCulture, $"cave {caveWet:0.00}, interior {roomWet:0.00}, outdoors {AudioBuses.ReverbWet:0.00}"));
        _a.SetMuffled(true);
        await Wait(1.0f);
        float cut = AudioBuses.MuffleCutoffHz;
        bool enabled = AudioServer.IsBusEffectEnabled(AudioServer.GetBusIndex(AudioBuses.Sfx), 0);
        _a.SetMuffled(false);
        await Wait(1.2f);
        Check("muffle sweeps the low-pass down and back, then bypasses it", cut < 1000f && enabled && AudioBuses.MuffleCutoffHz > 19000f && !AudioServer.IsBusEffectEnabled(AudioServer.GetBusIndex(AudioBuses.Sfx), 0),
            string.Create(CultureInfo.InvariantCulture, $"muffled {cut:0} Hz, restored {AudioBuses.MuffleCutoffHz:0} Hz"));
        _a.StopAmbience(0.1f);
        // listener sits at the camera's ground focus, not at the camera
        await Frames(2);
        Check("listener is at the camera focus point", _a.ListenerFocus.DistanceTo(Vector3.Zero) < 0.5f, _a.ListenerFocus.ToString());
    }

    void CheckSettings()
    {
        AudioSettings.SetVolume(AudioBuses.Music, 0.33f);
        AudioSettings.SetMuted(AudioBuses.Ui, true);
        var err = AudioSettings.Save();
        AudioSettings.ResetToDefaults();
        bool reset = Mathf.IsEqualApprox(AudioSettings.GetVolume(AudioBuses.Music), AudioSettings.Defaults[AudioBuses.Music]);
        AudioSettings.Load();
        float db = AudioServer.GetBusVolumeDb(AudioServer.GetBusIndex(AudioBuses.Music));
        Check("settings persist per bus and apply to the buses", err == Error.Ok && reset && Mathf.Abs(AudioSettings.GetVolume(AudioBuses.Music) - 0.33f) < 1e-4f && AudioSettings.IsMuted(AudioBuses.Ui)
            && AudioServer.IsBusMute(AudioServer.GetBusIndex(AudioBuses.Ui)) && Mathf.Abs(db - Mathf.LinearToDb(0.33f * 0.33f)) < 0.1f, $"save={err} music={AudioSettings.GetVolume(AudioBuses.Music)} db={db}");
        AudioSettings.ResetToDefaults();
    }

    // ------------------------------------------------------------------------------------------- EventSfxMap
    void CheckEventMap()
    {
        var ctx = new SfxContext { ActorVoice = "goblin", TargetVoice = "wolf", TargetArmour = "leather", ActorIsPlayer = true, TargetIsPlayer = true };
        var samples = new List<(string type, string label, string json, SfxContext? c)>
        {
            (RuleEvents.CheckRolled, "success", """{"success":true}""", ctx),
            (RuleEvents.SaveRolled, "failure", """{"success":false}""", ctx),
            (RuleEvents.AttackRolled, "longsword hit", """{"kind":"melee","weapon_id":"longsword","hit":true,"crit":false,"total":17,"ac":14}""", ctx),
            (RuleEvents.AttackRolled, "mace crit vs metal", """{"kind":"melee","weapon_id":"mace","hit":true,"crit":true,"total":25,"ac":18}""", new SfxContext { TargetArmour = "metal" }),
            (RuleEvents.AttackRolled, "dagger near miss vs shield", """{"kind":"melee","weapon_id":"dagger","hit":false,"total":15,"ac":16}""", new SfxContext { TargetHasShield = true }),
            (RuleEvents.AttackRolled, "bite wide miss", """{"kind":"melee","name":"Bite","hit":false,"total":5,"ac":16}""", new SfxContext { ActorVoice = "wolf" }),
            (RuleEvents.AttackRolled, "shortbow hit vs bone", """{"kind":"ranged","weapon_id":"shortbow","hit":true,"total":15,"ac":13}""", new SfxContext { TargetArmour = "bone" }),
            (RuleEvents.AttackRolled, "light crossbow miss", """{"kind":"ranged","weapon_id":"light_crossbow","hit":false,"total":8,"ac":13}""", null),
            (RuleEvents.AttackRolled, "fire bolt hit", """{"kind":"ranged","spell_id":"fire_bolt","hit":true,"total":18,"ac":13}""", null),
            (RuleEvents.AttackRolled, "ray of frost miss", """{"kind":"ranged","spell_id":"ray_of_frost","hit":false,"total":8,"ac":13}""", null),
            (RuleEvents.DamageApplied, "weapon damage", """{"amount":7,"parts":[{"type":"slashing","rolled":7,"final":7}]}""", ctx),
            (RuleEvents.DamageApplied, "fireball damage", """{"amount":24,"key":"fireball","parts":[{"type":"fire","rolled":24,"final":24}]}""", ctx),
            (RuleEvents.DamageApplied, "fire bolt damage after its attack roll (ImpactHandled)", """{"amount":6,"key":"fire_bolt","parts":[{"type":"fire","rolled":6,"final":6}]}""", new SfxContext { TargetVoice = "zombie", ImpactHandled = true }),
            (RuleEvents.HealApplied, "", """{"amount":9}""", ctx),
            (RuleEvents.TempHpGained, "", """{"amount":5}""", ctx),
            (RuleEvents.ConditionApplied, "poisoned", """{"condition":"poisoned"}""", ctx),
            (RuleEvents.ConditionApplied, "invisible", """{"condition":"invisible"}""", ctx),
            (RuleEvents.ConditionRemoved, "", """{"condition":"poisoned","reason":"expired"}""", ctx),
            (RuleEvents.EffectApplied, "", """{"key":"bless"}""", ctx),
            (RuleEvents.EffectRemoved, "", """{"key":"bless"}""", ctx),
            (RuleEvents.EffectResisted, "", """{"reason":"immune"}""", ctx),
            (RuleEvents.CreatureDowned, "", """{"knocked_out":false}""", ctx),
            (RuleEvents.CreatureDied, "", """{"reason":"damage"}""", ctx),
            (RuleEvents.CreatureStabilized, "", "{}", ctx),
            (RuleEvents.CreatureRevived, "", """{"hp":1}""", ctx),
            (RuleEvents.DeathSaveRolled, "failed, dead", """{"success":false,"outcome":"dead"}""", ctx),
            (RuleEvents.ConcentrationStarted, "", """{"key":"bless"}""", ctx),
            (RuleEvents.ConcentrationEnded, "damage", """{"key":"bless","reason":"damage"}""", ctx),
            (RuleEvents.Moved, "walk", """{"mode":"walk","feet":30}""", ctx),
            (RuleEvents.Moved, "teleport", """{"mode":"teleport","feet":30}""", ctx),
            (RuleEvents.StoodUp, "", "{}", ctx),
            (RuleEvents.InitiativeRolled, "", """{"total":14}""", ctx),
            (RuleEvents.CombatStarted, "", "{}", ctx),
            (RuleEvents.RoundStarted, "", """{"round":2}""", ctx),
            (RuleEvents.TurnStarted, "player", """{"round":2}""", ctx),
            (RuleEvents.TurnEnded, "", """{"round":2}""", ctx),
            (RuleEvents.CombatEnded, "victory", """{"outcome":"victory"}""", ctx),
            (RuleEvents.CombatEnded, "defeat", """{"outcome":"defeat"}""", ctx),
            (RuleEvents.ActionUsed, "hide", """{"action":"hide"}""", ctx),
            (RuleEvents.ActionUsed, "dash", """{"action":"dash"}""", ctx),
            (RuleEvents.SpellCast, "fireball (area)", """{"spell":"fireball","point":{"x":3,"y":4},"cells":[{"x":3,"y":4}]}""", ctx),
            (RuleEvents.SpellCast, "cure wounds", """{"spell":"cure_wounds","targets":["a"]}""", ctx),
            (RuleEvents.SpellCast, "unknown spell", """{"spell":"wall_of_cheese"}""", ctx),
            (RuleEvents.FeatureUsed, "second wind", """{"feature":"second_wind"}""", ctx),
            (RuleEvents.FeatureUsed, "other", """{"feature":"action_surge"}""", ctx),
            (RuleEvents.ItemUsed, "potion", """{"item":"potion_of_healing"}""", ctx),
            (RuleEvents.ItemUsed, "torch", """{"item":"torch"}""", ctx),
            (RuleEvents.ResourceChanged, "", """{"resource":"spell_slot_1","delta":-1}""", ctx),
            (RuleEvents.ReactionOffered, "", """{"options":["shield"]}""", ctx),
            (RuleEvents.ReactionTaken, "shield", """{"reaction":"shield"}""", ctx),
            (RuleEvents.ReactionTaken, "parry", """{"reaction":"parry"}""", ctx),
            (RuleEvents.MasteryApplied, "topple", """{"mastery":"topple"}""", ctx),
            (RuleEvents.RiderApplied, "sneak attack", """{"feature":"sneak_attack"}""", ctx),
            (RuleEvents.HiddenChanged, "hidden", """{"hidden":true}""", ctx),
            (RuleEvents.RechargeRolled, "", """{"roll":5,"recharged":true}""", ctx),
            (RuleEvents.SummonChanged, "created", """{"state":"created"}""", ctx),
            (RuleEvents.CreatureLeftCombat, "", """{"how":"fled"}""", ctx),
            (RuleEvents.ImprovisedResolved, "", """{"label":"swing from chandelier"}""", ctx),
            (RuleEvents.InfluenceResolved, "", """{"success":true}""", ctx),
            (RuleEvents.RestFinished, "long", """{"kind":"long"}""", ctx),
            (RuleEvents.HitDiceSpent, "", """{"healed":7}""", ctx),
            (RuleEvents.XpAwarded, "", """{"amount":50}""", ctx),
            (RuleEvents.LevelUp, "", """{"level":2}""", ctx),
            (RuleEvents.InspirationChanged, "gained", """{"has":true}""", ctx),
            (RuleEvents.ExhaustionChanged, "", """{"level":1,"delta":1}""", ctx),
            (RuleEvents.Fell, "", """{"feet":20}""", ctx),
            (RuleEvents.EquipmentChanged, "chain mail", """{"slot":"armor","item":"chain_mail"}""", ctx),
            (RuleEvents.EquipmentChanged, "main hand", """{"slot":"main_hand","item":"longsword"}""", ctx),
        };
        var allTypes = typeof(RuleEvents).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToList();
        var uncovered = allTypes.Where(t => samples.All(s => s.type != t)).ToList();
        Check($"EventSfxMap exercised for all {allTypes.Count} rule event types", uncovered.Count == 0, string.Join(", ", uncovered));

        var notInTable = new SortedSet<string>(); var badStinger = new SortedSet<string>(); var badMood = new SortedSet<string>();
        foreach (var (type, label, json, c) in samples)
        {
            var plan = EventSfxMap.Map(type, JsonNode.Parse(json) as JsonObject, c);
            foreach (var cue in plan.Cues) if (_a.Sfx.Resolve(cue.Id).Origin != SfxOrigin.Table) notInTable.Add(cue.Id);
            if (plan.Stinger != null && !_a.StingerKeys.Contains(plan.Stinger)) badStinger.Add(plan.Stinger);
            if (plan.MusicMood != null && !_a.MoodKeys.Contains(plan.MusicMood)) badMood.Add(plan.MusicMood);
            string cues = plan.Cues.Count == 0 ? "—" : string.Join(", ", plan.Cues.Select(q => $"`{q.Id}`@{q.At.ToString().ToLowerInvariant()}" + (q.DelayS > 0 ? string.Create(CultureInfo.InvariantCulture, $" +{q.DelayS:0.00}s") : "")));
            _eventRows.Add($"| `{type}` | {label} | {cues} | {plan.Stinger ?? ""} | {plan.MusicMood ?? ""} |");
            _a.PlayPlan(plan, new Vector3(1, 0, 0), new Vector3(-1, 0, 1), new Vector3(0, 0, 2));
        }
        Check("every id EventSfxMap emits has real samples in the table", notInTable.Count == 0, string.Join(", ", notInTable));
        Check("EventSfxMap stingers and moods exist", badStinger.Count == 0 && badMood.Count == 0, string.Join(", ", badStinger.Concat(badMood)));
        // every voice / armour / weapon class / family the helpers can return must exist as ids
        var bad = new List<string>();
        foreach (var k in new[] { "wolf", "dire_wolf", "giant_rat", "giant_spider", "giant_wolf_spider", "swarm_of_bats", "zombie", "ogre_zombie", "skeleton", "shadow", "goblin_warrior", "kobold_warrior", "ogre", "bugbear_warrior",
                     "owlbear", "brown_bear", "bandit", "cultist", "animated_armor", "giant_wasp", "venomous_snake", "stirge", "boar", "crocodile", "commoner", "fighter", "something_else" })
        {
            string v = EventSfxMap.VoiceOf(k);
            foreach (var ph in new[] { "idle", "attack", "hurt", "death" }) if (!_a.Sfx.Has($"creature.{v}.{ph}")) bad.Add($"{k}→creature.{v}.{ph}");
        }
        foreach (var w in new[] { "longsword", "mace", "dagger", "quarterstaff", "shortbow", "heavy_crossbow", "sling", "greataxe", "rapier", "Bite", "Claw", "Slam", "", "whip", "javelin" })
        {
            string wc = EventSfxMap.WeaponClass(w);
            string id = wc is "bow" or "crossbow" ? wc + ".release" : wc == "thrown" ? "thrown.release" : "melee.swing." + wc;
            if (!_a.Sfx.Has(id)) bad.Add($"{w}→{id}");
        }
        foreach (var dt in new[] { "fire", "cold", "radiant", "necrotic", "thunder", "lightning", "force", "acid", "poison", "psychic" })
            if (!_a.Sfx.Has($"spell.{EventSfxMap.DamageFamily(dt)}.impact")) bad.Add("damage " + dt);
        foreach (var m in new[] { "cobblestone_floor_04", "Planks037A", "Grass004", "brown_mud_leaves_01", "Snow010A", "sand_01", "Gravel023", "shallow_water", "forrest_ground_01", "rug", "Ground037", "" })
            if (!_a.Sfx.Has(EventSfxMap.Footstep(EventSfxMap.SurfaceOf(m), "run"))) bad.Add("surface " + m);
        Check("classification helpers only produce ids that exist", bad.Count == 0, string.Join(", ", bad));
        Check("wolf spider is a spider, bugbear is not a bear", EventSfxMap.VoiceOf("giant_wolf_spider") == "spider" && EventSfxMap.VoiceOf("bugbear_warrior") == "ogre" && EventSfxMap.VoiceOf("combat_dummy") != "bat");
        _a.StopAllSfx();
        _a.StopMusic();
    }

    void CheckAnalysis()
    {
        var files = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var id in _a.Sfx.Ids) foreach (var f in _a.Sfx.Entry(id)!.Files) files.Add(f);
        foreach (var f in _a.AmbienceFiles) files.Add(f);
        foreach (var f in _a.MusicFiles) files.Add(f);
        var noInfo = files.Where(f => !_analysis.ContainsKey(f)).ToList();
        Check("every shipped file has an offline analysis record", noInfo.Count == 0, string.Join(", ", noInfo.Take(10)));
        var stale = new List<string>();
        foreach (var f in files)
        {
            if (!_analysis.TryGetValue(f, out var info)) continue;
            using var fa = FileAccess.Open(SfxTable.Root + f, FileAccess.ModeFlags.Read);
            if (fa == null || (long)fa.GetLength() != info.Bytes) stale.Add(f);
        }
        Check("analysis matches the files on disk (sizes)", stale.Count == 0, string.Join(", ", stale.Take(10)));
        var clipped = _analysis.Where(kv => kv.Value.PeakDb > -0.3f).Select(kv => $"{kv.Key} {kv.Value.PeakDb}").ToList();
        Check("no clipping: every file peaks at or below -0.3 dBFS after encoding", clipped.Count == 0, string.Join(", ", clipped.Take(10)));
        var orphan = _analysis.Keys.Where(k => !files.Contains(k)).ToList();
        Check("no unused audio files", orphan.Count == 0, string.Join(", ", orphan.Take(10)));
        long total = _analysis.Values.Sum(v => v.Bytes);
        Check("audio budget (120 MB)", total < 120L * 1024 * 1024, $"{total / 1048576.0:0.0} MB");
    }

    // =========================================================================================== report
    static string Num(float v, string fmt = "0.0") => v.ToString(fmt, CultureInfo.InvariantCulture);

    void WriteReport()
    {
        string outDir = OS.GetEnvironment("DM_OUT");
        if (outDir.Length == 0) outDir = ProjectSettings.GlobalizePath("res://").TrimEnd('/') + "/../docs/gallery";
        DirAccess.MakeDirRecursiveAbsolute(outDir);
        var t = _a.Sfx;
        var sb = new StringBuilder();
        int failed = _checks.Count(c => !c.ok);
        long total = _analysis.Values.Sum(v => v.Bytes);
        string Mb(Func<FileInfo, bool> pred) => (_analysis.Values.Where(pred).Sum(v => v.Bytes) / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture);
        var withFiles = t.Ids.Where(id => t.Entry(id)!.Files.Length > 0).OrderBy(x => x, StringComparer.Ordinal).ToList();
        var aliases = t.Ids.Where(id => t.Entry(id)!.Files.Length == 0).OrderBy(x => x, StringComparer.Ordinal).ToList();
        bool AllSynth(string id) => t.Entry(id)!.Files.All(f => _analysis.TryGetValue(f, out var i) && i.Synth);
        bool SomeSynthLayer(string id) => t.Entry(id)!.Files.Any(f => _analysis.TryGetValue(f, out var i) && !i.Synth && i.Process.Contains("synthesised"));
        bool Processed(string id) => t.Entry(id)!.Files.Any(f => _analysis.TryGetValue(f, out var i) && !i.Synth && (i.Process.Contains("pitch") || i.Process.Contains("layered") || i.Process.Contains("reverse") || i.Process.Contains("sequenced") || i.Process.Contains("granular")));

        sb.AppendLine("# Audio report");
        sb.AppendLine();
        sb.AppendLine($"Generated by `scenes/lab/AudioLab.tscn` (audio driver: {AudioServer.GetDriverName()}, {(DisplayServer.GetName() == "headless" ? "headless" : "windowed")}). Loudness, peak and duration figures come from the offline analysis written by `assets/audio/_tools/build_audio.py`, measured on the encoded OGG files.");
        sb.AppendLine();
        sb.AppendLine("**Nothing in this report was judged by ear.** The lab proves that every id resolves, loads, plays through the director and stays below full scale; it cannot tell whether a sound is convincing. Rows marked *processed* or *synthesised* are the ones most in need of a listening pass (`DM_AUDIO_LISTEN=1`).");
        sb.AppendLine();
        sb.AppendLine("## Summary");
        sb.AppendLine();
        sb.AppendLine($"- Result: **{(failed == 0 ? "PASS" : "FAIL")}**, {_checks.Count - failed} of {_checks.Count} checks passed.");
        sb.AppendLine($"- Sound ids: {t.Count} ({withFiles.Count} with their own files, {aliases.Count} aliases). Files: {_analysis.Count}, {total / 1048576.0:0.0} MB of a 120 MB budget (SFX and UI {Mb(v => v.Category is "sfx" or "step" or "ui" or "spot")} MB, ambience {Mb(v => v.Category is "bed" or "emitter")} MB, music and stingers {Mb(v => v.Category is "music" or "stinger")} MB).");
        sb.AppendLine($"- Of the {withFiles.Count} ids with files: {withFiles.Count(id => !AllSynth(id) && !SomeSynthLayer(id) && !Processed(id))} are plain CC0 recordings (trimmed and levelled), {withFiles.Count(id => !AllSynth(id) && !SomeSynthLayer(id) && Processed(id))} are CC0 recordings pitched, reversed or layered, {withFiles.Count(SomeSynthLayer)} mix CC0 recordings with a synthesised layer, {withFiles.Count(AllSynth)} are fully synthesised offline.");
        sb.AppendLine($"- Highest peak in any file: {Num(_analysis.Values.Max(v => v.PeakDb), "0.00")} dBFS.");
        sb.AppendLine($"- Voice pool: {AudioDirector.Voices3D} positional + {AudioDirector.Voices2D} flat voices. During this run {_a.SfxPlayed} sounds played, {_a.SfxDropped} were dropped by cooldown, instance cap, range or priority, {_a.SfxStolen} voices were stolen.");
        sb.AppendLine();
        sb.AppendLine("## Checks");
        sb.AppendLine();
        sb.AppendLine("| Check | Result | Detail |");
        sb.AppendLine("|---|---|---|");
        foreach (var c in _checks) sb.AppendLine($"| {c.name} | {(c.ok ? "ok" : "**FAIL**")} | {c.detail.Replace("|", "/").Replace("\n", " ")} |");
        sb.AppendLine();

        sb.AppendLine("## Loudness targets");
        sb.AppendLine();
        sb.AppendLine("| Category | Measure | Target | Peak ceiling | Files | Measured loudness (min … max) | Highest peak |");
        sb.AppendLine("|---|---|---|---|---|---|---|");
        foreach (var (cat, label, target, ceil) in new[] { ("sfx", "one-shots", "-18 dB RMS over the loudest 200 ms", "-2"), ("step", "footsteps", "-23 dB RMS (200 ms)", "-5"), ("ui", "UI", "-22 dB RMS (200 ms)", "-5"),
                     ("spot", "ambience spots", "-22 dB RMS (200 ms)", "-4"), ("bed", "ambience beds", "-24 LUFS", "-3"), ("emitter", "emitter loops", "-22 LUFS", "-3"), ("music", "music", "-17 LUFS", "-1.5"), ("stinger", "stingers", "-16 LUFS", "-2") })
        {
            var fs = _analysis.Values.Where(v => v.Category == cat).ToList();
            if (fs.Count == 0) continue;
            sb.AppendLine($"| {label} | {(target.Contains("LUFS") ? "integrated, BS.1770" : "windowed RMS")} | {target} | {ceil} dBFS | {fs.Count} | {Num(fs.Min(v => v.Loudness))} … {Num(fs.Max(v => v.Loudness))} | {Num(fs.Max(v => v.PeakDb))} dBFS |");
        }
        sb.AppendLine();
        sb.AppendLine("Clips whose transients would exceed the ceiling at the target level are first limited by up to 6 dB (9 dB for long material) and then turned down, which is why some percussive one-shots sit below the target. Mix levels between ids are set by `volumeDb` in the tables, on top of this normalisation.");
        sb.AppendLine();

        sb.AppendLine("## Sound effects: id → files");
        sb.AppendLine();
        sb.AppendLine("Kind: **rec** = CC0 recording, trimmed and levelled; **proc** = CC0 recording(s) pitched, reversed, filtered, sequenced or layered; **mix** = CC0 recording(s) plus a synthesised layer; **synth** = no recording, synthesised offline. Loudness is dB RMS over the loudest 200 ms.");
        sb.AppendLine();
        sb.AppendLine("| Id | Bus | Mix dB | Prio | Variants | Duration s | Loudness dB | Peak dBFS | Kind | Files | Sources |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");
        foreach (var id in withFiles)
        {
            var e = t.Entry(id)!;
            var infos = e.Files.Select(f => _analysis.TryGetValue(f, out var i) ? i : null).Where(i => i != null).Select(i => i!).ToList();
            if (infos.Count == 0) { sb.AppendLine($"| `{id}` | | | | {e.Files.Length} | ? | ? | ? | ? | | |"); continue; }
            string kind = AllSynth(id) ? "synth" : SomeSynthLayer(id) ? "mix" : Processed(id) ? "proc" : "rec";
            string dur = infos.Count == 1 ? Num(infos[0].Duration, "0.00") : $"{Num(infos.Min(i => i.Duration), "0.00")}–{Num(infos.Max(i => i.Duration), "0.00")}";
            string loud = infos.Count == 1 ? Num(infos[0].Loudness) : $"{Num(infos.Min(i => i.Loudness))} … {Num(infos.Max(i => i.Loudness))}";
            string dir = e.Files[0][..(e.Files[0].LastIndexOf('/') + 1)];
            string names = dir + (e.Files.Length == 1 ? e.Files[0][dir.Length..] : e.Files[0][dir.Length..].Replace("_1.ogg", "") + $"_1…{e.Files.Length}.ogg");
            var packs = infos.SelectMany(i => i.Sources).Select(PackOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
            sb.AppendLine($"| `{id}` | {e.Bus ?? "SFX"} | {Num(e.VolumeDb ?? 0, "0")} | {e.Priority ?? 50} | {e.Files.Length} | {dur} | {loud} | {Num(infos.Max(i => i.PeakDb))} | {kind} | `{names}` | {(packs.Count == 0 ? "—" : string.Join(", ", packs))} |");
        }
        sb.AppendLine();
        sb.AppendLine("### Aliases");
        sb.AppendLine();
        sb.AppendLine("Ids that reuse another id's files, with their own level or pitch where given.");
        sb.AppendLine();
        sb.AppendLine("| Alias | Uses | Mix dB | Pitch |");
        sb.AppendLine("|---|---|---|---|");
        foreach (var id in aliases)
        {
            var e = t.Entry(id)!;
            sb.AppendLine($"| `{id}` | `{e.Like}` | {(e.VolumeDb.HasValue ? Num(e.VolumeDb.Value, "0") : "")} | {(e.Pitch.HasValue ? Num(e.Pitch.Value, "0.00") : "")} |");
        }
        sb.AppendLine();

        sb.AppendLine("## Synthesised and processed sounds");
        sb.AppendLine();
        sb.AppendLine("### Synthesised offline (baked into OGG by the build script; no recording involved)");
        sb.AppendLine();
        sb.AppendLine("| File | Used by | How |");
        sb.AppendLine("|---|---|---|");
        var usedBy = new Dictionary<string, List<string>>();
        foreach (var id in withFiles) foreach (var f in t.Entry(id)!.Files) { if (!usedBy.TryGetValue(f, out var l)) usedBy[f] = l = new(); l.Add(id); }
        foreach (var kv in _analysis.Where(kv => kv.Value.Synth).OrderBy(kv => kv.Key, StringComparer.Ordinal))
            sb.AppendLine($"| `{kv.Key}` | {(usedBy.TryGetValue(kv.Key, out var ids) ? string.Join(", ", ids.Select(i => $"`{i}`")) : kv.Value.Category)} | {kv.Value.Process} |");
        sb.AppendLine();
        sb.AppendLine("### Recordings with a synthesised layer");
        sb.AppendLine();
        foreach (var id in withFiles.Where(SomeSynthLayer))
        {
            var e = t.Entry(id)!;
            sb.AppendLine($"- `{id}`: {(_analysis.TryGetValue(e.Files[0], out var i) ? i.Process : "")}{(e.Note != null ? $". {e.Note}" : "")}");
        }
        sb.AppendLine();
        sb.AppendLine("### Notes carried by table rows");
        sb.AppendLine();
        foreach (var id in withFiles.Where(id => t.Entry(id)!.Note != null && !SomeSynthLayer(id))) sb.AppendLine($"- `{id}`: {t.Entry(id)!.Note}");
        sb.AppendLine();
        sb.AppendLine("### Synthesised at run time (placeholder for ids with no table row)");
        sb.AppendLine();
        sb.AppendLine("No id in the table needs the run-time synth. It only answers ids nobody defined; the lab asked for these on purpose:");
        sb.AppendLine();
        foreach (var id in t.SynthesisedIds) sb.AppendLine($"- `{id}`");
        foreach (var kv in t.ParentFallbacks) sb.AppendLine($"- `{kv.Key}` was answered by its parent row `{kv.Value}` (not synthesised)");
        foreach (var s in _a.UnknownStingers) sb.AppendLine($"- stinger `{s}`");
        foreach (var s in _a.UnknownEmitters) sb.AppendLine($"- emitter kind `{s}` (noise loop)");
        sb.AppendLine();

        sb.AppendLine("## Ambience");
        sb.AppendLine();
        sb.AppendLine("Layers that play for each sound bed, as resolved by the director in this run (indoor/outdoor flag as a location of that kind would set it).");
        sb.AppendLine();
        sb.AppendLine("| Bed | Tested as | Reverb | Clear, day | Clear, night | Rain, day | Storm, night |");
        sb.AppendLine("|---|---|---|---|---|---|---|");
        foreach (var r in _bedRows) sb.AppendLine(r);
        sb.AppendLine();
        sb.AppendLine($"Spot sounds scattered around the listener: {string.Join(", ", _a.AmbienceSpotIds.OrderBy(x => x, StringComparer.Ordinal).Select(i => $"`{i}`"))}.");
        sb.AppendLine();
        sb.AppendLine($"Manual layers (`SetAmbienceLayer`): {string.Join(", ", _a.ManualLayerKeys.Select(i => $"`{i}`"))}. Emitter kinds (`AddEmitter`): {string.Join(", ", _a.EmitterKinds.Select(i => $"`{i}`"))}.");
        sb.AppendLine();
        FileTable(sb, "Ambience files", v => v.Category is "bed" or "emitter");

        sb.AppendLine("## Music");
        sb.AppendLine();
        sb.AppendLine("| Mood | Tracks | Intensity layers |");
        sb.AppendLine("|---|---|---|");
        foreach (var m in _a.MoodKeys.Where(m => m != "silence"))
            sb.AppendLine($"| `{m}` | {string.Join(", ", _a.MainTracksOf(m))} | {string.Join(", ", _a.LayersOf(m))} |");
        sb.AppendLine();
        sb.AppendLine("Gaps between tracks, levels and fade times are in `assets/audio/music.json`. A layer plays under the main track while intensity is at or above its threshold.");
        sb.AppendLine();
        FileTable(sb, "Music and stinger files", v => v.Category is "music" or "stinger");

        sb.AppendLine("## Engine events → sounds (`EventSfxMap`)");
        sb.AppendLine();
        sb.AppendLine("Sample events, one or more per rule event type, and what the map returned. `—` means the event is deliberately silent.");
        sb.AppendLine();
        sb.AppendLine("| Event | Case | Cues | Stinger | Music mood |");
        sb.AppendLine("|---|---|---|---|---|");
        foreach (var r in _eventRows) sb.AppendLine(r);
        sb.AppendLine();

        sb.AppendLine("## Known gaps");
        sb.AppendLine();
        sb.AppendLine("- No listening pass has been done. Selection was by file name, duration and level; a wrong-sounding take can only be found by ear.");
        sb.AppendLine("- Creature voices: there is no CC0 wolf, rat, spider, goblin, zombie, bear or snake recording in the local library. Those voices are monster or ogre takes pitched and bent, wood clicks rearranged (skeleton), or synthesis (insect, snake, bat). `creature.humanoid.*` is a quiet stand-in made from ogre grunts; there are no human effort or pain voices.");
        sb.AppendLine("- Bow and crossbow: no CC0 recording; the string is synthesised and layered with real swish, latch and wood sounds.");
        sb.AppendLine("- Music: no CC0 track fits explore_tense, mystery, sacred, dread or combat_boss, so those five moods use procedural pieces rendered offline (pads, drones, drums). Combat has one recorded track plus the procedural drums. Fourteen recorded tracks from three authors differ in production.");
        sb.AppendLine("- Stingers are procedural (plucks, bells, brass-like tones). The Kenney jingles in the library were not used because their style could not be checked by ear.");
        sb.AppendLine("- Wind and room tone beds and the owl, frog and water-drip spots are synthesised. The swamp bed has no recorded frogs or insects beyond crickets.");
        sb.AppendLine("- `footstep.dirt` uses Kenney's generic RPG footsteps, whose surface the pack does not state.");
        sb.AppendLine("- No voice (speech) assets exist; the Voice bus is present and unused.");
        sb.AppendLine("- Positional audio, reverb and the low-pass were verified through state (bus effects, parameters, player counts), not through rendered audio.");

        string path = outDir + "/audio-report.md";
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        if (file == null) throw new Exception("cannot write " + path + ": " + FileAccess.GetOpenError());
        file.StoreString(sb.ToString());
        GD.Print("report: " + path);
    }

    void FileTable(StringBuilder sb, string title, Func<FileInfo, bool> pred)
    {
        sb.AppendLine($"### {title}");
        sb.AppendLine();
        sb.AppendLine("| File | Duration s | Loudness | Peak dBFS | MB | Source and processing |");
        sb.AppendLine("|---|---|---|---|---|---|");
        foreach (var kv in _analysis.Where(kv => pred(kv.Value)).OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            var v = kv.Value;
            string src = v.Synth ? "synthesised offline" : string.Join(", ", v.Sources.Select(PackOf).Distinct());
            sb.AppendLine($"| `{kv.Key}` | {Num(v.Duration)} | {Num(v.Loudness)} {(v.Unit.StartsWith("LUFS") ? "LUFS" : "dB")} | {Num(v.PeakDb)} | {(v.Bytes / 1048576.0).ToString("0.00", CultureInfo.InvariantCulture)} | {src}; {v.Process} |");
        }
        sb.AppendLine();
    }

    /// <summary>"kenney/rpg-audio/Audio/x.ogg" → "kenney/rpg-audio"; "opengameart/sfx/pack/…" → "oga/pack".</summary>
    static string PackOf(string source)
    {
        var p = source.Split('/');
        return p[0] == "kenney" ? "kenney/" + p[1] : p.Length > 2 ? "oga/" + p[2] : source;
    }
}
