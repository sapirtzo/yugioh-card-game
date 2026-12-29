using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// Story mode modelled on Yu-Gi-Oh! Forbidden Memories:
///   Egypt (the prince) -> the KaibaCorp tournament (a thousand years later) -> Egypt again,
///   the five shrines (any order), the labyrinth, the Vast Shrine and the Forbidden Ruins.
/// A location map + dialogue scenes; duels are offered as Duel / Pass, most story duels are forced.
/// You can only SAVE at a card shop. Losing a story duel is GAME OVER (continue from your save),
/// except the duel against Heishin that the story wants you to lose.
/// Dialogue is written for this remake (it follows the original's story beats).
public class CampaignScreen : MonoBehaviour
{
    // ── Duelist ids (the original's opponent ids) ─────────────────
    const int Simon = 1, Teana = 2, Jono = 3, Villager1 = 4, Villager2 = 5, Villager3 = 6, Seto = 7, Heishin = 8;
    const int Rex = 9, Weevil = 10, Mai = 11, Keith = 12, Shadi = 13, Bakura = 14, Pegasus = 15, Isis = 16, Kaiba = 17;
    const int MageSoldier = 18, Jono2 = 19, Teana2 = 20, LabyrinthMage = 31, Seto2 = 32, Sebek = 33, Neku = 34;
    const int Heishin2 = 35, Seto3 = 36, DarkNite = 37, Nitemare = 38;

    // The five shrines: key, name, gate mage, high mage, item, colour
    static readonly string[] ShrineKeys = { "sea", "forest", "mountain", "desert", "meadow" };
    static readonly string[] ShrineNames = { "Sea Shrine", "Forest Shrine", "Mountain Shrine", "Desert Shrine", "Meadow Shrine" };
    static readonly int[] GateMages = { 21, 23, 25, 27, 29 };
    static readonly int[] HighMages = { 22, 24, 26, 28, 30 };
    static readonly string[] ShrineItems = { "Millennium Necklace", "Millennium Key", "Millennium Ring", "Millennium Scales", "Millennium Eye" };
    static readonly Color[] ShrineColors =
    {
        new Color(0.10f, 0.40f, 0.75f), new Color(0.15f, 0.45f, 0.18f), new Color(0.45f, 0.40f, 0.34f),
        new Color(0.70f, 0.45f, 0.18f), new Color(0.45f, 0.65f, 0.22f)
    };

    // The KaibaCorp tournament, in order
    static readonly int[] Tournament = { Rex, Weevil, Mai, Keith, Shadi, Bakura, Pegasus, Isis, Kaiba };
    static readonly string[] TournamentItems = { "", "", "", "", "the Millennium Key and the Millennium Scales",
                                                 "the Millennium Ring", "the Millennium Eye", "the Millennium Necklace", "the Millennium Rod" };

    // ── UI ────────────────────────────────────────────────────────
    private RectTransform root, mapLayer, sceneLayer, nodesRoot, choiceBox, overlay;
    private Image bg, bgTint, portrait;
    private TextMeshProUGUI areaTitle, locTitle, statusText, dlgName, dlgText, dlgNext;
    private RectTransform dlgBox, cast;
    private Action exitToTitle;
    private Action<Action> openDeckEditor;
    private Coroutine running;
    private bool advance;
    private int choice = -1;

    public bool IsOpen => root != null && root.gameObject.activeSelf;

    // ═════════════════════════════════════════════════════════════
    //  Building the screen
    // ═════════════════════════════════════════════════════════════

    public void Build(Transform canvas, Action toTitle, Action<Action> deckEditor)
    {
        exitToTitle = toTitle;
        openDeckEditor = deckEditor;

        root = UISkin.Rect("Campaign", canvas);
        UISkin.Stretch(root);

        bg = UISkin.Image("Picture", root, UISkin.Sprite("arena"), Color.white);
        UISkin.Stretch(bg.rectTransform);
        bgTint = UISkin.Image("Tint", root, UISkin.White, new Color(0, 0, 0, 0.5f));
        UISkin.Stretch(bgTint.rectTransform);
        Image vig = UISkin.Image("Vignette", root, UISkin.Sprite("vignette"), Color.white);
        UISkin.Stretch(vig.rectTransform);

        // Header
        areaTitle = UISkin.Text("Area", root, "", UISkin.TitleFont, 22, UISkin.TextDim);
        UISkin.Place(areaTitle.rectTransform, 0, 500, 1400, 30);
        areaTitle.characterSpacing = 12;
        locTitle = UISkin.Text("Location", root, "", UISkin.TitleFont, 54, UISkin.Gold);
        UISkin.Place(locTitle.rectTransform, 0, 450, 1400, 70);
        locTitle.outlineWidth = 0.15f; locTitle.outlineColor = new Color32(30, 15, 0, 255);
        statusText = UISkin.Text("Status", root, "", UISkin.BodyFont, 19, UISkin.TextLight, TextAlignmentOptions.TopRight);
        statusText.rectTransform.anchorMin = statusText.rectTransform.anchorMax = new Vector2(1, 1);
        statusText.rectTransform.pivot = new Vector2(1, 1);
        statusText.rectTransform.anchoredPosition = new Vector2(-30, -24);
        statusText.rectTransform.sizeDelta = new Vector2(520, 200);

        // Map
        mapLayer = UISkin.Rect("Map", root);
        UISkin.Stretch(mapLayer);
        Image mapPanel = UISkin.Panel9("MapPanel", mapLayer, UISkin.PanelDark, new Color(1, 1, 1, 0.85f));
        UISkin.Place(mapPanel.rectTransform, 0, -30, 1500, 760);
        nodesRoot = UISkin.Rect("Nodes", mapPanel.transform);
        UISkin.Stretch(nodesRoot);
        TextMeshProUGUI mapHint = UISkin.Text("Hint", mapLayer, "Choose where to go.   Your progress is saved automatically.", UISkin.BodyFont, 20, UISkin.TextDim);
        UISkin.Place(mapHint.rectTransform, 0, -440, 1400, 30);
        Button quit = UISkin.Button("TITLE", mapLayer, UISkin.ButtonStyle.Gray, ConfirmQuit, 18);
        RectTransform qrt = (RectTransform)quit.transform;
        qrt.anchorMin = qrt.anchorMax = new Vector2(0, 1);
        qrt.anchoredPosition = new Vector2(110, -50); qrt.sizeDelta = new Vector2(160, 48);

        // Scene (characters + dialogue)
        sceneLayer = UISkin.Rect("Scene", root);
        UISkin.Stretch(sceneLayer);
        cast = UISkin.Rect("Cast", sceneLayer);
        UISkin.Place(cast, 0, 60, 1600, 360);

        dlgBox = (RectTransform)UISkin.Panel9("Dialogue", sceneLayer, UISkin.Panel).transform;
        UISkin.Place(dlgBox, 0, -360, 1500, 250);
        portrait = UISkin.Image("Portrait", dlgBox, UISkin.Sprite("avatar"), Color.white);
        UISkin.Place(portrait.rectTransform, -620, 0, 180, 180);
        portrait.preserveAspect = true;
        dlgName = UISkin.Text("Name", dlgBox, "", UISkin.TitleFont, 30, UISkin.Gold, TextAlignmentOptions.Left);
        UISkin.Place(dlgName.rectTransform, 110, 88, 1220, 40);
        dlgText = UISkin.Text("Text", dlgBox, "", UISkin.BodyFont, 28, UISkin.TextLight, TextAlignmentOptions.TopLeft);
        UISkin.Place(dlgText.rectTransform, 110, -20, 1220, 160);
        dlgNext = UISkin.Text("Next", dlgBox, "▼", UISkin.BodyFont, 22, UISkin.Gold);
        UISkin.Place(dlgNext.rectTransform, 690, -96, 40, 30);
        PointerRelay pr = dlgBox.gameObject.AddComponent<PointerRelay>();
        pr.onLeftClick = () => advance = true;
        Image clickCatcher = dlgBox.GetComponent<Image>();
        if (clickCatcher != null) clickCatcher.raycastTarget = true;

        choiceBox = UISkin.Rect("Choices", sceneLayer);
        UISkin.Place(choiceBox, 520, -60, 440, 360);

        overlay = UISkin.Rect("Overlay", root);
        UISkin.Stretch(overlay);

        root.gameObject.SetActive(false);
        if (dlgNext.font != null && !dlgNext.font.HasCharacter('▼')) dlgNext.text = ">";
    }

    void Update()
    {
        if (!IsOpen) return;
        if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            advance = true;
    }

    // ═════════════════════════════════════════════════════════════
    //  Entry points
    // ═════════════════════════════════════════════════════════════

    /// From the title screen.
    public void Open()
    {
        root.gameObject.SetActive(true);
        CampaignState.LoadCheckpoint();
        if (CampaignState.HasSave && CampaignState.Started)
        {
            Play(TitleChoice());
        }
        else
        {
            CampaignState.NewStory();
            Play(Prologue());
        }
    }

    /// Back from a story duel.
    public void Resume()
    {
        root.gameObject.SetActive(true);
        CampaignState.ReturningFromDuel = false;
        if (CampaignState.LastDuelWon && CampaignState.PendingDuelistId > 0)
            CampaignState.MarkBeaten(CampaignState.PendingDuelistId);
        string key = CampaignState.LastDuelWon ? CampaignState.WinScene : CampaignState.LoseScene;
        if (string.IsNullOrEmpty(key)) Play(GameOver());
        else Play(SceneByKey(key));
    }

    public void Close()
    {
        if (running != null) StopCoroutine(running);
        running = null;
        root.gameObject.SetActive(false);
    }

    private IEnumerator TitleChoice()
    {
        ShowScene("", "Story", new Color(0.05f, 0.04f, 0.08f, 0.75f));
        yield return Choose("Story mode", "Continue from your save", "Start a new story", "Back");
        if (choice == 0)
        {
            CampaignState.LoadCheckpoint();
            yield return GoToSavedPlace();
        }
        else if (choice == 1)
        {
            yield return Choose("Start over? Your story progress will be lost (your cards are kept).", "Start a new story", "Cancel");
            if (choice == 0) { CampaignState.NewStory(); yield return Prologue(); }
            else yield return TitleChoice();
        }
        else { Close(); exitToTitle?.Invoke(); }
    }

    private IEnumerator GoToSavedPlace()
    {
        if (!CampaignState.Started) { CampaignState.NewStory(); yield return Prologue(); }
        else if (CampaignState.Area == "tournament") yield return TournamentShop();
        else if (CampaignState.Has("completed")) yield return Epilogue();
        else ShowMap();
    }

    private void Play(IEnumerator scene)
    {
        if (running != null) StopCoroutine(running);
        running = StartCoroutine(scene);
    }

    private void ConfirmQuit() => Play(QuitPrompt());

    private IEnumerator QuitPrompt()
    {
        ShowScene(locTitle.text, areaTitle.text, new Color(0, 0, 0, 0.6f));
        yield return Choose("Return to the title? Your progress is saved - you can continue later.", "Return to title", "Cancel");
        if (choice == 0) { Close(); exitToTitle?.Invoke(); }
        else ShowMap();
    }

    // ═════════════════════════════════════════════════════════════
    //  Dialogue primitives
    // ═════════════════════════════════════════════════════════════

    private void ShowScene(string location, string area, Color tint, bool arena = true)
    {
        mapLayer.gameObject.SetActive(false);
        sceneLayer.gameObject.SetActive(true);
        locTitle.text = location;
        areaTitle.text = area.ToUpperInvariant();
        bg.sprite = arena ? UISkin.Sprite("arena") : UISkin.White;
        bg.color = arena ? new Color(0.75f, 0.7f, 0.65f) : new Color(0.08f, 0.07f, 0.1f);
        bgTint.color = tint;
        ClearChoices();
        dlgBox.gameObject.SetActive(false);
        foreach (Transform c in cast) Destroy(c.gameObject);
        RefreshStatus();
    }

    /// People standing in the scene.
    private void SetCast(params int[] duelistIds)
    {
        foreach (Transform c in cast) Destroy(c.gameObject);
        float step = 240f;
        for (int i = 0; i < duelistIds.Length; i++)
        {
            DuelistData d = Find(duelistIds[i]);
            float x = (i - (duelistIds.Length - 1) / 2f) * step;
            Image av = UISkin.Image("Person", cast, UISkin.Sprite("avatar"), Color.white);
            UISkin.Place(av.rectTransform, x, 30, 190, 190);
            Portraits.Apply(av, Portraits.Shown(d), Color.Lerp(d != null ? d.themeColor : Color.gray, Color.white, 0.25f));
            TextMeshProUGUI n = UISkin.Text("Name", av.transform, d != null ? d.DisplayName : "?", UISkin.TitleFont, 20, UISkin.TextLight);
            UISkin.Place(n.rectTransform, 0, -120, 230, 30);
        }
    }

    private IEnumerator Say(string speaker, string text)
    {
        dlgBox.gameObject.SetActive(true);
        ClearChoices();
        dlgName.text = speaker;
        DuelistData d = FindByName(speaker);
        if (d != null) Portraits.Apply(portrait, Portraits.Shown(d), Color.Lerp(d.themeColor, Color.white, 0.25f));
        else if (speaker == "") { portrait.sprite = UISkin.Sprite("avatar"); portrait.color = new Color(1, 1, 1, 0); }
        else Portraits.Apply(portrait, NpcPortrait(speaker), new Color(0.75f, 0.72f, 0.65f));
        dlgText.text = text;
        dlgText.maxVisibleCharacters = 0;
        dlgNext.gameObject.SetActive(false);
        advance = false;
        int total = text.Length;
        for (float shown = 0; shown < total; shown += Time.deltaTime * 70f)
        {
            dlgText.maxVisibleCharacters = (int)shown;
            if (advance) break;
            yield return null;
        }
        dlgText.maxVisibleCharacters = 99999;
        dlgNext.gameObject.SetActive(true);
        advance = false;
        yield return null;
        while (!advance) yield return null;
        advance = false;
    }

    private IEnumerator Narrate(string text) => Say("", text);

    private IEnumerator Choose(string prompt, params string[] options)
    {
        choice = -1;
        if (!string.IsNullOrEmpty(prompt))
        {
            dlgBox.gameObject.SetActive(true);
            dlgName.text = "";
            portrait.color = new Color(1, 1, 1, 0);
            dlgText.text = prompt;
            dlgText.maxVisibleCharacters = 99999;
            dlgNext.gameObject.SetActive(false);
        }
        ClearChoices();
        float y = (options.Length - 1) * 38f;
        for (int i = 0; i < options.Length; i++)
        {
            int idx = i;
            Button b = UISkin.Button(options[i], choiceBox, i == 0 ? UISkin.ButtonStyle.Gold : UISkin.ButtonStyle.Blue,
                                     () => choice = idx, 22);
            UISkin.Place((RectTransform)b.transform, 0, y - i * 76f, 420, 64);
        }
        while (choice < 0) yield return null;
        ClearChoices();
    }

    private void ClearChoices()
    {
        foreach (Transform c in choiceBox) Destroy(c.gameObject);
    }

    /// Starts a story duel. win/lose name the scene that follows; lose == null means GAME OVER.
    private IEnumerator Duel(int id, string winScene, string loseScene)
    {
        WorldManager wm = WorldManager.Instance;
        if (wm != null) wm.EnsureFullDeck();
        if (wm != null && wm.activeDeck.Count != CardDatabase.StandardDeckSize)
        {
            yield return Narrate($"You must prepare a {CardDatabase.StandardDeckSize}-card deck to duel. (Yours has {wm.activeDeck.Count}.)");
            bool done = false;
            root.gameObject.SetActive(false);
            openDeckEditor?.Invoke(() => { done = true; });
            while (!done) yield return null;
            root.gameObject.SetActive(true);
            if (wm.activeDeck.Count != CardDatabase.StandardDeckSize) { ShowMap(); yield break; }
        }
        DuelistData d = Find(id);
        if (d == null)
        {
            yield return Narrate("(This duelist is missing from the card database - run YuGiOh > Import Card Database.)");
            yield return SceneByKey(winScene);
            yield break;
        }
        CampaignState.DuelPending = true;
        CampaignState.PendingDuelistId = id;
        CampaignState.WinScene = winScene;
        CampaignState.LoseScene = loseScene;
        CampaignState.OpenOnMenuLoad = true;
        yield return FadeOut();
        GameFlow.StartCampaignDuel(d);
    }

    private IEnumerator FadeOut()
    {
        Image f = UISkin.Image("Fade", overlay, UISkin.White, new Color(0, 0, 0, 0));
        UISkin.Stretch(f.rectTransform);
        for (float x = 0; x < 0.4f; x += Time.deltaTime) { f.color = new Color(0, 0, 0, x / 0.4f); yield return null; }
        f.color = Color.black;
    }

    private IEnumerator Banner(string big, string small)
    {
        ShowScene("", "", new Color(0, 0, 0, 0.92f), false);
        TextMeshProUGUI t = UISkin.Text("Chapter", overlay, big, UISkin.TitleFont, 72, UISkin.Gold);
        UISkin.Place(t.rectTransform, 0, 40, 1600, 100);
        TextMeshProUGUI s = UISkin.Text("Sub", overlay, small, UISkin.TitleFont, 30, UISkin.TextLight);
        UISkin.Place(s.rectTransform, 0, -40, 1600, 50);
        CanvasGroup g = t.gameObject.AddComponent<CanvasGroup>();
        CanvasGroup g2 = s.gameObject.AddComponent<CanvasGroup>();
        for (float x = 0; x < 0.6f; x += Time.deltaTime) { g.alpha = g2.alpha = x / 0.6f; yield return null; }
        g.alpha = g2.alpha = 1;
        advance = false;
        for (float x = 0; x < 2.4f && !advance; x += Time.deltaTime) yield return null;
        for (float x = 0; x < 0.5f; x += Time.deltaTime) { g.alpha = g2.alpha = 1 - x / 0.5f; yield return null; }
        Destroy(t.gameObject); Destroy(s.gameObject);
    }

    // ═════════════════════════════════════════════════════════════
    //  Map
    // ═════════════════════════════════════════════════════════════

    private class Node { public string key, label; public Vector2 pos; public bool story; public Color color = UISkin.Gold; }

    private List<Node> MapNodes()
    {
        var list = new List<Node>();
        string area = CampaignState.Area;
        if (area == "egypt1")
        {
            bool fest = CampaignState.Has("festival"), seto = CampaignState.Has("setoBeaten");
            list.Add(new Node { key = "palace", label = "Pharaoh's Palace", pos = new Vector2(0, 230), story = seto });
            list.Add(new Node { key = "shop", label = "Card Shop", pos = new Vector2(-480, 40) });
            list.Add(new Node { key = "duelground", label = "Duel Ground", pos = new Vector2(420, 60), story = !seto });
            list.Add(new Node { key = "plaza", label = "Town Plaza", pos = new Vector2(-160, -170) });
            list.Add(new Node { key = "shrine", label = "Shrine", pos = new Vector2(330, -220), story = fest && !seto && !CampaignState.Has("gossip") });
        }
        else if (area == "egypt2")
        {
            bool jono = CampaignState.Has("metJono"), map = CampaignState.Has("haveMap"), ruins = CampaignState.Has("ruinsOpened");
            int cleared = ShrinesCleared();
            list.Add(new Node { key = "kingsvalley", label = "King's Valley", pos = new Vector2(-560, 150), story = map && !ruins });
            list.Add(new Node { key = "olddg", label = "Old Duel Ground", pos = new Vector2(330, 250), story = !jono });
            if (jono)
            {
                list.Add(new Node { key = "dueling", label = "Dueling Grounds", pos = new Vector2(560, 60), story = KidnapReady() || SetoNewsReady() });
                list.Add(new Node { key = "hidingshop", label = "Hiding Card Shop", pos = new Vector2(330, -120) });
                list.Add(new Node { key = "palace2", label = "Pharaoh's Palace", pos = new Vector2(80, 70), story = !CampaignState.Has("mageSoldier") });
            }
            if (ruins)
            {
                Vector2[] sp = { new Vector2(-560, -110), new Vector2(-370, -260), new Vector2(-130, -280), new Vector2(110, -260), new Vector2(-640, -280) };
                for (int i = 0; i < 5; i++)
                {
                    bool done = CampaignState.Has("shrine_" + ShrineKeys[i]);
                    list.Add(new Node { key = "shrine:" + i, label = ShrineNames[i] + (done ? " (cleared)" : ""), pos = sp[i], story = !done, color = ShrineColors[i] * 1.6f });
                }
                list.Add(new Node { key = "ruins", label = "Forbidden Ruins", pos = new Vector2(-300, 230) });
            }
            if (cleared >= 5)
                list.Add(new Node { key = "vast", label = "Vast Shrine", pos = new Vector2(-170, 20), story = true, color = new Color(0.8f, 0.5f, 1f) });
        }
        return list;
    }

    private void ShowMap()
    {
        if (running != null) { StopCoroutine(running); running = null; }
        string area = CampaignState.Area;
        if (area == "tournament") { Play(TournamentShop()); return; }
        if (area != "egypt1" && area != "egypt2")
        {
            // no story in progress (e.g. after NEW GAME) - start it instead of an empty map
            CampaignState.NewStory();
            Play(Prologue());
            return;
        }

        sceneLayer.gameObject.SetActive(false);
        mapLayer.gameObject.SetActive(true);
        bg.sprite = UISkin.Sprite("arena");
        bg.color = new Color(0.5f, 0.46f, 0.42f);
        bgTint.color = area == "egypt2" ? new Color(0.12f, 0.05f, 0.02f, 0.55f) : new Color(0.1f, 0.07f, 0.0f, 0.4f);
        areaTitle.text = area == "egypt1" ? "CHAPTER I  ·  ANCIENT EGYPT" :
                         CampaignState.ShrinesOpen() ? "CHAPTER IV  ·  THE FIVE SHRINES" : "CHAPTER III  ·  EGYPT, A THOUSAND YEARS ON";
        locTitle.text = area == "egypt1" ? "The Royal City" : "The Kingdom";
        RefreshStatus();

        foreach (Transform c in nodesRoot) Destroy(c.gameObject);
        foreach (Node n in MapNodes())
        {
            Node node = n;
            Image dot = UISkin.Image("Node_" + n.key, nodesRoot, UISkin.Sprite("glow_gold", 40), n.color);
            UISkin.Place(dot.rectTransform, n.pos.x, n.pos.y, 64, 64);
            Image core = UISkin.Image("Core", dot.transform, UISkin.Sprite("avatar"), n.color);
            UISkin.Place(core.rectTransform, 0, 0, 28, 28);
            core.sprite = UISkin.White;
            Button b = UISkin.Button(n.label, nodesRoot, n.story ? UISkin.ButtonStyle.Gold : UISkin.ButtonStyle.Blue,
                                     () => Play(Visit(node.key)), 20);
            UISkin.Place((RectTransform)b.transform, n.pos.x, n.pos.y - 58, 260, 50);
            if (n.story)
            {
                TextMeshProUGUI ex = UISkin.Text("New", dot.transform, "!", UISkin.TitleFont, 34, Color.white);
                UISkin.Place(ex.rectTransform, 30, 30, 40, 40);
                ex.outlineWidth = 0.25f; ex.outlineColor = new Color32(120, 40, 0, 255);
            }
        }
    }

    private void RefreshStatus()
    {
        var sb = new System.Text.StringBuilder();
        WorldManager wm = WorldManager.Instance;
        if (wm != null) sb.Append($"Deck <b>{wm.activeDeck.Count}</b>   ·   Starchips <b>{wm.starChips}</b>\n");
        int items = CountItems();
        if (CampaignState.Area == "egypt2" || CampaignState.Area == "tournament")
            sb.Append($"Millennium Items <b>{items}</b>/7\n");
        if (CampaignState.ShrinesOpen()) sb.Append($"Shrines cleared <b>{ShrinesCleared()}</b>/5\n");
        statusText.text = sb.ToString();
    }

    private int CountItems()
    {
        int t = CampaignState.Get("tStage");
        // the Puzzle, then Key + Scales from Shadi, then one Item per finalist
        if (CampaignState.Area == "tournament") return 1 + (t >= 5 ? 2 : 0) + Mathf.Max(0, t - 5);
        // back in Egypt Heishin holds the Items; you win them back shrine by shrine
        if (CampaignState.Area == "egypt2") return 1 + ShrinesCleared();
        return 0;
    }

    private static int ShrinesCleared()
    {
        int n = 0;
        foreach (string k in ShrineKeys) if (CampaignState.Has("shrine_" + k)) n++;
        return n;
    }

    private static bool KidnapReady()
    {
        int c = ShrinesCleared();
        return c >= 2 && c <= 4 && !CampaignState.Has("labyrinthDone");
    }

    private static bool SetoNewsReady() =>
        ShrinesCleared() >= 5 && CampaignState.Has("labyrinthDone") && !CampaignState.Has("setoNews");

    // ═════════════════════════════════════════════════════════════
    //  Scenes after a duel (string keys survive the trip to the duel)
    // ═════════════════════════════════════════════════════════════

    private IEnumerator SceneByKey(string key)
    {
        string arg = "";
        int colon = key.IndexOf(':');
        if (colon >= 0) { arg = key.Substring(colon + 1); key = key.Substring(0, colon); }
        int a = 0; int.TryParse(arg, out a);
        switch (key)
        {
            case "map": ShowMap(); return Empty();
            case "simonWin": return SimonAfter();
            case "dgAfter": return DuelGroundAfterDuel(a);
            case "setoWin": return SetoBeaten();
            case "heishinWon": return HeishinWonAnyway();
            case "heishinLost": return HeishinCoupEnds();
            case "tourWin": return TournamentWin(a);
            case "mageSoldierWin": return MageSoldierWin();
            case "dgsAfter": return DuelingGroundsAfterDuel(a);
            case "gateWin": return GateWon(a);
            case "highWin": return HighMageWon(a);
            case "labWin": return LabyrinthForks(arg == "finale");
            case "seto2Win": return Seto2Won();
            case "sebekWin": return SebekWon();
            case "nekuWin": return NekuWon();
            case "heishin2Win": return Heishin2Won();
            case "seto3Win": return Seto3Won();
            case "darkNiteWin": return DarkNiteWon();
            case "nitemareWin": return Ending();
        }
        ShowMap();
        return Empty();
    }

    private static IEnumerator Empty() { yield break; }

    // ═════════════════════════════════════════════════════════════
    //  CHAPTER I - Ancient Egypt
    // ═════════════════════════════════════════════════════════════

    private IEnumerator Prologue()
    {
        CampaignState.Area = "egypt1";
        yield return Banner("CHAPTER I", "The Prince of Egypt");
        ShowScene("The Prince's Chamber", "Pharaoh's Palace", new Color(0.15f, 0.08f, 0.02f, 0.6f));
        SetCast(Simon);
        yield return Say("Simon Muran", "My prince, you are not listening again. A future pharaoh must know the history of the Shadow Games...");
        yield return Say("Simon Muran", "Long ago, the duels of our ancestors summoned real monsters. The seven Millennium Items sealed that power away.");
        int listened = 0;
        while (true)
        {
            yield return Choose("Simon keeps lecturing...", "Run away", "Keep listening");
            if (choice == 0) break;
            listened++;
            if (listened >= 3)
            {
                yield return Say("Simon Muran", "...and that is why the Items must never be gathered by one with a dark heart. My prince? ...Asleep again.");
                yield return Narrate("You doze off. The next morning you finally slip out into the city.");
                break;
            }
            yield return Say("Simon Muran", listened == 1 ? "Good, good. Now, the Millennium Puzzle you will one day inherit..."
                                                         : "Patience is the duelist's greatest weapon, my prince...");
        }
        if (listened < 3)
            yield return Say("Simon Muran", "My prince! Come back here! ...Hmph. Off to the duel grounds again, no doubt.");
        yield return Narrate("The royal city lies before you. Today the mages' festival is to be held in the town plaza.");
        ShowMap();
    }

    private IEnumerator Visit(string key)
    {
        if (key.StartsWith("shrine:")) { yield return VisitShrine(int.Parse(key.Substring(7))); yield break; }
        switch (key)
        {
            case "palace": yield return Palace(); break;
            case "shop": yield return Shop("Card Shop", "The Royal City"); break;
            case "duelground": yield return DuelGround(); break;
            case "plaza": yield return Plaza(); break;
            case "shrine": yield return CityShrine(); break;
            case "kingsvalley": yield return KingsValley(); break;
            case "olddg": yield return OldDuelGround(); break;
            case "dueling": yield return DuelingGrounds(); break;
            case "hidingshop": yield return Shop("Hiding Card Shop", "Metropolis"); break;
            case "palace2": yield return Palace2(); break;
            case "ruins": yield return RuinsVisit(); break;
            case "vast": yield return VastShrine(); break;
            default: ShowMap(); break;
        }
    }

    private IEnumerator Palace()
    {
        ShowScene("Pharaoh's Palace", "The Royal City", new Color(0.18f, 0.1f, 0.02f, 0.55f));
        if (CampaignState.Has("setoBeaten")) { yield return Coup(); yield break; }
        SetCast(Simon);
        yield return Say("Simon Muran", "Back already, my prince? Then let us see whether you have learnt anything. A practice duel?");
        yield return Choose(null, "Duel", "Pass");
        if (choice == 0) { yield return Duel(Simon, "simonWin", null); yield break; }
        yield return Say("Simon Muran", "Then off to bed with you - or back to the city, if you must.");
        yield return Choose(null, "Go back to the city", "Go to bed");
        if (choice == 1) yield return Narrate("You rest until morning.");
        ShowMap();
    }

    private IEnumerator SimonAfter()
    {
        ShowScene("Pharaoh's Palace", "The Royal City", new Color(0.18f, 0.1f, 0.02f, 0.55f));
        SetCast(Simon);
        yield return Say("Simon Muran", "Well fought! You may make a fine pharaoh after all. Now go - the duel grounds are waiting for you.");
        ShowMap();
    }

    private IEnumerator Shop(string place, string area)
    {
        ShowScene(place, area, new Color(0.05f, 0.08f, 0.15f, 0.6f));
        yield return Say("Shopkeeper", "Welcome! What can I do for you?");
        while (true)
        {
            yield return Choose(null, "Save", "Build Deck", "Return to Title", "Leave Shop");
            if (choice == 0)
            {
                CampaignState.Location = place;
                CampaignState.SaveCheckpoint();
                yield return Say("Shopkeeper", "Your progress has been recorded. Good luck out there!");
            }
            else if (choice == 1)
            {
                bool done = false;
                root.gameObject.SetActive(false);
                openDeckEditor?.Invoke(() => { done = true; });
                while (!done) yield return null;
                root.gameObject.SetActive(true);
                RefreshStatus();
            }
            else if (choice == 2)
            {
                yield return Choose("Return to the title? Your progress is saved - you can continue later.", "Return to title", "Stay");
                if (choice == 0) { Close(); exitToTitle?.Invoke(); yield break; }
            }
            else { ShowMap(); yield break; }
        }
    }

    private IEnumerator DuelGround()
    {
        ShowScene("Duel Ground", "The Royal City", new Color(0.1f, 0.06f, 0.0f, 0.35f));
        bool fest = CampaignState.Has("festival"), seto = CampaignState.Has("setoBeaten");

        if (fest && !seto)
        {
            SetCast(Jono, Teana);
            yield return Say("Jono", "Prince! That Seto said he'd come here to duel you. Want to warm up against me first?");
            yield return Choose(null, "Duel", "Pass");
            if (choice == 0) { yield return Duel(Jono, "dgAfter:1", null); yield break; }
            yield return SetoArrives();
            yield break;
        }
        if (!fest)
        {
            SetCast(DuelGroundPeople());
            yield return Say("Teana", CampaignState.BeatInStory(Teana)
                ? "Back for more? The villagers are lining up to take you on!"
                : "There you are! Sneaking out of lessons again? Beat me first, then the villagers will want a turn!");
        }
        else
        {
            SetCast(DuelGroundPeople());
            yield return Say("Teana", "Training again? The palace is quiet... maybe too quiet.");
        }
        yield return DuelGroundMenu();
    }

    private int[] DuelGroundPeople()
    {
        if (!CampaignState.Has("festival")) return Available(Teana, Villager1, Villager2, Villager3);
        return Available(Teana, Jono, Villager1, Villager2);
    }

    /// Challengers step up one after another: Teana -> Villager 1 -> Villager 2 -> Villager 3,
    /// and later Villager 2 -> Jono 2nd -> Teana 2nd. Each appears only after you beat the one
    /// before IN THIS STORY (Free Duel wins do not count).
    private static readonly Dictionary<int, int> NeedsBeaten = new Dictionary<int, int>
    {
        { Villager1, Teana }, { Villager2, Villager1 }, { Villager3, Villager2 }, { Jono2, Villager2 }, { Teana2, Jono2 }
    };

    private static int[] Available(params int[] ids)
    {
        var l = new List<int>();
        foreach (int id in ids)
        {
            int need;
            if (NeedsBeaten.TryGetValue(id, out need) && !CampaignState.BeatInStory(need)) continue;
            l.Add(id);
        }
        return l.ToArray();
    }

    private IEnumerator DuelGroundMenu()
    {
        int[] people = DuelGroundPeople();
        var names = people.Select(p => Find(p) != null ? Find(p).DisplayName : "Duelist").ToList();
        names.Add("Go outside");
        yield return Choose("Who will you talk to?", names.ToArray());
        if (choice == people.Length)
        {
            if (!CampaignState.Has("festival")) { yield return Festival(); yield break; }
            ShowMap(); yield break;
        }
        int who = people[choice];
        DuelistData d = Find(who);
        if (d != null) yield return Say(d.DisplayName, string.IsNullOrEmpty(d.greetingLine) ? "Let's duel!" : d.greetingLine);
        yield return Choose(null, "Duel", "Talk to someone else", "Go outside");
        if (choice == 0) { yield return Duel(who, "dgAfter:0", null); yield break; }
        if (choice == 1) { yield return DuelGroundMenu(); yield break; }
        if (!CampaignState.Has("festival")) { yield return Festival(); yield break; }
        ShowMap();
    }

    private IEnumerator DuelGroundAfterDuel(int jono)
    {
        ShowScene("Duel Ground", "The Royal City", new Color(0.1f, 0.06f, 0.0f, 0.35f));
        if (jono == 1 && !CampaignState.Has("setoBeaten"))
        {
            SetCast(Jono, Teana);
            yield return Say("Jono", "Heh, not bad! Now let's see what you do against Seto...");
            yield return SetoArrives();
            yield break;
        }
        SetCast(DuelGroundPeople());
        yield return Narrate("A good duel. The crowd cheers.");
        yield return DuelGroundMenu();
    }

    private IEnumerator Festival()
    {
        CampaignState.Set("festival");
        ShowScene("Town Plaza", "The mages' festival", new Color(0.2f, 0.1f, 0.0f, 0.4f));
        SetCast(Teana, Jono, Seto);
        yield return Say("Teana", "The mages' procession is starting! Come on, prince!");
        yield return Narrate("In the middle of the plaza a crowd has gathered around a duel. Jono is losing - badly.");
        yield return Say("Seto", "Pathetic. Is this the best the city has to offer?");
        yield return Say("Jono", "Grr... You're just lucky!");
        yield return Choose("Seto turns to you.", "\"I'll duel you!\"", "Say nothing");
        yield return Say("Seto", choice == 0 ? "Ha! Bold. Very well - meet me at the Duel Ground later, if you dare."
                                             : "You have the look of a duelist. Come to the Duel Ground later. I will be waiting.");
        yield return Narrate("A messenger whispers to Seto, and he leaves with the High Mages.");
        yield return Say("Jono", "That guy is High Mage Heishin's prodigy. Prince... you'd better train hard.");
        ShowMap();
    }

    private IEnumerator Plaza()
    {
        ShowScene("Town Plaza", "The Royal City", new Color(0.2f, 0.1f, 0.0f, 0.4f));
        if (!CampaignState.Has("festival"))
            yield return Narrate("The plaza is being decorated for this evening's festival of the mages.");
        else if (!CampaignState.Has("setoBeaten"))
            yield return Say("Townsman", "Did you see that Seto? They say High Mage Heishin trained him personally...");
        else
            yield return Say("Townswoman", "They say the prince himself beat Seto! The whole city is talking about it.");
        ShowMap();
    }

    private IEnumerator CityShrine()
    {
        ShowScene("Shrine", "The Royal City", new Color(0.05f, 0.05f, 0.15f, 0.55f));
        if (CampaignState.Has("festival") && !CampaignState.Has("setoBeaten"))
        {
            CampaignState.Set("gossip");
            yield return Say("High Mage", "Heishin's young Seto grows stronger by the day...");
            yield return Say("High Mage", "And Heishin himself has been searching the Forbidden Ruins. I do not like it.");
        }
        else yield return Narrate("Incense drifts through the quiet shrine. The priests pray for the pharaoh.");
        ShowMap();
    }

    private IEnumerator SetoArrives()
    {
        SetCast(Seto);
        yield return Say("Seto", "So you came. Let us see if your skill matches your nerve.");
        yield return Choose(null, "Duel");
        yield return Duel(Seto, "setoWin", null);
    }

    private IEnumerator SetoBeaten()
    {
        CampaignState.Set("setoBeaten");
        ShowScene("Duel Ground", "The Royal City", new Color(0.1f, 0.06f, 0.0f, 0.35f));
        SetCast(Seto);
        yield return Say("Seto", "Impossible... That skill... You are the prince!");
        yield return Say("Seto", "Then we will meet again, your highness. Sooner than you think.");
        yield return Narrate("Seto leaves with his aides. You may keep training here, or return to the palace.");
        ShowMap();
    }

    private IEnumerator Coup()
    {
        SetCast(Simon);
        yield return Say("Simon Muran", "Seto, beaten? Then you truly have grown. Now rest, my prince - you have earned it.");
        yield return Narrate("That night...");
        yield return Say("Guard", "Sire! High Mage Heishin has stormed the palace - he commands some terrible power!");
        SetCast(Seto);
        yield return Say("Seto", "The King and Queen are in our hands. Give us the Millennium Puzzle, prince.");
        yield return Choose(null, "Refuse", "Stay silent");
        SetCast(Simon);
        yield return Say("Simon Muran", "My prince...! Heishin found the Shadow Game power in the Forbidden Ruins... Take the Puzzle - run!");
        yield return Choose(null, "Run");
        SetCast(Heishin);
        yield return Say("Heishin", "Going somewhere, little prince? The Puzzle. Now. Or duel me for it - not that it will help you.");
        yield return Choose(null, "Duel");
        yield return Duel(Heishin, "heishinWon", "heishinLost");
    }

    private IEnumerator HeishinWonAnyway()
    {
        ShowScene("Pharaoh's Palace", "Heishin's coup", new Color(0.25f, 0.0f, 0.05f, 0.6f));
        SetCast(Heishin);
        yield return Say("Heishin", "Hah... a fluke! The power of the Shadow Games is mine! Again!");
        yield return Choose(null, "Duel");
        yield return Duel(Heishin, "heishinWon", "heishinLost");
    }

    private IEnumerator HeishinCoupEnds()
    {
        ShowScene("Pharaoh's Palace", "Heishin's coup", new Color(0.25f, 0.0f, 0.05f, 0.6f));
        SetCast(Heishin, Simon);
        yield return Say("Heishin", "Now, the Millennium Puzzle!");
        yield return Choose(null, "Shatter the Puzzle");
        yield return Narrate("The Puzzle bursts into a thousand pieces. Simon Muran raises his hands and begins a forbidden chant...");
        yield return Say("Simon Muran", "Forgive me, my prince. I will seal us both inside the Puzzle. One day, someone will put it together again...");
        yield return Narrate("A thousand years pass.");
        CampaignState.Area = "tournament";
        CampaignState.SetInt("tStage", 0);
        yield return Banner("CHAPTER II", "The KaibaCorp Tournament");
        ShowScene("Card Shop", "Domino City - the present day", new Color(0.02f, 0.05f, 0.12f, 0.55f));
        yield return Narrate("In the present day, a boy named Yugi solves the ancient Millennium Puzzle. The prince's spirit wakes inside it.");
        yield return Narrate("KaibaCorp is holding a great dueling tournament. Every round starts here, at the card shop.");
        yield return TournamentShop();
    }

    // ═════════════════════════════════════════════════════════════
    //  CHAPTER II - The KaibaCorp tournament
    // ═════════════════════════════════════════════════════════════

    private IEnumerator TournamentShop()
    {
        CampaignState.Area = "tournament";
        int stage = CampaignState.Get("tStage");
        string round = stage < 4 ? "Preliminaries" : stage < 6 ? "Finals" : stage == 6 ? "Quarter-final" : stage == 7 ? "Semi-final" : "Final";
        ShowScene("Card Shop", "KaibaCorp Tournament  ·  " + round, new Color(0.02f, 0.05f, 0.12f, 0.55f));
        while (true)
        {
            yield return Choose($"Next: {round}" + (stage < Tournament.Length && Find(Tournament[stage]) != null ? $" - {Find(Tournament[stage]).DisplayName}" : ""),
                                "Save", "Build Deck", "Return to Title", "Leave Shop");
            if (choice == 0)
            {
                CampaignState.SaveCheckpoint();
                yield return Say("Shopkeeper", "Saved! Go get 'em, Yugi.");
            }
            else if (choice == 1)
            {
                bool done = false;
                root.gameObject.SetActive(false);
                openDeckEditor?.Invoke(() => { done = true; });
                while (!done) yield return null;
                root.gameObject.SetActive(true);
                RefreshStatus();
            }
            else if (choice == 2)
            {
                yield return Choose("Return to the title? Your progress is saved - you can continue later.", "Return to title", "Stay");
                if (choice == 0) { Close(); exitToTitle?.Invoke(); yield break; }
            }
            else break;
        }
        yield return TournamentRound(stage);
    }

    private IEnumerator TournamentRound(int stage)
    {
        if (stage == 4 && !CampaignState.Has("blankCards"))
        {
            CampaignState.Set("blankCards");
            ShowScene("Tournament Hall", "KaibaCorp Tournament", new Color(0.05f, 0.02f, 0.1f, 0.6f));
            SetCast(Shadi);
            yield return Say("Shadi", "So the spirit of the pharaoh's son sleeps inside your Puzzle. Let me look into your mind...");
            yield return Narrate("Shadi's Millennium Key opens Yugi's mind. Inside the Puzzle, Yugi meets the prince.");
            yield return Say("Simon Muran", "(a distant voice) My prince... to return to your own time, you must gather all seven Millennium Items...");
            yield return Narrate("You receive six blank cards. Beat the holders of the Millennium Items and their power will be sealed into them.");
        }
        int id = Tournament[stage];
        DuelistData d = Find(id);
        ShowScene(stage < 4 ? "Preliminaries" : "Finals", "KaibaCorp Tournament", new Color(0.02f, 0.03f, 0.1f, 0.45f));
        SetCast(id);
        yield return Say(d != null ? d.DisplayName : "Duelist", d != null && !string.IsNullOrEmpty(d.greetingLine) ? d.greetingLine : "Let's duel!");
        yield return Choose(null, "Duel");
        yield return Duel(id, "tourWin:" + stage, null);
    }

    private IEnumerator TournamentWin(int stage)
    {
        CampaignState.SetInt("tStage", stage + 1);
        ShowScene("Tournament Hall", "KaibaCorp Tournament", new Color(0.02f, 0.03f, 0.1f, 0.45f));
        if (!string.IsNullOrEmpty(TournamentItems[stage]))
            yield return Narrate($"The power of {TournamentItems[stage]} is sealed into one of your blank cards!");
        if (stage + 1 < Tournament.Length)
        {
            yield return Narrate(stage == 3 ? "You are through the preliminaries! On to the finals." : "You advance to the next round.");
            yield return TournamentShop();
            yield break;
        }
        // Kaiba beaten: the tournament ends
        SetCast(Kaiba);
        yield return Say("Kaiba", "Tch... Take the Rod, then. This isn't over, Yugi.");
        yield return Narrate("All seven Millennium Items are united in the blank cards. A blinding light pours from the Puzzle...");
        CampaignState.Area = "egypt2";
        yield return Banner("CHAPTER III", "Return to Egypt");
        ShowScene("Shrine of Glory", "Ancient Egypt", new Color(0.15f, 0.05f, 0.0f, 0.6f));
        SetCast(Simon);
        yield return Say("Simon Muran", "My prince... you have returned. But Egypt is no longer the land you knew.");
        yield return Say("Simon Muran", "Heishin rules from the Vast Shrine with six of the Millennium Items. Five High Mages each guard one in their shrines.");
        yield return Say("Simon Muran", "The way to defeat him lies in the Forbidden Ruins... Find it... my prince...");
        yield return Narrate("Simon Muran fades away. You stand alone in the ruined Shrine of Glory.");
        ShowMap();
    }

    // ═════════════════════════════════════════════════════════════
    //  CHAPTER III - Egypt, a thousand years on
    // ═════════════════════════════════════════════════════════════

    private IEnumerator KingsValley()
    {
        ShowScene("King's Valley", "Ancient Egypt", new Color(0.2f, 0.12f, 0.02f, 0.55f));
        if (CampaignState.Has("ruinsOpened"))
        {
            yield return Say("Sadin", "The shrines await you, prince. Trust no one - least of all that Seto.");
            yield return Choose(null, "Go to parents' tomb", "Leave this place");
            if (choice == 0) yield return Narrate("You stand silently before your parents' tomb.");
            ShowMap(); yield break;
        }
        yield return Say("Sadin", "I am Sadin, keeper of the royal tombs. Who disturbs this valley?");
        if (!CampaignState.Has("haveMap"))
        {
            yield return Choose(null, "Go to parents' tomb", "Go to Forbidden Ruins", "Leave this place");
            if (choice == 0) yield return Narrate("You stand silently before your parents' tomb.");
            else if (choice == 1) yield return Say("Sadin", "The Forbidden Ruins? Only the true prince may enter. Bring me proof.");
            ShowMap(); yield break;
        }
        yield return Choose(null, "Give Map", "Leave this place");
        if (choice == 1) { ShowMap(); yield break; }
        yield return Say("Sadin", "This map... from the prince's own chamber! Forgive me, your highness. Follow me.");
        ShowScene("Forbidden Ruins", "Ancient Egypt", new Color(0.12f, 0.02f, 0.12f, 0.6f));
        yield return Choose("Ancient carvings cover the walls.", "Look at map", "Look at drawing");
        if (choice == 1) yield return Narrate("A great statue of a dark god... DarkNite. The carvings speak of seven Items.");
        SetCast(Seto);
        yield return Say("Seto", "Interesting. Let me see that map... Five shrines - Sea, Forest, Mountain, Desert and Meadow - each guarding an Item.");
        yield return Say("Sadin", "Out! You serve Heishin! Prince - do not trust that man.");
        yield return Narrate("Five shrines are now marked on your map. They may be taken in any order.");
        CampaignState.Set("ruinsOpened");
        ShowMap();
    }

    private IEnumerator RuinsVisit()
    {
        ShowScene("Forbidden Ruins", "Ancient Egypt", new Color(0.12f, 0.02f, 0.12f, 0.6f));
        yield return Narrate("The statue of DarkNite looms in the dark. Seven hollows wait for the Millennium Items.");
        ShowMap();
    }

    private IEnumerator OldDuelGround()
    {
        ShowScene("Old Duel Ground", "Metropolis", new Color(0.15f, 0.08f, 0.02f, 0.6f));
        if (CampaignState.Has("metJono")) { yield return Narrate("Only rubble remains of the old duel ground."); ShowMap(); yield break; }
        yield return Narrate("The duel ground lies in ruins.");
        SetCast(Jono);
        yield return Say("Jono", "Prince?! You're alive! Quick, before the guards see you - we duel in secret now, underground.");
        CampaignState.Set("metJono");
        yield return Narrate("Jono leads you to the hidden Dueling Grounds. A hidden card shop is nearby.");
        yield return DuelingGrounds();
    }

    private int[] DuelingGroundsPeople()
    {
        var l = new List<int> { Teana, Villager1, Villager2 };
        if (ShrinesCleared() < 5) l.Add(Jono2);
        l.Add(Teana2);
        return Available(l.ToArray());
    }

    private IEnumerator DuelingGrounds()
    {
        ShowScene("Dueling Grounds", "Metropolis - underground", new Color(0.05f, 0.03f, 0.08f, 0.55f));
        if (KidnapReady() && !CampaignState.Has("kidnapSeen"))
        {
            CampaignState.Set("kidnapSeen");
            SetCast(Jono);
            yield return Say("Jono", "Prince! Teana's been taken! Heishin wants your Puzzle in exchange - she's in the Vast Shrine's labyrinth!");
            yield return Say("Jono", "I'm coming with you. Let's go!");
            yield return LabyrinthStart(false);
            yield break;
        }
        if (SetoNewsReady())
        {
            CampaignState.Set("setoNews");
            SetCast(Seto);
            yield return Say("Seto", "Heishin waits in the Vast Shrine. If you mean to face him, prepare yourself, prince.");
        }
        int[] people = DuelingGroundsPeople();
        SetCast(people);
        yield return DuelingGroundsMenu();
    }

    private IEnumerator DuelingGroundsMenu()
    {
        int[] people = DuelingGroundsPeople();
        var names = people.Select(p => Find(p) != null ? Find(p).DisplayName : "Duelist").ToList();
        names.Add("Go outside");
        yield return Choose("Who will you duel?", names.ToArray());
        if (choice == people.Length) { ShowMap(); yield break; }
        int who = people[choice];
        DuelistData d = Find(who);
        if (d != null) yield return Say(d.DisplayName, string.IsNullOrEmpty(d.greetingLine) ? "Ready?" : d.greetingLine);
        yield return Choose(null, "Duel", "Talk to someone else", "Go outside");
        if (choice == 0) { yield return Duel(who, "dgsAfter", null); yield break; }
        if (choice == 1) { yield return DuelingGroundsMenu(); yield break; }
        ShowMap();
    }

    private IEnumerator DuelingGroundsAfterDuel(int unused)
    {
        ShowScene("Dueling Grounds", "Metropolis - underground", new Color(0.05f, 0.03f, 0.08f, 0.55f));
        SetCast(DuelingGroundsPeople());
        yield return Narrate("The underground crowd roars.");
        yield return DuelingGroundsMenu();
    }

    private IEnumerator Palace2()
    {
        ShowScene("Pharaoh's Palace", "Metropolis", new Color(0.2f, 0.04f, 0.02f, 0.6f));
        if (CampaignState.Has("mageSoldier"))
        {
            yield return Narrate("Your old room stands empty. Heishin's soldiers have gone.");
            ShowMap(); yield break;
        }
        yield return Choose("Heishin's banners hang over the palace gate.", "Enter", "Don't enter");
        if (choice == 1) { ShowMap(); yield break; }
        SetCast(MageSoldier);
        yield return Say("Mage Soldier", "Halt! None may enter the palace of the great Heishin!");
        yield return Choose(null, "Duel");
        yield return Duel(MageSoldier, "mageSoldierWin", null);
    }

    private IEnumerator MageSoldierWin()
    {
        CampaignState.Set("mageSoldier");
        ShowScene("The Prince's Old Chamber", "Pharaoh's Palace", new Color(0.15f, 0.08f, 0.02f, 0.6f));
        yield return Choose("Your old room. Dust covers everything.", "Search", "Don't search");
        while (choice == 1)
        {
            yield return Choose("Something about this room tugs at your memory...", "Search", "Don't search");
        }
        yield return Narrate("Hidden beneath the floor you find an old map: the way to the Forbidden Ruins! The tomb keeper may believe you now.");
        CampaignState.Set("haveMap");
        ShowMap();
    }

    // ═════════════════════════════════════════════════════════════
    //  CHAPTER IV - The five shrines
    // ═════════════════════════════════════════════════════════════

    private IEnumerator VisitShrine(int i)
    {
        ShowScene(ShrineNames[i], "The Five Shrines", new Color(ShrineColors[i].r * 0.4f, ShrineColors[i].g * 0.4f, ShrineColors[i].b * 0.4f, 0.6f));
        if (CampaignState.Has("shrine_" + ShrineKeys[i]))
        {
            yield return Narrate("The shrine is silent. Its High Mage is no more.");
            ShowMap(); yield break;
        }
        SetCast(GateMages[i]);
        DuelistData g = Find(GateMages[i]);
        yield return Say(g != null ? g.DisplayName : "Mage", "None shall pass the gate of the " + ShrineNames[i] + "!");
        yield return Choose(null, "Duel");
        yield return Duel(GateMages[i], "gateWin:" + i, null);
    }

    private IEnumerator GateWon(int i)
    {
        ShowScene(ShrineNames[i], "The Five Shrines", new Color(ShrineColors[i].r * 0.4f, ShrineColors[i].g * 0.4f, ShrineColors[i].b * 0.4f, 0.6f));
        yield return Choose("The gate is open. (If you go back now, the gate mage will block the way again.)", "Proceed", "Return");
        if (choice == 1) { ShowMap(); yield break; }
        SetCast(HighMages[i]);
        DuelistData h = Find(HighMages[i]);
        yield return Say(h != null ? h.DisplayName : "High Mage",
                         h != null && !string.IsNullOrEmpty(h.greetingLine) ? h.greetingLine : "You will never take the " + ShrineItems[i] + "!");
        yield return Choose(null, "Duel");
        yield return Duel(HighMages[i], "highWin:" + i, null);
    }

    private IEnumerator HighMageWon(int i)
    {
        CampaignState.Set("shrine_" + ShrineKeys[i]);
        ShowScene(ShrineNames[i], "The Five Shrines", new Color(ShrineColors[i].r * 0.4f, ShrineColors[i].g * 0.4f, ShrineColors[i].b * 0.4f, 0.6f));
        yield return Narrate($"You recovered the {ShrineItems[i]}!   ({ShrinesCleared()} of 5 shrines cleared)");
        if (ShrinesCleared() >= 5)
            yield return Narrate("All five shrines are cleared. The way to the Vast Shrine lies open - save your progress before you go.");
        ShowMap();
    }

    // ── The labyrinth ────────────────────────────────────────────

    /// finale: entered on the way to Heishin (all 5 shrines done before the kidnapping happened).
    private IEnumerator LabyrinthStart(bool finale)
    {
        CampaignState.SetInt("labFork", 0);
        ShowScene("Labyrinth", "The Vast Shrine", new Color(0.08f, 0.0f, 0.12f, 0.65f));
        SetCast(LabyrinthMage);
        yield return Say("Labyrinth Mage", "Hee hee... Many have entered my labyrinth. None have left!");
        yield return Choose(null, "Duel");
        yield return Duel(LabyrinthMage, finale ? "labWin:finale" : "labWin", null);
    }

    private IEnumerator LabyrinthForks(bool finale)
    {
        string[] right = { "Go right", "Go right", "Go left", "Go right" };
        ShowScene("Labyrinth", "The Vast Shrine", new Color(0.08f, 0.0f, 0.12f, 0.65f));
        for (int f = 0; f < right.Length; f++)
        {
            yield return Choose($"The passage splits in two.  (fork {f + 1} of {right.Length})", "Go left", "Go right");
            string picked = choice == 0 ? "Go left" : "Go right";
            if (picked != right[f])
            {
                yield return Narrate("A dead end... the walls shift, and the Labyrinth Mage cackles behind you!");
                yield return LabyrinthStart(finale);
                yield break;
            }
            yield return Narrate(f < right.Length - 1 ? "The corridor winds deeper..." : "Light ahead - you made it through the labyrinth!");
        }
        if (finale)
        {
            CampaignState.Set("labyrinthDone");
            yield return SecretDoor();
            yield break;
        }
        SetCast(Heishin, Seto, Teana);
        yield return Say("Heishin", "So the prince came for the girl. Seto - destroy him!");
        yield return Say("Seto", "As you wish.");
        yield return Choose(null, "Duel");
        yield return Duel(Seto2, "seto2Win", null);
    }

    private IEnumerator Seto2Won()
    {
        CampaignState.Set("labyrinthDone");
        ShowScene("Heart of the Labyrinth", "The Vast Shrine", new Color(0.08f, 0.0f, 0.12f, 0.65f));
        SetCast(Seto, Teana);
        yield return Say("Seto", "Hmph. I only wanted to test you. Take the girl and go.");
        yield return Say("Teana", "Prince! Thank you... Let's get out of here!");
        yield return Narrate("Teana is safe. Return to the shrines that remain.");
        ShowMap();
    }

    // ═════════════════════════════════════════════════════════════
    //  CHAPTER V - The Vast Shrine and the Forbidden Ruins (no saving)
    // ═════════════════════════════════════════════════════════════

    private IEnumerator VastShrine()
    {
        ShowScene("The Vast Shrine", "Heishin's stronghold", new Color(0.1f, 0.0f, 0.12f, 0.7f));
        yield return Choose("Beyond this point there is no turning back. Are you ready to face Heishin?",
                            "Enter the Vast Shrine", "Not yet");
        if (choice == 1) { ShowMap(); yield break; }
        yield return Banner("CHAPTER V", "The Vast Shrine");
        if (!CampaignState.Has("labyrinthDone")) { yield return LabyrinthStart(true); yield break; }
        yield return SecretDoor();
    }

    private IEnumerator SecretDoor()
    {
        ShowScene("The Vast Shrine", "Heishin's stronghold", new Color(0.1f, 0.0f, 0.12f, 0.7f));
        SetCast(Seto);
        yield return Say("Seto", "There is a secret door here that leads straight to Heishin's chamber. Well, prince?");
        do yield return Choose(null, "Go ahead", "Ignore the chance"); while (choice == 1);
        SetCast(Sebek);
        yield return Say("Guardian Sebek", "Intruder! The great Heishin's guardians will feed you to the darkness!");
        yield return Choose(null, "Duel");
        yield return Duel(Sebek, "sebekWin", null);
    }

    private IEnumerator SebekWon()
    {
        ShowScene("The Vast Shrine", "Heishin's stronghold", new Color(0.1f, 0.0f, 0.12f, 0.7f));
        SetCast(Neku);
        yield return Say("Guardian Neku", "Sebek has fallen? Then I shall be your end!");
        yield return Choose(null, "Duel");
        yield return Duel(Neku, "nekuWin", null);
    }

    private IEnumerator NekuWon()
    {
        ShowScene("Heishin's Chamber", "The Vast Shrine", new Color(0.18f, 0.0f, 0.08f, 0.7f));
        SetCast(Heishin2);
        yield return Say("Heishin", "You again! This time I hold six Millennium Items. This time you will lose everything!");
        yield return Choose(null, "Duel");
        yield return Duel(Heishin2, "heishin2Win", null);
    }

    private IEnumerator Heishin2Won()
    {
        ShowScene("Heishin's Chamber", "The Vast Shrine", new Color(0.18f, 0.0f, 0.08f, 0.7f));
        yield return Narrate("Heishin falls. The six Millennium Items he stole are yours.");
        SetCast(Seto);
        yield return Say("Seto", "With my Rod, all seven Items are together at last. Come - to the Forbidden Ruins.");
        ShowScene("Forbidden Ruins", "The final chapter", new Color(0.1f, 0.0f, 0.1f, 0.75f));
        SetCast(Seto);
        yield return Say("Seto", "Fool. I wanted the Items for myself all along! The power of DarkNite will be mine!");
        yield return Choose(null, "Duel");
        yield return Duel(Seto3, "seto3Win", null);
    }

    private IEnumerator Seto3Won()
    {
        ShowScene("Forbidden Ruins", "The final chapter", new Color(0.1f, 0.0f, 0.1f, 0.75f));
        SetCast(Seto);
        yield return Say("Seto", "I... lost. Do what you will with the Items.");
        yield return Choose(null, "Destroy Items", "Don't destroy");
        SetCast(Heishin, Seto);
        yield return Say("Heishin", "Not so fast! One move and Seto dies. The Items - hand them over!");
        do yield return Choose(null, "Hand over the Items", "Refuse"); while (choice == 1);
        yield return Say("Heishin", "At last! Rise, DarkNite! Obey your master!");
        SetCast(DarkNite);
        yield return Say("DarkNite", "Master? I serve no one. Become a card, little mage.");
        yield return Narrate("With a wave of his hand DarkNite turns Heishin into a card.");
        yield return Say("Seto", "Prince - the Millennium Card! It can seal him away. Duel him!");
        yield return Say("DarkNite", "Beat me, and I will leave this world. Ha ha ha!");
        yield return Choose(null, "Duel");
        yield return Duel(DarkNite, "darkNiteWin", null);
    }

    private IEnumerator DarkNiteWon()
    {
        ShowScene("Forbidden Ruins", "The final chapter", new Color(0.1f, 0.0f, 0.1f, 0.75f));
        SetCast(DarkNite);
        yield return Say("DarkNite", "You think a promise binds ME? Behold my true form!");
        SetCast(Nitemare);
        yield return Say("Nitemare", "I am Nitemare. Now despair!");
        yield return Choose(null, "Duel");
        yield return Duel(Nitemare, "nitemareWin", null);
    }

    private IEnumerator Ending()
    {
        CampaignState.Set("completed");
        ShowScene("Forbidden Ruins", "The end", new Color(0.15f, 0.1f, 0.0f, 0.6f));
        yield return Narrate("Nitemare screams and vanishes into the Millennium Card. Seto flees into the night.");
        yield return Narrate("The Forbidden Ruins are sealed forever, and the prince returns to the palace.");
        yield return Banner("THE END", "Long live the Pharaoh");
        yield return Credits();
        CampaignState.SaveCheckpoint();
        yield return Epilogue();
    }

    private IEnumerator Credits()
    {
        ShowScene("", "", new Color(0, 0, 0, 0.95f), false);
        string[] lines =
        {
            "YU-GI-OH!  FORBIDDEN MEMORIES",
            "a fan remake",
            "",
            "Original game  ·  Konami (1999)",
            "Card art & characters  ·  Kazuki Takahashi / Konami",
            "Game data  ·  YGOFM-gamedata, FM-Manip-Tool (MIT)",
            "",
            "Thank you for playing!"
        };
        TextMeshProUGUI t = UISkin.Text("Credits", overlay, string.Join("\n", lines), UISkin.TitleFont, 32, UISkin.TextLight);
        UISkin.Place(t.rectTransform, 0, -700, 1600, 600);
        advance = false;
        for (float y = -700; y < 700 && !advance; y += Time.deltaTime * 140f)
        {
            t.rectTransform.anchoredPosition = new Vector2(0, y);
            yield return null;
        }
        Destroy(t.gameObject);
    }

    private IEnumerator Epilogue()
    {
        ShowScene("Pharaoh's Palace", "Story complete", new Color(0.15f, 0.1f, 0.0f, 0.5f));
        yield return Narrate("The story is complete. Every duelist you beat is waiting in Free Duel.");
        yield return Choose(null, "Return to title", "Start a new story");
        if (choice == 1) { CampaignState.NewStory(); yield return Prologue(); yield break; }
        Close();
        exitToTitle?.Invoke();
    }

    // ═════════════════════════════════════════════════════════════
    //  Game over
    // ═════════════════════════════════════════════════════════════

    private IEnumerator GameOver()
    {
        ShowScene("", "", new Color(0, 0, 0, 0.9f), false);
        TextMeshProUGUI t = UISkin.Text("GameOver", overlay, "GAME OVER", UISkin.TitleFont, 110, UISkin.Bad);
        UISkin.Place(t.rectTransform, 0, 120, 1600, 140);
        t.outlineWidth = 0.15f;
        yield return new WaitForSeconds(0.6f);
        yield return Choose(CampaignState.HasSave ? "Continue from just before this duel?" : "Start the story again?",
                            "Continue", "Return to title");
        Destroy(t.gameObject);
        if (choice == 0)
        {
            if (CampaignState.HasSave) { CampaignState.LoadCheckpoint(); yield return GoToSavedPlace(); }
            else { CampaignState.NewStory(); yield return Prologue(); }
        }
        else
        {
            CampaignState.LoadCheckpoint();
            Close();
            exitToTitle?.Invoke();
        }
    }

    // ═════════════════════════════════════════════════════════════
    //  Helpers
    // ═════════════════════════════════════════════════════════════

    private static DuelistData Find(int fmId)
    {
        CardDatabase db = CardDatabase.Instance;
        if (db == null) return null;
        DuelistData d = db.duelists.FirstOrDefault(x => x != null && x.fmId == fmId);
        if (d == null) d = db.duelists.FirstOrDefault(x => x != null && x.order == fmId);
        return d;
    }

    /// Characters who never duel: always shown.
    private static Sprite NpcPortrait(string speaker)
    {
        switch (speaker)
        {
            case "Sadin": return Portraits.Npc("sadin");
            case "Shopkeeper": return Portraits.Npc("shopkeeper");
            case "Guard": return Portraits.Npc("servant");
            case "Yugi": case "Prince": case "You": return Portraits.Player();
        }
        return null;
    }

    private static DuelistData FindByName(string n)
    {
        if (string.IsNullOrEmpty(n)) return null;
        CardDatabase db = CardDatabase.Instance;
        if (db == null) return null;
        return db.duelists.FirstOrDefault(x => x != null && x.DisplayName == n);
    }
}
