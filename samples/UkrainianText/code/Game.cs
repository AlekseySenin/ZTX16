using ZTX16;

namespace UkrainianText;

/// <summary>
/// Sample cartridge: a typing pad in the "ukrainian" font. The project's "ukrainian" Layout is the alternative
/// keyboard layout (ЙЦУКЕН; Right Alt + U types ґ): Left Alt + Shift switches between it and the host's own layout.
/// Backspace erases, Enter starts a new line, Escape exits.
/// </summary>
public sealed class Game : ICartridge
{
    private const int Layer = 0;
    private const string Font = "ukrainian";
    private const int MaxLength = 400;

    private string text = "ҐАЗДА ЇЖАК ЄНОТ - ЩАСТЯ!" + (char)10 + "Широкі є ґанки, їжаче, щебет.";

    public void Initialize()
    {
        Graphics.UsePalette("default");
    }

    public void Tick()
    {
        if (Input.WasKeyPressed(Key.Escape))
        {
            Machine.Exit();
        }

        if (Input.WasKeyPressed(Key.Backspace) && text.Length > 0)
        {
            text = Strings.Sub(text, 0, text.Length - 1);
        }

        if (Input.WasKeyPressed(Key.Enter))
        {
            text = text + (char)10;
        }

        string typed = Input.GetText();
        if (typed.Length > 0 && text.Length + typed.Length <= MaxLength)
        {
            text = text + typed;
        }
    }

    public void Render()
    {
        Graphics.Fill(Layer, 1);
        Text.Draw(Layer, "УКРАЇНСЬКИЙ ШРИФТ", 8, 240, 11, Font);
        Text.Draw(Layer, Input.IsAlternativeLayout() ? "UA" : "EN", 352, 240, Input.IsAlternativeLayout() ? 14 : 4, "");
        Text.DrawBox(Layer, text + "_", 8, 24, 368, 200, 5, true, Font);
        Text.Draw(Layer, "L.ALT+SHIFT: UA/EN  R.ALT+U: Ґ", 8, 6, 4, Font);
    }
}
