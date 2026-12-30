using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace DmGame.Actors.Vfx;

/// <summary>
/// Effect test bench. Env: DM_VFX=&lt;id&gt;|all captures four frames per effect into contact sheets
/// (docs/gallery/actors-vfx-N.png for "all"); DM_SHOT_DIR=&lt;dir&gt; also writes full frames there;
/// DM_VFX_CAM=close uses a low cinematic camera. Without DM_VFX it loops through every effect.
/// </summary>
public partial class VfxLab : Node3D
{
    private static readonly HashSet<string> SelfCast = new() { "bless", "shield_of_faith", "mage_armor", "level_up", "buff", "generic_cast", "thunderwave", "cure_wounds" };
    private MeshInstance3D _caster = null!, _target = null!;
    private Label _label = null!;
    private Camera3D _cam = null!;
    private Vector3 _camHome;
    private float _shake;

    public override void _Ready()
    {
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.02f, 0.025f, 0.035f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.35f, 0.4f, 0.5f),
                AmbientLightEnergy = 0.35f,
                TonemapMode = Godot.Environment.ToneMapper.Aces,
                TonemapWhite = 6f,
                GlowEnabled = true,
                GlowIntensity = 0.9f,
                GlowBloom = 0.05f,
                GlowHdrThreshold = 1.0f,
                GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive,
                SsaoEnabled = true,
            },
        });
        AddChild(new DirectionalLight3D { ShadowEnabled = true, RotationDegrees = new Vector3(-55, 35, 0), LightEnergy = 0.55f, LightColor = new Color(0.8f, 0.85f, 1f) });

        // Floor with a 2 m grid (one cell = 5 ft) for scale.
        var img = Image.CreateEmpty(64, 64, true, Image.Format.Rgb8);
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
                img.SetPixel(x, y, x < 1 || y < 1 ? new Color(0.2f, 0.2f, 0.22f) : new Color(0.11f, 0.115f, 0.125f));
        img.GenerateMipmaps();
        AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(60, 60) },
            MaterialOverride = new StandardMaterial3D { AlbedoTexture = ImageTexture.CreateFromImage(img), Uv1Scale = new Vector3(30, 30, 1), Roughness = 0.85f },
        });
        _caster = Dummy(new Vector3(-3, 0, 0), new Color(0.35f, 0.4f, 0.55f));
        _target = Dummy(new Vector3(3, 0, 0), new Color(0.55f, 0.38f, 0.35f));

        bool close = OS.GetEnvironment("DM_VFX_CAM") == "close";
        _cam = new Camera3D { Fov = 42f };
        AddChild(_cam);
        _cam.Position = close ? new Vector3(0.5f, 1.9f, 6.5f) : new Vector3(0, 6.5f, 10f);
        _cam.LookAt(close ? new Vector3(0, 1.1f, 0) : new Vector3(0, 0.6f, 0));
        _camHome = _cam.Position;

        var layer = new CanvasLayer();
        AddChild(layer);
        _label = new Label { Position = new Vector2(24, 16) };
        _label.AddThemeFontSizeOverride("font_size", 44);
        _label.AddThemeColorOverride("font_outline_color", Colors.Black);
        _label.AddThemeConstantOverride("outline_size", 10);
        layer.AddChild(_label);

        Run();
    }

    public override void _Process(double delta)
    {
        if (_shake > 0.001f)
        {
            _cam.Position = _camHome + new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(-1.0, 1.0), 0) * 0.12f * _shake;
            _shake = Mathf.Lerp(_shake, 0f, (float)delta * 7f);
        }
        else _cam.Position = _camHome;
    }

    private MeshInstance3D Dummy(Vector3 pos, Color c)
    {
        var d = new MeshInstance3D
        {
            Mesh = new CapsuleMesh { Radius = 0.3f, Height = 1.8f },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = c, Roughness = 0.6f },
        };
        var holder = new Node3D { Position = pos };
        AddChild(holder);
        holder.AddChild(d);
        d.Position = new Vector3(0, 0.9f, 0);
        return d;
    }

    private VfxParams ParamsFor(string id)
    {
        var a = ((Node3D)_caster.GetParent()).Position;
        var b = ((Node3D)_target.GetParent()).Position;
        var p = new VfxParams { Origin = a, Target = b, CameraShake = s => _shake = MathF.Max(_shake, s), Duration = 3.2f };
        if (SelfCast.Contains(id)) return p with { Target = a, Follow = (Node3D)_caster.GetParent() };
        if (id == "shield") return p with { Origin = b, Target = a, Follow = (Node3D)_caster.GetParent() };
        if (id == "melee_slash") return p with { Origin = b + new Vector3(-1.6f, 0, 0) };
        if (id is "hold_person" or "sleep" or "undead_dissolve" or "debuff") return p with { Follow = (Node3D)_target.GetParent() };
        if (id is "shapeshift" or "flaming_sphere" or "moonbeam" or "storm_cloud" or "spirit_pack") return p with { Target = new Vector3(0, 0, 0.5f), Origin = a };
        if (id is "lightning_strike" or "vines") return p;
        if (id == "spiritual_weapon") return p with { Target = new Vector3(0.5f, 0, 0.5f) };
        if (id == "fireball") return p with { Origin = new Vector3(-7, 0, 0), Target = new Vector3(3, 0, 0) };
        if (id == "misty_step") return p with { Target = new Vector3(2, 0, 1.5f) };
        return p;
    }

    private async Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async void Run()
    {
        try
        {
            var which = OS.GetEnvironment("DM_VFX");
            var shotDir = OS.GetEnvironment("DM_SHOT_DIR");
            var ids = which is "" or "all" ? VfxLibrary.EffectIds.ToList() : which.Split(',').Select(s => s.Trim()).ToList();
            bool capture = which != "";
            await Frames(20);
            if (!capture)
            {
                while (true)
                    foreach (var id in ids)
                    {
                        _label.Text = id;
                        var h = VfxLibrary.Play(this, id, ParamsFor(id));
                        await ToSignal(GetTree().CreateTimer(VfxLibrary.IsPersistent(id) ? 3.5 : 2.5), SceneTreeTimer.SignalName.Timeout);
                        h.Stop();
                    }
            }

            const int tw = 480, th = 270, cols = 4, rowsPerSheet = 6;
            var rows = new List<Image[]>();
            foreach (var id in ids)
            {
                // Warm-up pass so shader/pipeline compilation does not eat the first frames.
                var warm = VfxLibrary.Play(this, id, ParamsFor(id));
                await Frames(12);
                warm.Node?.QueueFree();
                await Frames(4);
                _shake = 0f;

                var p = ParamsFor(id);
                var h = VfxLibrary.Play(this, id, p);
                var fx = (VfxInstance)h.Node!;
                float impact = h.ImpactTime, life = fx.Life;
                float[] times =
                {
                    MathF.Max(0.05f, impact * 0.6f), impact + 0.07f, impact + 0.3f,
                    impact + 0.3f + MathF.Max(0.1f, (life - impact - 0.3f) * 0.45f),
                };
                var row = new Image[cols];
                for (int i = 0; i < cols; i++)
                {
                    while (GodotObject.IsInstanceValid(fx) && fx.Elapsed < times[i]) await Frames(1);
                    _label.Text = $"{id}  {times[i]:0.00}s";
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    var img = GetViewport().GetTexture().GetImage();
                    if (shotDir != "") img.SavePng($"{shotDir}/{id}-{i}.png");
                    img.Resize(tw, th, Image.Interpolation.Lanczos);
                    img.Convert(Image.Format.Rgb8);
                    row[i] = img;
                }
                rows.Add(row);
                h.Stop();
                await Frames(6);
                if (GodotObject.IsInstanceValid(fx)) fx.QueueFree();
                await Frames(3);
                GD.Print($"captured {id} impact={impact:0.00} life={life:0.00}");
            }

            var gallery = OS.GetEnvironment("DM_GALLERY_DIR");
            if (gallery == "") gallery = ProjectSettings.GlobalizePath("res://").TrimEnd('/') + "/../docs/gallery";
            var outDir = which == "all" ? gallery : shotDir;
            if (outDir != "")
            {
                for (int s = 0; s * rowsPerSheet < rows.Count; s++)
                {
                    var part = rows.Skip(s * rowsPerSheet).Take(rowsPerSheet).ToList();
                    var sheet = Image.CreateEmpty(tw * cols, th * part.Count, false, Image.Format.Rgb8);
                    for (int r = 0; r < part.Count; r++)
                        for (int cI = 0; cI < cols; cI++)
                            sheet.BlitRect(part[r][cI], new Rect2I(0, 0, tw, th), new Vector2I(cI * tw, r * th));
                    var path = which == "all" ? $"{outDir}/actors-vfx-{s + 1}.png" : $"{outDir}/sheet-{s + 1}.png";
                    sheet.SavePng(path);
                    GD.Print($"sheet saved: {path}");
                }
            }
        }
        catch (Exception e)
        {
            GD.PushError($"VfxLab: {e}");
        }
        GetTree().Quit();
    }
}
