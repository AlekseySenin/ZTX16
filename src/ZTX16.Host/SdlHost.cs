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
/// window scale (Ctrl+F10 in the environment, where F10 opens the AI app).
/// </remarks>
internal sealed unsafe class SdlHost : IDisposable
{
    private int _width = GraphicsSystem.DefaultScreenWidth;
    private int _height = GraphicsSystem.DefaultScreenHeight;
    private const int AudioSampleRate = 48000;

    private byte[] _frame = new byte[GraphicsSystem.DefaultScreenWidth * GraphicsSystem.DefaultScreenHeight];
    private uint[] _argb = new uint[GraphicsSystem.DefaultScreenWidth * GraphicsSystem.DefaultScreenHeight];
    private int _bar;                     // height of the app bar above the screen (system apps only), else 0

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
    private string _drawingWith = "";    // the SDL renderer's name, or "direct"
    private const int OverlayColumns = 40, OverlayRows = 6;

    // The direct presentation (no renderer, see PresentDirect) and where it last put the frame in the window.
    private bool _direct;
    private SDL_Surface* _directSurface;
    private int _directSurfaceW, _directSurfaceH, _directScale = 1, _directX, _directY;
    private SDL_Surface* _overlay;       // the Ctrl+F1 counter, drawn by a software renderer of its own
    private SDL_Renderer* _overlayRenderer;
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
        if (!RunSplash(environment.EditorWidth, environment.EditorHeight))
        {
            return 0;       // the window was closed during the splash
        }

        _environment = environment;
        environment.Clipboard = new SdlClipboard();
        environment.CodeAnalysis = new HostCodeAnalysis();
        environment.Dialogs = new SdlFileDialogs(_window);
        environment.Microphone = new SdlMicrophone();
        environment.Assistant = new ClaudeCodeAssistant(ClaudeCodeAssistant.FindExecutable());
        environment.NewWindow = () => HostShell.StartInstance(environment.Workspace.Root);
        environment.AppFailed += (app, message) => Console.Error.WriteLine($"ZTX16: {app.Name} failed: {message}");
        environment.Start();
        // The environment opens in the code editor with the PlatformerDemo project;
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
                scheduler.Rate = active.Session.Machine.TickRate;     // a cartridge may run at its own tps
            }

            if (scheduler.Rate != active.Session.Machine.TickRate)
            {
                scheduler.Rate = active.Session.Machine.TickRate;    // the system settings changed the tps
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

            Present(active.Session.Graphics, active.Session.Input, active);
            if (!environment.AfterTick())
            {
                break;
            }
        }

        environment.Assistant?.Stop();
        environment.Shutdown();
        return 0;
    }

    /// <summary>Runs <paramref name="program"/> until it exits or the window closes. Returns the process exit code.</summary>
    public int Run(IRuntimeProgram program, ResourceStore? resources = null, ZTX16.Platform.Storage.StorageSystem? storage = null,
        int screenWidth = GraphicsSystem.DefaultScreenWidth, int screenHeight = GraphicsSystem.DefaultScreenHeight, int tps = 60)
    {
        UseScreen(screenWidth, screenHeight);
        CreateWindowAndRenderer();

        var session = new RuntimeSession(program, AudioSampleRate, resources, storage, screenWidth, screenHeight, tps);
        session.Machine.Warned += message => Console.Error.WriteLine($"ZTX16: warning: {message}");
        _input = new SdlInputTranslator(session.Input);
        _input.SetDisplayHeight(_height);
        _audio = new SdlAudioOutput(session.Audio);

        var clock = Stopwatch.StartNew();
        var scheduler = new TickScheduler(Stopwatch.Frequency, session.Machine.TickRate);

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

        if (_overlayRenderer != null)
        {
            SDL_DestroyRenderer(_overlayRenderer);
        }

        if (_overlay != null)
        {
            SDL_DestroySurface(_overlay);
        }

        if (_window != null)
        {
            SDL_DestroyWindow(_window);
        }

        SDL_Quit();
    }

    private void CreateWindowAndRenderer()
    {
        // Android: the back button comes to ZTX16 (it toggles the keyboard) instead of closing the app.
        SDL_SetHint("SDL_ANDROID_TRAP_BACK_BUTTON", "1");

        if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO | SDL_InitFlags.SDL_INIT_AUDIO | SDL_InitFlags.SDL_INIT_GAMEPAD))
        {
            throw new InvalidOperationException($"SDL_Init failed: {SDL_GetError()}");
        }

        // The window opens maximized: as large as the screen allows (the picture keeps whole-number scaling inside it).
        _window = SDL_CreateWindow(_title, _width * _scale, _height * _scale, SDL_WindowFlags.SDL_WINDOW_RESIZABLE | SDL_WindowFlags.SDL_WINDOW_MAXIMIZED);
        if (_window == null)
        {
            throw new InvalidOperationException($"SDL_CreateWindow failed: {SDL_GetError()}");
        }

        SetWindowIcon();

        // OpenGL first; old graphics cards (or drivers) without it get SDL's best other renderer, and at last
        // drawing without the graphics card ("software"): slower, but it always works.
        // ZTX16_RENDERER picks another SDL renderer to try first (e.g. "software", "opengles2", "vulkan"), or
        // "direct": no renderer at all (see PresentDirect).
        string? chosen = Environment.GetEnvironmentVariable("ZTX16_RENDERER");
        string wanted = chosen is { Length: > 0 } ? chosen : "opengl";
        if (wanted != "direct")
        {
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

            _gpu = OpenGlRendererName();
        }

        // OpenGL without a graphics card (Mesa's llvmpipe or softpipe draw with the CPU) and SDL's software renderer
        // are slow at scaling the frame up; then ZTX16 scales it into the window by itself, unless a renderer was
        // chosen with ZTX16_RENDERER.
        string rendererName = _renderer == null ? "" : SDL_GetRendererName(_renderer) ?? "";
        bool noGraphicsCard = _gpu.Contains("llvmpipe", StringComparison.OrdinalIgnoreCase)
            || _gpu.Contains("softpipe", StringComparison.OrdinalIgnoreCase) || rendererName == "software";
        if (wanted == "direct" || (chosen is not { Length: > 0 } && noGraphicsCard))
        {
            if (_renderer != null)
            {
                SDL_DestroyRenderer(_renderer);
                _renderer = null;
            }

            // The window surface itself, without SDL putting it on an OpenGL texture.
            SDL_SetHint("SDL_FRAMEBUFFER_ACCELERATION", "0");
            _direct = true;
            _drawingWith = "direct";
        }
        else
        {
            SDL_SetRenderLogicalPresentation(_renderer, _width, _height, SDL_RendererLogicalPresentation.SDL_LOGICAL_PRESENTATION_INTEGER_SCALE);
            CreateTexture();
            _drawingWith = rendererName;
        }

        Console.Error.WriteLine($"ZTX16: video \"{SDL_GetCurrentVideoDriver()}\", drawing with \"{_drawingWith}\"{(_gpu.Length > 0 ? $" (OpenGL on \"{_gpu}\")" : "")}.");
        if (_direct)
        {
            _gpu = "";
        }

        // Text input events (Input.GetText) for typing; key events keep flowing as well. On Android this would open the
        // on-screen keyboard over half the screen: there the back button opens it.
        if (!OperatingSystem.IsAndroid())
        {
            SDL_StartTextInput(_window);
        }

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
    // <paramref name="bar"/> rows of app bar go on top of the screen; the mouse Y flip covers both, so the app sees
    // its own coordinates.
    private void UseScreen(int width, int screenHeight, int bar = 0)
    {
        int height = screenHeight + bar;
        if (width == _width && height == _height && bar == _bar)
        {
            return;
        }

        _width = width;
        _height = height;
        _bar = bar;
        _frame = new byte[width * screenHeight];
        _argb = new uint[width * height];
        _input?.SetDisplayHeight(height);
        if (_window == null)
        {
            return;
        }

        if (_renderer != null)
        {
            SDL_DestroyTexture(_texture);
            CreateTexture();
            SDL_SetRenderLogicalPresentation(_renderer, width, height, SDL_RendererLogicalPresentation.SDL_LOGICAL_PRESENTATION_INTEGER_SCALE);
        }

        if (!_fullscreen && (SDL_GetWindowFlags(_window) & SDL_WindowFlags.SDL_WINDOW_MAXIMIZED) == 0)
        {
            // A maximized window keeps its size when the screen size changes (switching apps, starting a game).
            int scale = Math.Max(1, Math.Min(_scale, 1024 / Math.Max(width, height)));
            SDL_SetWindowSize(_window, width * scale, height * scale);
        }
    }

    private void Present(GraphicsSystem graphics, ZTX16.Platform.Input.InputSystem input, AppSession? active = null)
    {
        long started = Stopwatch.GetTimestamp();
        int bar = active is { IsSystem: true } && _environment is not null ? AppBar.Height : 0;
        UseScreen(graphics.ScreenWidth, graphics.ScreenHeight, bar);
        graphics.Compose(_frame);
        graphics.ConvertToArgb(_frame, _argb.AsSpan(bar * _width, graphics.ScreenWidth * graphics.ScreenHeight));
        if (bar > 0)
        {
            AppEnvironment environment = _environment!;
            AppBar.Draw(_argb, _width, environment.Settings.Order, active!.Name, name => environment.SystemApps.Contains(name), _cursorX, _cursorY);
        }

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
        CountTicks();
        if (_direct)
        {
            PresentDirect();
        }
        else
        {
            fixed (uint* pixels = _argb)
            {
                SDL_UpdateTexture(_texture, null, (IntPtr)pixels, _width * sizeof(uint));
            }

            SDL_SetRenderDrawColor(_renderer, 0, 0, 0, 255);
            SDL_RenderClear(_renderer);
            SDL_RenderTexture(_renderer, _texture, null, null);
            if (_showTps)
            {
                DrawTicks(_renderer);
            }

            SDL_RenderPresent(_renderer);
        }

        _showTime += Stopwatch.GetTimestamp() - framed;
    }

    // The "16" of the logo over its stripes (SplashScreen.Icon) as the window icon; SDL copies the pixels.
    private void SetWindowIcon()
    {
        const int size = 64;
        uint[] icon = SplashScreen.Icon(size);
        fixed (uint* pixels = icon)
        {
            SDL_Surface* surface = SDL_CreateSurfaceFrom(size, size, SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888, (IntPtr)pixels, size * sizeof(uint));
            if (surface != null)
            {
                SDL_SetWindowIcon(_window, surface);
                SDL_DestroySurface(surface);
            }
        }
    }

    // The animated logo at the start of the environment (SplashScreen). A key or a click ends it early. Returns
    // false when the window is closed meanwhile.
    private bool RunSplash(int width, int height)
    {
        var splash = new SplashScreen(width, height);
        UseScreen(width, height);
        var clock = Stopwatch.StartNew();
        while (true)
        {
            SDL_Event e;
            bool skip = false;
            while (SDL_PollEvent(&e))
            {
                if (e.Type == SDL_EventType.SDL_EVENT_QUIT)
                {
                    return false;
                }

                skip |= e.Type is SDL_EventType.SDL_EVENT_KEY_DOWN or SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN;
            }

            if (skip || !splash.Render(_argb, clock.Elapsed.TotalSeconds))
            {
                return true;
            }

            if (_direct)
            {
                PresentDirect();
            }
            else
            {
                fixed (uint* pixels = _argb)
                {
                    SDL_UpdateTexture(_texture, null, (IntPtr)pixels, _width * sizeof(uint));
                }

                SDL_SetRenderDrawColor(_renderer, 0, 0, 0, 255);
                SDL_RenderClear(_renderer);
                SDL_RenderTexture(_renderer, _texture, null, null);
                SDL_RenderPresent(_renderer);
            }

            SDL_Delay(15);
        }
    }

    // Without a renderer: the frame is scaled up by a whole number with plain copies straight into the window's
    // own pixels, centred with black borders. On a computer without a working graphics card this is much faster
    // than OpenGL drawn by the CPU.
    private void PresentDirect()
    {
        SDL_Surface* surface = SDL_GetWindowSurface(_window);
        if (surface == null)
        {
            return;
        }

        int scale = Math.Max(1, Math.Min(surface->w / _width, surface->h / _height));
        int left = Math.Max(0, (surface->w - (_width * scale)) / 2);
        int top = Math.Max(0, (surface->h - (_height * scale)) / 2);
        if (surface != _directSurface || surface->w != _directSurfaceW || surface->h != _directSurfaceH
            || scale != _directScale || left != _directX || top != _directY)
        {
            // A new size or place: paint the borders black once.
            SDL_FillSurfaceRect(surface, null, 0);
            _directSurface = surface;
            _directSurfaceW = surface->w;
            _directSurfaceH = surface->h;
            _directScale = scale;
            _directX = left;
            _directY = top;
        }

        bool fits = surface->w >= _width * scale && surface->h >= _height * scale;
        bool sameLayout = surface->format == SDL_PixelFormat.SDL_PIXELFORMAT_XRGB8888 || surface->format == SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888;
        fixed (uint* source = _argb)
        {
            if (fits && sameLayout && SDL_LockSurface(surface))
            {
                byte* pixels = (byte*)surface->pixels;
                int pitch = surface->pitch;
                long rowBytes = (long)_width * scale * sizeof(uint);
                for (int y = 0; y < _height; y++)
                {
                    uint* from = source + (y * _width);
                    uint* row = (uint*)(pixels + ((long)(top + (y * scale)) * pitch)) + left;
                    if (scale == 1)
                    {
                        Buffer.MemoryCopy(from, row, rowBytes, rowBytes);
                        continue;
                    }

                    uint* to = row;
                    for (int x = 0; x < _width; x++)
                    {
                        uint colour = from[x];
                        for (int k = 0; k < scale; k++)
                        {
                            *to++ = colour;
                        }
                    }

                    for (int k = 1; k < scale; k++)
                    {
                        Buffer.MemoryCopy(row, (byte*)row + ((long)k * pitch), rowBytes, rowBytes);
                    }
                }

                SDL_UnlockSurface(surface);
            }
            else
            {
                // Another pixel format: let SDL convert and scale.
                SDL_Surface* frame = SDL_CreateSurfaceFrom(_width, _height, SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888, (IntPtr)source, _width * sizeof(uint));
                if (frame != null)
                {
                    var target = new SDL_Rect { x = left, y = top, w = _width * scale, h = _height * scale };
                    SDL_BlitSurfaceScaled(frame, null, surface, &target, SDL_ScaleMode.SDL_SCALEMODE_NEAREST);
                    SDL_DestroySurface(frame);
                }
            }
        }

        if (_showTps)
        {
            DrawTicksDirect(surface, left, top, scale);
        }

        SDL_UpdateWindowSurface(_window);
    }

    // The Ctrl+F1 counter without a renderer: drawn on a small surface of its own, then scaled onto the window.
    private void DrawTicksDirect(SDL_Surface* surface, int left, int top, int scale)
    {
        if (_overlay == null)
        {
            _overlay = SDL_CreateSurface((OverlayColumns * 8) + 4, (OverlayRows * 10) + 2, SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888);
            if (_overlay == null)
            {
                return;
            }

            _overlayRenderer = SDL_CreateSoftwareRenderer(_overlay);
            SDL_SetSurfaceBlendMode(_overlay, SDL_BlendMode.SDL_BLENDMODE_BLEND);
        }

        if (_overlayRenderer == null)
        {
            return;
        }

        SDL_SetRenderDrawColor(_overlayRenderer, 0, 0, 0, 0);
        SDL_RenderClear(_overlayRenderer);
        DrawTicks(_overlayRenderer);
        SDL_FlushRenderer(_overlayRenderer);
        var target = new SDL_Rect { x = left, y = top, w = _overlay->w * scale, h = _overlay->h * scale };
        SDL_BlitSurfaceScaled(_overlay, null, surface, &target, SDL_ScaleMode.SDL_SCALEMODE_NEAREST);
    }

    // Window coordinates of a mouse event → screen coordinates (top-left origin) for the direct presentation.
    private void ToDirectScreen(ref float x, ref float y)
    {
        int windowW, windowH, pixelsW, pixelsH;
        SDL_GetWindowSize(_window, &windowW, &windowH);
        SDL_GetWindowSizeInPixels(_window, &pixelsW, &pixelsH);
        float density = windowW > 0 ? (float)pixelsW / windowW : 1f;
        x = ((x * density) - _directX) / _directScale;
        y = ((y * density) - _directY) / _directScale;
    }

    // Counts the ticks shown each second, and the average time per tick of each part.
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
    }

    // The Ctrl+F1 counter in the top left corner, over the screen.
    private void DrawTicks(SDL_Renderer* renderer)
    {
        // Ticks per second, then where a tick's time goes (60 TPS leaves 16.7 ms): running the machine (VM), making
        // the frame from the layers (FRAME), uploading and showing it (SHOW); then how it is drawn.
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        string[] lines =
        {
            _tps + " TPS",
            "VM    " + _vmMs.ToString("0.0", invariant) + " MS " + (ZTX16.VM.VmInstance.Backend == "native" ? "C++" : "C#"),
            "FRAME " + _frameMs.ToString("0.0", invariant) + " MS",
            "SHOW  " + _showMs.ToString("0.0", invariant) + " MS",
            _drawingWith.ToUpperInvariant(),
            _gpu.Length > OverlayColumns ? _gpu[..OverlayColumns].ToUpperInvariant() : _gpu.ToUpperInvariant(),
        };
        int width = 0;
        int rows = 0;
        foreach (string line in lines)
        {
            width = Math.Max(width, line.Length);
            rows += line.Length > 0 ? 1 : 0;
        }

        var back = new SDL_FRect { x = 0, y = 0, w = (width * 8) + 4, h = (rows * 10) + 2 };
        SDL_SetRenderDrawColor(renderer, 0, 0, 0, 255);
        SDL_RenderFillRect(renderer, &back);
        SDL_SetRenderDrawColor(renderer, 255, 230, 0, 255);
        for (int i = 0; i < lines.Length; i++)
        {
            SDL_RenderDebugText(renderer, 2, 2 + (i * 10), lines[i]);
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
                    if (_direct && e.Type == SDL_EventType.SDL_EVENT_MOUSE_MOTION)
                    {
                        ToDirectScreen(ref e.motion.x, ref e.motion.y);
                    }
                    else if (_direct)
                    {
                        ToDirectScreen(ref e.button.x, ref e.button.y);
                    }
                    else
                    {
                        SDL_ConvertEventToRenderCoordinates(_renderer, &e);
                    }

                    if (e.Type == SDL_EventType.SDL_EVENT_MOUSE_MOTION)
                    {
                        _mouseInWindow = true;
                        _cursorX = (int)MathF.Floor(e.motion.x);
                        _cursorY = (int)MathF.Floor(e.motion.y);
                    }

                    // The app bar: a click switches apps; moves and presses over it do not reach the app (a release does, so
                    // a drag that ends on the bar lets the button go).
                    float barY = e.Type == SDL_EventType.SDL_EVENT_MOUSE_MOTION ? e.motion.y : e.button.y;
                    if (_bar > 0 && barY >= 0 && barY < _bar && e.Type != SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP)
                    {
                        if (e.Type == SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN && e.button.button == 1
                            && AppBar.IsNewWindow(_width, (int)MathF.Floor(e.button.x), (int)MathF.Floor(e.button.y)))
                        {
                            _environment!.NewWindow?.Invoke();
                        }
                        else if (e.Type == SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN && e.button.button == 1
                            && AppBar.HitTest(_environment!.Settings.Order, (int)MathF.Floor(e.button.x), (int)MathF.Floor(e.button.y)) is { } app)
                        {
                            SwitchApp(app);
                        }

                        break;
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
    private bool SwitchApp(string app)
    {
        if (!_environment!.SwitchTo(app))
        {
            _environment.Notify("The " + AppBar.Description(app) + " is not installed yet.");
        }

        _environment.AfterTick();
        return true;
    }

    private bool HandleHostHotkey(SDL_Scancode scancode)
    {
        switch (scancode)
        {
            // Android: the back button (or gesture) shows or hides the on-screen keyboard.
            case SDL_Scancode.SDL_SCANCODE_AC_BACK when OperatingSystem.IsAndroid():
                if (SDL_TextInputActive(_window))
                {
                    SDL_StopTextInput(_window);
                }
                else
                {
                    SDL_StartTextInput(_window);
                }

                return true;

            case SDL_Scancode.SDL_SCANCODE_F11:
                _fullscreen = !_fullscreen;
                SDL_SetWindowFullscreen(_window, _fullscreen);
                return true;

            // F1 … F10 switch between the environment's apps (also out of a running cartridge), in the order of the
            // settings (default: help, Console, code, graphics, sound, font, level, project, system settings, AI); F12: Console.
            // Ctrl+F1 shows or hides the ticks-per-second counter.
            case SDL_Scancode.SDL_SCANCODE_F1 when (SDL_GetModState() & SDL_Keymod.SDL_KMOD_CTRL) != 0:
                _showTps = !_showTps;
                return true;
            case SDL_Scancode.SDL_SCANCODE_F10 when !_fullscreen && (_environment is null || (SDL_GetModState() & SDL_Keymod.SDL_KMOD_CTRL) != 0):
                SDL_RestoreWindow(_window);         // F10 (Ctrl+F10 in the environment) leaves the maximized size for a fixed scale
                _scale = _scale >= 4 ? 1 : _scale + 1;
                SDL_SetWindowSize(_window, _width * _scale, _height * _scale);
                return true;
            case SDL_Scancode.SDL_SCANCODE_F12 when _environment is not null:
                return SwitchApp(AppEnvironment.ShellApp);
            case >= SDL_Scancode.SDL_SCANCODE_F1 and <= SDL_Scancode.SDL_SCANCODE_F10 when _environment is not null:
                _environment.ReloadSettings();
                return _environment.Settings.AppOnKey((int)scancode - (int)SDL_Scancode.SDL_SCANCODE_F1 + 1) is { } app && SwitchApp(app);

            default:
                return false;
        }
    }
}
