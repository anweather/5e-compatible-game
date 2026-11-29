// Spell golf (docs/BACKLOG.md 24, docs/design/golf-clubs.md): the course's hole and ball, the players' balls and their
// dropped holes, as data. Ported from sandbox/src/golf.ts and grown since. A GolfCommand puts the course's ball on its
// tee; each tick (after the boulders) a ball with way on it flies or rolls when its time comes: in the air it carries
// over water and hills, on the ground it rolls on, harder down a slope and slower up one, bounces back off what blocks
// it (rock, a raised wall) and runs on downhill when it slows. Water or leaving the course puts it back where it was
// hit from (the course's ball: its tee) for a stroke's penalty; reaching a hole slowly enough drops it in. A club's
// shot is a stroke; a spell only nudges it (its force, or a landing's blast: further for its level and charge, less
// the cells it landed off the ball).
//
// Anyone can play (docs/design/world-acts.md). An act places the course's ball and cup anywhere, a new round each time;
// a placed cup takes a ball that stops or passes within cupReach. Players shooting at the course's ball take turns: who
// just hit it waits for someone else's shot, or for turnTicks, so one who walks off stalls nobody. A player's own ball
// (GolfBall, one each) and dropped hole (GolfHole, one each) are theirs alone, in the order first placed. The ball
// going in raises the holed event (World.Triggers.cs). Each ball is a Body the core steps (D22); GolfMode.cs is golf's
// mode, installed on a world that plays it; its numbers are sim.json's "golf" (GolfParams, RuleModes.cs, and
// GolfClubs.cs for the clubs').
using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;

namespace Chem
{
    public readonly struct GolfCommand
    {
        public GolfCommand(int teeX, int teeY, int holeX, int holeY)
        {
            TeeX = teeX;
            TeeY = teeY;
            HoleX = holeX;
            HoleY = holeY;
        }

        public int TeeX { get; }
        public int TeeY { get; }
        public int HoleX { get; }
        public int HoleY { get; }

        public const string FileName = "golf.json";

        public static GolfCommand? Load(string worldDir)
        {
            string path = Path.Combine(worldDir, FileName);
            if (!File.Exists(path)) return null;
            var o = JObject.Parse(File.ReadAllText(path));
            if (!(o["tee"] is JArray tee) || tee.Count != 2 || !(o["hole"] is JArray hole) || hole.Count != 2)
                throw new FormatException($"{FileName}: the course needs \"tee\": [x, y] and \"hole\": [x, y]");
            return new GolfCommand((int)tee[0], (int)tee[1], (int)hole[0], (int)hole[1]);
        }
    }

    public sealed class GolfBall
    {
        public string Owner;
        public int Strokes;
        public bool Holed;
        public int FromX, FromY;
        public string Club;

        public Body Body { get; private set; } = new Body();

        public int X { get => Body.X; set => Body.X = value; }
        public int Y { get => Body.Y; set => Body.Y = value; }

        public bool Moving => !Holed && Body.Moving;

        internal GolfBall Copy()
        {
            var copy = (GolfBall)MemberwiseClone();
            copy.Body = Body.Copy();
            return copy;
        }
    }

    public sealed class GolfHole
    {
        public string Owner;
        public int X, Y;

        internal GolfHole Copy() => (GolfHole)MemberwiseClone();
    }

    public sealed class GolfState
    {
        public int TeeX, TeeY, HoleX, HoleY;
        public string LastBy;
        public int TurnEnds;
        public bool Placed, NoBall, NoCup;

        public GolfBall Course { get; private set; } = new GolfBall();
        public List<GolfBall> Balls { get; private set; } = new List<GolfBall>();
        public List<GolfHole> Holes { get; private set; } = new List<GolfHole>();

        public Body Ball => Course.Body;

        public int X { get => Ball.X; set => Ball.X = value; }
        public int Y { get => Ball.Y; set => Ball.Y = value; }
        public int Dir { get => Ball.Dir; set => Ball.Dir = value; }
        public int Roll { get => Ball.Roll; set => Ball.Roll = value; }
        public int Carry { get => Ball.Carry; set => Ball.Carry = value; }
        public int Age { get => Ball.Age; set => Ball.Age = value; }
        public int Strokes { get => Course.Strokes; set => Course.Strokes = value; }
        public bool Holed { get => Course.Holed; set => Course.Holed = value; }

        public bool Moving => !Holed && Ball.Moving;
        public bool InPlay => !Holed && !NoBall;
        internal bool Plain => LastBy == null && !Placed;

        public GolfBall BallOf(string player) => player == null ? null : Balls.Find(b => b.Owner == player);

        public GolfHole HoleOf(string player) => player == null ? null : Holes.Find(h => h.Owner == player);

        internal GolfState Copy()
        {
            var copy = CourseCopy();
            copy.Balls = Balls.ConvertAll(b => b.Copy());
            copy.Holes = Holes.ConvertAll(h => h.Copy());
            return copy;
        }

        internal GolfState CourseCopy()
        {
            var copy = (GolfState)MemberwiseClone();
            copy.Course = Course.Copy();
            copy.Balls = new List<GolfBall>();
            copy.Holes = new List<GolfHole>();
            return copy;
        }
    }
}
