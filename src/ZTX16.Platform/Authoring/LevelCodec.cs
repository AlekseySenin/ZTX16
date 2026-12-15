using ZTX16.Cartridge;

namespace ZTX16.Platform.Authoring;

/// <summary>
/// Level resources for the level editor as one flat integer array plus a list of strings (names, IDs, sprites; given
/// to the app as one text, a line per string). Fractions (scale, rotation, pivot) are kept in thousandths.
/// </summary>
/// <remarks>
/// Layout: layer count, then per layer: name (string index), tilemap (string index or -1), width, height (screens of
/// the screen size), actor count, then per actor: ID (string index), x, y, flags (1 FlipX, 2 FlipY), scale X, scale Y,
/// rotation, pivot X, pivot Y (thousandths), visual (0 none, 1 tile, 2 tile region, 3 sprite), four visual values
/// (tile ID; or region tile x, tile y, width, height in tiles; or the sprite's string index), collider flag (0 none,
/// 1 a collider), collider x, y, width, height, groups (string index of the comma-separated names, or -1).
/// </remarks>
internal static class LevelCodec
{
    /// <summary>Values per actor in the flat array.</summary>
    public const int ActorValues = 21;

    public static int[]? Load(Workspace workspace, string path, out string strings, out string error)
    {
        strings = string.Empty;
        error = string.Empty;
        string? text = workspace.ReadText(path);
        if (text is null)
        {
            error = "cannot read the file";
            return null;
        }

        LevelDefinition level;
        try
        {
            level = LevelFormat.ParseJson(text, path);
        }
        catch (ProjectException e)
        {
            error = e.Message;
            return null;
        }

        var names = new List<string>();
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        var data = new List<int> { level.Layers.Length };
        foreach (LevelLayer layer in level.Layers)
        {
            data.AddRange([String(layer.Name), layer.Tilemap is null ? -1 : String(layer.Tilemap), layer.Width, layer.Height, layer.Actors.Length]);
            foreach (LevelActor actor in layer.Actors)
            {
                int[] visual = actor.Visual switch
                {
                    LevelVisual.Tile => [actor.TileId, 0, 0, 0],
                    LevelVisual.TileRegion => [actor.RegionX, actor.RegionY, actor.RegionWidth, actor.RegionHeight],
                    LevelVisual.Sprite => [String(actor.Sprite!), 0, 0, 0],
                    _ => [0, 0, 0, 0],
                };
                LevelCollider? c = actor.Collider;
                data.AddRange([
                    String(actor.Id), actor.X, actor.Y, (actor.FlipX ? 1 : 0) | (actor.FlipY ? 2 : 0),
                    Milli(actor.ScaleX), Milli(actor.ScaleY), Milli(actor.Rotation), Milli(actor.PivotX), Milli(actor.PivotY),
                    (int)actor.Visual, .. visual,
                    c is null ? 0 : 1, c?.X ?? 0, c?.Y ?? 0, c?.Width ?? 0, c?.Height ?? 0,
                    actor.Groups is null ? -1 : String(actor.Groups),
                ]);
            }
        }

        strings = string.Join('\n', names);
        return [.. data];

        int String(string value)
        {
            if (!index.TryGetValue(value, out int i))
            {
                i = names.Count;
                names.Add(value);
                index[value] = i;
            }

            return i;
        }
    }

    /// <summary>Writes a <c>.level</c> file from the flat array and its strings. Returns an error or "".</summary>
    public static string Save(Workspace workspace, string path, int[] data, string strings)
    {
        string[] names = strings.Length == 0 ? [] : strings.Split('\n');
        int p = 0;
        try
        {
            var layers = new LevelLayer[Count(Next())];
            for (int l = 0; l < layers.Length; l++)
            {
                string name = Str(Next());
                int tilemap = Next();
                int width = Next(), height = Next();
                var actors = new LevelActor[Count(Next())];
                for (int a = 0; a < actors.Length; a++)
                {
                    string id = Str(Next());
                    int x = Next(), y = Next(), flags = Next();
                    float sx = Unmilli(Next()), sy = Unmilli(Next()), rotation = Unmilli(Next()), px = Unmilli(Next()), py = Unmilli(Next());
                    var visual = (LevelVisual)Next();
                    int v0 = Next(), v1 = Next(), v2 = Next(), v3 = Next();
                    bool hasCollider = Next() != 0;
                    int cx = Next(), cy = Next(), cw = Next(), ch = Next();
                    int group = Next();
                    actors[a] = new LevelActor(id, x, y, (flags & 1) != 0, (flags & 2) != 0, sx, sy, rotation, px, py, visual,
                        TileId: visual == LevelVisual.Tile ? v0 : 0,
                        RegionX: visual == LevelVisual.TileRegion ? v0 : 0,
                        RegionY: visual == LevelVisual.TileRegion ? v1 : 0,
                        RegionWidth: visual == LevelVisual.TileRegion ? v2 : 0,
                        RegionHeight: visual == LevelVisual.TileRegion ? v3 : 0,
                        Sprite: visual == LevelVisual.Sprite ? Str(v0) : null,
                        Collider: hasCollider ? new LevelCollider(cx, cy, cw, ch) : null,
                        Groups: group < 0 ? null : Str(group));
                }

                layers[l] = new LevelLayer(name, tilemap < 0 ? null : Str(tilemap), width, height, actors);
            }

            if (p != data.Length)
            {
                return "level data has trailing values";
            }

            string json = LevelFormat.FormatJson(new LevelDefinition(layers));
            LevelFormat.ParseJson(json, path); // the same checks the build makes
            return workspace.WriteText(path, json);
        }
        catch (ProjectException e)
        {
            return e.Message;
        }

        int Next() => p < data.Length ? data[p++] : throw new ProjectException("level data is truncated");

        static int Count(int value) => value is >= 0 and <= 65535 ? value : throw new ProjectException("bad count in level data");

        string Str(int i) => (uint)i < (uint)names.Length ? names[i] : throw new ProjectException("bad string index in level data");
    }

    private static int Milli(float value) => (int)MathF.Round(value * 1000f);

    private static float Unmilli(int value) => value / 1000f;
}
