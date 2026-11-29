// The chance port (Chance.cs, D23): the dice adapter is the world's old stream, draw for draw, so every golden that
// pins RngState stays put; the counted and deck adapters each have a fire-spread golden of their own, come to the same
// hash twice and on another thread, and survive a save and load mid-run.
using System;
using System.Linq;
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
    }
}
