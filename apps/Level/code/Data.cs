using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Level;

/// <summary>A logical layer of the level being edited.</summary>
public sealed class LayerData
{
    public string Name = "";
    public string Tilemap = "";          // "" = none
    public int W = 1, H = 1;             // in screens of the project's screen size (ScreenW x ScreenH pixels)
    public bool Hidden;                  // the editor does not show it (not saved)
    public List<ActorData> Actors = new();
}

/// <summary>An actor of the level being edited. Fractions are kept in thousandths, as the codec gives them.</summary>
public sealed class ActorData
{
    public string Id = "";
    public int X, Y, Flags;
    public int ScaleX = 1000, ScaleY = 1000, Rotation, PivotX, PivotY;
    public int Visual;                   // 0 none, 1 tile, 2 tile region, 3 sprite
    public int V0, V1, V2, V3;           // tile; or region x, y, width, height in tiles
    public string Sprite = "";
    public bool HasCollider;
    public int CX, CY, CW, CH;
    public string Groups = "";           // comma-separated group names, "" = none
    public bool ColliderTab;             // the card shows the collider page (editor only)

    public ActorData Copy()
    {
        var a = new ActorData();
        a.Id = Id;
        a.X = X;
        a.Y = Y;
        a.Flags = Flags;
        a.ScaleX = ScaleX;
        a.ScaleY = ScaleY;
        a.Rotation = Rotation;
        a.PivotX = PivotX;
        a.PivotY = PivotY;
        a.Visual = Visual;
        a.V0 = V0;
        a.V1 = V1;
        a.V2 = V2;
        a.V3 = V3;
        a.Sprite = Sprite;
        a.HasCollider = HasCollider;
        a.CX = CX;
        a.CY = CY;
        a.CW = CW;
        a.CH = CH;
        a.Groups = Groups;
        a.ColliderTab = ColliderTab;
        return a;
    }
}

/// <summary>A sprite as pixels (row 0 at the bottom), built from its tilemap.</summary>
public sealed class SpriteImage
{
    public string Tilemap = "";
    public int W, H;
    public byte[] Pixels = new byte[0];
}

/// <summary>An entry of the OBJECTS tab: a tile region or a sprite that can be placed.</summary>
public sealed class ObjectEntry
{
    public string Name = "";
    public int Visual;                   // 2 region, 3 sprite
    public int V0, V1, V2, V3;
    public string Sprite = "";
    public int W, H;                     // pixels
}

public sealed partial class App
{
    // ---- projects and files ---------------------------------------------------------------------------------

    private static string FirstProject()
    {
        string chosen = Apps.Project();     // the current project: the one opened at start (F9) or the Console went into
        if (Projects.IsProject(chosen))
        {
            return chosen;
        }

        if (Projects.IsProject("/HelloWorld"))
        {
            return "/HelloWorld";
        }

        List<string> all = ProjectList();
        return all.Count > 0 ? all[0] : "";
    }

    private static List<string> ProjectList()
    {
        var result = new List<string>();
        List<string> lines = Strings.Split(Workspace.List("/") ?? "", '\n');
        for (int i = 0; i < lines.Count; i++)
        {
            if (Strings.EndsWith(lines[i], "/"))
            {
                string path = "/" + Strings.Sub(lines[i], 0, lines[i].Length - 1);
                if (Projects.IsProject(path))
                {
                    result.Add(path);
                }
            }
        }

        return result;
    }

    // The files of a project folder with an extension, as full paths.
    private static List<string> FilesOf(string project, string folder, string extension)
    {
        var result = new List<string>();
        List<string> lines = Strings.Split(Workspace.List(project + "/" + folder) ?? "", '\n');
        for (int i = 0; i < lines.Count; i++)
        {
            if (Strings.EndsWith(Strings.ToLower(lines[i]), extension))
            {
                result.Add(project + "/" + folder + "/" + lines[i]);
            }
        }

        return result;
    }

    private static string ProjectOf(string path)
    {
        string project = Util.Parent(path);
        while (project != "/" && !Projects.IsProject(project))
        {
            project = Util.Parent(project);
        }

        return project == "/" ? "" : project;
    }

    private void Load(string path)
    {
        int[]? data = LevelFiles.Load(path);
        if (data == null)
        {
            Status("Cannot open " + Util.FileName(path) + ": " + LevelFiles.Error());
            return;
        }

        string project = ProjectOf(path);
        if (project.Length == 0)
        {
            Status("The level is not in a project");
            return;
        }

        _project = project;
        _levelPath = path;
        ReadScreen();
        Decode(data, LevelFiles.Strings());
        ClearCaches();
        ClearHistory();
        _dirty = false;
        _layer = 0;
        _actor = -1;
        _actorScroll = 0;
        _layerScroll = 0;
        _brush = -1;
        Home();
        RebuildObjects();
        Status("Opened " + Util.FileName(path));
    }

    private void Save()
    {
        if (_levelPath.Length == 0)
        {
            Status("No level open: NEW makes one");
            return;
        }

        string strings;
        int[] data = Encode(out strings);
        string error = LevelFiles.Save(_levelPath, data, strings);
        if (error.Length > 0)
        {
            Status("Not saved: " + error);
            return;
        }

        _dirty = false;
        Status("Saved " + Util.FileName(_levelPath));
    }

    // A new level with one empty layer on the project's first tilemap.
    private void Create(string name)
    {
        string path = _project + "/levels/" + name + ".level";
        if (Workspace.Exists(path))
        {
            Status("levels/" + name + ".level already exists");
            return;
        }

        _layers.Clear();
        var layer = new LayerData();
        layer.Name = "layer1";
        List<string> tilemaps = FilesOf(_project, "tilemaps", ".png");
        layer.Tilemap = tilemaps.Count > 0 ? Util.Stem(tilemaps[0]) : "";
        _layers.Add(layer);
        Workspace.CreateDirectory(_project + "/levels");
        _levelPath = path;
        ClearCaches();
        ClearHistory();
        _layer = 0;
        _actor = -1;
        _brush = -1;
        Home();
        RebuildObjects();
        Save();
        if (!_dirty)
        {
            Status("New level " + name + ": NEW + adds layers, OBJECTS has what can be placed");
        }
    }

    private void SaveAs(string name)
    {
        string path = _project + "/levels/" + name + ".level";
        if (Workspace.Exists(path))
        {
            Status("levels/" + name + ".level already exists");
            return;
        }

        _levelPath = path;
        Save();
    }

    // ---- the flat form (files and undo) ------------------------------------------------------------------------

    private int[] Encode(out string strings)
    {
        var names = new List<string>();
        var index = new Dictionary<string, int>();
        var data = new List<int>();
        data.Add(_layers.Count);
        for (int l = 0; l < _layers.Count; l++)
        {
            LayerData layer = _layers[l];
            data.Add(StringIndex(names, index, layer.Name));
            data.Add(layer.Tilemap.Length > 0 ? StringIndex(names, index, layer.Tilemap) : -1);
            data.Add(layer.W);
            data.Add(layer.H);
            data.Add(layer.Actors.Count);
            for (int i = 0; i < layer.Actors.Count; i++)
            {
                ActorData a = layer.Actors[i];
                data.Add(StringIndex(names, index, a.Id));
                data.Add(a.X);
                data.Add(a.Y);
                data.Add(a.Flags);
                data.Add(a.ScaleX);
                data.Add(a.ScaleY);
                data.Add(a.Rotation);
                data.Add(a.PivotX);
                data.Add(a.PivotY);
                data.Add(a.Visual);
                data.Add(a.Visual == 3 ? StringIndex(names, index, a.Sprite) : a.V0);
                data.Add(a.Visual == 3 ? 0 : a.V1);
                data.Add(a.Visual == 3 ? 0 : a.V2);
                data.Add(a.Visual == 3 ? 0 : a.V3);
                data.Add(a.HasCollider ? 1 : 0);
                data.Add(a.CX);
                data.Add(a.CY);
                data.Add(a.CW);
                data.Add(a.CH);
                data.Add(a.Groups.Length > 0 ? StringIndex(names, index, a.Groups) : -1);
            }
        }

        // The editor-only state (hidden layers, collider pages) rides after the level data in undo snapshots only.
        strings = Strings.Join(names, "\n");
        return data.ToArray();
    }

    private static int StringIndex(List<string> names, Dictionary<string, int> index, string value)
    {
        int i;
        if (index.TryGetValue(value, out i))
        {
            return i;
        }

        i = names.Count;
        names.Add(value);
        index[value] = i;
        return i;
    }

    private void Decode(int[] data, string strings)
    {
        List<string> names = strings.Length > 0 ? Strings.Split(strings, '\n') : new List<string>();
        _layers.Clear();
        int p = 0;
        int count = data[p++];
        for (int l = 0; l < count; l++)
        {
            var layer = new LayerData();
            layer.Name = names[data[p++]];
            int tilemap = data[p++];
            layer.Tilemap = tilemap >= 0 ? names[tilemap] : "";
            layer.W = data[p++];
            layer.H = data[p++];
            int actors = data[p++];
            for (int i = 0; i < actors; i++)
            {
                var a = new ActorData();
                a.Id = names[data[p++]];
                a.X = data[p++];
                a.Y = data[p++];
                a.Flags = data[p++];
                a.ScaleX = data[p++];
                a.ScaleY = data[p++];
                a.Rotation = data[p++];
                a.PivotX = data[p++];
                a.PivotY = data[p++];
                a.Visual = data[p++];
                a.V0 = data[p++];
                a.V1 = data[p++];
                a.V2 = data[p++];
                a.V3 = data[p++];
                if (a.Visual == 3)
                {
                    a.Sprite = names[a.V0];
                    a.V0 = 0;
                }

                a.HasCollider = data[p++] != 0;
                a.CX = data[p++];
                a.CY = data[p++];
                a.CW = data[p++];
                a.CH = data[p++];
                int group = data[p++];
                a.Groups = group >= 0 ? names[group] : "";
                layer.Actors.Add(a);
            }

            _layers.Add(layer);
        }
    }

    // ---- undo -----------------------------------------------------------------------------------------------------

    private void ClearHistory()
    {
        _undoData.Clear();
        _undoText.Clear();
        _redoData.Clear();
        _redoText.Clear();
        _changeId = 0;
    }

    // Before a change: the level as it is goes on the undo stack.
    private void PushUndo()
    {
        string strings;
        _undoData.Add(Encode(out strings));
        _undoText.Add(strings);
        if (_undoData.Count > MaxUndo)
        {
            _undoData.RemoveAt(0);
            _undoText.RemoveAt(0);
        }

        _redoData.Clear();
        _redoText.Clear();
        _dirty = true;
    }

    // A change made by a control that keeps changing (a number under the wheel, a drag): one undo step for a run of it.
    private void Change(int id)
    {
        if (id != _changeId || _tick - _changeTick > 40)
        {
            PushUndo();
        }

        _changeId = id;
        _changeTick = _tick;
        _dirty = true;
    }

    private void Undo(bool redo)
    {
        List<int[]> from = redo ? _redoData : _undoData;
        List<string> fromText = redo ? _redoText : _undoText;
        List<int[]> to = redo ? _undoData : _redoData;
        List<string> toText = redo ? _undoText : _redoText;
        if (from.Count == 0)
        {
            Status(redo ? "Nothing to redo" : "Nothing to undo");
            return;
        }

        bool[] hidden = new bool[_layers.Count];
        for (int i = 0; i < _layers.Count; i++)
        {
            hidden[i] = _layers[i].Hidden;
        }

        string strings;
        to.Add(Encode(out strings));
        toText.Add(strings);
        Decode(from[from.Count - 1], fromText[fromText.Count - 1]);
        from.RemoveAt(from.Count - 1);
        fromText.RemoveAt(fromText.Count - 1);
        for (int i = 0; i < _layers.Count && i < hidden.Length; i++)
        {
            _layers[i].Hidden = hidden[i];
        }

        _changeId = 0;
        _dirty = true;
        _layer = Util.Clamp(_layer, 0, _layers.Count - 1);
        if (_actor >= Current().Actors.Count) _actor = -1;
        RebuildObjects();
    }

    // ---- pixels of tilemaps and sprites ----------------------------------------------------------------------------

    private void ClearCaches()
    {
        _tilemapPixels.Clear();
        _missingTilemaps.Clear();
        _sprites.Clear();
        _missingSprites.Clear();
    }

    // A tilemap's pixels (null if the project has no such tilemap).
    private byte[]? TilemapPixels(string name)
    {
        if (name.Length == 0 || _missingTilemaps.Contains(name))
        {
            return null;
        }

        byte[]? pixels;
        if (_tilemapPixels.TryGetValue(name, out pixels))
        {
            return pixels;
        }

        pixels = Images.LoadTilemap(_project + "/tilemaps/" + name + ".png");
        if (pixels == null)
        {
            _missingTilemaps.Add(name);
            return null;
        }

        _tilemapPixels[name] = pixels;
        return pixels;
    }

    // A sprite as pixels, from its .sprite file and its tilemap (null when either is missing).
    private SpriteImage? SpriteOf(string name)
    {
        if (name.Length == 0 || _missingSprites.Contains(name))
        {
            return null;
        }

        SpriteImage? image;
        if (_sprites.TryGetValue(name, out image))
        {
            return image;
        }

        int[]? data = Assets.Load(_project + "/sprites/" + name + ".sprite");
        string tilemap = data != null ? Assets.Tilemap() : "";
        byte[]? map = data != null ? TilemapPixels(tilemap) : null;
        if (data == null || map == null || data.Length < 2)
        {
            _missingSprites.Add(name);
            return null;
        }

        int tw = data[0], th = data[1];
        var result = new SpriteImage();
        result.Tilemap = tilemap;
        result.W = tw * 4;
        result.H = th * 4;
        result.Pixels = new byte[result.W * result.H];
        for (int ty = 0; ty < th; ty++)
        {
            for (int tx = 0; tx < tw; tx++)
            {
                int tile = data[2 + (ty * tw) + tx];
                int sx = (tile % 64) * 4, sy = (tile / 64) * 4;
                for (int v = 0; v < 4; v++)
                {
                    for (int u = 0; u < 4; u++)
                    {
                        result.Pixels[(((ty * 4) + v) * result.W) + (tx * 4) + u] = map[((sy + v) * 256) + sx + u];
                    }
                }
            }
        }

        _sprites[name] = result;
        return result;
    }

    // The OBJECTS tab: the project's tile regions on the current layer's tilemap and all its sprites.
    private void RebuildObjects()
    {
        _objects.Clear();
        if (_project.Length == 0 || _layers.Count == 0)
        {
            return;
        }

        string tilemap = Current().Tilemap;
        List<string> regions = FilesOf(_project, "regions", ".region");
        for (int i = 0; i < regions.Count && tilemap.Length > 0; i++)
        {
            int[]? data = Assets.Load(regions[i]);
            if (data != null && data.Length >= 4 && Assets.Tilemap() == tilemap)
            {
                var o = new ObjectEntry();
                o.Name = Util.Stem(regions[i]);
                o.Visual = 2;
                o.V0 = data[0];
                o.V1 = data[1];
                o.V2 = data[2];
                o.V3 = data[3];
                o.W = data[2] * 4;
                o.H = data[3] * 4;
                _objects.Add(o);
            }
        }

        List<string> sprites = FilesOf(_project, "sprites", ".sprite");
        for (int i = 0; i < sprites.Count; i++)
        {
            SpriteImage? image = SpriteOf(Util.Stem(sprites[i]));
            if (image != null)
            {
                var o = new ObjectEntry();
                o.Name = Util.Stem(sprites[i]);
                o.Visual = 3;
                o.Sprite = o.Name;
                o.W = image.W;
                o.H = image.H;
                _objects.Add(o);
            }
        }

        if (_brush >= _objects.Count)
        {
            _brush = -1;
        }
    }
}
