using ZTX16;

namespace PlatformerDemo;

/// <summary>
/// The game: owns the state (Playing / GameOver / Completed) and the session, and runs the per-tick flow:
/// input and patrols, physics, contacts and damage, animation, camera and parallax, audio. A new session is built
/// from scratch (level, bodies, controllers, playbacks), so a restart leaves nothing of the old one behind.
/// </summary>
public sealed class GameController
{
    private readonly AudioController audio = new AudioController();
    private GameState state;
    private int stateTicks;
    private int sessionTicks;

    // Session objects; StartSession replaces all of them.
    private LevelController level = null!;
    private PhysicsController physics = null!;
    private PlayerController player = null!;
    private RobotController robots = null!;
    private HealthController health = null!;
    private CollisionController collisions = null!;
    private AnimationController animation = null!;
    private CameraController camera = null!;

    public void Initialize()
    {
        Graphics.UsePalette("default");
        Graphics.ResizeLayer(Layers.Stars, 1, 1);
        Graphics.ResizeLayer(Layers.Mountains, 1, 1);
        Graphics.ResizeLayer(Layers.Clouds, 1, 1);
        Graphics.ResizeLayer(Layers.Ground, 3, 1);
        Graphics.ResizeLayer(Layers.Actors, 3, 1);
        StartSession();
    }

    /// <summary>A fresh session: reload the level and rebuild every controller.</summary>
    private void StartSession()
    {
        level = new LevelController();
        physics = new PhysicsController(level.Solids);
        player = new PlayerController(new PhysicsBody(level.Player), physics);
        robots = new RobotController(level);
        health = new HealthController();
        collisions = new CollisionController(player, robots, health, level.Exit);
        animation = new AnimationController(player, health);
        camera = new CameraController(level.Width);

        level.DrawStaticLayers();
        state = GameState.Playing;
        stateTicks = 0;
        sessionTicks = 0;
        audio.StartMusic();
        animation.Update();
        camera.Update(player.Body);
        ParallaxController.Update(camera);
    }

    public void Tick()
    {
        if (Input.WasKeyPressed(Key.Escape))
        {
            Machine.Exit();
        }

        stateTicks++;
        sessionTicks++;
        if (state == GameState.Playing)
        {
            TickPlaying();
        }
        else if (state == GameState.GameOver)
        {
            if (stateTicks >= Tuning.GameOverTicks)
            {
                StartSession();
            }
        }
        else if (state == GameState.Completed)
        {
            if (PlayerController.JumpPressed())
            {
                StartSession();
            }
        }

        audio.Update();
    }

    private void TickPlaying()
    {
        // 1-2. Intent: the player's input, the robots' patrols.
        player.Update();
        robots.Update();

        // 3. Gravity and movement against the level, the same rules for everybody.
        physics.Step(player.Body);
        for (int i = 0; i < robots.Count; i++)
        {
            physics.Step(robots.Body(i));
        }

        // 4. Contacts: robot damage (through HealthController), falling, the exit.
        health.Update();
        collisions.Update();
        if (player.JumpedThisTick)
        {
            audio.PlayJump();
        }

        if (collisions.DamagedThisTick || collisions.FellThisTick)
        {
            audio.PlayDamage();
        }

        if (collisions.FellThisTick && !health.IsDead)
        {
            player.Respawn(level.SpawnX, level.SpawnY);
        }

        // 5. Animation, camera, parallax.
        animation.Update();
        camera.Update(player.Body);
        ParallaxController.Update(camera);

        // 6. Transitions.
        if (health.IsDead)
        {
            Enter(GameState.GameOver);
            audio.StopMusic();
            player.Body.Actor.Visible = true;
        }
        else if (collisions.ReachedExit)
        {
            Enter(GameState.Completed);
            audio.StopMusic();
            audio.PlayComplete();
            player.Body.Actor.Visible = true;
        }
    }

    private void Enter(GameState next)
    {
        state = next;
        stateTicks = 0;
    }

    public void Render()
    {
        level.DrawActors();
        HudController.Render(health, state, sessionTicks);
    }
}
