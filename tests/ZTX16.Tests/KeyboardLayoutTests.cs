using ZTX16.Cartridge;
using ZTX16.Platform.Input;
using ZTX16.Platform.Runtime;
using ZTX16.Platform.Execution;
using ZTX16.VM;
using ZTX16.Toolchain;

namespace ZTX16.Tests;

public class LayoutFormatTests
{
    private const string Json = """
        { "keys": [
          { "key": "U", "plain": "г", "shift": "Г", "alt": "ґ", "altShift": "Ґ" },
          { "key": "Digit3", "shift": "№" }
        ] }
        """;

    [Fact]
    public void JsonAndBinaryRoundTrip()
    {
        LayoutDefinition layout = LayoutFormat.ParseJson(Json, "ua.layout");
        LayoutDefinition back = LayoutFormat.Decode(LayoutFormat.Encode(layout), "ua");
        Assert.Equal(2, back.Keys.Count);
        Assert.Equal(new LayoutKey((int)Key.U, 'г', 'Г', 'ґ', 'Ґ'), back.Keys[0]);
        Assert.Equal(new LayoutKey((int)Key.Digit3, 0, '№', 0, 0), back.Keys[1]);

        LayoutDefinition again = LayoutFormat.ParseJson(LayoutFormat.FormatJson(back), "ua.layout");
        Assert.Equal(back.Keys, again.Keys);
    }

    [Theory]
    [InlineData("""{ "keys": [ { "key": "F1", "plain": "a" } ] }""", "F1")]
    [InlineData("""{ "keys": [ { "key": "U", "plain": "a" }, { "key": "U", "plain": "b" } ] }""", "U")]
    [InlineData("""{ "keys": [ { "key": "U", "plain": "ab" } ] }""", "one character")]
    public void BadLayoutsAreRejected(string json, string message)
    {
        var error = Assert.Throws<ProjectException>(() => LayoutFormat.ParseJson(json, "bad.layout"));
        Assert.Contains(message, error.Message);
    }
}

public class KeyboardLayoutTests
{
    private static InputSystem Input()
    {
        var input = new InputSystem();
        input.Layout.Use(LayoutFormat.ParseJson("""
            { "keys": [ { "key": "U", "plain": "г", "shift": "Г", "alt": "ґ", "altShift": "Ґ" } ] }
            """, "ua.layout"));
        return input;
    }

    private static string Tick(InputSystem input, params InputEvent[] events)
    {
        foreach (InputEvent e in events)
        {
            input.Enqueue(e);
        }

        input.BeginTick();
        return input.Keyboard.Text;
    }

    private static string PressU(InputSystem input, params Key[] held)
    {
        var events = new List<InputEvent>();
        events.AddRange(held.Select(k => InputEvent.KeyChange(k, true)));
        events.Add(InputEvent.KeyChange(Key.U, true));
        events.Add(InputEvent.TextTyped("u"));
        events.Add(InputEvent.KeyChange(Key.U, false));
        events.AddRange(held.Select(k => InputEvent.KeyChange(k, false)));
        return Tick(input, events.ToArray());
    }

    private static void Toggle(InputSystem input) => Tick(input,
        InputEvent.KeyChange(Key.LeftAlt, true), InputEvent.KeyChange(Key.LeftShift, true),
        InputEvent.KeyChange(Key.LeftShift, false), InputEvent.KeyChange(Key.LeftAlt, false));

    [Fact]
    public void LeftAltShiftSwitchesTheLayoutAndKeysTypeItsCharacters()
    {
        InputSystem input = Input();
        Assert.Equal("u", PressU(input));
        Assert.False(input.Layout.Active);

        Toggle(input);
        Assert.True(input.Layout.Active);
        Assert.Equal("г", PressU(input));
        Assert.Equal("Г", PressU(input, Key.LeftShift));
        Assert.Equal("ґ", PressU(input, Key.RightAlt));
        Assert.Equal("Ґ", PressU(input, Key.RightAlt, Key.RightShift));
        Assert.Equal("", PressU(input, Key.LeftControl));

        // Keys the layout does not list type US characters; the host's text is dropped.
        Assert.Equal("q", Tick(input, InputEvent.KeyChange(Key.Q, true), InputEvent.TextTyped("й"), InputEvent.KeyChange(Key.Q, false)));
        Assert.Equal("!", Tick(input, InputEvent.KeyChange(Key.LeftShift, true), InputEvent.KeyChange(Key.Digit1, true), InputEvent.KeyChange(Key.Digit1, false), InputEvent.KeyChange(Key.LeftShift, false)));
        Assert.Equal(" ", Tick(input, InputEvent.KeyChange(Key.Space, true), InputEvent.KeyChange(Key.Space, false)));

        Toggle(input);
        Assert.False(input.Layout.Active);
        Assert.Equal("u", PressU(input));
    }

    [Fact]
    public void WithoutALayoutAltShiftDoesNothing()
    {
        var input = new InputSystem();
        Toggle(input);
        Assert.False(input.Layout.On);
        Assert.Equal("u", PressU(input));
    }

    [Fact]
    public void TheUkrainianSampleUsesItsLayout()
    {
        CartridgeContent cartridge = ProjectBuilder.Build(Path.Combine(CartridgeCompiler.RepositoryRoot, "samples", "UkrainianText"), ProjectFixtures.CoreDirectory);
        var session = new RuntimeSession(VmProgram.Load(cartridge.Executable), 48000, new ResourceStore(cartridge.Resources));
        session.Initialize();
        Assert.NotNull(session.Input.Layout.Layout);

        Toggle(session.Input);
        session.Input.Enqueue(InputEvent.KeyChange(Key.Q, true));
        session.RunTick(TimeSpan.Zero);
        Assert.Equal("й", session.Input.Keyboard.Text);
        session.Input.Enqueue(InputEvent.KeyChange(Key.Q, false));
        session.RunTick(TimeSpan.Zero);

        // The title is in the Ukrainian font: some pixels of the top line are lit in color 11.
        Assert.Contains(Enumerable.Range(8, 100), x => session.Graphics.Layers[0].GetPixel(x, 243) == 11);
    }
}

public class FontEditorLayoutTests
{
    [Fact]
    public void TheKeyWindowPutsTheSlotCharacterOnAKey()
    {
        using EnvironmentDriver env = new();
        env.Workspace.CreateDirectory("/Hello/code");
        env.Workspace.CreateDirectory("/Hello/palettes");
        Assert.Equal("", env.Workspace.WriteText("/Hello/ztx16.project.json", """{ "name": "Hello", "gameId": "dev.ztx16.hello", "version": "1.0.0" }"""));
        Assert.True(env.Environment.SwitchTo("font"));
        env.Environment.AfterTick();
        env.Tick(2);

        env.Click(5, 249);                                // NEW
        env.Text("pixel");
        env.Press(Key.Enter);
        env.Press(Key.Home);
        for (int i = 0; i < 12; i++)
        {
            env.Press(Key.PageDown);                      // to slot 128
        }

        env.Click(55, 145);                               // the character field
        env.Text("ґ");
        env.Click(90, 145);                               // KEY
        InputSystem input = env.Active.Session.Input;
        input.Enqueue(InputEvent.KeyChange(Key.RightAlt, true));
        env.Press(Key.U);                                 // Right Alt + U
        input.Enqueue(InputEvent.KeyChange(Key.RightAlt, false));
        env.Press(Key.Enter);
        env.Press(Key.S, ctrl: true);

        LayoutDefinition layout = LayoutFormat.ParseJson(env.Workspace.ReadText("/Hello/layouts/pixel.layout")!, "pixel.layout");
        Assert.Equal(new LayoutKey((int)Key.U, 0, 0, 'ґ', 0), Assert.Single(layout.Keys));
    }
}

public class SharedPaletteTests
{
    [Fact]
    public void TheSystemAppsUseTheGraphicsEditorsPalette()
    {
        using EnvironmentDriver env = new();
        Assert.True(env.Environment.SwitchTo("font"));
        env.Environment.AfterTick();
        env.Tick(2);
        Assert.Null(env.Environment.SharedPalette);

        Assert.True(env.Environment.SwitchTo("graphics"));
        env.Environment.AfterTick();
        env.Tick(2);
        env.Active.Session.Graphics.Palette.SetColor(5, new Platform.Graphics.Color(7, 0, 7));
        env.Tick();

        Assert.True(env.Environment.SwitchTo("font"));
        env.Environment.AfterTick();
        env.Tick();
        Assert.Equal("font", env.Active.Name);
        Assert.Equal(new Platform.Graphics.Color(7, 0, 7), env.Active.Session.Graphics.Palette.GetColor(5));
    }
}

public class FontEditorPreviewTests
{
    private static int Red(EnvironmentDriver env)
    {
        var layer = env.Active.Session.Graphics.Layers[0];
        int count = 0;
        for (int y = 14; y < 52; y++)
        {
            for (int x = 122; x < 380; x++)
            {
                if (layer.GetPixel(x, y) == 7) count++;
            }
        }

        return count;
    }

    [Fact]
    public void ThePreviewTextCanBeTypedAndErasedAtTheCaret()
    {
        using EnvironmentDriver env = new();
        env.Workspace.CreateDirectory("/Hello/code");
        Assert.Equal("", env.Workspace.WriteText("/Hello/ztx16.project.json", """{ "name": "Hello", "gameId": "dev.ztx16.hello", "version": "1.0.0" }"""));
        Assert.True(env.Environment.SwitchTo("font"));
        env.Environment.AfterTick();
        env.Tick(2);
        env.Click(5, 249);                                // NEW
        env.Text("pixel");
        env.Press(Key.Enter);

        env.Click(200, 30);                               // the preview: typing
        env.Press(Key.End);
        env.Text("Ж");                                    // not in the font: counted and underlined red
        env.Tick();
        Assert.True(Red(env) > 0);
        env.Press(Key.Backspace);
        env.Tick();
        Assert.Equal(0, Red(env));

        env.Text("Ж");
        env.Press(Key.Left);
        env.Press(Key.Delete);                            // erases the character after the caret
        env.Tick();
        Assert.Equal(0, Red(env));
    }
}
