using ZTX16;

namespace ZTX16Sound;

/// <summary>
/// Immediate controls: each call draws the control and reports what the mouse does to it. A control that was pressed
/// keeps the mouse until the button is released.
/// </summary>
public sealed class Ui
{
    public const int Layer = 0;
    public const string Font = "small";
    public const int Back = 1, Dark = 31, Panel = 2, Mid = 3, Soft = 4, Light = 5, Accent = 9, Blue = 19, Green = 14, Purple = 22, Cyan = 17;

    public int X, Y, Wheel;

    /// <summary>How far everything is drawn above its coordinates: a taller screen than 256 keeps the layout at the top.</summary>
    public int Lift;
    public bool Left, Right, LeftHit, RightHit, Shift, Ctrl;

    /// <summary>The mouse does nothing (a window is open above).</summary>
    public bool Blocked;

    /// <summary>The explanation of the control under the mouse.</summary>
    public string Tip = "";

    private int _held;
    private int _blink;
    private bool _commit;

    /// <summary>The number field being typed into (0: none) and its text.</summary>
    public int EditId;
    public string EditText = "";

    public bool Editing => EditId != 0;

    public void Begin()
    {
        X = Input.MouseX;
        Y = Input.MouseY - Lift;
        Wheel = Input.MouseWheel;
        Left = Input.IsMouseButtonDown(MouseButton.Left);
        Right = Input.IsMouseButtonDown(MouseButton.Right);
        LeftHit = Input.WasMouseButtonPressed(MouseButton.Left);
        RightHit = Input.WasMouseButtonPressed(MouseButton.Right);
        Shift = Input.IsKeyDown(Key.LeftShift) || Input.IsKeyDown(Key.RightShift);
        Ctrl = Input.IsKeyDown(Key.LeftControl) || Input.IsKeyDown(Key.RightControl);
        Tip = "";
        Blocked = false;
        if (!Left && !Right)
        {
            _held = 0;
        }

        _blink++;
        if (EditId != 0)
        {
            EditKeys();
        }
    }

    // Typing into a number field: digits, point, minus; Enter or a click elsewhere keeps it, Esc drops it.
    private void EditKeys()
    {
        string text = Input.GetText();
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (((c >= '0' && c <= '9') || c == '.' || c == ',' || c == '-') && EditText.Length < 9)
            {
                EditText = EditText + Strings.Sub(text, i, 1);
            }
        }

        if (Input.WasKeyTyped(Key.Backspace) && EditText.Length > 0)
        {
            EditText = Strings.Sub(EditText, 0, EditText.Length - 1);
        }

        if (Input.WasKeyPressed(Key.Escape))
        {
            EditId = 0;
        }
        else if (Input.WasKeyPressed(Key.Enter) || Input.WasKeyPressed(Key.KeypadEnter) || LeftHit)
        {
            _commit = true;
        }
    }

    /// <summary>True if the mouse is over the area and no other control holds it.</summary>
    public bool Over(int x, int y, int w, int h) => !Blocked && _held == 0 && Inside(x, y, w, h);

    public bool Inside(int x, int y, int w, int h) => X >= x && Y >= y && X < x + w && Y < y + h;

    /// <summary>A press on the area: the control with this id holds the mouse from now on.</summary>
    public bool Press(int id, int x, int y, int w, int h)
    {
        if (LeftHit && Over(x, y, w, h))
        {
            _held = id;
            return true;
        }

        return false;
    }

    public void Hold(int id) => _held = id;

    public bool Held(int id) => !Blocked && _held == id && (Left || Right);

    public bool AnyHeld => _held != 0;

    // ---- drawing ------------------------------------------------------------------------------------------

    public void Rect(int x, int y, int w, int h, int color)
    {
        if (w > 0 && h > 0)
        {
            Graphics.FillRect(Layer, x, y + Lift, w, h, color);
        }
    }

    public void Frame(int x, int y, int w, int h, int color)
    {
        Rect(x, y, w, 1, color);
        Rect(x, y + h - 1, w, 1, color);
        Rect(x, y, 1, h, color);
        Rect(x + w - 1, y, 1, h, color);
    }

    /// <summary>Text cut to a width (0 = whole).</summary>
    public void Label(string text, int x, int y, int color, int width = 0)
    {
        int room = width / 4;
        if (width > 0 && text.Length > room)
        {
            text = Strings.Sub(text, 0, Util.Max(0, room));
        }

        if (text.Length > 0)
        {
            Text.Draw(Layer, text, x, y + Lift, color, Font);
        }
    }

    public void Line(int x0, int y0, int x1, int y1, int color)
    {
        int dx = x1 - x0, dy = y1 - y0;
        int steps = Util.Max(dx < 0 ? -dx : dx, dy < 0 ? -dy : dy);
        for (int i = 0; i <= steps; i++)
        {
            int x = steps == 0 ? x0 : x0 + (dx * i / steps), y = steps == 0 ? y0 : y0 + (dy * i / steps);
            Graphics.FillRect(Layer, x, y + Lift, 1, 1, color);
        }
    }

    // ---- controls -----------------------------------------------------------------------------------------

    public bool Button(int x, int y, int w, string label, bool on, string tip = "")
    {
        bool over = Over(x, y, w, 9);
        if (over && tip.Length > 0)
        {
            Tip = tip;
        }

        Rect(x, y, w, 9, on ? Accent : over ? Soft : Mid);
        int tw = label.Length * 4;
        Label(label, x + Util.Max(1, (w - tw + 1) / 2), y + 1, on || over ? Back : Light, w - 1);
        return LeftHit && over;
    }

    /// <summary>A labelled slider with its value. With <paramref name="fine"/> the low end is spread out.</summary>
    public float Slider(int x, int y, int w, string label, float value, float min, float max, int decimals, bool fine = false, string tip = "")
    {
        int labelWidth = 44, valueWidth = 28, track = w - labelWidth - valueWidth, tx = x + labelWidth, vx = tx + track + 2;
        int id = (x * 1000) + y + 1;
        float before = value;

        // The number can be typed: click it, type, Enter (Esc cancels).
        if (EditId == id)
        {
            Rect(vx, y, valueWidth - 2, 8, Back);
            Label(EditText + ((_blink / 15) % 2 == 0 ? "_" : ""), vx + 1, y + 1, Accent, valueWidth - 2);
            if (_commit)
            {
                _commit = false;
                EditId = 0;
                float typed;
                if (ParseNumber(EditText, out typed))
                {
                    value = Util.ClampF(typed, min, max);
                }
            }
        }
        else if (LeftHit && Over(vx, y, valueWidth - 2, 8))
        {
            EditId = id;
            EditText = "";
            _commit = false;
            Input.GetText();
        }

        Press(id, tx - 2, y, track + 4, 8);
        if (Held(id) && Left)
        {
            float t = Util.ClampF((X - tx) / (float)(track - 3), 0f, 1f);
            value = min + ((max - min) * (fine ? t * t * t : t));
        }

        if (Over(x, y, w, 8))
        {
            Tip = tip.Length > 0 ? tip + ". RIGHT CLICK: TYPE A NUMBER" : "RIGHT CLICK: TYPE A NUMBER";
            if (Wheel != 0)
            {
                float unit = 1f;
                for (int i = 0; i < decimals; i++)
                {
                    unit /= 10f;
                }

                value = Util.ClampF(value + (Wheel * unit * (Shift ? 10f : 1f)), min, max);
            }

            // A right click opens the number for typing.
            if (RightHit && EditId != id)
            {
                EditId = id;
                EditText = "";
                _commit = false;
                Input.GetText();
            }
        }

        float p = (value - min) / (max - min);
        if (fine)
        {
            p = CubeRoot(p);
        }

        Label(label, x, y + 1, Soft, labelWidth);
        Rect(tx, y + 3, track, 1, Mid);
        Rect(tx + (int)(p * (track - 3)), y, 3, 8, Accent);
        if (EditId != id)
        {
            Label(Util.Number(value, decimals), vx + 1, y + 1, Light);
        }

        // The shown precision is the kept precision, so that what is seen is what is saved.
        if (value != before)
        {
            float scale = 1f;
            for (int i = 0; i < decimals; i++)
            {
                scale *= 10f;
            }

            value = Util.ClampF(Util.Round(value * scale) / scale, min, max);
        }

        return value;
    }

    /// <summary>
    /// A number cell: the wheel changes it by one step (Shift: ten), a right click sets 0, a click lets it be typed.
    /// Zero shows dimmed.
    /// </summary>
    public float Cell(int id, int x, int y, int w, float value, float min, float max, int decimals, string tip)
    {
        float before = value;
        bool over = Over(x, y, w, 9);
        if (EditId == id)
        {
            Rect(x, y, w, 9, Back);
            Frame(x, y, w, 9, Accent);
            Label(EditText + ((_blink / 15) % 2 == 0 ? "_" : ""), x + 2, y + 1, Accent, w - 2);
            if (_commit)
            {
                _commit = false;
                EditId = 0;
                float typed;
                if (ParseNumber(EditText, out typed))
                {
                    value = Util.ClampF(typed, min, max);
                }
            }

            return value;
        }

        if (over)
        {
            Tip = tip;
            float unit = 1f;
            for (int i = 0; i < decimals; i++)
            {
                unit /= 10f;
            }

            if (Wheel != 0)
            {
                value = Util.ClampF(value + (Wheel * unit * (Shift ? 10f : 1f)), min, max);
            }

            if (RightHit && min <= 0f)
            {
                value = 0f;
            }

            if (LeftHit)
            {
                EditId = id;
                EditText = "";
                _commit = false;
                Input.GetText();
            }
        }

        Rect(x, y, w, 9, over ? Mid : Dark);
        string text = Util.Number(value, decimals);
        Label(text, x + w - 2 - (text.Length * 4), y + 1, value == 0f ? Mid : Light);
        if (value != before)
        {
            float scale = 1f;
            for (int i = 0; i < decimals; i++)
            {
                scale *= 10f;
            }

            value = Util.ClampF(Util.Round(value * scale) / scale, min, max);
        }

        return value;
    }

    /// <summary>Opens a control's number for typing (a right click on it).</summary>
    public void StartEdit(int id)
    {
        EditId = id;
        EditText = "";
        _commit = false;
        Input.GetText();
    }

    /// <summary>
    /// While the control's number is being typed: draws the field at (x, y) and returns true with the typed value once
    /// Enter (or a click elsewhere) keeps it.
    /// </summary>
    public bool Typed(int id, int x, int y, int w, out float value)
    {
        value = 0f;
        if (EditId != id)
        {
            return false;
        }

        Rect(x, y, w, 9, Back);
        Frame(x, y, w, 9, Accent);
        Label(EditText + ((_blink / 15) % 2 == 0 ? "_" : ""), x + 2, y + 1, Accent, w - 2);
        if (!_commit)
        {
            return false;
        }

        _commit = false;
        EditId = 0;
        return ParseNumber(EditText, out value);
    }

    /// <summary>Reads a typed number: digits, one point, a leading minus.</summary>
    public static bool ParseNumber(string text, out float value)
    {
        value = 0f;
        bool negative = false, point = false, digits = false;
        float scale = 0.1f;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '-' && i == 0)
            {
                negative = true;
            }
            else if ((c == '.' || c == ',') && !point)
            {
                point = true;
            }
            else if (c >= '0' && c <= '9')
            {
                digits = true;
                int d = c - '0';
                if (point)
                {
                    value += d * scale;
                    scale /= 10f;
                }
                else
                {
                    value = (value * 10f) + d;
                }
            }
            else
            {
                return false;
            }
        }

        value = negative ? -value : value;
        return digits;
    }

    /// <summary>A transport button with a picture: 0 play, 1 pause, 2 stop, 3 record.</summary>
    public bool Icon(int x, int y, int w, int icon, bool on, string tip)
    {
        bool over = Over(x, y, w, 9);
        if (over)
        {
            Tip = tip;
        }

        int color = icon == 0 ? Green : icon == 1 ? 11 : icon == 2 ? 20 : icon == 4 ? 12 : 7;
        Rect(x, y, w, 9, on ? color : over ? Mid : Dark);
        int ink = on ? Back : color, cx = x + (w / 2);
        if (icon == 0)
        {
            for (int i = 0; i < 4; i++)
            {
                Rect(cx - 2 + i, y + 1 + i, 1, 7 - (i * 2), ink);
            }
        }
        else if (icon == 1)
        {
            Rect(cx - 3, y + 1, 2, 7, ink);
            Rect(cx + 1, y + 1, 2, 7, ink);
        }
        else if (icon == 2)
        {
            Rect(cx - 3, y + 1, 7, 7, ink);
        }
        else if (icon == 4)
        {
            // Back to the beginning: a bar and a triangle pointing left.
            Rect(cx - 3, y + 1, 1, 7, ink);
            for (int i = 0; i < 4; i++)
            {
                Rect(cx - 1 + i, y + 4 - i, 1, 1 + (i * 2), ink);
            }
        }
        else
        {
            Rect(cx - 2, y + 1, 5, 7, ink);
            Rect(cx - 3, y + 2, 7, 5, ink);
        }

        return LeftHit && over;
    }

    /// <summary>A vertical fader 0..1; a right click lets the number be typed.</summary>
    public float Fader(int id, int x, int y, int w, int h, float value, string tip)
    {
        Press(id, x, y, w, h);
        if (Held(id) && Left)
        {
            value = Util.ClampF((Y - y - 1) / (float)(h - 3), 0f, 1f);
        }

        if (Over(x, y, w, h))
        {
            Tip = tip;
            value = Util.ClampF(value + (Wheel * 0.05f), 0f, 1f);
            if (RightHit)
            {
                StartEdit(id);
            }
        }

        float typed;
        if (Typed(id, x - 4, y + h - 9, w + 8, out typed))
        {
            value = Util.ClampF(typed, 0f, 1f);
        }

        Rect(x + (w / 2), y, 1, h, Mid);
        Rect(x, y + (int)(value * (h - 3)), w, 3, Accent);
        return Util.Round(value * 100f) / 100f;
    }

    private static float CubeRoot(float v)
    {
        float lo = 0f, hi = 1f;
        for (int i = 0; i < 12; i++)
        {
            float mid = (lo + hi) / 2f;
            if (mid * mid * mid < v)
            {
                lo = mid;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }

    /// <summary>A number with - and + buttons. The wheel over it also changes it.</summary>
    public int Stepper(int x, int y, int w, string text, int value, int min, int max, string tip)
    {
        int step = Shift ? 10 : 1;
        if (Button(x, y, 7, "-", false, tip)) value -= step;
        if (Button(x + w - 7, y, 7, "+", false, tip)) value += step;
        Rect(x + 8, y, w - 16, 9, Dark);
        Label(text, x + 8 + Util.Max(1, (w - 16 - (text.Length * 4)) / 2), y + 1, Light, w - 16);
        if (Over(x, y, w, 9))
        {
            Tip = tip;
            value += Wheel * step;
        }

        return Util.Clamp(value, min, max);
    }

    public int VScroll(int id, int x, int y, int h, int value, int visible, int total)
    {
        int range = Util.Max(0, total - visible);
        int thumb = Util.Clamp(h * visible / Util.Max(1, total), 6, h);
        Press(id, x, y, 5, h);
        if (Held(id) && h > thumb)
        {
            value = (y + h - (thumb / 2) - Y) * range / (h - thumb);
        }

        value = Util.Clamp(value, 0, range);
        Rect(x, y, 5, h, Dark);
        int offset = range == 0 ? 0 : (h - thumb) * value / range;
        Rect(x + 1, y + h - thumb - offset, 3, thumb, range == 0 ? Panel : Mid);
        return value;
    }

    public int HScroll(int id, int x, int y, int w, int value, int visible, int total)
    {
        int range = Util.Max(0, total - visible);
        int thumb = Util.Clamp(w * visible / Util.Max(1, total), 6, w);
        Press(id, x, y, w, 4);
        if (Held(id) && w > thumb)
        {
            value = (X - x - (thumb / 2)) * range / (w - thumb);
        }

        value = Util.Clamp(value, 0, range);
        Rect(x, y, w, 4, Dark);
        int offset = range == 0 ? 0 : (w - thumb) * value / range;
        Rect(x + offset, y + 1, thumb, 2, range == 0 ? Panel : Mid);
        return value;
    }
}
