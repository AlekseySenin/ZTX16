using System.Buffers.Binary;
using System.IO.Compression;
using ZTX16.Cartridge;

namespace ZTX16.Tests;

public class PngImportTests
{
    // A minimal 8-bit RGB (colour type 2) PNG, filter 0 on every row.
    internal static byte[] RgbPng(int width, int height, Func<int, int, (byte R, byte G, byte B)> color)
    {
        using var raw = new MemoryStream();
        for (int y = 0; y < height; y++)
        {
            raw.WriteByte(0);
            for (int x = 0; x < width; x++)
            {
                var (r, g, b) = color(x, y);
                raw.WriteByte(r);
                raw.WriteByte(g);
                raw.WriteByte(b);
            }
        }

        using var z = new MemoryStream();
        using (var zl = new ZLibStream(z, CompressionLevel.Fastest, leaveOpen: true))
        {
            zl.Write(raw.ToArray());
        }

        using var png = new MemoryStream();
        png.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), height);
        ihdr[8] = 8;
        ihdr[9] = 2;
        Chunk(png, "IHDR", ihdr);
        Chunk(png, "IDAT", z.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();

        static void Chunk(Stream s, string type, byte[] data)
        {
            var head = new byte[8];
            BinaryPrimitives.WriteInt32BigEndian(head, data.Length);
            System.Text.Encoding.ASCII.GetBytes(type, head.AsSpan(4));
            s.Write(head);
            s.Write(data);
            s.Write(new byte[4]);           // CRC is not checked by the importer
        }
    }

    internal static byte[] Palette8()
    {
        string[] lines = File.ReadAllLines(Path.Combine(CartridgeCompiler.RepositoryRoot, "samples", "HelloSquare", "palettes", "default.pal"))
            .Where(l => l.Length > 0 && char.IsDigit(l[0])).ToArray();
        var palette = new byte[96];
        for (int i = 0; i < 32; i++)
        {
            int[] rgb = lines[i].Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(3).Select(int.Parse).ToArray();
            for (int c = 0; c < 3; c++)
            {
                palette[(i * 3) + c] = (byte)(rgb[c] * 255 / 7);
            }
        }

        return palette;
    }

    [Fact]
    public void TruecolorPngMapsToTheNearestPaletteColours()
    {
        // Left half pure white, right half almost-red; 4×2 pixels.
        byte[] png = RgbPng(4, 2, (x, y) => x < 2 ? ((byte)255, (byte)255, (byte)255) : ((byte)250, (byte)10, (byte)5));
        byte[] indices = PngImport.ToIndices(png, Palette8(), out int width, out int height);
        Assert.Equal((4, 2), (width, height));
        Assert.Equal(5, indices[0]);        // white
        Assert.Equal(7, indices[3]);        // red
    }
}

public class GraphicsEditorTests
{
    private const int ViewY = 168;            // the tilemap panel: (0, 168), 80×76, 1× at the start
    private const int PaletteY = 129, AreaY = 155, SettingsY = 79;

    private static EnvironmentDriver Start(byte[]? pixels = null)
    {
        var env = new EnvironmentDriver();
        env.Type("new Art");
        WritePng(env, "/Art/tilemaps/art.png", pixels ?? new byte[65536]);
        env.Type("edit /Art/tilemaps/art.png");
        Assert.Equal("graphics", env.Active.Name);
        return env;
    }

    private static void WritePng(EnvironmentDriver env, string path, byte[] pixels)
    {
        byte[] data = new byte[65536 + 96];
        pixels.CopyTo(data, 0);
        PngImportTests.Palette8().CopyTo(data, 65536);
        Assert.Equal("", env.Workspace.WriteBytes(path, TilemapFormat.ToPng(data, "art")));
    }

    private static byte[] ReadPixels(EnvironmentDriver env, string path) =>
        TilemapFormat.Pixels(TilemapFormat.FromPng(env.Workspace.ReadBytes(path)!, path), path);

    private static int Pixel(byte[] pixels, int x, int y) => pixels[(y * 256) + x];

    // Screen position of pixel (x, y) of a width × height element in the work area (93, 5, 279×240), where it is
    // centred at the largest zoom that fits (1..32×).
    private static (int X, int Y) Work(int width, int height, int x, int y)
    {
        int zoom = Math.Clamp(Math.Min(279 / width, 240 / height), 1, 32);
        return (93 + Math.Max(0, (279 - (width * zoom)) / 2) + (x * zoom) + (zoom / 2), 5 + Math.Max(0, (240 - (height * zoom)) / 2) + (y * zoom) + (zoom / 2));
    }

    // A pixel of the 4×4-tile (16-pixel) region selected after opening.
    private static (int X, int Y) At(int x, int y) => Work(16, 16, x, y);

    private static void Save(EnvironmentDriver env) => env.Press(Key.S, ctrl: true);

    [Fact]
    public void BrushPaintsAndSaveWritesThePng()
    {
        using EnvironmentDriver env = Start();
        var (x, y) = At(3, 4);
        env.Click(x, y);                                    // primary colour 5
        env.Click(At(6, 1).X, At(6, 1).Y, MouseButton.Right);   // secondary colour 0 (no change)
        Save(env);
        byte[] saved = ReadPixels(env, "/Art/tilemaps/art.png");
        Assert.Equal(5, Pixel(saved, 3, 4));
        Assert.Equal(0, Pixel(saved, 6, 1));
    }

    [Fact]
    public void StrokesFollowTheMouseWithoutGaps()
    {
        using EnvironmentDriver env = Start();
        env.Drag(At(1, 2).X, At(1, 2).Y, At(12, 2).X, At(12, 2).Y, steps: 2);
        Save(env);
        byte[] saved = ReadPixels(env, "/Art/tilemaps/art.png");
        Assert.All(Enumerable.Range(1, 12), x => Assert.Equal(5, Pixel(saved, x, 2)));
    }

    [Fact]
    public void FillStaysInTheRegionAndUndoRestores()
    {
        using EnvironmentDriver env = Start();
        env.Press(Key.F);
        env.Click(At(0, 0).X, At(0, 0).Y);
        Save(env);
        byte[] filled = ReadPixels(env, "/Art/tilemaps/art.png");
        Assert.Equal(5, Pixel(filled, 15, 15));
        Assert.Equal(0, Pixel(filled, 16, 0));              // outside the 16×16 region

        env.Press(Key.Z, ctrl: true);
        Save(env);
        Assert.Equal(0, Pixel(ReadPixels(env, "/Art/tilemaps/art.png"), 15, 15));
    }

    [Fact]
    public void PipettePicksTheColourToPaintWith()
    {
        var pixels = new byte[65536];
        pixels[(1 * 256) + 1] = 11;
        using EnvironmentDriver env = Start(pixels);
        env.Press(Key.I);
        env.Click(At(1, 1).X, At(1, 1).Y);
        env.Press(Key.B);
        env.Click(At(5, 5).X, At(5, 5).Y);
        Save(env);
        Assert.Equal(11, Pixel(ReadPixels(env, "/Art/tilemaps/art.png"), 5, 5));
    }

    [Fact]
    public void ClickingTheTilemapSelectsATile()
    {
        using EnvironmentDriver env = Start();
        env.Click(Tile(5, 3).X, Tile(5, 3).Y);              // tile (5, 3) in the tilemap panel
        env.Click(Work(4, 4, 0, 0).X, Work(4, 4, 0, 0).Y);  // a single tile shows at 32×: its pixel (0, 0)
        Save(env);
        Assert.Equal(5, Pixel(ReadPixels(env, "/Art/tilemaps/art.png"), 20, 12));
    }

    [Fact]
    public void CopyFlipAndPasteIntoTheTilemap()
    {
        var pixels = new byte[65536];
        pixels[0] = 7;                                      // pixel (0, 0) of tile 0
        using EnvironmentDriver env = Start(pixels);
        env.Press(Key.C, ctrl: true);                       // copies the 16×16 region
        env.Press(Key.V, ctrl: true);
        env.Press(Key.H);                                   // flip the floating paste
        env.Click(32, ViewY);                               // place at (32, 0)
        env.Press(Key.Escape);
        Save(env);
        byte[] saved = ReadPixels(env, "/Art/tilemaps/art.png");
        Assert.Equal(7, Pixel(saved, 32 + 15, 0));
        Assert.Equal(0, Pixel(saved, 32, 0));
    }

    [Fact]
    public void PaletteColourIsEditedAndSaved()
    {
        using EnvironmentDriver env = Start();
        env.Click(76, PaletteY + 20);                           // MENU
        env.Press(Key.Enter);                               // EDIT COLOR (of the primary colour, 5 = white)
        env.Press(Key.Left);                                // R 7 → 6
        env.Press(Key.Enter);
        env.Click(76, PaletteY + 20);
        env.Press(Key.Down);
        env.Press(Key.Down);
        env.Press(Key.Enter);                               // SAVE PALETTE (the project's palette)
        string palette = env.Workspace.ReadText("/Art/palettes/default.pal")!;
        Assert.Contains("6 7 7    # 5", palette);
    }

    [Fact]
    public void ImportPlacesAPngAndExportWritesOne()
    {
        using var host = new TempDirectory();
        string source = Path.Combine(host.Path, "in.png");
        File.WriteAllBytes(source, PngImportTests.RgbPng(3, 3, (_, _) => ((byte)255, (byte)255, (byte)255)));
        using EnvironmentDriver env = Start();

        env.Dialogs.Answer = source;
        env.Click(102 + 5, 250);                            // IMPORT
        env.Tick(2);
        env.Click(64, ViewY + 64);                          // place the 3×3 image at (64, 64)
        env.Press(Key.Escape);

        string target = Path.Combine(host.Path, "out.png");
        env.Dialogs.Answer = target;
        env.Click(133 + 5, 250);                            // EXPORT
        env.Tick(2);
        byte[] exported = TilemapFormat.Pixels(TilemapFormat.FromPng(File.ReadAllBytes(target), "out"), "out");
        Assert.Equal(5, Pixel(exported, 64, 64));
        Assert.Equal(5, Pixel(exported, 66, 66));
        Assert.Equal(0, Pixel(exported, 67, 64));
    }

    [Fact]
    public void OpeningAnotherFileAsksToSaveChanges()
    {
        using EnvironmentDriver env = Start();
        WritePng(env, "/Art/tilemaps/other.png", new byte[65536]);
        env.Click(At(0, 0).X, At(0, 0).Y);              // a change
        env.Press(Key.Escape);                              // back to the Console
        env.Type("edit /Art/tilemaps/other.png");
        env.Text("n");                                      // do not save
        Assert.Equal(0, Pixel(ReadPixels(env, "/Art/tilemaps/art.png"), 0, 0));

        env.Click(At(0, 0).X, At(0, 0).Y);              // change other.png
        env.Press(Key.Escape);
        env.Type("edit /Art/tilemaps/art.png");
        env.Text("y");                                      // save it first
        Assert.Equal(5, Pixel(ReadPixels(env, "/Art/tilemaps/other.png"), 0, 0));
    }

    [Fact]
    public void AreaButtonsSelectARegionOfNByNTiles()
    {
        using EnvironmentDriver env = Start();
        env.Click(2 + (3 * 10) + 4, AreaY + 3);             // "8": an 8×8-tile region, 32×32 pixels
        env.Press(Key.F);
        env.Click(Work(32, 32, 0, 0).X, Work(32, 32, 0, 0).Y);
        Save(env);
        byte[] saved = ReadPixels(env, "/Art/tilemaps/art.png");
        Assert.Equal(5, Pixel(saved, 31, 31));
        Assert.Equal(0, Pixel(saved, 32, 0));
    }

    [Fact]
    public void ZoomSliderSetsTheWorkAreaScale()
    {
        using EnvironmentDriver env = Start();
        env.Click(380, 244);                                // top of the work area slider: 32×
        env.Click(93 + 32 + 2, 5 + 2);                      // the region no longer fits: pixel (1, 0) at x 127
        Save(env);
        byte[] saved = ReadPixels(env, "/Art/tilemaps/art.png");
        Assert.Equal(5, Pixel(saved, 1, 0));
        Assert.Equal(0, Pixel(saved, 4, 0));
    }

    [Fact]
    public void RoundBrushWithTheSizeSlider()
    {
        using EnvironmentDriver env = Start();
        env.Click(15, SettingsY + 10 + 3);                  // circle shape
        env.Click(55, SettingsY + 2 + 3);                   // size slider → 5
        env.Click(At(8, 8).X, At(8, 8).Y);
        Save(env);
        byte[] saved = ReadPixels(env, "/Art/tilemaps/art.png");
        Assert.Equal(5, Pixel(saved, 8, 8));
        Assert.Equal(5, Pixel(saved, 8, 6));
        Assert.Equal(5, Pixel(saved, 10, 8));
        Assert.Equal(5, Pixel(saved, 7, 7));
        Assert.Equal(0, Pixel(saved, 6, 6));                // corners stay outside the circle
        Assert.Equal(0, Pixel(saved, 10, 10));
    }

    // NEW menu rows under the toolbar: 0 tilemap, 1 tile region, 2 sprite, 3 animation.
    private static void NewMenu(EnvironmentDriver env, int row)
    {
        env.Click(7, 250);
        env.Click(10, 243 - (row * 7) - 3);
    }

    private static void TypeName(EnvironmentDriver env, string name)
    {
        for (int i = 0; i < 10; i++)
        {
            env.Press(Key.Backspace);
        }

        env.Text(name);
    }

    // Screen position of the centre of tilemap tile (x, y) in the tilemap view.
    private static (int X, int Y) Tile(int x, int y) => ((x * 4) + 2, ViewY + (y * 4) + 2);

    private static void DragTiles(EnvironmentDriver env, int x0, int y0, int x1, int y1) =>
        env.Drag(Tile(x0, y0).X, Tile(x0, y0).Y, Tile(x1, y1).X, Tile(x1, y1).Y);

    [Fact]
    public void NewSpriteFromTilesAndReplaceATile()
    {
        using EnvironmentDriver env = Start();
        NewMenu(env, 2);
        DragTiles(env, 4, 1, 5, 1);                         // the four-corner rectangle: tiles (4,1)-(5,1)
        TypeName(env, "hero");
        env.Press(Key.Enter);
        var sprite = SpriteFormat.ParseJson(env.Workspace.ReadText("/Art/sprites/hero.sprite")!, "hero");
        Assert.Equal("art", sprite.Tilemap);
        Assert.Equal(2, sprite.Width);
        Assert.Equal(new[] { 68, 69 }, sprite.Tiles);

        // SWAP: sprite tile 1 (the main screen shows the 2×1 sprite at 10×), then tilemap tile (7, 0).
        env.Click(40, 52);
        env.Click(Sprite(1, 0).X, Sprite(1, 0).Y);
        env.Click(Tile(7, 0).X, Tile(7, 0).Y);
        Save(env);
        Assert.Equal(new[] { 68, 7 }, SpriteFormat.ParseJson(env.Workspace.ReadText("/Art/sprites/hero.sprite")!, "hero").Tiles);
    }

    [Fact]
    public void NewTileRegionIsSavedAsARegionFile()
    {
        using EnvironmentDriver env = Start();
        NewMenu(env, 1);
        DragTiles(env, 4, 4, 5, 6);
        TypeName(env, "wall");
        env.Press(Key.Enter);
        Assert.Equal(new RegionDefinition("art", 4, 4, 2, 3), RegionFormat.ParseJson(env.Workspace.ReadText("/Art/regions/wall.region")!, "wall"));

        // The region is the main screen's area: painting edits its tiles.
        env.Click(Work(8, 12, 0, 0).X, Work(8, 12, 0, 0).Y);
        Save(env);
        Assert.Equal(5, Pixel(ReadPixels(env, "/Art/tilemaps/art.png"), 16, 16));
    }

    [Fact]
    public void AnimationKeyframesFromTileSwapsIncludingBeforeFrameZero()
    {
        using EnvironmentDriver env = Start();
        NewMenu(env, 3);
        DragTiles(env, 1, 0, 0, 0);                         // base sprite: tiles 0, 1
        TypeName(env, "walk");
        env.Press(Key.Enter);
        Assert.True(env.Workspace.Exists("/Art/animations/walk.anim"));

        for (int i = 0; i < 5; i++)
        {
            env.Click(66, 36);                              // next frame → 5
        }

        env.Click(10, 25);                                  // SWAP
        env.Click(Sprite(0, 0).X, Sprite(0, 0).Y);          // sprite tile 0
        env.Click(Tile(7, 0).X, Tile(7, 0).Y);              // → tile 7: a new keyframe at 5

        for (int i = 0; i < 8; i++)
        {
            env.Click(6, 36);                               // previous frame → -3
        }

        env.Click(Sprite(1, 0).X, Sprite(1, 0).Y);          // sprite tile 1
        env.Click(Tile(9, 0).X, Tile(9, 0).Y);              // a keyframe at -3 becomes frame 0; the others shift by 3
        Save(env);

        AnimationDefinition animation = AnimationFormat.ParseJson(env.Workspace.ReadText("/Art/animations/walk.anim")!, "walk");
        Assert.Equal(new[] { 3, 5, 1 }, animation.Frames.Select(f => f.Duration));
        Assert.Equal(new[] { 0, 9 }, animation.Frames[0].TileIds);
        Assert.Equal(new[] { 0, 1 }, animation.Frames[1].TileIds);
        Assert.Equal(new[] { 7, 1 }, animation.Frames[2].TileIds);
    }

    [Fact]
    public void ChooserOpensAnExistingSprite()
    {
        using EnvironmentDriver env = Start();
        env.Workspace.WriteText("/Art/sprites/b.sprite", """{ "tilemap": "art", "width": 1, "tiles": [3] }""");
        env.Click(2 + 44 + 5, 72);                          // SPR tab: the chooser lists + NEW, b.sprite, OTHER FOLDER...
        env.Click(10, 232 - (2 * 7) + 3);                   // row 1: b.sprite
        env.Click(40, 52);                                  // SWAP
        env.Click(Work(4, 4, 0, 0).X, Work(4, 4, 0, 0).Y);
        env.Click(Tile(2, 0).X, Tile(2, 0).Y);
        Save(env);
        Assert.Equal(new[] { 2 }, SpriteFormat.ParseJson(env.Workspace.ReadText("/Art/sprites/b.sprite")!, "b").Tiles);
    }

    // A pixel of a 2×1-tile (8×4-pixel) sprite in the work area (18×).
    private static (int X, int Y) Sprite(int tile, int y) => Work(8, 4, tile * 4, y);

    private static void OpenSprite(EnvironmentDriver env, string json)
    {
        env.Workspace.WriteText("/Art/sprites/b.sprite", json);
        env.Click(2 + 44 + 5, 72);                          // SPR tab
        env.Click(10, 232 - (2 * 7) + 3);                   // b.sprite
    }

    [Fact]
    public void PaintingASpriteEditsTheTilesItUses()
    {
        using EnvironmentDriver env = Start();
        OpenSprite(env, """{ "tilemap": "art", "width": 2, "tiles": [70, 3] }""");   // 2×1 tiles at 10×
        env.Click(Sprite(0, 0).X, Sprite(0, 0).Y);          // brush: sprite pixel (0, 0) = tile 70 = (6, 1)
        env.Click(Sprite(1, 0).X, Sprite(1, 0).Y);          // sprite pixel (4, 0) = tile 3
        env.Press(Key.F);
        env.Click(Work(8, 4, 1, 0).X, Work(8, 4, 1, 0).Y, MouseButton.Right);   // fill with the secondary colour (0): no change
        Save(env);
        byte[] saved = ReadPixels(env, "/Art/tilemaps/art.png");
        Assert.Equal(5, Pixel(saved, 24, 4));
        Assert.Equal(5, Pixel(saved, 12, 0));
        Assert.Equal(0, Pixel(saved, 0, 0));
    }

    [Fact]
    public void SwapReplacesASelectedBlockOfSpriteTiles()
    {
        using EnvironmentDriver env = Start();
        OpenSprite(env, """{ "tilemap": "art", "width": 2, "tiles": [70, 3] }""");
        env.Click(40, 52);                                  // SWAP
        env.Drag(Sprite(0, 0).X, Sprite(0, 0).Y, Sprite(1, 0).X, Sprite(1, 0).Y);   // both sprite tiles
        env.Click(Tile(10, 2).X, Tile(10, 2).Y);            // the block starting at tile (10, 2)
        Save(env);
        Assert.Equal(new[] { 138, 139 }, SpriteFormat.ParseJson(env.Workspace.ReadText("/Art/sprites/b.sprite")!, "b").Tiles);
    }

    [Fact]
    public void TilesAreCopiedAndPastedOnTheTilemap()
    {
        var pixels = new byte[65536];
        pixels[0] = 7;                                      // pixel (0, 0) of tile 0
        pixels[(3 * 256) + 3] = 9;                          // pixel (3, 3) of tile 0
        using EnvironmentDriver env = Start(pixels);
        env.Click(2 + 4, AreaY + 3);                        // "1": tile (0, 0)
        env.Click(64 + 6, AreaY + 3);                       // COPY
        env.Click(77 + 6, AreaY + 3);                       // PASTE
        env.Click(Tile(10, 2).X, Tile(10, 2).Y);
        env.Click(Tile(12, 2).X, Tile(12, 2).Y);            // one shot: this click selects
        env.Click(77 + 6, AreaY + 3);                       // PASTE again
        env.Click(Tile(3, 5).X, Tile(3, 5).Y);
        Save(env);
        byte[] saved = ReadPixels(env, "/Art/tilemaps/art.png");
        Assert.Equal(7, Pixel(saved, 40, 8));
        Assert.Equal(9, Pixel(saved, 43, 11));
        Assert.Equal(0, Pixel(saved, 41, 8));
        Assert.Equal(7, Pixel(saved, 12, 20));
        Assert.Equal(0, Pixel(saved, 48, 8));
    }

    [Fact]
    public void TilemapZoomSliderScalesTheTilemapPanel()
    {
        using EnvironmentDriver env = Start();
        env.Click(88, ViewY + 75);                          // top of the tilemap slider: 8×, around the centre pixel (40, 38)
        env.Click(2, ViewY + 2);                            // scroll (35, 34): pixel (35, 34) is tile (8, 8)
        env.Click(Work(4, 4, 0, 0).X, Work(4, 4, 0, 0).Y);
        Save(env);
        Assert.Equal(5, Pixel(ReadPixels(env, "/Art/tilemaps/art.png"), 32, 32));
    }

    [Fact]
    public void NewEmptyTilemap()
    {
        using EnvironmentDriver env = Start();
        NewMenu(env, 0);
        TypeName(env, "more");
        env.Press(Key.Enter);
        Assert.Equal(new byte[65536], ReadPixels(env, "/Art/tilemaps/more.png"));
    }

    [Fact]
    public void ClickWithTheSelectToolDeselects()
    {
        var pixels = new byte[65536];
        Array.Fill(pixels, (byte)7);
        using EnvironmentDriver env = Start(pixels);
        env.Press(Key.S);
        env.Drag(At(1, 1).X, At(1, 1).Y, At(2, 2).X, At(2, 2).Y);   // select 2×2 pixels
        env.Click(At(10, 10).X, At(10, 10).Y, holdTicks: 6);        // a real click lasts several ticks
        env.Press(Key.Delete);                                      // nothing selected: clears the region
        Save(env);
        byte[] saved = ReadPixels(env, "/Art/tilemaps/art.png");
        Assert.Equal(0, Pixel(saved, 10, 10));
        Assert.Equal(0, Pixel(saved, 15, 15));
        Assert.Equal(7, Pixel(saved, 16, 0));                       // outside the region
    }

    [Fact]
    public void SelectionClearsOnlyTheSelectedPixels()
    {
        var pixels = new byte[65536];
        Array.Fill(pixels, (byte)7);
        using EnvironmentDriver env = Start(pixels);
        env.Press(Key.S);
        env.Drag(At(1, 1).X, At(1, 1).Y, At(2, 2).X, At(2, 2).Y);
        env.Press(Key.Delete);
        Save(env);
        byte[] saved = ReadPixels(env, "/Art/tilemaps/art.png");
        Assert.Equal(0, Pixel(saved, 1, 1));
        Assert.Equal(0, Pixel(saved, 2, 2));
        Assert.Equal(7, Pixel(saved, 3, 3));
    }

    [Fact]
    public void SquareBrushOfSizeThreeFillsTheSquare()
    {
        using EnvironmentDriver env = Start();
        env.Click(40, SettingsY + 2 + 3);                   // size slider → 3
        env.Click(At(8, 8).X, At(8, 8).Y);
        Save(env);
        byte[] saved = ReadPixels(env, "/Art/tilemaps/art.png");
        Assert.Equal(5, Pixel(saved, 7, 7));
        Assert.Equal(5, Pixel(saved, 9, 9));
        Assert.Equal(0, Pixel(saved, 10, 8));
    }
    [Fact]
    public void TilemapClicksInTheSpriteModePickTilesWithoutChangingTheSprite()
    {
        var pixels = new byte[65536];
        pixels[(4 * 256) + 24] = 7;                         // pixel (0, 0) of tile 70 = (6, 1)
        using EnvironmentDriver env = Start(pixels);
        OpenSprite(env, """{ "tilemap": "art", "width": 2, "tiles": [70, 3] }""");
        DragTiles(env, 6, 1, 7, 1);                         // pick tiles (6, 1)-(7, 1)
        env.Click(64 + 6, AreaY + 3);                       // COPY
        env.Click(77 + 6, AreaY + 3);                       // PASTE
        env.Click(Tile(2, 5).X, Tile(2, 5).Y);
        Save(env);
        Assert.Equal(new[] { 70, 3 }, SpriteFormat.ParseJson(env.Workspace.ReadText("/Art/sprites/b.sprite")!, "b").Tiles);
        Assert.Equal(7, Pixel(ReadPixels(env, "/Art/tilemaps/art.png"), 8, 20));
    }

    [Fact]
    public void TabSwapsTheTilemapAndTheWorkArea()
    {
        using EnvironmentDriver env = Start();
        env.Press(Key.Tab);                                 // the tilemap fills the big area, the work area the panel
        env.Click(93 + (5 * 4) + 2, 5 + (3 * 4) + 2);       // tile (5, 3)
        env.Click(2 + 9, ViewY + 9);                        // one tile at 19× in the 80×76 panel: pixel (0, 0)
        env.Click(378, 250);                                // the swap button: back
        env.Click(Work(4, 4, 3, 3).X, Work(4, 4, 3, 3).Y);
        Save(env);
        byte[] saved = ReadPixels(env, "/Art/tilemaps/art.png");
        Assert.Equal(5, Pixel(saved, 20, 12));
        Assert.Equal(5, Pixel(saved, 23, 15));
    }
    [Fact]
    public void TransformMovesAndScalesTheSelection()
    {
        var pixels = new byte[65536];
        pixels[(1 * 256) + 1] = 7;
        pixels[(2 * 256) + 2] = 7;
        using EnvironmentDriver env = Start(pixels);
        env.Press(Key.T);
        env.Drag(At(1, 1).X, At(1, 1).Y, At(2, 2).X, At(2, 2).Y);   // no selection yet: selects 2×2 pixels
        env.Drag(At(1, 1).X, At(1, 1).Y, At(5, 1).X, At(5, 1).Y);   // moves it 4 pixels right
        Save(env);
        byte[] moved = ReadPixels(env, "/Art/tilemaps/art.png");
        Assert.Equal(0, Pixel(moved, 1, 1));
        Assert.Equal(7, Pixel(moved, 5, 1));
        Assert.Equal(7, Pixel(moved, 6, 2));

        // The upper-right handle of the selection (5, 1)–(6, 2), at 15× from (112, 5), dragged to pixel (8, 4).
        env.Drag(112 + (7 * 15) - 1, 5 + (3 * 15) - 1, At(8, 4).X, At(8, 4).Y);
        Save(env);
        byte[] scaled = ReadPixels(env, "/Art/tilemaps/art.png");
        Assert.Equal(7, Pixel(scaled, 5, 1));
        Assert.Equal(7, Pixel(scaled, 6, 2));
        Assert.Equal(7, Pixel(scaled, 7, 3));
        Assert.Equal(7, Pixel(scaled, 8, 4));
        Assert.Equal(0, Pixel(scaled, 7, 1));
    }

    [Fact]
    public void TransformMovesTheTileBlockOnTheTilemap()
    {
        var pixels = new byte[65536];
        pixels[0] = 7;
        using EnvironmentDriver env = Start(pixels);
        env.Press(Key.T);
        env.Click(2 + 4, AreaY + 3);                        // the block: tile (0, 0)
        env.Drag(Tile(0, 0).X, Tile(0, 0).Y, Tile(10, 2).X, Tile(10, 2).Y);
        Save(env);
        byte[] saved = ReadPixels(env, "/Art/tilemaps/art.png");
        Assert.Equal(0, Pixel(saved, 0, 0));
        Assert.Equal(7, Pixel(saved, 40, 8));
    }

    // Centre of timeline frame f (the timeline starts at frame -4, 4 pixels per frame).
    private static int FrameX(int f) => 2 + ((f + 4) * 4) + 1;

    [Fact]
    public void TimelineRangeStretchesAndPlaybackSpeedScales()
    {
        using EnvironmentDriver env = Start();
        NewMenu(env, 3);
        DragTiles(env, 1, 0, 0, 0);                         // base sprite: tiles 0, 1
        TypeName(env, "walk");
        env.Press(Key.Enter);
        for (int i = 0; i < 5; i++)
        {
            env.Click(66, 36);                              // next frame → 5
        }

        env.Click(10, 25);                                  // SWAP
        env.Click(Sprite(0, 0).X, Sprite(0, 0).Y);
        env.Click(Tile(7, 0).X, Tile(7, 0).Y);              // keyframe at 5; the animation is frames 0..5

        env.Drag(FrameX(0), 52, FrameX(5), 52, button: MouseButton.Right);   // select frames 0..5
        env.Drag(FrameX(5), 52, FrameX(11), 52);            // stretch them to 0..11: the keyframe moves to 10
        Save(env);
        AnimationDefinition stretched = AnimationFormat.ParseJson(env.Workspace.ReadText("/Art/animations/walk.anim")!, "walk");
        Assert.Equal(new[] { 10, 2 }, stretched.Frames.Select(f => f.Duration));

        env.Click(65, 9);                                   // speed slider end: 1000 %
        env.Click(82, 36);                                  // loop off
        env.Click(37, 36);                                  // play: 10 frames a tick, stops at the last frame (11)
        env.Tick(3);
        env.Click(Sprite(1, 0).X, Sprite(1, 0).Y);
        env.Click(Tile(9, 0).X, Tile(9, 0).Y);              // a keyframe at 11
        Save(env);
        AnimationDefinition played = AnimationFormat.ParseJson(env.Workspace.ReadText("/Art/animations/walk.anim")!, "walk");
        Assert.Equal(new[] { 10, 1, 2 }, played.Frames.Select(f => f.Duration));
    }

    [Fact]
    public void DraggingInsideTheSelectedTileAreaMovesIt()
    {
        var pixels = new byte[65536];
        Array.Fill(pixels, (byte)7);
        using EnvironmentDriver env = Start(pixels);        // the 4×4 tile area at tile (0, 0)
        DragTiles(env, 1, 1, 5, 3);                         // moved by (4, 2): now at tile (4, 2)
        env.Press(Key.Delete);                              // clears the area
        Save(env);
        byte[] saved = ReadPixels(env, "/Art/tilemaps/art.png");
        Assert.Equal(7, Pixel(saved, 0, 0));
        Assert.Equal(0, Pixel(saved, 16, 8));
        Assert.Equal(0, Pixel(saved, 31, 23));
        Assert.Equal(7, Pixel(saved, 32, 24));

        env.Click(Tile(5, 3).X, Tile(5, 3).Y);              // a click inside without a drag: just that tile
        env.Click(Tile(0, 0).X, Tile(0, 0).Y);              // outside: a new one-tile area
        env.Press(Key.Delete);
        Save(env);
        saved = ReadPixels(env, "/Art/tilemaps/art.png");
        Assert.Equal(0, Pixel(saved, 0, 0));
        Assert.Equal(7, Pixel(saved, 4, 4));
    }

    [Fact]
    public void AKeyframeIsDraggedAlongTheTimeline()
    {
        using EnvironmentDriver env = Start();
        NewMenu(env, 3);
        DragTiles(env, 1, 0, 0, 0);
        TypeName(env, "walk");
        env.Press(Key.Enter);
        for (int i = 0; i < 5; i++)
        {
            env.Click(66, 36);                              // next frame → 5
        }

        env.Click(10, 25);                                  // SWAP
        env.Click(Sprite(0, 0).X, Sprite(0, 0).Y);
        env.Click(Tile(7, 0).X, Tile(7, 0).Y);              // keyframe at 5
        env.Drag(FrameX(5), 52, FrameX(2), 52);             // moved to 2
        Save(env);
        AnimationDefinition walk = AnimationFormat.ParseJson(env.Workspace.ReadText("/Art/animations/walk.anim")!, "walk");
        Assert.Equal(new[] { 2, 1 }, walk.Frames.Select(f => f.Duration));

        env.Drag(FrameX(2), 52, FrameX(0), 52);             // not onto the first keyframe: it stops at 1
        Save(env);
        walk = AnimationFormat.ParseJson(env.Workspace.ReadText("/Art/animations/walk.anim")!, "walk");
        Assert.Equal(new[] { 1, 1 }, walk.Frames.Select(f => f.Duration));
    }

    [Fact]
    public void SelButtonSelectsFramesAndTheStretchContinuesOutsideThePanel()
    {
        using EnvironmentDriver env = Start();
        NewMenu(env, 3);
        DragTiles(env, 1, 0, 0, 0);
        TypeName(env, "walk");
        env.Press(Key.Enter);
        for (int i = 0; i < 5; i++)
        {
            env.Click(66, 36);                              // next frame → 5
        }

        env.Click(10, 25);                                  // SWAP
        env.Click(Sprite(0, 0).X, Sprite(0, 0).Y);
        env.Click(Tile(7, 0).X, Tile(7, 0).Y);              // keyframe at 5
        env.Click(30, 25);                                  // SEL
        env.Drag(FrameX(5), 52, FrameX(0), 52);             // frames 0..5, selected backwards with the left button
        env.Drag(FrameX(5), 52, FrameX(2), 100);            // compress to 0..2, the mouse above the panel
        Save(env);
        AnimationDefinition walk = AnimationFormat.ParseJson(env.Workspace.ReadText("/Art/animations/walk.anim")!, "walk");
        Assert.Equal(new[] { 2, 1 }, walk.Frames.Select(f => f.Duration));
    }

    [Fact]
    public void FlipNeedsASelection()
    {
        var pixels = new byte[65536];
        pixels[(1 * 256) + 1] = 7;
        using EnvironmentDriver env = Start(pixels);
        env.Press(Key.H);                                   // nothing selected: no change
        env.Press(Key.R);
        Save(env);
        Assert.Equal(7, Pixel(ReadPixels(env, "/Art/tilemaps/art.png"), 1, 1));

        env.Press(Key.S);
        env.Drag(At(1, 1).X, At(1, 1).Y, At(4, 4).X, At(4, 4).Y);
        env.Press(Key.H);
        Save(env);
        byte[] saved = ReadPixels(env, "/Art/tilemaps/art.png");
        Assert.Equal(0, Pixel(saved, 1, 1));
        Assert.Equal(7, Pixel(saved, 4, 1));
    }
}
