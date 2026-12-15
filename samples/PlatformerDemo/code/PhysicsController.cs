using ZTX16;
using ZTX16.Collections;

namespace PlatformerDemo;

/// <summary>
/// The shared movement rules for the player and the robots: gravity, moving against the solid rectangles of the
/// level (Collision.Move, one axis at a time) and the grounded test. Nothing here knows who the body belongs to.
/// </summary>
public sealed class PhysicsController
{
    private readonly ColliderSet solids;

    public PhysicsController(ColliderSet solids)
    {
        this.solids = solids;
    }

    /// <summary>Starts a jump: sets the upward velocity. Callers check <see cref="PhysicsBody.Grounded"/> first.</summary>
    public void Jump(PhysicsBody body, int impulse)
    {
        body.VelocityY = impulse;
        body.Grounded = false;
    }

    /// <summary>One tick: gravity, then the horizontal move, then the vertical move, then the grounded test.</summary>
    public void Step(PhysicsBody body)
    {
        Collider? collider = body.Collider;
        if (collider == null)
        {
            return;
        }

        body.VelocityY -= Tuning.Gravity;
        if (body.VelocityY < -Tuning.MaximumFallSpeed)
        {
            body.VelocityY = -Tuning.MaximumFallSpeed;
        }

        // Horizontal.
        body.BlockedX = false;
        int newX16 = body.X16 + body.MoveX;
        int dx = (newX16 >> 4) - body.X;
        if (dx != 0)
        {
            CollisionHit hit = Collision.Move(collider, collider.X + dx, collider.Y, solids);
            if (hit.Hit)
            {
                int x = body.X + (hit.SafeX - collider.X);
                newX16 = x * Tuning.SubPixels;
                body.BlockedX = true;
            }
        }

        body.X16 = newX16;
        body.Actor.SetPosition(body.X, body.Y);

        // Vertical.
        int newY16 = body.Y16 + body.VelocityY;
        int dy = (newY16 >> 4) - body.Y;
        bool landed = false;
        if (dy != 0)
        {
            CollisionHit hit = Collision.Move(collider, collider.X, collider.Y + dy, solids);
            if (hit.Hit)
            {
                int y = body.Y + (hit.SafeY - collider.Y);
                newY16 = y * Tuning.SubPixels;
                landed = body.VelocityY < 0;
                body.VelocityY = 0;   // landing, or bumping the head under a platform
            }
        }

        body.Y16 = newY16;
        body.Actor.SetPosition(body.X, body.Y);

        // Grounded: landed now, or something solid right under the feet.
        body.Grounded = landed || (body.VelocityY <= 0 && Collision.Overlapping(collider.X, collider.Y - 1, collider.Width, 1, solids) > 0);
        if (body.Grounded && body.VelocityY < 0)
        {
            body.VelocityY = 0;
            body.Y16 = body.Y * Tuning.SubPixels;
        }
    }
}
