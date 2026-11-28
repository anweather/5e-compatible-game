// A world mode's command (WorldModeCommand.cs, D22): it goes over the "modes" channel as it went, the host names its
// player, a batch hands it to the installed mode that takes it, after the strikes, and a world without the mode lets
// it pass. Golf's shots ride on it (GolfShotTests).
using System;
using System.Collections.Generic;
using System.Linq;
using Chem.Lockstep;
using NUnit.Framework;

namespace Chem.Tests
{
    [Category("Unit")]
    public class ModeCommandTests
    {
        sealed class Counter : WorldMode
        {
            public readonly List<string> Heard = new List<string>();

            public Counter(World world)
                : base(world)
            {
            }

            public override WorldMode MadeFor(World world) => new Counter(world);

            public override bool Apply(ModeCommand command)
            {
                if (command.Mode != "count") return false;
                Heard.Add($"{command.Kind} {command.Player} {command.Word} {string.Join(",", command.Numbers)} at {World.Tick}");
                return true;
            }
        }

        [Test]
        public void ItCrossesTheWireAsItWentAndTheHostNamesWhoSentIt()
        {
            var channel = ModeChannel.Of(LockstepChannels.PlayerName);
            var sent = new ModeCommand("golf", "shot", "liar", "golf-driver", new[] { 3, -4, 1024, -1024, 100 });
            var w = new LockstepWriter();
            channel.Write(w, sent);
            var r = new LockstepReader(w.ToArray());
            var batch = new TickBatch(1);
            channel.AddTo(batch, channel.Named((ModeCommand)channel.Read(r), new PeerId(2)));
            Assert.That(r.AtEnd, "it reads all it wrote");
            var got = batch.Modes.Single();
            Assert.That((got.Mode, got.Kind, got.Player, got.Word, string.Join(",", got.Numbers)),
                Is.EqualTo(("golf", "shot", LockstepChannels.PlayerName(new PeerId(2)), "golf-driver", "3,-4,1024,-1024,100")));
            Assert.That(channel.Name, Is.EqualTo("modes"));

            var bare = new ModeCommand("golf", "lift", "p1");
            Assert.That((bare.Word, bare.Numbers.Count, bare.Number(3)), Is.EqualTo(((string)null, 0, 0)), "no word, no numbers, and a number past the end is 0");
        }

        [Test]
        public void MoreNumbersThanItCarriesAreRefusedOnBothSides()
        {
            Assert.Throws<ArgumentException>(() => new ModeCommand("golf", "shot", "p1", null, new int[ModeCommand.MostNumbers + 1]));
            var w = new LockstepWriter();
            w.Text("golf");
            w.Text("shot");
            w.Text("p1");
            w.Text(null);
            w.Natural(ModeCommand.MostNumbers + 1);
            Assert.Throws<LockstepWireException>(() => ModeChannel.Of(LockstepChannels.PlayerName).Read(new LockstepReader(w.ToArray())));
        }

        [Test]
        public void ABatchHandsItToTheModeThatTakesItAndAWorldWithoutOneLetsItPass()
        {
            var w = new World(ChemistryTests.R, 16, 16, 1, "grass");
            var counter = new Counter(w);
            w.Install(counter);
            var batch = new TickBatch(1);
            batch.Modes.Add(new ModeCommand("other", "x", "p1"));
            batch.Modes.Add(new ModeCommand("count", "place", "p1", "ball", new[] { 4, 5 }));
            batch.RunOn(w, RuleSet.Plain(ChemistryTests.R), out _);
            Assert.That(counter.Heard, Is.EqualTo(new[] { "place p1 ball 4,5 at 0" }), "the other mode's passes by; this one's lands before the tick");

            var bare = new World(ChemistryTests.R, 16, 16, 1, "grass");
            string before = bare.CastHash();
            var again = new TickBatch(1);
            again.Modes.Add(new ModeCommand("count", "place", "p1"));
            Assert.DoesNotThrow(() => again.Prepare(bare, RuleSet.Plain(ChemistryTests.R), out _));
            Assert.That(bare.CastHash(), Is.EqualTo(before));
        }
    }
}
