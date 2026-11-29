using System.Collections.Generic;
using System.Reflection;
using Chem;
using NUnit.Framework;
using UnityEngine;

// The game house's rack and racked toys (docs/design/game-house.md, ToyRack, PhysicsProp.Rack): a free toy at rest on the
// rack's cells stands still in its slot (racked: kinematic, neither held nor asleep); taken, it leaves the slot empty and
// is held; put back on the rack, or sent home, it stands in its slot again; dropped anywhere else it lies where it fell.
public class ToyRackTests
{
    const float Cell = 1.5f, Wide = 5 * Cell, Deep = 3 * Cell;
    static readonly ThingId Club = new(4, 5, 7);

    readonly List<GameObject> made = new();
    Transform shed;
    PhysicsProp toy;
    Carryable item;
    ItemHolder holder;
    ToyRack rack;

    static void Awake(Component c) =>
        c.GetType().GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(c, null);

    GameObject Make(string name)
    {
        var go = new GameObject(name);
        made.Add(go);
        return go;
    }

    [SetUp]
    public void Build()
    {
        shed = Make("Shed").transform;
        shed.SetPositionAndRotation(new Vector3(10f, 2f, -4f), Quaternion.LookRotation(Vector3.right));
        var go = Make("Club");
        go.AddComponent<BoxCollider>().size = new Vector3(0.05f, 1f, 0.1f);
        go.AddComponent<MeshRenderer>();
        go.AddComponent<Rigidbody>();
        toy = go.AddComponent<PhysicsProp>();
        item = go.AddComponent<Carryable>();
        var seat = go.AddComponent<RackSeat>();
        seat.sits = RackSeat.Sits.Standing;
        Awake(toy);
        Awake(item);
        holder = Make("Wizard").AddComponent<ItemHolder>();
        Awake(holder);
        rack = new ToyRack(shed, Wide, Deep, Cell, new[] { (Club, -1, seat) }, id => id == Club ? toy : null);
        Lay(OnTheRack);
    }

    [TearDown]
    public void Clear()
    {
        foreach (var go in made) Object.DestroyImmediate(go);
        made.Clear();
    }

    Vector3 OnTheRack => shed.TransformPoint(new Vector3(-Cell, 0.5f, -Deep / 2f + Cell / 2f));

    Vector3 ByTheDoor => shed.TransformPoint(new Vector3(0f, 0.5f, Deep / 2f + Cell));

    void Lay(Vector3 at)
    {
        toy.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, 0f, 90f));
        toy.GetComponent<Rigidbody>().position = at;
        Physics.SyncTransforms();
    }

    Vector3 Local => shed.InverseTransformPoint(toy.transform.position);

    [Test]
    public void AFreeToyAtRestOnTheRackStandsInItsSlot()
    {
        Assert.That(rack.Empty(rack.Slots[0]));
        rack.Tend();
        Assert.That(toy.Racked);
        Assert.That(toy.Held, Is.False, "racked isn't held");
        Assert.That(toy.Asleep, Is.False, "racked isn't asleep");
        Assert.That(toy.GetComponent<Rigidbody>().isKinematic, "racked is still: no physics");
        Assert.That(rack.Empty(rack.Slots[0]), Is.False);
        Assert.That(Local.x, Is.EqualTo(-Cell).Within(1e-3f), "in its home cell's stretch of the rack");
        Assert.That(Local.z, Is.LessThan(-Deep / 2f + 0.5f), "against the back wall");
        Assert.That(Vector3.Angle(toy.transform.up, shed.up), Is.EqualTo(8f).Within(0.1f), "standing, leaning back on the rail");
        Assert.That(Vector3.Dot(toy.transform.up, shed.forward), Is.LessThan(0f), "leaning towards the wall");
    }

    [Test]
    public void TakenItLeavesItsSlotEmpty()
    {
        rack.Tend();
        holder.Grant(item);
        Assert.That(toy.Racked, Is.False);
        Assert.That(toy.Held);
        Assert.That(rack.Empty(rack.Slots[0]));
        rack.Tend();
        Assert.That(toy.Racked, Is.False, "a held toy isn't put back");
        Assert.That(holder.Held, Is.EqualTo(item));
    }

    [Test]
    public void PutBackItStandsInItsSlotAgain()
    {
        rack.Tend();
        var stood = toy.transform.position;
        holder.Grant(item);
        holder.Forget(item);
        item.ReleaseAt(OnTheRack + shed.forward * 0.4f, Vector3.zero);
        Assert.That(toy.Racked, Is.False);
        rack.Tend();
        Assert.That(toy.Racked);
        Assert.That(Vector3.Distance(toy.transform.position, stood), Is.LessThan(1e-3f), "in the same slot, standing as before");
    }

    [Test]
    public void DroppedElsewhereItLiesWhereItFell()
    {
        rack.Tend();
        holder.Grant(item);
        holder.Forget(item);
        item.ReleaseAt(ByTheDoor, Vector3.zero);
        rack.Tend();
        Assert.That(toy.Racked, Is.False);
        Assert.That(toy.GetComponent<Rigidbody>().isKinematic, Is.False, "a physics prop again");
        Assert.That(Vector3.Distance(toy.transform.position, ByTheDoor), Is.LessThan(1e-3f));
        Assert.That(rack.Empty(rack.Slots[0]));
    }

    [Test]
    public void SentHomeItStandsInItsSlotAgain()
    {
        holder.Grant(item);
        holder.Forget(item);
        item.ReleaseAt(ByTheDoor, Vector3.zero);
        rack.Tend();
        toy.BackAsBuilt(OnTheRack, Quaternion.identity);
        Assert.That(toy.Racked, Is.False, "home, not yet racked");
        rack.Tend();
        Assert.That(toy.Racked);
        Assert.That(Local.x, Is.EqualTo(-Cell).Within(1e-3f));
    }

    [Test]
    public void SentHomeFromTheRackItLeavesItAndComesBack()
    {
        rack.Tend();
        var stood = toy.transform.position;
        toy.BackAsBuilt(OnTheRack, Quaternion.identity);
        Assert.That(toy.Racked, Is.False);
        Assert.That(toy.GetComponent<Rigidbody>().isKinematic, Is.False);
        rack.Tend();
        Assert.That(Vector3.Distance(toy.transform.position, stood), Is.LessThan(1e-3f));
    }

    [Test]
    public void AMovingToyIsntRacked()
    {
        toy.GetComponent<Rigidbody>().linearVelocity = Vector3.down * 2f;
        rack.Tend();
        Assert.That(toy.Racked, Is.False);
    }

    [Test]
    public void FourSetsCloseUpWithAPostBetweenEachAndTheRailOffTheWall()
    {
        var seat = toy.GetComponent<RackSeat>();
        seat.lean = 14f;
        var toys = new List<(ThingId, int, RackSeat)>();
        foreach (int cell in new[] { -2, -1, 1, 2 })
            for (int k = 0; k < 3; k++) toys.Add((new ThingId(4, 5, toys.Count), cell, seat));
        var four = new ToyRack(shed, Wide, Deep, Cell, toys, id => id == new ThingId(4, 5, 0) ? toy : null);
        var under = new GameObject("Rack").transform;
        under.SetParent(shed, false);
        four.Build(under, null, null);
        var posts = new List<float>();
        Transform rail = null;
        foreach (Transform piece in under)
        {
            if (piece.name == "Rack set post") posts.Add(piece.localPosition.x);
            if (piece.name == "Rack rail") rail = piece;
        }
        Assert.That(posts, Is.EqualTo(new[] { -1.875f, 0f, 1.875f }).Within(1e-4f), "a post between each pair of sets");
        Assert.That(rail.localPosition.z - rail.localScale.z / 2f, Is.GreaterThan(-Deep / 2f + 0.06f), "the rail stands off the back wall");
        four.Tend();
        Assert.That(toy.Racked);
        Assert.That(shed.InverseTransformPoint(toy.transform.position + toy.transform.up * 0.5f).z, Is.GreaterThan(-Deep / 2f + 0.06f),
            "leaning 14 degrees, its top is clear of the wall");
    }

    [Test]
    public void TheRackFollowsTheShed()
    {
        rack.Tend();
        shed.position += Vector3.up * 0.5f;
        rack.Tend();
        Assert.That(Local.x, Is.EqualTo(-Cell).Within(1e-3f));
        Assert.That(toy.transform.position.y - shed.position.y, Is.LessThan(1f), "moved up with it");
        Assert.That(toy.Racked);
    }
}
