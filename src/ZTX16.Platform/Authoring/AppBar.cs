using ZTX16.Platform.Graphics;

namespace ZTX16.Platform.Authoring;

/// <summary>
/// The row of app buttons the host shows above every system app, in function-key order (F1 … F10, as set in the
/// settings): the active app is lit, a click switches apps like the function key. It is drawn straight into the
/// host's ARGB frame with the built-in 8×8 font, so the apps themselves keep their whole screen.
/// </summary>
public static class AppBar
{
    /// <summary>Height of the bar in screen pixels.</summary>
    public const int Height = 12;

    /// <summary>Every system app the bar knows, with its label and what it is (for the "not installed" note).</summary>
    public static readonly string[] Apps = { "help", "console", "code", "graphics", "sound", "font", "level", "project", "settings", "ai" };

    private static readonly string[] Labels = { "HELP", "CMD", "CODE", "GFX", "SOUND", "FONT", "LEVEL", "PROJ", "SYS", "AI" };

    private static readonly string[] Descriptions =
    {
        "help", "Console", "code editor", "graphics editor", "sound editor", "font editor", "level editor", "project settings", "system settings", "AI assistant (Claude Code)",
    };

    private const int Gap = 1;
    private const int Padding = 2;
    private const uint Back = 0xFF101018;
    private const uint ButtonFill = 0xFF283048;
    private const uint Hover = 0xFF384868;
    private const uint Active = 0xFF2870C8;
    private const uint Missing = 0xFF1C2030;
    private const uint TextColour = 0xFFFFFFFF;
    private const uint DimText = 0xFF606878;
    private const uint Dot = 0xFFFFE060;

    private static int[]? _glyphs;

    /// <summary>The bar label of an app.</summary>
    public static string Label(string app) => Array.IndexOf(Apps, app) is >= 0 and int i ? Labels[i] : app.ToUpperInvariant();

    /// <summary>What an app is, for messages.</summary>
    public static string Description(string app) => Array.IndexOf(Apps, app) is >= 0 and int i ? Descriptions[i] : app;

    /// <summary>Left edge and width of button <paramref name="index"/> of <paramref name="order"/>.</summary>
    public static (int X, int Width) Button(IReadOnlyList<string> order, int index)
    {
        int x = Gap;
        for (int i = 0; i < index; i++)
        {
            x += ButtonWidth(order[i]) + Gap;
        }

        return (x, ButtonWidth(order[index]));
    }

    /// <summary>The app under (x, y) in bar pixels (top-left origin), or null.</summary>
    public static string? HitTest(IReadOnlyList<string> order, int x, int y)
    {
        if (y < 0 || y >= Height)
        {
            return null;
        }

        for (int i = 0; i < order.Count; i++)
        {
            (int left, int width) = Button(order, i);
            if (x >= left && x < left + width)
            {
                return order[i];
            }
        }

        return null;
    }

    /// <summary>
    /// Draws the bar into the first <see cref="Height"/> rows of <paramref name="argb"/> (<paramref name="width"/>
    /// pixels per row). <paramref name="installed"/> says which apps exist; (hoverX, hoverY) is the mouse in bar pixels.
    /// </summary>
    public static void Draw(Span<uint> argb, int width, IReadOnlyList<string> order, string active, Func<string, bool> installed,
        int hoverX, int hoverY)
    {
        argb[..(width * Height)].Fill(Back);
        string? hover = HitTest(order, hoverX, hoverY);
        for (int i = 0; i < order.Count; i++)
        {
            (int x, int w) = Button(order, i);
            if (x + w > width)
            {
                break;
            }

            string app = order[i];
            bool exists = installed(app);
            bool on = app == active;
            uint fill = on ? Active : !exists ? Missing : app == hover ? Hover : ButtonFill;
            for (int y = 1; y < Height - 1; y++)
            {
                argb.Slice((y * width) + x, w).Fill(fill);
            }

            DrawText(argb, width, Label(app), x + Padding, 2, exists ? TextColour : DimText);
            if (on)
            {
                // A radio dot under the active label.
                argb.Slice(((Height - 2) * width) + x + Padding, w - (2 * Padding)).Fill(Dot);
            }
        }

        (int nx, int nw) = NewWindowButton(width);
        (int lastX, int lastW) = order.Count > 0 ? Button(order, order.Count - 1) : (0, 0);
        if (nx > lastX + lastW)
        {
            uint fill = IsNewWindow(width, hoverX, hoverY) ? Hover : ButtonFill;
            for (int y = 1; y < Height - 1; y++)
            {
                argb.Slice((y * width) + nx, nw).Fill(fill);
            }

            DrawText(argb, width, NewWindowLabel, nx + Padding, 2, TextColour);
        }
    }

    /// <summary>Label of the button at the right end of the bar that opens another ZTX16 window.</summary>
    public const string NewWindowLabel = "+";

    /// <summary>Left edge and width of the new-window button on a bar <paramref name="width"/> pixels wide.</summary>
    public static (int X, int Width) NewWindowButton(int width)
    {
        int w = (NewWindowLabel.Length * 8) + (2 * Padding);
        return (width - Gap - w, w);
    }

    /// <summary>True if (x, y) in bar pixels is on the new-window button.</summary>
    public static bool IsNewWindow(int width, int x, int y)
    {
        (int left, int w) = NewWindowButton(width);
        return y >= 0 && y < Height && x >= left && x < left + w;
    }

    private static int ButtonWidth(string app) => (Label(app).Length * 8) + (2 * Padding);

    internal static void DrawText(Span<uint> argb, int width, string text, int x, int top, uint colour)
    {
        _glyphs ??= SystemFont.Rows();
        for (int c = 0; c < text.Length; c++)
        {
            int code = text[c];
            if (code < 32 || code > 126)
            {
                continue;
            }

            for (int row = 0; row < 8; row++)
            {
                int bits = _glyphs[((code - 32) * 8) + row];
                for (int col = 0; col < 8; col++)
                {
                    int px = x + (c * 8) + col;
                    if ((bits & (1 << col)) != 0 && px < width)
                    {
                        argb[((top + row) * width) + px] = colour;
                    }
                }
            }
        }
    }
}
