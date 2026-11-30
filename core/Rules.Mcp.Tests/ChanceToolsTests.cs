// The chance port in the tools (D23): tune switches the whole of the chance, or one site, and validate passes it;
// a site the core doesn't have is refused.
using Chem.Mcp;
using NUnit.Framework;

namespace Chem.Tests
{
    [Category("Simulation")]
    public class ChanceToolsTests
    {
        static Workbench bench;
        static Workbench Bench => bench ??= new Workbench(ChemistryTests.Folders);

        static Rules With(Draft d) => Bench.Base.WithMods(new[] { ModPatch.Parse(d.Patch.ToString()) });

        [Test]
        public void TuneSwitchesTheAdapterOrOneSite()
        {
            var all = Bench.Tune(null, "chance.adapter", "counted");
            Assert.That(Bench.Validate(all.Id), Is.Empty, Workbench.Report(Bench.Validate(all.Id)));
            Assert.That(With(all).Sim.Chance.AdapterOf(ChanceSite.Storm), Is.EqualTo("counted"));
            var one = Bench.Tune(null, "chance.sites.fire-spread", "counted");
            Assert.That(Bench.Validate(one.Id), Is.Empty, Workbench.Report(Bench.Validate(one.Id)));
            Assert.That(With(one).Sim.Chance.AdapterOf(ChanceSite.FireSpread), Is.EqualTo("counted"));
            Assert.That(With(one).Sim.Chance.AdapterOf(ChanceSite.FireSmoke), Is.EqualTo("dice"));
            Assert.That(Assert.Throws<RulesToolException>(() => Bench.Tune(null, "chance.sites.fire.spread", "counted")).Message, Does.Contain("no parameter"));
        }
    }
}
