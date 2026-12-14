using ZTX16;

namespace ZTX16Font;

/// <summary>Number and path helpers.</summary>
public static class Util
{
    private const string HexDigits = "0123456789ABCDEF";

    public static int Min(int a, int b) => a < b ? a : b;

    public static int Max(int a, int b) => a > b ? a : b;

    public static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;

    public static float ClampF(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;

    public static int Round(float v) => v >= 0f ? (int)(v + 0.5f) : -(int)(0.5f - v);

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

    /// <summary>A code point as U+XXXX (at least four hex digits).</summary>
    public static string CodeName(int point)
    {
        string digits = "";
        int v = point;
        while (v > 0 || digits.Length < 4)
        {
            digits = Strings.Sub(HexDigits, v % 16, 1) + digits;
            v /= 16;
        }

        return "U+" + digits;
    }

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
}
