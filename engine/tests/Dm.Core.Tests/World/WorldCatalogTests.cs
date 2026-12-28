using Dm.Core.Common;
using Dm.Core.World;

namespace Dm.Core.Tests.World;

public class WorldCatalogTests
{
    private static WorldCatalog Cat => WorldTestKit.Catalog;

    [Fact]
    public void Default_catalog_loads_and_is_internally_consistent()
    {
        Assert.Empty(Cat.Validate());
        Assert.True(Cat.ObjectKinds.Count >= 120, $"only {Cat.ObjectKinds.Count} object kinds");
        Assert.True(Cat.ZonePurposes.Count >= 30);
        Assert.True(Cat.Features.Count >= 20);
        Assert.True(Cat.LocationKinds.Count >= 13);
    }

    [Theory]
    [InlineData("dungeon")] [InlineData("crypt")] [InlineData("cave")] [InlineData("mine")] [InlineData("ruin")] [InlineData("temple")]
    [InlineData("forest")] [InlineData("swamp")] [InlineData("road")] [InlineData("camp")] [InlineData("village")] [InlineData("interior")]
    [InlineData("sewer")] [InlineData("tavern")] [InlineData("house")] [InlineData("shop")] [InlineData("manor")] [InlineData("tower")]
    public void Required_location_kinds_exist_with_defaults(string kind)
    {
        var def = Cat.FindLocationKind(kind);
        Assert.NotNull(def);
        Assert.Contains(def!.Family, WorldCatalog.Families);
        Assert.NotEmpty(def.Theme);
        Assert.NotEmpty(def.DefaultZones);
        Assert.NotEmpty(def.SoundBed);
        Assert.Contains(def.BaseLight, new[] { "bright", "dim", "dark" });
    }

    [Theory]
    [InlineData("entrance")] [InlineData("hall")] [InlineData("corridor")] [InlineData("shrine")] [InlineData("cell_block")] [InlineData("storage")]
    [InlineData("boss_chamber")] [InlineData("barracks")] [InlineData("library")] [InlineData("crypt")] [InlineData("tavern_common_room")]
    [InlineData("kitchen")] [InlineData("bedroom")] [InlineData("smithy")] [InlineData("market")] [InlineData("clearing")] [InlineData("camp")]
    [InlineData("lair")] [InlineData("treasury")] [InlineData("study")] [InlineData("garden")] [InlineData("dock")] [InlineData("graveyard")]
    [InlineData("farmyard")] [InlineData("well_square")] [InlineData("guard_post")] [InlineData("armory")] [InlineData("laboratory")]
    [InlineData("throne_room")] [InlineData("cistern")]
    public void Required_zone_purposes_exist(string purpose)
    {
        var def = Cat.FindZonePurpose(purpose);
        Assert.NotNull(def);
        Assert.NotEmpty(def!.Props);
        Assert.True(def.MaxSize[0] >= def.MinSize[0] && def.MaxSize[1] >= def.MinSize[1]);
    }

    [Theory]
    [InlineData("door")] [InlineData("double_door")] [InlineData("portcullis")] [InlineData("secret_door")] [InlineData("chest")]
    [InlineData("barrel")] [InlineData("table")] [InlineData("bed")] [InlineData("bookshelf")] [InlineData("altar")] [InlineData("statue")]
    [InlineData("pillar")] [InlineData("brazier")] [InlineData("torch_wall")] [InlineData("campfire")] [InlineData("fireplace")]
    [InlineData("anvil")] [InlineData("forge")] [InlineData("well")] [InlineData("fountain")] [InlineData("market_stall")]
    [InlineData("sarcophagus")] [InlineData("stalagmite")] [InlineData("tree_oak")] [InlineData("tree_pine")] [InlineData("dead_tree")]
    [InlineData("fence")] [InlineData("tent")] [InlineData("lever")] [InlineData("pressure_plate")] [InlineData("trap_spikes")]
    [InlineData("throne")] [InlineData("bar_counter")] [InlineData("bridge")] [InlineData("stairs_down")] [InlineData("stairs_up")]
    [InlineData("ladder")] [InlineData("trapdoor")] [InlineData("portal_arch")] [InlineData("magic_circle")] [InlineData("window")]
    public void Required_object_kinds_exist(string kind)
    {
        var def = Cat.FindObjectKind(kind);
        Assert.NotNull(def);
        Assert.NotEmpty(def!.Name);
        Assert.NotEmpty(def.Description);
        Assert.NotEmpty(def.Verbs);
    }

    [Fact]
    public void Lookups_normalise_spaces_case_and_dashes()
    {
        Assert.Equal("boss_chamber", Cat.FindZonePurpose("Boss Chamber")!.Key);
        Assert.Equal("torch_wall", Cat.FindObjectKind("torch-wall")!.Key);
        Assert.Null(Cat.FindObjectKind("laser_turret"));
        Assert.Null(Cat.FindLocationKind(null));
    }

    [Fact]
    public void CreateObject_applies_catalog_defaults()
    {
        var torch = Cat.CreateObject("torch_wall", "o1", new GridPos(2, 3))!;
        Assert.Equal(20, torch.LightRadius);
        Assert.NotNull(torch.LightColor);
        Assert.True(torch.Flag("lit"));
        Assert.False(torch.BlocksMove);

        var chest = Cat.CreateObject("chest", "o2", new GridPos(1, 1))!;
        Assert.True(chest.BlocksMove);
        Assert.Equal(CoverLevel.Half, chest.Cover);
        Assert.Contains("container", chest.Tags);
        Assert.Equal("chest_common", chest.State["loot_table"]);
        Assert.Contains("open", chest.State["verbs"]);

        var door = Cat.CreateObject("door", "o3", new GridPos(0, 0))!;
        Assert.Contains("door", door.Tags);
        Assert.True(door.BlocksSight);
        Assert.Equal(CoverLevel.Total, door.Cover);
        Assert.Null(Cat.CreateObject("nope", "o4", default));
    }

    [Fact]
    public void Portcullis_blocks_movement_but_not_sight()
    {
        var def = Cat.FindObjectKind("portcullis")!;
        Assert.True(def.BlocksMove);
        Assert.False(def.BlocksSight);
        Assert.Equal(CoverLevel.ThreeQuarters, def.Cover);
    }

    [Fact]
    public void Prompt_listing_names_every_key_compactly()
    {
        string text = Cat.DescribeForPrompt();
        foreach (string k in Cat.LocationKinds.Keys) Assert.Contains(k + ":", text);
        foreach (string k in Cat.ZonePurposes.Keys) Assert.Contains(k, text);
        foreach (string k in Cat.Features.Keys) Assert.Contains(k, text);
        foreach (string k in Cat.ObjectKinds.Keys) Assert.Contains(k, text);
        Assert.True(text.Length < 16000, $"prompt listing is {text.Length} chars");
    }

    [Fact]
    public void Invalid_catalog_is_rejected_with_every_problem_listed()
    {
        const string json = """
        {
          "location_kinds": { "dungeon": { "family": "teleport", "theme": "x", "base_light": "dark", "default_zones": ["nowhere"] } },
          "zone_purposes": { "room": { "min_size": [4,4], "max_size": [6,6], "setting": "any", "props": [ { "kind": "ghost", "min": 0, "max": 1 } ] } },
          "features": {},
          "object_kinds": { "door": { "name": "door", "place": "sideways" } }
        }
        """;
        var e = Assert.Throws<InvalidDataException>(() => WorldCatalog.FromJson(json));
        Assert.Contains("unknown family 'teleport'", e.Message);
        Assert.Contains("unknown zone purpose 'nowhere'", e.Message);
        Assert.Contains("unknown prop 'ghost'", e.Message);
        Assert.Contains("unknown placement rule 'sideways'", e.Message);
        Assert.Contains("'torch_wall' is required", e.Message);
    }

    [Fact]
    public void Catalog_accepts_comments_and_trailing_commas()
    {
        string json = File.ReadAllText(WorldCatalog.FindDefaultPath()!);
        json = "// world pack\n" + json;
        Assert.Equal(Cat.ObjectKinds.Count, WorldCatalog.FromJson(json).ObjectKinds.Count);
    }

    [Fact]
    public void Light_sources_have_radius_and_colour()
    {
        foreach (var (key, def) in Cat.ObjectKinds)
        {
            if (!def.Tags.Contains("light")) continue;
            Assert.True(def.LightRadius >= 5, key);
            Assert.StartsWith("#", def.LightColor);
        }
    }

    [Fact]
    public void Every_feature_is_offered_by_some_location_kind()
    {
        foreach (string f in Cat.Features.Keys)
            Assert.Contains(Cat.LocationKinds.Values, k => k.Features.Contains(f));
    }
}
