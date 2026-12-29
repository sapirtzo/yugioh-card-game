using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "NewDuelist", menuName = "YuGiOh/Duelist")]
public class DuelistData : ScriptableObject
{
    [Header("Identity")]
    public string duelistName;
    public Sprite portrait;
    [Tooltip("Forbidden Memories duelist number (1-39). 0 = custom.")]
    public int fmId;
    [Tooltip("Free Duel order / unlock order.")]
    public int order;
    [Tooltip("1 = beginner, 2 = normal, 3 = expert AI")]
    [Range(1, 3)] public int aiLevel = 2;
    public Color themeColor = new Color(0.55f, 0.4f, 0.8f);

    [Header("Forbidden Memories AI (from the game's opponent table)")]
    [Tooltip("Hand window: the AI may use its 5 cards plus the next (window-5) cards of its deck.")]
    public int aiWindow = 5;
    [Tooltip("Sees your face-down cards (Heishin, Pegasus and the final bosses).")]
    public bool aiSeesHidden;
    public int aiLpThreshold = 2000;
    [Range(1, 3)] public int aiDepthA = 2;
    [Range(1, 3)] public int aiDepthB = 2;
    [Tooltip("% chance to use Harpie's Feather Duster / hold burn & heal cards")]
    public int aiDusterChance = 50;
    [Tooltip("% chance to attack a face-down monster it can't see")]
    public int aiBlindAttackChance = 50;
    [Tooltip("Strategy A/B/C percentages when its board is strong")]
    public int[] aiStrongDist = { 40, 30, 30 };
    [Tooltip("Strategy A/B/C percentages when its weakest monster is weaker than yours")]
    public int[] aiWeakDist = { 30, 30, 40 };
    [Tooltip("Field card the duel starts on (Umi for Ocean Mage...). Empty = normal field.")]
    public CardData homeTerrain;
    [Tooltip("Plays its field card again whenever you change the terrain (low mages, Neku).")]
    public bool aiRestoresTerrain;
    [Tooltip("Duel Master K: plays with a copy of YOUR deck.")]
    public bool copiesPlayerDeck;
    public bool alwaysUnlocked;

    [Header("Deck")]
    [Tooltip("Fixed deck list (used when the deck pool is empty).")]
    public List<CardData> deck = new List<CardData>();
    [Tooltip("Forbidden Memories deck pool: each duel a 40-card deck is drawn from it (weights out of 2048).")]
    public List<PoolEntry> deckPool = new List<PoolEntry>();

    [Header("Dialogue")]
    [TextArea(2, 4)] public string greetingLine;
    [TextArea(2, 4)] public string defeatLine;    // what they say when you win
    [TextArea(2, 4)] public string victoryLine;   // what they say when they win

    [Header("Rewards")]
    public List<CardData> rewardPool = new List<CardData>();
    public int starChipReward = 1;
    [Tooltip("Drops for S/A-POW ranks")] public List<PoolEntry> dropSAPow = new List<PoolEntry>();
    [Tooltip("Drops for B/C/D ranks")] public List<PoolEntry> dropBCD = new List<PoolEntry>();
    [Tooltip("Drops for S/A-TEC ranks")] public List<PoolEntry> dropSATec = new List<PoolEntry>();

    [Header("Progression")]
    public bool isDefeated;

    // ── Helpers ───────────────────────────────────────────────────

    public string DisplayName => string.IsNullOrEmpty(duelistName) ? name : duelistName;

    /// Builds a 40-card deck the way Forbidden Memories does: cards are drawn
    /// from the weighted pool, max 3 copies of each card.
    public List<CardData> BuildDeck(int size = CardDatabase.StandardDeckSize)
    {
        if (copiesPlayerDeck && WorldManager.Instance != null && WorldManager.Instance.activeDeck.Count >= size)
            return new List<CardData>(WorldManager.Instance.activeDeck);
        if (deckPool != null && deckPool.Count > 0)
            return PoolEntry.Sample(deckPool, size, 3);
        return CardDatabase.FillDeck(deck, size, 2000);
    }

    public CardData RollDrop(string rank)
    {
        List<PoolEntry> pool;
        if (rank == "S-POW" || rank == "A-POW") pool = dropSAPow;
        else if (rank == "S-TEC" || rank == "A-TEC") pool = dropSATec;
        else pool = dropBCD;

        if (pool != null && pool.Count > 0) return PoolEntry.Pick(pool);
        if (rewardPool != null && rewardPool.Count > 0) return rewardPool[UnityEngine.Random.Range(0, rewardPool.Count)];
        return null;
    }
}

[Serializable]
public class PoolEntry
{
    public CardData card;
    public int weight;

    public PoolEntry() { }
    public PoolEntry(CardData c, int w) { card = c; weight = w; }

    public static CardData Pick(List<PoolEntry> pool)
    {
        int total = 0;
        foreach (var e in pool) if (e != null && e.card != null) total += Mathf.Max(0, e.weight);
        if (total <= 0) return null;
        int r = UnityEngine.Random.Range(0, total);
        foreach (var e in pool)
        {
            if (e == null || e.card == null) continue;
            r -= Mathf.Max(0, e.weight);
            if (r < 0) return e.card;
        }
        return null;
    }

    public static List<CardData> Sample(List<PoolEntry> pool, int size, int maxCopies)
    {
        var result = new List<CardData>();
        var counts = new Dictionary<CardData, int>();
        int guard = 0;
        while (result.Count < size && guard++ < 20000)
        {
            CardData c = Pick(pool);
            if (c == null) break;
            int n;
            counts.TryGetValue(c, out n);
            if (n >= maxCopies && guard < 15000) continue;
            counts[c] = n + 1;
            result.Add(c);
        }
        return result;
    }
}
