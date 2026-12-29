using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// Main-menu screen for "Duel a Friend": host a room (get a code) or join with a code,
/// then both players build a 50-card deck from every card in the game and the duel starts.
public class PvpScreen : MonoBehaviour
{
    private RectTransform root, waitPanel;
    private TextMeshProUGUI status, codeText, waitText;
    private Button hostBtn, joinBtn, copyBtn;
    private string typed = "";
    private bool typing;
    private Action back;
    private DeckEditor editor;
    private float caret;

    public bool IsOpen => root != null && root.gameObject.activeSelf;

    public void Build(Transform canvas, DeckEditor deckEditor, Action onBack)
    {
        editor = deckEditor;
        back = onBack;
        root = UISkin.Rect("DuelAFriend", canvas);
        UISkin.Stretch(root);

        TextMeshProUGUI title = UISkin.Text("Title", root, "DUEL A FRIEND", UISkin.TitleFont, 60, UISkin.Gold);
        UISkin.Place(title.rectTransform, 0, 430, 1400, 80);
        TextMeshProUGUI sub = UISkin.Text("Sub", root, "Play online against a friend on another computer - anywhere in the world.",
                                          UISkin.BodyFont, 22, UISkin.TextDim);
        UISkin.Place(sub.rectTransform, 0, 370, 1400, 34);

        // Host
        Image hp = UISkin.Panel9("HostPanel", root, UISkin.Panel);
        UISkin.Place(hp.rectTransform, -330, 90, 560, 400);
        TextMeshProUGUI ht = UISkin.Text("H", hp.transform, "HOST A DUEL", UISkin.TitleFont, 30, UISkin.Gold);
        UISkin.Place(ht.rectTransform, 0, 150, 520, 40);
        TextMeshProUGUI hd = UISkin.Text("HD", hp.transform, "Create a room and send the code\nto your friend.", UISkin.BodyFont, 20, UISkin.TextLight);
        UISkin.Place(hd.rectTransform, 0, 90, 520, 60);
        hostBtn = UISkin.Button("CREATE ROOM", hp.transform, UISkin.ButtonStyle.Gold, OnHost, 24);
        UISkin.Place((RectTransform)hostBtn.transform, 0, 10, 320, 64);
        codeText = UISkin.Text("Code", hp.transform, "", UISkin.TitleFont, 54, Color.white);
        UISkin.Place(codeText.rectTransform, 0, -80, 520, 70);
        codeText.characterSpacing = 18;
        copyBtn = UISkin.Button("COPY CODE", hp.transform, UISkin.ButtonStyle.Blue, () =>
        {
            GUIUtility.systemCopyBuffer = PvpSession.JoinCode;
            SetStatus("Code copied - paste it to your friend (WhatsApp, Discord...).");
        }, 18);
        UISkin.Place((RectTransform)copyBtn.transform, 0, -150, 220, 46);
        copyBtn.gameObject.SetActive(false);

        // Join
        Image jp = UISkin.Panel9("JoinPanel", root, UISkin.Panel);
        UISkin.Place(jp.rectTransform, 330, 90, 560, 400);
        TextMeshProUGUI jt = UISkin.Text("J", jp.transform, "JOIN A DUEL", UISkin.TitleFont, 30, UISkin.Gold);
        UISkin.Place(jt.rectTransform, 0, 150, 520, 40);
        TextMeshProUGUI jd = UISkin.Text("JD", jp.transform, "Type the room code your friend\nsent you (Ctrl+V to paste).", UISkin.BodyFont, 20, UISkin.TextLight);
        UISkin.Place(jd.rectTransform, 0, 90, 520, 60);
        Image box = UISkin.Panel9("CodeBox", jp.transform, UISkin.PanelDark);
        UISkin.Place(box.rectTransform, 0, 0, 380, 80);
        box.raycastTarget = true;
        box.gameObject.AddComponent<PointerRelay>().onLeftClick = () => typing = true;
        TextMeshProUGUI entry = UISkin.Text("Entry", box.transform, "", UISkin.TitleFont, 44, Color.white);
        UISkin.Stretch(entry.rectTransform);
        entry.characterSpacing = 16;
        entryText = entry;
        joinBtn = UISkin.Button("JOIN", jp.transform, UISkin.ButtonStyle.Gold, OnJoin, 24);
        UISkin.Place((RectTransform)joinBtn.transform, 0, -100, 260, 64);

        status = UISkin.Text("Status", root, "", UISkin.BodyFont, 24, UISkin.TextLight);
        UISkin.Place(status.rectTransform, 0, -250, 1400, 120);

        Button b = UISkin.Button("BACK", root, UISkin.ButtonStyle.Gray, Leave, 22);
        UISkin.Place((RectTransform)b.transform, 0, -420, 240, 56);

        // "waiting for your friend's deck" overlay
        waitPanel = UISkin.Rect("Wait", canvas);
        UISkin.Stretch(waitPanel);
        Image dim = UISkin.Image("Dim", waitPanel, UISkin.White, new Color(0, 0, 0, 0.75f), true);
        UISkin.Stretch(dim.rectTransform);
        waitText = UISkin.Text("Text", waitPanel, "", UISkin.TitleFont, 38, UISkin.Gold);
        UISkin.Place(waitText.rectTransform, 0, 40, 1400, 160);
        Button cancel = UISkin.Button("LEAVE", waitPanel, UISkin.ButtonStyle.Gray, Leave, 20);
        UISkin.Place((RectTransform)cancel.transform, 0, -120, 220, 54);
        waitPanel.gameObject.SetActive(false);

        root.gameObject.SetActive(false);

        PvpSession.OnStatus += SetStatus;
        PvpSession.OnConnectedEvent += OnConnected;
        PvpSession.OnDisconnectedEvent += OnDisconnected;
        PvpSession.OnRemoteReady += RefreshWait;
    }

    private TextMeshProUGUI entryText;

    void OnDestroy()
    {
        PvpSession.OnStatus -= SetStatus;
        PvpSession.OnConnectedEvent -= OnConnected;
        PvpSession.OnDisconnectedEvent -= OnDisconnected;
        PvpSession.OnRemoteReady -= RefreshWait;
    }

    public void Open()
    {
        root.gameObject.SetActive(true);
        waitPanel.gameObject.SetActive(false);
        typed = "";
        typing = true;
        codeText.text = "";
        copyBtn.gameObject.SetActive(false);
        hostBtn.interactable = joinBtn.interactable = true;
        SetStatus(PvpNet.Available ? "Both players need this same version of the game."
                                   : "Online play is still being set up - open the project in Unity once so it can add the networking packages.");
    }

    public void Close()
    {
        if (root != null) root.gameObject.SetActive(false);
        if (waitPanel != null) waitPanel.gameObject.SetActive(false);
    }

    void Update()
    {
        if (root == null) return;
        if (root.gameObject.activeSelf && typing)
        {
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (ctrl && Input.GetKeyDown(KeyCode.V)) typed = Clean(GUIUtility.systemCopyBuffer);
            else
            {
                foreach (char ch in Input.inputString)
                {
                    if (ch == '\b') { if (typed.Length > 0) typed = typed.Substring(0, typed.Length - 1); }
                    else if (ch == '\n' || ch == '\r') OnJoin();
                    else if (char.IsLetterOrDigit(ch) && typed.Length < 12) typed += char.ToUpperInvariant(ch);
                }
            }
            caret += Time.deltaTime;
            entryText.text = typed + ((int)(caret * 2) % 2 == 0 ? "<color=#F2CC73>_</color>" : " ");
            if (Input.GetKeyDown(KeyCode.Escape)) Leave();
        }
        if (PvpSession.Active && !string.IsNullOrEmpty(PvpSession.JoinCode) && PvpSession.IsHost && codeText.text != PvpSession.JoinCode)
        {
            codeText.text = PvpSession.JoinCode;
            copyBtn.gameObject.SetActive(true);
        }
    }

    private static string Clean(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new System.Text.StringBuilder();
        foreach (char ch in s) if (char.IsLetterOrDigit(ch)) sb.Append(char.ToUpperInvariant(ch));
        string r = sb.ToString();
        return r.Length > 12 ? r.Substring(0, 12) : r;
    }

    private void OnHost()
    {
        if (PvpSession.Active) return;
        hostBtn.interactable = joinBtn.interactable = false;
        PvpNet.Host();
        Invoke(nameof(ReenableIfIdle), 8f);
    }

    private void OnJoin()
    {
        if (PvpSession.Active) return;
        hostBtn.interactable = joinBtn.interactable = false;
        PvpNet.Join(typed);
        Invoke(nameof(ReenableIfIdle), 8f);
    }

    private void ReenableIfIdle()
    {
        if (!PvpSession.Active) hostBtn.interactable = joinBtn.interactable = true;
    }

    private void SetStatus(string s)
    {
        if (status != null) status.text = s;
    }

    // ── After connecting: each player builds a deck from all cards ──

    private void OnConnected()
    {
        typing = false;
        root.gameObject.SetActive(false);
        WorldManager wm = WorldManager.Instance;
        List<CardData> start = wm != null ? new List<CardData>(wm.activeDeck) : new List<CardData>();
        editor.OpenFree(start, deck =>
        {
            editor.ExitFree();
            PvpSession.SetLocalDeck(deck);
            waitPanel.gameObject.SetActive(true);
            RefreshWait();
        }, Leave);
    }

    private void RefreshWait()
    {
        if (waitText == null) return;
        if (!PvpSession.LocalReady)
            waitText.text = "";
        else if (!PvpSession.RemoteReady)
            waitText.text = $"Deck ready!\n<size=70%>Waiting for {PvpSession.RemoteName} to finish their deck...</size>";
        else
            waitText.text = "Both decks are ready - the duel begins!";
    }

    private void OnDisconnected()
    {
        if (PvpSession.DuelStarted) return;          // the duel screen handles it
        editor.ExitFree();
        waitPanel.gameObject.SetActive(false);
        root.gameObject.SetActive(true);
        typing = true;
        hostBtn.interactable = joinBtn.interactable = true;
        codeText.text = "";
        copyBtn.gameObject.SetActive(false);
        PvpSession.Shutdown();
        SetStatus("Your friend left. Create or join a room to try again.");
    }

    private void Leave()
    {
        PvpNet.Leave();
        editor.ExitFree();
        Close();
        back?.Invoke();
    }
}
