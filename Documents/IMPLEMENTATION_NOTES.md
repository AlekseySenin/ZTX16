# ZTX16 — Implementation Notes

Decisions taken during implementation where the specification leaves a detail open.
Each entry names the code that establishes it. When a decision changes a public contract,
the owning module document must be updated as well.

## Phase 1 — host shell, display, layers, input, audio device

### Solution layout

- `src/ZTX16.Platform` — platform subsystems. Has no reference to SDL3, OpenGL or any host technology.
- `src/ZTX16.Host` — reference host (SDL3). The only project that touches host APIs.
- `tests/ZTX16.Tests` — unit tests for the platform.

Host-facing hooks (composition, event injection, audio rendering) are `internal` and exposed to
the host and tests with `InternalsVisibleTo`, so they do not appear as public platform API.

### Presentation backend

The host presents through SDL3's renderer, explicitly created with the `opengl` driver, rather than
a hand-written OpenGL pipeline. This fulfils "SDL3/host presentation → OpenGL" with less code. Integer
scaling and letterboxing use `SDL_LOGICAL_PRESENTATION_INTEGER_SCALE`, with nearest-neighbour texture
sampling. A custom OpenGL path can replace it later without changing platform code. (`SdlHost`)

Host hotkeys F11 (fullscreen), F10 (cycle window scale 1–4×; Ctrl+F10 in the environment, where F10 is the AI app) and Ctrl+F1 (ticks-per-second counter) are taken by
the host and are not forwarded to the session.

### Graphics

- Backdrop color, Display window wrapping and Display origin state were decided in this phase and are
  now specified in `02_Graphics.md` (Display Layers, Composition).
- **Layer size limit.** Provisionally 1–8 screens per axis (`GraphicsLayer.MaxScreensPerAxis`). This
  is an implementation constant, not a machine-profile guarantee.
- **Default layer size.** 1×1 screen.
- **Storage order.** Row-major, starting at the bottom row (y = 0). The host flips rows only at
  upload time.
- **Type naming.** The graphics root type is `GraphicsSystem` (namespace `ZTX16.Graphics`). A class
  named `Graphics` inside a namespace of the same name causes resolution problems in C#. The
  cartridge-facing name will be settled together with the VM API bridge.

### Runtime

- **Tick scheduling.** Lateness under one tick period counts as jitter and keeps the cadence. A delay
  of one full period or more counts as an overrun: the schedule restarts from the late tick, with no
  catch-up. (`TickScheduler`)
- **Suspend.** `Machine.Suspend()` requests are ignored by the MVP host. The host itself stops ticks
  while the window is minimized (a runtime-controlled suspend).
- **Lifecycle bridge.** `IRuntimeProgram` (Initialize/Tick/Render/Deinitialize) is the host-side
  interface the VM will implement. It is not the cartridge format. Until the VM exists, only trusted
  built-in programs (diagnostics) implement it.

### Input

- Host events are queued and applied at the start of each tick (Input phase), so a tick sees a stable
  snapshot. A press and release within one tick reports both `Pressed` and `Released`.
- On host focus loss, all keys and mouse buttons are released, so no input stays stuck down.
- Gamepads use 4 slots. SDL joystick IDs are mapped to slots in the host and never exposed.
  Disconnecting a pad releases its buttons and zeroes its axes.
- Gamepad face buttons by position: South = Action1, East = Action2, West = Action3, North = Action4.
- Mouse coordinates are converted to the logical display and flipped to the lower-left origin.
  Positions outside the display are reported as-is (they may be negative or ≥ 256).
- Text input (ZTX16 character set) is not implemented yet.

### Audio

- Output: 48 kHz, stereo, 32-bit float, through an SDL3 audio stream callback on the audio thread.
- The eight-channel hardware model arrived in Audio-1 (below). The host diagnostic sine tone is still
  available for checking the device path.

## VM-1 — executable format, verifier, interpreter

- **Instruction set.** Typed stack machine (`ZTX16.VM.OpCode`): every opcode has fixed operand types, so
  verification is one pass and the interpreter does no runtime type tests. Values are raw 64-bit slots.
- **Executable format.** `ZTXE` magic + format version 1 (`ExecutableFormat`). Syscalls are imported by
  name and signature and linked at load; unknown names fail to link.
- **Verification.** Stack balance and types at every instruction and merge point, branch targets on
  instruction boundaries, local/global/call/import ranges, no fall-through off the end.
- **Traps.** Integer division by zero and `MinValue / -1`, exhausted instruction budget, call depth,
  value-stack overflow, and any exception thrown by a syscall. A trap is an unhandled cartridge failure.
- **Provisional limits** (implementation constants, not machine-profile guarantees): call depth 256,
  64K value slots, 10M instructions per lifecycle call (`VmProgram.InstructionBudgetPerCall`).
- **Float → int** conversions saturate and map NaN to 0 (the .NET 9+ behaviour), for every width,
  including the unsigned opcodes `F32ToU32`, `F64ToU32`, `F32ToU64`, `F64ToU64`.

## VM-2 — C# toolchain

### Namespaces and assemblies

- `ZTX16.*` names belong to the **cartridge API** (`src/ZTX16.Sdk`): `ZTX16.Graphics`, `ZTX16.Input`,
  `ZTX16.Machine`, `ZTX16.Key`, ….
- The runtime implementation lives in `ZTX16.Platform.*` (`GraphicsSystem`, `InputSystem`, …). Host code
  never occupies cartridge API names.
- `src/ZTX16.Abi` reads the ABI from the SDK (`SdkAbi`); runtime and toolchain both depend on it.
- `src/ZTX16.Toolchain` builds `ztx16c`, the IL → ZTX16 translator. Cartridges reference it only for build order.
- Input enums (`Key`, `MouseButton`, `GamepadButton`, `GamepadAxis`) moved into the SDK; the runtime uses the same types.

### Cartridge shape

- VM-2 used a provisional static class marked `[Cartridge]`. **VM-3 replaced it** with the specified
  lifecycle interface `ZTX16.ICartridge` (see below); `[Cartridge]` no longer exists.
- SDK API is still flat and static (`Graphics.FillRect(layer, …)`); object-style APIs are future work.

### Translation rules

- Supported: static methods and static fields of numeric types, `bool`, `char` and enums; arithmetic,
  bitwise ops, shifts, comparisons, all conversions between them, branches, `switch`, calls to cartridge
  methods and SDK syscalls. Anything else is a build error naming the method and IL offset.
- Static constructors of every type the cartridge touches run once, eagerly, in type-definition order,
  before `Initialize`. (The CLR runs them lazily; cartridges must not rely on lazy ordering.)
- Stores into `byte`/`sbyte`/`short`/`ushort`/`char` locations truncate, as the CLI specifies.
- Conversions from floating point to sub-32-bit integers go through `int` first.
- Generated code is always run through the VM verifier; a failure there is reported as an internal
  toolchain error.
- Correctness is checked by differential tests: the same C# methods run on .NET and in the VM, in both
  Debug and Release compilation, and must produce identical results (`ToolchainSemanticsTests`).

### Build integration

A cartridge `.csproj` imports `src/ZTX16.Toolchain/build/ZTX16.Cartridge.targets`. After `Build` it runs
`ztx16c` and writes `bin/<config>/net10.0/<AssemblyName>.ztxe`. See `samples/HelloSquare`. The proper
Project → Cartridge build (resources, Project Config, packed cartridge) is the next milestone.

## VM-3 — managed heap

### VM

- New value type `Ref`: a handle to a heap object (index + 1), 0 is null.
- Heap objects: class instances (one slot per field, base fields first), one-dimensional arrays with
  typed storage (8/16/32/64-bit integers, f32, f64, refs), immutable UTF-16 strings.
- Classes are module metadata: base class, full field layout, all implemented interfaces, and a dispatch
  table selector → function. Virtual and interface calls both go through **selectors**
  (`CallVirtual`); type tests use the class's precomputed assignability set.
- **Garbage collector:** non-moving mark-sweep, run when 4 MB have been allocated since the last
  collection or when the heap would exceed its limit. **Precise roots**: string literals, `Ref` globals,
  `Ref` locals of every active frame, and the `Ref` entries of the operand stack taken from verifier
  stack maps recorded at each safepoint (allocations and calls). In calling frames, the operands that
  became the callee's parameters are scanned as the callee's locals.
- **Provisional limits:** heap 32 MB, collection threshold 4 MB (`VmHeap`).
- Executable format version 2 adds class, field, selector and string tables.
- Runtime checks that keep the heap memory- and type-safe without a class-aware verifier: null
  dereference, field owner vs. object class, array storage vs. element access, array bounds, negative
  array length, invalid cast, missing dispatch entry. All are traps.

### Toolchain

- **Entry point:** exactly one non-abstract class implementing `ZTX16.ICartridge`, with a parameterless
  constructor. The runtime creates it once after all static constructors ran. `Deinitialize` is an
  optional default interface method; it is exported only if the cartridge implements it.
- Supported: classes (fields, constructors with base-constructor chaining, single inheritance, `virtual`
  / `override` / `abstract`, `base.` calls, `sealed`), interfaces (implicit and explicit implementation,
  default interface methods, interface inheritance), `is` / `as` / casts, `null`, one-dimensional and jagged
  arrays of numeric types, `bool`, `char`, enums and references, `foreach` over arrays, string literals,
  `Length`, indexer, `==` / `!=`, `string.Concat` (2–4 strings, i.e. `+`), `string.IsNullOrEmpty`.
- Overrides and implicit interface implementations are matched by name and CLR signature. Hiding a
  virtual method with `new virtual` is not distinguished from overriding it.
- Non-virtual instance calls are direct calls without a null check at the call site; a null receiver
  traps at its first field access.
- Not supported yet (clear build errors): structs, generics (including `List<T>`), delegates and lambdas,
  exceptions, boxing, `ref`/`out`/`in`, multi-dimensional arrays, `System.Object` virtuals
  (`ToString`, `Equals`, `GetHashCode`), string formatting/interpolation, and other BCL types.
- Correctness: differential tests for virtual dispatch, interfaces, type tests, arrays, strings and linked
  structures, plus GC tests where the only reference to a live object is in a caller's local, on a
  caller's operand stack, or in a static array while several collections run (`HeapTests`).

## VM-4 — generics and collections

### Generics

- **Monomorphization.** The toolchain translates a separate copy of every generic class, interface and
  method for each distinct set of type arguments it reaches (`List<int>` and `List<string>` are different
  VM classes with different code). The VM itself has no notion of generics.
- Supported: generic classes and interfaces, generic static and instance methods, nested generic types,
  static fields per instantiation (each with its own static constructor), generic arguments of any
  supported type, `default(T)` in locals.
- Not supported yet: generic virtual methods, `default(T)` written directly into a field or array
  element address, constraints-based calls on `T` (`T.Equals`, `T.ToString` through `constrained.`).

### Core library: ZTX16.Collections

- `List<T>`, `Dictionary<TKey,TValue>`, `HashSet<T>`, `Stack<T>`, `Queue<T>` in `src/ZTX16.Core`, written in
  the supported subset of C#.
- **Shipped as source**: the cartridge build compiles `src/ZTX16.Core/**/*.cs` into every cartridge, so the
  library is translated (and monomorphized) together with cartridge code and the translator still works on
  a single assembly. Only what a cartridge reaches is translated.
- BCL collections (`System.Collections.Generic.*`) are not available; the toolchain points to the ZTX16
  equivalents. Do not import both namespaces in one file (ambiguous names).
- Misuse (index out of range, missing key, duplicate key, empty stack/queue) stops the cartridge with a
  clear message through `Intrinsics.Fail`, i.e. a VM trap.
- `Dictionary` keys compare by value for numbers and strings and by identity for other objects.
  `Keys`/`Values` return entries in insertion order (freed slots are reused). `TryGetValue` is not
  available yet (no `out` parameters); use `GetValueOrDefault` or `ContainsKey`.
- `foreach` over `List<T>` uses a class enumerator (no `IDisposable`, so no `try/finally`).
- Collections implement `System.Collections.IEnumerable` only so C# allows collection initializers; the
  toolchain ignores that interface.

### VM additions

- `Hash` (numbers by value, strings by FNV-1a content hash, other references by identity), `ValueEquals`,
  `Trap` (stop with a message), `ToText` (`ToString()` of numbers, `char`, `bool`, invariant culture),
  `StringConcatArray`.
- **The interpreter is no longer recursive.** VM calls push frames onto explicit arrays, so VM call depth
  (limit 256) never consumes the host's stack. Found when the larger interpreter frame overflowed the
  test thread's stack.

### Language version

Cartridges compile with **C# 12** (`LangVersion` in the cartridge targets). From C# 13 on, calls such as
`string.Concat` with five or more parts bind to `params ReadOnlySpan<T>` overloads built on inline-array
structs, which the VM does not support; C# 12 uses arrays.

## VM-5 — structs and ref/out/in

### Structs: heap instances with value semantics

- A struct value is a reference to a value-type instance on the heap (`VmClass.IsValueType`). A **null
  reference is the default value**: every field reads as zero (`LoadField` on a null value-type instance
  yields 0), so `default`, `new S[n]` and fresh fields cost no allocation.
- **Every storage location owns its own instance.** Assigning a struct to a local, argument, field, static
  field or array element copies the fields into the location's instance (`Materialize*` creates it on
  first use, `CopyInto` copies; nested struct fields are copied deeply). Two locations therefore never share
  an instance, and writes through an address (`v.X = 1`, `arr[i].X = 1`, `obj.Pos.X = 1`, struct methods
  mutating `this`) affect exactly that location.
- **The address of a struct location is its instance.** `ldloca`/`ldflda`/`ldelema`/`ldsflda` on a struct
  materialize and push the instance; struct instance methods receive it as `this`.
- Reading a struct pushes the location's instance without copying; the copy happens when the value is
  stored. A struct parameter is shared with the caller until the callee writes to it or takes its address —
  then the callee copies it on entry.
- **Known deviation:** a struct value read and then, within the same expression, overwritten in its source
  location before being stored may observe the new contents (e.g. `F(a, a = b)`). Ordinary code is not
  affected.
- Struct equality used by `ZTX16.Collections` (`Intrinsics.Equal`/`Hash`, e.g. dictionary keys) compares
  fields by value, like the default `ValueType.Equals`. **User overrides of `Equals`/`GetHashCode` on
  structs are not used** by collections.
- Every `new S(...)` allocates a temporary instance; struct-heavy inner loops create garbage. Scalar
  replacement is a possible future optimization.
- Not supported: boxing (struct → `object`/interface), `constrained.` calls (`ToString()`/`Equals()` on a
  struct or generic `T`), `Nullable<T>` (`int?`), tuples (`ValueTuple`), ref fields, explicit layouts.

### ref / out / in and ref locals

- A managed pointer to a non-struct location is a **pointer object**: to a field, an array element, a
  global, or a **cell**. Locals and parameters whose address is taken (non-struct) are moved into cells
  for the whole method, so the variable and all pointers to it always agree.
- Pointers record the declared type of the location, so writes narrow correctly (`stind.i1` into a `byte`
  stores 255, not -1).
- Supported: `ref`/`out`/`in` parameters of any supported type, `ref` locals, `ref` to fields, array
  elements and static fields, `ldind`/`stind`/`ldobj`/`stobj`/`initobj`.
- `Dictionary.TryGetValue` is now available.

### Other

- Constant array initializers (`new int[] { 1, 2, 3 }`, compiled to `RuntimeHelpers.InitializeArray` with
  embedded data) are expanded into element stores.
- Executable format version 3 (value-type flag and nested value fields per class).

## Cartridge-1 — Project → Cartridge

### Project

- **Project Config:** `ztx16.project.json` at the project root (JSON; comments and trailing commas
  allowed). Fields: `name`, `gameId` (lower-case letters, digits, `.`, `-`, `_`; the Storage namespace),
  `version`, `language.name` (`csharp`), `directories` (category → relative directory).
- **Categories:** `code` (required) and one per resource type: `palettes`, `tilemaps`, `sprites`, `fonts`,
  `animations`, `samples`, `wavetables`, `instruments`, `sequences`, `songs`, `levels`. New projects get the
  standard mapping (same names as directories); developers may change it.
- Sources: every `*.cs` under the code directory (recursively). Resources: files with the type's extension
  under its directory (recursively); the **resource name is the file name without extension**, nested
  directories are organizational only, and duplicate names within a type are a build error.
- Unknown files, files in unmapped directories, files with other extensions and anything under `bin/` or
  `obj/` are ignored and never reach a cartridge. Missing directories are normal.
- A `.csproj` may sit in the project for IDE support; it is an unrelated file to ZTX16. Importing
  `ZTX16.Cartridge.targets` makes `dotnet build` run `ztx16c build` on the project.

### Resource formats (this iteration)

- **Palette:** project file `*.pal`, text, exactly 32 lines `R G B` (0..7), `#` comments, entry 0 is the
  backdrop. Cartridge data: 32 little-endian u16 (RGB 3:3:3). Other resource types have no project format
  yet; their directories are accepted but their files are ignored.

### Cartridge file (`.ztx`)

- `"ZTXC"`, u16 format version (1), then a deflate stream with: the Project Config text (verbatim), the
  ZTX16 executable, resources (type, name, data) and the project sources (path, bytes).
- Sources and the config are packaged so a cartridge can be **extracted back into an ordinary project**;
  extracting and rebuilding produces the same executable (the build is deterministic).
- Extraction refuses non-empty targets and any path that would leave the target directory.

### Toolchain (`ztx16c`)

- `ztx16c new <dir> [--name N] [--id ID]`, `ztx16c build <project> [-o file.ztx]` (default
  `<project>/bin/<Name>.ztx`), `ztx16c extract <file.ztx> <dir>`, and the earlier `ztx16c <assembly.dll>`.
- `build` compiles with **Roslyn inside the toolchain** (C# 12, nullable enabled, Release, deterministic)
  against `System.Runtime` and `ZTX16.Sdk`, together with the core library sources shipped next to the
  toolchain (`core/`). No `.csproj` is needed.
- Errors are reported as `file(line,col): error …` for C# and `error ZTX0001: …` otherwise.

### Runtime

- The host runs a `.ztx` directly (`--exe file.ztx`); its resources become the session's `ResourceStore`.
- SDK: `ResourceType` (ABI enum), `Resources.Exists/Count/Name` (names in ordinal order),
  `Graphics.UsePalette(name)` (a missing palette stops the cartridge).
- Syscalls receive an `ISyscallContext` to read string arguments and return strings; `string` is part of
  the syscall ABI (as a reference).

## Graphics-2 — tiles, sprites, fonts and text

### Resources

- **Tilemap** (`tilemaps/*.png`): an **indexed-color PNG** (bit depth 1/2/4/8, no interlacing) up to
  256×256 with sides that are multiples of 8; the palette index of each pixel is its ColorIndex (0 =
  transparent, at most 31). The image sits at the lower-left of the tilemap, so **tile 0 is the image's
  lower-left tile** and `id = row * 64 + column` with row 0 at the bottom (the ZTX16 origin rule). The cartridge
  stores 65 536 ColorIndex bytes (bottom row first) plus the PNG's first 32 palette colors, so extraction
  writes back a PNG with the artist's colors. The toolchain has its own PNG codec (no dependency).
- **Sprite** (`sprites/*.sprite`): JSON `{ "tilemap": …, "width": …, "tiles": [ … ] }`, tile IDs listed
  **bottom row first**, grids up to 64×64 tiles.
- **Font** (`fonts/*.font`): JSON with `tilemap`, `glyphWidth`/`glyphHeight` (tiles, 1..4), `lineHeight`
  and default `advance` (pixels), `ranges` (`first`, `last`, `tile`) and per-character `characters`
  overrides (`char` or `code`, `tile`, `advance`). A range lays glyphs out left to right from its start tile
  and wraps at the right edge to the glyph row **below** — the way font sheets are drawn. A glyph is the
  region that starts at its tile (lower-left) and extends right and up.
- Sprites and fonts must reference an existing Tilemap resource (build error otherwise).
- **Built-in system font:** 8×8 monospaced glyphs for ASCII 32..126 (data from the public-domain
  `font8x8_basic`), line height 9, selected with the font name `""`. It needs no resources, so text works
  in every cartridge (and later in the Console and editors).

### Drawing

- `Graphics.DrawTiles` (fast path), `Graphics.DrawTilesTransformed` and `Graphics.DrawTileGrid` (arbitrary
  tile IDs drawn as one image; used by `Sprite`). Transform order is Flip → Scale → Rotation, around a
  normalized pivot that lands on the draw position; rotation is counter-clockwise; PixelOffset shifts
  cyclically inside every tile.
- The rasterizer maps each destination pixel center back into the source (nearest neighbour). Scale 1 with a
  rotation that is a multiple of 360° uses an exact copy path; 90°/180°/270° use exact sines and cosines, so
  right-angle rotations are pixel-perfect. Other angles use `MathF` and may differ in the last pixel across
  host math libraries.
- Core library (`ZTX16` namespace, compiled into cartridges): `struct Transform` (with `Flipped`, `Scaled`,
  `Rotated`, `WithPivot`, `Centered`), `Tiles.Draw`, `class Sprite` (Sprite Instance loaded from a resource;
  tiles changeable at runtime), `TextStyle.Color(index)`.

### Text

- `Text.Draw`, `Text.DrawBox` (width limit, optional word wrap keeping whole words and splitting longer
  ones, height limit), `Text.Width`, `Text.LineHeight`.
- The position is the **lower-left corner of the first line**; further lines go down. In a box with a height,
  the first line sits at the top and drawing stops at the first line that would cross the bottom edge.
- Text stream commands: New Line = `'\n'`; Set Color = `'\u0001'` followed by one character whose code is
  the ColorIndex (`TextStyle.Color` builds it). Tab is an ordinary character.
- **Character set (provisional):** codes 0..127 are ASCII; 128..255 currently follow Latin-1 until the
  platform-defined extended set (Cyrillic, Katakana, …) is allocated; characters above U+00FF render as `?`.

### Toolchain

- The C# compiler concatenates strings with characters through `ReadOnlySpan<char>` (`"a" + c`, also
  `"a" + c.ToString()` in Release builds). The toolchain models `ReadOnlySpan<char>` as a string: the
  implicit conversion is a no-op, `new ReadOnlySpan<char>(ref c)` becomes a one-character string, and
  `string.Concat` over spans becomes string concatenation.
- Syscalls can read `int[]` arguments (`ISyscallContext.ReadInt32Array`); arrays are part of the ABI as
  references.

## Animation and collision

### Animation

- Animation resource: `animations/<name>.anim` (JSON), e.g.
  `{"frames":[{"duration":5,"tiles":[[0,0],[1,1]]},{"duration":5,"tiles":[[0,2],[1,3]]}]}`. Each frame has a
  duration in ticks (≥ 1) and a list of `[spriteTileIndex, tileId]` swaps; the index addresses the sprite's
  tiles row-major, **bottom row first** (as in `.sprite`), up to 4095; tile IDs are 0..4095. A frame changes
  only the tiles it lists. Animations name no tilemap or sprite: the sprite they are played on decides.
- Syscalls `animation.frame_count/duration/swap_count/swap_index/swap_tile` read the resource; the Core
  library builds on them: `Animation.Load(name)` copies the frames into the cartridge heap.
- `AnimationPlayback(animation, sprite, mode)` is the runtime state: `Frame`, `FrameTime`, `PlaySpeed`
  (≥ 0, fractional allowed), `Mode` (`Loop` / `OneShot`), `Play`/`Pause`/`Resume`. It only changes the
  sprite's tiles (`Sprite.SetTileAt`); it never draws. `Update()` once per tick adds `PlaySpeed` to
  `FrameTime` and advances as many frames as needed; `OneShot` stops on the last frame, keeping its tiles.
- No callbacks: `Started`, `Looped` and `Finished` are true during the one `Update` in which that happened.
- A frame that sets a tile index the sprite does not have fails the cartridge.

### Collision

- `Collider(x, y, width, height)` with `Enabled`; area is half-open `[X, X+W) × [Y, Y+H)`, so rectangles that
  only touch do not overlap. `ColliderSet` is a game-defined group (a collider may be in several sets).
- `Collision.Overlaps`, `Contains`, `Overlapping(rect|collider, set, results?)`: disabled colliders never
  match; a collider never matches itself.
- `Collision.Move(moving, targetX, targetY, set)` is a swept AABB test that does not move anything. It returns
  a `CollisionHit` with the earliest collider, the contact point, the face normal (−1/0/1) and the safe
  position (touching, not overlapping; the target if nothing was hit). Ending exactly in contact is not a hit.
  Starting inside a collider reports it at once with a zero normal and the start as safe position.
- No physics, sliding or response: the game decides. HelloSquare slides along walls by moving one axis at a
  time.
- `CollisionDebug.Draw(layer, collider|set, color)` draws 1-pixel outlines.
- The Core project disables implicit usings (they made `List<T>` ambiguous with `ZTX16.Collections.List<T>`).

## Level

- Level resource: `levels/<name>.level` (JSON). A level has logical layers; each layer has a unique name, an
  optional tilemap (required when it has Tile or Tile Region actors), a size in screens (`width`/`height`,
  1..16, default 1, i.e. multiples of 256×256 pixels) and actors in drawing order:
  ```json
  { "layers": [ { "name": "walls", "tilemap": "art", "width": 1, "height": 1, "actors": [
      { "id": "floor", "x": 0, "y": 0, "region": [16, 16, 32, 1], "collider": [0, 0, 256, 8] },
      { "id": "gem", "x": 40, "y": 40, "tile": 5, "rotation": 45, "pivot": [0.5, 0.5] },
      { "id": "hero", "x": 120, "y": 32, "sprite": "ship", "flipX": true, "scale": 2 },
      { "id": "exit", "x": 240, "y": 0, "collider": [0, 0, 16, 256] } ] } ] }
  ```
  An actor has an ID unique in the level, a position, an optional transform (`flipX`, `flipY`, `scale` as a
  number or `[x, y]`, `rotation`, `pivot`; same meaning as `Transform`), at most one visual — `tile` (ID),
  `region` (`[column, row from bottom, width, height]` in tiles of the layer's tilemap) or `sprite` (Sprite
  resource name) — and an optional `collider` `[x, y, width, height]` relative to its position.
- The build checks that layer tilemaps and actor sprites exist.
- Runtime transport: the platform serves the level as a flat stream of 32-bit values plus a string table
  (`level.value_count/value/float_value/string`, layout in `LevelFormat`); the Core library decodes it. This
  keeps the syscall surface small and the object model entirely in cartridge code.
- Core: `Level.Load(name)` creates mutable runtime state; the resource never changes and loading again gives
  a fresh copy. `Level`: `Name`, `LayerCount`, `GetLayer`, `FindLayer(name)`, `FindActor(id)`, `Colliders`.
  `LevelLayer`: `Name`, `Index`, `Tilemap`, `Width`/`Height` (pixels), `GetActor`, `ActorCount`, `Colliders`,
  `Rasterize(graphicsLayer, offsetX, offsetY)`. `Actor` (the Actor Runtime Reference): `Id`, `Layer`, `X`/`Y`
  + `SetPosition` (moves its collider by the same amount), `Transform`, `Visible`, `Visual` + `SetTile`,
  `SetTileRegion`, `SetSprite`, `ClearVisual`, `Sprite` (its own Sprite Instance, so an `AnimationPlayback`
  can animate it), `Collider` (settable/removable; the layer and level `Colliders` sets follow), `Draw`.
- `Rasterize` draws the visible actors in order and does not clear the target, so several logical layers
  compose into one Graphics Layer. Drawing is clipped to the target; when the logical layer is larger than
  the target Graphics Layer the cartridge gets a warning (`Machine.Warn`).
- `Machine.Warn(message)` (`machine.warn`) reports non-fatal problems. The runtime keeps distinct messages
  (`Machine.Warnings`, at most 256) and raises `Warned` once per message; the reference host prints
  `ZTX16: warning: …` to stderr.
- HelloSquare: the "stage" level has a `walls` layer (brick Tile Region actors with colliders, rasterized once)
  and a `gems` layer (tile actors with colliders, rasterized every frame); touching a gem hides it and removes
  its collider.

## Audio-1 — low-level audio hardware

- `Audio` (SDK, `audio.*` syscalls) is the flat hardware API; enums `Waveform`, `LfoWaveform`,
  `ModulationDestination` (Pitch, Volume), `ChannelState`, `FilterMode`, `EffectType`, `ProcessorUnit`,
  `ProcessorParameter`.
- **Timing and threads.** Control calls are validated at once on the runtime thread (bad channel/unit
  indices and non-finite numbers trap the cartridge; out-of-range
  numbers are clamped) and queued. The Audio Update phase of the tick applies the whole batch under the
  engine lock, so a tick's changes start together; calls made in Initialize or Render apply at the next Audio
  Update. The audio thread renders under the same lock. Read-backs (`GetChannelState`, `GetEffectivePitch`,
  `GetEffectiveVolume`, `GetLfoValue`, `GetAdsrValue`) return the state after the last rendered audio.
- **Channels.** Eight identical channels; each plays a sample, a wavetable or a built-in wavetable (Sine,
  Triangle, Saw, Reverse Saw, Square: 64-sample tables; Noise: a table refilled with deterministic xorshift values
  every cycle). Frequency 0.01..20000 Hz, volume 0..1, constant-power pan, mute (the channel keeps running), mixer
  volume. A channel without a source ignores NoteOn.
- **Voice state.** NoteOn starts or retriggers both ADSRs from their current level (wavetable phase resets only
  from Idle; a sample always restarts); NoteOff releases both; Stop is immediate. The channel's state is that of
  ADSR 1: its release ending → Idle.
- **Samples** play at 44.1 kHz × Playback Rate (0..64) with linear interpolation; one-shot by default
  (`UseSample` resets looping); reaching the physical end → Idle. `SetSampleLoop(loop, start, end)` (end −1 =
  sample end). **Wavetables**: 64 samples, linear interpolation, cyclic.
- **Modulation**, per channel: four sources (LFO 1, LFO 2, ADSR 1, ADSR 2, applied in that order) and a matrix of
  amounts — each source has an amount for each destination: Pitch and Cutoff (semitones, summed, each amount
  clamped to **±12**), Volume (a factor −1..1: LFO `v·(1 + a·lfo)`, ADSR `v·(1 − a + a·env)` for a ≥ 0,
  `v·(1 + a·env)` for a < 0), Pan, Resonance, FX 1 mix, FX 2 mix (−1..1, added). LFO 1 can also drive LFO 2's
  rate and depth (each multiplied by `1 + a·lfo1`). Defaults: ADSR 1 5 ms / 0 / 1 / 50 ms with Volume 1; the rest 0.
  A release lasts at least 5 ms. LFOs: Triangle, Saw, Reverse Saw, Square, Sine, 0.01..60 Hz, always running.
- **Channel filter**: stereo TPT state-variable, LP/HP/BP/Off (default Off), cutoff 20..20000 Hz (≤ 0.45 × output
  rate), resonance 0..1; ADSRs and LFOs move its cutoff. **FX slots** (2 per channel, default None): Chorus (Delay
  1..40 ms, Depth 0..20 ms, swings at 0.8 Hz, Mix), Delay (Time 1..1000 ms, Feedback 0..0.95, Mix), Reverb
  (Freeverb-style: 4 combs + 2 allpasses per side; Size, Decay, Mix). Buffers are made the first time an effect
  type needs them; changing the type clears them.
- **Mixer.** Per channel: mixer volume, mute, filter send (through the global filter or not), effect sends 1 and 2
  (0..1). One global filter and two global FX units; a global unit returns only the effect, at its Mix level.
- **Signal path.** source → ADSRs/volume/pan → channel filter → FX slot 1 → FX slot 2 → mixer volume → mute →
  (global filter if the send is on) + sends to the global FX → sum → master volume → safety limiter (instant
  attack, ~0.1 s release) → clamp to −1..1.
- **Resources.** Sample: project `.wav` (PCM 8/16/24/32-bit or float, any channel count/rate; the build
  downmixes, resamples linearly to 44.1 kHz and quantizes to signed 8-bit, max 60 s); cartridge i32 frame
  count + bytes; extract writes an 8-bit mono WAV. Wavetable: project `.wavetable` JSON
  `{ "samples": [64 integers −128..127] }`; cartridge 64 bytes.
- HelloSquare: gem chime (square, two notes), wall thud (noise), engine hum while moving (wavetable with its own LFO
  vibrato and low-pass), fanfare sample for the last gem, reverb from the song's mixer; M mutes (master volume 0).
- The high-level model (Instrument, Voice, allocator, Sequence, Song) is Audio-2, below.

## Audio-2 — instruments, voices, sequences and songs

- All of it is Core library code (`Music.cs`) on top of the Audio-1 syscalls. Instrument, Sequence and Song
  resources reach it as flat value streams through `data.value_count/value/float_value/string(type, name, …)`
  (`ValueStream`, layouts in `InstrumentFormat`, `SequenceFormat`, `SongFormat`).
- **Instrument** (`.instrument`): exactly one source (`waveform`, `sample` or `wavetable`), volume, pan,
  `adsr1`/`adsr2` (times and `amounts`), `lfo1`/`lfo2` (waveform, hz, `amounts`), `filter`, `fx1`/`fx2`, and for samples loop, rate
  and `baseNote`. The older keys `adsr`, `adsrTarget`, `adsrAmount` and `lfo1: { "pitch" }` still load. Applying
  an instrument configures the whole channel. Any instrument plays on any channel. Notes: MIDI numbers (C4 = 60,
  A4 = 69 = 440 Hz, equal temperament); a sample plays at `rate` on `baseNote` and is transposed by semitone ratios.
- **ChannelGroup**: eligible channels in preference order and a `StealPolicy` — `ByOrder` (default), `Oldest`
  (earliest current sound start), `Quietest` (lowest effective volume). `ChannelGroup.All()` is all eight; a voice
  without a group uses it.
- **Voice**: `Play(note)`, `PlayPitch(hz or rate)`, `ReleaseNote`, `Stop`, `SetVolume`/`SetPan` overrides,
  `StealLock`, `Channel`, `IsPlaying`. Allocation: a free channel first; otherwise the policy chooses among
  channels not held by a sounding steal-locked voice. **If every candidate is locked, `Play` returns false and
  nothing sounds** (the lock is never broken). A voice keeps its channel while nobody takes it, so repeated
  notes retrigger the same channel without reconfiguring; a newly acquired channel is fully reconfigured from
  the instrument. A sound started during the current tick counts as sounding although the hardware applies it
  at the Audio Update.
- **Sequence** (`.sequence`): instrument, `ticksPerBeat`, default `bpm`, `loop`, events `[note, length]`,
  `[note, length, gate]` (gate 1..length, default length), `["rest", length]`, `{ "volume": factor }`,
  `{ "instrument": name }` (the notes after it play that instrument; the voice or song channel is reconfigured).
  Strictly monophonic. **SequencePlayback** drives one Voice: `TimeScale` = Sequence Ticks per runtime tick,
  `SetBpm(bpm)` = `bpm × ticksPerBeat / 3600`. Each `Update` first runs the events due at the current position,
  then advances; NoteOff at `start + gate` comes before a note starting at the same time. `Finished` is true
  for one update; `Stop` releases the held note. Polyphony = several playbacks.
- **Song** (`.song`): `ticksPerBeat`, `bpm`, `length`, `loop`, `mixer` (master; per channel volume, mute, filter
  send, fx1/fx2 sends; the global filter and the two global FX units) and timed events — a sequence on a physical
  channel (null clears it). Older songs with LFO, filter or effect events are refused with a message that says
  where those belong now. The build checks that sequences exist. **SongPlayback** (`Play`, `Stop`, `Update`,
  `TimeScale`/`SetBpm`, `Controls(channel)`, `Finished`) sets the mixer up on `Play` and drives the named channels
  directly, without the allocator. Sequences inside a song follow the song's tempo, each in its own `ticksPerBeat`.
- **Stealing a song channel.** A song channel counts as occupied (never free) for the allocator, so voices
  take it only by stealing. While stolen the song has no control: its timeline continues, missed events are
  not replayed. When the stealing voice's sound has ended the song takes the channel back at its next update
  and restores the sequence's instrument; the mixer stays as it is. The song never steals back
  from a sounding voice.
- Mixing the low-level `Audio` calls with voices on the same channels is the game's responsibility: give
  effects and music separate channel groups.
- HelloSquare: effects are voices (chime and thud share channels 0–1, hum on 7, fanfare on 6); a looping
  three-part song (bass, arpeggio with an LFO wah on its own filter, lead with vibrato) plays on
  channels 2–4; M toggles it.

## Host launcher — ZTX16.exe

- The host assembly is now `ZTX16` (`ZTX16.exe`), a Windows GUI executable (`WinExe`) with an icon (the
  HelloSquare ship). Started from a terminal it attaches to that console (`AttachConsole`), so messages still
  appear there; otherwise errors go to an SDL message box (`HostShell.Error`).
- Arguments: a bare path is the cartridge (`ZTX16.exe game.ztx`; also drag-and-drop and "Open with");
  `--exe <file>` still works; `--diagnostic` runs the diagnostic program, which used to be the default.
  **Without a cartridge the host shows the system file dialog** (`SDL_ShowOpenFileDialog`, filter
  `*.ztx;*.ztxe`, starting in `cartridges/` next to the executable); cancelling exits with code 0.
- The window title is `<cartridge name> — ZTX16` (from the cartridge config).
- `tools/publish.ps1` publishes a single-file, self-contained, compressed `ZTX16.exe` (~39 MB; the .NET
  runtime and SDL3 inside, SDL3 is extracted on first start) to `dist/ZTX16/` and builds the samples into
  `dist/ZTX16/cartridges/`. `dist/` is ignored by git. Not trimmed (SDL3-CS and the VM use reflection-free
  code, but trimming is untested) and not code-signed.

## Storage and DeterministicRandom

### DeterministicRandom (Core, `Random.cs`)

- Pure cartridge code, no syscalls: **xoshiro128\*\*** (four 32-bit words of state), seeded by expanding the
  64-bit seed with **SplitMix64** (two outputs → four words; an all-zero state becomes {1,0,0,0}). The
  algorithm and the way each operation consumes it are platform contract: same seed + same calls = same
  results on every machine and version.
- Operations: `Next(min, max)` and `Next(max)` (lower-inclusive, upper-exclusive; Lemire multiply-and-reject,
  so no modulo bias; one or more 32-bit draws), `NextInt()` (raw 32 bits), `NextFloat()` (top 24 bits × 2⁻²⁴,
  [0, 1)), `NextFloat(min, max)` (returns `min` in the rare case rounding would give `max`), `NextBool()`
  (top bit), `Choice(T[])` / `Choice(List<T>)` (one `Next(count)`), `GetState()` / `SetState(int[4])` to save
  and resume. Empty ranges and empty collections stop the cartridge.
- Tests: the published xoshiro128\*\* vector (state {1,2,3,4} → 11520, 0, 5927040), an independent reference
  of SplitMix64 seeding and xoshiro128\*\*, frozen golden values (seed 2026, `Next(100)` × 10), VM = .NET for
  every operation interleaved over several seeds in Debug and Release, same seed → same / different seed →
  different, exact resume from a saved state, range and distribution checks.

### Storage

- `Storage` (SDK, `storage.*`): `Write(type, name, byte[])`, `Read` (null if missing), `Exists`, `Delete`,
  `TypeCount`/`TypeName(i)`, `Count(type)`/`Name(type, i)` (sorted ordinal), `IsPersistent()`. The Game ID
  namespace is implicit. Data is opaque.
- Rules and provisional limits: type and name 1..64 characters without control characters; entry ≤ 1 MiB;
  ≤ 1024 entries and ≤ 16 MiB per Game ID. Violations (and host I/O errors) trap the cartridge.
- Platform: `StorageSystem` validates and enforces limits over an `IStorageBackend`: `MemoryStorage` (tests,
  programs without a Game ID — not persistent) or `DirectoryStorage` (`root/<type>/<name>.entry`, names escaped
  so any valid name is a safe, case-distinct file name; write to `.tmp` then replace, so entries are never
  half-written). The reference host uses `%LOCALAPPDATA%/ZTX16/storage/<game id>/` for `.ztx` cartridges.
- `ISyscallContext` gained `ReadByteArray` and `NewByteArray` (8-bit arrays cross the ABI).
- Serialization is a separate Core layer: `ByteWriter` / `ByteReader` (little-endian byte, bool, int, long,
  float as exact IEEE bits, string as length + UTF-16 code units with −1 for null, byte arrays). `FloatBits`
  converts float ↔ bits by arithmetic only (the VM has no reinterpret instruction); NaN becomes 0x7FC00000.
- HelloSquare keeps its launch count and best all-gems time in the `save/progress` entry, and from the second
  launch scatters the gems over free spots with `DeterministicRandom(launch number)`.

## Editors-1 — the ZTX16 environment and the Console

- **System apps are cartridges.** The Console (and later the editors) are C# projects in `apps/`, built by
  `ztx16c` like any cartridge and shipped in `system/` next to `ZTX16.exe` (the host build copies them there).
  The host gives exactly these apps the authoring capabilities; cartridges never get them.
- **Authoring capabilities = named syscalls** (SDK namespace `ZTX16.Authoring`): `Workspace` (virtual file tree),
  `Projects` (is_project, create, build, output, last_cartridge, extract, run) and `Apps` (count, name, launch,
  request, message, back, version). They are implemented for every session (the "every SDK syscall is
  implemented" check still holds) but are added to the syscall table only of a session with an
  `AuthoringContext`; a cartridge importing them fails to link (`LinkException`).
- **Workspace** (`Platform.Authoring.Workspace`): one host directory (default `Documents/ZTX16`, `--workspace`)
  seen as `/…` paths; `.`/`..`, drive letters, backslashes and invalid names are rejected, everything resolves
  inside the root. User-caused problems are results (error text, null, false), never exceptions; writes go
  through a temporary file.
- **AppEnvironment** (`Platform.Authoring`): the Console and editors are persistent sessions; at most one user
  cartridge runs; one app is active (input, ticks, rendering, audio). Switches requested during a tick happen
  after it. A cartridge that exits or fails returns to the app that ran it (a failure message is queued for it,
  `Apps.Message`); a failing system app is closed; the Console exiting or failing ends the environment. F12
  (host) returns to the Console, stopping a running cartridge.
- **Project tools in the host**: the host references the toolchain (`ProjectTools`: Create, Build, Extract) and
  builds in-process with Roslyn. `ZTX16.exe --build <project>` builds without the .NET SDK. For the single-file
  executable, `tools/publish.ps1` ships `core/` and reference assemblies in `ref/` (CoreLib, System.Runtime,
  ZTX16.Sdk), which the toolchain uses when bundled assemblies have no location.
- **Text input**: `Input.GetText()` (characters typed this tick, from SDL text input events, following the
  keyboard layout) and `Input.WasKeyTyped(key)` (pressed or auto-repeated). Both are queued and applied at the
  start of the tick like all input.
- **Core `Strings`**: Sub, IndexOf, LastIndexOf, Contains, StartsWith/EndsWith, Trim, ToLower/ToUpper,
  EqualsIgnoreCase, Split, Words (quotes group words), Join, Replace, PadLeft/PadRight, Repeat, TryParseInt —
  built on the VM's string primitives (length, indexing, comparison, concatenation). VM limitation noted:
  `string.Empty` and other BCL fields are not supported (use `""`).
- **Console** (`apps/Console`): 32×32 text screen, line editing (cursor, Home/End, Backspace/Delete with
  repeat), command history (Up/Down), Tab path completion, scrolling (PgUp/PgDn, wheel). Commands: DIR/LS,
  CD, MD, RD [/S], DEL, REN/MOVE, COPY, TYPE, NEW, BUILD, RUN (project directory or .ztx), EXTRACT, EDIT
  (launches the editor for the file type when installed), APPS, DO (script: one command per line, `#`
  comments, no nesting; `.zcmd`), ECHO, VER, CLS, HELP, EXIT. Typing a `.ztx` or `.zcmd` name runs it.
- **Booting**: `ZTX16.exe` without a cartridge starts the environment when `system/console.ztx` exists (else the
  file picker, as before); with a cartridge it runs just that cartridge.

## Editors-2 — the code editor (IDE)

- `apps/Code` (system app `code`): toolbar **EXPLORER · SAVE · SAVE AS · NEW · COMPILE · LOG · FIND · RUN** over a
  C# editor. Opened from the Console with `EDIT <file>` (.cs, .json, .zcmd, .txt) or `ZTX16.exe --edit <path>`.
- Text: 3×5-pixel `small` font (advance 4, line height 7; a Font resource in the app), 59 columns × up to 33
  rows, line-number gutter, current-line highlight, horizontal scrolling. Syntax colouring (keywords, built-in
  types, strings/chars incl. verbatim, comments incl. block comments across lines, numbers, preprocessor) is
  cached per line and rebuilt only from the first changed line.
- Editing: typing, Enter with auto-indent (one level deeper after `{`, `}` dedents), Backspace removes a whole
  indentation level, Tab/Shift+Tab (indent/outdent selected lines), selection with Shift and mouse drag,
  Ctrl+A/C/X/V on the host clipboard, Ctrl+Z/Ctrl+Y (snapshot undo, typing grouped), Ctrl+arrows by word,
  Home (smart), Ctrl+Home/End, PgUp/PgDn, wheel.
- Files: EXPLORER browses the workspace (directories, projects marked [P], .cs/.json/.zcmd/.txt/.md; bin/obj
  hidden; Enter/double-click opens, Backspace goes up). Opening another file (Explorer, Log, Console EDIT)
  while the current one has unsaved changes shows **"Save this file?" Y/N** (Esc cancels; Y on an untitled file
  asks for a name first). SAVE AS / an untitled SAVE ask for a workspace path; NEW starts an untitled file;
  EDIT of a missing file starts it empty under that name.
- COMPILE (F6) saves, builds the project that contains the file and parses the compiler output
  (`file(line,col): error|warning CODE: text`) into the LOG panel (errors red, warnings yellow; click jumps to
  the place, opening the file if needed); problem lines are marked in the gutter and their message is shown in
  the status bar. RUN (F5) compiles and runs the cartridge; it returns to the editor when it ends.
  FIND (Ctrl+F; Enter/F3 next) searches case-insensitively, wrapping, and selects the match.
- Platform additions: compiler **warnings** of the project's own code are now part of the build output (and
  of the error report); `string.substring` / `string.index_of` syscalls make `Strings.Sub`/`IndexOf` single
  allocations; the host clipboard for system apps (`Apps.GetClipboard`/`SetClipboard`, `IClipboard`, SDL in the
  host, in-memory otherwise); the build output shows workspace paths instead of host paths.
- Boot and switching (follow-up): the environment opens in the code editor, which opens `/PlatformerDemo/code/Game.cs`, the
  default project (or, without it, the last file of the previous session, kept in its Storage). The host embeds
  `samples/PlatformerDemo` (resources `demo/...`) and unpacks it into the workspace whenever the folder is missing;
  the Font, Level and Sound editors also pick it as their first project. Host keys **F1** = Console, **F2** = code editor (`AppEnvironment.SwitchTo`;
  a running cartridge is stopped; F12 still returns to the Console). The standard project template is now the
  Hello World cartridge (text, a square moved with the arrows, Escape exits).
- `tools/publish.ps1` refuses to start (changing nothing) while `dist/ZTX16/ZTX16.exe` is running; before, a
  locked executable left `dist` without its `system/`, `core/` and `ref/` folders, so the exe fell back to the file
  picker.
- **ZTX16.exe works alone** (follow-up): the host embeds the system apps (`system/*.ztx`), the core library sources
  (`core/*.cs`) and the reference assemblies (`ref/`: CoreLib and System.Runtime of the SDK's bundled runtime,
  ZTX16.Sdk). A `system/` folder next to the executable still takes precedence (replacement apps); otherwise the
  embedded apps run. When the toolchain files are not next to the executable, they are unpacked once per host
  build into `%LOCALAPPDATA%/ZTX16/toolchain/<module id>/`. `tools/publish.ps1` now produces just `ZTX16.exe`
  (~52 MB) plus `cartridges/`.

## Editors-3 — completion, semantic colours and live errors

- `ZTX16.Toolchain.CodeIntelligence` (Roslyn): for a project file and the editor's unsaved text it builds the
  same compilation as a build (other files and the core library cached, only the edited file re-parsed) and
  answers: **diagnostics** of that file (`SemanticModel.GetDiagnostics`: errors and warnings; whole-compilation
  warnings such as unused fields appear only in a real build), **name kinds** for every identifier (type, method,
  property, field, local, parameter, namespace, enum member, event, constant) and **completion** at a position:
  after `.` the members of the namespace, type (static) or expression type (instance, extension methods);
  otherwise the symbols in scope (BCL namespaces/types outside `ZTX16` hidden) plus C# keywords; nothing inside
  comments and strings. `object`/`ValueType`/`Enum` members are hidden; overloads collapse into one item.
- Platform: `ICodeAnalysis` (host implementation in `HostCodeAnalysis`); authoring syscalls `code.analyze` /
  `code.analysis_ready` / `code.problems` / `code.colors` (an `int[]`) and `code.complete` / `code.completion_ready`
  / `code.completion`. Requests run with `Task.Run`; the app polls, so the editor never waits; one request of each
  kind at a time. `ISyscallContext.NewInt32Array`.
- Code editor: ~0.3 s (18 ticks) after the last change the text is analysed; results recolour names (types cyan,
  methods yellow, locals/parameters ice, enum members/constants lavender) and draw dotted underlines under the
  exact problem ranges (errors red over warnings yellow); problem lines are coloured in the gutter, the message
  under the cursor shows in the status bar, which also counts live errors and warnings (`1E 0W`).
- Completion popup: opens after `.`, while typing an identifier, or with Ctrl+Space; filters as you type
  (prefix matches first, then substring matches); Up/Down/PgUp/PgDn choose, Enter or Tab inserts, Esc closes
  (and suppresses the automatic popup until the word ends); the selected item's signature shows in the status
  bar; items carry a kind letter (T type, M method, P property, F field, L local, A parameter, N namespace,
  E enum member, V event, K keyword, C constant).
- Completion behaviour (follow-up): the popup opens by itself from the **first character** of a word (classes,
  fields, methods, locals in scope), immediately after `.`, or with Ctrl+Space (any length). **Tab or a mouse
  click** inserts the proposal — and so does **Enter** (it then starts no new line); Up/Down/PgUp/PgDn choose,
  the wheel scrolls the list; Esc closes it. After Esc or accepting, the automatic popup stays
  closed only for that word (its line and start column), so the next word opens it again. The word being typed is
  never proposed to itself (it can parse as a declaration, e.g. `Inp Gra`). Find: F3 next, F2 or Shift+F3
  previous (Shift+Enter in the find bar); the host leaves F2 to the editor when the editor is active.
- **Bracket pairs**: with the cursor next to `(` `)` `{` `}` `[` `]` (the one after the cursor first) or a single
  bracket selected, it and its partner get a steel background; a bracket without a partner gets a red one.
  Matching uses the highlighter's spans, so brackets inside strings, characters and comments are skipped; the
  search is cached per cursor position and text revision and covers up to 3000 lines.

## Editors-4 — graphics editor (tilemaps and palettes)

- `apps/Graphics` (system app `graphics`; Console `EDIT file.png|.pal`, `ZTX16.exe --edit /path.png`). Layout after
  the agreed sketch: toolbar **OPEN · SAVE · SAVE AS · IMPORT · EXPORT** (file name / messages on the right); left
  column: **main screen** (the selected tile or tile region, zoomed to fit, 2–16×; wheel zooms; scrollbars when the
  region is larger), **palette** (32 swatches, MENU: edit colour, load, save, save as), **tools** (brush, eraser,
  fill, pipette, select; actions copy, paste, flip H, flip V, rotate), **tool settings** (brush size, fill area /
  all of a colour, paste transparency, grid); right: the whole **256×256 tilemap** with scrollbars, where a click or
  drag selects a tile region. The animation area (timeline, frames) is reserved for the next stage.
- Painting: left button primary colour, right button secondary; strokes follow the mouse with Bresenham lines;
  fill is 4-connected (or every pixel of the colour) inside the region; tools work inside the region; select drags
  a pixel rectangle; copy takes the selection (or the whole region); paste floats under the mouse in either the main
  screen or the tilemap and is placed with a click (index 0 transparent or solid); flips and 90° rotation apply to
  the floating paste, the selection or the region. Undo/redo: 40 snapshots. Keys: B E F I S, Ctrl+C/X/V/Z/Y/S/O,
  Del, [ ] size, G grid, H V R, arrows move the region, Esc.
- The interface uses the edited palette itself, so its colours are chosen from the palette (greys preferred for
  backgrounds and text, the most saturated bright colour as accent) and follow edits. Index 0 shows as a
  checkerboard. Opening an image inside a project loads that project's `palettes/default.pal`.
- Platform additions: `Graphics.DrawPixels` (a ColorIndex array rectangle, scaled 1–64×, optionally skipping index 0
  — one call draws a whole view); authoring `images.*` (load/save tilemap PNGs in the workspace; import the PNG chosen
  in a host dialog — any common PNG: grey, RGB, RGBA, indexed — mapped to the nearest palette colours, transparent →
  0; export to the chosen file) and `apps.open_dialog` / `apps.save_dialog` / `apps.dialog_state` / `apps.dialog_name`
  (SDL file dialogs; the app never sees host paths, only the chosen file's name). `PngImport` in the cartridge library.

## Function keys and the help app

- Host keys in the environment (also out of a running cartridge, which is then stopped): **F1 help**, **F2 Console**,
  **F3 code editor**, **F4 graphics editor**, **F5 sound editor**, **F6 font editor** (F12 still = Console). A system
  app that is not installed yet sends the user to the Console with a note (`AppEnvironment.Notify`).
- The code editor's own keys moved off the function keys: **Ctrl+B** compile, **Ctrl+F5** compile and run,
  **Ctrl+F3 / Ctrl+Shift+F3** find next / previous.
- `apps/Help` (system app `help`, F1): the API reference — types on the left, the selected type with its members
  (signature and summary, word-wrapped) on the right; typing filters types by name or by member name; wheel,
  PgUp/PgDn scroll; Esc clears the search, then goes back.
- `ZTX16.Toolchain.ApiReference` generates it with Roslyn from the core library sources and the SDK (its XML
  documentation through a small `DocumentationProvider`): public `ZTX16.*` types and members (constructors, fields,
  properties, events, methods), summaries as plain ASCII text; `[EditorBrowsable(Never)]` plumbing is hidden. Served
  by `code.reference` (`ICodeAnalysis.ApiReference`); the host embeds `ZTX16.Sdk.xml` next to the reference
  assemblies so the single-file executable has it too.

## Graphics editor controls and the system mouse arrow

- Main screen 80×76 at the top left with a vertical **zoom slider** (1–16×, bottom to top) to its right; the wheel
  still zooms. Under it the **AREA** row: 1 2 4 8 16 32 select an N×N-tile region at the current position (zoomed to
  fit). Tool settings, rewritten as clickable buttons: tool name and **GRID** toggle; brush and eraser have **square /
  circle** shape buttons and a **size slider** 1–8 (round: cells inside the circle, sizes 1–2 are squares; the
  cursor preview outlines the exact shape); fill **AREA / COLOR**; select/paste **0 CLEAR / SOLID**.
- **Tooltips**: resting the mouse ~⅓ s on a tool (name and key), a palette swatch, an AREA button, the zoom slider
  or a setting shows a label next to the cursor.
- **System mouse arrow**: the host draws a black-and-white pixel arrow over the composed frame (every app, scaled
  with the display) and hides the OS cursor while it is over the display (the OS cursor shows on the letterbox
  borders and outside the window). `Input.SetCursorVisible(bool)` / `Input.IsCursorVisible()` (syscalls
  `input.set_cursor_visible`, `input.cursor_visible`; per session, default visible) let a cartridge hide it to draw
  its own cursor.

## Graphics editor: NEW menu, modes, tile regions, sprites and animations

- **Tile Region resource** (`regions/*.region`, `ResourceType.Region = 12`): JSON `{ "tilemap", "x", "y", "width",
  "height" }` in tiles, lower-left origin, inside the 64×64-tile tilemap. Built, validated (the tilemap must exist),
  extracted; runtime `Regions.Tilemap/X/Y/Width/Height` (syscalls `region.*`) and Core `Tiles.DrawRegion`. Directory
  categories missing from an older `config.json` now fall back to their standard directory, so existing projects
  pick up `regions/`.
- **`.anim` preview sprite**: the editor also writes `tilemap`, `width` and `base` (the sprite's tile IDs) into
  animation files; the build ignores them. Animations without them preview as one row built from frame 0.
- Authoring syscalls `assets.load/tilemap/error/save_region/save_sprite/save_animation` (`Assets` in the SDK,
  `AssetCodec` in the platform) exchange these files as flat integer arrays, since the VM has no JSON.
- Toolbar **NEW** (dropdown): new tilemap (EMPTY or COPY of the current one), tile region, sprite, animation. The
  form replaces the palette: NAME (typed), PATH (click: the explorer in folder mode, "[ USE THIS FOLDER ]"), OK /
  CANCEL (Enter / Esc). For regions, sprites and animations the **rectangle tool** appears on the tilemap: four
  corner points joined by lines; drag a corner (the opposite one stays) or drag a new rectangle. Defaults: the
  project's `tilemaps/ regions/ sprites/ animations/` folder.
- **Mode panel** (bottom left): MAP · RGN · SPR · ANIM. A tab opens a chooser over the left column: "+ NEW", the
  files of that kind in the project folder, "OTHER FOLDER...". Opening an asset also opens the tilemap it names
  (asking to save changes first). Under the tabs: the file name (`*` = unsaved) and the mode's tools.
  - MAP: pixel editing only; on the tilemap a drag inside the selected tile area moves it (whole tiles), a click
    without a drag selects one tile. RGN: SELECT (rectangle tool), SAVE; the region is the main screen's area.
  - SPR: SELECT (re-picks the sprite's tiles from a rectangle), SWAP (click a sprite tile in the main screen, then a
    tilemap tile), SAVE. The main screen shows the composed sprite (painting happens in MAP or RGN).
  - ANIM: timeline (one cell per tick, scroll with the wheel or the bar under it, click/drag to scrub, drag a keyframe (not the first) to move it between its neighbours; keyframes,
    frame 0, the played range), transport: previous frame (also below 0, no keyframe), stop/reset, play/pause
    (first to last keyframe, one tick per frame), to the end, next frame, LP loop; then SWAP, DEL (delete the
    keyframe), SAVE. SWAP on a frame without a keyframe creates one with the current tile state; a keyframe made at
    a negative frame becomes frame 0 and the others shift. Saved as frames whose durations are the gaps between
    keyframes (the last keeps the file's last duration, 1 for new animations), each with the full tile state.
- Ctrl+S / SAVE saves the tilemap if changed and the current asset.

## Tiles of 4×4 pixels; the editor's tools in every mode

- **Tiles are 4×4 pixels** platform-wide: a tilemap (still 256×256 pixels) has 64×64 tiles, tile IDs 0..4095
  (`id = row * 64 + column`, row 0 at the bottom). Constants: `Graphics.TileSize`, `Graphics.TilemapTiles`,
  `Graphics.MaxTileId` (SDK) and `TilemapFormat.TileSize/Tiles/TileCount` (toolchain). Sprites up to 64×64 tiles,
  regions and level regions inside 64×64, font glyphs 1..8 tiles per side (default advance/line height follow
  the 4-pixel tile), animations index up to 4095 sprite tiles. The built-in 8×8 system font uses 2×2-tile glyphs.
- Converted: HelloSquare (`ship.sprite` 4×4 tiles, `engine.anim` swaps of 2×2 blocks, level regions doubled, gems as
  2×2 regions) and the system apps' `small.font` (glyphs 2×2 tiles from tile 3968). Projects made with 8-pixel
  tiles need the same doubling: tile (c, r) becomes tiles (2c..2c+1, 2r..2r+1).
- Graphics editor: tile grid, regions (AREA 1..32 tiles), the rectangle tool and SWAP work on 4-pixel tiles.
  The main screen's tools (brush, eraser, fill, pipette, select, copy/paste, flips, rotate) work in all modes on
  a **canvas** (`Canvas.cs`): the region's pixels, or the sprite as shown — painting a sprite or an animation frame
  edits the tilemap tiles it uses. **SWAP** selects a block of sprite tiles (click or drag in the main screen,
  outlined) and replaces it with the tilemap block clicked; the tilemap shows the tiles the selection uses now and,
  under the mouse, the block a click would put in.

## Screen size per cartridge

- The project config has `"screen": { "width": W, "height": H }` (each side 64..512 in steps of 8; 384×256 when
  absent). The config travels inside the cartridge, so the host reads the size when it loads one
  (`LoadedProgram.ScreenWidth/ScreenHeight`) and creates the session's `GraphicsSystem(width, height)`.
- Layers are measured in screens of that size (`ResizeLayer`, level layer sizes); `Compose`/`ConvertToArgb`
  work on W×H. The SDK constant `Graphics.ScreenSize` is replaced by `Graphics.ScreenWidth` / `ScreenHeight`
  (syscalls `graphics.screen_width/height`), since the size is known only at run time.
- Host: the texture, the logical presentation, the mouse Y flip and the cursor follow the active session; when the
  size changes the window is resized (not in fullscreen) to the size times the scale, capped near 1024 pixels.
  The system apps (Console, editors) use the default 384×256.
- Console **SCREEN** shows the current project's size; **SCREEN 320x180 [dir]** writes it to the config
  (authoring syscalls `projects.screen` / `projects.set_screen`); BUILD or RUN uses it.
- **Layout** (`TilemapView.cs`): the editor always works on the tilemap; the region, sprite or animation frame in
  the work area is a view of its tiles (a sprite's tiles need not be adjacent). Two places: the small panel at the
  top left (0, 168, 80×76) and the big area (93, 5, 151×240), each with scrollbars and a zoom slider. By default
  the tilemap is in the panel (zoom 1..8×, slider or wheel around the cursor) and the work area in the big area
  (centred at the largest zoom that fits, 1..32×, tile grid with G); the toolbar's swap button or Tab exchanges them.
- **Tile block**: clicks and drags on the tilemap pick a block of tiles. In MAP mode it is the work area's content;
  in RGN, SPR and ANIM it is a separate pick that leaves the region, sprite and animation alone (they change only with
  SELECT and SWAP; the region shows as a steady outline). The AREA buttons (1..32 at x 2 + i·10) and the arrows size and
  move that block.
- **Tile copy / paste**: COPY takes the block's pixels; PASTE stamps them once, snapped to tiles and kept inside the
  tilemap, at the next click on the tilemap, which then selects the pasted block (undoable; Esc or a right click
  cancels; PASTE again for another copy). The block is one tile (click) or a rectangle of tiles (drag). Ctrl+C / Ctrl+V with the mouse
  over the tilemap do the same.
- **TRANSFORM** tool (T, `Transform.cs`): moves and scales the selected area. In the work area: the pixel selection (a
  drag elsewhere selects, as SELECT does); on the tilemap: the tile block, in whole tiles. Drag inside to move, drag a
  corner handle to scale (nearest pixel; a small area moves from inside and its handles are grabbed just outside).
  The pixels are lifted on the press (their place becomes 0) and put down on the release as one undo step; the
  target becomes the selection / tile block. In the work area 0 CLEAR / SOLID decides whether 0 pixels overwrite.
- **Animation timeline** (`AnimTimeline.cs`): SEL and a drag, Shift+drag or a right drag selects a range (accent band, the
  handle on its last frame); dragging that last frame stretches or compresses the range: keyframes inside scale from
  its first frame (keys landing on the same frame merge, the later state wins), keyframes and the end after it shift.
  Drags continue outside the panel and scroll past its ends; Esc clears the range. **Playback speed** 1..1000 % (SPD slider in steps 1 2 5 10 25 50 75 100 125 150 200 300 400
  500 750 1000, the wheel over it ±1, Shift ±10): each tick advances speed/100 frames with the remainder carried.
- **Flip and rotate** work only on a pixel selection or a floating paste; without one their icons are dimmed.

## Sound editor (F5, `apps/Sound`)

- One app works on one project's audio resources: instruments ("sounds"), sequences ("loops" and sequencer
  "patterns"), songs, samples and wavetables. Screens:
  - SONG: eight channel lanes; below them loops, sounds and kits.
  - LOOP: a piano roll.
  - SEQ: a step sequencer (patterns and kits).
  - SOUND: everything about one sound, on two pages:
    - MAIN: pick ADSR 1, ADSR 2, LFO 1 or LFO 2. On the left are its settings (ADSR times, or LFO shape and speed).
      On the right is a slider for each parameter it moves (pitch, volume, cutoff, pan, resonance, FX mixes; LFO 1
      also moves LFO 2 speed and depth). Below them is the source (a built-in wave, a sample or a wavetable) with
      its settings.
    - FX: the filter and two effects.
  - A right click on any slider or fader opens a box to type its number.
  - MIXER: channel strips, global filter, two global effects, master.
  - SAMPLE: record, make and edit samples.
- Files: `Model.cs`, `ModelSong.cs` (data, load, save, lanes to song events), `Engine.cs` (plays unsaved data by the
  runtime's rules, applies the song's mixer at once), `Ui.cs` (immediate controls), `App.cs` (toolbar, windows,
  piano), `Presets.cs` and one file per screen.
- Platform: `SoundCodec` and the authoring syscalls `sounds.*` (SDK `Sounds`): resources as flat integer arrays,
  fractions × 10000; live samples and wavetables from memory; import and export through the host's file dialogs;
  the microphone (`mic_start`, `mic_level` each tick, `mic_stop`) through the host's `IMicrophone` (SDL3 recording
  device, 44.1 kHz mono, at most 60 s); `process` (crop, delete, reverse, normalize, pitch, fades of a part) and
  `make_sample` (the ready-made samples, made by `SampleTools`) — sample work runs on the platform because the VM is
  too slow for loops over whole samples.
- **Piano** on every screen: Z S X D C V G B H N J M from C of the octave, Q 2 W 3 E R 5 T 6 Y 7 U I 9 O 0 P an octave
  higher. The toolbar's − OCT + buttons (or Up/Down) move it by an octave; Space plays, Esc stops (then leaves). On SEQ,
  and on SONG with a kit chosen, the white keys play the tracks (Z X C V B N M Q = tracks 1..8).
- **Numbers can be typed**: a click on a slider's number or a cell opens a field; Enter (or a click elsewhere) keeps
  it, Esc drops it. Values are clamped (pitch and cutoff levels ±12 semitones, the others ±1).
- **Sequencer patterns** are loops with tracks (editor key `tracks` in the `.sequence`: sound, note, volume). Their
  notes may each have their own sound: saved as instrument change events. A pattern is one choke group: a step holds
  one hit and every hit lasts until the next one. LOAD KIT / SAVE KIT use kits (built-in `drums`, or the project's
  own in `<project>/sound.kits`).
- **Recording into a song**: click a channel's name, choose a sound — or a kit — below, press play and play the keys.
  Stopping makes a loop (`take00`, …) on that channel. **A part to repeat**: drag over the bar numbers (PART turns it
  on and off, a right click clears it). While a part repeats, each new pass that you play into replaces the last take,
  and the take fills exactly that part.
- **Built-in presets** (NEW → PRESET SOUND / PRESET LOOP): sample sounds (kick, snare, clap, hihat, openhat, tom,
  crash, rim, piano, guitar, bass, strings — their samples are made and added to the project) and wave sounds
  (synbass, lead, pad, pluck, bell, organ, wobble); loops (drum beat, four on the floor, bass line, piano chords,
  guitar riff, arpeggio, pad, melody, synth bass, wobble bass) bring the sounds they use.
- **SAMPLE**: choose a project sample, record from the microphone, or take a READY one; IMPORT puts another sample in
  at the selection (or at the end). Drag selects a part; SLICE (part → new sample), CROP, DELETE, REVERSE, NORMAL,
  FADE IN, FADE OUT, PITCH ± semitones; UNDO goes back one step; SAVE writes into the project sample, SAVE AS makes a
  new sample with a sound. The keyboard plays what is on the screen (C4 = as recorded).
- Editor keys `color`, `beats` and `tracks` in `.sequence` / `.song` are ignored by the build.
- Not yet: undo of sound and mixer settings, rendering a song to WAV, resources in subfolders.
