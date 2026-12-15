using ZTX16;
using ZTX16.Collections;

namespace ZTX16Sound;

/// <summary>One undo step: a loop's notes or a song's lanes, as they were.</summary>
public sealed class UndoStep
{
    public Pattern? Pattern;
    public readonly List<Note> Notes = new();
    public SongDoc? Song;
    public readonly List<Clip>[] Lanes = new List<Clip>[8];
    public int Length;
}

/// <summary>The LOOP screen: a piano roll with note loudness, and recording from the piano.</summary>
public sealed partial class App
{
    private static int RollWidth => W - 29;
    private const int RollX = 23, RollY = 30, RollHeight = 168, PitchHeight = 6, LoudY = 7, LoudHeight = 21;
    private const int RollRows = RollHeight / PitchHeight;

    private int _tickWidth = 8;
    private int _rollTick;
    private int _rollLow = 48;
    private Note? _note;
    private int _noteLength = 2;
    private bool _noteResize;
    private int _noteGrab;
    private readonly List<Note> _noteRest = new();

    // Several notes chosen at once: Shift+drag draws a box around them, Ctrl+drag copies them.
    private readonly List<Note> _notePicked = new();
    private readonly List<Note> _baseNotes = new();         // what was selected when Shift+drag began
    private bool _noteBoxing, _noteCopying, _noteMoving;    // _noteCopying with _noteMoving: the drag moves the selection
    private int _noteAnchorTick, _noteAnchorPitch;

    private bool _recording;
    private int _recPitch = -1, _recStart;
    private readonly List<Note> _take = new();

    private readonly List<UndoStep> _undo = new();
    private readonly List<UndoStep> _redo = new();

    private void LoopScreen()
    {
        ItemRow(222, 4, 1, 62);
        Pattern? p = _library.FindPattern(_pattern);
        if (p == null)
        {
            _ui.Label("NO LOOPS YET: PRESS NEW", 80, 120, Ui.Soft);
            return;
        }

        Transport(129, 222, _recording, "RECORD THE PIANO WHILE PLAYING");
        if (_ui.Button(186, 222, 25, "METRO", _engine.Metronome, "METRONOME")) _engine.Metronome = !_engine.Metronome;
        if (_ui.Button(212, 222, 42, "REPEAT", p.Loop, "IN A SONG THE LOOP REPEATS UNTIL ITS CLIP ENDS"))
        {
            p.Loop = !p.Loop;
            p.Touch();
        }

        LoopSettings(p);
        if (_engine.Mode == Engine.PlayLoop)
        {
            // While playing, the roll turns to the next page when the playing line leaves the screen.
            int at = (int)_engine.Time % Util.Max(1, p.Length), visible = RollWidth / _tickWidth;
            if (at < _rollTick || at >= _rollTick + visible)
            {
                _rollTick = Util.Min(at, Util.Max(0, p.Length - visible));
            }
        }

        Roll(p);
        LoopRuler(p, RollX, RollY + RollHeight + 1, RollWidth, _rollTick, _tickWidth);
        CursorLine(RollX, RollY, RollHeight, RollWidth, _rollTick, _tickWidth);
        Loudness(p);
        _rollTick = _ui.HScroll(911, RollX, 1, RollWidth, _rollTick, RollWidth / _tickWidth, p.Length);
        _rollLow = _ui.VScroll(912, W - 5, RollY, RollHeight, 128 - RollRows - _rollLow, RollRows, 128);
        _rollLow = 128 - RollRows - _rollLow;
    }

    private void LoopSettings(Pattern p)
    {
        const int Y = 212;
        if (_ui.Button(1, Y, 8, "<", false, "PREVIOUS SOUND")) StepPatch(p, -1);
        Patch? patch = _library.FindPatch(p.Patch);
        if (_ui.Over(10, Y, 56, 9) && _ui.RightHit && patch != null)
        {
            OpenItem(3, p.Patch);
        }

        DropField(DropLoopSound, 10, Y, 56, p.Patch, patch == null ? 7 : Ui.Light, "THE SOUND OF THIS LOOP. CLICK: CHOOSE, RIGHT CLICK: EDIT IT");

        if (_ui.Button(67, Y, 8, ">", false, "NEXT SOUND")) StepPatch(p, 1);
        int bars = p.Bars, beats = p.Beats, bpm = Util.Round(p.Bpm);
        int newBars = _ui.Stepper(78, Y, 52, bars.ToString() + " BARS", bars, 1, 64, "LENGTH");
        if (newBars != bars)
        {
            PushLoop(p);
            p.SetLength(newBars * p.BarTicks);
            _note = null;
        }

        int newBeats = _ui.Stepper(132, Y, 34, beats.ToString() + "/4", beats, 1, 16, "BEATS IN A BAR");
        if (newBeats != beats)
        {
            PushLoop(p);
            p.Beats = newBeats;
            p.SetLength(bars * p.BarTicks);
            _note = null;
        }

        int newBpm = _ui.Stepper(168, Y, 40, bpm.ToString(), bpm, 20, 400, "TEMPO OF THE LOOP ON ITS OWN");
        if (newBpm != bpm)
        {
            p.Bpm = newBpm;
            p.Touch();
        }

        _ui.Label("COLOR", 212, Y + 1, Ui.Soft);
        _ui.Rect(234, Y, 20, 9, p.Color);
        if (_ui.Over(234, Y, 20, 9))
        {
            _ui.Tip = "COLOR ON THE SONG SCREEN";
            int step = (_ui.LeftHit ? 1 : 0) - (_ui.RightHit ? 1 : 0) + _ui.Wheel;
            if (step != 0)
            {
                p.Color = 6 + ((p.Color - 6 + step + 24) % 24);
                p.Touch();
            }
        }
    }

    private void StepPatch(Pattern p, int delta)
    {
        int count = _library.Patches.Count, at = 0;
        if (count == 0)
        {
            Status("No sounds yet: make one on the SOUND screen");
            return;
        }

        for (int i = 0; i < count; i++)
        {
            if (_library.Patches[i].Name == p.Patch) at = i;
        }

        p.Patch = _library.Patches[(at + delta + count) % count].Name;
        p.Touch();
        StopPlaying();
    }

    // ---- piano roll ---------------------------------------------------------------------------------------

    private int RollTickAt(int x) => _rollTick + Util.FloorDiv(x - RollX, _tickWidth);

    private int RollPitchAt(int y) => _rollLow + Util.FloorDiv(y - RollY, PitchHeight);

    private void Roll(Pattern p)
    {
        for (int r = 0; r < RollRows; r++)
        {
            int pitch = _rollLow + r, y = RollY + (r * PitchHeight);
            bool black = Util.IsBlack(pitch);
            _ui.Rect(RollX, y, RollWidth, PitchHeight - 1, black ? Ui.Dark : Ui.Panel);
            _ui.Rect(0, y, RollX - 1, PitchHeight - 1, _engine.PianoHolds(pitch) ? Ui.Accent : black ? Ui.Back : Ui.Light);
            if (pitch % 12 == 0)
            {
                _ui.Label(Util.NoteName(pitch), 2, y - 1, Ui.Back);
                _ui.Rect(RollX, y - 1, RollWidth, 1, Ui.Mid);
            }
        }

        if (_ui.Press(913, 0, RollY, RollX - 1, RollHeight) || _ui.Held(913))
        {
            MouseNote(Util.Clamp(RollPitchAt(_ui.Y), 0, 127));
        }

        // Beats and bars; past the end is dark.
        for (int t = _rollTick; (t - _rollTick) * _tickWidth < RollWidth; t++)
        {
            int x = RollX + ((t - _rollTick) * _tickWidth);
            if (t >= p.Length)
            {
                _ui.Rect(x, RollY, RollX + RollWidth - x, RollHeight, Ui.Back);
                break;
            }

            if (t % p.TicksPerBeat == 0)
            {
                _ui.Rect(x, RollY, 1, RollHeight, t % p.BarTicks == 0 ? Ui.Soft : Ui.Mid);
            }
        }

        Note? under = null;
        for (int i = 0; i < p.Notes.Count; i++)
        {
            Note n = p.Notes[i];
            int x0 = Util.Max(RollX, RollX + ((n.Start - _rollTick) * _tickWidth));
            int x1 = Util.Min(RollX + RollWidth, RollX + ((n.End - _rollTick) * _tickWidth));
            int row = n.Pitch - _rollLow;
            if (x1 <= x0 || row < 0 || row >= RollRows)
            {
                continue;
            }

            int y = RollY + (row * PitchHeight);
            _ui.Rect(x0, y, x1 - x0 - 1, PitchHeight - 1, n == _note || IsNotePicked(n) ? PickColor(p) : p.Color);

            // The end of the note, where a drag changes its length, in a colour of its own.
            int end = RollX + ((n.End - _rollTick) * _tickWidth);
            if (n.Length * _tickWidth > 5 && end <= RollX + RollWidth && end - 3 >= x0)
            {
                _ui.Rect(end - 3, y, 2, PitchHeight - 1, Ui.Light);
            }

            if (_ui.X >= x0 && _ui.X < x1 && _ui.Y >= y && _ui.Y < y + PitchHeight)
            {
                under = n;
            }
        }

        if (_engine.Mode == Engine.PlayLoop)
        {
            int x = RollX + (int)((_engine.Time - _rollTick) * _tickWidth);
            if (x >= RollX && x < RollX + RollWidth)
            {
                _ui.Rect(x, RollY, 1, RollHeight, Ui.Light);
            }
        }

        NoteGroupMouse(p, under);
        RollMouse(p, under);
        NoteGroupDraw(p);
    }

    // Selected notes: orange, or cyan when the loop itself is orange.
    private static int PickColor(Pattern p) => p.Color == Ui.Accent ? Ui.Cyan : Ui.Accent;

    // Where LOOP and SEQ start playing, in ticks: chosen by a click on the ruler.
    private int _loopCursor;

    // The ruler above the notes (or steps): bar numbers, and the start mark. A click puts the start there; while the
    // loop plays, it goes on from there at once.
    private void LoopRuler(Pattern p, int x, int y, int w, int firstTick, int tickWidth)
    {
        _ui.Rect(x, y, w, 8, Ui.Dark);

        // The start mark: a thin bar, drawn first so the bar numbers stay readable over it.
        bool playing = _engine.Mode == Engine.PlayLoop;
        int cx = x + ((_loopCursor - firstTick) * tickWidth);
        if (cx >= x && cx < x + w)
        {
            _ui.Rect(cx, y, 2, 8, Ui.Accent);
        }

        for (int bar = 0; bar * p.BarTicks < p.Length; bar++)
        {
            int bx = x + (((bar * p.BarTicks) - firstTick) * tickWidth);
            if (bx >= x && bx < x + w - 8)
            {
                int number = bar + 1;
                _ui.Label(number.ToString(), bx + 3, y + 1, Ui.Soft);
            }
        }

        if (_ui.Over(x, y, w, 8))
        {
            _ui.Tip = "CLICK: PLAY FROM HERE";
            if (_ui.LeftHit)
            {
                int tick = firstTick + Util.FloorDiv(_ui.X - x, tickWidth);
                _loopCursor = Util.Clamp(tick, 0, p.Length - 1);
                if (playing)
                {
                    _engine.StartLoop(p, _loopCursor);
                }
            }
        }
    }

    // While stopped, a line over the notes shows where playing will start.
    private void CursorLine(int x, int top, int height, int w, int firstTick, int tickWidth)
    {
        int cx = x + ((_loopCursor - firstTick) * tickWidth);
        if (_engine.Mode != Engine.PlayLoop && cx >= x && cx < x + w)
        {
            _ui.Rect(cx, top, 1, height, Ui.Accent);
        }
    }

    private bool IsNotePicked(Note n)
    {
        for (int i = 0; i < _notePicked.Count; i++)
        {
            if (_notePicked[i] == n) return true;
        }

        return false;
    }

    // Shift+drag selects the notes in a box; Ctrl+drag on a note copies the selected notes (or just that one).
    private void NoteGroupMouse(Pattern p, Note? under)
    {
        bool over = _ui.Over(RollX, RollY, RollWidth, RollHeight);
        int tick = Util.Max(0, RollTickAt(_ui.X)), pitch = Util.Clamp(RollPitchAt(_ui.Y), 0, 127);
        if (over && _ui.LeftHit && _ui.Shift)
        {
            _ui.Hold(916);
            _noteBoxing = true;
            _noteAnchorTick = tick;
            _noteAnchorPitch = pitch;
            _baseNotes.Clear();
            for (int i = 0; i < _notePicked.Count; i++) _baseNotes.Add(_notePicked[i]);
            _note = null;
        }
        else if (over && _ui.LeftHit && _ui.Ctrl && under != null)
        {
            if (!IsNotePicked(under))
            {
                _notePicked.Clear();
                _notePicked.Add(under);
            }

            _ui.Hold(917);
            _noteCopying = true;
            _noteMoving = false;
            _noteAnchorTick = tick;
            _noteAnchorPitch = pitch;
        }
        else if (over && _ui.LeftHit && under != null && IsNotePicked(under) && _notePicked.Count > 1)
        {
            // A plain drag on a selected note moves the whole selection.
            _ui.Hold(918);
            _noteCopying = true;
            _noteMoving = true;
            _noteAnchorTick = tick;
            _noteAnchorPitch = pitch;
        }
        else if (over && _ui.LeftHit)
        {
            _notePicked.Clear();
        }

        if (_noteBoxing)
        {
            if (!_ui.Left)
            {
                _noteBoxing = false;
                int count = _notePicked.Count;
                if (count > 0) Status(count.ToString() + " notes selected: Ctrl+drag copies them, Delete removes them");
                return;
            }

            int t0 = Util.Min(_noteAnchorTick, tick), t1 = Util.Max(_noteAnchorTick, tick);
            int p0 = Util.Min(_noteAnchorPitch, pitch), p1 = Util.Max(_noteAnchorPitch, pitch);
            _notePicked.Clear();
            for (int i = 0; i < _baseNotes.Count; i++) _notePicked.Add(_baseNotes[i]);
            for (int i = 0; i < p.Notes.Count; i++)
            {
                Note n = p.Notes[i];
                if (n.Start <= t1 && n.End > t0 && n.Pitch >= p0 && n.Pitch <= p1 && !IsNotePicked(n))
                {
                    _notePicked.Add(n);
                }
            }
        }

        if (_noteCopying && !_ui.Left)
        {
            _noteCopying = false;
            CopyNotes(p, tick - _noteAnchorTick, pitch - _noteAnchorPitch, _noteMoving);
        }
    }

    // Copies the selected notes (or moves them: the originals go away) by ticks and pitch.
    private void CopyNotes(Pattern p, int ticks, int pitches, bool move)
    {
        if (ticks == 0 && pitches == 0)
        {
            return;
        }

        // The copies are worked out first: placing one may cut a note that is also being copied.
        var copies = new List<Note>();
        for (int i = 0; i < _notePicked.Count; i++)
        {
            Note n = CopyNote(_notePicked[i]);
            n.Patch = _notePicked[i].Patch;
            n.Start += ticks;
            n.Pitch += pitches;
            if (n.Start >= 0 && n.Start < p.Length && n.Pitch >= 0 && n.Pitch <= 127)
            {
                copies.Add(n);
            }
        }

        if (copies.Count == 0)
        {
            return;
        }

        PushLoop(p);
        if (move)
        {
            for (int i = 0; i < _notePicked.Count; i++)
            {
                p.Notes.Remove(_notePicked[i]);
            }
        }

        _notePicked.Clear();
        _note = null;
        for (int i = 0; i < copies.Count; i++)
        {
            Note n = copies[i];
            Note? placed = p.PlaceWith(n.Patch.Length > 0 ? n.Patch : p.Patch, n.Start, n.Length, n.Pitch, n.Volume);
            if (placed != null) _notePicked.Add(placed);
        }

        int copied = _notePicked.Count;
        Status((move ? "Moved " : "Copied ") + copied.ToString() + " notes");
    }

    // The selection box while Shift is dragged, and outlines where the copies will go while Ctrl is dragged.
    private void NoteGroupDraw(Pattern p)
    {
        int tick = Util.Max(0, RollTickAt(_ui.X)), pitch = Util.Clamp(RollPitchAt(_ui.Y), 0, 127);
        if (_noteBoxing)
        {
            int x0 = Util.Max(RollX, RollX + ((Util.Min(_noteAnchorTick, tick) - _rollTick) * _tickWidth));
            int x1 = Util.Min(RollX + RollWidth, RollX + ((Util.Max(_noteAnchorTick, tick) + 1 - _rollTick) * _tickWidth));
            int y0 = Util.Max(RollY, RollY + ((Util.Min(_noteAnchorPitch, pitch) - _rollLow) * PitchHeight));
            int y1 = Util.Min(RollY + RollHeight, RollY + ((Util.Max(_noteAnchorPitch, pitch) + 1 - _rollLow) * PitchHeight));
            if (x1 > x0 && y1 > y0)
            {
                _ui.Frame(x0, y0, x1 - x0, y1 - y0, Ui.Light);
            }
        }

        if (!_noteCopying)
        {
            return;
        }

        int ticks = tick - _noteAnchorTick, pitches = pitch - _noteAnchorPitch;
        for (int i = 0; i < _notePicked.Count; i++)
        {
            Note n = _notePicked[i];
            int row = n.Pitch + pitches - _rollLow;
            int x0 = Util.Max(RollX, RollX + ((n.Start + ticks - _rollTick) * _tickWidth));
            int x1 = Util.Min(RollX + RollWidth, RollX + ((n.End + ticks - _rollTick) * _tickWidth));
            if (row >= 0 && row < RollRows && x1 > x0)
            {
                _ui.Frame(x0, RollY + (row * PitchHeight), x1 - x0, PitchHeight, Ui.Light);
            }
        }

        _ui.Tip = _noteMoving ? "RELEASE: MOVE HERE" : "RELEASE: COPY HERE";
    }

    private void RollMouse(Pattern p, Note? under)
    {
        bool over = _ui.Over(RollX, RollY, RollWidth, RollHeight);
        int tick = RollTickAt(_ui.X), pitch = Util.Clamp(RollPitchAt(_ui.Y), 0, 127);
        if (over)
        {
            bool atEnd = under != null && _ui.X >= RollX + ((under.End - _rollTick) * _tickWidth) - 3 && under.Length * _tickWidth > 5;
            _ui.Tip = _ui.Shift ? "SHIFT+DRAG: SELECT SEVERAL NOTES"
                : _ui.Ctrl ? "CTRL+DRAG A NOTE: COPY IT (OR ALL THE SELECTED ONES)"
                : under == null ? Util.NoteName(pitch)
                : IsNotePicked(under) && _notePicked.Count > 1 ? "DRAG: MOVE ALL THE SELECTED NOTES"
                : atEnd ? "DRAG: LENGTH OF THE NOTE" : "DRAG: MOVE, RIGHT CLICK: REMOVE";
            if (_ui.Wheel != 0)
            {
                if (_ui.Ctrl) _tickWidth = Util.Clamp(_tickWidth + _ui.Wheel, 2, 24);
                else if (_ui.Shift) _rollTick = Util.Max(0, _rollTick - (_ui.Wheel * 4));
                else _rollLow = Util.Clamp(_rollLow + (_ui.Wheel * 3), 0, 128 - RollRows);
            }

            if (_ui.RightHit && under != null)
            {
                PushLoop(p);
                p.Notes.Remove(under);
                _note = null;
                p.Touch();
                return;
            }
        }

        if (_ui.Press(914, RollX, RollY, RollWidth, RollHeight))
        {
            if (under == null && (tick < 0 || tick >= p.Length))
            {
                _ui.Hold(0);
                return;
            }

            PushLoop(p);
            _noteResize = under == null || (_ui.X >= RollX + ((under.End - _rollTick) * _tickWidth) - 3 && under.Length * _tickWidth > 5);
            _noteRest.Clear();
            for (int i = 0; i < p.Notes.Count; i++)
            {
                if (p.Notes[i] != under) _noteRest.Add(CopyNote(p.Notes[i]));
            }

            _note = under ?? p.Place(tick, _noteLength, pitch, 1f);
            if (_note != null)
            {
                _noteGrab = under == null ? 0 : tick - _note.Start;
                MouseNote(_note.Pitch);
            }
        }

        if (!_ui.Held(914) || !_ui.Left || _note == null)
        {
            return;
        }

        int start = _note.Start, length = _note.Length, newPitch = _note.Pitch;
        if (_noteResize)
        {
            length = Util.Clamp(tick - start + 1, 1, p.Length - start);
            // A new note keeps the last length until the mouse leaves its first tick.
            if (tick == start && under == _note && _note.Length == _noteLength)
            {
                length = _noteLength;
            }
        }
        else
        {
            start = Util.Clamp(tick - _noteGrab, 0, p.Length - length);
            newPitch = pitch;
        }

        length = Util.Min(length, p.Length - start);
        if (start == _note.Start && length == _note.Length && newPitch == _note.Pitch)
        {
            return;
        }

        float volume = _note.Volume;
        p.Notes.Clear();
        for (int i = 0; i < _noteRest.Count; i++)
        {
            p.Notes.Add(CopyNote(_noteRest[i]));
        }

        _note = p.Place(start, length, newPitch, volume);
        _noteLength = length;
        if (!_noteResize)
        {
            MouseNote(newPitch);
        }
    }

    private static Note CopyNote(Note n)
    {
        var copy = new Note();
        copy.Start = n.Start;
        copy.Length = n.Length;
        copy.Pitch = n.Pitch;
        copy.Volume = n.Volume;
        return copy;
    }

    // A bar per note under the roll: drag to set how loud it is.
    private void Loudness(Pattern p)
    {
        _ui.Rect(0, LoudY, RollX + RollWidth, LoudHeight, Ui.Dark);
        _ui.Label("LOUD", 2, LoudY + 8, Ui.Soft);
        bool press = _ui.Press(915, RollX, LoudY, RollWidth, LoudHeight);
        if (press)
        {
            PushLoop(p);
        }

        if (_ui.Over(RollX, LoudY, RollWidth, LoudHeight))
        {
            _ui.Tip = "DRAG: LOUDNESS OF THE NOTES";
        }

        int tick = RollTickAt(_ui.X);
        for (int i = 0; i < p.Notes.Count; i++)
        {
            Note n = p.Notes[i];
            int x = RollX + ((n.Start - _rollTick) * _tickWidth);
            if (x < RollX || x >= RollX + RollWidth)
            {
                continue;
            }

            if (_ui.Held(915) && tick >= n.Start && tick < n.End)
            {
                float volume = Util.ClampF(Util.Round((_ui.Y - LoudY) * 100f / (LoudHeight - 1)) / 100f, 0f, 1f);
                if (!Util.Near(volume, n.Volume))
                {
                    n.Volume = volume;
                    p.Touch();
                }
            }

            int h = Util.Max(1, (int)(n.Volume * LoudHeight));
            _ui.Rect(x, LoudY, Util.Max(2, Util.Min(_tickWidth - 1, 4)), h, n == _note || IsNotePicked(n) ? PickColor(p) : p.Color);
        }
    }

    // ---- recording ----------------------------------------------------------------------------------------

    private void ToggleRecord()
    {
        if (_recording)
        {
            FinishRecording();
            _recording = false;
            return;
        }

        // On the song screen recording goes into the chosen channel.
        if (_tab == TabSong && _armed < 0)
        {
            Status("Click a channel name first: the piano records into that channel");
            return;
        }

        _recording = true;
        _take.Clear();
        _recPitch = -1;
        if (!_engine.Playing)
        {
            StopPlaying();
            _recording = true;
            PlayPause();
        }

        Pattern? p = _library.FindPattern(_pattern);
        if (_tab == TabLoop && p != null)
        {
            PushLoop(p);
        }

        Status("Recording: play the piano");
    }

    private int RecordLength()
    {
        if (_engine.Mode == Engine.PlaySong)
        {
            return _library.Song.Length;
        }

        Pattern? p = _library.FindPattern(_pattern);
        return p == null ? 1 : p.Length;
    }

    private void RecordOn(int pitch)
    {
        if (!_recording || !_engine.Playing)
        {
            return;
        }

        if (_recPitch >= 0)
        {
            RecordOff(_recPitch);
        }

        if (_overwrite && _engine.Mode == Engine.PlaySong)
        {
            _take.Clear();
            _overwrite = false;
        }

        _recPitch = pitch;
        _recStart = Util.Round(_engine.Time) % Util.Max(1, RecordLength());
    }

    private void RecordOff(int pitch)
    {
        if (!_recording || pitch != _recPitch)
        {
            return;
        }

        _recPitch = -1;
        int end = Util.Round(_engine.Time);
        if (end < _recStart)
        {
            end = RecordLength();
        }

        var n = new Note();
        n.Start = _recStart;
        n.Length = Util.Max(1, end - _recStart);
        n.Pitch = pitch;
        if (_engine.Mode == Engine.PlaySong)
        {
            _take.Add(n);
            return;
        }

        Pattern? p = _library.FindPattern(_pattern);
        if (_engine.Mode == Engine.PlayLoop && p != null)
        {
            p.Place(n.Start, n.Length, n.Pitch, 1f);
        }
    }

    // A song take becomes a new loop on the channel last clicked.
    private void FinishRecording()
    {
        if (!_recording)
        {
            return;
        }

        if (_recPitch >= 0)
        {
            RecordOff(_recPitch);
        }

        _recording = _armed >= 0 && _tab == TabSong;     // a chosen song channel stays ready for the next take
        Patch? patch = PianoPatch();
        List<KitTrack>? kit = _tab == TabSong && _armed >= 0 && _kit.Length > 0 ? KeyTracks() : null;
        if (_take.Count == 0 || (patch == null && kit == null))
        {
            return;
        }

        SongDoc s = _library.Song;
        int first = _take[0].Start, last = 0;
        for (int i = 0; i < _take.Count; i++)
        {
            first = Util.Min(first, _take[i].Start);
            last = Util.Max(last, _take[i].End);
        }

        first -= first % s.BarTicks;
        int length = ((last - first + s.BarTicks - 1) / s.BarTicks) * s.BarTicks;

        // Recorded into a repeated part: the take fills exactly that part and replaces what was there.
        if (_engine.LoopOn && _engine.LoopEnd > _engine.LoopStart)
        {
            first = _engine.LoopStart;
            length = _engine.LoopEnd - _engine.LoopStart;
        }

        var p = new Pattern();
        p.Name = _library.FreeName(4, "take");
        p.Patch = kit != null ? kit[0].Patch : patch!.Name;
        p.Bpm = s.Bpm;
        p.TicksPerBeat = s.TicksPerBeat;
        p.Beats = s.Beats;
        p.Length = Util.Max(s.BarTicks, length);
        p.Color = kit != null ? 8 : 9;
        for (int i = 0; kit != null && i < kit.Count; i++)
        {
            p.Tracks.Add(kit[i].Copy());
        }

        for (int i = 0; i < _take.Count; i++)
        {
            Note n = _take[i];
            int start = n.Start - first;
            if (start >= 0 && start < p.Length)
            {
                p.PlaceWith(n.Patch.Length > 0 ? n.Patch : p.Patch, start, n.Length, n.Pitch, n.Volume);
            }
        }

        if (kit != null)
        {
            p.Choke();
        }

        p.Touch();
        _library.Patterns.Add(p);
        int channel = _armed >= 0 ? _armed : _clipLane;

        PushSong();
        _clip = s.Put(channel, first, p.Length, p.Name);
        _clipLane = channel;
        _pattern = p.Name;
        _take.Clear();
        _overwrite = false;
        Status("Recorded " + p.Name + " on channel " + channel.ToString());
    }

    // ---- undo ---------------------------------------------------------------------------------------------

    private void ClearUndo()
    {
        _undo.Clear();
        _redo.Clear();
    }

    private static void Push(List<UndoStep> list, UndoStep step)
    {
        list.Add(step);
        if (list.Count > 40)
        {
            list.RemoveAt(0);
        }
    }

    private void PushLoop(Pattern p)
    {
        Push(_undo, Capture(p, null));
        _redo.Clear();
    }

    private void PushSong()
    {
        Push(_undo, Capture(null, _library.Song));
        _redo.Clear();
    }

    private static UndoStep Capture(Pattern? p, SongDoc? s)
    {
        var step = new UndoStep();
        step.Pattern = p;
        step.Song = s;
        if (p != null)
        {
            step.Length = p.Length;
            for (int i = 0; i < p.Notes.Count; i++)
            {
                step.Notes.Add(CopyNote(p.Notes[i]));
            }
        }

        for (int l = 0; s != null && l < 8; l++)
        {
            step.Length = s.Length;
            step.Lanes[l] = new List<Clip>();
            for (int i = 0; i < s.Lanes[l].Count; i++)
            {
                step.Lanes[l].Add(CopyClip(s.Lanes[l][i]));
            }
        }

        return step;
    }

    private void Undo() => Restore(_undo, _redo, "Nothing to undo");

    private void Redo() => Restore(_redo, _undo, "Nothing to redo");

    private void Restore(List<UndoStep> from, List<UndoStep> to, string none)
    {
        if (from.Count == 0)
        {
            Status(none);
            return;
        }

        UndoStep step = from[from.Count - 1];
        from.RemoveAt(from.Count - 1);
        Push(to, Capture(step.Pattern, step.Song));
        _note = null;
        _clip = null;
        _notePicked.Clear();
        ClearPicked();
        if (step.Pattern != null)
        {
            Pattern p = step.Pattern;
            p.Length = step.Length;
            p.Notes.Clear();
            for (int i = 0; i < step.Notes.Count; i++)
            {
                p.Notes.Add(step.Notes[i]);
            }

            p.Touch();
        }
        else
        {
            SongDoc s = step.Song!;
            s.Length = step.Length;
            for (int l = 0; l < 8; l++)
            {
                s.Lanes[l].Clear();
                for (int i = 0; i < step.Lanes[l].Count; i++)
                {
                    s.Lanes[l].Add(step.Lanes[l][i]);
                }
            }

            s.Touch();
        }
    }
}
