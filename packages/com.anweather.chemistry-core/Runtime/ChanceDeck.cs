// The deck chance adapter (D23): one deck per site and size, dealt in order and shuffled again when spent. Happens
// deals from a deck of 1,000 cards and happens on a card under p times 1,000 (rounded, at least one card when p is
// above 0), so over each deck the share that happens is p to a thousandth, with no long streaks; a die of n sides and
// a choice of n deal from a deck of n (past 65,536, a raw draw times n); a raw draw (Unit) from a deck of 4,096. A deck is shuffled (Fisher-Yates) by
// WorldHash.Hash4 of the world's seed, the site, the deck's size and its number, so its state is only the deck's
// number and the next card's place, saved and hashed; the cards are made again from those when first dealt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace Chem
{
    public sealed class DeckChance : IChance
    {
        public const int HappensCards = 1000, UnitCards = 4096, MostCards = 65536;
        const int Salt = 0x4445434b;
        const int HappensKind = 0, DealKind = 1, UnitKind = 2;

        sealed class Deal
        {
            public int Number, Next;
            public int[] Cards;
        }

        readonly World world;
        readonly Dictionary<(int site, int kind, int size), Deal> deals = new Dictionary<(int site, int kind, int size), Deal>();

        internal DeckChance(World world) => this.world = world;

        public string Name => ChanceParams.Deck;

        public static int CardsFor(double p)
        {
            if (p <= 0) return 0;
            return p >= 1 ? HappensCards : Math.Max(1, (int)Math.Round(p * HappensCards));
        }

        public bool Happens(ChanceSite site, int x, int y, double p)
        {
            int cards = CardsFor(p);
            if (cards == 0) return false;
            if (cards >= HappensCards) return true;
            return Draw(site, HappensKind, HappensCards) < cards;
        }

        public int Below(ChanceSite site, int x, int y, int n)
        {
            if (n <= 1) return 0;
            return n > MostCards ? Math.Min(n - 1, (int)(Unit(site) * n)) : Draw(site, DealKind, n);
        }

        public int Roll(ChanceSite site, int count, int sides)
        {
            int total = 0;
            for (int i = 0; i < count; i++) total += 1 + Below(site, 0, 0, sides);
            return total;
        }

        public double Unit(ChanceSite site) => (Draw(site, UnitKind, UnitCards) + 0.5) / UnitCards;

        int Draw(ChanceSite site, int kind, int size)
        {
            var key = ((int)site, kind, size);
            if (!deals.TryGetValue(key, out var deal)) deals[key] = deal = new Deal();
            if (deal.Next >= size)
            {
                deal.Number++;
                deal.Next = 0;
                deal.Cards = null;
            }
            deal.Cards ??= Shuffled(key, deal.Number);
            return deal.Cards[deal.Next++];
        }

        int[] Shuffled((int site, int kind, int size) key, int number)
        {
            int seed = unchecked((int)world.Seed);
            int salt = unchecked((int)WorldHash.Hash4(seed, Salt + key.site, key.kind, key.size));
            var cards = new int[key.size];
            for (int i = 0; i < cards.Length; i++) cards[i] = i;
            for (int i = cards.Length - 1; i > 0; i--)
            {
                int j = (int)(((ulong)WorldHash.Hash4(seed, salt, number, i) * (uint)(i + 1)) >> 32);
                (cards[i], cards[j]) = (cards[j], cards[i]);
            }
            return cards;
        }

        public bool HasState => deals.Count > 0;

        IEnumerable<KeyValuePair<(int site, int kind, int size), Deal>> Ordered =>
            deals.OrderBy(kv => kv.Key.site).ThenBy(kv => kv.Key.kind).ThenBy(kv => kv.Key.size);

        public JToken Save() => new JArray(Ordered.Select(kv =>
            new JArray(ChanceSites.NameOf((ChanceSite)kv.Key.site), kv.Key.kind, kv.Key.size, kv.Value.Number, kv.Value.Next)));

        public void Load(JToken from)
        {
            deals.Clear();
            foreach (var d in from ?? new JArray())
                if (ChanceSites.TryParse((string)d[0], out var site))
                    deals[((int)site, (int)d[1], (int)d[2])] = new Deal { Number = (int)d[3], Next = (int)d[4] };
        }

        public string Text()
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            foreach (var kv in Ordered)
                sb.Append(kv.Key.site.ToString(inv)).Append(':').Append(kv.Key.kind.ToString(inv)).Append(':').Append(kv.Key.size.ToString(inv))
                    .Append(':').Append(kv.Value.Number.ToString(inv)).Append(':').Append(kv.Value.Next.ToString(inv)).Append(';');
            return sb.ToString();
        }
    }
}
