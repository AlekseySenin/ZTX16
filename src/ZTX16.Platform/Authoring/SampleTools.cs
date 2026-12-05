using ZTX16.Cartridge;

namespace ZTX16.Platform.Authoring;

/// <summary>
/// Sample editing and ready-made samples for the sound editor. Samples are one byte per frame (signed value + 128) at
/// 44.1 kHz. The work runs here: the VM is too slow for loops over a whole sample.
/// </summary>
internal static class SampleTools
{
    public const int Crop = 0, Delete = 1, Reverse = 2, Normalize = 3, Pitch = 4, FadeIn = 5, FadeOut = 6;

    /// <summary>The names of the ready-made samples, in the order <see cref="Make"/> knows them.</summary>
    public static readonly string[] Kinds = ["kick", "snare", "clap", "hihat", "openhat", "tom", "crash", "rim", "piano", "guitar", "bass", "strings"];

    /// <summary>The note each ready-made sample plays as recorded (drums: C4).</summary>
    public static int BaseNote(string kind) => kind switch { "piano" or "strings" => 60, "guitar" => 48, "bass" => 36, _ => 60 };

    /// <summary>
    /// Applies an edit to frames [from, to) (the whole sample if to ≤ from): crop to them, delete them, reverse them,
    /// normalize them, change their pitch by <paramref name="value"/> semitones (their length changes), fade in or out.
    /// </summary>
    public static byte[] Process(byte[] pcm, int op, int from, int to, float value)
    {
        int length = pcm.Length;
        from = Math.Clamp(from, 0, length);
        to = to <= from ? length : Math.Clamp(to, from, length);
        if (from == 0 && to == length && op is Crop or Delete)
        {
            return op == Crop ? (byte[])pcm.Clone() : [];
        }

        switch (op)
        {
            case Crop:
                return pcm[from..to];
            case Delete:
                return [.. pcm[..from], .. pcm[to..]];
            case Pitch:
            {
                double ratio = Math.Pow(2.0, Math.Clamp(value, -48f, 48f) / 12.0);
                int count = Math.Max(1, (int)((to - from) / ratio));
                var part = new byte[count];
                for (int i = 0; i < count; i++)
                {
                    double position = from + (i * ratio);
                    int a = Math.Min((int)position, to - 1), b = Math.Min(a + 1, to - 1);
                    double s = Signed(pcm[a]) + ((Signed(pcm[b]) - Signed(pcm[a])) * (position - a));
                    part[i] = Byte(s);
                }

                byte[] result = [.. pcm[..from], .. part, .. pcm[to..]];
                return result.Length > SampleFormat.MaxFrames ? result[..SampleFormat.MaxFrames] : result;
            }
        }

        byte[] copy = (byte[])pcm.Clone();
        if (op == Reverse)
        {
            Array.Reverse(copy, from, to - from);
        }
        else if (op == Normalize)
        {
            int peak = 1;
            for (int i = from; i < to; i++)
            {
                peak = Math.Max(peak, Math.Abs(Signed(copy[i])));
            }

            for (int i = from; i < to; i++)
            {
                copy[i] = Byte(Signed(copy[i]) * 127.0 / peak);
            }
        }
        else if (op is FadeIn or FadeOut)
        {
            for (int i = from; i < to; i++)
            {
                double t = (i - from) / (double)Math.Max(1, to - from - 1);
                copy[i] = Byte(Signed(copy[i]) * (op == FadeIn ? t : 1 - t));
            }
        }

        return copy;
    }

    private static int Signed(byte b) => b - 128;

    private static byte Byte(double signed) => (byte)(Math.Clamp((int)Math.Round(signed), -127, 127) + 128);

    /// <summary>A ready-made sample by name (see <see cref="Kinds"/>), or null.</summary>
    public static byte[]? Make(string kind)
    {
        const int Rate = SampleFormat.SampleRate;
        var random = new Random(kind.GetHashCode(StringComparison.Ordinal) & 0x7fff);
        double Noise() => (random.NextDouble() * 2) - 1;
        double[] s;
        switch (kind)
        {
            case "kick":
                s = Tone(0.5, t => 45 + (110 * Math.Exp(-t * 35)), t => Math.Exp(-t * 7));
                break;
            case "snare":
                s = Mix(Tone(0.25, _ => 185, t => 0.5 * Math.Exp(-t * 25)), Shape(0.25, t => Noise() * Math.Exp(-t * 14)));
                break;
            case "clap":
                s = HighPass(Shape(0.3, t => Noise() * (t < 0.03 ? (t % 0.01 < 0.004 ? 1 : 0.2) : Math.Exp(-(t - 0.03) * 12))), 0.85);
                break;
            case "hihat":
                s = HighPass(Shape(0.12, t => Noise() * Math.Exp(-t * 45)), 0.6);
                break;
            case "openhat":
                s = HighPass(Shape(0.5, t => Noise() * Math.Exp(-t * 6)), 0.6);
                break;
            case "tom":
                s = Tone(0.45, t => 95 + (90 * Math.Exp(-t * 18)), t => Math.Exp(-t * 7));
                break;
            case "crash":
                s = HighPass(Shape(1.6, t => Noise() * Math.Exp(-t * 2.5)), 0.5);
                break;
            case "rim":
                s = Mix(Tone(0.06, _ => 1700, t => Math.Exp(-t * 90)), Shape(0.06, t => 0.4 * Noise() * Math.Exp(-t * 120)));
                break;
            case "piano":
            {
                // Eight slightly stretched harmonics; the high ones fade first.
                s = new double[Rate * 2];
                for (int h = 1; h <= 8; h++)
                {
                    double hz = 261.63 * h * (1 + (0.0004 * h * h)), amp = 1 / Math.Pow(h, 1.4), decay = 1.2 + (h * 0.8);
                    for (int i = 0; i < s.Length; i++)
                    {
                        double t = i / (double)Rate;
                        s[i] += amp * Math.Sin(2 * Math.PI * hz * t) * Math.Exp(-t * decay) * Math.Min(1, t / 0.003);
                    }
                }

                break;
            }

            case "guitar":
                s = Pluck(130.81, 2.0, 0.996, random);
                break;
            case "bass":
                s = Pluck(65.41, 1.6, 0.997, random);
                s = LowPass(s, 0.25);
                break;
            case "strings":
            {
                // Three saws a little out of tune, a slow attack and a softened top.
                s = new double[Rate * 2];
                foreach (double detune in new[] { 0.996, 1.0, 1.004 })
                {
                    double phase = random.NextDouble();
                    for (int i = 0; i < s.Length; i++)
                    {
                        phase += 261.63 * detune / Rate;
                        phase -= Math.Floor(phase);
                        s[i] += ((2 * phase) - 1) * Math.Min(1, i / (Rate * 0.25));
                    }
                }

                s = LowPass(s, 0.15);
                break;
            }

            default:
                return null;
        }

        double peak = Math.Max(1e-9, s.Max(Math.Abs));
        return s.Select(v => Byte(v / peak * 114)).ToArray();

        static double[] Shape(double seconds, Func<double, double> f) =>
            Enumerable.Range(0, (int)(seconds * Rate)).Select(i => f(i / (double)Rate)).ToArray();

        static double[] Tone(double seconds, Func<double, double> hz, Func<double, double> envelope)
        {
            var result = new double[(int)(seconds * Rate)];
            double phase = 0;
            for (int i = 0; i < result.Length; i++)
            {
                double t = i / (double)Rate;
                phase += hz(t) / Rate;
                result[i] = Math.Sin(2 * Math.PI * phase) * envelope(t);
            }

            return result;
        }

        static double[] Mix(double[] a, double[] b) => a.Select((v, i) => v + (i < b.Length ? b[i] : 0)).ToArray();

        // Karplus–Strong: a burst of noise in a delay line that loses its highs on every pass.
        static double[] Pluck(double hz, double seconds, double feedback, Random random)
        {
            int period = (int)Math.Round(Rate / hz);
            var line = new double[period];
            for (int i = 0; i < period; i++)
            {
                line[i] = (random.NextDouble() * 2) - 1;
            }

            var result = new double[(int)(seconds * Rate)];
            for (int i = 0; i < result.Length; i++)
            {
                int a = i % period, b = (i + 1) % period;
                result[i] = line[a];
                line[a] = feedback * 0.5 * (line[a] + line[b]);
            }

            return result;
        }

        static double[] HighPass(double[] x, double amount)
        {
            var y = new double[x.Length];
            for (int i = 1; i < x.Length; i++)
            {
                y[i] = amount * (y[i - 1] + x[i] - x[i - 1]);
            }

            return y;
        }

        static double[] LowPass(double[] x, double amount)
        {
            var y = new double[x.Length];
            for (int i = 1; i < x.Length; i++)
            {
                y[i] = y[i - 1] + (amount * (x[i] - y[i - 1]));
            }

            return y;
        }
    }
}
