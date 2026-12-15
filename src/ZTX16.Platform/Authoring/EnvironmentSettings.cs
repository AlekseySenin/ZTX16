using System.Text;

namespace ZTX16.Platform.Authoring;

/// <summary>
/// The environment settings the Settings app (F8) edits, kept as "key=value" lines in the workspace file
/// <see cref="Path"/>:
/// <list type="bullet">
/// <item><c>editorScreen</c>: screen size of the system apps (Console and editors), e.g. <c>384x256</c>; applies at the next start;</item>
/// <item><c>projectScreen</c>: screen size written into new projects, e.g. <c>256x256</c>;</item>
/// <item><c>order</c>: the system apps on F1 … F8, comma-separated;</item>
/// <item><c>defaultProject</c>: the project the code editor opens at start, e.g. <c>/PlatformerDemo</c>;</item>
/// <item><c>bigFont</c>: 1 for the big (8×8) text font in the code editor and help, 0 for the standard one.</item>
/// </list>
/// Unknown keys and bad values are ignored (the default stays).
/// </summary>
public sealed class EnvironmentSettings
{
    /// <summary>Workspace path of the settings file.</summary>
    public const string Path = "/.settings";

    /// <summary>The system apps in their default function-key order.</summary>
    public static readonly string[] DefaultOrder = { "help", "console", "code", "graphics", "sound", "font", "level", "settings" };

    /// <summary>Editor screen sizes offered (the editors are laid out for at least 384×256).</summary>
    public static readonly int[] EditorWidths = { 384, 416, 448, 480, 512 };

    /// <summary>Screen width of the system apps.</summary>
    public int EditorWidth { get; set; } = 384;

    /// <summary>Screen height of the system apps.</summary>
    public int EditorHeight { get; set; } = 256;

    /// <summary>Screen width of new projects.</summary>
    public int ProjectWidth { get; set; } = 384;

    /// <summary>Screen height of new projects.</summary>
    public int ProjectHeight { get; set; } = 256;

    /// <summary>App names on F1 … F8.</summary>
    public string[] Order { get; set; } = (string[])DefaultOrder.Clone();

    /// <summary>Workspace path of the project the code editor opens at start.</summary>
    public string DefaultProject { get; set; } = "/PlatformerDemo";

    /// <summary>Big (8x8) text font in the code editor and help.</summary>
    public bool BigFont { get; set; }

    /// <summary>Reads the settings file of <paramref name="workspace"/> (defaults where it is missing).</summary>
    public static EnvironmentSettings Load(Workspace workspace) => Parse(workspace.ReadText(Path) ?? string.Empty);

    /// <summary>Settings from the file's text.</summary>
    public static EnvironmentSettings Parse(string text)
    {
        var settings = new EnvironmentSettings();
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            int equals = line.IndexOf('=');
            if (equals <= 0)
            {
                continue;
            }

            string key = line[..equals].Trim();
            string value = line[(equals + 1)..].Trim();
            switch (key)
            {
                case "editorScreen" when Size(value, out int w, out int h) && Array.IndexOf(EditorWidths, w) >= 0 && h == 256:
                    settings.EditorWidth = w;
                    settings.EditorHeight = h;
                    break;
                case "projectScreen" when Size(value, out int w, out int h) && ZTX16.Cartridge.ScreenConfig.IsValid(w, h):
                    settings.ProjectWidth = w;
                    settings.ProjectHeight = h;
                    break;
                case "order":
                    string[] apps = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                    if (apps.Length == DefaultOrder.Length && apps.All(a => DefaultOrder.Contains(a)) && apps.Distinct().Count() == apps.Length)
                    {
                        settings.Order = apps;
                    }

                    break;
                case "defaultProject" when value.StartsWith('/'):
                    settings.DefaultProject = value;
                    break;
                case "bigFont":
                    settings.BigFont = value == "1";
                    break;
            }
        }

        return settings;
    }

    /// <summary>The settings as file text.</summary>
    public string Format()
    {
        var text = new StringBuilder();
        text.Append("editorScreen=").Append(EditorWidth).Append('x').Append(EditorHeight).Append('\n');
        text.Append("projectScreen=").Append(ProjectWidth).Append('x').Append(ProjectHeight).Append('\n');
        text.Append("order=").Append(string.Join(',', Order)).Append('\n');
        text.Append("defaultProject=").Append(DefaultProject).Append('\n');
        text.Append("bigFont=").Append(BigFont ? '1' : '0').Append('\n');
        return text.ToString();
    }

    /// <summary>The app on function key F<paramref name="number"/> (1 … 8), or null.</summary>
    public string? AppOnKey(int number) => number >= 1 && number <= Order.Length ? Order[number - 1] : null;

    private static bool Size(string value, out int width, out int height)
    {
        width = height = 0;
        int x = value.IndexOf('x');
        return x > 0 && int.TryParse(value[..x], out width) && int.TryParse(value[(x + 1)..], out height);
    }
}
