# Golf clubs: shots, a player's ball, dropped holes

Andrew, 2026-11-28 (dictated): golf clubs you pick up, items like the others; with one in hand the shoulder buttons do
golf: one places a ball, one addresses it, and then the button is a meter, like a cast's charge, for the shot's power.
Another drops a hole at an aimed distance, seen from far off. His answers:

- **Clubs are the strokes, and they hit far**, like a normal club. **Spells still move the ball** as much as they do
  today, but **aren't strokes any more**: a nudge, a skilled player intervening.
- **Three clubs: driver, wedge, putter.**
- **Holes: both.** The course (`world/maps/valley/golf.json`) stays; anyone with a club can also drop a hole.
- **HORSE next, not now**: one player hits, the others must land inside a radius of where that ball stopped (a letter
  per miss). The core here is built so HORSE can sit on it (below), but HORSE isn't built.

This job is the design and the core (`Chem.Play.Golf`, the rules data and two small generic seams in Sim). The view
(the clubs' prefabs, the buttons, the meter, the flight's arc, the flags) is a later job; "What the view needs" below
is its contract. The words are in `docs/GLOSSARY.md`: **club**, **shot** (Andrew's "swing": *swing* is already a
gate's), **shot power**, **shot meter**, **addressing**, **player's ball**, **nudge**, **dropped hole**, **lip-out**,
**mode command**, a body's **heading** and **steps**.

## The clubs are items

Three rows in `rules/items.json`, no `use` (the core needs none: golf reads its own table, so `Items.cs` and its checks
don't change): `golf-driver`, `golf-wedge`, `golf-putter`, each with a name, a mass and an `srd` line saying they're
ours, not the SRD's. Carried, dropped and thrown as any item is (`Carryable`, `NetItem`): the core never knows who holds
what, so a shot names its club and the view sends only the club in hand.

They stand in the **game house**'s rack by each map's spawn (`docs/design/game-house.md`; Andrew, 2026-11-28, which
replaced the first plan of rows by the course's tee): the valley's `things.json`, chunk (4, 5), six cells south of the
spawn; the hills' `map.json` `"things"`; the Scale Island's are the valley's, through its bake. **Four sets** (Andrew,
2026-11-28: "Let's have four of each kind of club. Four sets."), each club a single item; take one and put it back as
any item. The valley's rows moved the nine's golden (`ChunkGenTests.NineGolden`, which
`ScaleIslandTests.TheMiddleChunksAreTheNines` asserts too) and `ThingTests.TheValleysThingsLoadAndFitTheRules` (25
things to 28 for one set, 37 for four), in the commits that added them; where they lie is in the game house's doc.

**How they look** (Andrew, 2026-11-28: "a quick pass on looks. Colors. Head size"): a grey metal shaft, and a colour
per kind on the grip and on a band above the head (`Plans/ClubLooks.cs`): **driver red, wedge blue, putter yellow**,
none of them grass. The heads are about one and a half times a real club's, to read from 10 m: the driver a big
rounded wood in a dark red, the wedge a lofted chrome blade, the putter a flat graphite mallet with a yellow sight line
and face stripe. Each reaches out to the toe from the shaft, its face along the aim (`ItemBuilder`). The hint line
names the club in its colour.

A club's flight is golf's rules, `rules/sim.json` `golf.clubs.<item id>`, whole numbers in cells and ticks:

| club | `carry` | `roll` | `air` | `loft` |
|---|---|---|---|---|
| `golf-driver` | 120 (180 m) | 20 (30 m) | 4 | 16 |
| `golf-wedge` | 20 (30 m) | 2 | 2 | 24 |
| `golf-putter` | 0 | 16 | 0 | 0 |

- `carry`: cells in the air at full power; `roll`: cells rolled after it lands (or from the start, with no carry), at
  full power. A shot of power p goes `carry × p / power` in the air and `max(1, roll × p / power)` on the ground
  (whole-number division; `golf.power` is 100).
- `air`: the cells it goes each tick in the air (driver 2 s for a full carry at 6 ticks a second); on the ground every
  club-hit ball goes `golf.rollSteps` (2) cells a tick. A nudged ball goes one cell a tick, as every ball did.
- `loft`: the arc's highest point in height steps (0.5 m), for the view only (the core's flight is flat: it carries
  over water and hills and turns back off rock and walls, as a body always has).

Golf-wide, beside the old keys: `power` 100 (the top of the shot meter), `rollSteps` 2, `holeSpeed` 6 (a lip-out above
it). They were added to the base `sim.json` by hand, as every golf number before them (`abbe47c3` added `cupReach`):
the rules MCP's `tune` changes existing `sim` numbers but can't add new ones. Golf reads them from the rules in force
through `Rules.ToJson()` (`GolfClubs.Of`, cached per rules on the mode), so `GolfParams` in Sim's `RuleModes.cs` didn't
change; a `Rules.Section(name)` read would be cheaper, a small Rules change left for when another mode wants it. `Rules.Check` holds them (each is a
number from 0) and `tune` can change them from now on, e.g. `tune golf.clubs.golf-driver.carry 140`.

So the driver at full power carries 180 m and runs on 30 m (210 m, a decent amateur drive; 5 s in the air at 4 cells
a tick), the wedge drops 30 m out and stops within 3 m, the putter rolls up to 24 m and less up a slope. All distances
are straight-line cells (1.5 m), whatever the aim (below).

**A ball keeps its own chunks active** (Andrew, 2026-11-28: "Sim keeps the ball active"). The first cut capped the
drive at 64 cells, because a ball leaving the active chunks was out of bounds and only a character's reach kept chunks
active. Now every moving body counts as a character for the chunk plan (`World.WithMovingBodies`, added by
`ChunkPlanner.Plan` and `ChunkStreaming.Plan` to the characters they're given), with the same reach and keep, so a drive
or a frisbee keeps the land ahead of it active with nobody near and lets it go once it rests. It's deterministic and in
the checksum where chunk activity always is: the plan is made on the host (or in solo) from the world's own body state
and travels as chunk switches (`TickBatch.Chunks`), which every peer and joiner applies at the same tick; the body
itself is in its mode's slot. Out of bounds for a player's ball is now the world's edge or land that isn't there (not
active, which a moving ball's own reach prevents); water is a lost ball as before. The open world's planner
(`OpenWorldPlanner`, by layer) doesn't add bodies yet: golf is played on bounded maps.

## Commands: mode commands on their own channel

A shot is a command into the core, sent by the view as an intent to the host, stamped for a tick and run by every peer
in the same batch (lockstep). No existing command fits: a cast names a spell (and the host clamps its charge to the
spell's), a room act is refused in a Locked room, kept for undo and hashed as an act, and every other command is the
Hold's or the world's own. So Sim gets one generic seam (its own commit, `feat(sim): mode commands`):

- `ModeCommand` (`Runtime/WorldModeCommand.cs`; named so the module map counts it with `WorldMode.cs`, not the rules'
  `Mod*` files): the mode's name, a kind, the player, a word and up to 16 whole numbers.
- `TickBatch.Modes`, run after the strikes; `World.ApplyMode(command)` gives it to the first installed mode whose
  `WorldMode.Apply(ModeCommand)` takes it (a world without the mode ignores it).
- `ModeChannel.Of(player)`: the "modes" lockstep channel. The host names the player (a peer's own say is never
  trusted), as for casts. A frisbee's throw and a bowl will use the same channel.

Golf's commands (`GolfCommands` builds them; mode "golf"):

| kind | word | numbers | what it does |
|---|---|---|---|
| `place` | | x, y | puts the player's ball on that cell (open, dry, active ground), starting a new card: 0 strokes. A second place moves it |
| `shot` | club id | ball x, ball y, hx, hy, power | hits the ball on that cell (the player's own, or the course's ball on its turn) with that club, on the heading (hx, hy) at that power |
| `hole` | | x, y | drops the player's hole on that cell (open, dry, active ground), moving their last one |
| `lift` | | | picks the player's ball up |

A refused command (not their ball, a ball still moving, an unknown club, a cell under water) changes nothing and says
why in the log once, so every peer refuses it the same. **Addressing** the ball (the "tee up" button) is the view's
stance and isn't a command: it changes nothing shared. Where the shooter stands isn't checked (as a cast's cell isn't):
the view only offers a shot within reach of the ball. **Default, not yet asked: no check that the shooter stands near
the ball.** The core could check it (`world.Stands`), at the cost of a stand on every peer before every shot.

## The ball's flight: bodies get a heading and steps

A body went the four ways only, a cell a tick. A shot aimed anywhere needs any way, and a drive needs more than a cell
a tick. Both are generic (a frisbee flies on a heading, a bowling ball rolls down a lane faster than a cell a tick), so
they're a Sim body feature in their own commit (`feat(sim): bodies on a heading`):

- `Body.Hx`, `Hy` (a whole-number heading) and `Err` (where it is between cells): `body.Launch(hx, hy, roll, carry)`
  sends it along the line, one cell at a time on the line's cells (8-connected, Bresenham), so a shot east-north-east
  goes two cells east for every one north. A body launched the old way (`Launch(dir, ...)`) keeps `Hx = Hy = 0` and
  steps as before, byte for byte (every golden but golf's own is unchanged).
- Turning back off rock turns the heading round. Running on downhill when it slows is the four ways, as before (the
  heading is dropped).
- `Body.CarryFrom` is the carry it was launched with, so the view can draw the arc (how far along the flight is).
- `WorldMode.BodySteps(body)`: the cells a body goes each tick it moves (default 1). Golf answers the club's `air`, or
  `golf.rollSteps` on the ground, for a club-hit ball, and 1 for a nudged one. Each step is the old step, so a ball
  checks the water, the holes and the bounds at every cell it passes.

**Distances are metres** (Andrew, 2026-11-28: "measure in metres"). A heading launch's roll and carry are given in
cells of straight-line distance and converted once, at launch, into the line's steps: steps = round(cells × the
heading's longer side / its length), whole numbers only (`Body.StepsFor`: an integer square root, then rounded), so 10
cells' roll is 10 steps east, 7 steps north-east (9.9 cells) and 9 steps of a two-by-one line (10.06 cells). I changed
the carry budget, not the stepping: the step stays one cell of the line, so the ground's costs (a cell and the climb a
step, the drop paid back) and every check at each cell are as they were, and the conversion is one place. A climb on a
diagonal costs the same per step as on a straight, a little cheaper per metre; too small to feel.

## Balls, strokes and holes

- **The course's ball** is the one there's always been: on the course's tee from `golf.json` (or placed by an act),
  anyone's to play, turn about (`turnTicks`, as before). A club's shot at it is a stroke on the course's card.
- **A player's ball**: one each, `GolfState.Balls`, in the order they were first placed, keyed by the player's id. Placed
  with `place`, hit only by its owner, its strokes its own. HORSE needs exactly this.
- **Strokes**: one per shot. A spell's nudge isn't one (it was), takes no turn and changes no owner. A ball lost in water
  or out of bounds goes back to where it was last hit from (the course's ball: its tee, as before), a stroke's penalty,
  whoever sent it there. **Default, not yet asked: a nudge into the pond costs the ball's owner the stroke.**
- **Out of bounds**: the course's ball keeps to the course's box (`margin`), as before; a player's ball to the world:
  its edge, or land that isn't there, is out (its own reach keeps the land ahead of it active).
- **Holing**: any ball holes in any hole: the course's (its own ball exactly on it, as before; anyone else's within
  `cupReach`) and every dropped hole (within `cupReach`). A ball with more than `holeSpeed` cells of roll left when it
  reaches one lips out and runs on. Holing logs "Ana holed out in 3" and raises the **holed** event (fireworks,
  `World.Triggers.cs`) for the ball's owner. The holed ball stays in its hole until its owner places or lifts it.
- **Dropped holes**: `GolfState.Holes`, one each (keyed by the player), in the order first dropped. Not on water,
  rock, a ball or the course's tee. **Default, not yet asked: a dropped hole takes anyone's ball** (the view may still
  colour it by its owner).
- **Turns** stay for the course's ball only: a player's ball is always its owner's turn.

## The save and the hash

All golf's, in its slot (nothing in `World.Save.cs` or the casts checksum code changes):

- `"golf"`: the course's row as before, with the body's heading, error, carry-from and club appended only when it has
  them, so a course played only with spells saves and hashes as it did.
- `"golfBalls"`: `[owner, x, y, dir, roll, carry, age, hx, hy, err, carryFrom, strokes, holed, fromX, fromY, club]` a
  ball, in order; `"golfHoles"`: `[owner, x, y]` a hole. Written only when there are any.
- The casts checksum text: `|g...` (the course) as before, then `|b...` a ball and `|h...` a hole, only when there are
  any, so every hash of a world without them is unchanged.
- The dragon's start keeps the course only. A chunk the dragon puts back puts the course back (as before) and takes
  away any player's ball and dropped hole on it (there were none at the start).
- A joiner gets it all in the snapshot (golf's slot is in the checksum), so a joiner arriving mid-flight steps the same
  ball on from the same cell, heading, error and steps.

## What the view needs (the contract for the view job)

- **Which items are clubs**: `GolfClubs.Of(rules)` (`Runtime/Golf/GolfClubs.cs`): id to `GolfClub` (`Carry`, `Roll`,
  `Air`, `Loft`), from `sim.json` `golf.clubs`. A held item whose id is a club turns the shoulder buttons over to golf.
- **The buttons** (a proposal; the view job settles it with Andrew): the same for all three clubs. One bumper places
  the ball at the wizard's feet (or lifts it if it's already there); the other addresses the ball (stand beside it,
  aim with the stick or mouse), then held fills the shot meter and released shoots; a trigger held runs an aim marker
  out from the wizard (the distance) and released drops the hole there.
- **The shot meter**: shot power from 1 to `golf.power` (100). Its fill time is the view's feel (beside the cast's
  charge in `Settings/CastFeel.asset`), not a rule: it only decides the number sent.
- **Sending**: `GolfCommands.PlaceBall(player, x, y)`, `Hit(player, club, ballX, ballY, hx, hy, power)`,
  `DropHole(player, x, y)`, `LiftBall(player)`, requested on `ModeChannel.Of(...)` (registered beside the others in `NetChem`, the same order on
  every peer; solo runs them in its batch). The heading is any whole-number vector, say the aim's cell offset times
  some scale; the core keeps it as sent (each part from -1024 to 1024).
- **Drawing the flight**: each ball is a `Body`: its cell, `Carry` and `CarryFrom` (the flight's progress), the
  club's `Loft` (height = loft × 4 × p × (1 − p), p the progress) and its steps a tick (the club's `Air` or
  `golf.rollSteps`) to ease between ticks. `world.Golf()` has the course, `Balls` and `Holes`.
- **The holes' far-off markers**: the course's hole and every dropped hole get a flag with a tall beam that stays
  visible from far (say from 150 m), coloured by its owner's look. View only.
- **Logs**: the shot, a lip-out, a lost ball, holing out, a refusal: the view shows them as it shows golf's now.
- **The events**: `GolfMode.BallShot`, `BallStopped`, `BallHoled` (below) are there for the view too (a camera that follows
  your ball, a chime).
- **The call sites that change**: none fail to compile: `world.Golf()`, `ApplyGolf`, `GolfWaiting` and `GolfState`'s
  ball members (now properties over `GolfState.Course`) stay. What changes in behaviour, for the view job to fix and see
  in the Editor (not run here): `ProbeGolf` ("a_stroke_counts" after a Gust, and its loop of Gusts until holed) and
  `ProbeCup` ("a_bolt_moved_it" checks strokes) assume a spell is a stroke; `GolfCourse`'s HUD says "hit the ball with
  any spell" and its arc (`Flight`) is sized by `ThrowCarry`, not a club's carry; the players' balls and dropped holes
  aren't drawn at all yet.

## The view (built 2026-11-28)

Golf's view is its own folder and assembly, `Scripts/Golf/` (`Prototype.Golf`, above `Prototype.Modes`; nothing
references it: the grid adds `GolfClubPlay` as a grid add-on and makes `GolfCourse` through `ChemGrid.GolfShow`). The
game house is `Scripts/Games/` (`Prototype.Games`).

### The button map

While the local wizard holds a club (an item whose id is in `GolfClubs`), the shoulders are golf's, the same for all
three clubs. `PlayerControls.ShouldersTaken` switches off the shoulder and mouse bindings of the hands (thrust, throw,
sweep), the debug layout's cast, radial and next spell, the roll on LT and the throw on the right mouse button; golf
reads the buttons with its own actions. Letting go of the club gives them back.

| | pad | keys and mouse | what it does |
|---|---|---|---|
| Ball | RB | Q | puts your ball down a cell and a half ahead (a new card: 0 strokes), or picks it up when it lies within 3 cells and isn't moving or holed |
| Shot | RT | left click | addresses the ball within 3 cells (yours, else the course's on its turn): aim with the camera, a line on the ground as far as the shot would go; press again and hold: the **shot meter** fills to full in 1.4 s (the metres it would go beside it); let go to hit |
| Hole | hold LT | hold right click | a marker runs out ahead from 3 m at 35 m a second up to 150 m, its distance shown; let go to drop your hole there |
| Back | B (Circle) | B | steps back from the ball, or stops the hole's marker (addressing, charging or aiming a hole) |

Walking more than 6 cells from an addressed ball steps back. G still throws the club and E / X drops it. **B is golf's
only while you address a ball, charge a shot or aim a hole** (Andrew, 2026-11-28: "Let's make B on the controller back
away from the ball. That will be more intuitive"; it was LB): then `PlayerControls.BackTaken` switches off B's other
jobs, the pad's B throwing what's in hand and B (pad and key) cancelling a cast, until B is let go after the step back,
so the same press never also throws. Free with a club in hand, the pad's B throws it as it throws any item (hold:
harder). LB is unbound while a club is in hand (it's among the shoulders golf takes; before clubs it was the left
hand's throw, or the debug layout's radial), so it does nothing; giving it back would cast with a club in hand.
`GolfBackTests` (EditMode) holds the bindings; the `clubs` probe steps back with B on a virtual pad and keeps the club,
then, free, throws it.

The hints (under the cast bar's place, `PadGlyphs` names the pad's buttons) and the Esc menu's Controls page say all
this. Why this map: the triggers are the charged ones, as a cast's are, so the shot and the hole's distance are held on
triggers; the bumpers are taps; B, the pad's usual back, steps back.

### What it sends

`GolfCommands` on the `"modes"` channel: online `IPeers.RequestMode` (`NetChem` registers `ModeChannel.Of` after the
other channels, the same order on every peer; the host names the player), solo run on the grid's world between ticks
(`World.ApplyMode`, held while a staged tick is under way). The heading is the camera's aim on the ground times 1000;
the power is the meter's share of `golf.power`, at least 1.

### Drawing

- Every player's ball in its owner's colour (a hash of the name), on its club's arc while it carries (height =
  `Loft` x 0.5 m x 4p(1 - p), p = 1 - `Carry` / `CarryFrom`), eased between ticks; a holed one sinks into its hole.
- The course's ball on the same arc when a club hit it (the old throw's when a spell did).
- Each dropped hole: a cup, a pole and a flag in its owner's colour. Every hole (the course's too) has a beam, a 60 m
  additive column, faint within 12 m and full from 60 m, as wide as 0.8% of the camera's distance (1.2 m at 150 m), so
  it reads as a few pixels out to the edge of view.
- The HUD's line: the course's (it now says to take a club from the game house; a spell only nudges) when you're by
  the course, and each player's strokes ("Ana: 3 strokes", "Bo: in, in 4"). The shot meter is drawn like the cast bar.
- The club in hand: grip in the hand, head hanging a little ahead; addressing, its head down by the ball; charging,
  swung back with the meter; a quick swing through after the shot. Only on the local screen: on others a club rides in
  its holder's hand as any item does.

### Seen working

The `clubs` probe (`tools/probe.sh clubs`; the map is `unity/Temp/map`'s), on the valley, the rolling hills and the
Scale Island: the house and its rack, the driver taken (shoulders golf's, the hints), a ball put down, addressed, the
meter filled, a drive of 200 m or so for one stroke (past the old 64-cell cap), a hole dropped six cells on and putted
in with the putter, then a new ball nudged by Gust of Wind without a stroke. On the hills the drive crossed the
torus's east seam (the ball wraps: bodies step with `FoldX`/`FoldY`) into land that wasn't active when it was hit
(its own reach made it so, through `ChunkPlanner.Plan`, which solo and the host both use; `OpenWorldPlanner` is used
only in tests). `golf` and `cup` now check that a spell's nudge is no stroke.

## HORSE on it, later

HORSE is a mode of its own (`HorseMode`, installed after golf), with its own slot (the order of play, the target and
its radius, the letters), that:

- listens to golf's events: `GolfMode.BallShot` (who hit, which ball), `BallStopped` (a player's ball came to rest after a
  shot, with its cell) and `BallHoled`. They're plain C# events on the mode, subscribed when HORSE is made for a world,
  so a joiner's HORSE (made by `MadeFor`, in the same order) hears the same; they carry no state of their own;
- sets the target where the leader's ball stopped, and for each other player's next stop measures it against the
  radius, adding a letter on a miss;
- uses golf's commands as they are (each player's own ball, placed and hit by them). Golf is installed first and takes
  its own commands (the first installed mode whose `Apply` takes one has it), so HORSE never sees a shot before golf
  plays it: refusing a shot out of turn needs one small golf hook then (`GolfMode.MayShoot`, a `Func<string, bool>` a
  mode on top sets), a golf change only.

Nothing in Sim needs to change for it.

## What it cost

This job was also the proof that the mini-game split (D22) pays. The ledger, from `git diff --numstat` per commit and
`tools/workers/gates.sh` timed per commit (`GATES_FILES` = the commit's files, the Mac, 2026-11-28: build, format and
the chosen core tests; the Unity side, its compile, EditMode tests and probes, is the same on either tree).

### In short (core and view)

| | the core (the `golf-clubs` branch) | the view (this job, 10 commits) | together |
|---|---|---|---|
| golf's own folders | `Runtime/Golf/` and its tests | `Scripts/Golf/` (909 lines), `Scripts/Games/` (175) | |
| code files outside them | 6 Sim (`TickBatch`, `WorldModeCommand`, `WorldMode`, `World.Bodies`, `Body`, `ChunkStreaming`: mode commands, a body's heading and steps, a moving body's reach), the kit | 9: `ItemBuilder`, `RuleIds`, `IPeers`, `SoloPeers`, `NetChem`, `PlayerControls`, `ItemHolder`, `ControlsMenu`, and Sim's `WorldThings` (a generic seam, its own commit) | 16, every one a recipe's place or a generic seam |
| data outside | `rules/items.json`, `rules/sim.json` | the valley's `things.json`, three `map.json`s, the valley's `ground.json` | |
| tests and probes outside | the kit, a rules golden | goldens and counts (`ChunkGenTests`, `ThingTests`, `NetworkIdTests`), assembly and add-on lists, `ProbeGolf`, `ProbeCup` | |
| core gate a landing | 49 to 135 s for golf and the seams, 273 s for the rules | 71 to 101 s for the view's commits; 140 s for map data and the Sim seam | was ~206 s for every core change |

The old way (`7bc9c814` and before): the same view files, but golf's command would have been Sim's and Lockstep's
(`TickBatch.cs`, `LockstepChannels.cs`, `World.Play.cs`, a golf command), each landing the whole suite (~206 s), and
the next mini-game would have added its own command, channel and `IPeers` member again; now a frisbee takes
`ModeCommand`, `RequestMode`, `ShouldersTaken`, a heading, steps a tick and a ball's reach as they are.

The core's commits are below ("Per commit"); the view's are under "The view's commits".

### Per commit

| commit | where | files | + / − | gates `modules.mjs choose` picked | gate |
|---|---|---|---|---|---|
| `docs: golf clubs design and words` | docs | 2 | 223 / 7 | none (docs; GLOSSARY.md is read by Rules and Sim tests: their run) | lint only |
| `feat(sim): mode commands for world modes` | Sim (`TickBatch.cs`, `World.Bodies.cs`, `WorldMode.cs`, new `WorldModeCommand.cs`) | 4 (+1 meta) | 97 / 6 | runtime-sim and runtime-sim-modes: Sim, Lockstep, Play, Golf, Hold.Runner and Rules.Mcp tests in full (Rules.Mcp for ModeCommandTests' file), the rest the Unit smoke | 135 s |
| | its tests (`ModeCommandTests.cs`, the kit's `Stamp.Modes`) | 2 (+1 meta) | 90 / 1 | | |
| | tools (`modules.json`) | 1 | 1 / 1 | | |
| `feat(sim): bodies on a heading, steps a tick` | Sim (`Body.cs`, `World.Bodies.cs`, `WorldMode.cs`) | 3 | 74 / 11 | runtime-sim-modes: the same six in full, the rest the smoke | 115 s |
| | its tests (`BodyHeadingTests.cs`) | 1 (+1 meta) | 102 / 0 | | |
| `feat(rules): golf clubs as items, their flight` | rules (`items.json`, `sim.json`) | 2 | 12 / 1 | rules: every project that reads the rules (13 of 14) in full | 273 s |
| | a rules golden (`ComponentTests.cs`) | 1 | 1 / 1 | | |
| `feat(golf): clubs, players' balls, dropped holes` | Chem.Play.Golf (`Golf.cs`, `GolfMode.cs`, new `GolfClubs.cs`) | 3 (+1 meta) | 517 / 81 | runtime-golf, tests-golf: Chem.Play.Golf.Tests in full, the rest the smoke | **65 s** |
| | its tests (`GolfClubTests.cs`, `GolfJoinTests.cs`, `GolfTests.cs`, `BallInCupTests.cs`) | 4 (+1 meta) | 329 / 24 | | |
| `docs: golf clubs' cost, the seams in minigames` | docs | 3 | 121 / 21 | none | lint only |
| `feat(sim): a body's heading paid in metres` | Sim (`Body.cs`) | 1 | 27 / 2 | runtime-sim-modes: Sim, Lockstep, Play, Golf, Hold.Runner and Rules.Mcp tests in full, the rest the smoke | 128 s |
| | its tests (`BodyHeadingTests.cs`) and golf's golden (`GolfClubTests.cs`) | 2 | 21 / 6 | | |
| `feat(sim): moving bodies keep their chunks active` | Sim (`ChunkStreaming.cs`, `World.Bodies.cs`; a comment in `TickBatch.cs`) | 3 | 31 / 13 | runtime-sim and runtime-sim-modes: the same six in full, the rest the smoke | 107 s |
| | its tests (`BodyHeadingTests.cs`) | 1 | 25 / 0 | | |
| `feat(golf): a real drive, kept active as it flies` | rules (`sim.json`: the driver) | 1 | 1 / 1 | rules: every project that reads the rules (13 of 14) in full | 173 s |
| | golf's tests (`GolfClubTests.cs`, `GolfJoinTests.cs`) | 2 | 67 / 21 | | |
| `merge: dev's mode slots and dragon mode into golf clubs` | conflicts in comments only (`WorldMode.cs`, `TickBatch.cs`, the package `CLAUDE.md`) and two adjacent virtuals (`Apply(ModeCommand)` beside dev's `Apply(DragonCommand)`) | 3 | | | |
| `docs: golf clubs' long drive, metres, the merge` | docs | 1 | this update | none | lint only |

After the merge onto dev (047951fe) the golf gate is **49 s** (`GATES_FILES` = golf's three source files: Chem.Play.Golf.Tests
in full, the rest the smoke; now 15 projects with Chem.Play.Dragon's).

Nothing in Chem.Play (the Hold), the view (`Scripts/`), `world/` or any other project changed.

### The view's commits

Lines are + / − without `.meta` files. "Golf's own" is `Scripts/Golf/` (and, for the house, `Scripts/Games/`).

| commit | where | files | + / − | core tests `modules.mjs choose` picked | gate |
|---|---|---|---|---|---|
| `feat(golf): the clubs' items and rack rows` | world/ (`valley/things.json`; the hills' `things.json`, gone two commits on) | 2 | 17 / 1 | world data: every project (15) in full | ~140 s (not timed: as the game house's) |
| | Editor builder (`ItemBuilder.cs`: the clubs' shapes), `Plans/RuleIds.cs` (`ItemIds`) | 2 | 37 / 1 | | |
| | tests: `ChunkGenTests` (the nine's golden), `ThingTests` (counts), `NetworkIdTests` (the prefabs' hashes) | 3 | 6 / 3 | | |
| | `.gitignore` (undone two commits on) | 1 | 2 / 0 | | |
| `feat(net): world modes' commands through IPeers` | World/ (`IPeers.cs`, `SoloPeers.cs`), Net/ (`NetChem.cs`) | 3 | 12 / 2 | Scripts/: Rules.Mcp.Tests in full, the rest the Unit smoke | 71 s |
| | tests (`PeersTests`: the fake's member) | 1 | 1 / 0 | | |
| `feat(golf): club buttons, shot meter, balls, holes` | **golf's own view** (`Scripts/Golf/`: `GolfClubPlay` and its Hud and Pose, `GolfCourse` and its Players, the asmdef) | 6 | 909 / 0 | the same as the last | **101 s** |
| | Modes/ (`GolfCourse.cs` moved out to Golf/) | 1 | 0 / 153 | | |
| | input (`Kit/PlayerControls.cs`: `ShouldersTaken`) | 1 | 24 / 2 | | |
| | Player/ (`ItemHolder.cs`: its hint) and Shell/ (`ControlsMenu.cs`: four rows) | 2 | 7 / 2 | | |
| | probes (`ProbeGolf`, `ProbeCup`: nudges; `ProbeScenarios`' text; the probes' asmdef) | 4 | 22 / 16 | | |
| | tests (`GridAddOnTests`, `PeersTests`' assembly list, the tests' asmdef) | 3 | 4 / 3 | | |
| `feat(games): the game house and its rack` | **the house's own view** (`Scripts/Games/`: `GameHouse`, the asmdef) | 2 | 175 / 0 | world data (`map.json`): every project in full | 140 s |
| | world/ (three `map.json`s' `games` block) | 3 | 6 / 3 | | |
| | tests (`GameHouseTests`; `GridAddOnTests`, `PeersTests`, the two asmdefs) | 5 | 53 / 3 | | |
| | docs (`game-house.md`, the glossary) | 2 | 64 / 0 | | |
| `test(probes): the clubs probe, on any map` | probes (`ProbeClubs`, `ProbeScenarios`) | 2 | 364 / 0 | Scripts/: Rules.Mcp.Tests, the smoke | as `feat(golf)`'s |
| `feat(sim): a map's own things in its map.json` | **Sim** (`WorldThings.cs`) | 1 | 14 / 1 | runtime-sim: 14 projects in full, the smoke | 142 s |
| | its tests (`ThingTests`) | 1 | 18 / 0 | | |
| `fix(golf): the hills' rack lives in their map.json` | world/ (the hills' `map.json`), `.gitignore`, `ThingTests` | 3 | 16 / 3 | world data: every project | as `feat(golf): the clubs'` |
| `style: golf's comments as names, drives past trees` | golf's view, the house, `ProbeClubs`, `ItemBuilder`, `GameHouseTests`; Sim (`WorldThings.cs`: a comment) | 8 | 9 / 22 | runtime-sim: as `feat(sim)` | as `feat(sim)` |
| `fix(games): the valley's ground baked from its map.json` | world/ (the valley's `ground/ground.json`: its inputs hash; `map.json` is a bake input, `MapInputs`) | 1 | 1 / 1 | world data: every project | as the game house's |
| `docs: the clubs' view, the game house, the ledger` | docs (`golf-clubs.md`, `game-house.md`, `minigames.md`, `ARCHITECTURE.md`, `Scripts/CLAUDE.md`) | 5 | this update | none | lint only |

**Every file outside golf's own folders, and why:**

- `ItemBuilder.cs`, `RuleIds.cs`: every item's prefab is built there and every rule id is named there (the
  "Where new things go" recipe for a thing to carry); the clubs are items like any other.
- `IPeers.cs`, `SoloPeers.cs`, `NetChem.cs`: the view's one door to the host has a member per kind of intent, and no
  door carried a world mode's command. `RequestMode` is generic (a frisbee's throw takes it as it is), the channel
  registered once beside the others.
- `PlayerControls.cs`: the shoulders are bound there for the hands and the debug layout; a mode needs a way to take
  them while it's in charge. `ShouldersTaken` is generic, as `OfferPad` (the Hold's offer) is for the d-pad.
- `ItemHolder.cs`: its hint named the right mouse button for a throw, which a club takes for the hole.
- `ControlsMenu.cs`: the controls page is one table.
- `Modes/GolfCourse.cs`: moved out to `Scripts/Golf/`, nothing else in Modes changed.
- `WorldThings.cs` (Sim): a generated map not baked whole keeps only `map.json` in git and its bake deletes
  `things.json`, so the hills had no place for things; reading a map's own things from `map.json` is generic (any
  such map, any thing). Its own commit, with its tests.
- world/ (`things.json`, three `map.json`s, the valley's `ground.json`): the game house's place and its rack are map
  data by design; the valley's `map.json` is an input of its baked ground, so its hash moved (Prototype > Bake Map
  Data, the same ground).
- The probes (`ProbeGolf`, `ProbeCup` changed meaning: a spell nudges), the tests that pin goldens, counts,
  assemblies, add-ons and network prefabs, and the asmdefs that reference the two new assemblies.

**On the old tree** (`7bc9c814` and before): the view's layout was already the layers' (`IPeers`, `GridAddOn`,
`PlayerControls`, `Modes/GolfCourse.cs`, `NetChem`, `ControlsMenu`), so the view's own files would have been the
same few, but in `Modes/` (no `Golf/` assembly: golf's view sat beside the Hold's and the dragon's, and a change to it
recompiled `Prototype.Modes` and everything above it: Chat, Shell, the probes, the tests). What differs is the
command: with golf in Sim, a shot needed its own `GolfShotCommand`, a list in `TickBatch.cs`, a channel in
`LockstepChannels.cs` (the Lockstep module) and `World.Play.cs`'s apply, so `IPeers` would have grown a
`RequestGolfShot` (and the next mini-game its own again), and every one of those core files ran the whole suite
(about 206 s). The game house's rack on the hills would have needed the same `WorldThings` seam either way. Estimate:
the same 20 or so view files, plus 4 core files (`TickBatch.cs`, `LockstepChannels.cs`, `World.Play.cs` and a golf
command file) at 206 s each landing.

The gates were timed with `GATES_FILES` set to each commit's files, on the Mac with the Editor open, before the
ground's inputs were baked again: each run had that one failing test (`GroundPackWorldTests`), which doesn't change how
long it takes. A gate run with its six test workers beside an open Editor took the Editor down once on this Mac
(16 GB); `dotnet test core -m:1` alone didn't.

### Outside golf, its tests, the rules and the docs

- **`TickBatch.cs`, `WorldModeCommand.cs`, `WorldMode.cs`, `World.Bodies.cs` (Sim): the mode commands.** No command
  reached a mode with a player's input: casts name a spell and clamp the charge, room acts are refused in a Locked room
  and kept for undo. One generic list in the batch and one virtual is the seam; the lockstep channel lives beside the
  command, so `LockstepChannels.cs` (the Lockstep module, which runs every project) didn't change.
- **`Body.cs`, `World.Bodies.cs`, `WorldMode.cs` (Sim): a heading and steps a tick.** A body went the four ways a cell a
  tick; a shot aimed anywhere and a drive at 4 cells a tick need both. A Dir-launched body steps byte for byte as before
  (every golden outside golf held, and golf's own course goldens too).
- **`Body.cs` (Sim): distances in metres.** A heading's roll and carry convert to the line's steps at launch
  (`StepsFor`), so the step itself didn't change again.
- **`ChunkStreaming.cs`, `World.Bodies.cs` (Sim): a moving body keeps its chunks active.** The chunk plans are Sim's
  (every peer applies their switches) and only Sim knows the modes' bodies, so this is Sim by nature; it's generic (any
  mode's moving body) and a frisbee gets it free. The plan is still made only on the host and sent as chunk switches, so
  nothing new enters the checksum.
- **`LockstepKit.cs` (the late-join harness):** `Stamp.Modes`, so a mode's join tests can stamp mode commands.
- **`ComponentTests.ComponentBitsMatchTheSandbox`:** its golden hashes every item id, so three new item rows move it
  (`b4bce67a` to `3425847a`); the bits themselves are unchanged (the clubs have no components).
- **`modules.json`:** the comment naming the modes' seam files.
- **Not touched, on purpose:** `world/maps/valley/things.json` (the clubs' places): the nine carries the valley's things
  into its chunk goldens, so it's the view job's, with the prefabs (above). `RuleModes.cs`/`GolfParams` (golf parses
  its new numbers itself), `Items.cs` (the clubs need no `use`), `World.Save.cs` and the casts checksum code (all in
  golf's slot).

### Before the split: the same feature on the old tree

At `7bc9c814` golf was Sim's: `Runtime/GolfSystem.cs` (the ball's own step, its save and text), `Runtime/Golf.cs` (the
state and `GolfParams`), saved from `World.Save.cs` (`GolfSystem.Save`), its start kept in `World.Dragon.cs`
(`startGolf`), its text in `World.Combos.cs`' casts checksum, its reads in `World.Play.cs`; there were no modes, no
bodies and no lockstep kit, and `modules.json` mapped every `Runtime/` file to runtime-sim, "everything". The same
feature would have touched:

- `GolfSystem.cs`, `Golf.cs` (the clubs, the players' balls and holes, the heading and steps in golf's own step);
- `World.Dragon.cs` (a start of the course alone, and a chunk reset that drops the players' balls);
- a golf command list in `TickBatch.cs`, its channel in `LockstepChannels.cs` and `World.Play.cs`'s `ApplyGolfShot`
  (no generic command: the next mini-game would add its own again);
- `World.Spells.cs`/`RaiderSystem.cs` only if the nudge's call changed (it can stay inside `GolfSystem`);
- tests: `GolfTests.cs` (in Chem.Play.Tests then), `LateJoinTests.cs` (golf's joins, with its own harness, in the
  Lockstep tests), `BallInCupTests.cs` (in Rules.Mcp.Tests), `ComponentTests.cs`, and the new club tests in one of
  those projects;
- the same rules rows.

Every one of those code files is runtime-sim, and every core change then ran the whole suite, about **206 s** a
landing (the figure for that tree; the whole suite measured here, the rules commit's run, was 273 s on this Mac). So:

| | before (estimate) | now (measured) |
|---|---|---|
| golf's code and tests | 206 s, everything | 65 s, golf's tests and the smoke |
| the command seam | 206 s, in Sim and Lockstep (and again for the next mini-game) | 135 s, once, generic |
| the body's heading and steps | inside golf's 206 s | 115 s, once, generic |
| the rules rows | the whole suite | 273 s, the whole suite (rules are read by everything, both layouts) |
| code files outside golf | none could be: all 6 (`GolfSystem.cs`, `Golf.cs`, `World.Dragon.cs`, `World.Play.cs`, `TickBatch.cs`, `LockstepChannels.cs`) were Sim or Lockstep | 5 Sim files, for two seams any mini-game reuses, and the kit |
| test projects whose files changed | 3 (Chem.Play, Chem.Lockstep, Rules.Mcp) and the rules' | golf's, the Sim tests' two new fixtures, the kit and the rules' golden |

The long drive and metres would have cost the same Sim files on the old tree too (a ball's reach is Sim's either way;
there golf's own step would have taken the metres), each landing the whole suite. Dev's dragon becoming its own mode
(047951fe) doesn't change the estimate: the old tree's `World.Dragon.cs` was Sim then, and the new layout's golf never
touched the dragon.

Each later golf change (HORSE, a club's tuning in code, the view's needs) lands on the 65 s gate, where before it was
206 s; a frisbee or bowling game gets mode commands, a heading and steps without touching Sim.
