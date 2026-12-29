using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// Duel log, action panel (Play / Fuse / Clear / Direct Attack + fusion preview)
/// and modal choice dialogs. Lives inside the BattleBoard HUD.
public class RuntimeUI : MonoBehaviour
{
    public static RuntimeUI Instance;

    public int maxLogLines = 14;

    private TextMeshProUGUI logText;
    private readonly List<string> lines = new List<string>();
    private static readonly List<string> pending = new List<string>();

    // Action panel
    private TextMeshProUGUI infoText, previewText;
    private Button playButton, clearButton, directButton;
    private CardFace previewCard;
    public Action onPlay, onClear, onDirectAttack;

    // Prompt
    private RectTransform promptRoot;
    public bool IsPromptOpen => promptRoot != null;

    void Awake() => Instance = this;

    void Start()
    {
        BattleBoard board = BattleBoard.Instance;
        if (board != null) board.EnsureBuilt();
        if (board == null || board.LogContainer == null)
        {
            Debug.LogWarning("[RuntimeUI] BattleBoard missing - UI not built.");
            return;
        }

        logText = UISkin.Text("Log", board.LogContainer, "", UISkin.BodyFont, 17, UISkin.TextLight, TextAlignmentOptions.BottomLeft);
        UISkin.Stretch(logText.rectTransform);
        logText.overflowMode = TextOverflowModes.Truncate;
        logText.lineSpacing = 4;

        BuildActionPanel(board.ActionContainer);

        foreach (var l in pending) AddLine(l);
        pending.Clear();
    }

    // ── Log ───────────────────────────────────────────────────────

    public static void Log(string message)
    {
        Debug.Log("[Duel] " + message);
        if (Instance == null || Instance.logText == null) { pending.Add(message); return; }
        Instance.AddLine(message);
    }

    public static void SetFieldLabel(string fieldName) { /* shown by BattleBoard */ }

    private void AddLine(string message)
    {
        lines.Add("• " + message);
        while (lines.Count > maxLogLines) lines.RemoveAt(0);
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < lines.Count; i++)
        {
            float age = (lines.Count - 1 - i) / (float)maxLogLines;
            int a = Mathf.RoundToInt(Mathf.Lerp(255, 110, age));
            sb.Append($"<alpha=#{a:X2}>{lines[i]}\n");
        }
        logText.text = sb.ToString();
    }

    // ── Action panel ──────────────────────────────────────────────

    private void BuildActionPanel(RectTransform panel)
    {
        TextMeshProUGUI title = UISkin.Text("Title", panel, "ACTIONS", UISkin.TitleFont, 16, UISkin.GoldDark);
        UISkin.Place(title.rectTransform, 0, 178, 300, 22);

        infoText = UISkin.Text("Info", panel, "", UISkin.BodyFont, 20, UISkin.TextLight);
        UISkin.Place(infoText.rectTransform, 0, 138, 300, 54);
        infoText.enableAutoSizing = true; infoText.fontSizeMin = 12; infoText.fontSizeMax = 20;

        previewCard = CardFace.Create(panel, null, 108);
        ((RectTransform)previewCard.transform).anchoredPosition = new Vector2(-92, 18);
        previewText = UISkin.Text("PreviewText", panel, "", UISkin.BodyFont, 17, UISkin.TextLight, TextAlignmentOptions.TopLeft);
        UISkin.Place(previewText.rectTransform, 62, 18, 176, 150);
        previewCard.gameObject.SetActive(false);

        playButton = UISkin.Button("PLAY", panel, UISkin.ButtonStyle.Gold, () => onPlay?.Invoke(), 24);
        UISkin.Place((RectTransform)playButton.transform, -70, -120, 150, 56);
        clearButton = UISkin.Button("CLEAR", panel, UISkin.ButtonStyle.Gray, () => onClear?.Invoke(), 20);
        UISkin.Place((RectTransform)clearButton.transform, 84, -120, 130, 56);
        directButton = UISkin.Button("DIRECT ATTACK", panel, UISkin.ButtonStyle.Red, () => onDirectAttack?.Invoke(), 22);
        UISkin.Place((RectTransform)directButton.transform, 0, -168, 290, 52);

        TextMeshProUGUI help = UISkin.Text("Help", panel, "Right-click a card for details  ·  Esc clears", UISkin.BodyFont, 14, UISkin.TextDim);
        UISkin.Place(help.rectTransform, 0, -182, 300, 20);
        help.gameObject.SetActive(false);

        SetActionBar("", false, false, false);
    }

    public void SetActionBar(string info, bool showPlay, bool showClear, bool showDirect, string playText = "Play")
    {
        if (infoText == null) return;
        infoText.text = info;
        playButton.gameObject.SetActive(showPlay);
        clearButton.gameObject.SetActive(showClear);
        directButton.gameObject.SetActive(showDirect);
        UISkin.SetButtonLabel(playButton, playText.ToUpperInvariant());
    }

    /// Shows the card a selection / fusion chain will produce.
    public void SetPreview(CardData card, int atk, int def, string text)
    {
        if (previewCard == null) return;
        bool on = card != null;
        previewCard.gameObject.SetActive(on);
        previewText.text = on ? text : "";
        if (on && (previewCard.Data != card || lastAtk != atk))
        {
            previewCard.Show(card, atk, def, false, false, GuardianStar.None, true);
            lastAtk = atk;
        }
    }
    private int lastAtk = -1;

    // ── Prompt ────────────────────────────────────────────────────

    /// Show a modal choice. `onChoose` receives the index of the clicked option.
    public void ShowPrompt(string title, string body, IList<string> options, Action<int> onChoose)
        => ShowPrompt(title, body, options, onChoose, null);

    public void ShowPrompt(string title, string body, IList<string> options, Action<int> onChoose, CardData card)
    {
        BattleBoard board = BattleBoard.Instance;
        if (board == null) { onChoose?.Invoke(0); return; }
        ClosePrompt();

        promptRoot = UISkin.Rect("Prompt", board.ModalLayer);
        UISkin.Stretch(promptRoot);
        Image dim = UISkin.Image("Dim", promptRoot, UISkin.White, new Color(0, 0, 0, 0.55f), true);
        UISkin.Stretch(dim.rectTransform);

        bool hasCard = card != null;
        float w = hasCard ? 760 : 520;
        float h = Mathf.Max(hasCard ? 440 : 0, 170 + options.Count * 62 + (string.IsNullOrEmpty(body) ? 0 : 80));
        Image box = UISkin.Panel9("Box", promptRoot, UISkin.Panel);
        UISkin.Place(box.rectTransform, 0, 0, w, h);

        float colX = hasCard ? 120 : 0;
        float colW = hasCard ? 440 : 470;
        if (hasCard)
        {
            CardFace cf = CardFace.Create(box.transform, card, 240);
            ((RectTransform)cf.transform).anchoredPosition = new Vector2(-235, 0);
        }

        TextMeshProUGUI t = UISkin.Text("Title", box.transform, title, UISkin.TitleFont, 30, UISkin.Gold);
        UISkin.Place(t.rectTransform, colX, h / 2 - 46, colW, 46);
        t.enableAutoSizing = true; t.fontSizeMin = 16; t.fontSizeMax = 30;

        float y = h / 2 - 90;
        if (!string.IsNullOrEmpty(body))
        {
            TextMeshProUGUI b = UISkin.Text("Body", box.transform, body, UISkin.BodyFont, 19, UISkin.TextLight);
            UISkin.Place(b.rectTransform, colX, y - 30, colW, 80);
            b.enableAutoSizing = true; b.fontSizeMin = 12; b.fontSizeMax = 19;
            y -= 90;
        }

        for (int i = 0; i < options.Count; i++)
        {
            int idx = i;
            string label = options[i];
            bool cancel = label == "Cancel" || label == "Close";
            Button btn = UISkin.Button(label, box.transform, cancel ? UISkin.ButtonStyle.Gray : UISkin.ButtonStyle.Blue, () =>
            {
                ClosePrompt();
                onChoose?.Invoke(idx);
            }, 20);
            UISkin.Place((RectTransform)btn.transform, colX, y - 26, colW - 40, 52);
            y -= 62;
        }
    }

    public void ClosePrompt()
    {
        if (promptRoot != null) Destroy(promptRoot.gameObject);
        promptRoot = null;
    }
}
