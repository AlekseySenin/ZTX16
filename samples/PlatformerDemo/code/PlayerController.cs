using ZTX16;

namespace PlatformerDemo;

/// <summary>
/// Player input and movement intent: left/right (arrows, A/D, d-pad or left stick) and jump (Space or the bottom
/// face button, a fresh press while grounded). The movement itself is done by <see cref="PhysicsController"/>.
/// </summary>
public sealed class PlayerController
{
    private readonly PhysicsBody body;
    private readonly PhysicsController physics;

    public PlayerController(PhysicsBody body, PhysicsController physics)
    {
        this.body = body;
        this.physics = physics;
    }

    public PhysicsBody Body => body;

    public bool FacingLeft { get; private set; }

    /// <summary>The player asked to move this tick (used for the Run animation).</summary>
    public bool Moving { get; private set; }

    /// <summary>A jump started this tick (the game passes it on to the audio).</summary>
    public bool JumpedThisTick { get; private set; }

    public void Update()
    {
        int direction = 0;
        if (LeftHeld())
        {
            direction -= 1;
        }

        if (RightHeld())
        {
            direction += 1;
        }

        Moving = direction != 0;
        if (Moving)
        {
            FacingLeft = direction < 0;
        }

        body.MoveX = direction * Tuning.PlayerMoveSpeed;

        JumpedThisTick = false;
        if (body.Grounded && JumpPressed())
        {
            physics.Jump(body, Tuning.PlayerJumpImpulse);
            JumpedThisTick = true;
        }

        Transform t = body.Actor.Transform;
        t.FlipX = FacingLeft;
        body.Actor.Transform = t;
    }

    /// <summary>Puts the player back at a point (after a fall), keeping the facing.</summary>
    public void Respawn(int x, int y)
    {
        body.Reset(x, y);
    }

    private static bool LeftHeld()
    {
        if (Input.IsKeyDown(Key.Left) || Input.IsKeyDown(Key.A))
        {
            return true;
        }

        return Input.IsGamepadConnected(0)
            && (Input.IsGamepadButtonDown(0, GamepadButton.DPadLeft) || Input.GetGamepadAxis(0, GamepadAxis.LeftStickX) < -0.5f);
    }

    private static bool RightHeld()
    {
        if (Input.IsKeyDown(Key.Right) || Input.IsKeyDown(Key.D))
        {
            return true;
        }

        return Input.IsGamepadConnected(0)
            && (Input.IsGamepadButtonDown(0, GamepadButton.DPadRight) || Input.GetGamepadAxis(0, GamepadAxis.LeftStickX) > 0.5f);
    }

    /// <summary>A fresh press of a jump button this tick.</summary>
    public static bool JumpPressed()
    {
        if (Input.WasKeyPressed(Key.Space) || Input.WasKeyPressed(Key.Up) || Input.WasKeyPressed(Key.W))
        {
            return true;
        }

        return Input.IsGamepadConnected(0) && Input.WasGamepadButtonPressed(0, GamepadButton.Action1);
    }
}
