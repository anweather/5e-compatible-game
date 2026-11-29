// Golf's clubs (docs/design/golf-clubs.md; GolfMode.cs, GolfClubs.cs): each club's carry and roll on the flat and on a
// slope, a shot's power, a stroke a shot and none a spell, a nudge, holing in a dropped hole and the course's (and a
// lip-out), two players' balls, a lost ball, the save, and a golden of one shot's path.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Chem.Tests
{
    [Category("Unit")]
    public class GolfClubTests
    {
        const string Ana = "p0", Bo = "p1", Driver = "golf-driver", Wedge = "golf-wedge", Putter = "golf-putter";

        static Rules R => ChemistryTests.R;

        static void Run(World w, int ticks)
        {
            for (int i = 0; i < ticks; i++) w.Step();
        }

        static World Fairway(int width = 320)
        {
            var w = GolfMode.Install(new World(R, width, 24, 3, "dirt"));
            w.ApplyMode(GolfCommands.PlaceBall(Ana, 10, 10));
            return w;
        }

        static GolfBall BallOf(World w, string player) => w.Golf().BallOf(player);

        static GolfBall Shoot(World w, string club, int power = 100, int hx = 1, int hy = 0, string by = Ana, int ticks = 40)
        {
            var ball = BallOf(w, by);
            w.ApplyMode(GolfCommands.Hit(by, club, ball.X, ball.Y, hx, hy, power));
            Run(w, ticks);
            return ball;
        }

        [Test]
        public void TheClubsAreItemsAndGolfsRulesSayHowEachFlies()
        {
            var clubs = GolfClubs.Of(R);
            Assert.That(clubs.All.Select(c => c.Id), Is.EqualTo(new[] { Driver, Wedge, Putter }));
            foreach (var c in clubs.All) Assert.That(R.Items.ContainsKey(c.Id), c.Id);
            Assert.That((clubs.Power, clubs.RollSteps, clubs.HoleSpeed), Is.EqualTo((100, 2, 6)));
            var d = clubs.Club(Driver);
            Assert.That((d.Carry, d.Roll, d.Air, d.Loft), Is.EqualTo((120, 20, 4, 16)), "180 m in the air and 30 m on");
            Assert.That(clubs.Club("pick"), Is.Null, "an item that isn't a club");
        }

        [Test]
        public void EachClubCarriesAndRollsItsOwnOnTheFlat()
        {
            var w = Fairway();
            var ball = BallOf(w, Ana);
            w.ApplyMode(GolfCommands.Hit(Ana, Driver, 10, 10, 1, 0, 100));
            Run(w, 15);
            Assert.That((ball.X, ball.Body.Carry, ball.Body.CarryFrom), Is.EqualTo((70, 60, 120)), "four cells a tick in the air, half way");
            Run(w, 15);
            Assert.That((ball.X, ball.Body.Carry, ball.Body.Roll), Is.EqualTo((130, 0, 20)), "down at 120 cells (180 m), 20 to roll");
            Run(w, 10);
            Assert.That((ball.X, ball.Moving, ball.Strokes), Is.EqualTo((150, false, 1)), "two cells a tick along the ground: 210 m, past the old 64-cell cap");

            var wedge = Fairway();
            Assert.That(Shoot(wedge, Wedge).X, Is.EqualTo(32), "20 in the air, 2 on the ground");
            var putter = Fairway();
            var putt = BallOf(putter, Ana);
            putter.ApplyMode(GolfCommands.Hit(Ana, Putter, 10, 10, 1, 0, 100));
            putter.Step();
            Assert.That((putt.X, putt.Body.Carry), Is.EqualTo((12, 0)), "never in the air");
            Run(putter, 10);
            Assert.That(putt.X, Is.EqualTo(26));
        }

        static World Hills(Func<int, int> steps)
        {
            var w = Fairway();
            int unit = R.Sim.WaterUnitsPerStep;
            w.SetLand((y, row) =>
            {
                for (int x = 0; x < row.Length; x++) row[x] = steps(x) * unit;
            });
            return w;
        }

        static int Bump(int x) => x >= 12 && x < 20 ? 6 : 0;

        [Test]
        public void ASlopeChangesTheRollButNotTheCarry()
        {
            var down = Shoot(Hills(x => Bump(x) - Math.Max(0, Math.Min(10, x - 131))), Driver, ticks: 60);
            var up = Shoot(Hills(x => Bump(x) + Math.Max(0, Math.Min(10, x - 131))), Driver, ticks: 60);
            Assert.That(down.X, Is.EqualTo(160), "over the bump by the tee, down at 130, and the ten steps down pay back each cell they cost");
            Assert.That(up.X, Is.EqualTo(130), "uphill it stops on the slope and runs back down to where it landed");

            var putt = Shoot(Hills(x => Math.Max(0, x - 14)), Putter);
            Assert.That(putt.X, Is.LessThan(26), "a putt up a hill comes up short");
        }

        [Test]
        public void PowerScalesAShotFromOneToTheTopOfTheMeter()
        {
            Assert.That(Shoot(Fairway(), Driver, 50).X, Is.EqualTo(10 + 60 + 10), "half: 60 carry, 10 roll");
            Assert.That(Shoot(Fairway(), Driver, 0).X, Is.EqualTo(12), "nothing is one: a cell of carry and one of roll");
            Assert.That(Shoot(Fairway(), Driver, 1000, ticks: 60).X, Is.EqualTo(150), "past the top is the top");
            Assert.That(GolfClubs.Of(R).Club(Wedge).At(37, 100), Is.EqualTo((7, 1)), "whole numbers, rounded down, at least a cell of roll");
        }

        [Test]
        public void AShotIsAStrokeAndASpellOnlyNudges()
        {
            var w = Fairway();
            var ball = BallOf(w, Ana);
            w.Cast(new CastCommand("gust-of-wind", 8, 10, 1, by: Ana));
            Run(w, 30);
            Assert.That(ball.X, Is.InRange(12, 30), "a gust moves it as it always did: a little");
            Assert.That(ball.Strokes, Is.Zero, "not a stroke");
            Assert.That(w.Log.Any(l => l.Text == "The gust of wind nudges p0's ball east" || l.Text.EndsWith("'s ball east", StringComparison.Ordinal)));
            int at = ball.X;
            Shoot(w, Putter, 50);
            Assert.That((ball.X, ball.Strokes), Is.EqualTo((at + 8, 1)), "a club's shot is");
            w.Cast(new CastCommand("gust-of-wind", ball.X - 2, 10, 1, by: Ana));
            w.Cast(new CastCommand("gust-of-wind", ball.X - 2, 10, 1, by: Ana));
            Run(w, 30);
            Assert.That(ball.Strokes, Is.EqualTo(1), "nor two of them running: no turn either");
        }

        [Test]
        public void ADroppedHoleTakesABallSlowEnoughAndAFastOneLipsOut()
        {
            var w = Fairway();
            w.ApplyMode(GolfCommands.DropHole(Bo, 14, 10));
            var ball = Shoot(w, Putter);
            Assert.That((ball.X, ball.Holed), Is.EqualTo((26, false)), "twelve cells of roll left at the hole: it runs over");
            Assert.That(w.Log.Any(l => l.Text == "P0's ball runs over the hole: too fast to drop" || l.Text.EndsWith("runs over the hole: too fast to drop", StringComparison.Ordinal)));

            var slow = Fairway();
            slow.ApplyMode(GolfCommands.DropHole(Ana, 22, 10));
            slow.ApplyMode(GolfCommands.DropHole(Ana, 26, 10));
            Assert.That(slow.Golf().Holes.Count, Is.EqualTo(1), "one hole each: a second moves it");
            var holed = Shoot(slow, Putter);
            Assert.That((holed.X, holed.Y, holed.Holed, holed.Strokes), Is.EqualTo((26, 10, true, 1)), "in from the cell beside it");
            Assert.That(slow.Log.Any(l => l.Text.EndsWith("holed out in one!", StringComparison.Ordinal)));
            slow.ApplyMode(GolfCommands.Hit(Ana, Putter, 26, 10, 1, 0, 100));
            Assert.That(holed.Moving, Is.False, "a holed ball stays in its hole");
        }

        [Test]
        public void TheCoursesHoleTakesItsOwnBallAndAPlayersToo()
        {
            var w = GolfMode.Install(new World(R, 60, 24, 3, "dirt"));
            w.ApplyGolf(new GolfCommand(10, 10, 30, 10));
            w.ApplyMode(GolfCommands.Hit(Ana, Putter, 10, 10, 1, 0, 100));
            Run(w, 12);
            Assert.That((w.Golf().X, w.Golf().Strokes, w.Golf().LastBy), Is.EqualTo((26, 1, Ana)), "the course's ball, anyone's to hit");
            w.ApplyMode(GolfCommands.Hit(Ana, Putter, 26, 10, 1, 0, 25));
            Run(w, 6);
            Assert.That(w.Golf().Holed && w.Log.Any(l => l.Text == "Holed in 2!"), "exactly on it, as the course's ball always was");

            var other = GolfMode.Install(new World(R, 60, 24, 3, "dirt"));
            other.ApplyGolf(new GolfCommand(4, 4, 30, 10));
            other.ApplyMode(GolfCommands.PlaceBall(Bo, 14, 10));
            var ball = Shoot(other, Putter, by: Bo);
            Assert.That((ball.Holed, ball.X, other.Golf().Holed), Is.EqualTo((true, 30, false)), "a player's ball holes in the course's too");
        }

        [Test]
        public void EachPlayerHitsOnlyTheirOwnBall()
        {
            var w = Fairway();
            w.ApplyMode(GolfCommands.PlaceBall(Bo, 10, 16));
            w.ApplyMode(GolfCommands.Hit(Bo, Driver, 10, 10, 1, 0, 100));
            Run(w, 5);
            Assert.That(BallOf(w, Ana).Moving, Is.False, "Bo can't hit Ana's");
            Assert.That(w.Log.Any(l => l.Text == "There's no ball of yours to hit there"));
            w.ApplyMode(GolfCommands.Hit(Ana, Wedge, 10, 10, 1, 0, 100));
            w.ApplyMode(GolfCommands.Hit(Bo, Putter, 10, 16, 1, 0, 100));
            Run(w, 20);
            Assert.That((BallOf(w, Ana).X, BallOf(w, Ana).Strokes, BallOf(w, Bo).X, BallOf(w, Bo).Strokes), Is.EqualTo((32, 1, 26, 1)));
            Assert.That(w.Golf().Balls.Select(b => b.Owner), Is.EqualTo(new[] { Ana, Bo }), "in the order first placed");
            w.ApplyMode(GolfCommands.LiftBall(Ana));
            Assert.That((BallOf(w, Ana), GolfMode.Of(w).Bodies.Count), Is.EqualTo(((GolfBall)null, 2)), "lifted: the course's body and Bo's");
        }

        [Test]
        public void ALostBallGoesBackWhereItWasHitFromForAStroke()
        {
            var w = Fairway();
            for (int x = 18; x < 22; x++)
            {
                w.At(x, 10).T = "pit";
                w.At(x, 10).Height = -1;
                w.At(x, 10).Water = 3;
            }
            var ball = Shoot(w, Putter);
            Assert.That((ball.X, ball.Y, ball.Strokes), Is.EqualTo((10, 10, 2)), "the shot and the penalty");
            Assert.That(w.Log.Any(l => l.Text.EndsWith("is in the water: back where it was hit from, a stroke's penalty", StringComparison.Ordinal)));
            var over = Shoot(w, Wedge);
            Assert.That((over.X, over.Strokes), Is.EqualTo((32, 3)), "a wedge carries it over");
        }

        [Test]
        public void ARefusedCommandChangesNothing()
        {
            var w = Fairway();
            string before = GolfMode.Of(w).Text();
            w.ApplyMode(GolfCommands.Hit(Ana, "pick", 10, 10, 1, 0, 100));
            w.ApplyMode(GolfCommands.Hit(Ana, Driver, 10, 10, 0, 0, 100));
            w.ApplyMode(GolfCommands.PlaceBall(Ana, -3, 10));
            w.ApplyMode(new ModeCommand(GolfCommands.Mode, "putt", Ana));
            w.ApplyMode(GolfCommands.PlaceBall(null, 4, 4));
            Assert.That(GolfMode.Of(w).Text(), Is.EqualTo(before));
            Assert.That(new[] { "That isn't a golf club", "A shot needs a way to go", "A ball needs open, dry ground", "Golf has no such command", "A golf command needs its player" }
                .All(t => w.Log.Any(l => l.Text == t)));
            var bare = new World(R, 20, 20, 3, "dirt");
            Assert.DoesNotThrow(() => bare.ApplyMode(GolfCommands.PlaceBall(Ana, 4, 4)), "a world without golf lets it pass");
        }

        [Test]
        public void ALongDriveKeepsItsChunksActiveWithNobodyNear()
        {
            var w = GolfMode.Install(new World(R, 6 * Chunks.Size, Chunks.Size, 3, "dirt"));
            var planner = new ChunkPlanner();
            var far = new[] { (10, 10) };
            void Tick()
            {
                ChunkStreaming.Apply(w, planner.Plan(w, far));
                w.Step();
            }
            for (int i = 0; i < 3; i++) Tick();
            Assert.That(w.IsActive(4, 0), Is.False, "beyond the only wizard's reach");
            w.ApplyMode(GolfCommands.PlaceBall(Ana, 130, 20));
            w.ApplyMode(GolfCommands.Hit(Ana, Driver, 130, 20, 1, 0, 100));
            for (int i = 0; i < 60; i++) Tick();
            var ball = BallOf(w, Ana);
            Assert.That((ball.X, ball.Strokes, ball.Moving), Is.EqualTo((270, 1, false)), "it flew and rolled into chunk 4, which it kept active itself: no penalty");
        }

        [Test]
        public void AnEdgeOfTheWorldIsOutOfBounds()
        {
            var w = Fairway(140);
            var ball = Shoot(w, Driver, ticks: 60);
            Assert.That((ball.X, ball.Strokes), Is.EqualTo((10, 2)), "off the world's east edge: back where it was hit from, a stroke's penalty");
        }

        [Test]
        public void TheSaveComesBackBitForBitMidFlight()
        {
            var w = Fairway();
            w.ApplyMode(GolfCommands.PlaceBall(Bo, 10, 16));
            w.ApplyMode(GolfCommands.DropHole(Bo, 90, 16));
            w.ApplyMode(GolfCommands.Hit(Ana, Driver, 10, 10, 5, 2, 90));
            Run(w, 5);
            Assert.That(BallOf(w, Ana).Body.Carry, Is.GreaterThan(0), "in the air");
            string saved = w.Save(new Blank());
            var back = GolfMode.Install(World.Load(saved, R, new Blank()));
            Assert.That(back.Save(new Blank()), Is.EqualTo(saved), "save, load, save: the same bytes");
            Assert.That(back.CastHash(), Is.EqualTo(w.CastHash()));
            Run(w, 30);
            Run(back, 30);
            Assert.That(GolfMode.Of(back).Text(), Is.EqualTo(GolfMode.Of(w).Text()), "and flies on the same");
        }

        [Test]
        public void OneShotsPathIsTheGolden()
        {
            var w = Fairway();
            var ball = BallOf(w, Ana);
            var path = new List<string>();
            w.ApplyMode(GolfCommands.Hit(Ana, Driver, 10, 10, 12, 1, 80));
            for (int t = 0; t < 60 && ball.Moving; t++)
            {
                w.Step();
                path.Add($"{ball.X},{ball.Y}");
            }
            Assert.That($"{string.Join(" ", path)} | {GolfMode.Of(w).Text()} {GolfMode.Of(w).Hash()} {w.CellHash()} {w.RngState}",
                Is.EqualTo("14,10 18,11 22,11 26,11 30,12 34,12 38,12 42,13 46,13 50,13 54,14 58,14 62,14 66,15 70,15 74,15 78,16 82,16 86,16 " +
                    "90,17 94,17 98,17 102,18 106,18 108,18 110,18 112,19 114,19 116,19 118,19 120,19 122,19 | " +
                    "|g10:10:0:0:-1:0:0:0:10:10:10:10::0:7|bp0:122:19:1:0:0:32:12:1:4:96:1:0:10:10:golf-driver 14f09b7 d75adc5 3"),
                "the golden: 96 cells' carry (144 m) is 96 steps of its twelve-by-one line, four a tick; 16 cells' roll, two a tick");
        }

        sealed class Blank : IChunkSource
        {
            public string Version => "blank";
            public void Make(int x, int y, Cell cell) { }
        }
    }
}
