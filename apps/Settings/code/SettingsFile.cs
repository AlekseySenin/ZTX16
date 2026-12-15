using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Settings;

/// <summary>
/// The environment settings file of the workspace ("/.settings", "key=value" lines; the platform's
/// EnvironmentSettings reads the same file). Missing keys give the default.
/// </summary>
public static class SettingsFile
{
    public const string Path = "/.settings";

    /// <summary>The value of <paramref name="key"/>, or <paramref name="fallback"/>.</summary>
    public static string Get(string key, string fallback)
    {
        string? text = Workspace.ReadText(Path);
        if (text == null)
        {
            return fallback;
        }

        List<string> lines = Strings.Split(text, '\n');
        for (int i = 0; i < lines.Count; i++)
        {
            string line = Strings.Trim(lines[i]);
            if (Strings.StartsWith(line, key + "="))
            {
                return Strings.Trim(Strings.Sub(line, key.Length + 1));
            }
        }

        return fallback;
    }

    /// <summary>Sets <paramref name="key"/> to <paramref name="value"/>, keeping the other lines.</summary>
    public static void Set(string key, string value)
    {
        string? text = Workspace.ReadText(Path);
        List<string> lines = Strings.Split(text == null ? "" : text, '\n');
        string result = "";
        bool done = false;
        for (int i = 0; i < lines.Count; i++)
        {
            string line = Strings.Trim(lines[i]);
            if (line.Length == 0)
            {
                continue;
            }

            if (Strings.StartsWith(line, key + "="))
            {
                line = key + "=" + value;
                done = true;
            }

            result = result + line + "\n";
        }

        if (!done)
        {
            result = result + key + "=" + value + "\n";
        }

        Workspace.WriteText(Path, result);
    }
}
