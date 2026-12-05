// The island file made by one command (docs/design/engine-in-boat-game.md, "The island file"): a map baked into a folder
// of its own, then IslandFile.Write over the bake, its things told apart by rules/items.json. The tool (core/Island.File)
// and ValleyIsleWorldTests both make it through Make, so the file the boat checks is the file the tests pin. Its manifest
// (island-file.json, beside the map's world file) names each file's bytes and SHA-256, the map and the chem-core version
// that made them; Drift says how a made file differs from it.
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Chem
{
    public sealed class IslandMade
    {
        public BakeReport Bake;
        public IslandWrite Island;
    }

    public static class IslandBake
    {
        public const string ManifestName = "island-file.json", Tool = "dotnet run --project core/Island.File -c Release -- <folder>";
        public const string ManifestAbout = "The island file's manifest (docs/design/engine-in-boat-game.md, \"The island file\"): what " + Tool +
            " makes from this map at the chem-core version named, each file's size in bytes and its SHA-256. The files themselves aren't committed. ValleyIsleWorldTests fails when the made file drifts from this; " +
            Tool + " --manifest writes it again.";
        static readonly string[] Files = { IslandFile.HeaderName, IslandFile.RowsName };

        public static IslandMade Make(GeneratedMap map, string rulesDir, string bakeDir, string outDir, GeneratedChunk[] chunks = null)
        {
            var report = map.Bake(bakeDir, chunks);
            return new IslandMade { Bake = report, Island = IslandFile.Write(bakeDir, outDir, Items(rulesDir)) };
        }

        public static HashSet<string> Items(string rulesDir) =>
            JObject.Parse(File.ReadAllText(Path.Combine(rulesDir, "items.json"))).Properties().Select(p => p.Name).Where(n => n != "about").ToHashSet();

        public static string ChemCoreVersion(string repo) =>
            (string)JObject.Parse(File.ReadAllText(Path.Combine(repo, "packages", "com.anweather.chemistry-core", "package.json")))["version"];

        public static string Sha256(string path)
        {
            using var sha = SHA256.Create();
            using var stream = File.OpenRead(path);
            var hex = new StringBuilder(64);
            foreach (byte b in sha.ComputeHash(stream)) hex.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            return hex.ToString();
        }

        public static JObject Manifest(string mapId, string version, string outDir)
        {
            var files = new JObject();
            foreach (string name in Files)
            {
                string path = Path.Combine(outDir, name);
                files[name] = new JObject { ["bytes"] = new FileInfo(path).Length, ["sha256"] = Sha256(path) };
            }
            return new JObject { ["about"] = ManifestAbout, ["map"] = mapId, ["chemCore"] = version, ["files"] = files };
        }

        public static string ManifestText(JObject manifest) =>
            manifest.ToString(Formatting.Indented).Replace("\r\n", "\n", System.StringComparison.Ordinal) + "\n";

        public static List<string> Drift(JObject expected, JObject made)
        {
            var drift = new List<string>();
            foreach (string key in new[] { "map", "chemCore" })
                if ((string)expected[key] != (string)made[key]) drift.Add($"{key}: {(string)expected[key] ?? "none"}, made {(string)made[key]}");
            foreach (string name in Files)
                foreach (string key in new[] { "bytes", "sha256" })
                {
                    string want = (string)expected["files"]?[name]?[key], got = (string)made["files"][name][key];
                    if (want != got) drift.Add($"{name} {key}: {want ?? "none"}, made {got}");
                }
            return drift;
        }
    }
}
