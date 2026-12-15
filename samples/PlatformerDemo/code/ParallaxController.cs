using ZTX16;

namespace PlatformerDemo;

/// <summary>
/// Moves the three background Display Layers by a fraction of the camera position: stars barely, mountains slowly,
/// clouds faster. The background layers are one screen wide and the display wraps around them, so they repeat
/// without gaps. It reads the camera and never moves it.
/// </summary>
public static class ParallaxController
{
    public static void Update(CameraController camera)
    {
        Apply(Layers.Stars, camera.X, Tuning.StarsParallax);
        Apply(Layers.Mountains, camera.X, Tuning.MountainsParallax);
        Apply(Layers.Clouds, camera.X, Tuning.CloudsParallax);
    }

    private static void Apply(int layer, int cameraX, int percent)
    {
        int x = cameraX * percent / 100;
        Graphics.SetDisplayOrigin(layer, x % Graphics.LayerWidth(layer), 0);
    }
}
