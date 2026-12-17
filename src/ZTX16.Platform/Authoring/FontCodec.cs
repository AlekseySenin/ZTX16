using ZTX16.Cartridge;

namespace ZTX16.Platform.Authoring;

/// <summary>
/// Font resources for the font editor, exchanged as one flat integer array (the VM has no JSON):
/// glyph width, glyph height (tiles), line height (pixels), then 256 glyph tiles (-1: none), 256 advances, and the
/// 128 Unicode code points of the custom slots 128..255 (0: unmapped).
/// </summary>
internal static class FontCodec
{
    /// <summary>Length of the flat array.</summary>
    public const int Length = 3 + FontFormat.Codes + FontFormat.Codes + FontFormat.CustomSlots;

    public static int[]? Load(Workspace workspace, string path, out string tilemap, out string error)
    {
        tilemap = string.Empty;
        error = string.Empty;
        string? text = workspace.ReadText(path);
        if (text is null)
        {
            error = "cannot read the file";
            return null;
        }

        try
        {
            FontDefinition font = FontFormat.ParseJson(text, path);
            tilemap = font.Tilemap;
            int[] data = new int[Length];
            data[0] = font.GlyphWidth;
            data[1] = font.GlyphHeight;
            data[2] = font.LineHeight;
            font.GlyphTiles.CopyTo(data, 3);
            font.Advances.CopyTo(data, 3 + FontFormat.Codes);
            font.Unicode.CopyTo(data, 3 + (2 * FontFormat.Codes));
            return data;
        }
        catch (ProjectException e)
        {
            error = e.Message;
            return null;
        }
    }

    /// <summary>Writes a <c>.font</c> file. Returns an error message or "".</summary>
    public static string Save(Workspace workspace, string path, string tilemap, int[] data)
    {
        if (data.Length != Length)
        {
            return "font data must hold " + Length + " values";
        }

        var font = new FontDefinition(tilemap, data[0], data[1], data[2], data[3..(3 + FontFormat.Codes)],
            data[(3 + FontFormat.Codes)..(3 + (2 * FontFormat.Codes))])
        {
            Unicode = data[(3 + (2 * FontFormat.Codes))..],
            Fallback = KeptFallback(workspace, path),
        };

        string json = FontFormat.FormatJson(font);
        try
        {
            FontFormat.ParseJson(json, path); // the same checks the build makes
        }
        catch (ProjectException e)
        {
            return e.Message;
        }

        return workspace.WriteText(path, json);
    }

    // The editor does not edit the fallback chain: a font saved over an existing file keeps the file's fallback.
    private static string KeptFallback(Workspace workspace, string path)
    {
        string? old = workspace.ReadText(path);
        try
        {
            return old is null ? "" : FontFormat.ParseJson(old, path).Fallback;
        }
        catch (ProjectException)
        {
            return "";
        }
    }

    /// <summary>The built-in 8×8 glyphs of ASCII 32..126: 8 rows each, top row first, bit 0 the leftmost pixel.</summary>
    public static int[] SystemGlyphs() => Graphics.SystemFont.Rows();
}
