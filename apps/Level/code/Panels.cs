using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Level;

public sealed partial class App
{
    private const int DividerId = 910, LayerScrollId = 911, ObjectScrollId = 912, ActorScrollId = 913;
    private const int LayerStride = 26, ObjectStride = 36, ActorStride = 52;
    private const int MinDivider = 64;
    private static int MaxDivider => 200 + Extra;

    private void LeftPanels()
    {
        _ui.Rect(0, StatusH, LeftW + 2, ToolbarY - StatusH, Ui.Panel);
        DividerBar();
        TopSection();
        ActorSection();
    }

    // ---- the divider between the tabs and the actors ---------------------------------------------------------------

    private void DividerBar()
    {
        _divider = Util.Clamp(_divider, MinDivider, MaxDivider);     // the screen may have become smaller
        bool over = _ui.Over(0, _divider - 2, LeftW, 5);
        _ui.Rect(0, _divider - 1, LeftW, 3, over || _drag == 4 ? Ui.Soft : Ui.Mid);
        if (over)
        {
            _ui.Tip = "DRAG TO MOVE THE DIVIDER";
        }

        if (_ui.Press(DividerId, 0, _divider - 2, LeftW, 5))
        {
            _drag = 4;
        }

        if (_drag == 4)
        {
            if (_ui.Left)
            {
                _divider = Util.Clamp(_ui.Y, MinDivider, MaxDivider);
            }
            else
            {
                _drag = 0;
            }
        }
    }

    // ---- LAYERS / OBJECTS -------------------------------------------------------------------------------------------

    private void TopSection()
    {
        if (_ui.Button(2, TabsY, 58, "LAYERS", _tab == TabLayers, "THE LAYERS OF THE LEVEL: NAME, TILEMAP, SIZE, ORDER")) _tab = TabLayers;
        if (_ui.Button(62, TabsY, 58, "OBJECTS", _tab == TabObjects, "WHAT CAN BE PLACED ON THIS LAYER: TILE REGIONS OF ITS TILEMAP AND SPRITES")) _tab = TabObjects;
        if (_tab == TabLayers)
        {
            LayersTab(TabsY - 2, _divider + 3);
        }
        else
        {
            ObjectsTab(TabsY - 2, _divider + 3);
        }
    }

    private void LayersTab(int top, int bottom)
    {
        if (_ui.Button(2, top - 10, 34, "NEW +", false, "A NEW LAYER ABOVE THE SELECTED ONE"))
        {
            NewLayer();
        }

        _ui.Label("TOP LAYER FIRST", 42, top - 9, Ui.Soft);
        int cardsTop = top - 12, visible = Util.Max(1, (cardsTop - bottom) / LayerStride);
        if (_ui.Inside(0, bottom, LeftW, cardsTop - bottom) && _ui.Wheel != 0)
        {
            _layerScroll -= _ui.Wheel;
        }

        _layerScroll = _ui.VScroll(LayerScrollId, ScrollX, bottom, cardsTop - bottom, _layerScroll, visible, _layers.Count);
        for (int k = 0; k < visible && _layerScroll + k < _layers.Count; k++)
        {
            // The list shows the top layer (drawn last) first.
            int li = _layers.Count - 1 - (_layerScroll + k);
            LayerCard(li, cardsTop - ((k + 1) * LayerStride) + 2);
        }
    }

    private void LayerCard(int li, int y)
    {
        LayerData layer = _layers[li];
        bool selected = li == _layer;
        if (_ui.LeftHit && _ui.Over(2, y, 118, 24) && !selected)
        {
            SelectLayer(li);
            selected = true;
        }

        _ui.Rect(2, y, 118, 24, selected ? Ui.Mid : Ui.Dark);

        // Name.
        bool overName = _ui.Over(4, y + 13, 60, 9);
        _ui.Rect(4, y + 13, 60, 9, Ui.Back);
        _ui.Label(Util.Str(li + 1) + " " + layer.Name, 6, y + 14, layer.Hidden ? Ui.Mid : Ui.Light, 57);
        if (overName)
        {
            _ui.Tip = "LAYER NAME: CLICK TO RENAME";
            if (_ui.LeftHit) StartName(NameLayer);
        }

        // Tilemap: fixed while the layer has actors (their tiles come from it).
        bool locked = layer.Actors.Count > 0;
        bool overMap = _ui.Over(66, y + 13, 52, 9);
        _ui.Rect(66, y + 13, 52, 9, overMap && !locked ? Ui.Soft : Ui.Back);
        string map = layer.Tilemap.Length > 0 ? layer.Tilemap : "NO TILEMAP";
        _ui.Label(map, 68, y + 14, locked ? Ui.Mid : Ui.Accent, 40);
        _ui.Label("V", 112, y + 14, locked ? Ui.Mid : Ui.Light);
        if (overMap)
        {
            _ui.Tip = locked ? "THE TILEMAP CANNOT BE CHANGED WHILE THE LAYER HAS ACTORS" : "THE TILEMAP OF THIS LAYER'S TILES: CLICK TO CHOOSE";
            if (_ui.LeftHit && !locked) OpenTilemapChooser();
        }

        // Size in screens, visibility, order, delete.
        _ui.Label("SIZE", 4, y + 3, Ui.Soft);
        int w = _ui.Stepper(21, y + 2, 25, Util.Str(layer.W), layer.W, 1, 16, "LAYER WIDTH IN SCREENS (THE PROJECT SCREEN SIZE)");
        _ui.Label("X", 48, y + 3, Ui.Soft);
        int h = _ui.Stepper(53, y + 2, 25, Util.Str(layer.H), layer.H, 1, 16, "LAYER HEIGHT IN SCREENS (THE PROJECT SCREEN SIZE)");
        if (w != layer.W || h != layer.H)
        {
            Change(3000 + li);
            layer.W = w;
            layer.H = h;
        }

        if (_ui.Button(80, y + 2, 10, layer.Hidden ? "-" : "O", !layer.Hidden, "SHOW OR HIDE THE LAYER IN THE VIEW (NOT SAVED)")) layer.Hidden = !layer.Hidden;
        if (_ui.Button(91, y + 2, 9, "+", false, "MOVE THE LAYER UP: DRAWN LATER, OVER THE OTHERS")) MoveLayer(li, 1);
        if (_ui.Button(101, y + 2, 9, "-", false, "MOVE THE LAYER DOWN: DRAWN EARLIER, UNDER THE OTHERS")) MoveLayer(li, -1);
        if (_ui.Button(111, y + 2, 8, "X", false, "DELETE THE LAYER (CTRL+Z BRINGS IT BACK)")) DeleteLayer(li);
    }

    private void SelectLayer(int li)
    {
        if (li < 0 || li >= _layers.Count)
        {
            return;
        }

        bool sameMap = _layers[li].Tilemap == Current().Tilemap;
        _layer = li;
        _actor = -1;
        _actorScroll = 0;
        if (!sameMap && _brush != -1)
        {
            _brush = -1;
        }

        RebuildObjects();
        int at = _layers.Count - 1 - li, visible = Util.Max(1, (TabsY - 14 - _divider - 3) / LayerStride);
        if (at < _layerScroll) _layerScroll = at;
        if (at >= _layerScroll + visible) _layerScroll = at - visible + 1;
    }

    private bool LayerNameExists(string name)
    {
        for (int i = 0; i < _layers.Count; i++)
        {
            if (_layers[i].Name == name)
            {
                return true;
            }
        }

        return false;
    }

    private void NewLayer()
    {
        PushUndo();
        var layer = new LayerData();
        int n = _layers.Count + 1;
        while (LayerNameExists("layer" + Util.Str(n)))
        {
            n++;
        }

        layer.Name = "layer" + Util.Str(n);
        layer.Tilemap = Current().Tilemap;
        layer.W = Current().W;
        layer.H = Current().H;
        _layers.Insert(_layer + 1, layer);
        SelectLayer(_layer + 1);
        Status("New layer " + layer.Name);
    }

    private void MoveLayer(int li, int by)
    {
        int to = li + by;
        if (to < 0 || to >= _layers.Count)
        {
            return;
        }

        PushUndo();
        LayerData layer = _layers[li];
        _layers.RemoveAt(li);
        _layers.Insert(to, layer);
        _layer = to;
        _actor = -1;
    }

    private void DeleteLayer(int li)
    {
        if (_layers.Count <= 1)
        {
            Status("A level keeps at least one layer");
            return;
        }

        PushUndo();
        string name = _layers[li].Name;
        _layers.RemoveAt(li);
        _layer = Util.Clamp(_layer > li ? _layer - 1 : _layer, 0, _layers.Count - 1);
        _actor = -1;
        RebuildObjects();
        Status("Deleted layer " + name + " (CTRL+Z brings it back)");
    }

    // ---- OBJECTS ----------------------------------------------------------------------------------------------------

    private void ObjectsTab(int top, int bottom)
    {
        bool area = Current().Tilemap.Length > 0;
        int count = _objects.Count + (area ? 1 : 0);
        _ui.Label("CLICK ONE, THEN CLICK THE VIEW", 4, top - 9, Ui.Soft);
        int cardsTop = top - 12, visible = Util.Max(1, (cardsTop - bottom) / ObjectStride);
        if (_ui.Inside(0, bottom, LeftW, cardsTop - bottom) && _ui.Wheel != 0)
        {
            _objectScroll -= _ui.Wheel;
        }

        _objectScroll = _ui.VScroll(ObjectScrollId, ScrollX, bottom, cardsTop - bottom, _objectScroll, visible, count);
        if (count == 0)
        {
            _ui.Label("NO TILE REGIONS OR SPRITES", 6, cardsTop - 12, Ui.Soft);
            _ui.Label("MAKE THEM IN THE GRAPHICS", 6, cardsTop - 22, Ui.Soft);
            _ui.Label("EDITOR (F4)", 6, cardsTop - 32, Ui.Soft);
            return;
        }

        for (int k = 0; k < visible && _objectScroll + k < count; k++)
        {
            int e = _objectScroll + k - (area ? 1 : 0);
            int y = cardsTop - ((k + 1) * ObjectStride) + 2;
            if (e < 0)
            {
                AreaCard(y);
            }
            else
            {
                ObjectCard(e, y);
            }
        }
    }

    private void ObjectCard(int e, int y)
    {
        ObjectEntry o = _objects[e];
        bool over = _ui.Over(2, y, 118, 34), chosen = _brush == e;
        _ui.Rect(2, y, 118, 34, chosen ? Ui.Mid : over ? Ui.Panel : Ui.Dark);
        if (chosen)
        {
            _ui.Frame(2, y, 118, 34, Ui.Accent);
        }

        _ui.Rect(4, y + 2, 30, 30, Ui.Back);
        ObjectPicture(o, 4, y + 2, 30, 30);
        _ui.Label(o.Name, 38, y + 23, Ui.Light, 80);
        _ui.Label(o.Visual == 2 ? "TILE REGION" : "SPRITE", 38, y + 13, Ui.Soft);
        _ui.Label(Util.Str(o.W) + "X" + Util.Str(o.H) + " PX", 38, y + 4, Ui.Soft);
        if (over)
        {
            _ui.Tip = "CLICK: PLACE " + Strings.ToUpper(o.Name) + " WITH THE PLACE TOOL";
            if (_ui.LeftHit)
            {
                _brush = e;
                _tool = ToolPlace;
            }
        }
    }

    // The layer's tilemap: EDIT opens it in the Graphics editor, where tile regions, sprites and animations are made.
    private void AreaCard(int y)
    {
        string tilemap = Current().Tilemap;
        bool over = _ui.Over(2, y, 118, 34);
        _ui.Rect(2, y, 118, 34, over ? Ui.Panel : Ui.Dark);
        _ui.Rect(4, y + 2, 30, 30, Ui.Back);
        byte[]? map = TilemapPixels(tilemap);
        if (map != null)
        {
            Graphics.DrawPixelsTransformed(Ui.Layer, 4, y + 2, map, 256, 0, 0, 256, 256, 0, 30f / 256f, 30f / 256f, 0f, 0f, 0f);
        }

        _ui.Label("TILEMAP", 38, y + 23, Ui.Light);
        _ui.Label(Strings.ToUpper(tilemap), 38, y + 13, Ui.Soft, 80);
        if (_ui.Button(38, y + 2, 30, "EDIT", false, "OPEN " + Strings.ToUpper(tilemap) + " IN THE GRAPHICS EDITOR (F4): MAKE TILE REGIONS AND SPRITES THERE"))
        {
            EditTilemap();
        }
        else if (over)
        {
            _ui.Tip = "THE TILEMAP OF THIS LAYER. EDIT: OPEN IT IN THE GRAPHICS EDITOR";
        }
    }

    private void EditTilemap()
    {
        string path = _project + "/tilemaps/" + Current().Tilemap + ".png";
        if (!Workspace.Exists(path))
        {
            Status("Tilemap " + Current().Tilemap + " not found in " + Util.FileName(_project));
            return;
        }

        if (!Apps.Launch("graphics", path))
        {
            Status("The Graphics editor is not installed");
        }
    }

    // The picture of a tile region or a sprite, fitted into a box.
    private void ObjectPicture(ObjectEntry o, int bx, int by, int bw, int bh)
    {
        if (o.Visual == 2)
        {
            byte[]? map = TilemapPixels(Current().Tilemap);
            if (map != null) DrawFit(map, 256, o.V0 * 4, o.V1 * 4, o.W, o.H, 0, bx, by, bw, bh);
        }
        else
        {
            SpriteImage? image = SpriteOf(o.Sprite);
            if (image != null) DrawFit(image.Pixels, image.W, 0, 0, image.W, image.H, 0, bx, by, bw, bh);
        }
    }

    // Draws pixels scaled to fit a box (at most 2x), centred.
    private void DrawFit(byte[] pixels, int stride, int sx, int sy, int w, int h, int flags, int bx, int by, int bw, int bh)
    {
        if (w <= 0 || h <= 0)
        {
            return;
        }

        float scale = Util.MinF(Util.MinF((float)bw / w, (float)bh / h), 2f);
        int dx = bx + Util.Round((bw - (w * scale)) / 2f), dy = by + Util.Round((bh - (h * scale)) / 2f);
        Graphics.DrawPixelsTransformed(Ui.Layer, dx, dy, pixels, stride, sx, sy, w, h, flags, scale, scale, 0f, 0f, 0f);
    }

    private void ActorPreview(ActorData a, int bx, int by, int bw, int bh)
    {
        if (a.Visual == 1 || a.Visual == 2)
        {
            byte[]? map = TilemapPixels(Current().Tilemap);
            if (map != null)
            {
                if (a.Visual == 1) DrawFit(map, 256, (a.V0 % 64) * 4, (a.V0 / 64) * 4, 4, 4, a.Flags, bx, by, bw, bh);
                else if (a.V0 >= 0 && a.V1 >= 0 && (a.V0 + a.V2) <= 64 && (a.V1 + a.V3) <= 64) DrawFit(map, 256, a.V0 * 4, a.V1 * 4, a.V2 * 4, a.V3 * 4, a.Flags, bx, by, bw, bh);
            }
        }
        else if (a.Visual == 3)
        {
            SpriteImage? image = SpriteOf(a.Sprite);
            if (image != null) DrawFit(image.Pixels, image.W, 0, 0, image.W, image.H, a.Flags, bx, by, bw, bh);
            else _ui.Label("?", bx + (bw / 2) - 2, by + (bh / 2) - 3, Ui.Purple);
        }
        else
        {
            _ui.Label("NONE", bx + 6, by + (bh / 2) - 3, Ui.Mid);
        }
    }

    // ---- the actors of the selected layer --------------------------------------------------------------------------

    private int ActorRows() => Util.Max(1, (_divider - 13 - 12) / ActorStride);

    private void ShowActorInList()
    {
        if (_actor < 0)
        {
            return;
        }

        int visible = ActorRows();
        if (_actor < _actorScroll) _actorScroll = _actor;
        if (_actor >= _actorScroll + visible) _actorScroll = _actor - visible + 1;
    }

    private void ActorSection()
    {
        LayerData layer = Current();
        int top = _divider - 13, bottom = 12;
        _ui.Label("ACTORS OF " + Strings.ToUpper(layer.Name) + ": " + Util.Str(layer.Actors.Count), 4, _divider - 10, Ui.Light, 118);
        int visible = ActorRows();
        if (_ui.Inside(0, bottom, LeftW, top - bottom) && _ui.Wheel != 0)
        {
            _actorScroll -= _ui.Wheel;
        }

        _actorScroll = _ui.VScroll(ActorScrollId, ScrollX, bottom, top - bottom, _actorScroll, visible, layer.Actors.Count);
        if (layer.Actors.Count == 0)
        {
            _ui.Label("NONE YET: CHOOSE AN OBJECT IN", 6, top - 12, Ui.Soft);
            _ui.Label("OBJECTS AND CLICK THE VIEW", 6, top - 22, Ui.Soft);
            return;
        }

        for (int k = 0; k < visible && _actorScroll + k < layer.Actors.Count; k++)
        {
            ActorCard(_actorScroll + k, top - ((k + 1) * ActorStride) + 2);
        }
    }

    private void ActorCard(int ai, int y)
    {
        ActorData a = Current().Actors[ai];
        bool selected = ai == _actor;
        if (_ui.LeftHit && _ui.Over(2, y, 118, 50) && !selected)
        {
            _actor = ai;
            selected = true;
            ShowActorInView();
        }

        _ui.Rect(2, y, 118, 50, selected ? Ui.Mid : Ui.Dark);
        bool overPicture = _ui.Over(4, y + 12, 28, 36);
        _ui.Rect(4, y + 12, 28, 36, Ui.Back);
        ActorPreview(a, 4, y + 12, 28, 36);
        if (overPicture)
        {
            _ui.Frame(4, y + 12, 28, 36, Ui.Accent);
            _ui.Tip = "CLICK: CHOOSE WHAT THE ACTOR SHOWS (TILE REGIONS AND SPRITES OF THE LAYER'S TILEMAP)";
            if (_ui.LeftHit)
            {
                _actor = ai;
                OpenVisualChooser();
            }
        }

        List<string> groups = GroupsOf(a);
        int count = groups.Count;
        string group = count == 0 ? "GROUP" : count == 1 ? Strings.ToUpper(groups[0]) : count.ToString() + " GRPS";
        string groupTip = count == 0 ? "THE ACTOR'S GROUPS (GAME CODE: LEVEL.FINDGROUP): NONE YET" : "GROUPS: " + Strings.ToUpper(a.Groups);
        if (_ui.Button(4, y + 1, 28, group, count > 0, groupTip))
        {
            _actor = ai;
            OpenGroupChooser();
        }

        // ID.
        _ui.Rect(35, y + 40, 84, 9, Ui.Back);
        _ui.Label(a.Id, 37, y + 41, Ui.Light, 80);
        if (_ui.Over(35, y + 40, 84, 9))
        {
            _ui.Tip = "THE ACTOR'S ID (GAME CODE FINDS IT BY THIS): CLICK TO RENAME";
            if (_ui.LeftHit)
            {
                _actor = ai;
                StartName(NameActor);
            }
        }

        int id = 2000 + (ai * 16);
        if (!a.ColliderTab)
        {
            Pair(id, "POS", y + 30, a.X, a.Y, -100000, 100000, 0, "X POSITION: WHERE THE ACTOR'S PIVOT LANDS", "Y POSITION (UP FROM THE BOTTOM)", a, 0);
            _ui.Label("ROT", 36, y + 21, Ui.Soft);
            float rotation = _ui.Cell(id + 2, 54, y + 20, 25, a.Rotation / 1000f, -360f, 360f, 1, "ROTATION IN DEGREES, COUNTER-CLOCKWISE, AROUND THE PIVOT");
            int r = Util.Round(rotation * 1000f);
            if (r != a.Rotation)
            {
                Change(id + 2);
                a.Rotation = r;
            }

            if (_ui.Button(81, y + 20, 9, "H", (a.Flags & 1) != 0, "MIRROR LEFT-RIGHT"))
            {
                PushUndo();
                a.Flags = a.Flags ^ 1;
            }

            if (_ui.Button(91, y + 20, 9, "V", (a.Flags & 2) != 0, "MIRROR UP-DOWN"))
            {
                PushUndo();
                a.Flags = a.Flags ^ 2;
            }

            bool centred = a.PivotX == 500 && a.PivotY == 500;
            if (_ui.Button(101, y + 20, 18, "MID", centred, "PIVOT: THE MIDDLE (ROTATES AND SCALES ABOUT ITS CENTRE) OR THE LOWER LEFT CORNER"))
            {
                PushUndo();
                int x0, y0, x1, y1;
                Bounds(a, out x0, out y0, out x1, out y1);
                int w, h;
                VisualSize(a, out w, out h);
                int pivot = centred ? 0 : 500;
                // Keep the picture where it is: move the origin by the pivot's offset.
                int dx = Util.Round(((pivot - a.PivotX) / 1000f) * w * (a.ScaleX / 1000f));
                int dy = Util.Round(((pivot - a.PivotY) / 1000f) * h * (a.ScaleY / 1000f));
                a.PivotX = pivot;
                a.PivotY = pivot;
                if (a.Rotation == 0)
                {
                    a.X += dx;
                    a.Y += dy;
                }
            }

            _ui.Label("SCL", 36, y + 11, Ui.Soft);
            float sx = _ui.Cell(id + 3, 54, y + 10, 32, a.ScaleX / 1000f, 0.05f, 16f, 2, "HORIZONTAL SCALE");
            float sy = _ui.Cell(id + 4, 88, y + 10, 31, a.ScaleY / 1000f, 0.05f, 16f, 2, "VERTICAL SCALE");
            int nsx = Util.Round(sx * 1000f), nsy = Util.Round(sy * 1000f);
            if (nsx != a.ScaleX || nsy != a.ScaleY)
            {
                Change(id + 3);
                a.ScaleX = nsx;
                a.ScaleY = nsy;
            }
        }
        else
        {
            if (_ui.Button(35, y + 30, 46, a.HasCollider ? "ACTIVE" : "NONE", a.HasCollider, "THE ACTOR HAS A COLLIDER (CLICK TO SWITCH)"))
            {
                PushUndo();
                if (a.HasCollider) a.HasCollider = false;
                else FitCollider(a);
            }

            if (_ui.Button(83, y + 30, 36, "FIT", false, "THE COLLIDER COVERS THE VISUAL"))
            {
                PushUndo();
                FitCollider(a);
            }

            if (a.HasCollider)
            {
                Pair(id + 8, "POS", y + 20, a.CX, a.CY, -100000, 100000, 0, "COLLIDER X FROM THE ACTOR'S POSITION", "COLLIDER Y FROM THE ACTOR'S POSITION", a, 1);
                Pair(id + 10, "SIZE", y + 10, a.CW, a.CH, 1, 100000, 0, "COLLIDER WIDTH", "COLLIDER HEIGHT", a, 2);
            }
            else
            {
                _ui.Label("NO COLLIDER", 54, y + 16, Ui.Mid);
            }
        }

        if (_ui.Button(35, y + 1, 46, "TRANSFORM", !a.ColliderTab, "POSITION, ROTATION, MIRRORING, PIVOT AND SCALE")) a.ColliderTab = false;
        if (_ui.Button(83, y + 1, 36, "COLLIDER", a.ColliderTab, "THE ACTOR'S COLLIDER (ALSO: THE COLLIDER TOOL, C)")) a.ColliderTab = true;
    }

    // A labelled pair of number cells; what = 0 position, 1 collider position, 2 collider size.
    private void Pair(int id, string label, int y, int x0, int y0, int min, int max, int decimals, string tipX, string tipY, ActorData a, int what)
    {
        _ui.Label(label, 36, y + 1, Ui.Soft);
        int nx = Util.Round(_ui.Cell(id, 54, y, 32, x0, min, max, decimals, tipX));
        int ny = Util.Round(_ui.Cell(id + 1, 88, y, 31, y0, min, max, decimals, tipY));
        if (nx == x0 && ny == y0)
        {
            return;
        }

        Change(id);
        if (what == 0)
        {
            a.X = nx;
            a.Y = ny;
        }
        else if (what == 1)
        {
            a.CX = nx;
            a.CY = ny;
        }
        else
        {
            a.CW = nx;
            a.CH = ny;
        }
    }
}
