using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dm.Core.World;

/// <summary>
/// Compact, deterministic, dependency-free packing used for map grids inside campaign snapshots.
/// A <c>Tile[]</c> is written as the JSON string <c>"t1:&lt;count&gt;:&lt;base64&gt;"</c>: seven byte planes
/// (kind, surface, flags, elevation, zone low byte, zone high byte, variant), each stored either raw or
/// run-length encoded (whichever is smaller). A <c>bool[]</c> is written as <c>"b1:&lt;count&gt;:&lt;base64&gt;"</c>:
/// bit-packed (LSB first) and then raw or run-length encoded. No general-purpose compressor is used so
/// the bytes are identical on every platform and runtime version.
/// </summary>
public static class TilePacking
{
    private const int Planes = 7;

    public static string PackTiles(ReadOnlySpan<Tile> tiles)
    {
        var buffer = new List<byte>(tiles.Length * 2);
        var plane = new byte[tiles.Length];
        for (int p = 0; p < Planes; p++)
        {
            for (int i = 0; i < tiles.Length; i++)
            {
                ref readonly Tile t = ref tiles[i];
                plane[i] = p switch
                {
                    0 => (byte)t.Kind,
                    1 => (byte)t.Surface,
                    2 => (byte)t.Flags,
                    3 => unchecked((byte)t.Elevation),
                    4 => unchecked((byte)(t.Zone & 0xff)),
                    5 => unchecked((byte)((t.Zone >> 8) & 0xff)),
                    _ => t.Variant,
                };
            }
            WritePlane(buffer, plane);
        }
        return $"t1:{tiles.Length}:{Convert.ToBase64String(buffer.ToArray())}";
    }

    public static Tile[] UnpackTiles(string text)
    {
        var (count, data) = SplitHeader(text, "t1");
        var tiles = new Tile[count];
        int offset = 0;
        var plane = new byte[count];
        for (int p = 0; p < Planes; p++)
        {
            ReadPlane(data, ref offset, plane);
            for (int i = 0; i < count; i++)
            {
                byte b = plane[i];
                switch (p)
                {
                    case 0: tiles[i].Kind = (TileKind)b; break;
                    case 1: tiles[i].Surface = (Surface)b; break;
                    case 2: tiles[i].Flags = (TileFlags)b; break;
                    case 3: tiles[i].Elevation = unchecked((sbyte)b); break;
                    case 4: tiles[i].Zone = b; break;
                    case 5: tiles[i].Zone = unchecked((short)((ushort)tiles[i].Zone | (b << 8))); break;
                    default: tiles[i].Variant = b; break;
                }
            }
        }
        return tiles;
    }

    public static string PackBools(ReadOnlySpan<bool> values)
    {
        var bits = new byte[(values.Length + 7) / 8];
        for (int i = 0; i < values.Length; i++)
            if (values[i]) bits[i >> 3] |= (byte)(1 << (i & 7));
        var buffer = new List<byte>(bits.Length + 8);
        WritePlane(buffer, bits);
        return $"b1:{values.Length}:{Convert.ToBase64String(buffer.ToArray())}";
    }

    public static bool[] UnpackBools(string text)
    {
        var (count, data) = SplitHeader(text, "b1");
        var bits = new byte[(count + 7) / 8];
        int offset = 0;
        ReadPlane(data, ref offset, bits);
        var values = new bool[count];
        for (int i = 0; i < count; i++) values[i] = (bits[i >> 3] & (1 << (i & 7))) != 0;
        return values;
    }

    private static (int Count, byte[] Data) SplitHeader(string text, string magic)
    {
        var parts = text.Split(':', 3);
        if (parts.Length != 3 || parts[0] != magic || !int.TryParse(parts[1], out int count) || count < 0 || count > 16_000_000)
            throw new JsonException($"Not a packed '{magic}' grid.");
        try
        {
            return (count, Convert.FromBase64String(parts[2]));
        }
        catch (FormatException e)
        {
            throw new JsonException($"Packed '{magic}' grid has invalid base64.", e);
        }
    }

    /// <summary>Plane layout: mode byte (0 raw, 1 RLE), then the bytes; RLE is (run length 1..255, value) pairs.</summary>
    private static void WritePlane(List<byte> output, byte[] plane)
    {
        var rle = new List<byte>();
        int i = 0;
        while (i < plane.Length && rle.Count < plane.Length)
        {
            byte v = plane[i];
            int run = 1;
            while (i + run < plane.Length && run < 255 && plane[i + run] == v) run++;
            rle.Add((byte)run);
            rle.Add(v);
            i += run;
        }
        if (i >= plane.Length && rle.Count < plane.Length)
        {
            output.Add(1);
            output.AddRange(rle);
        }
        else
        {
            output.Add(0);
            output.AddRange(plane);
        }
    }

    private static void ReadPlane(byte[] data, ref int offset, byte[] plane)
    {
        if (offset >= data.Length)
        {
            if (plane.Length == 0) return;
            throw new JsonException("Packed grid is truncated.");
        }
        byte mode = data[offset++];
        if (mode == 0)
        {
            if (offset + plane.Length > data.Length) throw new JsonException("Packed grid is truncated.");
            Array.Copy(data, offset, plane, 0, plane.Length);
            offset += plane.Length;
            return;
        }
        if (mode != 1) throw new JsonException("Packed grid has an unknown plane mode.");
        int written = 0;
        while (written < plane.Length)
        {
            if (offset + 2 > data.Length) throw new JsonException("Packed grid is truncated.");
            int run = data[offset++];
            byte v = data[offset++];
            if (run == 0 || written + run > plane.Length) throw new JsonException("Packed grid has a corrupt run.");
            for (int k = 0; k < run; k++) plane[written++] = v;
        }
    }
}

/// <summary>Writes <c>Tile[]</c> in the packed form of <see cref="TilePacking"/>; also reads a plain JSON array of tile objects.</summary>
public sealed class TileArrayJsonConverter : JsonConverter<Tile[]>
{
    public override Tile[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String) return TilePacking.UnpackTiles(reader.GetString() ?? "");
        if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("Expected a packed tile string or an array of tiles.");
        var list = new List<Tile>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            list.Add(JsonSerializer.Deserialize<Tile>(ref reader, options));
        return list.ToArray();
    }

    public override void Write(Utf8JsonWriter writer, Tile[] value, JsonSerializerOptions options) =>
        writer.WriteStringValue(TilePacking.PackTiles(value));
}

/// <summary>Writes <c>bool[]</c> bit-packed (see <see cref="TilePacking"/>); also reads a plain JSON array of booleans.</summary>
public sealed class PackedBoolArrayJsonConverter : JsonConverter<bool[]>
{
    public override bool[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String) return TilePacking.UnpackBools(reader.GetString() ?? "");
        if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("Expected a packed bool string or an array of booleans.");
        var list = new List<bool>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray) list.Add(reader.GetBoolean());
        return list.ToArray();
    }

    public override void Write(Utf8JsonWriter writer, bool[] value, JsonSerializerOptions options) =>
        writer.WriteStringValue(TilePacking.PackBools(value));
}
