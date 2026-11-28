using System.IO;
using System.Linq;
using Chem;
using NUnit.Framework;

// The game house's data (docs/design/game-house.md): each map whose map.json places one has four sets of golf's three clubs lying on the
// house's cells in its things (the valley's things.json and the hills' map.json "things"; the Scale Island's come from the valley's
// through the bake, so its house is the valley's moved as the nine is), and the house stands near the map's spawn.
public class GameHouseTests
{
    static readonly string[] Set = { ItemIds.GolfDriver, ItemIds.GolfWedge, ItemIds.GolfPutter };
    const int Sets = 4;
    const int NearSpawnCells = 12;

    static string Map(string id) => Path.Combine(ChemGrid.Folders.Repo, "world", "maps", id);

    [TestCase("valley")]
    [TestCase("hills-12x10")]
    public void TheRackHoldsTheClubs(string id)
    {
        var house = GameHouse.Read(Map(id));
        Assert.That(house, Is.Not.Null, $"{id}'s map.json has \"{GameHouse.Key}\"");
        var onRack = WorldThings.Load(Map(id)).All.Where(t => GameHouse.Covers(house, t.CellX, t.CellY)).Select(t => t.Kind).ToList();
        Assert.That(onRack, Is.EquivalentTo(Enumerable.Repeat(Set, Sets).SelectMany(s => s)), "four sets of golf's three clubs");
    }

    [TestCase("valley")]
    [TestCase("hills-12x10")]
    [TestCase("scale-12x10")]
    public void TheHouseStandsByTheSpawn(string id)
    {
        var house = GameHouse.Read(Map(id));
        var spawn = MapFile.Load(Map(id)).Spawn;
        Assert.That(System.Math.Max(System.Math.Abs(house.house[0] - spawn.x), System.Math.Abs(house.house[1] - spawn.y)), Is.LessThanOrEqualTo(NearSpawnCells));
    }

    [Test]
    public void TheIslandsHouseIsTheValleysMoved()
    {
        var valley = GameHouse.Read(Map("valley"));
        var island = GameHouse.Read(Map("scale-12x10"));
        var (vs, isl) = (MapFile.Load(Map("valley")).Spawn, MapFile.Load(Map("scale-12x10")).Spawn);
        Assert.That((island.house[0] - valley.house[0], island.house[1] - valley.house[1]), Is.EqualTo((isl.x - vs.x, isl.y - vs.y)));
        Assert.That(island.door, Is.EqualTo(valley.door));
    }

    [Test]
    public void AMapWithoutOneHasNone() => Assert.That(GameHouse.Read(Map("drowned-chain")), Is.Null);
}
