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
    public static readonly string[] Kinds =
    [
        "kick", "snare", "clap", "hihat", "openhat", "tom", "crash", "rim",
        // instruments
        "piano", "epiano", "guitar", "eguitar", "bass", "strings", "flute", "brass", "marimba", "choir",
        // sound effects
        "jump", "coin", "laser", "explosion", "hit", "powerup", "blip", "step", "alarm", "scream",
    ];

    /// <summary>The note each ready-made sample plays as recorded (drums and effects: C4).</summary>
    public static int BaseNote(string kind) => kind switch { "guitar" or "eguitar" => 48, "bass" => 36, _ => 60 };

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

            case "epiano":
                // Electric piano: a sine bent by another sine (FM); the bend fades, leaving a soft bell-like tone.
                s = Shape(2.0, t => Math.Sin((2 * Math.PI * 261.63 * t) + (1.8 * Math.Exp(-t * 4) * Math.Sin(2 * Math.PI * 261.63 * t)))
                    * Math.Exp(-t * 1.3) * Math.Min(1, t / 0.002));
                break;
            case "eguitar":
                // Electric guitar: a plucked string through a distortion, its top softened.
                s = Pluck(130.81, 2.0, 0.998, random);
                s = LowPass(s.Select(v => Math.Tanh(v * 5)).ToArray(), 0.35);
                break;
            case "flute":
                // A near-sine with a little breath noise and a gentle vibrato.
            {
                double phase = 0;
                s = new double[(int)(Rate * 1.6)];
                for (int i = 0; i < s.Length; i++)
                {
                    double t = i / (double)Rate;
                    phase += 261.63 * (1 + (0.004 * Math.Min(1, t / 0.4) * Math.Sin(2 * Math.PI * 5 * t))) / Rate;
                    double tone = Math.Sin(2 * Math.PI * phase) + (0.25 * Math.Sin(4 * Math.PI * phase)) + (0.08 * Math.Sin(6 * Math.PI * phase));
                    s[i] = (tone + (0.06 * Noise())) * Math.Min(1, t / 0.08);
                }

                s = LowPass(s, 0.5);
                break;
            }

            case "brass":
                // A saw whose low-pass opens as the note starts, like a horn.
            {
                double phase = 0, y = 0;
                s = new double[(int)(Rate * 1.6)];
                for (int i = 0; i < s.Length; i++)
                {
                    double t = i / (double)Rate;
                    phase += 261.63 / Rate;
                    phase -= Math.Floor(phase);
                    double amount = 0.04 + (0.2 * Math.Min(1, t / 0.08));
                    y += amount * (((2 * phase) - 1) - y);
                    s[i] = y * Math.Min(1, t / 0.04);
                }

                break;
            }

            case "marimba":
                // A wooden bar: the tone and two high overtones that die away fast.
                s = Shape(1.0, t => ((Math.Sin(2 * Math.PI * 261.63 * t) * Math.Exp(-t * 5))
                    + (0.4 * Math.Sin(2 * Math.PI * 261.63 * 4 * t) * Math.Exp(-t * 18))
                    + (0.12 * Math.Sin(2 * Math.PI * 261.63 * 10 * t) * Math.Exp(-t * 45))) * Math.Min(1, t / 0.001));
                break;
            case "choir":
            {
                // Voices singing "aah": three slightly detuned buzzes through the resonances of the vowel.
                s = new double[Rate * 2];
                foreach (double detune in new[] { 0.994, 1.0, 1.006 })
                {
                    double phase = random.NextDouble(), rate = 4.5 + random.NextDouble();
                    for (int i = 0; i < s.Length; i++)
                    {
                        double t = i / (double)Rate;
                        phase += 261.63 * detune * (1 + (0.006 * Math.Sin(2 * Math.PI * rate * t))) / Rate;
                        phase -= Math.Floor(phase);
                        s[i] += ((2 * phase) - 1) * Math.Min(1, t / 0.3);
                    }
                }

                s = Vowel(s, _ => 750, _ => 1200, _ => 2600);
                break;
            }

            // ---- sound effects ----
            case "jump":
                s = Sweep(0.22, t => 260 + (900 * t / 0.22), t => Math.Exp(-t * 6), square: true);
                break;
            case "coin":
                s = Sweep(0.4, t => t < 0.07 ? 988 : 1319, t => t < 0.07 ? 1 : Math.Exp(-(t - 0.07) * 8), square: true);
                break;
            case "laser":
                s = Sweep(0.25, t => 1600 * Math.Exp(-t * 9) + 150, t => Math.Exp(-t * 6), square: true);
                break;
            case "explosion":
            {
                // Noise whose low-pass closes, over a falling rumble.
                double y = 0;
                s = new double[(int)(Rate * 1.4)];
                for (int i = 0; i < s.Length; i++)
                {
                    double t = i / (double)Rate;
                    y += (0.02 + (0.3 * Math.Exp(-t * 4))) * (Noise() - y);
                    s[i] = (y * 3 * Math.Exp(-t * 2.5)) + (0.6 * Math.Sin(2 * Math.PI * (55 + (40 * Math.Exp(-t * 5))) * t) * Math.Exp(-t * 4));
                }

                break;
            }

            case "hit":
                s = Mix(Tone(0.15, t => 160 * Math.Exp(-t * 8) + 60, t => Math.Exp(-t * 25)), Shape(0.15, t => 0.7 * Noise() * Math.Exp(-t * 40)));
                break;
            case "powerup":
                // Rising steps, each a little sweep up.
                s = Sweep(0.6, t => 330 * Math.Pow(2, Math.Floor(t / 0.075) / 4) * (1 + (t % 0.075)), t => Math.Min(1, (0.6 - t) / 0.1), square: true);
                break;
            case "blip":
                s = Sweep(0.06, _ => 1250, t => Math.Exp(-t * 30), square: true);
                break;
            case "step":
                s = LowPass(Mix(Shape(0.09, t => Noise() * Math.Exp(-t * 50)), Tone(0.09, _ => 90, t => 0.8 * Math.Exp(-t * 40))), 0.2);
                break;
            case "alarm":
                s = Sweep(1.2, t => (t % 0.4) < 0.2 ? 880 : 660, _ => 0.8, square: true);
                break;
            case "scream":
                s = Scream(random);
                break;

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

        // A tone whose pitch and loudness follow two curves; a square wave (game-like) or a sine.
        static double[] Sweep(double seconds, Func<double, double> hz, Func<double, double> envelope, bool square)
        {
            var result = new double[(int)(seconds * Rate)];
            double phase = 0;
            for (int i = 0; i < result.Length; i++)
            {
                double t = i / (double)Rate;
                phase += hz(t) / Rate;
                phase -= Math.Floor(phase);
                double wave = square ? (phase < 0.5 ? 0.6 : -0.6) : Math.Sin(2 * Math.PI * phase);
                result[i] = wave * envelope(t);
            }

            return result;
        }

        // A voice's vowel: the sound through three resonances (formants) that may move over time.
        static double[] Vowel(double[] x, Func<double, double> f1, Func<double, double> f2, Func<double, double> f3)
        {
            double[] a = BandPass(x, f1, 6), b = BandPass(x, f2, 8), c = BandPass(x, f3, 10);
            var y = new double[x.Length];
            for (int i = 0; i < x.Length; i++)
            {
                y[i] = a[i] + (0.6 * b[i]) + (0.25 * c[i]);
            }

            return y;
        }

        // A band-pass filter whose centre may move over time (frequency in Hz at time t).
        static double[] BandPass(double[] x, Func<double, double> hz, double q)
        {
            var y = new double[x.Length];
            double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
            for (int i = 0; i < x.Length; i++)
            {
                double w = 2 * Math.PI * hz(i / (double)Rate) / Rate, alpha = Math.Sin(w) / (2 * q), a0 = 1 + alpha;
                double v = ((alpha * x[i]) - (alpha * x2) + (2 * Math.Cos(w) * y1) - ((1 - alpha) * y2)) / a0;
                x2 = x1;
                x1 = x[i];
                y2 = y1;
                y1 = v;
                y[i] = v;
            }

            return y;
        }

        // A cartoon scream in the style of the famous film one (made from scratch, not a recording): a short yelp,
        // then a long "aaah" that falls in pitch with a shaky voice and closes towards "ooh".
        static double[] Scream(Random random)
        {
            var source = new double[(int)(Rate * 1.15)];
            double phase = 0;
            for (int i = 0; i < source.Length; i++)
            {
                double t = i / (double)Rate;
                double pitch = t < 0.16 ? 430 + (700 * t) : 620 - (230 * (t - 0.16) / 0.99);
                pitch *= 1 + (0.035 * Math.Sin(2 * Math.PI * 7 * t)) + (0.01 * ((random.NextDouble() * 2) - 1));
                phase += pitch / Rate;
                phase -= Math.Floor(phase);
                double loud = t < 0.16 ? Math.Min(1, t / 0.01) : t < 0.2 ? 0.35 : Math.Min(1, (t - 0.2) / 0.03) * Math.Min(1, (1.15 - t) / 0.25);
                source[i] = ((((2 * phase) - 1) * 0.9) + (0.15 * ((random.NextDouble() * 2) - 1))) * loud;
            }

            return Vowel(source, t => 900 - (250 * Math.Max(0, t - 0.6)), t => 1300 - (300 * Math.Max(0, t - 0.6)), _ => 2800);
        }
    }
}
