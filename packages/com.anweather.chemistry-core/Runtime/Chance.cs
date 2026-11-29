// The chance port (docs/design/engine-in-boat-game.md section 1): the one door the world's shared state draws chance
// through. Each chance site is an integer id with a rules name. The world holds one ChanceRouter, which sends each
// site's draw to its adapter; so far only dice (the world's seeded stream, World.Rand, as the core always drew), so
// every draw and its order are as they were. The adapter's state is the checksum's "chance" part (the dice' RngState).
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

    public sealed class ChanceRouter : IChance
    {
        readonly IChance[] adapters;

        internal ChanceRouter(World world)
        {
            adapters = new IChance[] { new DiceChance(world) };
        }

        public string Name => "router";

        public IChance For(ChanceSite site) => adapters[0];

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

        public string Text() => string.Concat(adapters.Select(a => "|" + a.Name + ":" + a.Text()));
    }

    sealed class DiceChance : IChance
    {
        readonly World world;

        internal DiceChance(World world) => this.world = world;

        public string Name => "dice";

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
