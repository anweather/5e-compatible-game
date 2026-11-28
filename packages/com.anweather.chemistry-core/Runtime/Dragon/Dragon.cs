// The Dragon's flight as data (docs/BACKLOG.md 26, D22): its phase, when the phase ends, which way it flies, which pass
// of how many, how far along, and how many chunks of the pass it has put back. DragonMode owns one while it flies; the
// view reads it through world.Dragon(). Its rules are DragonParams (sim.json "dragon"), read with the rules.
namespace Chem
{
    public enum DragonPhase { None, Warning, Passes, Leaving }

    public sealed class DragonState
    {
        public DragonPhase Phase;
        public int Until;
        public bool AlongX, FromFar, Back;
        public int Pass, Passes;
        public int Travelled, Done;
    }
}
