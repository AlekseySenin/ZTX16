using ZTX16;
using ZTX16.Collections;

namespace ZTX16Sound;

/// <summary>
/// The SONG screen: eight channel lanes of loops, and below them the project's loops and sounds. A loop chosen below is
/// placed with a click on a lane. Choosing a channel (its name) records the piano into it while the song plays.
/// </summary>
public sealed partial class App
{
    private static int LaneWidth => W - 35;
    private const int LaneX = 29, ChannelTop = 211, ChannelRow = 18;
    private const int HierarchyHeight = 58;
    private const int ChipsPerRow = 6;
    private static int ChipStep => (W - 52) / ChipsPerRow;   // loops, sounds and kits below the lanes

    private static readonly string[] Categories = { "LOOPS", "SOUNDS", "KITS", "TEMPLATE" };

    private int _barWidth = 16;
    private int _songBar;                   // first bar shown
    private int _songCursor;                // where playing starts, in ticks
    private int _category;
    private int _chipScroll;
    private Clip? _clip;                    // the selected clip and its lane
    private int _clipLane;
    private int _armed = -1;                // the channel the piano records into
    private int _rulerAnchor;

    // The clip drag: the lane as it was, without the dragged clip.
    private readonly List<Clip> _dragRest = new();
    private bool _dragResize, _dragMoved;
    private int _dragStart, _dragLength, _dragGrab, _dragSongLength;
    private string _lastClick = "";
    private int _lastClickTime = -100;

    // Several clips chosen at once: Shift+drag draws a box around them, Ctrl+drag copies them.
    private readonly List<Clip> _picked = new();
    private readonly List<int> _pickedLane = new();
    private readonly List<Clip> _baseClips = new();         // what was selected when Shift+drag began
    private readonly List<int> _baseLanes = new();
    private bool _boxing, _copying, _moving;    // _copying with _moving: the drag moves the selection
    private int _anchorTick, _anchorLane;

    private void ResetSong()
    {
        _clip = null;
        _songBar = 0;
        _songCursor = 0;
        _armed = -1;
        _engine.LoopOn = false;
        _engine.LoopEnd = _engine.LoopStart;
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
        if (_engine.Mode == Engine.PlaySong)
        {
            // While playing, the lanes turn to the next page when the playing line leaves the screen.
            int bar = (int)_engine.Time / s.BarTicks, visible = Util.Max(1, LaneWidth / _barWidth);
            if (bar < _songBar || bar >= _songBar + visible)
            {
                _songBar = bar;
            }
        }

        Ruler(s);
        GroupMouse(s);
        for (int c = 0; c < 8; c++)
        {
            int y = ChannelTop - ((c + 1) * ChannelRow);
            ChannelLabel(s, c, y);
            Lane(s, c, y + 1, ChannelRow - 2);
        }

        GroupDraw(s);
        int bottom = ChannelTop - (8 * ChannelRow);
        _songBar = _ui.HScroll(902, LaneX, bottom - 5, LaneWidth, _songBar, LaneWidth / _barWidth, bars + 8);
        if (_ui.Over(LaneX, bottom, LaneWidth, ChannelTop + 9 - bottom) && _ui.Wheel != 0)
        {
            if (_ui.Ctrl) _barWidth = Util.Clamp(_barWidth + (_ui.Wheel * 4), 8, 64);
            else _songBar = Util.Max(0, _songBar - _ui.Wheel);
        }

        // The end of the song and the playing position, across all lanes.
        SongLine(s, s.Length, 7);
        bool playing = _engine.Mode == Engine.PlaySong;
        SongLine(s, playing ? (int)_engine.Time : _songCursor, playing ? Ui.Light : Ui.Accent);
        Hierarchy();
    }

    private void ChannelLabel(SongDoc s, int c, int y)
    {
        bool armed = c == _armed;
        if (_ui.Button(0, y + 9, 28, "CH" + c.ToString(), armed, armed ? "RECORDS THE PIANO WHILE THE SONG PLAYS. CLICK: STOP" : "CLICK: RECORD THE PIANO INTO THIS CHANNEL"))
        {
            _armed = armed ? -1 : c;
            _recording = _armed >= 0;
            if (_armed >= 0)
            {
                Status("Channel " + c.ToString() + ": choose a sound or a kit below, then play");
                _category = 1;
            }
        }

        if (armed)
        {
            _ui.Rect(22, y + 11, 4, 5, 7);
        }

        if (_ui.Button(0, y + 1, 13, "M", s.Muted[c], s.Muted[c] ? "MUTED: CLICK TO HEAR" : "MUTE"))
        {
            s.Muted[c] = !s.Muted[c];
            s.TouchMixer();
        }

        if (_ui.Button(15, y + 1, 13, "S", false, "SOLO: MUTE ALL OTHER CHANNELS (AGAIN: ALL ON)"))
        {
            bool alone = !s.Muted[c];
            for (int o = 0; o < 8; o++)
            {
                alone &= o == c || s.Muted[o];
            }

            for (int o = 0; o < 8; o++)
            {
                s.Muted[o] = !alone && o != c;
            }

            s.TouchMixer();
        }
    }

    private void SongTransport(SongDoc s)
    {
        const int Y = 222;
        Transport(1, Y, _recording && _armed >= 0, _armed >= 0 ? "RECORD INTO CHANNEL " + _armed.ToString() : "CHOOSE A CHANNEL FIRST (ITS NAME)");
        if (_ui.Button(59, Y, 25, "METRO", _engine.Metronome, "METRONOME")) _engine.Metronome = !_engine.Metronome;
        int beats = s.Beats, bpm = Util.Round(s.Bpm), bars = Util.Max(1, (s.Length + s.BarTicks - 1) / s.BarTicks);
        int newBeats = _ui.Stepper(86, Y, 34, beats.ToString() + "/4", beats, 1, 16, "BEATS IN A BAR");
        if (newBeats != beats)
        {
            s.Beats = newBeats;
            s.Touch();
        }

        int newBpm = _ui.Stepper(122, Y, 40, bpm.ToString(), bpm, 20, 400, "TEMPO, BEATS PER MINUTE");
        if (newBpm != bpm)
        {
            s.Bpm = newBpm;
            s.Touch();
        }

        int newBars = _ui.Stepper(164, Y, 44, bars.ToString() + " BARS", bars, 1, 999, "LENGTH OF THE SONG");
        if (newBars != bars)
        {
            PushSong();
            s.Length = newBars * s.BarTicks;
            CutSong(s);
            s.Touch();
        }

        if (_ui.Button(210, Y, 22, "PART", _engine.LoopOn, "REPEAT THE PART MARKED ON THE BAR NUMBERS (DRAG THERE TO MARK ONE)") && _engine.LoopEnd > _engine.LoopStart)
        {
            _engine.LoopOn = !_engine.LoopOn;
        }

        if (_ui.Button(234, Y, 20, "LOOP", s.Loop, "THE SONG STARTS AGAIN AT ITS END"))
        {
            s.Loop = !s.Loop;
            s.Touch();
        }
    }

    // Clips past the end of a shortened song go away.
    private static void CutSong(SongDoc s)
    {
        for (int l = 0; l < 8; l++)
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
            _ui.Rect(x, ChannelTop - (8 * ChannelRow), 1, (8 * ChannelRow) + 9, color);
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
        // The repeated part: a band over its bars.
        if (_engine.LoopEnd > _engine.LoopStart)
        {
            int x0 = Util.Max(LaneX, SongX(s, _engine.LoopStart)), x1 = Util.Min(LaneX + LaneWidth, SongX(s, _engine.LoopEnd));
            if (x1 > x0)
            {
                _ui.Rect(x0, ChannelTop + 1, x1 - x0, 2, _engine.LoopOn ? Ui.Accent : Ui.Mid);
            }
        }

        if (_ui.Over(LaneX, ChannelTop + 1, LaneWidth, 8))
        {
            _ui.Tip = "CLICK: PLAY FROM HERE. DRAG: A PART TO REPEAT. RIGHT CLICK: NO PART";
            if (_ui.RightHit)
            {
                _engine.LoopOn = false;
                _engine.LoopEnd = _engine.LoopStart;
            }
        }

        int atBar = Util.Max(0, SongTick(s, _ui.X)) / s.BarTicks;
        if (_ui.Press(904, LaneX, ChannelTop + 1, LaneWidth, 8))
        {
            _rulerAnchor = atBar;
            _songCursor = Util.Min(atBar * s.BarTicks, Util.Max(0, s.Length - s.BarTicks));
            if (_engine.Mode == Engine.PlaySong)
            {
                _engine.StartSong(_songCursor);
            }
        }

        if (_ui.Held(904) && _ui.Left && atBar != _rulerAnchor)
        {
            // Dragging over bars marks a part; playing repeats it, and recording into it replaces the last take.
            _engine.LoopStart = Util.Min(atBar, _rulerAnchor) * s.BarTicks;
            _engine.LoopEnd = Util.Min(s.Length, (Util.Max(atBar, _rulerAnchor) + 1) * s.BarTicks);
            _engine.LoopOn = true;
            _songCursor = _engine.LoopStart;
        }
    }

    // ---- lanes --------------------------------------------------------------------------------------------

    private int ClipColor(Clip c)
    {
        Pattern? p = _library.FindPattern(c.Name);
        return p == null ? 7 : p.Color;
    }

    private void Lane(SongDoc s, int lane, int y, int h)
    {
        _ui.Rect(LaneX, y, LaneWidth, h, s.Muted[lane] ? Ui.Dark : lane % 2 == 0 ? 13 : 16);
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

            _ui.Rect(x0, y, x1 - x0, h, IsPicked(c) ? Ui.Light : ClipColor(c));     // selected clips are white
            _ui.Label(c.Name, x0 + 2, y + ((h - 6) / 2), Ui.Back, Util.Max(4, x1 - x0 - 3));
            _ui.Rect(x1 - 1, y, 1, h, Ui.Back);
            if (IsPicked(c))
            {
                _ui.Frame(x0, y, x1 - x0, h, Ui.Accent);
            }
            else if (c == _clip)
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
            _ui.Tip = _ui.Shift ? "SHIFT+DRAG: SELECT SEVERAL LOOPS"
                : _ui.Ctrl ? "CTRL+DRAG A LOOP: COPY IT (OR ALL THE SELECTED ONES)"
                : under != null && IsPicked(under) && _picked.Count > 1 ? "DRAG: MOVE ALL THE SELECTED LOOPS"
                : under != null ? "DRAG: MOVE, RIGHT EDGE: LENGTH, RIGHT CLICK: REMOVE, DOUBLE CLICK: EDIT" : "CLICK: PLACE THE LOOP " + _pattern;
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
            ClearPicked();
            _clipLane = lane;
            if (under == null)
            {
                _clip = PlaceClip(s, lane);
                _ui.Hold(0);
                return;
            }

            _clip = under;
            if (DoubleClick(under.Name + lane.ToString()))
            {
                OpenItem(KindLoop, under.Name);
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
        if ((!_dragMoved && !changed) || (start == _clip!.Start && length == _clip.Length))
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
        s.Lanes[lane].Clear();
        for (int i = 0; i < _dragRest.Count; i++)
        {
            s.Lanes[lane].Add(CopyClip(_dragRest[i]));
        }

        s.Length = _dragSongLength;
        _clip = s.Put(lane, start, length, name);
    }

    private static Clip CopyClip(Clip c)
    {
        var copy = new Clip();
        copy.Start = c.Start;
        copy.Length = c.Length;
        copy.Name = c.Name;
        return copy;
    }

    private Clip? PlaceClip(SongDoc s, int lane)
    {
        int tick = Util.Max(0, SongTick(s, _ui.X)), start = tick - (tick % s.BarTicks);
        Pattern? p = _library.FindPattern(_pattern);
        if (p == null)
        {
            Status("Choose a loop below, or make one on the LOOP screen");
            return null;
        }

        PushSong();
        int ticks = p.Length * s.TicksPerBeat / p.TicksPerBeat;
        int length = Util.Max(1, (ticks + s.BarTicks - 1) / s.BarTicks) * s.BarTicks;
        return s.Put(lane, start, length, p.Name);
    }

    private void OpenItem(int kind, string name)
    {
        SetTab(kind == KindLoop ? TabLoop : TabSound);
        Select(kind, name);
    }

    // ---- several clips --------------------------------------------------------------------------------------

    private bool IsPicked(Clip c)
    {
        for (int i = 0; i < _picked.Count; i++)
        {
            if (_picked[i] == c) return true;
        }

        return false;
    }

    private void ClearPicked()
    {
        _picked.Clear();
        _pickedLane.Clear();
    }

    // The lane under a height on the screen (clamped to the eight lanes).
    private static int LaneAt(int y) => Util.Clamp((ChannelTop - 1 - y) / ChannelRow, 0, 7);

    // Shift+drag selects the clips in a box; Ctrl+drag on a clip copies the selected clips (or just that one).
    private void GroupMouse(SongDoc s)
    {
        int bottom = ChannelTop - (8 * ChannelRow);
        bool over = _ui.Over(LaneX, bottom, LaneWidth, 8 * ChannelRow);
        int tick = Util.Max(0, SongTick(s, _ui.X)), lane = LaneAt(_ui.Y);
        if (over && _ui.LeftHit && _ui.Shift)
        {
            _ui.Hold(906);
            _boxing = true;
            _anchorTick = tick;
            _anchorLane = lane;

            // Shift adds to what is already selected.
            _baseClips.Clear();
            _baseLanes.Clear();
            for (int i = 0; i < _picked.Count; i++)
            {
                _baseClips.Add(_picked[i]);
                _baseLanes.Add(_pickedLane[i]);
            }
        }
        else if (over && _ui.LeftHit && _ui.Ctrl)
        {
            Clip? c = SongDoc.ClipAt(s.Lanes[lane], tick);
            if (c != null)
            {
                if (!IsPicked(c))
                {
                    ClearPicked();
                    _picked.Add(c);
                    _pickedLane.Add(lane);
                }

                _ui.Hold(907);
                _copying = true;
                _moving = false;
                _anchorTick = tick;
                _anchorLane = lane;
            }
        }
        else if (over && _ui.LeftHit && _picked.Count > 1)
        {
            // A plain drag on a selected clip moves the whole selection.
            Clip? c = SongDoc.ClipAt(s.Lanes[lane], tick);
            if (c != null && IsPicked(c))
            {
                _ui.Hold(909);
                _copying = true;
                _moving = true;
                _anchorTick = tick;
                _anchorLane = lane;
            }
        }

        if (_boxing)
        {
            if (!_ui.Left)
            {
                _boxing = false;
                int count = _picked.Count;
                if (count > 0) Status(count.ToString() + " loops selected: Ctrl+drag copies them, Delete removes them");
                return;
            }

            int t0 = Util.Min(_anchorTick, tick), t1 = Util.Max(_anchorTick, tick);
            int l0 = Util.Min(_anchorLane, lane), l1 = Util.Max(_anchorLane, lane);
            ClearPicked();
            for (int i = 0; i < _baseClips.Count; i++)
            {
                _picked.Add(_baseClips[i]);
                _pickedLane.Add(_baseLanes[i]);
            }

            for (int l = l0; l <= l1; l++)
            {
                List<Clip> clips = s.Lanes[l];
                for (int i = 0; i < clips.Count; i++)
                {
                    if (clips[i].Start <= t1 && clips[i].End > t0 && !IsPicked(clips[i]))
                    {
                        _picked.Add(clips[i]);
                        _pickedLane.Add(l);
                    }
                }
            }
        }

        if (_copying && !_ui.Left)
        {
            _copying = false;
            CopyPicked(s, CopyTicks(s, tick), lane - _anchorLane, _moving);
        }
    }

    // How far the copy goes: whole bars.
    private int CopyTicks(SongDoc s, int tick) => Util.Round((tick - _anchorTick) / (float)s.BarTicks) * s.BarTicks;

    // Copies the selected clips (or moves them: the originals go away) by whole bars and lanes.
    private void CopyPicked(SongDoc s, int ticks, int lanes, bool move)
    {
        if (ticks == 0 && lanes == 0)
        {
            return;
        }

        // The copies are worked out first: placing one may cut a clip that is also being copied.
        var starts = new List<int>();
        var lengths = new List<int>();
        var names = new List<string>();
        var targets = new List<int>();
        for (int i = 0; i < _picked.Count; i++)
        {
            int start = _picked[i].Start + ticks, target = _pickedLane[i] + lanes;
            if (start >= 0 && target >= 0 && target < 8)
            {
                starts.Add(start);
                lengths.Add(_picked[i].Length);
                names.Add(_picked[i].Name);
                targets.Add(target);
            }
        }

        if (starts.Count == 0)
        {
            return;
        }

        PushSong();
        if (move)
        {
            for (int i = 0; i < _picked.Count; i++)
            {
                s.Lanes[_pickedLane[i]].Remove(_picked[i]);
            }
        }

        ClearPicked();
        for (int i = 0; i < starts.Count; i++)
        {
            _picked.Add(s.Put(targets[i], starts[i], lengths[i], names[i]));
            _pickedLane.Add(targets[i]);
        }

        _clip = null;
        int copied = starts.Count;
        Status((move ? "Moved " : "Copied ") + copied.ToString() + " loops");
    }

    // The selection box while Shift is dragged, and outlines where the copies will go while Ctrl is dragged.
    private void GroupDraw(SongDoc s)
    {
        int tick = Util.Max(0, SongTick(s, _ui.X)), lane = LaneAt(_ui.Y);
        if (_boxing)
        {
            int l0 = Util.Min(_anchorLane, lane), l1 = Util.Max(_anchorLane, lane);
            int x0 = Util.Max(LaneX, SongX(s, Util.Min(_anchorTick, tick))), x1 = Util.Min(LaneX + LaneWidth, SongX(s, Util.Max(_anchorTick, tick)) + 1);
            int y0 = ChannelTop - ((l1 + 1) * ChannelRow), y1 = ChannelTop - (l0 * ChannelRow);
            _ui.Frame(x0, y0, Util.Max(1, x1 - x0), y1 - y0, Ui.Light);
        }

        if (!_copying)
        {
            return;
        }

        int ticks = CopyTicks(s, tick), lanes = lane - _anchorLane;
        for (int i = 0; i < _picked.Count; i++)
        {
            int target = _pickedLane[i] + lanes, start = _picked[i].Start + ticks;
            int x0 = Util.Max(LaneX, SongX(s, start)), x1 = Util.Min(LaneX + LaneWidth, SongX(s, start + _picked[i].Length));
            if (target < 0 || target > 7 || start < 0 || x1 <= x0)
            {
                continue;
            }

            _ui.Frame(x0, ChannelTop - ((target + 1) * ChannelRow) + 1, x1 - x0, ChannelRow - 2, Ui.Light);
        }

        _ui.Tip = _moving ? "RELEASE: MOVE HERE" : "RELEASE: COPY HERE";
    }

    private void DeleteSelected()
    {
        if (_tab == TabSong && _picked.Count > 0)
        {
            PushSong();
            for (int i = 0; i < _picked.Count; i++)
            {
                _library.Song.Lanes[_pickedLane[i]].Remove(_picked[i]);
            }

            ClearPicked();
            _clip = null;
            _library.Song.Touch();
        }
        else if (_tab == TabLoop && _notePicked.Count > 0)
        {
            Pattern? p = _library.FindPattern(_pattern);
            if (p != null)
            {
                PushLoop(p);
                for (int i = 0; i < _notePicked.Count; i++)
                {
                    p.Notes.Remove(_notePicked[i]);
                }

                _notePicked.Clear();
                _note = null;
                p.Touch();
            }
        }
        else if (_tab == TabSong && _clip != null)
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
        _ui.Rect(0, 0, W, HierarchyHeight, 18);
        _ui.Rect(0, 0, 44, HierarchyHeight, 13);
        for (int i = 0; i < Categories.Length; i++)
        {
            int y = HierarchyHeight - 10 - (i * 10);
            bool over = _ui.Over(0, y, 44, 10);
            if (i == _category || over)
            {
                _ui.Rect(0, y, 44, 10, i == _category ? Ui.Green : 16);
            }

            _ui.Label(Categories[i], 3, y + 2, i == _category ? Ui.Back : Ui.Light);
            if (over && _ui.LeftHit)
            {
                _category = i;
                _chipScroll = 0;
            }
        }

        if (_category == 3)
        {
            TemplateChips();
            return;
        }

        bool loops = _category == 0, kits = _category == 2;
        int builtIn = Presets.Kits.Length;
        int total = loops ? _library.Patterns.Count : kits ? builtIn + _library.Kits.Count : _library.Patches.Count, shown = 0;
        for (int i = 0; i < total; i++)
        {
            int slot = i - (_chipScroll * ChipsPerRow);
            if (slot < 0 || slot >= ChipsPerRow * 5)
            {
                continue;
            }

            shown++;
            string name = loops ? _library.Patterns[i].Name : kits ? (i < builtIn ? Presets.Kits[i] : _library.Kits[i - builtIn].Name) : _library.Patches[i].Name;
            int x = 46 + ((slot % ChipsPerRow) * ChipStep), y = HierarchyHeight - 10 - ((slot / ChipsPerRow) * 11);
            bool selected = loops ? name == _pattern : kits ? name == _kit : name == _patch && _kit.Length == 0;
            _ui.Rect(x, y, ChipStep - 1, 9, loops ? _library.Patterns[i].Color : kits ? 8 : 27);
            _ui.Label(name, x + 2, y + 1, Ui.Back, ChipStep - 4);
            if (selected)
            {
                _ui.Frame(x - 1, y - 1, ChipStep + 1, 11, Ui.Light);
            }

            if (_ui.Over(x, y, ChipStep - 1, 9))
            {
                _ui.Tip = kits ? name + ": THE WHITE KEYS PLAY ITS TRACKS INTO THE CHOSEN CHANNEL" : name + ": CLICK CHOOSES, DOUBLE CLICK EDITS";
                if (_ui.LeftHit && kits)
                {
                    _kit = name;
                }
                else if (_ui.LeftHit)
                {
                    int kind = loops ? KindLoop : KindSound;
                    if (!loops)
                    {
                        _kit = "";
                    }

                    Select(kind, name);
                    if (DoubleClick("chip" + name)) OpenItem(kind, name);
                }
            }
        }

        if (shown == 0)
        {
            _ui.Label("EMPTY: USE NEW IN THE TOOLBAR", 50, 30, Ui.Soft);
        }

        if (_ui.Over(44, 0, W - 44, HierarchyHeight))
        {
            _chipScroll -= _ui.Wheel;
        }

        _chipScroll = _ui.VScroll(905, W - 5, 0, HierarchyHeight, _chipScroll, 5, (total + ChipsPerRow - 1) / ChipsPerRow);
    }

    // TEMPLATE: the sound templates, grouped by what they play (wave blue, sample pink, wavetable purple). A click adds
    // the template to the project as a sound and chooses it.
    private void TemplateChips()
    {
        var order = new List<int>();
        for (int g = 0; g < 3; g++)
        {
            for (int i = 0; i < Presets.SoundCount; i++)
            {
                if (Presets.Category(i) == g) order.Add(i);
            }
        }

        string[] groups = { "WAVE", "SAMPLE", "WAVETABLE" };
        int[] colors = { Ui.Blue, 8, Ui.Purple };
        for (int i = 0; i < order.Count; i++)
        {
            int slot = i - (_chipScroll * ChipsPerRow);
            if (slot < 0 || slot >= ChipsPerRow * 5)
            {
                continue;
            }

            int index = order[i], group = Presets.Category(index);
            string name = Presets.SoundName(index);
            int x = 46 + ((slot % ChipsPerRow) * ChipStep), y = HierarchyHeight - 10 - ((slot / ChipsPerRow) * 11);
            _ui.Rect(x, y, ChipStep - 1, 9, colors[group]);
            _ui.Label(name, x + 2, y + 1, Ui.Back, ChipStep - 4);
            if (_ui.Over(x, y, ChipStep - 1, 9))
            {
                _ui.Tip = name + " (" + groups[group] + "): CLICK ADDS IT TO THE PROJECT'S SOUNDS";
                if (_ui.LeftHit)
                {
                    Patch p = Presets.AddSound(_library, index);
                    _kit = "";
                    Select(KindSound, p.Name);
                    _category = 1;
                    _chipScroll = 0;
                    Status("Added the sound " + p.Name + ": it is chosen in SOUNDS");
                    return;
                }
            }
        }

        if (_ui.Over(44, 0, W - 44, HierarchyHeight))
        {
            _chipScroll -= _ui.Wheel;
        }

        _chipScroll = _ui.VScroll(905, W - 5, 0, HierarchyHeight, _chipScroll, 5, (order.Count + ChipsPerRow - 1) / ChipsPerRow);
    }
}
