using ZTX16;

namespace PlatformerDemo;

/// <summary>
/// Horizontal follow camera. The camera is just the Display Layer origin of the gameplay layers: it keeps the player
/// in the middle of the screen and stops at both ends of the level.
/// </summary>
public sealed class CameraController
{
    private readonly int levelWidth;

    public CameraController(int levelWidth)
    {
        this.levelWidth = levelWidth;
    }

    /// <summary>Left edge of the view in level pixels.</summary>
    public int X { get; private set; }

    public void Update(PhysicsBody target)
    {
        Collider? c = target.Collider;
        int centre = c != null ? c.X + c.Width / 2 : target.X;
        int x = centre + Tuning.CameraFollowOffset - Graphics.ScreenWidth / 2;
        int max = levelWidth - Graphics.ScreenWidth;
        if (x > max)
        {
            x = max;
        }

        if (x < 0)
        {
            x = 0;
        }

        X = x;
        Graphics.SetDisplayOrigin(Layers.Ground, x, 0);
        Graphics.SetDisplayOrigin(Layers.Actors, x, 0);
    }
}
