using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// The things to carry's prefabs (Carryable, rules/items.json), built by
// Prototype > Build Chemistry Yard, one per item in Generated/Things/: three
// glowing balls, a bullseye lantern, a spyglass, a Dancing Lights mote, a
// sending stone, a pick, a ball to kick about (Kicker) and golf's three clubs (a grey metal shaft, a grip and a band in
// the kind's colour, ClubLooks, and a head big enough to tell from 10 m: the driver's a big rounded wood, the wedge's
// a lofted chrome blade, the putter's a flat mallet with a sight line; docs/design/golf-clubs.md; each stands in the
// game house's rack, its RackSeat). A club's shaft is its root (collider and renderer), its other parts under a frame
// that undoes the shaft's scale, so they're sized in metres and a tilted one isn't sheared; its head reaches out to the
// toe (+x) from the shaft's foot, its face along +z (the aim in a hand, out of the rack's front on the rack). Where they lie is data, world/things.json (ThingSpawner
// spawns them; a pair of sending stones share a "link" there). Their light,
// colour and use come from the rules at runtime; these are only greybox shapes.
public static class ItemBuilder
{
    const string BouncyPath = PropBuilder.Generated + "/ItemBouncy.asset";
    static readonly Color Placeholder = new Color(0.3f, 0.3f, 0.3f);

    static readonly string[] Kinds =
    {
        ItemIds.GlowBallAmber, ItemIds.GlowBallAzure, ItemIds.GlowBallRose, ItemIds.BullseyeLantern,
        ItemIds.Spyglass, ItemIds.DancingLights, ItemIds.SendingStone, ItemIds.Ball, ItemIds.Pick,
        ItemIds.GolfDriver, ItemIds.GolfWedge, ItemIds.GolfPutter,
    };

    public static List<ThingSpawner.KindPrefab> BuildPrefabs()
    {
        var built = new List<ThingSpawner.KindPrefab>();
        foreach (var id in Kinds)
        {
            var go = Shape(id);
            PropBuilder.Make(go, id);
            go.AddComponent<Carryable>();
            go.AddComponent<NetItem>();
            if (IsClub(id))
            {
                var seat = go.AddComponent<RackSeat>();
                seat.sits = RackSeat.Sits.Standing;
                seat.lean = ClubLean;
            }
            built.Add(PropBuilder.Save(go, id));
        }
        var dressed = PropBuilder.Dressed(ThingSpawner.DressedItem);
        dressed.flamesFx = EditorAssets.LoadPrefab(PackPaths.FireFx + "/TinyFlames.prefab");
        dressed.gameObject.AddComponent<Carryable>();
        dressed.gameObject.AddComponent<NetItem>();
        built.Add(PropBuilder.Save(dressed.gameObject, ThingSpawner.DressedItem));
        return built;
    }

    static GameObject Shape(string id)
    {
        switch (id)
        {
            case ItemIds.BullseyeLantern:
            {
                var lantern = Solid(PrimitiveType.Cylinder, new Vector3(0.16f, 0.12f, 0.16f));
                PropBuilder.Paint(lantern, "ItemLantern", new Color(0.72f, 0.55f, 0.25f), 0.7f, Placeholder);
                return lantern;
            }
            case ItemIds.Spyglass:
            {
                var glass = Solid(PrimitiveType.Cylinder, new Vector3(0.05f, 0.16f, 0.05f));
                PropBuilder.Paint(glass, "ItemSpyglass", new Color(0.62f, 0.48f, 0.22f), 0.8f);
                return glass;
            }
            case ItemIds.SendingStone:
            {
                var stone = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                stone.transform.localScale = new Vector3(0.14f, 0.08f, 0.12f);
                PropBuilder.Paint(stone, "ItemSendingStone", new Color(0.36f, 0.42f, 0.5f), 0.5f, new Color(0.2f, 0.45f, 0.8f));
                return stone;
            }
            case ItemIds.Pick:
            {
                var haft = Solid(PrimitiveType.Cylinder, new Vector3(0.05f, 0.4f, 0.05f));
                PropBuilder.Paint(haft, "ItemPickHaft", new Color(0.45f, 0.3f, 0.16f), 0.3f);
                var head = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(head.GetComponent<Collider>());
                head.transform.SetParent(haft.transform, false);
                head.transform.localPosition = Vector3.up * 0.95f;
                head.transform.localScale = new Vector3(9f, 0.1f, 1.2f);
                PropBuilder.Paint(head, "ItemPickHead", new Color(0.5f, 0.52f, 0.55f), 0.6f);
                return haft;
            }
            case ItemIds.GolfDriver:
            case ItemIds.GolfWedge:
            case ItemIds.GolfPutter:
                return Club(id);
            case ItemIds.Ball:
            {
                var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                ball.transform.localScale = Vector3.one * 0.7f;
                ball.GetComponent<Collider>().sharedMaterial = Bouncy();
                PropBuilder.Paint(ball, "ItemBall", new Color(0.95f, 0.93f, 0.86f), 0.35f);
                return ball;
            }
            case ItemIds.DancingLights:
            {
                var mote = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                mote.transform.localScale = Vector3.one * 0.1f;
                PropBuilder.Paint(mote, "ItemMote", Color.white, 0.9f, Placeholder);
                return mote;
            }
            default:
            {
                var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                ball.transform.localScale = Vector3.one * 0.28f;
                ball.GetComponent<Collider>().sharedMaterial = Bouncy();
                PropBuilder.Paint(ball, "ItemGlowBall", new Color(0.9f, 0.9f, 0.88f), 0.6f, Placeholder);
                return ball;
            }
        }
    }

    static bool IsClub(string id) => id == ItemIds.GolfDriver || id == ItemIds.GolfWedge || id == ItemIds.GolfPutter;

    const float ShaftWidth = 0.022f, ShaftHalf = 0.5f, ClubLean = 14f, Foot = -ShaftHalf;

    static GameObject Club(string id)
    {
        var shaft = Solid(PrimitiveType.Cylinder, new Vector3(ShaftWidth, ShaftHalf, ShaftWidth));
        PropBuilder.Paint(shaft, "ItemClubShaft", ClubLooks.Shaft, 0.8f);
        var parts = new GameObject("Club parts").transform;
        parts.SetParent(shaft.transform, false);
        parts.localScale = new Vector3(1f / ShaftWidth, 1f / ShaftHalf, 1f / ShaftWidth);
        var colour = ClubLooks.Of(id);
        string kind = id switch { ItemIds.GolfDriver => "Driver", ItemIds.GolfWedge => "Wedge", _ => "Putter" };
        PropBuilder.Paint(Bit(parts, PrimitiveType.Cylinder, new Vector3(0.036f, 0.14f, 0.036f), new Vector3(0f, ShaftHalf - 0.14f, 0f)), $"ItemClubGrip{kind}", colour, 0.25f);
        PropBuilder.Paint(Bit(parts, PrimitiveType.Cylinder, new Vector3(0.034f, 0.045f, 0.034f), new Vector3(0f, Foot + 0.2f, 0f)), $"ItemClubBand{kind}", colour, 0.5f);
        switch (id)
        {
            case ItemIds.GolfDriver:
                PropBuilder.Paint(Bit(parts, PrimitiveType.Sphere, new Vector3(0.29f, 0.16f, 0.23f), new Vector3(0.12f, Foot + 0.075f, -0.01f)), "ItemDriver",
                    Color.Lerp(colour, Color.black, 0.4f), 0.85f);
                break;
            case ItemIds.GolfWedge:
                var blade = Bit(parts, PrimitiveType.Cube, new Vector3(0.18f, 0.15f, 0.025f), new Vector3(0.085f, Foot + 0.07f, 0.015f));
                blade.transform.localRotation = Quaternion.Euler(-30f, 0f, 0f);
                PropBuilder.Paint(blade, "ItemWedge", new Color(0.78f, 0.8f, 0.84f), 0.92f);
                PropBuilder.Paint(Bit(parts, PrimitiveType.Cube, new Vector3(0.18f, 0.025f, 0.07f), new Vector3(0.085f, Foot + 0.012f, -0.008f)), "ItemWedge",
                    new Color(0.78f, 0.8f, 0.84f), 0.92f);
                break;
            default:
                PropBuilder.Paint(Bit(parts, PrimitiveType.Cube, new Vector3(0.25f, 0.06f, 0.11f), new Vector3(0.11f, Foot + 0.03f, -0.01f)), "ItemPutter",
                    new Color(0.24f, 0.25f, 0.28f), 0.7f);
                PropBuilder.Paint(Bit(parts, PrimitiveType.Cube, new Vector3(0.02f, 0.005f, 0.1f), new Vector3(0.11f, Foot + 0.0625f, -0.01f)), "ItemPutterLine",
                    colour, 0.5f);
                PropBuilder.Paint(Bit(parts, PrimitiveType.Cube, new Vector3(0.25f, 0.016f, 0.005f), new Vector3(0.11f, Foot + 0.04f, 0.0475f)), "ItemPutterLine",
                    colour, 0.5f);
                break;
        }
        return shaft;
    }

    static GameObject Bit(Transform parts, PrimitiveType type, Vector3 size, Vector3 at)
    {
        var bit = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(bit.GetComponent<Collider>());
        bit.transform.SetParent(parts, false);
        bit.transform.localPosition = at;
        bit.transform.localScale = size;
        return bit;
    }

    static GameObject Solid(PrimitiveType type, Vector3 scale)
    {
        var go = GameObject.CreatePrimitive(type);
        go.transform.localScale = scale;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.AddComponent<MeshCollider>().convex = true;
        return go;
    }

    static PhysicsMaterial Bouncy()
    {
        EditorAssets.EnsureFolderFor(BouncyPath);
        var bouncy = EditorAssets.LoadOrCreate(BouncyPath, () => new PhysicsMaterial("ItemBouncy"));
        bouncy.bounciness = 0.75f;
        bouncy.bounceCombine = PhysicsMaterialCombine.Maximum;
        bouncy.dynamicFriction = 0.4f;
        bouncy.staticFriction = 0.5f;
        EditorUtility.SetDirty(bouncy);
        return bouncy;
    }
}
