using ZTX16.Cartridge;

namespace ZTX16.Tests;

public class SoundEditorTests
{
    private const int TabSong = 0, TabLoop = 1, TabSeq = 2, TabSound = 3, TabMixer = 4, TabSample = 5;

    private static EnvironmentDriver Start()
    {
        var env = new EnvironmentDriver();
        string source = Path.Combine(CartridgeCompiler.RepositoryRoot, "samples", "HelloSquare");
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(source, file).Replace('\\', '/');
            if (!relative.StartsWith("bin/") && !relative.StartsWith("obj/"))
            {
                env.Workspace.CreateDirectory("/Hello/" + Path.GetDirectoryName(relative)!.Replace('\\', '/'));
                Assert.Equal("", env.Workspace.WriteBytes("/Hello/" + relative, File.ReadAllBytes(file)));
            }
        }

        Assert.True(env.Environment.SwitchTo("sound"));
        env.Environment.AfterTick();
        env.Tick(2);
        Assert.Equal("sound", env.Active.Name);
        return env;
    }

    private static void Tab(EnvironmentDriver env, int tab) => env.Click((tab * 384 / 6) + 5, 238);

    private static void Save(EnvironmentDriver env) => env.Press(Key.S, ctrl: true);

    // The middle of channel c's lane on the song screen, at bar b (counted from 0).
    private static (int X, int Y) Lane(int channel, int bar) => (29 + (bar * 16) + 8, 211 - ((channel + 1) * 18) + 9);

    private static double Loudness(EnvironmentDriver env, int ticks = 12)
    {
        double sum = 0;
        var buffer = new float[1600];
        for (int i = 0; i < ticks; i++)
        {
            env.Tick();
            env.Active.Session.Audio.Render(buffer);
            sum += buffer.Sum(s => Math.Abs(s));
        }

        return sum;
    }

    private static string Text(EnvironmentDriver env, string path) => env.Workspace.ReadText("/Hello/" + path)!;

    private static SongDefinition Song(EnvironmentDriver env) => SongFormat.ParseJson(Text(env, "songs/theme.song"), "theme");

    private static InstrumentDefinition Instrument(EnvironmentDriver env, string name) =>
        InstrumentFormat.ParseJson(Text(env, "instruments/" + name + ".instrument"), name);

    private static void Key_(EnvironmentDriver env, Key key, bool down) =>
        env.Active.Session.Input.Enqueue(ZTX16.Platform.Input.InputEvent.KeyChange(key, down));

    [Theory]
    [InlineData(TabSong)]
    [InlineData(TabLoop)]
    [InlineData(TabSound)]
    [InlineData(TabSeq)]
    [InlineData(TabMixer)]
    [InlineData(TabSample)]
    public void TheKeyboardIsAPianoOnEveryScreen(int tab)
    {
        using EnvironmentDriver env = Start();
        Tab(env, tab);
        Assert.Equal(0, Loudness(env, 2));
        Key_(env, Key.Z, true);
        Assert.True(Loudness(env) > 1);
        Key_(env, Key.Z, false);
        env.Tick();
        Loudness(env, 90);
        Assert.Equal(0, Loudness(env, 2), 3);
        Key_(env, Key.Digit2, true);                        // a black key of the upper octave
        Assert.True(Loudness(env) > 1);
    }

    [Fact]
    public void TheOctaveButtonsTransposeTheKeyboard()
    {
        using EnvironmentDriver env = Start();
        int plus = 1 + 16 + 2 + 20 + 2 + 20 + 2 + 32 + 2 + 28 + 2 + 28 + 2 + 31 + 4;     // after the six tools: -, OCT, +
        env.Click(plus, 250);
        Key_(env, Key.Z, true);
        Loudness(env, 3);
        float pitch = Enumerable.Range(0, 8).Max(c => env.Active.Session.Audio.GetEffectivePitch(c) * (env.Active.Session.Audio.GetChannelState(c) != 0 ? 1 : 0));
        Assert.Equal(523.25f, pitch, 0);                    // C5: one octave up
    }

    [Fact]
    public void SpacePlaysTheSongAndEscapeStopsIt()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabSong);
        env.Press(Key.Space);
        Assert.True(Loudness(env, 30) > 1);
        env.Press(Key.Escape);
        Loudness(env, 120);
        Assert.Equal(0, Loudness(env, 2), 3);
        Assert.Equal("sound", env.Active.Name);
    }

    [Fact]
    public void ALoopPlacedOnALaneIsSavedAndTheRestOfTheSongStays()
    {
        using EnvironmentDriver env = Start();
        SongDefinition before = Song(env);
        Tab(env, TabSong);
        env.Click(Lane(0, 4).X, Lane(0, 4).Y);              // channel 0, bar 5: the first loop (arp, 4 bars)
        Save(env);
        SongDefinition after = Song(env);
        Assert.Equal(128, after.Length);
        SongEvent placed = Assert.Single(after.Events, e => e.Channel == 0 && e.Name is not null);
        Assert.Equal((64, "arp"), (placed.At, placed.Name));
        foreach (SongEvent e in before.Events)
        {
            Assert.Contains(e, after.Events);
        }

        Assert.Equal(before.Mixer, after.Mixer);

        env.Press(Key.Z, ctrl: true);
        Save(env);
        Assert.DoesNotContain(Song(env).Events, e => e.Channel == 0 && e.Name is not null);
    }

    [Fact]
    public void AnyLoopGoesOnAnyChannel()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabSong);
        env.Click(Lane(6, 0).X, Lane(6, 0).Y);
        Save(env);
        Assert.Contains(Song(env).Events, e => e.Channel == 6 && e.Name == "arp");
    }

    [Fact]
    public void AClipIsDraggedStretchedAndRemoved()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabSong);
        int y = Lane(2, 0).Y;                               // channel 2: bass, bars 1-4
        env.Drag(29 + 63, y, 29 + 31, y);                   // its right edge to the end of bar 2
        Save(env);
        Assert.Contains(Song(env).Events, e => e.Channel == 2 && e.Name is null && e.At == 32);
        env.Drag(29 + 8, y, 29 + 24, y);                    // one bar later
        Save(env);
        Assert.Contains(Song(env).Events, e => e.Channel == 2 && e.Name == "bass" && e.At == 16);
        env.Click(29 + 24, y, MouseButton.Right);
        Save(env);
        Assert.DoesNotContain(Song(env).Events, e => e.Channel == 2);
    }

    [Fact]
    public void ThePianoRecordsANewLoopIntoTheChosenSongChannel()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabSong);
        env.Click(14, 211 - (4 * 18) + 13);                 // channel 3's name: record into it
        env.Click(46 + (5 * 55) + 10, 48 + 4);              // the sounds below: the sixth one, lead
        env.Click(10, 226);                                 // play
        Key_(env, Key.Q, true);                             // C5
        env.Tick(30);
        Key_(env, Key.Q, false);
        env.Tick(3);
        env.Click(21, 226);                                 // stop
        Save(env);
        SongEvent take = Assert.Single(Song(env).Events, e => e.Channel == 3 && e.Name is not null && e.Name.StartsWith("take"));
        SequenceDefinition loop = SequenceFormat.ParseJson(Text(env, "sequences/" + take.Name + ".sequence"), "take");
        Assert.Equal("lead", loop.Instrument);
        Assert.Contains(loop.Events, e => e.Kind == 0 && e.Note == 72);
    }

    [Fact]
    public void NotesAreDrawnAndErasedInThePianoRoll()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabLoop);
        SequenceDefinition before = SequenceFormat.ParseJson(Text(env, "sequences/arp.sequence"), "arp");
        env.Drag(23 + 2, 30 + 90 + 2, 23 + (3 * 8) + 4, 30 + 90 + 2);      // ticks 0-3 of the row 48 + 15 = 63
        Save(env);
        SequenceDefinition after = SequenceFormat.ParseJson(Text(env, "sequences/arp.sequence"), "arp");
        Assert.Equal((0, 63, 4), (after.Events[0].Kind, after.Events[0].Note, after.Events[0].Gate));
        Assert.Equal(before.Events.Sum(e => e.Length), after.Events.Sum(e => e.Length));

        env.Click(23 + 4, 122, MouseButton.Right);
        Save(env);
        Assert.Equal(1, SequenceFormat.ParseJson(Text(env, "sequences/arp.sequence"), "arp").Events[0].Kind);   // a rest
    }

    [Fact]
    public void SavingAnUnchangedLoopKeepsItsMusic()
    {
        using EnvironmentDriver env = Start();
        SequenceDefinition before = SequenceFormat.ParseJson(Text(env, "sequences/arp.sequence"), "arp");
        Tab(env, TabLoop);
        env.Click(240, 216);                                // another colour
        Save(env);
        SequenceDefinition after = SequenceFormat.ParseJson(Text(env, "sequences/arp.sequence"), "arp");
        Assert.Contains("\"color\"", Text(env, "sequences/arp.sequence"));
        Assert.Equal(before.Events, after.Events);
    }

    [Fact]
    public void ThePianoIsRecordedIntoTheLoop()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabLoop);
        env.Click(163, 226);                                // record: starts playing
        Key_(env, Key.Q, true);                             // C5
        env.Tick(20);
        Key_(env, Key.Q, false);
        env.Tick(3);
        env.Click(149, 226);                                // stop
        Save(env);
        SequenceDefinition after = SequenceFormat.ParseJson(Text(env, "sequences/arp.sequence"), "arp");
        Assert.Contains(after.Events, e => e.Kind == 0 && e.Note == 72 && e.Gate >= 2);
    }

    [Fact]
    public void ASoundIsEditedAndSaved()
    {
        using EnvironmentDriver env = Start();
        env.Click(10, 82);                                  // SINE
        env.Click(16, 216);                                 // the MAIN page: ADSR 1
        env.Drag(60, 160, 165, 160);                        // SUSTAIN to the top
        env.Click(140, 204);                                // ADSR 2
        env.Click(200, 163, MouseButton.Right);             // its CUTOFF slider: type a number
        env.Text("6");
        env.Press(Key.Enter);
        Save(env);
        InstrumentDefinition arp = Instrument(env, "arp");
        Assert.Equal(0, arp.Waveform);
        Assert.Equal(1f, arp.Adsr1.Sustain);
        Assert.Equal(0.12f, arp.Adsr1.Decay);
        Assert.Equal(ModAmounts.None with { Cutoff = 6f }, arp.Adsr2.Amounts);
        Assert.Equal(0.09f, arp.Volume);
        Assert.Equal(new FilterSetting(0, 1500f, 0.35f), arp.Filter);     // what the sound had stays
        Assert.Equal(10f, arp.Lfo1.Amounts.Cutoff);
    }

    [Fact]
    public void ARightClickOnASliderTypesItsNumber()
    {
        using EnvironmentDriver env = Start();
        env.Click(60, 181, MouseButton.Right);              // ADSR 1 ATTACK
        env.Text("0.25");
        env.Press(Key.Enter);
        env.Click(240, 204);                                // LFO 1
        env.Click(200, 181, MouseButton.Right);             // its PITCH slider
        env.Text("30");                                     // more than an octave: kept at 12
        env.Press(Key.Enter);
        env.Click(200, 118, MouseButton.Right);             // its LFO2 RATE slider
        env.Text("0.5");
        env.Press(Key.Enter);
        Save(env);
        InstrumentDefinition arp = Instrument(env, "arp");
        Assert.Equal(0.25f, arp.Adsr1.Attack);
        Assert.Equal(12f, arp.Lfo1.Amounts.Pitch);
        Assert.Equal(0.5f, arp.Lfo1.Amounts.Lfo2Rate);
    }

    [Fact]
    public void TheFxPageSetsTheSoundsFilterAndEffects()
    {
        using EnvironmentDriver env = Start();
        env.Click(47, 216);                                 // the FX page
        env.Click(40 + 85 + 10, 204);                       // HIGH PASS
        env.Click(52 + 82 + 10, 108 + 44);                  // effect 1: DELAY
        env.Click(52 + 164 + 10, 56 + 44);                  // effect 2: REVERB
        Save(env);
        InstrumentDefinition arp = Instrument(env, "arp");
        Assert.Equal(1, arp.Filter.Mode);
        Assert.Equal(new EffectSetting(1, 300f, 0.4f, 0.3f), arp.Fx1);
        Assert.Equal(2, arp.Fx2.Type);
    }

    [Fact]
    public void TheMixerIsSavedWithTheSong()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabMixer);
        env.Click(1 + 17 + 6, 160 + 24);                    // channel 0's fader near its middle
        env.Click(1 + 25 + 6, 144);                         // channel 0 through the global filter
        env.Drag(1 + 7 + 2, 131, 1 + 46, 131);              // channel 0 sends all of it to effect 1
        env.Click(3 + 92 + 10, 85);                         // global filter: BAND PASS
        env.Click(195 + 46 + 10, 84);                       // global effect 1: DELAY
        Save(env);
        MixerSetting mixer = Song(env).Mixer;
        Assert.InRange(mixer.Channels[0].Volume, 0.4f, 0.6f);
        Assert.True(mixer.Channels[0].Filter);
        Assert.Equal(1f, mixer.Channels[0].Fx1);
        Assert.Equal(2, mixer.Filter.Mode);
        Assert.Equal(1, mixer.Fx1.Type);
        Assert.Equal(0.3f, mixer.Channels[1].Fx1);           // what the song had stays
    }

    [Fact]
    public void AWavetableIsDrawnHeardAndSaved()
    {
        using EnvironmentDriver env = Start();
        env.Click(100, 97);                                 // WAVETABLE: takes hum
        env.Drag(5, 74, 100, 74);                           // draw near the top
        Key_(env, Key.Q, true);
        Assert.True(Loudness(env) > 1);
        Save(env);
        sbyte[] table = WavetableFormat.ParseJson(Text(env, "wavetables/hum.wavetable"), "hum");
        Assert.All(table.Take(19), v => Assert.InRange(v, (sbyte)95, (sbyte)110));
        Assert.Equal("hum", Instrument(env, "arp").Resource);
    }

    [Fact]
    public void AWavIsImportedAsASampleSoundAndHeard()
    {
        using var host = new TempDirectory();
        string wav = Path.Combine(host.Path, "My Kick.wav");
        File.WriteAllBytes(wav, SampleFormat.ToWav(Enumerable.Range(0, 22050).Select(i => (sbyte)(i % 100 < 50 ? 90 : -90)).ToArray()));
        using EnvironmentDriver env = Start();
        env.Dialogs.Answer = wav;
        env.Click(110, 250);                                // IMPORT
        env.Tick(2);
        Key_(env, Key.Z, true);
        Assert.True(Loudness(env) > 1);
        Key_(env, Key.Z, false);
        env.Click(150, 86);                                 // LOOP
        Save(env);
        Assert.True(env.Workspace.Exists("/Hello/samples/my_kick.wav"));
        InstrumentDefinition kick = Instrument(env, "my_kick");
        Assert.Equal((InstrumentSourceKind.Sample, "my_kick", true), (kick.Source, kick.Resource, kick.Loop));
    }

    [Fact]
    public void APresetLoopComesWithItsSound()
    {
        using EnvironmentDriver env = Start();
        env.Click(9, 250);                                  // NEW
        env.Click(30, 198);                                 // PRESET LOOP
        env.Click(192, 192 - 50 + 4);                       // the sixth: arpeggio (with the sound pluck)
        Save(env);
        SequenceDefinition loop = SequenceFormat.ParseJson(Text(env, "sequences/arpeggio.sequence"), "arpeggio");
        Assert.Equal("pluck", loop.Instrument);
        Assert.Equal(0, Instrument(env, "pluck").Filter.Mode);     // low-pass
        string? directory = env.Workspace.Resolve("/Hello", out _);
        ZTX16.Toolchain.ProjectBuilder.Build(directory!, ProjectFixtures.CoreDirectory);
    }

    [Fact]
    public void APresetDrumBeatBringsItsSamples()
    {
        using EnvironmentDriver env = Start();
        env.Click(9, 250);                                  // NEW
        env.Click(30, 198);                                 // PRESET LOOP
        env.Click(192, 196);                                // the first: drum beat
        Save(env);
        SequenceDefinition beat = SequenceFormat.ParseJson(Text(env, "sequences/drum_beat.sequence"), "drum_beat");
        Assert.Equal("kick", beat.Instrument);
        Assert.Contains(beat.Events, e => e.Kind == 3 && e.Instrument == "hihat");
        Assert.Contains("\"tracks\"", Text(env, "sequences/drum_beat.sequence"));
        foreach (string drum in new[] { "kick", "snare", "hihat", "openhat", "clap", "tom", "crash", "rim" })
        {
            Assert.True(SampleFormat.FromWav(env.Workspace.ReadBytes("/Hello/samples/" + drum + ".wav")!, drum).Length > 1000);
            Assert.Equal(drum, Instrument(env, drum).Resource);
        }

        string? directory = env.Workspace.Resolve("/Hello", out _);
        ZTX16.Toolchain.ProjectBuilder.Build(directory!, ProjectFixtures.CoreDirectory);
    }

    [Fact]
    public void TheSequencerPutsHitsThatCutEachOther()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabSeq);
        env.Click(70, 226);                                 // NEW: a pattern with the drum kit
        env.Press(Key.Enter);                               // beat00
        env.Click(91, 186);                                 // kick, step 1
        env.Click(87 + (4 * 18) + 4, 166);                  // snare, step 5
        env.Click(87 + (4 * 18) + 4, 146);                  // hihat, step 5: replaces the snare
        Key_(env, Key.X, true);                             // the snare track sounds
        Assert.True(Loudness(env, 6) > 1);
        Key_(env, Key.X, false);
        Save(env);
        SequenceDefinition beat = SequenceFormat.ParseJson(Text(env, "sequences/beat00.sequence"), "beat00");
        Assert.Equal("kick", beat.Instrument);
        SequenceEvent[] notes = beat.Events.Where(e => e.Kind == 0).ToArray();
        Assert.Equal(2, notes.Length);
        Assert.Equal((4, 4), (notes[0].Length, notes[0].Gate));           // the kick rings until the next hit
        Assert.Equal((12, 12), (notes[1].Length, notes[1].Gate));
        Assert.Contains(beat.Events, e => e.Kind == 3 && e.Instrument == "hihat");
        Assert.DoesNotContain(beat.Events, e => e.Kind == 3 && e.Instrument == "snare");
        string? directory = env.Workspace.Resolve("/Hello", out _);
        ZTX16.Toolchain.ProjectBuilder.Build(directory!, ProjectFixtures.CoreDirectory);
    }

    [Fact]
    public void ATracksTestButtonPlaysItsSound()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabSeq);
        env.Click(70, 226);                                 // NEW: a pattern with the drum kit
        env.Press(Key.Enter);
        var input = env.Active.Session.Input;
        input.Enqueue(ZTX16.Platform.Input.InputEvent.MouseMoved(79, 194));   // the kick track's test button
        input.Enqueue(ZTX16.Platform.Input.InputEvent.MouseButtonChange(MouseButton.Left, true));
        Assert.True(Loudness(env, 6) > 1);
        env.Active.Session.Input.Enqueue(ZTX16.Platform.Input.InputEvent.MouseButtonChange(MouseButton.Left, false));
        Loudness(env, 10);                                  // the release fades out
        Assert.True(Loudness(env, 1) < 10);                 // let go: it fades to near silence
    }

    [Fact]
    public void DigitKeysPlayAndRecordTheTracks()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabSeq);
        env.Click(70, 226);                                 // NEW: a pattern with the drum kit
        env.Press(Key.Enter);                               // beat00
        Key_(env, Key.Digit2, true);                        // track 2: the snare sounds
        Assert.True(Loudness(env, 6) > 1);
        Key_(env, Key.Digit2, false);
        env.Click(163, 226);                                // record (it plays too)
        env.Tick(5);
        env.Press(Key.Digit2);                              // a snare hit goes in
        env.Click(148, 226);                                // stop
        Save(env);
        SequenceDefinition beat = SequenceFormat.ParseJson(Text(env, "sequences/beat00.sequence"), "beat00");
        Assert.Contains(beat.Events, e => (e.Kind == 0 || e.Kind == 3) && e.Instrument == "snare");
    }

    [Fact]
    public void AKitRecordsIntoASongChannel()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabSong);
        env.Click(14, 211 - (4 * 18) + 13);                 // channel 3's name: record into it
        env.Click(20, 30);                                  // KITS
        env.Click(60, 52);                                  // the drum kit
        env.Click(10, 226);                                 // play
        Key_(env, Key.X, true);                             // track 2: snare
        env.Tick(3);
        Key_(env, Key.X, false);
        env.Tick(10);
        env.Click(21, 226);                                 // stop
        Save(env);
        SongEvent take = Assert.Single(Song(env).Events, e => e.Channel == 3 && e.Name is not null && e.Name.StartsWith("take"));
        SequenceDefinition loop = SequenceFormat.ParseJson(Text(env, "sequences/" + take.Name + ".sequence"), "take");
        Assert.Equal("kick", loop.Instrument);
        Assert.Contains(loop.Events, e => e.Kind == 3 && e.Instrument == "snare");
        Assert.Contains("\"tracks\"", Text(env, "sequences/" + take.Name + ".sequence"));
    }

    [Fact]
    public void RecordingIntoARepeatedPartReplacesTheLastTake()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabSong);
        env.Drag(29 + 8, 215, 29 + 24, 215);                // the bar numbers 1-2: a part to repeat
        env.Click(14, 211 - (6 * 18) + 13);                 // record into channel 5
        env.Click(46 + (5 * 55) + 10, 48 + 4);              // the sound lead
        env.Click(10, 226);                                 // play from the part's start
        Key_(env, Key.Q, true);                             // C5 in the first pass
        env.Tick(4);
        Key_(env, Key.Q, false);
        env.Tick(270);                                      // 32 ticks at 110 bpm: back at the start
        Key_(env, Key.W, true);                             // D5 in the second pass
        env.Tick(4);
        Key_(env, Key.W, false);
        env.Tick(4);
        env.Click(21, 226);                                 // stop
        Save(env);
        SongEvent take = Assert.Single(Song(env).Events, e => e.Channel == 5 && e.Name is not null);
        Assert.Equal(0, take.At);
        SequenceDefinition loop = SequenceFormat.ParseJson(Text(env, "sequences/" + take.Name + ".sequence"), "take");
        Assert.Equal(32, loop.Events.Sum(e => e.Length));
        Assert.Equal(new[] { 74 }, loop.Events.Where(e => e.Kind == 0).Select(e => e.Note));
    }

    [Fact]
    public void TheMicrophoneRecordsASampleThatThePianoPlays()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabSample);
        env.Click(107, 226);                                // record
        env.Tick(20);
        Assert.True(env.Microphone.On);
        env.Click(107, 226);                                // stop
        Assert.False(env.Microphone.On);
        Key_(env, Key.Q, true);                             // C5: the recording, an octave up
        Assert.True(Loudness(env) > 1);
        Key_(env, Key.Q, false);
        env.Click(60, 74);                                  // SAVE AS
        env.Press(Key.Enter);                               // as sample00
        Save(env);
        Assert.True(SampleFormat.FromWav(env.Workspace.ReadBytes("/Hello/samples/sample00.wav")!, "sample00").Length > 10000);
        Assert.Equal("sample00", Instrument(env, "sample00").Resource);
    }

    [Fact]
    public void SampleToolsChangeTheSample()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabSample);
        env.Click(130, 226);                                // READY
        env.Click(192, 196);                                // kick
        env.Click(2 + (3 * 54) + 10, 102);                  // REVERSE
        env.Drag(3 + 189, 160, 3 + 377, 160);               // select the second half
        env.Click(2 + (2 * 54) + 10, 102);                  // DELETE it
        env.Click(60, 74);                                  // SAVE AS
        env.Press(Key.Enter);
        Save(env);
        sbyte[] pcm = SampleFormat.FromWav(env.Workspace.ReadBytes("/Hello/samples/sample00.wav")!, "sample00");
        int full = (int)(0.5 * SampleFormat.SampleRate);
        Assert.InRange(pcm.Length, (full / 2) - 300, (full / 2) + 300);
        Assert.True(pcm.Take(500).Average(s => Math.Abs((int)s)) < 5);      // the quiet tail of the kick comes first now
    }

    [Fact]
    public void TheSavedProjectStillBuilds()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabSong);
        env.Click(Lane(0, 0).X, Lane(0, 0).Y);
        Tab(env, TabSound);
        env.Click(47, 216);
        env.Click(40 + 10, 204);
        Save(env);
        string? directory = env.Workspace.Resolve("/Hello", out _);
        ZTX16.Toolchain.ProjectBuilder.Build(directory!, ProjectFixtures.CoreDirectory);
    }

    // The ticks at which a loop's notes of a pitch start.
    private static List<int> NoteStarts(SequenceDefinition loop, int note)
    {
        var starts = new List<int>();
        int at = 0;
        foreach (SequenceEvent e in loop.Events)
        {
            if (e.Kind == 0 && e.Note == note) starts.Add(at);
            at += e.Length;
        }

        return starts;
    }

    [Fact]
    public void ShiftDragSelectsLoopsAndCtrlDragCopiesThem()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabSong);
        Key_(env, Key.LeftShift, true);
        env.Drag(Lane(2, 0).X, Lane(2, 0).Y, Lane(2, 1).X, Lane(2, 0).Y);     // a box over channel 2's first bars
        Key_(env, Key.LeftShift, false);
        Key_(env, Key.LeftControl, true);
        env.Drag(Lane(2, 0).X, Lane(2, 0).Y, Lane(2, 0).X + (8 * 16), Lane(3, 0).Y);   // 8 bars later, one channel down
        Key_(env, Key.LeftControl, false);
        env.Tick();
        Save(env);
        SongDefinition song = Song(env);
        Assert.Contains(song.Events, e => e.Channel == 2 && e.Name == "bass" && e.At == 0);       // the original stays
        Assert.Contains(song.Events, e => e.Channel == 3 && e.Name == "bass" && e.At == 128);     // the copy
    }

    [Fact]
    public void DraggingASelectedLoopMovesTheWholeSelection()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabSong);
        int before = Song(env).Events.Count(e => e.Name is not null);
        Key_(env, Key.LeftShift, true);
        env.Drag(30, 210, 300, 70);                         // a box over every clip
        Key_(env, Key.LeftShift, false);
        env.Drag(Lane(2, 0).X, Lane(2, 0).Y, Lane(2, 0).X + (8 * 16), Lane(2, 0).Y);     // the bass clip, 8 bars later
        Save(env);
        SongDefinition song = Song(env);
        Assert.Equal(before, song.Events.Count(e => e.Name is not null));                // moved, not copied
        Assert.Contains(song.Events, e => e.Channel == 2 && e.Name == "bass" && e.At == 128);
        Assert.DoesNotContain(song.Events, e => e.Channel == 2 && e.Name == "bass" && e.At == 0);
    }

    [Fact]
    public void ATemplateIsAddedFromTheSongScreen()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabSong);
        env.Click(20, 22);                                  // TEMPLATE
        env.Click(60, 52);                                  // the first one: synbass
        Save(env);
        Assert.NotNull(env.Workspace.ReadText("/Hello/instruments/synbass.instrument"));
    }

    [Fact]
    public void CtrlDragCopiesANoteInThePianoRoll()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabLoop);
        env.Drag(23 + 2, 30 + 90 + 2, 23 + (3 * 8) + 4, 30 + 90 + 2);      // a note 63 at ticks 0-3
        Key_(env, Key.LeftControl, true);
        env.Drag(23 + 4, 30 + 90 + 2, 23 + (8 * 8) + 4, 30 + 90 + 2);      // copy it 8 ticks later
        Key_(env, Key.LeftControl, false);
        env.Tick();
        Save(env);
        List<int> starts = NoteStarts(SequenceFormat.ParseJson(Text(env, "sequences/arp.sequence"), "arp"), 63);
        Assert.Contains(0, starts);
        Assert.Contains(8, starts);
    }

    [Fact]
    public void CtrlZUndoesASampleTool()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabSample);
        env.Click(130, 226);                                // READY
        env.Click(192, 196);                                // kick
        env.Click(2 + (3 * 54) + 10, 102);                  // REVERSE
        env.Press(Key.Z, ctrl: true);                       // back to the kick as it was
        env.Click(60, 74);                                  // SAVE AS
        env.Press(Key.Enter);
        Save(env);
        sbyte[] pcm = SampleFormat.FromWav(env.Workspace.ReadBytes("/Hello/samples/sample00.wav")!, "sample00");
        Assert.True(pcm.Take(500).Average(s => Math.Abs((int)s)) > 20);     // the loud start of the kick is first again
    }

    [Fact]
    public void ANewProjectGetsInstrumentsAndSoundEffects()
    {
        var env = new EnvironmentDriver();
        using (env)
        {
            string config = Path.Combine(CartridgeCompiler.RepositoryRoot, "samples", "HelloSquare", ProjectConfig.FileName);
            env.Workspace.CreateDirectory("/HelloWorld");
            Assert.Equal("", env.Workspace.WriteBytes("/HelloWorld/" + ProjectConfig.FileName, File.ReadAllBytes(config)));
            Assert.True(env.Environment.SwitchTo("sound"));
            env.Environment.AfterTick();
            env.Tick(2);
            foreach (string name in new[] { "piano", "epiano", "eguitar", "flute", "brass", "marimba", "choir", "jump", "explosion", "scream" })
            {
                Assert.True(env.Workspace.ReadBytes("/HelloWorld/samples/" + name + ".wav")?.Length > 1000, name);
                Assert.NotNull(env.Workspace.ReadText("/HelloWorld/instruments/" + name + ".instrument"));
            }
        }
    }

    [Fact]
    public void EveryReadySampleIsMadeAndHeard()
    {
        foreach (string kind in ZTX16.Platform.Authoring.SampleTools.Kinds)
        {
            byte[]? pcm = ZTX16.Platform.Authoring.SampleTools.Make(kind);
            Assert.NotNull(pcm);
            Assert.True(pcm!.Length > 1000, kind);
            Assert.True(pcm.Average(b => Math.Abs(b - 128)) > 3, kind);      // not silent
        }
    }

    [Fact]
    public void AReadySampleIsChosenFromTheDropdown()
    {
        using EnvironmentDriver env = Start();
        Tab(env, TabSound);
        env.Click(60, 97);                                  // SAMPLE source
        env.Click(150, 120);                                // a click outside a closed list does nothing
        env.Click(40, 86);                                  // the sample field: the list opens above it
        env.Click(50, 226);                                 // its third row: "+ kick"
        Save(env);
        Assert.NotNull(env.Workspace.ReadBytes("/Hello/samples/kick.wav"));
        Assert.Contains(Directory.EnumerateFiles(env.Workspace.Resolve("/Hello/instruments", out _)!),
            f => File.ReadAllText(f).Contains("\"kick\""));
    }

    [Fact]
    public void TypingANameDoesNotPlayThePiano()
    {
        using EnvironmentDriver env = Start();
        env.Click(9, 250);                                  // NEW
        env.Click(30, 208);                                 // SOUND: asks for a name
        Key_(env, Key.Z, true);
        Assert.Equal(0, Loudness(env));
    }
}
