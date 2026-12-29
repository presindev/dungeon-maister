using Dm.Core.Common;
using Dm.Core.World;

namespace Dm.Core.Tests.World;

/// <summary>A story about "a grey bridge over a gorge" must get a gorge, and a bridge over it.</summary>
public class GorgeTests
{
    static LocationSpec Pass(string kind = "road") => new()
    {
        Id = "loc_pass", Name = "The snow gate", Kind = kind, Size = "medium",
        Description = "A steep road between cliffs, a larch gate hung on wet chains, and a grey bridge over a gorge breathing cold mist.",
        Features = { "bridge", "cliff", "boulders" },
        Zones =
        {
            new ZoneSpec { Id = "gate_yard", Name = "The windlass yard", Kind = "clearing", Size = "medium" },
            new ZoneSpec { Id = "gate_lodge", Name = "The bench lodge", Kind = "camp", Size = "small" },
            new ZoneSpec { Id = "bridge_head", Name = "The bridge head", Kind = "clearing", Size = "medium", Props = { "bridge", "woodpile" } },
        },
        Exits = { new ExitSpec { Id = "a", Label = "camp", Kind = "path" }, new ExitSpec { Id = "b", Label = "tower", Kind = "path" }, new ExitSpec { Id = "c", Label = "mine", Kind = "path" } },
    };

    static List<List<GridPos>> Decks(LocationMap m)
    {
        var seen = new HashSet<GridPos>(); var all = new List<List<GridPos>>();
        for (int y = 0; y < m.Height; y++)
            for (int x = 0; x < m.Width; x++)
            {
                var p = new GridPos(x, y);
                if (m.Tiles[p.Y * m.Width + p.X].Surface != Surface.Bridge || !seen.Add(p)) continue;
                var deck = new List<GridPos> { p };
                for (int i = 0; i < deck.Count; i++)
                    foreach (var d in GridPos.Orthogonal)
                        if (deck[i] + d is var q && q.X >= 0 && q.Y >= 0 && q.X < m.Width && q.Y < m.Height && m.Tiles[q.Y * m.Width + q.X].Surface == Surface.Bridge && seen.Add(q)) deck.Add(q);
                all.Add(deck);
            }
        return all;
    }

    [Fact]
    public void A_bridge_over_a_gorge_is_a_real_one_beside_the_bridge_head()
    {
        int near = 0, single = 0;
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var (map, report) = WorldTestKit.Gen(Pass(seed % 2 == 0 ? "road" : "forest"), seed);
            int chasm = 0;
            foreach (var t in map.Tiles) if (t.Kind == TileKind.Chasm) chasm++;
            Assert.True(chasm > 60, $"seed {seed}: only {chasm} chasm cells; {string.Join("; ", report.Warnings)}");
            var decks = Decks(map);
            Assert.NotEmpty(decks);
            if (decks.Count == 1) single++;
            foreach (var b in map.Objects.Where(o => o.Kind == "bridge")) Assert.Equal(Surface.Bridge, map.At(b.Pos).Surface);
            var head = map.Zones.Find(z => z.Id == "bridge_head")!;
            if (decks.Any(d => d.Count >= 6 && d.Min(p => p.DistanceTo(new GridPos(Math.Clamp(p.X, head.X, head.X + head.W - 1), Math.Clamp(p.Y, head.Y, head.Y + head.H - 1)))) <= 4)) near++;
        }
        Assert.True(near >= 36, $"near the bridge head: {near}/40");
        Assert.True(single >= 20, $"a single bridge: {single}/40");   // more only where the cut would leave ground out of reach
    }

    [Fact]
    public void A_guard_can_stand_in_two_places_but_a_named_person_only_in_one()
    {
        var spec = Pass();
        spec.Zones[0].Occupants.AddRange(new[] { "npc:elder", "guard", "guard" });
        spec.Zones[1].Occupants.AddRange(new[] { "guard", "npc:elder" });
        var (map, _) = WorldTestKit.Gen(spec, 7);
        Assert.Equal(new[] { "gate_lodge", "gate_yard" }, map.Spawns.Where(s => s.ReservedFor == "guard").Select(s => s.ZoneId!).Order());
        Assert.Equal("gate_yard", Assert.Single(map.Spawns, s => s.ReservedFor == "npc:elder").ZoneId);
    }

    [Fact]
    public void A_bridge_with_no_gorge_in_the_story_still_crosses_a_stream()
    {
        var spec = Pass(); spec.Description = "A country road over a brook."; 
        var (map, _) = WorldTestKit.Gen(spec, 5);
        Assert.DoesNotContain(map.Tiles, t => t.Kind == TileKind.Chasm);
        Assert.Contains(map.Tiles, t => t.Kind == TileKind.ShallowWater);
    }
}
