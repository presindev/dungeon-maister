using Godot;

namespace DmGame;

/// <summary>Entry scene. Temporary smoke content until the real shell lands.</summary>
public partial class Boot : Node3D
{
    public override void _Ready()
    {
        var env = new WorldEnvironment { Environment = new Environment
        {
            BackgroundMode = Environment.BGMode.Color,
            BackgroundColor = new Color(0.05f, 0.06f, 0.09f),
            TonemapMode = Environment.ToneMapper.Aces,
            GlowEnabled = true,
            SsaoEnabled = true,
            VolumetricFogEnabled = true,
            VolumetricFogDensity = 0.03f,
        }};
        AddChild(env);
        var sun = new DirectionalLight3D { ShadowEnabled = true, RotationDegrees = new Vector3(-50, 30, 0), LightEnergy = 1.5f };
        AddChild(sun);
        var floor = new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(20, 20) } };
        AddChild(floor);
        var rng = new Dm.Core.Common.Rng(42);
        for (int i = 0; i < 12; i++)
        {
            var box = new MeshInstance3D { Mesh = new BoxMesh(), Position = new Vector3(rng.Range(-6, 6), 0.5f, rng.Range(-6, 6)) };
            box.MaterialOverride = new StandardMaterial3D { AlbedoColor = Color.FromHsv((float)rng.NextDouble(), 0.6f, 0.9f), Roughness = 0.4f };
            AddChild(box);
        }
        var cam = new Camera3D { Position = new Vector3(0, 9, 11) };
        AddChild(cam);
        cam.LookAt(Vector3.Zero);
        var shot = OS.GetEnvironment("DM_SCREENSHOT");
        if (shot != "") CaptureAndQuit(shot);
    }

    private async void CaptureAndQuit(string path)
    {
        for (int i = 0; i < 30; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print($"screenshot saved: {path}");
        GetTree().Quit();
    }
}
