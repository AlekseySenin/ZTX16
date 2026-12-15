using ZTX16;

namespace PlatformerDemo;

/// <summary>
/// Cartridge entry point. It only forwards the lifecycle to <see cref="GameController"/>, where the per-tick flow is.
/// </summary>
public sealed class Game : ICartridge
{
    private readonly GameController game = new GameController();

    public void Initialize() => game.Initialize();

    public void Tick() => game.Tick();

    public void Render() => game.Render();
}
