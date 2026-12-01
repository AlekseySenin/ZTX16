using System.Text.Json;
using System.Text.Json.Nodes;
using ZTX16.Cartridge;

namespace ZTX16.Platform.Authoring;

/// <summary>
/// Tile regions, sprites and animations for the graphics editor, exchanged as flat integer arrays (the VM has no
/// JSON). Layouts by file extension:
/// <list type="bullet">
/// <item><c>.region</c>: x, y, width, height (tiles).</item>
/// <item><c>.sprite</c>: width, height, tile IDs (bottom row first).</item>
/// <item><c>.anim</c>: width, height, base tile IDs (width × height), frame count, then per frame: duration, swap
/// count, (sprite tile index, tile ID) pairs.</item>
/// </list>
/// An animation file also keeps the editor's preview sprite (<c>tilemap</c>, <c>width</c>, <c>base</c>); the build
/// ignores those keys.
/// </summary>
internal static class AssetCodec
{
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
            string lower = path.ToLowerInvariant();
            if (lower.EndsWith(".region", StringComparison.Ordinal))
            {
                RegionDefinition region = RegionFormat.ParseJson(text, path);
                tilemap = region.Tilemap;
                return [region.X, region.Y, region.Width, region.Height];
            }

            if (lower.EndsWith(".sprite", StringComparison.Ordinal))
            {
                SpriteDefinition sprite = SpriteFormat.ParseJson(text, path);
                tilemap = sprite.Tilemap;
                return [sprite.Width, sprite.Height, .. sprite.Tiles];
            }

            if (lower.EndsWith(".anim", StringComparison.Ordinal))
            {
                return LoadAnimation(text, path, out tilemap);
            }

            error = "not a region, sprite or animation";
            return null;
        }
        catch (ProjectException e)
        {
            error = e.Message;
            return null;
        }
    }

    private static int[] LoadAnimation(string text, string path, out string tilemap)
    {
        AnimationDefinition animation = AnimationFormat.ParseJson(text, path);
        JsonObject? root = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject;
        tilemap = root?["tilemap"] is JsonValue t && t.TryGetValue(out string? name) ? name : string.Empty;
        int[] baseTiles = root?["base"] is JsonArray array
            ? array.Select(n => n is JsonValue v && v.TryGetValue(out int id) ? Math.Clamp(id, 0, TilemapFormat.TileCount - 1) : 0).ToArray()
            : [];
        int width = root?["width"] is JsonValue w && w.TryGetValue(out int value) ? value : 0;

        // Without the editor's preview sprite: one row as wide as the highest sprite tile index, frame 0 as base.
        if (baseTiles.Length == 0 || width < 1 || baseTiles.Length % width != 0)
        {
            int count = 1 + animation.Frames.SelectMany(f => f.SpriteTiles).DefaultIfEmpty(0).Max();
            baseTiles = new int[count];
            AnimationFrame first = animation.Frames[0];
            for (int i = 0; i < first.SpriteTiles.Length; i++)
            {
                baseTiles[first.SpriteTiles[i]] = first.TileIds[i];
            }

            width = Math.Min(count, SpriteFormat.MaxSide);
            if (count % width != 0)
            {
                Array.Resize(ref baseTiles, ((count / width) + 1) * width);
            }
        }

        var data = new List<int> { width, baseTiles.Length / width };
        data.AddRange(baseTiles);
        data.Add(animation.Frames.Length);
        foreach (AnimationFrame frame in animation.Frames)
        {
            data.Add(frame.Duration);
            data.Add(frame.SpriteTiles.Length);
            for (int i = 0; i < frame.SpriteTiles.Length; i++)
            {
                data.Add(frame.SpriteTiles[i]);
                data.Add(frame.TileIds[i]);
            }
        }

        return data.ToArray();
    }

    public static string SaveRegion(Workspace workspace, string path, string tilemap, int x, int y, int width, int height) =>
        Write(workspace, path, () => Checked(RegionFormat.FormatJson(new RegionDefinition(tilemap, x, y, width, height)), json => RegionFormat.ParseJson(json, path)));

    public static string SaveSprite(Workspace workspace, string path, string tilemap, int width, int[] tiles) =>
        Write(workspace, path, () => Checked(SpriteFormat.FormatJson(new SpriteDefinition(tilemap, Math.Max(width, 1), tiles)), json => SpriteFormat.ParseJson(json, path)));

    public static string SaveAnimation(Workspace workspace, string path, string tilemap, int width, int[] baseTiles, int[] frames) =>
        Write(workspace, path, () =>
        {
            var list = new List<AnimationFrame>();
            int p = 1;
            int count = frames.Length > 0 ? frames[0] : 0;
            for (int f = 0; f < count; f++)
            {
                int duration = frames[p++], swaps = frames[p++];
                int[] indices = new int[swaps], tiles = new int[swaps];
                for (int i = 0; i < swaps; i++)
                {
                    indices[i] = frames[p++];
                    tiles[i] = frames[p++];
                }

                list.Add(new AnimationFrame(duration, indices, tiles));
            }

            string json = AnimationFormat.FormatJson(new AnimationDefinition(list.ToArray()));
            string preview = $"{{\n  \"tilemap\": {JsonSerializer.Serialize(tilemap)},\n  \"width\": {width},\n  \"base\": [{string.Join(", ", baseTiles)}],\n";
            return Checked(preview + json[2..], text => AnimationFormat.ParseJson(text, path));
        });

    // The text, after checking that it parses back (the format's validation).
    private static string Checked(string json, Func<string, object> parse)
    {
        parse(json);
        return json;
    }

    private static string Write(Workspace workspace, string path, Func<string> format)
    {
        try
        {
            return workspace.WriteText(path, format());
        }
        catch (Exception e) when (e is ProjectException or IndexOutOfRangeException or ArgumentException)
        {
            return e is IndexOutOfRangeException ? "malformed animation data" : e.Message;
        }
    }
}
