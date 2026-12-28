using Dm.Core.Common;
using Dm.Core.World;

namespace Dm.Core.Tests.World.Spatial;

/// <summary>
/// Builds a <see cref="LocationMap"/> from an ASCII picture for spatial tests.
/// <code>
/// #  wall                 .  floor                 (space) void
/// ~  shallow water        w  deep water            _  chasm
/// :  difficult floor      f  heavily obscured floor (fog)
/// D  closed door          L  locked door           O  open door       (blocks move + sight unless open; tag "door")
/// T  table: blocks move, half cover, see-through
/// P  portcullis: blocks move, three-quarters cover, see-through
/// *  lit torch (bright 20 ft, does not block)      o  unlit torch
/// @ and any other letter/digit: floor, position recorded in <see cref="Marks"/>
/// </code>
/// </summary>
public sealed class AsciiMap
{
    public LocationMap Map { get; }
    public Dictionary<char, GridPos> Marks { get; } = new();
    public GridPos this[char mark] => Marks[mark];

    public AsciiMap(params string[] rows)
    {
        int h = rows.Length, w = rows.Max(r => r.Length);
        Map = new LocationMap("test", w, h) { Name = "Test Map" };
        Map.Ambience.BaseLight = "bright";
        int n = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                char c = x < rows[y].Length ? rows[y][x] : ' ';
                var p = new GridPos(x, y);
                ref Tile t = ref Map.At(p);
                t.Kind = TileKind.Floor;
                switch (c)
                {
                    case ' ': t.Kind = TileKind.Void; break;
                    case '#': t.Kind = TileKind.Wall; break;
                    case '.': break;
                    case '~': t.Kind = TileKind.ShallowWater; break;
                    case 'w': t.Kind = TileKind.DeepWater; break;
                    case '_': t.Kind = TileKind.Chasm; break;
                    case ':': t.Flags |= TileFlags.Difficult; break;
                    case 'f': t.Flags |= TileFlags.HeavilyObscured; break;
                    case 'D': Map.Objects.Add(Door($"door{n++}", p)); break;
                    case 'L': { var d = Door($"door{n++}", p); d.SetFlag("locked", true); Map.Objects.Add(d); break; }
                    case 'O': { var d = Door($"door{n++}", p); d.SetFlag("open", true); Map.Objects.Add(d); break; }
                    case 'T': Map.Objects.Add(new MapObject { Id = $"table{n++}", Kind = "table", Name = "table", Pos = p, BlocksMove = true, Cover = CoverLevel.Half }); break;
                    case 'P': Map.Objects.Add(new MapObject { Id = $"portcullis{n++}", Kind = "portcullis", Name = "portcullis", Pos = p, BlocksMove = true, Cover = CoverLevel.ThreeQuarters }); break;
                    case '*': Map.Objects.Add(new MapObject { Id = $"torch{n++}", Kind = "torch", Name = "torch", Pos = p, LightRadius = 20 }); break;
                    case 'o': { var o = new MapObject { Id = $"torch{n++}", Kind = "torch", Name = "torch", Pos = p, LightRadius = 20 }; o.SetFlag("lit", false); Map.Objects.Add(o); break; }
                    default: Marks[c] = p; break;
                }
            }
    }

    public static MapObject Door(string id, GridPos p) => new()
    {
        Id = id, Kind = "door", Name = "door", Pos = p, BlocksMove = true, BlocksSight = true, Tags = { "door" },
    };

    /// <summary>A w×h map of plain floor.</summary>
    public static LocationMap Open(int w, int h) => new AsciiMap(Enumerable.Repeat(new string('.', w), h).ToArray()).Map;

    /// <summary>Random walls/terrain/objects for property tests; fully determined by the seed.</summary>
    public static LocationMap Random(ulong seed, int w, int h, int wallPercent = 25)
    {
        var rng = new Rng(seed);
        var rows = new string[h];
        for (int y = 0; y < h; y++)
        {
            var row = new char[w];
            for (int x = 0; x < w; x++)
            {
                int roll = rng.Next(100);
                row[x] = roll < wallPercent ? '#'
                    : roll < wallPercent + 6 ? ':'
                    : roll < wallPercent + 9 ? 'D'
                    : roll < wallPercent + 11 ? 'O'
                    : roll < wallPercent + 14 ? 'T'
                    : roll < wallPercent + 16 ? 'f'
                    : roll < wallPercent + 18 ? '~'
                    : '.';
            }
            rows[y] = new string(row);
        }
        return new AsciiMap(rows).Map;
    }
}
