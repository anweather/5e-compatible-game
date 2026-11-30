// The rules pick the chance adapter (sim.json "chance", D23): the shipped rules are dice for every site, and the
// checks refuse an adapter or a site they don't know, or a block of the wrong shape, saying why.
using System.Linq;
using NUnit.Framework;

namespace Chem.Tests
{
    [Category("Unit")]
    public class ChanceRulesTests
    {
        static Rules R => ChemistryTests.R;

        [Test]
        public void TheShippedRulesAreDiceForEverySite()
        {
            Assert.That(R.Sim.Chance.Adapter, Is.EqualTo("dice"));
            foreach (var site in System.Enum.GetValues(typeof(ChanceSite)).Cast<ChanceSite>())
                Assert.That(R.Sim.Chance.AdapterOf(site), Is.EqualTo("dice"), ChanceSites.NameOf(site));
        }

        [TestCase("{ 'adapter': 'coin' }", "chance.adapter must be")]
        [TestCase("{ 'sites': { 'fire.spread': 'counted' } }", "fire.spread isn't a chance site")]
        [TestCase("{ 'sites': { 'fire-spread': 'coin' } }", "chance.sites.fire-spread must be")]
        [TestCase("{ 'sites': ['fire-spread'] }", "chance.sites must be an object")]
        [TestCase("{ 'seed': 3 }", "chance.seed isn't a field")]
        [TestCase("'counted'", "sim chance must be an object")]
        public void TheChecksRefuseABadChance(string chance, string says)
        {
            var e = Assert.Throws<ModException>(() => R.WithMods(new[] { ModPatch.Parse("{ 'sim': { 'chance': " + chance + " } }") }));
            Assert.That(string.Join(" ", e.Errors), Does.Contain(says));
        }

        [Test]
        public void ASiteSwitchesAsARuleSwitch()
        {
            var counted = R.WithMods(new[] { ModPatch.Parse("{ 'sim': { 'chance': { 'sites': { 'fire-spread': 'counted' } } } }") });
            Assert.That(counted.Sim.Chance.AdapterOf(ChanceSite.FireSpread), Is.EqualTo("counted"));
            Assert.That(counted.Sim.Chance.AdapterOf(ChanceSite.Storm), Is.EqualTo("dice"));
            Assert.That(counted.Fingerprint, Is.Not.EqualTo(R.Fingerprint));
        }
    }
}
