using ZTX16;
using ZTX16.Collections;

namespace ZTX16Level;

public sealed partial class App
{
    private const int ViewId = 900, HScrollId = 901, VScrollId = 902, MoveId = 903, NudgeId = 904, RotateId = 905, ScaleId = 906;

    // ---- coordinates: world (level pixels, y up) and screen ------------------------------------------------------

    private int SX(int wx) => ViewX + Util.FloorDiv((wx - _camX) * _zoom, 100);

    private int SY(int wy) => ViewY + Util.FloorDiv((wy - _camY) * _zoom, 100);

    private int WX(int sx) => _camX + Util.FloorDiv((sx - ViewX) * 100, _zoom);

    private int WY(int sy) => _camY + Util.FloorDiv((sy - ViewY) * 100, _zoom);

    private int Snap(int v) => _grid <= 1 ? v : Util.FloorDiv(v + (_grid / 2), _grid) * _grid;

    private void Home()
    {
        _camX = -8;
        _camY = -8;
    }

    private void SetZoom(int zoom)
    {
        int cx = WX(ViewX + (ViewW / 2)), cy = WY(ViewY + (ViewH / 2));
        _zoom = zoom;
        _camX = cx - ((ViewW / 2) * 100 / zoom);
        _camY = cy - ((ViewH / 2) * 100 / zoom);
    }

    // ---- drawing helpers clipped to the view ----------------------------------------------------------------------

    private void ClipRect(int x, int y, int w, int h, int color)
    {
        int x0 = Util.Max(x, ViewX), y0 = Util.Max(y, ViewY);
        int x1 = Util.Min(x + w, ViewX + ViewW), y1 = Util.Min(y + h, ViewY + ViewH);
        if (x1 > x0 && y1 > y0)
        {
            Graphics.FillRect(Ui.Layer, x0, y0, x1 - x0, y1 - y0, color);
        }
    }

    private void ClipFrame(int x, int y, int w, int h, int color)
    {
        ClipRect(x, y, w, 1, color);
        ClipRect(x, y + h - 1, w, 1, color);
        ClipRect(x, y, 1, h, color);
        ClipRect(x + w - 1, y, 1, h, color);
    }

    // ---- actors: size, bounds and drawing ---------------------------------------------------------------------

    // The size of an actor's visual in pixels before its transform (0 x 0 for none).
    private void VisualSize(ActorData a, out int w, out int h)
    {
        w = 0;
        h = 0;
        if (a.Visual == 1)
        {
            w = 4;
            h = 4;
        }
        else if (a.Visual == 2)
        {
            w = a.V2 * 4;
            h = a.V3 * 4;
        }
        else if (a.Visual == 3)
        {
            SpriteImage? image = SpriteOf(a.Sprite);
            w = image != null ? image.W : 12;
            h = image != null ? image.H : 12;
        }
    }

    // The area an actor covers in the world (its transformed visual; else its collider; else a small mark).
    private void Bounds(ActorData a, out int x0, out int y0, out int x1, out int y1)
    {
        int w, h;
        VisualSize(a, out w, out h);
        if (w == 0)
        {
            if (a.HasCollider && a.CW > 0 && a.CH > 0)
            {
                x0 = a.X + a.CX;
                y0 = a.Y + a.CY;
                x1 = x0 + a.CW;
                y1 = y0 + a.CH;
            }
            else
            {
                x0 = a.X - 3;
                y0 = a.Y - 3;
                x1 = a.X + 4;
                y1 = a.Y + 4;
            }

            return;
        }

        float sx = a.ScaleX < 0 ? -a.ScaleX / 1000f : a.ScaleX / 1000f, sy = a.ScaleY < 0 ? -a.ScaleY / 1000f : a.ScaleY / 1000f;
        float pu = a.PivotX / 1000f * w, pv = a.PivotY / 1000f * h;
        float rotation = a.Rotation / 1000f, c = Util.CosDeg(rotation), s = Util.SinDeg(rotation);
        float minX = 100000f, minY = 100000f, maxX = -100000f, maxY = -100000f;
        for (int i = 0; i < 4; i++)
        {
            float cu = (i % 2 == 0) ? 0f : w, cv = i < 2 ? 0f : h;
            float px = (cu - pu) * sx, py = (cv - pv) * sy;
            float rx = (px * c) - (py * s) + a.X, ry = (px * s) + (py * c) + a.Y;
            minX = Util.MinF(minX, rx);
            maxX = Util.MaxF(maxX, rx);
            minY = Util.MinF(minY, ry);
            maxY = Util.MaxF(maxY, ry);
        }

        x0 = Util.Floor(minX + 0.001f);
        y0 = Util.Floor(minY + 0.001f);
        x1 = -Util.Floor(-maxX + 0.001f);
        y1 = -Util.Floor(-maxY + 0.001f);
    }

    private void DrawActor(LayerData layer, ActorData a, int sx, int sy)
    {
        float z = _zoom / 100f;
        float scaleX = a.ScaleX / 1000f * z, scaleY = a.ScaleY / 1000f * z;
        float rotation = a.Rotation / 1000f, px = a.PivotX / 1000f, py = a.PivotY / 1000f;
        if (a.Visual == 1 || a.Visual == 2)
        {
            byte[]? map = TilemapPixels(layer.Tilemap);
            int rx = a.Visual == 1 ? (a.V0 % 64) * 4 : a.V0 * 4, ry = a.Visual == 1 ? (a.V0 / 64) * 4 : a.V1 * 4;
            int rw = a.Visual == 1 ? 4 : a.V2 * 4, rh = a.Visual == 1 ? 4 : a.V3 * 4;
            if (map != null && rw > 0 && rh > 0 && rx >= 0 && ry >= 0 && rx + rw <= 256 && ry + rh <= 256)
            {
                Graphics.DrawPixelsTransformed(Ui.Layer, sx, sy, map, 256, rx, ry, rw, rh, a.Flags, scaleX, scaleY, rotation, px, py);
                return;
            }
        }
        else if (a.Visual == 3)
        {
            SpriteImage? image = SpriteOf(a.Sprite);
            if (image != null)
            {
                Graphics.DrawPixelsTransformed(Ui.Layer, sx, sy, image.Pixels, image.W, 0, 0, image.W, image.H, a.Flags, scaleX, scaleY, rotation, px, py);
                return;
            }
        }
        else
        {
            // No visual: a small cross where it stands.
            ClipRect(sx - 3, sy, 7, 1, Ui.Cyan);
            ClipRect(sx, sy - 3, 1, 7, Ui.Cyan);
            return;
        }

        // The visual cannot be shown (missing tilemap or sprite): its place in magenta.
        int x0, y0, x1, y1;
        Bounds(a, out x0, out y0, out x1, out y1);
        ClipFrame(SX(x0), SY(y0), SX(x1) - SX(x0), SY(y1) - SY(y0), Ui.Purple);
    }

    // The topmost actor of the current layer at a world point (-1: none).
    private int HitTest(int wx, int wy)
    {
        LayerData layer = Current();
        for (int i = layer.Actors.Count - 1; i >= 0; i--)
        {
            int x0, y0, x1, y1;
            Bounds(layer.Actors[i], out x0, out y0, out x1, out y1);
            if (wx >= x0 && wx < x1 && wy >= y0 && wy < y1)
            {
                return i;
            }
        }

        return -1;
    }

    // ---- the view panel -------------------------------------------------------------------------------------------

    private void ViewPanel()
    {
        LayerData current = Current();
        int ww = current.W * _screenW, wh = current.H * _screenH;
        _ui.Rect(ViewX, ViewY, ViewW, ViewH, Ui.Dark);
        ClipRect(SX(0), SY(0), (ww * _zoom) / 100, (wh * _zoom) / 100, 0);
        DrawGrid(ww, wh);

        for (int l = 0; l < _layers.Count; l++)
        {
            LayerData layer = _layers[l];
            if (layer.Hidden || (_onlyLayer && l != _layer))
            {
                continue;
            }

            for (int i = 0; i < layer.Actors.Count; i++)
            {
                ActorData a = layer.Actors[i];
                DrawActor(layer, a, SX(a.X), SY(a.Y));
            }
        }

        // The layer's edges, its colliders and the selection.
        ClipFrame(SX(0) - 1, SY(0) - 1, ((ww * _zoom) / 100) + 2, ((wh * _zoom) / 100) + 2, Ui.Mid);
        if (_showColliders)
        {
            for (int i = 0; i < current.Actors.Count; i++)
            {
                ActorData a = current.Actors[i];
                if (a.HasCollider)
                {
                    ClipFrame(SX(a.X + a.CX), SY(a.Y + a.CY), Util.Max(1, (a.CW * _zoom) / 100), Util.Max(1, (a.CH * _zoom) / 100), i == _actor ? Ui.Accent : Ui.Green);
                }
            }
        }

        ActorData? selected = Selected();
        if (selected != null)
        {
            int x0, y0, x1, y1;
            Bounds(selected, out x0, out y0, out x1, out y1);
            ClipFrame(SX(x0) - 1, SY(y0) - 1, SX(x1) - SX(x0) + 2, SY(y1) - SY(y0) + 2, (_blink / 10) % 2 == 0 ? Ui.Light : Ui.Accent);
            if (_tool == ToolRotate || _tool == ToolScale)
            {
                PivotCross(selected);
            }
        }

        ViewMouse(ww, wh);

        // What was drawn past the view's edges is covered here and by the panels drawn after the view.
        _ui.Rect(ViewX + ViewW, StatusH, W - ViewX - ViewW, ToolbarY - StatusH, Ui.Panel);
        _ui.Rect(ViewX, StatusH, ViewW, ViewY - StatusH, Ui.Panel);
        ScrollBars(ww, wh);
    }

    private void DrawGrid(int ww, int wh)
    {
        int step = Util.Max(16, _grid);
        if ((step * _zoom) / 100 < 8)
        {
            return;
        }

        int wx0 = Util.Max(0, (Util.FloorDiv(WX(ViewX), step) + 1) * step), wy0 = Util.Max(0, (Util.FloorDiv(WY(ViewY), step) + 1) * step);
        int wx1 = Util.Min(ww, WX(ViewX + ViewW)), wy1 = Util.Min(wh, WY(ViewY + ViewH));
        for (int wy = wy0; wy < wy1; wy += step)
        {
            for (int wx = wx0; wx < wx1; wx += step)
            {
                ClipRect(SX(wx), SY(wy), 1, 1, wx % _screenW == 0 || wy % _screenH == 0 ? Ui.Mid : Ui.Panel);
            }
        }
    }

    private void ScrollBars(int ww, int wh)
    {
        int visibleW = (ViewW * 100) / _zoom, totalW = ww + (2 * Margin);
        int h = _ui.HScroll(HScrollId, ViewX, HScrollY, ViewW, _camX + Margin, visibleW, totalW);
        _camX = visibleW >= totalW ? -Margin : h - Margin;

        int visibleH = (ViewH * 100) / _zoom, totalH = wh + (2 * Margin);
        int fromTop = totalH - visibleH - (_camY + Margin);
        int v = _ui.VScroll(VScrollId, VScrollX, ViewY, ViewH, fromTop, visibleH, totalH);
        _camY = visibleH >= totalH ? -Margin : totalH - visibleH - v - Margin;
    }

    private void ViewMouse(int ww, int wh)
    {
        int wx = WX(_ui.X), wy = WY(_ui.Y);
        bool over = _ui.Over(ViewX, ViewY, ViewW, ViewH);
        ActorData? selected = Selected();

        if (over)
        {
            int under = HitTest(wx, wy);
            string where = "X " + Util.Str(wx) + "  Y " + Util.Str(wy);
            _ui.Tip = under >= 0 ? where + "  " + Current().Actors[under].Id : where;

            if (_ui.Wheel != 0)
            {
                if (_ui.Ctrl)
                {
                    SetZoom(_ui.Wheel > 0 ? (_zoom == 50 ? 100 : 200) : (_zoom == 200 ? 100 : 50));
                }
                else if (_ui.Shift)
                {
                    _camX -= (_ui.Wheel * 24 * 100) / _zoom;
                }
                else
                {
                    _camY += (_ui.Wheel * 24 * 100) / _zoom;
                }
            }

            // The object to place follows the mouse.
            if (_tool == ToolPlace && _brush != -1)
            {
                ActorData ghost = BrushActor(Snap(wx), Snap(wy));
                DrawActor(Current(), ghost, SX(ghost.X), SY(ghost.Y));
            }

            if (_ui.RightHit)
            {
                _drag = 3;
                _dragX = _ui.X;
                _dragY = _ui.Y;
                _ui.Hold(ViewId);
            }
            else if (_ui.LeftHit)
            {
                if (_tool == ToolMove || _tool == ToolRotate || _tool == ToolScale)
                {
                    int hit = HitTest(wx, wy);
                    if (hit >= 0)
                    {
                        _actor = hit;
                        ShowActorInList();
                    }
                    else if (_tool == ToolMove)
                    {
                        _actor = -1;
                    }

                    ActorData? a = Selected();
                    if (a == null)
                    {
                        if (_tool != ToolMove)
                        {
                            Status("Click an actor of this layer first");
                        }
                    }
                    else if (_tool == ToolMove)
                    {
                        _drag = 1;
                        _grabX = wx - a.X;
                        _grabY = wy - a.Y;
                        _ui.Hold(ViewId);
                    }
                    else
                    {
                        StartTransformDrag(a, wx, wy);
                    }
                }
                else if (_tool == ToolPlace)
                {
                    Place(Snap(wx), Snap(wy));
                }
                else if (selected == null)
                {
                    Status("Select an actor first (V), then drag its collider");
                }
                else
                {
                    _drag = 2;
                    _dragX = Snap(wx);
                    _dragY = Snap(wy);
                    _ui.Hold(ViewId);
                }
            }
        }

        if (_drag == 1 && _ui.Left && selected != null)
        {
            int nx = Snap(wx - _grabX), ny = Snap(wy - _grabY);
            if (nx != selected.X || ny != selected.Y)
            {
                Change(MoveId);
                selected.X = nx;
                selected.Y = ny;
            }
        }
        else if (_drag == 2 && selected != null)
        {
            int x0 = Util.Min(_dragX, Snap(wx)), y0 = Util.Min(_dragY, Snap(wy));
            int x1 = Util.Max(_dragX, Snap(wx)), y1 = Util.Max(_dragY, Snap(wy));
            if (_grid <= 1)
            {
                x1++;
                y1++;
            }

            ClipFrame(SX(x0), SY(y0), Util.Max(1, SX(x1) - SX(x0)), Util.Max(1, SY(y1) - SY(y0)), Ui.Accent);
            if (!_ui.Left)
            {
                _drag = 0;
                if (x1 - x0 < 1 || y1 - y0 < 1)
                {
                    Status("The collider needs some width and height");
                }
                else
                {
                    PushUndo();
                    selected.HasCollider = true;
                    selected.CX = x0 - selected.X;
                    selected.CY = y0 - selected.Y;
                    selected.CW = x1 - x0;
                    selected.CH = y1 - y0;
                    selected.ColliderTab = true;
                }
            }
        }
        else if ((_drag == 5 || _drag == 6) && selected != null)
        {
            TransformDrag(selected, wx, wy);
        }
        else if (_drag == 3 && _ui.Right)
        {
            int dx = _ui.X - _dragX, dy = _ui.Y - _dragY;
            if (dx != 0 || dy != 0)
            {
                _camX -= (dx * 100) / _zoom;
                _camY -= (dy * 100) / _zoom;
                _dragX = _ui.X;
                _dragY = _ui.Y;
            }
        }

        if (!_ui.Left && !_ui.Right && _drag != 4)
        {
            _drag = 0;
        }
    }

    // ---- rotate and scale by dragging -------------------------------------------------------------------------------

    // The actor turns and scales about its position: the point its pivot lands on.
    private void StartTransformDrag(ActorData a, int wx, int wy)
    {
        _drag = _tool == ToolRotate ? 5 : 6;
        float dx = wx - a.X, dy = wy - a.Y;
        _startAngle = Util.Atan2Deg(dy, dx);
        _startDistance = Util.MaxF(2f, Util.Sqrt((dx * dx) + (dy * dy)));
        _startDX = Util.MaxF(2f, dx < 0f ? -dx : dx);
        _startDY = Util.MaxF(2f, dy < 0f ? -dy : dy);
        _startRotation = a.Rotation;
        _startScaleX = a.ScaleX;
        _startScaleY = a.ScaleY;
        _ui.Hold(ViewId);
    }

    private void TransformDrag(ActorData a, int wx, int wy)
    {
        float dx = wx - a.X, dy = wy - a.Y;
        ClipLine(SX(a.X), SY(a.Y), _ui.X, _ui.Y, Ui.Accent);
        if (_drag == 5)
        {
            float turn = Util.Atan2Deg(dy, dx) - _startAngle;
            float degrees = (_startRotation / 1000f) + turn;
            while (degrees > 180f) degrees -= 360f;
            while (degrees <= -180f) degrees += 360f;
            int r = _ui.Shift ? Util.Round(degrees / 15f) * 15000 : Util.Round(degrees) * 1000;
            if (r != a.Rotation)
            {
                Change(RotateId);
                a.Rotation = r;
            }

            _ui.Tip = "ROTATION " + Util.Number(a.Rotation / 1000f, 0) + " DEGREES";
            return;
        }

        float fx, fy;
        if (_ui.Shift)
        {
            fx = Util.MaxF(1f, dx < 0f ? -dx : dx) / _startDX;
            fy = Util.MaxF(1f, dy < 0f ? -dy : dy) / _startDY;
        }
        else
        {
            fx = Util.Sqrt((dx * dx) + (dy * dy)) / _startDistance;
            fy = fx;
        }

        int sx = Util.Clamp(Util.Round(_startScaleX * fx / 50f) * 50, 50, 16000);
        int sy = Util.Clamp(Util.Round(_startScaleY * fy / 50f) * 50, 50, 16000);
        if (sx != a.ScaleX || sy != a.ScaleY)
        {
            Change(ScaleId);
            a.ScaleX = sx;
            a.ScaleY = sy;
        }

        _ui.Tip = "SCALE " + Util.Number(a.ScaleX / 1000f, 2) + " X " + Util.Number(a.ScaleY / 1000f, 2);
    }

    // A line clipped to the view (stepped, so only points inside are drawn).
    private void ClipLine(int x0, int y0, int x1, int y1, int color)
    {
        int dx = x1 - x0, dy = y1 - y0;
        int steps = Util.Max(dx < 0 ? -dx : dx, dy < 0 ? -dy : dy);
        for (int i = 0; i <= steps; i += 2)
        {
            int x = steps == 0 ? x0 : x0 + ((dx * i) / steps), y = steps == 0 ? y0 : y0 + ((dy * i) / steps);
            ClipRect(x, y, 1, 1, color);
        }
    }

    // The pivot of the selected actor, for the rotate and scale tools.
    private void PivotCross(ActorData a)
    {
        int x = SX(a.X), y = SY(a.Y);
        ClipRect(x - 4, y, 9, 1, Ui.Accent);
        ClipRect(x, y - 4, 1, 9, Ui.Accent);
        ClipRect(x - 1, y - 1, 3, 3, Ui.Light);
    }

    // ---- actor commands -------------------------------------------------------------------------------------------

    // A new actor made from the chosen object, at a world position.
    private ActorData BrushActor(int x, int y)
    {
        var a = new ActorData();
        a.X = x;
        a.Y = y;
        if (_brush >= 0 && _brush < _objects.Count)
        {
            ObjectEntry o = _objects[_brush];
            a.Visual = o.Visual;
            a.V0 = o.V0;
            a.V1 = o.V1;
            a.V2 = o.V2;
            a.V3 = o.V3;
            a.Sprite = o.Sprite;
            a.Id = o.Name;
        }

        return a;
    }

    private void Place(int x, int y)
    {
        if (_brush == -1)
        {
            Status("Choose what to place in the OBJECTS tab");
            _tab = TabObjects;
            return;
        }

        ActorData a = BrushActor(x, y);
        if (a.Visual == 2 && Current().Tilemap.Length == 0)
        {
            Status("This layer has no tilemap: choose one in LAYERS");
            return;
        }

        PushUndo();
        a.Id = NewId(a.Id);
        Current().Actors.Add(a);
        _actor = Current().Actors.Count - 1;
        ShowActorInList();
    }

    private bool IdExists(string id)
    {
        for (int l = 0; l < _layers.Count; l++)
        {
            List<ActorData> actors = _layers[l].Actors;
            for (int i = 0; i < actors.Count; i++)
            {
                if (actors[i].Id == id)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // An unused ID: the name without its trailing digits, then the first free number.
    private string NewId(string name)
    {
        string stem = name;
        while (stem.Length > 0 && stem[stem.Length - 1] >= '0' && stem[stem.Length - 1] <= '9')
        {
            stem = Strings.Sub(stem, 0, stem.Length - 1);
        }

        if (stem.Length == 0)
        {
            stem = "actor";
        }

        for (int n = 1; n < 100000; n++)
        {
            string id = stem + Util.Str(n);
            if (!IdExists(id))
            {
                return id;
            }
        }

        return stem;
    }

    private void DeleteActor()
    {
        if (Selected() == null)
        {
            return;
        }

        PushUndo();
        Current().Actors.RemoveAt(_actor);
        _actor = -1;
    }

    private void Duplicate()
    {
        ActorData? a = Selected();
        if (a == null)
        {
            return;
        }

        PushUndo();
        ActorData copy = a.Copy();
        copy.Id = NewId(a.Id);
        copy.X += Util.Max(8, _grid);
        Current().Actors.Insert(_actor + 1, copy);
        _actor++;
        ShowActorInList();
        Status("Copied as " + copy.Id);
    }

    // Draw order inside the layer: later actors are drawn over earlier ones.
    private void MoveActorInOrder(int by)
    {
        ActorData? a = Selected();
        int to = _actor + by;
        if (a == null || to < 0 || to >= Current().Actors.Count)
        {
            return;
        }

        PushUndo();
        Current().Actors.RemoveAt(_actor);
        Current().Actors.Insert(to, a);
        _actor = to;
        ShowActorInList();
    }

    private void Nudge(int dx, int dy)
    {
        ActorData? a = Selected();
        if (a == null)
        {
            return;
        }

        Change(NudgeId);
        a.X += dx;
        a.Y += dy;
    }

    // The selected actor's collider over the area its visual covers.
    private void FitCollider(ActorData a)
    {
        int x0, y0, x1, y1;
        Bounds(a, out x0, out y0, out x1, out y1);
        a.HasCollider = true;
        a.CX = x0 - a.X;
        a.CY = y0 - a.Y;
        a.CW = Util.Max(1, x1 - x0);
        a.CH = Util.Max(1, y1 - y0);
    }

    // Shows the selected actor in the view (when it is outside).
    private void ShowActorInView()
    {
        ActorData? a = Selected();
        if (a == null)
        {
            return;
        }

        int x0, y0, x1, y1;
        Bounds(a, out x0, out y0, out x1, out y1);
        int vw = (ViewW * 100) / _zoom, vh = (ViewH * 100) / _zoom;
        if (x0 < _camX || x1 > _camX + vw || y0 < _camY || y1 > _camY + vh)
        {
            _camX = ((x0 + x1) / 2) - (vw / 2);
            _camY = ((y0 + y1) / 2) - (vh / 2);
        }
    }
}
