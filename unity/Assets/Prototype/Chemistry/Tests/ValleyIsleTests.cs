// The valley isle (world/maps/valley-isle; docs/design/engine-in-boat-game.md section 4): the valley in the middle of
// 3 x 3 world squares with a sea margin on all four sides, as an island for the boat game. Its plan is a golden; the
// valley stands in the middle world square and the south-east one is open water; every chunk of the map's edge ring is
// sea; the valley's chunks are its own folder's, byte for byte, moved 576 cells east and south; and a boat can come in
// from the open sea to a beach never shoaler than 0.8 m until the last 40 m (boat D26). ISLE_OUT=<folder> dotnet test
// core --filter "FullyQualifiedName~ValleyIsle" writes the island file and its picture there (ValleyIsleWorldTests).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Chem.Tests
{
    [Category("Simulation")]
    public class ValleyIsleTests
    {
        internal static string Dir => Path.Combine(LandmarkIntentTests.GameWorldDir(), "maps", "valley-isle");

        static GeneratedMap isle;
        static GeneratedChunk[] all;
        static int[] land;
        static char[] cells;

        internal static GeneratedMap Isle => isle ??= GeneratedMap.Load(Dir);

        internal static double MakeMs { get; private set; }

        internal static GeneratedChunk[] All
        {
            get
            {
                if (all != null) return all;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                all = Isle.MakeAll();
                MakeMs = watch.Elapsed.TotalMilliseconds;
                return all;
            }
        }

        internal static int[] Land
        {
            get
            {
                if (land == null) Gather();
                return land;
            }
        }

        internal static char[] Cells
        {
            get
            {
                if (cells == null) Gather();
                return cells;
            }
        }

        static void Gather()
        {
            var gen = Isle.Gen;
            int n = ChunkGen.Size, w = gen.CellsW;
            var l = new int[w * gen.CellsH];
            var c = new char[w * gen.CellsH];
            foreach (var k in All)
                for (int j = 0; j < n; j++)
                {
                    Array.Copy(k.Land, j * n, l, (k.Y * n + j) * w + k.X * n, n);
                    Array.Copy(k.Cells, j * n, c, (k.Y * n + j) * w + k.X * n, n);
                }
            (land, cells) = (l, c);
        }

        [OneTimeTearDown]
        public void DropTheMap()
        {
            isle = null;
            all = null;
            land = null;
            cells = null;
        }

        const uint PlanGolden = 0xe09f3a64u;
        const uint ChunksGolden = 0x7cedb923u;

        [Test]
        public void TheWorldFileSaysItsShape()
        {
            var m = Isle;
            var map = MapFile.Load(Dir);
            Assert.That((m.SquaresW, m.SquaresH, m.Wrap, m.MarginAll), Is.EqualTo((3, 3, PlanWrap.None, true)));
            Assert.That((map.W, map.H), Is.EqualTo((1728, 1728)));
            Assert.That((m.Plan.Grid.W, m.Plan.Grid.H), Is.EqualTo((5, 5)), "a sea margin on every side");
            Assert.That((m.Gen.OriginX, m.Gen.OriginY), Is.EqualTo((1, 1)));
            Assert.That((m.Plan.Grid.X(m.Plan.Valley), m.Plan.Grid.Y(m.Plan.Valley)), Is.EqualTo((2, 2)), "the valley in the middle");
            Assert.That((m.Gen.PinnedX, m.Gen.PinnedY), Is.EqualTo((576, 576)));
            var valley = MapFile.Load(Path.Combine(LandmarkIntentTests.GameWorldDir(), "maps", "valley"));
            Assert.That(map.Spawn, Is.EqualTo((valley.Spawn.x + 576, valley.Spawn.y + 576)), "the valley's spawn, moved with it");
            Assert.That(map.Off, Does.Contain("fauna"));
            for (int i = 0; i < m.Plan.Count; i++)
            {
                int x = m.Plan.Grid.X(i), y = m.Plan.Grid.Y(i);
                bool edge = x == 0 || y == 0 || x == 4 || y == 4;
                Assert.That(m.Plan.InMap(i), Is.EqualTo(!edge), $"({x}, {y})");
                if (edge) Assert.That(m.Plan.Band[i], Is.EqualTo(0), $"the margin at ({x}, {y}) is sea");
            }
            Assert.That(m.Plan.TemplateAt(m.Plan.Grid.Index(3, 3)).Id, Is.EqualTo("open-water"), "the south-east world square is open water");
            Assert.That(m.Plan.Inputs.Valley.Sea[2], Is.False, "valleyLand reads the valley's south side as land");
            foreach (var (x, y) in new[] { (1, 1), (2, 1), (3, 1), (1, 2), (3, 2), (1, 3), (2, 3) })
                Assert.That(m.Plan.Band[m.Plan.Grid.Index(x, y)], Is.GreaterThan(0), $"({x}, {y}) is land: only the south-east world square is sea");
        }

        [Test]
        public void ThePlanIsItsGoldenWithNothingWrong()
        {
            var p = Isle.Plan;
            string templates = string.Join(" ", Enumerable.Range(0, p.Count).Where(p.InMap).Select(i => $"({p.Grid.X(i)}, {p.Grid.Y(i)}) {p.TemplateAt(i).Id}/{p.Band[i]}"));
            TestContext.Out.WriteLine($"PLAN 0x{p.Hash:x8}, {p.Steps} steps, {p.Backtracks} backtracks, {p.Landmarks.Count} landmarks, {p.Roads.Count} roads; {templates}");
            Assert.That(p.Problems, Is.Empty);
            Assert.That(p.ForcedMisses, Is.Empty);
            Assert.That(p.Hash, Is.EqualTo(PlanGolden));
            Assert.That(GeneratedMap.Load(Dir).Plan.Hash, Is.EqualTo(p.Hash), "the same inputs, the same plan");
        }

        [Test]
        public void TheChunksAreTheGolden()
        {
            uint whole = ChunkGenTests.HashOfAll(All);
            TestContext.Out.WriteLine($"ISLE GOLDEN 0x{whole:x8}");
            Assert.That(whole, Is.EqualTo(ChunksGolden));
        }

        [Test]
        public void EveryEdgeChunkIsSea()
        {
            var gen = Isle.Gen;
            int n = ChunkGen.Size, w = gen.CellsW, h = gen.CellsH, dry = 0;
            var where = new List<string>();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (x >= n && y >= n && x < w - n && y < h - n) continue;
                    if (Land[y * w + x] < ChunkGen.SeaLevel && Cells[y * w + x] == 'w') continue;
                    dry++;
                    if (where.Count < 8) where.Add($"({x}, {y}) {Land[y * w + x]} '{Cells[y * w + x]}'");
                }
            TestContext.Out.WriteLine($"EDGE the nearest land to an edge is {NearestLandToAnEdge(w, h)} cells in; {dry} edge-ring cells not sea: {string.Join(", ", where)}");
            Assert.That(dry, Is.EqualTo(0), "cells of the edge chunk ring that aren't sea");
        }

        static int NearestLandToAnEdge(int w, int h)
        {
            int nearest = int.MaxValue;
            for (int k = 0; k < Land.Length; k++)
            {
                int x = k % w, y = k / w;
                if (Land[k] >= ChunkGen.SeaLevel) nearest = Math.Min(nearest, Math.Min(Math.Min(x, y), Math.Min(w - 1 - x, h - 1 - y)));
            }
            return nearest;
        }

        [Test]
        public void ItsGeneratedShoresAreSand()
        {
            Assert.That(Isle.Gen.Shores.Sand, Is.True);
            var sandy = All.Where(c => Array.IndexOf(c.Cells, 's') >= 0).ToList();
            int count = sandy.Sum(c => c.Cells.Count(ch => ch == 's'));
            TestContext.Out.WriteLine($"SAND {count} cells in {sandy.Count} chunks");
            Assert.That(count, Is.GreaterThan(10000));
            Assert.That(sandy.Where(c => c.Pinned), Is.Empty, "the valley keeps its own cells");
            foreach (var c in sandy)
                for (int k = 0; k < c.Cells.Length; k++)
                    if (c.Cells[k] == 's') Assert.That(c.Land[k], Is.GreaterThanOrEqualTo(ChunkGen.SeaLevel), $"chunk ({c.X}, {c.Y}) sand under the sea");
            Assert.That(ChunkGenTests.Nine.Gen.Shores.Sand, Is.False, "a map that doesn't ask keeps its dirt shores");
        }

        [Test]
        public void EveryTreeIsSeatedOnTheGroundAtItsTrunk()
        {
            int w = Isle.Gen.CellsW, h = Isle.Gen.CellsH, trees = 0;
            double worstNew = 0, worstOld = 0;
            string oldAt = "-";
            for (int y = 1; y < h - 1; y++)
                for (int x = 0; x < w - 1; x++)
                {
                    if (Cells[y * w + x] != 'T' || Isle.Gen.IsPinned(x / ChunkGen.Size, y / ChunkGen.Size)) continue;
                    trees++;
                    var (n, e) = (Land[(y - 1) * w + x], Land[y * w + x + 1]);
                    int here = Land[y * w + x], ne = Land[(y - 1) * w + x + 1];
                    var quad = new GroundChunk { Resolution = 2, Heights = new[] { Step(here), Step(e), Step(n), Step(ne) } };
                    for (float fx = 0.2f; fx <= 0.81f; fx += 0.1f)
                        for (float fz = 0.2f; fz <= 0.81f; fz += 0.1f)
                        {
                            double ground = Triangles(here, e, n, ne, fx, fz, true);
                            double other = Triangles(here, e, n, ne, fx, fz, false);
                            double seat = Metres(quad.SurfaceAt(fx, fz)), was = here * 0.125;
                            worstNew = Math.Max(worstNew, Math.Max(Math.Abs(seat - ground), Math.Abs(seat - other)));
                            double off = Math.Max(Math.Abs(was - ground), Math.Abs(was - other));
                            if (off > worstOld) (worstOld, oldAt) = (off, $"({x}, {y})");
                        }
                }
            TestContext.Out.WriteLine($"TREES {trees} generated trees: seated on the ground at the trunk, at most {worstNew:0.00} m off; at their cell's own sample they'd be up to {worstOld:0.00} m off, at {oldAt}");
            Assert.That(trees, Is.GreaterThan(1000));
            Assert.That(worstNew, Is.LessThanOrEqualTo(0.5), "a tree more than 0.5 m off the ground at its trunk");
        }

        const float HeightsFrom = -1000f;

        static ushort Step(int units) => (ushort)((units - HeightsFrom) * 10);

        static double Metres(float surface) => (surface * GroundPack.HeightSteps / 10 + HeightsFrom) * 0.125;

        static double Triangles(int a, int b, int c, int d, float fx, float fz, bool rising)
        {
            if (rising) return 0.125 * (fx >= fz ? a + (b - a) * fx + (d - b) * fz : a + (c - a) * fz + (d - c) * fx);
            return 0.125 * (fx + fz <= 1 ? a + (b - a) * fx + (c - a) * fz : d + (c - d) * (1 - fx) + (b - d) * (1 - fz));
        }

        [Test]
        public void TheValleysChunksAreItsOwnMoved()
        {
            string valley = Path.Combine(LandmarkIntentTests.GameWorldDir(), "maps", "valley");
            var own = LandFile.Read(File.ReadAllText(Path.Combine(valley, MapFile.LandName)), ChunkGen.Square, ChunkGen.Square);
            var rows = MapFile.ReadCells(valley).Replace("\r", "").Trim('\n').Split('\n');
            var nine = ChunkGenTests.Nine.Gen;
            var pinned = All.Where(c => c.Pinned).ToList();
            Assert.That(pinned.Count, Is.EqualTo(81));
            Assert.That(pinned.Select(c => (c.X, c.Y)).Min(), Is.EqualTo((9, 9)));
            foreach (var c in pinned)
            {
                for (int j = 0; j < ChunkGen.Size; j++)
                    for (int i = 0; i < ChunkGen.Size; i++)
                    {
                        int vx = (c.X - 9) * ChunkGen.Size + i, vy = (c.Y - 9) * ChunkGen.Size + j;
                        Assert.That(c.Land[j * ChunkGen.Size + i], Is.EqualTo(own[vy * ChunkGen.Square + vx]));
                        Assert.That(c.Cells[j * ChunkGen.Size + i], Is.EqualTo(rows[vy][vx]));
                    }
                var theirs = nine.Make(c.X - 9, c.Y - 9 + 18);
                Assert.That(c.Things.ToString(Newtonsoft.Json.Formatting.None), Is.EqualTo(theirs.Things.ToString(Newtonsoft.Json.Formatting.None)),
                    $"chunk ({c.X}, {c.Y})'s things are the nine's valley's");
            }
        }
    }
}
