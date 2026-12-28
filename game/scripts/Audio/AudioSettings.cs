using System;
using System.Collections.Generic;
using Godot;

namespace DmGame.Audio;

/// <summary>
/// Player-facing volume settings, one linear 0..1 value per bus, stored in the <c>[audio]</c> section of
/// <c>user://settings.cfg</c>. Other sections of that file are left untouched.
/// </summary>
public static class AudioSettings
{
    /// <summary>Where the settings live. Tests point this at a scratch file.</summary>
    public static string Path { get; set; } = "user://settings.cfg";
    public const string Section = "audio";

    public static readonly IReadOnlyDictionary<string, float> Defaults = new Dictionary<string, float>
    {
        [AudioBuses.Master] = 1.0f, [AudioBuses.Music] = 0.7f, [AudioBuses.Ambience] = 0.8f,
        [AudioBuses.Sfx] = 1.0f, [AudioBuses.Ui] = 0.8f, [AudioBuses.Voice] = 1.0f,
    };

    static readonly Dictionary<string, float> _vol = new(Defaults);
    static readonly Dictionary<string, bool> _mute = new();

    public static event Action? Changed;

    public static float GetVolume(string bus) => _vol.TryGetValue(bus, out var v) ? v : 1f;
    public static bool IsMuted(string bus) => _mute.TryGetValue(bus, out var m) && m;

    /// <summary>Set a bus volume (linear 0..1) and apply it at once. Call <see cref="Save"/> to persist.</summary>
    public static void SetVolume(string bus, float linear)
    {
        _vol[bus] = Mathf.Clamp(linear, 0f, 1f);
        Apply();
    }

    public static void SetMuted(string bus, bool muted)
    {
        _mute[bus] = muted;
        Apply();
    }

    public static void ResetToDefaults()
    {
        foreach (var kv in Defaults) _vol[kv.Key] = kv.Value;
        _mute.Clear();
        Apply();
    }

    /// <summary>Read the file (missing file or keys keep defaults) and apply to the buses.</summary>
    public static void Load()
    {
        var cfg = new ConfigFile();
        if (cfg.Load(Path) == Error.Ok)
        {
            foreach (var bus in Defaults.Keys)
            {
                _vol[bus] = Mathf.Clamp((float)cfg.GetValue(Section, "volume_" + bus.ToLowerInvariant(), Defaults[bus]).AsDouble(), 0f, 1f);
                _mute[bus] = cfg.GetValue(Section, "mute_" + bus.ToLowerInvariant(), false).AsBool();
            }
        }
        Apply();
    }

    public static Error Save()
    {
        var cfg = new ConfigFile();
        cfg.Load(Path);   // keep other sections; a missing file is fine
        foreach (var bus in Defaults.Keys)
        {
            cfg.SetValue(Section, "volume_" + bus.ToLowerInvariant(), GetVolume(bus));
            cfg.SetValue(Section, "mute_" + bus.ToLowerInvariant(), IsMuted(bus));
        }
        return cfg.Save(Path);
    }

    /// <summary>Push the current values to the audio server. A perceptual curve keeps the low half of the slider useful.</summary>
    public static void Apply()
    {
        foreach (var bus in Defaults.Keys)
        {
            int i = AudioServer.GetBusIndex(bus);
            if (i < 0) continue;
            float v = GetVolume(bus);
            AudioServer.SetBusVolumeDb(i, v <= 0.001f ? -80f : Mathf.LinearToDb(v * v));
            AudioServer.SetBusMute(i, IsMuted(bus));
        }
        Changed?.Invoke();
    }
}
