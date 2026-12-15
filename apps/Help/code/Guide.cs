namespace ZTX16Help;

/// <summary>
/// The guides shown before the API reference, in the reference's own format: a "T" line (topic, kind, summary)
/// followed by "M" lines (a step and its text), tab-separated.
/// </summary>
public static class Guide
{
    public const string Text =
        "T\tGUIDE: NEW PROJECT\tguide\tHow to make a game: create a project, give it pictures, sounds, fonts and levels, write its code, run it and share it. The buttons on the bar at the top (or F1...F8) switch between the tools; SETUP chooses which tool is on which key.\n"
        + "M\t1. Create the project\tIn the CONSOLE type NEW MyGame. It makes the folder /MyGame with ztx16.project.json (name, game ID, screen size), code/Game.cs (a small working game) and the standard assets: ready sounds with their samples, five palettes and two fonts (see GUIDE: ASSETS). The screen size is the one chosen in SETUP; SCREEN WxH in the Console changes it later.\n"
        + "M\t2. Make it the project you work on\tCD MyGame in the Console goes into it; EDIT code/Game.cs opens the code. In SETUP, PROJECT OPENED AT START picks it so the code, font, level and sound editors open it every time ZTX16 starts (press APPLY).\n"
        + "M\t3. Write the code\tThe CODE editor: Game.cs holds the class that implements ICartridge. Initialize() runs once, Tick() 60 times a second (input and game logic), Render() after every tick (drawing). EXPLORER lists the project's files, Ctrl+Space completes names, F1 here explains every type. Several .cs files in code/ are one program.\n"
        + "M\t4. Run it\tRUN in the code editor (or Ctrl+F5), or RUN in the Console, builds the project and starts the game. Errors appear in the code editor's LOG with their line. F12 (or Esc, if the game exits on it) stops the game and goes back to the tools.\n"
        + "M\t5. Draw the graphics\tGFX (graphics editor): NEW makes a 256x256 tilemap of 4x4-pixel tiles; SAVE puts it into tilemaps/. Mark tile regions (RGN), build sprites (SPR) and animations (ANIM) from them. In code: Sprite.Load(\"name\"), Animation.Load(\"name\") with an AnimationPlayback, Graphics.DrawTiles(layer, \"tilemap\", ...). The palette MENU loads another palette (LOAD PALETTE) or a ready template.\n"
        + "M\t6. Make the sounds and music\tSOUND (sound editor) opens the project with its ready sounds. SOUND edits one instrument (waves, samples, envelopes, filters), SEQ and LOOP make patterns, SONG arranges them, SAMPLE records or imports samples, MIXER sets the channels. In code: new Voice(Instrument.Load(\"jump\"), group).Play(60) for an effect, new SongPlayback(Song.Load(\"music\")) with Play() and Update() every tick for music.\n"
        + "M\t7. Choose or make fonts\tFONT (font editor) opens small or big, or NEW / IMPORT makes another one from a tilemap. In code: Text.Draw(layer, \"HELLO\", x, y, colour, \"big\"); the font name \"\" is the built-in 8x8 font.\n"
        + "M\t8. Build the levels\tLEVEL (level editor): NEW makes a level; every layer uses a tilemap and holds actors (tile regions or sprites) with colliders and groups. In code: Level.Load(\"main\"), FindLayer, FindActor, FindGroup, then DrawStaticLayers() and DrawActors().\n"
        + "M\t9. Share the game\tBUILD in the Console makes bin/MyGame.ztx, one file with the code and every resource. ZTX16 opens it directly (ZTX16 MyGame.ztx, or open it with ZTX16). EXTRACT MyGame.ztx dir turns a cartridge back into a project.\n"
        + "M\t10. Settings and windows\tSETUP (F8 by default): one screen size for the tools and new projects, the order of the tools on F1...F8, the project opened at start, the text font of the code editor and help; changes wait for APPLY. The + at the right end of the bar (or WINDOW in the Console) opens another ZTX16 window on the same workspace.\n"
        + "T\tGUIDE: TOOLS\tguide\tThe tools of ZTX16 and their keys. Each keeps its state while you switch to another one.\n"
        + "M\tHELP\tThis reference: the guides, then every type a game can use. Type to search, Esc clears the search, FONT switches standard / big text, WRAP the word wrap.\n"
        + "M\tCONSOLE\tCommands: DIR, CD, MD, DEL, REN, COPY, TYPE; NEW, BUILD, RUN, SCREEN, EXTRACT, EDIT; DO runs a script; WINDOW, APPS, VER, CLS, EXIT. HELP lists them; Tab completes, Up/Down repeat earlier commands.\n"
        + "M\tCODE\tThe code editor: EXPLORER, SAVE, SAVE AS, NEW, COMPILE, LOG, FIND, RUN, FONT. Ctrl+S saves, Ctrl+F finds, Ctrl+Space completes, Ctrl+B compiles, Ctrl+F5 runs.\n"
        + "M\tGFX\tThe graphics editor: tilemaps, palettes, tile regions, sprites and animations. B brush, E eraser, F fill, I pipette, S select, G grid, Ctrl+Z / Ctrl+Y undo and redo, Tab swaps the big and small views.\n"
        + "M\tSOUND\tThe sound editor: instruments, samples, patterns, loops, songs and the mixer. The keyboard (and the piano at the bottom) plays the current sound; Up / Down change the octave.\n"
        + "M\tFONT\tThe font editor: glyphs drawn on a tilemap, their sizes, advance and line height, and the keys that type them.\n"
        + "M\tLEVEL\tThe level editor: layers, actors, colliders and groups; MOVE, ROT, SCALE, PLACE and COLLIDER tools; the wheel scrolls, Ctrl+wheel zooms.\n"
        + "M\tSETUP\tThe settings: screen size, function keys, project opened at start, text font; APPLY or CANCEL.\n"
        + "M\tF11 / F12\tF11 switches full screen; F12 always goes back to the Console, also out of a running game.\n"
        + "T\tGUIDE: ASSETS\tguide\tThe standard assets every new project gets. They are ordinary files of the project: change them, delete what the game does not need, add your own.\n"
        + "M\tinstruments/ and samples/\tReady sounds with their samples: piano, epiano, guitar, eguitar, bass, strings, flute, brass, marimba, choir, and the effects jump, coin, laser, explosion, hit, powerup, blip, step, alarm, scream. NEW in the sound editor adds more: PRESET SOUND (drums, synths...) and PRESET LOOP.\n"
        + "M\tpalettes/\tdefault, forest, sunset, arctic and pastel: 32 colours each, every index keeping its role (1 black, 5 white, 7 red, 11 yellow, 14 green, 19 blue...), so a picture keeps its sense in any of them. In code: Graphics.UsePalette(\"forest\").\n"
        + "M\tfonts/ and tilemaps/\tsmall (4x7, the tools' font) and big (8x8 with Cyrillic letters), each with its tilemap. In code: Text.Draw(layer, text, x, y, colour, \"small\").\n"
        + "M\tztx16.project.json\tThe project file: name, game ID (where the game's saved data lives), screen size and the folders of each kind of resource.\n";
}
