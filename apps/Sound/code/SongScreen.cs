using ZTX16;
using ZTX16.Collections;

namespace ZTX16Sound;

/// <summary>
/// The SONG screen: eight channel lanes of loops, the shared units' lanes of presets with their targets, and the
/// hierarchy of everything in the project, from which a loop or preset is chosen and then placed on a lane.
/// </summary>
public sealed partial class App
{
    private const int LaneX = 29, LaneWidth = 221, ChannelTop = 211, ChannelRow = 13, UnitTop = 99, UnitRow = 18, UnitRows = 3;
    private const int HierarchyHeight = 44;

    private static readonly string[] UnitNames = { "FX1", "FX2", "FLT1", "FLT2", "LFO1", "LFO2" };
    private static readonly string[] Categories = { "LOOPS", "SOUNDS", "FX", "FILTERS", "LFO" };

    private int _barWidth = 16;
    private int _songBar;                   // first bar shown
    private int _unitScroll;
    private int _songCursor;                // where playing starts, in ticks
    private int _category;
    private int _chipScroll;
    private Clip? _clip;                    // the selected clip and its lane
    private int _clipLane;
    private int _target = 8;                // target of new target clips

    // The clip drag: the lane as it was, without the dragged clip.
    private readonly List<Clip> _dragRest = new();
    private bool _dragResize, _dragMoved;
    private int _dragStart, _dragLength, _dragGrab, _dragSongLength;
    private string _lastClick = "";
    private int _lastClickTime = -100;

    private void ResetSong()
    {
        _clip = null;
        _songBar = 0;
        _songCursor = 0;
        ClearUndo();
    }

    // Two clicks on the same thing within a third of a second.
    private bool DoubleClick(string what)
    {
        bool twice = what == _lastClick && _blink - _lastClickTime < 20;
        _lastClick = twice ? "" : what;
        _lastClickTime = _blink;
        return twice;
    }

    private void SongScreen()
    {
        SongDoc s = _library.Song;
        SongTransport(s);
        int bars = Util.Max(1, (s.Length + s.BarTicks - 1) / s.BarTicks);
        int shown = LaneWidth / _barWidth;
        Ruler(s);

        for (int c = 0; c < 8; c++)
        {
            int y = ChannelTop - ((c + 1) * ChannelRow);
            string name = c < 6 ? "SYN" : "SMP";
            if (_ui.Button(0, y + 2, 28, name + c.ToString(), !_engine.Muted[c] && _clipLane == c && _clip != null, _engine.Muted[c] ? "MUTED: CLICK TO HEAR" : "CLICK: MUTE"))
            {
                _engine.Muted[c] = !_engine.Muted[c];
            }

            if (_engine.Muted[c])
            {
                _ui.Rect(2, y + 6, 24, 1, 7);
            }

            Lane(s, c, y + 1, ChannelRow - 2);
        }

        _songBar = _ui.HScroll(902, LaneX, 101, LaneWidth, _songBar, shown, bars + 8);
        if (_ui.Over(LaneX, UnitTop - (UnitRow * UnitRows), LaneWidth, ChannelTop + 9 - (UnitTop - (UnitRow * UnitRows))) && _ui.Wheel != 0 && (_ui.Ctrl || _ui.Shift || _ui.Y > 104))
        {
            if (_ui.Ctrl) _barWidth = Util.Clamp(_barWidth + (_ui.Wheel * 4), 8, 64);
            else _songBar = Util.Max(0, _songBar - _ui.Wheel);
        }

        _unitScroll = _ui.VScroll(903, 251, UnitTop - (UnitRow * UnitRows), UnitRow * UnitRows, _unitScroll, UnitRows, 6);
        if (_ui.Wheel != 0 && !_ui.Ctrl && !_ui.Shift && _ui.Over(0, UnitTop - (UnitRow * UnitRows), LaneX, UnitRow * UnitRows))
        {
            _unitScroll = Util.Clamp(_unitScroll - _ui.Wheel, 0, 6 - UnitRows);
        }

        for (int r = 0; r < UnitRows; r++)
        {
            int u = r + _unitScroll, y = UnitTop - ((r + 1) * UnitRow);
            _ui.Label(UnitNames[u], 2, y + 10, Ui.Light);
            if (u < 4)
            {
                _ui.Label("TO", 2, y + 1, Ui.Soft);
                Lane(s, SongDoc.FirstTarget + u, y, 7);
            }

            Lane(s, SongDoc.FirstUnit + u, y + 8, 9);
        }

        // The end of the song and the playing position, across all lanes.
        SongLine(s, s.Length, 7);
        SongLine(s, _engine.Mode == Engine.PlaySong ? (int)_engine.Time : _songCursor, _engine.Mode == Engine.PlaySong ? Ui.Light : Ui.Accent);
        Hierarchy();
    }

    private void SongTransport(SongDoc s)
    {
        const int Y = 222;
        bool playing = _engine.Mode == Engine.PlaySong && _engine.Playing;
        if (_ui.Button(1, Y, 25, playing ? "PAUSE" : "PLAY", playing, "PLAY / PAUSE (SPACE)")) PlayPause();
        if (_ui.Button(27, Y, 21, "STOP", false, "STOP AND BACK TO THE START"))
        {
            StopPlaying();
            _songCursor = 0;
        }

        if (_ui.Button(49, Y, 17, "REC", _recording, "RECORD THE PIANO INTO A NEW LOOP ON THE CHOSEN CHANNEL")) ToggleRecord();
        if (_ui.Button(67, Y, 25, "METRO", _engine.Metronome, "METRONOME")) _engine.Metronome = !_engine.Metronome;
        int beats = s.Beats, bpm = Util.Round(s.Bpm), bars = Util.Max(1, (s.Length + s.BarTicks - 1) / s.BarTicks);
        int newBeats = _ui.Stepper(94, Y, 34, beats.ToString() + "/4", beats, 1, 16, "BEATS IN A BAR");
        if (newBeats != beats)
        {
            s.Beats = newBeats;
            s.Touch();
        }

        int newBpm = _ui.Stepper(130, Y, 40, bpm.ToString(), bpm, 20, 400, "TEMPO, BEATS PER MINUTE");
        if (newBpm != bpm)
        {
            s.Bpm = newBpm;
            s.Touch();
        }

        int newBars = _ui.Stepper(172, Y, 52, bars.ToString() + " BARS", bars, 1, 999, "LENGTH OF THE SONG");
        if (newBars != bars)
        {
            PushSong();
            s.Length = newBars * s.BarTicks;
            CutSong(s);
            s.Touch();
        }

        if (_ui.Button(226, Y, 28, "REPEAT", s.Loop, "THE SONG STARTS AGAIN AT ITS END"))
        {
            s.Loop = !s.Loop;
            s.Touch();
        }
    }

    // Clips past the end of a shortened song go away.
    private static void CutSong(SongDoc s)
    {
        for (int l = 0; l < SongDoc.LaneCount; l++)
        {
            List<Clip> lane = s.Lanes[l];
            for (int i = lane.Count - 1; i >= 0; i--)
            {
                if (lane[i].Start >= s.Length) lane.RemoveAt(i);
                else if (lane[i].End > s.Length) lane[i].Length = s.Length - lane[i].Start;
            }
        }
    }

    private int SongX(SongDoc s, int tick) => LaneX + ((tick - (_songBar * s.BarTicks)) * _barWidth / s.BarTicks);

    private int SongTick(SongDoc s, int x) => (_songBar * s.BarTicks) + Util.FloorDiv((x - LaneX) * s.BarTicks, _barWidth);

    private void SongLine(SongDoc s, int tick, int color)
    {
        int x = SongX(s, tick);
        if (x >= LaneX && x < LaneX + LaneWidth)
        {
            int bottom = UnitTop - (UnitRow * UnitRows);
            _ui.Rect(x, ChannelTop - (8 * ChannelRow), 1, 8 * ChannelRow + 9, color);
            _ui.Rect(x, bottom, 1, UnitTop - bottom, color);
        }
    }

    private void Ruler(SongDoc s)
    {
        _ui.Rect(LaneX, ChannelTop + 1, LaneWidth, 8, Ui.Dark);
        int every = _barWidth >= 16 ? 1 : 2;
        for (int b = 0; b * _barWidth < LaneWidth - 8; b += every)
        {
            int bar = _songBar + b + 1;
            _ui.Label(bar.ToString(), LaneX + (b * _barWidth) + 1, ChannelTop + 2, Ui.Soft);
        }

        _ui.Label("CHAN", 2, ChannelTop + 2, Ui.Soft);
        if (_ui.Over(LaneX, ChannelTop + 1, LaneWidth, 8))
        {
            _ui.Tip = "CLICK: PLAY FROM HERE";
        }

        if (_ui.Press(904, LaneX, ChannelTop + 1, LaneWidth, 8))
        {
            int tick = Util.Max(0, SongTick(s, _ui.X));
            _songCursor = Util.Min(tick - (tick % s.BarTicks), Util.Max(0, s.Length - s.BarTicks));
            if (_engine.Mode == Engine.PlaySong)
            {
                _engine.StartSong(_songCursor);
            }
        }
    }

    // ---- lanes --------------------------------------------------------------------------------------------

    private static bool IsTargetLane(int lane) => lane >= SongDoc.FirstTarget;

    private static int PresetKind(int lane) => lane < 10 ? Preset.Effect : lane < 12 ? Preset.Filter : Preset.Lfo;

    private static string TargetName(int target) => target == 8 ? "GLOBAL" : "CHANNEL " + target.ToString();

    private int ClipColor(int lane, Clip c)
    {
        if (IsTargetLane(lane)) return Ui.Cyan;
        if (lane >= 8) return _library.FindPreset(PresetKind(lane), c.Name) == null ? 7 : Ui.Purple;
        Pattern? p = _library.FindPattern(c.Name);
        return p == null ? 7 : p.Color;
    }

    private void Lane(SongDoc s, int lane, int y, int h)
    {
        _ui.Rect(LaneX, y, LaneWidth, h, lane >= 8 ? Ui.Dark : lane < 6 ? 13 : 16);
        for (int x = LaneX; x < LaneX + LaneWidth; x += _barWidth)
        {
            _ui.Rect(x, y, 1, h, Ui.Back);
        }

        List<Clip> clips = s.Lanes[lane];
        Clip? under = null;
        for (int i = 0; i < clips.Count; i++)
        {
            Clip c = clips[i];
            int x0 = Util.Max(LaneX, SongX(s, c.Start)), x1 = Util.Min(LaneX + LaneWidth, SongX(s, c.End));
            if (x1 <= x0)
            {
                continue;
            }

            _ui.Rect(x0, y, x1 - x0, h, ClipColor(lane, c));
            string text = IsTargetLane(lane) ? TargetName(c.Target) : c.Name;
            _ui.Label(text, x0 + 2, y + ((h - 6) / 2), Ui.Back, Util.Max(4, x1 - x0 - 3));
            _ui.Rect(x1 - 1, y, 1, h, Ui.Back);
            if (c == _clip)
            {
                _ui.Frame(x0, y, x1 - x0, h, Ui.Light);
            }

            if (_ui.Y >= y && _ui.Y < y + h && _ui.X >= x0 && _ui.X < x1)
            {
                under = c;
            }
        }

        int id = 500 + lane;
        if (_ui.Over(LaneX, y, LaneWidth, h))
        {
            _ui.Tip = under != null ? (IsTargetLane(lane) ? "CLICK: NEXT TARGET, " : "") + "DRAG: MOVE, RIGHT EDGE: LENGTH, RIGHT CLICK: REMOVE"
                : IsTargetLane(lane) ? "CLICK: WHAT THE UNIT WORKS ON" : lane < 8 ? "CLICK: PLACE THE LOOP " + _pattern : "CLICK: PLACE THE PRESET " + _preset[PresetKind(lane)];
            if (_ui.RightHit)
            {
                if (under != null)
                {
                    PushSong();
                    clips.Remove(under);
                    s.Touch();
                }

                return;
            }
        }

        if (_ui.Press(id, LaneX, y, LaneWidth, h))
        {
            _clipLane = lane;
            if (under == null)
            {
                _clip = PlaceClip(s, lane);
                _ui.Hold(0);
                return;
            }

            _clip = under;
            if (!IsTargetLane(lane) && DoubleClick(under.Name + lane.ToString()))
            {
                OpenItem(lane < 8 ? 4 : PresetKind(lane), under.Name);
                _ui.Hold(0);
                return;
            }

            StartClipDrag(s, clips, under);
        }

        if (_clipLane == lane && _clip != null && _ui.Held(id) && _ui.Left)
        {
            DragClip(s, lane);
        }
    }

    private void StartClipDrag(SongDoc s, List<Clip> clips, Clip clip)
    {
        _dragRest.Clear();
        for (int i = 0; i < clips.Count; i++)
        {
            if (clips[i] != clip)
            {
                _dragRest.Add(CopyClip(clips[i]));
            }
        }

        int edge = SongX(s, clip.End);
        _dragResize = _ui.X >= edge - 3;
        _dragStart = clip.Start;
        _dragLength = clip.Length;
        _dragSongLength = s.Length;
        _dragGrab = SongTick(s, _ui.X) - clip.Start;
        _dragMoved = false;
    }

    private void DragClip(SongDoc s, int lane)
    {
        int bar = s.BarTicks, tick = SongTick(s, _ui.X), start = _dragStart, length = _dragLength;
        if (_dragResize)
        {
            int end = Util.Max(start + bar, Util.Round(tick / (float)bar) * bar);
            length = end - start;
        }
        else
        {
            start = Util.Max(0, Util.Round((tick - _dragGrab) / (float)bar) * bar);
        }

        // A press that does not reach another bar leaves the clip as it is.
        bool changed = _dragResize ? Util.Round(tick / (float)bar) * bar != _dragStart + _dragLength : start != _dragStart - (_dragStart % bar);
        if (!_dragMoved && !changed)
        {
            return;
        }

        if (start == _clip!.Start && length == _clip.Length)
        {
            return;
        }

        if (!_dragMoved)
        {
            PushSong();
            _dragMoved = true;
            _lastClick = "";
        }

        string name = _clip.Name;
        int target = _clip.Target;
        s.Lanes[lane].Clear();
        for (int i = 0; i < _dragRest.Count; i++)
        {
            s.Lanes[lane].Add(CopyClip(_dragRest[i]));
        }

        s.Length = _dragSongLength;
        _clip = s.Put(lane, start, length, name, target);
    }

    private static Clip CopyClip(Clip c)
    {
        var copy = new Clip();
        copy.Start = c.Start;
        copy.Length = c.Length;
        copy.Name = c.Name;
        copy.Target = c.Target;
        return copy;
    }

    // A click on a target clip that did not move it.
    private void ReleaseClip()
    {
        if (_clip != null && IsTargetLane(_clipLane) && !_dragMoved && _dragLength > 0)
        {
            PushSong();
            _clip.Target = (_clip.Target + 1) % 9;
            _target = _clip.Target;
            _library.Song.Touch();
        }

        _dragLength = 0;
    }

    private Clip? PlaceClip(SongDoc s, int lane)
    {
        int tick = Util.Max(0, SongTick(s, _ui.X)), start = tick - (tick % s.BarTicks), length = s.BarTicks;
        if (IsTargetLane(lane))
        {
            PushSong();
            return s.Put(lane, start, Room(s.Lanes[lane], start, s.BarTicks * 4), "", _target);
        }

        if (lane >= 8)
        {
            int kind = PresetKind(lane);
            if (_library.FindPreset(kind, _preset[kind]) == null)
            {
                Status("No " + Kinds[kind] + " preset: make one on its screen");
                return null;
            }

            PushSong();
            length = Room(s.Lanes[lane], start, s.BarTicks * 4);
            if (lane < SongDoc.FirstLfo)
            {
                List<Clip> targets = s.Lanes[lane + 6];
                if (SongDoc.ClipAt(targets, start) == null)
                {
                    s.Put(lane + 6, start, Room(targets, start, length), "", _target);
                }
            }

            return s.Put(lane, start, length, _preset[kind], 0);
        }

        Pattern? p = _library.FindPattern(_pattern);
        if (p == null)
        {
            Status("Choose a loop below, or make one on the LOOP screen");
            return null;
        }

        Patch? patch = _library.FindPatch(p.Patch);
        if (patch != null && patch.Synth != lane < 6)
        {
            Status(patch.Synth ? "A synth loop plays on channels 0-5" : "A sample or wavetable loop plays on channels 6-7");
            return null;
        }

        PushSong();
        int ticks = p.Length * s.TicksPerBeat / p.TicksPerBeat;
        length = Util.Max(1, (ticks + s.BarTicks - 1) / s.BarTicks) * s.BarTicks;
        return s.Put(lane, start, length, p.Name, 0);
    }

    // The wanted length, or less if another clip follows sooner.
    private static int Room(List<Clip> lane, int start, int wanted)
    {
        for (int i = 0; i < lane.Count; i++)
        {
            if (lane[i].Start > start && lane[i].Start - start < wanted)
            {
                wanted = lane[i].Start - start;
            }
        }

        return wanted;
    }

    private void OpenItem(int kind, string name)
    {
        SetTab(kind == 4 ? TabLoop : kind == 3 ? TabSound : TabEffects + kind);
        Select(kind, name);
    }

    private void DeleteSelected()
    {
        if (_tab == TabSong && _clip != null)
        {
            PushSong();
            _library.Song.Lanes[_clipLane].Remove(_clip);
            _clip = null;
            _library.Song.Touch();
        }
        else if (_tab == TabLoop && _note != null)
        {
            Pattern? p = _library.FindPattern(_pattern);
            if (p != null)
            {
                PushLoop(p);
                p.Notes.Remove(_note);
                _note = null;
                p.Touch();
            }
        }
    }

    // ---- hierarchy ----------------------------------------------------------------------------------------

    private void Hierarchy()
    {
        _ui.Rect(0, 0, 256, HierarchyHeight, 18);
        _ui.Rect(0, 0, 44, HierarchyHeight, 13);
        for (int i = 0; i < Categories.Length; i++)
        {
            int y = HierarchyHeight - 9 - (i * 9);
            bool over = _ui.Over(0, y, 44, 9);
            if (i == _category || over)
            {
                _ui.Rect(0, y, 44, 9, i == _category ? Ui.Green : 16);
            }

            _ui.Label(Categories[i], 3, y + 1, i == _category ? Ui.Back : Ui.Light);
            if (over && _ui.LeftHit)
            {
                _category = i;
                _chipScroll = 0;
            }
        }

        int kind = _category == 0 ? 4 : _category == 1 ? 3 : _category - 2;
        int count = 0, shown = 0;
        int total = kind == 4 ? _library.Patterns.Count : kind == 3 ? _library.Patches.Count : _library.Presets.Count;
        for (int i = 0; i < total; i++)
        {
            string name = kind == 4 ? _library.Patterns[i].Name : kind == 3 ? _library.Patches[i].Name : _library.Presets[i].Name;
            if (kind < 3 && _library.Presets[i].Kind != kind)
            {
                continue;
            }

            int slot = count - (_chipScroll * 4);
            count++;
            if (slot < 0 || slot >= 16)
            {
                continue;
            }

            shown++;
            int x = 46 + ((slot % 4) * 51), y = HierarchyHeight - 10 - ((slot / 4) * 11);
            bool selected = kind == 4 ? name == _pattern : kind == 3 ? name == _patch : name == _preset[kind];
            _ui.Rect(x, y, 50, 9, kind == 4 ? _library.Patterns[i].Color : kind == 3 ? 27 : Ui.Purple);
            _ui.Label(name, x + 2, y + 1, Ui.Back, 47);
            if (selected)
            {
                _ui.Frame(x - 1, y - 1, 52, 11, Ui.Light);
            }

            if (_ui.Over(x, y, 50, 9))
            {
                _ui.Tip = name + ": CLICK CHOOSES, DOUBLE CLICK EDITS";
                if (_ui.LeftHit)
                {
                    Select(kind, name);
                    if (DoubleClick("chip" + name)) OpenItem(kind, name);
                }
            }
        }

        if (shown == 0)
        {
            _ui.Label("EMPTY: USE NEW IN THE TOOLBAR", 50, 24, Ui.Soft);
        }

        int rows = (count + 3) / 4;
        if (_ui.Over(44, 0, 212, HierarchyHeight))
        {
            _chipScroll -= _ui.Wheel;
        }

        _chipScroll = _ui.VScroll(905, 251, 0, HierarchyHeight, _chipScroll, 4, rows);
    }
}
