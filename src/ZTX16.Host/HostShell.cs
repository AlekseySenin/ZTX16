using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using SDL;
using static SDL.SDL3;

namespace ZTX16.Host;

/// <summary>
/// How the host talks to the person who started it: the console when there is one (started from a terminal),
/// otherwise message boxes; and the cartridge picker shown when the host starts without arguments.
/// </summary>
internal static unsafe partial class HostShell
{
    private const int AttachParentProcess = -1;

    private static string? _picked;
    private static volatile bool _pickerDone;

    /// <summary>True if output reaches a console (the host was started from a terminal).</summary>
    public static bool HasConsole { get; private set; }

    /// <summary>
    /// The host is a GUI executable, so double-clicking it opens no console window. When it was started from a
    /// terminal, attach to that terminal so messages still appear there.
    /// </summary>
    public static void AttachConsole()
    {
        if (!OperatingSystem.IsWindows())
        {
            // Started from the app menu there is no terminal: errors then go to a message box.
            HasConsole = !Console.IsErrorRedirected;
            return;
        }

        HasConsole = AttachConsoleNative(AttachParentProcess) || GetConsoleWindow() != IntPtr.Zero;
        if (HasConsole)
        {
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
            Console.SetError(new StreamWriter(Console.OpenStandardError()) { AutoFlush = true });
            Console.Error.WriteLine();
        }
    }

    /// <summary>Where errors are also written: %LOCALAPPDATA%/ZTX16/error.log (~/.local/share/ZTX16/error.log on Linux).</summary>
    public static string LogPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZTX16", "error.log");

    /// <summary>Adds a dated line to the error log. Never fails: the log is only a help.</summary>
    public static void WriteLog(string message)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // No log then.
        }
    }

    /// <summary>
    /// Starts another ZTX16 window: this program again, on the workspace <paramref name="workspaceRoot"/>. Several
    /// instances may run side by side; each keeps its own apps, and they share the workspace files. False if it fails.
    /// </summary>
    public static bool StartInstance(string workspaceRoot)
    {
        string? program = Environment.ProcessPath;
        if (string.IsNullOrEmpty(program))
        {
            return false;
        }

        try
        {
            var start = new System.Diagnostics.ProcessStartInfo(program) { UseShellExecute = false };
            if (Path.GetFileNameWithoutExtension(program).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
                && Environment.GetCommandLineArgs() is { Length: > 0 } own)
            {
                start.ArgumentList.Add(own[0]);           // "dotnet ZTX16.dll": run the same assembly
            }

            start.ArgumentList.Add("--workspace");
            start.ArgumentList.Add(workspaceRoot);
            return System.Diagnostics.Process.Start(start) is not null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            WriteLog($"Could not start another ZTX16: {e.Message}");
            return false;
        }
    }

    /// <summary>A crash nobody caught still reaches the log and the person, instead of vanishing.</summary>
    public static void ReportCrashes()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Error($"ZTX16 stopped because of an error: {e.ExceptionObject}");
    }

    /// <summary>Reports an error: on the console, or in a message box when there is none.</summary>
    public static void Error(string message)
    {
        WriteLog(message);
        if (HasConsole || !OperatingSystem.IsWindows())
        {
            // On Linux also without a terminal: the "ztx16" command writes this output to ~/ztx16-log.txt.
            Console.Error.WriteLine($"ZTX16: {message}");
        }

        if (HasConsole)
        {
            return;
        }

        SDL_ShowSimpleMessageBox(SDL_MessageBoxFlags.SDL_MESSAGEBOX_ERROR, "ZTX16", message, null);
    }

    /// <summary>
    /// Shows the system "open file" dialog for a cartridge. Returns the chosen path, or null if cancelled.
    /// It starts in the <c>cartridges</c> folder next to the executable when there is one.
    /// </summary>
    public static string? PickCartridge()
    {
        if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO))
        {
            Error($"Cannot open the cartridge picker: {SDL_GetError()}");
            return null;
        }

        IntPtr name = Marshal.StringToCoTaskMemUTF8("ZTX16 cartridges");
        IntPtr pattern = Marshal.StringToCoTaskMemUTF8("ztx;ztxe");
        try
        {
            string folder = Path.Combine(AppContext.BaseDirectory, "cartridges");
            string start = (Directory.Exists(folder) ? folder : AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var filter = new SDL_DialogFileFilter { name = (byte*)name, pattern = (byte*)pattern };
            _picked = null;
            _pickerDone = false;
            SDL_ShowOpenFileDialog(&OnPicked, IntPtr.Zero, null, &filter, 1, start, false);
            while (!_pickerDone)
            {
                SDL_WaitEventTimeout(null, 50);
            }

            return _picked;
        }
        finally
        {
            Marshal.FreeCoTaskMem(name);
            Marshal.FreeCoTaskMem(pattern);
            SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_VIDEO);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnPicked(IntPtr userdata, byte** files, int filter)
    {
        if (files != null && files[0] != null)
        {
            int length = 0;
            while (files[0][length] != 0)
            {
                length++;
            }

            _picked = Encoding.UTF8.GetString(files[0], length);
        }

        _pickerDone = true;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "AttachConsole")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachConsoleNative(int processId);

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr GetConsoleWindow();
}
