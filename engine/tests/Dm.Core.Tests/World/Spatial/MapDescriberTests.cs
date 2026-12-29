using Dm.Core.Common;
using Dm.Core.World;
using Dm.Core.World.Spatial;

namespace Dm.Core.Tests.World.Spatial;

public class MapDescriberTests
{
    private static GridPos P(int x, int y) => new(x, y);
    private static readonly GridPos Viewer = new(4, 4);

    /// <summary>A 9×9 guard room (zone 0) with an armoury strip on the east side (zone 1), viewer in the middle.</summary>
    private static LocationMap Room()
    {
        var map = AsciiMap.Open(9, 9);
        map.Name = "Old Watchtower";
        map.Kind = "ruin";
        map.Description = "A crumbling border tower.";
        map.Ambience = new Ambience { Outdoors = false, TimeOfDay = "night", Weather = "rain", BaseLight = "dark", Mood = "eerie" };
        map.Zones.Add(new Zone { Id = "z0", Name = "Guard Room", Kind = "room", Description = "Bunks line the walls." });
        map.Zones.Add(new Zone { Id = "z1", Name = "Armoury", Kind = "storage_room", Description = "Racks of rusted spears." });
        for (int y = 0; y < 9; y++)
            for (int x = 0; x < 9; x++)
                map.At(P(x, y)).Zone = (short)(x >= 7 ? 1 : 0);
        map.At(P(2, 6)).Kind = TileKind.ShallowWater;
        map.At(P(4, 7)).Flags |= TileFlags.Difficult;
        map.At(P(4, 8)).Flags |= TileFlags.Difficult;

        var door = AsciiMap.Door("door_north", P(4, 0));
        door.Name = "oak door";
        door.SetFlag("locked", true);
        map.Objects.Add(door);
        // Deliberately out of distance order to exercise sorting.
        map.Objects.Add(new MapObject { Id = "barrel_c", Kind = "barrel", Name = "barrel", Pos = P(7, 5), BlocksMove = true });
        map.Objects.Add(new MapObject { Id = "barrel_a", Kind = "barrel", Name = "barrel", Pos = P(6, 4), BlocksMove = true });
        map.Objects.Add(new MapObject { Id = "barrel_b", Kind = "barrel", Name = "barrel", Pos = P(7, 4), BlocksMove = true });
        map.Objects.Add(new MapObject { Id = "torch_1", Kind = "wall_torch", Pos = P(4, 3), LightRadius = 20 });
        var brazier = new MapObject { Id = "brazier_1", Kind = "brazier", Name = "iron brazier", Pos = P(0, 4), LightRadius = 20, BlocksMove = true };
        brazier.SetFlag("lit", false);
        map.Objects.Add(brazier);
        var chest = new MapObject { Id = "chest_1", Kind = "chest", Name = "chest", Pos = P(4, 6), BlocksMove = true, Tags = { "container" } };
        chest.SetFlag("open", true);
        chest.SetFlag("looted", true);
        chest.SetFlag("trapped", true);
        map.Objects.Add(chest);
        var lever = new MapObject { Id = "lever_1", Kind = "lever", Name = "secret lever", Pos = P(3, 3) };
        lever.SetFlag("hidden", true);
        map.Objects.Add(lever);
        map.Objects.Add(new MapObject { Id = "table_1", Kind = "table", Name = "table", Pos = P(1, 1), BlocksMove = true, Cover = CoverLevel.Half });
        map.Objects.Add(new MapObject { Id = "table_2", Kind = "table", Name = "table", Pos = P(7, 7), BlocksMove = true, Cover = CoverLevel.Half });
        // Clutter: four groups at increasing distance.
        map.Objects.Add(new MapObject { Id = "c1", Kind = "bone_pile", Pos = P(5, 4) });
        map.Objects.Add(new MapObject { Id = "c2", Kind = "rag", Name = "rag", Pos = P(4, 2), Tags = { "clutter" } });
        map.Objects.Add(new MapObject { Id = "c3", Kind = "shard", Name = "pottery shard", Pos = P(1, 4), Tags = { "decor" } });
        map.Objects.Add(new MapObject { Id = "c4", Kind = "pebble", Name = "pebble", Pos = P(0, 0) });
        map.Objects.Add(new MapObject { Id = "c5", Kind = "pebble", Name = "pebble", Pos = P(8, 0) });

        map.Exits.Add(new MapExit { Id = "exit_n", Label = "North gate", Kind = "gate", Cells = { P(4, 0) }, Locked = true });
        map.Exits.Add(new MapExit { Id = "exit_s", Label = "Cellar stairs", Kind = "stairs_down", Cells = { P(3, 8), P(4, 8) } });
        map.Exits.Add(new MapExit { Id = "exit_secret", Label = "Smuggler tunnel", Kind = "path", Cells = { P(0, 8) }, Hidden = true });
        return map;
    }

    private static string DescribeRoom(DescribeOptions? options = null)
    {
        var map = Room();
        return MapDescriber.Describe(map, Viewer, Sight.FieldOfView(map, Viewer, 60), options);
    }

    [Fact]
    public void A_landmark_is_named_however_far_it_stands()
    {
        var map = AsciiMap.Open(30, 5);
        for (int x = 2; x < 8; x++) map.Objects.Add(new MapObject { Id = "o" + x, Kind = "crate", Name = "crate " + (char)('a' + x), Pos = P(x, 1), BlocksMove = true });
        map.Objects.Add(new MapObject { Id = "b", Kind = "bridge", Name = "bridge", Pos = P(28, 2) });
        for (int x = 3; x < 6; x++) map.Objects.Add(new MapObject { Id = "f" + x, Kind = "flowers", Name = "wildflowers", Pos = P(x, 3) });
        var visible = new HashSet<GridPos>();
        for (int y = 0; y < 5; y++) for (int x = 0; x < 30; x++) visible.Add(P(x, y));
        string text = MapDescriber.Describe(map, P(0, 2), visible, new DescribeOptions { MaxObjectGroups = 2 });
        Assert.Contains("- a bridge 140 ft east", text);
        Assert.Contains("and 4 more objects farther away", text);
        Assert.Contains("3 wildflowers ", text);
    }

    [Fact]
    public void Header_NamesLocationAmbienceAndLight()
    {
        var text = DescribeRoom();
        var lines = text.Split('\n');
        Assert.Equal("Location: Old Watchtower (ruin) — A crumbling border tower.", lines[0]);
        Assert.Equal("Ambience: indoors, night, weather rain, mood eerie; light at viewer: bright", lines[1]); // next to the lit torch
        Assert.Equal("Viewer zone: Guard Room (room) — Bunks line the walls.", lines[2]);
        Assert.Equal("Other zones in view: Armoury (storage room, 15 ft east)", lines[3]);
    }

    [Fact]
    public void Objects_AreGroupedWithStateDirectionAndDistance()
    {
        var text = DescribeRoom();
        Assert.Contains("- a locked oak door 20 ft north", text);
        Assert.Contains("- 3 barrels 10–15 ft east", text);
        Assert.Contains("- a lit wall torch 5 ft north", text);
        Assert.Contains("- an unlit iron brazier 20 ft west", text);
        Assert.Contains("- an open looted chest 10 ft south", text);
        Assert.Contains("- 2 tables 15 ft, nearest northwest", text);
    }

    [Fact]
    public void HiddenThingsAndSecretStates_AreNotRevealed()
    {
        var text = DescribeRoom();
        Assert.DoesNotContain("lever", text);
        Assert.DoesNotContain("Smuggler", text);
        Assert.DoesNotContain("trap", text);
        Assert.DoesNotContain("hidden", text);
    }

    [Fact]
    public void Objects_AreOrderedByDistanceThenId()
    {
        var lines = DescribeRoom().Split('\n').Where(l => l.StartsWith("- ")).ToArray();
        Assert.Equal(new[]
        {
            "- a lit wall torch 5 ft north",
            "- 3 barrels 10–15 ft east",
            "- an open looted chest 10 ft south",
            "- 2 tables 15 ft, nearest northwest",
            "- an unlit iron brazier 20 ft west",
            "- a locked oak door 20 ft north",
        }, lines);
    }

    [Fact]
    public void Clutter_IsSummarisedOnOneLine_UpToTheCap()
    {
        var text = DescribeRoom();
        Assert.Contains("Clutter: a bone pile 5 ft east; a rag 10 ft north; a pottery shard 15 ft west; and 2 more", text);
        var all = DescribeRoom(new DescribeOptions { MaxClutterGroups = 10 });
        Assert.Contains("2 pebbles 20 ft, nearest northwest", all);
        Assert.DoesNotContain("Clutter:", DescribeRoom(new DescribeOptions { MaxClutterGroups = 0 }));
    }

    [Fact]
    public void ObjectCap_SummarisesTheRest()
    {
        var text = DescribeRoom(new DescribeOptions { MaxObjectGroups = 2 });
        var lines = text.Split('\n').Where(l => l.StartsWith("- ")).ToArray();
        Assert.Equal(3, lines.Length);
        Assert.Equal("- and 5 more objects farther away", lines[2]);
    }

    [Fact]
    public void ExitsAndTerrain_AreListed()
    {
        var text = DescribeRoom();
        Assert.Contains("Exits in view: North gate (gate, locked) 20 ft north; Cellar stairs (stairs down) 20 ft south", text);
        Assert.Contains("Terrain: shallow water 10 ft southwest (1 cell); difficult ground 15 ft south (2 cells)", text);
    }

    [Fact]
    public void OnlyVisibleThingsAreDescribed()
    {
        var map = Room();
        var near = Sight.FieldOfView(map, Viewer, 10);
        var text = MapDescriber.Describe(map, Viewer, near);
        Assert.Contains("a lit wall torch", text);
        Assert.Contains("a barrel 10 ft east", text);
        Assert.DoesNotContain("oak door", text);
        Assert.DoesNotContain("Armoury", text);
        Assert.Contains("Exits in view: none", text);
        Assert.DoesNotContain("difficult ground", text);

        var nothing = MapDescriber.Describe(AsciiMap.Open(3, 3), P(1, 1), new[] { P(1, 1) }, new DescribeOptions { IncludeLocation = false });
        Assert.Equal("Viewer zone: none (open ground)\nObjects in view: none\nExits in view: none", nothing);
    }

    [Fact]
    public void Output_IsCompactAndIndependentOfCellEnumerationOrder()
    {
        var map = Room();
        var fov = Sight.FieldOfView(map, Viewer, 60);
        var text = MapDescriber.Describe(map, Viewer, fov);
        Assert.True(text.Split('\n').Length <= 25);
        var reversed = fov.OrderByDescending(c => c.X).ThenBy(c => c.Y).ToList();
        Assert.Equal(text, MapDescriber.Describe(map, Viewer, reversed));
        Assert.Equal(text, MapDescriber.Describe(map, Viewer, fov, new DescribeOptions { Grid = MapGrid.Build(map) }));
    }

    [Fact]
    public void LightAtViewer_UsesCarriedLights()
    {
        var map = AsciiMap.Open(3, 3);
        map.Ambience.BaseLight = "dark";
        var cells = new[] { P(1, 1) };
        Assert.Contains("light at viewer: dark", MapDescriber.Describe(map, P(1, 1), cells));
        var lit = MapDescriber.Describe(map, P(1, 1), cells, new DescribeOptions { CarriedLights = new[] { (P(0, 0), 5) } });
        Assert.Contains("light at viewer: bright", lit);
    }
}
