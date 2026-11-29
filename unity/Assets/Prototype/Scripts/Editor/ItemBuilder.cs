using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// The things to carry's prefabs (Carryable, rules/items.json), built by
// Prototype > Build Chemistry Yard, one per item in Generated/Things/: three
// glowing balls, a bullseye lantern, a spyglass, a Dancing Lights mote, a
// sending stone, a pick, a ball to kick about (Kicker) and golf's three clubs (a shaft and a head each: the driver's
// round and deep, the wedge's a tilted blade, the putter's a flat block; docs/design/golf-clubs.md; each stands in the game
// house's rack, its RackSeat). Where they lie is data, world/things.json (ThingSpawner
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
            if (IsClub(id)) go.AddComponent<RackSeat>().sits = RackSeat.Sits.Standing;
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
                return Club("ItemDriver", new Vector3(0.1f, 0.06f, 0.11f), new Color(0.16f, 0.18f, 0.24f));
            case ItemIds.GolfWedge:
                return Club("ItemWedge", new Vector3(0.08f, 0.07f, 0.015f), new Color(0.74f, 0.76f, 0.78f));
            case ItemIds.GolfPutter:
                return Club("ItemPutter", new Vector3(0.12f, 0.03f, 0.03f), new Color(0.62f, 0.6f, 0.52f));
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

    const float ShaftWidth = 0.025f, ShaftHalf = 0.5f;

    static GameObject Club(string look, Vector3 head, Color headColour)
    {
        var shaft = Solid(PrimitiveType.Cylinder, new Vector3(ShaftWidth, ShaftHalf, ShaftWidth));
        PropBuilder.Paint(shaft, "ItemClubShaft", new Color(0.78f, 0.79f, 0.8f), 0.85f);
        var grip = Part(shaft, PrimitiveType.Cylinder, new Vector3(1.4f, 0.25f, 1.4f), Vector3.up * 0.75f);
        PropBuilder.Paint(grip, "ItemClubGrip", new Color(0.1f, 0.1f, 0.1f), 0.2f);
        var block = Part(shaft, PrimitiveType.Cube, new Vector3(head.x / ShaftWidth, head.y / (2f * ShaftHalf), head.z / ShaftWidth),
            new Vector3(0f, -1f + head.y / 2f, head.z / 2f / ShaftWidth));
        PropBuilder.Paint(block, look, headColour, 0.75f);
        return shaft;
    }

    static GameObject Part(GameObject on, PrimitiveType type, Vector3 scale, Vector3 at)
    {
        var part = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(part.GetComponent<Collider>());
        part.transform.SetParent(on.transform, false);
        part.transform.localPosition = at;
        part.transform.localScale = scale;
        return part;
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
