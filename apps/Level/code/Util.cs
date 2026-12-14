using ZTX16;

namespace ZTX16Level;

/// <summary>Number, angle and path helpers (the VM has no Math).</summary>
public static class Util
{
    public static int Min(int a, int b) => a < b ? a : b;

    public static int Max(int a, int b) => a > b ? a : b;

    public static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;

    public static float ClampF(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;

    public static float MinF(float a, float b) => a < b ? a : b;

    public static float MaxF(float a, float b) => a > b ? a : b;

    public static int Round(float v) => v >= 0f ? (int)(v + 0.5f) : -(int)(0.5f - v);

    /// <summary>The largest integer not above v.</summary>
    public static int Floor(float v)
    {
        int i = (int)v;
        return v < i ? i - 1 : i;
    }

    /// <summary>a / b rounded down (also for negative a).</summary>
    public static int FloorDiv(int a, int b)
    {
        int q = a / b;
        return (a % b != 0 && (a < 0) != (b < 0)) ? q - 1 : q;
    }

    /// <summary>An integer as text.</summary>
    public static string Str(int v)
    {
        int n = v;
        return n.ToString();
    }

    /// <summary>A number with the given count of decimals (trailing zeros dropped).</summary>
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
        if (decimals == 0 || part == 0)
        {
            return sign + whole.ToString();
        }

        string fraction = part.ToString();
        fraction = Strings.Repeat('0', decimals - fraction.Length) + fraction;
        while (fraction.Length > 1 && Strings.EndsWith(fraction, "0"))
        {
            fraction = Strings.Sub(fraction, 0, fraction.Length - 1);
        }

        return sign + whole.ToString() + "." + fraction;
    }

    /// <summary>Sine of an angle in degrees.</summary>
    public static float SinDeg(float degrees)
    {
        float d = degrees - (360f * Floor(degrees / 360f));      // 0..360
        if (d == 0f || d == 180f) return 0f;
        if (d == 90f) return 1f;
        if (d == 270f) return -1f;
        bool negative = false;
        if (d > 180f)
        {
            d -= 180f;
            negative = true;
        }

        if (d > 90f)
        {
            d = 180f - d;
        }

        float x = d * 0.017453292f, x2 = x * x;
        float s = x * (1f - (x2 / 6f * (1f - (x2 / 20f * (1f - (x2 / 42f * (1f - (x2 / 72f))))))));
        return negative ? -s : s;
    }

    public static float CosDeg(float degrees) => SinDeg(degrees + 90f);

    // The angle of (x, y) in degrees, -180..180 (about 0.1 degree accurate).
    public static float Atan2Deg(float y, float x)
    {
        if (x == 0f && y == 0f)
        {
            return 0f;
        }

        float ax = x < 0f ? -x : x, ay = y < 0f ? -y : y;
        bool swap = ay > ax;
        float z = swap ? ax / ay : ay / ax;
        float a = ((0.7853982f * z) - (z * (z - 1f) * (0.2447f + (0.0663f * z)))) * 57.29578f;
        if (swap) a = 90f - a;
        if (x < 0f) a = 180f - a;
        return y < 0f ? -a : a;
    }

    public static float Sqrt(float v)
    {
        if (v <= 0f)
        {
            return 0f;
        }

        float r = v > 1f ? v / 2f : 1f;
        for (int i = 0; i < 20; i++)
        {
            r = (r + (v / r)) / 2f;
        }

        return r;
    }

    // Ordinal comparison of two strings: negative, 0 or positive.
    public static int Compare(string a, string b)
    {
        int n = a.Length < b.Length ? a.Length : b.Length;
        for (int i = 0; i < n; i++)
        {
            if (a[i] != b[i])
            {
                return a[i] - b[i];
            }
        }

        return a.Length - b.Length;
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
