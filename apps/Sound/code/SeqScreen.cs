using ZTX16;
using ZTX16.Collections;

namespace ZTX16Sound;

/// <summary>
/// The SEQ screen: a step sequencer. A pattern is a loop with 2..8 tracks; each track has a sound, a note and a volume,
/// and a click on a step puts a hit there. All tracks play on one channel as one choke group: a hit sounds until the
/// next one, so a step holds one hit. The white keys play the tracks (Z X C V B N M Q = tracks 1..8) and, while
/// recording, put hits where the playing is. A set of tracks can be kept as a kit and used again, also to record a
/// channel of the song.
/// </summary>
public sealed partial class App
{
    private static int StepWidth => (W - 96) / 16;
    private const int SeqX = 87, TrackRow = 20, TracksTop = 200;

    private static readonly string[] TrackKeys = { "Z", "X", "C", "V", "B", "N", "M", "Q" };

    private int _seqBar;

    private void SeqScreen()
    {
        if (!_ui.Left)
        {
            StopTest();
        }

        ItemRow(222, KindLoop, 1, 62);
        Pattern? p = _library.FindPattern(_pattern);
        if (p == null)
        {
            _ui.Label("NO LOOPS YET: PRESS NEW", 80, 120, Ui.Soft);
            return;
        }

        Transport(129, 222, _recording, "RECORD HITS FROM THE KEYBOARD WHILE PLAYING");
        if (_ui.Button(188, 222, 30, "METRO", _engine.Metronome, "METRONOME")) _engine.Metronome = !_engine.Metronome;
        if (p.Tracks.Count == 0)
        {
            _ui.Label("THIS LOOP HAS NO SEQUENCER TRACKS.", (W / 2) - 68, 140, Ui.Light);
            if (_ui.Button((W / 2) - 60, 120, 120, "MAKE TRACKS FROM ITS NOTES", false))
            {
                TracksFromNotes(p);
            }

            if (_ui.Button((W / 2) - 60, 106, 120, "LOAD A KIT", false))
            {
                OpenChooser(KindKit);
            }

            return;
        }

        KitRow(p);
        int bars = p.Bars, shown = 1;
        if (_engine.Mode == Engine.PlayLoop)
        {
            // While playing, the screen shows the bar being played.
            _seqBar = ((int)_engine.Time % Util.Max(1, p.Length)) / p.BarTicks;
        }

        _seqBar = Util.Clamp(_seqBar, 0, bars - shown);
        for (int t = 0; t < p.Tracks.Count; t++)
        {
            TrackLane(p, t, TracksTop - ((t + 1) * TrackRow));
        }

        // The ruler: a click picks where playing starts; while stopped, a line shows it over the steps.
        int first = _seqBar * p.BarTicks, gridWidth = p.BarTicks * StepWidth;
        LoopRuler(p, SeqX, TracksTop + 1, gridWidth, first, StepWidth);
        CursorLine(SeqX, TracksTop - (p.Tracks.Count * TrackRow), p.Tracks.Count * TrackRow, gridWidth, first, StepWidth);

        // The playing position.
        if (_engine.Mode == Engine.PlayLoop && _tab == TabSeq)
        {
            int step = (int)_engine.Time - (_seqBar * p.BarTicks);
            if (step >= 0 && step < p.BarTicks)
            {
                _ui.Rect(SeqX + (step * StepWidth), TracksTop - (p.Tracks.Count * TrackRow), 1, p.Tracks.Count * TrackRow, Ui.Light);
            }
        }

        if (bars > 1)
        {
            int barNumber = _seqBar + 1;
            _ui.Label("BAR " + barNumber.ToString() + "/" + bars.ToString(), SeqX, 26, Ui.Soft);
            _seqBar = _ui.HScroll(931, SeqX + 50, 27, 110, _seqBar, 1, bars);
        }

        _ui.Label("WHITE KEYS OR 1-8 PLAY THE TRACKS. A HIT CUTS THE LAST ONE.", 2, 4, Ui.Soft);
    }

    private void KitRow(Pattern p)
    {
        const int Y = 212;
        if (_ui.Button(1, Y, 40, "LOAD KIT", false, "TAKE THE TRACKS OF A KIT")) OpenChooser(KindKit);
        if (_ui.Button(42, Y, 40, "SAVE KIT", false, "KEEP THESE TRACKS AS A KIT")) AskName(KindKit, NameNew, _library.FreeName(KindKit, "kit"));
        if (_ui.Button(84, Y, 10, "+", false, "ADD A TRACK") && p.Tracks.Count < 8)
        {
            PushLoop(p);
            KitTrack t = p.Tracks[p.Tracks.Count - 1].Copy();
            t.Pitch = Util.Clamp(t.Pitch + 2, 0, 127);
            p.Tracks.Add(t);
            p.Touch();
        }

        if (_ui.Button(95, Y, 10, "-", false, "REMOVE THE LAST TRACK AND ITS HITS") && p.Tracks.Count > 2)
        {
            PushLoop(p);
            KitTrack last = p.Tracks[p.Tracks.Count - 1];
            p.Tracks.RemoveAt(p.Tracks.Count - 1);
            RemoveHits(p, last);
            p.Touch();
        }

        int bars = p.Bars, bpm = Util.Round(p.Bpm);
        int newBars = _ui.Stepper(108, Y, 52, bars.ToString() + " BARS", bars, 1, 16, "LENGTH");
        if (newBars != bars)
        {
            PushLoop(p);
            p.SetLength(newBars * p.BarTicks);
            p.Choke();
        }

        int newBpm = _ui.Stepper(162, Y, 40, bpm.ToString(), bpm, 20, 400, "TEMPO");
        if (newBpm != bpm)
        {
            p.Bpm = newBpm;
            p.Touch();
        }
    }

    private static bool IsHit(Pattern p, Note n, KitTrack t) => p.PatchOf(n) == t.Patch && n.Pitch == t.Pitch;

    private void TrackLane(Pattern p, int index, int y)
    {
        KitTrack t = p.Tracks[index];
        _ui.Rect(0, y, 86, TrackRow - 1, index % 2 == 0 ? 13 : 16);
        _ui.Label(TrackKeys[index], 2, y + 11, Ui.Accent);
        if (_ui.Button(8, y + 10, 8, "<", false, "PREVIOUS SOUND")) StepTrackSound(p, t, -1);
        if (_ui.Over(17, y + 10, 58, 9) && _ui.LeftHit)
        {
            _dropTrack = t;
        }

        Patch? sound = _library.FindPatch(t.Patch);
        DropField(DropTrackSound, 17, y + 10, 47, t.Patch, sound == null ? 7 : Ui.Light, "THE SOUND OF THIS TRACK. CLICK: CHOOSE");
        if (_ui.Button(65, y + 10, 8, ">", false, "NEXT SOUND")) StepTrackSound(p, t, 1);

        // Test: the track's sound at its note and volume, for as long as the button is held.
        if (_ui.Icon(74, y + 10, 11, 0, _testNote >= 0 && _testTrack == index, "HEAR THIS TRACK (HOLD TO KEEP IT SOUNDING)") && sound != null)
        {
            StopTest();
            _engine.PianoOn(sound, t.Pitch, 7, t.Volume);
            _testNote = t.Pitch;
            _testTrack = index;
        }
        int pitch = _ui.Stepper(0, y + 1, 40, Util.NoteName(t.Pitch), t.Pitch, 0, 127, "THE NOTE OF THIS TRACK");
        float volume = MiniSlider(940 + index, 42, y + 1, 42, "V", t.Volume, "VOLUME OF THIS TRACK (RIGHT CLICK: TYPE IT)");
        if (pitch != t.Pitch || volume != t.Volume)
        {
            // The hits follow the track.
            for (int i = 0; i < p.Notes.Count; i++)
            {
                if (IsHit(p, p.Notes[i], t))
                {
                    p.Notes[i].Pitch = pitch;
                    p.Notes[i].Volume = volume;
                }
            }

            t.Pitch = pitch;
            t.Volume = volume;
            p.Touch();
        }

        int first = _seqBar * p.BarTicks;
        for (int s = 0; s < p.BarTicks && s < 16; s++)
        {
            int tick = first + s, x = SeqX + (s * StepWidth);
            bool on = false;
            for (int i = 0; i < p.Notes.Count; i++)
            {
                on |= p.Notes[i].Start == tick && IsHit(p, p.Notes[i], t);
            }

            int beat = (s / p.TicksPerBeat) % 2;
            _ui.Rect(x, y + 1, StepWidth - 1, TrackRow - 3, on ? p.Color : beat == 0 ? Ui.Dark : Ui.Back);
            if (_ui.Over(x, y + 1, StepWidth - 1, TrackRow - 3))
            {
                int number = s + 1;
                _ui.Tip = "STEP " + number.ToString() + ": CLICK PUTS OR REMOVES A HIT";
                if (_ui.LeftHit && tick < p.Length)
                {
                    PushLoop(p);
                    ToggleHit(p, t, tick, !on);
                }
            }
        }
    }

    private static void ToggleHit(Pattern p, KitTrack t, int tick, bool on)
    {
        for (int i = p.Notes.Count - 1; i >= 0; i--)
        {
            if (p.Notes[i].Start == tick)
            {
                p.Notes.RemoveAt(i);
            }
        }

        if (on)
        {
            p.PlaceWith(t.Patch, tick, 1, t.Pitch, t.Volume);
        }

        p.Choke();
        p.Touch();
    }

    private static void RemoveHits(Pattern p, KitTrack t)
    {
        for (int i = p.Notes.Count - 1; i >= 0; i--)
        {
            if (IsHit(p, p.Notes[i], t))
            {
                p.Notes.RemoveAt(i);
            }
        }

        p.Choke();
    }

    private int _testNote = -1, _testTrack = -1;      // the track sounding from its test button

    // The test sound stops when the mouse button is let go.
    private void StopTest()
    {
        if (_testNote >= 0)
        {
            _engine.PianoOff(_testNote);
            _testNote = -1;
            _testTrack = -1;
        }
    }

    private void StepTrackSound(Pattern p, KitTrack t, int delta)
    {
        int count = _library.Patches.Count, at = 0;
        if (count == 0)
        {
            return;
        }

        for (int i = 0; i < count; i++)
        {
            if (_library.Patches[i].Name == t.Patch) at = i;
        }

        SetTrackSound(p, t, _library.Patches[(at + delta + count) % count].Name);
    }

    // A track gets another sound; its hits follow.
    private void SetTrackSound(Pattern p, KitTrack t, string sound)
    {
        string old = t.Patch;
        t.Patch = sound;
        for (int i = 0; i < p.Notes.Count; i++)
        {
            Note n = p.Notes[i];
            if (p.PatchOf(n) == old && n.Pitch == t.Pitch)
            {
                n.Patch = t.Patch == p.Patch ? "" : t.Patch;
            }
        }

        p.Touch();
    }

    // A plain loop becomes a pattern: a track per sound and note it plays (at most eight).
    private void TracksFromNotes(Pattern p)
    {
        PushLoop(p);
        for (int i = 0; i < p.Notes.Count && p.Tracks.Count < 8; i++)
        {
            Note n = p.Notes[i];
            bool known = false;
            for (int t = 0; t < p.Tracks.Count; t++)
            {
                known |= IsHit(p, n, p.Tracks[t]);
            }

            if (!known)
            {
                var track = new KitTrack();
                track.Patch = p.PatchOf(n);
                track.Pitch = n.Pitch;
                track.Volume = n.Volume;
                p.Tracks.Add(track);
            }
        }

        while (p.Tracks.Count < 2)
        {
            var track = new KitTrack();
            track.Patch = p.Patch;
            track.Pitch = 60 + p.Tracks.Count;
            p.Tracks.Add(track);
        }

        p.Choke();
        p.Touch();
    }

    // ---- kits -----------------------------------------------------------------------------------------------

    /// <summary>The tracks of a kit: the project's own, or a built-in one (whose sounds are added if missing).</summary>
    private Kit? KitNamed(string name)
    {
        Kit? kit = _library.FindKit(name);
        return kit ?? Presets.BuiltInKit(_library, name);
    }

    private void UseKit(string name)
    {
        Kit? kit = KitNamed(name);
        Pattern? p = _library.FindPattern(_pattern);
        if (kit == null || p == null)
        {
            return;
        }

        PushLoop(p);
        p.Tracks.Clear();
        for (int i = 0; i < kit.Tracks.Count; i++)
        {
            p.Tracks.Add(kit.Tracks[i].Copy());
        }

        p.Notes.Clear();
        p.Patch = kit.Tracks[0].Patch;
        p.Touch();
        SetTab(TabSeq);
        Status("The pattern uses the kit " + name);
    }

    private void SaveKit(string name)
    {
        Pattern? p = _library.FindPattern(_pattern);
        if (p == null || p.Tracks.Count == 0)
        {
            return;
        }

        var kit = new Kit();
        kit.Name = name;
        for (int i = 0; i < p.Tracks.Count; i++)
        {
            kit.Tracks.Add(p.Tracks[i].Copy());
        }

        _library.Kits.Add(kit);
        _library.KitsDirty = true;
        Status("Saved the kit " + name + " (Ctrl+S writes it)");
    }

    // A new sequencer pattern: a loop with the tracks of the drum kit.
    private void NewPattern(string name)
    {
        Kit kit = KitNamed("drums")!;
        var p = new Pattern();
        p.Name = name;
        p.Patch = kit.Tracks[0].Patch;
        p.Bpm = _library.Song.Bpm;
        p.TicksPerBeat = _library.Song.TicksPerBeat;
        p.Beats = _library.Song.Beats;
        p.Length = p.BarTicks;
        p.Color = 8;
        for (int i = 0; i < kit.Tracks.Count; i++)
        {
            p.Tracks.Add(kit.Tracks[i].Copy());
        }

        p.Touch();
        _library.Patterns.Add(p);
        Select(KindLoop, name);
        SetTab(TabSeq);
    }

    // ---- playing tracks from the keyboard -----------------------------------------------------------------

    /// <summary>The tracks the keyboard plays now: the pattern's on the SEQ screen, the chosen kit's on the song screen.</summary>
    private List<KitTrack>? KeyTracks()
    {
        if (_tab == TabSeq)
        {
            Pattern? p = _library.FindPattern(_pattern);
            return p != null && p.Tracks.Count > 0 ? p.Tracks : null;
        }

        if (_tab == TabSong && _armed >= 0 && _kit.Length > 0)
        {
            Kit? kit = KitNamed(_kit);
            return kit == null ? null : kit.Tracks;
        }

        return null;
    }

    // White keys from C of the octave, any octave: C D E F G A B C → tracks 1..8.
    private static readonly Key[] DigitKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8 };
    private readonly int[] _digitNotes = { -1, -1, -1, -1, -1, -1, -1, -1 };

    // Keys 1-8 play tracks 1-8 on the SEQ screen; while recording, each press also puts a hit where the playing is.
    private void DigitTracks(bool quiet)
    {
        Pattern? p = _library.FindPattern(_pattern);
        for (int i = 0; i < DigitKeys.Length; i++)
        {
            if (_digitNotes[i] >= 0 && !Input.IsKeyDown(DigitKeys[i]))
            {
                _engine.PianoOff(_digitNotes[i]);
                _digitNotes[i] = -1;
            }

            if (quiet || p == null || i >= p.Tracks.Count || !Input.WasKeyPressed(DigitKeys[i]))
            {
                continue;
            }

            KitTrack t = p.Tracks[i];
            Patch? sound = _library.FindPatch(t.Patch);
            if (sound != null && _engine.PianoOn(sound, t.Pitch, 7, t.Volume))
            {
                _digitNotes[i] = t.Pitch;
            }

            if (_recording && _engine.Playing)
            {
                KitHit(t);
            }
        }
    }

    private int TrackOfNote(int note)
    {
        int offset = note - ((_octave + 1) * 12);
        if (offset < 0 || Util.IsBlack(note))
        {
            return -1;
        }

        int[] white = { 0, -1, 1, -1, 2, 3, -1, 4, -1, 5, -1, 6 };
        return white[offset % 12] + (7 * (offset / 12));
    }

    // A key in kit mode: the track sounds, and while recording a hit goes where the playing is.
    private bool KitKey(int note)
    {
        List<KitTrack>? tracks = KeyTracks();
        if (tracks == null)
        {
            return false;
        }

        int index = TrackOfNote(note);
        if (index < 0 || index >= tracks.Count)
        {
            return true;
        }

        KitTrack t = tracks[index];
        Patch? patch = _library.FindPatch(t.Patch);
        if (patch != null)
        {
            _engine.PianoOn(patch, t.Pitch, _tab == TabSong ? _armed : 7, t.Volume);
            _kitNote = t.Pitch;
        }

        if (_recording && _engine.Playing)
        {
            KitHit(t);
        }

        return true;
    }

    private int _kitNote = -1;

    private void KitHit(KitTrack t)
    {
        if (_tab == TabSeq)
        {
            Pattern? p = _library.FindPattern(_pattern);
            if (p != null && _engine.Mode == Engine.PlayLoop)
            {
                int tick = Util.Round(_engine.Time) % p.Length;
                ToggleHit(p, t, tick, true);
            }

            return;
        }

        if (_overwrite)
        {
            _take.Clear();
            _overwrite = false;
        }

        var n = new Note();
        n.Start = Util.Round(_engine.Time) % Util.Max(1, _library.Song.Length);
        n.Length = 1;
        n.Pitch = t.Pitch;
        n.Volume = t.Volume;
        n.Patch = t.Patch;
        _take.Add(n);
    }
}
