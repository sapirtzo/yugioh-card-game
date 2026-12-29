using System;
using System.Collections.Generic;
using UnityEngine;

/// Story-mode progress, Forbidden Memories style.
///  * Progress lives in flags and counters (like the original's flag array).
///  * It is only written to disk when you SAVE at a card shop. Losing a story duel is
///    GAME OVER and you continue from that save (the one scripted loss excepted).
///  * The live copy survives scene loads (it's static) so the story can resume after a duel.
public static class CampaignState
{
    const string SaveKey = "YuGiOhFM.Campaign.v1";

    [Serializable]
    class Data
    {
        public List<string> flags = new List<string>();
        public List<string> intKeys = new List<string>();
        public List<int> intValues = new List<int>();
        public string area = "";
        public string location = "";
    }

    static Data live = new Data();
    static bool loaded;

    // ── After-duel hand-off ───────────────────────────────────────
    public static bool DuelPending;
    public static int PendingDuelistId;
    public static string WinScene, LoseScene;
    public static bool LastDuelWon;
    public static bool ReturningFromDuel;
    /// The menu should open the campaign screen straight away (coming back from a duel).
    public static bool OpenOnMenuLoad;

    // ── Flags / counters ──────────────────────────────────────────
    public static bool Has(string f) { EnsureLoaded(); return live.flags.Contains(f); }
    public static void Set(string f) { EnsureLoaded(); if (!live.flags.Contains(f)) { live.flags.Add(f); Persist(); } }
    public static void Clear(string f) { EnsureLoaded(); if (live.flags.Remove(f)) Persist(); }

    public static int Get(string k)
    {
        EnsureLoaded();
        int i = live.intKeys.IndexOf(k);
        return i >= 0 ? live.intValues[i] : 0;
    }

    public static void SetInt(string k, int v)
    {
        EnsureLoaded();
        int i = live.intKeys.IndexOf(k);
        if (i >= 0) live.intValues[i] = v; else { live.intKeys.Add(k); live.intValues.Add(v); }
        Persist();
    }

    public static string Area { get { EnsureLoaded(); return live.area; } set { EnsureLoaded(); live.area = value ?? ""; Persist(); } }
    public static string Location { get { EnsureLoaded(); return live.location; } set { EnsureLoaded(); live.location = value ?? ""; Persist(); } }

    /// Progress is saved automatically on every step of the story (and kept when the game closes).
    public static void Persist()
    {
        if (!loaded) return;
        PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(live));
        PlayerPrefs.Save();
    }

    public static bool ShrinesOpen() => Has("ruinsOpened");

    /// Beaten in THIS story run (wins from Free Duel or an earlier story don't count).
    public static bool BeatInStory(int fmId) => Has("beat_" + fmId);
    public static void MarkBeaten(int fmId) => Set("beat_" + fmId);

    public static bool Started { get { EnsureLoaded(); return !string.IsNullOrEmpty(live.area); } }
    public static bool HasSave => PlayerPrefs.HasKey(SaveKey);

    // ── Save / load (card shops only) ─────────────────────────────
    public static void SaveCheckpoint()
    {
        EnsureLoaded();
        PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(live));
        PlayerPrefs.Save();
        WorldManager.Instance?.SaveProgress();
    }

    /// Back to the last save (game over / continuing from the title).
    public static void LoadCheckpoint()
    {
        live = new Data();
        if (PlayerPrefs.HasKey(SaveKey))
        {
            try { live = JsonUtility.FromJson<Data>(PlayerPrefs.GetString(SaveKey)) ?? new Data(); }
            catch { live = new Data(); }
        }
        loaded = true;
        DuelPending = false;
    }

    public static void NewStory()
    {
        live = new Data();
        loaded = true;
        DuelPending = false;
        PlayerPrefs.DeleteKey(SaveKey);
    }

    static void EnsureLoaded()
    {
        if (loaded) return;
        LoadCheckpoint();
    }
}
