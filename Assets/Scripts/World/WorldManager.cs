using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// Persistent game state: card collection (trunk), active deck, starchips and
/// which duelists you have beaten. Survives scene loads and is saved to disk.
public class WorldManager : MonoBehaviour
{
    public static WorldManager Instance;

    [Header("All duelists in the game (FM duelists are added automatically)")]
    public List<DuelistData> allDuelists = new List<DuelistData>();

    [Header("All cards in the game (the card database is added automatically)")]
    public List<CardData> allCards = new List<CardData>();

    [Header("Only used if there is no card database")]
    public List<CardData> starterDeck = new List<CardData>();

    [Header("Scenes")]
    public string battleScene = "BattleScene";

    // ── Runtime state ─────────────────────────────────────────────
    public int starChips = 0;
    public int wins, losses;
    private readonly Dictionary<string, Vector2Int> records = new Dictionary<string, Vector2Int>();

    public Vector2Int RecordFor(DuelistData d)
    {
        Vector2Int r;
        return d != null && records.TryGetValue(d.DisplayName, out r) ? r : Vector2Int.zero;
    }
    public List<CardData> collection = new List<CardData>();
    public List<CardData> activeDeck = new List<CardData>();

    public static DuelistData PendingDuelist;
    private bool initialised;

    public static WorldManager EnsureExists()
    {
        if (Instance != null) return Instance;
        var go = new GameObject("WorldManager");
        return go.AddComponent<WorldManager>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        Init();
    }

    void OnApplicationQuit()
    {
        SaveProgress();
        CampaignState.Persist();
    }

    void OnDestroy()
    {
    }

    private void Init()
    {
        if (initialised) return;
        initialised = true;

        CardDatabase db = CardDatabase.Instance;
        if (db != null)
        {
            foreach (var c in db.cards) if (c != null && !allCards.Contains(c)) allCards.Add(c);
            foreach (var d in db.duelists) if (d != null && !allDuelists.Contains(d)) allDuelists.Add(d);
        }

        LoadProgress();

        if (collection.Count == 0) GiveStarterDeck();

        EnsureFullDeck();
    }

    /// Tops the active deck up to 50 cards (new cards also go into your collection).
    /// Called on start-up, after a new game and before every duel, so an old 40-card
    /// deck can never block you from playing.
    public void EnsureFullDeck()
    {
        int size = CardDatabase.StandardDeckSize;
        activeDeck.RemoveAll(c => c == null);
        if (activeDeck.Count >= size) return;
        CardDatabase db = CardDatabase.Instance;
        int maxAtk = db != null ? db.starterMaxAtk : 1400;
        List<CardData> full = CardDatabase.FillDeck(activeDeck, size, maxAtk, allCards);
        for (int i = activeDeck.Count; i < full.Count; i++) collection.Add(full[i]);
        activeDeck = full;
        SaveProgress();
    }

    private void GiveStarterDeck()
    {
        CardDatabase db = CardDatabase.Instance;
        List<CardData> starter = db != null && db.starterPool.Count > 0
            ? db.BuildStarterDeck()
            : CardDatabase.FillDeck(starterDeck, CardDatabase.StandardDeckSize, 1400, allCards);
        collection = new List<CardData>(starter);
        activeDeck = new List<CardData>(starter);
        SaveProgress();
        EnsureFullDeck();
    }

    /// Wipes the save and starts over with a new random starter deck.
    public void NewGame()
    {
        SaveSystem.Delete();
        starChips = 0; wins = 0; losses = 0; records.Clear();
        foreach (var d in allDuelists) if (d != null) d.isDefeated = false;
        collection.Clear(); activeDeck.Clear();
        CampaignState.NewStory();
        GiveStarterDeck();
    }

    // ── Progress helpers ──────────────────────────────────────────

    public bool IsUnlocked(DuelistData d)
    {
        if (d == null) return false;
        // Forbidden Memories: a duelist joins Free Duel once you beat them (in the story or before);
        // Duel Master K is always there.
        return d.isDefeated || d.alwaysUnlocked;
    }

    public int CountInCollection(CardData c) => collection.FindAll(x => x == c).Count;

    public void RegisterWin(DuelistData duelist, CardData reward, int chips)
    {
        wins++;
        if (duelist != null)
        {
            duelist.isDefeated = true;
            Vector2Int r = RecordFor(duelist); r.x = Mathf.Min(999, r.x + 1); records[duelist.DisplayName] = r;
        }
        starChips = Mathf.Min(999999, starChips + chips);
        if (reward != null) collection.Add(reward);
        SaveProgress();
    }

    public void RegisterLoss(DuelistData duelist = null)
    {
        losses++;
        if (duelist != null) { Vector2Int r = RecordFor(duelist); r.y = Mathf.Min(999, r.y + 1); records[duelist.DisplayName] = r; }
        SaveProgress();
    }


    // ── Save / Load ───────────────────────────────────────────────

    private static string Key(CardData c) => c.fmId > 0 ? "#" + c.fmId : c.CleanName;

    public void SaveProgress()
    {
        SaveData data = new SaveData();
        data.starChips = starChips;
        data.wins = wins;
        data.losses = losses;

        foreach (var d in allDuelists)
            if (d != null && d.isDefeated && !data.defeatedDuelists.Contains(d.DisplayName))
                data.defeatedDuelists.Add(d.DisplayName);

        foreach (var kv in records) data.duelRecords.Add($"{kv.Key}|{kv.Value.x}|{kv.Value.y}");
        foreach (var c in collection) if (c != null) data.cardCollection.Add(Key(c));
        foreach (var c in activeDeck) if (c != null) data.activeDeck.Add(Key(c));

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            data.playerPosition.x = player.transform.position.x;
            data.playerPosition.y = player.transform.position.y;
            data.hasPosition = true;
        }
        else
        {
            SaveData old = SaveSystem.Load();
            data.playerPosition = old.playerPosition;
            data.hasPosition = old.hasPosition;
        }

        SaveSystem.Save(data);
    }

    public void LoadProgress()
    {
        SaveData data = SaveSystem.Load();
        starChips = data.starChips;
        wins = data.wins;
        losses = data.losses;

        foreach (var d in allDuelists) if (d != null) d.isDefeated = false;
        foreach (var name in data.defeatedDuelists)
            foreach (var d in allDuelists)
                if (d != null && d.DisplayName == name) d.isDefeated = true;

        records.Clear();
        if (data.duelRecords != null)
            foreach (var rec in data.duelRecords)
            {
                var parts = rec.Split('|');
                int w, l;
                if (parts.Length == 3 && int.TryParse(parts[1], out w) && int.TryParse(parts[2], out l))
                    records[parts[0]] = new Vector2Int(w, l);
            }

        collection.Clear();
        foreach (var key in data.cardCollection)
        {
            CardData found = FindCard(key);
            if (found != null) collection.Add(found);
        }

        activeDeck.Clear();
        if (data.activeDeck != null)
            foreach (var key in data.activeDeck)
            {
                CardData found = FindCard(key);
                if (found != null) activeDeck.Add(found);
            }
    }

    public CardData FindCard(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        CardDatabase db = CardDatabase.Instance;
        int id;
        if (key.StartsWith("#") && int.TryParse(key.Substring(1), out id))
        {
            if (db != null) return db.FindByFmId(id);
            return allCards.Find(c => c != null && c.fmId == id);
        }
        if (db != null)
        {
            CardData c = db.FindByName(key);
            if (c != null) return c;
        }
        string n = CardDatabase.Normalize(key);
        return allCards.Find(c => c != null && CardDatabase.Normalize(c.CleanName) == n);
    }

    public void RestorePlayerPosition(GameObject player)
    {
        SaveData data = SaveSystem.Load();
        if (!data.hasPosition) return;
        player.transform.position = new Vector3(data.playerPosition.x, data.playerPosition.y, player.transform.position.z);
    }
}
