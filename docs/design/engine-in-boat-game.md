# The chemistry engine in the boat game (plan, 2026-11-29)

Andrew, 2026-11-29: "Rolls or source of randomness should be a port. We can have a random dice adapter. We could
have a deterministic adapter. We could have a deck based adapter. Don't get wrapped around the axel on 'no dice'.
Let's focus on getting the portable engine into the boat game. And then making sure we can have the chemistry valley
island as an island. And have the props and stuff we build compose into the boat game."

A plan, read only: nothing was built, and nothing was written in the boat repo or in Punchy.

- **This repo:** `dev` at 3e270206. Core files are in `packages/com.anweather.chemistry-core/Runtime/` and are
  cited by file name only.
- **The boat game** (`anweather/boatgame`), read through git only:
  - `origin/u1-sailing-test` (3dea90a1) is the main line;
  - `origin/integrate/core-waiting-2026-11-29` (7e380bab) carries D38 to D40. They are not on the main line yet:
    its ADR folder stops at 0037.
  - Boat paths are given as `boat:<path>` and were read on the integrate branch.
- **Punchy** (Zachary Franklin's game, Skeleman/Punchy), read through git only, as of `origin/chemistry-spells`
  8def43e0 (2026-11-13). The PC confirms that this is the newest Punchy chemistry work; the only later commit,
  `chemistry-twomachine` 4e9030ea, adds a 41-line test script and was never pushed.
- Boat and our ADR numbers clash (boat D19 is "wave master", ours is lockstep), so every number below is marked
  "boat" or "ours".
- Anything not read in code is marked **inferred**.

## 0. The precedent: Punchy already runs our core

Our core has run inside another Unity game since 2026-11-12. Punchy's bridge
(`Assets/Game/Scripts/ChemistryBridge/`, about 4,300 lines in 11 files, and its README) is the closest thing we have
to this plan. Each branch builds on the one before:

| Branch | What it adds |
|---|---|
| `chemistry-lockstep` dcbfaa7d | 78 files changed against main |
| `chemistry-open-world` 9fd5229c | 80 files |
| `chemistry-fill-jobs` 5e00ecce | 82 files |
| `chemistry-spells` 8def43e0 | 86 files, +9,760 lines |

These are steps D19 step 3 and D20 of our ADRs (`docs/design/core-package/multiplayer-ports.md:235-271`,
`docs/adr/0020-the-open-world.md`).

**Carried over as-is:**
- **The package.** Punchy's `Packages/manifest.json` takes `com.anweather.chemistry-core` by a `file:` path into a
  checkout (`C:/Users/Andrew/Development/5e-compatible-game/...`). Punchy already resolves our package's Newtonsoft
  3.2.2. "No core change was needed" (`multiplayer-ports.md:237`).
- **The rules.** All 19 `rules/*.json` files are copied into `Assets/StreamingAssets/ChemistryRules/`.
- **Lockstep.** Our `LockstepSession` and `LockstepWorld` run over `NfeLockstepTransport.cs` (265 lines), inside a
  game whose physics is host-authoritative. Every 60 ticks each peer logs a hash line, and a desync loads a snapshot.
  Over 3 minutes, 19 of 19 sums agreed between two peers.
- **The open world.** The bridge is our `IOpenGround` (`OpenWorldPlan.cs:24-29`): `Characters()` and `Sample(key)`.
- **Spells, hands and the radial.** 28 spells cast, through the core's hand commands.

**What the bridge had to add:**
- ground filled from Punchy's terrain by a Burst job (`ChemistryBridge.Fills.cs`);
- drawing: four 256 × 256 shader maps read by Punchy's terrain, grass and water shaders, with flames from Punchy's
  own `FireSystem` (`ChemistryEffects*.cs`);
- the core's height steps laid over Punchy's ground as edits (`ChemistryBridge.Terrain.cs`);
- the pad's hands and a HUD;
- a script flag for tests without keys (`-chem-script`);
- each tick sliced to at most 2 ms a frame.

**What broke or was dropped:**
- **The analyzers.** The asmdefs name `Prototype.Analyzers`, which lives in our `unity/Assets`, not in the package
  (`Chemistry.asmdef` references). Unity drops the missing reference silently (Punchy README, "Where the core comes
  from").
- **The cell size.** Cells are 1 m, not 1.5 m. The core has no unit of its own; the 1.5 m is our view's constant
  (`Land/MapFile.cs:66`).
- **The heights.** Punchy's slopes don't fit the core's 14-step height range, so only the changes are carried over
  onto the ground.
- **The file path.** It is one machine's absolute Windows path.
- **The copied rules** have drifted from ours with no sync. `tools/punchy-sync` runs the other way: it brings
  Punchy's creatures into our `fauna.json` and `parts.json`.
- **Never tried:** IL2CPP; a joiner arriving mid-charge (`multiplayer-ports.md:265-270`).
- **Chance.** Rolls stayed dice; Punchy has no rule against chance.
- J-092 (`JUDGMENT_CALLS.md:44-51`) put the branch on Skeleman/Punchy so that the Mac could build it.

**Should the boat game's phase 1 copy the bridge's shape? Partly.** Take:
- the rules in StreamingAssets;
- the sliced tick;
- drawing from cell maps through the host's own fire;
- the script flag and the hash line.

Don't take:
- the `file:` path (section 2);
- the one 700-line partial MonoBehaviour: boat D22 wants a module, with its plan in the boat's `core/`;
- the pad hands and radial: boat D7 allows two hands and few actions;
- dice in play (section 1).

Punchy fills its cells from its own terrain. The valley island runs the other way: our map is the ground, and the
boat draws from it (section 4).

## 1. The chance port

### Where the core draws chance today

**One stream.** `World.Rand()` (`World.cs:631-641`) is mulberry32. Its state is `World.RngState` (`World.cs:53`),
seeded from the world's seed (`World.cs:34`, `OpenWorld.cs:32`), saved as `"rng"` (`World.Save.cs:63`, `229`) and
pinned by goldens (`RngState` sits beside `CellHash` in `TerraformTests.cs:217`, `302`, `354` and others).
`World.Roll(dice)` (`World.cs:624-629`) rolls NdM on it. It returns a `double`, which our multiplayer doc names as a
risk between Mac and PC (`docs/MULTIPLAYER.md:164`).

**34 call sites draw from it, all shared state (lockstep):**

| Group | Sites |
|---|---|
| Fire | spread `World.Sim.cs:535`, smoke `:487`, a cover spreading (oil, vines) `World.Spread.cs:30`, a raider catching `RaiderSystem.cs:77` |
| Reactions | a rule's `chance` `World.React.cs:192`, a ticks range `:206`, one of several results `:444` |
| Gas | shed `World.Sim.cs:730`, decay `:773`, drift downwind `:784`, which gas `:795` |
| Weather | strike and meteor `World.Weather.cs:72-73`, rain fill and dry `:141`, `:164`, freeze `:203`, snow `:228`, `:230`, fog patch `:297`, melt `:325`, rain douses `:350`, where a strike lands `OpenWorld.cs:108` (two draws) |
| Spells | a scatter's cells `World.Spells.cs:290-291` |
| 5E dice | a strike's d20 `World.Strike.cs:160`; damage `RaiderSystem.cs:175`, `187`, `191`, `281`, `World.Boulders.cs:83`; the Hold's d20 and damage `Play/HoldSystem.cs:424`, `430`, `450`, and its spawner pick `:271` |

**Already free of the stream:**
- **Place hashes, shared state, with no draw** (`WorldHash.Hash4`, `Land/WorldHash.cs:24`): which way a thing turns
  `WorldThings.cs:96`; placing `Placement.cs:32`, `World.Place.cs:89`, `107`, `135`; acts `World.Acts.cs:166`;
  triggers `World.Triggers.cs:150`.
- **Two that already use no chance:** a prop catching by exposure (`PropState.cs:32`, `108`), and soaking by a turn
  set by the cell's place (`World.Sim.cs:389`, `World.Spread.cs:41`, `World.Weather.cs:174`).
- **Generation, from seeded recipes, before play:** `PlanRng` (`Land/WorldPlan.cs:589-605`), `ThemeRng`
  (`Land/ThemeGeometry.cs:66`), `LandmarkIntent.Roll` (`Land/LandmarkIntent.cs:156`), `Village` (`Land/Village.cs:404`)
  and `HillsForest` (`Land/HillsForest.cs:125`). Boat D2 already allows this ("fixed by the map or the world's seed and
  only hidden").
- **View only:** 101 lines in about 40 files of `unity/Assets/Prototype/Scripts` use `UnityEngine.Random` or
  `System.Random` (fx, sounds, meshes, ambient life). The only view code that reads the stream is the MCP simulator
  (`Chemistry/Mcp/Simulator.cs:167`, reading only). The port leaves the view alone.

### The port

```csharp
public interface IChance                       // in Chemistry, beside World
{
    bool Happens(ChanceSite site, int x, int y, double p);  // Rand() < p
    int Below(ChanceSite site, int x, int y, int n);        // floor(Rand() * n)
    int Roll(ChanceSite site, int count, int sides);        // today's Roll
    double Unit(ChanceSite site);                           // a raw draw (where a strike lands)
    void Save(JObject into); void Load(JObject from); uint Hash(uint h);
}
```

- **`ChanceSite`** is an integer id per row of the table above, about 20 of them (D9: integer ids in hot state). Each
  has a rules name (`fire.spread`, `fire.smoke`, `react.chance`, `dice.attack`).
- The world holds one `IChance` that routes each site to its adapter. The 34 sites call it in place of `Rand()`.
- **The rewrite must keep every draw and its order.** Some draws are conditional (`World.Weather.cs:203`
  short-circuits). The goldens that pin `RngState` catch any slip.

### The adapters

- **Dice (the default).** Today's stream, unchanged: `Happens` is `Rand() < p`, `Roll` is `World.Roll`. `RngState`
  and `"rng"` stay, so every golden and every save stay put.
- **Counted (no draw).** This is D38's heat for every site.
  - `Happens(site, x, y, p)` adds p, as a whole number of 1/65,536ths worked out once when the rules load, to a count
    kept for that site and cell.
  - When the count reaches the cell's threshold, it happens, and the threshold comes off the count. The threshold is
    1 less up to an eighth, by `Hash4(seed, site, x, y)`: D38's "ragged front by place alone"
    (`boat:unity/Assets/StreamingAssets/patches.json` `raggedFrom` 0.875).
  - Counts cool by a shift each tick with nothing added, as the patches' `coolShift` does.
  - For fire spread this becomes "a dry grass cell beside three burning ones catches in a set number of ticks":
    readable, and the same every time. It also drops the floats from the step.
  - `Roll` gives the average, rounded down: count × (sides + 1) / 2. That is 5E's fixed damage, and 10 for a d20, as
    a passive check.
  - `Below` deals round the n choices by a per-site count with a stride coprime to n. `Unit` is a Weyl sequence on a
    per-site count.
  - The counts are sparse (only cells with a count), held per chunk, packed with an inactive chunk (D17), saved and
    hashed.
  - The cell's existing `Rare.Heat` field (`Cell.cs:14`) is a candidate home for fire spread's count (inferred:
    check what uses it first).
- **Deck.** One deck per site: 100 cards for `Happens` (it happens when the card is under p × 100), `sides` cards for
  each die, and n for `Below`.
  - The deck is shuffled with `Hash4(seed, site, deck number)` and dealt in order, then shuffled again when spent.
    Over each deck, the share that happens is exactly p, so there are no long streaks.
  - Its state is a deck number and a position per site, saved and hashed.
  - The boat game's own deck (`boat:unity/Assets/Boat/Scripts/Games/Cards.cs:22`, `Shuffled(seed, sharedSeconds,
    cut)`) is the same idea for games among players (boat D40).

### Who picks, and what it touches

- **The rules pick** the adapter: `sim.json` gets
  `"chance": { "adapter": "dice", "sites": { "fire.spread": "counted" } }`, through the rules MCP (ours D13). It is
  checked by `Rules.Check`, so it is in the rules fingerprint and every peer agrees.
  - Our game ships `dice`.
  - The boat game ships its own `sim.json` with `counted` for every site; dice never run there (boat D2, D23).
  - A map does not pick, so one rule set means one behaviour (inferred: simplest). A mod can switch a site, as a
    rule switch.
- **Goldens:** dice keeps them all, which is the proof of the refactor. Counted and deck each get new goldens of
  their own (a fire spread `CellHash`), and a test that the same start gives the same hash twice and on another thread.
- **Saves:** `"rng"` stays. A `"chance"` object is written only when an adapter has state, so older saves load as
  dice. Saves may break in early access, but nothing here needs that.
- **Lockstep:** the adapter's state joins the checksum and `JoinSnapshot`. Counted removes the `double` comparisons
  from the sites it covers.
- **Ours to decide:** our own ADR (the next number, ours D23): "chance is a port the rules choose". Our game's fire
  may switch to `counted` later, as a playtest rule switch.

## 2. A portable engine

### What the boat game takes

- **Assemblies:** `Chem.Land` (`Runtime/Land/Chem.Land.asmdef`) and `Chemistry` (`Runtime/Chemistry.asmdef`, which
  includes the lockstep files, `PropState.cs`, `Effects.cs` and `OpenWorldPlan.cs`). Both have
  `"noEngineReferences": true` and only `Newtonsoft.Json.dll` as a precompiled reference.
- **Not taken:** `Chem.Play`, `Chem.Play.Golf` or `Chem.Play.Dragon`. They are world modes (ours D22), and nothing
  below references them. `RaiderSystem.cs` comes along inside `Chemistry` and sits unused with no raiders in the
  rules (inferred).
- **Two fixes in the package first:**
  - drop or make optional the `Prototype.Analyzers` reference (Punchy shows Unity drops it, but a boat lint or a
    later Unity may not);
  - keep `package.json`'s `"unity": "6000.3"` and Newtonsoft 3.2.2. The boat is on 6000.3.27f1
    (`boat:unity/ProjectSettings/ProjectVersion.txt`) and already resolves Newtonsoft 3.2.2 at depth 1
    (`boat:unity/Packages/packages-lock.json:99-101`).
- **The boat's `core/`** (net8.0, C# 9; `boat:core/Directory.Build.props`) can link the package's sources as it links
  its own (`boat:core/World/World.csproj`). Ours target netstandard2.1 and C# 9 (`docs/design/core-package/audit.md`
  §2), so they should compile there (inferred).
- **Rules:**
  - `materials.json` and `reactions.json` are required (`RuleTables.cs:462-463`). The rest default to empty
    (`RuleTables.cs:473-487`).
  - For ground fire and water the minimum is materials, reactions, sim, elements; add entities and items for things.
    Phase 1 proves this minimum with a test (inferred until then).
  - Spells, hold, fauna, parts, combos and buildings stay out at first. Punchy copied all 19.

### How it is taken

| Way | Boat Unity | Boat `core/` CI | "No dependency on the 5e repo" (`boat:CLAUDE.md`, boat D1 "Copy, don't depend") |
|---|---|---|---|
| UPM git URL (`...5e-compatible-game.git?path=packages/com.anweather.chemistry-core#alpha-0.1.x`) | works; every machine fetches our repo | CI must clone our repo at the tag to link sources | breaks it |
| Submodule | works | CI checks out submodules | breaks it, and submodules fight worktrees on two machines |
| `file:` path (Punchy) | one machine's path | none | breaks it |
| **Vendored snapshot** in `boat:unity/Packages/com.anweather.chemistry-core/` (an embedded package) with a `VENDORED.md` naming our tag and commit | works, offline | links like any boat source | keeps it: copied, owned, synced by choice |

**Recommended: the vendored snapshot.**
- **Read only in the boat:** a fix goes upstream here first, then comes back with the next sync.
- **A one-way sync script** in the boat's `tools/` copies a named tag and checks a hash of the folder.
- **The boat's lint** must skip that folder: its no-comments rule would flag every file
  (the boat's `how-we-work.md:352`), and it must refuse edits there.
- **Its spec must name the package,** since how-we-work forbids adding one without (`how-we-work.md:433`).
- **Switch to the git URL** when boat D1's "reopen if" holds ("both games want the same fix often enough").

### Its seams to the host

| Seam | The core's side | The boat's side |
|---|---|---|
| Commands in | `World.Apply` (`World.React.cs:11`), `ApplyEffect(EffectCommand)` (`Effects.cs:45`, kinds Burn, Embers, Spill...), `Cast(CastCommand)` (`World.Spells.cs:212`), room changes such as `SetWeather` (`World.RoomSky.cs:34`) | a hand's torch, a bucket, the hearth (boat D38's starters) |
| Cells out | `World.At(x, y)` (`World.cs:191`), the log (`World.cs:50`), `ChangedChunks` (`World.Save.cs:43`), `Pack(cx, cy)` (`World.Pack.cs:201`) | drawn by shader maps, as Punchy does |
| Clock | 6 ticks a second (`RuleTables.cs:305`), `World.Step()` (`World.Sim.cs:18`), sliced by `StepSome` | `GameClock.Now` (`boat:Scripts/Sea/GameClock.cs`, boat D17). Target tick = floor(Now × 6). Patches step every 0.25 s, so the two meet every 0.5 s (3 ticks, 2 patch steps): trade across the edge on that beat |
| Weather | its own, from the tick (`World.cs:36`, ours D10) | the boat's sky decides. The host sets ours by `SetWeather` and `Wind` (`World.cs:55`). Ours never decides theirs |
| Frame and units | cell 1.5 m (`MapFile.cs:66`); land units 0.125 m (`MapFile.cs:34`); a height step is 0.5 m; y grows south; sea level -4 units, water drawn at -0.6 m (`MapFile.cs:36`) | metres, sea at 0, x east and z north (inferred from `IslandPlan.cs:275`). Mapping: east = (x + 0.5) × 1.5 − W × 0.75; north = H × 0.75 − (y + 0.5) × 1.5; height = (land − seaLevel) × 0.125 |
| Streaming and reach | `ChunkStreaming.Plan(world, characters)` (`ChunkStreaming.cs:40`); `streaming.reach` in `sim.json`; inactive chunks held as they are (D17) | players on the island as characters, in the host's own cells. The sea round the island is not ours |

### Networking

- **The boat runs host-authoritative.** Boat D1: the host runs each boat. Boat D38 / X17: the host steps the patches
  and sends what changed through one face, `IPatchShare` (`WorksThemOut`, `Due()`, `ForJoiner()`, `Take()`;
  `boat:Scripts/Patches/CLAUDE.md`, "Sent and saved").
- **Ours runs lockstep** behind `ILockstepTransport` (`LockstepPorts.cs:32`) and `ILockstepWorld` (`:43`).
- **Recommended: one face for both, `IIslandShare`, built the same way as `IPatchShare`:**
  - **Host first.** The host steps the island's world and sends packed changed chunks (`Pack`) about four times a
    second. A joiner gets `JoinSnapshot` (`LockstepPorts.cs:92`). A guest's deeds go to the host as intents.
  - **Lockstep second.** A second `IIslandShare` wraps `LockstepSession` over an NGO transport, the way Punchy's
    265-line NfE one does. `WorksThemOut` is then true on every peer.
- Punchy shows that lockstep works inside a host-authoritative game. The host way matches what the boat game already
  does for patches, and needs no float agreement.

## 3. Reconciling with D38's patches

**Where each lives:**
- Our grid stays the ground: fixed to the world, 1.5 m, chunked.
- The boat's patches stay on boats and buildings: 25 cm on wood, 50 cm on canvas, in the thing's own frame, linked
  skin to skin (boat D38; `PatchShapes`).
- Neither replaces the other. A hut (`BuildingPatches.Hut`), a dock (`BuildingPatches.Dock`) or a beached boat
  stands on our cells.

**What flows where they touch,** on the 0.5 s beat (section 2):
- **Fire up.** A burning cell under a skin's patch calls `Heat(i, amount)` on that patch. The amount is the cell's
  material `heatOut` (below), times its fire level, times 0.5 s.
- **Fire down.** A burning patch over a cell adds to that cell's counted `fire.spread` count. Under dice it applies
  `fire` through `World.Apply`.
- **Water.** A cell with standing water or soak wets the patches on it (`Wet(i, damp)`), as the bilge does
  (`SoakUnderLevel`). A bucket on our ground is `World.Apply(x, y, "water")`. Rain comes from the boat's sky into
  both.
- **Who runs it:** the host only, in both systems.

**One materials vocabulary.**
- Ours: `rules/materials.json` gives each terrain a `burn` (`catch` as a chance a tick, `fuel` in ticks, `leaves`)
  and a `soak` (`dry`, `wet`, `dampens`). For example, grass is catch 0.35 and fuel 8; wood catch 0.25, fuel 18;
  thatch catch 0.6, fuel 18, heat 2.5.
- Theirs: `patches.json` gives each material `catchHeat`, `burnSeconds`, `heatOut`, `dampHolds`, `dampDries` and
  `soakedDries`. Thatch is 40 / 15 s / 60; plank 100 / 120 s / 3.6.
- **Recommended:** one shared table of physical numbers per material (burn seconds, catch heat, heat out, damp hold,
  dry seconds), owned in our `rules/materials.json` as a `fire` block. The boat's `patches.json` takes the rows for
  its materials by name.
- **Different burn rates are fine; they are different materials** (Andrew, 2026-11-29: "the wood on the boat may be
  treated ... the wood on the island isn't and so it should burn faster. We can explain that type of mechanic based on
  our rules"). A boat's plank is treated wood (tarred, pitched, seasoned); the island's wood is raw. They are two rows,
  not one number to reconcile: the rules say why each burns as it does.
  - So the shared table needs no common burn time. It needs **names that mean the same thing on both sides** (raw wood,
    treated plank, thatch, grass, canvas) and **one meaning per field** (seconds or ticks, heat out, catch heat), so a
    fire crossing from our grass to their hut uses the hut's own row.
  - A treatment can be data too: a material's `treated` variant (or a reaction, e.g. pitch on wood) with its own
    numbers, so "the dock's planks are tarred and hold out longer than the bridge" is a rule, not a fudge.
- **What still has to agree:**
  - **Units.** Our `fuel` is in ticks at 6 a second and `catch` is a chance a tick; theirs are seconds and heat. The
    table states which, and the adapter converts.
  - **What catches what across the seam.** Counted spread on cells uses the target's `catchHeat / heatOut`, so a grass
    fire reaches a hut wall at the hut's own pace.
  - **A shared row means the same on both sides:** thatch is the one material both games have today (our 3 s against
    their 15 s): pick one, or split it into two named kinds.
- **The names to share first:** thatch (both), wood/plank, logwall/woven wall, grass, canvas.

**What to keep, and what to retire:**
- **Ours keeps** the cell grid, chunks, reactions, gas, water and spells; `PropState` for small whole things; dice
  as an adapter.
- **Ours retires** nothing in our game. In the boat build the 5E dice sites (strike, raiders, Hold) are unused.
- **Theirs keeps** patches, skins, dials, `IPatchShare` and `patches.json`'s rules block.
- **Theirs retires** nothing. Their thatch and plank rows come to read from the shared table; until then a test on
  each side pins that the shared numbers match.

## 4. The valley as an island

### The map

- **A new folder**, `world/maps/valley-isle/`, so `nine`, `scale-12x10` and their goldens stay put.
- **Size: 3 × 3 world squares, with the valley in the middle** (1,728 × 1,728 cells, 2,592 m across).
  - It is the nine's size, whose bake and frame times we already know.
  - The valley is the exact middle.
  - It is smaller than the boat's 6 km square (`boat:Scripts/Sea/World.cs:7`) with room for its sea.
  - The boat's islands run to about 900 m long (`IslandPlan.cs:612`), so 2.6 km is already big for them.
  - Fall back to 4 × 3 only if the ring of eight leaves too little land.
- **The beach.** The valley's own beach faces south-east (its `map.json` `sea.seaward` [0.62, -0.78]), so square
  [2, 2] is forced to open water. That puts the valley's beach on the open sea: boat D26's landing.
- **The small `WorldPlan` change, used only when set:**
  - **Valley placement.** Today an unwrapped plan always puts the valley at the south-west: grid x 1, y nh − 1
    (`Land/WorldPlan.cs:205-210`), with forced sea only on the west column and south row (`:307`). Add
    `PlanInputs.ValleyAt` and `PlanInputs.MarginAll`.
  - **The margin.** With `MarginAll`, the grid is nw + 2 by nh + 2, and every edge square is forced sea.
  - **The offsets that follow:** `Hold` (`:227`), `ReadForced`'s `ox` (`Land/GeneratedMap.cs:150`) and the
    chunk shift (`GeneratedMap.cs:117-118`) move by the extra row and column.
  - **Proof:** nine and scale-12x10 hash the same.
- **A folder-only route, for comparison:** pinning the `nine` as a block inside a ring of `open-water`, as
  scale-12x10 does (`world/maps/scale-12x10/map.json:15-31`), needs no code. It gives a 5 × 5 island with the valley
  on its south-west coast, which is not what Andrew asked for.
- **`map.json`:** `"generated": { "squares": [3, 3], "pinned": [{ "map": "valley", "square": [1, 1] }],
  "margin": "all", "forced": {...} }`. `off` holds `["fauna"]` until the boat game has our animals.

### How it lands in the boat game

- **An adapter over our baked land.** It implements `IIslandSource` and `IMadeGround`
  (`boat:Scripts/Sea/IslandSource.cs:5-35`):
  - `Shape(local, ...)` is height in metres by the mapping in section 2, bilinear over the land rows. `coral` is 0,
    `rock` is from rock and cliff terrains, and `ashore` is the share above the sea.
  - `GroundAt(local)` maps our ground looks to `MadeLook`: sand → Beach, grass and dirt → Low/Mid, rock → High or
    Cliff, road, river, lake, field.
  - `Peak` is the map's highest (1,319 units, 165 m).
  - The baked rows travel as StreamingAssets data, next to the rules. They are made by our bake and never edited in
    the boat.
- **Where it sits:** as a fifth hand-made island, beside the home island, the wreck cay and the forest island (boat
  D26 keeps those hand-made). It is pinned to the middle of one 6 km square with no wander (`IslandPlan.Wander` is
  1,000 m, `:28`).
- **The landing rule (boat D26):** `IslandCheck.Landings` runs on an `IslandShape`, not on an `IMadeGround`
  (`boat:Scripts/IslandMaker/CLAUDE.md`). Either a variant over `IMadeGround` or a draft from our heights is needed
  (inferred). The check (0.8 m deep until the last 40 m) is a test on our bake, so a failure is ours to fix in the map.
- **The sea.**
  - Ours is a flat plane at -0.6 m. Theirs is waves about 0 m. With height measured from our sea level, our shore
    meets their 0.
  - Their waves and surf (`SurfStep`) draw the water. Our sea cells stay cells for the chemistry, such as boiling or
    freezing.
  - The waves never change our cells (ours D4).

### The island file

What the boat's adapter reads (phase 5). Our side writes it from a baked map (`Chem.IslandFile.Write`, in
`Runtime/Land/IslandFile.cs`). The boat reads it with no part of our engine.

- **Two files.**
  - `island.json` is the header. It holds the map's id and input hash, the grid (`cells` [w, h], `cellMetres` 1.5),
    the height unit (`heightUnit` 0.125 m), `waterBelow` (0.1 m), `highest` and `lowest`, the names of the looks,
    and the things.
  - `island.bin` is the rows. It holds w × h int16 heights (little-endian), then w × h look bytes. Each plane runs
    row by row from the north-west corner: west to east, then rows north to south.
- **Height** is in land units above our sea level: metres = value × 0.125.
  - 0 and above is dry. Below 0 is under the sea.
  - Our water is drawn 0.1 m under sea level, so the boat's 0 is our sea level.
  - Each value is our land exactly, as a whole number, so no floats travel.
- **Where a cell stands.** Cell (x, y)'s middle is (x + 0.5 − w / 2) × 1.5 m east and (h / 2 − y − 0.5) × 1.5 m
  north of the island's middle (`IslandFile.Metres`).
- **Looks** are the boat's `MadeLook`, in its order: Beach, Low, Mid, High, Cliff, Road, Lake, River, Field, Sea. They
  are worked out from our cells, height and slope:
  - **Sea** is the still water joined to the map's edge. Other still water is a **Lake**, and a river cell is a
    **River**.
  - **Cliff** is ground that steps 10 units (1.25 m) or more to a neighbour.
  - **Beach** is sand (the cell `s`), or dry ground (not rock, trees or building) no more than 2 m above the sea and within 12 cells (18 m)
    of it.
  - **High** is rock, or ground 60 m up or more. **Mid** is ground from 20 m up. **Low** is the rest.
  - **Road** and **Field** aren't made yet. Our roads are dirt cells, and the bake doesn't mark them.
- **Things** are our props and items (`things`), each with:
  - its thing id (`"cx,cy#n"`, as `ThingId`);
  - its kind;
  - `is`: `"item"` if `rules/items.json` has it, else `"prop"`;
  - its cell and its place in metres (`at`, [east, north]).
- **Why raw rows, not PNGs:** the boat reads them with `BitConverter` and needs no image decoder and no zlib. The
  heights stay exact integers: a 16-bit PNG would need a decoder that keeps 16 bits, and Unity's `LoadImage` doesn't
  promise that.
- **Size:** the valley isle's is 8.6 MB (8,957,952 bytes of rows and a 29 KB header with 151 things at chem-core 0.1.1). The rows deflate
  to 0.9 MB if the download needs it.
- **Proof:** `ValleyIsleWorldTests` pins the header and a few cells against the bake's land, and runs the boat's
  landing check over the file. `ISLE_OUT=<folder> dotnet test core --filter "FullyQualifiedName~ValleyIsle"` keeps
  the file there and draws it (`valley-isle.png`, 960 px).
- **Made by one command (done, chem-core 0.1.1, boat I19):**
  `dotnet run --project core/Island.File -c Release -- <folder>` bakes the map in a temporary folder of its own and
  writes `island.json` and `island.bin` into `<folder>` (`IslandBake.Make`, which `ValleyIsleWorldTests` calls too, so
  the tool and the tests make the file one way). It prints each file's bytes and SHA-256 and checks them against the
  manifest: exit 0 when they match, 1 when they drift. `--map <id>` takes another map, `--no-make` checks a folder
  made before, and `--manifest` writes the manifest again from what it made.
- **The manifest** is `world/maps/valley-isle/island-file.json`, committed: the map, the chem-core version and each
  file's bytes and SHA-256. The files themselves stay out of git (generated output) and out of any release.
  `ValleyIsleWorldTests.TheIslandFileIsTheOneItsManifestNames` fails when the made file drifts from it. A change to
  the bake's inputs (the map, `bands.json`, the biomes, the squares, the landmarks, the pinned valley) or to the file's
  writer moves the hashes; rewrite the manifest with `--manifest` in the same change. The header's JSON is written
  with `\n` line ends on every machine, so the PC and the Mac make the same bytes.
- **At chem-core 0.1.1:** `island.json` is 29,016 bytes,
  SHA-256 `3da1e5108e23258098301b88dd0c641e66c0a5334cc241a30c8b3e773fbf3e11`; `island.bin` is 8,957,952 bytes,
  SHA-256 `4f819d9d4011f5fbe05fbce5ee94d8706a9f79ff30ee73526f5483e9f088c4bc`. The tool takes about 3 s on the Mac.

### The valley's dresses that are code

These are the valley `map.json`'s `dresses`, built by `Editor/ValleyBuilder.cs:47-52` as `PlaceRoot`s.

| Dress | On the island |
|---|---|
| skyline, world-edge | dropped, as `PinnedValley.cs:14` already does for a pinned valley |
| coast | the boat's own sea and surf |
| lake, falls, river-rocks, rocks | boat raising steps (`boat:Scripts/Land/Raising/RaisingStep.cs`: a new file is a new step, boat D22) reading our data (`rocks.json`, the lake's cells); falls are a look |
| villages, cabins, bridge, the dock | later. From our `villages.json` and `buildings.json` (data) through the boat's building kit (`KitParts`, `KitBuildings`), cut into patches like `BuildingPatches.Hut` and `Dock`. Our `Village/BuildingMesher.cs` does not travel |
| court, tower, defense-field, landmarks | left out: our game's modes |

## 5. Props composing

**What our things are:**
- `things.json` per chunk (`world/maps/valley/things.json`), with stable ids from chunk and index;
- `WorldThings` in the core (`WorldThings.cs:101`);
- each thing's rule half, `PropState` (`PropState.cs:86`: `Step(cell, tick, burnEvery)` gives Ignited, Doused or
  Burned);
- rows in `entities.json` and `items.json`.

The view half is `PhysicsProp` (`World/PhysicsProp.cs`, 474 lines), `NetProp` and `NetItem`, and
`Editor/ItemBuilder.cs` prefabs. Props and items are made in code (`Kit/PropMesher.cs`, `ItemBuilder`), not from
packs.

**What a prop needs from its host,** today through `ChemGrid` (`PhysicsProp.cs:27`, `250-251`, `308`, `316`):
- the cell under it;
- the tick;
- a way to send an `EffectCommand`;
- whether it is held or racked;
- whether this machine runs it or is a puppet.

**Recommended:** a face in our `World/` layer, `IChemGround`, with `CellAt(Vector3)`, `At(x, y)`, `Tick`,
`Request(EffectCommand)` and `Runs`. `ChemGrid` fills it in our game; the boat's chemistry module fills it there. The
prop's rule half (`PropState`) is already in the package.

**The boat's kit, compared:**
- **Loose things.** `LooseThings` (`boat:Scripts/Land/LooseThings.cs:17`) keeps loose things, with a fixed
  `LooseKind` enum (`LooseGrips.cs:4`: log, mast, flax, torch...), a `LooseShared` NGO struct and the two hands (boat
  D7).
- **Built things** are `KitParts` plan shapes (`City/KitParts.cs`) laid into recipes, not prefabs.

**So:**
- an item becomes a new `LooseKind` (a chemistry thing) carrying our item id, drawn by our mesher;
- a pushed prop becomes a boat physics thing whose tick asks `IChemGround`;
- a big built thing is cut into patches instead.
- Our things' looks differ from the boat's building kit (boat D18). Matching it is art work for later, not code.

**Asset Store packs** (`unity/AssetPacks.json`):
- the five: Starter Assets, Particle Pack, Terrain Sample Asset Pack, URP Terrain Sample, Free Sound Effects Pack
  Starter;
- where our code reaches for them: the effects, terrain samples and sounds (`Editor/EditorAssets.cs:39`, `47`, `50`)
  and the wizard (`Kit/WizardRig.cs`);
- the boat ignores Starter Assets in git (its `.gitignore`), and no other pack was seen;
- none is needed for the ground, things or fire;
- licences: the Asset Store's standard EULA, held by the account that bought them, never in git (inferred: not
  checked against each pack's page).

## 6. Phases

Each phase is small, and each says where it is done and how it is proved.

1. **The chance port** (ours). `IChance`, `ChanceSite` and the dice adapter in the core; the 34 sites routed through
   it.
   *Proof:* `dotnet test core -s core/sweep.runsettings` with every golden unchanged, `RngState` included. Then the
   counted and deck adapters, each with a new golden and a same-hash-twice test. Ours D23, the ADR.
   **As built (2026-11-29, D23, branch `chance-port`):**
   - `IChance`, `ChanceSite` (26 sites, hyphenated rules names: `fire-spread`, not `fire.spread`, so a site is one
     key in a sim path), `ChanceRouter` (`World.Chance`) in `Runtime/Chance.cs`. All 36 draws go through it (the
     table's 34 rows count the freeze's two draws and the strike's two as one each); a re-grep found no other.
     `World.Roll` is gone; `World.Rand` stays as the dice' stream.
   - Dice: every golden, `RngState` and `"rng"` unchanged. The checksum and the hash window gain a `chance` part
     (the dice' `RngState`, then any other adapter's state).
   - `sim.json` `"chance": { "adapter": "dice", "sites": {} }`; `Rules.Check` refuses a bad adapter, site or shape;
     `tune` takes `chance.adapter` and `chance.sites.<site>`.
   - Counted (`ChanceCounted.cs`): units of 1/65,536; a threshold 1/8 ragged by `Hash4`; a count cools after a grace
     (0 ticks for fire spread, 120 for the others, never for the storm's and meteors', which have no cell) by a
     quarter and one a tick, worked out lazily; cold counts dropped every 64 ticks. `Below` and `Unit` are a Weyl
     sequence per site, even and odd calls on the R2 pair, so a choice is dealt round fairly and paired draws (a
     scatter's cell, where a strike lands) don't fall on a line. Separate sparse state, one table for the world:
     `Cell.Rare.Heat` is taken (a cell's heat, 28 uses), and the counts aren't packed with an inactive chunk yet.
   - Deck (`ChanceDeck.cs`): 1,000 cards for `Happens` (not 100: rain's 0.006 needs a thousandth), n for a die or a
     choice, 4,096 for `Unit`; Fisher-Yates by `Hash4(seed, site, size, deck number)`; state is the deck number and
     place.
   - On the test meadow at 90 ticks, dice burn 989 cells, deck 694 and counted 189: counted fire spreads at the
     average pace, without the lucky paths that lead a random front, so the boat game will want its own spread
     numbers under it.
2. **A package the boat can vendor** (ours). Drop `Prototype.Analyzers` from the two asmdefs (or make it optional),
   and tag a version.
   *Proof:* our CI and the Editor build unchanged; a scratch net8 project outside both repos compiles the two
   assemblies' sources with Newtonsoft alone.
   **As built:** chem-core 0.1.0 (tag `chem-core-0.1.0`, 2026-11-29) is the first version the boat vendors, with the
   chance port. **chem-core 0.1.1** (tag `chem-core-0.1.1`, 2026-12-04, boat I19) adds the island file's tool and
   manifest (`IslandBake`, below) and drops `Prototype.Analyzers` from all five of the package's asmdefs (`Chemistry`,
   `Chem.Land`, `Chem.Play`, `Chem.Play.Golf`, `Chem.Play.Dragon`), so the package needs nothing from our `Assets/`.
   The package's sources are still analyzed, by `dotnet build core -c Release -warnaserror` (Sonar and .NET analyzers,
   the same versions and severities, a warning fails CI); only the Editor's Console warnings for them are gone.
   `package.json`'s version is 0.1.1.
3. **Phase 1 for Andrew to see: valley ground burning in the boat's Editor** (boat).
   - The vendored package, the four minimum rules and a 4 × 4-chunk patch of the valley's meadow (96 m) baked into
     StreamingAssets.
   - A new `chemistry` module with its own small scene (boat D22's "place to stand").
   - The cells are drawn as a ground mesh coloured from a shader map; a debug-page row lights a cell; the fire
     spreads under `counted`.
   *Proof:* a boat `core/` test that the same light gives the same hash at tick 600 twice. A film from a build, as the
   boat's rules require (`how-we-work.md:148-160`). *Needs:* a boat ADR amending boat D1 (the core is now taken,
   vendored) and boat D2/D23 (the chemistry draws only through `counted`); a backlog issue on the Mac's lane;
   lint skipping the vendored folder; a `modules.txt` row and `test-modules.txt` rows.
4. **The valley island map** (ours). `ValleyAt` and `MarginAll` in `WorldPlan`; `world/maps/valley-isle/`.
   *Proof:* nine and scale-12x10 hashes unchanged; MapCheck; a new map golden; a landing test (0.8 m until 40 m) on
   the bake. Seen in our Editor (Preview World Theme) when the Editor is free.
   **As built (2026-11-29, branch `valley-isle`):**
   - `map.json`'s `"margin": "all"` sets `PlanInputs.MarginAll` (the glossary's **sea margin**). The valley's square
     then comes from `pinned` (`PlanInputs.ValleyAt`).
   - Coasts that face the margin take the deepest shore class (112 cells), so the land stays a chunk in from every
     edge. The nearest land is 72 cells in.
   - `forced` takes `"solved"` (leave it to the solve) and `"pinned"` on a pinned valley's square, so a world file
     can force one square.
   - The generator's version stays 8. A version is one number for every map, and the new inputs change nothing
     unless a map sets them. The nine's, scale-12x10's and the plan tests' goldens are unchanged.
   - The plan: riverbend, filler-low and filler-low on the north row; lakeland, the valley and reedbeds across the
     middle; saltpan, then open water twice on the south row. The valley's own south side reads as sea, so the
     square south of it is sea as well as the forced south-east one. 55% of the map is land.
   - The bake: 729 chunks in about 8 s on 12 threads, and 3.6 MB of files.
   - Landing: 82 of 120 bearings pass the boat's check. The valley's own south-east beach passes at 135°. Past that
     shore the floor is 6.9 m down at 40 m out, 19.7 m at 100 m, 21.9 m at 200 m and 33.9 m at 400 m.
   - The generated shore strip stays dirt. A sand cell would be a new legend character for every reader of
     `cells.txt`, so it isn't cheap. The island file calls low dry ground by the sea a beach whatever its cell.
   - Not yet seen in our Editor.
   **The shape and sand (2026-11-29, branch `isle-shape`):**
   - **Why the south square was sea:** the valley's land reads its south side as sea (`ValleySides.Read`: 5 of the
     9 slots, more than half), so `LayBands` forces the square beyond it to sea. `"valleyLand": { "s": "low" }` reads
     that side as low land instead, and only the forced south-east square is sea. The island now wraps the bay.
   - With all eight squares round the valley land, the 3-square no-copy rule leaves the solve nothing. Its search
     falls back to fillers everywhere, the valley's own square included. Setting the north-west (lakeland) and
     north-east (saltpan) squares lets it finish. It spends its whole budget, 3,001 steps, and nothing is missed.
     With only the north-west set, a village row stood in a river, which MapCheck caught.
   - **Round corners:** `"shore": { "round": 200 }`. Where two sides of a square face the sea, the shore distance
     near the corner is the distance to a 200-cell arc (`ChunkGen.Rounded`), not the nearer side's. It is cheap, a
     square root per corner per cell. The long sides keep the plan's wobble.
   - **Sand:** `"shore": { "sand": true }`. Generated coasts are `s` cells (the `sand` terrain already in
     `rules/materials.json`) for 14 cells in from the shore. `BakedSource.Legend` maps `s` to sand, and the view
     draws sand through `CellPaint`. The island file calls sand Beach (Cliff where it's steep).
   - The valley isle's goldens moved: the plan to 0xe09f3a64 and the chunks to 0x7cedb923. Land share is 61%.
     Landing: 86 of 120 bearings pass, and the valley's south-east beach still lands at 135°.
5. **The island in the boat's sea** (boat). The `IIslandSource` and `IMadeGround` adapter over the baked rows; the
   island pinned in a square; the landing check over it.
   *Proof:* a boat `core/` test of `Shape` at known cells against our heights; a picture from a build, sailing in to
   the beach. *Needs:* a boat ADR amending boat D26 (a hand-made chemistry island).
6. **Chemistry on the island in play** (boat). `IIslandShare` with the host adapter; reach from the players on the
   island; the boat's torch lights our grass; rain from their sky.
   *Proof:* a two-player run (`make/net.mjs`) showing the same hash on both, as X17's fire test does.
7. **Patches meet cells** (both). The shared materials names and units (rates may differ per material: treated against raw wood) and the 0.5 s beat: grass fire to a hut, and a bucket.
   *Proof:* a test on each side pinning the shared numbers; a hut that catches from a grass front in its expected
   time. *Needs:* a boat ADR amending boat D38.
8. **Things** (both). `IChemGround` in our view (our game unchanged: probe smoke); then items as loose things in
   the boat.
9. **The dresses** (boat). Lake, falls and rocks as raising steps; villages and the dock through the kit.

**For Andrew to decide** (each with a recommended default):
1. How the boat takes the engine. *Default:* the vendored snapshot, read only, synced from a tag.
2. The boat's chance. *Default:* `counted` for every site; dice never in boat play; the deck only for players' games
   (boat D40).
3. Island size and place. *Default:* 3 × 3 with the valley in the middle and its south-east square open water.
4. Who runs the island. *Default:* the host, behind `IIslandShare`, with lockstep left open.
5. Our own game's fire. *Default:* it stays on dice; `counted` is a rule switch to playtest.
