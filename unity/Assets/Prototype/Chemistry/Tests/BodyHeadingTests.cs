// A body on a heading (Body.cs, World.Bodies.cs, docs/design/golf-clubs.md): it keeps to its line's cells, any way, a
// mode's steps a tick, turns back off rock along the line and runs downhill the four ways as before; one launched on a
// Dir steps as bodies always did (golf's goldens hold that).
using System.Collections.Generic;
using NUnit.Framework;

namespace Chem.Tests
{
    [Category("Unit")]
    public class BodyHeadingTests
    {
        sealed class Thrower : WorldMode
        {
            public readonly Body Ball = new Body();
            public readonly List<(int x, int y)> Path = new List<(int, int)>();
            public int Steps = 1, Stops;

            public Thrower(World world)
                : base(world)
            {
            }

            public override WorldMode MadeFor(World world) => new Thrower(world);

            public override IReadOnlyList<Body> Bodies => new[] { Ball };

            public override int BodySteps(Body body) => Steps;

            public override bool BodyArrived(Body body)
            {
                Path.Add((body.X, body.Y));
                return false;
            }

            public override void BodyStopped(Body body) => Stops++;
        }

        static (World, Thrower) Field()
        {
            var w = new World(ChemistryTests.R, 40, 40, 1, "dirt");
            var t = new Thrower(w);
            w.Install(t);
            (t.Ball.X, t.Ball.Y) = (10, 20);
            return (w, t);
        }

        [Test]
        public void ItKeepsToItsLinesCellsEightWays()
        {
            var (w, t) = Field();
            t.Ball.Launch(2, -1, 6, 0);
            Assert.That((t.Ball.Dir, t.Ball.CarryFrom), Is.EqualTo((1, 0)), "east is its nearest of the four");
            for (int i = 0; i < 10; i++) w.Step();
            Assert.That(t.Path, Is.EqualTo(new[] { (11, 19), (12, 19), (13, 18), (14, 18), (15, 17) }), "two east to one north: six cells' distance is five of the line's steps");
            Assert.That(t.Stops, Is.EqualTo(1));
        }

        [Test]
        public void ItGoesItsModesStepsATickAndCarriesThenRolls()
        {
            var (w, t) = Field();
            t.Steps = 3;
            t.Ball.Launch(0, 1, 2, 6);
            Assert.That(t.Ball.CarryFrom, Is.EqualTo(6));
            w.Step();
            Assert.That((t.Ball.X, t.Ball.Y, t.Ball.Carry), Is.EqualTo((10, 23, 3)), "three cells in one tick, still in the air");
            w.Step();
            w.Step();
            Assert.That((t.Ball.X, t.Ball.Y, t.Ball.Moving), Is.EqualTo((10, 28, false)), "six in the air and two along the ground");
            Assert.That(t.Path, Is.EqualTo(new[] { (10, 26), (10, 27), (10, 28) }), "it lands, then each cell it rolls");
        }

        [Test]
        public void ItTurnsBackOffRockAlongItsLineAndRunsDownhillTheFourWays()
        {
            var (w, t) = Field();
            w.At(12, 22).T = "stone";
            t.Ball.Launch(1, 1, 6, 0);
            for (int i = 0; i < 12; i++) w.Step();
            Assert.That(t.Path[0], Is.EqualTo((11, 21)), "diagonal, south-east");
            Assert.That((t.Ball.X, t.Ball.Y), Is.EqualTo((9, 19)), "six cells' distance is four diagonal steps: off the rock at its second, back north-west the rest");
            Assert.That((t.Ball.Hx, t.Ball.Hy), Is.EqualTo((-1, -1)));

            var (hill, h) = Field();
            for (int y = 0; y < 40; y++) hill.At(14, y).Height = -2;
            h.Ball.Launch(1, 1, 4, 0);
            for (int i = 0; i < 12; i++) hill.Step();
            Assert.That((h.Ball.X, h.Ball.Y, h.Ball.OnHeading), Is.EqualTo((14, 23, false)), "spent at (13, 23), it ran east into the dip without its heading");
        }

        [Test]
        public void ADiagonalGoesAsFarAsAStraightLineInMetres()
        {
            Assert.That(Body.StepsFor(10, 1, 0), Is.EqualTo(10));
            Assert.That(Body.StepsFor(10, 1, 1), Is.EqualTo(7), "7 diagonal steps are 9.9 cells");
            Assert.That(Body.StepsFor(10, 2, -1), Is.EqualTo(9), "9 steps of two-by-one are 10.06 cells");
            Assert.That(Body.StepsFor(120, 1000, 999), Is.EqualTo(85));
            Assert.That(Body.StepsFor(1, 1, 1), Is.EqualTo(1), "a cell's roll is never none");
            Assert.That(Body.StepsFor(0, 1, 1), Is.Zero);
            var (w, t) = Field();
            t.Ball.Launch(-1, -1, 10, 0);
            for (int i = 0; i < 12; i++) w.Step();
            Assert.That((t.Ball.X, t.Ball.Y), Is.EqualTo((3, 13)));
        }

        [Test]
        public void AMovingBodyKeepsItsChunksActiveWithNoOneNear()
        {
            var w = new World(ChemistryTests.R, 6 * Chunks.Size, Chunks.Size, 1, "dirt");
            var t = new Thrower(w);
            w.Install(t);
            var planner = new ChunkPlanner();
            var far = new[] { (10, 10) };
            void Tick()
            {
                ChunkStreaming.Apply(w, planner.Plan(w, far));
                w.Step();
            }
            for (int i = 0; i < 3; i++) Tick();
            Assert.That(w.IsActive(4, 0) || w.IsActive(5, 0), Is.False, "out of the character's reach, nothing keeps them");
            (t.Ball.X, t.Ball.Y) = (150, 20);
            t.Steps = 4;
            t.Ball.Launch(1, 0, 200, 0);
            for (int i = 0; i < 60 && t.Ball.Moving; i++) Tick();
            Assert.That((t.Ball.X, t.Stops), Is.EqualTo((350, 1)), "across three chunk borders, none of them near the character");
            Assert.That(w.IsActive(5, 0), "the ball's chunk is active");
            for (int i = 0; i < 2000 && w.IsActive(5, 0); i++) Tick();
            Assert.That(w.IsActive(5, 0), Is.False, "at rest, its chunks go when nothing else keeps them");
        }

        [Test]
        public void AHeadingIsHeldInBoundsAndNeedsAWay()
        {
            var b = new Body();
            b.Launch(5000, -3, 1, 0);
            Assert.That((b.Hx, b.Hy), Is.EqualTo((Body.MostHeading, -3)));
            Assert.Throws<System.ArgumentException>(() => b.Launch(0, 0, 1, 0));
            b.Launch(2, 4, 0);
            Assert.That((b.Dir, b.OnHeading, b.Err), Is.EqualTo((2, false, 0)), "a Dir launch clears the heading");
        }
    }
}
