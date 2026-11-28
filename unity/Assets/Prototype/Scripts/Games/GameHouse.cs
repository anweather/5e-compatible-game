using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

// The game house (docs/design/game-house.md): a small open shed near a map's spawn with a rack of toys to take, golf's
// clubs for now. Where it stands is the map's map.json, its "games" block ("house": its middle cell, "door": the way its
// open side faces), the one file every map, generated ones too, keeps in git; what the rack offers isn't here but in the map's things, the items lying on the rack's cells, so they're
// things like any other (stable ids, taken and put back through NetItem, home again after the dragon or a reset) and a
// new toy is a row there. This only draws the shed round them, from primitives at play: four posts, a roof, a back
// wall and half walls at the sides (their colliders keep a ball or a wizard out, as walls do; nothing in the core),
// a rack behind the toys and a sign board over the door. A grid add-on: a map without the block has none.
[RequireComponent(typeof(ChemGrid))]
[GridAddOn(GridStage.Grid, 70)]
public class GameHouse : MonoBehaviour
{
    public const string Key = "games";
    public const int Wide = 5, Deep = 3;
    const float Tall = 2.8f, Post = 0.18f, Board = 0.12f, HalfWall = 1.1f, RackHigh = 1.2f, RegroundEvery = 1f;

    public sealed class File
    {
        public int[] house;
        public string door = "north";
    }

    static GameHouse instance;

    ChemGrid grid;
    Transform shed;
    Material wood, roof, sign;
    float regroundAt;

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

    // The cells under the shed: Wide across its door, Deep from the door back, round its middle cell.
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
        Cell = (file.house[0], file.house[1]);
        Door = file.door;
        Build();
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
        foreach (var m in new[] { wood, roof, sign })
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
        Part(PrimitiveType.Cube, "Rack bar", new Vector3(w * 0.7f, 0.08f, 0.08f), new Vector3(0f, RackHigh, -d / 2f + 0.25f), wood, false);
        Part(PrimitiveType.Cube, "Sign", new Vector3(w * 0.6f, 0.45f, 0.06f), new Vector3(0f, Tall - 0.35f, d / 2f), sign, false);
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
    }

    void Update()
    {
        if (shed == null || Time.time < regroundAt) return;
        regroundAt = Time.time + RegroundEvery;
        Place();
    }
}
