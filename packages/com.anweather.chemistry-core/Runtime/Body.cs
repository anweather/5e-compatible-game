// A body (D22, docs/design/minigames.md): a thrown or rolled thing the core steps a cell at a time, golf's ball the
// first. Its cell, the way it goes (0 north, 1 east, 2 south, 3 west; a mode may keep -1 for not yet), the cells it has left to roll and to
// carry through the air, and its age in ticks since it was launched. All whole numbers. A mode owns it (its Bodies),
// saves it in its slot and answers its events; World.Bodies.cs steps it. A body launched on a heading (Hx, Hy: any
// whole-number way, docs/design/golf-clubs.md) keeps to that line's cells, 8 ways, Err saying where it is between them
// (Bresenham), its Dir the nearest of the four; one launched on a Dir has no heading and steps as bodies always did.
// CarryFrom is the carry it was launched with, so a view can tell how far through its flight it is.
namespace Chem
{
    public sealed class Body
    {
        public const int MostHeading = 1024;

        public int X, Y, Dir, Roll, Carry, Age;
        public int Hx, Hy, Err, CarryFrom;

        public bool Moving => Roll > 0 || Carry > 0;

        public bool OnHeading => Hx != 0 || Hy != 0;

        public void Launch(int dir, int roll, int carry)
        {
            Dir = dir;
            Roll = roll;
            Carry = carry;
            Age = 0;
            Hx = Hy = Err = 0;
            CarryFrom = carry;
        }

        public void Launch(int hx, int hy, int roll, int carry)
        {
            hx = System.Math.Max(-MostHeading, System.Math.Min(MostHeading, hx));
            hy = System.Math.Max(-MostHeading, System.Math.Min(MostHeading, hy));
            if (hx == 0 && hy == 0) throw new System.ArgumentException("a heading needs a way to go");
            Launch(DirOf(hx, hy), roll, carry);
            Hx = hx;
            Hy = hy;
        }

        public static int DirOf(int hx, int hy)
        {
            if (System.Math.Abs(hx) >= System.Math.Abs(hy)) return hx > 0 ? 1 : 3;
            return hy > 0 ? 2 : 0;
        }

        public (int dx, int dy, int err) Next()
        {
            if (!OnHeading) return (World.DirX(Dir), World.DirY(Dir), 0);
            int ax = System.Math.Abs(Hx), ay = System.Math.Abs(Hy), sx = System.Math.Sign(Hx), sy = System.Math.Sign(Hy);
            int major = System.Math.Max(ax, ay), err = Err + System.Math.Min(ax, ay);
            bool minor = 2 * err >= major;
            if (minor) err -= major;
            if (ax >= ay) return (sx, minor ? sy : 0, err);
            return (minor ? sx : 0, sy, err);
        }

        public void TurnBack()
        {
            Dir = (Dir + 2) % 4;
            Hx = -Hx;
            Hy = -Hy;
            Err = 0;
        }

        public void Steer(int dir)
        {
            Dir = dir;
            Hx = Hy = Err = 0;
        }

        public Body Copy() => (Body)MemberwiseClone();
    }
}
