# Session context (for continuing on another machine)

Last updated: 2026-12-24. Branch: `editors`. Main branch: `main` (since 2026-12-24 it has the C++ VM and Android work of `vm-cpp`).

## What ZTX16 is

A fantasy computer: a 384×256 screen (by default), 8 audio channels, a typed-stack VM that runs cartridges compiled from C# with
Roslyn. .NET 10, SDL3 (only in `src/ZTX16.Host`). The environment has system apps, each one a cartridge in `apps/`:
Console (F2), Help (F1), Code editor (F3), Graphics editor (F4), Sound editor (F5), Font editor (F6), Level editor (F7), Project settings (F8), System settings (F9), AI (F10) (default order; F9 changes it). Design documents are in
`Documents/` (00…19); `Documents/IMPLEMENTATION_NOTES.md` says how things are actually built.

## Done in the latest sessions

C++ VM and Android (2026-12-17, branch `vm-cpp`): the interpreter and heap are ported to C++
(`native/ztx16vm/ztx16vm.cpp`, C ABI, same semantics and trap messages). `src/ZTX16.VM/NativeEngine.cs` loads it
(P/Invoke, syscalls call back into managed code); `VmInstance` delegates to it when the library loads, otherwise
the managed interpreter runs. `ZTX16_VM=managed` forces C#; `ZTX16 --vm` prints which one; Ctrl+F1 shows "C++" or
"C#" on the VM line. All tests run on the native VM (and pass with `ZTX16_VM=managed` too). Speed (Release,
`NativeVmTests` workload): managed 181 ms, native 81 ms per call, about 2.2 times faster. Libraries are built by
`tools/build-native.ps1` (Zig for win-x64/linux-x64, Android NDK for android-arm64/x64) into `native/bin/` (kept
in git; `native/ztx16vm.props` copies the right one next to the program).
Android: `src/ZTX16.Android` (net10.0-android, not in the .sln) compiles the desktop host sources into an
`SDLActivity` (SDL3-CS); `HostMain` (was the top-level Program.cs) is the shared start. Workspace:
Android/data/org.ztx16.app/files/ZTX16. Touch = mouse; the back button/gesture toggles the on-screen keyboard;
host output goes to `adb logcat -s ZTX16`. `tools/publish-android.ps1` gives `dist/ZTX16-android-arm64.apk`
(`-Emulator`: x86_64 for the emulator; `-Store`: copy into `builds/`). Signing key: `%USERPROFILE%\.android\
ztx16.keystore` (not in git; keep a copy, updates need the same key). Checked in the Android 14 emulator: the
environment starts, PlatformerDemo builds on the device and runs. Marshal methods and AOT are off (they broke
the activity's native registration / need trimming).
Linux updates: the installer's TAG is stamped by publish.ps1 from the branch (main/editors: `latest-build`,
other branch X: `X-build`); CI publishes a push to vm-cpp as the pre-release `vm-cpp-build`, so
`curl -fsSL https://github.com/AlekseySenin/ZTX16/releases/download/vm-cpp-build/install-ztx16.sh | bash`
switches an installed ZTX16 to the C++ build (and its "Оновити ZTX16" stays on that branch).

AI app and alphabets (2026-12-17): F10 = AI (`apps/Assistant`, cartridge `ai`), a chat with Claude Code in the
current project's folder (host `ClaudeCodeAssistant` in Platform `Authoring/Assistant.cs`: `claude -p
--output-format stream-json --resume`, acceptEdits, no Bash/PowerShell, prompt on stdin; finds `claude` on PATH,
`~/.local/bin`, npm, or inside the VS Code extension; syscalls `assistant.*`; tests use `EnvironmentDriver.Assistant`,
a fake). Fonts have an optional `fallback` (a chain of fonts, one alphabet each, max 8; `RuntimeFont.Resolve`,
JSON/binary/FontCodec keep it): the chat uses `latin` → `cyrillic` (glyphs from samples/UkrainianText); kana would
be one more font. The bar label CONSOLE became CMD (ten buttons + "+" fit 384); host window scale moved to Ctrl+F10
in the environment; an old saved F-key order gets new apps appended instead of being reset. The splash logo is laid
out on whole pixels (exact 45° diagonals). The app icon is the "16" over the three stripes.

Splash, system TPS, builds in the repo (2026-12-17): the environment starts with an animated logo
(`SplashScreen` in `src/ZTX16.Platform/Authoring`, drawn by `SdlHost.RunSplash` before `environment.Start()`; the logo
is `Documents/images/ztx16-logo.png`, traced into polygons: the band draws itself like a pen, T X 1 6 rise in, a
light sweeps, "FANTASY COMPUTER" types itself, fade out; 3.2 s, a key or click skips it). System settings (F9) have
TICKS PER SECOND OF THE TOOLS (`tps` in `/.settings`, 30…144; `EnvironmentSettings.Tps`, applied to every system app's
`Machine.TickRate` on APPLY; the host scheduler follows the active app's rate every frame). `builds/` holds the latest
stored builds (`tools/publish.ps1 -Store`), `Documents/claude-context/` a copy of Claude Code's memory.

Projects and settings (2026-12-15): Console `CD ROOT` goes to the top of the workspace; `STARTPROJECT "My Game"`
makes the folder My_Game in the current folder (a project with the standard assets) and makes it the current project;
CD into a project also makes it current (`apps.project` / `apps.set_project`, `AppEnvironment.CurrentProject`, used by
the font, level, sound and project apps). New app `apps/Project` (F8, PROJ): name, game ID, version, screen, TPS and
folders of the current project (`projects.get` / `projects.set` / `projects.categories`). Settings is now System
settings (F9, SYS; app id still `settings`). Project TPS: `ProjectConfig.Tps` (10…240, default 60) goes to
`Machine.TickRate`, the host scheduler and the music tempo. `/tools` in the workspace: the system apps unpacked as
projects (`EmbeddedEnvironment.InstallTools`, only when missing).

Last set of changes (2026-12-15): `Documents/DEVELOPMENT_PROCESS.md` (how to continue on another machine); several
ZTX16 windows (the + on the app bar or `WINDOW` in the Console start another instance on the same workspace;
toolchain unpacking, demo install, storage and workspace writes are safe with several instances); F1 starts with
guides (`apps/Help/code/Guide.cs`: NEW PROJECT step by step, TOOLS, ASSETS); new projects get standard assets
(`src/ZTX16.Toolchain/Template`: 20 instruments with samples, palettes default/forest/sunset/arctic/pastel, fonts
small and big); API docs reviewed (level layer sizes are in screens of the project screen size, also in the level
editor now; `Mouse.IsInsideDisplay(w, h)`).

Platformer demo (2026-12-15, from `Documents/ZTX16_Platformer_Demo_Design_Document.md`): `samples/PlatformerDemo`, a
256×256 three-screen platformer split into focused scripts (GameController, LevelController, PlayerController,
RobotController, PhysicsController + PhysicsBody, CollisionController, HealthController, AnimationController,
CameraController, ParallaxController, HudController, AudioController, Tuning). Art reused from LevelDemo plus hearts
and an exit flag in `world.png` (lower-left corner), font from UkrainianText, sounds = the Sound editor templates
jump / hit / powerup, music = the HelloSquare theme. Its README has the script map and limitations (no Variable
Editor exists). `tools/publish.ps1` now ships only `PlatformerDemo.ztx`; the other samples stay for the tests.
Settings app (F8, `apps/Settings`, APPLY / CANCEL): one screen size for editors and new projects (standard ratios, applied live via `AppEnvironment.ApplySettings` / `GraphicsSystem.ResizeScreen`), F1-F8 order, project
opened at start, standard/big text font; file `/.settings` in the workspace (`EnvironmentSettings`). Since then: the host shows an app bar (HELP … LEVEL) above every system app; the code editor and help have
scroll bars; help has FONT and WRAP buttons. It is also the default project: embedded in the exe, unpacked into the workspace when missing, opened in the code
editor at every start (instead of the last file).

Level editor, second round (2026-12-14, the user's list of 7 points): MOVE / ROT / SCALE tools in the view;
TILEMAP card with EDIT (opens the tilemap in F4; `Apps.Launch`, F7 rereads assets on `Apps.Activations()` change);
the tilemap-area PICK window was removed; a click on an actor's picture chooses its visual; GROUP button: actor
groups (`"group"` in `.level`, `Actor.Group`, `Level.FindGroup`, level stream version 2, version 1 still read);
Graphics editor tab ALL (every region, sprite, animation on the open tilemap). LevelDemo animations rewritten with
`tilemap`, `width`, `base` (the Graphics editor needs them) and split into idle, walk, jump, look, talk, crouch.

Level editor (F7, `apps/Level/code`), 2026-12-14, from the user's mockup: layers tab, objects tab (tile regions,
tilemap areas, sprites), actor cards with TRANSFORM / COLLIDER pages, view with zoom, grid, scroll bars, undo.
Description: `Documents/11_Editor_Environment.md`, section 6. Platform: `LevelCodec`, syscalls `levels.*` (SDK
`LevelFiles`), `graphics.draw_pixels_transformed`. Not done from the mockup: IMPORT / EXPORT buttons.
Sample `samples/LevelDemo`: the user's old character CoolDude (from `temp assets/PixelArt`, idle and walk frames) as
the player; GrimmReaper, ZombeyDude, ZombieGirl, SpaceZombie, FatRobot as enemies (single frames: the PSDs are read
only as their merged image); ground, walls and backgrounds drawn for it (`tilemaps/world.png`). Two levels with
5 layers each: 2 backgrounds, ground, player, enemies.

Font system and Font editor (F6, `apps/Font/code`), 2026-12-14, from the user's spec and mockup:
- 256 glyph slots: 0..127 fixed ASCII, 128..255 custom; each font maps its custom slots to Unicode characters
  (`"unicode"` in `.font` entries; `FontDefinition.Unicode`, `SlotOf`). Text is Unicode: the renderer reads code points
  (surrogate pairs = one character) and looks them up in the font. Unmapped characters draw the `?` glyph: an interim
  policy, the spec leaves it open (`TextRenderer.MissingSlot`).
- Editor: canvas, tools (brush, eraser, fill, pipette, select, flip, copy, paste), slot list, tilemap, text preview,
  NEW (from the built-in 8x8 ASCII glyphs), IMPORT (a new font from a PNG sheet), OPEN, SAVE, SAVE AS, EXPORT,
  undo. The glyph size is chosen only in NEW / IMPORT / SAVE AS. CHOOSE GLYPH shares a glyph between slots (by glyph
  number or a tilemap click). Tool buttons are pictures.
  Platform: `FontCodec`, syscalls `fonts.*` (SDK `Fonts`). Full description: `Documents/03_Font_and_Text.md`.
- Open design questions (missing glyph policy, glyph sizes, normalization, ...) are listed there, section 8.

Alternative keyboard layout, 2026-12-14:
- Resource type `Layout` (`layouts/<name>.layout`, `LayoutFormat`): per typing key 4 levels (plain, Shift, Right Alt,
  Right Alt+Shift). `KeyboardLayout` in the Input System; Left Alt+Shift toggles it; while on, text is made from key
  presses and host text events are dropped. SDK `Input.IsAlternativeLayout()`. Description: `Documents/07_Input.md`.
- A cartridge uses its `default` layout (else the first); the system apps share one (`AppEnvironment.Layout`), set by
  the Font editor (`layouts.use`). Font editor: KEY field + keyboard window (`apps/Font/code/Keys.cs`), saved as
  `layouts/<font>.layout`. Platform: `LayoutCodec`, syscalls `layouts.*` (SDK `Layouts`).
- Sample `samples/UkrainianText`: an 8x8 Ukrainian font (Cyrillic in slots 128..194, № too) and a ЙЦУКЕН layout
  (Right Alt+U = ґ). The same font and layout were copied into the user's workspace project `test`, and its old
  `testfont` was deleted.
- All system apps use the Graphics editor's palette (`AppEnvironment.SharePalette` after every tick). The Font editor
  shows every glyph in its INK colour on its PAPER colour (two swatches in the properties row).

Graphics editor (F4):
- tilemap and work area with a swap button (Tab); tile copy/paste;
- TRANSFORM tool (move, scale);
- animation timeline: a selected range can be stretched or squeezed, SEL button, playback speed 1–1000 %;
- flip and rotate work only on a selection.

Audio hardware (`src/ZTX16.Platform/Audio`):
- 8 identical channels; a channel plays a sample, a wavetable or a built-in wave (Noise gets new random values every
  cycle);
- per channel: 2 ADSRs, 2 LFOs (5 shapes), a filter, 2 FX slots, mixer volume, mute, filter send, 2 effect sends;
- global: 1 filter, 2 send effects, master volume, limiter;
- modulation matrix: ADSR 1, ADSR 2, LFO 1, LFO 2 → pitch, volume, cutoff, pan, resonance, FX1 mix, FX2 mix,
  and (only from LFO 1) LFO 2 speed and depth. Pitch and cutoff at most ±12 semitones, the rest ±1;
- release is at least 5 ms;
- a note lasts until ADSR 1 ends, and also ADSR 2 if ADSR 2 moves anything (fixed on 2026-12-05).

Sound editor (F5, `apps/Sound/code`), tabs SONG, LOOP, SEQ, SOUND, MIXER, SAMPLE:
- the computer keyboard is a piano on every screen (QWERT… and ZXCV… white keys, 12345… and ASDFG… black keys);
  octave − / + on the toolbar;
- SONG: 8 channel lanes, loops/sounds/kits below; drag on the ruler picks a part to repeat; record on an armed channel;
- LOOP: piano roll; SEQ: step sequencer with kits and one choke group;
- SOUND has two pages:
  - MAIN: buttons ADSR 1 / ADSR 2 / LFO 1 / LFO 2 (a `*` means it moves something). Left: its settings. Right: a
    slider per parameter it moves. Below: the source (WAVE / SAMPLE / WAVETABLE) with its settings.
  - FX: filter and two effects.
- a right click on any slider or fader opens a box to type the number;
- MIXER: channel strips, global filter and effects, master;
- SAMPLE: microphone recording, ready-made samples, import, tools (crop, delete, reverse, normalize, pitch, fades);
- presets of sounds, loops and a drum kit (`Presets.cs`).

Host:
- Ctrl+F1 shows or hides a ticks-per-second counter in the top left corner (`SdlHost.cs`).
- Linux build: `tools/publish.ps1 -Runtime linux-x64`. The folder also gets `README.txt` (in Ukrainian), the
  installer `install-ztx16.sh`, the icon `ztx16.png` and `version.txt` (build time and commit). It is packed into
  `dist/ZTX16-linux-x64.tar.gz`. Not tested on real Linux yet.
- The user's netbook (Samsung N143 Plus) runs 32-bit Linux. .NET has no 32-bit Linux, so ZTX16 cannot run there;
  the advice given: install a 64-bit Linux (the Atom CPU supports it), e.g. Debian 12 with LXDE.

Screen (2026-12-08): the default screen is 384×256 for the whole machine. The system apps have no `screen` in
their config, so they use it too, and every app was laid out for the new width (Console 48 columns; Help and the
code editor use `Width`/`Height` constants; the graphics editor's work area is 279 wide; the sound editor uses
`W = 384` in `App.cs`).

Releases and the Linux installer (2026-12-08):
- `.github/workflows/release.yml` builds on every push to `main` or `editors` (on a Windows runner: tests, then
  `publish.ps1` for Windows and Linux) and replaces the GitHub release `latest-build` with the new files:
  `ZTX16-linux-x64.tar.gz`, `ZTX16-win-x64.zip`, `version.txt`, `install-ztx16.sh`.
- `tools/linux/install-ztx16.sh` downloads from that release, installs into `~/.local/share/ztx16-app`, adds
  "ZTX16" and "Оновити ZTX16" to the menu and the desktop, and downloads only when `version.txt` differs.
  `--remove` uninstalls. `ZTX16_BASE` (an env var) points it at another place, for testing.
- One-command install: `curl -fsSL https://github.com/AlekseySenin/ZTX16/releases/download/latest-build/install-ztx16.sh | bash`.

Netbook speed (2026-12-10): Debian 13 amd64 + LXDE. OpenGL there is Mesa llvmpipe (no graphics card), so drawing
was the bottleneck: VM 0.3–4 ms, FRAME (compose) ~10 ms, SHOW 41 ms (opengl/llvmpipe) or 84 ms (SDL software),
11–18 TPS. Changes: Compose goes bottom layer up with SIMD overlays; without a graphics card (llvmpipe, softpipe,
or SDL software) the host drops the renderer and scales the frame into the window surface itself ("direct",
`SdlHost.PresentDirect`). `ZTX16_RENDERER` (env var) forces a renderer (`opengl`, `direct`, ...). Ctrl+F1 shows
VM / FRAME / SHOW ms and the renderer. Result on the netbook with "direct": VM 4.5 ms, FRAME 2.4 ms, SHOW 9–13 ms,
58–61 TPS. Possible next step if needed: skip showing frames that did not change (most of SHOW is copying the
scaled frame to X11).

Sound and graphics editors (2026-12-11):
- SONG: Shift+drag boxes several clips, Ctrl+drag copies them (whole bars, also to other channels), Delete removes
  them. LOOP: the same for notes (copies by ticks and pitch). The end of a note (the length handle) is drawn white.
- SAMPLE: its own undo history (Ctrl+Z / Ctrl+Y, UNDO and REDO buttons). SLICE makes the selected part a new
  sample and opens it; the original stays.
- Ready samples (made in `SampleTools.Make`): 10 instruments (piano, epiano, guitar, eguitar, bass, strings,
  flute, brass, marimba, choir) and 10 sound effects (jump, coin, laser, explosion, hit, powerup, blip, step, alarm,
  scream). "scream" is a synthesized imitation of the Wilhelm scream, not the recording. The sound editor puts all
  20 (sounds + samples) into a project that has no audio at all when it opens it, and saves them (`Presets.Seed`).
- Graphics editor: palette menu → TEMPLATES... (DEFAULT, FOREST, SUNSET, ARCTIC, PASTEL). Every template keeps the
  default palette's role at each index (0 backdrop, 1 black, 2-4 greys, 5 white, 6 dark red, 7 red, ...).

Dropdowns and templates (2026-12-11, later):
- `apps/Sound/code/Dropdown.cs`: one dropdown for every "choose a value" field (sound on SOUND/LOOP/SEQ, sample
  and wavetable on SOUND, sample on SAMPLE, loop/song name rows). Click the value: a list opens under it (or above);
  click an item: chosen; click outside or Esc: closed, nothing changed. Sound lists end with "+ template" items,
  sample lists with "+ ready-made" samples; choosing one adds it to the project first.
- Sound templates now include basses: fingerbass, pickbass, rockbass (from ready samples), subbass, acidbass,
  squarebass, reesebass (built-in waves), plus vibes, softpiano, choirpad, chiplead, supersaw, brasssynth.
  `Presets.SampleOf` says which ready sample a template plays. Wavetable templates (glasstab, hollowtab, pulsetab,
  vocaltab, drawbar) make their 64-step table in the project (`Presets.EnsureTable`). The dropdown groups the
  templates under TEMPLATES: WAVE / SAMPLE / WAVETABLE (`Presets.Category`).
- SONG has a TEMPLATE category: chips of every template (wave blue, sample pink, wavetable purple); a click adds
  it as a sound. A plain drag on a selected clip (or note, on LOOP) moves the whole selection.
- Selected clips on SONG are drawn white (the old orange frame was invisible on orange clips); Shift+drag adds
  to the selection. The same for notes on LOOP.

## Open points

- The netbook (2026-12-09): 64-bit kernel but a 32-bit (i386) system, so ZTX16 fails with "libstdc++.so.6: cannot
  open shared object file". The installer now refuses such a system. Fix: install a 64-bit Linux (advised), or add
  amd64 libraries with dpkg multiarch (untested).
- One code editor test (`SwitchingFilesAsksToSaveUnsavedChanges`) failed once and passed on every rerun: possibly
  flaky.

## How to look at a screen in a test

Put a temporary test in `tests/ZTX16.Tests` (delete it afterwards). It copies the HelloSquare sample into the test
workspace, opens an app, clicks, and saves PNG frames:

```csharp
using System.IO.Compression;
using ZTX16.Cartridge;
namespace ZTX16.Tests;
public class TmpShotTests
{
    [Fact]
    public void Shot()
    {
        using var env = new EnvironmentDriver();
        string src = Path.Combine(CartridgeCompiler.RepositoryRoot, "samples", "HelloSquare");
        foreach (string f in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(src, f).Replace((char)92, '/');
            if (rel.StartsWith("bin") || rel.StartsWith("obj")) continue;
            env.Workspace.CreateDirectory("/Hello/" + (Path.GetDirectoryName(rel) ?? "").Replace((char)92, '/'));
            env.Workspace.WriteBytes("/Hello/" + rel, File.ReadAllBytes(f));
        }
        env.Environment.SwitchTo("sound"); env.Environment.AfterTick();
        env.Tick(3);
        env.Click(150, 204);                          // coordinates: x right, y up (0,0 = bottom left)
        Save(env, "C:/path/to/scratch/shot.png");
    }

    static void Save(EnvironmentDriver env, string path)
    {
        env.Tick(1);
        var g = env.Active.Session.Graphics;
        var frame = new byte[g.ScreenWidth * g.ScreenHeight];
        g.Compose(frame);
        var argb = new uint[frame.Length];
        g.ConvertToArgb(frame, argb);
        int w = g.ScreenWidth, h = g.ScreenHeight, s = 3;
        using var raw = new MemoryStream();
        for (int y = 0; y < h * s; y++) { raw.WriteByte(0); for (int x = 0; x < w * s; x++) { uint c = argb[(y / s) * w + x / s]; raw.WriteByte((byte)(c >> 16)); raw.WriteByte((byte)(c >> 8)); raw.WriteByte((byte)c); } }
        using var z = new MemoryStream();
        using (var zl = new ZLibStream(z, CompressionLevel.Fastest, true)) zl.Write(raw.ToArray());
        using var png = new MemoryStream();
        png.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        int W = w * s, H = h * s;
        var ihdr = new byte[13]; ihdr[2] = (byte)(W >> 8); ihdr[3] = (byte)W; ihdr[6] = (byte)(H >> 8); ihdr[7] = (byte)H; ihdr[8] = 8; ihdr[9] = 2;
        Chunk(png, "IHDR", ihdr); Chunk(png, "IDAT", z.ToArray()); Chunk(png, "IEND", []);
        File.WriteAllBytes(path, png.ToArray());
    }

    static void Chunk(Stream s, string type, byte[] data)
    {
        var t = System.Text.Encoding.ASCII.GetBytes(type);
        s.Write([(byte)(data.Length >> 24), (byte)(data.Length >> 16), (byte)(data.Length >> 8), (byte)data.Length]);
        s.Write(t); s.Write(data);
        uint crc = 0xFFFFFFFF;
        foreach (byte b in t.Concat(data)) { crc ^= b; for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1; }
        crc ^= 0xFFFFFFFF;
        s.Write([(byte)(crc >> 24), (byte)(crc >> 16), (byte)(crc >> 8), (byte)crc]);
    }
}
```

Run it with `dotnet test tests/ZTX16.Tests --filter "FullyQualifiedName~TmpShot"`.
