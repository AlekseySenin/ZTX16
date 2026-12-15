# Platformer Demo

A small side-scrolling platformer and a reference project for ZTX16. It follows
`Documents/ZTX16_Platformer_Demo_Design_Document.md`.

The screen is 256×256 and the game runs at 60 ticks per second. The level is three screens wide and has ground,
raised platforms, a crate, a gap and a step up, with three patrolling robots and an exit flag at the end.

- The player runs, jumps, falls with gravity and lands on solid rectangles.
- The player has three animations (idle, run, jump) and is flipped horizontally to face left.
- The player starts with three hearts. Touching a robot costs one heart and makes the player blink and stay
  invulnerable for 1.5 s.
- Falling into the gap costs one heart and puts the player back at the start.
- At zero hearts the game shows "GAME OVER" and restarts the session. At the flag it shows "LEVEL COMPLETE!", and
  Space starts again.
- The background has three layers with different parallax: stars, mountains and clouds. Music plays during the game,
  and there are sounds for jump, damage and completion.

## Controls

| Action | Keyboard | Gamepad |
|---|---|---|
| Move | Left/Right arrows, A/D | D-pad, left stick |
| Jump | Space (also Up, W) | bottom face button |
| Exit | Escape | |

## Scripts (`code/`)

`Game.cs` is the cartridge entry point (`ICartridge`). It only forwards to `GameController`, where the per-tick flow is.

| Script | Responsibility | Uses |
|---|---|---|
| `GameController` | State (Playing / GameOver / Completed), session start and restart, the order of updates each tick, transitions, and routing events to audio. | all the controllers below |
| `LevelController` | Loads level `main` and provides the player, robots (group `robots`), patrol areas (group `patrol`), exit, solid colliders (layer `ground`), level width and spawn point. Draws the static layers once and the actors every frame. | Level runtime |
| `PlayerController` | Input to movement intent, jump on a fresh press while grounded, facing / flip, `Moving`, `JumpedThisTick`. | `PhysicsController` (jump) |
| `RobotController` | Per robot: direction, remaining patrol ticks (`DeterministicRandom`, fixed seed), turning at timer expiry, patrol edge or wall, flip. | `LevelController` (patrol areas) |
| `PhysicsBody` | Movement state of one actor: position and velocity in 1/16 px, `MoveX`, `Grounded`, `BlockedX`. | |
| `PhysicsController` | Shared rules for player and robots: gravity, `Collision.Move` per axis against the solids, grounded probe. | `Collision` |
| `CollisionController` | Player–robot contact (asks `HealthController` for damage), falling below the level, reaching the exit. | `HealthController` |
| `HealthController` | Health 3..0, damage cooldown, dead state. | |
| `AnimationController` | Three `AnimationPlayback`s on the player sprite. Jump in the air, Run when moving, Idle otherwise. Switches only on change. Blinks while invulnerable. | reads Player and Health |
| `CameraController` | Horizontal follow clamped to the level, applied as the Display Layer origin of the gameplay layers. | |
| `ParallaxController` | Display Layer origins of the stars, mountains and clouds layers from the camera position (3 %, 20 %, 45 %). | reads Camera |
| `HudController` | Hearts and text in the `demo` font. Reads health and state, never changes them. | reads Health, state |
| `AudioController` | Music (`music` song, looping) and the jump / hit / powerup voices, one method per gameplay event. | |
| `Tuning` | Every tuning value: speeds, jump, gravity, patrol range and seed, health, cooldown, parallax, timings. | |
| `Layers` | Graphics Layer numbers: 0 stars, 1 mountains, 2 clouds, 3 ground, 4 actors, 5 HUD. | |

Tick order while playing:

1. player intent;
2. robot intent;
3. physics for the player, then for the robots;
4. health cooldown and contacts (damage, falling, exit);
5. sound events;
6. animation;
7. camera and parallax;
8. state transitions.

`Render` draws the actor layer and the HUD.

## Resources

| Type | Files |
|---|---|
| Palette | `palettes/default.pal` |
| Tilemaps | `tilemaps/world.png` (all game art, including the hearts and the exit flag in the lower-left corner), `tilemaps/font.png` |
| Sprites | `player`, `robot` (a single static image, no animation) |
| Animations | `player_idle`, `player_run`, `player_jump` |
| Regions | `ground`, `dirt`, `platform`, `crate`, `stone`, `sky_night`, `moon`, `mountains`, `cloud`, `cloud2`, `heart`, `heart_empty`, `exit_flag` |
| Font | `demo` (8×8 glyphs) |
| Level | `main`, with logical layers `stars`, `mountains`, `clouds`, `ground` (solid colliders, invisible end walls), `actors` (player, robots, patrol areas, exit) |
| Sound | samples `jump`, `hit`, `powerup` (the Sound editor's templates) with instruments of the same names |
| Music | song `music` with sequences `bass`, `arp`, `lead` and instruments `bass`, `arp`, `lead` |

## Build and run

- **From the repository:**
  ```
  dotnet build samples/PlatformerDemo
  dotnet run --project src/ZTX16.Host -- --exe samples/PlatformerDemo/bin/Debug/net10.0/PlatformerDemo.ztx
  ```
- **Published build:** `tools/publish.ps1` puts `cartridges/PlatformerDemo.ztx` next to `ZTX16.exe`. Drag it onto
  the exe or open it from the Console.
- **In the editors:** copy the folder into the workspace (`Documents\ZTX16`) and open it from the Console. The
  Level, Graphics, Font and Sound editors open its resources.

## Limitations and deferred items

- ZTX16 has no Variable Editor and no input-mapping resource. The tuning values are named constants in `Tuning.cs`,
  and the bindings are in `PlayerController`.
- Collision is rectangles only. There are no slopes and no one-way platforms, so jumping into a platform from below
  bumps the head. Robots are not solid for the player; touching one only causes damage.
- Falling into a gap is a project rule: one heart and back to the start.
- The robot art is a single frame. The original PSD files only give their merged image.
