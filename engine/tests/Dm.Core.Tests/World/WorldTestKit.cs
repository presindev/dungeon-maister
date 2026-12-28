using Dm.Core.Common;
using Dm.Core.World;
using Dm.Core.World.Gen;

namespace Dm.Core.Tests.World;

internal static class WorldTestKit
{
    public static readonly WorldCatalog Catalog = WorldCatalog.LoadDefault();

    public static readonly string[] AllKinds = Catalog.LocationKinds.Keys.ToArray();

    public static IEnumerable<object[]> KindData() => AllKinds.Select(k => new object[] { k });

    public static LocationSpec Spec(string kind, string size = "medium", params (string Id, string Kind)[] zones)
    {
        var spec = new LocationSpec { Id = $"loc_{kind}", Name = $"Test {kind}", Kind = kind, Size = size };
        foreach (var (id, zoneKind) in zones) spec.Zones.Add(new ZoneSpec { Id = id, Name = id, Kind = zoneKind });
        return spec;
    }

    public static (LocationMap Map, GenerationReport Report) Gen(LocationSpec spec, ulong seed)
    {
        var map = MapGenerator.Generate(spec, new Rng(seed), Catalog, out var report);
        return (map, report);
    }

    /// <summary>A varied but legal spec for a kind, derived from a seed (uses its own Rng so the generator stream is untouched).</summary>
    public static LocationSpec RandomSpec(string kind, string size, ulong seed)
    {
        var rng = new Rng(seed, 777);
        var def = Catalog.LocationKinds[kind];
        var spec = new LocationSpec
        {
            Id = $"{kind}_{seed}", Name = $"Random {kind}", Kind = kind, Size = size,
            TimeOfDay = rng.Pick(new[] { "day", "night", "dusk", "dawn" }),
            Weather = rng.Pick(new[] { "clear", "rain", "fog" }),
            Mood = rng.Pick(new[] { "neutral", "eerie", "abandoned", "festive" }),
        };
        int zones = rng.Range(0, size == "small" ? 3 : size == "medium" ? 5 : 7);
        int entity = 0;
        for (int i = 0; i < zones; i++)
        {
            var z = new ZoneSpec { Id = $"z{i}", Kind = rng.Pick(def.ZonePurposes), Size = rng.Pick(new[] { "small", "medium", "large" }) };
            int occupants = rng.Chance(0.5) ? rng.Range(1, 4) : 0;
            for (int o = 0; o < occupants; o++) z.Occupants.Add($"entity_{entity++}");
            int props = rng.Range(0, 2);
            var objectKeys = Catalog.ObjectKinds.Keys.ToList();
            for (int p = 0; p < props; p++) z.Props.Add(rng.Pick(objectKeys));
            if (i > 0 && rng.Chance(0.12)) z.Tags.Add(rng.Chance(0.5) ? "locked" : "secret");
            if (rng.Chance(0.1)) z.Tags.Add("dark");
            spec.Zones.Add(z);
        }
        int features = rng.Range(0, 3);
        for (int i = 0; i < features && def.Features.Count > 0; i++)
        {
            string f = rng.Pick(def.Features);
            if (!spec.Features.Contains(f)) spec.Features.Add(f);
        }
        int exits = rng.Range(0, 3);
        for (int i = 0; i < exits; i++)
        {
            var e = new ExitSpec
            {
                Id = $"x{i}",
                Kind = rng.Pick(new[] { "door", "path", "road", "stairs_down", "stairs_up", "gate", "cave_mouth", "ladder", "portal", "trapdoor" }),
                Side = rng.Pick(new[] { "n", "e", "s", "w", "" }),
                Locked = rng.Chance(0.1),
                Hidden = rng.Chance(0.05),
            };
            if (spec.Zones.Count > 0 && rng.Chance(0.3)) e.ZoneId = rng.Pick(spec.Zones).Id;
            spec.Exits.Add(e);
        }
        return spec;
    }

    public static bool IsWallLike(LocationMap map, GridPos p) => !map.InBounds(p) || map.Tiles[map.Index(p)].Kind is TileKind.Wall or TileKind.Void;

    public static int ZoneIndex(LocationMap map, string id) => map.Zones.FindIndex(z => z.Id == id);

    public static List<GridPos> ZoneCells(LocationMap map, string id)
    {
        int idx = ZoneIndex(map, id);
        var cells = new List<GridPos>();
        for (int i = 0; i < map.Tiles.Length; i++)
            if (map.Tiles[i].Zone == idx && map.Tiles[i].Walkable) cells.Add(new GridPos(i % map.Width, i / map.Width));
        return cells;
    }
}
