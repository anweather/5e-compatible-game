// Golf's clubs and shot numbers (docs/design/golf-clubs.md): sim.json "golf"'s clubs (a row per club item: carry and
// roll at full power, cells a tick in the air, the arc's loft for the view), the top of the shot meter (power), the
// cells a tick a club-hit ball rolls (rollSteps) and the most roll a ball may have and still drop in (holeSpeed). Read
// from the rules in force through Rules.ToJson, so the core's own params (GolfParams) stay as they were and a mod or
// the rules MCP's tune changes these as any sim number. GolfCommands makes golf's mode commands (WorldModeCommand.cs): place,
// shot, hole and lift. All whole numbers.
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Chem
{
    public sealed class GolfClub
    {
        public GolfClub(string id, int carry, int roll, int air, int loft)
        {
            Id = id;
            Carry = Math.Max(0, carry);
            Roll = Math.Max(0, roll);
            Air = Math.Max(1, air);
            Loft = Math.Max(0, loft);
        }

        public string Id { get; }
        public int Carry { get; }
        public int Roll { get; }
        public int Air { get; }
        public int Loft { get; }

        public (int carry, int roll) At(int power, int most)
        {
            int p = Math.Max(1, Math.Min(most, power));
            return (Carry * p / most, Math.Max(1, Roll * p / most));
        }
    }

    public sealed class GolfClubs
    {
        readonly List<GolfClub> all = new List<GolfClub>();
        readonly Dictionary<string, GolfClub> byId = new Dictionary<string, GolfClub>(StringComparer.Ordinal);

        public int Power { get; private set; } = 100;
        public int RollSteps { get; private set; } = 2;
        public int HoleSpeed { get; private set; } = 6;

        public IReadOnlyList<GolfClub> All => all;

        public GolfClub Club(string id) => id != null && byId.TryGetValue(id, out var c) ? c : null;

        public static GolfClubs Of(Rules rules)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            return Read(JObject.Parse(rules.ToJson())["sim"]?["golf"] as JObject);
        }

        public static GolfClubs Read(JObject golf)
        {
            var c = new GolfClubs();
            if (golf == null) return c;
            c.Power = Math.Max(1, (int?)golf["power"] ?? c.Power);
            c.RollSteps = Math.Max(1, (int?)golf["rollSteps"] ?? c.RollSteps);
            c.HoleSpeed = Math.Max(0, (int?)golf["holeSpeed"] ?? c.HoleSpeed);
            if (!(golf["clubs"] is JObject clubs)) return c;
            foreach (var p in clubs.Properties())
            {
                if (!(p.Value is JObject row)) continue;
                var club = new GolfClub(p.Name, (int?)row["carry"] ?? 0, (int?)row["roll"] ?? 0, (int?)row["air"] ?? 1, (int?)row["loft"] ?? 0);
                c.all.Add(club);
                c.byId[p.Name] = club;
            }
            return c;
        }
    }

    public static class GolfCommands
    {
        public const string Mode = "golf", Place = "place", Shot = "shot", Hole = "hole", Lift = "lift";

        public static ModeCommand PlaceBall(string player, int x, int y) => new ModeCommand(Mode, Place, player, null, new[] { x, y });

        public static ModeCommand Hit(string player, string club, int ballX, int ballY, int hx, int hy, int power) =>
            new ModeCommand(Mode, Shot, player, club, new[] { ballX, ballY, hx, hy, power });

        public static ModeCommand DropHole(string player, int x, int y) => new ModeCommand(Mode, Hole, player, null, new[] { x, y });

        public static ModeCommand LiftBall(string player) => new ModeCommand(Mode, Lift, player);
    }
}
