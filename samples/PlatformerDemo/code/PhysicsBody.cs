using ZTX16;

namespace PlatformerDemo;

/// <summary>
/// Movement state of one level actor (the player or a robot): a fixed-point position, velocity and the result of the
/// last physics step. Controllers set <see cref="MoveX"/>; <see cref="PhysicsController"/> does the rest.
/// </summary>
public sealed class PhysicsBody
{
    public PhysicsBody(Actor actor)
    {
        Actor = actor;
        Reset(actor.X, actor.Y);
    }

    public Actor Actor { get; }

    /// <summary>Position in 1/16 px (the actor's lower-left corner).</summary>
    public int X16;
    public int Y16;

    /// <summary>Vertical velocity in 1/16 px per tick, positive up.</summary>
    public int VelocityY;

    /// <summary>Horizontal movement wanted this tick, in 1/16 px; set by the player or robot controller.</summary>
    public int MoveX;

    /// <summary>Standing on solid ground after the last step.</summary>
    public bool Grounded;

    /// <summary>The horizontal move was stopped by a wall in the last step.</summary>
    public bool BlockedX;

    public int X => X16 >> 4;

    public int Y => Y16 >> 4;

    public Collider? Collider => Actor.Collider;

    /// <summary>Puts the body at a pixel position, at rest.</summary>
    public void Reset(int x, int y)
    {
        X16 = x * Tuning.SubPixels;
        Y16 = y * Tuning.SubPixels;
        VelocityY = 0;
        MoveX = 0;
        Grounded = false;
        BlockedX = false;
        Actor.SetPosition(x, y);
    }
}
