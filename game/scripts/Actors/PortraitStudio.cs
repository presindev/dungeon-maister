using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace DmGame.Actors;

/// <summary>Backdrop tint by faction/attitude.</summary>
public enum PortraitMood { Neutral, Friendly, Hostile, Party, Mysterious }

/// <summary>
/// Renders framed bust portraits of any look or creature to a texture in an offscreen SubViewport with its own
/// world, three-point lighting and a painted vignette backdrop. Results are cached by look hash, size and mood.
/// One studio serves the whole game: <c>PortraitStudio.Get(node).Render(look)</c>.
/// </summary>
public partial class PortraitStudio : Node
{
    static PortraitStudio? _instance;
    readonly Dictionary<string, ImageTexture> _cache = new();
    readonly Dictionary<string, Task<Texture2D>> _pending = new();
    SubViewport _vp = null!;
    Camera3D _cam = null!;
    Node3D _stage = null!;
    ShaderMaterial _bg = null!;
    MeshInstance3D _bgQuad = null!;
    DirectionalLight3D _key = null!, _fill = null!;
    Task _chain = Task.CompletedTask;

    /// <summary>The shared studio, created under the scene root on first use.</summary>
    public static PortraitStudio Get(Node anyNodeInTree)
    {
        if (_instance != null && IsInstanceValid(_instance)) return _instance;
        _instance = new PortraitStudio { Name = "PortraitStudio" };
        anyNodeInTree.GetTree().Root.AddChild(_instance);
        return _instance;
    }

    public override void _Ready()
    {
        _vp = new SubViewport
        {
            Name = "Viewport", OwnWorld3D = true, Size = new Vector2I(256, 256), TransparentBg = false,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, Msaa3D = Viewport.Msaa.Msaa4X, ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Fxaa,
        };
        AddChild(_vp);
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.02f, 0.02f, 0.03f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.42f, 0.46f, 0.6f), AmbientLightEnergy = 0.55f,
            TonemapMode = Godot.Environment.ToneMapper.Aces, TonemapWhite = 6f, GlowEnabled = true, GlowIntensity = 0.6f, GlowHdrThreshold = 1.3f,
            SsaoEnabled = true, SsaoRadius = 0.25f, SsaoIntensity = 2f,
        };
        _vp.AddChild(new WorldEnvironment { Environment = env });
        // key (warm, front-left, high), fill (cool, front-right, low), rim (strong, behind)
        _vp.AddChild(_key = new DirectionalLight3D { LightEnergy = 1.55f, LightColor = new Color(1f, 0.92f, 0.8f), RotationDegrees = new Vector3(-32, 38, 0), ShadowEnabled = true, DirectionalShadowMaxDistance = 12f, ShadowBlur = 2f });
        _vp.AddChild(_fill = new DirectionalLight3D { LightEnergy = 0.7f, LightColor = new Color(0.55f, 0.7f, 1f), RotationDegrees = new Vector3(-8, -55, 0) });
        _vp.AddChild(new DirectionalLight3D { LightEnergy = 1.7f, LightColor = new Color(0.8f, 0.88f, 1f), RotationDegrees = new Vector3(-28, 160, 0) });
        _cam = new Camera3D { Fov = 22, Near = 0.05f, Far = 60 };
        _vp.AddChild(_cam);
        _stage = new Node3D { Name = "Stage" };
        _vp.AddChild(_stage);
        _bg = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/character_portrait_bg.gdshader") };
        _bgQuad = new MeshInstance3D { Mesh = new QuadMesh { Size = Vector2.One }, MaterialOverride = _bg, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _cam.AddChild(_bgQuad);
    }

    public static Color MoodTint(PortraitMood mood) => mood switch
    {
        PortraitMood.Friendly => new Color(0.2f, 0.42f, 0.36f),
        PortraitMood.Hostile => new Color(0.5f, 0.14f, 0.12f),
        PortraitMood.Party => new Color(0.48f, 0.38f, 0.18f),
        PortraitMood.Mysterious => new Color(0.3f, 0.2f, 0.46f),
        _ => new Color(0.26f, 0.3f, 0.4f),
    };

    /// <summary>Cached texture if this portrait was already rendered, else null (no render is started).</summary>
    public Texture2D? TryGetCached(ActorLook look, int size = 256, PortraitMood mood = PortraitMood.Neutral) =>
        _cache.GetValueOrDefault($"L{look.StableHash():x}|{size}|{mood}");

    public Task<Texture2D> Render(ActorLook look, int size = 256, PortraitMood mood = PortraitMood.Neutral) =>
        Enqueue($"L{look.StableHash():x}|{size}|{mood}", size, mood, v => v.Configure(look, "portrait"), (float)(look.StableHash() % 97));

    public Task<Texture2D> RenderCreature(string kind, int size = 256, PortraitMood mood = PortraitMood.Hostile) =>
        Enqueue($"C{kind}|{size}|{mood}", size, mood, v => v.Configure(kind, "portrait"), kind.Length * 3.1f);

    /// <summary>A creature kind if one exists by that name, otherwise the archetype look for the seed.</summary>
    public Task<Texture2D> RenderKind(string kindOrArchetype, ulong seed, int size = 256, PortraitMood mood = PortraitMood.Neutral) =>
        CreatureFactory.Has(kindOrArchetype) ? RenderCreature(kindOrArchetype, size, mood) : Render(Archetypes.FromSeed(seed, kindOrArchetype), size, mood);

    Task<Texture2D> Enqueue(string key, int size, PortraitMood mood, Action<ActorView> configure, float seed)
    {
        if (_cache.TryGetValue(key, out var tex)) return Task.FromResult<Texture2D>(tex);
        if (_pending.TryGetValue(key, out var p)) return p;
        var prev = _chain;
        var job = Job();
        _pending[key] = job;
        _chain = job;
        return job;

        async Task<Texture2D> Job()
        {
            try { await prev; } catch { /* a failed earlier job must not block the queue */ }
            try { return await RenderNow(key, size, mood, configure, seed); }
            finally { _pending.Remove(key); }
        }
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    async Task<Texture2D> RenderNow(string key, int size, PortraitMood mood, Action<ActorView> configure, float seed)
    {
        if (!IsInsideTree()) await ToSignal(this, Node.SignalName.Ready);
        _vp.Size = new Vector2I(size, size);
        var view = new ActorView();
        _stage.AddChild(view);
        configure(view);
        view.Facing = new Vector3(0, 0, 1); // towards +Z, where the camera sits
        _bg.SetShaderParameter("tint", MoodTint(mood));
        _bg.SetShaderParameter("seed", seed);
        await Frames(3); // let the idle pose settle

        // A brim must not bury the face: under a hat the key light passes through it and the fill comes up.
        bool brim = view.Character is { } hatted && (hatted.Look.HasAddOn("wizard_hat") || hatted.Look.HasAddOn("feathered_cap") || hatted.Look.HasAddOn("straw_hat"));
        _key.ShadowOpacity = brim ? 0.22f : 0.6f;
        _key.ShadowBias = 0.04f; _key.ShadowNormalBias = 1.6f;
        _fill.LightEnergy = brim ? 1.05f : 0.7f;

        // frame the head
        Vector3 focus; float frame;
        if (view.Character is { } ch)
        {
            int hb = ch.Bone("Head");
            var head = ch.Skeleton.GlobalTransform * ch.Skeleton.GetBoneGlobalPose(hb).Origin;
            float hs = ch.Look.Scale * ch.Look.Head * Mathf.Lerp(1f, ch.Look.TorsoHeight, 0.5f);
            focus = head + new Vector3(0, 0.055f * hs, 0);
            frame = 0.58f * hs * Mathf.Max(1f, ch.Look.TorsoWidth * 0.95f);
            if (ch.Look.HasAddOn("wizard_hat") || ch.Look.HasAddOn("feathered_cap")) { focus += new Vector3(0, 0.09f * hs, 0); frame *= 1.3f; }
            if (ch.Look.HasAddOn("ears_goblin")) frame *= 1.15f;
        }
        else
        {
            var cr = view.Creature!;
            bool upright = cr.Def.FitAxis == 1;
            focus = upright ? new Vector3(0, cr.Height * 0.86f, 0) : new Vector3(0, cr.Height * 0.62f, cr.Length * 0.28f);
            frame = upright ? cr.Height * 0.42f : Mathf.Max(cr.Height, cr.Length * 0.55f) * 1.05f;
            if (cr.Skeleton is { } sk && sk.GetBoneCount() > 0)
            {
                // bones are the only reliable measure: skinned mesh AABBs of the cm-scaled legacy animals are not
                var lo = Vector3.One * 1e9f; var hi = -lo;
                for (int b = 0; b < sk.GetBoneCount(); b++)
                {
                    var p = sk.GlobalTransform * sk.GetBoneGlobalPose(b).Origin;
                    lo = lo.Min(p); hi = hi.Max(p);
                }
                var ext = hi - lo;
                int head = sk.FindBone("head");
                if (upright && head >= 0)
                {
                    focus = sk.GlobalTransform * sk.GetBoneGlobalPose(head).Origin + new Vector3(0, ext.Y * 0.22f, 0);
                    frame = ext.Y * 1.5f;
                }
                else
                {
                    focus = (lo + hi) * 0.5f + new Vector3(0, ext.Y * 0.08f, 0);
                    frame = Mathf.Max(ext.Y * 1.25f, Mathf.Max(ext.X, ext.Z) * 0.62f) * 1.1f;
                }
            }
            if (cr.Beast is { } beast)
            {
                // sculpted animals: head and shoulders, from a little further round so the muzzle reads
                int hb = beast.Skeleton.FindBone("head");
                if (hb < 0)   // no head bone (centipede): whatever is foremost
                    for (int b = 0; b < beast.Skeleton.GetBoneCount(); b++)
                        if (hb < 0 || beast.Skeleton.GetBoneGlobalRest(b).Origin.Z > beast.Skeleton.GetBoneGlobalRest(hb).Origin.Z) hb = b;
                float s = beast.Skeleton.GlobalTransform.Basis.Scale.X;
                focus = beast.Skeleton.GlobalTransform * (hb >= 0 ? beast.Skeleton.GetBoneGlobalPose(hb).Origin : new Vector3(0, beast.Height * 0.5f / s, 0));
                frame = Mathf.Max(cr.Height * 0.85f, cr.Length * 0.36f) * (cr.Def.Shape is "wolf" or "dire_wolf" or "dog" ? 0.84f : cr.Def.Shape is "snake" or "giant_snake" ? 0.66f : cr.Def.Shape == "wasp" ? 0.42f : 1f);
            }
            else if (cr.Def.Path == "") { focus = new Vector3(0, cr.Def.Hover, 0); frame = cr.Def.Count > 1 ? 2.2f : cr.Def.Size * 1.3f; }
        }
        float dist = frame * 0.5f / Mathf.Tan(Mathf.DegToRad(_cam.Fov * 0.5f));
        float yaw = Mathf.DegToRad(view.Character != null ? 20f : 32f);
        _cam.Position = focus + new Vector3(Mathf.Sin(yaw) * dist, frame * 0.06f, Mathf.Cos(yaw) * dist);
        _cam.LookAt(focus);
        float bgDist = dist + Mathf.Max(2.5f, frame * 3f);
        _bgQuad.Position = new Vector3(0, 0, -bgDist);
        _bgQuad.Scale = Vector3.One * (2f * bgDist * Mathf.Tan(Mathf.DegToRad(_cam.Fov * 0.5f)) * 1.05f);
        _cam.Far = bgDist + 10f;

        _vp.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        await Frames(3);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var img = _vp.GetTexture().GetImage();
        _vp.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        img.GenerateMipmaps();
        var tex = ImageTexture.CreateFromImage(img);
        _cache[key] = tex;
        _stage.RemoveChild(view);
        view.QueueFree();
        return tex;
    }

    /// <summary>Drops cached portraits (e.g. after a look changes).</summary>
    public void ClearCache() => _cache.Clear();
}
