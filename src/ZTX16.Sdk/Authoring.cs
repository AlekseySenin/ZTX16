namespace ZTX16.Authoring;

// Authoring capabilities. Only the system apps of the ZTX16 environment (the Console and the editors) can use
// these syscalls: a normal cartridge that calls them fails to load, because they are not in its syscall table.

/// <summary>
/// The user's authoring storage as a virtual file tree. Paths are absolute: <c>/MyGame/code/Game.cs</c>
/// (no <c>.</c> or <c>..</c>). Problems are returned (an error message, null or false), never thrown.
/// </summary>
public static class Workspace
{
    /// <summary>Entries of a directory, one per line; directories end with '/'. Null if not a directory.</summary>
    [Syscall("workspace.list")]
    public static string? List(string path) => throw new NotInVmException();

    /// <summary>True if a file or directory exists.</summary>
    [Syscall("workspace.exists")]
    public static bool Exists(string path) => throw new NotInVmException();

    /// <summary>True if the path is a directory.</summary>
    [Syscall("workspace.is_directory")]
    public static bool IsDirectory(string path) => throw new NotInVmException();

    /// <summary>Size of a file in bytes, or −1.</summary>
    [Syscall("workspace.size")]
    public static long Size(string path) => throw new NotInVmException();

    /// <summary>Creates a directory and missing parents. Returns an error message, or "" on success.</summary>
    [Syscall("workspace.create_directory")]
    public static string CreateDirectory(string path) => throw new NotInVmException();

    /// <summary>Deletes a file or a directory (non-empty only if recursive). Returns an error message or "".</summary>
    [Syscall("workspace.delete")]
    public static string Delete(string path, bool recursive) => throw new NotInVmException();

    /// <summary>Moves or renames. Returns an error message or "".</summary>
    [Syscall("workspace.move")]
    public static string Move(string from, string to) => throw new NotInVmException();

    /// <summary>Copies a file or directory tree. Returns an error message or "".</summary>
    [Syscall("workspace.copy")]
    public static string Copy(string from, string to) => throw new NotInVmException();

    /// <summary>A text file (UTF-8), or null.</summary>
    [Syscall("workspace.read_text")]
    public static string? ReadText(string path) => throw new NotInVmException();

    /// <summary>Writes a text file (UTF-8). Returns an error message or "".</summary>
    [Syscall("workspace.write_text")]
    public static string WriteText(string path, string text) => throw new NotInVmException();

    /// <summary>A file's bytes, or null.</summary>
    [Syscall("workspace.read_bytes")]
    public static byte[]? ReadBytes(string path) => throw new NotInVmException();

    /// <summary>Writes a file. Returns an error message or "".</summary>
    [Syscall("workspace.write_bytes")]
    public static string WriteBytes(string path, byte[] data) => throw new NotInVmException();
}

/// <summary>Project operations: create, build, extract and run.</summary>
public static class Projects
{
    /// <summary>
    /// One setting of a project's config by key: <c>name</c>, <c>gameId</c>, <c>version</c>, <c>screen</c>
    /// ("WIDTHxHEIGHT"), <c>tps</c> (ticks per second), or <c>dir:</c> + a category (e.g. <c>dir:tilemaps</c>: its folder).
    /// "" if there is no such project or key.
    /// </summary>
    [Syscall("projects.get")]
    public static string Get(string path, string key) => throw new NotInVmException();

    /// <summary>
    /// Changes one setting of a project's config (keys as for <see cref="Get"/>); the config is validated and saved. A new
    /// folder for a category also moves the old folder there. Returns an error message or "".
    /// </summary>
    [Syscall("projects.set")]
    public static string Set(string path, string key, string value) => throw new NotInVmException();

    /// <summary>The folder categories of a project config, one per line (code, palettes, tilemaps ...).</summary>
    [Syscall("projects.categories")]
    public static string Categories() => throw new NotInVmException();

    /// <summary>True if the directory holds a project (a <c>ztx16.project.json</c>).</summary>
    [Syscall("projects.is_project")]
    public static bool IsProject(string path) => throw new NotInVmException();

    /// <summary>Creates a project in a new or empty directory. Returns an error message or "".</summary>
    [Syscall("projects.create")]
    public static string Create(string path, string name) => throw new NotInVmException();

    /// <summary>Builds a project into <c>bin/&lt;name&gt;.ztx</c>. See <see cref="Output"/> and <see cref="LastCartridge"/>.</summary>
    [Syscall("projects.build")]
    public static bool Build(string path) => throw new NotInVmException();

    /// <summary>The last build's summary, or its errors.</summary>
    [Syscall("projects.output")]
    public static string Output() => throw new NotInVmException();

    /// <summary>Virtual path of the cartridge the last successful build wrote.</summary>
    [Syscall("projects.last_cartridge")]
    public static string LastCartridge() => throw new NotInVmException();

    /// <summary>Extracts a cartridge into a project directory. Returns an error message or "".</summary>
    [Syscall("projects.extract")]
    public static string Extract(string cartridge, string path) => throw new NotInVmException();

    /// <summary>
    /// Runs a cartridge file, or builds and runs a project directory. The cartridge becomes the active app after
    /// this tick; when it ends, this app is active again. Returns an error message or "".
    /// </summary>
    [Syscall("projects.run")]
    public static string Run(string path) => throw new NotInVmException();

    /// <summary>The project's screen size as "WIDTHxHEIGHT", or "" if <paramref name="path"/> is not a project.</summary>
    [Syscall("projects.screen")]
    public static string Screen(string path) => throw new NotInVmException();

    /// <summary>Sets the project's screen size in its config (each side 64..512 in steps of 8). Returns an error message or "".</summary>
    [Syscall("projects.set_screen")]
    public static string SetScreen(string path, int width, int height) => throw new NotInVmException();
}

/// <summary>The environment's apps: switching between the Console and the editors.</summary>
public static class Apps
{
    /// <summary>
    /// The current project's workspace path: the project opened at start, then the one the Console went into or created
    /// last. The project settings (F8) edit it.
    /// </summary>
    [Syscall("apps.project")]
    public static string Project() => throw new NotInVmException();

    /// <summary>Makes a project the current one. False if <paramref name="path"/> is not a project.</summary>
    [Syscall("apps.set_project")]
    public static bool SetProject(string path) => throw new NotInVmException();

    /// <summary>Number of system apps.</summary>
    [Syscall("apps.count")]
    public static int Count() => throw new NotInVmException();

    /// <summary>Name of a system app.</summary>
    [Syscall("apps.name")]
    public static string Name(int index) => throw new NotInVmException();

    /// <summary>
    /// Switches to a system app after this tick (starting it if needed) and hands it <paramref name="request"/>
    /// (for example a file to open). False if there is no such app.
    /// </summary>
    [Syscall("apps.launch")]
    public static bool Launch(string app, string request) => throw new NotInVmException();

    /// <summary>The pending open request for this app ("" if none); reading it clears it.</summary>
    [Syscall("apps.request")]
    public static string Request() => throw new NotInVmException();

    /// <summary>How many times this app has become the active one; a change means the user came back to it.</summary>
    [Syscall("apps.activations")]
    public static int Activations() => throw new NotInVmException();

    /// <summary>The next message from the environment for this app ("" if none), e.g. why a cartridge stopped.</summary>
    [Syscall("apps.message")]
    public static string Message() => throw new NotInVmException();

    /// <summary>Returns to the app that launched this one (the Console if none) after this tick.</summary>
    [Syscall("apps.back")]
    public static void Back() => throw new NotInVmException();

    /// <summary>
    /// Applies the settings file "/.settings" at once (after the Settings app saved it): the function keys, and a new
    /// screen size for every system app (this one draws its next frame at that size).
    /// </summary>
    [Syscall("apps.apply_settings")]
    public static void ApplySettings() => throw new NotInVmException();

    /// <summary>Opens another ZTX16 window (a second instance of the program on the same workspace). False if the host cannot.</summary>
    [Syscall("apps.new_window")]
    public static bool NewWindow() => throw new NotInVmException();

    /// <summary>The host clipboard text ("" if none).</summary>
    [Syscall("apps.get_clipboard")]
    public static string GetClipboard() => throw new NotInVmException();

    /// <summary>Puts text on the host clipboard.</summary>
    [Syscall("apps.set_clipboard")]
    public static void SetClipboard(string text) => throw new NotInVmException();

    /// <summary>Shows the host "open file" dialog (extensions like "png;jpg"). False if a dialog is already open or there are none.</summary>
    [Syscall("apps.open_dialog")]
    public static bool OpenDialog(string extensions) => throw new NotInVmException();

    /// <summary>Shows the host "save file" dialog with a suggested name.</summary>
    [Syscall("apps.save_dialog")]
    public static bool SaveDialog(string defaultName, string extensions) => throw new NotInVmException();

    /// <summary>The last dialog: -1 none, 0 still open, 1 a file was chosen, 2 cancelled.</summary>
    [Syscall("apps.dialog_state")]
    public static int DialogState() => throw new NotInVmException();

    /// <summary>The name (not the path) of the file chosen in the last dialog.</summary>
    [Syscall("apps.dialog_name")]
    public static string DialogName() => throw new NotInVmException();

    /// <summary>The environment's version text.</summary>
    [Syscall("apps.version")]
    public static string Version() => throw new NotInVmException();
}

/// <summary>
/// The chat assistant of the AI app (F10): Claude Code working in the current project's folder (it may read and
/// edit the project's files). A turn runs in the background: send a prompt, then poll for its events.
/// </summary>
public static class Assistant
{
    /// <summary>"" when the assistant can be used, otherwise what is missing (e.g. how to install Claude Code).</summary>
    [Syscall("assistant.check")]
    public static string Check() => throw new NotInVmException();

    /// <summary>Starts a turn with the prompt (continuing the conversation). Returns "" or an error.</summary>
    [Syscall("assistant.send")]
    public static string Send(string prompt) => throw new NotInVmException();

    /// <summary>
    /// The events since the last poll, separated by (char)30; each starts with its kind: T text of the answer,
    /// A an action of the agent ("Edit code/Game.cs"), E an error, D the turn is done (how long it took).
    /// </summary>
    [Syscall("assistant.poll")]
    public static string Poll() => throw new NotInVmException();

    /// <summary>True while a turn runs.</summary>
    [Syscall("assistant.busy")]
    public static bool Busy() => throw new NotInVmException();

    /// <summary>Stops the running turn.</summary>
    [Syscall("assistant.stop")]
    public static void Stop() => throw new NotInVmException();

    /// <summary>Starts a new conversation.</summary>
    [Syscall("assistant.reset")]
    public static void Reset() => throw new NotInVmException();
}

/// <summary>
/// Live code analysis for the code editor. Requests run in the background: start one, then poll until it is
/// ready (a new request is refused while one runs). Lines and columns are 0-based.
/// </summary>
public static class CodeAnalysis
{
    /// <summary>Starts analysing a workspace file of a project with the given (unsaved) text. False if busy or not in a project.</summary>
    [Syscall("code.analyze")]
    public static bool Analyze(string path, string text) => throw new NotInVmException();

    /// <summary>True once when the running analysis has finished; its results are then available.</summary>
    [Syscall("code.analysis_ready")]
    public static bool AnalysisReady() => throw new NotInVmException();

    /// <summary>Problems of the last analysis, one per line: <c>E|W, line, column, end line, end column, id, message</c> separated by tabs.</summary>
    [Syscall("code.problems")]
    public static string Problems() => throw new NotInVmException();

    /// <summary>Names of the last analysis as (line, column, length, kind) quadruples. Kinds: 1 type, 2 method, 3 property, 4 field, 5 local, 6 parameter, 7 namespace, 8 enum member, 9 event, 11 constant.</summary>
    [Syscall("code.colors")]
    public static int[] Colors() => throw new NotInVmException();

    /// <summary>Starts a completion request at a position. False if busy or not in a project.</summary>
    [Syscall("code.complete")]
    public static bool Complete(string path, string text, int line, int column) => throw new NotInVmException();

    /// <summary>True once when the running completion request has finished.</summary>
    [Syscall("code.completion_ready")]
    public static bool CompletionReady() => throw new NotInVmException();

    /// <summary>The last completion: first line the start column of the word, then one item per line: <c>kind, label, detail</c> separated by tabs (kind 10 = keyword).</summary>
    [Syscall("code.completion")]
    public static string Completion() => throw new NotInVmException();
}

/// <summary>Images for the graphics editor: tilemap PNGs in the workspace, and import/export of PNG files.</summary>
public static class Images
{
    /// <summary>A tilemap PNG's 256×256 ColorIndex pixels (row 0 at the bottom), or null (see <see cref="Error"/>).</summary>
    [Syscall("images.load_tilemap")]
    public static byte[]? LoadTilemap(string path) => throw new NotInVmException();

    /// <summary>Saves 256×256 pixels as an indexed PNG with a 32 × RGB (8-bit) palette. Returns an error message or "".</summary>
    [Syscall("images.save_tilemap")]
    public static string SaveTilemap(string path, byte[] pixels, byte[] palette) => throw new NotInVmException();

    /// <summary>
    /// Reads the PNG chosen in the last open dialog (any common PNG), mapping its colours to the nearest of
    /// <paramref name="palette"/> (32 × RGB). Rows run from the bottom; the size is <see cref="ImportWidth"/> ×
    /// <see cref="ImportHeight"/>. Null on failure.
    /// </summary>
    [Syscall("images.import")]
    public static byte[]? Import(byte[] palette) => throw new NotInVmException();

    /// <summary>Width of the last imported image.</summary>
    [Syscall("images.import_width")]
    public static int ImportWidth() => throw new NotInVmException();

    /// <summary>Height of the last imported image.</summary>
    [Syscall("images.import_height")]
    public static int ImportHeight() => throw new NotInVmException();

    /// <summary>Writes a tilemap PNG to the file chosen in the last save dialog. Returns an error message or "".</summary>
    [Syscall("images.export")]
    public static string Export(byte[] pixels, byte[] palette) => throw new NotInVmException();

    /// <summary>The last image error.</summary>
    [Syscall("images.error")]
    public static string Error() => throw new NotInVmException();
}

/// <summary>
/// Tile regions, sprites and animations for the graphics editor as flat integer arrays. <see cref="Load"/> layouts by
/// extension: <c>.region</c> x, y, width, height; <c>.sprite</c> width, height, tiles; <c>.anim</c> width, height,
/// base tiles, frame count, then per frame duration, swap count and (index, tile) pairs.
/// </summary>
public static class Assets
{
    /// <summary>Loads a <c>.region</c>, <c>.sprite</c> or <c>.anim</c> file, or null (see <see cref="Error"/>).</summary>
    [Syscall("assets.load")]
    public static int[]? Load(string path) => throw new NotInVmException();

    /// <summary>The tilemap name of the last loaded asset ("" if an animation has none).</summary>
    [Syscall("assets.tilemap")]
    public static string Tilemap() => throw new NotInVmException();

    /// <summary>The last load error.</summary>
    [Syscall("assets.error")]
    public static string Error() => throw new NotInVmException();

    /// <summary>Writes a <c>.region</c> file. Returns an error message or "".</summary>
    [Syscall("assets.save_region")]
    public static string SaveRegion(string path, string tilemap, int x, int y, int width, int height) => throw new NotInVmException();

    /// <summary>Writes a <c>.sprite</c> file. Returns an error message or "".</summary>
    [Syscall("assets.save_sprite")]
    public static string SaveSprite(string path, string tilemap, int width, int[] tiles) => throw new NotInVmException();

    /// <summary>Writes an <c>.anim</c> file with its preview sprite; <paramref name="frames"/>: count, then per frame duration, swap count, pairs. Returns an error message or "".</summary>
    [Syscall("assets.save_animation")]
    public static string SaveAnimation(string path, string tilemap, int width, int[] baseTiles, int[] frames) => throw new NotInVmException();
}

/// <summary>
/// Levels for the level editor as one flat integer array and a list of strings (one per line). The array: layer count,
/// then per layer name, tilemap (string indices, -1 for none), width, height (screens), actor count, then per actor 20
/// values: ID, x, y, flags (1 FlipX, 2 FlipY), scale X, scale Y, rotation, pivot X, pivot Y (thousandths), visual
/// (0 none, 1 tile, 2 region, 3 sprite), four visual values (tile; region x, y, w, h in tiles; sprite string index),
/// collider flag and collider x, y, width, height.
/// </summary>
public static class LevelFiles
{
    /// <summary>Loads a <c>.level</c> file, or null (see <see cref="Error"/>); the strings come from <see cref="Strings"/>.</summary>
    [Syscall("levels.load")]
    public static int[]? Load(string path) => throw new NotInVmException();

    /// <summary>The strings of the last loaded level, one per line.</summary>
    [Syscall("levels.strings")]
    public static string Strings() => throw new NotInVmException();

    /// <summary>The last load error.</summary>
    [Syscall("levels.error")]
    public static string Error() => throw new NotInVmException();

    /// <summary>Writes a <c>.level</c> file (checked as the build checks it). Returns an error message or "".</summary>
    [Syscall("levels.save")]
    public static string Save(string path, int[] data, string strings) => throw new NotInVmException();
}

/// <summary>
/// Alternative keyboard layouts for the editors as one flat integer array: per key its <see cref="Key"/> value and the
/// code points of its four levels (plain, Shift, Right Alt, Right Alt + Shift; 0 for none).
/// </summary>
public static class Layouts
{
    /// <summary>Loads a <c>.layout</c> file, or null (see <see cref="Error"/>).</summary>
    [Syscall("layouts.load")]
    public static int[]? Load(string path) => throw new NotInVmException();

    /// <summary>The last load error.</summary>
    [Syscall("layouts.error")]
    public static string Error() => throw new NotInVmException();

    /// <summary>Writes a <c>.layout</c> file (keys without characters are left out). Returns an error message or "".</summary>
    [Syscall("layouts.save")]
    public static string Save(string path, int[] data) => throw new NotInVmException();

    /// <summary>
    /// Makes a layout file the alternative layout of the system apps (Left Alt + Shift switches it on and off; ""
    /// removes it). Returns an error message or "".
    /// </summary>
    [Syscall("layouts.use")]
    public static string Use(string path) => throw new NotInVmException();
}

/// <summary>
/// Font resources for the font editor as one flat integer array: glyph width, glyph height (tiles), line height,
/// 256 glyph tiles (-1: none), 256 advances, then the Unicode code points of the custom slots 128..255 (0: unmapped).
/// </summary>
public static class Fonts
{
    /// <summary>Loads a <c>.font</c> file, or null (see <see cref="Error"/>).</summary>
    [Syscall("fonts.load")]
    public static int[]? Load(string path) => throw new NotInVmException();

    /// <summary>The tilemap name of the last loaded font.</summary>
    [Syscall("fonts.tilemap")]
    public static string Tilemap() => throw new NotInVmException();

    /// <summary>The last load error.</summary>
    [Syscall("fonts.error")]
    public static string Error() => throw new NotInVmException();

    /// <summary>Writes a <c>.font</c> file (checked as the build checks it). Returns an error message or "".</summary>
    [Syscall("fonts.save")]
    public static string Save(string path, string tilemap, int[] data) => throw new NotInVmException();

    /// <summary>The built-in 8×8 glyphs of ASCII 32..126: 8 rows each, top row first, bit 0 the leftmost pixel.</summary>
    [Syscall("fonts.system_glyphs")]
    public static int[] SystemGlyphs() => throw new NotInVmException();
}

/// <summary>
/// Audio resources for the sound editor as flat integer arrays (fractions × 10000) plus a text, live audio from
/// unsaved data, and import/export through the file dialogs. Layouts are described in <c>SoundCodec</c>.
/// </summary>
public static class Sounds
{
    /// <summary>Fractional values are stored multiplied by this.</summary>
    public const float Scale = 10000f;

    /// <summary>Loads an <c>.instrument</c>, <c>.sequence</c>, <c>.song</c> or <c>.wavetable</c>, or null (see <see cref="Error"/>).</summary>
    [Syscall("sounds.load")]
    public static int[]? Load(string path) => throw new NotInVmException();

    /// <summary>The text of the last loaded resource (the names it uses).</summary>
    [Syscall("sounds.text")]
    public static string Text() => throw new NotInVmException();

    /// <summary>The last error.</summary>
    [Syscall("sounds.error")]
    public static string Error() => throw new NotInVmException();

    /// <summary>Saves a resource. Returns an error message or "".</summary>
    [Syscall("sounds.save")]
    public static string Save(string path, int[] data, string text) => throw new NotInVmException();

    /// <summary>A WAV file as platform PCM, one byte per frame (signed value + 128), or null.</summary>
    [Syscall("sounds.load_sample")]
    public static byte[]? LoadSample(string path) => throw new NotInVmException();

    /// <summary>Saves PCM bytes as a WAV file. Returns an error message or "".</summary>
    [Syscall("sounds.save_sample")]
    public static string SaveSample(string path, byte[] pcm) => throw new NotInVmException();

    /// <summary>Makes a Sample/Wavetable channel play PCM bytes.</summary>
    [Syscall("sounds.use_sample")]
    public static void UseSample(int channel, byte[] pcm) => throw new NotInVmException();

    /// <summary>Makes a Sample/Wavetable channel play a 64-byte cycle.</summary>
    [Syscall("sounds.use_wavetable")]
    public static void UseWavetable(int channel, byte[] table) => throw new NotInVmException();

    /// <summary>Copies the file chosen in the last open dialog into a project. Returns its path, or "" (see <see cref="Error"/>).</summary>
    [Syscall("sounds.import")]
    public static string Import(string project) => throw new NotInVmException();

    /// <summary>Copies a workspace file to the file chosen in the last save dialog. Returns an error message or "".</summary>
    [Syscall("sounds.export")]
    public static string Export(string path) => throw new NotInVmException();

    /// <summary>Edits: crop to the frames from..to, delete them, reverse, normalize, pitch (value = semitones).</summary>
    public const int Crop = 0, Delete = 1, Reverse = 2, Normalize = 3, Pitch = 4, FadeIn = 5, FadeOut = 6;

    /// <summary>
    /// Applies an edit to frames [from, to) of a sample (the whole sample if to ≤ from) and returns the result:
    /// <see cref="Crop"/>, <see cref="Delete"/>, <see cref="Reverse"/>, <see cref="Normalize"/>, <see cref="Pitch"/>
    /// (by <paramref name="value"/> semitones; the length changes), <see cref="FadeIn"/>, <see cref="FadeOut"/>.
    /// </summary>
    [Syscall("sounds.process")]
    public static byte[] Process(byte[] pcm, int op, int from, int to, float value) => throw new NotInVmException();

    /// <summary>
    /// A ready-made sample as PCM bytes: kick, snare, clap, hihat, openhat, tom, crash, rim (drums, as recorded at C4),
    /// piano (C4), guitar (C3), bass (C2), strings (C4). Null for another name.
    /// </summary>
    [Syscall("sounds.make_sample")]
    public static byte[]? MakeSample(string kind) => throw new NotInVmException();

    /// <summary>Starts recording from the microphone (44.1 kHz mono). False if there is none.</summary>
    [Syscall("sounds.mic_start")]
    public static bool MicStart() => throw new NotInVmException();

    /// <summary>Takes in what the microphone recorded since the last call; returns its loudest level (0..1). Call every tick while recording.</summary>
    [Syscall("sounds.mic_level")]
    public static float MicLevel() => throw new NotInVmException();

    /// <summary>Frames recorded so far.</summary>
    [Syscall("sounds.mic_length")]
    public static int MicLength() => throw new NotInVmException();

    /// <summary>Stops recording; the recording as PCM bytes (signed value + 128), or null if nothing was recorded.</summary>
    [Syscall("sounds.mic_stop")]
    public static byte[]? MicStop() => throw new NotInVmException();
}

/// <summary>The API reference for the Help app.</summary>
public static class Reference
{
    /// <summary>
    /// Every public type and member of the ZTX16 SDK and core library: lines <c>T, type, kind, summary</c> followed by
    /// <c>M, signature, summary</c> lines for its members (tab-separated).
    /// </summary>
    [Syscall("code.reference")]
    public static string Text() => throw new NotInVmException();
}
