# The game house

Andrew, 2026-11-28 (dictated): "Let's just create like a game house type thing which is a little building with a
bunch of like things you can grab and play with, golf clubs for now, maybe more things in the future."

A **game house** (`docs/GLOSSARY.md`) is a small open shed near a map's spawn with a **rack** of toys to take. Today
the rack holds four sets of golf's three clubs (`docs/design/golf-clubs.md`; Andrew, 2026-11-28: "Let's have four of
each kind of club. Four sets."). It's on the valley, the rolling hills and the Scale
Island.

## What it is made of

- **Where it stands is the map's `map.json`**, a `"games"` block: `"house"` its middle cell and `"door"` the way its
  open side faces (`north`, `south`, `east`, `west`). It's 5 cells across the door and 3 deep. `map.json` is the one
  file every map keeps in git, generated ones too (a generated map's other files are its bake's), so it's the one
  place that works for all three. A map without the block has no game house.
- **What the rack offers is the map's things**: the items lying on the house's cells in its `things.json`, one row
  each. They are ordinary things, so they keep the machinery every item already has: a stable id (`ThingId`), taken
  and put back through `NetItem` (the host grants a pick-up, every peer sees it), home again after the dragon's
  breath or an online reset, the same on every peer and for a joiner. A new toy (a frisbee, a bowling ball) is its
  item row in `rules/items.json`, its shape in `ItemBuilder`, and one more row on the rack's cells: no new code.
- **The shed is the view's** (`Scripts/Games/GameHouse.cs`, the `Prototype.Games` assembly, a grid add-on): four
  posts, a roof, a back wall and half walls at the sides, a rack bar and a sign board, built from primitives at play
  and set on the lowest ground under it. Its walls have colliders (a wizard walks round them); nothing of it is in the
  core: no cells, no building row, no checksum. A golf ball (a core body) doesn't know it's there and passes through
  it, so a drive is best aimed out of the open side.

## Four sets, put back by hand

The rack holds four sets: four drivers, four wedges and four putters, twelve rows, so four players can each take a set.
They lie as four lines across the house, a set a line, the driver at the back by the rack bar, then the wedge, the
putter nearest the door, with the house's middle line left clear as an aisle to walk in by. The rack doesn't refill.
Each club is a single item: take it and it's yours until you drop it; drop it anywhere and it
stays there (the rack is empty of it) until the dragon puts the chunk back or the host resets the world, when it goes
home. **Why**: that's how every item already works, so it's deterministic and lockstep-safe with nothing new: who holds
what is the view's, granted by the host (`NetItem`), and the core never knows (a shot names its club). A refilling
rack would mean making new things at play, which today only spells do (`World.Placed`, with lapses), and it would let
the valley fill with clubs. If five players want a driver, there are four; more rows on the rack give more.

## Per map

| map | `map.json` `games` | the rack's things |
|---|---|---|
| valley | `[297, 334]`, door north (6 cells south of the spawn, clear of the yard's trees) | `world/maps/valley/things.json`, chunk `[4, 5]`, appended: the sets in the columns `x` 39, 40, 42 and 43 (41, the middle, is the aisle), the driver at `y` 15 (the back), the wedge at 14, the putter at 13. The first set is the first job's three rows, moved; the other nine are appended after them |
| hills-12x10 | `[6873, 5601]`, door east (7 cells west of the spawn on the main road, open to it) | its `map.json`'s `"things"`, chunk `[107, 87]`, the sets in the rows `y` 31, 32, 34 and 35 (33 the aisle), the driver at `x` 24 (the back, west), the wedge at 25, the putter at 26: the hills' folder is its bake's (only `map.json` is in git, and a bake deletes `things.json`), so `WorldThings.Load` reads a map's own things from `map.json` when there's no `things.json` (a generic seam, `feat(sim): a map's own things in its map.json`) |
| scale-12x10 | `[2601, 3214]`, door north: the valley's moved with the nine (the valley's cells are 2304 east and 2880 south there, as the spawn is) | the valley's rows, carried by the nine into its chunks and written by the island's bake |

**A new map** gets a game house by adding the `games` block to its `map.json` and its toys' rows to its things (a
hand-made map's `things.json`; a generated map not baked whole, its `map.json`'s `"things"`; a generated map that pins
the valley gets the valley's through its bake).
`GameHouseTests` (Unity EditMode) holds the valley's and the hills' racks to four sets of the three clubs, each house within 12
cells of its spawn, and the island's to the valley's moved.

The valley's rows change the nine's chunk golden (`ChunkGenTests.NineGolden`, which `ScaleIslandTests` asserts
too: the nine carries the valley's things into its chunks, so chunk (4, 5)'s rows are in its hash) and `ThingTests`'
counts (the hills' rows and ids are in `ThingTests.TheHillsThingsAreInTheirMapJson`); network ids don't move (a
prefab per kind, not per row); a change to a `map.json` changes a generated map's input hash, so the hills and the
island bake again once on each machine, and the valley's `map.json` is an input of its baked ground
(`MapInputs`), so a change there means Prototype > Bake Map Data (the same ground; `ground.json`'s inputs hash moves).
`things.json` isn't a ground input, so moving the rack's rows needs no Bake Map Data; the island's input hash takes in
the whole valley folder (`MapIdentity`), so it bakes again with the new rows.

## Not done

- No sign text: the board over the door is blank.
- The rack is drawn as a bar; the toys lie on the floor under it, as items lie anywhere (spawned upright, a club falls
  over where it stands). Standing them in the rack isn't cheap: it would mean holding each one still (kinematic) until
  it's taken, and a kinematic body already means held or asleep to `PhysicsProp`, so it needs a new state of its own.
- A ball and the shed don't meet (the shed is view-only). If that matters, the house could become a building row
  (`buildings.json`, laid into cells), which would also make it block rolls; it isn't worth it yet.
