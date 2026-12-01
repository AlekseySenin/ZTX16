using ZTX16;
using ZTX16.Collections;

namespace ZTX16Graphics;

/// <summary>
/// The tilemap being edited: 256×256 ColorIndex pixels (row 0 at the bottom, like ZTX16 coordinates), with
/// undo/redo snapshots and the pixel operations of the tools.
/// </summary>
public sealed class Image
{
    public const int Size = 256;
    private const int MaxUndo = 40;

    private readonly List<byte[]> _undo = new();
    private readonly List<byte[]> _redo = new();

    public Image()
    {
        Pixels = new byte[Size * Size];
    }

    /// <summary>The pixels: index (y * 256) + x, y = 0 at the bottom.</summary>
    public byte[] Pixels { get; private set; }

    /// <summary>True if changed since loading or saving.</summary>
    public bool Modified { get; set; }

    /// <summary>Replaces all pixels (history cleared).</summary>
    public void Load(byte[] pixels)
    {
        Pixels = pixels;
        Modified = false;
        _undo.Clear();
        _redo.Clear();
    }

    /// <summary>Remembers the current pixels before a change (one undo step).</summary>
    public void Snapshot()
    {
        _undo.Add(Copy(Pixels));
        if (_undo.Count > MaxUndo)
        {
            _undo.RemoveAt(0);
        }

        _redo.Clear();
        Modified = true;
    }

    public bool Undo() => Swap(_undo, _redo);

    public bool Redo() => Swap(_redo, _undo);

    private bool Swap(List<byte[]> from, List<byte[]> to)
    {
        if (from.Count == 0)
        {
            return false;
        }

        to.Add(Pixels);
        Pixels = from[from.Count - 1];
        from.RemoveAt(from.Count - 1);
        Modified = true;
        return true;
    }

    public int Get(int x, int y) => x < 0 || y < 0 || x >= Size || y >= Size ? 0 : Pixels[(y * Size) + x];

    public void Set(int x, int y, int color)
    {
        if (x >= 0 && y >= 0 && x < Size && y < Size)
        {
            Pixels[(y * Size) + x] = (byte)color;
        }
    }

    /// <summary>Writes pixels at (x, y), clipped to the image (and, if transparent, skipping index 0).</summary>
    public void Write(byte[] data, int width, int height, int x, int y, bool transparent)
    {
        for (int row = 0; row < height; row++)
        {
            for (int col = 0; col < width; col++)
            {
                int value = data[(row * width) + col];
                if (!(transparent && value == 0))
                {
                    Set(x + col, y + row, value);
                }
            }
        }
    }

    /// <summary>Mirrors a pixel block left–right.</summary>
    public static byte[] FlipX(byte[] data, int width, int height)
    {
        byte[] result = new byte[data.Length];
        for (int row = 0; row < height; row++)
        {
            for (int col = 0; col < width; col++)
            {
                result[(row * width) + col] = data[(row * width) + (width - 1 - col)];
            }
        }

        return result;
    }

    /// <summary>Mirrors a pixel block top–bottom.</summary>
    public static byte[] FlipY(byte[] data, int width, int height)
    {
        byte[] result = new byte[data.Length];
        for (int row = 0; row < height; row++)
        {
            for (int col = 0; col < width; col++)
            {
                result[(row * width) + col] = data[((height - 1 - row) * width) + col];
            }
        }

        return result;
    }

    /// <summary>Rotates a pixel block 90° counter-clockwise; the result is height × width.</summary>
    public static byte[] Rotate(byte[] data, int width, int height)
    {
        byte[] result = new byte[data.Length];
        for (int row = 0; row < height; row++)
        {
            for (int col = 0; col < width; col++)
            {
                // (col, row) → (height - 1 - row, col) in a block 'height' wide.
                result[(col * height) + (height - 1 - row)] = data[(row * width) + col];
            }
        }

        return result;
    }

    public static byte[] Copy(byte[] data)
    {
        byte[] result = new byte[data.Length];
        for (int i = 0; i < data.Length; i++)
        {
            result[i] = data[i];
        }

        return result;
    }

    /// <summary>True if cell (dx, dy) of a size×size brush lies inside its circle (sizes 1–2 are full squares).</summary>
    public static bool InCircle(int dx, int dy, int size)
    {
        if (size <= 2)
        {
            return true;
        }

        // Doubled coordinates around the centre, compared with the doubled radius.
        int cx = (2 * dx) - (size - 1), cy = (2 * dy) - (size - 1);
        return (cx * cx) + (cy * cy) <= (size * size) + 1;
    }

    private static int Abs(int value) => value < 0 ? -value : value;
}
