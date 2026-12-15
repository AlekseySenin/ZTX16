using ZTX16;
using ZTX16.Collections;

namespace PlatformerDemo;

/// <summary>
/// Robot patrols. Each robot walks one way for a random number of ticks (from a DeterministicRandom with a fixed
/// seed), then turns around; it also turns at the edges of its patrol area and at walls. Gravity and collision come
/// from <see cref="PhysicsController"/>; contact damage is <see cref="CollisionController"/>'s business.
/// </summary>
public sealed class RobotController
{
    private readonly DeterministicRandom random = new DeterministicRandom(Tuning.RobotRandomSeed);
    private readonly List<PhysicsBody> bodies = new List<PhysicsBody>();
    private readonly List<int> directions = new List<int>();
    private readonly List<int> ticksLeft = new List<int>();
    private readonly List<int> leftEdges = new List<int>();
    private readonly List<int> rightEdges = new List<int>();

    public RobotController(LevelController level)
    {
        List<Actor> robots = level.Robots;
        for (int i = 0; i < robots.Count; i++)
        {
            Actor robot = robots[i];
            bodies.Add(new PhysicsBody(robot));
            directions.Add(robot.Transform.FlipX ? -1 : 1);   // the level editor's flip is the starting direction
            ticksLeft.Add(NewPatrolTime());

            // Without a patrol area the robot only turns on its timer and at walls.
            Collider? area = level.PatrolAreaOf(robot);
            Collider? body = robot.Collider;
            int offset = body != null ? body.X - robot.X : 0;
            int width = body != null ? body.Width : 0;
            leftEdges.Add(area != null ? area.X - offset : -100000);
            rightEdges.Add(area != null ? area.Right - offset - width : 100000);
        }
    }

    public int Count => bodies.Count;

    public PhysicsBody Body(int index) => bodies[index];

    /// <summary>Updates the timers and directions and sets each robot's movement intent.</summary>
    public void Update()
    {
        for (int i = 0; i < bodies.Count; i++)
        {
            PhysicsBody body = bodies[i];
            int direction = directions[i];
            int left = ticksLeft[i] - 1;

            bool atEdge = (direction < 0 && body.X <= leftEdges[i]) || (direction > 0 && body.X >= rightEdges[i]);
            if (left <= 0 || atEdge || body.BlockedX)
            {
                direction = -direction;
                left = NewPatrolTime();
            }

            directions[i] = direction;
            ticksLeft[i] = left;
            body.MoveX = direction * Tuning.RobotMoveSpeed;

            Transform t = body.Actor.Transform;
            t.FlipX = direction < 0;
            body.Actor.Transform = t;
        }
    }

    private int NewPatrolTime() => random.Next(Tuning.RobotPatrolMinTicks, Tuning.RobotPatrolMaxTicks + 1);
}
