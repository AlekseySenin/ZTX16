using ZTX16.Cartridge;
using ZTX16.Platform.Graphics;

namespace ZTX16.Tests;

public class FontUnicodeTests
{
    // Glyph 'A'-like block at tile 0 for slot 128, a different one at tile 2 for '?'.
    private const string Json = """
        {
          "tilemap": "t", "glyphWidth": 1, "glyphHeight": 1, "lineHeight": 5, "advance": 4,
          "characters": [
            { "code": 63, "tile": 2 },
            { "code": 128, "unicode": "Ж", "tile": 0 },
            { "code": 129, "unicode": "😀", "tile": 0, "advance": 6 }
          ]
        }
        """;

    [Fact]
    public void CustomSlotsNameTheirCharacterAndRoundTrip()
    {
        FontDefinition font = FontFormat.ParseJson(Json, "u.font");
        Assert.Equal('Ж', font.Unicode[0]);
        Assert.Equal(0x1F600, font.Unicode[1]);
        Assert.Equal(128, font.SlotOf('Ж'));
        Assert.Equal(129, font.SlotOf(0x1F600));
        Assert.Equal(65, font.SlotOf('A'));              // ASCII is fixed
        Assert.Equal(-1, font.SlotOf('Я'));              // not in this font

        string json = FontFormat.FormatJson(font);
        Assert.Contains("\"unicode\": \"Ж\"", json);     // written as the character itself
        Assert.Equal(font.Unicode, FontFormat.ParseJson(json, "again.font").Unicode);
        Assert.Equal(font.Unicode, FontFormat.Decode(FontFormat.Encode(font), "f").Unicode);
    }

    [Fact]
    public void FontDataWithoutTheUnicodeTableStillLoads()
    {
        FontDefinition font = FontFormat.ParseJson(Json, "u.font");
        byte[] data = FontFormat.Encode(font);
        byte[] old = data[..^((FontFormat.CustomSlots * 4) + 2)];      // without the Unicode table and the (empty) fallback name
        FontDefinition decoded = FontFormat.Decode(old, "old");
        Assert.Equal(font.GlyphTiles, decoded.GlyphTiles);
        Assert.All(decoded.Unicode, point => Assert.Equal(0, point));
    }

    [Theory]
    [InlineData("""{ "tilemap": "t", "characters": [ { "code": 65, "unicode": "Ж" } ] }""", "ASCII")]
    [InlineData("""{ "tilemap": "t", "characters": [ { "code": 128, "unicode": "Ж" }, { "code": 130, "unicode": "Ж" } ] }""", "more than one slot")]
    [InlineData("""{ "tilemap": "t", "characters": [ { "code": 128, "unicode": "AB" } ] }""", "exactly one character")]
    [InlineData("""{ "tilemap": "t", "characters": [ { "code": 128, "unicode": "a" } ] }""", "ASCII stays")]
    public void BadMappingsAreRejected(string json, string expected)
    {
        var e = Assert.Throws<ProjectException>(() => FontFormat.ParseJson(json, "bad.font"));
        Assert.Contains(expected, e.Message);
    }

    [Fact]
    public void TheRendererLooksCharactersUpInTheFontsOwnTable()
    {
        FontDefinition definition = FontFormat.ParseJson(Json, "u.font");
        byte[] tilemap = new byte[256 * 256];
        tilemap[0] = 1;                                   // tile 0: its lower-left pixel
        tilemap[8 + 3] = 1;                               // tile 2: a pixel at (3, 0)
        var font = new RuntimeFont(definition, tilemap);

        GraphicsLayer layer = new GraphicsSystem().Layers[0];
        TextRenderer.Draw(layer, font, "Ж", 10, 10, 5, 0, 0, false);
        Assert.Equal(5, layer.GetPixel(10, 10));          // slot 128's glyph

        layer = new GraphicsSystem().Layers[0];
        TextRenderer.Draw(layer, font, "Я", 10, 10, 5, 0, 0, false);
        Assert.Equal(0, layer.GetPixel(10, 10));
        Assert.Equal(5, layer.GetPixel(13, 10));          // unmapped: the '?' glyph (interim fallback)

        // A character outside the 16-bit range is one character: one advance, not two.
        Assert.Equal(6, TextRenderer.Measure(font, "😀"));
        Assert.Equal(4 + 6, TextRenderer.Measure(font, "Ж😀"));
    }
}

public class FontEditorTests
{
    private static EnvironmentDriver Start()
    {
        var env = new EnvironmentDriver();
        string source = Path.Combine(CartridgeCompiler.RepositoryRoot, "samples", "HelloSquare");
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(source, file).Replace('\\', '/');
            if (!relative.StartsWith("bin/") && !relative.StartsWith("obj/"))
            {
                env.Workspace.CreateDirectory("/Hello/" + Path.GetDirectoryName(relative)!.Replace('\\', '/'));
                Assert.Equal("", env.Workspace.WriteBytes("/Hello/" + relative, File.ReadAllBytes(file)));
            }
        }

        Assert.True(env.Environment.SwitchTo("font"));
        env.Environment.AfterTick();
        env.Tick(2);
        Assert.Equal("font", env.Active.Name);
        return env;
    }

    private static void NewFont(EnvironmentDriver env, string name)
    {
        env.Click(5, 249);                                // NEW
        env.Text(name);
        env.Press(Key.Enter);
    }

    private static byte[] Tilemap(EnvironmentDriver env, string name) =>
        TilemapFormat.Pixels(TilemapFormat.FromPng(env.Workspace.ReadBytes("/Hello/tilemaps/" + name + ".png")!, name), "tilemap");

    private static FontDefinition Font(EnvironmentDriver env, string name) =>
        FontFormat.ParseJson(env.Workspace.ReadText("/Hello/fonts/" + name + ".font")!, name);

    [Fact]
    public void NewMakesAFontWithTheBuiltInAsciiGlyphs()
    {
        using EnvironmentDriver env = Start();
        NewFont(env, "pixel");
        FontDefinition font = Font(env, "pixel");
        Assert.Equal("pixel", font.Tilemap);
        Assert.Equal(2, font.GlyphWidth);
        Assert.Equal((60 * 64) + 2, font.GlyphTiles['A']); // second glyph row from the top, third column
        Assert.Equal(-1, font.GlyphTiles[128]);
        Assert.Contains(Tilemap(env, "pixel"), p => p != 0);
    }

    [Fact]
    public void DrawingOnTheCanvasChangesTheGlyph()
    {
        using EnvironmentDriver env = Start();
        NewFont(env, "pixel");
        Assert.Equal(0, Tilemap(env, "pixel")[(240 * 256) + 8]); // 'A' has an empty bottom-left pixel

        // 'A' is selected; its 8x8 glyph shows at zoom 11 from (15, 153).
        env.Click(20, 158);
        env.Press(Key.S, ctrl: true);
        Assert.NotEqual(0, Tilemap(env, "pixel")[(240 * 256) + 8]);

        env.Press(Key.Z, ctrl: true);
        env.Press(Key.S, ctrl: true);
        Assert.Equal(0, Tilemap(env, "pixel")[(240 * 256) + 8]);
    }

    [Fact]
    public void ACustomSlotGetsItsCharacterAndAGlyph()
    {
        using EnvironmentDriver env = Start();
        NewFont(env, "pixel");
        env.Press(Key.Home);                             // the list: Tab, ASCII 32..126, then slot 128
        for (int i = 0; i < 12; i++)
        {
            env.Press(Key.PageDown);                     // 8 entries each
        }

        env.Click(55, 145);                               // the character field
        env.Text("Ж");
        env.Click(25, 196);                               // GIVE IT A PLACE
        env.Press(Key.S, ctrl: true);

        FontDefinition font = Font(env, "pixel");
        Assert.Equal(128, font.SlotOf('Ж'));
        Assert.True(font.GlyphTiles[128] >= 0);
        Assert.Contains("\"unicode\": \"Ж\"", env.Workspace.ReadText("/Hello/fonts/pixel.font")!);
    }
}

public class FontEditorGlyphTests
{
    private static EnvironmentDriver Start()
    {
        var env = new EnvironmentDriver();
        string source = Path.Combine(CartridgeCompiler.RepositoryRoot, "samples", "HelloSquare");
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(source, file).Replace('\\', '/');
            if (!relative.StartsWith("bin/") && !relative.StartsWith("obj/"))
            {
                env.Workspace.CreateDirectory("/Hello/" + Path.GetDirectoryName(relative)!.Replace('\\', '/'));
                Assert.Equal("", env.Workspace.WriteBytes("/Hello/" + relative, File.ReadAllBytes(file)));
            }
        }

        Assert.True(env.Environment.SwitchTo("font"));
        env.Environment.AfterTick();
        env.Tick(2);
        return env;
    }

    private static FontDefinition Font(EnvironmentDriver env, string name) =>
        FontFormat.ParseJson(env.Workspace.ReadText("/Hello/fonts/" + name + ".font")!, name);

    [Fact]
    public void TheGlyphSizeIsChosenWhenTheFontIsMade()
    {
        using EnvironmentDriver env = Start();
        env.Click(5, 249);                                // NEW
        env.Click(190, 126);                              // glyph height + : 2x3 tiles (8x12 pixels)
        env.Text("tall");
        env.Press(Key.Enter);
        FontDefinition font = Font(env, "tall");
        Assert.Equal(2, font.GlyphWidth);
        Assert.Equal(3, font.GlyphHeight);
        Assert.Equal((58 * 64) + 2, font.GlyphTiles['A']); // glyph cell 33: second row of 32, third column
        Assert.Equal(13, font.LineHeight);
    }

    [Fact]
    public void ImportMakesANewFontFromAPngSheet()
    {
        using EnvironmentDriver env = Start();
        env.Dialogs.Answer = Path.Combine(CartridgeCompiler.RepositoryRoot, "samples", "HelloSquare", "tilemaps", "art.png");
        env.Click(105, 249);                              // IMPORT
        env.Tick(2);
        for (int i = 0; i < 3; i++)
        {
            env.Press(Key.Backspace);                     // the name starts as "art", which is taken
        }

        env.Text("sheet");
        env.Press(Key.Enter);
        FontDefinition font = Font(env, "sheet");
        Assert.Equal("sheet", font.Tilemap);
        Assert.Equal(62 * 64, font.GlyphTiles[' ']);
        byte[] art = TilemapFormat.Pixels(TilemapFormat.FromPng(env.Workspace.ReadBytes("/Hello/tilemaps/art.png")!, "art"), "art");
        byte[] sheet = TilemapFormat.Pixels(TilemapFormat.FromPng(env.Workspace.ReadBytes("/Hello/tilemaps/sheet.png")!, "sheet"), "sheet");
        int background = art.GroupBy(p => p).OrderByDescending(g => g.Count()).First().Key;
        Assert.Equal(art.Select(p => p == background ? (byte)0 : p).ToArray(), sheet); // the background becomes empty
    }

    [Fact]
    public void ChooseGlyphSharesAGlyphByNumberOrOnTheTilemap()
    {
        using EnvironmentDriver env = Start();
        env.Click(5, 249);
        env.Text("pixel");
        env.Press(Key.Enter);
        env.Press(Key.Home);
        for (int i = 0; i < 12; i++)
        {
            env.Press(Key.PageDown);                      // slot 128
        }

        env.Click(10, 121);                               // CHOOSE GLYPH
        env.Text("33");                                   // glyph 33 is 'A'
        env.Press(Key.Enter);

        env.Press(Key.Down);                              // slot 129
        env.Click(10, 121);
        env.Click(131, 231);                              // 'A' on the tilemap

        env.Press(Key.S, ctrl: true);
        FontDefinition font = Font(env, "pixel");
        Assert.Equal(font.GlyphTiles['A'], font.GlyphTiles[128]);
        Assert.Equal(font.GlyphTiles['A'], font.GlyphTiles[129]);
    }
}
