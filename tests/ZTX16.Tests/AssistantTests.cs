using ZTX16.Cartridge;
using ZTX16.Platform.Authoring;
using ZTX16.Platform.Graphics;
using ZTX16.Platform.Runtime;
using ZTX16.Toolchain;

namespace ZTX16.Tests;

public class AssistantTests
{
    // ---- fonts: a chain of alphabets ----------------------------------------------------------------------

    [Fact]
    public void AFontFallsBackToTheNextFontOfItsChain()
    {
        var cartridge = ProjectBuilder.Build(Path.Combine(CartridgeCompiler.RepositoryRoot, "apps", "Assistant"), ProjectFixtures.CoreDirectory);
        var store = new ResourceStore(cartridge.Resources);
        RuntimeFont latin = store.Font("latin");
        RuntimeFont cyrillic = store.Font("cyrillic");
        Assert.Same(cyrillic, latin.Fallback);

        Assert.Equal('A', latin.Resolve('A', out RuntimeFont owner));             // ASCII: the first font
        Assert.Same(latin, owner);
        foreach (char c in "АБВГҐДЕЄЖЗИІЇЙКЛМНОПРСТУФХЦЧШЩЬЮЯабвгґдеєжзиіїйклмнопрстуфхцчшщьюя")
        {
            int slot = latin.Resolve(c, out owner);                                  // every Ukrainian letter: the Cyrillic font
            Assert.Same(cyrillic, owner);
            Assert.True(slot >= FontFormat.FirstCustomSlot, "no glyph for " + c);
            Assert.True(cyrillic.Definition.GlyphTiles[slot] >= 0, "no glyph for " + c);
        }

        Assert.Equal('?', latin.Resolve('あ', out owner));                          // an alphabet no font of the chain has
        Assert.Same(latin, owner);
    }

    [Fact]
    public void TheFallbackIsKeptByTheFormatsAndTheFontEditor()
    {
        const string json = "{ \"tilemap\": \"t\", \"fallback\": \"kana\", \"ranges\": [ { \"first\": 65, \"last\": 66, \"tile\": 0 } ] }";
        FontDefinition font = FontFormat.ParseJson(json, "a.font");
        Assert.Equal("kana", font.Fallback);
        Assert.Equal("kana", FontFormat.Decode(FontFormat.Encode(font), "a").Fallback);
        Assert.Equal("kana", FontFormat.ParseJson(FontFormat.FormatJson(font), "a.font").Fallback);
        Assert.Equal("", FontFormat.ParseJson("{ \"tilemap\": \"t\" }", "b.font").Fallback);

        // Old cartridge data (no fallback name at the end) still decodes.
        byte[] data = FontFormat.Encode(font with { Fallback = "" });
        Assert.Equal("", FontFormat.Decode(data[..^2], "old").Fallback);

        // The font editor saves glyphs, not the chain: a save over the file keeps its fallback.
        using var dir = new TempDirectory();
        var workspace = new Workspace(dir.Path);
        workspace.WriteText("/f.font", json);
        int[] values = FontCodec.Load(workspace, "/f.font", out string tilemap, out string error)!;
        Assert.Equal("", error);
        Assert.Equal("", FontCodec.Save(workspace, "/f.font", tilemap, values));
        Assert.Contains("\"fallback\": \"kana\"", workspace.ReadText("/f.font"));
    }

    // ---- Claude Code's stream-json ---------------------------------------------------------------------------

    [Fact]
    public void TheStreamOfClaudeCodeBecomesEvents()
    {
        string folder = Path.Combine(Path.GetTempPath(), "Game");
        IReadOnlyList<AssistantEvent> events = ClaudeCodeAssistant.ParseLine(
            "{\"type\":\"system\",\"subtype\":\"init\",\"session_id\":\"abc-1\"}", folder, out string session);
        Assert.Empty(events);
        Assert.Equal("abc-1", session);

        string edit = System.Text.Json.JsonSerializer.Serialize(Path.Combine(folder, "code", "Game.cs"));
        events = ClaudeCodeAssistant.ParseLine(
            "{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"thinking\",\"thinking\":\"\"},"
            + "{\"type\":\"text\",\"text\":\"**Готово** — “стрибок”…\"},"
            + "{\"type\":\"tool_use\",\"name\":\"Edit\",\"input\":{\"file_path\":" + edit + "}}]},\"session_id\":\"abc-1\"}",
            folder, out _);
        Assert.Equal(2, events.Count);
        Assert.Equal(new AssistantEvent(AssistantEventKind.Text, "Готово - \"стрибок\"..."), events[0]);
        Assert.Equal(new AssistantEvent(AssistantEventKind.Action, "Edit code/Game.cs"), events[1]);

        events = ClaudeCodeAssistant.ParseLine("{\"type\":\"result\",\"is_error\":false,\"duration_ms\":3210,\"result\":\"Готово\"}", folder, out _);
        Assert.Equal(new AssistantEvent(AssistantEventKind.Done, "3.2 s"), Assert.Single(events));
        events = ClaudeCodeAssistant.ParseLine("{\"type\":\"result\",\"is_error\":true,\"result\":\"Not logged in\"}", folder, out _);
        Assert.Equal(new AssistantEvent(AssistantEventKind.Error, "Not logged in"), Assert.Single(events));
        Assert.Empty(ClaudeCodeAssistant.ParseLine("not json", folder, out _));
    }

    [Fact]
    public void ATurnContinuesTheConversationAndMayNotRunCommands()
    {
        IReadOnlyList<string> first = ClaudeCodeAssistant.Arguments("");
        Assert.DoesNotContain("--resume", first);
        Assert.Contains("stream-json", first);
        Assert.Equal("acceptEdits", first[first.ToList().IndexOf("--permission-mode") + 1]);
        Assert.Contains("Bash", first);
        IReadOnlyList<string> next = ClaudeCodeAssistant.Arguments("abc-1");
        Assert.Equal("abc-1", next[^1]);
        Assert.Contains("not found", new ClaudeCodeAssistant(null).Check());
        Assert.NotEqual("", new ClaudeCodeAssistant(null).Send("hi", "."));
    }

    // ---- the AI app (F10) -----------------------------------------------------------------------------------

    [Fact]
    public void TheAiAppSendsAPromptAndShowsTheAnswer()
    {
        using var env = new EnvironmentDriver();
        env.Type("startproject \"Chat\"");
        Assert.True(env.Environment.SwitchTo("ai"));
        env.Environment.AfterTick();
        env.Tick(2);
        Assert.Equal(10, env.Environment.Settings.Order.Length);
        Assert.Equal("ai", env.Environment.Settings.AppOnKey(10));

        env.Text("Привіт, додай стрибок");
        env.Press(Key.Enter);
        var (prompt, folder) = Assert.Single(env.Assistant.Prompts);
        Assert.Equal("Привіт, додай стрибок", prompt);
        Assert.Equal(Path.Combine(env.Workspace.Root, "Chat"), folder);       // it works in the current project

        byte[] before = Frame(env);
        env.Assistant.Answer(
            new AssistantEvent(AssistantEventKind.Text, "Готово: Player стрибає на Space."),
            new AssistantEvent(AssistantEventKind.Action, "Edit code/Game.cs"),
            new AssistantEvent(AssistantEventKind.Done, "2.0 s"));
        env.Tick(2);
        Assert.NotEqual(before, Frame(env));                                    // the answer is on the screen

        env.Text("ще");
        env.Press(Key.Enter, shift: true);                                      // Shift+Enter: a new line, not sent
        Assert.Single(env.Assistant.Prompts);
        env.Text("раз");
        env.Press(Key.Enter);
        Assert.Equal("ще" + (char)10 + "раз", env.Assistant.Prompts[1].Prompt);

        env.Click(384 - 98 + 5, 8);                                             // NEW
        env.Tick();
        Assert.Equal(1, env.Assistant.Resets);
    }

    private static byte[] Frame(EnvironmentDriver env)
    {
        var g = env.Active.Session.Graphics;
        var frame = new byte[g.ScreenWidth * g.ScreenHeight];
        g.Compose(frame);
        return frame;
    }
}
