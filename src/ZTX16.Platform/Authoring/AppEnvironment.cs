using ZTX16.Platform.Runtime;
using ZTX16.Platform.Storage;

namespace ZTX16.Platform.Authoring;

/// <summary>Project operations the environment needs from the toolchain (implemented by the host).</summary>
public interface IProjectTools
{
    /// <summary>Creates a project in a host directory. Returns a message.</summary>
    string Create(string directory, string name);

    /// <summary>Builds the project in a host directory into a cartridge file. Returns its host path and a message.</summary>
    (string Path, string Message) Build(string directory);

    /// <summary>Extracts a cartridge file into a host directory. Returns a message.</summary>
    string Extract(string cartridgePath, string directory);

    /// <summary>True if the host directory holds a project.</summary>
    bool IsProject(string directory);
}

/// <summary>The host clipboard (text), offered to system apps only.</summary>
public interface IClipboard
{
    /// <summary>The clipboard text ("" if none).</summary>
    string GetText();

    /// <summary>Replaces the clipboard text.</summary>
    void SetText(string text);
}

/// <summary>The host's file dialogs, for importing and exporting files outside the workspace (system apps only).</summary>
public interface IHostDialogs
{
    /// <summary>Shows an "open" dialog; <paramref name="done"/> receives the chosen host path, or null if cancelled (any thread).</summary>
    void Open(string[] extensions, Action<string?> done);

    /// <summary>Shows a "save" dialog; <paramref name="done"/> receives the chosen host path, or null if cancelled (any thread).</summary>
    void Save(string defaultName, string[] extensions, Action<string?> done);
}

/// <summary>A clipboard kept in memory (tests, hosts without one).</summary>
public sealed class MemoryClipboard : IClipboard
{
    private string _text = string.Empty;

    /// <inheritdoc />
    public string GetText() => _text;

    /// <inheritdoc />
    public void SetText(string text) => _text = text;
}

/// <summary>A program ready to run: its code, resources, window title and storage.</summary>
/// <param name="Program">The program.</param>
/// <param name="Resources">Its resources.</param>
/// <param name="Title">The window title.</param>
/// <param name="Storage">Its persistent storage.</param>
/// <param name="ScreenWidth">Screen width in pixels (the cartridge config's screen size).</param>
/// <param name="ScreenHeight">Screen height in pixels.</param>
/// <param name="Tps">Ticks per second (the cartridge config's <c>tps</c>).</param>
public sealed record LoadedProgram(IRuntimeProgram Program, ResourceStore Resources, string Title, StorageSystem Storage,
    int ScreenWidth = ZTX16.Platform.Graphics.GraphicsSystem.DefaultScreenWidth, int ScreenHeight = ZTX16.Platform.Graphics.GraphicsSystem.DefaultScreenHeight, int Tps = 60);

/// <summary>One running application of the environment.</summary>
public sealed class AppSession
{
    internal AppSession(string name, bool system, RuntimeSession session, string title, AppSession? launcher)
    {
        Name = name;
        IsSystem = system;
        Session = session;
        Title = title;
        Launcher = launcher;
    }

    /// <summary>App name (system apps) or cartridge file name.</summary>
    public string Name { get; }

    /// <summary>True for a system app (Console, editors), which holds the authoring capabilities.</summary>
    public bool IsSystem { get; }

    /// <summary>The runtime session.</summary>
    public RuntimeSession Session { get; }

    /// <summary>Window title.</summary>
    public string Title { get; }

    /// <summary>The app that launched this one; it becomes active again when this one ends.</summary>
    public AppSession? Launcher { get; internal set; }

    /// <summary>Pending open request (an argument such as a file path), consumed by <c>apps.request</c>.</summary>
    internal string Request { get; set; } = string.Empty;

    /// <summary>Pending messages from the environment (for example why a cartridge stopped), consumed by <c>apps.message</c>.</summary>
    internal Queue<string> Messages { get; } = new();

    /// <summary>How many times the app has become the active one (read by <c>apps.activations</c>).</summary>
    internal int Activations { get; set; }
}

/// <summary>
/// The ZTX16 environment: the system apps (Console and editors) as persistent sessions plus at most one
/// running user cartridge. Exactly one app is active — it receives input, ticks, renders and is heard; the
/// others keep their state, untouched, until they are switched to again.
/// </summary>
/// <remarks>
/// Switching is requested during a tick and happens after it (<see cref="AfterTick"/>), so a tick always runs
/// to completion in one app. System apps receive the authoring capabilities (<see cref="Workspace"/>, project
/// tools, app switching); user cartridges never do.
/// </remarks>
public sealed class AppEnvironment
{
    /// <summary>The app the environment starts with and returns to.</summary>
    public const string ShellApp = "console";

    private readonly Dictionary<string, AppSession> _system = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<string, LoadedProgram> _loadSystemApp;
    private readonly Func<string, LoadedProgram> _loadCartridge;
    private readonly int _sampleRate;

    // The alternative keyboard layout of the system apps (one switch for all of them), set by an editor.
    private readonly Input.KeyboardLayout _layout = new();

    /// <summary>The alternative keyboard layout the system apps share.</summary>
    internal Input.KeyboardLayout Layout => _layout;

    /// <summary>The app whose palette every system app uses (the Graphics editor's palette is the one being edited).</summary>
    public const string PaletteApp = "graphics";

    private Graphics.Palette? _palette;

    /// <summary>The palette the system apps share: the Graphics editor's, once it has run (null before).</summary>
    public Graphics.Palette? SharedPalette => _palette;
    private AppSession? _user;
    private AppSession? _next;

    /// <summary>Creates the environment.</summary>
    /// <param name="workspace">The authoring storage.</param>
    /// <param name="tools">Project build tools.</param>
    /// <param name="systemApps">Names of the available system apps.</param>
    /// <param name="loadSystemApp">Loads a system app by name.</param>
    /// <param name="loadCartridge">Loads a cartridge file by host path.</param>
    /// <param name="sampleRate">Audio output rate for new sessions.</param>
    public AppEnvironment(Workspace workspace, IProjectTools tools, IReadOnlyList<string> systemApps,
        Func<string, LoadedProgram> loadSystemApp, Func<string, LoadedProgram> loadCartridge, int sampleRate)
    {
        Workspace = workspace;
        Tools = tools;
        SystemApps = systemApps;
        _loadSystemApp = loadSystemApp;
        _loadCartridge = loadCartridge;
        _sampleRate = sampleRate;
        Settings = EnvironmentSettings.Load(workspace);
        EditorWidth = Settings.ScreenWidth;
        EditorHeight = Settings.ScreenHeight;
        CurrentProject = Settings.DefaultProject;
    }

    /// <summary>
    /// The current project (a workspace path): the project opened at start, then the one the Console went into or
    /// created last. The project settings app (F8) edits it.
    /// </summary>
    public string CurrentProject { get; set; }

    /// <summary>The authoring storage.</summary>
    public Workspace Workspace { get; }

    /// <summary>The environment settings (F8); <see cref="ReloadSettings"/> rereads them.</summary>
    public EnvironmentSettings Settings { get; private set; }

    /// <summary>Screen width of the system apps (the settings' screen size, applied by <see cref="ApplySettings"/>).</summary>
    public int EditorWidth { get; private set; }

    /// <summary>Screen height of the system apps.</summary>
    public int EditorHeight { get; private set; }

    /// <summary>Rereads the settings file (after the Settings app saved it).</summary>
    public void ReloadSettings() => Settings = EnvironmentSettings.Load(Workspace);

    /// <summary>
    /// Rereads the settings file and applies it at once: a new screen size resizes every running system app
    /// (their layers are cleared; the apps draw their next frame at the new size).
    /// </summary>
    public void ApplySettings()
    {
        ReloadSettings();
        foreach (AppSession app in _system.Values)
        {
            app.Session.Machine.TickRate = Settings.Tps;    // the host scheduler follows the active app's rate
        }

        if (Settings.ScreenWidth == EditorWidth && Settings.ScreenHeight == EditorHeight)
        {
            return;
        }

        EditorWidth = Settings.ScreenWidth;
        EditorHeight = Settings.ScreenHeight;
        foreach (AppSession app in _system.Values)
        {
            app.Session.Graphics.ResizeScreen(EditorWidth, EditorHeight);
        }
    }

    /// <summary>
    /// Gives a new project the screen size of the settings (when it differs from the default 384×256): the
    /// <c>screen</c> entry of its <c>ztx16.project.json</c> in host directory <paramref name="directory"/>.
    /// </summary>
    public void ApplyProjectScreen(string directory)
    {
        string file = System.IO.Path.Combine(directory, ZTX16.Cartridge.ProjectConfig.FileName);
        if (!File.Exists(file) || (Settings.ScreenWidth == ZTX16.Cartridge.ScreenConfig.DefaultWidth && Settings.ScreenHeight == ZTX16.Cartridge.ScreenConfig.DefaultHeight))
        {
            return;
        }

        if (System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file)) is System.Text.Json.Nodes.JsonObject json)
        {
            json["screen"] = new System.Text.Json.Nodes.JsonObject { ["width"] = Settings.ScreenWidth, ["height"] = Settings.ScreenHeight };
            File.WriteAllText(file, json.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
    }

    /// <summary>Project build tools.</summary>
    public IProjectTools Tools { get; }

    /// <summary>Names of the available system apps.</summary>
    public IReadOnlyList<string> SystemApps { get; }

    /// <summary>Opens another ZTX16 window on the same workspace (true if it started), or null if the host cannot.</summary>
    public Func<bool>? NewWindow { get; set; }

    /// <summary>File dialogs for import and export, or null if the host has none.</summary>
    public IHostDialogs? Dialogs { get; set; }

    /// <summary>Live code analysis for the code editor, or null if the host has none.</summary>
    public ICodeAnalysis? CodeAnalysis { get; set; }

    /// <summary>The chat assistant of the AI app (F10), or null if the host has none.</summary>
    public IAssistant? Assistant { get; set; }

    /// <summary>The microphone for recording samples, or null if the host has none.</summary>
    public IMicrophone? Microphone { get; set; }

    /// <summary>The clipboard system apps read and write (in memory unless the host provides its own).</summary>
    public IClipboard Clipboard { get; set; } = new MemoryClipboard();

    /// <summary>The active app, or null once the environment has ended.</summary>
    public AppSession? Active { get; private set; }

    /// <summary>Raised when a system app fails (its message), before it is closed.</summary>
    public event Action<AppSession, string>? AppFailed;

    /// <summary>Starts the shell app.</summary>
    /// <exception cref="InvalidOperationException">The shell app is not available.</exception>
    public void Start()
    {
        if (!SystemApps.Contains(ShellApp, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"The '{ShellApp}' system app is missing.");
        }

        Active = StartSystem(ShellApp, null);
    }

    /// <summary>Requests a switch to a system app (started if needed), passing it an open request. False if no such app.</summary>
    public bool Launch(AppSession from, string app, string request)
    {
        if (!SystemApps.Contains(app, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        AppSession target = _system.TryGetValue(app, out AppSession? running) ? running : StartSystem(app, from);
        if (target != from && target.Launcher is null && !target.Name.Equals(ShellApp, StringComparison.OrdinalIgnoreCase))
        {
            target.Launcher = from;
        }

        target.Request = request;
        _next = target;
        return true;
    }

    /// <summary>Requests running a cartridge file; it replaces any running user cartridge. Returns an error or "".</summary>
    public string Run(AppSession from, string cartridgePath)
    {
        LoadedProgram loaded;
        try
        {
            loaded = _loadCartridge(cartridgePath);
        }
        catch (Exception e) when (e is IOException or ArgumentException or InvalidDataException or InvalidOperationException
            or ZTX16.VM.ExecutableFormatException or ZTX16.VM.VerificationException or ZTX16.VM.LinkException
            or ZTX16.Cartridge.CartridgeFormatException or ZTX16.Cartridge.ProjectException)
        {
            return e.Message;
        }

        CloseUser();
        var session = new RuntimeSession(loaded.Program, _sampleRate, loaded.Resources, loaded.Storage, loaded.ScreenWidth, loaded.ScreenHeight, loaded.Tps);
        var app = new AppSession(Path.GetFileName(cartridgePath), false, session, loaded.Title, from);
        if (session.Input.Layout.Layout is null)
        {
            session.Input.Layout = _layout;           // a cartridge without its own layout keeps the editors' one
        }

        try
        {
            session.Initialize();
        }
        catch (Exception e) when (e is ZTX16.VM.VmTrapException or ZTX16.VM.LinkException)
        {
            return $"the cartridge failed while starting: {e.Message}";
        }

        _user = app;
        _next = app;
        return string.Empty;
    }

    /// <summary>Switches to the shell and tells it why (for example a system app that is not installed yet).</summary>
    public void Notify(string message)
    {
        SwitchTo(ShellApp);
        Shell?.Messages.Enqueue(message);
    }

    /// <summary>Requests returning from <paramref name="app"/> to the app that launched it (or the shell).</summary>
    public void Back(AppSession app) => _next = app.Launcher ?? Shell ?? app;

    /// <summary>Host shortcut: return to the shell; a running user cartridge is stopped.</summary>
    public void ReturnToShell() => SwitchTo(ShellApp);

    /// <summary>
    /// Host shortcut (F1 Console, F2 code editor): switch to a system app, starting it if needed. A running user
    /// cartridge is stopped. False if there is no such app.
    /// </summary>
    public bool SwitchTo(string app)
    {
        ReloadSettings();
        if (!SystemApps.Contains(app, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        if (Active is not null && !Active.IsSystem)
        {
            CloseUser();
        }

        _next = _system.TryGetValue(app, out AppSession? running) ? running : StartSystem(app, Shell);
        return true;
    }

    /// <summary>
    /// Handles what the tick requested: apps that asked to exit are closed (closing the shell ends the
    /// environment) and a requested switch happens. Returns false when the environment has ended.
    /// </summary>
    public bool AfterTick()
    {
        AppSession? active = Active;
        if (active is not null && active.Session.ShouldExit)
        {
            Close(active);
            if (active.Name.Equals(ShellApp, StringComparison.OrdinalIgnoreCase) && active.IsSystem)
            {
                Active = null;
                return false;
            }

            _next ??= active.Launcher is { } launcher && IsOpen(launcher) ? launcher : Shell;
        }

        if (_next is not null)
        {
            if (Active is not null && Active != _next)
            {
                Active.Session.Input.EnqueueReleaseAll();
            }

            if (Active != _next)
            {
                _next.Activations++;
            }

            Active = _next;
            _next = null;
        }

        SharePalette();

        return Active is not null;
    }

    /// <summary>
    /// Handles an unhandled failure of the active app: a user cartridge is closed and its launcher told why;
    /// a failing system app is closed (the shell's failure ends the environment). Returns false when the
    /// environment has ended.
    /// </summary>
    public bool Fail(string message)
    {
        AppSession? failed = Active;
        if (failed is null)
        {
            return false;
        }

        if (failed.IsSystem)
        {
            AppFailed?.Invoke(failed, message);
            _system.Remove(failed.Name);
            if (failed.Name.Equals(ShellApp, StringComparison.OrdinalIgnoreCase))
            {
                Active = null;
                return false;
            }
        }
        else
        {
            _user = null;
        }

        AppSession back = failed.Launcher is { } launcher && IsOpen(launcher) ? launcher : Shell!;
        back.Messages.Enqueue($"{failed.Name} stopped: {message}");
        Active = back;
        _next = null;
        return true;
    }

    /// <summary>Controlled shutdown of every app.</summary>
    public void Shutdown()
    {
        CloseUser();
        foreach (AppSession app in _system.Values.ToList())
        {
            Close(app);
        }

        Active = null;
    }

    // The Graphics editor's palette goes to the other system apps (a user cartridge keeps its own).
    private void SharePalette()
    {
        if (_system.TryGetValue(PaletteApp, out AppSession? graphics))
        {
            _palette ??= new Graphics.Palette();
            _palette.CopyFrom(graphics.Session.Graphics.Palette);
        }

        if (_palette is not null && Active is { IsSystem: true } active && active != graphics)
        {
            active.Session.Graphics.SetPalette(_palette);
        }
    }

    private AppSession? Shell => _system.GetValueOrDefault(ShellApp);

    private bool IsOpen(AppSession app) => app == _user || _system.ContainsValue(app);

    private AppSession StartSystem(string name, AppSession? launcher)
    {
        LoadedProgram loaded = _loadSystemApp(name);
        var session = new RuntimeSession(loaded.Program, _sampleRate, loaded.Resources, loaded.Storage, EditorWidth, EditorHeight, Settings.Tps);
        var app = new AppSession(name.ToLowerInvariant(), true, session, loaded.Title, launcher);
        session.Authoring = new AuthoringContext(this, app);
        session.Input.Layout = _layout;
        _system[app.Name] = app;
        session.Initialize();
        return app;
    }

    private void CloseUser()
    {
        if (_user is not null)
        {
            Close(_user);
        }
    }

    private void Close(AppSession app)
    {
        app.Session.Deinitialize();
        if (app == _user)
        {
            _user = null;
        }
        else
        {
            _system.Remove(app.Name);
        }

        if (_next == app)
        {
            _next = null;
        }
    }
}

/// <summary>The authoring capabilities of one system app session: the environment and the app itself.</summary>
public sealed class AuthoringContext
{
    internal AuthoringContext(AppEnvironment environment, AppSession app)
    {
        Environment = environment;
        App = app;
    }

    /// <summary>The environment.</summary>
    public AppEnvironment Environment { get; }

    /// <summary>The app these capabilities belong to.</summary>
    public AppSession App { get; }

    /// <summary>Output of the last project build (summary or errors).</summary>
    internal string LastOutput { get; set; } = string.Empty;

    /// <summary>State of the last file dialog: -1 none, 0 open, 1 chosen, 2 cancelled; and the chosen host path.</summary>
    internal volatile int DialogState = -1;

    internal volatile string? DialogPath;

    /// <summary>Last image operation error, and the size of the last imported image.</summary>
    internal string ImageError { get; set; } = string.Empty;

    /// <summary>Tilemap name of the last asset loaded with <c>assets.load</c>.</summary>
    internal string AssetTilemap { get; set; } = string.Empty;

    /// <summary>The last asset error.</summary>
    internal string AssetError { get; set; } = string.Empty;

    /// <summary>The microphone recording so far (44.1 kHz mono), and whether it is running.</summary>
    internal List<float> Recording { get; } = new();

    internal bool MicrophoneOn { get; set; }

    /// <summary>Text and error of the last sound operation.</summary>
    internal string SoundText { get; set; } = string.Empty;

    internal string SoundError { get; set; } = string.Empty;

    /// <summary>Tilemap name and error of the last font operation.</summary>
    internal string FontTilemap { get; set; } = string.Empty;

    internal string FontError { get; set; } = string.Empty;

    internal string LevelStrings { get; set; } = string.Empty;

    internal string LevelError { get; set; } = string.Empty;

    internal int ImportWidth { get; set; }

    internal int ImportHeight { get; set; }

    /// <summary>Running live analysis, and the last finished one.</summary>
    internal Task<CodeAnalysisInfo>? AnalysisTask { get; set; }

    internal CodeAnalysisInfo? Analysis { get; set; }

    /// <summary>Running completion request, and the last finished one.</summary>
    internal Task<CodeCompletionInfo>? CompletionTask { get; set; }

    internal CodeCompletionInfo? Completion { get; set; }

    /// <summary>Virtual path of the last built cartridge.</summary>
    internal string LastCartridge { get; set; } = string.Empty;
}

/// <summary>A microphone the sound editor records samples from (host side; system apps only).</summary>
public interface IMicrophone
{
    /// <summary>Starts recording at 44.1 kHz mono. False if there is no microphone or it cannot be opened.</summary>
    bool Start();

    /// <summary>The samples recorded since the last call (−1..1).</summary>
    float[] Drain();

    /// <summary>Stops recording.</summary>
    void Stop();
}
