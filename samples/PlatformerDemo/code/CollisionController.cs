using ZTX16;

namespace PlatformerDemo;

/// <summary>
/// Turns overlaps into gameplay events: touching a robot asks <see cref="HealthController"/> for damage, touching
/// the exit and falling out of the level are reported to the game. All contact queries of the demo are here.
/// </summary>
public sealed class CollisionController
{
    private readonly PlayerController player;
    private readonly RobotController robots;
    private readonly HealthController health;
    private readonly Actor exit;

    public CollisionController(PlayerController player, RobotController robots, HealthController health, Actor exit)
    {
        this.player = player;
        this.robots = robots;
        this.health = health;
        this.exit = exit;
    }

    /// <summary>A robot hit was accepted this tick.</summary>
    public bool DamagedThisTick { get; private set; }

    /// <summary>The player fell below the level this tick (and lost a point).</summary>
    public bool FellThisTick { get; private set; }

    /// <summary>The player touches the exit marker.</summary>
    public bool ReachedExit { get; private set; }

    public void Update()
    {
        DamagedThisTick = false;
        FellThisTick = false;
        ReachedExit = false;
        Collider? body = player.Body.Collider;
        if (body == null)
        {
            return;
        }

        for (int i = 0; i < robots.Count; i++)
        {
            Collider? robot = robots.Body(i).Collider;
            if (robot != null && Collision.Overlaps(body, robot))
            {
                if (health.TryDamage())
                {
                    DamagedThisTick = true;
                }

                break;
            }
        }

        if (player.Body.Y < Tuning.FallLimitY)
        {
            FellThisTick = health.FallDamage();
        }

        Collider? goal = exit.Collider;
        if (goal != null && Collision.Overlaps(body, goal))
        {
            ReachedExit = true;
        }
    }
}
