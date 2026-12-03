using ZTX16.Cartridge;

namespace ZTX16.Tests;

public class SoundEditorTests
{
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

    private static void Tab(EnvironmentDriver env, int tab) => env.Click((tab * 43) + 5, 238);

    private static void Save(EnvironmentDriver env) => env.Press(Key.S, ctrl: true);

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

    private static void Key_(EnvironmentDriver env, Key key, bool down) =>
        env.Active.Session.Input.Enqueue(ZTX16.Platform.Input.InputEvent.KeyChange(key, down));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void TheKeyboardIsAPianoOnEveryScreen(int tab)
    {
        using EnvironmentDriver env = Start();
        Tab(env, tab);
        Assert.Equal(0, Loudness(env, 2));
        Key_(env, Key.Z, true);
        Assert.True(Loudness(env) > 1);
        Key_(env, Key.Z, false);
        env.Tick();
        Loudness(env, 60);
        Assert.Equal(0, Loudness(env, 2), 3);
        Key_(env, Key.Digit2, true);                        // a black key of the upper octave
        Assert.True(Loudness(env) > 1);
    }

    [Fact]
    public void SpacePlaysTheSongAndEscapeStopsIt()
    {
        using EnvironmentDriver env = Start();
        Tab(env, 0);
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
        Tab(env, 0);
        env.Click(29 + (4 * 16) + 8, 205);                  // channel 0, bar 5: the first loop (arp, 4 bars)
        Save(env);
        SongDefinition after = Song(env);
        Assert.Equal(128, after.Length);
        SongEvent placed = Assert.Single(after.Events, e => e.Kind == 0 && e.P0 == 0 && e.Name is not null);
        Assert.Equal((64, "arp"), (placed.At, placed.Name));
        foreach (SongEvent e in before.Events.Where(e => e.Kind == 0))
        {
            Assert.Contains(after.Events, a => a.At == e.At && a.Kind == 0 && a.P0 == e.P0 && a.Name == e.Name);
        }

        // The filter, the LFO and its route come back through the presets made for them.
        foreach (SongEvent e in before.Events.Where(e => e.Kind != 0))
        {
            Assert.Contains(after.Events, a => a.At == e.At && a.Kind == e.Kind && a.P0 == e.P0 && a.P1 == e.P1 && a.F0 == e.F0 && a.F1 == e.F1 && a.Assign == e.Assign);
        }

        Assert.Contains("filter00", Text(env, "sound.presets"));

        env.Press(Key.Z, ctrl: true);
        Save(env);
        Assert.DoesNotContain(Song(env).Events, e => e.Kind == 0 && e.P0 == 0 && e.Name is not null);
    }

    [Fact]
    public void ASynthLoopDoesNotGoOnASampleChannel()
    {
        using EnvironmentDriver env = Start();
        Tab(env, 0);
        env.Click(29 + 8, 211 - (6 * 13) - 7);              // channel 6
        Save(env);
        Assert.DoesNotContain(Song(env).Events, e => e.Kind == 0 && e.P0 == 6);
    }

    [Fact]
    public void AClipIsDraggedStretchedAndRemoved()
    {
        using EnvironmentDriver env = Start();
        Tab(env, 0);
        int y = 211 - (2 * 13) - 7;                         // channel 2: bass, bars 1-4
        env.Drag(29 + 63, y, 29 + 31, y);                   // its right edge to the end of bar 2
        Save(env);
        Assert.Contains(Song(env).Events, e => e.Kind == 0 && e.P0 == 2 && e.Name is null && e.At == 32);
        env.Drag(29 + 8, y, 29 + 24, y);                    // one bar later
        Save(env);
        Assert.Contains(Song(env).Events, e => e.Kind == 0 && e.P0 == 2 && e.Name == "bass" && e.At == 16);
        env.Click(29 + 24, y, MouseButton.Right);
        Save(env);
        Assert.DoesNotContain(Song(env).Events, e => e.Kind == 0 && e.P0 == 2);
    }

    [Fact]
    public void NotesAreDrawnAndErasedInThePianoRoll()
    {
        using EnvironmentDriver env = Start();
        Tab(env, 1);
        SequenceDefinition before = SequenceFormat.ParseJson(Text(env, "sequences/arp.sequence"), "arp");
        env.Drag(23 + 2, 30 + (30 * 6 / 2) + 2, 23 + (3 * 8) + 4, 30 + 90 + 2);    // ticks 0-3 of the row 48 + 15 = 63
        Save(env);
        SequenceDefinition after = SequenceFormat.ParseJson(Text(env, "sequences/arp.sequence"), "arp");
        Assert.Equal((0, 63, 4), (after.Events[0].Kind, after.Events[0].Note, after.Events[0].Gate));
        Assert.Equal(before.Events.Sum(e => e.Length), after.Events.Sum(e => e.Length));
        Assert.Equal("arp", after.Instrument);

        env.Click(23 + 4, 122, MouseButton.Right);
        Save(env);
        Assert.Equal(1, SequenceFormat.ParseJson(Text(env, "sequences/arp.sequence"), "arp").Events[0].Kind);   // a rest
    }

    [Fact]
    public void SavingAnUnchangedLoopKeepsItsMusic()
    {
        using EnvironmentDriver env = Start();
        SequenceDefinition before = SequenceFormat.ParseJson(Text(env, "sequences/arp.sequence"), "arp");
        Tab(env, 1);
        env.Click(240, 216);                                // another colour
        Save(env);
        SequenceDefinition after = SequenceFormat.ParseJson(Text(env, "sequences/arp.sequence"), "arp");
        Assert.Contains("\"color\"", Text(env, "sequences/arp.sequence"));
        Assert.Equal(before.Events, after.Events);
        Assert.Equal((before.Bpm, before.TicksPerBeat, before.Loop), (after.Bpm, after.TicksPerBeat, after.Loop));
    }

    [Fact]
    public void ThePianoIsRecordedIntoTheLoop()
    {
        using EnvironmentDriver env = Start();
        Tab(env, 1);
        env.Click(172, 226);                                // REC starts playing
        Key_(env, Key.Q, true);                             // C5
        env.Tick(20);
        Key_(env, Key.Q, false);
        env.Tick(3);
        env.Click(150, 226);                                // STOP
        Save(env);
        SequenceDefinition after = SequenceFormat.ParseJson(Text(env, "sequences/arp.sequence"), "arp");
        Assert.Contains(after.Events, e => e.Kind == 0 && e.Note == 72 && e.Gate >= 2);
    }

    [Fact]
    public void ASoundIsEditedAndSaved()
    {
        using EnvironmentDriver env = Start();
        env.Click(10, 82);                                  // SINE
        env.Drag(60, 190, 47 + 54, 190);                    // SUSTAIN to the top
        Save(env);
        InstrumentDefinition arp = InstrumentFormat.ParseJson(Text(env, "instruments/arp.instrument"), "arp");
        Assert.Equal(0, arp.Waveform);
        Assert.Equal(1f, arp.Sustain);
        Assert.Equal(0.09f, arp.Volume);
        Assert.Equal(0.12f, arp.Decay);
    }

    [Fact]
    public void AWavetableIsDrawnHeardAndSaved()
    {
        using EnvironmentDriver env = Start();
        env.Click(220, 226);                                // WAVETABLE: takes hum
        env.Drag(5, 80, 60, 80);                            // draw near the top
        Key_(env, Key.Q, true);
        Assert.True(Loudness(env) > 1);
        Save(env);
        sbyte[] table = WavetableFormat.ParseJson(Text(env, "wavetables/hum.wavetable"), "hum");
        Assert.All(table.Take(19), v => Assert.InRange(v, (sbyte)95, (sbyte)110));
        Assert.Equal("hum", InstrumentFormat.ParseJson(Text(env, "instruments/arp.instrument"), "arp").Resource);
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
        env.Click(150, 93);                                 // LOOP
        Save(env);
        Assert.True(env.Workspace.Exists("/Hello/samples/my_kick.wav"));
        InstrumentDefinition kick = InstrumentFormat.ParseJson(Text(env, "instruments/my_kick.instrument"), "my_kick");
        Assert.Equal((InstrumentSourceKind.Sample, "my_kick", true), (kick.Source, kick.Resource, kick.Loop));
    }

    [Fact]
    public void APresetIsMadeAndPlacedOnAUnit()
    {
        using EnvironmentDriver env = Start();
        Tab(env, 3);
        env.Click(120, 226);                                // NEW: fx00
        env.Press(Key.Enter);
        env.Click(150, 210);                                // DELAY
        Tab(env, 0);
        env.Click(29 + 8, 93);                              // FX1 lane, bar 1
        Save(env);
        SongEvent fx = Song(env).Events.First(e => e.Kind == 5);
        Assert.Equal((0, 0, 1, 300f, 8), (fx.At, fx.P0, fx.P1, fx.F0, fx.Assign));   // delay, on everything
        env.Click(29 + 8, 84);                              // the target clip: next target
        Save(env);
        Assert.Equal(0, Song(env).Events.First(e => e.Kind == 5).Assign);
    }

    [Fact]
    public void TheSavedProjectStillBuilds()
    {
        using EnvironmentDriver env = Start();
        Tab(env, 0);
        env.Click(29 + 8, 205);
        Save(env);
        string? directory = env.Workspace.Resolve("/Hello", out _);
        ZTX16.Toolchain.ProjectBuilder.Build(directory!, ProjectFixtures.CoreDirectory);
    }

    [Fact]
    public void TypingANameDoesNotPlayThePiano()
    {
        using EnvironmentDriver env = Start();
        env.Click(93, 226);                                 // NEW sound
        Key_(env, Key.Z, true);
        Assert.Equal(0, Loudness(env));
    }
}
