# D23. Chance is a port the rules choose (2026-11-29)

**Status:** Accepted (Andrew, 2026-11-29: "Rolls or source of randomness should be a port. We can have a random dice
adapter. We could have a deterministic adapter. We could have a deck based adapter. Don't get wrapped around the axel
on 'no dice'." On the plan: "Yea start it".)

- **Context:** Every chance in the world's shared state drew from one seeded stream, `World.Rand()` (mulberry32,
  `RngState`, saved as `"rng"`, pinned beside `CellHash` by the goldens), in 36 draws at 26 sites. The boat game
  (`anweather/boatgame`) wants our engine but no dice in play (its D2, D23): its patches catch fire by heat that adds up
  (its D38). Punchy took the core with dice as they were. The plan is `docs/design/engine-in-boat-game.md` section 1.
- **Decision:**
  - The core draws chance only through a port, `IChance` (`Runtime/Chance.cs`): `Happens(site, x, y, p)`,
    `Below(site, x, y, n)`, `Roll(site, count, sides)` and `Unit(site)`, with `Save`, `Load` and `Text`. Each place
    that draws is a **chance site**, an integer id (`ChanceSite`) with a rules name (`fire-spread`, `react-chance`,
    `attack`...: hyphens, not dots, so a site is one key in a sim path).
  - The world holds one `ChanceRouter`, which sends each site to the adapter the rules name:
    `sim.json` `"chance": { "adapter": "dice", "sites": { "fire-spread": "counted" } }`. `Rules.Check` refuses an
    unknown adapter or site, and the block is in the rules fingerprint, so every peer agrees. Missing means dice.
  - Three adapters:
    - **dice**, the default and what our game ships: the old stream, draw for draw, so every golden, `RngState` and
      every save stay byte for byte;
    - **counted**, no draw: a chance adds up per site and cell to a threshold ragged by place (`Hash4`), cools after a
      grace, and a roll is the dice' average rounded down (`Runtime/ChanceCounted.cs`);
    - **deck**: a seeded deck per site and size, dealt in order and shuffled again when spent
      (`Runtime/ChanceDeck.cs`).
  - An adapter's state is saved under `"chance"` only when it has some, so older saves load as dice. The checksum and
    the lockstep hash window gain a `"chance"` part: the dice' `RngState` and the other adapters' state.
  - Generation's seeded recipes (`PlanRng`, `WorldHash`) and the view's own randomness stay outside the port.
- **Why:** One door makes chance a choice of rules, not of code: the boat game ships `counted` for every site, ours
  stays on dice, and a mod or a playtest can switch one site as a rule switch. Keeping dice draw for draw meant the
  refactor was proved by every existing golden unchanged. Counted makes a fire front readable ("dry grass beside a
  burning cell catches in a set number of ticks") and drops the stream from the step; a deck keeps chance with no long
  streaks.
- **Reopen if:** the counted state grows too big to keep in one sparse table (it is held for the whole world, not
  packed with an inactive chunk, D17), a site needs more than the four calls, or the boat game wants its chance
  decided by its own host rather than by our rules.
- **Sources:** `docs/design/engine-in-boat-game.md` sections 1 and 6; `ChanceTests`, `ChanceRulesTests`.
