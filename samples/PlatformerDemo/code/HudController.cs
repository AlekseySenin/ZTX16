using ZTX16;

namespace PlatformerDemo;

/// <summary>
/// Draws the fixed HUD layer: one heart per health point (regions heart / heart_empty), the title and control hint,
/// and the game-over / completion messages, all text in the "demo" Font resource. It only reads game state.
/// </summary>
public static class HudController
{
    public const string Font = "demo";
    private const int White = 5, Black = 1, Yellow = 11, Red = 7;
    private const int HintTicks = 300;

    public static void Render(HealthController health, GameState state, int sessionTicks)
    {
        Graphics.Clear(Layers.Hud);

        for (int i = 0; i < health.MaximumHealth; i++)
        {
            string heart = i < health.Health ? "heart" : "heart_empty";
            Tiles.DrawRegion(Layers.Hud, heart, 6 + i * 10, 242);
        }

        Shadowed("ZTX16 DEMO", Graphics.ScreenWidth - 6 - Text.Width("ZTX16 DEMO", Font), 242, White);

        if (state == GameState.Playing && sessionTicks < HintTicks)
        {
            Centered("A/D MOVE  SPACE JUMP", 200, White);
        }
        else if (state == GameState.GameOver)
        {
            Centered("GAME OVER", 140, Red);
            Centered("TRY AGAIN...", 124, White);
        }
        else if (state == GameState.Completed)
        {
            Centered("LEVEL COMPLETE!", 140, Yellow);
            Centered("SPACE TO PLAY AGAIN", 124, White);
        }
    }

    private static void Centered(string text, int y, int color)
    {
        Shadowed(text, (Graphics.ScreenWidth - Text.Width(text, Font)) / 2, y, color);
    }

    // Text with a one-pixel dark shadow so it stays readable over the stars and clouds.
    private static void Shadowed(string text, int x, int y, int color)
    {
        Text.Draw(Layers.Hud, text, x + 1, y - 1, Black, Font);
        Text.Draw(Layers.Hud, text, x, y, color, Font);
    }
}
