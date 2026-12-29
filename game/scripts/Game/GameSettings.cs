using System;
using DmGame.Audio;
using DmGame.UI;
using DmGame.UI.Models;
using Godot;

namespace DmGame.Game;

/// <summary>
/// Player settings, kept in the <c>[game]</c> section of <c>user://settings.cfg</c> (audio volumes live in the
/// <c>[audio]</c> section owned by <see cref="AudioSettings"/>). <c>DM_SETTINGS</c> points dev runs at another file.
/// </summary>
public sealed class GameSettings
{
    public SettingsVm Vm { get; private set; } = new();
    public event Action? Changed;
    /// <summary>False in automated runs, so a script never rewrites the player's file.</summary>
    public bool Persist { get; set; } = true;

    static string FilePath => OS.GetEnvironment("DM_SETTINGS") is { Length: > 0 } p ? p : "user://settings.cfg";

    public void Load()
    {
        AudioSettings.Path = FilePath;
        AudioSettings.Load();
        var cfg = new ConfigFile();
        var vm = new SettingsVm();
        if (cfg.Load(FilePath) == Error.Ok)
        {
            T Get<[MustBeVariant] T>(string key, T fallback) => cfg.HasSectionKey("game", key) ? cfg.GetValue("game", key).As<T>() : fallback;
            vm = vm with
            {
                Quality = Get("quality", vm.Quality), ResolutionScale = Get("resolution_scale", vm.ResolutionScale), VSync = Get("vsync", vm.VSync), Fullscreen = Get("fullscreen", vm.Fullscreen),
                VolumeMaster = Get("volume_master", vm.VolumeMaster), VolumeMusic = Get("volume_music", vm.VolumeMusic), VolumeEffects = Get("volume_effects", vm.VolumeEffects), VolumeAmbience = Get("volume_ambience", vm.VolumeAmbience),
                Language = Get("language", vm.Language), AutoRollLowRisk = Get("auto_roll_low_risk", vm.AutoRollLowRisk), ShowDcs = Get("show_dcs", false),
                DiceSkin = Get("dice_skin", vm.DiceSkin), ReducedMotion = Get("reduced_motion", vm.ReducedMotion), TextSize = Get("text_size", vm.TextSize),
                NarrationSpeed = Get("narration_speed", vm.NarrationSpeed), AutoReactions = Get("auto_reactions", vm.AutoReactions), AutoEndTurn = Get("auto_end_turn", false),
                ConfirmRiskyMoves = Get("confirm_risky_moves", vm.ConfirmRiskyMoves), EnemyTurnSpeed = Get("enemy_turn_speed", vm.EnemyTurnSpeed),
            };
        }
        else vm = vm with { ShowDcs = false, AutoEndTurn = false };
        if (OS.GetEnvironment("DM_LANG") is { Length: > 0 } lang) vm = vm with { Language = lang };
        if (OS.GetEnvironment("DM_QUALITY") is { Length: > 0 } q) vm = vm with { Quality = q };
        Vm = vm;
    }

    public void Set(string key, object value)
    {
        var vm = Vm;
        Vm = key switch
        {
            "quality" => vm with { Quality = (string)value }, "resolution_scale" => vm with { ResolutionScale = (int)value }, "vsync" => vm with { VSync = (bool)value },
            "fullscreen" => vm with { Fullscreen = (bool)value }, "volume_master" => vm with { VolumeMaster = (int)value }, "volume_music" => vm with { VolumeMusic = (int)value },
            "volume_effects" => vm with { VolumeEffects = (int)value }, "volume_ambience" => vm with { VolumeAmbience = (int)value }, "language" => vm with { Language = (string)value },
            "auto_roll_low_risk" => vm with { AutoRollLowRisk = (bool)value }, "show_dcs" => vm with { ShowDcs = (bool)value }, "dice_skin" => vm with { DiceSkin = (string)value },
            "reduced_motion" => vm with { ReducedMotion = (bool)value }, "text_size" => vm with { TextSize = (string)value }, "narration_speed" => vm with { NarrationSpeed = (string)value },
            "auto_reactions" => vm with { AutoReactions = (bool)value }, "auto_end_turn" => vm with { AutoEndTurn = (bool)value }, "confirm_risky_moves" => vm with { ConfirmRiskyMoves = (bool)value },
            "enemy_turn_speed" => vm with { EnemyTurnSpeed = (string)value }, _ => vm,
        };
        Save();
        Changed?.Invoke();
    }

    public void SetModel(ModelStatusVm status, string modelName, string localName) => Vm = Vm with { Model = status, ModelName = modelName, LocalModelName = localName };

    public void Save()
    {
        if (!Persist) return;
        var cfg = new ConfigFile();
        cfg.Load(FilePath);
        var v = Vm;
        void S(string k, Variant val) => cfg.SetValue("game", k, val);
        S("quality", v.Quality); S("resolution_scale", v.ResolutionScale); S("vsync", v.VSync); S("fullscreen", v.Fullscreen);
        S("volume_master", v.VolumeMaster); S("volume_music", v.VolumeMusic); S("volume_effects", v.VolumeEffects); S("volume_ambience", v.VolumeAmbience);
        S("language", v.Language); S("auto_roll_low_risk", v.AutoRollLowRisk); S("show_dcs", v.ShowDcs); S("dice_skin", v.DiceSkin); S("reduced_motion", v.ReducedMotion);
        S("text_size", v.TextSize); S("narration_speed", v.NarrationSpeed); S("auto_reactions", v.AutoReactions); S("auto_end_turn", v.AutoEndTurn);
        S("confirm_risky_moves", v.ConfirmRiskyMoves); S("enemy_turn_speed", v.EnemyTurnSpeed);
        cfg.Save(FilePath);
        AudioSettings.Save();
    }

    /// <summary>Applies everything that is global (window, audio, language, motion). The world applies quality to its own level.</summary>
    public void ApplyGlobal(Node context)
    {
        var v = Vm;
        Loc.Language = v.Language;
        Motion.Reduced = v.ReducedMotion;
        AudioSettings.SetVolume(AudioBuses.Master, v.VolumeMaster / 100f);
        AudioSettings.SetVolume(AudioBuses.Music, v.VolumeMusic / 100f);
        AudioSettings.SetVolume(AudioBuses.Sfx, v.VolumeEffects / 100f);
        AudioSettings.SetVolume(AudioBuses.Ambience, v.VolumeAmbience / 100f);
        if (DisplayServer.GetName() != "headless" && OS.GetEnvironment("DM_AUTOPLAY") == "")
        {
            DisplayServer.WindowSetVsyncMode(v.VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
            var mode = DisplayServer.WindowGetMode();
            if (v.Fullscreen && mode != DisplayServer.WindowMode.Fullscreen) DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
            else if (!v.Fullscreen && mode == DisplayServer.WindowMode.Fullscreen) DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        }
        var quality = Quality();
        quality.ApplyTo(context.GetViewport());
    }

    public Render.QualityPreset Quality()
    {
        var q = Render.QualityPreset.ByName(Vm.Quality == "ultra" ? "high" : Vm.Quality);
        q.Scale = Mathf.Clamp(Vm.ResolutionScale / 100f, 0.5f, 1f) * q.Scale;
        return q;
    }

    public float NarrationCharsPerSecond => Vm.NarrationSpeed switch { "slow" => 32f, "fast" => 95f, "instant" => 4000f, _ => 55f };
    public float EnemyTurnScale => Vm.EnemyTurnSpeed switch { "slow" => 1.5f, "fast" => 0.55f, _ => 1f };
}
