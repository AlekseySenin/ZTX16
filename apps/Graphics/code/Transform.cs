using ZTX16;

namespace ZTX16Graphics;

/// <summary>
/// The TRANSFORM tool (T): moves and scales the selected area. In the work area it works on the pixel selection
/// (dragging elsewhere selects, as SELECT does); on the tilemap on the selected tile block, in whole tiles. Drag
/// inside the area to move it, drag one of its corner handles to scale it (nearest pixel); the pixels are lifted
/// on the press (their place becomes 0) and put down on the release, one undo step for the whole drag.
/// </summary>
public sealed partial class Editor
{
    private const int XfNone = 0, XfMove = 1, XfScale = 2;

    private int _xf;                        // the drag in progress
    private bool _xfMap;                    // on the tilemap (units are tiles) or in the work area (pixels)
    private byte[] _xfData = new byte[0];   // the lifted pixels
    private int _xfDataWidth, _xfDataHeight;
    private int _xfX, _xfY, _xfWidth, _xfHeight;     // the target rectangle, in units
    private int _xfGrabX, _xfGrabY;                  // move: the mouse unit relative to the rectangle
    private int _xfFixX, _xfFixY;                    // scale: the corner unit that stays

    private int XfUnit() => _xfMap ? Tile : 1;

    private int XfBoundsWidth() => _xfMap ? TilesPerSide : ContentWidth();

    private int XfBoundsHeight() => _xfMap ? TilesPerSide : ContentHeight();

    // Screen rectangle of a rectangle in units of the given space.
    private int XfScreenX(bool map, int x) => map ? ViewScreenX(x * Tile) : WorkX() + ((x - _mainScrollX) * _zoom);

    private int XfScreenY(bool map, int y) => map ? ViewScreenY(y * Tile) : WorkY() + ((y - _mainScrollY) * _zoom);

    private int XfZoom(bool map) => map ? Tile * _viewZoom : _zoom;

    // The corner handle of the rectangle within 2 screen pixels of (mx, my): 0 lower-left, 1 lower-right,
    // 2 upper-left, 3 upper-right; -1 none.
    private int XfCornerAt(bool map, int x, int y, int width, int height, int mx, int my)
    {
        int x0 = XfScreenX(map, x), y0 = XfScreenY(map, y);
        int x1 = x0 + (width * XfZoom(map)) - 1, y1 = y0 + (height * XfZoom(map)) - 1;
        for (int corner = 0; corner < 4; corner++)
        {
            int cx = corner % 2 == 0 ? x0 : x1, cy = corner < 2 ? y0 : y1;
            if (Abs(mx - cx) <= 2 && Abs(my - cy) <= 2)
            {
                return corner;
            }
        }

        return -1;
    }

    // A press of the tool on (ux, uy) (units) at screen (mx, my) over the rectangle: starts moving or scaling it.
    // False if the press is outside the rectangle and its handles.
    private bool XfPress(bool map, int x, int y, int width, int height, int ux, int uy, int mx, int my)
    {
        bool inside = ux >= x && uy >= y && ux < x + width && uy < y + height;
        int corner = XfCornerAt(map, x, y, width, height, mx, my);
        if (inside && (width * XfZoom(map) < 8 || height * XfZoom(map) < 8))
        {
            corner = -1;                    // a small area moves from inside; its handles are grabbed just outside
        }
        if (corner < 0 && !inside)
        {
            return false;
        }

        _xfMap = map;
        _xf = corner >= 0 ? XfScale : XfMove;
        _xfX = x;
        _xfY = y;
        _xfWidth = width;
        _xfHeight = height;
        _xfGrabX = ux - x;
        _xfGrabY = uy - y;
        _xfFixX = corner % 2 == 0 ? x + width - 1 : x;
        _xfFixY = corner < 2 ? y + height - 1 : y;

        // Lift the pixels.
        _image.Snapshot();
        int unit = XfUnit();
        _xfDataWidth = width * unit;
        _xfDataHeight = height * unit;
        if (map)
        {
            _xfData = new byte[_xfDataWidth * _xfDataHeight];
            for (int row = 0; row < _xfDataHeight; row++)
            {
                for (int col = 0; col < _xfDataWidth; col++)
                {
                    int px = (x * Tile) + col, py = (y * Tile) + row;
                    _xfData[(row * _xfDataWidth) + col] = (byte)_image.Get(px, py);
                    _image.Set(px, py, 0);
                }
            }
        }
        else
        {
            BeginCanvas();
            _xfData = CanvasRead(x, y, width, height);
            CanvasClear(x, y, width, height, 0);
        }

        Status(_xf == XfMove ? "Moving: release to put it down" : "Scaling: release to put it down");
        return true;
    }

    // The drag: the mouse is on unit (ux, uy) of the transform's space.
    private void XfDrag(int ux, int uy)
    {
        int bw = XfBoundsWidth(), bh = XfBoundsHeight();
        if (_xf == XfMove)
        {
            _xfX = Clamp(ux - _xfGrabX, Min(0, bw - _xfWidth), Max(0, bw - _xfWidth));
            _xfY = Clamp(uy - _xfGrabY, Min(0, bh - _xfHeight), Max(0, bh - _xfHeight));
            return;
        }

        int cx = Clamp(ux, 0, bw - 1), cy = Clamp(uy, 0, bh - 1);
        _xfX = Min(cx, _xfFixX);
        _xfY = Min(cy, _xfFixY);
        _xfWidth = Abs(cx - _xfFixX) + 1;
        _xfHeight = Abs(cy - _xfFixY) + 1;
    }

    // The release: the pixels go down at the target, which becomes the selection.
    private void XfDrop()
    {
        if (_xf == XfNone)
        {
            return;
        }

        int unit = XfUnit();
        int w = _xfWidth * unit, h = _xfHeight * unit;
        byte[] data = ScaleNearest(_xfData, _xfDataWidth, _xfDataHeight, w, h);
        if (_xfMap)
        {
            _image.Write(data, w, h, _xfX * Tile, _xfY * Tile, false);
            SetBlock(_xfX, _xfY, _xfWidth, _xfHeight);
        }
        else
        {
            BeginCanvas();
            CanvasWrite(data, w, h, _xfX, _xfY, _pasteTransparent);
            _selX = Max(0, _xfX);
            _selY = Max(0, _xfY);
            _selWidth = Min(ContentWidth(), _xfX + w) - _selX;
            _selHeight = Min(ContentHeight(), _xfY + h) - _selY;
            _hasSelection = _selWidth > 0 && _selHeight > 0;
        }

        _xf = XfNone;
        Status("");
    }

    private static byte[] ScaleNearest(byte[] data, int width, int height, int newWidth, int newHeight)
    {
        if (newWidth == width && newHeight == height)
        {
            return data;
        }

        byte[] result = new byte[newWidth * newHeight];
        for (int row = 0; row < newHeight; row++)
        {
            int sy = (row * height) / newHeight;
            for (int col = 0; col < newWidth; col++)
            {
                result[(row * newWidth) + col] = data[(sy * width) + ((col * width) / newWidth)];
            }
        }

        return result;
    }

    // ---- mouse --------------------------------------------------------------------------------------------

    // The work area with the tool: true if the press started a transform (otherwise it selects).
    private bool XfWorkPress(int mx, int my, int px, int py)
    {
        return _hasSelection && XfPress(false, _selX, _selY, _selWidth, _selHeight, px, py, mx, my);
    }

    // The tilemap with the tool: true if the press started a transform of the tile block.
    private bool XfMapPress(int mx, int my, int tx, int ty)
    {
        int x, y, w, h;
        Block(out x, out y, out w, out h);
        return XfPress(true, x, y, w, h, tx / Tile, ty / Tile, mx, my);
    }

    // A drag in progress follows the mouse anywhere on the screen.
    private void XfMouse(int mx, int my)
    {
        if (_xfMap)
        {
            XfDrag(FloorDiv(_viewScrollX + FloorDiv(mx - ViewX, _viewZoom), Tile), FloorDiv(_viewScrollY + FloorDiv(my - ViewY, _viewZoom), Tile));
        }
        else
        {
            XfDrag(_mainScrollX + FloorDiv(mx - WorkX(), _zoom), _mainScrollY + FloorDiv(my - WorkY(), _zoom));
        }
    }

    // ---- drawing ------------------------------------------------------------------------------------------

    private void DrawTransform()
    {
        if (_xf != XfNone)
        {
            int unit = XfUnit();
            int w = _xfWidth * unit, h = _xfHeight * unit;
            byte[] data = ScaleNearest(_xfData, _xfDataWidth, _xfDataHeight, w, h);
            int scale = _xfMap ? _viewZoom : _zoom;
            int x = XfScreenX(_xfMap, _xfX), y = XfScreenY(_xfMap, _xfY);
            int clipX = _xfMap ? ViewX : MainX, clipY = _xfMap ? ViewY : MainY;
            int clipW = _xfMap ? ViewWidth : MainWidth, clipH = _xfMap ? ViewHeight : MainHeight;

            // Only the part inside the area is drawn.
            int skipX = Max(0, (clipX - x + scale - 1) / scale), skipY = Max(0, (clipY - y + scale - 1) / scale);
            int visW = Min(w, (clipX + clipW - x) / scale) - skipX, visH = Min(h, (clipY + clipH - y) / scale) - skipY;
            if (visW > 0 && visH > 0)
            {
                Graphics.DrawPixels(Ui, x + (skipX * scale), y + (skipY * scale), data, w, skipX, skipY, visW, visH, scale, !_xfMap && _pasteTransparent);
            }

            XfFrame(_xfMap, _xfX, _xfY, _xfWidth, _xfHeight);
            return;
        }

        if (_tool != ToolTransform || _pasting || _tilePasting)
        {
            return;
        }

        if (_hasSelection)
        {
            XfFrame(false, _selX, _selY, _selWidth, _selHeight);
        }

        int bx, by, bw, bh;
        Block(out bx, out by, out bw, out bh);
        XfFrame(true, bx, by, bw, bh);
    }

    // The rectangle's outline with its four corner handles.
    private void XfFrame(bool map, int x, int y, int width, int height)
    {
        int clipX = map ? ViewX : MainX, clipY = map ? ViewY : MainY;
        int clipW = map ? ViewWidth : MainWidth, clipH = map ? ViewHeight : MainHeight;
        int x0 = XfScreenX(map, x), y0 = XfScreenY(map, y);
        int w = width * XfZoom(map), h = height * XfZoom(map);
        Outline(Ui, x0 - 1, y0 - 1, w + 2, h + 2, clipX, clipY, clipW, clipH, _theme.Accent);
        for (int corner = 0; corner < 4; corner++)
        {
            int cx = corner % 2 == 0 ? x0 : x0 + w - 1, cy = corner < 2 ? y0 : y0 + h - 1;
            for (int dy = -1; dy <= 1; dy++)
            {
                HLine(Ui, cx - 1, cy + dy, 3, clipX, clipY, clipW, clipH, _theme.Light);
            }
        }
    }
}
