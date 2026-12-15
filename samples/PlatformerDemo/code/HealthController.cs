namespace PlatformerDemo;

/// <summary>
/// The player's health and the damage rules: starts at three, never below zero, and after an accepted hit ignores
/// further damage for <see cref="Tuning.DamageCooldownTicks"/> so standing in a robot does not drain every heart.
/// </summary>
public sealed class HealthController
{
    private int cooldown;

    public HealthController()
    {
        Health = Tuning.PlayerStartingHealth;
    }

    public int Health { get; private set; }

    public int MaximumHealth => Tuning.PlayerStartingHealth;

    public bool IsDead => Health <= 0;

    /// <summary>Damage would be ignored now (the cooldown after a hit is running).</summary>
    public bool IsInvulnerable => cooldown > 0;

    /// <summary>Ticks of invulnerability left (the player blinks while it runs).</summary>
    public int CooldownTicks => cooldown;

    /// <summary>Counts the cooldown down; once per tick while playing.</summary>
    public void Update()
    {
        if (cooldown > 0)
        {
            cooldown--;
        }
    }

    /// <summary>Removes one health point unless the cooldown runs. Returns true if the damage was accepted.</summary>
    public bool TryDamage()
    {
        if (IsInvulnerable || IsDead)
        {
            return false;
        }

        Health--;
        cooldown = Tuning.DamageCooldownTicks;
        return true;
    }

    /// <summary>Falling into a gap always costs a point, cooldown or not. Returns true (accepted) unless already dead.</summary>
    public bool FallDamage()
    {
        if (IsDead)
        {
            return false;
        }

        Health--;
        cooldown = Tuning.DamageCooldownTicks;
        return true;
    }
}
