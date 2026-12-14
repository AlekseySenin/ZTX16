using ZTX16.Cartridge;

namespace ZTX16.Platform.Input;

/// <summary>
/// The alternative keyboard layout and whether it is on. Left Alt + Shift switches between the host's own layout and
/// the alternative one. While it is on, typed text comes from the layout, key by key, instead of from the host: each
/// typing key gives the character of its level (plain, Shift, Right Alt, Right Alt + Shift); a plain or Shift level
/// the layout leaves empty types its US-QWERTY character, an empty Right Alt level types nothing. Key state (<see cref="Keyboard.IsDown"/> and friends) does not change: keys
/// are physical positions either way.
/// </summary>
/// <remarks>The system apps of the environment share one instance, so the switch stays as it was between them.</remarks>
public sealed class KeyboardLayout
{
    private const string UsPlain = "abcdefghijklmnopqrstuvwxyz1234567890";
    private const string UsShift = "ABCDEFGHIJKLMNOPQRSTUVWXYZ!@#$%^&*()";
    private const string PunctuationPlain = "-=[]\\;'`,./";
    private const string PunctuationShift = "_+{}|:\"~<>?";

    private readonly int[] _map = new int[Enum.GetValues<Key>().Length * LayoutFormat.Levels];

    /// <summary>The layout in use, or null (then Alt+Shift does nothing).</summary>
    public LayoutDefinition? Layout { get; private set; }

    /// <summary>True while the alternative layout types the text.</summary>
    public bool On { get; set; }

    /// <summary>True when a layout is set and switched on.</summary>
    public bool Active => On && Layout is not null;

    /// <summary>Uses a layout (null: none; the switch then goes off).</summary>
    public void Use(LayoutDefinition? layout)
    {
        Layout = layout;
        Array.Clear(_map);
        if (layout is null)
        {
            On = false;
            return;
        }

        foreach (LayoutKey key in layout.Keys)
        {
            for (int level = 0; level < LayoutFormat.Levels; level++)
            {
                _map[(key.Key * LayoutFormat.Levels) + level] = key.Level(level);
            }
        }
    }

    /// <summary>The text a key press types with the alternative layout ("" for none).</summary>
    internal string Type(Key key, bool shift, bool rightAlt)
    {
        if (key == Key.Space)
        {
            return " ";
        }

        if (!LayoutFormat.IsTypingKey(key))
        {
            return string.Empty;
        }

        int level = (shift ? 1 : 0) + (rightAlt ? 2 : 0);
        int point = _map[((int)key * LayoutFormat.Levels) + level];
        if (point == 0 && !rightAlt)
        {
            point = Us(key, shift);
        }

        return point == 0 ? string.Empty : char.ConvertFromUtf32(point);
    }

    private static int Us(Key key, bool shift)
    {
        if (key is >= Key.A and <= Key.Digit0)
        {
            return (shift ? UsShift : UsPlain)[key - Key.A];
        }

        return (shift ? PunctuationShift : PunctuationPlain)[key - Key.Minus];
    }
}
