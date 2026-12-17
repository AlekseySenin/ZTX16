using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace ZTX16.Platform.Authoring;

/// <summary>
/// A chat assistant the AI app (F10) talks to (host side; system apps only). A turn starts with
/// <see cref="Send"/>; its events arrive in the background and <see cref="Drain"/> hands them over.
/// </summary>
public interface IAssistant
{
    /// <summary>"" when the assistant can be used, otherwise what is missing (shown to the user).</summary>
    string Check();

    /// <summary>
    /// Starts a turn: the prompt goes to the assistant, which works in host directory
    /// <paramref name="workingDirectory"/> (the current project). Returns "" or an error.
    /// </summary>
    string Send(string prompt, string workingDirectory);

    /// <summary>True while a turn runs.</summary>
    bool Busy { get; }

    /// <summary>The events since the last call.</summary>
    IReadOnlyList<AssistantEvent> Drain();

    /// <summary>Stops the running turn.</summary>
    void Stop();

    /// <summary>Starts a new conversation (the next turn does not continue the old one).</summary>
    void Reset();
}

/// <summary>What happened in a turn.</summary>
public enum AssistantEventKind
{
    /// <summary>Text of the answer.</summary>
    Text,

    /// <summary>An action of the agent: a file read or edited, a search...</summary>
    Action,

    /// <summary>The turn failed.</summary>
    Error,

    /// <summary>The turn ended (the text says how long it took).</summary>
    Done,
}

/// <summary>One event of a turn.</summary>
public readonly record struct AssistantEvent(AssistantEventKind Kind, string Text)
{
    /// <summary>The one-letter code of the kind in the VM exchange format (T, A, E, D).</summary>
    public char Code => Kind switch
    {
        AssistantEventKind.Text => 'T',
        AssistantEventKind.Action => 'A',
        AssistantEventKind.Error => 'E',
        _ => 'D',
    };
}

/// <summary>
/// The assistant backed by the Claude Code command line (<c>claude -p --output-format stream-json</c>): one process
/// per turn, in the current project's folder, continuing the conversation with <c>--resume</c>. The agent may read
/// and edit files in that folder (<c>--permission-mode acceptEdits</c>); shell commands are not allowed.
/// </summary>
public sealed class ClaudeCodeAssistant : IAssistant
{
    /// <summary>What the agent is told about where it runs (appended to Claude Code's own system prompt).</summary>
    public const string SystemPrompt =
        "You are running inside ZTX16, a fantasy computer, in its AI tool (F10). The working directory is the user's " +
        "current ZTX16 project: ztx16.project.json, C# code in code/ (an ICartridge with Initialize, Tick, Render), " +
        "assets in tilemaps/, palettes/, fonts/, instruments/, levels/ and so on. Cartridges run on the ZTX16 VM, which " +
        "does not support lambdas, exceptions, System.Math, switch on strings, string.Empty, or ToString() on anything " +
        "but a local variable; use the ZTX16 API (Graphics, Text, Input, Sprite, Level, Strings...). You may read and " +
        "edit the project's files but cannot run commands. Answer in the language of the user (Ukrainian or English). " +
        "Your answer is shown in plain 8x8 pixel text: write plain text without Markdown (no **, #, tables or code " +
        "fences); keep it short.";

    private readonly string? _executable;
    private readonly ConcurrentQueue<AssistantEvent> _events = new();
    private readonly object _gate = new();
    private Process? _process;
    private string _session = "";
    private int _turn;

    /// <param name="executable">The <c>claude</c> executable, or null if none was found.</param>
    public ClaudeCodeAssistant(string? executable) => _executable = executable;

    /// <summary>The executable in use, or null.</summary>
    public string? Executable => _executable;

    /// <inheritdoc/>
    public bool Busy
    {
        get
        {
            lock (_gate)
            {
                return _process is not null;
            }
        }
    }

    /// <summary>
    /// Finds the Claude Code executable: <c>claude</c> on the PATH, the native installer's place
    /// (<c>~/.local/bin</c>), npm's global folder, then the copy inside the Claude Code extension of VS Code (or
    /// Cursor). Null if there is none.
    /// </summary>
    public static string? FindExecutable()
    {
        bool windows = OperatingSystem.IsWindows();
        string[] names = windows ? ["claude.exe", "claude.cmd"] : ["claude"];
        var folders = new List<string>((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        folders.Add(Path.Combine(home, ".local", "bin"));
        folders.Add(Path.Combine(home, ".claude", "local"));
        if (windows)
        {
            folders.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm"));
        }

        foreach (string folder in folders)
        {
            foreach (string name in names)
            {
                string candidate = Path.Combine(folder.Trim('"'), name);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        foreach (string editor in new[] { ".vscode", ".cursor", ".vscode-insiders" })
        {
            string extensions = Path.Combine(home, editor, "extensions");
            if (!Directory.Exists(extensions))
            {
                continue;
            }

            string? found = Directory.EnumerateDirectories(extensions, "anthropic.claude-code-*")
                .OrderByDescending(d => d, StringComparer.Ordinal)
                .Select(d => Path.Combine(d, "resources", "native-binary", windows ? "claude.exe" : "claude"))
                .FirstOrDefault(File.Exists);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public string Check() => _executable is null
        ? "Claude Code was not found. Install it (claude.com/claude-code: \"irm https://claude.ai/install.ps1 | iex\" on Windows, \"curl -fsSL https://claude.ai/install.sh | bash\" on Linux), sign in once with \"claude\" in a terminal, then come back."
        : "";

    /// <inheritdoc/>
    public string Send(string prompt, string workingDirectory)
    {
        if (Check() is { Length: > 0 } problem)
        {
            return problem;
        }

        lock (_gate)
        {
            if (_process is not null)
            {
                return "the assistant is still answering";
            }

            var start = new ProcessStartInfo(_executable!)
            {
                WorkingDirectory = workingDirectory,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (string argument in Arguments(_session))
            {
                start.ArgumentList.Add(argument);
            }

            Process process;
            try
            {
                process = Process.Start(start) ?? throw new InvalidOperationException("the process did not start");
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
            {
                return "cannot start Claude Code: " + e.Message;
            }

            _process = process;
            int turn = ++_turn;
            var errors = new StringBuilder();
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                {
                    lock (errors)
                    {
                        errors.AppendLine(e.Data);
                    }
                }
            };
            process.BeginErrorReadLine();
            var reader = new Thread(() => Read(process, turn, errors)) { IsBackground = true, Name = "ZTX16 assistant" };
            reader.Start();
            process.StandardInput.Write(prompt);
            process.StandardInput.Close();
            return "";
        }
    }

    /// <summary>The command line of a turn (continuing <paramref name="session"/> when it is not empty).</summary>
    public static IReadOnlyList<string> Arguments(string session)
    {
        var arguments = new List<string>
        {
            "-p", "--output-format", "stream-json", "--verbose",
            "--permission-mode", "acceptEdits",
            "--disallowedTools", "Bash", "PowerShell",
            "--append-system-prompt", SystemPrompt,
        };
        if (session.Length > 0)
        {
            arguments.Add("--resume");
            arguments.Add(session);
        }

        return arguments;
    }

    private void Read(Process process, int turn, StringBuilder errors)
    {
        bool ended = false;
        try
        {
            string? line;
            while ((line = process.StandardOutput.ReadLine()) is not null)
            {
                IReadOnlyList<AssistantEvent> events = ParseLine(line, process.StartInfo.WorkingDirectory, out string session);
                foreach (AssistantEvent e in events)
                {
                    ended |= e.Kind is AssistantEventKind.Done or AssistantEventKind.Error;
                    Publish(turn, e);
                }

                if (session.Length > 0)
                {
                    lock (_gate)
                    {
                        if (turn == _turn)
                        {
                            _session = session;
                        }
                    }
                }
            }

            process.WaitForExit();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException)
        {
            // The turn was stopped.
        }

        if (!ended)
        {
            string details;
            lock (errors)
            {
                details = errors.ToString().Trim();
            }

            Publish(turn, new AssistantEvent(AssistantEventKind.Error, details.Length > 0 ? Plain(details) : "Claude Code stopped without an answer."));
        }

        lock (_gate)
        {
            if (_process == process)
            {
                _process = null;
            }
        }

        process.Dispose();
    }

    private void Publish(int turn, AssistantEvent e)
    {
        lock (_gate)
        {
            if (turn != _turn)
            {
                return;     // a stopped turn
            }
        }

        _events.Enqueue(e);
    }

    /// <summary>
    /// The events of one line of Claude Code's stream-json output (none for lines it does not show), and the session
    /// id when the line names one ("" otherwise). Paths in actions are made relative to <paramref name="workingDirectory"/>.
    /// </summary>
    public static IReadOnlyList<AssistantEvent> ParseLine(string line, string workingDirectory, out string session)
    {
        session = "";
        var events = new List<AssistantEvent>();
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(line);
        }
        catch (JsonException)
        {
            return events;
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return events;
            }

            if (root.TryGetProperty("session_id", out JsonElement id) && id.ValueKind == JsonValueKind.String)
            {
                session = id.GetString() ?? "";
            }

            string type = root.TryGetProperty("type", out JsonElement t) && t.ValueKind == JsonValueKind.String ? t.GetString() ?? "" : "";
            if (type == "assistant" && root.TryGetProperty("message", out JsonElement message)
                && message.TryGetProperty("content", out JsonElement content) && content.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement part in content.EnumerateArray())
                {
                    string kind = part.TryGetProperty("type", out JsonElement k) ? k.GetString() ?? "" : "";
                    if (kind == "text" && part.TryGetProperty("text", out JsonElement text))
                    {
                        string plain = Plain(text.GetString() ?? "");
                        if (plain.Length > 0)
                        {
                            events.Add(new AssistantEvent(AssistantEventKind.Text, plain));
                        }
                    }
                    else if (kind == "tool_use")
                    {
                        events.Add(new AssistantEvent(AssistantEventKind.Action, Action(part, workingDirectory)));
                    }
                }
            }
            else if (type == "result")
            {
                bool failed = root.TryGetProperty("is_error", out JsonElement error) && error.ValueKind == JsonValueKind.True;
                double seconds = root.TryGetProperty("duration_ms", out JsonElement ms) && ms.TryGetDouble(out double d) ? d / 1000 : 0;
                if (failed)
                {
                    string why = root.TryGetProperty("result", out JsonElement r) && r.ValueKind == JsonValueKind.String ? r.GetString() ?? "" : "";
                    events.Add(new AssistantEvent(AssistantEventKind.Error, Plain(why.Length > 0 ? why : "the turn failed")));
                }
                else
                {
                    events.Add(new AssistantEvent(AssistantEventKind.Done, seconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s"));
                }
            }
        }

        return events;
    }

    // "Edit code/Game.cs", "Read ztx16.project.json", "Grep Jump"...
    private static string Action(JsonElement part, string workingDirectory)
    {
        string name = part.TryGetProperty("name", out JsonElement n) ? n.GetString() ?? "tool" : "tool";
        if (!part.TryGetProperty("input", out JsonElement input) || input.ValueKind != JsonValueKind.Object)
        {
            return name;
        }

        foreach (string key in new[] { "file_path", "path", "notebook_path", "pattern", "description", "url", "query" })
        {
            if (input.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.String)
            {
                string text = value.GetString() ?? "";
                if (key.EndsWith("path", StringComparison.Ordinal) && workingDirectory.Length > 0)
                {
                    string relative = Path.GetRelativePath(workingDirectory, text);
                    text = relative.StartsWith("..", StringComparison.Ordinal) ? text : relative.Replace('\\', '/');
                }

                return Plain(name + " " + text);
            }
        }

        return name;
    }

    /// <summary>
    /// The text as the pixel fonts can show it: typographic quotes, dashes, ellipses, bullets, arrows and non-breaking
    /// spaces become their ASCII forms, Markdown emphasis marks are dropped, line ends become '\n'. Letters (Latin,
    /// Cyrillic and others) stay: the app's fonts decide what they can draw.
    /// </summary>
    public static string Plain(string text)
    {
        var plain = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            switch (c)
            {
                case '\r':
                    break;
                case '‘' or '’' or 'ʼ' or '′':
                    plain.Append('\'');
                    break;
                case '“' or '”' or '„' or '«' or '»':
                    plain.Append('"');
                    break;
                case '–' or '—' or '−' or '‐' or '‑':
                    plain.Append('-');
                    break;
                case '…':
                    plain.Append("...");
                    break;
                case '•' or '·' or '●':
                    plain.Append('*');
                    break;
                case '→':
                    plain.Append("->");
                    break;
                case '←':
                    plain.Append("<-");
                    break;
                case ' ' or ' ' or ' ' or '\t':
                    plain.Append(' ');
                    break;
                case '*' when i + 1 < text.Length && text[i + 1] == '*':
                    i++;            // **bold**
                    break;
                case '`':
                    break;          // `code`
                default:
                    plain.Append(c);
                    break;
            }
        }

        return plain.ToString().Trim('\n', ' ');
    }

    /// <inheritdoc/>
    public IReadOnlyList<AssistantEvent> Drain()
    {
        var drained = new List<AssistantEvent>();
        while (_events.TryDequeue(out AssistantEvent e))
        {
            drained.Add(e);
        }

        return drained;
    }

    /// <inheritdoc/>
    public void Stop()
    {
        Process? process;
        lock (_gate)
        {
            process = _process;
            _process = null;
            _turn++;        // whatever the stopped turn still prints is dropped
        }

        if (process is null)
        {
            return;
        }

        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // It had already ended.
        }

        _events.Enqueue(new AssistantEvent(AssistantEventKind.Error, "Stopped."));
    }

    /// <inheritdoc/>
    public void Reset()
    {
        Stop();
        while (_events.TryDequeue(out _))
        {
        }

        lock (_gate)
        {
            _session = "";
        }
    }
}
