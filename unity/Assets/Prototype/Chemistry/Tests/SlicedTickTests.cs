// A tick in slices (World.StepSome): the view may spread one tick over several frames, but the
// tick must be exactly the tick Step computes, whatever the slicing, or peers that slice
// differently would part. Commands that arrive while a tick is part done land after it.
using System.Collections.Generic;
using NUnit.Framework;

namespace Chem.Tests
{
    [Category("Simulation")]
    public class SlicedTickTests
    {
        static Rules R => ChemistryTests.R;

        static List<string> Run(World w, int ticks, int everySlices)
        {
            var hashes = new List<string>();
            int slices = 0;
            for (int t = 0; t < ticks; t++)
            {
                if (everySlices == 0) w.Step();
                else
                {
                    while (!w.StepSome(() => ++slices % everySlices == 0)) Assert.That(w.TickInProgress, Is.True);
                }
                Assert.That(w.TickInProgress, Is.False);
                hashes.Add(w.CellHash() + "/" + w.SkyHash());
            }
            return hashes;
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(7)]
        [TestCase(1000)]
        public void ASlicedTickIsTheSameTickAsAWholeOne(int everySlices)
        {
            var whole = Run(ChunkTests.Valley(), 60, 0);
            var sliced = Run(ChunkTests.Valley(), 60, everySlices);
            Assert.That(sliced, Is.EqualTo(whole));
        }

        [Test]
        public void ATickReallyIsSpreadOverSeveralCalls()
        {
            var w = ChunkTests.Valley();
            int calls = 1;
            while (!w.StepSome(() => true)) calls++;
            Assert.That(calls, Is.GreaterThan(10), "a valley tick takes many slices");
            Assert.That(w.Tick, Is.EqualTo(1));
        }

        [Test]
        public void ACommandMidTickLandsAfterTheTick()
        {
            var reference = ChunkTests.Valley();
            reference.Step();
            reference.Cast("fire-bolt", 20, 20, 0);
            reference.SetActive(2, 2, false);
            reference.Step();

            var w = ChunkTests.Valley();
            Assert.That(w.StepSome(() => true), Is.False, "part done");
            w.Cast("fire-bolt", 20, 20, 0);
            Assert.That(w.TickInProgress, Is.False, "the cast finished the tick first");
            w.SetActive(2, 2, false);
            w.Step();
            Assert.That(w.CellHash(), Is.EqualTo(reference.CellHash()));
        }

        [Test]
        public void StepFinishesATickInProgressFirst()
        {
            var reference = ChunkTests.Valley();
            reference.Step();
            reference.Step();

            var w = ChunkTests.Valley();
            w.StepSome(() => true);
            w.Step();
            Assert.That(w.Tick, Is.EqualTo(2));
            Assert.That(w.CellHash(), Is.EqualTo(reference.CellHash()));
        }

        sealed class Thrice : WorldMode
        {
            public readonly List<int> Steps = new List<int>();
            public int Ends;

            public Thrice(World world)
                : base(world)
            {
            }

            public override WorldMode MadeFor(World world) => new Thrice(world);

            public override bool LateStep(int at)
            {
                if (at >= 3) return false;
                Steps.Add(at);
                return true;
            }

            public override void LateEnd() => Ends++;

            public override void Audited(int changed) => Heard.Add(changed);

            public readonly List<int> Heard = new List<int>();
        }

        [Test]
        public void AModeHearsEachAuditWithTheWorldsCount()
        {
            var plain = new World(R, 128, 64, 1);
            var unheard = new Thrice(plain);
            plain.Install(unheard);
            plain.Step();
            Assert.That(unheard.Heard, Is.Empty, "a world that keeps no start has no audit");
            var w = new World(R, 128, 64, 1);
            var m = new Thrice(w);
            w.Install(m);
            w.KeepStart();
            for (int x = 0; x < 30; x++) w.At(x, 3).T = "stone";
            for (int t = 0; t < 4; t++) w.Step();
            Assert.That(m.Heard.Count, Is.EqualTo(4), "one audit a tick");
            Assert.That(m.Heard[m.Heard.Count - 1], Is.EqualTo(w.ChangedCount));
            Assert.That(w.ChangedCount, Is.EqualTo(30));
        }

        const int LateStage = 8;

        [Test]
        public void EachOfAModesLateStepsEndsASlice()
        {
            static int Slices(World w)
            {
                int late = 0;
                bool done;
                do
                {
                    if (w.TickStageNumber == LateStage) late++;
                    done = w.StepSome(() => true);
                }
                while (!done);
                return late;
            }
            var plain = new World(R, 16, 16, 1);
            Assert.That(Slices(plain), Is.EqualTo(1), "a world with no late steps ends its late stage in one slice");
            var w = new World(R, 16, 16, 1);
            var m = new Thrice(w);
            w.Install(m);
            Assert.That(Slices(w), Is.EqualTo(4), "a stop after each step, then the stage's end");
            Assert.That(m.Steps, Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(m.Ends, Is.EqualTo(1));
        }

        [Test]
        public void TickBatchesLandBetweenWholeTicks()
        {
            var batch = new TickBatch(2, new[] { new CastCommand("fire-bolt", 30, 30, 1) });
            var reference = ChunkTests.Valley();
            reference.Step();
            batch.RunOn(reference, RuleSet.Plain(R), out _);

            var w = ChunkTests.Valley();
            Assert.That(w.StepSome(() => true), Is.False);
            batch.RunOn(w, RuleSet.Plain(R), out _);
            Assert.That(w.Tick, Is.EqualTo(2));
            Assert.That(w.CellHash(), Is.EqualTo(reference.CellHash()));
        }
    }
}
