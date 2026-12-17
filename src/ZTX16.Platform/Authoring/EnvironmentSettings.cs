using System.Text;

namespace ZTX16.Platform.Authoring;

/// <summary>
/// The environment settings the Settings app (F8) edits, kept as "key=value" lines in the workspace file
/// <see cref="Path"/>:
/// <list type="bullet">
/// <item><c>screen</c>: one screen size for the system apps (Console and editors) and for new projects, one of
/// <see cref="ScreenSizes"/>, e.g. <c>512x288</c>;</item>
/// <item><c>order</c>: the system apps on F1 … F10, comma-separated;</item>
/// <item><c>defaultProject</c>: the project the code editor opens at start, e.g. <c>/PlatformerDemo</c>;</item>
/// <item><c>bigFont</c>: 1 for the big (8×8) text font in the code editor and help, 0 for the standard one.</item>
/// <item><c>tps</c>: ticks per second of the system apps, one of <see cref="TickRates"/>.</item>
/// </list>
/// Unknown keys and bad values are ignored (the default stays).
/// </summary>
public sealed class EnvironmentSettings
{
    /// <summary>Workspace path of the settings file.</summary>
    public const string Path = "/.settings";

    /// <summary>The system apps in their default function-key order.</summary>
    public static readonly string[] DefaultOrder = { "help", "console", "code", "graphics", "sound", "font", "level", "project", "settings", "ai" };

    /// <summary>
    /// The screen sizes offered: standard aspect ratios (4:3, 3:2, 16:10, 16:9, 2:1), each at least 384×256
    /// (what the editors are laid out for) and at most 512 per side.
    /// </summary>
    public static readonly (int Width, int Height)[] ScreenSizes =
    {
        (384, 288), (512, 384), (384, 256), (480, 320), (448, 280), (512, 320), (512, 288), (512, 256),
    };

    /// <summary>The tick rates offered for the system apps.</summary>
    public static readonly int[] TickRates = { 30, 50, 60, 75, 90, 120, 144 };

    /// <summary>Screen width of the system apps and of new projects.</summary>
    public int ScreenWidth { get; set; } = 384;

    /// <summary>Screen height of the system apps and of new projects.</summary>
    public int ScreenHeight { get; set; } = 256;

    /// <summary>App names on F1 … F9.</summary>
    public string[] Order { get; set; } = (string[])DefaultOrder.Clone();

    /// <summary>Workspace path of the project the code editor opens at start.</summary>
    public string DefaultProject { get; set; } = "/PlatformerDemo";

    /// <summary>Ticks per second of the system apps (Console and editors).</summary>
    public int Tps { get; set; } = 60;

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
                case "screen" when Size(value, out int w, out int h) && Array.IndexOf(ScreenSizes, (w, h)) >= 0:
                    settings.ScreenWidth = w;
                    settings.ScreenHeight = h;
                    break;
                case "order":
                    string[] apps = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                    // Known apps once each in the saved order, then the apps it does not name yet (added in a newer ZTX16).
                    string[] known = apps.Where(a => DefaultOrder.Contains(a)).Distinct().ToArray();
                    if (known.Length > 1)
                    {
                        settings.Order = [.. known, .. DefaultOrder.Where(a => !known.Contains(a))];
                    }

                    break;
                case "defaultProject" when value.StartsWith('/'):
                    settings.DefaultProject = value;
                    break;
                case "tps" when int.TryParse(value, out int tps) && Array.IndexOf(TickRates, tps) >= 0:
                    settings.Tps = tps;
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
        text.Append("screen=").Append(ScreenWidth).Append('x').Append(ScreenHeight).Append('\n');
        text.Append("order=").Append(string.Join(',', Order)).Append('\n');
        text.Append("defaultProject=").Append(DefaultProject).Append('\n');
        text.Append("bigFont=").Append(BigFont ? '1' : '0').Append('\n');
        text.Append("tps=").Append(Tps).Append('\n');
        return text.ToString();
    }

    /// <summary>The app on function key F<paramref name="number"/> (1 … 9), or null.</summary>
    public string? AppOnKey(int number) => number >= 1 && number <= Order.Length ? Order[number - 1] : null;

    private static bool Size(string value, out int width, out int height)
    {
        width = height = 0;
        int x = value.IndexOf('x');
        return x > 0 && int.TryParse(value[..x], out width) && int.TryParse(value[(x + 1)..], out height);
    }
}
