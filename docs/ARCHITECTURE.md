# Architecture of the Unity prototype

How the code in `unity/Assets/Prototype/` is put together, written for
someone who doesn't read C# yet. It names files so you can find things;
you don't need to open them to follow it.

## The layers

Five layers. Each one only knows about the layers above it in this list.

| # | Layer | Where | What it does | Knows about Unity? |
|---|---|---|---|---|
| 1 | **Rules data** | `rules/*.json` (repo root) | What exists and how it reacts: materials, reactions, spells, sim numbers. (The frozen web sandbox has its own copy, `sandbox/rules-frozen/`.) Next to it, `world/things.json`: where the props and items stand, per chunk | No (it's data) |
| 2 | **Chem core** | `packages/com.anweather.chemistry-core/Runtime/` (namespace `Chem`; called `Chemistry/` below) | Loads the rules and runs the world: a grid of cells, one tick at a time. Same results on every machine | **No**, the compiler forbids it |
| 3 | **View** (presentation) | `Scripts/`: nine assemblies by layer, `Kit/` up to `Shell/` (see the table below) | Draws the world, reads input, plays the show (gestures, projectiles, particles), moves the wizard | Yes |
| 4 | **Networking** | `Scripts/Net/` (asmdef `Prototype.Net`), with each thing's network half in its layer's `Online/` (`Scripts/World/Online/`, `Scripts/Player/Online/`, `Scripts/Modes/Online/`) | Lets friends share one world: sends cast intents, not cells | Yes |
| 5 | **Editor tooling** | `Scripts/Editor/` | Builds the scenes, records demos, makes player builds, restores Asset Store packs. Never runs in the game | Yes (Editor only) |

```
 rules/*.json ──► Chem core ──► View ──► Networking
   (data)        (Chemistry/)  (Scripts/)  (Scripts/Net/)
                        ▲          ▲            ▲
                        └──────────┴────────────┴── Editor builders (Scripts/Editor/)
```

### 1. Rules data
Everything a designer might tune lives in JSON: a spell is an element, a
shape and a power; a reaction is "when *fire* reaches a cell where
*frozen* is true, *melt*". See `rules/README.md`. The Unity code never
hard-codes what a spell *does*. It only refers to rules by id, and those
ids are listed once in `Scripts/Plans/RuleIds.cs` (`SpellIds.FireBolt`, ...).

### 2. Chem core (`Chemistry/`)
The core is the Unity package `com.anweather.chemistry-core` (`packages/` at the repo root), which the game uses by
local path from `unity/Packages/manifest.json`; its sources are in `Runtime/`, the land's (hills, ChunkGen, world
plans, themes, map files) in `Runtime/Land/`, its own assembly `Chem.Land` below the rest. `unity/Assets/Prototype/Chemistry/`
keeps what stays in the game: `Mcp/` (the Chemistry.Mcp assembly) and `Tests/`.
- `RuleTables.cs` reads the JSON into typed tables.
- **Where the game's folders are** is `GameFolders.cs`, and nowhere else:
  `Rules`, `Repo` (the folder it's in: a checkout's root, for docs/ and
  tools/), `World` (beside it), `ShippedMods`, `PlayerData` and `Mods`,
  with the chat's folder as a `ClaudeFolder`. The view hands in Unity's
  roots once (`ChemGrid.Folders`: a build's StreamingAssets, the project,
  the player's data folder; in the Editor `PlayerData` is the project's
  `Library/EditorPlayerData` instead, as Unity gives the Editor the
  shipped game's folder, #78); the MCP server, chatbench and the tests use
  `GameFolders.InRepo(start)`, which walks up to the repo's `rules/`.
  Code that loads from a rules folder it was given (`ModBudgets.Load`,
  `StandInValley.Load`) finds the map's folder through it too, and the rules
  tools' `Workbench` takes a `GameFolders` (its save goes to `Mods`).
- `World.cs` holds the cells (`Cell.cs`), the seeded random number
  generator, the log and the tick counter.
- **Chunks** (`Chunk.cs`, `World.Chunks.cs`; `docs/WORLD_STREAMING.md`).
  Cells are stored in 64×64 chunks (`Chunks.Size`, set once as
  `Chunks.Shift`) keyed by world-wide chunk coordinate:
  `Chunks.ChunkOf(cell)` is `floor(cell / 64)` and `Chunks.LocalOf` the
  remainder, negatives included. Each chunk also keeps the per-cell sim state
  that isn't `Cell` state (fire generation, per-tick marks) and links to its
  loaded neighbours. The world still has an extent (`W`×`H`: the valley's
  576×576 cells, one chunk per chunk terrain, 9×9); `At`, `Idx` and `Cells` (a row-major array of the same cell
  objects) work as before. **Active set:** `SetActive(cx, cy, bool)`,
  `SetAllActive`, `IsActive`, `ChunkCoords`, `ActiveChunks`.
  `ChunkStreaming` plans it from the players' cells (the 3×3 around each
  wakes, a chunk sleeps once no player is within 2) as `ChunkSwitch`es that
  travel in `TickBatch.Chunks` like any other command; the view draws and
  scans only active chunks. `Step` visits only active
  chunks, as row segments in world row-major order (sorted, never the
  store's order), so with every chunk active a tick is exactly the old
  single-grid tick and all goldens hold. A paused chunk is frozen: nothing
  the simulation does writes to it (ticks, reactions, spells, blasts, earth
  shaping), and fire, water and gas beside it treat it as a wall. Map
  building (`Paint`, `AddWater`, `SetCover`) still writes anywhere.
  `ChunkHash(cx, cy)` fingerprints one chunk like `CellHash` does the world
  (whose value is unchanged).
- `World.Spells.cs` turns a cast into the cells it touches.
- `World.React.cs` is the **rule interpreter**: "element X arrives at this
  cell", then it looks up `reactions.json` and applies the matching steps.
- `World.Sim.cs` is one tick: fire spreads, water flows, gas drifts,
  charge and wind decay.
- `World.Entities.cs` is what an entity does to cells: a barrel's blast of
  burning oil, a burnt crate's embers, a smashed lantern's spilled oil.
  `Effects.cs` wraps these as a value, `EffectCommand` (burn, embers,
  explode or spill, a cell and an entity or item id), applied by
  `world.ApplyEffect`: what a physics prop hands the chemistry, solo at once
  and online stamped into a tick batch like a cast.
- **The game modes are systems** (D9, `docs/design/architecture-review.md` step 9), each a class over the world's
  data. One the world owns and runs itself, since the chemistry reaches it: `RaiderSystem` (the raiders, their
  elements, hurts, shoves and upkeep). Spell golf is a mini-game, `GolfMode` in its own assembly (`Chem.Play.Golf`,
  D22, `docs/design/minigames.md`), and the Dragon is a mode in its own (`DragonMode`, `Chem.Play.Dragon`: its flight;
  what a pass puts back, the starting state, the audit, a chunk's reset and the late stage it runs in stay in
  `World.Dragon.cs`). Four are **`Chem.Play`**, their own assembly above the core (`Runtime/Play/`, its asmdef;
  `core/Chem.Play`), which the core doesn't reference: `DefenseSystem` (the defense field's waves, on the cost field in
  `WayField`, which the Hold's ways share), `HoldSystem` (the Hold's runs), `ProgressSystem` (the points between them)
  and `CourseSystem` (the Gauntlet's runs).
  Since modes-out (D22) their state is theirs too, as golf's is `GolfMode`'s: `PlayModes`, a `WorldMode`, owns the
  systems (with `ProgressSystem`, each wizard's points between runs) and their state, its save and text, in its slot
  (the data types in `Play/HoldRun.cs`, `DefenseState.cs`, `CourseRun.cs`). The world calls its modes (`World.Play.cs`, the seam) where it always ran them:
  the tick after the raiders (the defense field, then the Hold), a combo's Moment, `world.ApplyDefense` and
  `world.ApplyCourse`, a spell zone against a cast, the stands a mode reads, and what a run holds for a wizard's hands
  (what's held back and open, points brought, the kit, an attuning barred, the upgrades picked). The rows they read
  (`Hold.cs`, `Defense.cs`, `Course.cs`) stay in the core. A world gets them once from `PlayModes.Install(world)` (the
  view's `ChemGrid`, `Hold.Runner`, `Playtest.Text`, the tests that play a mode), and a joiner's world takes them from
  the one it replaces (`world.InstallModesOf`, in `LockstepWorld.Load` and `ChemGrid.LoadSnapshot`). A world without
  them is the chemistry alone: no Hold, defense field, course or points. Outside the core, `world.Play()` is a world's
  `PlayModes` (`.Hold`, `.Defense`, `.Course`, `.Progress`), and the reads are extension methods there (`WorldPlay`:
  `Hold()`, `HoldSite()`, `HoldRunning()`, `Defense()`, `PointsOf`, `UnlocksOf`, `TowerOf`, `RunOf`, `HoldWarning()`,
  `HoldNext`, `PathCostAt`, `CourseRespawn`...); the raiders' (`world.Raiders`, `RaiderAt`...) are the world's
  (`World.Raiders.cs`), and the dragon's are `WorldDragon` extensions (`world.Dragon()`, `DragonFlights()`,
  `CaughtByBreath`...).
- `Items.cs` reads `rules/items.json`, things to carry (glowing balls, a
  bullseye lantern, a spyglass, sending stones, a Dancing Lights mote): their
  light in SRD feet, their use, and when one breaks (`ItemDef.BreaksAt`).
  `Rules.CheckItems.cs` checks them with the same messages as the sandbox,
  which carries the table through mods but has no items on its board. Not a
  port: like `PropState`, it is the rules side of Unity physics.
- **Things from data** (`WorldThings.cs`, `docs/WORLD_STREAMING.md`): the
  props and items of `world/things.json`, per chunk, each with a stable id
  (`ThingId`: chunk + index in the chunk's list, never a runtime counter),
  checked against the rules, with a `Fingerprint` for the netcode checksum.
  `EffectCommand.Thing` names the prop an effect came from by that id. Not
  a port: the sandbox has no props on its board.
- `PropState.cs` is the rules side of a physics prop (hit points, burning,
  levitation, whether it floats), counted in ticks. It is the one file here
  that is *not* a port: the sandbox has no physics.
- **Chunk terrains** (`docs/WORLD_STREAMING.md`, part 1), the maths the
  view needs to draw the cells on 9×9 chunk `Terrain`s, kept here so it is
  tested without Unity. Like `PropState`, not a port (the sandbox has no
  terrain). `TerrainGrid.cs` is the layout: chunk corners, 257 or 65
  heightmaps (4 or 1 samples per cell), grid cell ↔ world cell ↔ chunk,
  sample and alphamap texel, and world point → cell (`TerrainGrid.Valley()`
  is the valley's). `CellHeightfield.cs` turns cells into each sample's
  offset from the baked ground: a cell's `(elevation + Height) ×
  stepHeight`, the mean of the cells touching a sample on a cell border (so
  banks slope), the highest wall for a border touching a raised wall (walls
  stand full height over their whole cell), and on a 257 edge facing a 65
  chunk the in-between samples interpolated so seams match exactly. It keeps
  a target and an eased current per chunk; `Update(world, changedCells)`
  gives the dirty sample rectangles (neighbour chunks included) and
  `Advance(dt)` the ones that moved, for `SetHeightsDelayLOD`. `CellPaint.cs`
  maps a cell's terrain, cover and scorch to weights of the valley's
  terrain layers (by name) for its 4×4 or 1×1 texel block, batched as one
  rectangle per chunk. Each texel blends the cells around a point nudged by
  smooth noise, and the fade into the base slides with broader noise, so a
  scorch or the bare pad has a soft, wobbly edge that ignores cell borders
  (a cell still only affects its 3×3 neighbourhood). Arrays are Unity's
  order: `[z, x]` (and `[z, x, layer]`).
- `ValueNoise.cs` (smooth, seeded, repeatable noise) and `CellContour.cs`
  (a rounded, wobbly outline around a patch of cells as a triangle mesh,
  by marching triangles over the cells' blended values; a per-cell wobble
  factor holds the edge still where it must meet a bank) are view maths
  kept here so they are tested without Unity. Not ports.
- `World.Terraform.cs` is earth shaping: a spell with `"effect":
  "terraform"` raises or digs its cells (`Cell.Height`, steps on top of
  the terrain's elevation). Water flow reads elevation plus height, raised
  ground spills its water without losing any, and a cell raised to
  `sim.height.blockAt` counts as blocking (`IsRaisedWall`). `CellHash`
  writes the height only when it isn't 0, so older goldens still hold.
- **Live mods** (`docs/LIVE_LAB.md`), the sandbox's patch format:
  `ModPatch.Parse` reads one, `rules.WithMods(mods)` applies them in order
  and checks the result (`Rules.Mods.cs`, `Rules.Check.cs`; same merge and
  same messages as `sandbox/src/rules.ts`), and `world.ApplyRules(rules)`
  switches a running world over between ticks, keeping its cells.
  `rules.Fingerprint` is a stable hash of the rules in force, for the
  netcode checksum next to `world.CellHash()`. A late joiner rebuilds the
  rules as `baseRules.WithMods(roomMods)`. Examples are in `rules/mods/`.
- **Switching rules in a running game** (`docs/LIVE_LAB.md`): `RuleSet.cs`
  is the rules in force as a value (base rules, the ordered switched-on
  mods as id + JSON text, the effective rules), so every switch builds and
  checks a new one and a refused switch leaves the old one untouched.
  `RuleSet.BaseOf` folds a scene's tuning into the base as a mod.
  `TickBatch.cs` is one tick's lockstep inputs: a rule switch, casts and
  props' effects (applied in that order, then a step); `RunOn` is the one
  place they are applied, live or replayed, and `Timeline` rebuilds the
  batches from a host's history (casts, rule switches, effects) for a late
  joiner.
  `ModCatalog.cs` lists the shipped mods and the player's own with titles and
  ideas; `ModMove.cs` moves a player's mods out of an install (`docs/MODDING.md`).

It began as a line-by-line port of the TypeScript sandbox (`sandbox/src/`),
which is now frozen on its own copy of the rules (J-042). The "golden" tests
in `Chemistry/Tests/` pin its results; they move only on purpose. CI builds and tests it outside Unity (`core/`).

### 3. View (`Scripts/`)
| Area | Files |
|---|---|
| The grid's view | `ChemGrid.cs` (ticks the world, map legend, coordinates, log), `ChemGrid.Rules.cs` (the rules in force; puts a switch in force between ticks and raises `RulesChanged`), `ChemGrid.Visuals.cs` (per-cell redraw: dressing, blocker, water, covers), `ChemGrid.Effects.cs` (fire, gas, charge; flames jittered by a cell hash so a burning front isn't a row), `ChemGrid.Shaping.cs` (earth shaping: reshaped ground eases to its new height with a puff of dust, carrying what stands on it), `CellDressing.cs` (what stands on a cell: brambles, a charred stump, rubble, a stone block; seeded per cell so nothing repeats), `CellDressing.Built.cs` (a bridge's plank deck on two beams, a riveted iron or bronze plate shifted and turned off the grid, a raised wall's grey crags), `CellBlockers.cs` (pooled invisible boxes on blocking cells: trees, brambles, stone, raised walls), `CellWaterMesh.cs` (one surface over the wet cells, and one for ice with a collider; never above the land around it), `CellSlickMesh.cs` (oil and grease as one glossy film, level over a pit's lip and shed on steep ground), `ContourSurface.cs` (the mesh both draw: a `CellContour` outline with heights, vertex colours fading the edge, world UVs), `MaterialCache.cs`, `FireLightPool.cs` |
| The ground | The valley's 9×9 chunk terrains are the ground for every cell, the old yard included. `ValleyGround.cs` keeps runtime copies of the chunks the cells reach and draws the cells on them: heights from `CellHeightfield` (baked base plus each cell's offset, eased) and paint from `CellPaint` (one texel block per cell, detail grass cleared off bare ground). `ValleyChemistry.cs` routes cell changes to it and does the rest on the terrain: burnt trees (the yard's trees are terrain trees too), scorched grass, the cabin burning down, the lake (pits under the lake's surface) |
| The wizard | `PlayerControls.cs` (input bindings), `SpellCaster.cs` (aim and cast the selected spell), `SpellRadialHud.cs` (the spell radial, a pad's F2 layout only: hold LB, element then spell; Tab opens the spell list, `SpellListMenu.cs`; the model is `Chemistry/SpellRadial.cs`), `CastPose.cs` and `CastGestures.cs` (the casting gestures: a meteor pulled down, a fireball thrown, earth raised or pressed, a shove, a thrust, a reach; IK keys over time, a held wind-up while charging, the spell released at the gesture's release), `SurfaceEffects.cs` (skid on ice, wade in water, climb one step), `Knockback.cs` (shoved by blasts), `Shapeshift.cs` (+ `.Body`, `.Draw`: the spell, an animal's shape with its speeds and size, drawn on every machine with `CreatureDrawer`, the form synced by `NetWizard`), `CameraZoom.cs`, `WizardRig.cs` (names of the Starter Assets parts) |
| The Dragon | `DragonView.cs` (its model, flight, sounds), `Plans/DragonFlight.cs` (the pose, a sum on the core's flight), `DragonBreath.cs` (the wall of fire and the stream from the mouth, GPU), `DragonShadow.cs`; `SkyLight` and `CloudSky` darken with it; `ChemGrid.ChunkFreshened` tells the view a chunk is back |
| Physics props | `ThingSpawner.cs` (spawns the props and items of `world/things.json` per chunk from one prefab per kind, at rest on their cells; online the host spawns them as NetworkObjects and clients adopt them by stable id; `SpawnChunk` / `UnloadChunk`), `PhysicsProp.cs` (a crate, barrel or boulder: reads its cell, floats, burns, explodes; online a client's copy is a puppet of the host's), `Forces.cs` (radial and line shoves, optionally only what this machine owns), `SpellForces.cs` (Thunderwave, Gust of Wind, Levitate; solo when a cast lands, online when its tick batch runs), `ChemEffects.cs` (the one door from physics into the chemistry: applied solo, stamped by the host online) |
| Things to carry | `Carryable.cs` (an item from `rules/items.json`; a `PhysicsProp` on the ground, kinematic in hand; adds the behaviours its row asks for), `ItemHolder.cs` (the wizard's hand: pick up, drop, throw, use, the hint by the crosshair; online every wizard has one, and pick-up and letting go are granted by the host), `ItemUse.cs` (base of the behaviours), `ItemLight.cs`, `Fragile.cs` (smash and spill through `ChemEffects`), `Spyglass.cs`, `SendingStone.cs` with `PingMarker.cs`, `DancingLights.cs`, `Aiming.cs` (the crosshair ray, shared with `SpellCaster`), `MageHand.cs` (the spell: fetches a light item from 30 ft into the hand, or sets the held one down there, through `ItemHolder.PickUpFromAfar` and `SetDownAt`; online the host grants up to `NetItem`'s `MaxGrantReach`) |
| The show of a spell | `SpellVisuals.cs` (one show per effect family, built from `rules/looks.json`; the spell's `look` picks it from the rules in force), `SpellProjectile.cs` |
| HUD | `EventLog.cs` (help, the spell chip, "what happened" log), `PauseMenu.cs` (Esc / Start: Resume, Play together, Mods, Credits, Quit; other code adds sections with `PauseMenu.AddSection` and sub-pages with `AddPage`; buttons drawn with `PauseMenu.Button` get controller focus through `MenuNavigator`, `MenuControls` and `MenuActivator`), `ModsPanel.cs` (the menu's Mods page; M opens it), `CodePicker.cs` (join code by controller) |
| Live rules | `RuleSwitcher.cs` (decides what to switch to and sends it: queued solo, stamped by the host online, asked of the host by a client), `RulesWatcher.cs` (Editor and dev builds: reloads saved `rules/` files, debounced, on the main thread). `ChemGrid` adds both at runtime, so scenes need no rebuild |
| Demos and probes | `DemoDirector.cs`, `WizardPuppet.cs`, `Showcase.cs`, `FlythroughCamera.cs`, `FpsProbe.cs` (the player build's `-fps-probe`); the Play-mode probe scenarios are in `Probes/` (`Prototype.Probes`, `docs/FAST_LOOP.md`) |
| Sound | `GameSounds.cs` (which clip a spell makes when cast and where it lands, a break or a blast; one-shot and looping 3D sources), `ProceduralSounds.cs` (the clips, made in code: no recordings yet). Fires crackle from the `FireLightPool` lights |
| Small shared helpers | `UrpMaterials.cs`, `Primitives.cs`, `ProceduralTextures.cs`, `ScrollingTexture.cs`, `Flicker.cs` |

**Earth shaping.** One step of `Cell.Height` is `ChemGrid.stepHeight`
(0.5 m, the same step a pit is deep), so the ground, the water surface
(ground plus depth) and the water flow all use one scale: a heap is 0.5 m,
Move Earth's hill 1 m, an Earthen Trench 1 m deep, and a Wall of Stone
(height 3, `sim.height.blockAt`) a 1.5 m block of rock with crags on top and
an invisible blocker to 2.7 m, so it can't be jumped. The terrain is the
ground: `CellHeightfield` moves its samples at `stepHeight` per
`shapeSeconds` (1 m/s), and the cell's dressing, blocker and anything
standing on it ride along. The wizard steps up one step
(`SurfaceEffects.climbStep`, 0.55 m) and jumps out of a trench. Props and
the wizard stand on the terrain colliders everywhere, so pits, the pond and
trenches are real hollows. `ChemGrid.GroundTop` (valley base + offset),
`SurfaceY` (+ what stands on the cell) and `WaterSurfaceY` (+ water depth;
the lake level for lake cells) are the one height function. Height is cell
state, hashed in `CellHash`, so online it arrives through lockstep like
everything else.

### 4. Networking (`Scripts/Net/`, the `Prototype.Net` assembly, and the layers' `Online/` folders)
`NetChem.cs` is **lockstep**: the host owns the clock and broadcasts, every
tick, the casts due on that tick (with the caster's position), the effects
its physics props had on cells (`EffectIntent`: a barrel's blast, a
lantern's spill, a burning crate's fire) and, when the rules change, the
new mod list (`RuleChangeMsg`). Every machine runs them as a `TickBatch` on
its own `Chem.World`, so all worlds stay identical without sending any
cells. A checksum every 30 ticks (cell hash and rules fingerprint) catches
a desync and says whether the rules differ. A late joiner gets the casts,
rule switches and effects and replays them. Commands sent just before
their tick's batch (defense, combos, strikes, the dragon, room commands)
each repeat one shape: pending on the host, stamped, held for the batch,
kept for joiners. `CommandChannel.cs` is that shape as one small class
(`Request`, `Stamp`, `Receive`/`Deliver`, `HistoryForJoiner`/`Replay`,
`ForgetBefore`, a compaction hook); defense, combo input and room
commands are on it so far, and `NetChem` keeps the RPCs, which Netcode
generates on its own methods. When a live batch's casts run, their shoves run too: the host moves the
props, each player their own
wizard. `NetWizard.cs` switches a spawned wizard on for its owner and
passes a shove worked out elsewhere (a barrel blast on the host) to it.

**Physics props and items are host-authoritative** (D4): each is a
`NetworkObject` spawned by the host's `ThingSpawner` from
`world/things.json`, with a server-authority `NetworkTransform`. `NetProp.cs`
carries the thing's stable id (`Chem.ThingId`, set before it spawns, so late
joiners get it too), makes a client's copy a kinematic puppet and replicates
only what the eye needs (burning, levitating, hit points); a broken prop is
despawned and destroyed everywhere. Effects (`EffectIntent`) name the prop
by that id, and the checksum includes the things file's fingerprint. `NetItem.cs` keeps who holds an item (the holder
wizard's object id; the host grants pick-ups and flies throws), whether its
light is uncovered, the Dancing Lights mote's position (from the holder),
and carries a sending stone's message to the machine of whoever holds the
other stone. `NetCourt.cs` keeps the ball court's score: the host's physics
decides goals (`BallCourt`) and every scoreboard shows the host's count.
Measured numbers are in `docs/MULTIPLAYER.md` §7. `NetSession.cs` is playing together:
the Play together section of the Esc menu (Relay join codes; the probes host
and join by address) and a one-line status with the join code while online. `NetCommandLine.cs`
lets a player build host (`-host-online`) or join (`-join-code CODE`) from the
command line and logs a `NET STATUS` line every 10 s, for two-machine tests. `NetDemo.cs` and
`NetDemoDirector.cs` run the 4-player scripted demo. Background:
`docs/MULTIPLAYER.md`.

### 5. Editor tooling (`Scripts/Editor/`)
Scenes are **generated by code**, never edited by hand:
`ChemYardBuilder.cs` (Prototype > Build Chemistry Yard) lays out the yard,
the wizard, the camera, lighting, networking and the spell visuals, and
calls `ValleyBuilder.cs` for the terrain, lake, sky, cabin and the
chemistry map around the yard. `PropBuilder.cs` and `ItemBuilder.cs` build
one prefab per prop and item kind (`Generated/Things/`, registered as network
prefabs through `Generated/ThingNetworkPrefabs.asset`); where they stand is
data (`world/things.json`), spawned at runtime by `ThingSpawner`, so nothing
is placed in the scene. `ValleyShape.cs` is the valley's shape as functions of a point;
the scene holds no ground: `MapTerrains` makes the chunk terrains as the scene
starts (`TerrainGrid.Valley()`: 257 heightmaps on the 3×3 chunks around the play
area, 65 elsewhere) from the map's `ground/` through `GroundBuilder`, with a
template `TerrainData` for the prototypes and the `TerrainRock` material that the
yard build makes; the builders stand things on the same chunks, built for the
build's length (`EditorGround`). Full-detail and coarse chunks are separate
terrain groups, since Unity only stitches LOD between neighbours of one resolution. `EditorAssets.cs` has the shared helpers and the Asset
Store pack paths. `DemoRecorder.cs` records clips, `PrototypeBuild.cs`
makes macOS/Windows builds, `AssetPacks/` restores the Asset Store packs.

## Design patterns, and where they are

| Pattern | In plain words | Where |
|---|---|---|
| **Pure core + view** | The rules engine knows nothing about graphics; the view only reads its state and draws it | `Chemistry/` vs. `ChemGrid*`, `ValleyChemistry` |
| **Rules as data + interpreter** | Behaviour is a table in JSON; one small engine reads the table | `rules/reactions.json` + `World.React.cs` |
| **Command / intent** | A cast is a small message, `(spell, x, y, direction)`, not a change to the world. Solo it is applied when the projectile lands; online it is queued, stamped with a tick and applied everywhere at once. A rule switch travels the same way | `SpellCaster.Cast`, `NetChem.CastIntent`, `TickBatch` |
| **One known instance** | The grid in play registers itself when it wakes and lets go when destroyed, so the view reaches it without searching the scene; most callers see only its world, rules and effect door | `ChemGrid.Current` (`ChemGrid.Current.cs`). Editor code and EditMode tests, where no Awake runs, still find a grid in an opened scene |
| **Registry** | A type keeps its live instances (joined in Awake, left in OnDestroy) so the view and the probes ask it, never the scene; what it hands out is what a scene search would. Where callers ask what's near a place it's keyed by chunk (J-086) | `Registry.cs`: `ValleyFauna.InPlay`, `ThingSpawner.InPlay`, `PhysicsProp.All` / `PhysicsProp.Near`, `SpellCaster.All`, `Carryable.All`, ... (`RegistryTests`); `Seat.All` keeps its own list |
| **Immutable value + observer** | The rules in force are a value replaced whole at a tick boundary; props and items listen for `ChemGrid.RulesChanged` and re-read their rows | `RuleSet`, `ChemGrid.Rules.cs`, `PhysicsProp.ReadRules` |
| **Lockstep simulation** | Share the inputs, not the results; a deterministic world does the rest | `NetChem.cs`, seeded RNG in `World` |
| **Dirty checking** | Each cell keeps a fingerprint of what's drawn and is only redrawn when it changes | `ChemGrid.View`, `ChemGrid.Key` |
| **Object pool** | A fixed set of lights moved to the biggest fires, never created per fire; blocker boxes handed back and reused | `FireLightPool.cs`, `CellBlockers.cs` (and the aim markers in `SpellCaster`) |
| **Cache / flyweight** | One material per name, shared by every cell's dressing; per-cell shades go through property blocks | `MaterialCache.cs`, `CellDressing.Paint` |
| **Data assets** | How a spell *looks* is an editable asset, separate from what it *does* | `SpellVisuals.cs` (ScriptableObject) |
| **Builders** | Code that generates scenes and assets, so a rebuild always gives the same result | `ChemYardBuilder`, `ValleyBuilder` |
| **Fallbacks (strategy-ish)** | Each effect has a prefab version and a plain-cube version, chosen by whether the pack is present | `ChemGrid.Effects.cs`: `RenderFire`/`FallbackFire`, `RenderGas`/`FallbackGas`, `RenderCharge` |
| **Ground effects** | Cells change how the wizard moves, read from the world each frame, without editing the Starter Assets controller | `SurfaceEffects.cs` (slide, wade) |
| **Adapter by name** | Starter Assets scripts are reached by name and reflection, so our code compiles even before the packs are restored | `WizardRig.cs`, `WizardPuppet.cs`, `SurfaceEffects.cs` |

## Dependency rules

Who may use whom. Breaking one of these is a design bug even if it compiles.

1. **`Chemistry/` uses nothing but .NET and Newtonsoft.Json.** No
   `UnityEngine`, no mutable statics, all randomness from the world's
   seeded generator, no culture-dependent string calls. The Chemistry
   `.asmdef` sets `noEngineReferences`, so the compiler enforces the first.
2. **The view (`Scripts/`) may read and command the core**, never the
   other way round. The core reports back only through its state and its
   log.
3. **Networking may use the view** (`NetChem` drives `ChemGrid`,
   `NetWizard` switches on `SpellCaster`). The view knows networking only
   as a door it hands a request to when online. The grid's peers are one
   port, `IPeers` (`Peers.Of(grid)`: solo, host or client, this peer's
   names, caught up, the intents to send), whose adapters are `SoloPeers`
   and `NetChem`: `SpellCaster`, `RuleSwitcher`, `ItemHolder`,
   `ChemEffects`, `DefenseField`, `WizardStrike` and the `ChemGrid` partials
   ask it, never `NetChem`, and so do `OnlineReset`'s doors (the dragon and
   the reset) and the things' network halves. Those halves are the game's,
   in their layers' `Online/` folders (the network part of their prefabs): `PhysicsProp`
   and `Carryable` (and the item behaviours) hand theirs to `NetProp` /
   `NetItem`, `Knockback` and the wizard's parts to `NetWizard`, `BallCourt`
   to `NetCourt`. Solo none of them is used. The session itself (`NetChem`,
   `NgoLockstepTransport`, `NetSession`, `NetCommandLine`, `NetTag`,
   `NetDemo`, `ResetCountdown`) is `Scripts/Net/`, the `Prototype.Net`
   assembly, which the game doesn't reference: a view-to-Net reference is
   a compile error.
4. **Editor code may use everything; nothing may use editor code.**
5. **Asset Store packs are optional.** Runtime code reaches them by name
   or through prefab references set by a builder, and every missing
   prefab has a fallback. Never edit pack folders (`Starter Assets`,
   `UnityTechnologies`, `TerrainSampleAssets`, `TerrainDemoScene_URP`) or
   `Generated/`.

### Which project or folder may reference which

The same rules as a table, with the .NET projects under `core/`. A reference that isn't here is a new direction: say
why in an ADR first. A table lags the code, so the `.asmdef` and `.csproj` files are the truth.

| Project or folder | May reference | Never |
|---|---|---|
| `Chem.Land` (the package's `Runtime/Land/`, asmdef `Chem.Land`, `noEngineReferences`; hills, ChunkGen, world plans, themes, biomes, map files, `GeneratedMap`; `docs/design/chem-land-split.md`) | .NET, Newtonsoft.Json | `Chemistry/` (no `World`, `Cell` or `Rules`), `UnityEngine`, `Scripts/`, anything under `core/`, `Prototype.Analyzers` (the package travels without our `Assets/`; `dotnet build core` analyzes it) |
| `Chemistry/` (the package's `Runtime/` but `Land/`, `Play/` and `Golf/`, asmdef `Chemistry`, `noEngineReferences`; sees `Chem.Land`'s internals) | `Chem.Land`, .NET, Newtonsoft.Json | `Chem.Play`, `Chem.Play.Golf` (it calls the modes through `WorldMode`), `UnityEngine`, `Scripts/`, `Chemistry/Mcp/`, anything under `core/`, `Prototype.Analyzers` (the package travels without our `Assets/`; `dotnet build core` analyzes it) |
| `Chem.Play` (the package's `Runtime/Play/`, asmdef `Chem.Play`, `noEngineReferences`; the defense field, the Hold, the course; sees the core's and the land's internals) | `Chemistry/`, `Chem.Land`, .NET, Newtonsoft.Json | `UnityEngine`, `Scripts/`, `Chemistry/Mcp/`, anything under `core/`, `Prototype.Analyzers` (the package travels without our `Assets/`; `dotnet build core` analyzes it) |
| `Chem.Play.Golf` (the package's `Runtime/Golf/`, asmdef `Chem.Play.Golf`, `noEngineReferences`; spell golf, a mini-game, D22; the core's public members only) | `Chemistry/`, `Chem.Land`, .NET, Newtonsoft.Json | `Chem.Play`, `UnityEngine`, `Scripts/`, `Chemistry/Mcp/`, anything under `core/`, `Prototype.Analyzers` (the package travels without our `Assets/`; `dotnet build core` analyzes it) |
| `Chemistry/Mcp/` (`unity/Assets/Prototype/Chemistry/Mcp/`, asmdef `Chemistry.Mcp`, `noEngineReferences`; sees the core's and the land's internals) | `Chemistry/`, `Chem.Land`, .NET, Newtonsoft.Json | `UnityEngine`, `Scripts/`, anything under `core/` |
| `Scripts/Shell/Playtest/Logic/` (compiled into `Game.Core` too) | `Chemistry/`, .NET | `UnityEngine`, the rest of `Scripts/` |
| `Scripts/Plans/` (the view's plans: budgets, tables, menu logic, mesh arrays with no `Mesh`; asmdef `Prototype.Plans`, in player builds; `docs/design/architecture-review.md` step 6) | `Chemistry/`, `Chem.Land`, `UnityEngine`'s maths only (`Vector2`/`3`, `Mathf`, `Color`, `Debug.Log`: what `core/UnityMath` stands in for) | `Scripts/` (no game type), MonoBehaviours, scenes and assets |
| `Scripts/Plans/Tests/` (asmdef `Prototype.Plans.Tests`, Editor only) | `Scripts/Plans/`, `Chemistry/`, `Chem.Land`, NUnit | `Scripts/`, anything under `core/` (`core/Prototype.Plans.Tests` compiles it too) |
| `ThirdParty/Punchy` (asmdef `Prototype.Punchy`) | `Scripts/Plans/`, `Chemistry/`, Unity | any game layer |
| `Scripts/<Layer>/` (the view, one asmdef per layer, bottom up; `docs/design/architecture-review.md` step 10): `Kit/` (`Prototype.Kit`: materials, meshes, sounds, HUD drawing, input, the menu frame, `Registry`, the event log, leaf fx), `World/` (`ChemGrid`, cells, dressing, effects, peers, props, things, the faces the layers above fill in), `Land/` (terrain, far ring, ocean, water, sky, weather), `Village/` (valley chemistry, houses, rows, trees), `Player/` (the wizard, casting, spells, items, the HUD host), `Fauna/` (the animals and folk), `Modes/` (the Hold, defense, dragon, golf, courts, progress), `Chat/` (Claude, the rules MCP, speech), `Shell/` (menus, perf stages with `Perf/`, the playtest bot with `Playtest/`, showcases, updates). A thing's network half is in its layer's `Online/` | the layers below it (`Player` not `Village`), Punchy, `Scripts/Plans/`, `Chemistry/`, Unity, Netcode, the packs by name (rule 5) | a layer above it, `Scripts/Net/` (the peers only through `IPeers`), editor code; the core never references it back |
| `Scripts/Net/` (the session: asmdef `Prototype.Net`, in player builds) | the game's layers, `Scripts/Plans/`, `Chemistry/`, Netcode, the transport and services | nothing in the game references it; the Editor tools, the probes and the tests may |
| `Scripts/Editor/` (with `Shell/Perf/Editor/` and `Punchy/Terrain/Editor/`: asmdef `Prototype.Game.Editor`, Editor only) | everything but the probes | nothing references it but its tests and the probes' CLI |
| `Scripts/Editor/Tests/`, `Scripts/Shell/Playtest/Editor/` (asmdef `Prototype.Game.Tests`, Editor only; sees `Prototype.Game.Editor`'s internals) | everything but the probes, NUnit | nothing references it |
| `Scripts/Probes/` (the Play-mode probe scenarios: asmdef `Prototype.Probes`, in player builds too) | the game's layers, `Scripts/Net/`, `Chemistry/`, Unity | the game never references it back |
| `Scripts/Probes/Editor/` (the probe CLI: asmdef `Prototype.Probes.Editor`, Editor only; sees `Prototype.Game.Editor`'s internals) and `Probes/Editor/Tests/` (`Prototype.Probes.Tests`) | everything | nothing references them |
| `Chemistry/Tests/` (`unity/Assets/Prototype/Chemistry/Tests/`, asmdef `Chemistry.Tests`, Editor only) | `Chemistry/`, `Chem.Land`, `Chem.Play`, `Chem.Play.Golf`, `Chemistry/Mcp/`, NUnit | `Scripts/`, anything under `core/` (Unity compiles it too) |
| `core/Chem.Land` | links `Runtime/Land/*.cs` (netstandard2.1) | any other `core/` project |
| `core/Game.Core` | links `Chemistry/*.cs` (not `Land/` or `Play/`), `Chemistry/Mcp/`, `Scripts/Shell/Playtest/Logic/`; references `Chem.Land` | any other `core/` project |
| `core/Chem.Play` | links `Runtime/Play/*.cs` (the game modes, step 9); references `Game.Core` | any other `core/` project |
| `core/Chem.Play.Golf` | links `Runtime/Golf/*.cs` (golf, D22); references `Game.Core` | any other `core/` project |
| `core/Chem.Lockstep.Kit` | links `Chemistry/Tests/LockstepKit.cs` (the late-join harness, a library); references `Chem.Shared.Tests` | the tools |
| `core/Rules.Mcp`, `Playtest.Runner`, `Playtest.Text`, `Hold.Runner` | `Game.Core` (`Playtest.Text` and `Hold.Runner` also `Chem.Play`: their worlds play the modes; `Playtest.Text` and `Rules.Mcp` also `Chem.Play.Golf`: their rooms place a ball and a cup) | each other, any test project |
| `core/Chat.Bench` | `Game.Core`, `Rules.Mcp` (it drives the server) | the other tools, any test project |
| `core/Chem.<Module>.Tests` (each links its module's files of `Chemistry/Tests/`, listed in `core/Chem.Tests.props`; `Chem.Playtest.Tests` links `Scripts/Shell/Playtest/Editor/*Tests.cs`) | `Game.Core` (through `Chem.Shared.Tests`), the module test projects below it for helpers (`docs/TESTING_LAYERS.md`) | the tools |
| `core/Chem.Land.Tests` (the land's own tests) | `Chem.Land` alone | `Game.Core`, `Chem.Shared.Tests`, any other test project |
| `core/Prototype.Plans` | links `Scripts/Plans/*.cs` and `core/UnityMath/` (a dotnet-only stand-in for the few `UnityEngine` types the plans use); references `Game.Core` | any other `core/` project |
| `core/Prototype.Plans.Tests` (links `Scripts/Plans/Tests/*.cs`) | `Prototype.Plans` alone | `Chem.Shared.Tests`, any other test project |
| `core/Chem.LandWorld.Tests` (the land on a World: the `*WorldTests.cs` halves) | `Chem.Land.Tests`, `Chem.Shared.Tests` | the tools |
| `core/<Tool>.Tests` (`Rules.Mcp.Tests`, `Playtest.Runner.Tests`, `Chat.Bench.Tests`, `Hold.Runner.Tests`) | its tool, `Chem.Shared.Tests` or `Chem.Sim.Tests` for the Chemistry tests' internal helpers (`core/TestFriends.cs`) | the other tools |

## Conventions

- **Naming:** types and methods `PascalCase`; fields `camelCase`
  (Unity's inspector style); constants `PascalCase`. One MonoBehaviour per
  file, named like the file (Unity requires it). A big component may be
  split into `partial` files by responsibility (`ChemGrid.*.cs`).
- **Comments** at the top of every file say what it is for, in plain
  English.
- **Small methods.** The analyzers warn above cognitive complexity 15;
  split into well-named helpers rather than suppressing.
- **Analyzer warnings are the bar.** `docs/QUALITY.md` explains them;
  `unity/Assets/Default.globalconfig` lists every rule switched off, each
  with its reason.
- **Rebuild, don't hand-edit, generated scenes.** Change the builder and
  re-run its menu item.

### Where new things go

| You want to add... | Do this |
|---|---|
| A **material or terrain** | Add it to `rules/materials.json` (and reactions to `rules/reactions.json`). To draw it, give it layer weights in `CellPaint` (or it reads as bare earth), its colour and height in `CellDressing.TerrainLook` (and parts in `CellDressing` if something stands on it), and a map character to `ChemGrid.Legend` if maps should use it |
| A **species or body part** | A row in `rules/fauna.json` or `rules/parts.json` (`rules/README.md`, "Creatures"): no code, no asset, no scene rebuild; give it a `spawn` to bring it out in the wilds. A new row needs no id in `RuleIds.cs` |
| A **spell** | Add it to `rules/spells.json`. Add its id to `SpellIds` in `RuleIds.cs`, a `look` naming its effect family and colour in its spells.json entry (`rules/README.md`, "Looks"), and a `group` in its spells.json entry: the spell radial's element it sits under (`rules/groups.json`; every spell in the rules is in the radial). A spell that moves its caster runs only on the caster's machine, from `SpellForces` (see `MistyStep.cs`) |
| A **new kind of cell effect** (e.g. a new gas) | Data first; then a `Render...` method in `ChemGrid.Effects.cs` with a prefab and a cube fallback, called from `ChemGrid.RenderCell`, and its state added to `ChemGrid.Key` |
| A **chemistry behaviour** that data can't express | Change `Chemistry/`, with a C# golden test (the TS sandbox is frozen: don't port it) |
| A **physics prop** | Its numbers in `rules/entities.json`, a shape in `PropBuilder` (Editor), which builds its prefab and makes it networked (`NetProp`), and where it stands in `world/things.json` (append to a chunk's list so ids don't shift). Anything it does to cells goes through `ChemEffects.Request` as an `EffectCommand`, never straight to the world: solo it applies at once; online the host stamps it into the next `NetChem` tick batch (D4 in `DECISIONS.md`) and every machine applies it at that tick. A new kind of effect goes in `Chem.EffectKind` and `World.ApplyEffect`. Then rebuild the yard (Prototype > Build Chemistry Yard) so its prefab is built and registered |
| A **thing to carry** | Its row in `rules/items.json` (light, use, breaks; checked in both `Rules.CheckItems.cs` and `validateRules`). Its id in `ItemIds`, a shape in `ItemBuilder` (Editor), and a spot in `world/things.json` (a pair shares a `link`). A new `use` needs an `ItemUse` behaviour, added in `Carryable.AddBehaviours`, and the use name in both checkers. If what it does should show on other screens, give `NetItem` the state or message (as for the light, the mote and sending stones); a use only its holder sees (the spyglass) needs nothing |
| A **defense-field raider** | Its row in `rules/entities.json` with a `raider` object (pace, `weak`, `resist`; checked in `Rules.Check.cs`) and its id in `sim.json`'s `defense.kinds`. Raiders are core entities (`RaiderSystem.cs`; the defense field's waves are `Play/DefenseSystem.cs`, Chem.Play), so nothing about them is networked but the start command. Its id in `RaiderIds`, and the Punchy species it's drawn as in `DefenseFieldBuilder` (`kinds`, `species`, `sizes`) |
| A **mini-game** (bowling, frisbee) | Its own core folder and assembly beside golf's (`Runtime/Golf/`, `Chem.Play.Golf`): a `WorldMode` with its state in its slot, its balls and pins as `Body`s, its tests in `core/Chem.Play.<Game>.Tests` with the lockstep kit, installed in `ChemGrid.WithModes` and `Desk.Fresh`, drawn from its own view folder. Nothing in `Runtime/*.cs` changes. The recipe is `docs/design/minigames.md` (D22) |
| A **toy for the game house** (a frisbee, a bowling ball) | An item as above, its row lying on the rack's cells in each map's things (`docs/design/game-house.md`): no new code |
| **Scenery** | In a builder (`ValleyBuilder`), never placed by hand |

## Known debt

What this clean-up left alone, roughly in order of value.

- **Cognitive complexity in `Chemistry/`** (4 methods, up to 69 in
  `World.React.cs`). They were ported from the TS sandbox line by line;
  with the sandbox frozen they can be split on their own, with the goldens
  as the safety net. Then drop `S3776` from `WarningsNotAsErrors` in
  `core/Directory.Build.props`.
- **Rules 2 and 4 are still kept by review.** The view (its layer assemblies, `Prototype.Kit` to `Prototype.Shell`)
  and the session (`Prototype.Net`) are apart, so rule 3's direction is the
  compiler's; the view and the core's commands, and editor code, share no
  such wall yet.
- **The two demo directors** (`DemoDirector`, `NetDemoDirector`) script
  similar tours in two formats (a coroutine and a step table).
- **The valley builders keep their layout in static fields**
  (`ValleyShape.Plan`, `EditorGround`'s chunks). Fine for one-shot editor tools, but a small "valley
  plan" object would make their steps independent.
- **Starter Assets via reflection** (`WizardRig`) breaks silently if the
  pack renames a field. A tiny interface asmdef next to the pack would
  make it compile-checked, at the cost of touching pack files.
