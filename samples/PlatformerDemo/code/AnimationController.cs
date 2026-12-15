using ZTX16;

namespace PlatformerDemo;

/// <summary>
/// The player's three animations (resources player_idle, player_run, player_jump), each with its own
/// AnimationPlayback on the player's sprite. It picks one from the player state - airborne: Jump; moving: Run;
/// otherwise Idle - and restarts a playback only when the choice changes. It also blinks the player while the
/// damage cooldown runs.
/// </summary>
public sealed class AnimationController
{
    private readonly PlayerController player;
    private readonly HealthController health;
    private readonly AnimationPlayback? idle;
    private readonly AnimationPlayback? run;
    private readonly AnimationPlayback? jump;
    private AnimationPlayback? current;

    public AnimationController(PlayerController player, HealthController health)
    {
        this.player = player;
        this.health = health;
        Sprite? sprite = player.Body.Actor.Sprite;
        if (sprite != null)
        {
            idle = new AnimationPlayback(Animation.Load("player_idle"), sprite, PlaybackMode.Loop);
            run = new AnimationPlayback(Animation.Load("player_run"), sprite, PlaybackMode.Loop);
            jump = new AnimationPlayback(Animation.Load("player_jump"), sprite, PlaybackMode.Loop);
        }
    }

    public void Update()
    {
        PhysicsBody body = player.Body;
        AnimationPlayback? wanted;
        if (!body.Grounded)
        {
            wanted = jump;
        }
        else if (player.Moving)
        {
            wanted = run;
        }
        else
        {
            wanted = idle;
        }

        if (wanted != current)
        {
            if (current != null)
            {
                current.Pause();
            }

            current = wanted;
            if (current != null)
            {
                current.Play();
            }
        }

        if (current != null)
        {
            current.Update();
        }

        // Blink: hidden for every other BlinkPeriodTicks while invulnerable.
        int cooldown = health.CooldownTicks;
        body.Actor.Visible = cooldown == 0 || (cooldown / Tuning.BlinkPeriodTicks) % 2 == 0;
    }
}
