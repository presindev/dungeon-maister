using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace DmGame.Actors;

/// <summary>
/// Visual test bench for actors. Driven by environment variables:
///   DM_LAB = lineup | closeups | items | ...   (comma list or "all")
///   DM_OUT = output directory for PNGs (default: res://../docs/gallery)
/// Renders, saves screenshots, quits.
/// </summary>
public partial class ActorLab : Node3D
{
    Camera3D _cam = null!;
    Node3D _stage = null!;
    string _out = "";
    DirectionalLight3D _sun = null!;

    public override void _Ready()
    {
        _out = OS.GetEnvironment("DM_OUT");
        if (_out == "") _out = ProjectSettings.GlobalizePath("res://").PathJoin("../docs/gallery");
        DirAccess.MakeDirRecursiveAbsolute(_out);
        if (OS.GetEnvironment("DM_WINTER") != "") Archetypes.Winter = OS.GetEnvironment("DM_WINTER") == "1";   // winter dress on or off
        BuildSet();
        _ = Run();
    }

    void BuildSet()
    {
        var sky = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(0.10f, 0.13f, 0.2f), SkyHorizonColor = new Color(0.32f, 0.33f, 0.38f),
            GroundBottomColor = new Color(0.08f, 0.08f, 0.09f), GroundHorizonColor = new Color(0.3f, 0.31f, 0.35f), SunAngleMax = 0, SunCurve = 0.01f,
        };
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky, Sky = new Sky { SkyMaterial = sky },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky, AmbientLightEnergy = 1.6f,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Aces, TonemapExposure = 1.0f, TonemapWhite = 6f,
            GlowEnabled = true, GlowIntensity = 0.7f, GlowBloom = 0.05f, GlowHdrThreshold = 1.6f,
            SsaoEnabled = true, SsaoRadius = 0.6f, SsaoIntensity = 2.2f,
            SsilEnabled = true,
        };
        AddChild(new WorldEnvironment { Environment = env });
        _sun = new DirectionalLight3D { ShadowEnabled = true, LightEnergy = 2.8f, LightColor = new Color(1f, 0.93f, 0.82f), RotationDegrees = new Vector3(-48, 35, 0), DirectionalShadowMaxDistance = 40f, ShadowBlur = 1.2f };
        AddChild(_sun);
        AddChild(new DirectionalLight3D { LightEnergy = 0.75f, LightColor = new Color(0.55f, 0.68f, 1f), RotationDegrees = new Vector3(-25, -150, 0), ShadowEnabled = false });
        var floorMat = new StandardMaterial3D { AlbedoColor = new Color(0.23f, 0.235f, 0.25f), Roughness = 0.85f };
        AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(80, 80) }, MaterialOverride = floorMat });
        // 2 m grid lines = one 5 ft cell
        var lineMat = new StandardMaterial3D { AlbedoColor = new Color(0.3f, 0.31f, 0.33f), Roughness = 0.9f };
        for (int i = -20; i <= 20; i++)
        {
            AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(80, 0.004f, 0.025f) }, MaterialOverride = lineMat, Position = new Vector3(0, 0.002f, i * 2f) });
            AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.025f, 0.004f, 80) }, MaterialOverride = lineMat, Position = new Vector3(i * 2f, 0.002f, 0) });
        }
        _cam = new Camera3D { Fov = 35, Near = 0.05f, Far = 200 };
        AddChild(_cam);
        _stage = new Node3D { Name = "Stage" };
        AddChild(_stage);
    }

    void ClearStage()
    {
        foreach (var c in _stage.GetChildren()) c.QueueFree();
    }

    void Look(Vector3 from, Vector3 at, float fov = 35)
    {
        _cam.Fov = fov;
        _cam.Position = from;
        _cam.LookAt(at);
    }

    async Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    async Task Shot(string name)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var img = GetViewport().GetTexture().GetImage();
        string path = _out.PathJoin(name + ".png");
        img.SavePng(path);
        GD.Print("saved ", path);
    }

    Label3D Caption(string text, Vector3 pos, float size = 0.0045f)
    {
        var l = new Label3D { Text = text, PixelSize = size, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, Position = pos, Modulate = new Color(1, 1, 1), OutlineSize = 10, FontSize = 48, NoDepthTest = true };
        _stage.AddChild(l);
        return l;
    }

    async Task Run()
    {
        try
        {
            string modes = OS.GetEnvironment("DM_LAB");
            if (modes == "" || modes == "all") modes = "lineup,attacks,states,conditions,portraits,skirmish,perf";
            foreach (var m in modes.Split(','))
            {
                switch (m.Trim())
                {
                    case "lineup": await Lineup(); break;
                    case "classes": await Classes(); break;
                    case "items": await Items(); break;
                    case "one": await One(); break;
                    case "beasts": await Beasts(); break;
                    case "attacks": await Attacks(); break;
                    case "states": await States(); break;
                    case "conditions": await Conditions(); break;
                    case "portraits": await Portraits(); break;
                    case "skirmish": await Skirmish(); break;
                    case "perf": await Perf(); break;
                    case "clip": await Clip(); break;
                    case "bones": await Bones(); break;
                }
            }
        }
        catch (Exception e) { GD.PrintErr(e.ToString()); }
        GetTree().Quit();
    }

    /// <summary>Sculpted animals: a row standing, a row walking (caught mid-stride), one striking and one dead.</summary>
    async Task Beasts()
    {
        string list = OS.GetEnvironment("DM_ARCH");
        var kinds = list == "" ? new[] { "brown_bear", "owlbear", "black_bear", "giant_boar", "boar", "crocodile", "giant_centipede", "swarm_of_rats" } : list.Split(',');
        ClearStage();
        await Frames(2);
        var walkers = new System.Collections.Generic.List<ActorView>();
        const float dx = 2.9f;
        for (int i = 0; i < kinds.Length; i++)
        {
            float x = (i - (kinds.Length - 1) / 2f) * dx;
            Spawn(kinds[i], new Vector3(x, 0, 0), 150, 7, kinds[i].Replace('_', ' '));
            walkers.Add(Spawn(kinds[i], new Vector3(x - 1.4f, 0, -4.2f), 90, 7));
            Spawn(kinds[i], new Vector3(x, 0, -7.8f), 130, 7).SetDeadImmediate();
        }
        float span = kinds.Length * dx * 0.5f + 0.6f;
        Look(new Vector3(0, span * 0.8f + 1.5f, span * 1.05f), new Vector3(0, 0.3f, -3.4f), 46);
        await Frames(30);
        foreach (var w in walkers) _ = w.MoveAlong(new[] { w.GlobalPosition, w.GlobalPosition + new Vector3(4f, 0, 0) }, MoveKind.Walk);
        await Frames(28);
        await Shot("actors-beasts");
    }

    async Task One()
    {
        string list = OS.GetEnvironment("DM_ARCH"); if (list == "") list = "fighter";
        ulong seed = ulong.TryParse(OS.GetEnvironment("DM_SEED"), out var s) ? s : 7;
        var archs = list.Split(',');
        ClearStage();
        await Frames(2);
        float x = 0, maxH = 0;
        float[] yaws = archs.Length == 1 ? new float[] { 0, 45, 180, -90 } : new float[] { 15, 160 };
        foreach (var a in archs)
        {
            var look = Archetypes.FromSeed(seed, a);
            float h = 1.82f * look.Scale; maxH = Mathf.Max(maxH, h);
            foreach (var yaw in yaws)
            {
                var rig = CharacterFactory.Build(look);
                rig.Root.Position = new Vector3(x, 0, 0);
                rig.Root.RotationDegrees = new Vector3(0, yaw, 0);
                _stage.AddChild(rig.Root);
                var anim = ActorAnimator.Attach(rig);
                if (OS.GetEnvironment("DM_BASE") != "" && Enum.TryParse<BaseState>(OS.GetEnvironment("DM_BASE"), out var bs)) anim.SetBase(bs);
                x += Mathf.Max(1.1f, h * 0.8f);
            }
        }
        float w = x;
        float cx = (w - Mathf.Max(1.1f, maxH * 0.8f)) / 2f;
        float dist = Mathf.Max((w / 2f + 0.3f) / 0.647f, maxH * 1.75f);
        Look(new Vector3(cx, maxH * 0.62f, dist), new Vector3(cx, maxH * 0.5f, 0), 40);
        await Frames(40);
        await Shot("one-" + (archs.Length == 1 ? archs[0] : OS.GetEnvironment("DM_TAG")));
    }

    async Task Items()
    {
        ClearStage();
        var ids = ItemCatalog.Items.Keys.ToArray();
        int perRow = 10;
        for (int i = 0; i < ids.Length; i++)
        {
            var n = ItemCatalog.Instantiate(ids[i]);
            if (n == null) continue;
            var p = new Vector3((i % perRow - (perRow - 1) / 2f) * 0.8f, 1.0f, -(i / perRow) * 2.6f);
            n.Position = p;
            _stage.AddChild(n);
            Caption(ids[i], p + new Vector3(0, -0.6f, 0.3f), 0.0022f);
            _stage.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.02f, Height = 0.04f }, Position = p, MaterialOverride = new StandardMaterial3D { AlbedoColor = Colors.Red, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = true } });
        }
        Look(new Vector3(0, 3.5f, 8.5f), new Vector3(0, 1.0f, -3.6f), 40);
        await Frames(20);
        await Shot("lab-items");
    }

    /// <summary>DM_BONES=res://path.glb[,…]: prints skeleton bones (parent, global rest origin and axes) and clips.</summary>
    async Task Bones()
    {
        foreach (var path in OS.GetEnvironment("DM_BONES").Split(','))
        {
            var inst = GD.Load<PackedScene>(path).Instantiate<Node3D>();
            _stage.AddChild(inst);
            await Frames(2);
            var sk = inst.FindChildren("*", "Skeleton3D", true, false).OfType<Skeleton3D>().First();
            GD.Print($"== {path} skeleton global {sk.GlobalTransform}");
            for (int i = 0; i < sk.GetBoneCount(); i++)
            {
                var g = sk.GetBoneGlobalRest(i);
                GD.Print($"{i} {sk.GetBoneName(i)} parent={sk.GetBoneParent(i)} o={g.Origin} x={g.Basis.X.Normalized()} y={g.Basis.Y.Normalized()} z={g.Basis.Z.Normalized()}");
            }
            foreach (var mi in inst.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
                GD.Print($"mesh {mi.Name} aabb={mi.Mesh.GetAabb()} surfaces={mi.Mesh.GetSurfaceCount()} xf={mi.GlobalTransform}");
            var ap = inst.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>().FirstOrDefault();
            if (ap != null) GD.Print("clips: ", string.Join(", ", ap.GetAnimationList()));
            inst.QueueFree();
        }
    }
}
