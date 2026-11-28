// The game modes a world plays (docs/design/architecture-review.md step 9, D9, D22): the defense field, the Hold with its
// progress, and the Gauntlet's course, Chem.Play's systems, each with its own state, and the cost field the first two
// work out their ways in. A WorldMode: the world calls it in install order where it always called these. Its state is in
// its slot, as golf's is: "defense", "hold", "progress" and "course" in the save, and in the casts checksum text the
// zones, the runs, the Hold, the points, the run's wizards and the defense field. A map's hold.json lays the Hold's site. Install puts them on a world once, before it ticks or
// loads what a mode does: every place that makes a world to play (the view, the runners, the tools, a peer) installs
// them, and a joiner's world takes them from the one it replaces (World.InstallModesOf). World.Play() is how code
// outside the core reaches them.
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Chem
{
    public sealed class PlayModes : WorldMode
    {
        readonly WayField ways = new WayField();

        PlayModes(World world)
            : base(world)
        {
            Course = new CourseSystem(world);
            Defense = new DefenseSystem(world, ways);
            Hold = new HoldSystem(world, ways, Defense);
            Progress = new ProgressSystem(world, Hold);
            Hold.Progress = Progress;
        }

        public static World Install(World world)
        {
            world.Install(new PlayModes(world));
            return world;
        }

        public CourseSystem Course { get; }

        public DefenseSystem Defense { get; }

        public HoldSystem Hold { get; }

        public ProgressSystem Progress { get; }

        public override WorldMode MadeFor(World world) => new PlayModes(world);

        public override void LoadSlot(JObject save)
        {
            if (save == null) return;
            Course.Load(save);
            Hold.Load(save);
            Progress.Load(save);
            Defense.Load(save);
        }

        public override void SaveSlot(JObject save)
        {
            Defense.Save(save);
            Hold.Save(save);
            Progress.Save(save);
            Course.Save(save);
        }

        public override string SlotText() => Course.ZoneText() + Course.Text() + Hold.Text() + Progress.Text() + Hold.RunText() + Defense.FieldText();

        public override void MapLaid(string dir)
        {
            if (WorldHold.Load(dir) is { } site && World.InBounds(site.Heart.x, site.Heart.y)) Hold.Set(site);
        }

        public override void Tick()
        {
            Defense.Tick();
            Hold.Tick();
        }

        public override bool StartMoment(string id) => Hold.StartMoment(id);

        public override bool Apply(DefenseCommand command)
        {
            Defense.Apply(command);
            return true;
        }

        public override bool Apply(CourseCommand command)
        {
            Course.Apply(command);
            return true;
        }

        public override SpellZone ZoneAgainst(SpellDef spell, int x, int y) => Course.ZoneAgainst(spell, x, y);

        public override bool ReadsStand(int x, int y) => Hold.ReadsStand(x, y);

        public override bool HoldsBack(string player) => !Progress.AllOpen(player);

        public override bool Opens(string player, System.Func<UnlockDef, bool> gives) => Progress.Opens(player, gives);

        public override bool Bring(string player, int points) => Progress.Bring(player, points);

        public override bool KitFor(string player) => Hold.KitFor(player);

        public override bool AttuneBarred(string player, string element) => Hold.AttuneBarred(player, element);

        public override IEnumerable<UpgradeDef> UpgradesOf(string player) => Hold.UpgradesOf(player);

        public override bool Pick(string player, string upgrade) => Hold.Pick(player, upgrade);
    }
}
