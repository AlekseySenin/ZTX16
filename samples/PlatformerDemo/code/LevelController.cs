using ZTX16;
using ZTX16.Collections;

namespace PlatformerDemo;

/// <summary>
/// Loads the "main" level made in the Level editor and answers what the game needs from it: the player, the robots
/// (group "robots"), their patrol areas (group "patrol": colliders without a picture), the exit, the solid geometry
/// (the colliders of the "ground" layer) and the level width. It also draws the static layers once.
/// </summary>
public sealed class LevelController
{
    public const string LevelName = "main";

    private readonly Level level;
    private readonly LevelLayer actors;
    private readonly List<Actor> patrolAreas;

    public LevelController()
    {
        level = Level.Load(LevelName);
        LevelLayer? ground = level.FindLayer("ground");
        LevelLayer? actorLayer = level.FindLayer("actors");
        // The level must have the layers "ground" and "actors" (see levels/main.level).
        actors = actorLayer!;
        Solids = ground!.Colliders;
        Width = ground.Width;
        Player = level.FindActor("player")!;
        Exit = level.FindActor("exit")!;
        Robots = level.FindGroup("robots");
        patrolAreas = level.FindGroup("patrol");
        SpawnX = Player.X;
        SpawnY = Player.Y;
    }

    /// <summary>Level width in pixels; the camera stays inside it.</summary>
    public int Width { get; }

    public Actor Player { get; }

    public int SpawnX { get; }

    public int SpawnY { get; }

    public Actor Exit { get; }

    public List<Actor> Robots { get; }

    /// <summary>Solid geometry: ground, platforms, crates and the invisible walls at both ends.</summary>
    public ColliderSet Solids { get; }

    /// <summary>
    /// The patrol area (a collider from the "patrol" group) that contains the actor's start, or null. Robots turn
    /// around at its left and right edges.
    /// </summary>
    public Collider? PatrolAreaOf(Actor robot)
    {
        Collider? body = robot.Collider;
        for (int i = 0; i < patrolAreas.Count; i++)
        {
            Collider? area = patrolAreas[i].Collider;
            if (area != null && body != null && Collision.Overlaps(body, area))
            {
                return area;
            }
        }

        return null;
    }

    /// <summary>Draws the backgrounds and the ground into their Graphics Layers; they do not change while playing.</summary>
    public void DrawStaticLayers()
    {
        DrawLayer("stars", Layers.Stars);
        DrawLayer("mountains", Layers.Mountains);
        DrawLayer("clouds", Layers.Clouds);
        DrawLayer("ground", Layers.Ground);
    }

    /// <summary>Draws the moving actors (player, robots, exit) into their layer; called every frame.</summary>
    public void DrawActors()
    {
        Graphics.Clear(Layers.Actors);
        actors.Rasterize(Layers.Actors);
    }

    private void DrawLayer(string name, int graphicsLayer)
    {
        Graphics.Clear(graphicsLayer);
        LevelLayer? layer = level.FindLayer(name);
        if (layer != null)
        {
            layer.Rasterize(graphicsLayer);
        }
    }
}
