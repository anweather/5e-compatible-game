using System;
using System.Collections.Generic;
using Chem;
using UnityEngine;

// The game house's rack (docs/design/game-house.md): a stand along the shed's back wall with a slot per toy, and the
// keeper of which toys stand in it. The slots are laid out from the toys' home cells (RackLayout: the rack's cells are
// the back line of the house), so any number of toys fits; how each sits (standing, in a cradle, on a peg) is its
// prefab's RackSeat, and the rack draws what that kind of slot needs: a base board and a railed bar with dividers for
// standing toys, a shelf for cradled ones, a peg each for hung ones. The toys sharing a home cell are a set, and a taller
// post stands between sets, so four sets of clubs read as four.
//
// A toy is racked (PhysicsProp.Rack) while it's free and at rest on the rack's cells: as it spawns at home, after the
// dragon or a reset sends it home, or put back (dropped there). Taking it unracks it (Carryable.TakeInto); one dropped
// anywhere else lies where it falls. Racked is only how the view draws it: the item is the same thing, in the same
// place in the core (nowhere: the core doesn't know where items lie), and online the host racks it and its transform
// carries that to every peer (a client's copy is a puppet and is never racked itself).
public sealed class ToyRack
{
    public const float RestSpeed = 0.3f, Margin = 0.3f;
    const float BaseHigh = 0.06f, BaseDeep = 0.48f, RailOff = 0.11f, RailHigh = 0.86f, Bar = 0.06f, Divider = 0.16f;
    const float SetPost = 0.07f, SetPostHigh = 1.25f;
    const float ShelfHigh = 0.55f, ShelfDeep = 0.36f, PegHigh = 1.75f, PegOut = 0.22f, Leg = 0.06f;

    public sealed class Slot
    {
        public ThingId Id;
        public float Along;
        public RackSeat.Sits Sits;
        public float Lean;
    }

    readonly Transform shed;
    readonly float wide, deep, cellSize;
    readonly Func<ThingId, PhysicsProp> find;
    readonly List<Slot> slots = new();
    readonly float[] setEdges;
    readonly float footIn;
    Vector3 shedAt;
    Quaternion shedTurn;

    public IReadOnlyList<Slot> Slots => slots;

    public ToyRack(Transform shed, float wide, float deep, float cellSize, IReadOnlyList<(ThingId id, int along, RackSeat seat)> toys,
        Func<ThingId, PhysicsProp> find)
    {
        this.shed = shed;
        this.wide = wide;
        this.deep = deep;
        this.cellSize = cellSize;
        this.find = find;
        var along = new int[toys.Count];
        for (int i = 0; i < toys.Count; i++) along[i] = toys[i].along;
        var places = RackLayout.Slots(along, cellSize);
        setEdges = RackLayout.SetEdges(along, cellSize);
        for (int i = 0; i < toys.Count; i++)
        {
            var seat = toys[i].seat;
            slots.Add(new Slot
            {
                Id = toys[i].id,
                Along = places[i],
                Sits = seat != null ? seat.sits : RackSeat.Sits.Cradle,
                Lean = seat != null ? seat.lean : 0f,
            });
        }
        slots.Sort((a, b) => a.Along.CompareTo(b.Along));
        float lean = 0f;
        foreach (var slot in slots)
            if (slot.Sits == RackSeat.Sits.Standing) lean = Mathf.Max(lean, slot.Lean);
        footIn = RailOff + Bar + (RailHigh - BaseHigh) * Mathf.Tan(lean * Mathf.Deg2Rad);
    }

    float Back => -deep / 2f;

    public bool Empty(Slot slot)
    {
        var toy = find(slot.Id);
        return toy == null || !toy.Racked;
    }

    public bool OnTheRack(Vector3 at)
    {
        var local = shed.InverseTransformPoint(at);
        return local.z >= Back - Margin && local.z <= Back + cellSize + Margin && Mathf.Abs(local.x) <= wide / 2f + Margin && Mathf.Abs(local.y) < 3f;
    }

    public void Tend()
    {
        bool moved = shed.position != shedAt || shed.rotation != shedTurn;
        shedAt = shed.position;
        shedTurn = shed.rotation;
        foreach (var slot in slots)
        {
            var toy = find(slot.Id);
            if (toy == null) continue;
            if (toy.Racked ? moved : Free(toy)) Seat(toy, slot);
        }
    }

    bool Free(PhysicsProp toy)
    {
        if (toy.Puppet || toy.Asleep || toy.Held || (Application.isPlaying && !toy.isActiveAndEnabled)) return false;
        if (toy.TryGetComponent<Carryable>(out var item) && item.Holder != null) return false;
        var body = toy.GetComponent<Rigidbody>();
        return !body.isKinematic && body.linearVelocity.sqrMagnitude < RestSpeed * RestSpeed && OnTheRack(toy.transform.position);
    }

    void Seat(PhysicsProp toy, Slot slot)
    {
        var turn = shed.rotation * Tilt(slot);
        var at = shed.TransformPoint(Spot(slot));
        toy.Rack(at, turn);
        if (!toy.Racked) return;
        Physics.SyncTransforms();
        var bounds = Bounds(toy);
        var anchor = new Vector3(bounds.center.x, slot.Sits == RackSeat.Sits.Peg ? bounds.max.y : bounds.min.y, bounds.center.z);
        toy.Rack(at + (at - anchor), turn);
    }

    static Quaternion Tilt(Slot slot) => slot.Sits switch
    {
        RackSeat.Sits.Standing => Quaternion.Euler(-slot.Lean, 0f, 0f),
        RackSeat.Sits.Cradle => Quaternion.Euler(0f, 0f, 90f),
        _ => Quaternion.identity,
    };

    Vector3 Spot(Slot slot) => slot.Sits switch
    {
        RackSeat.Sits.Standing => new Vector3(slot.Along, BaseHigh, Back + footIn),
        RackSeat.Sits.Cradle => new Vector3(slot.Along, ShelfHigh, Back + ShelfDeep / 2f + Board),
        _ => new Vector3(slot.Along, PegHigh, Back + PegOut / 2f + Board),
    };

    const float Board = 0.06f;

    static Bounds Bounds(PhysicsProp toy)
    {
        var shapes = toy.GetComponents<Collider>();
        var bounds = shapes.Length > 0 ? shapes[0].bounds : new Bounds(toy.transform.position, Vector3.zero);
        for (int i = 1; i < shapes.Length; i++) bounds.Encapsulate(shapes[i].bounds);
        return bounds;
    }

    public void Build(Transform under, Material wood, Material dark)
    {
        foreach (RackSeat.Sits sits in Enum.GetValues(typeof(RackSeat.Sits)))
        {
            var (from, to, any) = Span(sits);
            if (!any) continue;
            float pitch = Pitch(sits);
            float left = from - pitch / 2f, right = to + pitch / 2f, middle = (left + right) / 2f, length = right - left;
            switch (sits)
            {
                case RackSeat.Sits.Standing:
                    BuildStanding(under, wood, dark, pitch, middle, length);
                    break;
                case RackSeat.Sits.Cradle:
                    Piece(under, "Rack shelf", new Vector3(length, Board, ShelfDeep), new Vector3(middle, ShelfHigh - Board / 2f, Back + ShelfDeep / 2f + Board), wood);
                    foreach (float x in new[] { left + Leg, right - Leg })
                        Piece(under, "Rack shelf leg", new Vector3(Leg, ShelfHigh, Leg), new Vector3(x, ShelfHigh / 2f, Back + ShelfDeep), wood);
                    break;
                default:
                    foreach (var slot in slots)
                        if (slot.Sits == sits)
                            Piece(under, "Rack peg", new Vector3(0.04f, 0.04f, PegOut), new Vector3(slot.Along, PegHigh + 0.02f, Back + PegOut / 2f + Board), wood);
                    break;
            }
        }
    }

    void BuildStanding(Transform under, Material wood, Material dark, float pitch, float middle, float length)
    {
        float railZ = Back + RailOff;
        Piece(under, "Rack base", new Vector3(length, BaseHigh, BaseDeep), new Vector3(middle, BaseHigh / 2f, Back + Board + BaseDeep / 2f), wood);
        Piece(under, "Rack rail", new Vector3(length, Bar, Bar), new Vector3(middle, RailHigh, railZ), wood);
        foreach (float x in new[] { middle - length / 2f + Bar / 2f, middle + length / 2f - Bar / 2f })
            Piece(under, "Rack upright", new Vector3(Bar, RailHigh + Bar / 2f, Bar), new Vector3(x, (RailHigh + Bar / 2f) / 2f, railZ), wood);
        var edges = new List<float>();
        foreach (var slot in slots)
        {
            if (slot.Sits != RackSeat.Sits.Standing) continue;
            Piece(under, "Rack socket", new Vector3(0.12f, 0.004f, 0.12f), new Vector3(slot.Along, BaseHigh + 0.002f, Back + footIn), dark);
            foreach (float x in new[] { slot.Along - pitch / 2f, slot.Along + pitch / 2f })
                if (edges.Count == 0 || x - edges[^1] > 0.01f) edges.Add(x);
        }
        BuildDividers(under, wood, edges, pitch, railZ);
    }

    void BuildDividers(Transform under, Material wood, List<float> edges, float pitch, float railZ)
    {
        foreach (float x in edges)
            if (!AtASetEdge(x, pitch))
                Piece(under, "Rack divider", new Vector3(0.025f, Divider, Bar), new Vector3(x, RailHigh + Divider / 2f, railZ), wood);
        foreach (float x in setEdges)
            Piece(under, "Rack set post", new Vector3(SetPost, SetPostHigh, SetPost), new Vector3(x, SetPostHigh / 2f, railZ), wood);
    }

    bool AtASetEdge(float x, float pitch)
    {
        foreach (float edge in setEdges)
            if (Mathf.Abs(x - edge) < pitch / 4f) return true;
        return false;
    }

    (float from, float to, bool any) Span(RackSeat.Sits sits)
    {
        float from = float.MaxValue, to = float.MinValue;
        foreach (var slot in slots)
        {
            if (slot.Sits != sits) continue;
            from = Mathf.Min(from, slot.Along);
            to = Mathf.Max(to, slot.Along);
        }
        return (from, to, from <= to);
    }

    float Pitch(RackSeat.Sits sits)
    {
        float pitch = cellSize;
        Slot last = null;
        foreach (var slot in slots)
        {
            if (slot.Sits != sits) continue;
            if (last != null && slot.Along > last.Along) pitch = Mathf.Min(pitch, slot.Along - last.Along);
            last = slot;
        }
        return pitch;
    }

    static void Piece(Transform under, string name, Vector3 size, Vector3 at, Material material)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        UnityEngine.Object.DestroyImmediate(part.GetComponent<Collider>());
        part.transform.SetParent(under, false);
        part.transform.localPosition = at;
        part.transform.localScale = size;
        part.GetComponent<Renderer>().sharedMaterial = material;
    }
}
