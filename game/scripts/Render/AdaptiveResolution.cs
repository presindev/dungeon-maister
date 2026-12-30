using Godot;

namespace DmGame.Render;

/// <summary>
/// Keeps the game fluid on any screen: when frames are really being missed because the picture is too heavy for the
/// chip, the 3D world is drawn at a lower resolution and scaled up (MetalFX on a Mac); when there is room again it comes back.
/// The interface is never touched. The player's quality and resolution settings are the ceiling.
/// </summary>
public sealed partial class AdaptiveResolution : Node
{
    /// <summary>1 = the full resolution of the settings. Read by <see cref="QualityPreset.ApplyTo"/>, so a new level keeps it.</summary>
    public static float Factor { get; private set; } = 1f;

    public const float Lowest = 0.5f, Step = 0.05f;
    private const int Window = 60;

    private double _sum, _gpu, _calm, _probe = 6;
    private int _n, _settle = 120;
    private bool _probing;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        ProcessPriority = 1000;
        Factor = 1f;
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
    }

    /// <summary>The frame time asked of the chip: the screen's own beat, never above 60 a second, or the cap the run was given.</summary>
    private static double Target()
    {
        double fps = DisplayServer.ScreenGetRefreshRate() is > 20 and var hz ? Mathf.Min(60, hz) : 60;
        if (Engine.MaxFps > 0) fps = Mathf.Min(fps, Engine.MaxFps);
        return 1.0 / fps;
    }

    public override void _Process(double delta)
    {
        if (delta > 0.25) { Restart(30); return; }              // a level being built, a window dragged: says nothing about the picture
        if (_settle > 0) { _settle--; return; }
        _sum += delta;
        _gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(GetViewport().GetViewportRid()) / 1000.0;
        if (++_n < Window) return;
        double frame = _sum / _n, gpu = _gpu / _n, target = Target();
        Restart(0);
        if (frame > target * 1.025 && gpu > target * 0.8 && Factor > Lowest)
        {
            // Part of a frame costs the same at any size, so aim a little below what the sum says and look again.
            float want = Factor * Mathf.Sqrt((float)(target * 0.88 / Mathf.Max((float)gpu, 0.001f)));
            if (_probing) _probe = Mathf.Min(_probe * 3, 180);     // it had been tried, and was too much: do not keep trying
            Set(Mathf.Min(Factor - Step, Mathf.Max(want, Factor - 0.2f)));
            return;
        }
        if (Factor >= 1f) return;
        _calm += frame * Window;
        if (frame < target * 1.012 && _calm >= _probe) { Set(Factor + Step); _probing = true; }
        else if (_calm > 4) _probing = false;                     // the last step up has held
    }

    private void Restart(int settle) { _sum = 0; _gpu = 0; _n = 0; _settle = settle; }

    private void Set(float factor)
    {
        Factor = Mathf.Clamp(Mathf.Snapped(factor, Step), Lowest, 1f);
        _calm = 0; _probing = false;
        QualityPreset.ApplyScale(GetViewport());
        Restart(20);
    }
}
