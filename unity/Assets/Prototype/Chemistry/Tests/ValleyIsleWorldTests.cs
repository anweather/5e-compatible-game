// ValleyIsleTests's tests on a bake (docs/design/chem-land-split.md, 5b; MapBake is above the land): the valley isle bakes
// headless the way the nine does, passes MapCheck and says its time and size; its island file (IslandFile) holds the
// bake's heights and looks; and a boat comes in to a beach from the open sea as the boat's landing check has it (boat
// D26, IslandCheck.Landable: straight in towards the middle, nothing shoaler than 0.8 m until the last 40 m, the ground
// 10 m in no higher than 2.8 m, and beach 2 m in). The file is made as the tool makes it (IslandBake.Make, core/Island.File)
// and must be the one world/maps/valley-isle/island-file.json names. ISLE_OUT=<folder> keeps the island file there and draws it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Chem.Tests
{
    [Category("Simulation")]
    public class ValleyIsleWorldTests
    {
        const float Draft = 0.8f, LastStretch = 40f, MarchStep = 2f, InlandLook = 10f, HighestBeach = 2.8f, BearingStep = 3f;

        string root, dir, fileDir;
        BakeReport report;
        double bakeMs;
        IslandWrite island;

        [OneTimeSetUp]
        public void BakeTheIsle()
        {
            root = Path.Combine(Path.GetTempPath(), "valley-isle-" + Guid.NewGuid().ToString("N"));
            dir = Path.Combine(root, "valley-isle");
            string keep = Environment.GetEnvironmentVariable("ISLE_OUT");
            fileDir = string.IsNullOrEmpty(keep) ? Path.Combine(root, "island") : keep;
            var watch = Stopwatch.StartNew();
            var made = IslandBake.Make(ValleyIsleTests.Isle, LandFolders.RulesDir(), dir, fileDir, ValleyIsleTests.All);
            bakeMs = watch.Elapsed.TotalMilliseconds;
            (report, island) = (made.Bake, made.Island);
        }

        [OneTimeTearDown]
        public void DropTheBake()
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }

        [Test]
        public void TheBakeIsAMapThatPassesItsChecks()
        {
            var map = MapFile.Load(dir);
            var land = LandFile.Read(File.ReadAllText(Path.Combine(dir, MapFile.LandName)), report.W, report.H);
            int share = (int)Math.Round(100.0 * land.Count(v => v >= ChunkGen.SeaLevel) / land.Length);
            double mb = Directory.GetFiles(dir).Sum(f => new FileInfo(f).Length) / 1048576.0;
            TestContext.Out.WriteLine($"BAKE {report.W} x {report.H} cells in {bakeMs:0} ms (making the chunks {ValleyIsleTests.MakeMs:0} ms on {Environment.ProcessorCount} threads), " +
                $"its files {mb:0.0} MB; land share {share}%, highest {land.Max()}, lowest {land.Min()}");
            Assert.That((map.LandShare, map.Highest, map.Lowest), Is.EqualTo((share, land.Max(), land.Min())), "map.json's expects are what the bake makes");
            Assert.That(MapCheck.Errors(dir), Is.Empty);
            var rows = MapFile.ReadCells(dir).Split('\n');
            Assert.That(rows[map.Spawn.y][map.Spawn.x], Is.EqualTo('@'), "the valley's spawn, moved with it");
            Assert.That(rows.Sum(r => r.Count(ch => ch == '@')), Is.EqualTo(1));
            foreach (string name in GeneratedMap.Baked) Assert.That(File.Exists(Path.Combine(dir, name)), name);
            Assert.That(bakeMs, Is.LessThan(120000));
        }

        [Test]
        public void TheIslandFileHoldsTheBakesHeightsAndLooks()
        {
            var map = MapFile.Load(dir);
            int w = map.W, h = map.H;
            var land = LandFile.Read(File.ReadAllText(Path.Combine(dir, MapFile.LandName)), w, h);
            var header = JObject.Parse(File.ReadAllText(Path.Combine(fileDir, IslandFile.HeaderName)));
            Assert.That((int)header["format"], Is.EqualTo(1));
            Assert.That(header["cells"].Select(v => (int)v), Is.EqualTo(new[] { 1728, 1728 }));
            Assert.That(((double)header["cellMetres"], (double)header["heightUnit"]), Is.EqualTo((1.5, 0.125)));
            Assert.That(header["looks"].Select(v => (string)v), Is.EqualTo(new[] { "Beach", "Low", "Mid", "High", "Cliff", "Road", "Lake", "River", "Field", "Sea" }),
                "the boat's MadeLook, in its order");
            Assert.That((string)header["rows"], Is.EqualTo(IslandFile.RowsName));
            var bytes = File.ReadAllBytes(Path.Combine(fileDir, IslandFile.RowsName));
            Assert.That(bytes.Length, Is.EqualTo(w * h * 3));
            short HeightAt(int x, int y) => BitConverter.ToInt16(bytes, 2 * (y * w + x));
            byte LookAt(int x, int y) => bytes[2 * w * h + y * w + x];
            var spawn = map.Spawn;
            foreach (var (x, y) in new[] { (0, 0), (w - 1, h - 1), (864, 864), spawn, (1100, 1100), (300, 900) })
                Assert.That(HeightAt(x, y), Is.EqualTo(land[y * w + x] - map.SeaLevel), $"cell ({x}, {y})'s height over the sea");
            Assert.That(LookAt(0, 0), Is.EqualTo((byte)IslandLook.Sea), "the north-west corner is sea");
            Assert.That(LookAt(w - 1, h - 1), Is.EqualTo((byte)IslandLook.Sea), "the south-east corner is sea");
            Assert.That(LookAt(spawn.x, spawn.y), Is.Not.EqualTo((byte)IslandLook.Sea), "the spawn is dry");
            var things = (JArray)header["things"];
            var crate = things.First(t => (string)t["kind"] == "crate");
            var (cx, cy) = ((int)crate["cell"][0], (int)crate["cell"][1]);
            var (east, north) = IslandFile.Metres(cx, cy, w, h);
            Assert.That(((double)crate["at"][0], (double)crate["at"][1]), Is.EqualTo((Math.Round(east, 2), Math.Round(north, 2))));
            Assert.That((string)crate["is"], Is.EqualTo("prop"));
            Assert.That((string)things.First(t => (string)t["kind"] == "spyglass")["is"], Is.EqualTo("item"));
            Assert.That(things.Select(t => (string)t["id"]).Distinct().Count(), Is.EqualTo(things.Count), "every thing's id is its own");
            var counts = Enum.GetValues(typeof(IslandLook)).Cast<IslandLook>().ToDictionary(l => l, l => island.Looks.Count(v => v == l));
            TestContext.Out.WriteLine($"ISLAND FILE {island.Bytes / 1048576.0:0.0} MB ({island.Bytes} bytes; the rows deflate to {Deflated(bytes) / 1048576.0:0.0} MB), " +
                $"{things.Count} things; looks " + string.Join(", ", counts.Select(p => $"{p.Key} {p.Value * 100.0 / island.Looks.Length:0.0}%")));
            Assert.That(counts[IslandLook.Beach], Is.GreaterThan(0));
            var rows = MapFile.ReadCells(dir).Split('\n');
            int sand = 0, beach = 0;
            for (int k = 0; k < w * h; k++)
            {
                if (rows[k / w][k % w] != 's') continue;
                sand++;
                if (island.Looks[k] == IslandLook.Beach || island.Looks[k] == IslandLook.Cliff) beach++;
            }
            Assert.That(sand, Is.GreaterThan(0));
            Assert.That(beach, Is.EqualTo(sand), "sand is a beach (or a cliff where it's steep)");
        }

        [Test]
        public void TheIslandFileIsTheOneItsManifestNames()
        {
            var expected = JObject.Parse(File.ReadAllText(Path.Combine(ValleyIsleTests.Dir, IslandBake.ManifestName)));
            var made = IslandBake.Manifest("valley-isle", IslandBake.ChemCoreVersion(Directory.GetParent(LandFolders.RulesDir()).FullName), fileDir);
            Assert.That(IslandBake.Drift(expected, made), Is.Empty,
                $"the island file drifted from world/maps/valley-isle/{IslandBake.ManifestName}; if that's meant, {IslandBake.Tool} --manifest writes it again:\n{IslandBake.ManifestText(made)}");
            Assert.That((string)expected["about"], Is.EqualTo(IslandBake.ManifestAbout));
        }

        static long Deflated(byte[] bytes)
        {
            using var to = new MemoryStream();
            using (var z = new System.IO.Compression.DeflateStream(to, System.IO.Compression.CompressionLevel.Optimal, true)) z.Write(bytes, 0, bytes.Length);
            return to.Length;
        }

        float Height(float east, float north)
        {
            int w = (int)island.Header["cells"][0], h = (int)island.Header["cells"][1];
            float fx = east / 1.5f + w / 2f - 0.5f, fy = h / 2f - 0.5f - north / 1.5f;
            int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy);
            float u = fx - x0, v = fy - y0;
            float At(int x, int y) => island.Heights[Math.Clamp(y, 0, h - 1) * w + Math.Clamp(x, 0, w - 1)] * 0.125f;
            float top = At(x0, y0) + (At(x0 + 1, y0) - At(x0, y0)) * u, bottom = At(x0, y0 + 1) + (At(x0 + 1, y0 + 1) - At(x0, y0 + 1)) * u;
            return top + (bottom - top) * v;
        }

        IslandLook Look(float east, float north)
        {
            int w = (int)island.Header["cells"][0], h = (int)island.Header["cells"][1];
            int x = Math.Clamp((int)Math.Floor(east / 1.5f + w / 2f), 0, w - 1), y = Math.Clamp((int)Math.Floor(h / 2f - north / 1.5f), 0, h - 1);
            return island.Looks[y * w + x];
        }

        bool Landable(float bearing, float from, out (float east, float north) shore, out string why)
        {
            float ex = (float)Math.Sin(bearing * Math.PI / 180), ny = (float)Math.Cos(bearing * Math.PI / 180);
            shore = (0, 0);
            var samples = new List<float>();
            float t = from;
            for (; t > 0f; t -= MarchStep)
            {
                float hh = Height(ex * t, ny * t);
                if (hh > 0f) break;
                samples.Add(hh);
            }
            why = "no shore";
            if (t <= 0f) return false;
            shore = (ex * t, ny * t);
            int last = (int)Math.Ceiling(LastStretch / MarchStep);
            float shoalest = float.MinValue;
            for (int k = 0; k < samples.Count - last; k++) shoalest = Math.Max(shoalest, samples[k]);
            why = $"{shoalest:0.0} m deep {(samples.Count - last) * MarchStep:0} m out";
            if (shoalest > -Draft) return false;
            float up = Height(ex * (t - InlandLook), ny * (t - InlandLook));
            why = $"the ground 10 m in {up:0.0} m up";
            if (up > HighestBeach || up <= 0f) return false;
            var ground = Look(ex * (t - 2f), ny * (t - 2f));
            why = $"{ground} 2 m in";
            return ground == IslandLook.Beach || ground == IslandLook.Road;
        }

        [Test]
        public void ABoatComesInToABeachFromTheOpenSea()
        {
            const float from = 1290f;
            int n = (int)(360 / BearingStep);
            var good = new List<int>();
            var notes = new List<string>();
            for (int k = 0; k < n; k++)
            {
                bool ok = Landable(k * BearingStep, from, out var shore, out string why);
                if (ok) good.Add(k);
                if (k % 5 == 0 || ok) notes.Add($"{k * BearingStep:0}° {(ok ? "lands" : why)} at ({shore.east:0}, {shore.north:0})");
            }
            TestContext.Out.WriteLine("LANDING " + string.Join("; ", notes));
            Assert.That(good, Is.Not.Empty, "no bearing comes in to a beach from the open sea");
            int best = good.OrderBy(k => Math.Abs(k * BearingStep - 135)).First();
            float b = best * BearingStep, ex = (float)Math.Sin(b * Math.PI / 180), ny = (float)Math.Cos(b * Math.PI / 180);
            Landable(b, from, out var at, out _);
            float r = (float)Math.Sqrt(at.east * at.east + at.north * at.north);
            string floor = string.Join(", ", new[] { 40f, 100f, 200f, 400f }.Select(d => $"{d:0} m out {Height(ex * (r + d), ny * (r + d)):0.0} m"));
            Assert.That(Math.Abs(b - 135), Is.LessThanOrEqualTo(15), "a landing from the south-east, where the open water is");
            Assert.That(Math.Max(Math.Abs(at.east), Math.Abs(at.north)), Is.LessThan(ChunkGen.Square * 1.5f / 2), "on the valley's own beach");
            TestContext.Out.WriteLine($"LANDING {good.Count} of {n} bearings land; the nearest to south-east, {b:0}°, at ({at.east:0}, {at.north:0}) m from the middle; the sea floor {floor}");
        }

        [Test]
        public void ItsMapPicture()
        {
            string keep = Environment.GetEnvironmentVariable("ISLE_OUT");
            if (string.IsNullOrEmpty(keep)) Assert.Ignore("ISLE_OUT names the folder for the picture");
            var gen = ValleyIsleTests.Isle.Gen;
            int w = gen.CellsW, h = gen.CellsH;
            const int side = 960;
            var rgb = new byte[side * side * 3];
            var rows = MapFile.ReadCells(dir).Split('\n');
            var trees = new int[side * side];
            var counts = new int[side * side];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int k = (y * side / h) * side + x * side / w;
                    counts[k]++;
                    if (rows[y][x] == 'T') trees[k]++;
                }
            for (int py = 0; py < side; py++)
                for (int px = 0; px < side; px++)
                {
                    int x = px * w / side, y = py * h / side, k = y * w + x;
                    var look = island.Looks[k];
                    (int R, int G, int B) col = look switch
                    {
                        IslandLook.Sea => (60, 120, 190),
                        IslandLook.Lake or IslandLook.River => (90, 160, 230),
                        IslandLook.Beach => (225, 205, 150),
                        IslandLook.Cliff or IslandLook.High => (150, 145, 135),
                        _ => (150, 185, 110),
                    };
                    int at = py * side + px;
                    if (look != IslandLook.Sea && counts[at] > 0)
                    {
                        int f = Math.Min(100, trees[at] * 100 / counts[at]);
                        col = (col.R + (30 - col.R) * f / 100, col.G + (80 - col.G) * f / 100, col.B + (30 - col.B) * f / 100);
                    }
                    if (look != IslandLook.Sea && look != IslandLook.Lake && look != IslandLook.River && gen.RoadAt(x, y)) col = (150, 100, 50);
                    int v = island.Heights[k], west = island.Heights[y * w + Math.Max(0, x - 1)], north = island.Heights[Math.Max(0, y - 1) * w + x];
                    WorldPlanPicture.Put(rgb, at, col, look == IslandLook.Sea ? 0 : Math.Max(-40, Math.Min(40, (2 * v - west - north) * 3)));
                }
            void Dot(int x, int y, int r, (byte R, byte G, byte B) c)
            {
                int cx = x * side / w, cy = y * side / h;
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int px = cx + dx, py = cy + dy;
                        if (px < 0 || py < 0 || px >= side || py >= side) continue;
                        int k = (py * side + px) * 3;
                        (rgb[k], rgb[k + 1], rgb[k + 2]) = c;
                    }
            }
            var built = JObject.Parse(File.ReadAllText(Path.Combine(dir, MapFile.BuildingsName)))["buildings"] as JArray ?? new JArray();
            foreach (var b in built) Dot((int)b["at"][0], (int)b["at"][1], 2, (40, 30, 30));
            var villages = JObject.Parse(File.ReadAllText(Path.Combine(dir, VillageLayout.FileName)))["villages"] as JArray ?? new JArray();
            int houses = 0;
            foreach (var v in villages)
            {
                Dot((int)v["at"][0], (int)v["at"][1], 4, (40, 30, 30));
                houses += (int?)v["houses"] ?? 0;
            }
            var rocks = JObject.Parse(File.ReadAllText(Path.Combine(dir, "rocks.json")))["rocks"] as JArray ?? new JArray();
            foreach (var r in rocks) Dot((int)r[0], (int)r[1], 1, (90, 90, 90));
            foreach (var t in (JArray)island.Header["things"]) Dot((int)t["cell"][0], (int)t["cell"][1], 1, (string)t["is"] == "item" ? ((byte)250, (byte)220, (byte)0) : ((byte)230, (byte)60, (byte)40));
            var far = ValleyIsleTests.Isle.Far.All.Where(l => l.X >= 0 && l.Y >= 0 && l.X < w && l.Y < h).ToList();
            foreach (var l in far) Dot(l.X, l.Y, 5, (200, 40, 200));
            var plan = ValleyIsleTests.Isle.Plan;
            for (int i = 0; i < plan.Count; i++)
            {
                if (!plan.InMap(i)) continue;
                int sx = (plan.Grid.X(i) - gen.OriginX) * side / 3, sy = (plan.Grid.Y(i) - gen.OriginY) * side / 3;
                Label(rgb, side, sx + 6, sy + 6, plan.TemplateAt(i).Id);
            }
            for (int k = 0; k < side; k++)
                foreach (int line in new[] { side / 3, 2 * side / 3 })
                    foreach (int at in new[] { line * side + k, k * side + line })
                        for (int c = 0; c < 3; c++) rgb[at * 3 + c] = (byte)(rgb[at * 3 + c] * 4 / 5);
            Directory.CreateDirectory(keep);
            string path = Path.Combine(keep, "valley-isle-map.png");
            File.WriteAllBytes(path, LandmarkPicture.Png(rgb, side, side));
            TestContext.Out.WriteLine($"MAP PICTURE {path}: {built.Count} buildings, {villages.Count} villages ({houses} houses) at " +
                string.Join(", ", villages.Select(v => $"{v["name"]} ({v["at"][0]}, {v["at"][1]})")) + $"; {rocks.Count} rocks; {((JArray)island.Header["things"]).Count} things; landmarks " +
                string.Join(", ", far.Select(l => $"{l.Name ?? l.Type} ({l.X}, {l.Y})")));
        }

        static readonly Dictionary<char, string> Glyphs = new Dictionary<char, string>
        {
            ['a'] = "010101111101101",
            ['b'] = "110101110101110",
            ['c'] = "011100100100011",
            ['d'] = "110101101101110",
            ['e'] = "111100110100111",
            ['f'] = "111100110100100",
            ['g'] = "011100101101011",
            ['h'] = "101101111101101",
            ['i'] = "111010010010111",
            ['j'] = "001001001101010",
            ['k'] = "101101110101101",
            ['l'] = "100100100100111",
            ['m'] = "101111111101101",
            ['n'] = "110101101101101",
            ['o'] = "010101101101010",
            ['p'] = "110101110100100",
            ['q'] = "010101101110011",
            ['r'] = "110101110101101",
            ['s'] = "011100010001110",
            ['t'] = "111010010010010",
            ['u'] = "101101101101111",
            ['v'] = "101101101101010",
            ['w'] = "101101111111101",
            ['x'] = "101101010101101",
            ['y'] = "101101010010010",
            ['z'] = "111001010100111",
            ['-'] = "000000111000000",
        };

        static void Label(byte[] rgb, int side, int x0, int y0, string text)
        {
            const int scale = 2;
            for (int n = 0; n < text.Length; n++)
            {
                if (!Glyphs.TryGetValue(text[n], out string g)) continue;
                for (int r = 0; r < 5; r++)
                    for (int c = 0; c < 3; c++)
                    {
                        if (g[r * 3 + c] != '1') continue;
                        for (int dy = 0; dy < scale; dy++)
                            for (int dx = 0; dx < scale; dx++)
                            {
                                int px = x0 + (n * 4 + c) * scale + dx, py = y0 + r * scale + dy;
                                if (px >= side || py >= side) continue;
                                int k = (py * side + px) * 3;
                                for (int ch = 0; ch < 3; ch++) rgb[k + ch] = (byte)(rgb[k + ch] / 2 + 120);
                            }
                    }
            }
        }

        [Test]
        public void ItsPicture()
        {
            string keep = Environment.GetEnvironmentVariable("ISLE_OUT");
            if (string.IsNullOrEmpty(keep)) Assert.Ignore("ISLE_OUT names the folder for the picture");
            int w = (int)island.Header["cells"][0], h = (int)island.Header["cells"][1];
            const int side = 960;
            var rgb = new byte[side * side * 3];
            for (int py = 0; py < side; py++)
                for (int px = 0; px < side; px++)
                {
                    int x = px * w / side, y = py * h / side, k = y * w + x;
                    int v = island.Heights[k], west = island.Heights[y * w + Math.Max(0, x - 1)], north = island.Heights[Math.Max(0, y - 1) * w + x];
                    (int R, int G, int B) col = island.Looks[k] switch
                    {
                        IslandLook.Sea => (20 + Math.Max(0, 60 + v / 6), 60 + Math.Max(0, 90 + v / 4), 120 + Math.Max(0, 110 + v / 4)),
                        IslandLook.Lake => (70, 130, 200),
                        IslandLook.River => (90, 160, 230),
                        IslandLook.Beach => (225, 205, 150),
                        IslandLook.Cliff => (120, 110, 100),
                        IslandLook.High => (150, 145, 135),
                        IslandLook.Mid => (110, 140, 80),
                        _ => (100, 160, 80),
                    };
                    int shade = island.Looks[k] == IslandLook.Sea ? 0 : Math.Max(-50, Math.Min(50, (2 * v - west - north) * 4));
                    WorldPlanPicture.Put(rgb, py * side + px, col, shade);
                }
            Directory.CreateDirectory(keep);
            string path = Path.Combine(keep, "valley-isle.png");
            File.WriteAllBytes(path, LandmarkPicture.Png(rgb, side, side));
            TestContext.Out.WriteLine($"PICTURE {path} ({side} x {side})");
        }
    }
}
