# ZTX16 — Editor Environment

## General principle

All built-in editors are ZTX16 applications running inside the ZTX16 environment.

They use the same 384×256 display, pixel-perfect Graphics, Input, Font/Text and resource models as other ZTX16 applications.

Editors work on real ZTX16 resources. They must not introduce incompatible editor-only resource representations.

Third-party editors are equally valid if they honor the project/resource contracts.

## 1. Console / Terminal

MS-DOS-inspired shell and file manager.

Responsibilities:

- directory navigation;
- create/delete/rename files and folders;
- project folder creation;
- listing/inspection;
- import/export;
- launch projects/apps/cartridges;
- diagnostics/system commands;
- run project scripts.

Project scripts initially support simple sequential commands. Conditions, loops and variables are future extensions.

The Console is the project workflow hub. A separate Project/Cartridge Manager editor is not part of the initial model.

Typical editor shortcuts may launch Code, Graphics and Sound editors, but the exact shortcut system is implementation-defined.

## App bar

Above every system app the host shows a row of app buttons, HELP CMD CODE GFX SOUND FONT LEVEL PROJ SYS AI (F1 … F10), with a + at the right end that opens another window:
the active app is lit with a dot under it, a click switches apps like the function key, apps that are not installed
are dimmed. It is 12 pixels high and is not part of the app's screen (`AppBar` in the platform, drawn by the host
with the built-in font); games started from the environment do not get it. The help app (F1) has FONT (standard /
big) and WRAP (word wrap on / off) buttons and draggable scroll bars for the type list and the reference pane.

## Project settings (F8)

The project settings app (`apps/Project`, bar label PROJ) edits `ztx16.project.json` of the current project
(`apps.project`: set by STARTPROJECT, NEW or CD into a project in the Console; at start it is the project opened at
start; < > pick another project of the workspace). Fields: name, game ID, version, screen size (the standard sizes
plus 256×224, 256×256, 320×240, 384×216), ticks per second (`tps`, 15 … 120; `Machine.TickRate` in a game, and the
music tempo follows it) and the folder of each resource category; typing a new folder name moves the folder. Changes
wait for **APPLY** (`projects.set`); **CANCEL** drops them.

## System settings (F9)

The system settings app (`apps/Settings`, bar label SYS; its app id stays `settings`) edits the workspace file `/.settings` ("key=value" lines, read by the platform's
`EnvironmentSettings` and by the apps). Changes wait for **APPLY**, which saves them and applies them at once
(`apps.apply_settings`); **CANCEL** drops them (so does leaving the app and coming back):

- **Screen size**: one size for the Console, the editors and new projects, in standard aspect ratios:
  4:3 (384×288, 512×384), 3:2 (384×256, 480×320), 16:10 (448×280, 512×320), 16:9 (512×288), 2:1 (512×256). The
  editors are laid out for at least 384×256: a wider screen gives the code, help, graphics, sound, level and font
  views more room; on a taller one the top rows stay at the top and the code, help, graphics, level and font views
  (and the sound editor's piano) grow. APPLY resizes every running system app at once (their layers are cleared and
  redrawn); projects made with NEW get the size as `screen` in their `ztx16.project.json`. A project keeps its own
  size when it runs.
- **Function keys**: which app is on F1 … F10 (UP / DOWN move an app); the app bar follows the same order.
- **Project opened at start**: the code editor opens its `code/Game.cs` (or first code file); the Font, Level and
  Sound editors start in it. PlatformerDemo is unpacked again only while it is the chosen project.
- **Ticks per second of the tools**: 30, 50, 60 (default), 75, 90, 120 or 144 (`tps`); APPLY sets it for every
  running system app at once. A project's own rate is set in the project settings (F8).
- **Text font of the code editor and help**: standard (4×7) or big (8×8); the FONT buttons of those apps change
  the same setting.

An order saved before an app existed keeps its apps in place; the new apps go at the end (F10 for AI).

## AI (F10)

The AI app (`apps/Assistant`, cartridge `ai`, bar label AI) is a chat with Claude Code about the current project:

- The host's `ClaudeCodeAssistant` (Platform `Authoring/Assistant.cs`) runs `claude -p --output-format stream-json`
  once per prompt in the current project's folder (the workspace root when there is none), continuing the
  conversation with `--resume <session>`. The prompt goes in on stdin (UTF-8). `--permission-mode acceptEdits`
  lets the agent read and edit files inside that folder; Bash and PowerShell are not allowed. An appended system
  prompt tells it about ZTX16 (the VM limits, the API) and asks for plain text in the user's language.
- The executable is `claude` on the PATH, in `~/.local/bin` or npm's folder, or the copy inside the Claude Code
  extension of VS Code / Cursor. Without one the app says how to install Claude Code. The account is Claude Code's
  own sign-in.
- Syscalls (system apps only): `assistant.check`, `send`, `poll` (events: T text, A action such as
  "Edit code/Game.cs", E error, D done with the time), `busy`, `stop`, `reset`.
- The text is made plain for the pixel fonts: typographic quotes, dashes, ellipses, bullets and arrows become ASCII,
  Markdown `**` and backticks are dropped.
- Screen: the chat (word-wrapped, the wheel or the bar on the right scrolls), a three-line prompt box (Enter sends,
  Shift+Enter starts a new line, Ctrl+V pastes), SEND / STOP and NEW (a new chat).
- The chat text uses a chain of fonts (see `03_Font_and_Text.md`, "Fallback fonts"): `latin` (ASCII) falls back to
  `cyrillic` (the Ukrainian alphabet); another alphabet, such as kana, is one more font at the end of the chain.

In the environment F10 opens this app; the window scale moved to Ctrl+F10 (plain F10 still changes it when a
cartridge runs on its own).

## 2. Code Editor

Built-in lightweight IDE.

Responsibilities:

- open/create source files;
- syntax highlighting;
- error highlighting;
- completion;
- save;
- basic navigation;
- run/test integration.

C# is the reference language implementation.

Scroll bars right of and under the text can be clicked and dragged; the wheel scrolls (Shift+wheel sideways), and
the view follows the cursor only when the cursor moves.

The last toolbar button, FONT, switches the code font between standard (4×7, the `small` font) and big (the
built-in 8×8 font, line height 9, a wider line-number gutter). Only the text area changes (code, line numbers,
cursor, completion list); the toolbar, status line, log and panels keep the small font. The choice is kept in the
editor's Storage (`session/big-font`) and restored at the next start.

The first version does not require a full desktop IDE feature set such as debugger, profiler, Git client, package manager or AI assistant.

## 3. Graphics Editor

One universal Graphics application with interconnected modes/tools for:

- Palette;
- Tiles/Tilemap;
- Sprite;
- Animation.

Conceptual workflow:

Palette → Tilemap/Tiles → Sprite → Animation

Resources remain separate runtime resource types.

The editor should support navigation between related resources.

The implemented editor (F4) has the tabs MAP, RGN, SPR, ANIM (choose or create a file of that kind) and ALL: every
tile region, sprite and animation of the project that uses the open tilemap; a click opens it. The level editor's
EDIT button opens a layer's tilemap here (`Apps.Launch("graphics", path)`); an app can tell that the user came back
to it with `Apps.Activations()`.

## 4. Font Editor

Dedicated typography-oriented application.

Responsibilities:

- Font creation/editing;
- Glyph bitmap editing;
- character-to-glyph mapping;
- Advance X;
- Line Height;
- text preview using real ZTX16 text rendering semantics.

It may reuse isolated graphics editing primitives such as a pixel brush or color picker.

Implemented as the system app `apps/Font` (F6); its layout, tools and keys are described in `03_Font_and_Text.md`,
section 7.

## 5. Sound / Music Editor

One application with three conceptual modes:

1. Voice/Instrument Editor
2. Sequence Editor
3. Song Editor

Instrument editor works with sound configuration and Voice-related playback preview.

Sequence editor is tracker-like and edits monophonic Sequences.

Song editor works with physical channel assignments, timeline events and the mixer (channel strips, global filter and FX).

The implemented editor (F5) has the screens SONG, LOOP, SEQ, SOUND, MIXER and SAMPLE; the computer keyboard is a piano on every screen. See IMPLEMENTATION_NOTES.md.

Resources remain real runtime resources.

## 6. Level Editor

Works on one logical Level Visual Layer at a time.

The editor displays Actors, their Visual Representations and Colliders in the logical Level coordinate space.

Suggested visualization mapping:

- physical Graphics Layer 0 — rasterized current logical Level Layer;
- physical Graphics Layer 1 — collider/debug visualization;
- physical Graphics Layers 2+ — editor UI and additional visualization.

This is an editor arrangement, not a platform binding.

Properties should conceptually expose:

- Actor ID;
- Transform;
- Visual Representation;
- selected resource;
- Collider.

There are no semantic Actor types.

Implemented as the system app `apps/Level` (F7). It edits `levels/<name>.level` files of the first project in the
workspace (OPEN lists the levels of every project).

Screen:

- top bar: NEW, OPEN, SAVE, SAVE AS, the level name; the project and the current layer on the right;
- left panel, tabs LAYERS and OBJECTS, then a divider that can be dragged, then the actors of the current layer;
  - LAYERS: NEW + (a layer above the current one), one card per layer, top layer first: name (click to rename),
    tilemap (locked while the layer has actors), SIZE in screens of the project's screen size (1..16, as the game sizes the layer), O/- shows or hides it in the view,
    + / - move it, X deletes it;
  - OBJECTS: the layer's TILEMAP card (EDIT opens it in the Graphics editor, F4, where tile regions, sprites and
    animations are made; back in F7 the list is read again), then the tile regions of the layer's tilemap and all
    sprites of the project. Click one, then click the view (PLACE tool);
  - actor cards: a click on the card selects the actor and shows it in the view; a click on its picture chooses what
    it shows (none, or a tile region or sprite of the layer's tilemap); GROUP chooses its group or makes a new one;
    ID (click to rename); page TRANSFORM (POS, ROT, H/V flip, MID pivot, SCL) or page COLLIDER (ACTIVE/NONE, FIT to
    the visual, POS, SIZE). Number cells change by dragging or by typing;
- right: tool row (MOVE, ROT, SCALE, PLACE, COLLIDER, zoom 50/100/200 %, SNAP grid, COLL shows colliders, ONLY shows
  only the current layer, HOME), the view with scroll bars, a status line. ROT and SCALE turn and scale the selected
  actor about its position (its pivot, shown as a cross) as the mouse is dragged; Shift: 15 degree steps, or width
  and height apart.

Keys: Ctrl+S save, Ctrl+N new, Ctrl+O open, Ctrl+Z / Ctrl+Y undo / redo, Ctrl+D duplicate, Ctrl+Up / Down actor draw
order, V / R / S / P / C tools, G grid, Delete, Home, arrows move the selected actor (Shift: by the grid), PgUp / PgDn
current layer. Mouse: wheel scrolls, Ctrl+wheel zooms, right drag pans.

Groups: an actor may belong to several groups (`"groups"` in the `.level` file; the GROUP window ticks them); game code gets a group's actors with
`Level.FindGroup(name)` and checks one actor with `Actor.InGroup(name)` or `Actor.Groups`.

Platform: `LevelCodec`, syscalls `levels.load`, `levels.strings`, `levels.error`, `levels.save` (SDK
`ZTX16.Authoring.LevelFiles`); the editor draws actors with `graphics.draw_pixels_transformed`
(`Graphics.DrawPixelsTransformed`: flips, scale, rotation and pivot like level actors).

Sample: `samples/LevelDemo` — two scenes (`meadow`, `crypt`), each with two background layers, a ground layer with
colliders, a player layer and an enemies layer (group `enemies`); a small platformer runs over them (Tab switches
the scene). The hero has the animations hero_idle, hero_walk, hero_jump, hero_look, hero_talk and hero_crouch.

## 7. Editor session state

Each editor is a persistent application session.

Switching editors does not reset the previous editor's state.

Session state may include:

- open resource/file;
- current mode;
- selection;
- viewport/scroll;
- playhead;
- preview state;
- editor-local settings.

Session state is distinct from resource data.

Resource edits are visible to other editors using the same resource.

## 8. Interoperability

Required conceptual workflows include:

- Graphics → Level → Graphics
- Code → Graphics → Code
- Instrument → Sequence → Song → Instrument
- Font → Code/Graphics

Editors should make these transitions natural without requiring repeated manual reopening.

All system apps show the same palette: the one loaded or edited in the Graphics editor (F4). Once the Graphics
editor has run, the environment copies its palette to whichever system app is active (`AppEnvironment.SharedPalette`);
before that, each app uses its own default palette. A user cartridge always keeps its own palette.

## 9. Custom editors

Third-party developers may replace standard editors through project workflow/configuration.

A custom editor should follow the relevant Project Contract and resource contracts.

The built-in editors are reference tools, not mandatory runtime dependencies.

## 10. UI scope

This document intentionally does not prescribe exact windows, panels, button placement, pixel dimensions or visual layouts.

Cloud Code should implement practical UX consistent with the conceptual tool boundaries and the 384×256 screen.
