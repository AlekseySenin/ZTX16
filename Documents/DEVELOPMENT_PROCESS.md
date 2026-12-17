# How ZTX16 is developed (to continue on another machine)

This page is the working context of the project: how to set up a machine, how a piece of work goes from request to
a built exe, the rules the work follows and where to look for what. What was done recently is in
`Documents/SESSION_CONTEXT.md`; the design is in `Documents/00…19`; how things are really built is in
`Documents/IMPLEMENTATION_NOTES.md`.

## 1. Set up a machine

1. **Git** and the repository: `git clone https://github.com/AlekseySenin/ZTX16.git`, then `git checkout editors`
   (the working branch; `main` is the main branch).
2. **.NET SDK 10 or newer** (the projects target `net10.0`; SDK 11.0.100 is used now). Nothing else: SDL3 comes as
   the NuGet package `ppy.SDL3-CS` (only `src/ZTX16.Host` uses it), Roslyn as `Microsoft.CodeAnalysis.CSharp`.
3. **No Python** is needed or installed on the Windows machine; scripts are PowerShell or Git Bash (`perl`, `sed`).
4. Check: `dotnet test tests/ZTX16.Tests` (about 550 tests, ~40 s) must pass.
5. Build the exe: `powershell -ExecutionPolicy Bypass -File tools/publish.ps1` gives `dist/ZTX16/ZTX16.exe` (one
   self-contained file) and `dist/ZTX16/cartridges/PlatformerDemo.ztx`. Linux:
   `... tools/publish.ps1 -Runtime linux-x64` gives `dist/ZTX16-linux-x64/` and `dist/ZTX16-linux-x64.tar.gz`
   (installer `install-ztx16.sh`, see `tools/linux/`).
6. Optional, for working with Claude Code: open the folder in VS Code with the Claude Code extension. `CLAUDE.md` at
   the root is read automatically; the rules in section 3 below repeat what Claude keeps in its local memory. A copy
   of that memory is in `Documents/claude-context/memory/`; its README says where to copy it back.
7. Ready builds without building: `builds/ZTX16-win-x64.zip` and `builds/ZTX16-linux-x64.tar.gz` (the latest stored
   ones, see section 3).
8. Only to change the C++ VM (`native/ztx16vm/`) or to build for Android (branch `vm-cpp`): Zig in
   `C:\Tools\zig-x86_64-windows-0.14.1` (zip from ziglang.org); `dotnet workload install android`; the Android SDK,
   JDK and NDK in `C:\Tools\android-sdk` / `C:\Tools\jdk` (`dotnet build src/ZTX16.Android -t:InstallAndroidDependencies
   -f net10.0-android -p:AndroidSdkDirectory=C:\Tools\android-sdk -p:JavaSdkDirectory=C:\Tools\jdk
   -p:AcceptAndroidSDKLicenses=True`, then `sdkmanager "ndk;30.0.16248370"`). Then `tools/build-native.ps1` rebuilds
   `native/bin/*` and `tools/publish-android.ps1` makes the APK. The APK signing key
   `%USERPROFILE%\.android\ztx16.keystore` must be copied over from the old machine (updates of the installed app
   need the same key).

`temp assets/` (the user's own art sources, e.g. `PixelArt`) is not in git. `dist/` (the latest builds) is committed.

## 2. Where things are

| Path | What |
|------|------|
| `src/ZTX16.VM`, `ZTX16.Abi` | the typed-stack VM and its executable format |
| `src/ZTX16.Platform` | the machine: graphics, audio, input, storage, runtime session, syscalls, the authoring environment (`Authoring/`: `AppEnvironment`, `Workspace`, `EnvironmentSettings`, `AppBar`) |
| `src/ZTX16.Sdk` | the API a cartridge sees (`[Syscall]` stubs, XML docs = the F1 reference) |
| `src/ZTX16.Core` | the core library compiled into every cartridge (Level, Strings, collections...) |
| `src/ZTX16.Cartridge` | project and cartridge formats (`ztx16.project.json`, `.ztx`, resources) |
| `src/ZTX16.Toolchain` | `ztx16c`: Roslyn → IL → VM translation, project creation (`ProjectTools`, standard assets in `Template/`) |
| `src/ZTX16.Host` | the SDL3 host (window, input, audio, app bar, file dialogs, the start splash: `SplashScreen` in Platform `Authoring/`, logo `Documents/images/ztx16-logo.png`), `Program.cs`, embedded apps and demo |
| `apps/*` | the system apps, each an ordinary ZTX16 project: Help, Console, Code, Graphics, Sound, Font, Level, Project (F8), Settings (F9, system settings), Assistant (F10, the AI chat with Claude Code) |
| `samples/*` | sample projects; only `PlatformerDemo` ships (and is the default project) |
| `tests/ZTX16.Tests` | xUnit tests; `EnvironmentDriver` (in `EnvironmentTests.cs`) runs the real apps headless |
| `tools/publish.ps1` | single-file publish for win-x64 / linux-x64 |

User data at run time: the workspace `Documents\ZTX16` (projects, `/.settings` of the F9 system settings app, `/tools` with the sources of the system apps), and
`%LOCALAPPDATA%\ZTX16` (`storage/<game id>` of every cartridge and system app, `toolchain/` unpacked core and
reference assemblies, `error.log`). On Linux the same under `~/.local/share/ZTX16`.

## 3. How a piece of work goes

The user writes in Ukrainian; replies are in Ukrainian, plain and short. "Роби" / "дій" means: do it, do not ask
about ordinary steps. Ask only when a decision is really the user's.

After every finished piece of work, in this order:

1. `dotnet test tests/ZTX16.Tests` — all green;
2. commit and push to `editors` (the message ends with the `Co-Authored-By:` line of the assistant);
3. `powershell -ExecutionPolicy Bypass -File tools/publish.ps1` — it fails while ZTX16.exe is running: then ask the
   user to close it;
4. `powershell -ExecutionPolicy Bypass -File tools/publish.ps1 -Runtime linux-x64`;
5. say in the reply when both were built ("exe зібрано о HH:MM").

On a merge to `main` or when the user asks, the builds also go into the repository: both publish commands with
`-Store` put the archives into `builds/`; commit and push them (not on every build: about 100 MB of history each time).

The user tests **only through the built exe**, so the exe must always match the last commit.

### Safety

- Never drive the running exe with SendKeys or other OS keystroke injection (it once typed into the user's browser).
- To see a screen, capture a frame in a temporary test and look at the PNG (section 5), then delete the test.

### Decisions already taken

- No code signing of the exe for now. The future way to ship ZTX16 is a browser host installable as a PWA (.NET
  WebAssembly: canvas, Web Audio, browser input; possibly itch.io). Do not start it until the user asks. Reason:
  Smart App Control blocks unsigned binaries, signing costs money; the platform is host-independent C#, so a web host
  is a new host project.
- PlatformerDemo is the default project (embedded in the exe, unpacked when missing).
- The F9 system settings (and the F8 project settings) apply only on APPLY; one screen size (standard aspect ratios, at least 384×256) for the tools and
  new projects.

## 4. Rules of the code

- Warnings are errors (`TreatWarningsAsErrors`), XML docs are required on public members of the libraries.
- Cartridges, including the system apps in `apps/`, run on the ZTX16 VM, which does **not** support: lambdas,
  exceptions, the BCL `Math`, `switch` on strings, `string.Empty`, `ToString()` on anything but a local variable.
  Partial classes and ref/out on locals are fine. Use `Strings.*`, `Util.Min/Max` style helpers instead.
- A `const` cannot depend on a property: when a layout value becomes dynamic (`Graphics.ScreenWidth/Height`), turn
  the consts built on it into `static int X => ...` properties.
- Perl/sed turn `\n`, `\t` inside C# literals into real characters: use `(char)10` / `(char)9` or the editor tool for
  such lines. Files are CRLF; mind `\r?\n` in multi-line regexes.
- A new syscall needs: the binding in `src/ZTX16.Platform/Execution/*Syscalls.cs` and the stub with XML docs in
  `src/ZTX16.Sdk` (authoring ones in `Authoring.cs`, system apps only).
- The system apps lay out from the bottom-left (ZTX16 coordinates, y up); top rows are `Height - n`, so they follow
  the screen size.

## 5. Looking at a screen without the exe

`Documents/SESSION_CONTEXT.md` ("How to look at a screen in a test") has a ready temporary test: it starts the
environment headless (`EnvironmentDriver`, optionally with a `/.settings` text such as `"screen=512x384\n"`), opens an
app, clicks, and writes the frame as a PNG into a scratch folder. Look at the PNG, then delete the test.

## 6. Where to continue

Open items and the latest state are at the top of `Documents/SESSION_CONTEXT.md`. The implementation status per
design area is in `Documents/13_Implementation_Status.md`.
