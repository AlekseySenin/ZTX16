using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Sound;

/// <summary>Number and path helpers.</summary>
public static class Util
{
    private static readonly string[] NoteNames = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

    public static int Min(int a, int b) => a < b ? a : b;

    public static int Max(int a, int b) => a > b ? a : b;

    public static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;

    public static float ClampF(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;

    public static int Round(float v) => v >= 0f ? (int)(v + 0.5f) : -(int)(0.5f - v);

    public static int FloorDiv(int a, int b) => a >= 0 ? a / b : -(((-a) + b - 1) / b);

    public static int Fix(float v) => Round(v * Sounds.Scale);

    public static float Unfix(int v) => v / Sounds.Scale;

    public static bool Near(float a, float b)
    {
        float d = a - b;
        return d < 0.0002f && d > -0.0002f;
    }

    /// <summary>A number with the given count of decimals.</summary>
    public static string Number(float v, int decimals)
    {
        int scale = 1;
        for (int i = 0; i < decimals; i++)
        {
            scale *= 10;
        }

        int n = Round(v * scale);
        string sign = n < 0 ? "-" : "";
        n = n < 0 ? -n : n;
        int whole = n / scale, part = n % scale;
        string fraction = part.ToString();
        return decimals == 0 ? sign + whole.ToString() : sign + whole.ToString() + "." + Strings.Repeat('0', decimals - fraction.Length) + fraction;
    }

    public static string Two(int v) => v < 10 ? "0" + v.ToString() : v.ToString();

    public static string FileName(string path) => Strings.Sub(path, Strings.LastIndexOf(path, '/') + 1);

    public static string Stem(string path)
    {
        string name = FileName(path);
        int dot = Strings.LastIndexOf(name, '.');
        return dot < 0 ? name : Strings.Sub(name, 0, dot);
    }

    public static string Parent(string path)
    {
        int slash = Strings.LastIndexOf(path, '/');
        return slash <= 0 ? "/" : Strings.Sub(path, 0, slash);
    }

    public static string NoteName(int note)
    {
        int octave = (note / 12) - 1;
        return NoteNames[note % 12] + octave.ToString();
    }

    public static bool IsBlack(int note)
    {
        int n = note % 12;
        return n == 1 || n == 3 || n == 6 || n == 8 || n == 10;
    }
}

/// <summary>Anything listed by name: a sound, loop, sample or wavetable.</summary>
public class Item
{
    public string Name = "";
    public bool Dirty;

    /// <summary>Grows with every change, so that players notice edits.</summary>
    public int Version;

    public void Touch()
    {
        Dirty = true;
        Version++;
    }
}

/// <summary>A note of a loop, in ticks.</summary>
public sealed class Note
{
    public int Start, Length, Pitch;
    public float Volume = 1f;

    public int End => Start + Length;
}

/// <summary>A sequence resource ("loop"): one line of notes played by one sound.</summary>
public sealed class Pattern : Item
{
    public string Patch = "";
    public int TicksPerBeat = 4;
    public int Beats = 4;               // per bar
    public float Bpm = 120f;
    public bool Loop = true;
    public int Color = 14;
    public int Length = 16;
    public readonly List<Note> Notes = new();

    public int BarTicks => TicksPerBeat * Beats;

    public int Bars => Util.Max(1, (Length + BarTicks - 1) / BarTicks);

    /// <summary>Adds a note. A loop sounds one note at a time: notes it covers are cut short or removed.</summary>
    public Note? Place(int start, int length, int pitch, float volume)
    {
        start = Util.Max(0, start);
        length = Util.Min(length, Length - start);
        if (length < 1)
        {
            return null;
        }

        for (int i = Notes.Count - 1; i >= 0; i--)
        {
            Note n = Notes[i];
            if (n.Start >= start && n.Start < start + length)
            {
                Notes.RemoveAt(i);
            }
            else if (n.Start < start && n.End > start)
            {
                n.Length = start - n.Start;
            }
        }

        var note = new Note();
        note.Start = start;
        note.Length = length;
        note.Pitch = Util.Clamp(pitch, 0, 127);
        note.Volume = volume;
        int at = 0;
        while (at < Notes.Count && Notes[at].Start < start)
        {
            at++;
        }

        Notes.Insert(at, note);
        Touch();
        return note;
    }

    public void SetLength(int ticks)
    {
        Length = Util.Max(1, ticks);
        for (int i = Notes.Count - 1; i >= 0; i--)
        {
            if (Notes[i].Start >= Length)
            {
                Notes.RemoveAt(i);
            }
            else if (Notes[i].End > Length)
            {
                Notes[i].Length = Length - Notes[i].Start;
            }
        }

        Touch();
    }
}

/// <summary>A sample's PCM or a wavetable's cycle: one byte per value, 128 = zero.</summary>
public sealed class Wave : Item
{
    public bool Table;
    public byte[] Data = new byte[0];
    public bool Loaded;
}

