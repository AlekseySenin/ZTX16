using System.Reflection;
using ZTX16.Cartridge;
using ZTX16.Toolchain;

namespace ZTX16.Host;

/// <summary>
/// The environment files embedded in ZTX16.exe: system apps (<c>system/*.ztx</c>), the core library sources
/// (<c>core/*.cs</c>) and reference assemblies (<c>ref/*.dll</c>). They make the executable work on its own;
/// a <c>system/</c> folder next to it still takes precedence (custom editors).
/// </summary>
internal static class EmbeddedEnvironment
{
    private static readonly Assembly Host = typeof(EmbeddedEnvironment).Assembly;

    /// <summary>Names of the embedded system apps (lower case, without extension).</summary>
    public static string[] SystemApps() => Host.GetManifestResourceNames()
        .Where(n => n.StartsWith("system/", StringComparison.Ordinal) && n.EndsWith(".ztx", StringComparison.OrdinalIgnoreCase))
        .Select(n => Path.GetFileNameWithoutExtension(n).ToLowerInvariant())
        .Order(StringComparer.Ordinal)
        .ToArray();

    /// <summary>The bytes of an embedded system app.</summary>
    public static byte[] SystemApp(string name) => Read($"system/{name}.ztx")
        ?? throw new InvalidOperationException($"The system app '{name}' is not embedded.");

    /// <summary>
    /// Makes cartridge builds work when the toolchain files are not next to the executable (a single-file
    /// ZTX16.exe on its own): unpacks the embedded core sources and reference assemblies once per build of the
    /// host into %LOCALAPPDATA%/ZTX16/toolchain/&lt;id&gt; and points the toolchain at them.
    /// </summary>
    public static void PrepareToolchain()
    {
#pragma warning disable IL3000 // Empty in a single-file host: that is what this checks.
        string location = typeof(SyscallAttribute).Assembly.Location;
        bool hasLocation = !string.IsNullOrEmpty(location) && File.Exists(location); // Android: a name inside the APK
#pragma warning restore IL3000
        bool hasCore = Directory.Exists(Path.Combine(AppContext.BaseDirectory, "core"));
        bool hasRef = Directory.Exists(Path.Combine(AppContext.BaseDirectory, "ref"));
        if (hasCore && (hasLocation || hasRef))
        {
            return;
        }

        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZTX16", "toolchain",
            Host.ManifestModule.ModuleVersionId.ToString("N"));
        string done = Path.Combine(root, ".complete");
        if (!File.Exists(done))
        {
            // Several ZTX16 windows may start at once: each unpacks into its own folder and moves it into place; the
            // one that comes second finds the toolchain there and drops its copy.
            string staging = root + ".unpack-" + Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, true);
            }

            foreach (string name in Host.GetManifestResourceNames())
            {
                if (name.StartsWith("core/", StringComparison.Ordinal) || name.StartsWith("ref/", StringComparison.Ordinal))
                {
                    string target = Path.Combine(staging, name.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.WriteAllBytes(target, Read(name)!);
                }
            }

            File.WriteAllText(Path.Combine(staging, ".complete"), "ok");
            try
            {
                if (Directory.Exists(root) && !File.Exists(done))
                {
                    Directory.Delete(root, true);         // an unfinished copy of an older run
                }

                Directory.Move(staging, root);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Another instance was faster.
            }

            if (Directory.Exists(staging))
            {
                try
                {
                    Directory.Delete(staging, true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // Left for the next start.
                }
            }
        }

        if (!hasCore)
        {
            ProjectBuilder.CoreDirectoryOverride = Path.Combine(root, "core");
        }

        if (!hasLocation && !hasRef)
        {
            ProjectBuilder.ReferenceDirectory = Path.Combine(root, "ref");
        }
    }

    /// <summary>Folder of the default project in the workspace.</summary>
    public const string DemoProject = "PlatformerDemo";

    /// <summary>
    /// Unpacks the embedded PlatformerDemo project into <paramref name="workspaceRoot"/> when the workspace has no
    /// folder of that name. Returns true if it was unpacked.
    /// </summary>
    public static bool InstallDemo(string workspaceRoot)
    {
        string target = Path.Combine(workspaceRoot, DemoProject);
        if (Directory.Exists(target))
        {
            return false;
        }

        bool any = false;
        foreach (string name in Host.GetManifestResourceNames())
        {
            if (!name.StartsWith("demo/", StringComparison.Ordinal))
            {
                continue;
            }

            string relative = name["demo/".Length..].Replace('\\', '/');
            string path = Path.Combine(target, relative.Replace('/', Path.DirectorySeparatorChar));
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, Read(name)!);
                any = true;
            }
            catch (IOException)
            {
                // Another ZTX16 window starting at the same moment is writing the same file.
            }
        }

        return any;
    }

    /// <summary>Workspace folder of the tools' projects.</summary>
    public const string ToolsFolder = "tools";

    /// <summary>
    /// Unpacks the project of every system app (its code and resources, from its cartridge) into
    /// <c>/tools/&lt;app&gt;</c> of the workspace when that folder is missing, so the tools can be read, changed and
    /// built like any project. The running tools stay the built-in ones. Returns how many were unpacked.
    /// </summary>
    public static int InstallTools(string workspaceRoot, IEnumerable<string> apps, Func<string, byte[]> cartridge)
    {
        string root = Path.Combine(workspaceRoot, ToolsFolder);
        int count = 0;
        foreach (string app in apps)
        {
            string target = Path.Combine(root, app);
            if (Directory.Exists(target))
            {
                continue;
            }

            try
            {
                ProjectExtractor.Extract(CartridgeFile.Read(cartridge(app)), target);
                count++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ProjectException or CartridgeFormatException)
            {
                HostShell.WriteLog($"Could not unpack the {app} project into /{ToolsFolder}: {e.Message}");
            }
        }

        string readme = Path.Combine(root, "README.txt");
        if (count > 0 || (Directory.Exists(root) && !File.Exists(readme)))
        {
            try
            {
                File.WriteAllText(readme,
                    "The projects of the ZTX16 tools: help, console, code, graphics, sound, font, level, project, settings.\n"
                    + "Each is an ordinary ZTX16 project: read its code, change it, BUILD and RUN it from the Console.\n"
                    + "ZTX16 itself keeps using its built-in tools; a folder deleted here is unpacked again at the next start.\n");
            }
            catch (IOException)
            {
                // Another ZTX16 window is writing it.
            }
        }

        return count;
    }

    private static byte[]? Read(string name)
    {
        using Stream? stream = Host.GetManifestResourceStream(name);
        if (stream is null)
        {
            return null;
        }

        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
