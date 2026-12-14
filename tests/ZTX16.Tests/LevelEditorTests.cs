using ZTX16.Cartridge;
using ZTX16.Platform.Authoring;
using ZTX16.Platform.Execution;
using ZTX16.Platform.Input;
using ZTX16.Platform.Runtime;
using ZTX16.VM;
using ZTX16.Toolchain;

namespace ZTX16.Tests;

public class LevelEditorTests
{
    private static string Demo => Path.Combine(CartridgeCompiler.RepositoryRoot, "samples", "LevelDemo");

    // Copies the LevelDemo sample into the workspace as /Demo.
    private static void CopyDemo(EnvironmentDriver env)
    {
        foreach (string f in Directory.EnumerateFiles(Demo, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(Demo, f).Replace('\\', '/');
            if (rel.StartsWith("bin") || rel.StartsWith("obj"))
            {
                continue;
            }

            env.Workspace.CreateDirectory("/Demo/" + (Path.GetDirectoryName(rel) ?? "").Replace('\\', '/'));
            env.Workspace.WriteBytes("/Demo/" + rel, File.ReadAllBytes(f));
        }
    }

    private static LevelDefinition Read(EnvironmentDriver env, string path) =>
        LevelFormat.ParseJson(System.Text.Encoding.UTF8.GetString(env.Workspace.ReadBytes(path)!), path);

    private static EnvironmentDriver OpenEditor()
    {
        var env = new EnvironmentDriver();
        CopyDemo(env);
        env.Environment.SwitchTo("level");
        env.Environment.AfterTick();
        env.Tick(3);
        return env;
    }

    [Fact]
    public void TheCodecRoundTripsALevel()
    {
        using var env = new EnvironmentDriver();
        CopyDemo(env);
        int[]? data = LevelCodec.Load(env.Workspace, "/Demo/levels/meadow.level", out string strings, out string error);
        Assert.NotNull(data);
        Assert.Equal("", error);
        Assert.Equal("", LevelCodec.Save(env.Workspace, "/Demo/levels/copy.level", data!, strings));

        LevelDefinition a = Read(env, "/Demo/levels/meadow.level");
        LevelDefinition b = Read(env, "/Demo/levels/copy.level");
        Assert.Equal(a.Layers.Length, b.Layers.Length);
        for (int i = 0; i < a.Layers.Length; i++)
        {
            Assert.Equal(a.Layers[i].Name, b.Layers[i].Name);
            Assert.Equal(a.Layers[i].Tilemap, b.Layers[i].Tilemap);
            Assert.Equal(a.Layers[i].Actors, b.Layers[i].Actors);
        }
    }

    [Fact]
    public void TheEditorOpensSavesAndKeepsTheLevel()
    {
        using var env = OpenEditor();
        Assert.Equal("level", env.Active.Name);
        LevelDefinition before = Read(env, "/Demo/levels/crypt.level");
        env.Press(Key.S, ctrl: true);
        env.Tick();
        LevelDefinition after = Read(env, "/Demo/levels/crypt.level");
        Assert.Equal(before.Layers.Length, after.Layers.Length);
        for (int i = 0; i < before.Layers.Length; i++)
        {
            Assert.Equal(before.Layers[i].Actors, after.Layers[i].Actors);
        }
    }

    [Fact]
    public void DuplicatingAnActorAndSavingWritesIt()
    {
        using var env = OpenEditor();
        env.Click(40, 114);                      // the first actor card (night1)
        env.Press(Key.D, ctrl: true);            // duplicate
        env.Press(Key.S, ctrl: true);
        env.Tick();
        LevelLayer night = Read(env, "/Demo/levels/crypt.level").Layers[0];
        Assert.Equal(4, night.Actors.Length);
        Assert.Equal("night1", night.Actors[0].Id);
        Assert.NotEqual("night1", night.Actors[1].Id);
        Assert.True(night.Actors[1].X > night.Actors[0].X);

        env.Press(Key.Z, ctrl: true);            // undo the copy
        env.Press(Key.S, ctrl: true);
        env.Tick();
        Assert.Equal(3, Read(env, "/Demo/levels/crypt.level").Layers[0].Actors.Length);
    }

    [Fact]
    public void NewLayerIsAddedAboveTheCurrentOne()
    {
        using var env = OpenEditor();
        env.Click(19, 227);                      // NEW +
        env.Press(Key.S, ctrl: true);
        env.Tick();
        LevelLayer[] layers = Read(env, "/Demo/levels/crypt.level").Layers;
        Assert.Equal(6, layers.Length);
        Assert.Equal("night", layers[0].Name);
        Assert.StartsWith("layer", layers[1].Name);
        Assert.Equal("world", layers[1].Tilemap);
        Assert.Empty(layers[1].Actors);
    }

    [Fact]
    public void GroupsAreTickedInTheGroupWindow()
    {
        using var env = OpenEditor();
        env.Click(17, 93);                       // GROUP on the first actor card (night1)
        env.Click(100, 166);                     // + NEW GROUP (after "(NO GROUPS)" and "enemies")
        env.Text("sky");
        env.Press(Key.Enter);                    // back in the window: night1 is in "sky"
        env.Click(100, 176);                     // tick "enemies" too
        env.Click(190, 68);                      // DONE
        env.Press(Key.S, ctrl: true);
        env.Tick();
        Assert.Equal("sky,enemies", Read(env, "/Demo/levels/crypt.level").Layers[0].Actors[0].Groups);

        env.Click(17, 93);
        env.Click(100, 176);                     // untick "enemies"
        env.Click(190, 68);
        env.Press(Key.S, ctrl: true);
        env.Tick();
        Assert.Equal("sky", Read(env, "/Demo/levels/crypt.level").Layers[0].Actors[0].Groups);
    }

    [Fact]
    public void ClickingTheActorPictureChangesItsVisual()
    {
        using var env = OpenEditor();
        LevelActor before = Read(env, "/Demo/levels/crypt.level").Layers[0].Actors[0];
        env.Click(17, 125);                      // the picture of night1
        env.Click(200, 195);                     // the first tile region of the tilemap
        env.Press(Key.S, ctrl: true);
        env.Tick();
        LevelActor after = Read(env, "/Demo/levels/crypt.level").Layers[0].Actors[0];
        Assert.Equal(LevelVisual.TileRegion, after.Visual);
        Assert.NotEqual((before.RegionX, before.RegionY, before.RegionWidth, before.RegionHeight),
            (after.RegionX, after.RegionY, after.RegionWidth, after.RegionHeight));
    }

    [Fact]
    public void TheRotateAndScaleToolsWorkInTheView()
    {
        using var env = OpenEditor();
        env.Press(Key.R);
        env.Drag(200, 24, 138, 100, steps: 8);  // night1's pivot is at (138, 24): a quarter turn
        env.Press(Key.S);
        env.Drag(160, 24, 182, 24, steps: 4);   // twice as far from the pivot: twice the scale
        env.Press(Key.S, ctrl: true);
        env.Tick();
        LevelActor night1 = Read(env, "/Demo/levels/crypt.level").Layers[0].Actors[0];
        Assert.InRange(night1.Rotation, 89f, 91f);
        Assert.InRange(night1.ScaleX, 7.5f, 8.5f);
        Assert.Equal(night1.ScaleX, night1.ScaleY);
    }

    [Fact]
    public void GroupsLoadIntoTheRuntime()
    {
        string json = """{ "layers": [ { "name": "a", "width": 1, "height": 1, "actors": [ { "id": "e1", "x": 1, "y": 2, "groups": ["enemies", "boss"] }, { "id": "e2", "x": 0, "y": 0, "group": "enemies" }, { "id": "p", "x": 0, "y": 0 } ] } ] }""";
        LevelDefinition level = LevelFormat.ParseJson(json, "t.level");
        Assert.Equal("enemies,boss", level.Layers[0].Actors[0].Groups);
        Assert.Equal("enemies", level.Layers[0].Actors[1].Groups);
        Assert.Null(level.Layers[0].Actors[2].Groups);
        Assert.Contains("\"groups\": [\"enemies\", \"boss\"]", LevelFormat.FormatJson(level));
        LevelDefinition back = LevelFormat.FromStream(LevelFormat.ToStream(level), "t");
        Assert.Equal(level.Layers[0].Actors, back.Layers[0].Actors);
        Assert.Throws<ProjectException>(() => LevelFormat.ParseJson(json.Replace("\"boss\"", "\"enemies\""), "t.level"));
    }

    [Fact]
    public void TheLevelDemoSampleBuildsAndRuns()
    {
        CartridgeContent cartridge = ProjectBuilder.Build(Demo, ProjectFixtures.CoreDirectory);
        var session = new RuntimeSession(VmProgram.Load(cartridge.Executable), 48000, new ResourceStore(cartridge.Resources));
        session.Initialize();
        for (int i = 0; i < 30; i++)
        {
            session.RunTick(TimeSpan.Zero);
        }

        session.Input.Enqueue(InputEvent.KeyChange(Key.Tab, true));   // the second scene
        session.RunTick(TimeSpan.Zero);
        session.Input.Enqueue(InputEvent.KeyChange(Key.Tab, false));
        for (int i = 0; i < 30; i++)
        {
            session.RunTick(TimeSpan.Zero);
        }
    }
}
