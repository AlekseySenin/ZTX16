using ZTX16.Platform.Graphics;

namespace ZTX16.Platform.Authoring;

/// <summary>
/// The row of app buttons the host shows above every system app (HELP F1 … LEVEL F7): the active app is lit, a click
/// switches apps like the function key. It is drawn straight into the host's ARGB frame with the built-in 8×8 font,
/// so the apps themselves keep their whole screen.
/// </summary>
public static class AppBar
{
    /// <summary>Height of the bar in screen pixels.</summary>
    public const int Height = 12;

    /// <summary>The apps in function-key order (F1 … F7).</summary>
    public static readonly string[] Apps = { "help", "console", "code", "graphics", "sound", "font", "level" };

    /// <summary>Button labels, in the order of <see cref="Apps"/>.</summary>
    public static readonly string[] Labels = { "HELP", "CONSOLE", "CODE", "GRAPHICS", "SOUND", "FONT", "LEVEL" };

    /// <summary>What each app is, for the "not installed" note.</summary>
    public static readonly string[] Descriptions =
    {
        "help (API reference)", "Console", "code editor", "graphics editor", "sound editor", "font editor", "level editor",
    };

    private const int Gap = 2;
    private const int Padding = 4;
    private const uint Back = 0xFF101018;
    private const uint ButtonFill = 0xFF283048;
    private const uint Hover = 0xFF384868;
    private const uint Active = 0xFF2870C8;
    private const uint Missing = 0xFF1C2030;
    private const uint TextColour = 0xFFFFFFFF;
    private const uint DimText = 0xFF606878;
    private const uint Dot = 0xFFFFE060;

    private static int[]? _glyphs;

    /// <summary>Left edge and width of button <paramref name="index"/>.</summary>
    public static (int X, int Width) Button(int index)
    {
        int x = Gap;
        for (int i = 0; i < index; i++)
        {
            x += ButtonWidth(i) + Gap;
        }

        return (x, ButtonWidth(index));
    }

    /// <summary>The app under (x, y) in bar pixels (top-left origin), or null.</summary>
    public static string? HitTest(int x, int y)
    {
        if (y < 0 || y >= Height)
        {
            return null;
        }

        for (int i = 0; i < Apps.Length; i++)
        {
            (int left, int width) = Button(i);
            if (x >= left && x < left + width)
            {
                return Apps[i];
            }
        }

        return null;
    }

    /// <summary>
    /// Draws the bar into the first <see cref="Height"/> rows of <paramref name="argb"/> (<paramref name="width"/>
    /// pixels per row). <paramref name="installed"/> says which apps exist; (hoverX, hoverY) is the mouse in bar pixels.
    /// </summary>
    public static void Draw(Span<uint> argb, int width, string active, Func<string, bool> installed, int hoverX, int hoverY)
    {
        argb[..(width * Height)].Fill(Back);
        string? hover = HitTest(hoverX, hoverY);
        for (int i = 0; i < Apps.Length; i++)
        {
            (int x, int w) = Button(i);
            if (x + w > width)
            {
                break;
            }

            bool exists = installed(Apps[i]);
            bool on = Apps[i] == active;
            uint fill = on ? Active : !exists ? Missing : Apps[i] == hover ? Hover : ButtonFill;
            for (int y = 1; y < Height - 1; y++)
            {
                argb.Slice((y * width) + x, w).Fill(fill);
            }

            DrawText(argb, width, Labels[i], x + Padding, 2, exists ? TextColour : DimText);
            if (on)
            {
                // A radio dot under the active label.
                argb.Slice(((Height - 2) * width) + x + Padding, w - (2 * Padding)).Fill(Dot);
            }
        }
    }

    private static int ButtonWidth(int index) => (Labels[index].Length * 8) + (2 * Padding);

    private static void DrawText(Span<uint> argb, int width, string text, int x, int top, uint colour)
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
