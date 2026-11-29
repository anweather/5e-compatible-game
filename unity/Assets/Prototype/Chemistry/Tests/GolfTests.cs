// Spell golf (docs/BACKLOG.md 24; GolfMode.cs, D22): the ball, spells' nudges, the penalties and the course in world/golf.json.
using System;
using System.Linq;
using NUnit.Framework;

namespace Chem.Tests
{
    [Category("Unit")]
    public class GolfTests
    {
        static Rules R => ChemistryTests.R;
        static void Run(World w, int ticks) { for (int i = 0; i < ticks; i++) w.Step(); }

        static World Strip()
        {
            var w = GolfMode.Install(new World(R, 40, 12, 3, "dirt"));
            for (int y = 3; y <= 7; y++)
            {
                w.At(11, y).Height = 1;
                w.At(12, y).Height = 1;
                foreach (int x in new[] { 17, 18 })
                {
                    w.At(x, y).T = "pit";
                    w.At(x, y).Height = -1;
                    w.At(x, y).Water = 3;
                }
            }
            w.ApplyGolf(new GolfCommand(4, 5, 30, 5));
            return w;
        }

        static (int, int) Stroke(World w, string spell, int x, int y)
        {
            w.Cast(spell, x, y, 1);
            Run(w, 24);
            return (w.Golf().X, w.Golf().Y);
        }

        [Test]
        public void NudgesAPenaltyACarryOverThePondAndHoledOnThePenaltyAlone()
        {
            var w = Strip();
            Assert.That(Stroke(w, "gust-of-wind", 2, 5), Is.EqualTo((14, 5)), "the nudge off the tee rolls over the rise");
            Assert.That(w.Golf().Strokes, Is.Zero, "a spell's nudge isn't a stroke");
            Assert.That(Stroke(w, "gust-of-wind", 12, 5), Is.EqualTo((4, 5)), "into the pond: back on the tee");
            Assert.That(w.Golf().Strokes, Is.EqualTo(1), "a stroke's penalty all the same");
            Assert.That(Stroke(w, "gust-of-wind", 2, 5), Is.EqualTo((14, 5)));
            Assert.That(Stroke(w, "mold-earth-heap", 14, 5), Is.EqualTo((22, 5)), "Raise Earth throws it over the pond");
            Assert.That(Stroke(w, "gust-of-wind", 20, 5), Is.EqualTo((30, 5)));
            Assert.That(w.Golf().Holed && w.Log.Any(l => l.Text == "Holed in one!"), "the penalty is its one stroke");
            Assert.That($"{GolfMode.Of(w).Text()} {GolfMode.Of(w).Hash()} {w.CellHash()} {w.RngState}", Is.EqualTo("|g30:5:1:1:1:0:0:8 4cc03d1 4fbe03ad 3"), "the golden");
        }

        [Test]
        public void TheBallComesThroughASaveAndIsInTheChecksum()
        {
            var w = Strip();
            string before = w.CastHash();
            w.Cast("gust-of-wind", 2, 5, 1);
            Run(w, 3);
            Assert.That(w.Golf().Moving, "still rolling");
            Assert.That(w.CastHash(), Is.Not.EqualTo(before), "the ball is hashed");
            var back = GolfMode.Install(World.Load(w.Save(new Blank()), R, new Blank()));
            Assert.That(GolfMode.Of(back).Text(), Is.EqualTo(GolfMode.Of(w).Text()));
            Run(w, 20);
            Run(back, 20);
            Assert.That(GolfMode.Of(back).Text(), Is.EqualTo(GolfMode.Of(w).Text()), "and rolls on the same");
            Assert.That(GolfMode.Of(GolfMode.Install(new World(R, 8, 8, 1, "dirt"))).Text(), Is.Empty, "a world without golf hashes as it did");
        }

        [Test]
        public void ItBouncesOffRockRollsDownhillAndOutOfBoundsCostsAStroke()
        {
            var w = GolfMode.Install(new World(R, 40, 12, 3, "dirt"));
            w.At(6, 5).T = "stone";
            w.ApplyGolf(new GolfCommand(4, 5, 30, 5));
            w.Cast("gust-of-wind", 2, 5, 1);
            Run(w, 24);
            Assert.That(w.Log.Any(l => l.Text == "The ball bounces back off the rock"));
            Assert.That(w.Golf().X, Is.LessThan(6), "back the way it came");
            Assert.That(w.Log.Any(l => l.Text.StartsWith("The ball is out of bounds", StringComparison.Ordinal)));
            Assert.That((w.Golf().X, w.Golf().Y, w.Golf().Strokes), Is.EqualTo((4, 5, 1)), "the penalty; the gust was a nudge");

            var hill = GolfMode.Install(new World(R, 30, 10, 3, "dirt"));
            for (int x = 13; x < 30; x++) hill.At(x, 5).Height = x == 13 ? -1 : -2;
            hill.ApplyGolf(new GolfCommand(2, 5, 25, 2));
            hill.Cast("gust-of-wind", 0, 5, 1);
            Run(hill, 24);
            Assert.That(hill.Golf().Moving, Is.False);
            Assert.That((hill.Golf().X, hill.Golf().Y), Is.EqualTo((15, 5)), "it ran on down the slope and a cell on at its foot");
        }

        [Test]
        public void TheCourseIsOnOpenGroundClearOfTheVillages()
        {
            var course = GolfCommand.Load(ChemistryTests.WorldDir());
            Assert.That(course, Is.Not.Null, "world/golf.json");
            var c = course.Value;
            double metres = 1.5 * Math.Sqrt(Math.Pow(c.HoleX - c.TeeX, 2) + Math.Pow(c.HoleY - c.TeeY, 2));
            Assert.That(metres, Is.InRange(60, 100), "tee to hole");
            var valley = TerrainGrid.Valley();
            Assert.That(valley.InGrid(c.TeeX, c.TeeY) && valley.InGrid(c.HoleX, c.HoleY));
            foreach (var v in VillageLayout.Load(ChemistryTests.WorldDir()))
                foreach (var (x, y) in new[] { (c.TeeX, c.TeeY), (c.HoleX, c.HoleY) })
                    Assert.That(Math.Max(Math.Abs(x - v.X), Math.Abs(y - v.Y)), Is.GreaterThan(40), v.Name);
        }

        [Test]
        public void GustKnocksARaiderBackOnceAndRaiseEarthThrowsOneOffItsFeet()
        {
            var w = new World(R, 20, 8, 5, "dirt");
            var hound = w.SpawnRaider("bone-hound", 5, 3, 6);
            var crab = w.SpawnRaider("ash-crab", 10, 6, 9);
            w.Cast("gust-of-wind", 2, 3, 1);
            Assert.That((hound.X, hound.Y), Is.EqualTo((9, 3)), "a tapped cast: force.push 2 a charge level and one more (RaiderSystem.CastShove), once: not again on the cells it's knocked onto");
            w.Cast("mold-earth-heap", 10, 6, 0);
            Assert.That((crab.X, crab.Y, crab.StatusOf(World.ThrownStatus)), Is.EqualTo((10, 6, 2)), "force.throw 2");
            Assert.That(w.At(10, 6).Height, Is.EqualTo(1));
            Run(w, 3);
            Assert.That($"{w.CellHash()} {w.RngState} {hound.X},{hound.Y} {crab.StatusOf(World.ThrownStatus)}", Is.EqualTo("65a33bbd 5 9,3 0"), "the golden");
        }

        sealed class Blank : IChunkSource
        {
            public string Version => "blank";
            public void Make(int x, int y, Cell cell) { }
        }
    }
}
