using System.Text.Json;
using Dm.Core.Common;
using Dm.Core.World;

namespace Dm.Core.Tests.World;

public class TilePackingTests
{
    private static Tile[] RandomTiles(int n, ulong seed)
    {
        var rng = new Rng(seed);
        var tiles = new Tile[n];
        for (int i = 0; i < n; i++)
        {
            tiles[i].Kind = (TileKind)rng.Next(6);
            tiles[i].Surface = (Surface)rng.Next(20);
            tiles[i].Flags = (TileFlags)rng.Next(32);
            tiles[i].Elevation = (sbyte)rng.Range(-128, 127);
            tiles[i].Zone = (short)rng.Range(-1, 400);
            tiles[i].Variant = (byte)rng.Next(256);
        }
        return tiles;
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(7)] [InlineData(255)] [InlineData(256)] [InlineData(2080)]
    public void Tiles_round_trip_exactly(int n)
    {
        var tiles = RandomTiles(n, (ulong)n + 1);
        var back = TilePacking.UnpackTiles(TilePacking.PackTiles(tiles));
        Assert.Equal(tiles.Length, back.Length);
        for (int i = 0; i < n; i++) Assert.Equal(tiles[i], back[i]);
    }

    [Fact]
    public void Uniform_tiles_pack_to_a_few_bytes()
    {
        var tiles = new Tile[52 * 40];
        for (int i = 0; i < tiles.Length; i++) { tiles[i].Kind = TileKind.Wall; tiles[i].Zone = -1; }
        string packed = TilePacking.PackTiles(tiles);
        Assert.True(packed.Length < 200, $"{packed.Length} chars");
        Assert.Equal(tiles, TilePacking.UnpackTiles(packed));
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(8)] [InlineData(9)] [InlineData(1000)]
    public void Bools_round_trip(int n)
    {
        var rng = new Rng((ulong)n + 5);
        var values = new bool[n];
        for (int i = 0; i < n; i++) values[i] = rng.Chance(0.3);
        Assert.Equal(values, TilePacking.UnpackBools(TilePacking.PackBools(values)));
    }

    [Fact]
    public void Unexplored_map_is_tiny_in_json()
    {
        Assert.True(TilePacking.PackBools(new bool[2080]).Length < 40);
    }

    [Theory]
    [InlineData("")] [InlineData("t1:5")] [InlineData("b1:4:AAAA")] [InlineData("t1:-1:AAAA")] [InlineData("t1:4:not base64!")] [InlineData("t1:9999:AQID")]
    public void Corrupt_tile_strings_throw_json_exceptions(string text)
    {
        Assert.Throws<JsonException>(() => TilePacking.UnpackTiles(text));
    }

    [Fact]
    public void Generated_map_round_trips_through_json_with_packed_grids()
    {
        var (map, _) = WorldTestKit.Gen(WorldTestKit.Spec("dungeon"), 42);
        map.Explored[5] = true;
        map.Explored[map.Explored.Length - 1] = true;
        string json = Json.Serialize(map);
        using (var doc = JsonDocument.Parse(json))
        {
            Assert.Equal(JsonValueKind.String, doc.RootElement.GetProperty("tiles").ValueKind);
            Assert.Equal(JsonValueKind.String, doc.RootElement.GetProperty("explored").ValueKind);
            Assert.StartsWith("t1:", doc.RootElement.GetProperty("tiles").GetString());
        }
        var back = Json.Deserialize<LocationMap>(json);
        Assert.Equal(json, Json.Serialize(back));
        Assert.Equal(map.Tiles, back.Tiles);
        Assert.Equal(map.Explored, back.Explored);
        Assert.Equal(map.Objects.Count, back.Objects.Count);
        Assert.Equal(map.Zones.Select(z => z.Id), back.Zones.Select(z => z.Id));
        Assert.Equal(map.Exits[0].Cells, back.Exits[0].Cells);
        Assert.Equal(map.Spawns.Select(s => s.Pos), back.Spawns.Select(s => s.Pos));
        Assert.Equal(map.Ambience.BaseLight, back.Ambience.BaseLight);
        Assert.Equal(map.CosmeticSeed, back.CosmeticSeed);
    }

    [Fact]
    public void Packed_tiles_are_much_smaller_than_an_object_array()
    {
        var (map, _) = WorldTestKit.Gen(WorldTestKit.Spec("forest", "large"), 7);
        string packed = TilePacking.PackTiles(map.Tiles);
        Assert.True(packed.Length < map.Tiles.Length * 4, $"{packed.Length} chars for {map.Tiles.Length} tiles");
    }

    [Fact]
    public void Plain_json_arrays_are_still_readable()
    {
        const string json = """
        { "id": "m", "width": 2, "height": 1,
          "tiles": [ { "kind": "floor", "surface": "grass", "zone": 0, "variant": 3 }, { "kind": "wall", "surface": "stone", "zone": -1 } ],
          "explored": [ true, false ] }
        """;
        var map = Json.Deserialize<LocationMap>(json);
        Assert.Equal(TileKind.Floor, map.Tiles[0].Kind);
        Assert.Equal(Surface.Grass, map.Tiles[0].Surface);
        Assert.Equal(TileKind.Wall, map.Tiles[1].Kind);
        Assert.Equal(new[] { true, false }, map.Explored);
    }
}
