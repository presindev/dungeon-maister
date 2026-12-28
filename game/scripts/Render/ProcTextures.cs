using System;
using System.Collections.Generic;
using Godot;

namespace DmGame.Render;

/// <summary>Procedurally generated textures shared by the level shaders. Built once per run, deterministic.</summary>
public static class ProcTextures
{
    private static ImageTexture? _noise, _waterNormal, _softDot, _softRing;
    private static readonly Dictionary<string, Texture2D> Cache = new();

    /// <summary>512² tileable RGBA noise: R = low fbm, G = cellular-ish fbm, B = mid fbm, A = fine fbm.</summary>
    public static ImageTexture Noise => _noise ??= BuildNoise();

    /// <summary>Tileable water ripple normal map (512²).</summary>
    public static ImageTexture WaterNormal => _waterNormal ??= BuildWaterNormal();

    /// <summary>Soft round sprite (white, alpha falloff) for embers, motes, glows.</summary>
    public static ImageTexture SoftDot => _softDot ??= BuildDot(false);
    public static ImageTexture SoftRing => _softRing ??= BuildDot(true);

    public static Texture2D Sprite(string name)
    {
        if (Cache.TryGetValue(name, out var t)) return t;
        t = GD.Load<Texture2D>($"res://assets/kits/fx/{name}.png");
        Cache[name] = t;
        return t;
    }

    private static byte[] Layer(FastNoiseLite.NoiseTypeEnum type, int seed, float freq, int octaves, int size)
    {
        var n = new FastNoiseLite
        {
            NoiseType = type, Seed = seed, Frequency = freq, FractalType = FastNoiseLite.FractalTypeEnum.Fbm,
            FractalOctaves = octaves, FractalGain = 0.5f, FractalLacunarity = 2f,
        };
        using var img = n.GetSeamlessImage(size, size, false, false, 0.25f, true);
        img.Convert(Image.Format.L8);
        return img.GetData();
    }

    private static ImageTexture BuildNoise()
    {
        const int S = 512;
        var r = Layer(FastNoiseLite.NoiseTypeEnum.Simplex, 11, 0.006f, 4, S);
        var g = Layer(FastNoiseLite.NoiseTypeEnum.Perlin, 23, 0.012f, 5, S);
        var b = Layer(FastNoiseLite.NoiseTypeEnum.Simplex, 37, 0.02f, 4, S);
        var a = Layer(FastNoiseLite.NoiseTypeEnum.Simplex, 53, 0.05f, 3, S);
        var data = new byte[S * S * 4];
        for (int i = 0; i < S * S; i++)
        {
            data[i * 4] = r[i]; data[i * 4 + 1] = g[i]; data[i * 4 + 2] = b[i]; data[i * 4 + 3] = a[i];
        }
        var img = Image.CreateFromData(S, S, false, Image.Format.Rgba8, data);
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    private static ImageTexture BuildWaterNormal()
    {
        const int S = 512;
        var h1 = Layer(FastNoiseLite.NoiseTypeEnum.Simplex, 71, 0.018f, 4, S);
        var h2 = Layer(FastNoiseLite.NoiseTypeEnum.Cellular, 5, 0.03f, 2, S);
        var data = new byte[S * S * 4];
        float H(int x, int y)
        {
            int i = ((y + S) % S) * S + ((x + S) % S);
            return h1[i] / 255f * 0.7f + h2[i] / 255f * 0.3f;
        }
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = (H(x + 1, y) - H(x - 1, y)) * 9f, dy = (H(x, y + 1) - H(x, y - 1)) * 9f;
                var n = new Vector3(-dx, -dy, 1f).Normalized();
                int i = (y * S + x) * 4;
                data[i] = (byte)(Mathf.Clamp(n.X * 0.5f + 0.5f, 0, 1) * 255);
                data[i + 1] = (byte)(Mathf.Clamp(n.Y * 0.5f + 0.5f, 0, 1) * 255);
                data[i + 2] = (byte)(Mathf.Clamp(n.Z * 0.5f + 0.5f, 0, 1) * 255);
                data[i + 3] = (byte)(H(x, y) * 255);
            }
        var img = Image.CreateFromData(S, S, false, Image.Format.Rgba8, data);
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    private static ImageTexture BuildDot(bool ring)
    {
        const int S = 64;
        var data = new byte[S * S * 4];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = (x + 0.5f) / S * 2 - 1, dy = (y + 0.5f) / S * 2 - 1;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = ring ? Mathf.Clamp(1 - Mathf.Abs(d - 0.7f) / 0.25f, 0, 1) : Mathf.Clamp(1 - d, 0, 1);
                a = a * a * (3 - 2 * a);
                if (!ring) a *= a;
                int i = (y * S + x) * 4;
                data[i] = data[i + 1] = data[i + 2] = 255;
                data[i + 3] = (byte)(a * 255);
            }
        var img = Image.CreateFromData(S, S, false, Image.Format.Rgba8, data);
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }
}
