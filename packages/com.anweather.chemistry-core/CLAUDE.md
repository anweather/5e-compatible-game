# The Chem core (`packages/com.anweather.chemistry-core/`)

The Unity package `com.anweather.chemistry-core`; its sources are in `Runtime/`
(the Chemistry assembly), and our game uses it by local path from
`unity/Packages/manifest.json`. The rules MCP and chat tools
(`unity/Assets/Prototype/Chemistry/Mcp/`, the Chemistry.Mcp assembly) and the
tests (`unity/Assets/Prototype/Chemistry/Tests/`) stay in the game.

The engine-free rules engine: cells in 64×64 chunks, one deterministic tick
at a time, with behaviour read from `rules/*.json`. `docs/ARCHITECTURE.md`
section 2 walks through the files; `docs/WORLD_STREAMING.md` covers chunks.

## Five assemblies

- **`Runtime/Land/` is `Chem.Land`** (its own asmdef; `core/Chem.Land` in dotnet): hills, ChunkGen, world
  plans, themes, biomes, noise, the map files, `GeneratedMap`, `Places` (reading). It never uses `World`,
  `Cell`, `Rules` or anything else in `Runtime/` (a use there is a compile error).
- **The rest of `Runtime/` is `Chemistry`** (`core/Game.Core`), which references `Chem.Land` and sees its
  internals. The land's adapters onto a world stay here: `World.Land`, `GeneratedSource`, `BakedSource`,
  `MapBake` (a generated map's bake: it writes Play's rows), `GeneratedPlaces`, `MapCheck`,
  `MapStampsLaying`, `CellHeightfield`, `OpenWorld*`. `docs/design/chem-land-split.md` says why.
- **`Runtime/Play/` is `Chem.Play`** (its own asmdef; `core/Chem.Play` in dotnet), above `Chemistry`, which never
  references it: the defense field's, the Hold's, its progress' and the course's systems (`DefenseSystem`, `HoldSystem`,
  `ProgressSystem`, `CourseSystem`, `WayField`), their state (`HoldRun.cs`, `DefenseState.cs`, `CourseRun.cs`, each
  system's fields), `PlayModes` (the `WorldMode` that owns them and installs them on a world) and `WorldPlay`
  (`world.Play()` and the reads: `world.Hold()`, `HoldSite()`, `HoldRunning()`, `Defense()`, `PointsOf`...). Their
  save and text are PlayModes' slot, so a change to them is a Play change. The world calls them through `WorldMode` (`World.Play.cs`, the seam). A world that plays a
  mode is made with `PlayModes.Install(world)` (a joiner's takes the modes of the world it replaces,
  `InstallModesOf`); one without them has no Hold, defense field, course or points (the reads say so, a defense
  start throws). The rules' and the map's rows they read stay in `Chemistry` (`Hold.cs`, `Defense.cs`, `Course.cs`:
  the bake and the map check read them), as do the raiders (spells, strikes and acts reach them). A test that plays one of them goes in `Chem.Play.Tests` and installs them.
- **`Runtime/Golf/` is `Chem.Play.Golf`** (its asmdef; `core/Chem.Play.Golf`), a mini-game on `Chemistry` alone (D22,
  `docs/design/minigames.md`): `GolfMode`, a `WorldMode` installed with `GolfMode.Install(world)`, its state in its
  own slot, its balls `Body`s, its clubs' numbers `sim.json` `golf.clubs` (`GolfClubs`); `world.Golf()` and `ApplyGolf` are
  its extensions, and its players' input is mode commands (`GolfCommands`, `docs/design/golf-clubs.md`). Its tests are the Chemistry tests'
  `Golf*.cs` (`core/Chem.Play.Golf.Tests`). A new mini-game is another folder like it, by the recipe in
  `docs/design/minigames.md`, and changes nothing in `Runtime/*.cs`.
- **`Runtime/Dragon/` is `Chem.Play.Dragon`** (its asmdef; `core/Chem.Play.Dragon`), the Dragon as a mode on `Chemistry`
  alone (D22, `docs/design/minigames.md` "The dragon on it"): `DragonMode` (installed with `DragonMode.Install(world)`,
  first, wherever a world has a dragon: `ChemGrid.WithModes`, `Desk.Fresh`, the rules MCP's rooms, `HoldRun`, the tests
  that summon it), `DragonState`, and `WorldDragon` (`world.Dragon()`, `DragonFlights()`, `PassLine`, `BreathBox`,
  `CaughtByBreath`). The start, the change audit, a chunk's reset (`World.Freshen`) and the late stage stay in
  `World.Dragon.cs`, with `DragonParams` and `DragonCommand`. Its tests are `Dragon*.cs` (`core/Chem.Play.Dragon.Tests`).

## World modes (D22)

`WorldMode.cs` is the contract every mode derives from (`PlayModes`, `GolfMode` and `DragonMode` do): the world calls
installed modes in install order for their slots (save, casts checksum text, the start, each at the one place the world
calls them; a mode writes nowhere else), a part of the checksum a mode may name (`PartName`, `PartText`: the dragon's),
its steps in the tick's late stage (`LateStep`, `LateEnd`: a stop after each step), the audit's count (`Audited`),
what the world asks of them as it runs (the Hold's: its tick, a moment, the commands, zones, stands, a run's locks
and picks; the dragon's command), the events (a map laid, a chunk reset, a spell striking or landing on a body, a
body's steps), acts of a kind the world doesn't know and the mode commands (`WorldModeCommand.cs`: a batch's `Modes`, to
the first mode whose `Apply` takes one). A save's part no installed mode claims is dropped at the first tick. `Body.cs`
and `World.Bodies.cs` are the thrown or rolled bodies the
world steps after the boulders. A save loads before its modes are installed: the world keeps it until the first
tick and hands each mode its part as it's installed, so install modes before a world ticks. A mode uses only the
core's public members (no `InternalsVisibleTo` for it; `Chem.Play`, older, still has one).

## Hard constraints

- **No Unity.** `Runtime/Chemistry.asmdef`, `Runtime/Land/Chem.Land.asmdef`, `Runtime/Play/Chem.Play.asmdef`,
  `Runtime/Golf/Chem.Play.Golf.asmdef` and `Runtime/Dragon/Chem.Play.Dragon.asmdef` set `noEngineReferences`; only .NET
  and Newtonsoft.Json. `core/Game.Core`, `core/Chem.Land`, `core/Chem.Play`, `core/Chem.Play.Golf` and
  `core/Chem.Play.Dragon` compile these same files as
  netstandard2.1 with **C# 9** (Unity's limit), so no newer syntax.
- **Deterministic everywhere** (lockstep, D3/D4): integer state, all
  chance through the chance port (D23, `Chance.cs`), no mutable statics, no
  culture-dependent string calls, ordered iteration (`Step` visits active
  chunks as row segments in world row-major order, never the store's
  order).
- **Chance only through the port (D23).** A draw in shared state is
  `World.Chance.Happens / Below / Roll / Unit` at a `ChanceSite`, never
  `World.Rand()` (that is the dice adapter's stream) or `System.Random`. A new
  place that draws is a new site: an enum value and a name in `ChanceSites`,
  appended. The rules pick each site's adapter (`sim.json` `chance`: dice,
  counted or deck); dice keep the old stream draw for draw, so `RngState` and
  the goldens stay put. Counted and deck state is saved under `"chance"` and
  is the checksum's `chance` part.
- **Ported from the TS sandbox** (`sandbox/src/*.ts`), which is now frozen
  (J-042). File headers say which TS file each one came from. A behaviour
  change goes here only, with a C# golden (`World.CellHash`, FNV-1a, in
  `TerraformTests.cs` / `ChemistryTests.cs`); don't port it to the sandbox.
- **ECS-ready (D9, `docs/adr/0009-*`).** New code keeps data apart from
  systems, reaches cells through accessors (`World.At`), prefers integer
  ids over strings in cell state, and changes shared state only through
  commands (casts, `EffectCommand` via `World.ApplyEffect`, rule switches).

## Changing it

- **The boat game vendors this package** from a `chem-core-X.Y.Z` tag (`docs/design/engine-in-boat-game.md`, phase
  2). Its asmdefs name nothing from our `Assets/` (no `Prototype.Analyzers` since 0.1.1); `dotnet build core
  -warnaserror` analyzes its sources. A new tag bumps `package.json`'s version, and that moves the valley isle's
  island-file manifest (`world/maps/valley-isle/island-file.json`, `ValleyIsleWorldTests`): rewrite it with
  `dotnet run --project core/Island.File -c Release -- <folder> --manifest`.

- Rule checks live in `Rules.Check.cs` / `Rules.CheckItems.cs`. Their
  messages started as the frozen sandbox's `validateRules`; no need to match it now.
- A new effect kind from the view goes in `Chem.EffectKind` and
  `World.ApplyEffect`.
- `S3776` (cognitive complexity) is the only warning allowed to stay; the
  four methods carrying it were ported from the TS and can be split freely.
  Everything else fails `dotnet build core -c Release -warnaserror`.

## Tests

`unity/Assets/Prototype/Chemistry/Tests/` holds NUnit 3 tests that run both in Unity's EditMode runner and
under `dotnet test core` (via the `core/Chem.<Module>.Tests` projects, `core/Chem.Tests.props`). A land test that
needs a World, the rules or `ChemistryTests` goes in its fixture's `*WorldTests.cs` half (`Chem.LandWorld.Tests`):
`Chem.Land.Tests` builds on `Chem.Land` alone, with `LandFolders` for the repo's folders. Run one with
`dotnet test core --filter "FullyQualifiedName~<Name>"`. Tests read the real
`rules/` folder through `ChemistryTests.RulesDir()`, and some read docs
(`docs/MODDING.md` examples must pass the checks). Every fixture is
`[Category("Unit")]` (a rule, a condition, an effect: at most a small made-up
world, tens of milliseconds a test) or `[Category("Simulation")]` (a world's
ticks, chunks, peers, generation); a test checks it. `dotnet test core --filter
TestCategory=Unit` runs the Unit ones in seconds (docs/TESTING_LAYERS.md).
A new fixture needs its category before it lands, or that test fails on dev.

Unity's NUnit is older than the one `dotnet test` uses, so a test can pass
under dotnet and still fail to compile in the Editor. One known case:
`Does.Contain(x)` takes only a string there. For a member of a list, use
`Has.Member(x)` / `Has.No.Member(x)`.
