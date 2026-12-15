namespace PlatformerDemo;

/// <summary>Graphics Layers used by the demo, back to front. Each is shown by the Display Layer of the same number.</summary>
public static class Layers
{
    public const int Stars = 0;      // 1 screen, wraps; scrolls very slowly
    public const int Mountains = 1;  // 1 screen, wraps
    public const int Clouds = 2;     // 1 screen, wraps
    public const int Ground = 3;     // the whole level (3 screens), drawn once per session
    public const int Actors = 4;     // the whole level, redrawn every frame (player, robots, exit)
    public const int Hud = 5;        // fixed to the screen
}
