// The Dragon over the Hold's modes (D22): its breath downs a defense field's raiders and the checksum sees it, and a
// flight puts the Gauntlet's course back but keeps its zones and times. Were DragonTests' until the dragon was a mode
// of its own; here because they play Chem.Play's modes.
using System;
using System.Linq;
using NUnit.Framework;

namespace Chem.Tests
{
    [Category("Simulation")]
    public class PlayDragonTests
    {
        static Rules R => ChemistryTests.R;

        static void Run(World w, int ticks)
        {
            for (int i = 0; i < ticks; i++) w.Step();
        }

        static void FlyOut(World w)
        {
            for (int i = 0; w.Dragon() != null && i < 20000; i++) w.Step();
            Assert.That(w.Dragon(), Is.Null, "the dragon should have left");
        }

        [Test]
        public void ADownedRaiderDoesntMarchAndTheChecksumSeesIt()
        {
            var w = PlayModes.Install(DragonMode.Install(new World(R, 64, 64, 2)));
            w.ApplyDefense(new DefenseCommand(DefenseKind.Start, 5, 5, 50, 50));
            w.KeepStart();
            w.ApplyDragon(new DragonCommand());
            while (w.Dragon().Phase == DragonPhase.Warning) w.Step();
            var raider = w.SpawnRaider("bone-hound", 30, 30, 50);
            for (int i = 0; i < 40 && raider.StatusOf(World.DownedStatus) == 0; i++) w.Step();
            int ticks = (int)Math.Floor(R.Sim.Downed.Seconds * R.Sim.TicksPerSecond);
            Assert.That(raider.StatusOf(World.DownedStatus), Is.EqualTo(ticks));
            Assert.That(w.Play().Defense.Text(), Does.Contain($",d{ticks};"));
            int x = raider.X, y = raider.Y;
            Run(w, ticks - 1);
            Assert.That((raider.X, raider.Y), Is.EqualTo((x, y)), "it stays down");
        }

        [Test]
        public void AFlightPutsTheCourseBackAndKeepsItsZonesAndTimes()
        {
            var w = PlayModes.Install(DragonMode.Install(new World(R, 60, 12, 3, "dirt")));
            for (int x = 42; x <= 46; x++) w.At(x, 5).T = "lava";
            w.Play().Course.Set(CourseLayout.FromJson(@"{
                ""name"": ""The little gauntlet"", ""area"": [18, 0, 54, 11], ""gate"": [50, 2, 52, 8], ""bell"": [20, 2, 22, 8],
                ""booths"": [{ ""id"": ""lava-pit"", ""name"": ""lava pit"", ""area"": [40, 0, 49, 11], ""checkpoint"": [48, 5], ""allow"": { ""elements"": [""water"", ""air""] } }] }"));
            w.KeepStart();
            w.Play().Course.Apply(new CourseCommand("ann", 51, 5));
            Run(w, 30);
            w.Play().Course.Apply(new CourseCommand("ann", 21, 5));
            w.Play().Course.Apply(new CourseCommand("bob", 51, 5));
            w.Play().Course.Apply(new CourseCommand("bob", 45, 5));
            int best = w.Play().Course.Runs["ann"].Best;
            Assert.That(best, Is.GreaterThan(0));
            for (int x = 42; x <= 46; x++) w.At(x, 5).T = "lava-crust";

            w.ApplyDragon(new DragonCommand());
            FlyOut(w);

            Assert.That(Enumerable.Range(42, 5).All(x => w.At(x, 5).T == "lava"), "the booth's lava is back");
            Assert.That(w.Play().Course.Zones.Select(z => z.Id), Is.EqualTo(new[] { "lava-pit" }), "zones are world data");
            Assert.That(w.Play().Course.Runs["ann"].Best, Is.EqualTo(best), "a best time is progress");
            Assert.That(w.Play().Course.Runs["bob"].Running && w.Play().Course.Runs["bob"].Checkpoint == 0, "a run goes on");
            Assert.That(w.CourseRespawn("bob", 45, 5), Is.EqualTo((48, 5)));
        }
    }
}
