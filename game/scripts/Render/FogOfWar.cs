using System.Collections.Generic;
using Dm.Core.Common;
using Dm.Core.World;
using Godot;
using DmGame.World;

namespace DmGame.Render;

/// <summary>
/// Fog of war as a screen-space pass over the 3D scene: unexplored ground is near black, explored-but-unseen
/// ground is dim and desaturated, visible ground is untouched. State lives in a W×H texture sampled in world XZ
/// with bilinear filtering and a noise-wobbled edge; changes fade in over <see cref="RevealSeconds"/>.
/// The node only draws: sight is computed by the engine (<c>Dm.Core.World.Sight</c>) and passed in.
/// NOTE: this hides pixels, not data. Do not rely on it to keep secrets from the client.
/// </summary>
public partial class FogOfWar : MeshInstance3D
{
    public float RevealSeconds { get; set; } = 0.45f;
    public bool Enabled { get => Visible; set => Visible = value; }

    private int _w, _h;
    private bool[] _explored = System.Array.Empty<bool>(), _visible = System.Array.Empty<bool>();
    private float[] _curE = System.Array.Empty<float>(), _curV = System.Array.Empty<float>();
    private byte[] _pixels = System.Array.Empty<byte>();
    private Image? _image; private ImageTexture? _tex;
    private ShaderMaterial _mat = null!;
    private bool _animating;
    private bool[] _backdrop = System.Array.Empty<bool>();

    public FogOfWar()
    {
        Name = "FogOfWar";
        Mesh = new QuadMesh { Size = new Vector2(2, 2), FlipFaces = false };
        _mat = new ShaderMaterial { Shader = MaterialLibrary.Shader("fog_of_war"), RenderPriority = 100 };
        _mat.SetShaderParameter("noise_tex", ProcTextures.Noise);
        MaterialOverride = _mat;
        CastShadow = ShadowCastingSetting.Off;
        ExtraCullMargin = 16384f;
        IgnoreOcclusionCulling = true;
        Layers = 1u << 3; // not in planar reflections
        GIMode = GIModeEnum.Disabled;
    }

    /// <summary>Binds to a level. Starts fully unexplored unless <paramref name="explored"/> (row-major) is given.</summary>
    public void Setup(LevelView level, bool[]? explored = null)
    {
        _w = level.Map.Width; _h = level.Map.Height;
        int n = _w * _h;
        _explored = new bool[n]; _visible = new bool[n]; _curE = new float[n]; _curV = new float[n]; _pixels = new byte[n * 2];
        if (explored != null && explored.Length == n) System.Array.Copy(explored, _explored, n);
        _backdrop = new bool[n];
        if (level.Family == "outdoor")
        {
            // The solid rim of an outdoor map (border thicket, cliffs) is the same backdrop as the cosmetic margin
            // beyond it, which is never fogged: leaving the rim black draws a dark outline round every clearing and
            // gap in the tree line. Flood in from the map edge through solid cells and keep those clear; open water too, which
            // runs on to the horizon.
            var map = level.Map;
            var stack = new Stack<int>();
            void Seed(int x, int y) { int i = y * _w + x; if (!_backdrop[i] && map.Tiles[i].Kind is TileKind.Wall or TileKind.Void or TileKind.ShallowWater or TileKind.DeepWater) { _backdrop[i] = true; stack.Push(i); } }
            for (int x = 0; x < _w; x++) { Seed(x, 0); Seed(x, _h - 1); }
            for (int y = 0; y < _h; y++) { Seed(0, y); Seed(_w - 1, y); }
            while (stack.Count > 0)
            {
                int c = stack.Pop(); int cx = c % _w, cy = c / _w;
                if (cx > 0) Seed(cx - 1, cy); if (cx < _w - 1) Seed(cx + 1, cy);
                if (cy > 0) Seed(cx, cy - 1); if (cy < _h - 1) Seed(cx, cy + 1);
            }
        }
        for (int i = 0; i < n; i++) { _curE[i] = _explored[i] || _backdrop[i] ? 1f : 0f; _curV[i] = _backdrop[i] ? 1f : 0f; }
        _image = Image.CreateEmpty(_w, _h, false, Image.Format.Rg8);
        _tex = ImageTexture.CreateFromImage(_image);
        _mat.SetShaderParameter("state_tex", _tex);
        _mat.SetShaderParameter("map_rect", new Vector4(0, 0, _w * LevelView.Cell, _h * LevelView.Cell));
        _mat.SetShaderParameter("outside", level.Family == "outdoor" ? 1f : 0f);
        // Under the sky what is out of sight lies in a haze of shade; under a roof it is dark.
        _mat.SetShaderParameter("remembered_light", level.Family != "outdoor" ? 0.36f : level.Map.Ambience.Weather == "fog" ? 0.9f : 0.6f);   // shade in a fog would be a dark hole in it
        _mat.SetShaderParameter("remembered_desat", level.Family == "outdoor" ? 0.5f : 0.75f);
        Upload();
    }

    /// <summary>Sets the fog state: everything in <paramref name="visible"/> is seen now; <paramref name="explored"/> (row-major, may be null to keep) is remembered.</summary>
    public void Update(bool[]? explored, IEnumerable<GridPos> visible)
    {
        if (explored != null && explored.Length == _explored.Length) System.Array.Copy(explored, _explored, explored.Length);
        System.Array.Clear(_visible);
        foreach (var c in visible)
        {
            if (c.X < 0 || c.Y < 0 || c.X >= _w || c.Y >= _h) continue;
            _visible[c.Y * _w + c.X] = true; _explored[c.Y * _w + c.X] = true;
        }
        _animating = true;
    }

    /// <summary>Marks every cell explored and visible (no fog).</summary>
    public void RevealAll()
    {
        for (int i = 0; i < _explored.Length; i++) { _explored[i] = true; _visible[i] = true; }
        _animating = true;
    }

    public bool IsCellVisible(GridPos c) => c.X >= 0 && c.Y >= 0 && c.X < _w && c.Y < _h && _visible[c.Y * _w + c.X];
    public bool IsCellExplored(GridPos c) => c.X >= 0 && c.Y >= 0 && c.X < _w && c.Y < _h && _explored[c.Y * _w + c.X];

    /// <summary>Skips the fade (after loading a save or for screenshots).</summary>
    public void SnapNow()
    {
        for (int i = 0; i < _curE.Length; i++) { _curE[i] = _explored[i] || _backdrop[i] ? 1f : 0f; _curV[i] = _visible[i] || _backdrop[i] ? 1f : 0f; }
        Upload(); _animating = false;
    }

    public override void _Process(double delta)
    {
        if (!_animating || _image == null) return;
        float step = (float)delta / Mathf.Max(RevealSeconds, 0.01f);
        bool moving = false;
        for (int i = 0; i < _curE.Length; i++)
        {
            float te = _explored[i] || _backdrop[i] ? 1f : 0f, tv = _visible[i] || _backdrop[i] ? 1f : 0f;
            if (_curE[i] != te) { _curE[i] = Mathf.MoveToward(_curE[i], te, step); moving = true; }
            if (_curV[i] != tv) { _curV[i] = Mathf.MoveToward(_curV[i], tv, step * 0.8f); moving = true; }
        }
        Upload();
        _animating = moving;
    }

    private void Upload()
    {
        if (_image == null || _tex == null) return;
        for (int i = 0; i < _curE.Length; i++) { _pixels[i * 2] = (byte)(_curE[i] * 255f); _pixels[i * 2 + 1] = (byte)(_curV[i] * 255f); }
        _image.SetData(_w, _h, false, Image.Format.Rg8, _pixels);
        _tex.Update(_image);
    }
}
