// The raiders on the world (docs/design/architecture-review.md step 9, D9): a system the world owns and runs itself,
// since spells, strikes, reactions, acts and the save all reach them. These are its handles and what the view and the
// modes read of them; RaiderSystem.cs is the system. A DragonCommand goes to the modes: the dragon is one
// (Runtime/Dragon, DragonMode), and a world without it lets the command go.
namespace Chem
{
    public sealed partial class World
    {
        public RaiderSystem RaiderSystem { get; private set; }

        public const string ShovedStatus = RaiderSystem.ShovedStatus, ThrownStatus = RaiderSystem.ThrownStatus;

        public const string ClimbRoute = "climb", FlyRoute = "fly";

        internal const string LandedStatus = "landed";

        void MakeSystems()
        {
            chance = new ChanceRouter(this);
            RaiderSystem = new RaiderSystem(this);
        }

        public System.Collections.Generic.IReadOnlyList<Raider> Raiders => RaiderSystem.Raiders;

        public Raider RaiderAt(int x, int y) => RaiderSystem.RaiderAt(x, y);

        public Raider SpawnRaider(string kind, int x, int y, int hp) => RaiderSystem.SpawnRaider(kind, x, y, hp);

        public bool Flying(Raider r) => Flies(r, Rules.Entity(r.Kind));

        internal static bool Flies(Raider r, EntityDef def) => def.Raider?.Route == FlyRoute && r.StatusOf(LandedStatus) == 0;

        public void ApplyDragon(DragonCommand command)
        {
            foreach (var m in installed)
                if (m.Apply(command)) return;
            FinishTick();
        }
    }
}
