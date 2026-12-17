using System.Text;
using Android.App;
using Android.Content.PM;
using Org.Libsdl.App;
using ZTX16.Host;

namespace ZTX16.Android;

/// <summary>
/// The Android app: SDL's activity (from SDL3-CS) owns the window, touch and the soft keyboard; its main thread runs
/// the same host as ZTX16.exe. The workspace is the app's folder on the shared storage
/// (Android/data/org.ztx16.app/files/ZTX16), reachable over USB. What the host prints goes to the system log
/// (adb logcat -s ZTX16).
/// </summary>
[Activity(
    Label = "ZTX16",
    MainLauncher = true,
    Exported = true,
    Icon = "@mipmap/ztx16",
    Theme = "@android:style/Theme.Black.NoTitleBar.Fullscreen",
    LaunchMode = LaunchMode.SingleInstance,
    ScreenOrientation = ScreenOrientation.FullUser,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout
        | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation | ConfigChanges.UiMode | ConfigChanges.Density)]
public class MainActivity : SDLActivity
{
    protected override string[] GetLibraries() => ["SDL3"];

    protected override void Main()
    {
        Console.SetOut(new LogWriter());
        Console.SetError(new LogWriter());
        try
        {
            string files = GetExternalFilesDir(null)?.AbsolutePath ?? FilesDir!.AbsolutePath;
            int code = HostMain.Run(["--workspace", Path.Combine(files, "ZTX16")]);
            global::Android.Util.Log.Info("ZTX16", $"host finished with code {code}");
        }
        catch (Exception e)
        {
            global::Android.Util.Log.Error("ZTX16", e.ToString());
            throw;
        }
    }

    /// <summary>Console output to the Android system log, a line at a time.</summary>
    private sealed class LogWriter : TextWriter
    {
        private readonly StringBuilder _line = new();

        public override Encoding Encoding => Encoding.UTF8;

        public override void Write(char value)
        {
            if (value == '\n')
            {
                global::Android.Util.Log.Info("ZTX16", _line.ToString());
                _line.Clear();
            }
            else if (value != '\r')
            {
                _line.Append(value);
            }
        }
    }
}
