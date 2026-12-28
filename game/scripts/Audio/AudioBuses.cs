using System.Collections.Generic;
using Godot;

namespace DmGame.Audio;

/// <summary>
/// The bus layout, built in code so no bus-layout resource has to be kept in step:
/// Master ← Music, Ambience (← AmbienceMuffled), SFX, UI, Voice.
/// SFX and Ambience carry a low-pass (for "muffled") and a reverb that <see cref="SetEnvironment"/> retunes.
/// </summary>
public static class AudioBuses
{
    public const string Master = "Master", Music = "Music", Ambience = "Ambience", Sfx = "SFX", Ui = "UI", Voice = "Voice";
    /// <summary>Sub-bus of Ambience with a fixed low-pass: weather heard from indoors.</summary>
    public const string AmbienceMuffled = "AmbienceMuffled";

    /// <summary>Reverb settings per acoustic environment. Wet is for the SFX bus; Ambience gets 40 % of it.</summary>
    public readonly record struct ReverbPreset(float RoomSize, float Damping, float Wet, float PredelayMs, float Spread);

    public static readonly IReadOnlyDictionary<string, ReverbPreset> Presets = new Dictionary<string, ReverbPreset>
    {
        ["outdoors"] = new(0.2f, 0.8f, 0.0f, 20, 1.0f),
        ["interior"] = new(0.25f, 0.65f, 0.11f, 12, 0.8f),
        ["hall"] = new(0.7f, 0.4f, 0.2f, 35, 1.0f),
        ["cave"] = new(0.88f, 0.3f, 0.27f, 45, 1.0f),
        ["dungeon"] = new(0.8f, 0.42f, 0.24f, 40, 1.0f),
    };

    static bool _built;
    static AudioEffectReverb? _sfxReverb, _ambReverb;
    static readonly List<(int bus, int fx, AudioEffectLowPassFilter lp)> _muffle = new();
    static float _wet, _wetTarget, _cut = 20000f, _cutTarget = 20000f;
    public static string Environment { get; private set; } = "outdoors";
    public static bool Muffled { get; private set; }

    public static void Ensure()
    {
        if (_built) return;
        _built = true;
        foreach (var name in new[] { Music, Ambience, Sfx, Ui, Voice }) AddBus(name, Master);
        AddBus(AmbienceMuffled, Ambience);

        _muffle.Clear();
        foreach (var name in new[] { Sfx, Ambience, Music })
        {
            int b = AudioServer.GetBusIndex(name);
            var lp = new AudioEffectLowPassFilter { CutoffHz = 20000f, Resonance = 0.5f };
            AudioServer.AddBusEffect(b, lp);
            int fx = AudioServer.GetBusEffectCount(b) - 1;
            AudioServer.SetBusEffectEnabled(b, fx, false);
            _muffle.Add((b, fx, lp));
        }
        _sfxReverb = AddReverb(Sfx);
        _ambReverb = AddReverb(Ambience);
        int m = AudioServer.GetBusIndex(AmbienceMuffled);
        AudioServer.AddBusEffect(m, new AudioEffectLowPassFilter { CutoffHz = 750f, Resonance = 0.5f });
        SetEnvironment("outdoors", true);
    }

    static void AddBus(string name, string send)
    {
        if (AudioServer.GetBusIndex(name) >= 0) return;
        AudioServer.AddBus();
        int i = AudioServer.BusCount - 1;
        AudioServer.SetBusName(i, name);
        AudioServer.SetBusSend(i, send);
    }

    static AudioEffectReverb AddReverb(string bus)
    {
        int b = AudioServer.GetBusIndex(bus);
        var r = new AudioEffectReverb { Dry = 1f, Wet = 0f, Hipass = 0.15f };
        AudioServer.AddBusEffect(b, r);
        return r;
    }

    /// <summary>"outdoors" (no reverb), "interior" (small room), "hall", "cave", "dungeon". Unknown names mean outdoors.</summary>
    public static void SetEnvironment(string preset, bool instant = false)
    {
        Ensure();
        if (!Presets.TryGetValue(preset, out var p)) { preset = "outdoors"; p = Presets[preset]; }
        Environment = preset;
        foreach (var (r, k) in new[] { (_sfxReverb!, 1f), (_ambReverb!, 0.4f) })
        {
            if (p.Wet > 0f)   // keep the old room shape while the tail fades out to dry
            {
                r.RoomSize = p.RoomSize; r.Damping = p.Damping; r.PredelayMsec = p.PredelayMs; r.Spread = p.Spread;
            }
        }
        _wetTarget = p.Wet;
        if (instant) { _wet = _wetTarget; ApplyWet(); }
    }

    /// <summary>Low-pass everything but UI and Voice: underwater, behind a door, stunned, paused behind a menu.</summary>
    public static void SetMuffled(bool on, float cutoffHz = 900f, bool instant = false)
    {
        Ensure();
        Muffled = on;
        _cutTarget = on ? cutoffHz : 20000f;
        if (on) foreach (var (b, fx, _) in _muffle) AudioServer.SetBusEffectEnabled(b, fx, true);
        if (instant) { _cut = _cutTarget; ApplyCut(); }
    }

    /// <summary>Smooths reverb and filter changes; called every frame by <see cref="AudioDirector"/>.</summary>
    public static void Update(float dt)
    {
        if (!_built) return;
        if (!Mathf.IsEqualApprox(_wet, _wetTarget))
        {
            _wet = Mathf.MoveToward(_wet, _wetTarget, dt * 0.35f);
            ApplyWet();
        }
        if (!Mathf.IsEqualApprox(_cut, _cutTarget))
        {
            // move in octaves so the sweep sounds even
            float o = Mathf.MoveToward(Mathf.Log(_cut), Mathf.Log(_cutTarget), dt * 6f);
            _cut = Mathf.Exp(o);
            if (Mathf.Abs(_cut - _cutTarget) < 5f) _cut = _cutTarget;
            ApplyCut();
        }
    }

    static void ApplyWet()
    {
        if (_sfxReverb != null) _sfxReverb.Wet = _wet;
        if (_ambReverb != null) _ambReverb.Wet = _wet * 0.4f;
    }

    static void ApplyCut()
    {
        foreach (var (b, fx, lp) in _muffle)
        {
            lp.CutoffHz = _cut;
            if (!Muffled && _cut >= 19999f) AudioServer.SetBusEffectEnabled(b, fx, false);
        }
    }

    public static float ReverbWet => _wet;
    public static float MuffleCutoffHz => _cut;
}
