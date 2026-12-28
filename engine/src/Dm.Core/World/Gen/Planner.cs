using Dm.Core.Common;

namespace Dm.Core.World.Gen;

/// <summary>Turns a sanitised spec into concrete zone requests with sizes that fit a map of suitable dimensions.</summary>
internal static class Planner
{
    public static readonly (int W, int H)[] Dims = { (24, 18), (36, 28), (52, 40), (64, 48), (80, 60), (96, 72) };

    private static readonly (string Feature, string Purpose)[] FeatureZones =
    {
        ("graveyard", "graveyard"),
        ("standing_stones", "standing_stones"),
        ("watchtower", "watchtower"),
        ("market_stalls", "market"),
        ("crop_fields", "farmyard"),
    };

    public static int SizeIndex(string size) => size switch { "small" => 0, "large" => 2, _ => 1 };

    /// <summary>Fills <see cref="GenContext.Requests"/> and returns the map dimensions to use.</summary>
    public static (int W, int H) Plan(GenContext ctx, int bump)
    {
        var rng = ctx.Rng;
        var spec = ctx.Spec;
        string family = ctx.Family;
        var requested = new List<(ZoneRequest R, int TargetW, int TargetH, int MinW, int MinH, int HardW, int HardH)>();

        foreach (var z in spec.Zones)
        {
            var purpose = ctx.Catalog.FindZonePurpose(z.Kind) ?? ctx.Catalog.ZonePurposes[WorldCatalog.FallbackZonePurpose];
            var r = new ZoneRequest
            {
                Id = z.Id, Name = z.Name, Description = z.Description, Purpose = purpose, Spec = z,
                Tags = new List<string>(z.Tags), Occupants = new List<string>(z.Occupants), Props = new List<string>(z.Props),
            };
            requested.Add(Sized(r, z.Size, rng));
        }

        if (family is "wilderness" or "village" or "ruin")
        {
            foreach (var (feature, purposeKey) in FeatureZones)
            {
                if (!ctx.HasFeature(feature) || !ctx.Catalog.ZonePurposes.TryGetValue(purposeKey, out var purpose)) continue;
                if (requested.Exists(q => q.R.Purpose.Key == purposeKey)) continue;
                int copies = feature == "crop_fields" && family == "village" ? 2 : 1;
                for (int k = 0; k < copies; k++)
                    requested.Add(Sized(Filler(ctx, purpose, $"feature_{feature}{(k > 0 ? "_" + (k + 1) : "")}"), feature == "watchtower" ? "small" : "medium", rng));
            }
        }
        if (family is "rooms" or "interior" && ctx.HasFeature("secret_room"))
        {
            var purpose = ctx.Catalog.FindZonePurpose(rng.Chance(0.5) ? "vault" : "storage") ?? ctx.Catalog.ZonePurposes[WorldCatalog.FallbackZonePurpose];
            var r = Filler(ctx, purpose, "feature_secret_room");
            r.Name = "Hidden " + r.Name;
            r.Tags.Add("secret");
            requested.Add(Sized(r, "small", rng));
        }

        int idx = Math.Min(Dims.Length - 1, SizeIndex(spec.Size) + bump);
        double scale = 0;
        bool fitted = false;
        int startIdx = idx;
        for (; idx < Dims.Length && !fitted; idx++)
        {
            double usable = Usable(family, Dims[idx]);
            foreach (double s in new[] { 1.0, 0.75, 0.5, 0.25, 0.0, -0.5, -1.0 })
            {
                double total = 0;
                foreach (var q in requested)
                    total += Footprint(family, Scaled(q.MinW, q.TargetW, q.HardW, s), Scaled(q.MinH, q.TargetH, q.HardH, s));
                if (total <= usable * 0.92)
                {
                    scale = s;
                    fitted = true;
                    break;
                }
            }
            if (fitted) break;
        }
        if (!fitted) idx = Dims.Length - 1;
        if (idx > startIdx) ctx.Report.Warn($"Map enlarged beyond '{spec.Size}' to fit {requested.Count} zones.");
        if (scale < 0.5 && family != "interior") ctx.Report.Warn("Some zones were shrunk to fit the map.");

        double used = 0;
        foreach (var q in requested)
        {
            q.R.W = Scaled(q.MinW, q.TargetW, q.HardW, scale);
            q.R.H = Scaled(q.MinH, q.TargetH, q.HardH, scale);
            used += Footprint(family, q.R.W, q.R.H);
            ctx.Requests.Add(q.R);
        }

        // Fillers: extra rooms/clearings/houses so the place feels whole.
        var dims = Dims[idx];
        if (family != "interior" && ctx.Kind.FillerZones.Count > 0)
        {
            double usable = Usable(family, dims);
            int target = FillerTarget(family, idx);
            int n = 1;
            int guard = 0;
            while (ctx.Requests.Count < target && guard++ < 60)
            {
                var purpose = ctx.Catalog.FindZonePurpose(rng.Pick(ctx.Kind.FillerZones));
                if (purpose == null) continue;
                var sized = Sized(Filler(ctx, purpose, $"auto_{n}"), rng.Chance(0.6) ? "small" : "medium", rng);
                double s = scale < 0.5 ? 0.5 : 1;
                int w = Lerp(sized.MinW, sized.TargetW, s), h = Lerp(sized.MinH, sized.TargetH, s);
                if (used + Footprint(family, w, h) > usable * 0.9) continue;
                sized.R.W = w;
                sized.R.H = h;
                used += Footprint(family, w, h);
                ctx.Requests.Add(sized.R);
                n++;
            }
        }

        int jw = dims.W + rng.Range(-2, 3), jh = dims.H + rng.Range(-2, 2);
        return (jw, jh);
    }

    private static ZoneRequest Filler(GenContext ctx, ZonePurposeDef purpose, string id)
    {
        string baseId = id;
        int n = 2;
        while (ctx.Spec.Zones.Exists(z => z.Id == id) || ctx.Requests.Exists(r => r.Id == id)) id = $"{baseId}_{n++}";
        return new ZoneRequest { Id = id, Name = Title(purpose.Key), Description = purpose.Description, Purpose = purpose, Filler = true };
    }

    public static string Title(string key)
    {
        var words = key.Split('_', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < words.Length; i++) words[i] = char.ToUpperInvariant(words[i][0]) + words[i][1..];
        return string.Join(' ', words);
    }

    private static (ZoneRequest R, int TargetW, int TargetH, int MinW, int MinH, int HardW, int HardH) Sized(ZoneRequest r, string size, Rng rng)
    {
        var p = r.Purpose;
        double t = size switch { "small" => 0.0, "large" => 1.0, _ => 0.5 };
        int minW = p.MinSize[0], minH = p.MinSize[1];
        int tw = Lerp(minW, p.MaxSize[0], t) + rng.Range(-1, 1), th = Lerp(minH, p.MaxSize[1], t) + rng.Range(-1, 1);
        tw = Math.Clamp(tw, minW, p.MaxSize[0]);
        th = Math.Clamp(th, minH, p.MaxSize[1]);
        if (rng.Chance(0.3)) (tw, th, minW, minH) = (th, tw, minH, minW); // rotate the footprint for variety
        // Below the catalog minimum only as a last resort before enlarging the map.
        int hardW = Math.Max(3, (int)Math.Ceiling(minW * 0.7)), hardH = Math.Max(3, (int)Math.Ceiling(minH * 0.7));
        // Room for the occupants the story puts here.
        int need = r.Occupants.Count * 3 + 6;
        while (minW * minH < need && (minW < 30 || minH < 30)) { if (minW <= minH) minW++; else minH++; }
        while (hardW * hardH < need && (hardW < 30 || hardH < 30)) { if (hardW <= hardH) hardW++; else hardH++; }
        tw = Math.Max(tw, minW);
        th = Math.Max(th, minH);
        return (r, tw, th, minW, minH, Math.Min(hardW, minW), Math.Min(hardH, minH));
    }

    private static int Lerp(int a, int b, double t) => (int)Math.Round(a + (b - a) * t);

    /// <summary>Scale 1..0 runs from the target size down to the catalog minimum; 0..-1 continues down to the hard minimum.</summary>
    private static int Scaled(int min, int target, int hard, double s) => s >= 0 ? Lerp(min, target, s) : Lerp(min, hard, -s);

    private static double Footprint(string family, int w, int h) => family switch
    {
        "cave" => (w + 3) * (h + 3),
        "village" => (w + 4) * (h + 4),
        "interior" => 0,
        "wilderness" => (w + 3) * (h + 3),
        _ => (w + 2) * (h + 2),
    };

    private static double Usable(string family, (int W, int H) d) => family switch
    {
        "cave" => (d.W - 4) * (d.H - 4) * 0.5,
        "wilderness" => (d.W - 8) * (d.H - 8) * 0.6,
        "village" => (d.W - 6) * (d.H - 6) * 0.7,
        "interior" => double.MaxValue,
        _ => (d.W - 3) * (d.H - 3) * 0.8,
    };

    private static int FillerTarget(string family, int idx)
    {
        int[] table = family switch
        {
            "cave" => new[] { 3, 5, 7, 9, 11, 13 },
            "wilderness" => new[] { 2, 3, 5, 6, 7, 8 },
            "village" => new[] { 5, 8, 12, 15, 18, 20 },
            "ruin" => new[] { 4, 6, 9, 12, 14, 16 },
            _ => new[] { 6, 11, 18, 22, 26, 30 },
        };
        return table[Math.Min(idx, table.Length - 1)];
    }
}
