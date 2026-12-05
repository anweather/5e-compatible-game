// The island file (docs/design/engine-in-boat-game.md section 4, "The island file"): a baked map written for the boat
// game to read without our engine. island.json is a small header (the grid, its units, the look names, our things with
// their ids, kinds and places in metres) and island.bin the rows, packed: an int16 per cell (land units of 0.125 m above
// our sea level, little-endian), then a byte per cell (the boat's MadeLook, in its order). Both planes run row by row
// from the north-west corner, west to east, north to south. A look comes from our cells, height and slope: the sea is
// the water joined to the map's edge, other still water a lake, a river cell a river, steep ground a cliff, low dry
// ground beside the sea a beach, rock high, and the rest low, mid or high by its height. Road and field aren't made yet.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Chem
{
    public enum IslandLook : byte
    {
        Beach,
        Low,
        Mid,
        High,
        Cliff,
        Road,
        Lake,
        River,
        Field,
        Sea,
    }

    public sealed class IslandWrite
    {
        public string HeaderPath, RowsPath;
        public JObject Header;
        public short[] Heights;
        public IslandLook[] Looks;
        public long Bytes;
    }

    public static class IslandFile
    {
        public const string HeaderName = "island.json", RowsName = "island.bin";
        public const int Format = 1;
        public const double CellMetres = MapFile.CellMetres, UnitMetres = 0.125;
        public const int BeachRise = 16, BeachReach = 12, SteepUnits = 10, LowTop = 160, MidTop = 480;

        public static IslandWrite Write(string mapDir, string outDir, ICollection<string> items)
        {
            var map = MapFile.Load(mapDir);
            int w = map.W, h = map.H;
            var land = LandFile.Read(File.ReadAllText(Path.Combine(mapDir, MapFile.LandName)), w, h);
            var rows = MapFile.ReadCells(mapDir).Replace("\r", "").Trim('\n').Split('\n');
            if (rows.Length != h || rows.Any(r => r.Length != w)) throw new FormatException($"{mapDir}: cells.txt isn't {w} x {h}");
            var heights = new short[w * h];
            for (int k = 0; k < heights.Length; k++) heights[k] = checked((short)(land[k] - map.SeaLevel));
            var looks = LooksOf(land, rows, w, h, map.SeaLevel);
            Directory.CreateDirectory(outDir);
            string bin = Path.Combine(outDir, RowsName);
            using (var f = new BinaryWriter(File.Create(bin)))
            {
                var bytes = new byte[w * 2];
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        short v = heights[y * w + x];
                        bytes[2 * x] = (byte)v;
                        bytes[2 * x + 1] = (byte)(v >> 8);
                    }
                    f.Write(bytes);
                }
                f.Write(looks.Select(l => (byte)l).ToArray());
            }
            var header = Header(mapDir, map, heights, Things(mapDir, w, h, items));
            string json = Path.Combine(outDir, HeaderName);
            File.WriteAllText(json, header.ToString(Formatting.Indented).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n", new UTF8Encoding(false));
            return new IslandWrite
            {
                HeaderPath = json,
                RowsPath = bin,
                Header = header,
                Heights = heights,
                Looks = looks,
                Bytes = new FileInfo(bin).Length + new FileInfo(json).Length,
            };
        }

        public static (double east, double north) Metres(int x, int y, int w, int h) =>
            ((x + 0.5 - w / 2.0) * CellMetres, (h / 2.0 - y - 0.5) * CellMetres);

        static JObject Header(string mapDir, MapFile map, short[] heights, JArray things)
        {
            string bake = Path.Combine(mapDir, GeneratedMap.BakeName);
            return new JObject
            {
                ["format"] = Format,
                ["about"] = "The island file (docs/design/engine-in-boat-game.md section 4). island.bin: cells.w x cells.h int16 little-endian heights, then as many bytes of looks, each plane row by row from the north-west corner (west to east, rows north to south). A height is land units above sea level (heightUnit metres each: 0 and above is dry, below is under the sea); our water is drawn waterBelow metres under sea level. A look is an index into looks, the boat's MadeLook. Cell (x, y)'s middle stands at east (x + 0.5 - w / 2) * cellMetres, north (h / 2 - y - 0.5) * cellMetres from the island's middle. things: our props and items, each with its thing id (chunk x, chunk y # its place in the chunk's list), its kind, its cell and its place in metres.",
                ["map"] = map.Id,
                ["inputs"] = File.Exists(bake) ? (string)JObject.Parse(File.ReadAllText(bake))["inputs"] : null,
                ["cells"] = new JArray(map.W, map.H),
                ["cellMetres"] = CellMetres,
                ["heightUnit"] = UnitMetres,
                ["waterBelow"] = 0.1,
                ["highest"] = heights.Max(v => (int)v),
                ["lowest"] = heights.Min(v => (int)v),
                ["rows"] = RowsName,
                ["looks"] = new JArray(Enum.GetNames(typeof(IslandLook)).Cast<object>().ToArray()),
                ["things"] = things,
            };
        }

        static JArray Things(string mapDir, int w, int h, ICollection<string> items)
        {
            var list = new JArray();
            string path = Path.Combine(mapDir, "things.json");
            if (!File.Exists(path)) return list;
            foreach (var chunk in ((JArray)JObject.Parse(File.ReadAllText(path))["chunks"]).OfType<JObject>())
            {
                int cx = (int)chunk["chunk"][0], cy = (int)chunk["chunk"][1], n = 0;
                foreach (var t in ((JArray)chunk["things"]).OfType<JObject>())
                {
                    int x = cx * Chunks.Size + (int)t["cell"][0], y = cy * Chunks.Size + (int)t["cell"][1];
                    var (east, north) = Metres(x, y, w, h);
                    string kind = (string)t["kind"];
                    list.Add(new JObject
                    {
                        ["id"] = string.Format(CultureInfo.InvariantCulture, "{0},{1}#{2}", cx, cy, n++),
                        ["kind"] = kind,
                        ["is"] = items.Contains(kind) ? "item" : "prop",
                        ["cell"] = new JArray(x, y),
                        ["at"] = new JArray(Math.Round(east, 2), Math.Round(north, 2)),
                    });
                }
            }
            return list;
        }

        public static IslandLook[] LooksOf(int[] land, string[] rows, int w, int h, int seaLevel)
        {
            int n = w * h;
            var looks = new IslandLook[n];
            var sea = SeaOf(rows, w, h);
            var near = ToSea(sea, w, h);
            for (int k = 0; k < n; k++)
            {
                int x = k % w, y = k / w;
                looks[k] = sea[k] ? IslandLook.Sea : LookOf(rows[y][x], land[k] - seaLevel, Slope(land, w, h, x, y), near[k]);
            }
            return looks;
        }

        static bool Still(char c) => c == 'w' || c == '*';

        static bool[] SeaOf(string[] rows, int w, int h)
        {
            var sea = new bool[w * h];
            var queue = new Queue<int>();
            for (int k = 0; k < sea.Length; k++)
            {
                int x = k % w, y = k / w;
                if ((x == 0 || y == 0 || x == w - 1 || y == h - 1) && Still(rows[y][x]))
                {
                    sea[k] = true;
                    queue.Enqueue(k);
                }
            }
            while (queue.Count > 0)
            {
                int k = queue.Dequeue(), x = k % w, y = k / w;
                foreach (var (nx, ny) in new[] { (x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1) })
                {
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h || sea[ny * w + nx] || !Still(rows[ny][nx])) continue;
                    sea[ny * w + nx] = true;
                    queue.Enqueue(ny * w + nx);
                }
            }
            return sea;
        }

        static int[] ToSea(bool[] sea, int w, int h)
        {
            var near = new int[sea.Length];
            var queue = new Queue<int>();
            for (int k = 0; k < sea.Length; k++)
            {
                near[k] = sea[k] ? 0 : int.MaxValue;
                if (sea[k]) queue.Enqueue(k);
            }
            while (queue.Count > 0)
            {
                int k = queue.Dequeue();
                if (near[k] >= BeachReach) continue;
                foreach (int j in Ring(k % w, k / w, w, h))
                {
                    if (near[j] <= near[k] + 1) continue;
                    near[j] = near[k] + 1;
                    queue.Enqueue(j);
                }
            }
            return near;
        }

        static IEnumerable<int> Ring(int x, int y, int w, int h)
        {
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if ((dx != 0 || dy != 0) && nx >= 0 && ny >= 0 && nx < w && ny < h) yield return ny * w + nx;
                }
        }

        static int Slope(int[] land, int w, int h, int x, int y)
        {
            int k = y * w + x, slope = 0;
            if (x > 0) slope = Math.Max(slope, Math.Abs(land[k - 1] - land[k]));
            if (x < w - 1) slope = Math.Max(slope, Math.Abs(land[k + 1] - land[k]));
            if (y > 0) slope = Math.Max(slope, Math.Abs(land[k - w] - land[k]));
            if (y < h - 1) slope = Math.Max(slope, Math.Abs(land[k + w] - land[k]));
            return slope;
        }

        static IslandLook LookOf(char c, int v, int slope, int toSea)
        {
            if (Still(c)) return IslandLook.Lake;
            if (c == 'r') return IslandLook.River;
            if (slope >= SteepUnits) return IslandLook.Cliff;
            if (c == 's') return IslandLook.Beach;
            bool rock = c == '#' || c == '^' || c == '%';
            bool built = c == 'T' || c == 'L' || c == 'P' || c == '=' || c == 'm';
            if (!rock && !built && toSea <= BeachReach && v <= BeachRise) return IslandLook.Beach;
            if (rock || v >= MidTop) return IslandLook.High;
            return v >= LowTop ? IslandLook.Mid : IslandLook.Low;
        }
    }
}
