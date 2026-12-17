namespace ZTX16.Platform.Authoring;

/// <summary>
/// The animated ZTX16 logo the host shows when the environment starts (<c>Documents/images/ztx16-logo.png</c>,
/// drawn from polygons so it stays sharp at any screen size): the green, yellow and red band draws itself like a
/// pen stroke (the Z, the top of the T and one stroke of the X), the white parts of T, X, 1 and 6 rise in one after
/// another, a light sweeps over the logo, the tagline types itself and the picture fades out.
/// </summary>
public sealed class SplashScreen
{
    /// <summary>Seconds the splash lasts (a key or a click ends it sooner).</summary>
    public const double Duration = 3.2;

    /// <summary>The tagline under the logo.</summary>
    public const string Tagline = "FANTASY COMPUTER";

    // ---- the logo, in the units of the source picture (2172×724; the logo spans x 228…2076, y 137…540) ----------

    private const double Left = 228, Top = 137, Right = 2076, Bottom = 540;
    private const double StripeUnits = 34.5;          // the thickness of one colour stripe

    private static readonly double[][] Glyphs =
    {
        new double[] { 742, 239.5, 850, 239.5, 850, 540, 742, 540 },                                   // T stem
        new double[] { 1399, 137, 1520, 137, 1337, 319.8, 1277.6, 258.4 },                             // X, upper right
        new double[] { 967, 540, 1101, 540, 1228, 412.7, 1162, 344.7 },                                // X, lower left
        new double[] { 1635, 137, 1702, 137, 1702, 540, 1588, 540, 1588, 265, 1507, 265 },             // 1
        new double[] { 1949, 137, 1991, 137, 1991, 224, 1910, 305, 2076, 305, 2076, 462, 1998, 540, 1784, 540, 1784, 302 }, // 6
    };

    private static readonly double[] SixHole = { 1875, 362, 1979, 456 };

    // Pixel kinds: 0 nothing, 1…3 the green, yellow and red stripes, 4… the white glyphs (in Glyphs order).
    private const int Green = 1, Red = 3, FirstGlyph = 4;
    private static readonly int[] GlyphOrder = { 0, 1, 1, 2, 3 };     // T, X, X, 1, 6 rise one after another

    private static readonly uint[] Colours = { 0xFF000000, 0xFF009B48, 0xFFFFDD00, 0xFFE30A2A };
    private const uint White = 0xFFF8F6F0, Grey = 0xFF8A8A8A, Background = 0xFF000000;

    private readonly int _width, _height;
    private readonly byte[] _kind;
    private readonly float[] _along;      // band: how far along the stroke (0…1); glyphs: height from the bottom (0…1)
    private readonly float[] _across;     // the position of the light sweep (0…1, left to right)
    private readonly int _taglineX, _taglineY;

    /// <summary>Lays the logo out for a screen of <paramref name="width"/>×<paramref name="height"/> pixels.</summary>
    public SplashScreen(int width, int height)
    {
        _width = width;
        _height = height;
        _kind = new byte[width * height];
        _along = new float[width * height];
        _across = new float[width * height];

        // Whole pixels per stripe, the logo about four fifths of the screen width.
        int stripe = Math.Max(1, (int)Math.Round(width * 0.8 / (Right - Left) * StripeUnits));
        while (stripe > 1 && (Right - Left) * stripe / StripeUnits > width - 8)
        {
            stripe--;
        }

        var logo = new PixelLogo(stripe);
        int ox = (width - logo.Width) / 2, oy = Math.Max(0, ((height - logo.Height) / 2) - 8);
        _taglineX = (width - (Tagline.Length * 8)) / 2;
        _taglineY = Math.Min(height - 8, oy + logo.Height + Math.Max(8, stripe * 2));

        for (int y = Math.Max(0, oy); y < Math.Min(height, oy + logo.Height); y++)
        {
            for (int x = Math.Max(0, ox); x < Math.Min(width, ox + logo.Width); x++)
            {
                double lx = x - ox + 0.5, ly = y - oy + 0.5;      // pixel centres: 45° edges step one pixel per row
                int at = (y * width) + x;
                _across[at] = (float)((lx + ((logo.Height - ly) * 0.5)) / (logo.Width + (logo.Height * 0.5)));
                for (int k = 0; k < 3 && _kind[at] == 0; k++)
                {
                    if (Inside(logo.Stripes[k], lx, ly))
                    {
                        _kind[at] = (byte)(Green + k);
                        _along[at] = (float)Along(logo.Middle, lx, ly);
                    }
                }

                for (int g = 0; g < logo.Glyphs.Length && _kind[at] == 0; g++)
                {
                    int[] hole = logo.Hole;
                    bool inHole = g == logo.Glyphs.Length - 1 && lx >= hole[0] && lx < hole[2] && ly >= hole[1] && ly < hole[3];
                    if (!inHole && Inside(logo.Glyphs[g], lx, ly))
                    {
                        _kind[at] = (byte)(FirstGlyph + g);
                        _along[at] = (float)((logo.Height - ly) / logo.Height);
                    }
                }
            }
        }
    }

    /// <summary>
    /// The logo laid out on whole pixels for one stripe thickness, for crisp pixel art: every stripe is exactly
    /// <c>stripe</c> pixels thick, every diagonal is exactly 45° (one pixel step per row) and every corner sits on the
    /// pixel grid. Coordinates are pixels from the logo's top left, y down.
    /// </summary>
    private sealed class PixelLogo
    {
        public PixelLogo(int stripe)
        {
            double scale = stripe / StripeUnits;
            int R(double units) => (int)Math.Round(units * scale);
            int s = stripe, dw = Math.Max(1, (int)Math.Round(stripe * 1.2));   // diagonal stripes: a bit wider across
            int h = R(Bottom - Top), gap = R(31);
            Width = R(Right - Left);
            Height = h;

            // The band's edges: bottom bar (y = Height - (3-k)s), the left diagonal x = y + c, the top bar
            // (y = ks), the X diagonal x = y + d, down to the bottom.
            int c0 = R(-18), d3 = R(759);
            var edges = new double[4][];
            for (int k = 0; k < 4; k++)
            {
                int b = h - ((3 - k) * s), t = k * s, c = c0 + (k * dw), d = d3 + ((3 - k) * dw);
                edges[k] = [0, b, b + c, b, t + c, t, t + d, t, h + d, h];
            }

            Stripes = new double[3][];
            for (int k = 0; k < 3; k++)
            {
                double[] outer = edges[k], inner = edges[k + 1];
                var polygon = new double[outer.Length * 2];
                outer.CopyTo(polygon, 0);
                for (int i = 0; i < inner.Length; i += 2)
                {
                    polygon[outer.Length + i] = inner[inner.Length - 2 - i];
                    polygon[outer.Length + i + 1] = inner[inner.Length - 1 - i];
                }

                Stripes[k] = polygon;
            }

            Middle = new double[edges[1].Length];
            for (int i = 0; i < Middle.Length; i++)
            {
                Middle[i] = (edges[1][i] + edges[2][i]) / 2;
            }

            // The X: two slanted pieces (x + y constant along their long sides), cut parallel to the band.
            int d0 = d3 + (3 * dw), ua = R(1399 - Left), ub = R(1520 - Left), la = R(967 - Left) + h, lb = R(1101 - Left) + h;
            int upperCut = d0 + gap, lowerCut = d3 - gap;
            double[] upper = [ua, 0, ub, 0, (ub + upperCut) / 2.0, (ub - upperCut) / 2.0, (ua + upperCut) / 2.0, (ua - upperCut) / 2.0];
            double[] lower = [la - h, h, lb - h, h, (lb + lowerCut) / 2.0, (lb - lowerCut) / 2.0, (la + lowerCut) / 2.0, (la - lowerCut) / 2.0];

            // The 1: stem and a 45° flag.
            int oneTip = R(1635 - Left), oneRight = R(1702 - Left), oneStem = R(1588 - Left), flag = R(265 - Top);
            double[] one = [oneTip, 0, oneRight, 0, oneRight, h, oneStem, h, oneStem, flag, oneTip - flag, flag];

            // The 6: a 45° top stroke, the bowl with a 45° chamfer, and its square hole.
            int sixTip = R(1949 - Left), sixTop = R(1991 - Left), sixLeft = R(1784 - Left), sixRight = R(2076 - Left);
            int sixInner = R(224 - Top), bowl = R(305 - Top), chamfer = R(78);
            double[] six =
            [
                sixTip, 0, sixTop, 0, sixTop, sixInner, sixTop - (bowl - sixInner), bowl, sixRight, bowl,
                sixRight, h - chamfer, sixRight - chamfer, h, sixLeft, h, sixLeft, sixTip - sixLeft,
            ];
            Hole = [R(1875 - Left), R(362 - Top), R(1979 - Left), R(456 - Top)];

            int stemLeft = R(742 - Left), stemRight = R(850 - Left);
            Glyphs =
            [
                [stemLeft, 3 * s, stemRight, 3 * s, stemRight, h, stemLeft, h],
                upper,
                lower,
                one,
                six,
            ];
        }

        public int Width { get; }

        public int Height { get; }

        public double[][] Stripes { get; }

        public double[] Middle { get; }

        public double[][] Glyphs { get; }

        public int[] Hole { get; }
    }

    /// <summary>Screen width the splash was laid out for.</summary>
    public int Width => _width;

    /// <summary>Screen height the splash was laid out for.</summary>
    public int Height => _height;

    /// <summary>
    /// Draws the frame at <paramref name="seconds"/> after the start into <paramref name="argb"/> (Width×Height,
    /// rows top down). Returns false once the splash is over.
    /// </summary>
    public bool Render(Span<uint> argb, double seconds)
    {
        argb[..(_width * _height)].Fill(Background);
        double stroke = Phase(seconds, 0.2, 1.3);           // the band draws itself
        double sweep = Phase(seconds, 1.75, 2.35);           // a light passes over the logo
        double fade = 1 - Phase(seconds, Duration - 0.45, Duration);
        for (int i = 0; i < _kind.Length; i++)
        {
            int kind = _kind[i];
            if (kind == 0)
            {
                continue;
            }

            uint colour;
            if (kind <= Red)
            {
                double behind = stroke - _along[i];
                if (behind < 0)
                {
                    continue;
                }

                colour = behind < 0.025 && stroke < 1 ? White : Colours[kind];      // the bright pen tip
            }
            else
            {
                double rise = Phase(seconds, 1.0 + (GlyphOrder[kind - FirstGlyph] * 0.13), 1.25 + (GlyphOrder[kind - FirstGlyph] * 0.13));
                if (_along[i] > rise)
                {
                    continue;
                }

                colour = White;
            }

            double light = 1 - (Math.Abs(_across[i] - ((sweep * 1.3) - 0.15)) / 0.06);
            if (sweep > 0 && sweep < 1 && light > 0)
            {
                colour = Mix(colour, White, light * 0.7);
            }

            argb[i] = Mix(Background, colour, fade);
        }

        int letters = (int)(Phase(seconds, 1.9, 2.5) * Tagline.Length);
        if (letters > 0)
        {
            AppBar.DrawText(argb, _width, Tagline[..letters], _taglineX, _taglineY, Mix(Background, Grey, fade));
        }

        return seconds < Duration;
    }

    /// <summary>
    /// The application icon: the white "16" of the logo over its green, yellow and red stripes, on a black rounded
    /// square; <paramref name="size"/>×<paramref name="size"/> ARGB pixels (rows top down, transparent around the
    /// square), smoothed with 4×4 samples per pixel so it reads at 16 pixels too.
    /// </summary>
    public static uint[] Icon(int size)
    {
        const double Samples = 4, X0 = 1507, X1 = 2076, Gap = 45;      // "16" spans X0…X1; the stripes go under it
        const double StripesTop = Bottom + Gap, ContentBottom = StripesTop + (3 * StripeUnits);
        double margin = size * 0.14, side = Math.Max(X1 - X0, ContentBottom - Top);
        double scale = (size - (2 * margin)) / side;
        double ox = (size - ((X1 - X0) * scale)) / 2, oy = (size - ((ContentBottom - Top) * scale)) / 2, radius = size * 0.2;
        var argb = new uint[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                double a = 0, r = 0, g = 0, b = 0;
                for (int sy = 0; sy < Samples; sy++)
                {
                    for (int sx = 0; sx < Samples; sx++)
                    {
                        double px = x + ((sx + 0.5) / Samples), py = y + ((sy + 0.5) / Samples);
                        if (!InRoundedSquare(px, py, size, radius))
                        {
                            continue;
                        }

                        uint colour = Background;
                        double lx = X0 + ((px - ox) / scale), ly = Top + ((py - oy) / scale);
                        bool hole = lx >= SixHole[0] && lx < SixHole[2] && ly >= SixHole[1] && ly < SixHole[3];
                        if (!hole && (Inside(Glyphs[3], lx, ly) || Inside(Glyphs[4], lx, ly)))
                        {
                            colour = White;
                        }
                        else if (lx >= X0 && lx < X1 && ly >= StripesTop && ly < ContentBottom)
                        {
                            colour = Colours[Green + (int)((ly - StripesTop) / StripeUnits)];
                        }

                        a++;
                        r += (colour >> 16) & 0xFF;
                        g += (colour >> 8) & 0xFF;
                        b += colour & 0xFF;
                    }
                }

                if (a > 0)
                {
                    uint alpha = (uint)Math.Round(a * 255 / (Samples * Samples));
                    argb[(y * size) + x] = (alpha << 24) | ((uint)Math.Round(r / a) << 16) | ((uint)Math.Round(g / a) << 8) | (uint)Math.Round(b / a);
                }
            }
        }

        return argb;
    }

    private static bool InRoundedSquare(double x, double y, int size, double radius)
    {
        double cx = Math.Clamp(x, radius, size - radius), cy = Math.Clamp(y, radius, size - radius);
        return ((x - cx) * (x - cx)) + ((y - cy) * (y - cy)) <= radius * radius;
    }

    // 0 before start, 1 after end, linear between.
    private static double Phase(double t, double start, double end) => t <= start ? 0 : t >= end ? 1 : (t - start) / (end - start);

    private static uint Mix(uint from, uint to, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        uint r = (uint)(((from >> 16) & 0xFF) + ((((int)((to >> 16) & 0xFF)) - (int)((from >> 16) & 0xFF)) * amount));
        uint g = (uint)(((from >> 8) & 0xFF) + ((((int)((to >> 8) & 0xFF)) - (int)((from >> 8) & 0xFF)) * amount));
        uint b = (uint)((from & 0xFF) + ((((int)(to & 0xFF)) - (int)(from & 0xFF)) * amount));
        return 0xFF000000 | (r << 16) | (g << 8) | b;
    }

    // How far along the polyline (0…1) the point nearest to (x, y) is.
    private static double Along(double[] line, double x, double y)
    {
        double total = 0, best = double.MaxValue, at = 0;
        for (int i = 0; i + 3 < line.Length; i += 2)
        {
            double ax = line[i], ay = line[i + 1], dx = line[i + 2] - ax, dy = line[i + 3] - ay;
            double length = Math.Sqrt((dx * dx) + (dy * dy));
            double t = Math.Clamp((((x - ax) * dx) + ((y - ay) * dy)) / (length * length), 0, 1);
            double ex = ax + (t * dx) - x, ey = ay + (t * dy) - y;
            double distance = (ex * ex) + (ey * ey);
            if (distance < best)
            {
                best = distance;
                at = total + (t * length);
            }

            total += length;
        }

        return at / total;
    }

    // Even-odd point-in-polygon test; the polygon is x, y pairs.
    private static bool Inside(double[] polygon, double x, double y)
    {
        bool inside = false;
        int n = polygon.Length / 2;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            double xi = polygon[2 * i], yi = polygon[(2 * i) + 1], xj = polygon[2 * j], yj = polygon[(2 * j) + 1];
            if ((yi > y) != (yj > y) && x < ((xj - xi) * (y - yi) / (yj - yi)) + xi)
            {
                inside = true != inside;
            }
        }

        return inside;
    }
}
