// What code outside the core reads of the Dragon (D22): its flight, its count of flights, a pass's line, the breath's
// box and who it catches, as they were the world's before the dragon was a mode of its own. A world without the dragon
// installed has none: no flight, no flights, nothing caught, nothing sheltered by it.
namespace Chem
{
    public static class WorldDragon
    {
        public static DragonState Dragon(this World world) => DragonMode.Of(world)?.State;

        public static int DragonFlights(this World world) => DragonMode.Of(world)?.Flights ?? 0;

        public static (int middle, bool back) PassLine(this World world, DragonState flight, int pass) =>
            DragonMode.Of(world)?.PassLine(flight, pass) ?? (0, false);

        public static bool BreathBox(this World world, out int x0, out int y0, out int x1, out int y1)
        {
            x0 = y0 = x1 = y1 = 0;
            return DragonMode.Of(world)?.BreathBox(out x0, out y0, out x1, out y1) ?? false;
        }

        public static bool CaughtByBreath(this World world, int x, int y) => DragonMode.Of(world)?.CaughtByBreath(x, y) ?? false;

        public static bool ShelteredFromBreath(this World world, int x, int y) => DragonMode.Of(world)?.ShelteredFromBreath(x, y) ?? false;
    }
}
