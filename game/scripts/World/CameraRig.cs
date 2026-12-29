using System;
using Godot;

namespace DmGame.World;

/// <summary>
/// Overhead party camera: smooth follow, WASD / screen-edge pan, Q/E or middle-drag rotation, wheel zoom from a
/// steep tactical view down to a low cinematic one (pitch and field of view change with the zoom), bounds clamp,
/// subtle depth of field when close, a screen-shake hook and <see cref="FocusOn"/>.
/// The rig holds a ground "pivot" point; the camera orbits it.
/// </summary>
public partial class CameraRig : Node3D
{
    public Camera3D Camera { get; private set; } = null!;

    /// <summary>World point the camera looks at.</summary>
    public Vector3 Pivot { get; private set; }
    /// <summary>0 = closest (cinematic), 1 = farthest (tactical).</summary>
    public float Zoom { get; set; } = 0.62f;
    /// <summary>Orbit angle in degrees; 0 looks north (towards -Z).</summary>
    public float Yaw { get; set; }
    public float MinDistance { get; set; } = 6.5f;
    public float MaxDistance { get; set; } = 34f;
    public float MinPitch { get; set; } = 26f;
    public float MaxPitch { get; set; } = 62f;
    public float PanSpeed { get; set; } = 16f;
    public bool EdgePan { get; set; } = true;
    public bool InputEnabled { get; set; } = true;
    /// <summary>Playable area (XZ) the pivot is kept inside.</summary>
    public Rect2 Bounds { get; set; } = new(-1000, -1000, 2000, 2000);
    /// <summary>Optional node to follow (the selected party member).</summary>
    public Node3D? FollowTarget { get; set; }
    /// <summary>Ground height lookup so the pivot rides the terrain.</summary>
    public Func<Vector3, float>? HeightAt { get; set; }
    public bool DepthOfField { get; set; } = true;
    /// <summary>Optional explicit overrides for scripted shots (lab): when set, distance/pitch ignore Zoom.</summary>
    public float? OverrideDistance { get; set; }
    public float? OverridePitch { get; set; }
    public float? OverrideFov { get; set; }
    /// <summary>Raises the pivot on the screen, as a share of the distance: the combat bar covers the bottom of the view.</summary>
    public float Lift { get; set; }
    private float _liftSmooth;

    private Vector3 _pivotTarget, _pivotSmooth;
    private float _zoomSmooth = 0.62f, _yawSmooth;
    private float _shake, _shakeTime;
    private bool _dragging, _freePan;
    private Tween? _focusTween;
    private CameraAttributesPractical _attrs = null!;
    private ulong _shakeSeed = 1;

    public CameraRig()
    {
        Name = "CameraRig";
        _attrs = new CameraAttributesPractical();
        Camera = new Camera3D { Name = "Camera", Fov = 38f, Near = 0.3f, Far = 400f, Attributes = _attrs, Current = true };
        AddChild(Camera);
    }

    public override void _Ready() { _zoomSmooth = Zoom; _yawSmooth = Yaw; Apply(0); }

    /// <summary>Places the camera immediately (no smoothing).</summary>
    public void Snap(Vector3 pivot, float? yaw = null, float? zoom = null)
    {
        _pivotTarget = _pivotSmooth = pivot;
        if (yaw.HasValue) Yaw = _yawSmooth = yaw.Value;
        if (zoom.HasValue) Zoom = _zoomSmooth = zoom.Value;
        Apply(0);
    }

    /// <summary>Where the followed figure stood when the camera glided away from it; null after a manual pan.</summary>
    private Vector3? _followFrom;

    /// <summary>Glides the pivot to a world position; releases follow until <see cref="FollowTarget"/> moves again.</summary>
    public void FocusOn(Vector3 world, float duration = 0.6f)
    {
        _focusTween?.Kill();
        _freePan = true;
        _followFrom = FollowTarget != null && GodotObject.IsInstanceValid(FollowTarget) ? FollowTarget.GlobalPosition : null;
        if (duration <= 0.01f) { _pivotTarget = world; return; }
        _focusTween = CreateTween();
        _focusTween.TweenMethod(Callable.From<Vector3>(v => _pivotTarget = v), _pivotTarget, world, duration)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
    }

    /// <summary>Resume following <see cref="FollowTarget"/> after a manual pan.</summary>
    public void Recenter() => _freePan = false;

    /// <summary>Adds trauma (0..1); the shake decays on its own.</summary>
    public void Shake(float amount = 0.4f) => _shake = Mathf.Clamp(_shake + amount, 0f, 1f);

    public override void _UnhandledInput(InputEvent e)
    {
        if (!InputEnabled) return;
        if (e is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed) Zoom = Mathf.Clamp(Zoom - 0.07f, 0f, 1f);
            else if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed) Zoom = Mathf.Clamp(Zoom + 0.07f, 0f, 1f);
            else if (mb.ButtonIndex == MouseButton.Middle) _dragging = mb.Pressed;
        }
        else if (e is InputEventMouseMotion mm && _dragging) Yaw -= mm.Relative.X * 0.3f;
        else if (e is InputEventMagnifyGesture mg) Zoom = Mathf.Clamp(Zoom - (mg.Factor - 1f) * 0.6f, 0f, 1f);
        else if (e is InputEventPanGesture pg) Zoom = Mathf.Clamp(Zoom + pg.Delta.Y * 0.02f, 0f, 1f);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (InputEnabled)
        {
            var move = Vector2.Zero;
            if (Input.IsPhysicalKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.Up)) move.Y -= 1;
            if (Input.IsPhysicalKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.Down)) move.Y += 1;
            if (Input.IsPhysicalKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.Left)) move.X -= 1;
            if (Input.IsPhysicalKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.Right)) move.X += 1;
            if (EdgePan && GetWindow().HasFocus() && DisplayServer.MouseGetMode() == DisplayServer.MouseMode.Visible)
            {
                var vp = GetViewport(); var m = vp.GetMousePosition(); var size = vp.GetVisibleRect().Size;
                const float edge = 6f;
                if (m.X >= 0 && m.Y >= 0 && m.X <= size.X && m.Y <= size.Y)
                {
                    if (m.X < edge) move.X -= 1; else if (m.X > size.X - edge) move.X += 1;
                    if (m.Y < edge) move.Y -= 1; else if (m.Y > size.Y - edge) move.Y += 1;
                }
            }
            if (Input.IsPhysicalKeyPressed(Key.Q)) Yaw += 90f * dt;
            if (Input.IsPhysicalKeyPressed(Key.E)) Yaw -= 90f * dt;
            if (move != Vector2.Zero)
            {
                _freePan = true; _followFrom = null; _focusTween?.Kill();
                float yr = Mathf.DegToRad(_yawSmooth);
                var fwd = new Vector3(-Mathf.Sin(yr), 0, -Mathf.Cos(yr)); var right = new Vector3(Mathf.Cos(yr), 0, -Mathf.Sin(yr));
                _pivotTarget += (right * move.X - fwd * move.Y).Normalized() * PanSpeed * Mathf.Lerp(0.55f, 1.5f, Zoom) * dt;
            }
            if (Input.IsPhysicalKeyPressed(Key.Space)) Recenter();
        }
        if (_freePan && _followFrom is { } stood && FollowTarget != null && GodotObject.IsInstanceValid(FollowTarget) && FollowTarget.GlobalPosition.DistanceTo(stood) > 1.2f)
        { _focusTween?.Kill(); _freePan = false; _followFrom = null; }
        if (FollowTarget != null && GodotObject.IsInstanceValid(FollowTarget) && !_freePan) _pivotTarget = FollowTarget.GlobalPosition;
        _pivotTarget.X = Mathf.Clamp(_pivotTarget.X, Bounds.Position.X, Bounds.End.X);
        _pivotTarget.Z = Mathf.Clamp(_pivotTarget.Z, Bounds.Position.Y, Bounds.End.Y);
        Apply(dt);
    }

    private float DistanceAt(float zoom) { float z = Mathf.SmoothStep(0f, 1f, zoom); return Mathf.Lerp(MinDistance, MaxDistance, z * z * 0.6f + z * 0.4f); }

    /// <summary>The zoom that puts the camera at a distance from its pivot.</summary>
    public float ZoomFor(float distance)
    {
        float lo = 0f, hi = 1f;
        for (int i = 0; i < 16; i++) { float mid = (lo + hi) * 0.5f; if (DistanceAt(mid) < distance) lo = mid; else hi = mid; }
        return (lo + hi) * 0.5f;
    }

    private void Apply(float dt)
    {
        float k = dt <= 0 ? 1f : 1f - Mathf.Exp(-dt * 7f);
        _pivotSmooth = _pivotSmooth.Lerp(_pivotTarget, k);
        _zoomSmooth = Mathf.Lerp(_zoomSmooth, Zoom, dt <= 0 ? 1f : 1f - Mathf.Exp(-dt * 9f));
        _yawSmooth = Mathf.Lerp(_yawSmooth, Yaw, dt <= 0 ? 1f : 1f - Mathf.Exp(-dt * 10f));
        var pivot = _pivotSmooth;
        if (HeightAt != null) pivot.Y = Mathf.Max(HeightAt(pivot), -0.5f);
        Pivot = pivot;

        float z = Mathf.SmoothStep(0f, 1f, _zoomSmooth);
        float dist = OverrideDistance ?? DistanceAt(_zoomSmooth);
        float pitch = Mathf.DegToRad(OverridePitch ?? Mathf.Lerp(MinPitch, MaxPitch, Mathf.Pow(z, 0.7f)));
        float yaw = Mathf.DegToRad(_yawSmooth);
        Camera.Fov = OverrideFov ?? Mathf.Lerp(46f, 34f, z);
        _liftSmooth = Mathf.Lerp(_liftSmooth, Lift, dt <= 0 ? 1f : 1f - Mathf.Exp(-dt * 4f));
        var look = pivot + Vector3.Up * Mathf.Lerp(1.1f, 0.4f, z) + new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw)) * (dist * _liftSmooth);
        var dir = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
        var pos = look + dir * dist;
        // Keep the camera above the terrain behind the pivot.
        if (HeightAt != null) pos.Y = Mathf.Max(pos.Y, HeightAt(pos) + 1.2f);

        Vector3 shake = Vector3.Zero; float roll = 0f;
        if (_shake > 0.001f)
        {
            _shakeTime += dt * 34f; float s = _shake * _shake;
            shake = new Vector3(Hash.Noise2(_shakeTime, 1.3f, 11) - 0.5f, Hash.Noise2(_shakeTime, 7.7f, 23) - 0.5f, 0) * (0.5f * s);
            roll = (Hash.Noise2(_shakeTime, 3.1f, 37) - 0.5f) * 0.05f * s;
            _shake = Mathf.Max(0f, _shake - dt * 1.6f);
        }
        Camera.GlobalPosition = pos;
        Camera.LookAt(look, Vector3.Up);
        Camera.Translate(shake);
        Camera.Rotate(Camera.GlobalTransform.Basis.Z.Normalized(), roll);

        bool dof = DepthOfField && dist < 15f;
        _attrs.DofBlurFarEnabled = dof;
        _attrs.DofBlurNearEnabled = false;
        if (dof)
        {
            float t = Mathf.Clamp((15f - dist) / 8f, 0f, 1f);
            _attrs.DofBlurFarDistance = dist + Mathf.Lerp(26f, 9f, t);
            _attrs.DofBlurFarTransition = Mathf.Lerp(30f, 16f, t);
            _attrs.DofBlurAmount = Mathf.Lerp(0.02f, 0.075f, t);
        }
    }
}
