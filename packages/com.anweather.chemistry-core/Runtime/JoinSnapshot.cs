// Late join from a snapshot (docs/design/player-saves.md, step 6): a joiner loads the host's world as it stood between two
// ticks, then replays only the batches after it, rather than the whole history from tick 0 (NetChem's Timeline). The
// snapshot is the host's world save (World.Save, its land's marks included), the mods in force outside a room (a room's
// are in its save), and the host's checksum at that tick, the same parts peers compare (NetChem.Checksum). A joiner
// loads it over its own map, rules and land, and is refused, saying why, unless they're the host's and the load comes
// back to that checksum: a part of the world the save misses shows there, not ticks later as a desync. The joiner's
// world takes the modes of the one it replaces (modesOf) before that check: a mode's slot is in the checksum (D22).
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Chem
{
    public sealed class JoinSnapshot
    {
        public const int Format = 1;

        public static readonly IReadOnlyList<string> SimParts = new[] { "cells", "rules", "things", "sky", "casts and stands", "audit", "land", "chance" };

        public static IReadOnlyList<string> PartNamesOf(World world)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            return SimParts.Concat(world.PartModes().Select(m => m.PartName)).ToArray();
        }

        JoinSnapshot(int tick, string save, IReadOnlyList<ActiveMod> mods, IReadOnlyList<string> checksum)
        {
            Tick = tick;
            Save = save;
            Mods = mods;
            Checksum = checksum;
        }

        public int Tick { get; }
        public string Save { get; }
        public IReadOnlyList<ActiveMod> Mods { get; }
        public IReadOnlyList<string> Checksum { get; }

        public static string[] ChecksumOf(World world)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            var sim = new[] { world.CellHash(), world.Rules.Fingerprint, world.ThingsNow.Fingerprint, world.SkyHash(), world.CastHash(), world.AuditHash(), world.LandHash(), world.ChanceHash() };
            return sim.Concat(world.PartModes().Select(m => Fnv1a.Hash(m.PartText()))).ToArray();
        }

        public static JoinSnapshot Take(World world, IChunkSource source, RuleSet rules)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            string save = world.Save(source);
            var mods = world.Room == null ? rules.Mods.ToArray() : Array.Empty<ActiveMod>();
            return new JoinSnapshot(world.Tick, save, mods, ChecksumOf(world));
        }

        public string Text() => new JObject
        {
            ["format"] = Format,
            ["tick"] = Tick,
            ["mods"] = new JArray(Mods.Select(m => new JArray(m.Id, m.Json))),
            ["checksum"] = new JArray(Checksum.Cast<object>().ToArray()),
            ["world"] = Save,
        }.ToString(Formatting.None);

        public static JoinSnapshot Parse(string text)
        {
            JObject o;
            try
            {
                o = JObject.Parse(text ?? "");
            }
            catch (JsonReaderException e)
            {
                throw new SaveException($"That isn't a snapshot: {e.Message}");
            }
            if ((int?)o["format"] != Format) throw new SaveException($"This snapshot doesn't fit: format {o["format"]}, not {Format}");
            if (!(o["checksum"] is JArray sum) || sum.Count < SimParts.Count || !(o["world"] is JValue world) || o["tick"] == null)
                throw new SaveException("That isn't a snapshot: its tick, checksum or world is missing");
            var mods = (o["mods"] as JArray ?? new JArray()).Select(m => new ActiveMod((string)m[0], (string)m[1])).ToArray();
            return new JoinSnapshot((int)o["tick"], (string)world, mods, sum.Select(p => (string)p).ToArray());
        }

        public (World world, RuleSet rules) Join(Rules baseRules, IChunkSource source, int[] land = null, ModBudgets budgets = null, World modesOf = null)
        {
            if (baseRules == null) throw new ArgumentNullException(nameof(baseRules));
            RuleSet rules;
            try
            {
                rules = Mods.Count == 0 ? RuleSet.Plain(baseRules) : RuleSet.Plain(baseRules).WithMods(Mods);
            }
            catch (ModException e)
            {
                throw new SaveException($"This snapshot doesn't fit: its mods don't go on these rules ({e.Message})");
            }
            var world = World.Load(Save, IsRoom ? baseRules : rules.Effective, source, budgets, land);
            if (modesOf != null) world.InstallModesOf(modesOf);
            var now = ChecksumOf(world);
            if (now.Length != Checksum.Count)
                throw new SaveException($"This snapshot doesn't come back to the host's world at tick {Tick}: the host's world has {Checksum.Count - SimParts.Count} modes with a part, here {now.Length - SimParts.Count}");
            var names = PartNamesOf(world);
            for (int p = 0; p < now.Length; p++)
                if (now[p] != Checksum[p])
                    throw new SaveException($"This snapshot doesn't come back to the host's world at tick {Tick}: its {names[p]} differ (host {Checksum[p]}, here {now[p]})");
            return (world, rules);
        }

        bool IsRoom => JObject.Parse(Save)["room"] != null;
    }
}
