// islandfile: dotnet run --project core/Island.File -c Release -- <folder> [--map valley-isle] [--manifest] [--no-make]
//   bakes the map (world/maps/<map>, the valley isle unless --map says) in a folder of its own and writes its island file
//   (island.json, island.bin) into <folder> (IslandBake.Make, the path ValleyIsleWorldTests takes), then prints each
//   file's bytes and SHA-256 and checks them against the map's island-file.json: exit 0 when they match, 1 when they
//   drift. --manifest writes island-file.json from what was made instead; --no-make checks a folder made before.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Chem.IslandTool
{
    static class Program
    {
        static int Main(string[] args)
        {
            string outDir = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal) && !IsValue(args, a));
            if (outDir == null)
            {
                Console.Error.WriteLine("usage: islandfile <folder> [--map valley-isle] [--manifest] [--no-make]");
                return 2;
            }
            int at = Array.IndexOf(args, "--map");
            string mapId = at >= 0 && at + 1 < args.Length ? args[at + 1] : "valley-isle";
            var folders = GameFolders.InRepo(AppContext.BaseDirectory, mapId);
            outDir = Path.GetFullPath(outDir);
            if (!args.Contains("--no-make"))
            {
                string bakeDir = Path.Combine(Path.GetTempPath(), "island-bake-" + Guid.NewGuid().ToString("N"));
                var watch = Stopwatch.StartNew();
                try
                {
                    IslandBake.Make(GeneratedMap.Load(folders.World), folders.Rules, bakeDir, outDir);
                }
                finally
                {
                    if (Directory.Exists(bakeDir)) Directory.Delete(bakeDir, true);
                }
                Console.WriteLine($"made {mapId}'s island file in {outDir} ({watch.Elapsed.TotalSeconds:0.0} s)");
            }
            var made = IslandBake.Manifest(mapId, IslandBake.ChemCoreVersion(folders.Repo), outDir);
            foreach (var file in ((JObject)made["files"]).Properties())
                Console.WriteLine($"{file.Name}  {(long)file.Value["bytes"]} bytes  sha256 {(string)file.Value["sha256"]}");
            Console.WriteLine($"chem-core {(string)made["chemCore"]}");
            string manifest = Path.Combine(folders.World, IslandBake.ManifestName);
            if (args.Contains("--manifest"))
            {
                File.WriteAllText(manifest, IslandBake.ManifestText(made));
                Console.WriteLine($"wrote {manifest}");
                return 0;
            }
            if (!File.Exists(manifest))
            {
                Console.WriteLine($"no {IslandBake.ManifestName} for {mapId}");
                return 1;
            }
            var drift = IslandBake.Drift(JObject.Parse(File.ReadAllText(manifest)), made);
            foreach (string d in drift) Console.WriteLine("DRIFT " + d);
            Console.WriteLine(drift.Count == 0 ? $"matches {manifest}" : $"drifts from {manifest}");
            return drift.Count == 0 ? 0 : 1;
        }

        static bool IsValue(string[] args, string a)
        {
            int k = Array.IndexOf(args, a);
            return k > 0 && args[k - 1] == "--map";
        }
    }
}
