using ZTX16;

namespace ZTX16Graphics;

/// <summary>
/// The tilemap panel (top left): the whole tilemap at its own zoom (slider or wheel) with scrollbars, where tiles,
/// regions and sprite tiles are picked; and the tile clipboard: COPY takes the selected tile block, PASTE stamps it
/// on the tilemap at the clicked tile. The work area on the right shows the edited element (centred, zoomed).
/// </summary>
public sealed partial class Editor
{
    private const int MapZoomX = 86, MapZoomWidth = 6;     // tilemap zoom slider right of its scrollbar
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

    private int ViewVisibleWidth() => ViewWidth / _viewZoom;

    private int ViewVisibleHeight() => ViewHeight / _viewZoom;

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

    private static int ViewZoomFromSlider(int my) =>
        Clamp(MinViewZoom + (((my - ViewY) * MaxViewZoom) / ViewHeight), MinViewZoom, MaxViewZoom);

    private static int ViewSliderFromZoom(int zoom) =>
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
        int w = _selTileWidth * Tile, h = _selTileHeight * Tile;
        _tileClip = new byte[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                _tileClip[(y * w) + x] = (byte)_image.Get((_selTileX * Tile) + x, (_selTileY * Tile) + y);
            }
        }

        _tileClipWidth = _selTileWidth;
        _tileClipHeight = _selTileHeight;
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
        Status("Click the tilemap to paste " + Size(_tileClipWidth, _tileClipHeight) + " tiles (Esc to stop)");
    }

    private static string Size(int width, int height) => width.ToString() + "X" + height.ToString();

    // The block's lower-left tile under tilemap pixel (px, py), kept inside the tilemap.
    private int PasteTileX(int px) => Clamp(px / Tile, 0, TilesPerSide - _tileClipWidth);

    private int PasteTileY(int py) => Clamp(py / Tile, 0, TilesPerSide - _tileClipHeight);

    private void PasteTiles(int tileX, int tileY)
    {
        _image.Snapshot();
        _image.Write(_tileClip, _tileClipWidth * Tile, _tileClipHeight * Tile, tileX * Tile, tileY * Tile, false);
        Status("Pasted at tile " + tileX.ToString() + "," + tileY.ToString() + "  (click again, Esc to stop)");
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

        // The selected tiles.
        int tile = Tile * _viewZoom;
        Outline(Ui, ViewScreenX(_selTileX * Tile) - 1, ViewScreenY(_selTileY * Tile) - 1, (_selTileWidth * tile) + 2, (_selTileHeight * tile) + 2,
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
        Graphics.FillRect(Ui, MapZoomX, ViewY, MapZoomWidth, ViewHeight, _theme.Dark);
        Graphics.FillRect(Ui, MapZoomX + 2, ViewY + 1, 2, ViewHeight - 2, _theme.Mid);
        Graphics.FillRect(Ui, MapZoomX, ViewSliderFromZoom(_viewZoom), MapZoomWidth, 4, _theme.Accent);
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
}
