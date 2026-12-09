using System.Diagnostics;
using SDL;
using ZTX16.Platform.Graphics;
using ZTX16.Platform.Authoring;
using ZTX16.Platform.Runtime;
using static SDL.SDL3;

namespace ZTX16.Host;

/// <summary>
/// Reference host: owns the SDL3 window, presentation, audio device and event pump,
/// and drives a <see cref="RuntimeSession"/> with the fixed 60 Hz loop.
/// </summary>
/// <remarks>
/// Presentation uses SDL's renderer on its OpenGL driver: the composed 256×256 frame is
/// uploaded to a streaming texture and shown with integer logical-presentation scaling
/// and nearest sampling, which also produces the letterbox borders.
/// Host hotkeys (not forwarded to the session): F11 toggles fullscreen, F10 cycles the
/// window scale.
/// </remarks>
internal sealed unsafe class SdlHost : IDisposable
{
    private int _width = GraphicsSystem.DefaultScreenWidth;
    private int _height = GraphicsSystem.DefaultScreenHeight;
    private const int AudioSampleRate = 48000;

    private byte[] _frame = new byte[GraphicsSystem.DefaultScreenWidth * GraphicsSystem.DefaultScreenHeight];
    private uint[] _argb = new uint[GraphicsSystem.DefaultScreenWidth * GraphicsSystem.DefaultScreenHeight];

    private SDL_Window* _window;

    // The ticks-per-second counter (Ctrl+F1).
    private bool _showTps;
    private int _ticksCounted;
    private int _tps;
    private long _countStart = Stopwatch.GetTimestamp();
    // Stopwatch ticks spent this second running the machine, making the frame (layers to pixels) and showing it
    // (upload to the video card and present); then their average per tick over the last second.
    private long _vmTime, _frameTime, _showTime;
    private double _vmMs, _frameMs, _showMs;
    private string _gpu = "";            // what really draws for OpenGL (e.g. "llvmpipe" means no video card)
    private SDL_Renderer* _renderer;
    private SDL_Texture* _texture;
    private SdlAudioOutput? _audio;
    private SdlInputTranslator? _input;
    private int _scale;
    private bool _fullscreen;
    private bool _minimized;
    private readonly string _title;

    // The system mouse arrow, drawn by the host over the display (the OS cursor is hidden above it).
    private int _cursorX = -1, _cursorY = -1;       // render coordinates, top-left origin
    private bool _mouseInWindow;
    private bool _osCursorHidden;

    public SdlHost(HostOptions options, string title = "ZTX16")
    {
        _scale = options.Scale;
        _fullscreen = options.Fullscreen;
        _title = title;
    }

    public const int SampleRate = AudioSampleRate;

    private ZTX16.Platform.Authoring.AppEnvironment? _environment;

    /// <summary>
    /// Runs the ZTX16 environment (Console and editors, plus cartridges they start) until the Console exits or
    /// the window closes. F12 returns to the Console.
    /// </summary>
    public int RunEnvironment(ZTX16.Platform.Authoring.AppEnvironment environment, string? edit = null)
    {
        CreateWindowAndRenderer();
        _environment = environment;
        environment.Clipboard = new SdlClipboard();
        environment.CodeAnalysis = new HostCodeAnalysis();
        environment.Dialogs = new SdlFileDialogs(_window);
        environment.Microphone = new SdlMicrophone();
        environment.AppFailed += (app, message) => Console.Error.WriteLine($"ZTX16: {app.Name} failed: {message}");
        environment.Start();
        // The environment opens in the code editor (it reopens the last file, or the Hello World project);
        // F1 switches to the Console, F2 back to the editor.
        if (environment.Active is { } shell && environment.SystemApps.Contains("code"))
        {
            string editor = edit is not null && (edit.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || edit.EndsWith(".pal", StringComparison.OrdinalIgnoreCase))
                && environment.SystemApps.Contains("graphics") ? "graphics" : "code";
            environment.Launch(shell, editor, edit ?? string.Empty);
            environment.AfterTick();
        }

        ZTX16.Platform.Authoring.AppSession? bound = null;
        var warned = new HashSet<RuntimeSession>();
        var clock = Stopwatch.StartNew();
        var scheduler = new TickScheduler(Stopwatch.Frequency);
        while (environment.Active is { } active)
        {
            if (active != bound)
            {
                // App switch: input, audio and the window title follow the active app.
                if (_input is null)
                {
                    _input = new SdlInputTranslator(active.Session.Input);
                    _audio = new SdlAudioOutput(active.Session.Audio);
                }
                else
                {
                    _input.Retarget(active.Session.Input);
                    _audio!.Engine = active.Session.Audio;
                }

                if (warned.Add(active.Session))
                {
                    string name = active.Name;
                    active.Session.Machine.Warned += message => Console.Error.WriteLine($"ZTX16: {name}: warning: {message}");
                }

                SDL_SetWindowTitle(_window, active.Title);
                bound = active;
            }

            if (!PumpEvents(active.Session))
            {
                break;
            }

            if (environment.Active != active)
            {
                continue;   // F12 switched apps while events were handled
            }

            if (_minimized)
            {
                SDL_Delay(10);
                continue;
            }

            long now = clock.ElapsedTicks;
            if (!scheduler.IsTickDue(now))
            {
                TimeSpan wait = scheduler.ToTimeSpan(scheduler.TimeUntilNextTick(now));
                SDL_DelayPrecise((ulong)(wait.Ticks * 100));
                continue;
            }

            scheduler.TickStarted(now);
            active.Session.Machine.SuspendRequested = false;
            try
            {
                long started = Stopwatch.GetTimestamp();
                active.Session.RunTick(scheduler.ToTimeSpan(now));
                _vmTime += Stopwatch.GetTimestamp() - started;
            }
            catch (Exception e) when (e is ZTX16.VM.VmTrapException or ZTX16.VM.LinkException)
            {
                if (!environment.Fail(e.Message))
                {
                    break;
                }

                continue;
            }

            Present(active.Session.Graphics, active.Session.Input);
            if (!environment.AfterTick())
            {
                break;
            }
        }

        environment.Shutdown();
        return 0;
    }

    /// <summary>Runs <paramref name="program"/> until it exits or the window closes. Returns the process exit code.</summary>
    public int Run(IRuntimeProgram program, ResourceStore? resources = null, ZTX16.Platform.Storage.StorageSystem? storage = null,
        int screenWidth = GraphicsSystem.DefaultScreenWidth, int screenHeight = GraphicsSystem.DefaultScreenHeight)
    {
        UseScreen(screenWidth, screenHeight);
        CreateWindowAndRenderer();

        var session = new RuntimeSession(program, AudioSampleRate, resources, storage, screenWidth, screenHeight);
        session.Machine.Warned += message => Console.Error.WriteLine($"ZTX16: warning: {message}");
        _input = new SdlInputTranslator(session.Input);
        _input.SetDisplayHeight(_height);
        _audio = new SdlAudioOutput(session.Audio);

        var clock = Stopwatch.StartNew();
        var scheduler = new TickScheduler(Stopwatch.Frequency);

        // An unhandled exception leaves this method without Deinitialize; the host's
        // Dispose then performs emergency cleanup, as the lifecycle contract requires.
        session.Initialize();
        while (PumpEvents(session) && !session.ShouldExit)
        {
            // The MVP runtime does not honor cartridge suspend requests.
            session.Machine.SuspendRequested = false;

            if (_minimized)
            {
                // Runtime-controlled suspend: no ticks while minimized. The scheduler's
                // no-catch-up rule makes the session continue from the next tick.
                SDL_Delay(10);
                continue;
            }

            long now = clock.ElapsedTicks;
            if (scheduler.IsTickDue(now))
            {
                scheduler.TickStarted(now);
                long started = Stopwatch.GetTimestamp();
                session.RunTick(scheduler.ToTimeSpan(now));
                _vmTime += Stopwatch.GetTimestamp() - started;
                Present(session.Graphics, session.Input);
            }
            else
            {
                TimeSpan wait = scheduler.ToTimeSpan(scheduler.TimeUntilNextTick(now));
                SDL_DelayPrecise((ulong)(wait.Ticks * 100));
            }
        }

        session.Deinitialize();
        return 0;
    }

    public void Dispose()
    {
        _audio?.Dispose();
        _input?.Dispose();
        if (_texture != null)
        {
            SDL_DestroyTexture(_texture);
        }

        if (_renderer != null)
        {
            SDL_DestroyRenderer(_renderer);
        }

        if (_window != null)
        {
            SDL_DestroyWindow(_window);
        }

        SDL_Quit();
    }

    private void CreateWindowAndRenderer()
    {
        if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO | SDL_InitFlags.SDL_INIT_AUDIO | SDL_InitFlags.SDL_INIT_GAMEPAD))
        {
            throw new InvalidOperationException($"SDL_Init failed: {SDL_GetError()}");
        }

        _window = SDL_CreateWindow(_title, _width * _scale, _height * _scale, SDL_WindowFlags.SDL_WINDOW_RESIZABLE);
        if (_window == null)
        {
            throw new InvalidOperationException($"SDL_CreateWindow failed: {SDL_GetError()}");
        }

        // OpenGL first; old graphics cards (or drivers) without it get SDL's best other renderer, and at last
        // drawing without the graphics card ("software"): slower, but it always works.
        // ZTX16_RENDERER picks another SDL renderer to try first (e.g. "software", "opengles2", "vulkan").
        string wanted = Environment.GetEnvironmentVariable("ZTX16_RENDERER") is { Length: > 0 } chosen ? chosen : "opengl";
        _renderer = SDL_CreateRenderer(_window, wanted);
        if (_renderer == null)
        {
            string openGlError = SDL_GetError() ?? "";
            _renderer = SDL_CreateRenderer(_window, (string?)null);
            if (_renderer == null)
            {
                _renderer = SDL_CreateRenderer(_window, "software");
            }

            if (_renderer == null)
            {
                throw new InvalidOperationException($"No way to draw the window. OpenGL: {openGlError}. Software: {SDL_GetError()}");
            }

            Console.Error.WriteLine($"ZTX16: \"{wanted}\" is not available ({openGlError}); drawing with \"{SDL_GetRendererName(_renderer)}\" instead.");
        }

        SDL_SetRenderLogicalPresentation(_renderer, _width, _height, SDL_RendererLogicalPresentation.SDL_LOGICAL_PRESENTATION_INTEGER_SCALE);
        _gpu = OpenGlRendererName();
        Console.Error.WriteLine($"ZTX16: video \"{SDL_GetCurrentVideoDriver()}\", drawing with \"{SDL_GetRendererName(_renderer)}\"{(_gpu.Length > 0 ? $" on \"{_gpu}\"" : "")}.");

        // Text input events (Input.GetText) for typing; key events keep flowing as well.
        SDL_StartTextInput(_window);

        CreateTexture();

        if (_fullscreen)
        {
            SDL_SetWindowFullscreen(_window, true);
        }
    }

    // For an OpenGL renderer, the driver's own name (glGetString(GL_RENDERER)); "" for other renderers.
    private string OpenGlRendererName()
    {
        string? name = SDL_GetRendererName(_renderer);
        if (name == null || !name.StartsWith("opengl", StringComparison.Ordinal))
        {
            return "";
        }

        var getString = (delegate* unmanaged<uint, byte*>)SDL_GL_GetProcAddress("glGetString");
        if (getString == null)
        {
            return "";
        }

        const uint GlRenderer = 0x1F01;
        byte* text = getString(GlRenderer);
        return text == null ? "" : System.Runtime.InteropServices.Marshal.PtrToStringUTF8((IntPtr)text) ?? "";
    }

    private void CreateTexture()
    {
        _texture = SDL_CreateTexture(_renderer, SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888, SDL_TextureAccess.SDL_TEXTUREACCESS_STREAMING, _width, _height);
        if (_texture == null)
        {
            throw new InvalidOperationException($"SDL_CreateTexture failed: {SDL_GetError()}");
        }

        SDL_SetTextureScaleMode(_texture, SDL_ScaleMode.SDL_SCALEMODE_NEAREST);
    }

    // Adapts the presentation to the active session's screen size (cartridges choose theirs; the system apps are
    // 256×256): texture, logical size, mouse mapping, and the window when it is not fullscreen.
    private void UseScreen(int width, int height)
    {
        if (width == _width && height == _height)
        {
            return;
        }

        _width = width;
        _height = height;
        _frame = new byte[width * height];
        _argb = new uint[width * height];
        _input?.SetDisplayHeight(height);
        if (_renderer == null)
        {
            return;
        }

        SDL_DestroyTexture(_texture);
        CreateTexture();
        SDL_SetRenderLogicalPresentation(_renderer, width, height, SDL_RendererLogicalPresentation.SDL_LOGICAL_PRESENTATION_INTEGER_SCALE);
        if (!_fullscreen)
        {
            int scale = Math.Max(1, Math.Min(_scale, 1024 / Math.Max(width, height)));
            SDL_SetWindowSize(_window, width * scale, height * scale);
        }
    }

    private void Present(GraphicsSystem graphics, ZTX16.Platform.Input.InputSystem input)
    {
        long started = Stopwatch.GetTimestamp();
        UseScreen(graphics.ScreenWidth, graphics.ScreenHeight);
        graphics.Compose(_frame);
        graphics.ConvertToArgb(_frame, _argb);
        bool overDisplay = _mouseInWindow && _cursorX >= 0 && _cursorY >= 0 && _cursorX < _width && _cursorY < _height;
        if (overDisplay != _osCursorHidden)
        {
            // Over the display the host arrow replaces the OS cursor; on the letterbox borders the OS one shows.
            _osCursorHidden = overDisplay;
            if (overDisplay)
            {
                SDL_HideCursor();
            }
            else
            {
                SDL_ShowCursor();
            }
        }

        if (overDisplay && input.CursorVisible)
        {
            MouseCursor.Draw(_argb, _width, _height, _cursorX, _cursorY);
        }

        long framed = Stopwatch.GetTimestamp();
        _frameTime += framed - started;
        fixed (uint* pixels = _argb)
        {
            SDL_UpdateTexture(_texture, null, (IntPtr)pixels, _width * sizeof(uint));
        }

        SDL_SetRenderDrawColor(_renderer, 0, 0, 0, 255);
        SDL_RenderClear(_renderer);
        SDL_RenderTexture(_renderer, _texture, null, null);
        CountTicks();
        SDL_RenderPresent(_renderer);
        _showTime += Stopwatch.GetTimestamp() - framed;
    }

    // Counts the ticks shown each second; with Ctrl+F1 the count is drawn in the top left corner, over the screen.
    private void CountTicks()
    {
        _ticksCounted++;
        long now = Stopwatch.GetTimestamp();
        if (now - _countStart >= Stopwatch.Frequency)
        {
            _tps = (int)Math.Round(_ticksCounted * (double)Stopwatch.Frequency / (now - _countStart));
            double msPerTick = 1000.0 / Stopwatch.Frequency / Math.Max(1, _ticksCounted);
            _vmMs = _vmTime * msPerTick;
            _frameMs = _frameTime * msPerTick;
            _showMs = _showTime * msPerTick;
            _ticksCounted = 0;
            _vmTime = 0;
            _frameTime = 0;
            _showTime = 0;
            _countStart = now;
        }

        if (!_showTps)
        {
            return;
        }

        // Ticks per second, then where a tick's time goes (60 TPS leaves 16.7 ms): running the machine (VM), making
        // the frame from the layers (FRAME), uploading and showing it (SHOW); then how it is drawn.
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        string[] lines =
        {
            _tps + " TPS",
            "VM    " + _vmMs.ToString("0.0", invariant) + " MS",
            "FRAME " + _frameMs.ToString("0.0", invariant) + " MS",
            "SHOW  " + _showMs.ToString("0.0", invariant) + " MS",
            (SDL_GetRendererName(_renderer) ?? "?").ToUpperInvariant(),
            _gpu.Length > 40 ? _gpu[..40].ToUpperInvariant() : _gpu.ToUpperInvariant(),
        };
        int width = 0;
        foreach (string line in lines)
        {
            width = Math.Max(width, line.Length);
        }

        var back = new SDL_FRect { x = 0, y = 0, w = (width * 8) + 4, h = (lines.Length * 10) + 2 };
        SDL_SetRenderDrawColor(_renderer, 0, 0, 0, 255);
        SDL_RenderFillRect(_renderer, &back);
        SDL_SetRenderDrawColor(_renderer, 255, 230, 0, 255);
        for (int i = 0; i < lines.Length; i++)
        {
            SDL_RenderDebugText(_renderer, 2, 2 + (i * 10), lines[i]);
        }
    }

    /// <summary>Drains host events. Returns false when the host should shut down.</summary>
    private bool PumpEvents(RuntimeSession session)
    {
        SDL_Event e;
        while (SDL_PollEvent(&e))
        {
            switch (e.Type)
            {
                case SDL_EventType.SDL_EVENT_QUIT:
                    return false;

                case SDL_EventType.SDL_EVENT_WINDOW_MINIMIZED:
                    _minimized = true;
                    break;

                case SDL_EventType.SDL_EVENT_WINDOW_RESTORED:
                    _minimized = false;
                    break;

                case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST:
                    session.Input.EnqueueReleaseAll();
                    break;

                case SDL_EventType.SDL_EVENT_KEY_DOWN when HandleHostHotkey(e.key.scancode):
                    break;

                case SDL_EventType.SDL_EVENT_WINDOW_MOUSE_ENTER:
                    _mouseInWindow = true;
                    break;

                case SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE:
                    _mouseInWindow = false;
                    break;

                case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN:
                case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP:
                    // Window pixels → logical 256×256 render coordinates (top-left origin).
                    SDL_ConvertEventToRenderCoordinates(_renderer, &e);
                    if (e.Type == SDL_EventType.SDL_EVENT_MOUSE_MOTION)
                    {
                        _mouseInWindow = true;
                        _cursorX = (int)MathF.Floor(e.motion.x);
                        _cursorY = (int)MathF.Floor(e.motion.y);
                    }

                    _input!.Translate(e);
                    break;

                default:
                    _input!.Translate(e);
                    break;
            }
        }

        return true;
    }

    // Switches to a system app; one that is not installed yet sends the user to the Console with a note.
    private bool SwitchApp(string app, string description)
    {
        if (!_environment!.SwitchTo(app))
        {
            _environment.Notify("The " + description + " is not installed yet.");
        }

        _environment.AfterTick();
        return true;
    }

    private bool HandleHostHotkey(SDL_Scancode scancode)
    {
        switch (scancode)
        {
            case SDL_Scancode.SDL_SCANCODE_F11:
                _fullscreen = !_fullscreen;
                SDL_SetWindowFullscreen(_window, _fullscreen);
                return true;

            // Function keys switch between the environment's apps (also out of a running cartridge):
            // F1 help, F2 Console, F3 code editor, F4 graphics editor, F5 sound editor, F6 font editor.
            // Ctrl+F1 shows or hides the ticks-per-second counter.
            case SDL_Scancode.SDL_SCANCODE_F1 when (SDL_GetModState() & SDL_Keymod.SDL_KMOD_CTRL) != 0:
                _showTps = !_showTps;
                return true;
            case SDL_Scancode.SDL_SCANCODE_F1 when _environment is not null:
                return SwitchApp("help", "help (API reference)");
            case SDL_Scancode.SDL_SCANCODE_F2 when _environment is not null:
            case SDL_Scancode.SDL_SCANCODE_F12 when _environment is not null:
                return SwitchApp(AppEnvironment.ShellApp, "Console");
            case SDL_Scancode.SDL_SCANCODE_F3 when _environment is not null:
                return SwitchApp("code", "code editor");
            case SDL_Scancode.SDL_SCANCODE_F4 when _environment is not null:
                return SwitchApp("graphics", "graphics editor");
            case SDL_Scancode.SDL_SCANCODE_F5 when _environment is not null:
                return SwitchApp("sound", "sound editor");
            case SDL_Scancode.SDL_SCANCODE_F6 when _environment is not null:
                return SwitchApp("font", "font editor");

            case SDL_Scancode.SDL_SCANCODE_F10 when !_fullscreen:
                _scale = _scale >= 4 ? 1 : _scale + 1;
                SDL_SetWindowSize(_window, _width * _scale, _height * _scale);
                return true;

            default:
                return false;
        }
    }
}
