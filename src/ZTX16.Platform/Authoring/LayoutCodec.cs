using ZTX16.Cartridge;

namespace ZTX16.Platform.Authoring;

/// <summary>
/// Keyboard layout resources for the editors as one flat integer array: per listed key its <see cref="Key"/> value
/// and four code points (plain, Shift, Right Alt, Right Alt + Shift; 0 for none).
/// </summary>
internal static class LayoutCodec
{
    public static int[]? Load(Workspace workspace, string path, out string error)
    {
        error = string.Empty;
        LayoutDefinition? layout = Parse(workspace, path, out error);
        if (layout is null)
        {
            return null;
        }

        var data = new List<int>();
        foreach (LayoutKey key in layout.Keys)
        {
            data.Add(key.Key);
            for (int level = 0; level < LayoutFormat.Levels; level++)
            {
                data.Add(key.Level(level));
            }
        }

        return [.. data];
    }

    public static LayoutDefinition? Parse(Workspace workspace, string path, out string error)
    {
        error = string.Empty;
        string? text = workspace.ReadText(path);
        if (text is null)
        {
            error = "cannot read the file";
            return null;
        }

        try
        {
            return LayoutFormat.ParseJson(text, path);
        }
        catch (ProjectException e)
        {
            error = e.Message;
            return null;
        }
    }

    /// <summary>Writes a <c>.layout</c> file (keys without any character are left out). Returns an error or "".</summary>
    public static string Save(Workspace workspace, string path, int[] data)
    {
        if (data.Length % (1 + LayoutFormat.Levels) != 0)
        {
            return "layout data must hold 5 values per key";
        }

        var keys = new List<LayoutKey>();
        for (int i = 0; i < data.Length; i += 1 + LayoutFormat.Levels)
        {
            if (data[i + 1] != 0 || data[i + 2] != 0 || data[i + 3] != 0 || data[i + 4] != 0)
            {
                keys.Add(new LayoutKey(data[i], data[i + 1], data[i + 2], data[i + 3], data[i + 4]));
            }
        }

        string json = LayoutFormat.FormatJson(new LayoutDefinition(keys));
        try
        {
            LayoutFormat.ParseJson(json, path); // the same checks the build makes
        }
        catch (ProjectException e)
        {
            return e.Message;
        }

        return workspace.WriteText(path, json);
    }
}
