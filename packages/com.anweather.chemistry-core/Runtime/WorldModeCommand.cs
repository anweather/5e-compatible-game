// A world mode's command (D22, docs/design/minigames.md, docs/design/golf-clubs.md): what a player asks of a mode the
// world doesn't know, as one generic command so a mode adds its own without a list of its own in the batch. The mode's
// name, a kind, the player (named by the host as it takes one), a word and up to MostNumbers whole numbers. It joins a
// TickBatch's Modes, runs after the strikes, and the world hands it to the first installed mode that takes it
// (WorldMode.Apply); a world without that mode does nothing with it. ModeChannel is its lockstep channel, "modes".
// Golf's place, shot, hole and lift are ones.
using System;
using System.Collections.Generic;
using Chem.Lockstep;

namespace Chem
{
    public readonly struct ModeCommand
    {
        public const int MostNumbers = 16;

        readonly int[] numbers;

        public ModeCommand(string mode, string kind, string player, string word = null, IReadOnlyList<int> numbers = null)
        {
            if (string.IsNullOrEmpty(mode)) throw new ArgumentException("a mode command names its mode", nameof(mode));
            if (numbers != null && numbers.Count > MostNumbers) throw new ArgumentException($"a mode command carries at most {MostNumbers} numbers", nameof(numbers));
            Mode = mode;
            Kind = kind;
            Player = player;
            Word = word;
            this.numbers = new int[numbers?.Count ?? 0];
            for (int i = 0; i < this.numbers.Length; i++) this.numbers[i] = numbers[i];
        }

        public string Mode { get; }
        public string Kind { get; }
        public string Player { get; }
        public string Word { get; }
        public IReadOnlyList<int> Numbers => numbers ?? Array.Empty<int>();

        public int Number(int at) => at >= 0 && at < Numbers.Count ? Numbers[at] : 0;

        public ModeCommand By(string player) => new ModeCommand(Mode, Kind, player, Word, Numbers);
    }

    public static class ModeChannel
    {
        public const string Name = "modes";

        public static LockstepChannel<ModeCommand> Of(Func<PeerId, string> player) => new LockstepChannel<ModeCommand>(Name, Write, Read,
            (b, c) => b.Modes.Add(c))
        {
            Named = (c, from) => c.By(player(from)),
        };

        static void Write(LockstepWriter w, ModeCommand c)
        {
            w.Text(c.Mode);
            w.Text(c.Kind);
            w.Text(c.Player);
            w.Text(c.Word);
            w.Natural((uint)c.Numbers.Count);
            foreach (int n in c.Numbers) w.Number(n);
        }

        static ModeCommand Read(LockstepReader r)
        {
            string mode = r.Text(), kind = r.Text(), player = r.Text(), word = r.Text();
            uint count = r.Natural();
            if (count > ModeCommand.MostNumbers) throw new LockstepWireException($"a mode command carries at most {ModeCommand.MostNumbers} numbers, not {count}");
            var numbers = new int[count];
            for (int i = 0; i < numbers.Length; i++) numbers[i] = r.Number();
            if (string.IsNullOrEmpty(mode)) throw new LockstepWireException("a mode command names its mode");
            return new ModeCommand(mode, kind, player, word, numbers);
        }
    }
}
