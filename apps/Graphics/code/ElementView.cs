using ZTX16;

namespace ZTX16Graphics;

/// <summary>
/// The element view: in the region, sprite and animation modes the big area on the right shows only the edited
/// element (the region, the sprite, or the animation's current frame), enlarged to fit and painted with the same
/// tools as the main screen. The whole tilemap comes back there while SWAP or SELECT picks tiles from it.
/// </summary>
public sealed partial class Editor
{
    private bool _paintInView;          // the current stroke or selection started in the element view
    private bool _lastElementView;

    private bool ElementView() => _mode != ModeMap && !_creating && !_swapTool && !_rectTool;

    private int ElementZoom() => Clamp(Min(ViewWidth / ContentWidth(), ViewHeight / ContentHeight()), 1, 32);

    // Visible content (the element is clipped to the view when it is larger even at 1×).
    private int ElementVisibleWidth() => Min(ContentWidth(), ViewWidth / ElementZoom());

    private int ElementVisibleHeight() => Min(ContentHeight(), ViewHeight / ElementZoom());

    // Lower-left corner of the element on the screen: centred in the view.
    private int ElementX() => ViewX + ((ViewWidth - (ElementVisibleWidth() * ElementZoom())) / 2);

    private int ElementY() => ViewY + ((ViewHeight - (ElementVisibleHeight() * ElementZoom())) / 2);

    // The view's background changes with the view: the checkerboard follows the element.
    private void CheckElementViewChange()
    {
        bool now = ElementView();
        if (now != _lastElementView)
        {
            _lastElementView = now;
            _backgroundDirty = true;
        }
    }

    private void DrawElementBackground()
    {
        int zoom = ElementZoom();
        Graphics.FillRect(Back, ViewX, ViewY, ViewWidth, ViewHeight, _theme.Panel);
        Checker(ElementX(), ElementY(), ElementVisibleWidth() * zoom, ElementVisibleHeight() * zoom, Max(2, zoom / 2));
    }

    private void DrawElement(byte[] pixels)
    {
        int zoom = ElementZoom(), x = ElementX(), y = ElementY();
        int w = ElementVisibleWidth(), h = ElementVisibleHeight();
        if (SpriteView())
        {
            DrawComposed(pixels, x, y, zoom, 0, 0, w, h);
        }
        else
        {
            Graphics.DrawPixels(Pixels, x, y, pixels, Image.Size, _selTileX * Tile, _selTileY * Tile, w, h, zoom, true);
        }
    }

    private void DrawElementOverlays()
    {
        int zoom = ElementZoom(), x = ElementX(), y = ElementY();
        int w = ElementVisibleWidth() * zoom, h = ElementVisibleHeight() * zoom;
        if (_grid)
        {
            for (int gx = Tile * zoom; gx < w; gx += Tile * zoom)
            {
                Graphics.FillRect(Ui, x + gx, y, 1, h, _theme.Mid);
            }

            for (int gy = Tile * zoom; gy < h; gy += Tile * zoom)
            {
                Graphics.FillRect(Ui, x, y + gy, w, 1, _theme.Mid);
            }
        }

        Outline(Ui, x - 1, y - 1, w + 2, h + 2, ViewX, ViewY, ViewWidth, ViewHeight, _theme.Mid);
        if (_hasSelection)
        {
            Outline(Ui, x + (_selX * zoom) - 1, y + (_selY * zoom) - 1, (_selWidth * zoom) + 2, (_selHeight * zoom) + 2,
                ViewX, ViewY, ViewWidth, ViewHeight, (_blink / 10) % 2 == 0 ? _theme.Accent : _theme.Dark);
        }

        int mx = Input.MouseX, my = Input.MouseY;
        if (_panel != PanelNone || !In(mx, my, ViewX, ViewY, ViewWidth, ViewHeight))
        {
            return;
        }

        int cx = x + (FloorDiv(mx - x, zoom) * zoom), cy = y + (FloorDiv(my - y, zoom) * zoom);
        if (_pasting)
        {
            PreviewPaste(cx, cy, zoom, ViewX, ViewY, ViewWidth, ViewHeight);
        }
        else if (_tool == ToolBrush || _tool == ToolEraser)
        {
            int half = (_brushSize - 1) / 2;
            int bx = cx - (half * zoom), by = cy - (half * zoom);
            if (_roundBrush && _brushSize > 2)
            {
                BrushShapeOutline(bx, by, zoom, ViewX, ViewY, ViewWidth, ViewHeight, _theme.Light);
            }
            else
            {
                Outline(Ui, bx, by, _brushSize * zoom, _brushSize * zoom, ViewX, ViewY, ViewWidth, ViewHeight, _theme.Light);
            }
        }
    }
}
