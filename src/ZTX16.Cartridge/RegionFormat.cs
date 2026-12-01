using System.Text;
using System.Text.Json;

namespace ZTX16.Cartridge;

/// <summary>A Tile Region: a named rectangle of tiles in one tilemap.</summary>
/// <param name="Tilemap">Name of the Tilemap resource.</param>
/// <param name="X">Left column in tiles (0..63).</param>
/// <param name="Y">Bottom row in tiles (0..63, row 0 at the bottom).</param>
/// <param name="Width">Width in tiles.</param>
/// <param name="Height">Height in tiles.</param>
public sealed record RegionDefinition(string Tilemap, int X, int Y, int Width, int Height);

/// <summary>
/// Tile Region resources. Project side (<c>.region</c>): JSON
/// <c>{ "tilemap": "hero", "x": 0, "y": 2, "width": 4, "height": 2 }</c> in tiles, lower-left origin.
/// Cartridge side: tilemap name and u16 x, y, width, height.
/// </summary>
public static class RegionFormat
{
    /// <summary>Parses the project JSON.</summary>
    /// <exception cref="ProjectException">The JSON is invalid.</exception>
    public static RegionDefinition ParseJson(string json, string file)
    {
        var root = SpriteFormat.ParseObject(json, file);
        var region = new RegionDefinition(
            SpriteFormat.RequiredString(root, "tilemap", file),
            SpriteFormat.RequiredInt(root, "x", file),
            SpriteFormat.RequiredInt(root, "y", file),
            SpriteFormat.RequiredInt(root, "width", file),
            SpriteFormat.RequiredInt(root, "height", file));
        Validate(region, file);
        return region;
    }

    /// <summary>Formats project JSON.</summary>
    public static string FormatJson(RegionDefinition region) =>
        $"{{\n  \"tilemap\": {JsonSerializer.Serialize(region.Tilemap)},\n  \"x\": {region.X},\n  \"y\": {region.Y},\n" +
        $"  \"width\": {region.Width},\n  \"height\": {region.Height}\n}}\n";

    /// <summary>Encodes cartridge data.</summary>
    public static byte[] Encode(RegionDefinition region)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8);
        FormatHelpers.WriteName(writer, region.Tilemap);
        writer.Write((ushort)region.X);
        writer.Write((ushort)region.Y);
        writer.Write((ushort)region.Width);
        writer.Write((ushort)region.Height);
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>Decodes cartridge data.</summary>
    public static RegionDefinition Decode(ReadOnlySpan<byte> data, string name)
    {
        try
        {
            using var reader = new BinaryReader(new MemoryStream(data.ToArray()), Encoding.UTF8);
            var region = new RegionDefinition(FormatHelpers.ReadName(reader), reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadUInt16());
            Validate(region, $"Region '{name}'");
            return region;
        }
        catch (EndOfStreamException e)
        {
            throw new ProjectException($"Region '{name}' data is truncated.", e);
        }
    }

    private static void Validate(RegionDefinition region, string where)
    {
        if (region.X < 0 || region.Y < 0 || region.Width < 1 || region.Height < 1 || region.X + region.Width > TilemapFormat.Tiles || region.Y + region.Height > TilemapFormat.Tiles)
        {
            throw new ProjectException($"{where}: a region must lie inside the 64×64-tile tilemap and be at least 1×1 tile.");
        }
    }
}
