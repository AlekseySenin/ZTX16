using ZTX16.Cartridge;
using ZTX16.Platform.Execution;
using ZTX16.Platform.Input;
using ZTX16.Platform.Runtime;
using ZTX16.VM;
using ZTX16.Toolchain;

namespace ZTX16.Tests;

public class PlatformerDemoTests
{
    internal static string Demo => Path.Combine(CartridgeCompiler.RepositoryRoot, "samples", "PlatformerDemo");

    internal static RuntimeSession Start()
    {
        CartridgeContent cartridge = ProjectBuilder.Build(Demo, ProjectFixtures.CoreDirectory);
        var session = new RuntimeSession(VmProgram.Load(cartridge.Executable), 48000, new ResourceStore(cartridge.Resources), screenWidth: 256, screenHeight: 256);
        session.Initialize();
        return session;
    }

    internal static void Run(RuntimeSession session, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            session.RunTick(TimeSpan.Zero);
        }
    }

    internal static void Press(RuntimeSession session, Key key, bool down)
    {
        session.Input.Enqueue(InputEvent.KeyChange(key, down));
    }

    [Fact]
    public void ThePlatformerDemoBuildsAndPlays()
    {
        RuntimeSession session = Start();
        Run(session, 60);
        Assert.Equal(0, Origin(session, 4));

        // Run right and jump a few times: the player moves, the camera follows.
        Press(session, Key.D, true);
        int camera = 0;
        for (int t = 0; t < 600 && camera < 100; t++)
        {
            Press(session, Key.Space, t % 40 == 0);
            Run(session, 1);
            camera = Origin(session, 4);
        }

        Assert.Empty(session.Machine.Warnings);
        Assert.True(camera >= 100);                               // the camera followed the player
        Assert.Equal(camera, Origin(session, 3));
        Assert.True(Origin(session, 0) < Origin(session, 1));     // stars slower than mountains
        Assert.True(Origin(session, 1) < Origin(session, 2));     // mountains slower than clouds
    }

    private static int Origin(RuntimeSession session, int layer) => session.Graphics.DisplayLayers[layer].OriginX;
}
