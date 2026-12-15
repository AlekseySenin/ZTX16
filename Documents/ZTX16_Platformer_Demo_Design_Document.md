# ZTX16 Platformer Demo — Design Document

**Document type:** Game Design / Technical Design Brief  
**Project type:** Small 2D platformer reference project  
**Target:** ZTX16 · **Logical display:** 256 × 256 · **Simulation:** 60 ticks/second

## 1. Purpose

Create a small, playable platformer that also serves as a reference project for learning ZTX16. It should demonstrate how resources are created in the editors, how a cartridge is structured, and how multiple gameplay scripts communicate.

Keep the game deliberately small. Prioritize readable code and clear examples over content volume or elaborate mechanics.

Before implementation, inspect the current repository, SDK, resource formats, editor workflows, and tests. Use actual supported APIs; do not invent API names or assume a feature exists from this design alone.

## 2. Game concept

The player explores a compact side-scrolling platform level containing solid ground, raised platforms, and patrolling robots.

The player can move left/right and jump. Both the player and robots are affected by gravity and can land on solid surfaces.

There is one enemy type: a static-looking robot with no animation. It moves in one direction for a randomly selected number of ticks, turns around, and repeats.

The player starts with three health points, shown as three hearts on a fixed UI layer. Contact with a robot removes one heart. When health reaches zero, the game session restarts.

The background contains a starry sky, mountains, and clouds moving at different rates to create parallax. The project also includes sound effects and background music. Prefer the sound and music templates already available in the project, adapting them only where needed.

## 3. Player

The player has horizontal movement, jumping, gravity, platform collision, three health points, and exactly three animation states:

| Animation | Condition |
|---|---|
| `Idle` | Grounded and not moving horizontally |
| `Run` | Grounded and moving horizontally |
| `Jump` | Airborne, during both ascent and descent |

The player faces the direction of horizontal movement. If supported by the current visual API, use horizontal flip rather than separate left/right animation resources.

Animation state priority:
1. Airborne → `Jump`.
2. Grounded and moving → `Run`.
3. Grounded and stationary → `Idle`.

Do not switch to `Idle` or `Run` while airborne.

## 4. Robot

There is only one enemy type: `Robot`.

- No animation; use a static visual.
- Affected by gravity and solid-surface collision.
- Moves horizontally in one direction.
- Selects a random patrol duration measured in ticks.
- Reverses direction when the timer expires.
- Repeats the patrol cycle.
- Turns around at its configured patrol boundary if it reaches that boundary before the timer expires.
- Damages the player on contact.
- Is not destroyed by contact.

Use ZTX16 deterministic random functionality if available. Choose an explicit seed so behavior can be reproduced during testing. Keep the patrol duration range configurable.

## 5. Health, damage, and restart

- Starting health: **3**.
- One robot contact removes one health point.
- Health cannot fall below zero.
- HUD displays one heart per remaining health point.
- At zero health, restart the current game session.

A sustained overlap must not drain all health in consecutive ticks. Implement a short, project-local damage cooldown/invulnerability interval after an accepted hit. Keep its duration configurable. This is a gameplay safeguard, not a platform-wide rule.

Optional feedback: briefly blink the player after damage. This does not require a fourth animation.

Restart must reset player state, health, robot patrol timers/directions, game state, and other session-owned runtime state. Do not leave old playback objects, actors, or callbacks active. Prefer a controlled game-session reset; do not restart the ZTX16 host.

## 6. Gravity and collision

Both player and robots use the same simple gravity/grounding behavior.

The level contains a ground surface and several raised platforms. Actors must land on them and must not pass through solid geometry.

Use the collision facilities actually available in the current ZTX16 SDK. The defined initial collision model is rectangle-based; do not assume slopes, polygon colliders, one-way platforms, or a full rigid-body physics engine.

A small shared movement/physics implementation is appropriate:
- apply gravity once per Tick;
- update vertical velocity;
- move actors;
- resolve collision against solid rectangular surfaces;
- report grounded state;
- constrain/reset vertical velocity on landing.

Horizontal movement must also resolve against solid level geometry. If the current collision API lacks a needed operation, report the gap and implement only the minimum project-local solution using supported queries. Do not expand the platform API solely for this demo without agreement.

## 7. Level and camera

Create one compact side-scrolling level, approximately three logical screens wide as a starting point. Adjust as needed after layout testing.

Include:
- a starting area;
- continuous or mostly continuous ground;
- several raised platforms;
- a few gaps or elevation changes;
- several robot patrol areas;
- an endpoint.

A simple exit marker at the end is recommended so the demo has a clear completion point. Reaching it displays a short completion message/state. This is an additional proposed feature, not part of the original minimum gameplay requirements; keep it small.

Use a horizontal-follow camera:
- follow the player through the level;
- clamp the view to level bounds;
- do not scroll beyond the beginning or end.

Use the ZTX16 Display Layer viewport/offset model where appropriate. Do not introduce a separate Camera entity if Display Layer offset is the intended view mechanism.

## 8. Background and parallax

Background groups:
1. **Stars:** far background; static or extremely slow movement.
2. **Mountains:** middle background; slow horizontal parallax.
3. **Clouds:** nearer background; faster parallax than mountains.

As the camera moves:
- stars move at the slowest rate or remain fixed;
- mountains move at a small fraction of camera movement;
- clouds move at a larger fraction;
- gameplay geometry moves with the camera normally.

Suggested initial parallax factors (tune during playtesting):
- stars: `0.0–0.05`;
- mountains: `0.2`;
- clouds: `0.45`;
- gameplay: `1.0`.

Use separate Graphics Layers / Display Layers for independently scrolling groups where that best fits the current rendering architecture. Ensure repeating backgrounds do not reveal gaps.

Suggested visual layer roles:

| Content | Role |
|---|---|
| Starry sky | Far background |
| Mountains | Middle background |
| Clouds | Near background |
| Level geometry and actors | Gameplay |
| Hearts and text | Fixed foreground UI |

This is a logical grouping, not a requirement to consume one physical layer per row. Combine content that does not need independent scrolling. The HUD must remain fixed relative to the display.

## 9. HUD and input

### HUD

Display three heart icons on a UI/foreground layer. Show three, two, one, or zero filled hearts according to current health. The HUD must not move with the world camera.

A short title, control hint, or completion label may be used to demonstrate Font Resource rendering, provided it remains readable at 256 × 256.

### Input

Use the ZTX16 Input Model, not direct host keyboard/gamepad APIs.

Suggested bindings:

| Action | Suggested input |
|---|---|
| Move left | Left / A |
| Move right | Right / D |
| Jump | Space / primary action |

Use the existing input mapping facilities. Keyboard support is required; gamepad support is desirable if straightforward with the current API.

Jump is triggered by a fresh press and is allowed only while grounded. Do not introduce a Player abstraction solely for this demo.

## 10. Script architecture

The project must demonstrate interaction between multiple scripts. Keep each script focused and make the main Tick/update flow easy to follow. The following names are proposals; follow repository conventions and actual SDK constraints.

### `GameController`
Owns high-level game state and coordinates systems.
- Initializes and resets the game session.
- Coordinates subsystem updates from the cartridge Tick.
- Handles game-over and completion transitions.
- Prevents normal gameplay updates while not playing.

It must not contain detailed movement, patrol, or HUD drawing logic.

### `PlayerController`
Owns player-specific input and movement intent.
- Reads abstract input state.
- Produces horizontal movement intent.
- Requests jump on a fresh press while grounded.
- Updates facing direction.
- Exposes state needed for animation selection.

It does not own global game state or draw the HUD.

### `RobotController`
Owns robot patrol behavior.
- Stores patrol direction and remaining patrol ticks.
- Selects a new random duration.
- Produces horizontal movement intent.
- Reverses at timer expiry or patrol boundary.
- Updates facing/flip if supported.

It does not implement gravity or player damage.

### `PhysicsController`
Shared movement/physics logic for player and robots.
- Applies gravity.
- Updates vertical velocity.
- Resolves movement against solid rectangular geometry.
- Reports grounded state.
- Prevents actors from passing through platforms.

A small per-actor `PhysicsBody` data structure may be used if helpful. Do not build a general-purpose physics framework.

### `CollisionController`
Connects collision results to gameplay events.
- Detects player/robot contact.
- Requests damage from `HealthController`.
- Detects player/exit contact and notifies `GameController`.
- Avoids duplicating collision queries across unrelated scripts.

Use existing collision queries where possible.

### `HealthController`
Owns player health and damage rules.
- Initializes health to three.
- Accepts/rejects damage according to cooldown.
- Prevents negative health.
- Exposes remaining health and dead state.

It does not need to know how robots move.

### `AnimationController`
Coordinates the three player AnimationPlayback instances.
- Selects Idle, Run, or Jump based on player state.
- Switches only when the state changes; do not restart playback every Tick.
- Updates playback using the existing animation model.

AnimationPlayback is runtime playback state and does not render by itself.

### `HUDController`
Reads health/game state and renders hearts and optional text in screen space. It does not own or modify health.

### `AudioController`
Owns the demo's music and sound-effect playback.
- Starts and maintains the background music during normal gameplay.
- Plays the jump sound when the player jumps.
- Plays the damage sound when damage is accepted (not on every overlapping Tick).
- Plays a completion sound if the optional level-completion state is implemented.
- Stops, restarts, or transitions audio appropriately when the game session restarts.

Use the existing ZTX16 audio resources and playback APIs. Prefer the sound-effect and music templates already present in the project; reuse and adapt those templates rather than creating every sound from scratch. Keep audio event triggers explicit and avoid coupling sound playback to rendering.

### `CameraController`
Calculates horizontal view offset, follows the player, and clamps to level bounds. Use Display Layer offset rather than introducing a separate camera entity.

### `ParallaxController`
Reads camera offset and applies different offsets to star, mountain, and cloud layers. It does not move the camera or gameplay actors.

### `LevelController`
Provides level bounds, player/robot spawn positions, patrol limits, solid geometry references, and exit location/trigger. Use the existing Level/Level Layer resource model. Do not add game-specific semantics to the platform Actor runtime reference if it is intentionally limited to visual, transform, and collider data.

A small `GameSession` data object may group resettable state (health, player state, robot patrol state, and game state), but it is optional. Do not create a generic save/state framework.

## 11. Update flow and script communication

A clear conceptual update flow is:

1. `GameController` receives the cartridge Tick.
2. `PlayerController` reads input and produces movement intent.
3. `RobotController` updates patrol timers and movement intent.
4. `PhysicsController` applies gravity and resolves movement for player and robots.
5. `CollisionController` checks gameplay overlaps.
6. On robot contact, `CollisionController` requests damage from `HealthController`.
7. `AnimationController` selects the correct player animation from the updated state.
8. `CameraController` updates the view offset.
9. `ParallaxController` updates background offsets from the camera.
10. `HUDController` reflects current health and game state.
11. `AudioController` responds to gameplay events and maintains background music.
12. The runtime continues its normal audio-update and render lifecycle.

Adjust exact ordering to the current SDK where necessary, but keep it deterministic and understandable.

Dependency direction:
- PlayerController reads input and uses player movement state.
- RobotController uses deterministic random and robot movement state.
- CollisionController uses collider references and may call HealthController.
- HUDController reads health/game state; it does not mutate them.
- AudioController owns playback and responds to gameplay events; gameplay systems should not directly manage audio resources.
- ParallaxController reads camera offset; it does not control the camera.
- GameController coordinates systems and high-level transitions.

Avoid circular dependencies. For example, HealthController should not call RobotController.

## 12. Suggested project organization

Adapt names and folders to actual ZTX16 project conventions.

```text
PlatformerDemo/
├── project configuration and cartridge entry point
├── Code/
│   ├── GameController
│   ├── PlayerController
│   ├── RobotController
│   ├── PhysicsController
│   ├── CollisionController
│   ├── HealthController
│   ├── AnimationController
│   ├── HUDController
│   ├── AudioController
│   ├── CameraController
│   ├── ParallaxController
│   └── LevelController
├── Levels/
│   └── MainLevel
├── Graphics/
│   ├── Player
│   ├── Robot
│   ├── Environment
│   ├── Hearts
│   └── Background
├── Animations/
│   ├── PlayerIdle
│   ├── PlayerRun
│   └── PlayerJump
├── Fonts/
│   └── DemoFont
├── Sounds/
│   ├── JumpSound
│   ├── DamageSound
│   └── CompletionSound (if completion is implemented)
└── Music/
    └── BackgroundMusic
```

This is a logical example, not a requirement for exact directory names or file extensions.

## 13. Editor and resource demonstration

The project should use the completed ZTX16 editors to create real project resources rather than hard-code all content.

### Graphics Editor
Create player and robot graphics, ground/platform tiles, stars, mountains, clouds, heart icons, and exit marker. Use supported Tile, Tilemap, Sprite, and related resources as appropriate.

### Animation resources
Create exactly three player animation resources: Idle, Run, and Jump. Do not create robot animations. Use the existing Animation/AnimationPlayback model.

### Font Editor
Create a small demo Font Resource and use it for visible text such as a title, control hint, or completion message.

### Sound Editor and music (required)
The demo project must include both sound effects and background music. Audio is part of the expected finished project, not an optional extra.

Use the sound and music templates that are already available in the project as the starting point. Prefer reusing and adapting those templates over creating new assets from scratch.

Include at least:
- a jump sound effect;
- a damage sound effect;
- background music that plays during the level;
- a completion sound effect if the optional exit/completion feature is retained.

The background music should loop during normal gameplay if the available playback API supports looping. Ensure the music does not restart on every Tick or every minor state update.

Use the Sound Editor and the existing ZTX16 audio resource/playback model. Keep sound-effect triggers tied to gameplay events (for example, an accepted jump or accepted damage), not to rendering. The damage sound should play once per accepted hit, not continuously while colliders overlap.

### Level authoring
Build the level using the supported Level / Level Layer / Tilemap workflow. Use logical layers for content that benefits from separate authoring, such as background placement, solid geometry, and gameplay object placement. Map these to physical Graphics Layers / Display Layers according to the current rendering architecture.

### Variable Editor
Inspect the current Variable Editor implementation and documentation before deciding how to use it. If it is intended for project/game tuning values, use it for a small set such as movement speed, jump impulse, gravity, patrol duration, or damage cooldown. If its actual data model differs, do not force this use case; document an appropriate demonstration after inspection.

## 14. Tunable values

Keep tuning values centralized and named rather than scattering unexplained literals through scripts.

Suggested values:
- `PlayerMoveSpeed`
- `PlayerJumpImpulse`
- `Gravity`
- `MaximumFallSpeed` (if needed)
- `RobotMoveSpeed`
- `RobotPatrolMinTicks`
- `RobotPatrolMaxTicks`
- `PlayerStartingHealth` (default 3)
- `DamageCooldownTicks`
- `CameraFollowOffset`

No exact numeric values are prescribed. Tune by playtesting.

## 15. Game states

Keep the state model small:
- `Playing`
- `GameOver` (optional brief transition before restart)
- `Completed`

While not in `Playing`, normal movement, patrol, and damage processing should stop unless explicitly needed for a transition.

## 16. Acceptance criteria

### Gameplay
- [ ] Cartridge starts and displays the main level.
- [ ] Player moves left and right and can jump.
- [ ] Player and robots are affected by gravity.
- [ ] Player lands on ground and raised platforms.
- [ ] Player uses Idle, Run, and Jump correctly.
- [ ] Robot has no animation.
- [ ] Robot selects a random patrol duration in ticks, then reverses.
- [ ] Robot contact removes one heart.
- [ ] Sustained contact does not drain health every Tick.
- [ ] HUD displays three hearts at start and updates after damage.
- [ ] At zero health, the game session restarts cleanly.
- [ ] Camera follows player and respects level bounds.
- [ ] Stars, mountains, and clouds have distinct parallax behavior.
- [ ] Player can reach the exit and see completion state, if that proposed feature is retained.

### Architecture
- [ ] Responsibilities are split across focused scripts.
- [ ] Cartridge entry point and main Tick flow are easy to find.
- [ ] Script dependencies and communication are understandable.
- [ ] Physics/collision behavior is not duplicated in player and robot scripts.
- [ ] Health is owned by one system.
- [ ] HUD reads state instead of owning it.
- [ ] Restart resets session state without stale runtime objects.
- [ ] Only existing ZTX16 APIs and supported capabilities are used.

### Resources and editors
- [ ] Graphics are stored as project resources.
- [ ] Three player animations are separate resources.
- [ ] Level uses the supported authoring workflow.
- [ ] A Font Resource is used for visible text.
- [ ] Sound effects and background music are included in the project.
- [ ] Existing sound/music templates are reused and adapted where suitable.
- [ ] Background music plays during gameplay without restarting every Tick.
- [ ] Jump and damage sounds are triggered by their corresponding gameplay events.
- [ ] Variable Editor usage reflects its actual implemented behavior.

## 17. Implementation instructions for Claude Code

Before implementation:
1. Inspect the current repository and identify actual APIs for cartridge lifecycle, input, graphics, animation, levels, collision, storage, and audio.
2. Inspect the completed editors and their resource formats/workflows.
3. Identify mismatches between this document and current implementation.
4. Report missing or ambiguous APIs before designing workarounds.
5. Keep the project self-contained and easy to open, build, and run.

During implementation:
- Use the existing `ICartridge` lifecycle and fixed-tick model.
- Do not introduce DeltaTime.
- Do not expose SDL3 or host OS APIs to cartridge code.
- Do not access arbitrary host filesystem paths from the cartridge.
- Use ZTX16 resources and supported syscalls.
- Do not add unsupported collision shapes or a general-purpose physics engine.
- Keep player and robot logic separate.
- Keep code readable and comment script interactions where useful.
- Do not implement unrelated features.

At completion, provide a short project overview, script responsibility/dependency map, resource list, build/run instructions, and known limitations/deferred items.

## 18. Open decisions

These are intentionally not fixed:
1. Exact movement speeds, jump impulse, gravity, and robot patrol tick range.
2. Exact damage cooldown and visual damage feedback.
3. Whether the proposed exit/completion state is retained.
4. Exact level dimensions and platform layout.
5. Exact parallax factors and background artwork.
7. How Variable Editor should be demonstrated, pending inspection.
8. Exact collision/movement-resolution implementation, pending SDK inspection.

Claude Code should not silently turn these project decisions into platform-wide API changes. Choose simple project-local defaults where necessary, document them, and keep them easy to revise.
