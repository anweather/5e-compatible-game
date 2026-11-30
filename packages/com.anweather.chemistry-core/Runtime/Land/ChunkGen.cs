// ap chunk from seed and plan (docs/design/world-squares.md section 5, level 2; J-080 phase 4): its land, cells and
// things, a pure function of the world plan, the committed files it reads and the chunk's coordinates. It never reads
// another chunk's cells, so chunks can be made in any order, on any thread, and agree at their seams: every cell's land
// is worked out from position alone (ChunkGen.Land.cs), and a chunk only samples one cell past its edge for slopes.
// The pinned valley's chunks come from its map folder unchanged.
//
// Coordinates are the map's: cells and chunks from the north-west corner of the map's squares (the plan's square
// (OriginX, OriginY)), y growing south, so a map of the nine never needs a negative row (the valley sits at chunk rows
// 18..26; its own rows are shifted 1152 cells south when the nine is put together, NineWorld).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Chem
{
    public sealed class GeneratedChunk
    {
        public int X, Y;
        public int[] Land;
        public char[] Cells;
        public JArray Things = new JArray();
        public string Biome;
        public bool Pinned;
        public List<int> Landmarks = new List<int>();
        public uint Hash;
    }

    public sealed class PinnedSquare
    {
        public int Square;
        public string Map;
        public int W = 1, H = 1;
        public ChunkGen Inner;
        public int[] Land;
        public string[] Rows;
        public Dictionary<(int x, int y), JArray> Things = new Dictionary<(int, int), JArray>();
        public List<string> PlaceIds = new List<string>();
    }

    public sealed class ShoreStyle
    {
        public const int SandCells = 14;
        public bool Sand;
        public int Round;
    }

    public sealed partial class ChunkGen
    {
        public const int Version = 8;
        public const int Size = WorldPlan.ChunkCells, Square = WorldPlan.SquareCells;

        const byte MarkRoad = 1, MarkBare = 2, MarkClear = 3;
        internal const char Sand = 's', Grass = ',', Dirt = '.', Stone = '#', Tree = 'T', Brush = '"', Pond = 'w', Stream = 'r', Rock = '^', Scree = ':';

        public readonly WorldPlan Plan;
        public readonly int OriginX, OriginY, SquaresW, SquaresH;
        public readonly bool WrapX;
        public readonly PinnedSquare Pinned;
        public readonly ShoreStyle Shores;
        public readonly BiomeField Field;
        readonly BiomeTable table;
        readonly int seed;
        public IReadOnlyList<LandmarkRows> LandmarkRows => landmarkRows;
        readonly LandmarkRows[] landmarkRows;
        public IReadOnlyCollection<string> PlaceIds => placeIds;
        readonly HashSet<string> placeIds = new HashSet<string>(StringComparer.Ordinal);
        readonly List<(LandStamp stamp, char bare, int landmark)> stamps = new List<(LandStamp, char, int)>();

        public int ChunksW => SquaresW * WorldPlan.ChunksPerSquare;
        public int ChunksH => SquaresH * WorldPlan.ChunksPerSquare;
        public int CellsW => SquaresW * Square;
        public int CellsH => SquaresH * Square;

        public ChunkGen(WorldPlan plan, BiomeTable biomes, PinnedSquare pinned, int originX, int originY, int w, int h)
        {
            Plan = plan;
            Shores = plan.Inputs.Shores;
            Pinned = pinned;
            OriginX = originX;
            OriginY = originY;
            SquaresW = w;
            SquaresH = h;
            if (plan.Grid.WrapY) throw new ArgumentException("a generated map wraps east-west at most, not north-south");
            WrapX = plan.Grid.WrapX;
            if (WrapX && (originX != 0 || w != plan.Grid.W))
                throw new ArgumentException($"a map that wraps is its plan's whole width, {plan.Grid.W} squares from square 0, not {w} from {originX}");
            seed = plan.Seed;
            Field = WorldBiomes.Field(biomes, plan);
            table = Field.Table;
            SetUpLand();
            SetUpSpawns();
            landmarkRows = new LandmarkRows[plan.Landmarks.Count];
            if (pinned != null) placeIds.UnionWith(pinned.Inner?.PlaceIds ?? pinned.PlaceIds);
            for (int k = 0; k < plan.Landmarks.Count; k++)
            {
                var l = plan.Landmarks[k];
                if (l.Intent != WorldPlan.VillageIntent || plan.Library.Village == null || InPinnedSquare(l.Square)) continue;
                var (x, y) = MapCell(l.Square, l.SiteX, l.SiteY);
                if (x < 0 || y < 0 || x >= CellsW || y >= CellsH) continue;
                var rows = plan.Library.Village.Make(l.Biome, x, y, unchecked((int)WorldPlan.H(seed, 0x1a4d, k)), Buildable,
                    new PlaceNames { Taken = placeIds, Quarter = SquareTitle(l.Square) });
                landmarkRows[k] = rows;
                foreach (var s in MapStamps.FromJson(rows.StampsJson).All) stamps.Add((s.Stamp, BareChar(s.Bare), k));
            }
        }

        public string SquareTitle(int square)
        {
            var t = Plan.TemplateAt(square);
            string words = (t.Filler ? t.Biome : t.Id) ?? "land";
            return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(words.Replace('-', ' '));
        }

        public (int x, int y) MapCell(int i, int siteX, int siteY) =>
            ((Plan.Grid.X(i) - OriginX) * Square + siteX, (Plan.Grid.Y(i) - OriginY) * Square + siteY);

        static char BareChar(string terrain)
        {
            if (terrain == null) return '\0';
            return terrain == "stone" || terrain == "bedrock" ? Stone : Dirt;
        }

        public int WrapCell(int x) => WrapX ? PlanGrid.Mod(x, CellsW) : x;

        public int WrapChunk(int cx) => WrapX ? PlanGrid.Mod(cx, ChunksW) : cx;

        public int ChunkDistance(int ax, int ay, int bx, int by)
        {
            if (Hills != null) return Math.Max(Along(ax, bx, ChunksW, WrapX), Along(ay, by, ChunksH, WrapY));
            return WrapX ? Plan.Grid.ChunkDistance(ax, ay, bx, by) : Math.Max(Math.Abs(ax - bx), Math.Abs(ay - by));
        }

        int Dx(int x, int from)
        {
            int d = x - from;
            if (!WrapX) return d;
            d = PlanGrid.Mod(d, CellsW);
            return d >= CellsW - CellsW / 2 ? d - CellsW : d;
        }

        public bool IsPinned(int cx, int cy) => InPinned(WrapCell(cx * Size), cy * Size);

        public bool InPinnedSquare(int i)
        {
            if (Pinned == null) return false;
            int dx = Plan.Grid.X(i) - Plan.Grid.X(Pinned.Square), dy = Plan.Grid.Y(i) - Plan.Grid.Y(Pinned.Square);
            return dx >= 0 && dy >= 0 && dx < Pinned.W && dy < Pinned.H;
        }

        public int PinnedW => Pinned == null ? 0 : Pinned.W * Square;
        public int PinnedH => Pinned == null ? 0 : Pinned.H * Square;

        public GeneratedChunk Make(int cx, int cy)
        {
            if (cx < 0 || cy < 0 || cx >= ChunksW || cy >= ChunksH) throw new ArgumentOutOfRangeException(nameof(cx), $"chunk ({cx}, {cy}) is off the map");
            var c = new GeneratedChunk { X = cx, Y = cy, Land = new int[Size * Size], Cells = new char[Size * Size] };
            if (Hills != null) MakeHills(c);
            else if (IsPinned(cx, cy)) MakePinned(c);
            else MakeGenerated(c);
            c.Hash = HashOf(c);
            return c;
        }

        void MakePinned(GeneratedChunk c)
        {
            int px = c.X * Size - PinnedX, py = c.Y * Size - PinnedY;
            c.Pinned = true;
            if (Pinned.Inner != null)
            {
                var own = Pinned.Inner.Make(px / Size, py / Size);
                c.Land = own.Land;
                c.Cells = own.Cells;
                c.Things = own.Things;
                c.Biome = own.Biome;
                return;
            }
            for (int j = 0; j < Size; j++)
                for (int i = 0; i < Size; i++)
                {
                    c.Land[j * Size + i] = Pinned.Land[(py + j) * Square + px + i];
                    c.Cells[j * Size + i] = Pinned.Rows[py + j][px + i];
                }
            c.Biome = Pinned.Map;
            if (Pinned.Things.TryGetValue((px / Size, py / Size), out var things)) c.Things = (JArray)things.DeepClone();
        }

        public int PinnedX => Pinned == null ? 0 : (Plan.Grid.X(Pinned.Square) - OriginX) * Square;
        public int PinnedY => Pinned == null ? 0 : (Plan.Grid.Y(Pinned.Square) - OriginY) * Square;

        const int Apron = Size + 2;

        sealed class Scratch
        {
            public readonly int[] Land = new int[Apron * Apron];
            public readonly byte[] Wet = new byte[Apron * Apron];
            public readonly bool[] Road = new bool[Apron * Apron];
            public readonly bool[] Clear = new bool[Size * Size], Steep = new bool[Size * Size], Bare = new bool[Size * Size];
            public readonly BiomeBlend[] Blend = new BiomeBlend[Size * Size];
            public readonly Dictionary<int, long> Counts = new Dictionary<int, long>();
        }

        [ThreadStatic] static Scratch scratch;

        static Scratch Work() => scratch ??= new Scratch();

        void MakeGenerated(GeneratedChunk c)
        {
            int x0 = c.X * Size, y0 = c.Y * Size;
            const int ap = Apron;
            var work = Work();
            var land = work.Land;
            var wet = work.Wet;
            var road = work.Road;
            var clear = work.Clear;
            var steep = work.Steep;
            var near = Nearby(x0 - 1, y0 - 1, x0 + Size, y0 + Size);
            var blend = work.Blend;
            for (int j = 0; j < ap; j++)
                for (int i = 0; i < ap; i++)
                {
                    int x = WrapX ? x0 - 1 + i : Math.Max(0, Math.Min(CellsW - 1, x0 - 1 + i)), y = Math.Max(0, Math.Min(CellsH - 1, y0 - 1 + j));
                    var p = Point(x, y, near, out var b);
                    land[j * ap + i] = p.Land;
                    wet[j * ap + i] = p.Wet;
                    road[j * ap + i] = p.Road;
                    if (i <= 0 || j <= 0 || i > Size || j > Size) continue;
                    blend[(j - 1) * Size + i - 1] = b;
                    clear[(j - 1) * Size + i - 1] = p.Clear;
                }
            var bare = work.Bare;
            Array.Clear(bare, 0, bare.Length);
            for (int k = 0; k < stamps.Count; k++)
            {
                var (s, bareChar, landmark) = stamps[k];
                int reach = s.Bound, sx = StampX(s, x0);
                if (sx + reach < x0 || sx - reach >= x0 + Size || s.Y + reach < y0 || s.Y - reach >= y0 + Size) continue;
                if (!c.Landmarks.Contains(landmark)) c.Landmarks.Add(landmark);
                for (int j = -1; j <= Size; j++)
                    for (int i = -1; i <= Size; i++)
                    {
                        int by = s.At(x0 + i - sx, y0 + j - s.Y);
                        if (by == 0) continue;
                        land[(j + 1) * ap + i + 1] += by;
                        if (bareChar != '\0' && i >= 0 && j >= 0 && i < Size && j < Size) bare[j * Size + i] = true;
                    }
            }
            for (int k = 0; k < landmarkRows.Length; k++)
            {
                var r = landmarkRows[k];
                if (r == null || c.Landmarks.Contains(k)) continue;
                var (lx, ly) = r.Centre;
                lx = x0 + Size / 2 + Dx(lx, x0 + Size / 2);
                if (lx + r.Reach >= x0 && lx - r.Reach < x0 + Size && ly + r.Reach >= y0 && ly - r.Reach < y0 + Size) c.Landmarks.Add(k);
            }
            c.Landmarks.Sort();
            var counts = work.Counts;
            counts.Clear();
            for (int j = 0; j < Size; j++)
                for (int i = 0; i < Size; i++)
                {
                    int k = (j + 1) * ap + i + 1, h = land[k];
                    c.Land[j * Size + i] = h;
                    var b = blend[j * Size + i];
                    int dom = b.Dominant;
                    counts[dom] = (counts.TryGetValue(dom, out long n) ? n : 0) + 1;
                    int slope = Math.Max(Math.Max(Math.Abs(land[k - 1] - h), Math.Abs(land[k + 1] - h)), Math.Max(Math.Abs(land[k - ap] - h), Math.Abs(land[k + ap] - h)));
                    byte mark = bare[j * Size + i] ? MarkBare : (byte)0;
                    if (clear[j * Size + i]) mark = MarkClear;
                    if (road[k]) mark = MarkRoad;
                    steep[j * Size + i] = slope >= SteepUnits;
                    c.Cells[j * Size + i] = CellOf(x0 + i, y0 + j, h, wet[k], mark, slope, b);
                }
            int top = -1;
            long most = -1;
            foreach (var p in counts)
                if (p.Value > most || (p.Value == most && p.Key < top))
                {
                    top = p.Key;
                    most = p.Value;
                }
            c.Biome = table.Rows[top].Id;
            foreach (int k in c.Landmarks)
                foreach (var list in (landmarkRows[k]?.Things ?? new JArray()).OfType<JObject>())
                    if ((int)list["chunk"][0] == c.X && (int)list["chunk"][1] == c.Y)
                        foreach (var t in (JArray)list["things"]) c.Things.Add(t.DeepClone());
            SeedThings(c, blend, clear, steep);
        }

        int StampX(LandStamp s, int x0) => WrapX ? x0 + Size / 2 + Dx(s.X, x0 + Size / 2) : s.X;

        char CellOf(int x, int y, int h, byte wet, byte mark, int slope, BiomeBlend b)
        {
            bool road = mark == MarkRoad, bare = mark == MarkBare;
            char shore = Shores.Sand && h >= SeaLevel ? Sand : Dirt;
            if (wet == WetSea) return h < SeaLevel ? Pond : shore;
            if (wet == WetRiver) return Stream;
            if (wet == WetLake) return Pond;
            if (road) return Dirt;
            if (bare) return Stone;
            if (mark == MarkClear) return Grass;
            if (slope >= SteepUnits) return Dirt;
            if (wet == WetShore) return shore;
            long trees = 0, brush = 0, dirt = 0;
            for (int s = 0; s < 4; s++)
            {
                long w = b.Weight(s);
                if (w <= 0) continue;
                var look = Ground(table.Rows[b.Id(s)].Id);
                trees += w * look.trees;
                brush += w * look.brush;
                dirt += w * look.dirt;
            }
            long roll = WorldHash.Hash4(seed, SaltCell, x, y) % 1000;
            if (h > TreeLine) trees /= 4;
            if (roll < trees / BiomeMath.One) return Tree;
            if (roll < (trees + brush) / BiomeMath.One) return Brush;
            if (roll >= 1000 - dirt / BiomeMath.One) return Dirt;
            return Grass;
        }

        static (int trees, int brush, int dirt) Ground(string biome) => biome switch
        {
            "temperate" => (170, 20, 10),
            "grassland" => (22, 30, 10),
            "mountains" => (40, 10, 200),
            "tundra" => (6, 40, 120),
            "salt-flat" => (0, 2, 980),
            "foggy-marsh" => (60, 90, 40),
            "ashlands" => (3, 5, 900),
            _ => (30, 20, 50),
        };

        void SeedThings(GeneratedChunk c, BiomeBlend[] blend, bool[] clear, bool[] steep)
        {
            const int spot = 8;
            for (int sj = 0; sj < Size / spot; sj++)
                for (int si = 0; si < Size / spot; si++)
                {
                    int x = c.X * Size + si * spot, y = c.Y * Size + sj * spot;
                    uint h = WorldHash.Hash4(seed, SaltSpot, x, y);
                    int i = si * spot + (int)(h & 7), j = sj * spot + (int)((h >> 3) & 7);
                    char cell = c.Cells[j * Size + i];
                    if ((cell != Grass && cell != Dirt && cell != Brush) || clear[j * Size + i] || steep[j * Size + i]) continue;
                    string biome = table.Rows[blend[j * Size + i].Dominant].Id;
                    int odds = biome switch { "mountains" => 60, "tundra" => 30, "ashlands" => 25, "salt-flat" => 4, _ => 6 };
                    if ((h >> 8) % 1000 >= (uint)odds) continue;
                    c.Things.Add(new JObject { ["kind"] = "boulder", ["cell"] = new JArray(i, j), ["note"] = "seeded" });
                }
        }

        static uint HashOf(GeneratedChunk c)
        {
            unchecked
            {
                uint h = 2166136261u;
                void Int(int v)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        h ^= (byte)(v >> (8 * k));
                        h *= 16777619u;
                    }
                }
                Int(c.X);
                Int(c.Y);
                foreach (int v in c.Land) Int(v);
                foreach (char ch in c.Cells) Int(ch);
                foreach (char ch in c.Things.ToString(Newtonsoft.Json.Formatting.None)) Int(ch);
                return h;
            }
        }
    }
}
