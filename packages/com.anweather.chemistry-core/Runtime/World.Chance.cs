// The world's end of the chance port (Chance.cs): the router every chance site draws through, its part of the save
// ("chance", written only when an adapter has state, so a save of dice alone is as it always was) and of the checksum.
using Newtonsoft.Json.Linq;

namespace Chem
{
    public sealed partial class World
    {
        ChanceRouter chance;

        public ChanceRouter Chance => chance;

        public string ChanceText() => chance.Text();

        public string ChanceHash() => Fnv1a.Hash(chance.Text());

        void SaveChance(JObject save)
        {
            if (chance.HasState) save["chance"] = chance.Save();
        }

        void LoadChance(JObject s) => chance.Load(s["chance"]);
    }
}
