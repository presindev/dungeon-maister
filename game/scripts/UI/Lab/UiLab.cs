using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using DmGame.Actors;
using Godot;

namespace DmGame.UI.Lab;

/// <summary>Marks a UiLab method (<c>Task Name()</c>) as a lab state selectable with <c>DM_UI=id</c>.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class LabStateAttribute : Attribute
{
    public string Id { get; }
    public LabStateAttribute(string id) { Id = id; }
}

/// <summary>
/// Visual test bench for the UI. Needs a real window. Environment:
///   DM_UI      = comma list of state ids, or "all" (default "kit"); "list" prints the ids
///   DM_OUT     = output folder for PNGs (default docs/gallery)
///   DM_UI_HOLD = 1 keeps the window open on the last state so it can be used by hand
///   DM_LANG    = en | es
/// Each state builds widgets from mock data over a dim 3D backdrop; the bench waits for motion to settle and saves
/// <c>ui-&lt;id&gt;.png</c>. States may take extra shots with <see cref="Shot"/>. States live in partial files
/// (<c>UiLab.*.cs</c>) as methods marked <see cref="LabStateAttribute"/>.
/// </summary>
public partial class UiLab : Node3D
{
    /// <summary>Full-rect themed root for the state's controls (cleared between states).</summary>
    public Control Root { get; private set; } = null!;
    /// <summary>Parent for per-state 3D content (cleared between states).</summary>
    public Node3D Stage { get; private set; } = null!;
    public Camera3D Cam { get; private set; } = null!;
    public TooltipLayer Tooltips { get; private set; } = null!;
    /// <summary>Backdrop actors by mock id (may be empty if actors failed to load).</summary>
    public Dictionary<string, Node3D> Actors { get; } = new();

    readonly Dictionary<string, Texture2D> _portraits = new();
    CanvasLayer _layer = null!;
    ColorRect _dim = null!;
    string _out = "";
    string _current = "";
    bool _shotTaken;

    public override void _Ready()
    {
        _out = OS.GetEnvironment("DM_OUT");
        if (_out == "") _out = ProjectSettings.GlobalizePath("res://").PathJoin("../docs/gallery");
        DirAccess.MakeDirRecursiveAbsolute(_out);
        var lang = OS.GetEnvironment("DM_LANG");
        if (lang != "") Loc.Language = lang;

        BuildBackdrop();
        _layer = new CanvasLayer { Layer = 1 };
        AddChild(_layer);
        _dim = new ColorRect { Color = Colors.Transparent, MouseFilter = Control.MouseFilterEnum.Ignore };
        _dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _layer.AddChild(_dim);
        Root = new Control { Theme = UiTheme.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
        Root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _layer.AddChild(Root);
        Tooltips = new TooltipLayer();
        AddChild(Tooltips);
        UiServices.Portrait = key => _portraits.GetValueOrDefault(key);
        _ = Run();
    }

    async Task Run()
    {
        var states = new Dictionary<string, MethodInfo>();
        foreach (var m in typeof(UiLab).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            if (m.GetCustomAttribute<LabStateAttribute>() is { } a) states[a.Id] = m;
        var want = OS.GetEnvironment("DM_UI");
        if (want == "") want = "kit";
        if (want == "list") { GD.Print("states: " + string.Join(", ", states.Keys.OrderBy(k => k))); GetTree().Quit(); return; }
        var ids = want == "all" ? states.Keys.OrderBy(k => k).ToList() : want.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        bool hold = OS.GetEnvironment("DM_UI_HOLD") == "1";

        await Frames(3);
        try { await PreparePortraits(); } catch (Exception e) { GD.PushWarning("portraits unavailable: " + e.Message); }

        for (int i = 0; i < ids.Count; i++)
        {
            var id = ids[i];
            if (!states.TryGetValue(id, out var method)) { GD.PushWarning($"unknown UI lab state '{id}'"); continue; }
            Reset();
            _current = id; _shotTaken = false;
            try
            {
                if (method.Invoke(this, null) is Task t) await t;
                await Wait(0.9f);
                if (!_shotTaken) await Shot("ui-" + id);
            }
            catch (Exception e) { GD.PushError($"state '{id}' failed: {e}"); }
            if (hold && i == ids.Count - 1) return;
        }
        GetTree().Quit();
    }

    void Reset()
    {
        Tooltips.ShowFor(null);
        foreach (var c in Root.GetChildren()) { Root.RemoveChild(c); c.QueueFree(); }
        foreach (var c in Stage.GetChildren()) { Stage.RemoveChild(c); c.QueueFree(); }
        Dim(0);
        SetCamera(new Vector3(0, 10.5f, 11.5f), new Vector3(0, 0.6f, 0.5f));
    }

    // ── Helpers for states ─────────────────────────────────────────────────────────────────────────────────
    public async Task Wait(float seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    public async Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    /// <summary>Save the window to DM_OUT/<paramref name="name"/>.png.</summary>
    public async Task Shot(string name)
    {
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var path = _out.PathJoin(name + ".png");
        GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print($"screenshot saved: {path}");
        _shotTaken = true;
    }

    /// <summary>Darken the 3D backdrop behind the UI (0 = none).</summary>
    public void Dim(float alpha) => _dim.Color = UiTheme.Night0.A(alpha);

    public void SetCamera(Vector3 from, Vector3 lookAt)
    {
        Cam.Position = from;
        Cam.LookAt(lookAt);
    }

    /// <summary>Add a control to the lab root and return it.</summary>
    public T Add<T>(T control) where T : Control { Root.AddChild(control); return control; }

    public Texture2D? PortraitOf(string id) => _portraits.GetValueOrDefault(id);

    /// <summary>The humanoid look of a mock person: the archetype for the seed, with the mock's body and hair hints applied.</summary>
    public static ActorLook LookOf(MockActor a)
    {
        var look = Archetypes.FromSeed(a.Seed, a.Kind);
        if (a.Female) look = look with { Body = BodyType.Female, Beard = false };
        else look = look with { Body = BodyType.Male };
        if (a.Hair != "") look = look with { Hair = a.Hair };
        return look;
    }

    async Task PreparePortraits()
    {
        var studio = PortraitStudio.Get(this);
        foreach (var a in Mock.Cast)
        {
            var mood = a.Side switch { "party" => PortraitMood.Party, "hostile" => PortraitMood.Hostile, "friendly" => PortraitMood.Friendly, "mysterious" => PortraitMood.Mysterious, _ => PortraitMood.Neutral };
            try { _portraits[a.Id] = CreatureFactory.Has(a.Kind) ? await studio.RenderCreature(a.Kind, 256, mood) : await studio.Render(LookOf(a), 256, mood); }
            catch (Exception e) { GD.PushWarning($"portrait {a.Id}: {e.Message}"); }
        }
    }

    // ── Backdrop ───────────────────────────────────────────────────────────────────────────────────────────
    void BuildBackdrop()
    {
        var sky = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(0.03f, 0.045f, 0.09f), SkyHorizonColor = new Color(0.10f, 0.13f, 0.2f),
            GroundBottomColor = new Color(0.02f, 0.025f, 0.04f), GroundHorizonColor = new Color(0.10f, 0.13f, 0.2f), SunAngleMax = 0, SunCurve = 0.01f,
        };
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky, Sky = new Sky { SkyMaterial = sky },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky, AmbientLightEnergy = 1.1f,
            TonemapMode = Godot.Environment.ToneMapper.Aces, TonemapWhite = 6f,
            GlowEnabled = true, GlowIntensity = 0.8f, GlowBloom = 0.08f, GlowHdrThreshold = 1.2f,
            SsaoEnabled = true, SsaoRadius = 0.8f, SsaoIntensity = 2.4f,
            FogEnabled = true, FogLightColor = new Color(0.07f, 0.1f, 0.17f), FogDensity = 0.028f, FogSkyAffect = 0.6f,
        };
        AddChild(new WorldEnvironment { Environment = env });
        AddChild(new DirectionalLight3D { ShadowEnabled = true, LightEnergy = 0.9f, LightColor = new Color(0.62f, 0.72f, 1f), RotationDegrees = new Vector3(-52, 40, 0), DirectionalShadowMaxDistance = 45f, ShadowBlur = 1.5f });

        var floor = new StandardMaterial3D { AlbedoColor = new Color(0.34f, 0.37f, 0.42f), Roughness = 0.55f, Metallic = 0.05f };
        AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(90, 90) }, MaterialOverride = floor });
        var line = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.25f, 0.3f), Roughness = 0.9f };
        for (int i = -14; i <= 14; i++)
        {
            AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(60, 0.004f, 0.03f) }, MaterialOverride = line, Position = new Vector3(0, 0.002f, i * 2f) });
            AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.03f, 0.004f, 60) }, MaterialOverride = line, Position = new Vector3(i * 2f, 0.002f, 0) });
        }
        var timber = new StandardMaterial3D { AlbedoColor = new Color(0.25f, 0.17f, 0.11f), Roughness = 0.8f };
        var rng = new RandomNumberGenerator { Seed = 5 };
        // a barge-like hull line, crates and posts: enough silhouette for the HUD to sit over
        for (int i = 0; i < 9; i++)
        {
            float x = -16 + i * 4f;
            AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(3.6f, 1.4f + rng.Randf() * 0.5f, 2.2f) }, MaterialOverride = timber, Position = new Vector3(x, 0.7f, -7f - rng.Randf()) });
            AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.09f, BottomRadius = 0.11f, Height = 3.4f }, MaterialOverride = timber, Position = new Vector3(x + 1.6f, 1.7f, -5.4f) });
        }
        foreach (var (p, s) in new[] { (new Vector3(-6.5f, 0.5f, -1.5f), 1f), (new Vector3(-7.4f, 0.4f, -0.4f), 0.8f), (new Vector3(7.5f, 0.55f, 1.2f), 1.1f), (new Vector3(5.2f, 0.35f, -3.4f), 0.7f) })
            AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = Vector3.One * s }, MaterialOverride = timber, Position = p, RotationDegrees = new Vector3(0, rng.Randf() * 60, 0) });
        foreach (var p in new[] { new Vector3(-4.5f, 2.4f, -4.6f), new Vector3(3.5f, 2.4f, -4.6f), new Vector3(8.5f, 1.2f, 3.5f) })
        {
            AddChild(new OmniLight3D { Position = p, LightColor = new Color(1f, 0.62f, 0.28f), LightEnergy = 5.5f, OmniRange = 11f, ShadowEnabled = true });
            var flame = new StandardMaterial3D { EmissionEnabled = true, Emission = new Color(1f, 0.6f, 0.2f), EmissionEnergyMultiplier = 6f, AlbedoColor = new Color(1f, 0.7f, 0.3f) };
            AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.09f, Height = 0.22f }, MaterialOverride = flame, Position = p });
        }

        Cam = new Camera3D { Fov = 38, Far = 200 };
        AddChild(Cam);
        Stage = new Node3D { Name = "Stage" };
        AddChild(Stage);

        if (OS.GetEnvironment("DM_UI_NOACTORS") == "1") return;
        try
        {
            foreach (var (id, x, z, face) in new[]
            {
                ("pc.maren", 0, 0, 20f), ("npc:reedcutter", -1, 1, 40f), ("npc:drover", 1, 1, -10f),
                ("npc:census_taker", 0, -2, 180f), ("npc:barge_mother", -3, -2, 150f), ("npc:warden", 3, -1, 200f),
            })
            {
                var m = Mock.Actor(id);
                var a = new ActorView();
                AddChild(a);
                if (CreatureFactory.Has(m.Kind)) a.Configure(m.Kind, m.Name); else a.Configure(LookOf(m), m.Name);
                a.Position = new Vector3(x * 2f, 0, z * 2f);
                a.RotationDegrees = new Vector3(0, face, 0);
                Actors[id] = a;
            }
        }
        catch (Exception e) { GD.PushWarning("backdrop actors unavailable: " + e.Message); }
    }

    /// <summary>World position above a backdrop actor's head (for nameplates and bubbles); falls back to a point over the origin.</summary>
    public Vector3 HeadOf(string id) => Actors.TryGetValue(id, out var a) ? a.GlobalPosition + new Vector3(0, 2.15f, 0) : new Vector3(0, 2.15f, 0);
}
