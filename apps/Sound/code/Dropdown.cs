using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Sound;

/// <summary>
/// The dropdown: a click on a field's current value opens a list under it (or above, where there is more room); a
/// click on an item chooses it and closes the list; a click outside (or Esc) closes it without a change. Lists of
/// sounds end with the templates and lists of samples with the ready-made samples: choosing one of those adds it to
/// the project first.
/// </summary>
public sealed partial class App
{
    private const int WindowDrop = 5;
    private const int DropSound = 1, DropLoopSound = 2, DropTrackSound = 3, DropSample = 4, DropTable = 5, DropEditSample = 6, DropItem = 7;
    private const string Mark = "+ ";                     // a template or ready-made item: added when chosen
    private const string Header = "-- ";                  // a heading in the list, not an item
    private const int DropRows = 16;

    private readonly List<string> _dropItems = new();
    private int _dropPurpose, _dropX, _dropY, _dropW, _dropScroll, _dropKind;
    private string _dropCurrent = "";
    private KitTrack? _dropTrack;

    /// <summary>A field showing the current value; a click opens the dropdown. Draws the field.</summary>
    private void DropField(int purpose, int x, int y, int w, string value, int color, string tip)
    {
        _ui.Rect(x, y, w, 9, Ui.Dark);
        _ui.Label(value.Length > 0 ? value : "(NONE)", x + 2, y + 1, color, w - 9);
        _ui.Label("v", x + w - 6, y + 1, Ui.Soft);
        if (_ui.Over(x, y, w, 9))
        {
            _ui.Tip = tip.Length > 0 ? tip : "CLICK: CHOOSE";
            if (_ui.LeftHit) OpenDrop(purpose, x, y, w, value);
        }
    }

    private void OpenDrop(int purpose, int x, int y, int w, string current)
    {
        _dropPurpose = purpose;
        _dropX = x;
        _dropY = y;
        _dropW = Util.Max(w, 96);
        _dropCurrent = current;
        _dropItems.Clear();
        if (purpose == DropSound || purpose == DropLoopSound || purpose == DropTrackSound)
        {
            for (int i = 0; i < _library.Patches.Count; i++) _dropItems.Add(_library.Patches[i].Name);
            // The templates in three groups, by what they play.
            string[] groups = { "WAVE", "SAMPLE", "WAVETABLE" };
            for (int g = 0; g < 3; g++)
            {
                _dropItems.Add(Header + "TEMPLATES: " + groups[g]);
                for (int i = 0; i < Presets.SoundCount; i++)
                {
                    if (Presets.Category(i) == g) _dropItems.Add(Mark + Presets.SoundName(i));
                }
            }
        }
        else if (purpose == DropSample || purpose == DropEditSample || purpose == DropTable)
        {
            bool table = purpose == DropTable;
            for (int i = 0; i < _library.Waves.Count; i++)
            {
                if (_library.Waves[i].Table == table) _dropItems.Add(_library.Waves[i].Name);
            }

            if (!table)
            {
                _dropItems.Add(Header + "READY-MADE");
                for (int i = 0; i < Presets.Samples.Length; i++) _dropItems.Add(Mark + Presets.Samples[i]);
            }
        }
        else
        {
            // Songs and loops: the same list as the OPEN window.
            OpenChooser(_dropKind);
            for (int i = 0; i < _choices.Count; i++) _dropItems.Add(_choices[i]);
        }

        if (_dropItems.Count == 0)
        {
            _window = WindowNone;
            Status("Nothing to choose yet");
            return;
        }

        // Start with the current value in sight.
        _dropScroll = 0;
        for (int i = 0; i < _dropItems.Count; i++)
        {
            if (_dropItems[i] == current) _dropScroll = Util.Max(0, i - 2);
        }

        _window = WindowDrop;
    }

    private void DropWindow()
    {
        // Under the field if there is room, otherwise above it.
        int rows = Util.Min(DropRows, _dropItems.Count);
        int below = (_dropY - 2) / 10, above = (254 - (_dropY + 9)) / 10;
        bool down = below >= rows || below >= above;
        rows = Util.Min(rows, down ? below : above);
        int h = rows * 10, x = Util.Min(_dropX, W - _dropW - 1), top = down ? _dropY - 1 : _dropY + 9 + h + 1;
        int bottom = top - h;
        _ui.Rect(x - 1, bottom - 1, _dropW + 2, h + 2, Ui.Accent);
        _ui.Rect(x, bottom, _dropW, h, Ui.Dark);
        if (_ui.Inside(x, bottom, _dropW, h) && _ui.Wheel != 0)
        {
            _dropScroll -= _ui.Wheel;
        }

        _dropScroll = Util.Clamp(_dropScroll, 0, Util.Max(0, _dropItems.Count - rows));
        bool scrolls = _dropItems.Count > rows;
        if (scrolls)
        {
            _dropScroll = _ui.VScroll(908, x + _dropW - 6, bottom, h, _dropScroll, rows, _dropItems.Count);
        }

        int itemWidth = _dropW - (scrolls ? 7 : 0);
        for (int i = 0; i < rows && i + _dropScroll < _dropItems.Count; i++)
        {
            string item = _dropItems[i + _dropScroll];
            int y = top - ((i + 1) * 10);
            bool heading = Strings.StartsWith(item, Header);
            bool over = !heading && _ui.Inside(x, y, itemWidth, 10);
            if (item == _dropCurrent || over)
            {
                _ui.Rect(x, y, itemWidth, 10, item == _dropCurrent ? Ui.Mid : 16);
            }

            _ui.Label(item, x + 3, y + 2, heading ? Ui.Soft : Strings.StartsWith(item, Mark) ? Ui.Cyan : Ui.Light, itemWidth - 5);
            if (over && _ui.LeftHit)
            {
                _window = WindowNone;
                DropChoose(item, i + _dropScroll);
                return;
            }
        }

        if (_ui.LeftHit && !_ui.Inside(x - 1, bottom - 1, _dropW + 2, h + 2))
        {
            _window = WindowNone;
        }
    }

    private void DropChoose(string item, int index)
    {
        bool added = Strings.StartsWith(item, Mark);
        string name = added ? Strings.Sub(item, Mark.Length) : item;
        if (_dropPurpose == DropItem)
        {
            _choiceKind = _dropKind;
            Choose(item, index);
            return;
        }

        if (_dropPurpose == DropSample || _dropPurpose == DropTable)
        {
            Patch? p = _library.FindPatch(_patch);
            if (p == null)
            {
                return;
            }

            if (added)
            {
                name = Presets.EnsureSample(_library, name);
                p.BaseNote = Presets.BaseNoteOf(name);
            }

            p.Resource = name;
            p.Loop = false;
            p.LoopStart = 0;
            p.LoopEnd = -1;
            p.Touch();
            return;
        }

        if (_dropPurpose == DropEditSample)
        {
            if (added)
            {
                byte[]? pcm = Sounds.MakeSample(name);
                PushSample();
                _selA = -1;
                _selB = -1;
                SetEdit(pcm ?? new byte[0], "");
                Status("A ready " + name + ": SAVE AS keeps it");
            }
            else
            {
                EditSample(name);
            }

            return;
        }

        // A sound: a template is added to the project first.
        if (added)
        {
            for (int i = 0; i < Presets.SoundCount; i++)
            {
                if (Presets.SoundName(i) == name)
                {
                    name = Presets.AddSound(_library, i).Name;
                    Status("Added the sound " + name);
                }
            }
        }

        Pattern? loop = _library.FindPattern(_pattern);
        if (_dropPurpose == DropSound)
        {
            Select(KindSound, name);
        }
        else if (_dropPurpose == DropLoopSound && loop != null)
        {
            loop.Patch = name;
            loop.Touch();
            StopPlaying();
        }
        else if (_dropPurpose == DropTrackSound && loop != null && _dropTrack != null)
        {
            SetTrackSound(loop, _dropTrack, name);
        }
    }
}
