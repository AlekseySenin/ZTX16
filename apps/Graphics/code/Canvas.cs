using ZTX16;

namespace ZTX16Graphics;

/// <summary>
/// The canvas the main screen's tools paint on: in the tilemap and region modes the selected region's pixels; in
/// the sprite and animation modes the sprite as shown, each canvas pixel being a pixel of the tile the sprite shows
/// there — painting a sprite edits the tilemap tiles it uses (a tile used twice changes in both places).
/// Canvas coordinates: (0, 0) at the lower-left, <see cref="ContentWidth"/> × <see cref="ContentHeight"/> pixels.
/// </summary>
public sealed partial class Editor
{
    private int[] _canvasTiles = new int[1];

    /// <summary>Captures the tiles shown now; call before a canvas operation.</summary>
    private void BeginCanvas()
    {
        if (SpriteView())
        {
            _canvasTiles = ShownTiles();
        }
    }

    // Tilemap pixel of canvas pixel (cx, cy), or -1 outside the canvas.
    private int CanvasIndex(int cx, int cy)
    {
        if (cx < 0 || cy < 0 || cx >= ContentWidth() || cy >= ContentHeight())
        {
            return -1;
        }

        if (!SpriteView())
        {
            return (((_selTileY * Tile) + cy) * Image.Size) + (_selTileX * Tile) + cx;
        }

        int id = _canvasTiles[((cy / Tile) * _sprWidth) + (cx / Tile)];
        int tx = ((id % TilesPerSide) * Tile) + (cx % Tile), ty = ((id / TilesPerSide) * Tile) + (cy % Tile);
        return (ty * Image.Size) + tx;
    }

    private int CanvasGet(int cx, int cy)
    {
        int index = CanvasIndex(cx, cy);
        return index < 0 ? 0 : _image.Pixels[index];
    }

    private void CanvasSet(int cx, int cy, int color)
    {
        int index = CanvasIndex(cx, cy);
        if (index >= 0)
        {
            _image.Pixels[index] = (byte)color;
        }
    }

    private void CanvasBrush(int cx, int cy, int color)
    {
        int size = _brushSize;
        int half = (size - 1) / 2;
        for (int dy = 0; dy < size; dy++)
        {
            for (int dx = 0; dx < size; dx++)
            {
                if (!_roundBrush || Image.InCircle(dx, dy, size))
                {
                    CanvasSet(cx - half + dx, cy - half + dy, color);
                }
            }
        }
    }

    // Brushes along the line (Bresenham), so fast strokes leave no gaps.
    private void CanvasLine(int x0, int y0, int x1, int y1, int color)
    {
        int dx = Abs(x1 - x0), dy = -Abs(y1 - y0);
        int sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1;
        int error = dx + dy;
        while (true)
        {
            CanvasBrush(x0, y0, color);
            if (x0 == x1 && y0 == y1)
            {
                return;
            }

            int e2 = 2 * error;
            if (e2 >= dy)
            {
                error += dy;
                x0 += sx;
            }

            if (e2 <= dx)
            {
                error += dx;
                y0 += sy;
            }
        }
    }

    // Flood fill (4-connected) from (x, y), or with global every pixel of that colour on the canvas.
    private void CanvasFill(int x, int y, int color, bool global)
    {
        int target = CanvasGet(x, y);
        if (target == color)
        {
            return;
        }

        int w = ContentWidth(), h = ContentHeight();
        if (global)
        {
            for (int py = 0; py < h; py++)
            {
                for (int px = 0; px < w; px++)
                {
                    if (CanvasGet(px, py) == target)
                    {
                        CanvasSet(px, py, color);
                    }
                }
            }

            return;
        }

        byte[] visited = new byte[w * h];
        int[] stack = new int[(w * h) + 4];
        int top = 0;
        stack[top++] = (y * w) + x;
        visited[(y * w) + x] = 1;
        while (top > 0)
        {
            int p = stack[--top];
            int px = p % w, py = p / w;
            CanvasSet(px, py, color);
            top = Visit(px - 1, py, w, h, target, visited, stack, top);
            top = Visit(px + 1, py, w, h, target, visited, stack, top);
            top = Visit(px, py - 1, w, h, target, visited, stack, top);
            top = Visit(px, py + 1, w, h, target, visited, stack, top);
        }
    }

    private int Visit(int x, int y, int w, int h, int target, byte[] visited, int[] stack, int top)
    {
        if (x < 0 || y < 0 || x >= w || y >= h)
        {
            return top;
        }

        int p = (y * w) + x;
        if (visited[p] != 0 || CanvasGet(x, y) != target)
        {
            return top;
        }

        visited[p] = 1;
        stack[top] = p;
        return top + 1;
    }

    private byte[] CanvasRead(int x, int y, int width, int height)
    {
        byte[] result = new byte[width * height];
        for (int row = 0; row < height; row++)
        {
            for (int col = 0; col < width; col++)
            {
                result[(row * width) + col] = (byte)CanvasGet(x + col, y + row);
            }
        }

        return result;
    }

    private void CanvasWrite(byte[] data, int width, int height, int x, int y, bool transparent)
    {
        for (int row = 0; row < height; row++)
        {
            for (int col = 0; col < width; col++)
            {
                int value = data[(row * width) + col];
                if (!(transparent && value == 0))
                {
                    CanvasSet(x + col, y + row, value);
                }
            }
        }
    }

    private void CanvasClear(int x, int y, int width, int height, int color)
    {
        for (int row = 0; row < height; row++)
        {
            for (int col = 0; col < width; col++)
            {
                CanvasSet(x + col, y + row, color);
            }
        }
    }
}
