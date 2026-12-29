using System.Collections.Generic;
using UnityEngine;

/// Central list of every card, fusion and duelist.
/// Lives at Assets/Resources/CardDatabase.asset so the game can find it
/// without any Inspector wiring. Built by  YuGiOh > Import Card Database.
[CreateAssetMenu(fileName = "CardDatabase", menuName = "YuGiOh/CardDatabase")]
public class CardDatabase : ScriptableObject
{
    public List<CardData> cards = new List<CardData>();
    public List<FusionRecipe> recipes = new List<FusionRecipe>();
    public List<FusionRule> rules = new List<FusionRule>();
    public List<DuelistData> duelists = new List<DuelistData>();

    [Header("Forbidden Memories fusion table (fmId triples)")]
    [HideInInspector] public int[] fusionA = new int[0];
    [HideInInspector] public int[] fusionB = new int[0];
    [HideInInspector] public int[] fusionResult = new int[0];

    [Header("Starter deck")]
    public int starterMaxAtk = 1400;
    /// Every deck (yours and the opponents') has this many cards.
    public const int StandardDeckSize = 50;
    [HideInInspector] public int deckSize = StandardDeckSize;   // legacy field, StandardDeckSize is used
    [Tooltip("Weighted pool used to build a new player's 40-card starter deck (fallback).")]
    public List<PoolEntry> starterPool = new List<PoolEntry>();
    [Tooltip("The game's own 7 starter tables: 16+16+4+1 monsters by ATK+DEF, 1 Raigeki/Dark Hole, 1 field, 1 equip.")]
    public List<StarterGroup> starterGroups = new List<StarterGroup>();

    private static CardDatabase _instance;
    private static bool _searched;
    private Dictionary<long, int> fusionMap;
    private int indexedCards = -1;
    private Dictionary<int, CardData> byFmId;
    private Dictionary<string, CardData> byName;

    public static CardDatabase Instance
    {
        get
        {
            if (_instance == null && !_searched)
            {
                _searched = true;
                _instance = Resources.Load<CardDatabase>("CardDatabase");
            }
            return _instance;
        }
    }

    // ── Lookups ───────────────────────────────────────────────────

    public static string Normalize(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new System.Text.StringBuilder();
        foreach (char ch in s.ToLowerInvariant())
            if (char.IsLetterOrDigit(ch)) sb.Append(ch);
        return sb.ToString();
    }

    private void BuildIndexes()
    {
        int pairs = Mathf.Min(fusionA.Length, Mathf.Min(fusionB.Length, fusionResult.Length));
        if (byFmId != null && fusionMap != null && (fusionMap.Count > 0) == (pairs > 0) && indexedCards == cards.Count) return;
        indexedCards = cards.Count;
        byFmId = new Dictionary<int, CardData>();
        byName = new Dictionary<string, CardData>();
        foreach (var c in cards)
        {
            if (c == null) continue;
            if (c.fmId > 0 && !byFmId.ContainsKey(c.fmId)) byFmId[c.fmId] = c;
            string k = Normalize(c.CleanName);
            if (!byName.ContainsKey(k)) byName[k] = c;
        }
        fusionMap = new Dictionary<long, int>();
        int n = Mathf.Min(fusionA.Length, Mathf.Min(fusionB.Length, fusionResult.Length));
        for (int i = 0; i < n; i++) fusionMap[Key(fusionA[i], fusionB[i])] = fusionResult[i];
    }

    private static long Key(int a, int b)
    {
        int lo = Mathf.Min(a, b), hi = Mathf.Max(a, b);
        return ((long)lo << 20) | (uint)hi;
    }

    public CardData FindByFmId(int id)
    {
        BuildIndexes();
        CardData c;
        return byFmId.TryGetValue(id, out c) ? c : null;
    }

    public CardData FindByName(string cardName)
    {
        BuildIndexes();
        CardData c;
        return byName.TryGetValue(Normalize(cardName), out c) ? c : null;
    }

    /// Forbidden Memories fusion table lookup.
    public CardData FmFusion(CardData a, CardData b)
    {
        if (a == null || b == null) return null;
        BuildIndexes();
        int ia = FmIdOf(a), ib = FmIdOf(b);
        if (ia <= 0 || ib <= 0) return null;
        int r;
        return fusionMap.TryGetValue(Key(ia, ib), out r) ? FindByFmId(r) : null;
    }

    /// FM number of a card; cards made outside the importer (fmId 0) are matched by name.
    public int FmIdOf(CardData c)
    {
        if (c == null) return 0;
        if (c.fmId > 0) return c.fmId;
        CardData same = FindByName(c.CleanName);
        return same != null ? same.fmId : 0;
    }

    public List<DuelistData> DuelistsInOrder()
    {
        var list = duelists.FindAll(d => d != null);
        list.Sort((x, y) => x.order.CompareTo(y.order));
        return list;
    }

    // ── Decks ─────────────────────────────────────────────────────

    public List<CardData> BuildStarterDeck()
    {
        if (starterGroups != null && starterGroups.Count > 0)
        {
            var deck = new List<CardData>();
            // The original groups add up to 40 cards; the extra cards for a 50-card deck come from
            // the first two (biggest, weakest) groups, so the deck keeps the same feel.
            int total = 0;
            foreach (var g in starterGroups) total += g.draws;
            int extra = Mathf.Max(0, StandardDeckSize - total);
            for (int gi = 0; gi < starterGroups.Count; gi++)
            {
                var g = starterGroups[gi];
                int draws = g.draws;
                if (gi == 0) draws += extra - extra / 2;
                else if (gi == 1) draws += extra / 2;
                int guard = 0;
                int target = deck.Count + draws;
                while (deck.Count < target && guard++ < 2000)
                {
                    CardData c = PoolEntry.Pick(g.pool);
                    if (c == null) break;
                    if (deck.FindAll(x => x == c).Count >= 3) continue;   // retry a 4th copy, like the game
                    deck.Add(c);
                }
            }
            if (deck.Count == StandardDeckSize) return deck;
            if (deck.Count > 0) return FillDeck(deck, StandardDeckSize, starterMaxAtk, cards);
        }
        if (starterPool != null && starterPool.Count > 0)
            return PoolEntry.Sample(starterPool, StandardDeckSize, 3);
        return FillDeck(null, StandardDeckSize, starterMaxAtk, cards);
    }

    /// Returns a copy of `deck` topped up with random cards until it has `size` cards.
    public static List<CardData> FillDeck(List<CardData> deck, int size, int maxAtk,
                                          List<CardData> pool = null)
    {
        var result = new List<CardData>();
        if (deck != null) result.AddRange(deck.FindAll(c => c != null));

        if (pool == null || pool.Count == 0)
            pool = Instance != null ? Instance.cards : new List<CardData>(result);

        var candidates = pool.FindAll(c => c != null &&
            (!c.IsMonster || c.atk <= maxAtk) && !c.IsRitual &&
            !(c.fmId >= 17 && c.fmId <= 21) &&                       // no Exodia pieces as filler
            c.spellEffect != SpellEffect.DestroyAllEnemyMonsters &&
            c.spellEffect != SpellEffect.DestroyAllMonsters);
        if (candidates.Count == 0) candidates = pool.FindAll(c => c != null);
        if (candidates.Count == 0) return result;

        int guard = 0;
        while (result.Count < size && guard++ < 5000)
        {
            CardData pick = candidates[Random.Range(0, candidates.Count)];
            if (result.FindAll(c => c == pick).Count >= 3 && guard < 4000) continue;
            result.Add(pick);
        }
        return result;
    }
}

[System.Serializable]
public class StarterGroup
{
    public int draws;
    public List<PoolEntry> pool = new List<PoolEntry>();
}
