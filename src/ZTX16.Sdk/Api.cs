namespace ZTX16;

// Platform API for cartridge code. Every member is a syscall declaration; bodies only
// throw because they never execute on .NET. Names and parameter types are ABI.
// Provisional flat shape while the VM has no reference types; object-style APIs
// (Graphics.Layers[i].Clear()) follow once the heap exists.

/// <summary>Machine: time, exit and suspend requests.</summary>
public static class Machine
{
    /// <summary>Number of simulation ticks since session start.</summary>
    public static long TickCount
    {
        [Syscall("machine.tick_count")]
        get => throw new NotInVmException();
    }

    /// <summary>Ticks per second: how often Tick and Render run (<c>tps</c> in the project config, 60 by default).</summary>
    public static int TickRate
    {
        [Syscall("machine.tick_rate")]
        get => throw new NotInVmException();
    }

    /// <summary>Requests session termination.</summary>
    [Syscall("machine.exit")]
    public static void Exit() => throw new NotInVmException();

    /// <summary>Requests suspension; the runtime may ignore it.</summary>
    [Syscall("machine.suspend")]
    public static void Suspend() => throw new NotInVmException();

    /// <summary>Reports a non-fatal problem to the host (shown once per distinct message).</summary>
    [Syscall("machine.warn")]
    public static void Warn(string message) => throw new NotInVmException();
}

/// <summary>Graphics: layers, display layers and the palette.</summary>
public static class Graphics
{
    /// <summary>Number of physical layers.</summary>
    public const int LayerCount = 8;

    /// <summary>Screen width in pixels: the cartridge's screen size (<c>screen</c> in the project config, 384 by default).</summary>
    public static int ScreenWidth
    {
        [Syscall("graphics.screen_width")]
        get => throw new NotInVmException();
    }

    /// <summary>Screen height in pixels.</summary>
    public static int ScreenHeight
    {
        [Syscall("graphics.screen_height")]
        get => throw new NotInVmException();
    }

    /// <summary>Tile size in pixels: tiles are 4×4.</summary>
    public const int TileSize = 4;

    /// <summary>A tilemap is 256×256 pixels: 64×64 tiles, tile IDs 0..4095 (<c>id = row * 64 + column</c>, row 0 at the bottom).</summary>
    public const int TilemapTiles = 64;

    /// <summary>The highest tile ID.</summary>
    public const int MaxTileId = TilemapTiles * TilemapTiles - 1;

    /// <summary>Clears a Graphics Layer to ColorIndex 0.</summary>
    [Syscall("graphics.clear")]
    public static void Clear(int layer) => throw new NotInVmException();

    /// <summary>Fills a Graphics Layer with one color.</summary>
    [Syscall("graphics.fill")]
    public static void Fill(int layer, int color) => throw new NotInVmException();

    /// <summary>Writes one pixel; ColorIndex 0 erases.</summary>
    [Syscall("graphics.set_pixel")]
    public static void SetPixel(int layer, int x, int y, int color) => throw new NotInVmException();

    /// <summary>Reads one pixel.</summary>
    [Syscall("graphics.get_pixel")]
    public static int GetPixel(int layer, int x, int y) => throw new NotInVmException();

    /// <summary>Fills a rectangle whose lower-left corner is (x, y); clipped to the layer.</summary>
    [Syscall("graphics.fill_rect")]
    public static void FillRect(int layer, int x, int y, int width, int height, int color) => throw new NotInVmException();

    /// <summary>
    /// Draws a rectangle of a ColorIndex array: the <paramref name="width"/>×<paramref name="height"/> pixels at
    /// (<paramref name="sourceX"/>, <paramref name="sourceY"/>) of <paramref name="pixels"/> (rows of
    /// <paramref name="stride"/> values, row 0 at the bottom) go to (<paramref name="x"/>, <paramref name="y"/>), each as a
    /// <paramref name="scale"/>×<paramref name="scale"/> block (1..64). With <paramref name="skipZero"/>, index 0 is not drawn.
    /// </summary>
    [Syscall("graphics.draw_pixels")]
    public static void DrawPixels(int layer, int x, int y, byte[] pixels, int stride, int sourceX, int sourceY, int width, int height,
        int scale, bool skipZero) => throw new NotInVmException();

    /// <summary>
    /// Draws a rectangle of a ColorIndex array (as <see cref="DrawPixels"/>) with a transform, like
    /// <see cref="DrawTilesTransformed"/>: <paramref name="flags"/> 1 = FlipX, 2 = FlipY; scale; rotation in degrees
    /// counter-clockwise; normalized pivot that lands on (x, y). Index 0 is transparent.
    /// </summary>
    [Syscall("graphics.draw_pixels_transformed")]
    public static void DrawPixelsTransformed(int layer, int x, int y, byte[] pixels, int stride, int sourceX, int sourceY, int width, int height,
        int flags, float scaleX, float scaleY, float rotation, float pivotX, float pivotY) => throw new NotInVmException();

    /// <summary>Recreates a layer with a size in screens (ScreenWidth × ScreenHeight each); the new buffer is cleared.</summary>
    [Syscall("graphics.resize_layer")]
    public static void ResizeLayer(int layer, int widthInScreens, int heightInScreens) => throw new NotInVmException();

    /// <summary>Layer width in pixels.</summary>
    [Syscall("graphics.layer_width")]
    public static int LayerWidth(int layer) => throw new NotInVmException();

    /// <summary>Layer height in pixels.</summary>
    [Syscall("graphics.layer_height")]
    public static int LayerHeight(int layer) => throw new NotInVmException();

    /// <summary>Clears every Graphics Layer.</summary>
    [Syscall("graphics.clear_layers")]
    public static void ClearLayers() => throw new NotInVmException();

    /// <summary>Moves the visible screen-sized window of a Display Layer; it wraps around the layer.</summary>
    [Syscall("display.set_origin")]
    public static void SetDisplayOrigin(int layer, int x, int y) => throw new NotInVmException();

    /// <summary>Includes or excludes a Display Layer from composition.</summary>
    [Syscall("display.set_enabled")]
    public static void SetDisplayEnabled(int layer, bool enabled) => throw new NotInVmException();

    /// <summary>Whether a Display Layer takes part in composition.</summary>
    [Syscall("display.is_enabled")]
    public static bool IsDisplayEnabled(int layer) => throw new NotInVmException();

    /// <summary>
    /// Draws a rectangle of tiles from a Tilemap resource. (<paramref name="tileX"/>, <paramref name="tileY"/>)
    /// is the region's lower-left tile (0..31, row 0 at the bottom); (<paramref name="x"/>, <paramref name="y"/>)
    /// is where its lower-left pixel lands. ColorIndex 0 is transparent.
    /// </summary>
    [Syscall("graphics.draw_tiles")]
    public static void DrawTiles(int layer, string tilemap, int tileX, int tileY, int widthInTiles, int heightInTiles, int x, int y) => throw new NotInVmException();

    /// <summary>
    /// Draws a rectangle of tiles with a transform: <paramref name="flags"/> 1 = FlipX, 2 = FlipY; scale; rotation in
    /// degrees counter-clockwise; normalized pivot (0,0 lower-left … 1,1 upper-right) that lands on (x, y); and a
    /// cyclic pixel offset applied inside every tile. Order: Flip → Scale → Rotation.
    /// </summary>
    [Syscall("graphics.draw_tiles_transformed")]
    public static void DrawTilesTransformed(int layer, string tilemap, int tileX, int tileY, int widthInTiles, int heightInTiles, int x, int y,
        int flags, float scaleX, float scaleY, float rotation, float pivotX, float pivotY, int offsetX, int offsetY) => throw new NotInVmException();

    /// <summary>
    /// Draws a grid of arbitrary tile IDs (row-major, bottom row first, <paramref name="gridWidth"/> tiles per row) with a
    /// transform, as one image. Used by <c>Sprite</c>.
    /// </summary>
    [Syscall("graphics.draw_tile_grid")]
    public static void DrawTileGrid(int layer, string tilemap, int[] tiles, int gridWidth, int x, int y,
        int flags, float scaleX, float scaleY, float rotation, float pivotX, float pivotY, int offsetX, int offsetY) => throw new NotInVmException();

    /// <summary>Replaces the whole palette with the Palette resource <paramref name="name"/>; stops the cartridge if it does not exist.</summary>
    [Syscall("palette.use")]
    public static void UsePalette(string name) => throw new NotInVmException();

    /// <summary>Sets a palette entry from RGB components 0..7.</summary>
    [Syscall("palette.set_color")]
    public static void SetPaletteColor(int index, int r, int g, int b) => throw new NotInVmException();
}

/// <summary>Input: keyboard, mouse and gamepads. Devices, not players.</summary>
public static class Input
{
    /// <summary>True while the key is held.</summary>
    [Syscall("input.key_down")]
    public static bool IsKeyDown(Key key) => throw new NotInVmException();

    /// <summary>True if the key went down this tick.</summary>
    [Syscall("input.key_pressed")]
    public static bool WasKeyPressed(Key key) => throw new NotInVmException();

    /// <summary>True if the key went up this tick.</summary>
    [Syscall("input.key_released")]
    public static bool WasKeyReleased(Key key) => throw new NotInVmException();

    /// <summary>True if the key was pressed or auto-repeated this tick (for text editing: Backspace, arrows, …).</summary>
    [Syscall("input.key_typed")]
    public static bool WasKeyTyped(Key key) => throw new NotInVmException();

    /// <summary>
    /// Text typed this tick (empty if none): Unicode characters from the host keyboard layout, or from the
    /// alternative layout while it is on (see <see cref="IsAlternativeLayout"/>). A font draws a character it does
    /// not map with its '?' glyph.
    /// </summary>
    [Syscall("input.text")]
    public static string GetText() => throw new NotInVmException();

    /// <summary>
    /// True while the alternative keyboard layout types the text. Left Alt + Shift switches it on and off; the
    /// layout is the cartridge's Layout resource (<c>default</c>, or else the first by name).
    /// </summary>
    [Syscall("input.alternative_layout")]
    public static bool IsAlternativeLayout() => throw new NotInVmException();

    /// <summary>Mouse X in display pixels.</summary>
    public static int MouseX
    {
        [Syscall("input.mouse_x")]
        get => throw new NotInVmException();
    }

    /// <summary>Mouse Y in display pixels (+Y up).</summary>
    public static int MouseY
    {
        [Syscall("input.mouse_y")]
        get => throw new NotInVmException();
    }

    /// <summary>Vertical wheel steps this tick.</summary>
    public static int MouseWheel
    {
        [Syscall("input.mouse_wheel")]
        get => throw new NotInVmException();
    }

    /// <summary>True while the mouse button is held.</summary>
    [Syscall("input.mouse_button_down")]
    public static bool IsMouseButtonDown(MouseButton button) => throw new NotInVmException();

    /// <summary>True if the mouse button went down this tick.</summary>
    [Syscall("input.mouse_button_pressed")]
    public static bool WasMouseButtonPressed(MouseButton button) => throw new NotInVmException();

    /// <summary>True (the default) while the system mouse arrow is drawn over the display.</summary>
    [Syscall("input.cursor_visible")]
    public static bool IsCursorVisible() => throw new NotInVmException();

    /// <summary>Shows or hides the system mouse arrow (hide it to draw your own cursor).</summary>
    [Syscall("input.set_cursor_visible")]
    public static void SetCursorVisible(bool visible) => throw new NotInVmException();

    /// <summary>True while a device occupies the gamepad slot.</summary>
    [Syscall("input.gamepad_connected")]
    public static bool IsGamepadConnected(int slot) => throw new NotInVmException();

    /// <summary>True while the gamepad button is held.</summary>
    [Syscall("input.gamepad_button_down")]
    public static bool IsGamepadButtonDown(int slot, GamepadButton button) => throw new NotInVmException();

    /// <summary>True if the gamepad button went down this tick.</summary>
    [Syscall("input.gamepad_button_pressed")]
    public static bool WasGamepadButtonPressed(int slot, GamepadButton button) => throw new NotInVmException();

    /// <summary>Raw axis value: sticks -1..1 (+Y up), triggers 0..1.</summary>
    [Syscall("input.gamepad_axis")]
    public static float GetGamepadAxis(int slot, GamepadAxis axis) => throw new NotInVmException();
}

/// <summary>Resource families stored in a cartridge.</summary>
/// <remarks>Numeric values are executable ABI: append members only, never reorder.</remarks>
public enum ResourceType
{
    /// <summary>32-entry color palette.</summary>
    Palette = 1,

    /// <summary>256×256-pixel bitmap of 64×64 tiles (4×4 pixels each).</summary>
    Tilemap = 2,

    /// <summary>Composition of tiles.</summary>
    Sprite = 3,

    /// <summary>Bitmap font.</summary>
    Font = 4,

    /// <summary>Tile-swap animation.</summary>
    Animation = 5,

    /// <summary>PCM sample.</summary>
    Sample = 6,

    /// <summary>64-sample wavetable.</summary>
    Wavetable = 7,

    /// <summary>Instrument definition.</summary>
    Instrument = 8,

    /// <summary>Monophonic sequence.</summary>
    Sequence = 9,

    /// <summary>Song.</summary>
    Song = 10,

    /// <summary>Level.</summary>
    Level = 11,

    /// <summary>Tile Region: a named rectangle of tiles in a tilemap.</summary>
    Region = 12,

    /// <summary>Alternative keyboard layout: the characters the typing keys produce (Alt+Shift switches to it).</summary>
    Layout = 13,
}

/// <summary>Read-only access to the resources packaged in the cartridge, addressed by type and name.</summary>
public static class Resources
{
    /// <summary>True if a resource of <paramref name="type"/> named <paramref name="name"/> exists.</summary>
    [Syscall("resources.exists")]
    public static bool Exists(ResourceType type, string name) => throw new NotInVmException();

    /// <summary>Number of resources of <paramref name="type"/>.</summary>
    [Syscall("resources.count")]
    public static int Count(ResourceType type) => throw new NotInVmException();

    /// <summary>Name of resource <paramref name="index"/> (0..Count-1) of <paramref name="type"/>, in name order.</summary>
    [Syscall("resources.name")]
    public static string Name(ResourceType type, int index) => throw new NotInVmException();
}

/// <summary>Sprite resources: tile grids defined in the project. Use the <c>Sprite</c> class to draw and modify them.</summary>
public static class Sprites
{
    /// <summary>Name of the Tilemap resource the sprite's tiles come from.</summary>
    [Syscall("sprite.tilemap")]
    public static string Tilemap(string sprite) => throw new NotInVmException();

    /// <summary>Grid width in tiles.</summary>
    [Syscall("sprite.width")]
    public static int Width(string sprite) => throw new NotInVmException();

    /// <summary>Number of tiles in the grid.</summary>
    [Syscall("sprite.tile_count")]
    public static int TileCount(string sprite) => throw new NotInVmException();

    /// <summary>Tile ID at <paramref name="index"/> (row-major, bottom row first).</summary>
    [Syscall("sprite.tile")]
    public static int Tile(string sprite, int index) => throw new NotInVmException();
}

/// <summary>Tile Region resources: named rectangles of tiles (lower-left origin, in tiles). Draw them with <c>Tiles.DrawRegion</c>.</summary>
public static class Regions
{
    /// <summary>Name of the Tilemap resource the region is in.</summary>
    [Syscall("region.tilemap")]
    public static string Tilemap(string region) => throw new NotInVmException();

    /// <summary>Left column in tiles.</summary>
    [Syscall("region.x")]
    public static int X(string region) => throw new NotInVmException();

    /// <summary>Bottom row in tiles (row 0 at the bottom).</summary>
    [Syscall("region.y")]
    public static int Y(string region) => throw new NotInVmException();

    /// <summary>Width in tiles.</summary>
    [Syscall("region.width")]
    public static int Width(string region) => throw new NotInVmException();

    /// <summary>Height in tiles.</summary>
    [Syscall("region.height")]
    public static int Height(string region) => throw new NotInVmException();
}

/// <summary>
/// Bitmap text. A <c>font</c> name of "" selects the built-in 8×8 system font. The text stream
/// understands '\n' (new line) and '\u0001' followed by a character whose code is a ColorIndex (set color).
/// The position is the lower-left corner of the first line; further lines go down.
/// </summary>
public static class Text
{
    /// <summary>Draws text without wrapping.</summary>
    [Syscall("text.draw")]
    public static void Draw(int layer, string text, int x, int y, int color, string font) => throw new NotInVmException();

    /// <summary>
    /// Draws text inside a box whose lower-left corner is (x, y). Lines are limited to <paramref name="width"/> pixels
    /// (whole words kept together when <paramref name="wordWrap"/>); the first line sits at the top of the box and
    /// drawing stops at the bottom edge. A <paramref name="height"/> of 0 means no bottom edge (lines then start at y).
    /// </summary>
    [Syscall("text.draw_box")]
    public static void DrawBox(int layer, string text, int x, int y, int width, int height, int color, bool wordWrap, string font) => throw new NotInVmException();

    /// <summary>Width in pixels of the widest line of the text.</summary>
    [Syscall("text.width")]
    public static int Width(string text, string font) => throw new NotInVmException();

    /// <summary>Line height of the font in pixels.</summary>
    [Syscall("text.line_height")]
    public static int LineHeight(string font) => throw new NotInVmException();
}

/// <summary>Animation resources: frames of sprite tile swaps. Use <c>Animation</c> and <c>AnimationPlayback</c> to play them.</summary>
public static class Animations
{
    /// <summary>Number of frames.</summary>
    [Syscall("animation.frame_count")]
    public static int FrameCount(string animation) => throw new NotInVmException();

    /// <summary>Duration of a frame in ticks.</summary>
    [Syscall("animation.duration")]
    public static int Duration(string animation, int frame) => throw new NotInVmException();

    /// <summary>Number of tile swaps in a frame.</summary>
    [Syscall("animation.swap_count")]
    public static int SwapCount(string animation, int frame) => throw new NotInVmException();

    /// <summary>Sprite tile index set by a swap (row-major, bottom row first).</summary>
    [Syscall("animation.swap_index")]
    public static int SwapIndex(string animation, int frame, int swap) => throw new NotInVmException();

    /// <summary>Tile ID set by a swap.</summary>
    [Syscall("animation.swap_tile")]
    public static int SwapTile(string animation, int frame, int swap) => throw new NotInVmException();
}

/// <summary>
/// Low-level audio hardware: eight identical channels. Each plays a sample or a wavetable (a built-in wave counts as
/// one) and has two ADSRs, two LFOs, a filter, two FX slots, a pan and a mixer volume. The mixer adds one global
/// filter and two global FX units that channels feed into, then the master volume and a safety limiter.
/// </summary>
/// <remarks>
/// Changes made during a tick take effect together in that tick's Audio Update phase (changes made in
/// Initialize or Render take effect in the next one). Reads return the state after the last audio rendered.
/// ADSRs and LFOs swing pitch and cutoff by at most one octave (±12 semitones) and volume by a factor of ±1.
/// </remarks>
public static class Audio
{
    /// <summary>Number of physical channels.</summary>
    public const int ChannelCount = 8;

    /// <summary>The largest pitch or cutoff swing of an ADSR or LFO, in semitones.</summary>
    public const float MaxSemitones = 12f;

    /// <summary>Makes a channel play a built-in wavetable.</summary>
    [Syscall("audio.set_waveform")]
    public static void SetWaveform(int channel, Waveform waveform) => throw new NotInVmException();

    /// <summary>Makes a channel play a Sample resource (one-shot, whole sample).</summary>
    [Syscall("audio.use_sample")]
    public static void UseSample(int channel, string sample) => throw new NotInVmException();

    /// <summary>Makes a channel play a Wavetable resource.</summary>
    [Syscall("audio.use_wavetable")]
    public static void UseWavetable(int channel, string wavetable) => throw new NotInVmException();

    /// <summary>Base frequency in Hz (0.01..20000) of a wavetable.</summary>
    [Syscall("audio.set_frequency")]
    public static void SetFrequency(int channel, float hz) => throw new NotInVmException();

    /// <summary>Sample looping: loop or one-shot, loop start and end in sample frames (end −1 = sample end).</summary>
    [Syscall("audio.set_sample_loop")]
    public static void SetSampleLoop(int channel, bool loop, int start, int end) => throw new NotInVmException();

    /// <summary>Sample Playback Rate multiplier (nominal 1).</summary>
    [Syscall("audio.set_playback_rate")]
    public static void SetPlaybackRate(int channel, float rate) => throw new NotInVmException();

    /// <summary>Base volume 0..1.</summary>
    [Syscall("audio.set_volume")]
    public static void SetVolume(int channel, float volume) => throw new NotInVmException();

    /// <summary>Pan −1 (left) .. 1 (right).</summary>
    [Syscall("audio.set_pan")]
    public static void SetPan(int channel, float pan) => throw new NotInVmException();

    /// <summary>Starts or retriggers both ADSRs.</summary>
    [Syscall("audio.note_on")]
    public static void NoteOn(int channel) => throw new NotInVmException();

    /// <summary>Begins the release of both ADSRs.</summary>
    [Syscall("audio.note_off")]
    public static void NoteOff(int channel) => throw new NotInVmException();

    /// <summary>Silences the channel at once, without release.</summary>
    [Syscall("audio.stop")]
    public static void Stop(int channel) => throw new NotInVmException();

    /// <summary>ADSR 0 or 1: attack, decay and release in seconds (0..10; a release lasts at least 5 ms), sustain level 0..1.</summary>
    [Syscall("audio.set_adsr")]
    public static void SetAdsr(int channel, int adsr, float attack, float decay, float sustain, float release) => throw new NotInVmException();

    /// <summary>
    /// How much ADSR 0 or 1 drives one destination; every destination has its own amount (0: none). By default ADSR 0
    /// drives the volume (amount 1) and nothing else. ADSR 0 also decides when the channel falls silent. ADSRs cannot
    /// drive <see cref="ModulationDestination.Lfo2Rate"/> or <see cref="ModulationDestination.Lfo2Depth"/>.
    /// </summary>
    [Syscall("audio.route_adsr")]
    public static void RouteAdsr(int channel, int adsr, ModulationDestination destination, float amount) => throw new NotInVmException();

    /// <summary>Waveform and frequency (0.01..60 Hz) of LFO 0 or 1 of a channel.</summary>
    [Syscall("audio.set_lfo")]
    public static void SetLfo(int channel, int lfo, LfoWaveform waveform, float hz) => throw new NotInVmException();

    /// <summary>How much LFO 0 or 1 of a channel drives one destination (0: none). Only LFO 0 can drive LFO 1's rate and depth.</summary>
    [Syscall("audio.route_lfo")]
    public static void RouteLfo(int channel, int lfo, ModulationDestination destination, float amount) => throw new NotInVmException();

    /// <summary>The channel's filter: mode, cutoff in Hz (20..20000), resonance 0..1. <see cref="FilterMode.Off"/> by default.</summary>
    [Syscall("audio.set_filter")]
    public static void SetFilter(int channel, FilterMode mode, float cutoff, float resonance) => throw new NotInVmException();

    /// <summary>FX slot 0 or 1 of a channel and its parameters (see <see cref="EffectType"/>). <see cref="EffectType.None"/> by default.</summary>
    [Syscall("audio.set_effect")]
    public static void SetEffect(int channel, int slot, EffectType type, float parameter1, float parameter2, float mix) => throw new NotInVmException();

    /// <summary>The mixer's global filter; channels pass through it when their filter send is on.</summary>
    [Syscall("audio.set_global_filter")]
    public static void SetGlobalFilter(FilterMode mode, float cutoff, float resonance) => throw new NotInVmException();

    /// <summary>Global FX unit 0 or 1; it returns only the effect, at <paramref name="level"/> (0..1).</summary>
    [Syscall("audio.set_global_effect")]
    public static void SetGlobalEffect(int fx, EffectType type, float parameter1, float parameter2, float level) => throw new NotInVmException();

    /// <summary>Mixer volume 0..1 of a channel (after its own processing).</summary>
    [Syscall("audio.set_mixer_volume")]
    public static void SetMixerVolume(int channel, float volume) => throw new NotInVmException();

    /// <summary>Mutes or unmutes the channel's output (it keeps running).</summary>
    [Syscall("audio.set_muted")]
    public static void SetMuted(int channel, bool muted) => throw new NotInVmException();

    /// <summary>Whether the channel passes through the global filter.</summary>
    [Syscall("audio.set_filter_send")]
    public static void SetFilterSend(int channel, bool on) => throw new NotInVmException();

    /// <summary>How much (0..1) of the channel goes to global FX unit 0 or 1.</summary>
    [Syscall("audio.set_effect_send")]
    public static void SetEffectSend(int channel, int fx, float amount) => throw new NotInVmException();

    /// <summary>Master volume 0..1 (before the safety limiter).</summary>
    [Syscall("audio.set_master_volume")]
    public static void SetMasterVolume(float volume) => throw new NotInVmException();

    /// <summary>Current voice state of a channel (that of its ADSR 0).</summary>
    [Syscall("audio.channel_state")]
    public static ChannelState GetChannelState(int channel) => throw new NotInVmException();

    /// <summary>Effective frequency in Hz (wavetable) or effective Playback Rate (sample).</summary>
    [Syscall("audio.effective_pitch")]
    public static float GetEffectivePitch(int channel) => throw new NotInVmException();

    /// <summary>Effective volume 0..1 after modulation.</summary>
    [Syscall("audio.effective_volume")]
    public static float GetEffectiveVolume(int channel) => throw new NotInVmException();

    /// <summary>Current output (−1..1) of LFO 0 or 1 of a channel.</summary>
    [Syscall("audio.lfo_value")]
    public static float GetLfoValue(int channel, int lfo) => throw new NotInVmException();

    /// <summary>Current output (0..1) of ADSR 0 or 1 of a channel.</summary>
    [Syscall("audio.adsr_value")]
    public static float GetAdsrValue(int channel, int adsr) => throw new NotInVmException();

    /// <summary>Length of a Sample resource in sample frames (44.1 kHz).</summary>
    [Syscall("audio.sample_length")]
    public static int SampleLength(string sample) => throw new NotInVmException();
}

/// <summary>
/// Persistent Storage: Storage Entries (type, name, opaque binary data) in the running cartridge's own Game ID
/// namespace. Entries survive the cartridge ending and starting again. Storage does not interpret the data;
/// use <c>ByteWriter</c>/<c>ByteReader</c> (or any other serialization) to build it.
/// </summary>
/// <remarks>
/// Types and names are 1..64 characters without control characters. Limits: an entry up to 1 MiB, at most
/// 1024 entries and 16 MiB per game. Breaking a rule or a limit stops the cartridge with an error.
/// </remarks>
public static class Storage
{
    /// <summary>Creates or replaces an entry.</summary>
    [Syscall("storage.write")]
    public static void Write(string type, string name, byte[] data) => throw new NotInVmException();

    /// <summary>The entry's data, or null if there is no such entry.</summary>
    [Syscall("storage.read")]
    public static byte[]? Read(string type, string name) => throw new NotInVmException();

    /// <summary>True if the entry exists.</summary>
    [Syscall("storage.exists")]
    public static bool Exists(string type, string name) => throw new NotInVmException();

    /// <summary>Removes an entry. Returns false if it did not exist.</summary>
    [Syscall("storage.delete")]
    public static bool Delete(string type, string name) => throw new NotInVmException();

    /// <summary>Number of entry types in use.</summary>
    [Syscall("storage.type_count")]
    public static int TypeCount() => throw new NotInVmException();

    /// <summary>An entry type in use (sorted).</summary>
    [Syscall("storage.type_name")]
    public static string TypeName(int index) => throw new NotInVmException();

    /// <summary>Number of entries of a type.</summary>
    [Syscall("storage.count")]
    public static int Count(string type) => throw new NotInVmException();

    /// <summary>The name of an entry of a type (sorted).</summary>
    [Syscall("storage.name")]
    public static string Name(string type, int index) => throw new NotInVmException();

    /// <summary>True if entries are kept on persistent storage (false when the host keeps them in memory only).</summary>
    [Syscall("storage.is_persistent")]
    public static bool IsPersistent() => throw new NotInVmException();
}

/// <summary>
/// Instrument, Sequence and Song resources in their flat runtime form (32-bit values and a string table).
/// Use <c>Instrument.Load</c>, <c>Sequence.Load</c> and <c>Song.Load</c>, which decode them.
/// </summary>
public static class ResourceData
{
    /// <summary>Number of values in the resource stream.</summary>
    [Syscall("data.value_count")]
    public static int ValueCount(ResourceType type, string name) => throw new NotInVmException();

    /// <summary>A value of the stream as an integer.</summary>
    [Syscall("data.value")]
    public static int Value(ResourceType type, string name, int index) => throw new NotInVmException();

    /// <summary>A value of the stream reinterpreted as a float.</summary>
    [Syscall("data.float_value")]
    public static float FloatValue(ResourceType type, string name, int index) => throw new NotInVmException();

    /// <summary>An entry of the resource's string table.</summary>
    [Syscall("data.string")]
    public static string String(ResourceType type, string name, int index) => throw new NotInVmException();
}

/// <summary>
/// Level resources in their flat runtime form (32-bit values and a string table). Use <c>Level.Load</c>,
/// which decodes them into layers and actors.
/// </summary>
public static class Levels
{
    /// <summary>Number of values in the level stream.</summary>
    [Syscall("level.value_count")]
    public static int ValueCount(string level) => throw new NotInVmException();

    /// <summary>A value of the level stream as an integer.</summary>
    [Syscall("level.value")]
    public static int Value(string level, int index) => throw new NotInVmException();

    /// <summary>A value of the level stream reinterpreted as a float.</summary>
    [Syscall("level.float_value")]
    public static float FloatValue(string level, int index) => throw new NotInVmException();

    /// <summary>An entry of the level's string table.</summary>
    [Syscall("level.string")]
    public static string String(string level, int index) => throw new NotInVmException();
}

/// <summary>Fast string primitives for the core library (<c>Strings</c>); prefer <c>Strings</c> in game code.</summary>
public static class StringOps
{
    /// <summary>The <paramref name="length"/> characters starting at <paramref name="start"/>.</summary>
    [Syscall("string.substring")]
    public static string Substring(string text, int start, int length) => throw new NotInVmException();

    /// <summary>Index of <paramref name="value"/> at or after <paramref name="start"/> (ordinal), or −1.</summary>
    [Syscall("string.index_of")]
    public static int IndexOf(string text, string value, int start) => throw new NotInVmException();
}
