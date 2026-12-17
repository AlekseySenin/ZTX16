using System.Diagnostics;
using ZTX16.VM;
using Xunit.Abstractions;

namespace ZTX16.Tests;

/// <summary>The C++ interpreter (native/ztx16vm) against the managed one: same results, and how fast each is.</summary>
public class NativeVmTests(ITestOutputHelper output)
{
    private const string Workload = """
        using ZTX16;
        using ZTX16.Collections;

        public struct P { public int X, Y; public P(int x, int y) { X = x; Y = y; } }

        public abstract class Shape { public abstract int Area(); }
        public sealed class Box : Shape { public int W, H; public Box(int w, int h) { W = w; H = h; } public override int Area() => W * H; }

        public static class Fns
        {


            public static int Work(int n)
            {
                int[] _grid = new int[4096];
                int sum = 0;
                for (int i = 0; i < 200000; i++)
                {
                    int x = i & 63, y = (i >> 6) & 63;
                    _grid[(y << 6) | x] = (_grid[(y << 6) | x] + i * 7) ^ (i >> 3);
                    sum += _grid[((y + 1) & 63) << 6 | x] % 13;
                }

                var list = new List<Shape>();
                for (int i = 0; i < 2000; i++) list.Add(new Box(i % 17, i % 5));
                for (int i = 0; i < list.Count; i++) sum += list[i].Area();

                P p = new P(1, 2);
                for (int i = 0; i < 20000; i++) { P q = new P(p.Y, p.X + i); p = q; sum += p.X - p.Y; }

                float f = 0;
                for (int i = 0; i < 20000; i++) f += (float)i * 0.5f / (1 + (i & 7));
                string text = "";
                for (int i = 0; i < 200; i++) text = text + i.ToString();
                return sum + (int)f + text.Length;
            }
        }

        public sealed class Game : ICartridge
        {
            public void Initialize() { Graphics.Clear(Fns.Work(1)); }
            public void Tick() { }
            public void Render() { }
        }
        """;

    [Fact]
    public void TheNativeInterpreterIsUsedWhenItsLibraryIsThere()
    {
        Assert.True(NativeEngine.Available, "native/bin/<rid>/ztx16vm library did not load");
        Assert.Equal(Environment.GetEnvironmentVariable("ZTX16_VM") == "managed" ? "managed" : "native", VmInstance.Backend);
    }

    [Fact]
    public void BothInterpretersComputeTheSameAndTheNativeOneIsTimed()
    {
        (long managedResult, double managed) = Measure(false);
        (long nativeResult, double native) = Measure(true);
        output.WriteLine($"managed: {managed:F1} ms/tick, native: {native:F1} ms/tick, speed-up {managed / native:F2}x");
        Assert.Equal(managedResult, nativeResult);
    }

    private static (long Result, double Milliseconds) Measure(bool native)
    {
        NativeEngine.Override = native;
        try
        {
            VmModule module = CartridgeCompiler.Translate(Workload, optimize: true);
            int index = module.Functions.ToList().FindIndex(f => f.Name == "Fns.Work");
            var syscalls = new SyscallTable().Add("graphics.clear", VmSignature.Of(null, VmType.I32), _ => 0);
            var instance = new VmInstance(Verifier.Verify(module), syscalls);
            Assert.Equal(native ? "native" : "managed", instance.InstanceBackend);
            long result = instance.Invoke(index, [1]); // warm-up (JIT of the managed interpreter)
            var watch = Stopwatch.StartNew();
            const int ticks = 10;
            for (int i = 0; i < ticks; i++)
            {
                result += instance.Invoke(index, [1]);
            }

            watch.Stop();
            return (result, watch.Elapsed.TotalMilliseconds / ticks);
        }
        finally
        {
            NativeEngine.Override = null;
        }
    }
}
