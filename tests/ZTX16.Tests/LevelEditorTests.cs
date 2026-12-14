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
        env.Click(17, 93);                       // SELECT on the first actor card (night1)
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
