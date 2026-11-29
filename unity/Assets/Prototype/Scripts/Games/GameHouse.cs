using System.Collections.Generic;
using System.IO;
using Chem;
using Newtonsoft.Json.Linq;
using UnityEngine;

// The game house (docs/design/game-house.md): a small open shed near a map's spawn with a rack of toys to take, golf's
// clubs for now. Where it stands is the map's map.json, its "games" block ("house": its middle cell, "door": the way its
// open side faces), the one file every map, generated ones too, keeps in git; what the rack offers isn't here but in the map's things, the items lying on the rack's cells, so they're
// things like any other (stable ids, taken and put back through NetItem, home again after the dragon or a reset) and a
// new toy is a row there. This only draws the shed round them, from primitives at play: four posts, a roof, a back
// wall and half walls at the sides (their colliders keep a ball or a wizard out, as walls do; nothing in the core),
// a sign board over the door saying what it is, and the rack along the back wall (ToyRack), a slot per toy on the
// rack's cells, where a toy nobody has taken stands. The terrains' detail grass is cleared off its floor and a little
// round it with each regrounding (ClearGrass), on their play-time data, so none pokes up through the rack and nothing
// saved changes. A grid add-on: a map without the block has none.
[RequireComponent(typeof(ChemGrid))]
[GridAddOn(GridStage.Grid, 70)]
public class GameHouse : MonoBehaviour
{
    public const string Key = "games";
    public const int Wide = 5, Deep = 3;
    const float Tall = 2.8f, Post = 0.18f, Board = 0.12f, HalfWall = 1.1f, RegroundEvery = 1f, SignWide = 0.6f, SignHigh = 0.45f, GrassMargin = 0.4f;
    const string SignText = "Game House";

    public sealed class File
    {
        public int[] house;
        public string door = "north";
    }

    static GameHouse instance;

    ChemGrid grid;
    Transform shed, rackRoot;
    Material wood, roof, sign, dark, words, rackWood;
    float regroundAt;
    File house;
    WorldThings rackFor;
    List<(ThingId id, int along, RackSeat seat)> rackToys = new();

    public ToyRack Rack { get; private set; }

    public static GameHouse InPlay => instance;

    public (int x, int y) Cell { get; private set; }

    public string Door { get; private set; }

    public Vector3 Front => shed != null ? shed.position + shed.forward * (Deep * grid.cellSize * 0.5f + grid.cellSize) : Vector3.zero;

    public static File Read(string worldDir)
    {
        string path = Path.Combine(worldDir, "map.json");
        if (!System.IO.File.Exists(path)) return null;
        if (!(JObject.Parse(System.IO.File.ReadAllText(path))[Key] is JObject games) || !(games["house"] is JArray at) || at.Count != 2) return null;
        return new File { house = new[] { (int)at[0], (int)at[1] }, door = (string)games["door"] ?? "north" };
    }

    public static bool Covers(File file, int x, int y)
    {
        bool across = file.door == "north" || file.door == "south";
        int halfX = (across ? Wide : Deep) / 2, halfY = (across ? Deep : Wide) / 2;
        return Mathf.Abs(x - file.house[0]) <= halfX && Mathf.Abs(y - file.house[1]) <= halfY;
    }

    void Awake()
    {
        grid = GetComponent<ChemGrid>();
        var file = Read(ChemGrid.Folders.World);
        if (file == null)
        {
            enabled = false;
            return;
        }
        instance = this;
        house = file;
        Cell = (file.house[0], file.house[1]);
        Door = file.door;
        Build();
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
        foreach (var m in new[] { wood, roof, sign, dark, words, rackWood })
            if (m != null) Destroy(m);
    }

    static Vector3 Facing(string door) => door switch
    {
        "south" => Vector3.back,
        "east" => Vector3.right,
        "west" => Vector3.left,
        _ => Vector3.forward,
    };

    void Build()
    {
        wood = UrpMaterials.NewLit("Game house wood", new Color(0.55f, 0.38f, 0.22f), 0.2f);
        roof = UrpMaterials.NewLit("Game house roof", new Color(0.62f, 0.16f, 0.12f), 0.3f);
        sign = UrpMaterials.NewLit("Game house sign", new Color(0.95f, 0.85f, 0.35f), 0.4f, new Color(0.3f, 0.25f, 0.05f));
        rackWood = UrpMaterials.NewLit("Game house rack", new Color(0.3f, 0.18f, 0.09f), 0.25f);
        dark = UrpMaterials.NewLit("Game house rack socket", new Color(0.18f, 0.12f, 0.08f), 0.1f);
        shed = new GameObject("Game house").transform;
        shed.SetParent(transform, false);
        Place();
        float w = Wide * grid.cellSize, d = Deep * grid.cellSize;
        foreach (var (sx, sz) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) })
            Part(PrimitiveType.Cube, "Post", new Vector3(Post, Tall, Post), new Vector3(sx * w / 2f, Tall / 2f, sz * d / 2f), wood, true);
        Part(PrimitiveType.Cube, "Roof", new Vector3(w + 0.6f, 0.14f, d + 0.6f), new Vector3(0f, Tall + 0.07f, 0f), roof, false);
        Part(PrimitiveType.Cube, "Back wall", new Vector3(w, Tall, Board), new Vector3(0f, Tall / 2f, -d / 2f), wood, true);
        Part(PrimitiveType.Cube, "Left wall", new Vector3(Board, HalfWall, d), new Vector3(-w / 2f, HalfWall / 2f, 0f), wood, true);
        Part(PrimitiveType.Cube, "Right wall", new Vector3(Board, HalfWall, d), new Vector3(w / 2f, HalfWall / 2f, 0f), wood, true);
        Part(PrimitiveType.Cube, "Sign", new Vector3(w * SignWide, SignHigh, 0.06f), new Vector3(0f, Tall - 0.35f, d / 2f), sign, false);
        Words(new Vector3(0f, Tall - 0.35f, d / 2f + 0.04f), w * SignWide * 0.9f, SignHigh * 0.8f);
    }

    void Words(Vector3 at, float width, float height)
    {
        var go = new GameObject("Sign words");
        go.transform.SetParent(shed, false);
        go.transform.SetLocalPositionAndRotation(at, Quaternion.Euler(0f, 180f, 0f));
        var text = go.AddComponent<TextMesh>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 64;
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
        text.fontStyle = FontStyle.Bold;
        text.color = new Color(0.35f, 0.16f, 0.08f);
        text.text = SignText;
        var look = go.GetComponent<MeshRenderer>();
        if (text.font != null)
        {
            var shader = Shader.Find("Prototype/SignText");
            words = shader != null ? new Material(shader) { mainTexture = text.font.material.mainTexture } : null;
            look.sharedMaterial = words != null ? words : text.font.material;
        }
        text.characterSize = 1f;
        var size = look.bounds.size;
        float wide = Mathf.Max(size.x, size.z);
        if (wide > 0f && size.y > 0f) text.characterSize = Mathf.Min(width / wide, height / size.y);
    }

    void TendRack()
    {
        var things = grid.World != null ? grid.World.ThingsNow : null;
        if (things != null && !ReferenceEquals(things, rackFor))
        {
            rackFor = things;
            var toys = RackToys(things);
            if (Rack == null || !Same(toys, rackToys)) MakeRack(toys);
        }
        Rack?.Tend();
    }

    List<(ThingId id, int along, RackSeat seat)> RackToys(WorldThings things)
    {
        var toys = new List<(ThingId, int, RackSeat)>();
        var rules = grid.World.Rules;
        var spawner = ThingSpawner.InPlay;
        foreach (var thing in things.All)
        {
            if (!Covers(house, thing.CellX, thing.CellY) || rules.Item(thing.Kind) == null) continue;
            var from = grid.CellCenter(thing.CellX, thing.CellY) - shed.position;
            int along = Mathf.RoundToInt(Vector3.Dot(from, shed.right) / grid.cellSize);
            var prefab = spawner != null ? spawner.PrefabFor(thing.Kind) : null;
            toys.Add((thing.Id, along, prefab != null ? prefab.GetComponent<RackSeat>() : null));
        }
        return toys;
    }

    static bool Same(List<(ThingId id, int along, RackSeat seat)> a, List<(ThingId id, int along, RackSeat seat)> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
            if (a[i].id != b[i].id || a[i].along != b[i].along || a[i].seat != b[i].seat) return false;
        return true;
    }

    void MakeRack(List<(ThingId id, int along, RackSeat seat)> toys)
    {
        rackToys = toys;
        if (rackRoot != null) Destroy(rackRoot.gameObject);
        rackRoot = new GameObject("Rack").transform;
        rackRoot.SetParent(shed, false);
        Rack = new ToyRack(shed, Wide * grid.cellSize, Deep * grid.cellSize, grid.cellSize, toys, Find);
        Rack.Build(rackRoot, rackWood, dark);
    }

    static PhysicsProp Find(ThingId id)
    {
        var spawner = ThingSpawner.InPlay;
        return spawner != null ? spawner.Find(id) : null;
    }

    void Part(PrimitiveType type, string name, Vector3 size, Vector3 at, Material material, bool solid)
    {
        var part = GameObject.CreatePrimitive(type);
        part.name = name;
        if (!solid) Destroy(part.GetComponent<Collider>());
        part.transform.SetParent(shed, false);
        part.transform.localPosition = at;
        part.transform.localScale = size;
        part.GetComponent<Renderer>().sharedMaterial = material;
    }

    void Place()
    {
        var at = grid.CellCenter(Cell.x, Cell.y);
        float lowest = float.MaxValue;
        for (int i = -Wide / 2; i <= Wide / 2; i++)
            for (int j = -Wide / 2; j <= Wide / 2; j++)
            {
                var p = grid.CellCenter(Cell.x + i, Cell.y + j);
                lowest = Mathf.Min(lowest, grid.GroundAt(p));
            }
        at.y = lowest - 0.05f;
        shed.SetPositionAndRotation(at, Quaternion.LookRotation(Facing(Door)));
        ClearGrass();
    }

    void ClearGrass()
    {
        var terrains = LandFaces.Terrains;
        if (terrains == null) return;
        float halfW = Wide * grid.cellSize / 2f + GrassMargin, halfD = Deep * grid.cellSize / 2f + GrassMargin;
        var min = new Vector3(float.MaxValue, 0f, float.MaxValue);
        var max = new Vector3(float.MinValue, 0f, float.MinValue);
        foreach (var (sx, sz) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) })
        {
            var p = shed.TransformPoint(new Vector3(sx * halfW, 0f, sz * halfD));
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        var seen = new HashSet<Terrain>();
        foreach (var p in new[] { min, max, new Vector3(min.x, 0f, max.z), new Vector3(max.x, 0f, min.z) })
        {
            var terrain = terrains.TerrainAt(p);
            if (terrain != null && terrain.terrainData != null && seen.Add(terrain)) ClearDetail(terrain, min, max);
        }
    }

    public static void ClearDetail(Terrain terrain, Vector3 min, Vector3 max)
    {
        var data = terrain.terrainData;
        int res = data.detailResolution;
        var origin = terrain.transform.position;
        int x0 = Mathf.Clamp(Mathf.FloorToInt((min.x - origin.x) / data.size.x * res), 0, res - 1);
        int z0 = Mathf.Clamp(Mathf.FloorToInt((min.z - origin.z) / data.size.z * res), 0, res - 1);
        int x1 = Mathf.Clamp(Mathf.CeilToInt((max.x - origin.x) / data.size.x * res), 0, res - 1);
        int z1 = Mathf.Clamp(Mathf.CeilToInt((max.z - origin.z) / data.size.z * res), 0, res - 1);
        if (x1 < x0 || z1 < z0 || res == 0) return;
        for (int layer = 0; layer < data.detailPrototypes.Length; layer++)
        {
            var map = data.GetDetailLayer(x0, z0, x1 - x0 + 1, z1 - z0 + 1, layer);
            bool any = false;
            foreach (int n in map) any |= n != 0;
            if (!any) continue;
            System.Array.Clear(map, 0, map.Length);
            data.SetDetailLayer(x0, z0, layer, map);
        }
    }

    void Update()
    {
        if (shed == null) return;
        if (Time.time >= regroundAt)
        {
            regroundAt = Time.time + RegroundEvery;
            Place();
        }
        TendRack();
    }
}
