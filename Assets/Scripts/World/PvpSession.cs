using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// "Duel a Friend": the state and message protocol of an online duel.
/// The actual connection (Unity Relay + Netcode) lives in PvpNet; this class only deals in
/// small JSON messages, so the duel logic doesn't depend on the networking packages.
///
/// How a duel stays in sync: both computers run the same duel engine with the same two
/// decks and the same shuffle seed. Only the player whose turn it is acts; every action
/// ("play these hand cards here", "attack that monster", "end turn") is sent to the other
/// computer, which replays it on its copy of the board. A checksum at each end of turn
/// verifies both boards are identical.
public static class PvpSession
{
    [Serializable]
    public class Msg
    {
        public string t;          // hello, deck, start, play, pos, atk, act, end, bye
        public string name;
        public int[] deck;
        public int seed;
        public int[] hand;        // play: hand indices (in order)
        public int zk;            // zone kind: 0 none, 1 monster, 2 spell & trap
        public int zi;            // zone index
        public int pos;           // 0 attack, 1 defense
        public bool fd;           // face-down / set
        public int a = -1, d = -1;// attack: attacker zone, defender zone (-1 = direct)
        public int s = -1, e = -1;// activate: spell zone, equip target zone
        public string hash;
        public int[] trib;        // play: sacrificed monster zones
    }

    public interface ITransport
    {
        void Send(string json);
        void Shutdown();
    }

    public static ITransport Transport;
    public static bool Active => Transport != null;
    public static bool Connected;
    public static bool IsHost;
    public static string JoinCode = "";
    public static string LocalName = "You", RemoteName = "Friend";
    public static List<int> LocalDeck = new List<int>(), RemoteDeck = new List<int>();
    public static bool LocalReady, RemoteReady, DuelStarted;
    public static int Seed;

    /// Duel actions from the other player, applied by the BattleManager during their turn.
    public static readonly Queue<Msg> DuelQueue = new Queue<Msg>();

    public static event Action<string> OnStatus;
    public static event Action OnConnectedEvent, OnDisconnectedEvent, OnRemoteReady;

    // ── Connection lifecycle (called by PvpNet) ──────────────────

    public static void Begin(ITransport t, bool host)
    {
        Transport = t;
        IsHost = host;
        Connected = false;
        LocalReady = RemoteReady = DuelStarted = false;
        RemoteDeck.Clear();
        DuelQueue.Clear();
        RemoteName = "Friend";
        LocalName = SafeName(Environment.UserName);
    }

    public static void Status(string s) => OnStatus?.Invoke(s);

    public static void NotifyConnected()
    {
        Connected = true;
        Send(new Msg { t = "hello", name = LocalName });
        OnConnectedEvent?.Invoke();
    }

    public static void NotifyDisconnected()
    {
        bool was = Connected;
        Connected = false;
        if (was) OnDisconnectedEvent?.Invoke();
    }

    public static void Shutdown()
    {
        var t = Transport;
        Transport = null;
        Connected = false;
        DuelStarted = false;
        DuelQueue.Clear();
        if (t != null) { try { t.Shutdown(); } catch (Exception ex) { Debug.LogWarning(ex); } }
    }

    // ── Messages ─────────────────────────────────────────────────

    public static void Send(Msg m)
    {
        if (Transport == null) return;
        Transport.Send(JsonUtility.ToJson(m));
    }

    /// Called by the transport for every message from the other computer (main thread).
    public static void Receive(string json)
    {
        Msg m;
        try { m = JsonUtility.FromJson<Msg>(json); }
        catch { Debug.LogWarning("[PvP] bad message: " + json); return; }
        if (m == null || string.IsNullOrEmpty(m.t)) return;

        switch (m.t)
        {
            case "hello":
                RemoteName = SafeName(m.name);
                Status($"Connected to {RemoteName}!");
                break;
            case "deck":
                RemoteDeck = new List<int>(m.deck ?? new int[0]);
                RemoteReady = true;
                OnRemoteReady?.Invoke();
                TryStart();
                break;
            case "start":
                Seed = m.seed;
                StartDuel();
                break;
            case "bye":
                NotifyDisconnected();
                break;
            default:
                DuelQueue.Enqueue(m);
                break;
        }
    }

    public static void SetLocalDeck(List<CardData> deck)
    {
        LocalDeck = new List<int>();
        foreach (var c in deck) if (c != null) LocalDeck.Add(c.fmId);
        LocalReady = true;
        Send(new Msg { t = "deck", deck = LocalDeck.ToArray() });
        TryStart();
    }

    private static void TryStart()
    {
        if (!IsHost || !LocalReady || !RemoteReady || DuelStarted) return;
        Seed = UnityEngine.Random.Range(1, int.MaxValue);
        Send(new Msg { t = "start", seed = Seed });
        StartDuel();
    }

    private static void StartDuel()
    {
        if (DuelStarted) return;
        DuelStarted = true;
        DuelQueue.Clear();
        GameFlow.CurrentMode = GameFlow.Mode.Pvp;
        GameFlow.Opponent = null;
        WorldManager.PendingDuelist = null;
        SceneManager.LoadScene(GameFlow.BattleScene);
    }

    // ── Helpers ──────────────────────────────────────────────────

    public static List<CardData> ToCards(List<int> ids)
    {
        var list = new List<CardData>();
        CardDatabase db = CardDatabase.Instance;
        if (db == null) return list;
        foreach (int id in ids) { CardData c = db.FindByFmId(id); if (c != null) list.Add(c); }
        return list;
    }

    private static string SafeName(string n)
    {
        if (string.IsNullOrEmpty(n)) return "Friend";
        n = n.Trim();
        return n.Length > 16 ? n.Substring(0, 16) : n;
    }
}
