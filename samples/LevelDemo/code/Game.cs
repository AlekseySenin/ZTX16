using ZTX16;
using ZTX16.Collections;

namespace LevelDemo;

/// <summary>
/// Sample cartridge for the level editor's test scenes. Each level ("meadow", "crypt") has five layers: two
/// backgrounds, the level geometry (with colliders), the player and the enemies. The backgrounds and the geometry are
/// rasterized once into Graphics Layers 0-2 and scroll at different speeds (parallax); the player and the enemies are
/// drawn every frame into layer 3. Arrows walk, Up / Space / Z jump, Tab switches the scene, Escape exits.
/// </summary>
public sealed class Game : ICartridge
{
    private const int SkyLayer = 0, BackLayer = 1, GroundLayer = 2, ActorLayer = 3, HudLayer = 4;
    private const int Gravity = 1, JumpSpeed = 30, Sub = 8;
    private const int HeroW = 10, HeroH = 18;
    private const int WorldW = 512;

    private static readonly string[] Scenes = { "meadow", "crypt" };

    private int scene;
    private Level? level;
    private Actor? hero;
    private ColliderSet walls = new();
    private List<Actor> foes = new();
    private AnimationPlayback? idle;
    private AnimationPlayback? walk;
    private AnimationPlayback? jump;
    private AnimationPlayback? current;
    private readonly List<int> foeHome = new();
    private readonly List<int> foeDir = new();
    private int heroX, heroY, startX, startY;
    private int velocityY, fraction;
    private bool onGround, facingLeft;
    private int camera;
    private int hits;

    public void Initialize()
    {
        Graphics.UsePalette("default");
        LoadScene(0);
    }

    private void LoadScene(int index)
    {
        scene = index;
        level = Level.Load(Scenes[index]);
        for (int l = SkyLayer; l <= ActorLayer; l++)
        {
            Graphics.ResizeLayer(l, 2, 1);
        }

        level.GetLayer(0).Rasterize(SkyLayer);
        level.GetLayer(1).Rasterize(BackLayer);
        level.GetLayer(2).Rasterize(GroundLayer);
        walls = level.GetLayer(2).Colliders;
        foes = level.FindGroup("enemies");     // the group set in the level editor
        foeHome.Clear();
        foeDir.Clear();
        for (int i = 0; i < foes.Count; i++)
        {
            foeHome.Add(foes[i].X);
            foeDir.Add(-1);
        }

        hero = level.FindActor("hero");
        if (hero != null)
        {
            heroX = hero.X;
            heroY = hero.Y;
            startX = heroX;
            startY = heroY;
            if (hero.Sprite != null)
            {
                idle = new AnimationPlayback(Animation.Load("hero_idle"), hero.Sprite);
                walk = new AnimationPlayback(Animation.Load("hero_walk"), hero.Sprite);
                jump = new AnimationPlayback(Animation.Load("hero_jump"), hero.Sprite);
                current = idle;
                idle.Play();
            }
        }

        velocityY = 0;
        fraction = 0;
    }

    public void Tick()
    {
        if (Input.WasKeyPressed(Key.Escape))
        {
            Machine.Exit();
        }

        if (Input.WasKeyPressed(Key.Tab))
        {
            LoadScene((scene + 1) % Scenes.Length);
            return;
        }

        if (hero == null)
        {
            return;
        }

        // Walking.
        int dx = 0;
        if (Input.IsKeyDown(Key.Left)) dx = -1;
        if (Input.IsKeyDown(Key.Right)) dx = 1;
        if (dx != 0)
        {
            facingLeft = dx < 0;
            if (!Blocked(heroX + dx, heroY) && heroX + dx >= 0 && heroX + dx <= WorldW - 12)
            {
                heroX += dx;
            }
        }

        // Jumping and falling, in 1/8 pixels.
        if (onGround && (Input.WasKeyPressed(Key.Up) || Input.WasKeyPressed(Key.Space) || Input.WasKeyPressed(Key.Z)))
        {
            velocityY = JumpSpeed;
        }

        velocityY -= Gravity;
        if (velocityY < -48) velocityY = -48;
        fraction += velocityY;
        onGround = false;
        while (fraction >= Sub || fraction <= -Sub)
        {
            int step = fraction > 0 ? 1 : -1;
            fraction -= step * Sub;
            if (Blocked(heroX, heroY + step))
            {
                if (step < 0) onGround = true;
                velocityY = 0;
                fraction = 0;
                break;
            }

            heroY += step;
        }

        if (!onGround && Blocked(heroX, heroY - 1))
        {
            onGround = true;
        }

        if (heroY < -40)
        {
            Respawn();
        }

        hero.SetPosition(heroX, heroY);
        Transform t = Transform.Identity;
        t.FlipX = facingLeft;
        hero.Transform = t;

        // Animation: in the air the jump frame, otherwise walking or standing.
        AnimationPlayback? want = !onGround ? jump : dx != 0 ? walk : idle;
        if (want != current)
        {
            current?.Pause();
            current = want;
            current?.Play();
        }

        current?.Update();
        MoveFoes();

        // The camera follows the hero; the backgrounds move slower (parallax).
        camera = heroX + 6 - (Graphics.ScreenWidth / 2);
        if (camera < 0) camera = 0;
        if (camera > WorldW - Graphics.ScreenWidth) camera = WorldW - Graphics.ScreenWidth;
        Graphics.SetDisplayOrigin(SkyLayer, camera / 4, 0);
        Graphics.SetDisplayOrigin(BackLayer, camera / 2, 0);
        Graphics.SetDisplayOrigin(GroundLayer, camera, 0);
        Graphics.SetDisplayOrigin(ActorLayer, camera, 0);
    }

    // Enemies walk back and forth around where the level put them; touching one sends the hero back to the start.
    private void MoveFoes()
    {
        if (hero == null)
        {
            return;
        }

        for (int i = 0; i < foes.Count; i++)
        {
            Actor foe = foes[i];
            if ((Machine.TickCount + i) % 2 == 0)
            {
                int x = foe.X + foeDir[i];
                if (x < foeHome[i] - 40 || x > foeHome[i] + 40)
                {
                    foeDir[i] = -foeDir[i];
                    x = foe.X + foeDir[i];
                }

                foe.SetPosition(x, foe.Y);
                Transform t = foe.Transform;
                t.FlipX = foeDir[i] < 0;
                foe.Transform = t;
            }

            Collider? c = foe.Collider;
            if (c != null && Collision.Overlaps(heroX + 1, heroY, HeroW, HeroH, c))
            {
                hits++;
                Respawn();
                return;
            }
        }
    }

    private void Respawn()
    {
        heroX = startX;
        heroY = startY;
        velocityY = 0;
        fraction = 0;
    }

    private bool Blocked(int x, int y)
    {
        for (int i = 0; i < walls.Count; i++)
        {
            Collider wall = walls[i];
            if (wall.Enabled && Collision.Overlaps(x + 1, y, HeroW, HeroH, wall))
            {
                return true;
            }
        }

        return false;
    }

    public void Render()
    {
        Graphics.Clear(ActorLayer);
        if (level != null)
        {
            level.GetLayer(3).Rasterize(ActorLayer);
            level.GetLayer(4).Rasterize(ActorLayer);
        }

        Graphics.Clear(HudLayer);
        string name = Strings.ToUpper(Scenes[scene]);
        Text.Draw(HudLayer, name, 6, 244, 5, "");
        string count = hits.ToString();
        Text.Draw(HudLayer, "HITS " + count, 300, 244, 11, "");
        Text.Draw(HudLayer, "ARROWS WALK  UP/SPACE JUMP  TAB SCENE", 6, 4, 5, "");
    }
}
