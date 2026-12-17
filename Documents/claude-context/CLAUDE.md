# Working on ZTX16 with Claude Code

Read `Documents/SESSION_CONTEXT.md` first: it has the state of the work and what happened in earlier sessions.
`Documents/DEVELOPMENT_PROCESS.md` has the whole working context (machine setup, layout of the code, workflow, rules,
decisions) for continuing on another machine.
`Documents/claude-context/` keeps a copy of Claude Code's memory for this project (how to restore it is in its README);
update the copy when a memory file changes.

## How the user wants to work

- Reply in Ukrainian. Keep it plain and short.
- Just act ("роби", "дій"): do the work without asking for confirmation on ordinary steps.
- After every finished piece of work:
  1. run the tests (`dotnet test tests/ZTX16.Tests`);
  2. commit and push (branch `editors`; end commit messages with the Co-Authored-By line);
  3. rebuild the exe: `powershell -ExecutionPolicy Bypass -File tools/publish.ps1`
     (gives `dist/ZTX16/ZTX16.exe`; it fails if the exe is running, then ask the user to close it);
  4. also rebuild for Linux: `... tools/publish.ps1 -Runtime linux-x64`
     (gives `dist/ZTX16-linux-x64/` and `dist/ZTX16-linux-x64.tar.gz`);
  5. commit `dist/` and push (temporary, until the move to the new machine; about 190 MB per build in the history);
  6. say in the reply that the builds were made and at what time ("exe зібрано о HH:MM").
  On branch `vm-cpp` also: `powershell -ExecutionPolicy Bypass -File tools/publish-android.ps1 -Store` (APK into
  `builds/`), and after changing `native/ztx16vm/` first `tools/build-native.ps1`.
- On a merge to `main`, or when the user asks, also keep the builds in the repository: run both publish commands with
  `-Store` (they put `ZTX16-win-x64.zip` and `ZTX16-linux-x64.tar.gz` into `builds/`), then commit `builds/` and push.
  Not on every build: each stored build adds about 100 MB to the git history.
- The user tests only through the built exe.

## Safety

- Never drive the running exe with SendKeys or any OS keystroke injection: it once typed into the user's browser.
- To see what a screen looks like, capture a frame inside a temporary test (see `Documents/SESSION_CONTEXT.md`),
  save it as PNG in a scratch folder, look at it, then delete the test.

## Things that bite

- Cartridges (including the system apps in `apps/`) run on the ZTX16 VM, which does not support: lambdas,
  exceptions, the BCL `Math`, `switch` on strings, `string.Empty`, `ToString()` on anything but a local variable.
  Partial classes and ref/out on locals are fine.
- Perl/sed replacements turn `\n`, `\t` inside C# literals into real characters; use `(char)10` / `(char)9` or the
  Edit tool for such lines.
- There is no Python on the Windows machine.
- The ZTX16 logo is `Documents/images/ztx16-logo.png`; the start splash draws it from polygons measured on that
  picture (`src/ZTX16.Platform/Authoring/SplashScreen.cs`). The app icon is the white "16" of that logo over its three stripes (not the Z alone: a lone striped Z reads
  as a swastika-like sign to Ukrainian eyes)
  (`SplashScreen.Icon(size)`): the window icon at run time, and `src/ZTX16.Host/ztx16.ico` (16…256 px) and
  `tools/linux/ztx16.png` were written from it by a temporary test (PNG frames packed into an ICO).

## Plans the user decided

- No code signing of the exe for now. The future way to ship ZTX16 is a browser host installable as a PWA (.NET
  WebAssembly: canvas, Web Audio, browser input). Do not start it until the user asks.
