// Spell golf's mode (docs/BACKLOG.md 24, D22, docs/design/minigames.md, docs/design/golf-clubs.md): the course and the
// players' balls and holes, over the world's cells, tick, rules and log. Ported from sandbox/src/golf.ts; the data is
// Golf.cs, which says how a ball goes. A world that plays golf installs one (GolfMode.Install), and a joiner's world
// takes it from the one it replaces. Each ball is a Body: the world steps them after the boulders (the course's ball
// first, then the players' in the order first placed), a club-hit one its club's cells a tick, and this answers their
// events (out of bounds, a bounce, where one comes to, at rest). Spells strike or land on them through the world's
// events and only nudge them. Golf's mode commands (GolfCommands) place a player's ball, shoot one with a club, drop a
// player's hole and lift a ball. It reads the cells (and the land's hills under them), the wizards' stands and the
// rules; it writes its GolfState, the log and the holed event, and raises BallShot, BallStopped and BallHoled for a
// mode on top of it (HORSE). Its slot is what the world wrote for golf before it was a mode: "golf" in the save, after
// the machines, "|g..." in the casts checksum text after the boulders, and "golf" first in the dragon's start; the
// players' balls and holes follow it ("golfBalls", "golfHoles"; "|b...", "|h..."), only when there are any. A map's
// golf.json lays its hole.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Chem
{
    public sealed class GolfMode : WorldMode
    {
        public const string ActKind = "golf", Ball = "golf-ball", Cup = "cup";
        const string BallsKey = "golfBalls", HolesKey = "golfHoles";

        GolfState state, start;
        Body[] bodies = Array.Empty<Body>();
        GolfClubs clubs;
        Rules clubsFor;

        GolfMode(World world)
            : base(world)
        {
        }

        public event Action<GolfBall> BallShot, BallStopped, BallHoled;

        public static World Install(World world)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            world.Install(new GolfMode(world));
            return world;
        }

        public static GolfMode Of(World world) => world?.Mode<GolfMode>();

        public override WorldMode MadeFor(World world) => new GolfMode(world);

        public GolfState State
        {
            get => state;
            internal set
            {
                state = value;
                Rebody();
            }
        }

        void Rebody()
        {
            var g = state;
            if (g == null)
            {
                bodies = Array.Empty<Body>();
                return;
            }
            bodies = new Body[1 + g.Balls.Count];
            bodies[0] = g.Ball;
            for (int i = 0; i < g.Balls.Count; i++) bodies[i + 1] = g.Balls[i].Body;
        }

        public override IReadOnlyList<Body> Bodies => bodies;

        GolfParams P => World.Rules.Sim.Golf;

        public GolfClubs Clubs
        {
            get
            {
                if (clubsFor != World.Rules) (clubs, clubsFor) = (GolfClubs.Of(World.Rules), World.Rules);
                return clubs;
            }
        }

        GolfBall BallOf(Body body)
        {
            var g = State;
            if (g == null) return null;
            if (body == g.Ball) return g.Course;
            return g.Balls.Find(b => b.Body == body);
        }

        bool IsCourse(GolfBall ball) => State != null && ball == State.Course;

        public void Apply(GolfCommand command)
        {
            var world = World;
            world.FinishTick();
            if (!world.InBounds(command.TeeX, command.TeeY) || !world.InBounds(command.HoleX, command.HoleY)) return;
            var laid = new GolfState { TeeX = command.TeeX, TeeY = command.TeeY, HoleX = command.HoleX, HoleY = command.HoleY, X = command.TeeX, Y = command.TeeY, Dir = -1 };
            KeepPlayers(laid, State);
            State = laid;
            world.AddLog("The ball is on the tee: hole it in as few strokes as you can", LogKind.Notable);
        }

        public override bool Apply(ModeCommand command)
        {
            if (command.Mode != GolfCommands.Mode) return false;
            string player = command.Player;
            if (player == null) return Refuse(command.Kind, "A golf command needs its player");
            switch (command.Kind)
            {
                case GolfCommands.Place:
                    PlaceBall(player, command.Number(0), command.Number(1));
                    break;
                case GolfCommands.Shot:
                    Shoot(player, command.Word, (command.Number(0), command.Number(1)), (command.Number(2), command.Number(3)), command.Number(4));
                    break;
                case GolfCommands.Hole:
                    DropHole(player, command.Number(0), command.Number(1));
                    break;
                case GolfCommands.Lift:
                    LiftBall(player);
                    break;
                default:
                    Refuse(command.Kind, "Golf has no such command");
                    break;
            }
            return true;
        }

        static void KeepPlayers(GolfState to, GolfState from)
        {
            if (from == null) return;
            to.Balls.AddRange(from.Balls);
            to.Holes.AddRange(from.Holes);
        }

        public override void MapLaid(string dir)
        {
            if (GolfCommand.Load(dir) is { } hole) Apply(hole);
        }

        public override void SpellStruck(Body body, SpellDef spell, int dir)
        {
            if (spell.ForcePush <= 0 && spell.ForceThrow <= 0) return;
            Nudge(BallOf(body), spell, dir, spell.ForcePush * P.PushRoll + spell.ForceThrow, spell.ForceThrow * P.ThrowCarry);
        }

        public override void SpellLanded(Body body, SpellDef spell, List<(int x, int y)> cells, (int x, int y) landed, int dir, int charge)
        {
            var ball = BallOf(body);
            if (ball == null || spell.ForcePush > 0 || spell.ForceThrow > 0) return;
            var world = World;
            int dx = world.DeltaX(landed.x, ball.X), dy = world.DeltaY(landed.y, ball.Y);
            int off = Math.Max(Math.Abs(dx), Math.Abs(dy));
            Nudge(ball, spell, World.DirOf(dx, dy, dir), Math.Max(1, (P.PushRoll + spell.Level * P.LevelRoll) * charge - off), 0);
        }

        void Nudge(GolfBall ball, SpellDef s, int dir, int roll, int carry)
        {
            if (ball == null || !InPlay(ball) || dir < 0 || (roll <= 0 && carry <= 0)) return;
            ball.Club = null;
            ball.Body.Launch(dir, roll, carry);
            World.AddLog($"The {s.Name.ToLowerInvariant()} nudges {Whose(ball)} {DirName(dir)}");
        }

        bool InPlay(GolfBall ball) => !ball.Holed && (!IsCourse(ball) || !State.NoBall);

        static string Whose(GolfBall ball) => ball.Owner == null ? "the ball" : $"{TriggerDef.PeerOf(ball.Owner)}'s ball";

        bool TurnOpen(GolfState g, string player)
        {
            var world = World;
            if (player != g.LastBy) return true;
            world.ReadStands();
            if (!Waiting(g)) return true;
            world.LogOnce($"turn#{World.Whole(g.Strokes)}", $"{TriggerDef.PeerOf(player)} just played: it's someone else's shot", LogKind.Notable);
            return false;
        }

        public bool Waiting(GolfState g) =>
            g.LastBy != null && World.Tick < g.TurnEnds && World.Stands.Values.Any(w => w.Player != g.LastBy && !w.Down && InCourse(g, w.X, w.Y));

        bool Refuse(string kind, string why)
        {
            World.LogOnce($"golf-refused#{World.Whole(World.Tick)}#{kind}#{why}", why);
            return true;
        }

        bool Open(int x, int y)
        {
            var world = World;
            return world.InBounds(x, y) && world.IsActiveAt(x, y) && !world.IsBlocking(world.At(x, y)) && !World.InWater(world.At(x, y));
        }

        GolfState StateForPlayers(int x, int y) =>
            State ?? (State = new GolfState { TeeX = x, TeeY = y, HoleX = x, HoleY = y, X = x, Y = y, Dir = -1, NoBall = true, NoCup = true, Placed = true });

        void PlaceBall(string player, int x, int y)
        {
            if (!Open(x, y))
            {
                Refuse(GolfCommands.Place, "A ball needs open, dry ground");
                return;
            }
            var g = StateForPlayers(x, y);
            var ball = g.BallOf(player);
            if (ball == null)
            {
                ball = new GolfBall { Owner = player };
                g.Balls.Add(ball);
                Rebody();
            }
            ball.Body.Launch(-1, 0, 0);
            (ball.X, ball.Y, ball.FromX, ball.FromY, ball.Strokes, ball.Holed, ball.Club) = (x, y, x, y, 0, false, null);
            World.AddLog($"{TriggerDef.PeerOf(player)}'s ball is down: take a club to it", LogKind.Notable);
        }

        void LiftBall(string player)
        {
            var g = State;
            var ball = g?.BallOf(player);
            if (ball == null) return;
            g.Balls.Remove(ball);
            Rebody();
            World.AddLog($"{TriggerDef.PeerOf(player)} picks up their ball");
        }

        void DropHole(string player, int x, int y)
        {
            var g = State;
            if (!Open(x, y) || (g != null && !g.NoBall && g.TeeX == x && g.TeeY == y))
            {
                Refuse(GolfCommands.Hole, "A hole needs open, dry ground off the tee");
                return;
            }
            g = StateForPlayers(x, y);
            var hole = g.HoleOf(player);
            if (hole == null)
            {
                hole = new GolfHole { Owner = player };
                g.Holes.Add(hole);
            }
            (hole.X, hole.Y) = (x, y);
            World.AddLog($"{TriggerDef.PeerOf(player)}'s hole is dropped", LogKind.Notable);
        }

        void Shoot(string player, string clubId, (int x, int y) at, (int x, int y) heading, int power)
        {
            var g = State;
            var club = Clubs.Club(clubId);
            if (club == null)
            {
                Refuse(GolfCommands.Shot, "That isn't a golf club");
                return;
            }
            var ball = BallAt(g, player, at);
            if (ball == null || ball.Holed)
            {
                Refuse(GolfCommands.Shot, "There's no ball of yours to hit there");
                return;
            }
            if (ball.Moving)
            {
                Refuse(GolfCommands.Shot, "The ball is still moving");
                return;
            }
            if (heading.x == 0 && heading.y == 0)
            {
                Refuse(GolfCommands.Shot, "A shot needs a way to go");
                return;
            }
            bool course = IsCourse(ball);
            if (course && !TurnOpen(g, player)) return;
            var (carry, roll) = club.At(power, Clubs.Power);
            (ball.FromX, ball.FromY) = course ? (g.TeeX, g.TeeY) : (ball.X, ball.Y);
            ball.Club = club.Id;
            ball.Body.Launch(heading.x, heading.y, roll, carry);
            ball.Strokes++;
            if (course) (g.LastBy, g.TurnEnds) = (player, World.Tick + P.TurnTicks);
            World.AddLog($"Stroke {World.Whole(ball.Strokes)}: {TriggerDef.PeerOf(player)}'s {ClubName(club.Id)} sends {Whose(ball)} {DirName(ball.Body.Dir)}");
            BallShot?.Invoke(ball);
        }

        static GolfBall BallAt(GolfState g, string player, (int x, int y) at)
        {
            if (g == null) return null;
            var own = g.BallOf(player);
            if (own != null && own.X == at.x && own.Y == at.y) return own;
            return g.InPlay && g.X == at.x && g.Y == at.y ? g.Course : null;
        }

        string ClubName(string id) => World.Rules.Items.TryGetValue(id, out var item) ? item.Name.ToLowerInvariant() : id;

        public override bool KnowsAct(string kind, string what) => kind == ActKind && (what == Ball || what == Cup);

        public override string ActStays(string kind) => kind == ActKind ? "a ball or cup can't be taken back: place it again somewhere else" : null;

        public override int Act(string kind, string what, List<(int x, int y)> cells)
        {
            if (cells.Count == 0) return 0;
            var world = World;
            var (x, y) = cells[0];
            if (!Open(x, y)) return 0;
            var g = State ?? new GolfState { TeeX = x, TeeY = y, HoleX = x, HoleY = y, NoBall = true, NoCup = true };
            bool ball = what == Ball;
            if (ball ? !g.NoCup && g.HoleX == x && g.HoleY == y : !g.NoBall && g.TeeX == x && g.TeeY == y) return 0;
            if (ball) (g.TeeX, g.TeeY, g.NoBall) = (x, y, false);
            else (g.HoleX, g.HoleY, g.NoCup) = (x, y, false);
            if (g.NoCup) (g.HoleX, g.HoleY) = (g.TeeX, g.TeeY);
            if (g.NoBall) (g.TeeX, g.TeeY) = (g.HoleX, g.HoleY);
            g.Ball.Launch(-1, 0, 0);
            g.Course.Club = null;
            (g.X, g.Y, g.Strokes, g.Holed) = (g.TeeX, g.TeeY, 0, false);
            (g.LastBy, g.TurnEnds, g.Placed) = (null, 0, true);
            State = g;
            string placed = ball ? "ball" : "cup", wanted = ball ? "cup" : "ball";
            world.AddLog(g.NoBall || g.NoCup ? $"A {placed} is placed: it wants a {wanted}" : "Ball and cup are placed: hit it in with a club, taking turns", LogKind.Notable);
            return 1;
        }

        public override bool BodyMoves(Body body) => BallOf(body) is { } ball && !ball.Holed;

        public override int BodyEvery(Body body) => P.Every;

        public override int BodySteps(Body body)
        {
            var club = Clubs.Club(BallOf(body)?.Club);
            if (club == null) return 1;
            return body.Carry > 0 ? club.Air : Clubs.RollSteps;
        }

        public override bool BodyMayEnter(Body body, int x, int y)
        {
            var ball = BallOf(body);
            return ball != null && (!IsCourse(ball) || InCourse(State, x, y));
        }

        public override void BodyLeft(Body body) => LoseBall(BallOf(body), "out of bounds");

        public override void BodyBounced(Body body, int x, int y) =>
            World.LogOnce($"bounce#{World.Whole(x)}:{World.Whole(y)}", "The ball bounces back off the rock");

        public override bool BodyArrived(Body body)
        {
            var g = State;
            var ball = BallOf(body);
            var world = World;
            if (World.InWater(world.At(ball.X, ball.Y)))
            {
                LoseBall(ball, "in the water");
                return true;
            }
            foreach (var (hx, hy, reach) in HolesFor(ball))
            {
                if (Math.Abs(world.DeltaX(hx, ball.X)) > reach || Math.Abs(world.DeltaY(hy, ball.Y)) > reach) continue;
                if (body.Roll > Clubs.HoleSpeed)
                {
                    world.LogOnce($"lip#{World.Whole(hx)}:{World.Whole(hy)}:{World.Whole(ball.Strokes)}", $"{Upper(Whose(ball))} runs over the hole: too fast to drop");
                    return false;
                }
                Hole(g, ball, hx, hy);
                return true;
            }
            return false;
        }

        IEnumerable<(int x, int y, int reach)> HolesFor(GolfBall ball)
        {
            var g = State;
            if (!g.NoCup) yield return (g.HoleX, g.HoleY, IsCourse(ball) && !g.Placed ? 0 : P.CupReach);
            foreach (var h in g.Holes) yield return (h.X, h.Y, P.CupReach);
        }

        void Hole(GolfState g, GolfBall ball, int hx, int hy)
        {
            (ball.X, ball.Y) = (hx, hy);
            ball.Holed = true;
            ball.Body.Roll = ball.Body.Carry = 0;
            string done = ball.Strokes == 1 ? "in one!" : $"in {World.Whole(ball.Strokes)}!";
            World.AddLog(ball.Owner == null ? $"Holed {done}" : $"{TriggerDef.PeerOf(ball.Owner)} holed out {done}", LogKind.Notable);
            World.RaiseHoled(ball.Owner ?? g.LastBy, hx, hy);
            BallHoled?.Invoke(ball);
        }

        public override void BodyStopped(Body body)
        {
            if (BallOf(body) is { } ball && !ball.Holed) BallStopped?.Invoke(ball);
        }

        static string Upper(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        void LoseBall(GolfBall ball, string where)
        {
            if (ball == null) return;
            var g = State;
            bool course = IsCourse(ball);
            (ball.X, ball.Y) = course ? (g.TeeX, g.TeeY) : (ball.FromX, ball.FromY);
            ball.Body.Roll = ball.Body.Carry = 0;
            ball.Strokes++;
            World.AddLog($"{Upper(Whose(ball))} is {where}: {(course ? "back on the tee" : "back where it was hit from")}, a stroke's penalty", LogKind.Notable);
        }

        bool InCourse(GolfState g, int x, int y)
        {
            int m = P.Margin;
            return x >= Math.Min(g.TeeX, g.HoleX) - m && x <= Math.Max(g.TeeX, g.HoleX) + m
                && y >= Math.Min(g.TeeY, g.HoleY) - m && y <= Math.Max(g.TeeY, g.HoleY) + m;
        }

        static string DirName(int dir) => dir switch { 0 => "north", 1 => "east", 2 => "south", _ => "west" };

        public override void KeepStart() => start = State?.CourseCopy();

        public override void ChunkReset(int cx, int cy)
        {
            var g = State;
            var tee = g ?? start;
            if (tee != null && Chunks.ChunkOf(tee.TeeX) == cx && Chunks.ChunkOf(tee.TeeY) == cy)
            {
                var back = start?.CourseCopy();
                if (back == null && g != null && (g.Balls.Count > 0 || g.Holes.Count > 0))
                    back = new GolfState { TeeX = g.TeeX, TeeY = g.TeeY, HoleX = g.TeeX, HoleY = g.TeeY, X = g.TeeX, Y = g.TeeY, Dir = -1, NoBall = true, NoCup = true, Placed = true };
                if (back != null) KeepPlayers(back, g);
                State = g = back;
            }
            if (g == null) return;
            bool In(int x, int y) => Chunks.ChunkOf(x) == cx && Chunks.ChunkOf(y) == cy;
            if (g.Balls.RemoveAll(b => In(b.X, b.Y)) > 0) Rebody();
            g.Holes.RemoveAll(h => In(h.X, h.Y));
        }

        public override string SlotText() => Text();

        public string Text()
        {
            var g = State;
            if (g == null) return "";
            var c = g.Course;
            var sb = new System.Text.StringBuilder("|g");
            sb.Append(string.Join(":", World.Whole(g.X), World.Whole(g.Y), World.Whole(g.Strokes), g.Holed ? "1" : "0", World.Whole(g.Dir), World.Whole(g.Roll), World.Whole(g.Carry), World.Whole(g.Age)));
            if (!g.Plain || HasShot(c))
                sb.Append(':').Append(string.Join(":", World.Whole(g.TeeX), World.Whole(g.TeeY), World.Whole(g.HoleX), World.Whole(g.HoleY), g.LastBy ?? "", World.Whole(g.TurnEnds), World.Whole(GolfFlags(g))));
            if (HasShot(c)) sb.Append(':').Append(string.Join(":", World.Whole(c.Body.Hx), World.Whole(c.Body.Hy), World.Whole(c.Body.Err), World.Whole(c.Body.CarryFrom), c.Club ?? ""));
            foreach (var b in g.Balls)
            {
                var body = b.Body;
                sb.Append("|b").Append(string.Join(":", b.Owner, World.Whole(b.X), World.Whole(b.Y), World.Whole(body.Dir), World.Whole(body.Roll), World.Whole(body.Carry), World.Whole(body.Age),
                    World.Whole(body.Hx), World.Whole(body.Hy), World.Whole(body.Err), World.Whole(body.CarryFrom), World.Whole(b.Strokes), b.Holed ? "1" : "0", World.Whole(b.FromX), World.Whole(b.FromY), b.Club ?? ""));
            }
            foreach (var h in g.Holes) sb.Append("|h").Append(string.Join(":", h.Owner, World.Whole(h.X), World.Whole(h.Y)));
            return sb.ToString();
        }

        static bool HasShot(GolfBall b) => b.Club != null || b.Body.OnHeading || b.Body.Err != 0;

        static int GolfFlags(GolfState g) => (g.Placed ? 1 : 0) | (g.NoBall ? 2 : 0) | (g.NoCup ? 4 : 0);

        public string Hash() => Fnv1a.Hash(Text());

        public override void SaveSlot(JObject save)
        {
            if (State == null) return;
            save["golf"] = Row(State);
            if (State.Balls.Count > 0) save[BallsKey] = new JArray(State.Balls.Select(BallRow));
            if (State.Holes.Count > 0) save[HolesKey] = new JArray(State.Holes.Select(h => new JArray(h.Owner, h.X, h.Y)));
        }

        public override void SaveStart(JObject start)
        {
            if (this.start != null) start["golf"] = Row(this.start);
        }

        public override void LoadSlot(JObject save)
        {
            if (save == null) return;
            if (save["golf"] is JArray g)
            {
                var read = Read(g);
                if (save[BallsKey] is JArray balls) read.Balls.AddRange(balls.OfType<JArray>().Select(ReadBall));
                if (save[HolesKey] is JArray holes) read.Holes.AddRange(holes.OfType<JArray>().Select(h => new GolfHole { Owner = (string)h[0], X = (int)h[1], Y = (int)h[2] }));
                State = read;
            }
            if (save["start"] is JObject saved) start = saved["golf"] is JArray s ? Read(s) : null;
        }

        static JArray Row(GolfState g)
        {
            var c = g.Course;
            var row = new JArray(g.TeeX, g.TeeY, g.HoleX, g.HoleY, g.X, g.Y, g.Strokes, g.Holed ? 1 : 0, g.Dir, g.Roll, g.Carry, g.Age);
            if (g.Plain && !HasShot(c)) return row;
            row.Add(g.LastBy);
            row.Add(g.TurnEnds);
            row.Add(GolfFlags(g));
            if (!HasShot(c)) return row;
            row.Add(c.Body.Hx);
            row.Add(c.Body.Hy);
            row.Add(c.Body.Err);
            row.Add(c.Body.CarryFrom);
            row.Add(c.Club);
            return row;
        }

        static GolfState Read(JArray g)
        {
            var read = new GolfState
            {
                TeeX = (int)g[0],
                TeeY = (int)g[1],
                HoleX = (int)g[2],
                HoleY = (int)g[3],
                X = (int)g[4],
                Y = (int)g[5],
                Strokes = (int)g[6],
                Holed = (int)g[7] != 0,
                Dir = (int)g[8],
                Roll = (int)g[9],
                Carry = (int)g[10],
                Age = (int)g[11],
                LastBy = g.Count > 12 ? (string)g[12] : null,
                TurnEnds = g.Count > 13 ? (int)g[13] : 0,
                Placed = g.Count > 14 && ((int)g[14] & 1) != 0,
                NoBall = g.Count > 14 && ((int)g[14] & 2) != 0,
                NoCup = g.Count > 14 && ((int)g[14] & 4) != 0,
            };
            if (g.Count > 19)
            {
                var b = read.Ball;
                (b.Hx, b.Hy, b.Err, b.CarryFrom) = ((int)g[15], (int)g[16], (int)g[17], (int)g[18]);
                read.Course.Club = (string)g[19];
            }
            return read;
        }

        static JArray BallRow(GolfBall b)
        {
            var body = b.Body;
            return new JArray(b.Owner, b.X, b.Y, body.Dir, body.Roll, body.Carry, body.Age, body.Hx, body.Hy, body.Err, body.CarryFrom, b.Strokes, b.Holed ? 1 : 0, b.FromX, b.FromY, b.Club);
        }

        static GolfBall ReadBall(JArray r)
        {
            var ball = new GolfBall { Owner = (string)r[0], Strokes = (int)r[11], Holed = (int)r[12] != 0, FromX = (int)r[13], FromY = (int)r[14], Club = (string)r[15] };
            var b = ball.Body;
            (b.X, b.Y, b.Dir, b.Roll, b.Carry, b.Age) = ((int)r[1], (int)r[2], (int)r[3], (int)r[4], (int)r[5], (int)r[6]);
            (b.Hx, b.Hy, b.Err, b.CarryFrom) = ((int)r[7], (int)r[8], (int)r[9], (int)r[10]);
            return ball;
        }
    }
}
