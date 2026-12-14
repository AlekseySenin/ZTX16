using ZTX16;
using ZTX16.Collections;

namespace ZTX16Graphics;

/// <summary>
/// Animation timeline editing: a selected range of frames (SEL and a drag, Shift+drag or a right drag on the timeline), stretched or
/// compressed by dragging its last frame (the keyframes inside scale from the range's first frame, the ones after it
/// shift), keyframes dragged one by one, and the playback speed, 1..1000 % (slider, or the wheel over it for single steps).
/// </summary>
public sealed partial class Editor
{
    private const int SpeedY = 6, SpeedSliderX = 16, SpeedSliderWidth = 50, SpeedValueX = 70;
    private static readonly int[] SpeedSteps = { 1, 2, 5, 10, 25, 50, 75, 100, 125, 150, 200, 300, 400, 500, 750, 1000 };

    private int _speed = 100;               // playback speed, percent
    private int _speedAccumulator;

    // The selected range of frames (inclusive) and its drags.
    private bool _hasRange;
    private int _rangeStart, _rangeEnd;
    private bool _rangeSelecting;
    private bool _stretching;
    private int _stretchFrom = 1;           // the range's length when the stretch started
    private readonly List<int> _stretchKeys = new();
    private readonly List<int[]> _stretchTiles = new();
    private int _stretchEnd;                // the animation's end (exclusive) when the stretch started

    private bool _selTool;                  // SEL: a left drag on the timeline selects a range

    // A keyframe dragged along the timeline (its index; -1 none). It stays between its neighbours; the first stays at 0.
    private int _keyDrag = -1;

    private int TimelineFrameAt(int mx) => _timelineScroll + FloorDiv(mx - TimelineX, CellWidth);

    private bool TimelineDragging() => _stretching || _rangeSelecting || _scrubbing || _keyDrag >= 0;

    // A press or the wheel on the timeline.
    private void TimelinePress(int mx, bool leftPressed, int wheel)
    {
        _timelineScroll -= wheel * 4;
        bool rightPressed = Input.WasMouseButtonPressed(MouseButton.Right);
        bool shift = Input.IsKeyDown(Key.LeftShift) || Input.IsKeyDown(Key.RightShift);
        int f = TimelineFrameAt(mx);
        if (leftPressed && !shift && _hasRange && (f == _rangeEnd || f == _rangeEnd + 1))
        {
            StartStretch(f);
        }
        else if (rightPressed || (leftPressed && (shift || _selTool)))
        {
            _hasRange = true;
            _rangeSelecting = true;
            _rangeStart = Max(0, f);
            _rangeEnd = _rangeStart;
        }
        else if (leftPressed && KeyAt(f) > 0)
        {
            _hasRange = false;
            _keyDrag = KeyAt(f);
            _frame = f;
            _playing = false;
        }
        else if (leftPressed)
        {
            _hasRange = false;
            _scrubbing = true;
            if (KeyAt(f) == 0)
            {
                Status("The first keyframe stays at frame 0");
            }
        }

        if (TimelineDragging())
        {
            TimelineDrag(mx);
        }
    }

    // A drag follows the mouse anywhere; past an end of the timeline it scrolls one frame a tick.
    private void TimelineDrag(int mx)
    {
        int last = TimelineX + (TimelineCells * CellWidth) - 1;
        if (mx < TimelineX) _timelineScroll--;
        if (mx > last) _timelineScroll++;
        int f = TimelineFrameAt(Clamp(mx, TimelineX, last));
        if (_rangeSelecting)
        {
            _rangeEnd = Max(0, f);
            int a = Min(_rangeStart, _rangeEnd), b = Max(_rangeStart, _rangeEnd), length = b - a + 1;
            Status("Frames " + a.ToString() + ".." + b.ToString() + " (" + length.ToString() + ")");
        }
        else if (_stretching)
        {
            Stretch(Max(_rangeStart, f - _stretchGrab));
        }
        else if (_keyDrag >= 0)
        {
            MoveKey(f);
        }
        else
        {
            _frame = f;
            _playing = false;
        }
    }

    // Another animation: nothing is selected on its timeline.
    private void ResetTimeline()
    {
        _hasRange = false;
        _rangeSelecting = false;
        _stretching = false;
        _scrubbing = false;
        _keyDrag = -1;
    }

    private void FinishRangeSelect()
    {
        _rangeSelecting = false;
        int a = Min(_rangeStart, _rangeEnd), b = Max(_rangeStart, _rangeEnd);
        _rangeStart = a;
        _rangeEnd = b;
    }

    // Mouse released anywhere.
    private void EndTimelineDrags()
    {
        if (_rangeSelecting)
        {
            FinishRangeSelect();
        }

        _stretching = false;
        _scrubbing = false;
        _keyDrag = -1;
    }

    // Moves the dragged keyframe to frame f, kept after the previous keyframe and before the next one.
    private void MoveKey(int f)
    {
        int k = _keyDrag;
        if (k <= 0 || k >= _keyPos.Count)
        {
            return;
        }

        int low = _keyPos[k - 1] + 1;
        int to = k < _keyPos.Count - 1 ? Min(Max(f, low), _keyPos[k + 1] - 1) : Max(f, low);
        if (to != _keyPos[k])
        {
            _keyPos[k] = to;
            _assetModified = true;
        }

        _frame = to;
        int key = k;
        Status("Keyframe " + key.ToString() + " at frame " + to.ToString());
    }

    private int AnimEnd() => LastKey() + _animTail;    // exclusive

    private int _stretchGrab;               // the handle is the range's last frame or the one after it

    private void StartStretch(int f)
    {
        _stretchGrab = f - _rangeEnd;
        _stretching = true;
        _playing = false;
        _stretchFrom = _rangeEnd - _rangeStart + 1;
        _stretchKeys.Clear();
        _stretchTiles.Clear();
        for (int k = 0; k < _keyPos.Count; k++)
        {
            _stretchKeys.Add(_keyPos[k]);
            _stretchTiles.Add(_keyTiles[k]);
        }

        _stretchEnd = AnimEnd();
    }

    // A frame position after the range [start, start + from) becomes [start, start + to): inside it scales, after it
    // shifts, before it stays.
    private int StretchPosition(int p, int to)
    {
        int s = _rangeStart, from = _stretchFrom;
        if (p <= s)
        {
            return p;
        }

        if (p >= s + from)
        {
            return p + (to - from);
        }

        return s + (((p - s) * to) / from);      // rounded down: stays inside the range
    }

    // Rebuilds the keyframes from the stretch's start state with the range's last frame at newLast.
    private void Stretch(int newLast)
    {
        int to = newLast - _rangeStart + 1;
        _keyPos.Clear();
        _keyTiles.Clear();
        for (int k = 0; k < _stretchKeys.Count; k++)
        {
            int p = StretchPosition(_stretchKeys[k], to);
            int n = _keyPos.Count;
            if (n > 0 && _keyPos[n - 1] >= p)
            {
                // Compressed onto the previous keyframe: the later state wins.
                _keyTiles[n - 1] = _stretchTiles[k];
                continue;
            }

            _keyPos.Add(p);
            _keyTiles.Add(_stretchTiles[k]);
        }

        _animTail = Max(1, StretchPosition(_stretchEnd, to) - LastKey());
        _rangeEnd = newLast;
        if (to != _stretchFrom)
        {
            _assetModified = true;
        }

        Status("Range " + _stretchFrom.ToString() + " -> " + to.ToString() + " frames");
    }

    // ---- speed --------------------------------------------------------------------------------------------

    // Frames to advance this tick at the current speed.
    private int PlaybackSteps()
    {
        _speedAccumulator += _speed;
        int steps = _speedAccumulator / 100;
        _speedAccumulator -= steps * 100;
        return steps;
    }

    private void SetSpeedFromSlider(int mx)
    {
        int index = Clamp(((mx - SpeedSliderX) * SpeedSteps.Length) / SpeedSliderWidth, 0, SpeedSteps.Length - 1);
        _speed = SpeedSteps[index];
    }

    private int SpeedSliderPosition()
    {
        int index = 0;
        for (int i = 0; i < SpeedSteps.Length; i++)
        {
            if (SpeedSteps[i] <= _speed)
            {
                index = i;
            }
        }

        return SpeedSliderX + ((index * (SpeedSliderWidth - 3)) / (SpeedSteps.Length - 1));
    }

    private bool InSpeedRow(int mx, int my) => _mode == ModeAnim && my >= SpeedY && my < SpeedY + 7 && mx >= 0 && mx < LeftWidth;

    private void DrawSpeed()
    {
        Text.Draw(Ui, "SPD", 2, SpeedY + 1, _theme.Light, Font);
        Graphics.FillRect(Ui, SpeedSliderX, SpeedY + 3, SpeedSliderWidth, 1, _theme.Mid);
        Graphics.FillRect(Ui, SpeedSliderPosition(), SpeedY, 3, 7, _theme.Accent);
        int speed = _speed;
        Text.Draw(Ui, speed.ToString() + "%", SpeedValueX, SpeedY + 1, _theme.Light, Font);
    }

    // The selected range on the timeline: a band, and the stretch handle on its last frame.
    private void DrawRange()
    {
        if (!_hasRange)
        {
            return;
        }

        int a = Min(_rangeStart, _rangeEnd), b = Max(_rangeStart, _rangeEnd);
        int width = TimelineCells * CellWidth;
        int x0 = Max(TimelineX, TimelineX + ((a - _timelineScroll) * CellWidth));
        int x1 = Min(TimelineX + width, TimelineX + ((b + 1 - _timelineScroll) * CellWidth));
        if (x1 > x0)
        {
            Graphics.FillRect(Ui, x0, TimelineY + TimelineHeight - 1, x1 - x0, 1, _theme.Accent);
            Graphics.FillRect(Ui, x0, TimelineY, x1 - x0, 1, _theme.Accent);
        }

        int hx = TimelineX + ((b - _timelineScroll) * CellWidth);
        if (hx >= TimelineX && hx < TimelineX + width)
        {
            Graphics.FillRect(Ui, hx + 2, TimelineY, 2, TimelineHeight, _theme.Light);
        }
    }
}
