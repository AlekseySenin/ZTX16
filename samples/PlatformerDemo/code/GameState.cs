namespace PlatformerDemo;

/// <summary>High-level state of a game session, owned by <see cref="GameController"/>.</summary>
public enum GameState
{
    Playing,
    GameOver,
    Completed,
}
