namespace PlatformerDemo;

/// <summary>
/// Every tuning value of the demo in one place. Speeds and gravity are in sixteenths of a pixel (1/16 px) per tick,
/// times are in ticks (60 per second). ZTX16 has no Variable Editor yet, so the values live here as named constants.
/// </summary>
public static class Tuning
{
    /// <summary>Sub-pixel steps per pixel: positions and velocities are fixed point with this scale.</summary>
    public const int SubPixels = 16;

    public const int PlayerMoveSpeed = 24;       // 1.5 px per tick
    public const int PlayerJumpImpulse = 84;     // about 46 px high, 34 ticks in the air
    public const int Gravity = 5;
    public const int MaximumFallSpeed = 96;      // 6 px per tick

    public const int RobotMoveSpeed = 8;         // 0.5 px per tick
    public const int RobotPatrolMinTicks = 40;
    public const int RobotPatrolMaxTicks = 160;
    public const long RobotRandomSeed = 1612;    // fixed, so the patrols repeat exactly from run to run

    public const int PlayerStartingHealth = 3;
    public const int DamageCooldownTicks = 90;   // 1.5 s of invulnerability after an accepted hit
    public const int BlinkPeriodTicks = 6;       // the player blinks while invulnerable

    public const int FallLimitY = -32;           // below this the player fell into a gap: one heart and a respawn
    public const int CameraFollowOffset = 0;     // + looks ahead to the right of the player's centre

    // Parallax factors in percent of the camera movement (gameplay layers move 100%).
    public const int StarsParallax = 3;
    public const int MountainsParallax = 20;
    public const int CloudsParallax = 45;

    public const int GameOverTicks = 120;        // how long "GAME OVER" stays before the session restarts
}
