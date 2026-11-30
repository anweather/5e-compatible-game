// The chance port (D23, docs/design/engine-in-boat-game.md section 1): the one door the world's shared state draws
// chance through. Each chance site is an integer id with a rules name (sim.json "chance": "sites"), and the rules pick
// an adapter for each: dice (the world's seeded stream, World.Rand, as the core always drew), counted (no draw: a
// chance adds up per site and cell, ChanceCounted.cs) or deck (a seeded deck per site, ChanceDeck.cs). Missing, the
// block means dice for every site. The world holds one ChanceRouter, which sends each site's draw to its adapter.
// Every adapter is the same on every peer: its state is saved ("chance", only when an adapter has some; "rng" stays the
// dice's), and is the checksum's "chance" part.
// A site's grace is how many ticks its counts wait after their last add before they cool (counted only): none for fire
// spread, which is heat; -1 for a site with no cell, whose count never cools.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Chem
{
    public enum ChanceSite
    {
        FireSpread, FireSmoke, CoverSpread, RaiderCatch,
        ReactChance, ReactTicks, ReactPick,
        GasShed, GasDecay, GasDrift, GasPick,
        Storm, Meteors, RainFill, RainDry, Freeze, SnowCover, SnowBank, FogPatch, Melt, RainDouse, StrikeLands,
        Scatter,
        Attack, Damage, HoldSpawn,
    }

    public interface IChance
    {
        string Name { get; }
        bool Happens(ChanceSite site, int x, int y, double p);
        int Below(ChanceSite site, int x, int y, int n);
        int Roll(ChanceSite site, int count, int sides);
        double Unit(ChanceSite site);
        bool HasState { get; }
        JToken Save();
        void Load(JToken from);
        string Text();
    }

    public static class ChanceSites
    {
        public const int Count = (int)ChanceSite.HoldSpawn + 1;

        static readonly string[] SiteNames =
        {
            "fire-spread", "fire-smoke", "cover-spread", "raider-catch",
            "react-chance", "react-ticks", "react-pick",
            "gas-shed", "gas-decay", "gas-drift", "gas-pick",
            "storm", "meteors", "rain-fill", "rain-dry", "freeze", "snow-cover", "snow-bank", "fog-patch", "melt", "rain-douse", "strike-lands",
            "scatter",
            "attack", "damage", "hold-spawn",
        };

        public static IReadOnlyList<string> Names => SiteNames;

        public static string NameOf(ChanceSite site) => SiteNames[(int)site];

        public static bool TryParse(string name, out ChanceSite site)
        {
            int i = Array.IndexOf(SiteNames, name);
            site = (ChanceSite)Math.Max(0, i);
            return i >= 0;
        }

        public const int Grace = 120;

        public static int GraceOf(ChanceSite site) => site switch
        {
            ChanceSite.FireSpread => 0,
            ChanceSite.Storm or ChanceSite.Meteors => -1,
            _ => Grace,
        };
    }

    public sealed class ChanceParams
    {
        public const string Dice = "dice", Counted = "counted", Deck = "deck";

        static readonly string[] AdapterNames = { Dice, Counted, Deck };

        public static IReadOnlyList<string> Adapters => AdapterNames;

        public string Adapter { get; private set; } = Dice;

        readonly int[] bySite = new int[ChanceSites.Count];

        public string AdapterOf(ChanceSite site) => Adapters[bySite[(int)site]];

        internal int IndexOf(ChanceSite site) => bySite[(int)site];

        internal static ChanceParams Parse(JToken t)
        {
            var c = new ChanceParams();
            if (!(t is JObject o)) return c;
            int all = Index((string)o["adapter"] ?? Dice);
            c.Adapter = Adapters[all];
            for (int i = 0; i < ChanceSites.Count; i++) c.bySite[i] = all;
            if (o["sites"] is JObject sites)
                foreach (var p in sites.Properties())
                    if (ChanceSites.TryParse(p.Name, out var site)) c.bySite[(int)site] = Index((string)p.Value ?? Dice);
            return c;
        }

        static int Index(string adapter)
        {
            int i = Array.IndexOf(AdapterNames, adapter);
            if (i < 0) throw new FormatException($"sim chance: {adapter} isn't an adapter; they are {string.Join(", ", Adapters)}");
            return i;
        }

        internal static IEnumerable<string> Problems(JToken t)
        {
            if (t == null) yield break;
            if (!(t is JObject o))
            {
                yield return "sim chance must be an object such as {\"adapter\": \"dice\"}";
                yield break;
            }
            foreach (var p in o.Properties().Where(p => p.Name != "adapter" && p.Name != "sites"))
                yield return $"sim chance.{p.Name} isn't a field: chance takes adapter and sites";
            if (o["adapter"] != null && !IsAdapter(o["adapter"]))
                yield return $"sim chance.adapter must be {string.Join(", ", Adapters)}, not {o["adapter"].ToString(Newtonsoft.Json.Formatting.None)}";
            if (o["sites"] == null) yield break;
            if (!(o["sites"] is JObject sites))
            {
                yield return "sim chance.sites must be an object of site names to adapters, such as {\"fire-spread\": \"counted\"}";
                yield break;
            }
            foreach (var p in sites.Properties())
            {
                if (!ChanceSites.TryParse(p.Name, out _))
                    yield return $"sim chance.sites: {p.Name} isn't a chance site; they are {string.Join(", ", ChanceSites.Names)}";
                else if (!IsAdapter(p.Value))
                    yield return $"sim chance.sites.{p.Name} must be {string.Join(", ", Adapters)}, not {p.Value.ToString(Newtonsoft.Json.Formatting.None)}";
            }
        }

        static bool IsAdapter(JToken t) => t.Type == JTokenType.String && Adapters.Contains((string)t);
    }

    public sealed class ChanceRouter : IChance
    {
        readonly World world;
        readonly IChance[] adapters;

        internal ChanceRouter(World world)
        {
            this.world = world;
            adapters = new IChance[] { new DiceChance(world), new CountedChance(world), new DeckChance(world) };
        }

        public string Name => "router";

        public IChance For(ChanceSite site) => adapters[world.Rules.Sim.Chance.IndexOf(site)];

        public bool Happens(ChanceSite site, int x, int y, double p) => For(site).Happens(site, x, y, p);

        public int Below(ChanceSite site, int x, int y, int n) => For(site).Below(site, x, y, n);

        public int Roll(ChanceSite site, int count, int sides) => For(site).Roll(site, count, sides);

        public int Roll(ChanceSite site, int[] dice) => Roll(site, dice[0], dice[1]);

        public double Unit(ChanceSite site) => For(site).Unit(site);

        public bool HasState => adapters.Skip(1).Any(a => a.HasState);

        public JToken Save()
        {
            var o = new JObject();
            foreach (var a in adapters.Skip(1).Where(a => a.HasState)) o[a.Name] = a.Save();
            return o;
        }

        public void Load(JToken from)
        {
            foreach (var a in adapters.Skip(1)) a.Load(from?[a.Name]);
        }

        public string Text() => string.Concat(adapters.Where((a, i) => i == 0 || a.HasState).Select(a => "|" + a.Name + ":" + a.Text()));

        internal void Ticked()
        {
            ((CountedChance)adapters[1]).Ticked();
        }
    }

    sealed class DiceChance : IChance
    {
        readonly World world;

        internal DiceChance(World world) => this.world = world;

        public string Name => ChanceParams.Dice;

        public bool Happens(ChanceSite site, int x, int y, double p) => world.Rand() < p;

        public int Below(ChanceSite site, int x, int y, int n) => (int)Math.Floor(world.Rand() * n);

        public int Roll(ChanceSite site, int count, int sides)
        {
            int total = 0;
            for (int i = 0; i < count; i++) total += 1 + (int)Math.Floor(world.Rand() * sides);
            return total;
        }

        public double Unit(ChanceSite site) => world.Rand();

        public bool HasState => false;

        public JToken Save() => new JObject();

        public void Load(JToken from)
        {
            if (from != null) throw new SaveException("The dice keep no state but the save's rng");
        }

        public string Text() => world.RngState.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
