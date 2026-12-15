# Gold & Gore — Technical Competences Report

This report details the **20 Unity & Game Architecture competences** selected and implemented in **Gold & Gore** (a first-person medieval wave-survival action roguelite built in Unity with URP), divided equally between **CARRERA ROMANO Alexis - 7702918** (10 competences) and **CATHELAIN Hugo - 7702910** (10 competences).

---

## Part 1 — Alexis's Competences

### Overview

| # | Catalog Competence | Primary Script / Scene Evidence |
| :-: | :--- | :--- |
| 1 | Multiple weapons or abilities with differentiated behaviors | `WeaponDefinition.cs`, `WeaponInstance.cs`, `WeaponDropService.cs` |
| 2 | Camera modes and transitions (first-person, third-person, cinematic) | `FirstPersonCameraController.cs`, `CinematicCameraController.cs` |
| 3 | Camera-based mechanics (zoom, shake, aiming or lock-on) | `FirstPersonCameraController.cs` |
| 4 | Navigation using NavMesh, patrol and pursuit | `ArenaNavMeshBuilder.cs`, `EnemyActor.cs`, `AllyActor.cs` |
| 5 | Finite-state machine or behavior tree with meaningful transitions | `EnemyActor.cs`, `RunStateController.cs`, `WaveManager.cs` |
| 6 | Advanced AI (cooperation, dynamic navigation, steering or procedural behavior) | `EnemyActor.cs`, `EnemyCombatDirector.cs`, `EnemyUtilityBrain.cs`, `EnemyThreatTable.cs`, `AllyManager.cs`, `AllyStatMirror.cs` |
| 7 | Animator state machine with gameplay-driven transitions | `CharacterAnimatorBridge.cs` |
| 8 | Character customization, equipment attachment or animated transformations | `FirstPersonWeaponView.cs`, `PlayerWeaponInventory.cs` |
| 9 | Dynamic lighting, shadows, cookies or lighting changes | `ArenaAtmosphereController.cs` |
| 10 | Particle System or VFX Graph effects integrated with gameplay | `CombatVfxSpawner.cs` |

---

### 1. Multiple Weapons or Abilities with Differentiated Behaviors
**Evidence:** `WeaponDefinition.cs`, `WeaponInstance.cs`, `WeaponDropService.cs`, `PlayerWeaponInventory.cs`

Weapons are authored as immutable `ScriptableObject` assets (`WeaponDefinition`) covering **20+ medieval weapon archetypes** (Falchions, Swords, Maces, War-Mauls, Poleaxes) across five rarity tiers (`Common` to `Legendary`). Each weapon defines distinct gameplay behavior rather than cosmetic reskins:
- **Hitbox Geometry & Reach:** Configurable `Box` or `Sphere` overlap volumes (`_hitboxShape`, `_hitboxLocalOffset`, `_hitboxBoxSize`) give poleaxes longer narrow reach while war-mauls cleave wide arcs.
- **Attack Cadence & Multi-Hit:** Separate `Windup`, `Active`, and `Recovery` timings (scaled by the player's `AttackSpeed` stat), knockback force, and `maxHitsPerTargetPerSwing`.
- **Wave-Scaled Drops & Runtime Instances:** `WeaponDropService` rolls rarity-weighted drops on confirmed enemy kills using a deterministic-friendly `IRandomSource`, creating runtime `WeaponInstance` objects whose level and stats scale with the wave without mutating the shared `WeaponDefinition` asset.

---

### 2. Camera Modes and Transitions
**Evidence:** `FirstPersonCameraController.cs`, `CinematicCameraController.cs`

Camera control separates gameplay framing from narrative/menu framing through a clean cinematic override handoff (`SetCinematicOverride`):
- **First-Person Gameplay Mode (`FirstPersonCameraController`):** Parents the camera to `FirstPersonCameraPivot` at eye height (`(0, 1.6, 0.12)`), applies yaw to the player body and clamped pitch (`-85°` to `+85°`) to the pivot, syncs sensitivity/Invert-Y/FOV with `GameSettingsService`, and automatically locks or unlocks the cursor according to `RunState`.
- **Cinematic Modes (`CinematicCameraController`):** Drives three scripted modes—`MainMenuOrbit` (live 3D vista circling the Slavica square and Gilded Fate Table), `IntroStorySequence` (a `9.6s` 3-chapter opening sequence that transitions smoothly into Rio's first-person eyes), and `EndRunOrbit` (dramatic death/victory pull-back framing).

---

### 3. Camera-Based Mechanics (Shake & Dynamic FOV)
**Evidence:** `FirstPersonCameraController.cs`

To reinforce first-person combat feel and mobility feedback, the camera integrates two gameplay-driven feedback systems updated in `LateUpdate`:
- **Trauma-Based Camera Shake:** Gameplay events (weapon impacts, critical hits, parries, incoming damage, boss ground slams, and boss wave horns) inject trauma that decays linearly over time (`_traumaDecayPerSecond = 2.4f`). Positional jitter (`max 0.14m`) and roll tilt (`max 2.8°`) scale with trauma and respect the user's accessibility shake-intensity setting.
- **Dynamic FOV Kick:** Field of view smoothly interpolates upward during Sprint (`+5.5°`) and Dash (`+11.5°`) relative to the player's configured base FOV, giving an immediate sense of burst acceleration.

---

### 4. Navigation Using NavMesh, Patrol and Pursuit
**Evidence:** `ArenaNavMeshBuilder.cs`, `EnemyActor.cs`, `AllyActor.cs`

Because the Slavica village arena contains cobble stairs, porches, fences, buildings, and bridges, `ArenaNavMeshBuilder` builds and validates a runtime `NavMeshSurface` (`140 × 60 × 140 m` volume, `0.10 m` voxel size) over physics colliders while explicitly excluding live player, enemy, and ally character colliders via `NavMeshBuildMarkup`.
- **Enemies (`EnemyActor`):** Warp onto the NavMesh on spawn/pool reuse and pursue targets via `NavMeshAgent` A* pathfinding around architectural obstacles.
- **Recruited Allies (`AllyActor`):** Share the same NavMesh to escort the player, rally between waves, and intercept nearby enemies.

---

### 5. Finite-State Machine with Meaningful Transitions
**Evidence:** `EnemyActor.cs`, `RunStateController.cs`, `WaveManager.cs`

Core game flow and agent execution are driven by explicit, deterministic finite-state machines:
- **Enemy AI FSM (`EnemyActor`):** Originally built around an 8-state combat loop (`Idle`, `AcquireTarget`, `Move`, `AttackWindup`, `AttackActive`, `AttackRecover`, `Stunned`, `Dead`) and expanded to **12 states** by adding tactical states (`StrafeWait`, `Guard`, `SpecialWindup`, `SpecialActive`). Transitions are strictly gated by distance, attack timing, player parries (forcing `Stunned`), health depletion (`Dead`), and attack-token availability.
- **Game & Wave FSMs (`RunStateController`, `WaveManager`):** Coordinate top-level run states (gameplay, pause, intermission, victory/defeat) and wave progression states, automatically gating enemy AI ticks and navigation whenever gameplay is paused or in intermission.

---

### 6. Advanced AI (Cooperation, Dynamic Navigation, Steering & Procedural Behavior)
**Evidence:** `EnemyActor.cs`, `EnemyCombatDirector.cs`, `EnemyUtilityBrain.cs`, `EnemyThreatTable.cs`, `AllyManager.cs`, `AllyStatMirror.cs`

Enemy and companion intelligence goes well beyond simple chase-and-attack behavior:
- **4-Layer Tactical Enemy AI:**
  - *Coordination (`EnemyCombatDirector`):* Enforces an **Attack Token Pool** (`2` to `4` simultaneous melee tokens, plus a separate Boss pool) so crowds do not dogpile unfairly, and assigns NavMesh-validated **Inner (`2.05 m`, 6 slots) and Outer (`4.65 m`, 10 slots) Flanking Ring Slots**. Fast skirmishers bias toward rear blind-spot slots and predict player velocity; Tanks claim frontal vanguard slots.
  - *Utility AI (`EnemyUtilityBrain`):* A zero-GC stateless scorer evaluates 8 tactical intents every `0.20 s` with hysteresis (`+0.08`), giving all 5 archetypes distinct abilities (Peasant *Pack Morale*, Townsman *Disengage Strafe*, Brute *Iron Guard*, Crimson Queen *Commander Standoff* & *Royal Rally*, Usurper King *Bull Charge* & Phase II *Ground Slam*).
  - *Multi-Target Threat (`EnemyThreatTable`):* Tracks decaying damage threat, proximity, and weather-modulated line-of-sight across both the player and allies.
  - *Performance Budgeting:* Caps NavMesh `SetDestination` calls to `4` per frame and applies 3-tier distance-based AI LOD (`Near` / `Mid` / `Far`).
- **Dynamic Obstacle Avoidance & Off-Mesh Bridging:** When a `NavMeshAgent` encounters a partial path or stalls (`< 15%` expected speed for `0.30 s`), `EnemyActor` temporarily bridges off-mesh using throttled fan-angled `Physics.SphereCast` probes (`0°, ±30°, ±60°, ±90°, ±125°`) and ground raycast snapping before re-binding to the NavMesh.
- **Allied AI Companions (`AllyManager`, `AllyStatMirror`):** Clearing Boss Waves awards recruitment tokens for sworn allies (up to 10). `AllyStatMirror` subscribes to the player's `IStatProvider` so every companion's health, damage, armor, and movement speed (`1.08×` to keep pace) scale live with player roulette upgrades and buffs.

---

### 7. Animator State Machine with Gameplay-Driven Transitions
**Evidence:** `CharacterAnimatorBridge.cs`

`CharacterAnimatorBridge` decouples authoritative combat/locomotion logic from visual animation for both the player and medieval NPC models:
- **Hashed Parameter & Event Syncing:** Drives `Animator` parameters (`MoveSpeed`, `IsMoving`, `Attack`, `Hit`, `IsDead`, `AttackSpeedMultiplier`) directly from gameplay state and forwards melee Animation Events.
- **Procedural Skeletal Animation & Hit Feedback:** Captures rest-pose bone bindings at startup to drive upright procedural walk/run cycles, dash lunges, attack windup/slash/recovery arcs, parry cross-guard blocks, stun staggers, death poses, and crimson-white material hit flashes.
- **Clean Pool Reset:** Exposes `ResetPresentationForPool()` to restore bone local rotations and clear visual state when pooled enemies are recycled.

---

### 8. Character Customization, Equipment Attachment & Animated Transformations
**Evidence:** `FirstPersonWeaponView.cs`, `PlayerWeaponInventory.cs`

First-person equipment handling dynamically binds unlocked weapons to the player's camera rig:
- **Dynamic Socket Attachment & Swapping:** Equipping any weapon from `PlayerWeaponInventory` spawns and attaches its 3D prefab into `_weaponSocket` alongside a first-person forearm/gauntlet grip and dynamic slash `TrailRenderer`.
- **Procedural Pose Transformations:** `FirstPersonWeaponView` smoothly interpolates weapon position and rotation across gameplay states: rhythmic locomotion view-bob while walking, a windup cock-back, a full diagonal front-sweep arc (`SweepStart → Apex → End`) synced to `MeleeAttackPhase.Active`, a raised cross-guard block during `ParryActive` (with clash recoil), and a streamlined blade tuck while dashing.

---

### 9. Dynamic Lighting, Shadows & Lighting Changes
**Evidence:** `ArenaAtmosphereController.cs`

To keep a low-poly medieval arena readable even in dense courtyard shadows while supporting dramatic combat moods, `ArenaAtmosphereController` manages a multi-light rig:
- **Shadow Readability Rig:** Enables `AmbientMode.Trilight` (sky/equator/ground fill), caps directional sun `shadowStrength` at `0.52`, places a shadowless bounce-fill directional light opposite the sun, and attaches a soft shadowless proximity fill light to the player so shadowed silhouettes never crush to pitch black.
- **Interactive Accent Lighting:** Drives a warm dual-sine flickering lantern light above the Gilded Fate Gambling Table.
- **State-Driven Transitions:** Smoothly blends sun color/intensity, ambient colors, and lightning flash boosts across normal waves, Intermission, Boss Waves, and weather states.

---

### 10. Particle System VFX Integrated with Gameplay
**Evidence:** `CombatVfxSpawner.cs`

`CombatVfxSpawner` generates lightweight, zero-prefab procedural `ParticleSystem` bursts triggered directly by gameplay events:
- **Blood Hit Bursts (`SpawnBloodHitVfx`):** Directional 18-particle crimson spray spawned at melee contact points along the strike vector.
- **Gore Death Explosions (`SpawnGoreDeathVfx`):** High-energy 38-particle burst on enemy death and Boss Phase II enrage/slam events.
- **Parry Sparks (`SpawnParrySparksVfx`):** 24 bright gold-white metallic sparks on timed parry clashes and ground-slam impacts.
- **Additional Feedback Bursts:** Gold coin bursts on kill rewards, directional wind particles on player dashes, and beacon VFX for weapon drops and the Crimson Queen's *Royal Rally*.

---

---

## Part 2 — Hugo's Competences

### Overview

| # | Catalog Competence | Primary Script / Scene Evidence |
| :-: | :--- | :--- |
| 1 | Modular level design using reusable assets, prefabs and variants | `Slavica Free 2022 Version.unity`, `ArenaRunBootstrapper.cs`, `GoldAndGoreSceneSetupEditor.cs` |
| 2 | Multi-scene architecture, loading and persistent game state | `MainMenu.unity`, `MainMenuSceneController.cs`, `GameSessionManager.cs` |
| 3 | Runtime spawning, object pooling and object lifecycle management | `EnemyPool.cs`, `WaveManager.cs` |
| 4 | Dynamic environment systems (day/night, weather, wind or fog) | `ArenaAtmosphereController.cs`, `ArenaWeatherController.cs` |
| 5 | Player movement with acceleration, rotation and multiple movement modes | `PlayerMovementController.cs`, `PlayerActor.cs` |
| 6 | Advanced traversal (jump variants, dash, climb, slide or swim) | `PlayerMovementController.cs` |
| 7 | Interactive object handling using raycasts, triggers or proximity | `ArenaInteractable.cs` (`PlayerInteractionController`) |
| 8 | Input System integration with multiple devices or configurable controls | `PlayerActor.cs`, `InputSystem_Actions.inputactions` |
| 9 | Combat system with attacks, hit detection, damage and cooldowns | `MeleeWeaponController.cs`, `DamageCalculator.cs` |
| 10 | Functional HUD with responsive health, score and status feedback | `ArenaHudView.cs`, `FloatingDamageNumberSpawner.cs` |

---

### 1. Modular Level Design Using Reusable Assets, Prefabs & Variants
**Evidence:** `Slavica Free 2022 Version.unity`, `ArenaRunBootstrapper.cs`, `GoldAndGoreSceneSetupEditor.cs`

The fortified medieval village arena (**Slavica**) is assembled from reusable low-poly architectural prefabs—timber-framed buildings, perimeter walls, gates, fences, cobble paths, and courtyard props—configured to establish clear sightlines, choke points, and flanking lanes around the central square.
- **Automated Scene Composition & Validation:** `GoldAndGoreSceneSetupEditor` and `ArenaRunBootstrapper` standardize wiring of spawn lanes, the central Gilded Fate Table focal point, lighting rigs, and runtime NavMesh baking so the modular level remains reproducible and cleanly decoupled from gameplay scripts.

---

### 2. Multi-Scene Architecture, Loading & Persistent Game State
**Evidence:** `MainMenu.unity`, `MainMenuSceneController.cs`, `GameSessionManager.cs`, `SaveLoadService.cs`

The project splits front-end navigation from arena gameplay across dedicated scenes:
- **Dedicated Main Menu (`MainMenu.unity` & `MainMenuSceneController`):** Initializes a standalone stylized UI canvas (`MainMenuView`, `SettingsMenuView`, `SaveLoadMenuView`), unlocks the cursor, and binds an asynchronous loading overlay (`_loadingBarFill`, `_loadingStatusText`) subscribed to `GameSessionManager.SceneLoadProgressChanged`.
- **Cross-Scene Persistence (`GameSessionManager`):** Survives scene transitions to carry selected run configuration, loaded save slots, and user settings smoothly from `MainMenu.unity` into `Slavica Free 2022 Version.unity` (and back without leaking runtime state).

---

### 3. Runtime Spawning, Object Pooling & Object Lifecycle Management
**Evidence:** `EnemyPool.cs`, `WaveManager.cs`

To support a 100-wave survival loop without runtime garbage-collection hitches from repeated `Instantiate`/`Destroy` calls:
- **Archetype-Keyed Object Pool (`EnemyPool`):** Stores inactive `EnemyActor` instances in per-archetype `Stack<EnemyActor>` buckets keyed by `EnemyDefinition.ArchetypeId` and caches shared palette materials. On `Acquire`, the pool resets transform scale/upright rotation, disables/re-warps the `NavMeshAgent`, and reactivates the instance; on `Release`, it cleanly unregisters the enemy and returns it to the pool container.
- **Queue-Driven Wave Lifecycle (`WaveManager`):** Populates a reusable `_pendingSpawns` queue each wave, verifies spawn locations on the NavMesh, throttles spawn cadence, and enforces a **maximum simultaneous alive enemy cap (`25`)**, tracking remaining/killed counts and despawning cleanly between transitions.

---

### 4. Dynamic Environment Systems (Fog, Atmospheric Moods & Weather)
**Evidence:** `ArenaAtmosphereController.cs`, `ArenaWeatherController.cs`

Environmental presentation reacts dynamically to wave progression and combat tension:
- **Dynamic Fog & Wave Moods (`ArenaAtmosphereController`):** Preserves Slavica's luminous mountain `FogMode.Linear` haze during standard combat while smoothly blending fog color, start/end distances, and ambient/sun lighting for **Intermission** and **Blood-Moon Boss Waves**.
- **Dynamic Weather System (`ArenaWeatherController`):** Cycles four presets—`ClearMist`, `Drizzle`, `Rainstorm` (with lightning flashes and delayed thunder audio), and `BossEmberStorm`—using player-centered, budget-capped `ParticleSystem` volumes with roof-shelter raycasts so rain does not fall indoors. Weather also feeds back into gameplay by scaling `EnemyCombatDirector.WeatherVisibilityMultiplier` (reducing enemy line-of-sight range during storms).

---

### 5. Player Movement with Acceleration, Rotation & Multiple Movement Modes
**Evidence:** `PlayerMovementController.cs`, `PlayerActor.cs`

`PlayerMovementController` drives responsive first-person locomotion on top of Unity's `CharacterController` (`1.8 m` height, `0.35 m` radius):
- **Separate Ground & Air Acceleration:** Uses crisp ground acceleration (`32 m/s²`) for tight melee footwork and moderated air acceleration (`14 m/s²`) for controlled mid-air adjustments, paired with grounded pull velocity (`-2 m/s`) and gravity (`-22 m/s²`) for reliable slope contact.
- **Stat-Driven Speed & Sprint Mode:** Reads `StatType.MovementSpeed` dynamically from `IStatProvider` (immediately reflecting roulette buffs/debuffs) and applies a `1.35×` sprint multiplier while grounded, while `PlayerActor` synchronizes movement intent with camera yaw rotation.

---

### 6. Advanced Traversal (Coyote Time, Jump Buffering & Directional Dash)
**Evidence:** `PlayerMovementController.cs`

To make melee dodging and arena traversal feel forgiving and snappy, the movement controller implements three modern platformer/action mechanics:
- **Coyote Time (`0.12 s`):** Allows a jump to succeed briefly after stepping off a ledge or stair lip.
- **Jump Input Buffering (`0.12 s`):** Queues jump presses slightly before touchdown and executes them automatically on the landing frame.
- **Directional Burst Dash:** Triggers a high-speed horizontal dodge (`2.85×` current movement speed for `0.22 s`, `1.45 s` cooldown) along the player's movement input vector (or forward if neutral), firing `DashStarted`/`DashCompleted` events that drive directional wind VFX, dash audio, camera FOV kick, and weapon tuck poses.

---

### 7. Interactive Object Handling (Raycasts & Proximity)
**Evidence:** `ArenaInteractable.cs` (`ArenaInteractable` & `PlayerInteractionController`)

World interaction supports contextual props such as the **Gilded Fate Gambling Table** (plus extensible `WarBell` and `LoreShrine` types):
- **Dual Detection (`PlayerInteractionController`):** Combines a camera-forward raycast with a proximity fallback radius (`_interactionRadius = 3.8 m`) so players can reliably focus props without pixel-hunting.
- **Visual Focus & Callback Dispatch (`ArenaInteractable`):** Focusing an interactable boosts its accent light (`1.85×` intensity), exposes a dynamic title/action prompt to the HUD, and invokes the `Interacted` event on input to open the Intermission Roulette menu.

---

### 8. Input System Integration with Multiple Devices & Configurable Controls
**Evidence:** `PlayerActor.cs`, `InputSystem_Actions.inputactions`

Input is powered by Unity's **New Input System** (`InputActionAsset`):
- **Multi-Device Action Map:** Binds `Move`, `Look`, `Attack`, `Parry`, `Dash`, `Sprint`, `Jump`, `Interact`, and `Pause` across both **Keyboard/Mouse** and **Gamepad** via `InputSystem_Actions.inputactions`, and hooks UI navigation into `InputSystemUIInputModule`.
- **Resilient Runtime Fallbacks:** If an action asset or dedicated binding is missing in a scene or test harness, `PlayerActor` automatically constructs fallback `InputAction` bindings at runtime and cleanly enables/disables them with component lifecycle hooks.

---

### 9. Combat System (Attacks, Hit Detection, Damage & Cooldowns)
**Evidence:** `MeleeWeaponController.cs`, `DamageCalculator.cs`, `DamageResult.cs`, `IDamageable.cs`

Melee combat is structured as a deterministic, zero-allocation pipeline:
- **6-Phase Melee/Parry State Machine (`MeleeWeaponController`):** Manages `Idle`, `Windup`, `Active`, `Recovery`, `ParryActive` (`0.28 s`), and `ParryRecovery` (`0.20 s`, `0.85 s` cooldown).
- **Non-Allocating Hit Detection & Deduplication:** During `Active`, queries targets with pre-allocated `OverlapBoxNonAlloc` / `OverlapSphereNonAlloc` buffers (`32` colliders max) and tracks `_hitsThisSwing` per `IDamageable` to enforce each weapon's per-swing hit cap without GC allocations.
- **Timed Parry & Stat-Driven Damage Math (`DamageCalculator`):** Successful parries stun the attacker (`1.6 s`) and push them back. Otherwise, `DamageCalculator` resolves hits in a strict order: Base Damage + Weapon Multiplier → Critical Roll (`CritChance` / `CritDamage`) → Armor & Armor Penetration (`100 / (100 + EffectiveArmor)`) → Health Application → `LifeSteal` healing.

---

### 10. Functional HUD with Responsive Health, Score & Status Feedback
**Evidence:** `ArenaHudView.cs`, `FloatingDamageNumberSpawner.cs`

`ArenaHudView` acts as a purely read-only reactive presentation layer wired to gameplay events:
- **Vitality & Threat Signifiers:** Renders a live dynamically-sized health bar, a translucent red screen damage flash that pulses continuously when health drops below `20%`, crisp hit markers (`0.16 s`), a top-center **Boss Health Bar** when the Usurper King is active, and center-screen wave/event announcement banners.
- **Run Economy & Progression:** Displays live Gold balance, Wave counter, remaining enemy count, and an **Intermission Stat Sheet** with animated green `+` / red `−` pop highlights whenever roulette spins alter player stats.
- **World-Space Combat Feedback (`FloatingDamageNumberSpawner`):** Spawns floating numeric damage popups, critical hit emphasis, and tactical status callouts (`IRON GUARD!`, `ROYAL RALLY!`, `GROUND SLAM!`, `PHASE II — ENRAGED!`).
