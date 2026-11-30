// The counted chance adapter (D23): no draw. A chance p adds p as whole 1/65,536ths to a count kept per site and cell;
// when the count reaches the cell's threshold it happens and the threshold comes off. The threshold is a whole 65,536
// less up to an eighth, by WorldHash.Hash4 of the world's seed, the site and the cell: a ragged front by place alone,
// as the boat game's patches catch (its D38 raggedFrom 0.875). So "dry grass beside a burning cell" catches after a
// set number of ticks, the same every time. A count cools after its site's grace (ChanceSites.GraceOf) of ticks with
// nothing added, losing a quarter and one more a tick, worked out when it's next read; every 64 ticks the cold ones go,
// so the counts are sparse. A roll is the dice' average, rounded down (5E's fixed damage, 10 for a d20). A choice
// (Below) and a raw draw (Unit) come from a Weyl sequence on a count per site: even calls on one constant, odd on
// another (the R2 pair), so paired draws (a scatter's cell, where a strike lands) cover the square evenly and each
// choice is dealt round fairly. The counts are saved, hashed, and in the checksum; the floats of p are read once a
// call, so nothing here compares doubles but the caller's p.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace Chem
{
    public sealed class CountedChance : IChance
    {
        public const int Whole = 65536, Ragged = Whole / 8, PruneEvery = 64;
        const int Salt = 0x434e5444;
        const uint EvenStep = 0xC13FA9A9u, OddStep = 0x91E10DA5u;

        struct Count
        {
            public int Amount, Last;
        }

        readonly World world;
        readonly Dictionary<(int site, int x, int y), Count> counts = new Dictionary<(int site, int x, int y), Count>();
        readonly int[] dealt = new int[ChanceSites.Count];

        internal CountedChance(World world) => this.world = world;

        public string Name => ChanceParams.Counted;

        public static int Units(double p)
        {
            if (p <= 0) return 0;
            return p >= 1 ? Whole : Math.Max(1, (int)(p * Whole));
        }

        public int Threshold(ChanceSite site, int x, int y) =>
            Whole - (int)(WorldHash.Hash4(unchecked((int)world.Seed), Salt + (int)site, x, y) % (Ragged + 1));

        public int CountAt(ChanceSite site, int x, int y) =>
            counts.TryGetValue(((int)site, x, y), out var c) ? Cooled(site, c) : 0;

        public bool Happens(ChanceSite site, int x, int y, double p)
        {
            int add = Units(p);
            if (add == 0) return false;
            var key = ((int)site, x, y);
            int amount = counts.TryGetValue(key, out var c) ? Cooled(site, c) : 0;
            amount += add;
            int threshold = Threshold(site, x, y);
            bool hit = amount >= threshold;
            if (hit) amount -= threshold;
            if (amount > 0) counts[key] = new Count { Amount = amount, Last = world.Tick };
            else counts.Remove(key);
            return hit;
        }

        int Cooled(ChanceSite site, Count c)
        {
            int grace = ChanceSites.GraceOf(site);
            if (grace < 0) return c.Amount;
            int amount = c.Amount;
            for (int idle = world.Tick - c.Last - 1 - grace; idle > 0 && amount > 0; idle--) amount -= (amount >> 2) + 1;
            return Math.Max(0, amount);
        }

        uint Next(ChanceSite site)
        {
            int k = dealt[(int)site]++;
            uint start = WorldHash.Hash4(unchecked((int)world.Seed), Salt + (int)site, k & 1, 0);
            return unchecked(start + (uint)(k >> 1) * ((k & 1) == 0 ? EvenStep : OddStep));
        }

        public int Below(ChanceSite site, int x, int y, int n) => n <= 1 ? 0 : (int)(((ulong)Next(site) * (uint)n) >> 32);

        public int Roll(ChanceSite site, int count, int sides) => count * (sides + 1) / 2;

        public double Unit(ChanceSite site) => Next(site) / 4294967296.0;

        internal void Ticked()
        {
            if (world.Tick % PruneEvery != 0 || counts.Count == 0) return;
            var cold = counts.Where(kv => Cooled((ChanceSite)kv.Key.site, kv.Value) == 0).Select(kv => kv.Key).ToList();
            foreach (var key in cold) counts.Remove(key);
        }

        public bool HasState => counts.Count > 0 || dealt.Any(d => d != 0);

        IEnumerable<KeyValuePair<(int site, int x, int y), Count>> Ordered =>
            counts.OrderBy(kv => kv.Key.site).ThenBy(kv => kv.Key.y).ThenBy(kv => kv.Key.x);

        public JToken Save() => new JObject
        {
            ["counts"] = new JArray(Ordered.Select(kv => new JArray(ChanceSites.NameOf((ChanceSite)kv.Key.site), kv.Key.x, kv.Key.y, kv.Value.Amount, kv.Value.Last))),
            ["dealt"] = new JArray(Enumerable.Range(0, ChanceSites.Count).Where(i => dealt[i] != 0).Select(i => new JArray(ChanceSites.NameOf((ChanceSite)i), dealt[i]))),
        };

        public void Load(JToken from)
        {
            counts.Clear();
            Array.Clear(dealt, 0, dealt.Length);
            if (from == null) return;
            foreach (var c in from["counts"] ?? new JArray())
                if (ChanceSites.TryParse((string)c[0], out var site))
                    counts[((int)site, (int)c[1], (int)c[2])] = new Count { Amount = (int)c[3], Last = (int)c[4] };
            foreach (var d in from["dealt"] ?? new JArray())
                if (ChanceSites.TryParse((string)d[0], out var site)) dealt[(int)site] = (int)d[1];
        }

        public string Text()
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            foreach (var kv in Ordered)
                sb.Append(kv.Key.site.ToString(inv)).Append(':').Append(kv.Key.x.ToString(inv)).Append(':').Append(kv.Key.y.ToString(inv))
                    .Append(':').Append(kv.Value.Amount.ToString(inv)).Append(':').Append(kv.Value.Last.ToString(inv)).Append(';');
            for (int i = 0; i < ChanceSites.Count; i++)
                if (dealt[i] != 0) sb.Append('d').Append(i.ToString(inv)).Append(':').Append(dealt[i].ToString(inv)).Append(';');
            return sb.ToString();
        }
    }
}
