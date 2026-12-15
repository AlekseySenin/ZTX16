namespace ZTX16.Platform.Graphics;

/// <summary>
/// The ZTX16 graphics hardware: a logical display of the cartridge's screen size (384×256 by default; 64..512
/// per side in steps of 8), a global 32-entry palette,
/// eight Graphics Layers and eight Display Layers mapped 1:1 onto them.
/// </summary>
public sealed class GraphicsSystem
{
    /// <summary>Default screen width in pixels.</summary>
    public const int DefaultScreenWidth = 384;

    /// <summary>Default screen height in pixels.</summary>
    public const int DefaultScreenHeight = 256;

    /// <summary>Smallest screen side in pixels.</summary>
    public const int MinScreenSize = 64;

    /// <summary>Largest screen side in pixels.</summary>
    public const int MaxScreenSize = 512;

    /// <summary>Screen sides are multiples of this many pixels.</summary>
    public const int ScreenStep = 8;

    /// <summary>True if <paramref name="width"/>×<paramref name="height"/> is a supported screen size.</summary>
    public static bool IsValidScreenSize(int width, int height) => IsValidSide(width) && IsValidSide(height);

    private static bool IsValidSide(int side) => side >= MinScreenSize && side <= MaxScreenSize && side % ScreenStep == 0;

    /// <summary>Logical display width in pixels.</summary>
    public int ScreenWidth { get; private set; }

    /// <summary>Logical display height in pixels.</summary>
    public int ScreenHeight { get; private set; }

    /// <summary>
    /// Changes the screen size of a running machine (the system apps, when the settings change it): every layer
    /// keeps its size in screens and is cleared; display origins and the palette stay.
    /// </summary>
    internal void ResizeScreen(int screenWidth, int screenHeight)
    {
        if (!IsValidScreenSize(screenWidth, screenHeight))
        {
            throw new ArgumentOutOfRangeException(nameof(screenWidth), $"Screen size {screenWidth}×{screenHeight} is not supported.");
        }

        ScreenWidth = screenWidth;
        ScreenHeight = screenHeight;
        foreach (GraphicsLayer layer in _layers)
        {
            layer.ResizeScreen(screenWidth, screenHeight);
        }
    }

    /// <summary>Number of physical layers.</summary>
    public const int LayerCount = 8;

    private readonly GraphicsLayer[] _layers = new GraphicsLayer[LayerCount];
    private readonly DisplayLayer[] _displayLayers = new DisplayLayer[LayerCount];

    internal GraphicsSystem(int screenWidth = DefaultScreenWidth, int screenHeight = DefaultScreenHeight)
    {
        if (!IsValidScreenSize(screenWidth, screenHeight))
        {
            throw new ArgumentOutOfRangeException(nameof(screenWidth), $"Screen size {screenWidth}×{screenHeight}: each side must be {MinScreenSize}..{MaxScreenSize} pixels in steps of {ScreenStep}.");
        }

        ScreenWidth = screenWidth;
        ScreenHeight = screenHeight;
        for (int i = 0; i < LayerCount; i++)
        {
            _layers[i] = new GraphicsLayer(i, screenWidth, screenHeight);
            _displayLayers[i] = new DisplayLayer(_layers[i]);
        }

        Layers = Array.AsReadOnly(_layers);
        DisplayLayers = Array.AsReadOnly(_displayLayers);
    }

    /// <summary>The global runtime palette.</summary>
    public Palette Palette { get; } = Palette.CreateDefault();

    /// <summary>Graphics Layers 0 (lowest) through 7 (highest).</summary>
    public IReadOnlyList<GraphicsLayer> Layers { get; }

    /// <summary>Display Layers 0 through 7; Display Layer N exposes Graphics Layer N.</summary>
    public IReadOnlyList<DisplayLayer> DisplayLayers { get; }

    /// <summary>Replaces every palette entry with the entries of <paramref name="palette"/>.</summary>
    public void SetPalette(Palette palette) => Palette.CopyFrom(palette);

    /// <summary>Clears every Graphics Layer to ColorIndex 0.</summary>
    public void ClearLayers()
    {
        foreach (GraphicsLayer layer in _layers)
        {
            layer.Clear();
        }
    }

    /// <summary>
    /// Composes the final image as ColorIndex values into <paramref name="frame"/>,
    /// which must hold ScreenWidth × ScreenHeight entries in ZTX16 row order (row 0 = bottom).
    /// For each pixel the highest enabled layer with a non-zero value wins; if none,
    /// the result is 0 (backdrop).
    /// </summary>
    internal void Compose(Span<byte> frame)
    {
        if (frame.Length != ScreenWidth * ScreenHeight)
        {
            throw new ArgumentException("Frame must hold exactly ScreenWidth × ScreenHeight entries.", nameof(frame));
        }

        // Bottom layer up: the lowest enabled layer is copied as it is (its 0s are the backdrop), each higher one
        // is laid over it where it is not transparent. Rows go in pieces where a layer wraps around.
        for (int y = 0; y < ScreenHeight; y++)
        {
            Span<byte> outRow = frame.Slice(y * ScreenWidth, ScreenWidth);
            bool first = true;

            for (int layerIndex = 0; layerIndex < LayerCount; layerIndex++)
            {
                DisplayLayer display = _displayLayers[layerIndex];
                if (!display.Enabled)
                {
                    continue;
                }

                GraphicsLayer layer = display.Source;
                int width = layer.Width;
                int sourceY = Wrap(display.OriginY + y, layer.Height);
                ReadOnlySpan<byte> sourceRow = layer.Pixels.Slice(sourceY * width, width);
                int sourceX = Wrap(display.OriginX, width);

                for (int x = 0; x < ScreenWidth;)
                {
                    int count = Math.Min(width - sourceX, ScreenWidth - x);
                    if (first)
                    {
                        sourceRow.Slice(sourceX, count).CopyTo(outRow.Slice(x, count));
                    }
                    else
                    {
                        Overlay(sourceRow.Slice(sourceX, count), outRow.Slice(x, count));
                    }

                    x += count;
                    sourceX = 0;
                }

                first = false;
            }

            if (first)
            {
                outRow.Clear();
            }
        }
    }

    // Copies the non-transparent bytes of source over target (same length), many at a time where the CPU can.
    private static void Overlay(ReadOnlySpan<byte> source, Span<byte> target)
    {
        int i = 0;
        if (System.Numerics.Vector.IsHardwareAccelerated)
        {
            int step = System.Numerics.Vector<byte>.Count;
            for (; i <= source.Length - step; i += step)
            {
                var s = new System.Numerics.Vector<byte>(source.Slice(i, step));
                var t = new System.Numerics.Vector<byte>(target.Slice(i, step));
                System.Numerics.Vector.ConditionalSelect(System.Numerics.Vector.Equals(s, System.Numerics.Vector<byte>.Zero), t, s)
                    .CopyTo(target.Slice(i, step));
            }
        }

        for (; i < source.Length; i++)
        {
            byte value = source[i];
            if (value != Palette.Transparent)
            {
                target[i] = value;
            }
        }
    }

    /// <summary>
    /// Converts a composed ColorIndex frame into 32-bit ARGB pixels in host row order
    /// (top row first). Index 0 is drawn with the backdrop color at palette entry 0.
    /// </summary>
    internal void ConvertToArgb(ReadOnlySpan<byte> frame, Span<uint> argb)
    {
        int count = ScreenWidth * ScreenHeight;
        if (frame.Length != count || argb.Length != count)
        {
            throw new ArgumentException("Frame and output must hold exactly ScreenWidth × ScreenHeight entries.");
        }

        Span<uint> lookup = stackalloc uint[Palette.Size];
        for (int i = 0; i < Palette.Size; i++)
        {
            lookup[i] = Palette.GetColor(i).ToArgb32();
        }

        for (int y = 0; y < ScreenHeight; y++)
        {
            ReadOnlySpan<byte> sourceRow = frame.Slice(y * ScreenWidth, ScreenWidth);
            Span<uint> targetRow = argb.Slice((ScreenHeight - 1 - y) * ScreenWidth, ScreenWidth);
            for (int x = 0; x < ScreenWidth; x++)
            {
                targetRow[x] = lookup[sourceRow[x]];
            }
        }
    }

    private static int Wrap(int value, int size)
    {
        int result = value % size;
        return result < 0 ? result + size : result;
    }
}
