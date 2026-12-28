using System;
using System.Collections.Generic;
using Godot;

namespace DmGame.Audio;

/// <summary>
/// Last-resort sound source: builds a small <see cref="AudioStreamWav"/> for an id that has no sample, so a
/// missing table entry is audible as a placeholder instead of silence. The shape is picked from keywords in
/// the id and the result is deterministic per id. Peaks stay at or below -6 dBFS.
/// </summary>
public static class ProcSynth
{
    public const int Rate = 22050;
    public const float PeakCeiling = 0.5f;   // -6 dBFS
    static readonly Dictionary<string, AudioStreamWav> _cache = new();

    public static void ClearCache() => _cache.Clear();

    public static AudioStreamWav For(string id)
    {
        if (_cache.TryGetValue(id, out var s)) return s;
        s = ToStream(Render(id), false);
        _cache[id] = s;
        return s;
    }

    /// <summary>Soft looping noise bed, used when an emitter or ambience file is missing.</summary>
    public static AudioStreamWav NoiseLoop(string id)
    {
        string key = "loop:" + id;
        if (_cache.TryGetValue(key, out var s)) return s;
        var rng = new Random(Hash(id));
        int n = Rate * 4;
        var x = new float[n];
        float lp = 0, cut = id.Contains("fire") || id.Contains("forge") ? 0.25f : 0.06f;
        for (int i = 0; i < n; i++)
        {
            lp += cut * ((float)rng.NextDouble() * 2f - 1f - lp);
            x[i] = lp * (0.7f + 0.3f * MathF.Sin(2 * MathF.PI * i / n * 3));
        }
        int xf = Rate / 4;   // close the loop
        for (int i = 0; i < xf; i++) { float t = i / (float)xf; x[i] = x[i] * t + x[n - xf + i] * (1 - t); }
        Array.Resize(ref x, n - xf);
        Normalise(x, 0.18f);
        s = ToStream(x, true);
        _cache[key] = s;
        return s;
    }

    /// <summary>Raw samples for an id (also used by the lab to check peaks).</summary>
    public static float[] Render(string id)
    {
        var rng = new Random(Hash(id));
        string k = id.ToLowerInvariant();
        float[] x;
        if (Has(k, "ui.", "click", "hover", "confirm", "cancel", "type", "tab")) x = Blip(rng, k);
        else if (Has(k, "footstep", "step")) x = Thud(rng, 0.09f, 160, 0.6f);
        else if (Has(k, "swing", "miss", "whoosh", "arrow.fly", "release", "bow", "thrown")) x = Whoosh(rng, 0.22f);
        else if (Has(k, "stinger", "level", "quest", "discovery", "victory")) x = Arp(rng, 4, 0.11f, true);
        else if (Has(k, "spell", "magic", "heal", "buff", "teleport", "potion")) x = Arp(rng, 3, 0.07f, !Has(k, "debuff", "necrotic", "fizzle"));
        else if (Has(k, "creature", "growl", "roar", "voice")) x = Growl(rng, 0.45f);
        else if (Has(k, "dice", "coin", "gem", "item", "key", "lock")) x = Clicks(rng, Has(k, "dice") ? 5 : 2);
        else if (Has(k, "door", "chest", "lever", "trap", "book")) x = Knock(rng);
        else if (Has(k, "hit", "impact", "block", "thud", "fall", "death", "parry", "crit", "heartbeat")) x = Thud(rng, 0.2f, 95, 0.35f);
        else x = Blip(rng, k);
        Normalise(x, PeakCeiling);
        return x;
    }

    static bool Has(string k, params string[] words)
    {
        foreach (var w in words) if (k.Contains(w)) return true;
        return false;
    }

    static float[] Blip(Random r, string k)
    {
        float dur = 0.07f, f0 = 660 + r.Next(0, 5) * 55, f1 = f0;
        if (k.Contains("cancel") || k.Contains("error")) f1 = f0 * 0.7f;
        else if (k.Contains("confirm")) f1 = f0 * 1.4f;
        else if (k.Contains("hover") || k.Contains("type")) { dur = 0.03f; f0 = f1 = 1200; }
        int n = (int)(dur * Rate); var x = new float[n]; float ph = 0;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n; ph += 2 * MathF.PI * Mathf.Lerp(f0, f1, t) / Rate;
            x[i] = MathF.Sin(ph) * MathF.Sin(MathF.PI * t);
        }
        return x;
    }

    static float[] Thud(Random r, float dur, float f, float noise)
    {
        int n = (int)(dur * Rate); var x = new float[n]; float ph = 0, lp = 0;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n; ph += 2 * MathF.PI * f * (1 - 0.5f * t) / Rate;
            lp += 0.2f * ((float)r.NextDouble() * 2 - 1 - lp);
            x[i] = (MathF.Sin(ph) + lp * noise * 2f) * MathF.Exp(-t * 6f) * MathF.Min(1f, i / 30f);
        }
        return x;
    }

    static float[] Whoosh(Random r, float dur)
    {
        int n = (int)(dur * Rate); var x = new float[n]; float lp = 0;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n; float c = 0.08f + 0.5f * MathF.Sin(MathF.PI * t);   // filter opens and closes with the gesture
            lp += c * ((float)r.NextDouble() * 2 - 1 - lp);
            x[i] = lp * MathF.Sin(MathF.PI * t);
        }
        return x;
    }

    static float[] Arp(Random r, int notes, float step, bool up)
    {
        float[] scale = { 1f, 1.25f, 1.5f, 2f, 2.5f };
        float baseF = 392 + r.Next(0, 4) * 49;
        int n = (int)((notes * step + 0.35f) * Rate); var x = new float[n];
        for (int k = 0; k < notes; k++)
        {
            float f = baseF * scale[up ? k : notes - 1 - k] * (up ? 1f : 0.5f);
            int s = (int)(k * step * Rate);
            for (int i = s; i < n; i++)
            {
                float t = (i - s) / (float)Rate;
                x[i] += MathF.Sin(2 * MathF.PI * f * t) * MathF.Exp(-t * 9f) * MathF.Min(1f, (i - s) / 40f);
            }
        }
        return x;
    }

    static float[] Growl(Random r, float dur)
    {
        int n = (int)(dur * Rate); var x = new float[n]; float ph = 0, lp = 0; float f = 70 + r.Next(0, 40);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n; ph += 2 * MathF.PI * f * (1 + 0.15f * MathF.Sin(2 * MathF.PI * 23 * t * dur)) / Rate;
            float saw = (ph / (2 * MathF.PI)) % 1f * 2 - 1;
            lp += 0.15f * (saw + 0.4f * ((float)r.NextDouble() * 2 - 1) - lp);
            x[i] = lp * MathF.Sin(MathF.PI * t);
        }
        return x;
    }

    static float[] Clicks(Random r, int count)
    {
        int n = (int)((0.06f * count + 0.1f) * Rate); var x = new float[n];
        for (int k = 0; k < count; k++)
        {
            int s = (int)((k * 0.06f + (float)r.NextDouble() * 0.02f) * Rate); float f = 2200 + r.Next(0, 1800);
            for (int i = s; i < Math.Min(n, s + Rate / 25); i++)
            {
                float t = (i - s) / (float)Rate;
                x[i] += MathF.Sin(2 * MathF.PI * f * t) * MathF.Exp(-t * 90f);
            }
        }
        return x;
    }

    static float[] Knock(Random r)
    {
        var a = Thud(r, 0.12f, 180, 0.5f); var b = Thud(r, 0.16f, 120, 0.3f);
        var x = new float[a.Length + b.Length + Rate / 12];
        a.CopyTo(x, 0); b.CopyTo(x, a.Length + Rate / 12);
        return x;
    }

    static void Normalise(float[] x, float peak)
    {
        float m = 1e-6f;
        foreach (var v in x) m = MathF.Max(m, MathF.Abs(v));
        float g = peak / m;
        int fade = Math.Min(x.Length / 2, Rate / 200);
        for (int i = 0; i < x.Length; i++) x[i] *= g;
        for (int i = 0; i < fade; i++) x[x.Length - 1 - i] *= i / (float)fade;
    }

    public static float Peak(float[] x)
    {
        float m = 0; foreach (var v in x) m = MathF.Max(m, MathF.Abs(v));
        return m;
    }

    static AudioStreamWav ToStream(float[] x, bool loop)
    {
        var data = new byte[x.Length * 2];
        for (int i = 0; i < x.Length; i++)
        {
            short v = (short)Math.Clamp((int)(x[i] * 32767f), short.MinValue, short.MaxValue);
            data[2 * i] = (byte)(v & 0xff); data[2 * i + 1] = (byte)((v >> 8) & 0xff);
        }
        var s = new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Stereo = false, Data = data };
        if (loop) { s.LoopMode = AudioStreamWav.LoopModeEnum.Forward; s.LoopBegin = 0; s.LoopEnd = x.Length; }
        return s;
    }

    /// <summary>Stable across runs (string.GetHashCode is not).</summary>
    public static int Hash(string s)
    {
        unchecked
        {
            uint h = 2166136261;
            foreach (char c in s) { h ^= c; h *= 16777619; }
            return (int)(h & 0x7fffffff);
        }
    }
}
