using ZTX16.Cartridge;
using ZTX16.Platform.Authoring;
using ZTX16.Platform.Execution;
using ZTX16.Platform.Input;
using ZTX16.Platform.Runtime;
using ZTX16.Platform.Storage;
using ZTX16.Toolchain;
using ZTX16.VM;

namespace ZTX16.Tests;

public class WorkspaceTests
{
    [Theory]
    [InlineData("relative/path")]
    [InlineData("/a/../b")]
    [InlineData("/./a")]
    [InlineData("/C:/Windows")]
    [InlineData("/a\\b")]
    [InlineData("")]
    [InlineData("/name.")]
    public void BadPathsAreRejected(string path)
    {
        using var dir = new TempDirectory();
        var workspace = new Workspace(dir.Path);
        Assert.Null(workspace.Resolve(path, out string error));
        Assert.Contains("bad path", error);
        Assert.NotEqual(string.Empty, workspace.WriteText(path, "x"));     // reported, not thrown
        Assert.Null(workspace.ReadText(path));
    }

    [Fact]
    public void FileOperationsStayInsideTheRoot()
    {
        using var dir = new TempDirectory();
        var workspace = new Workspace(Path.Combine(dir.Path, "ws"));
        Assert.Equal("", workspace.WriteText("/Game/code/Main.cs", "class A {}"));
        Assert.Equal("", workspace.CreateDirectory("/Game/assets"));
        Assert.Equal("", workspace.WriteText("/Game/readme.txt", "hi"));
        Assert.Equal("assets/\ncode/\nreadme.txt", workspace.List("/Game"));
        Assert.Equal("Game/", workspace.List("/"));
        Assert.True(workspace.IsDirectory("/Game/code"));
        Assert.Equal(2, workspace.Size("/Game/readme.txt"));

        Assert.Equal("", workspace.Copy("/Game", "/Copy"));
        Assert.Equal("class A {}", workspace.ReadText("/Copy/code/Main.cs"));
        Assert.Equal("", workspace.Move("/Copy/readme.txt", "/Copy/notes.txt"));
        Assert.Equal("the target already exists", workspace.Move("/Copy/notes.txt", "/Game/readme.txt"));
        Assert.Equal("a directory cannot move into itself", workspace.Move("/Copy", "/Copy/inside"));
        Assert.Equal("the directory is not empty", workspace.Delete("/Copy", recursive: false));
        Assert.Equal("", workspace.Delete("/Copy", recursive: true));
        Assert.Equal("the workspace root cannot be deleted", workspace.Delete("/", recursive: true));
        Assert.False(workspace.Exists("/Copy"));
        Assert.Equal("/Game/code", workspace.ToVirtual(Path.Combine(dir.Path, "ws", "Game", "code")));
        Assert.Null(workspace.ToVirtual(dir.Path));
        Assert.False(File.Exists(Path.Combine(dir.Path, "readme.txt")));
    }
}

public class AuthoringCapabilityTests
{
    [Fact]
    public void ACartridgeCannotUseAuthoringSyscalls()
    {
        var e = Assert.Throws<LinkException>(() => CartridgeCompiler.Start("""
            using ZTX16;
            using ZTX16.Authoring;
            public sealed class Game : ICartridge
            {
                public void Initialize() { Graphics.SetPixel(0, 0, 0, Workspace.List("/") == null ? 1 : 2); }
                public void Tick() { }
                public void Render() { }
            }
            """, optimize: true));
        Assert.Contains("workspace.list", e.Message);
    }
}

/// <summary>Runs the environment headless like the host loop does: tick the active app, then AfterTick.</summary>
internal sealed class EnvironmentDriver : IDisposable
{
    private static readonly Lazy<byte[]> HelpCartridge = new(() =>
        CartridgeFile.Write(ProjectBuilder.Build(Path.Combine(CartridgeCompiler.RepositoryRoot, "apps", "Help"), ProjectFixtures.CoreDirectory)));

    private static readonly Lazy<byte[]> GraphicsCartridge = new(() =>
        CartridgeFile.Write(ProjectBuilder.Build(Path.Combine(CartridgeCompiler.RepositoryRoot, "apps", "Graphics"), ProjectFixtures.CoreDirectory)));

    private static readonly Lazy<byte[]> SoundCartridge = new(() =>
        CartridgeFile.Write(ProjectBuilder.Build(Path.Combine(CartridgeCompiler.RepositoryRoot, "apps", "Sound"), ProjectFixtures.CoreDirectory)));

    private static readonly Lazy<byte[]> FontCartridge = new(() =>
        CartridgeFile.Write(ProjectBuilder.Build(Path.Combine(CartridgeCompiler.RepositoryRoot, "apps", "Font"), ProjectFixtures.CoreDirectory)));

    private static readonly Lazy<byte[]> LevelCartridge = new(() =>
        CartridgeFile.Write(ProjectBuilder.Build(Path.Combine(CartridgeCompiler.RepositoryRoot, "apps", "Level"), ProjectFixtures.CoreDirectory)));

    private static readonly Lazy<byte[]> CodeCartridge = new(() =>
        CartridgeFile.Write(ProjectBuilder.Build(Path.Combine(CartridgeCompiler.RepositoryRoot, "apps", "Code"), ProjectFixtures.CoreDirectory)));

    private static readonly Lazy<byte[]> SettingsCartridge = new(() =>
        CartridgeFile.Write(ProjectBuilder.Build(Path.Combine(CartridgeCompiler.RepositoryRoot, "apps", "Settings"), ProjectFixtures.CoreDirectory)));

    private static readonly Lazy<byte[]> ProjectCartridge = new(() =>
        CartridgeFile.Write(ProjectBuilder.Build(Path.Combine(CartridgeCompiler.RepositoryRoot, "apps", "Project"), ProjectFixtures.CoreDirectory)));

    private static readonly Lazy<byte[]> AiCartridge = new(() =>
        CartridgeFile.Write(ProjectBuilder.Build(Path.Combine(CartridgeCompiler.RepositoryRoot, "apps", "Assistant"), ProjectFixtures.CoreDirectory)));

    private static readonly Lazy<byte[]> ConsoleCartridge = new(() =>
        CartridgeFile.Write(ProjectBuilder.Build(Path.Combine(CartridgeCompiler.RepositoryRoot, "apps", "Console"), ProjectFixtures.CoreDirectory)));

    private readonly TempDirectory _root = new();

    /// <param name="settings">Text of the workspace settings file "/.settings" (F8), written before the environment starts.</param>
    public EnvironmentDriver(string? settings = null)
    {
        Workspace = new Workspace(Path.Combine(_root.Path, "workspace"));
        if (settings is not null)
        {
            Workspace.WriteText(EnvironmentSettings.Path, settings);
        }

        Environment = new AppEnvironment(Workspace, new Tools(), ["ai", "code", "console", "font", "graphics", "help", "level", "project", "settings", "sound"],
            name => Load(name == "ai" ? AiCartridge.Value : name == "project" ? ProjectCartridge.Value : name == "settings" ? SettingsCartridge.Value : name == "code" ? CodeCartridge.Value : name == "graphics" ? GraphicsCartridge.Value : name == "help" ? HelpCartridge.Value : name == "sound" ? SoundCartridge.Value : name == "font" ? FontCartridge.Value : name == "level" ? LevelCartridge.Value : ConsoleCartridge.Value),
            path => Load(File.ReadAllBytes(path)), 48000);
        Environment.Dialogs = Dialogs;
        Environment.Microphone = Microphone;
        Environment.CodeAnalysis = new TestCodeAnalysis();
        Environment.Assistant = Assistant;
        Environment.Start();
    }

    public Workspace Workspace { get; }

    public AppEnvironment Environment { get; }

    public AppSession Active => Environment.Active!;

    public void Tick(int count = 1)
    {
        for (int i = 0; i < count && Environment.Active is { } active; i++)
        {
            try
            {
                active.Session.RunTick(TimeSpan.Zero);
            }
            catch (VmTrapException e)
            {
                Environment.Fail(e.Message);
                continue;
            }

            Environment.AfterTick();
        }
    }

    /// <summary>Types a line into the active app and presses Enter.</summary>
    public void Type(string line)
    {
        InputSystem input = Active.Session.Input;
        input.Enqueue(InputEvent.TextTyped(line));
        Tick();
        input.Enqueue(InputEvent.KeyChange(Key.Enter, true));
        Tick();
        input.Enqueue(InputEvent.KeyChange(Key.Enter, false));
        Tick();
    }

    /// <summary>Types text into the active app (no Enter).</summary>
    public void Text(string text)
    {
        Active.Session.Input.Enqueue(InputEvent.TextTyped(text));
        Tick();
    }

    /// <summary>Presses and releases a key, optionally with Ctrl and/or Shift held.</summary>
    public void Press(Key key, bool ctrl = false, bool shift = false)
    {
        InputSystem input = Active.Session.Input;
        if (ctrl)
        {
            input.Enqueue(InputEvent.KeyChange(Key.LeftControl, true));
        }

        if (shift)
        {
            input.Enqueue(InputEvent.KeyChange(Key.LeftShift, true));
        }

        input.Enqueue(InputEvent.KeyChange(key, true));
        Tick();
        input = Active.Session.Input;
        input.Enqueue(InputEvent.KeyChange(key, false));
        input.Enqueue(InputEvent.KeyChange(Key.LeftControl, false));
        input.Enqueue(InputEvent.KeyChange(Key.LeftShift, false));
        Tick();
    }

    /// <summary>Ticks (letting background work finish) until <paramref name="done"/> holds; false on timeout.</summary>
    // Waits by time, not by ticks: the first code analysis loads the compiler, which takes seconds on a slow machine.
    public bool TickUntil(Func<bool> done, int maxSeconds = 20)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < maxSeconds)
        {
            if (done())
            {
                return true;
            }

            Thread.Sleep(5);
            Tick();
        }

        return done();
    }

    private sealed class TestCodeAnalysis : ICodeAnalysis
    {
        public CodeAnalysisInfo Analyze(string projectDirectory, string file, string text)
        {
            CodeAnalysisResult r = CodeIntelligence.Analyze(projectDirectory, file, text, ProjectFixtures.CoreDirectory);
            return new CodeAnalysisInfo(
                r.Problems.Select(p => new CodeProblemInfo(p.Line, p.Column, p.EndLine, p.EndColumn, p.IsError, p.Id, p.Message)).ToList(),
                r.Colors.Select(c => new CodeColorInfo(c.Line, c.Column, c.Length, (int)c.Kind)).ToList());
        }

        public string ApiReference() => ZTX16.Toolchain.ApiReference.Generate(ProjectFixtures.CoreDirectory);

        public CodeCompletionInfo Complete(string projectDirectory, string file, string text, int line, int column)
        {
            CodeCompletionResult r = CodeIntelligence.Complete(projectDirectory, file, text, line, column, ProjectFixtures.CoreDirectory);
            return new CodeCompletionInfo(r.StartColumn, r.Items.Select(i => new CodeCompletionEntry(i.Label, (int)i.Kind, i.Detail)).ToList());
        }
    }

    /// <summary>An assistant that records the prompts and answers what a test queues.</summary>
    public FakeAssistant Assistant { get; } = new();

    public sealed class FakeAssistant : IAssistant
    {
        private readonly List<AssistantEvent> _events = [];

        public List<(string Prompt, string Folder)> Prompts { get; } = [];

        public bool Busy { get; set; }

        public int Resets { get; private set; }

        public string Check() => "";

        public string Send(string prompt, string workingDirectory)
        {
            Prompts.Add((prompt, workingDirectory));
            Busy = true;
            return "";
        }

        /// <summary>Queues the answer of the running turn and ends it.</summary>
        public void Answer(params AssistantEvent[] events)
        {
            _events.AddRange(events);
            Busy = false;
        }

        public IReadOnlyList<AssistantEvent> Drain()
        {
            var drained = _events.ToList();
            _events.Clear();
            return drained;
        }

        public void Stop() => Busy = false;

        public void Reset()
        {
            Resets++;
            Busy = false;
        }
    }

    /// <summary>A microphone that hears a 441 Hz tone.</summary>
    public FakeMicrophone Microphone { get; } = new();

    public sealed class FakeMicrophone : IMicrophone
    {
        private int _phase;

        public bool On { get; private set; }

        public bool Start() => On = true;

        public float[] Drain()
        {
            var samples = new float[735];
            for (int i = 0; i < samples.Length; i++, _phase++)
            {
                samples[i] = _phase % 100 < 50 ? 0.5f : -0.5f;
            }

            return On ? samples : [];
        }

        public void Stop() => On = false;
    }

    /// <summary>Answers host file dialogs with a preset path (null = cancelled).</summary>
    public FakeDialogs Dialogs { get; } = new();

    /// <summary>Clicks at (x, y) with a mouse button (press and release on separate ticks).</summary>
    public void Click(int x, int y, MouseButton button = MouseButton.Left, int holdTicks = 1)
    {
        InputSystem input = Active.Session.Input;
        input.Enqueue(InputEvent.MouseMoved(x, y));
        input.Enqueue(InputEvent.MouseButtonChange(button, true));
        Tick(holdTicks);
        input = Active.Session.Input;
        input.Enqueue(InputEvent.MouseButtonChange(button, false));
        Tick();
    }

    /// <summary>Drags with a mouse button (left by default) from one point to another through the given steps.</summary>
    public void Drag(int x0, int y0, int x1, int y1, int steps = 4, MouseButton button = MouseButton.Left)
    {
        InputSystem input = Active.Session.Input;
        input.Enqueue(InputEvent.MouseMoved(x0, y0));
        input.Enqueue(InputEvent.MouseButtonChange(button, true));
        Tick();
        for (int i = 1; i <= steps; i++)
        {
            input.Enqueue(InputEvent.MouseMoved(x0 + ((x1 - x0) * i / steps), y0 + ((y1 - y0) * i / steps)));
            Tick();
        }

        input.Enqueue(InputEvent.MouseButtonChange(button, false));
        Tick();
    }

    public sealed class FakeDialogs : IHostDialogs
    {
        public string? Answer { get; set; }

        public void Open(string[] extensions, Action<string?> done) => done(Answer);

        public void Save(string defaultName, string[] extensions, Action<string?> done) => done(Answer);
    }

    public void Dispose()
    {
        Environment.Shutdown();
        _root.Dispose();
    }

    private static LoadedProgram Load(byte[] cartridgeBytes)
    {
        CartridgeContent cartridge = CartridgeFile.Read(cartridgeBytes);
        ProjectConfig config = cartridge.Config;
        return new LoadedProgram(VmProgram.Load(cartridge.Executable), new ResourceStore(cartridge.Resources), config.Name, new StorageSystem(),
            config.Screen.Width, config.Screen.Height);
    }

    private sealed class Tools : IProjectTools
    {
        public string Create(string directory, string name) => ProjectTools.Create(directory, name);

        public (string Path, string Message) Build(string directory) => ProjectTools.Build(directory, coreDirectory: ProjectFixtures.CoreDirectory);

        public string Extract(string cartridgePath, string directory) => ProjectTools.Extract(cartridgePath, directory);

        public bool IsProject(string directory) => File.Exists(Path.Combine(directory, ProjectConfig.FileName));
    }
}

public class ConsoleEnvironmentTests
{
    [Fact]
    public void ConsoleCreatesBuildsAndRunsAProjectThenGetsControlBack()
    {
        using var env = new EnvironmentDriver();
        Assert.Equal("console", env.Active.Name);
        Assert.True(env.Active.IsSystem);

        env.Type("new Game");
        Assert.True(env.Workspace.Exists("/Game/ztx16.project.json"));

        env.Type("cd Game");
        env.Type("build");
        Assert.True(env.Workspace.Exists("/Game/bin/Game.ztx"));

        env.Type("run");
        Assert.False(env.Active.IsSystem);                  // the game is active now
        Assert.Equal("Game.ztx", env.Active.Name);
        env.Tick(5);
        Assert.False(env.Active.IsSystem);

        env.Environment.ReturnToShell();                    // F12
        env.Environment.AfterTick();
        Assert.Equal("console", env.Active.Name);

        // The template game exits on Escape: control returns to the Console that ran it.
        env.Type("run");
        AppSession game = env.Active;
        game.Session.Input.Enqueue(InputEvent.KeyChange(Key.Escape, true));
        env.Tick(2);
        Assert.Equal("console", env.Active.Name);
    }

    [Fact]
    public void ScreenCommandSetsTheCartridgeScreenSize()
    {
        using var env = new EnvironmentDriver();
        env.Type("new Game");
        env.Type("cd Game");
        env.Type("screen 100x100");                          // not a multiple of 8: refused
        Assert.Equal(384, ProjectConfig.Parse(env.Workspace.ReadText("/Game/ztx16.project.json")!).Screen.Width);

        env.Type("screen 320x184");
        ScreenConfig screen = ProjectConfig.Parse(env.Workspace.ReadText("/Game/ztx16.project.json")!).Screen;
        Assert.Equal((320, 184), (screen.Width, screen.Height));

        env.Type("run");
        Assert.Equal("Game.ztx", env.Active.Name);
        Assert.Equal(320, env.Active.Session.Graphics.ScreenWidth);
        Assert.Equal(184, env.Active.Session.Graphics.Layers[0].Height);

        env.Environment.ReturnToShell();
        env.Environment.AfterTick();
        Assert.Equal(384, env.Active.Session.Graphics.ScreenWidth);   // the system apps stay 384×256
    }

    [Fact]
    public void FileCommandsAndScripts()
    {
        using var env = new EnvironmentDriver();
        env.Type("md tools");
        env.Type("cd tools");
        env.Workspace.WriteText("/tools/setup.zcmd", "# make a layout\nmd /out\nmd /out/a\ncopy /out/a /out/b\nren /out/b /out/c\n");
        env.Type("do setup.zcmd");
        Assert.True(env.Workspace.IsDirectory("/out/a"));
        Assert.True(env.Workspace.IsDirectory("/out/c"));
        Assert.False(env.Workspace.Exists("/out/b"));

        env.Type("rd /out");                               // not empty: refused
        Assert.True(env.Workspace.Exists("/out"));
        env.Type("rd /out /s");
        Assert.False(env.Workspace.Exists("/out"));

        env.Type("dir");
        env.Type("type setup.zcmd");
        env.Type("edit setup.zcmd");                       // opens the code editor
        Assert.Equal("code", env.Active.Name);
        env.Press(Key.Escape);                             // back to the Console
        Assert.Equal("console", env.Active.Name);
        env.Type("nonsense command");
        Assert.Equal("console", env.Active.Name);
        env.Tick(10);
    }

    [Fact]
    public void AFailingCartridgeReturnsToTheConsole()
    {
        using var env = new EnvironmentDriver();
        env.Type("new Crash");
        env.Workspace.WriteText("/Crash/code/Game.cs", """
            using ZTX16;
            public sealed class Game : ICartridge
            {
                private int zero;
                public void Initialize() { }
                public void Tick() { Graphics.SetPixel(0, 0, 0, 1 / zero); }
                public void Render() { }
            }
            """);
        env.Type("run Crash");                              // the game fails on its first tick (inside Type)
        env.Tick(3);
        Assert.Equal("console", env.Active.Name);           // back, with the message printed by the Console
        Assert.True(env.Active.IsSystem);
    }

    [Fact]
    public void ConsoleExitEndsTheEnvironment()
    {
        using var env = new EnvironmentDriver();
        env.Type("exit");
        Assert.Null(env.Environment.Active);
    }
}

public class CodeEditorTests
{
    private static EnvironmentDriver StartWithProject()
    {
        var env = new EnvironmentDriver();
        env.Type("new Game");
        env.Type("edit /Game/code/Game.cs");
        Assert.Equal("code", env.Active.Name);
        return env;
    }

    private static int Pixel(EnvironmentDriver env, int x, int y) => env.Active.Session.Graphics.Layers[0].GetPixel(x, y);

    [Fact]
    public void TheFontButtonSwitchesBetweenStandardAndBigCode()
    {
        using EnvironmentDriver env = StartWithProject();
        env.Tick();
        Assert.NotEqual(31, Pixel(env, 24, 200));      // standard: the line-number gutter is 16 px wide

        env.Click(230, 250);                            // FONT, the last toolbar button
        env.Tick();
        Assert.Equal(31, Pixel(env, 24, 200));         // big: a wider gutter for the 8 px digits
        Assert.Contains("bigFont=1", env.Workspace.ReadText("/.settings"));   // shared through the settings file

        env.Click(230, 250);
        env.Tick();
        Assert.NotEqual(31, Pixel(env, 24, 200));
        Assert.Contains("bigFont=0", env.Workspace.ReadText("/.settings"));
    }

    [Fact]
    public void TheScrollBarScrollsWithoutMovingTheCursor()
    {
        using EnvironmentDriver env = StartWithProject();
        string original = env.Workspace.ReadText("/Game/code/Game.cs")!;
        env.Click(381, 40);                             // the vertical bar, low down: scrolls to the end
        env.Tick();
        env.Text("// top");                             // the cursor is still on the first line
        env.Press(Key.S, ctrl: true);
        Assert.StartsWith("// top" + original.Split((char)10)[0].TrimEnd((char)13), env.Workspace.ReadText("/Game/code/Game.cs"));
    }

    [Fact]
    public void SettingsAreReadWrittenAndClicked()
    {
        EnvironmentSettings parsed = EnvironmentSettings.Parse("screen=512x288\norder=console,help,code,graphics,sound,font,level,project,settings\nbigFont=1\ndefaultProject=/Mine\n");
        Assert.Equal(512, parsed.ScreenWidth);
        Assert.Equal(288, parsed.ScreenHeight);
        Assert.Equal("console", parsed.AppOnKey(1));
        Assert.True(parsed.BigFont);
        Assert.Equal("/Mine", parsed.DefaultProject);
        Assert.Equal(384, EnvironmentSettings.Parse("screen=400x300\norder=help\n").ScreenWidth);   // not offered: defaults
        Assert.Equal(EnvironmentSettings.DefaultOrder, EnvironmentSettings.Parse("order=help\n").Order);
        Assert.Equal("ai", parsed.AppOnKey(10));                              // an order saved before the AI app gets it at the end

        // The editors run at the settings' screen size; a choice waits for APPLY, which resizes them at once.
        using var env = new EnvironmentDriver("screen=480x320\n");
        Assert.Equal(480, env.Active.Session.Graphics.ScreenWidth);
        Assert.True(env.Environment.SwitchTo("settings"));
        env.Environment.AfterTick();
        env.Tick(2);
        int top = 320 - 11 - 14;
        env.Click(240, top - 10);                       // "16:9 512x288"
        env.Tick();
        Assert.DoesNotContain("screen=512x288", env.Workspace.ReadText(EnvironmentSettings.Path));
        env.Click(480 - 50 + 5, 8);                     // CANCEL
        env.Tick();
        env.Click(240, top - 10);
        env.Tick();
        env.Click(480 - 98 + 5, 8);                     // APPLY
        env.Tick();
        Assert.Contains("screen=512x288", env.Workspace.ReadText(EnvironmentSettings.Path));
        Assert.Equal(512, env.Active.Session.Graphics.ScreenWidth);
        Assert.Equal(288, env.Active.Session.Graphics.ScreenHeight);
        env.Tick(2);                                    // it keeps running at the new size

        env.Environment.SwitchTo("console");
        env.Environment.AfterTick();
        Assert.Equal(512, env.Active.Session.Graphics.ScreenWidth);
        env.Type("new Small");
        Assert.Contains("\"width\": 512", env.Workspace.ReadText("/Small/ztx16.project.json"));
        Assert.Contains("\"height\": 288", env.Workspace.ReadText("/Small/ztx16.project.json"));
    }

    [Fact]
    public void TheSystemSettingsSetTheTicksPerSecondOfTheTools()
    {
        Assert.Equal(120, EnvironmentSettings.Parse("tps=120\n").Tps);
        Assert.Equal(60, EnvironmentSettings.Parse("tps=77\n").Tps);          // not offered: the default

        using var env = new EnvironmentDriver("tps=30\n");
        Assert.Equal(30, env.Active.Session.Machine.TickRate);                // the tools start at the setting
        Assert.True(env.Environment.SwitchTo("settings"));
        env.Environment.AfterTick();
        env.Tick(2);
        int tpsTop = 256 - 11 - 14 - 42 - 120 - 28;
        env.Click(10 + (5 * 27) + 2, tpsTop - 9);       // 120
        env.Tick();
        Assert.Equal(30, env.Active.Session.Machine.TickRate);                // waits for APPLY
        env.Click(384 - 98 + 5, 8);                     // APPLY
        env.Tick();
        Assert.Contains("tps=120", env.Workspace.ReadText(EnvironmentSettings.Path));
        Assert.Equal(120, env.Active.Session.Machine.TickRate);
        env.Environment.SwitchTo("console");
        env.Environment.AfterTick();
        Assert.Equal(120, env.Active.Session.Machine.TickRate);
    }

    [Fact]
    public void TheSplashDrawsTheLogoAndEnds()
    {
        var splash = new SplashScreen(384, 256);
        var argb = new uint[384 * 256];
        Assert.True(splash.Render(argb, 0));
        Assert.All(argb, p => Assert.Equal(0xFF000000u, p));                  // black before the band starts
        Assert.True(splash.Render(argb, 2.6));
        Assert.Contains(0xFF009B48u, argb);                                    // green, yellow, red and white
        Assert.Contains(0xFFFFDD00u, argb);
        Assert.Contains(0xFFE30A2Au, argb);
        Assert.Contains(0xFFF8F6F0u, argb);
        Assert.False(splash.Render(argb, SplashScreen.Duration));
        var wide = new uint[512 * 288];
        new SplashScreen(512, 288).Render(wide, 2.6);
        Assert.True(wide.Count(p => p == 0xFFF8F6F0u) > argb.Count(p => p == 0xFFF8F6F0u));    // bigger on a bigger screen
    }

    [Fact]
    public void TheIconIsThe16OverTheStripesOnARoundedSquare()
    {
        foreach (int size in new[] { 16, 64, 256 })
        {
            uint[] icon = SplashScreen.Icon(size);
            Assert.Equal(0u, icon[0]);                                         // transparent corners
            Assert.Equal(0u, icon[(size * size) - 1]);
            Assert.Equal(0xFF000000u, icon[(size / 10 * size) + (size / 2)]);  // the black square
        }

        uint[] big = SplashScreen.Icon(256);
        Assert.Contains(0xFFF8F6F0u, big);                                     // the white 16
        Assert.Contains(0xFF009B48u, big);                                     // the three stripes
        Assert.Contains(0xFFFFDD00u, big);
        Assert.Contains(0xFFE30A2Au, big);
    }

    [Fact]
    public void CancelDropsPendingSettings()
    {
        using var env = new EnvironmentDriver();
        Assert.True(env.Environment.SwitchTo("settings"));
        env.Environment.AfterTick();
        env.Tick(2);
        int top = 256 - 11 - 14;
        env.Click(10 + (3 * 76) + 2, top - 10);         // "16:9 512x288"
        env.Tick();
        env.Click(384 - 50 + 5, 8);                     // CANCEL
        env.Tick();
        env.Click(384 - 98 + 5, 8);                     // APPLY: nothing pending
        env.Tick();
        Assert.Equal(384, env.Active.Session.Graphics.ScreenWidth);
        Assert.DoesNotContain("screen=512x288", env.Workspace.ReadText(EnvironmentSettings.Path) ?? "");
    }

    [Fact]
    public void TheAppBarHasOneButtonPerFunctionKey()
    {
        string[] order = EnvironmentSettings.DefaultOrder;
        Assert.Equal(10, order.Length);
        Assert.Equal("help", ZTX16.Platform.Authoring.AppBar.HitTest(order, 5, 5));
        (int x, int w) = ZTX16.Platform.Authoring.AppBar.Button(order, 8);
        Assert.Equal("settings", ZTX16.Platform.Authoring.AppBar.HitTest(order, x + 1, 5));
        (x, w) =ZTX16.Platform.Authoring.AppBar.Button(order, 9);
        Assert.Equal("ai", ZTX16.Platform.Authoring.AppBar.HitTest(order, x + 1, 5));
        Assert.True(x + w < ZTX16.Platform.Authoring.AppBar.NewWindowButton(384).X);    // all ten and the + fit the narrowest editor screen
        Assert.Null(ZTX16.Platform.Authoring.AppBar.HitTest(order, 5, ZTX16.Platform.Authoring.AppBar.Height));
        var argb = new uint[384 * ZTX16.Platform.Authoring.AppBar.Height];
        ZTX16.Platform.Authoring.AppBar.Draw(argb, 384, order, "code", n => true, -1, -1);
        Assert.NotEqual(argb[0], argb[(6 * 384) + ZTX16.Platform.Authoring.AppBar.Button(order, 2).X + 1]);

        // The "+" at the right end opens another window; it does not overlap the app buttons.
        (int nx, int nw) = ZTX16.Platform.Authoring.AppBar.NewWindowButton(384);
        Assert.True(nx > x + w);
        Assert.True(ZTX16.Platform.Authoring.AppBar.IsNewWindow(384, nx + 1, 5));
        Assert.Null(ZTX16.Platform.Authoring.AppBar.HitTest(order, nx + 1, 5));
        Assert.NotEqual(argb[0], argb[(6 * 384) + nx + 1]);
    }

    [Fact]
    public void StartProjectMakesAProjectInTheCurrentFolderAndCdRootGoesBack()
    {
        using var env = new EnvironmentDriver();
        env.Type("md games");
        env.Type("cd games");
        env.Type("startproject \"My Game\"");
        string config = env.Workspace.ReadText("/games/My_Game/ztx16.project.json")!;
        Assert.Contains("\"name\": \"My Game\"", config);
        Assert.Contains("\"tps\": 60", config);
        Assert.True(env.Workspace.Exists("/games/My_Game/instruments/piano.instrument"));     // the standard assets
        Assert.Equal("/games/My_Game", env.Environment.CurrentProject);

        env.Type("cd root");
        env.Type("md here");
        Assert.True(env.Workspace.IsDirectory("/here"));            // the root again
        env.Type("startproject \"Second\"");
        Assert.Equal("/Second", env.Environment.CurrentProject);
        env.Type("cd games/My_Game/code");                            // inside a project: it becomes the current one
        Assert.Equal("/games/My_Game", env.Environment.CurrentProject);
    }

    [Fact]
    public void ProjectSettingsChangeTicksPerSecondAndMoveAFolder()
    {
        using var env = new EnvironmentDriver();
        env.Type("startproject \"Fresh\"");
        Assert.True(env.Environment.SwitchTo("project"));
        env.Environment.AfterTick();
        env.Tick(2);
        int sizes = 256 - 11 - 14 - 16 - 16;
        env.Click(320, sizes - 10);                    // TICKS PER SECOND: 30
        env.Tick();
        int folders = sizes - 52;
        env.Click(60, folders - 13 - 22 + 3);            // the "tilemaps" folder field
        env.Tick();
        for (int i = 0; i < 8; i++)
        {
            env.Press(Key.Backspace);
        }

        env.Text("art");
        env.Press(Key.Enter);
        Assert.Contains("\"tps\": 60", env.Workspace.ReadText("/Fresh/ztx16.project.json"));    // nothing before APPLY
        env.Click(384 - 98 + 5, 8);                    // APPLY
        env.Tick();
        string config = env.Workspace.ReadText("/Fresh/ztx16.project.json")!;
        Assert.Contains("\"tps\": 30", config);
        Assert.Contains("\"tilemaps\": \"art\"", config);
        Assert.True(env.Workspace.Exists("/Fresh/art/big.png"));      // the folder moved with it
        Assert.False(env.Workspace.Exists("/Fresh/tilemaps"));
    }

    [Fact]
    public void TheConsoleOpensAnotherWindow()
    {
        using var env = new EnvironmentDriver();
        env.Type("window");                             // no host support: it says so
        int opened = 0;
        env.Environment.NewWindow = () => { opened++; return true; };
        env.Type("window");
        Assert.Equal(1, opened);
    }

    [Fact]
    public void HelpSwitchesFontAndWrap()
    {
        using var env = new EnvironmentDriver();
        env.Environment.SwitchTo("help");
        env.Environment.AfterTick();
        env.Tick(2);
        env.Click(100, 250);                            // FONT
        env.Click(150, 250);                            // WRAP
        env.Tick();
        byte[] view = env.Active.Session.Storage.Read("session", "view")!;
        Assert.Equal(1, view[0]);                       // big font
        Assert.Equal(0, view[1]);                       // no word wrap
    }

    [Fact]
    public void TypesSavesAndCopies()
    {
        using EnvironmentDriver env = StartWithProject();
        string original = env.Workspace.ReadText("/Game/code/Game.cs")!;

        env.Text("// written in ZTX16");
        env.Press(Key.Enter);
        env.Press(Key.S, ctrl: true);
        string saved = env.Workspace.ReadText("/Game/code/Game.cs")!;
        Assert.Equal("// written in ZTX16\n" + original.Replace("\r", ""), saved);

        env.Press(Key.A, ctrl: true);
        env.Press(Key.C, ctrl: true);
        Assert.Equal(saved, env.Environment.Clipboard.GetText());

        // Undo removes the typing (two steps: the line break and the text).
        env.Press(Key.Z, ctrl: true);
        env.Press(Key.Z, ctrl: true);
        env.Press(Key.S, ctrl: true);
        Assert.Equal(original.Replace("\r", ""), env.Workspace.ReadText("/Game/code/Game.cs"));
    }

    [Fact]
    public void CompileErrorsOpenTheLog()
    {
        using EnvironmentDriver env = StartWithProject();
        Assert.Equal(0, Pixel(env, 250, 30));              // no log panel yet
        env.Press(Key.A, ctrl: true);
        env.Text("public sealed class Game : ZTX16.ICartridge { void Broken( }");
        env.Press(Key.B, ctrl: true);                      // compile (saves first)
        Assert.Contains("Broken(", env.Workspace.ReadText("/Game/code/Game.cs"));
        Assert.Equal(1, Pixel(env, 250, 30));              // the log panel is shown
        Assert.Equal(7, Pixel(env, 13, 240));              // line number 1 in the gutter is red: the error is there
    }

    [Fact]
    public void SwitchingFilesAsksToSaveUnsavedChanges()
    {
        using EnvironmentDriver env = StartWithProject();
        env.Workspace.WriteText("/Game/code/Other.cs", "// other");
        string original = env.Workspace.ReadText("/Game/code/Game.cs")!;

        // N: the change is discarded and the other file opens.
        env.Text("// change one");
        env.Press(Key.Escape);                             // to the Console (the editor keeps its state)
        env.Type("edit /Game/code/Other.cs");
        Assert.Equal("code", env.Active.Name);
        Assert.Equal(20, Pixel(env, 100, 108));            // "Save this file?" dialog
        env.Text("n");
        Assert.Equal(original, env.Workspace.ReadText("/Game/code/Game.cs"));
        Assert.NotEqual(20, Pixel(env, 100, 108));

        // Esc cancels: still on Other.cs with its change.
        env.Text("// change two");
        env.Press(Key.Escape);
        env.Type("edit /Game/code/Game.cs");
        Assert.Equal(20, Pixel(env, 100, 108));
        env.Press(Key.Escape);
        Assert.Equal("// other", env.Workspace.ReadText("/Game/code/Other.cs"));

        // Y: saved, then switched.
        env.Press(Key.Escape);
        env.Type("edit /Game/code/Game.cs");
        env.Text("y");
        Assert.Equal("// change two// other", env.Workspace.ReadText("/Game/code/Other.cs"));
    }

    [Fact]
    public void RunStartsTheGameAndReturnsToTheEditor()
    {
        using EnvironmentDriver env = StartWithProject();
        env.Press(Key.F5, ctrl: true);                      // compile and run
        Assert.False(env.Active.IsSystem);
        env.Active.Session.Input.Enqueue(Platform.Input.InputEvent.KeyChange(Key.Escape, true));
        env.Tick(2);
        Assert.Equal("code", env.Active.Name);             // the game's launcher
    }

    [Fact]
    public void SaveAsAndNew()
    {
        using EnvironmentDriver env = StartWithProject();
        env.Press(Key.N, ctrl: true);                      // new, nothing to save
        env.Text("// fresh file");
        env.Press(Key.S, ctrl: true);                      // untitled: asks for a name
        for (int i = 0; i < 40; i++)
        {
            env.Press(Key.Backspace);
        }

        env.Text("/Game/code/Fresh.cs");
        env.Press(Key.Enter);
        Assert.Equal("// fresh file", env.Workspace.ReadText("/Game/code/Fresh.cs"));
    }
}

public class AppSwitchingTests
{
    [Fact]
    public void F1AndF2SwitchBetweenConsoleAndEditorAndStopAGame()
    {
        using var env = new EnvironmentDriver();
        env.Type("new Game");
        Assert.True(env.Environment.SwitchTo("code"));      // F2
        env.Environment.AfterTick();
        Assert.Equal("code", env.Active.Name);

        env.Environment.SwitchTo("console");                // F1
        env.Environment.AfterTick();
        Assert.Equal("console", env.Active.Name);

        env.Type("run Game");
        Assert.False(env.Active.IsSystem);
        env.Environment.SwitchTo("code");                   // F2 from a running game stops it
        env.Environment.AfterTick();
        Assert.Equal("code", env.Active.Name);
        Assert.False(env.Environment.SwitchTo("nonexistent"));
    }

    [Fact]
    public void EditorOpensTheDefaultProjectAndRemembersTheLastFile()
    {
        using var env = new EnvironmentDriver();
        env.Type("new HelloWorld");
        env.Workspace.WriteText("/HelloWorld/code/Extra.cs", "// extra");
        env.Workspace.CreateDirectory("/PlatformerDemo/code");
        env.Workspace.WriteText("/PlatformerDemo/code/Game.cs", "// demo");
        env.Environment.SwitchTo("code");
        env.Environment.AfterTick();
        env.Tick();

        // It opened the default project's /PlatformerDemo/code/Game.cs: typing and saving changes that file.
        env.Text("// hi");
        env.Press(Key.S, ctrl: true);
        Assert.StartsWith("// hi", env.Workspace.ReadText("/PlatformerDemo/code/Game.cs"));

        env.Press(Key.Escape);
        env.Type("edit /HelloWorld/code/Extra.cs");
        Assert.Equal("code", env.Active.Name);
        AppSession editor = env.Active;
        Assert.Equal("/HelloWorld/code/Extra.cs", LastFile(editor));   // the next session reopens it
    }

    private static string LastFile(AppSession editor)
    {
        byte[] data = editor.Session.Storage.Read("session", "last-file")!;
        int length = BitConverter.ToInt32(data, 0);
        return System.Text.Encoding.Unicode.GetString(data, 4, length * 2);
    }
}

public class LiveCodeTests
{
    private static EnvironmentDriver Start()
    {
        var env = new EnvironmentDriver();
        env.Type("new Game");
        env.Type("edit /Game/code/Game.cs");
        return env;
    }

    private static int Pixel(EnvironmentDriver env, int x, int y) => env.Active.Session.Graphics.Layers[0].GetPixel(x, y);

    // The completion popup draws a frame (colour 20) somewhere in the editor area.
    private static bool PopupVisible(EnvironmentDriver env)
    {
        // The selected row: a long run of the selection colour (26) inside the editor area.
        for (int y = 12; y < 240; y++)
        {
            int run = 0;
            for (int x = 18; x < 256; x++)
            {
                run = Pixel(env, x, y) == 26 ? run + 1 : 0;
                if (run > 100)
                {
                    return true;
                }
            }
        }

        return false;
    }
    private static string Line(EnvironmentDriver env, int index) =>
        env.Workspace.ReadText("/Game/code/Game.cs")!.Replace("\r", "").Split('\n')[index];

    [Fact]
    public void ErrorsAreMarkedWhileTypingWithoutCompiling()
    {
        using EnvironmentDriver env = Start();
        env.Text("x");                                     // "xusing ZTX16;" is not C#
        Assert.True(env.TickUntil(() => Pixel(env, 13, 240) == 7), "line 1 should turn red");
        env.Press(Key.Backspace);
        Assert.True(env.TickUntil(() => Pixel(env, 13, 240) != 7), "the error should go away");
    }

    [Fact]
    public void NamesAreColouredByWhatTheyAre()
    {
        using EnvironmentDriver env = Start();
        // Line 14 is "        Graphics.UsePalette(...)": the G of Graphics, lexically plain (4), becomes a type (17).
        Assert.Equal(4, Pixel(env, 51, 149));
        Assert.True(env.TickUntil(() => Pixel(env, 51, 149) == 17), "Graphics should be coloured as a type");
    }

    [Fact]
    public void CompletionAfterADotFiltersAndInserts()
    {
        using EnvironmentDriver env = Start();
        env.Press(Key.Down);                                // line 2 (empty)
        env.Text("Graphics.");
        env.Text("FillR");                                 // Graphics has Fill and FillRect
        Assert.True(env.TickUntil(() => PopupVisible(env)), "the completion popup should open");
        env.Press(Key.Tab);                                 // Tab accepts the selected proposal
        env.Press(Key.S, ctrl: true);
        Assert.Equal("Graphics.FillRect", Line(env, 1));
    }

    [Fact]
    public void CompletionOfANameInScope()
    {
        using EnvironmentDriver env = Start();
        env.Press(Key.Down);
        env.Text("Inp");
        Assert.True(env.TickUntil(() => PopupVisible(env)), "the completion popup should open");
        env.Press(Key.Tab);                                 // Tab accepts too
        env.Press(Key.S, ctrl: true);
        Assert.Equal("Input", Line(env, 1));
    }
}

public class CompletionAndBracketTests
{
    private static EnvironmentDriver Start()
    {
        var env = new EnvironmentDriver();
        env.Type("new Game");
        env.Type("edit /Game/code/Game.cs");
        return env;
    }

    private static int Pixel(EnvironmentDriver env, int x, int y) => env.Active.Session.Graphics.Layers[0].GetPixel(x, y);

    // The popup's selected row: a long run of the selection colour (26) in the editor area; returns its y or -1.
    private static int PopupRow(EnvironmentDriver env)
    {
        for (int y = 12; y < 240; y++)
        {
            int run = 0;
            for (int x = 18; x < 256; x++)
            {
                run = Pixel(env, x, y) == 26 ? run + 1 : 0;
                if (run > 100)
                {
                    return y;
                }
            }
        }

        return -1;
    }

    private static string Line(EnvironmentDriver env, int index)
    {
        env.Press(Key.S, ctrl: true);
        return env.Workspace.ReadText("/Game/code/Game.cs")!.Replace("\r", "").Split('\n')[index];
    }

    [Fact]
    public void PopupOpensFromTheFirstCharacter()
    {
        using EnvironmentDriver env = Start();
        env.Press(Key.Down);
        env.Text("I");
        Assert.True(env.TickUntil(() => PopupRow(env) >= 0), "one character opens the popup");
    }

    [Fact]
    public void CompletionStillWorksAfterEnterClosedThePopup()
    {
        // Regression: Enter used to switch the automatic popup off until a space or symbol was typed.
        using EnvironmentDriver env = Start();

        // Inside Initialize: the end of line 15 ("        Graphics.Fill(0, 18);"), then a new line.
        for (int i = 0; i < 14; i++)
        {
            env.Press(Key.Down);
        }

        env.Press(Key.End);
        env.Press(Key.Enter);
        env.Text("Inp");
        Assert.True(env.TickUntil(() => PopupRow(env) >= 0));
        env.Press(Key.Enter);                               // inserts "Input" and closes the popup
        Assert.Equal(-1, PopupRow(env));
        env.Press(Key.Enter);                               // a new line
        env.Text("Gra");
        Assert.True(env.TickUntil(() => PopupRow(env) >= 0), "the next word must open the popup again");
        env.Press(Key.Enter);
        Assert.Equal("Input", Line(env, 15).Trim());
        Assert.Equal("Graphics", Line(env, 16).Trim());
    }

    [Fact]
    public void FindNextWithCtrlF3AndPreviousWithCtrlShiftF3()
    {
        using EnvironmentDriver env = Start();
        env.Press(Key.F, ctrl: true);
        env.Text("Graphics");
        env.Press(Key.Enter);                               // first: line 14 "Graphics.UsePalette"
        env.Press(Key.F3, ctrl: true);                      // next: line 15 "Graphics.Fill"
        env.Press(Key.F3, ctrl: true, shift: true);         // previous: back to line 14
        env.Press(Key.Escape);                              // close the find bar; the match stays selected
        env.Text("X");                                      // replaces the selected match
        Assert.Equal("        X.UsePalette(\"default\");", Line(env, 13));
        Assert.Equal("        Graphics.Fill(0, 18);", Line(env, 14));
    }

    [Fact]
    public void EnterInsertsTheProposalLikeTab()
    {
        using EnvironmentDriver env = Start();
        env.Press(Key.Down);
        env.Text("Inp");
        Assert.True(env.TickUntil(() => PopupRow(env) >= 0));
        env.Press(Key.Enter);
        Assert.Equal(-1, PopupRow(env));
        Assert.Equal("Input", Line(env, 1));                // inserted, no new line
        Assert.StartsWith("///", Line(env, 2));

        env.Press(Key.Enter);                               // without a popup Enter starts a new line
        Assert.Equal("", Line(env, 2).Trim());
    }

    [Fact]
    public void ClickingAProposalInsertsIt()
    {
        using EnvironmentDriver env = Start();
        env.Press(Key.Down);
        env.Text("Graphics.");
        env.Text("Clea");
        Assert.True(env.TickUntil(() => PopupRow(env) >= 0));
        int y = PopupRow(env) + 3;
        var input = env.Active.Session.Input;
        input.Enqueue(Platform.Input.InputEvent.MouseMoved(80, y));
        input.Enqueue(Platform.Input.InputEvent.MouseButtonChange(MouseButton.Left, true));
        env.Tick();
        input.Enqueue(Platform.Input.InputEvent.MouseButtonChange(MouseButton.Left, false));
        env.Tick();
        Assert.Equal("Graphics.Clear", Line(env, 1));
    }

    [Fact]
    public void BracketPairsAreHighlighted()
    {
        using EnvironmentDriver env = Start();
        // Line 12 is "    public void Initialize()": the cursor at its end is right after ')'.
        for (int i = 0; i < 11; i++)
        {
            env.Press(Key.Down);
        }

        env.Press(Key.End);
        int y = 245 - (12 * 7);                             // row 11 (0-based)
        int open = 18 + (26 * 4) + 1, close = 18 + (27 * 4) + 1;   // the bottom pixel row of a cell is background
        Assert.Equal(27, Pixel(env, open, y));
        Assert.Equal(27, Pixel(env, close, y));

        env.Press(Key.Home);                                // away from brackets: no highlight
        Assert.NotEqual(27, Pixel(env, open, y));
    }

    [Fact]
    public void BracketsInStringsDoNotCount()
    {
        using EnvironmentDriver env = Start();
        env.Press(Key.Down);
        env.Text("f(\")\");");                              // f(")");  — the ')' inside the string is not the partner
        env.Press(Key.Home);
        env.Press(Key.Right);                               // cursor before '(' at column 1
        int y = 245 - (2 * 7);
        Assert.Equal(27, Pixel(env, 18 + (1 * 4) + 3, y)); // '('
        Assert.Equal(27, Pixel(env, 18 + (5 * 4) + 3, y)); // the real ')' at column 5
        Assert.NotEqual(27, Pixel(env, 18 + (3 * 4) + 3, y));
    }
}

public class HelpAndFunctionKeyTests
{
    private static int Pixel(EnvironmentDriver env, int x, int y) => env.Active.Session.Graphics.Layers[0].GetPixel(x, y);

    // True if any pixel of a colour appears in a rectangle.
    private static bool Shows(EnvironmentDriver env, int color, int x0, int y0, int x1, int y1)
    {
        for (int y = y0; y < y1; y++)
        {
            for (int x = x0; x < x1; x++)
            {
                if (Pixel(env, x, y) == color)
                {
                    return true;
                }
            }
        }

        return false;
    }

    [Fact]
    public void HelpShowsTheReferenceAndSearches()
    {
        using var env = new EnvironmentDriver();
        Assert.True(env.Environment.SwitchTo("help"));     // F1
        env.Environment.AfterTick();
        env.Tick(2);
        Assert.Equal("help", env.Active.Name);
        Assert.True(Shows(env, 15, 80, 230, 256, 245), "the selected type's title is shown");

        env.Text("fillrect");                               // only Graphics has FillRect
        env.Tick();
        Assert.True(Shows(env, 17, 80, 200, 256, 245), "the matching member signature is shown");
        env.Text("zzzz");                                   // nothing matches
        env.Tick();
        Assert.True(Shows(env, 3, 80, 220, 256, 245), "a 'nothing matches' note");
        env.Press(Key.Escape);                              // clears the search
        env.Press(Key.Escape);                              // back to the Console
        Assert.Equal("console", env.Active.Name);
    }

    [Fact]
    public void MissingAppsSendTheUserToTheConsoleWithANote()
    {
        using var env = new EnvironmentDriver();
        env.Environment.SwitchTo("code");
        env.Environment.AfterTick();
        Assert.False(env.Environment.SwitchTo("nothing"));  // not installed
        env.Environment.Notify("The nothing app is not installed yet.");
        env.Environment.AfterTick();
        Assert.Equal("console", env.Active.Name);
    }
}

public class ApiReferenceTests
{
    [Fact]
    public void ReferenceListsSdkAndCoreWithSummaries()
    {
        string text = ZTX16.Toolchain.ApiReference.Generate(ProjectFixtures.CoreDirectory);
        Assert.Contains("T\tZTX16.Graphics\tstatic class\tGraphics: layers, display layers and the palette.", text);
        Assert.Contains("M\tvoid Clear(int layer)\tClears a Graphics Layer to ColorIndex 0.", text);
        Assert.Contains("T\tZTX16.DeterministicRandom\tclass\t", text);             // core library
        Assert.Contains("M\tint Next(int min, int max)\t", text);
        Assert.DoesNotContain("Intrinsics", text);                                   // hidden plumbing
    }
}
