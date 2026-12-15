using ZTX16;

namespace ZTX16Graphics;

/// <summary>
/// The tilemap view: the whole tilemap at its own zoom (slider or wheel) with scrollbars, where tile blocks are
/// picked (in MAP mode the block is the work area's content), copied (COPY) and stamped (PASTE) on the tilemap; and
/// the work area: the edited element, centred and zoomed. The swap button (or Tab) exchanges the big area and the
/// small panel between them.
/// </summary>
public sealed partial class Editor
{
    private const int MinViewZoom = 1, MaxViewZoom = 8;
    private const int TileCopyX = 64, TilePasteX = 77, TileButtonWidth = 12;   // in the AREA row

    private int _viewZoom = 1;

    // Tile clipboard (pixels of a block of whole tiles) and the tile paste mode.
    private byte[] _tileClip = new byte[0];
    private int _tileClipWidth, _tileClipHeight;           // in tiles
    private bool _tilePasting;

    // Work area: the content's last size and zoom, to redraw the background when they change.
    private int _lastContentWidth = -1, _lastContentHeight, _lastZoom;

    // ---- tilemap view geometry ----------------------------------------------------------------------------

    private int ViewVisibleWidth() => Min(ViewWidth / _viewZoom, Image.Size);

    private int ViewVisibleHeight() => Min(ViewHeight / _viewZoom, Image.Size);

    private int ViewRangeX() => Image.Size - ViewVisibleWidth();

    private int ViewRangeY() => Image.Size - ViewVisibleHeight();

    private int ViewPixelX(int mx) => Clamp(_viewScrollX + FloorDiv(mx - ViewX, _viewZoom), 0, Image.Size - 1);

    private int ViewPixelY(int my) => Clamp(_viewScrollY + FloorDiv(my - ViewY, _viewZoom), 0, Image.Size - 1);

    private int ViewScreenX(int px) => ViewX + ((px - _viewScrollX) * _viewZoom);

    private int ViewScreenY(int py) => ViewY + ((py - _viewScrollY) * _viewZoom);

    // Zoom keeping the tilemap pixel under (mx, my) in place.
    private void SetViewZoom(int zoom, int mx, int my)
    {
        zoom = Clamp(zoom, MinViewZoom, MaxViewZoom);
        if (zoom == _viewZoom)
        {
            return;
        }

        int px = _viewScrollX + FloorDiv(mx - ViewX, _viewZoom), py = _viewScrollY + FloorDiv(my - ViewY, _viewZoom);
        _viewZoom = zoom;
        _viewScrollX = Clamp(px - ((mx - ViewX) / zoom), 0, ViewRangeX());
        _viewScrollY = Clamp(py - ((my - ViewY) / zoom), 0, ViewRangeY());
    }

    // Scrolls the tilemap view so that the tile block is visible.
    private void ShowTilesInView(int x, int y, int width, int height)
    {
        int px = x * Tile, py = y * Tile, w = width * Tile, h = height * Tile;
        int vw = ViewVisibleWidth(), vh = ViewVisibleHeight();
        if (px + w > _viewScrollX + vw) _viewScrollX = px + w - vw;
        if (px < _viewScrollX) _viewScrollX = px;
        if (py + h > _viewScrollY + vh) _viewScrollY = py + h - vh;
        if (py < _viewScrollY) _viewScrollY = py;
        _viewScrollX = Clamp(_viewScrollX, 0, ViewRangeX());
        _viewScrollY = Clamp(_viewScrollY, 0, ViewRangeY());
    }

    private int ViewZoomFromSlider(int my) =>
        Clamp(MinViewZoom + (((my - ViewY) * MaxViewZoom) / ViewHeight), MinViewZoom, MaxViewZoom);

    private int ViewSliderFromZoom(int zoom) =>
        ViewY + (((zoom - MinViewZoom) * (ViewHeight - 4)) / (MaxViewZoom - MinViewZoom));

    // ---- work area geometry -------------------------------------------------------------------------------

    // Lower-left corner of the content on the screen: centred in the work area while it fits.
    private int WorkX() => MainX + Max(0, (MainWidth - (ContentWidth() * _zoom)) / 2);

    private int WorkY() => MainY + Max(0, (MainHeight - (ContentHeight() * _zoom)) / 2);

    private void CheckWorkChange()
    {
        int w = ContentWidth(), h = ContentHeight();
        if (w != _lastContentWidth || h != _lastContentHeight || _zoom != _lastZoom)
        {
            _lastContentWidth = w;
            _lastContentHeight = h;
            _lastZoom = _zoom;
            ClampMainScroll();
            _backgroundDirty = true;
        }
    }

    // ---- tile clipboard -----------------------------------------------------------------------------------

    private void CopyTileBlock()
    {
        int bx, by, bw, bh;
        Block(out bx, out by, out bw, out bh);
        int w = bw * Tile, h = bh * Tile;
        _tileClip = new byte[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                _tileClip[(y * w) + x] = (byte)_image.Get((bx * Tile) + x, (by * Tile) + y);
            }
        }

        _tileClipWidth = bw;
        _tileClipHeight = bh;
        Status("Copied " + Size(_tileClipWidth, _tileClipHeight) + " tiles: PASTE, then click the tilemap");
    }

    private void StartTilePaste()
    {
        if (_tileClip.Length == 0)
        {
            Status("Select tiles on the tilemap and COPY them first");
            return;
        }

        _tilePasting = true;
        _pasting = false;
        Status("Click the tilemap to paste " + Size(_tileClipWidth, _tileClipHeight) + " tiles (Esc cancels)");
    }

    private static string Size(int width, int height) => width.ToString() + "X" + height.ToString();

    // The block's lower-left tile under tilemap pixel (px, py), kept inside the tilemap.
    private int PasteTileX(int px) => Clamp(px / Tile, 0, TilesPerSide - _tileClipWidth);

    private int PasteTileY(int py) => Clamp(py / Tile, 0, TilesPerSide - _tileClipHeight);

    private void PasteTiles(int tileX, int tileY)
    {
        _image.Snapshot();
        _image.Write(_tileClip, _tileClipWidth * Tile, _tileClipHeight * Tile, tileX * Tile, tileY * Tile, false);
        _tilePasting = false;                              // one shot: PASTE again for another copy
        SetBlock(tileX, tileY, _tileClipWidth, _tileClipHeight);
        Status("Pasted at tile " + tileX.ToString() + "," + tileY.ToString() + "  (PASTE again for another copy)");
    }

    private void TileButtonClick(int mx)
    {
        if (mx >= TileCopyX && mx < TileCopyX + TileButtonWidth)
        {
            CopyTileBlock();
        }
        else if (mx >= TilePasteX && mx < TilePasteX + TileButtonWidth)
        {
            if (_tilePasting)
            {
                _tilePasting = false;
            }
            else
            {
                StartTilePaste();
            }
        }
    }

    // ---- drawing ------------------------------------------------------------------------------------------

    private void DrawTileButtons()
    {
        DrawIconButton(TileCopyX, AreaY, ActionCopy, false);
        DrawIconButton(TilePasteX, AreaY, ActionPaste, _tilePasting);
    }

    private void DrawIconButton(int x, int y, int icon, bool on)
    {
        Graphics.FillRect(Ui, x, y, TileButtonWidth, 8, on ? _theme.Accent : _theme.Mid);
        byte[] art = on ? Recolored(icon, _theme.Dark) : _icons[icon];
        Graphics.DrawPixels(Ui, x + ((TileButtonWidth - 7) / 2), y + 1, art, 7, 0, 0, 7, 7, 1, true);
    }

    private void DrawTilemap(byte[] pixels)
    {
        Graphics.DrawPixels(Pixels, ViewX, ViewY, pixels, Image.Size, _viewScrollX, _viewScrollY,
            ViewVisibleWidth(), ViewVisibleHeight(), _viewZoom, true);
    }

    private void DrawTilemapOverlays()
    {
        int right = ViewX + (ViewVisibleWidth() * _viewZoom), top = ViewY + (ViewVisibleHeight() * _viewZoom);
        if (_grid)
        {
            for (int px = ((_viewScrollX / Tile) + 1) * Tile; ViewScreenX(px) < right; px += Tile)
            {
                Graphics.FillRect(Ui, ViewScreenX(px), ViewY, 1, top - ViewY, _theme.Mid);
            }

            for (int py = ((_viewScrollY / Tile) + 1) * Tile; ViewScreenY(py) < top; py += Tile)
            {
                Graphics.FillRect(Ui, ViewX, ViewScreenY(py), right - ViewX, 1, _theme.Mid);
            }
        }

        // The region (steady) and the selected tile block (blinking).
        int tile = Tile * _viewZoom;
        if (_mode == ModeRegion && !_creating)
        {
            Outline(Ui, ViewScreenX(_selTileX * Tile) - 1, ViewScreenY(_selTileY * Tile) - 1, (_selTileWidth * tile) + 2, (_selTileHeight * tile) + 2,
                ViewX, ViewY, ViewWidth, ViewHeight, _theme.Mid);
        }

        int bx, by, bw, bh;
        Block(out bx, out by, out bw, out bh);
        Outline(Ui, ViewScreenX(bx * Tile) - 1, ViewScreenY(by * Tile) - 1, (bw * tile) + 2, (bh * tile) + 2,
            ViewX, ViewY, ViewWidth, ViewHeight, (_blink / 15) % 2 == 0 ? _theme.Accent : _theme.Light);

        int mx = Input.MouseX, my = Input.MouseY;
        if (_panel != PanelNone || !In(mx, my, ViewX, ViewY, ViewWidth, ViewHeight))
        {
            return;
        }

        int tx = ViewPixelX(mx), ty = ViewPixelY(my);
        if (_tilePasting)
        {
            int x = ViewScreenX(PasteTileX(tx) * Tile), y = ViewScreenY(PasteTileY(ty) * Tile);
            int w = Min(_tileClipWidth * Tile, (ViewX + ViewWidth - x) / _viewZoom), h = Min(_tileClipHeight * Tile, (ViewY + ViewHeight - y) / _viewZoom);
            if (w > 0 && h > 0)
            {
                Graphics.DrawPixels(Ui, x, y, _tileClip, _tileClipWidth * Tile, 0, 0, w, h, _viewZoom, false);
            }

            Outline(Ui, x - 1, y - 1, (_tileClipWidth * tile) + 2, (_tileClipHeight * tile) + 2, ViewX, ViewY, ViewWidth, ViewHeight, _theme.Accent);
        }
        else if (_pasting)
        {
            PreviewPaste(ViewScreenX(tx), ViewScreenY(ty), _viewZoom, ViewX, ViewY, ViewWidth, ViewHeight);
        }
    }

    private void DrawViewZoomSlider()
    {
        Graphics.FillRect(Ui, MapZoomX, ViewY, ZoomWidth, ViewHeight, _theme.Dark);
        Graphics.FillRect(Ui, MapZoomX + 2, ViewY + 1, 2, ViewHeight - 2, _theme.Mid);
        Graphics.FillRect(Ui, MapZoomX, ViewSliderFromZoom(_viewZoom), ZoomWidth, 4, _theme.Accent);
    }

    // Tile grid and outline of the content in the work area.
    private void DrawWorkOverlays()
    {
        int x = WorkX(), y = WorkY();
        int w = Min(MainWidth / _zoom, ContentWidth() - _mainScrollX) * _zoom;
        int h = Min(MainHeight / _zoom, ContentHeight() - _mainScrollY) * _zoom;
        if (_grid)
        {
            for (int px = ((_mainScrollX / Tile) + 1) * Tile; (px - _mainScrollX) * _zoom < w; px += Tile)
            {
                Graphics.FillRect(Ui, x + ((px - _mainScrollX) * _zoom), y, 1, h, _theme.Mid);
            }

            for (int py = ((_mainScrollY / Tile) + 1) * Tile; (py - _mainScrollY) * _zoom < h; py += Tile)
            {
                Graphics.FillRect(Ui, x, y + ((py - _mainScrollY) * _zoom), w, 1, _theme.Mid);
            }
        }

        Outline(Ui, x - 1, y - 1, w + 2, h + 2, MainX, MainY, MainWidth, MainHeight, _theme.Mid);
    }
    // ---- tile blocks, panel swap --------------------------------------------------------------------------

    // The tile block that clicks on the tilemap, the AREA buttons, the arrows and COPY work with: in the MAP mode the
    // selected area (the work area's content); in the other modes a separate pick that leaves the region, sprite and
    // animation alone (those change only with SELECT and SWAP).
    private int _pickX, _pickY, _pickWidth = 1, _pickHeight = 1;

    private bool PicksTiles() => _mode != ModeMap && !_creating;

    private void Block(out int x, out int y, out int width, out int height)
    {
        bool pick = PicksTiles();
        x = pick ? _pickX : _selTileX;
        y = pick ? _pickY : _selTileY;
        width = pick ? _pickWidth : _selTileWidth;
        height = pick ? _pickHeight : _selTileHeight;
    }

    private void SetBlock(int x, int y, int width, int height)
    {
        if (!PicksTiles())
        {
            SelectTiles(x, y, width, height);
            return;
        }

        _pickWidth = Clamp(width, 1, TilesPerSide);
        _pickHeight = Clamp(height, 1, TilesPerSide);
        _pickX = Clamp(x, 0, TilesPerSide - _pickWidth);
        _pickY = Clamp(y, 0, TilesPerSide - _pickHeight);
        ShowTilesInView(_pickX, _pickY, _pickWidth, _pickHeight);
    }

    private void MoveBlock(int dx, int dy)
    {
        int x, y, w, h;
        Block(out x, out y, out w, out h);
        SetBlock(x + dx, y + dy, w, h);
    }

    // Exchanges the tilemap view and the work area between the big area and the small panel.
    private void SwapPanels()
    {
        _swapped = !_swapped;
        _dragBar = 0;
        if (SpriteView())
        {
            FitSprite();
        }
        else
        {
            FitRegion();
        }

        _viewScrollX = Clamp(_viewScrollX, 0, ViewRangeX());
        _viewScrollY = Clamp(_viewScrollY, 0, ViewRangeY());
        int x, y, w, h;
        Block(out x, out y, out w, out h);
        ShowTilesInView(x, y, w, h);
        _backgroundDirty = true;
    }

    private void FitRegion()
    {
        int fit = Min(MainWidth / (_selTileWidth * Tile), MainHeight / (_selTileHeight * Tile));
        _zoom = Clamp(fit, MinZoom, MaxZoom);
        _mainScrollX = 0;
        _mainScrollY = 0;
        _backgroundDirty = true;
    }

    // The swap button at the right end of the toolbar.
    private const int SwapButtonWidth = 10;
    private static int SwapButtonX => Graphics.ScreenWidth - 11;

    private void DrawSwapButton()
    {
        int mx = Input.MouseX, my = Input.MouseY;
        bool hover = my >= ToolbarY && mx >= SwapButtonX && mx < SwapButtonX + SwapButtonWidth;
        bool on = hover || _swapped;
        Graphics.FillRect(Ui, SwapButtonX, ToolbarY + 1, SwapButtonWidth, 9, on ? _theme.Accent : _theme.Panel);
        Graphics.DrawPixels(Ui, SwapButtonX + 2, ToolbarY + 2, on ? Recolored(IconSwap, _theme.Dark) : _icons[IconSwap], 7, 0, 0, 7, 7, 1, true);
    }
}
