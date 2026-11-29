// The Dragon (docs/BACKLOG.md 26), a world mode of its own (D22, docs/design/minigames.md; the Chem.Play.Dragon
// assembly): the world reset as an event. A DragonCommand, or the changed-cell budget a mod set passed (the rules' 0 is
// never, J-073), summons it: a warning, long passes over the valley, then leaving. Each pass sweeps a strip of chunks,
// and every chunk its breath reaches goes back to the world's starting state (World.Freshen), a few a tick, in the
// tick's late stage (LateStep), so StepSome can stop between them; whoever the breath catches is downed unless sheltered
// (CaughtByBreath). Port of sandbox/src/dragon.ts, line for line (the sandbox has no chunk store, so there a chunk is
// just its 64 x 64 cells, and all are active). The path comes from the seed and the flight's number through Sky.Hash,
// never from the world's random numbers, so a world keeps its RNG sequence whether the dragon comes or not. Its slot is
// "dragon" in the save (its flights, and the flight while it flies) and its own part of the checksum ("dragon"). It
// uses only the core's public members: it reads the world's size, cells, start and audit (Audited), and writes its
// DragonState and flight count, the chunks it resets, the fires it snuffs (WriteEveryCell), the raiders it knocks
// down and the log. Install it on a world that should have it (DragonMode.Install): the game's, the tools', the
// rules MCP's rooms; a world without it has no dragon.
using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace Chem
{
    public sealed class DragonMode : WorldMode
    {
        const uint PathSalt = 17;

        readonly World world;

        DragonMode(World world)
            : base(world)
        {
            this.world = world;
        }

        public static World Install(World world)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            world.Install(new DragonMode(world));
            return world;
        }

        public static DragonMode Of(World world) => world?.Mode<DragonMode>();

        public override WorldMode MadeFor(World world) => new DragonMode(world);

        public override void SaveSlot(JObject save)
        {
            var d = State;
            if (Flights == 0 && d == null) return;
            var row = new JArray(Flights);
            if (d != null)
                foreach (var v in new JToken[] { (int)d.Phase, d.Until, d.AlongX, d.FromFar, d.Back, d.Pass, d.Passes, d.Travelled, d.Done }) row.Add(v);
            save["dragon"] = row;
        }

        public override void LoadSlot(JObject save)
        {
            if (!(save?["dragon"] is JArray a)) return;
            Flights = (int)a[0];
            if (a.Count > 1) State = new DragonState { Phase = (DragonPhase)(int)a[1], Until = (int)a[2], AlongX = (bool)a[3], FromFar = (bool)a[4], Back = (bool)a[5], Pass = (int)a[6], Passes = (int)a[7], Travelled = (int)a[8], Done = (int)a[9] };
        }

        public DragonState State { get; private set; }

        public int Flights { get; private set; }

        public override bool Apply(DragonCommand command)
        {
            Summoned();
            return true;
        }

        void Summoned()
        {
            world.FinishTick();
            if (!world.HasStart)
            {
                world.AddLog("Nothing answers: this world keeps no starting state");
                return;
            }
            if (State != null)
            {
                world.AddLog("The dragon is already coming");
                return;
            }
            Summon();
        }

        public override void Audited(int changed)
        {
            int budget = world.Rules.Sim.Dragon.Budget;
            if (State == null && budget > 0 && changed > budget) Summon();
        }

        void Summon()
        {
            var p = world.Rules.Sim.Dragon;
            uint h = Sky.Hash(world.Seed, Flights, PathSalt);
            Flights++;
            var d = new DragonState { Phase = DragonPhase.Warning, Until = world.Tick + p.WarningTicks, AlongX = (h >> 31) == 1, FromFar = ((h >> 30) & 1) == 1, Back = ((h >> 29) & 1) == 1 };
            State = d;
            int rows = RowsOf(d), width = Math.Min(p.BreathChunks, rows), step = Math.Max(1, width - p.OverlapChunks);
            d.Passes = 1 + (rows - width + step - 1) / step;
            world.AddLog("The sky darkens: a shadow crosses the valley", LogKind.Notable);
        }

        int AlongOf(DragonState d) => d.AlongX ? world.W : world.H;
        int AcrossOf(DragonState d) => d.AlongX ? world.H : world.W;
        int ColsOf(DragonState d) => Chunks.ChunkOf(AlongOf(d) - 1) + 1;
        int RowsOf(DragonState d) => Chunks.ChunkOf(AcrossOf(d) - 1) + 1;
        int WidthOf(DragonState d) => Math.Min(world.Rules.Sim.Dragon.BreathChunks, RowsOf(d));

        int StripOf(DragonState d)
        {
            int rows = RowsOf(d), width = WidthOf(d), step = Math.Max(1, width - world.Rules.Sim.Dragon.OverlapChunks);
            int at = Math.Min(d.Pass * step, rows - width);
            return d.FromFar ? rows - width - at : at;
        }

        static bool Backward(DragonState d) => d.Back ^ (d.Pass % 2 == 1);

        public (int middle, bool back) PassLine(DragonState flight, int pass)
        {
            var d = new DragonState { AlongX = flight.AlongX, FromFar = flight.FromFar, Back = flight.Back, Pass = pass };
            return ((StripOf(d) * 2 + WidthOf(d)) * Chunks.Size / 2, Backward(d));
        }

        static bool Breathing(DragonState d) => d != null && d.Phase == DragonPhase.Passes && d.Until == 0 && d.Travelled > 0;

        public bool BreathBox(out int x0, out int y0, out int x1, out int y1)
        {
            x0 = y0 = x1 = y1 = 0;
            var d = State;
            if (!Breathing(d)) return false;
            int p = world.Rules.Sim.Dragon.Depth, along = AlongOf(d), across = AcrossOf(d);
            int from = Math.Max(0, d.Travelled - p), to = Math.Min(along, d.Travelled);
            if (from >= to) return false;
            int a0 = Backward(d) ? along - to : from, a1 = Backward(d) ? along - from : to;
            int b0 = StripOf(d) * Chunks.Size, b1 = Math.Min(across, b0 + WidthOf(d) * Chunks.Size);
            (x0, x1, y0, y1) = d.AlongX ? (a0, a1, b0, b1) : (b0, b1, a0, a1);
            return true;
        }

        public bool CaughtByBreath(int x, int y) => CaughtInBox(world.FoldX(x), world.FoldY(y));

        bool CaughtInBox(int x, int y) =>
            BreathBox(out int x0, out int y0, out int x1, out int y1) && x >= x0 && x < x1 && y >= y0 && y < y1 && !ShelteredFromBreath(x, y);

        public bool ShelteredFromBreath(int x, int y)
        {
            var p = world.Rules.Sim.Dragon;
            var c = world.At(x, y);
            if (c == null) return false;
            if (world.DrownDepth(c) >= p.ShelterWater) return true;
            var d = State;
            if (d == null) return false;
            int back = Backward(d) ? 1 : -1;
            for (int k = 1; k <= p.WallReach; k++)
            {
                var n = d.AlongX ? world.At(x + back * k, y) : world.At(x, y + back * k);
                if (n != null && world.IsBlocking(n) && p.WallTerrains.Contains(n.T)) return true;
            }
            return false;
        }


        public override bool LateStep(int at)
        {
            if (at == 0)
            {
                if (!world.HasStart) return false;
                Fly();
                return true;
            }
            return at <= world.Rules.Sim.Dragon.ChunksPerTick && FreshenNext();
        }

        public override void LateEnd() => EndPass();

        void Fly()
        {
            var d = State;
            if (d == null) return;
            var p = world.Rules.Sim.Dragon;
            switch (d.Phase)
            {
                case DragonPhase.Warning:
                    if (world.Tick < d.Until) return;
                    d.Phase = DragonPhase.Passes;
                    d.Until = 0;
                    world.AddLog("The dragon dives out of the clouds, breathing fire", LogKind.Notable);
                    SnuffFires();
                    break;
                case DragonPhase.Passes:
                    if (d.Until > 0)
                    {
                        if (world.Tick >= d.Until) d.Until = 0;
                        return;
                    }
                    d.Travelled = Math.Min(d.Travelled + p.Speed, AlongOf(d) + p.Depth);
                    KnockDown();
                    break;
                default:
                    if (world.Tick < d.Until) return;
                    State = null;
                    world.ForgetLandStamps();
                    world.AddLog("The dragon wheels away: the valley is fresh", LogKind.Notable);
                    break;
            }
        }

        void SnuffFires()
        {
            world.WriteEveryCell(c =>
            {
                if (c.Fire == 0) return;
                c.Fire = 0;
                c.Fuel = 0;
            });
        }

        void KnockDown()
        {
            int ticks = DownedTicks(world.Rules.Sim);
            foreach (var r in world.Raiders)
            {
                if (r.StatusOf(World.DownedStatus) > 0 || !CaughtByBreath(r.X, r.Y)) continue;
                r.Status[World.DownedStatus] = ticks;
                world.LogOnce("dragon-downed", "The dragon's breath knocks them down", LogKind.Hurt);
            }
        }

        static int DownedTicks(SimParams s) => (int)Math.Floor(s.Downed.Seconds * s.TicksPerSecond);

        bool FreshenNext()
        {
            var d = State;
            if (d == null || d.Phase != DragonPhase.Passes || d.Until != 0 || d.Done >= ChunksReached(d)) return false;
            int width = WidthOf(d), col = d.Done / width, row = StripOf(d) + d.Done % width;
            if (Backward(d)) col = ColsOf(d) - 1 - col;
            d.Done++;
            world.Freshen(d.AlongX ? col : row, d.AlongX ? row : col);
            return true;
        }

        int ChunksReached(DragonState d)
        {
            int along = AlongOf(d), lead = Math.Min(d.Travelled, along);
            if (lead <= 0) return 0;
            int cols = Backward(d) ? ColsOf(d) - Chunks.ChunkOf(along - lead) : Chunks.ChunkOf(lead - 1) + 1;
            return cols * WidthOf(d);
        }

        void EndPass()
        {
            var d = State;
            if (d == null || d.Phase != DragonPhase.Passes || d.Until != 0) return;
            var p = world.Rules.Sim.Dragon;
            if (d.Travelled < AlongOf(d) + p.Depth || d.Done < ColsOf(d) * WidthOf(d)) return;
            if (d.Pass + 1 < d.Passes)
            {
                d.Pass++;
                d.Travelled = 0;
                d.Done = 0;
                d.Until = world.Tick + Math.Max(1, p.TurnTicks);
                return;
            }
            d.Phase = DragonPhase.Leaving;
            d.Until = world.Tick + Math.Max(1, p.LeavingTicks);
            d.Travelled = 0;
            world.AddLog("The dragon lands on the mountain and roars", LogKind.Notable);
        }

        public string Text()
        {
            if (!world.HasStart) return "";
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append(Flights.ToString(inv)).Append(':').Append(world.AuditAt.ToString(inv)).Append(':').Append(world.ChangedCount.ToString(inv));
            var d = State;
            if (d != null) sb.Append('|').Append(StateText(d));
            return sb.ToString();
        }

        public override string PartName => "dragon";

        public override string PartText()
        {
            if (!world.HasStart) return "";
            var inv = CultureInfo.InvariantCulture;
            var d = State;
            return d == null ? Flights.ToString(inv) : Flights.ToString(inv) + "|" + StateText(d);
        }

        static string StateText(DragonState d) =>
            string.Join(":", new[] { (int)d.Phase, d.Until, d.AlongX ? 1 : 0, d.FromFar ? 1 : 0, d.Back ? 1 : 0, d.Pass, d.Passes, d.Travelled, d.Done }.Select(n => n.ToString(CultureInfo.InvariantCulture)));
    }
}
