using Godot;

namespace DmGame.Render;

/// <summary>
/// True planar reflection for a horizontal water plane: a half-resolution SubViewport whose camera is the main
/// camera mirrored through the plane. The water shader samples <see cref="Texture"/> with a vertical flip.
/// Only render layer 1 is drawn (water, overlays and fog-of-war live on other layers); the mirrored view has no
/// positional shadows and a stripped environment. Level shaders discard fragments below the plane when the
/// camera is under it, which stands in for an oblique clip plane.
/// </summary>
public partial class PlanarReflection : Node
{
    public float PlaneY;
    public float ResolutionScale = 0.5f;
    public SubViewport View { get; private set; } = null!;
    public Camera3D Mirror { get; private set; } = null!;
    public Texture2D Texture => View.GetTexture();
    public const uint ReflectedLayers = 1u;

    public PlanarReflection()
    {
        View = new SubViewport
        {
            Name = "ReflectionView", Size = new Vector2I(800, 450), RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            PositionalShadowAtlasSize = 0, Msaa3D = Viewport.Msaa.Disabled, ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Disabled,
            UseHdr2D = true, HandleInputLocally = false, GuiDisableInput = true, Scaling3DMode = Viewport.Scaling3DModeEnum.Bilinear,
            MeshLodThreshold = 6f,   // under the ripples nobody counts the roof tiles
        };
        AddChild(View);
        Mirror = new Camera3D { Name = "MirrorCamera", CullMask = ReflectedLayers, Current = true };
        View.AddChild(Mirror);
        ProcessPriority = 100; // after the camera rig has moved
    }

    /// <summary>The mirrored view uses a cheap copy of the scene environment: same sky and ambient, no screen-space effects.</summary>
    public void SyncEnvironment(Environment? source)
    {
        if (source == null) { Mirror.Environment = null; return; }
        var e = (Environment)source.Duplicate();
        e.SsaoEnabled = false; e.SsilEnabled = false; e.SsrEnabled = false; e.SdfgiEnabled = false;
        e.GlowEnabled = false; e.VolumetricFogEnabled = false; e.AdjustmentEnabled = false;
        e.TonemapMode = Environment.ToneMapper.Linear;
        e.TonemapExposure = 1f;
        Mirror.Environment = e;
    }

    private ulong _frame;
    private Transform3D _last;

    public override void _Process(double delta)
    {
        var vp = GetViewport();
        var cam = vp?.GetCamera3D();
        if (cam == null) return;
        // The mirror view costs a second scene pass (with its own sun shadow pass): refresh it every other frame while the
        // camera moves, and every fourth when it rests and only people and ripples do.
        _frame++;
        var now = cam.GlobalTransform;
        bool rests = now.Origin.DistanceSquaredTo(_last.Origin) < 1e-6f && now.Basis.Z.DistanceSquaredTo(_last.Basis.Z) < 1e-8f;
        bool draw = _frame % (rests ? 4u : 2u) == 0;
        View.RenderTargetUpdateMode = draw ? SubViewport.UpdateMode.Once : SubViewport.UpdateMode.Disabled;
        if (!draw) return;
        _last = now;
        var size = (Vector2I)(vp!.GetVisibleRect().Size * ResolutionScale);
        size = new Vector2I(Mathf.Max(size.X, 64), Mathf.Max(size.Y, 64));
        if (View.Size != size) View.Size = size;
        var t = cam.GlobalTransform;
        Vector3 Refl(Vector3 v) => new(v.X, -v.Y, v.Z);
        var origin = new Vector3(t.Origin.X, 2 * PlaneY - t.Origin.Y, t.Origin.Z);
        // Reflecting all three axes gives a left-handed basis; negating Y restores handedness and flips the image
        // vertically, which the water shader undoes.
        var basis = new Basis(Refl(t.Basis.X), -Refl(t.Basis.Y), Refl(t.Basis.Z));
        Mirror.GlobalTransform = new Transform3D(basis, origin);
        Mirror.Fov = cam.Fov; Mirror.Near = cam.Near; Mirror.Far = Mathf.Min(cam.Far, 140f);
        Mirror.KeepAspect = cam.KeepAspect;
    }
}
