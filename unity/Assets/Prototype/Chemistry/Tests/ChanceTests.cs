// The chance port (Chance.cs, D23): the dice adapter is the world's old stream, draw for draw, so every golden that
// pins RngState stays put; the counted and deck adapters each have a fire-spread golden of their own, come to the same
// hash twice and on another thread, and survive a save and load mid-run.
using System;
using System.Linq;
using System.Threading;
using NUnit.Framework;

namespace Chem.Tests
{
    [Category("Simulation")]
    public class ChanceTests
    {
        static Rules R => ChemistryTests.R;

        [Test]
        public void TheDiceAreTheOldStreamDrawForDraw()
        {
            var old = new World(R, 2, 2, 1);
            var port = new World(R, 2, 2, 1);
            Assert.That(port.Chance.Unit(ChanceSite.StrikeLands), Is.EqualTo(0.6270739405881613), "the TS stream's first draw");
            Assert.That(old.Rand(), Is.EqualTo(0.6270739405881613));
            for (int i = 0; i < 200; i++)
            {
                double p = (i % 7) / 7.0;
                Assert.That(port.Chance.Happens(ChanceSite.FireSpread, i, 0, p), Is.EqualTo(old.Rand() < p), $"happens {i}");
                Assert.That(port.Chance.Below(ChanceSite.GasPick, i, 0, 1 + i % 5), Is.EqualTo((int)Math.Floor(old.Rand() * (1 + i % 5))), $"below {i}");
                int sides = 4 + i % 17, total = 0;
                for (int d = 0; d < 2; d++) total += 1 + (int)Math.Floor(old.Rand() * sides);
                Assert.That(port.Chance.Roll(ChanceSite.Damage, new[] { 2, sides }), Is.EqualTo(total), $"roll {i}");
                Assert.That(port.Chance.Unit(ChanceSite.StrikeLands), Is.EqualTo(old.Rand()), $"unit {i}");
            }
            Assert.That(port.RngState, Is.EqualTo(old.RngState));
        }

        [Test]
        public void EverySiteHasOneName()
        {
            var names = Enum.GetValues(typeof(ChanceSite)).Cast<ChanceSite>().Select(ChanceSites.NameOf).ToList();
            Assert.That(names, Has.Count.EqualTo(ChanceSites.Count));
            Assert.That(names, Is.Unique);
            foreach (var n in names)
            {
                Assert.That(ChanceSites.TryParse(n, out var site), Is.True, n);
                Assert.That(ChanceSites.NameOf(site), Is.EqualTo(n));
            }
            Assert.That(ChanceSites.TryParse("fire.spread", out _), Is.False);
        }

        [Test]
        public void ADiceSaveHasNoChanceAndTheChecksumHasTheStream()
        {
            var w = new World(R, 16, 16, 3, "grass");
            w.Apply(8, 8, "fire");
            for (int t = 0; t < 30; t++) w.Step();
            Assert.That(w.Save(new ComboTests.Blank()), Does.Not.Contain("\"chance\""), "an older save and a new dice one are alike");
            var names = JoinSnapshot.PartNamesOf(w);
            Assert.That(names, Does.Contain("chance"));
            Assert.That(JoinSnapshot.ChecksumOf(w)[names.ToList().IndexOf("chance")], Is.EqualTo(Fnv1a.Hash("|dice:" + w.RngState)));
        }

        internal static Rules Under(string adapter, string sites = "{}") =>
            R.WithMods(new[] { ModPatch.Parse("{ 'sim': { 'chance': { 'adapter': '" + adapter + "', 'sites': " + sites + " } } }") });

        internal static World Meadow(Rules rules)
        {
            var w = new World(rules, 48, 24, 5, "grass");
            for (int x = 20; x < 28; x++) w.At(x, 12).T = "rock";
            w.Apply(6, 6, "fire");
            w.Apply(40, 18, "fire");
            return w;
        }

        internal static string Run(Rules rules, int ticks)
        {
            var w = Meadow(rules);
            for (int t = 0; t < ticks; t++) w.Step();
            int burned = w.AllCells().Count(c => c.Fire > 0 || c.Cover == "ash");
            return $"{w.CellHash()} {w.ChanceHash()} {w.RngState} {burned}";
        }

        internal static string OnAnotherThread(Func<string> run)
        {
            string got = null;
            var thread = new Thread(() => got = run());
            thread.Start();
            thread.Join();
            return got;
        }

        internal static void SavesMidRun(Rules rules)
        {
            var source = new ComboTests.Blank();
            var straight = Meadow(rules);
            for (int t = 0; t < 40; t++) straight.Step();
            var save = straight.Save(source);
            Assert.That(save, Does.Contain("\"chance\""));
            var loaded = World.Load(save, rules, source);
            Assert.That(loaded.ChanceHash(), Is.EqualTo(straight.ChanceHash()), "the load comes back to the same chance");
            var snapshot = JoinSnapshot.Parse(JoinSnapshot.Take(straight, source, RuleSet.Plain(rules)).Text());
            var (joined, _) = snapshot.Join(rules, source);
            Assert.That(JoinSnapshot.ChecksumOf(joined), Is.EqualTo(JoinSnapshot.ChecksumOf(straight)), "a late joiner comes to the same checksum, chance and all");
            for (int t = 0; t < 40; t++)
            {
                straight.Step();
                loaded.Step();
            }
            Assert.That($"{loaded.CellHash()} {loaded.ChanceHash()}", Is.EqualTo($"{straight.CellHash()} {straight.ChanceHash()}"));
        }

        [Test]
        public void CountedFireSpreadGolden()
        {
            var rules = Under("counted");
            Assert.That(rules.Fingerprint, Is.Not.EqualTo(R.Fingerprint), "the adapter is in the rules fingerprint");
            Assert.That(rules.Sim.Chance.AdapterOf(ChanceSite.FireSpread), Is.EqualTo("counted"));
            Assert.That(Run(rules, 90), Is.EqualTo("af7fd9c3 3d989923 5 189"), "the golden; the stream is never drawn, so RngState stays the seed");
        }

        [Test]
        public void CountedIsTheSameTwiceAndOnAnotherThread()
        {
            var rules = Under("counted");
            string once = Run(rules, 60);
            Assert.That(Run(rules, 60), Is.EqualTo(once));
            Assert.That(OnAnotherThread(() => Run(rules, 60)), Is.EqualTo(once));
            Assert.That(Run(R, 60), Is.Not.EqualTo(once), "dice are another world");
        }

        [Test]
        public void CountedSavesAndLoadsMidRun() => SavesMidRun(Under("counted"));

        [Test]
        public void OneSiteCanBeCountedAndTheRestDice()
        {
            var rules = Under("dice", "{ 'fire-spread': 'counted' }");
            Assert.That(rules.Sim.Chance.AdapterOf(ChanceSite.FireSpread), Is.EqualTo("counted"));
            Assert.That(rules.Sim.Chance.AdapterOf(ChanceSite.FireSmoke), Is.EqualTo("dice"));
            var w = Meadow(rules);
            for (int t = 0; t < 30; t++) w.Step();
            Assert.That(w.RngState, Is.Not.EqualTo(5u), "smoke still rolls the dice");
            Assert.That(w.ChanceText(), Does.Contain("|counted:0:"), "fire spread counts");
        }

        [TestCase(1, 0.1)]
        [TestCase(3, 0.1)]
        [TestCase(4, 0.35)]
        public void DryGrassBesideBurningCellsCatchesInASetNumberOfTicks(int burning, double p)
        {
            var w = new World(Under("counted"), 8, 8, 9, "dirt");
            var counted = (CountedChance)w.Chance.For(ChanceSite.FireSpread);
            int threshold = counted.Threshold(ChanceSite.FireSpread, 3, 3), each = CountedChance.Units(p);
            Assert.That(threshold, Is.InRange(CountedChance.Whole - CountedChance.Ragged, CountedChance.Whole), "an eighth ragged at most");
            int expected = (threshold + burning * each - 1) / (burning * each), caught = 0;
            for (int tick = 1; caught == 0 && tick <= 100; tick++)
            {
                w.Step();
                for (int n = 0; n < burning; n++)
                    if (w.Chance.Happens(ChanceSite.FireSpread, 3, 3, p)) caught = tick;
            }
            Assert.That(caught, Is.EqualTo(expected), $"{burning} burning cells at {p} catch it at tick {expected}, every time");
        }

        [Test]
        public void ACountCoolsWhenTheFireBesideItGoesOut()
        {
            var w = new World(Under("counted"), 8, 8, 9, "dirt");
            var counted = (CountedChance)w.Chance.For(ChanceSite.FireSpread);
            w.Step();
            w.Chance.Happens(ChanceSite.FireSpread, 2, 2, 0.5);
            Assert.That(counted.CountAt(ChanceSite.FireSpread, 2, 2), Is.EqualTo(CountedChance.Whole / 2));
            w.Step();
            Assert.That(counted.CountAt(ChanceSite.FireSpread, 2, 2), Is.EqualTo(CountedChance.Whole / 2), "not yet: the tick after the add");
            w.Step();
            Assert.That(counted.CountAt(ChanceSite.FireSpread, 2, 2), Is.EqualTo(CountedChance.Whole / 2 - CountedChance.Whole / 8 - 1), "a quarter and one off a tick");
            for (int t = 0; t < CountedChance.PruneEvery * 2; t++) w.Step();
            Assert.That(counted.CountAt(ChanceSite.FireSpread, 2, 2), Is.Zero);
            Assert.That(w.ChanceText(), Does.Not.Contain("|counted:"), "a cold count is dropped, so the counts stay sparse");
        }

        [Test]
        public void CountedRollsTheAverageAndDealsChoicesRound()
        {
            var w = new World(Under("counted"), 8, 8, 9, "dirt");
            Assert.That(w.Chance.Roll(ChanceSite.Attack, 1, 20), Is.EqualTo(10), "a d20 is a passive 10");
            Assert.That(w.Chance.Roll(ChanceSite.Damage, new[] { 2, 6 }), Is.EqualTo(7), "2d6 is 7");
            var seen = new int[5];
            for (int i = 0; i < 500; i++) seen[w.Chance.Below(ChanceSite.GasPick, 0, 0, 5)]++;
            Assert.That(seen, Has.All.InRange(95, 105), "each of five choices about a fifth of the time");
            Assert.That(w.RngState, Is.EqualTo(9u), "nothing drawn");
        }

        [Test]
        public void DeckFireSpreadGolden()
        {
            var rules = Under("deck");
            Assert.That(rules.Fingerprint, Is.Not.EqualTo(Under("counted").Fingerprint));
            Assert.That(Run(rules, 90), Is.EqualTo("623d0eef 3ac01bf9 5 694"), "the golden; the stream is never drawn");
        }

        [Test]
        public void DeckIsTheSameTwiceAndOnAnotherThread()
        {
            var rules = Under("deck");
            string once = Run(rules, 60);
            Assert.That(Run(rules, 60), Is.EqualTo(once));
            Assert.That(OnAnotherThread(() => Run(rules, 60)), Is.EqualTo(once));
        }

        [Test]
        public void DeckSavesAndLoadsMidRun() => SavesMidRun(Under("deck"));

        [Test]
        public void OverADeckTheShareIsExact()
        {
            var w = new World(Under("deck"), 8, 8, 9, "dirt");
            int happened = 0;
            for (int i = 0; i < DeckChance.HappensCards * 2; i++)
                if (w.Chance.Happens(ChanceSite.FireSpread, i % 8, 0, 0.35)) happened++;
            Assert.That(happened, Is.EqualTo(700), "350 in each deck of 1,000");
            var faces = new int[21];
            for (int i = 0; i < 40; i++) faces[w.Chance.Roll(ChanceSite.Attack, 1, 20)]++;
            Assert.That(faces.Skip(1), Has.All.EqualTo(2), "two decks of a d20: each face twice");
            Assert.That(w.RngState, Is.EqualTo(9u), "nothing drawn from the stream");
        }
    }
}
