using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

/// Title screen, Free Duel opponent select and access to the Deck Editor.
/// Everything is built in code - the MainMenu scene only holds this component.
public class MainMenu : MonoBehaviour
{
    private Canvas canvas;
    private RectTransform titleScreen, duelScreen;
    private DeckEditor deckEditor;
    private CampaignScreen campaign;
    private PvpScreen pvp;
    private TextMeshProUGUI footer;

    // Free duel
    private DuelistData selected;
    private TextMeshProUGUI dName, dInfo;
    private Image dPortrait;
    private RectTransform dCards;
    private Button duelButton;
    private readonly List<KeyValuePair<DuelistData, Image>> tiles = new List<KeyValuePair<DuelistData, Image>>();

    void Start()
    {
        Time.timeScale = 1f;
        WorldManager.EnsureExists();
        UISkin.EnsureEventSystem();
        if (Camera.main == null)
        {
            var cam = new GameObject("Main Camera", typeof(Camera)).GetComponent<Camera>();
            cam.tag = "MainCamera";
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.orthographic = true;
        }

        WorldManager.Instance?.EnsureFullDeck();     // old 40-card decks are topped up to 50
        canvas = UISkin.MakeCanvas("MenuCanvas", 0);
        BuildBackground();
        BuildTitle();
        BuildFreeDuel();

        deckEditor = gameObject.AddComponent<DeckEditor>();
        deckEditor.Build(canvas.transform, () => Show(titleScreen));

        pvp = gameObject.AddComponent<PvpScreen>();
        pvp.Build(canvas.transform, deckEditor, () => Show(titleScreen));

        campaign = gameObject.AddComponent<CampaignScreen>();
        campaign.Build(canvas.transform, () => Show(titleScreen), OpenDeckEditorFromStory);

        Show(titleScreen);

        // Coming back from a story duel: straight back into the story
        if (CampaignState.OpenOnMenuLoad)
        {
            CampaignState.OpenOnMenuLoad = false;
            titleScreen.gameObject.SetActive(false);
            if (CampaignState.ReturningFromDuel) campaign.Resume(); else campaign.Open();
        }
    }

    private void OpenDeckEditorFromStory(System.Action done)
    {
        titleScreen.gameObject.SetActive(false);
        duelScreen.gameObject.SetActive(false);
        deckEditor.SetBack(() =>
        {
            deckEditor.SetBack(() => Show(titleScreen));
            titleScreen.gameObject.SetActive(false);
            done?.Invoke();
        });
        deckEditor.Open();
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape) && duelScreen != null && duelScreen.gameObject.activeSelf) Show(titleScreen);
    }

    private void Show(RectTransform screen)
    {
        titleScreen.gameObject.SetActive(screen == titleScreen);
        duelScreen.gameObject.SetActive(screen == duelScreen);
        if (screen != null) deckEditor.Hide();
        if (screen != null && campaign != null && campaign.IsOpen) campaign.Close();
        if (screen != null && pvp != null && pvp.IsOpen) pvp.Close();
        if (screen == titleScreen) RefreshFooter();
        if (screen == duelScreen) RefreshTiles();
    }

    // ── Background ────────────────────────────────────────────────

    private void BuildBackground()
    {
        Image bg = UISkin.Image("Arena", canvas.transform, UISkin.Sprite("arena"), new Color(0.45f, 0.42f, 0.42f));
        UISkin.Stretch(bg.rectTransform);
        if (bg.sprite == null) bg.color = new Color(0.07f, 0.06f, 0.1f);
        Image dark = UISkin.Image("Darken", canvas.transform, UISkin.White, new Color(0.02f, 0.02f, 0.07f, 0.55f));
        UISkin.Stretch(dark.rectTransform);
        Image vig = UISkin.Image("Vignette", canvas.transform, UISkin.Sprite("vignette"), Color.white);
        UISkin.Stretch(vig.rectTransform);
    }

    // ── Title ─────────────────────────────────────────────────────

    private void BuildTitle()
    {
        titleScreen = UISkin.Rect("Title", canvas.transform);
        UISkin.Stretch(titleScreen);

        TextMeshProUGUI pre = UISkin.Text("Pre", titleScreen, "YU-GI-OH!", UISkin.TitleFont, 40, UISkin.TextLight);
        UISkin.Place(pre.rectTransform, 0, 330, 1400, 60);
        pre.characterSpacing = 24;
        TextMeshProUGUI logo = UISkin.Text("Logo", titleScreen, "FORBIDDEN MEMORIES", UISkin.TitleFont, 104, UISkin.Gold);
        UISkin.Place(logo.rectTransform, 0, 240, 1800, 130);
        logo.fontStyle = FontStyles.Bold;
        logo.enableVertexGradient = true;
        logo.colorGradient = new VertexGradient(new Color(1f, 0.93f, 0.65f), new Color(1f, 0.93f, 0.65f),
                                                new Color(0.8f, 0.55f, 0.18f), new Color(0.8f, 0.55f, 0.18f));
        logo.outlineWidth = 0.12f;
        logo.outlineColor = new Color32(40, 20, 0, 255);
        TextMeshProUGUI sub = UISkin.Text("Sub", titleScreen, "REMASTERED", UISkin.TitleFont, 30, UISkin.TextDim);
        UISkin.Place(sub.rectTransform, 0, 162, 1000, 40);
        sub.characterSpacing = 40;

        string[] labels = { "CAMPAIGN", "FREE DUEL", "DUEL A FRIEND", "DECK EDITOR", "NEW GAME", "QUIT" };
        float y = 70;
        foreach (string l in labels)
        {
            string label = l;
            UISkin.ButtonStyle style = label == "CAMPAIGN" ? UISkin.ButtonStyle.Gold
                                     : label == "QUIT" ? UISkin.ButtonStyle.Gray : UISkin.ButtonStyle.Blue;
            Button b = UISkin.Button(label, titleScreen, style, () => OnTitleButton(label), 30);
            UISkin.Place((RectTransform)b.transform, 0, y, 440, 70);
            y -= 84;
        }

        footer = UISkin.Text("Footer", titleScreen, "", UISkin.BodyFont, 22, UISkin.TextDim);
        UISkin.Place(footer.rectTransform, 0, -490, 1600, 40);
    }

    private void RefreshFooter()
    {
        WorldManager wm = WorldManager.Instance;
        if (wm == null || footer == null) return;
        int beaten = wm.allDuelists.Count(d => d != null && d.isDefeated && d.fmId > 0);
        int total = wm.allDuelists.Count(d => d != null && d.fmId > 0);
        int unique = wm.collection.Distinct().Count();
        footer.text = $"Starchips  <color=#F2CC73><b>{wm.starChips}</b></color>      ·      " +
                      $"Cards  <b>{wm.collection.Count}</b>  ({unique} different)      ·      " +
                      $"Duelists beaten  <b>{beaten}/{total}</b>      ·      Record  <b>{wm.wins}W - {wm.losses}L</b>";
    }

    private void OnTitleButton(string label)
    {
        switch (label)
        {
            case "FREE DUEL": Show(duelScreen); break;
            case "DUEL A FRIEND":
                titleScreen.gameObject.SetActive(false);
                duelScreen.gameObject.SetActive(false);
                pvp.Open();
                break;
            case "CAMPAIGN":
                titleScreen.gameObject.SetActive(false);
                duelScreen.gameObject.SetActive(false);
                campaign.Open();
                break;
            case "DECK EDITOR":
                titleScreen.gameObject.SetActive(false);
                duelScreen.gameObject.SetActive(false);
                deckEditor.Open();
                break;
            case "NEW GAME": ConfirmNewGame(); break;
            case "QUIT":
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
                break;
        }
    }

    private void ConfirmNewGame()
    {
        RectTransform root = UISkin.Rect("Confirm", canvas.transform);
        UISkin.Stretch(root);
        Image dim = UISkin.Image("Dim", root, UISkin.White, new Color(0, 0, 0, 0.7f), true);
        UISkin.Stretch(dim.rectTransform);
        Image box = UISkin.Panel9("Box", root, UISkin.Panel);
        UISkin.Place(box.rectTransform, 0, 0, 640, 300);
        TextMeshProUGUI t = UISkin.Text("T", box.transform, "START A NEW GAME?", UISkin.TitleFont, 32, UISkin.Gold);
        UISkin.Place(t.rectTransform, 0, 90, 600, 50);
        TextMeshProUGUI b = UISkin.Text("B", box.transform, "Your cards, deck, starchips and progress will be erased.\nYou'll get a new random 50-card starter deck.",
                                        UISkin.BodyFont, 20, UISkin.TextLight);
        UISkin.Place(b.rectTransform, 0, 20, 580, 70);
        Button yes = UISkin.Button("ERASE & START", box.transform, UISkin.ButtonStyle.Red, () =>
        {
            WorldManager.Instance.NewGame();
            Destroy(root.gameObject);
            RefreshFooter();
        }, 22);
        UISkin.Place((RectTransform)yes.transform, -140, -90, 250, 56);
        Button no = UISkin.Button("CANCEL", box.transform, UISkin.ButtonStyle.Gray, () => Destroy(root.gameObject), 22);
        UISkin.Place((RectTransform)no.transform, 140, -90, 250, 56);
    }

    // ── Free Duel ─────────────────────────────────────────────────

    private void BuildFreeDuel()
    {
        duelScreen = UISkin.Rect("FreeDuel", canvas.transform);
        UISkin.Stretch(duelScreen);

        TextMeshProUGUI title = UISkin.Text("Title", duelScreen, "FREE DUEL", UISkin.TitleFont, 56, UISkin.Gold);
        UISkin.Place(title.rectTransform, -300, 470, 1100, 80);
        TextMeshProUGUI hint = UISkin.Text("Hint", duelScreen, "Duelists you beat in the Campaign join Free Duel.", UISkin.BodyFont, 20, UISkin.TextDim);
        UISkin.Place(hint.rectTransform, -300, 420, 1100, 30);

        BattleBoard.MakeScroll(duelScreen, new Vector2(-300, -30), new Vector2(1180, 860), out RectTransform content);
        GridLayoutGroup grid = content.gameObject.AddComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(214, 230);
        grid.spacing = new Vector2(16, 16);
        grid.padding = new RectOffset(16, 16, 16, 16);
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        CardDatabase db = CardDatabase.Instance;
        List<DuelistData> list = db != null ? db.DuelistsInOrder() : new List<DuelistData>();
        foreach (DuelistData d in list) MakeTile(content, d);

        // Detail panel
        Image panel = UISkin.Panel9("Detail", duelScreen, UISkin.Panel);
        UISkin.Place(panel.rectTransform, 610, -30, 560, 860);
        dPortrait = UISkin.Image("Portrait", panel.transform, UISkin.Sprite("avatar"), Color.white);
        UISkin.Place(dPortrait.rectTransform, 0, 310, 180, 180);
        dPortrait.preserveAspect = true;
        dName = UISkin.Text("Name", panel.transform, "", UISkin.TitleFont, 38, UISkin.Gold);
        UISkin.Place(dName.rectTransform, 0, 185, 520, 50);
        dName.enableAutoSizing = true; dName.fontSizeMin = 18; dName.fontSizeMax = 38;
        dInfo = UISkin.Text("Info", panel.transform, "", UISkin.BodyFont, 20, UISkin.TextLight);
        UISkin.Place(dInfo.rectTransform, 0, 100, 520, 130);
        dInfo.enableAutoSizing = true; dInfo.fontSizeMin = 12; dInfo.fontSizeMax = 20;
        TextMeshProUGUI sig = UISkin.Text("SigTitle", panel.transform, "SIGNATURE CARDS", UISkin.TitleFont, 18, UISkin.TextDim);
        UISkin.Place(sig.rectTransform, 0, 40, 520, 26);
        dCards = UISkin.Rect("Cards", panel.transform);
        UISkin.Place(dCards, 0, -110, 520, 260);

        duelButton = UISkin.Button("DUEL!", panel.transform, UISkin.ButtonStyle.Gold, () =>
        {
            if (selected != null && WorldManager.Instance.IsUnlocked(selected))
            {
                WorldManager.Instance.EnsureFullDeck();
                GameFlow.StartFreeDuel(selected);
            }
        }, 34);
        UISkin.Place((RectTransform)duelButton.transform, 0, -310, 360, 76);
        Button back = UISkin.Button("BACK", panel.transform, UISkin.ButtonStyle.Gray, () => Show(titleScreen), 22);
        UISkin.Place((RectTransform)back.transform, 0, -390, 200, 50);

        if (list.Count > 0) Select(list[0]);
        if (list.Count == 0)
        {
            dName.text = "No duelists";
            dInfo.text = "Run  YuGiOh > Import Card Database  in the Unity menu.";
        }
    }

    private void MakeTile(Transform parent, DuelistData d)
    {
        Image tile = UISkin.Panel9("Tile_" + d.DisplayName, parent, UISkin.PanelDark);
        tile.gameObject.AddComponent<HoverScale>().scale = 1.04f;
        Image av = UISkin.Image("Avatar", tile.transform, UISkin.Sprite("avatar"), Color.white);
        UISkin.Place(av.rectTransform, 0, 30, 120, 120);
        Portraits.Apply(av, Portraits.Shown(d), Color.Lerp(d.themeColor, Color.white, 0.3f));
        TextMeshProUGUI num = UISkin.Text("Num", tile.transform, $"#{d.order:00}", UISkin.TitleFont, 16, UISkin.TextDim, TextAlignmentOptions.Left);
        UISkin.Place(num.rectTransform, -70, 96, 60, 22);
        TextMeshProUGUI n = UISkin.Text("Name", tile.transform, d.DisplayName, UISkin.TitleFont, 20, UISkin.TextLight);
        UISkin.Place(n.rectTransform, 0, -62, 196, 50);
        n.enableAutoSizing = true; n.fontSizeMin = 12; n.fontSizeMax = 20;
        TextMeshProUGUI st = UISkin.Text("Status", tile.transform, "", UISkin.BoldFont, 16, UISkin.Good);
        UISkin.Place(st.rectTransform, 0, -96, 196, 22);
        Image lockImg = UISkin.Image("Lock", tile.transform, UISkin.White, new Color(0, 0, 0, 0.6f));
        UISkin.Stretch(lockImg.rectTransform, 4, 4);
        TextMeshProUGUI lockT = UISkin.Text("LockText", lockImg.transform, "LOCKED", UISkin.TitleFont, 22, UISkin.TextDim);
        UISkin.Stretch(lockT.rectTransform);

        PointerRelay pr = tile.gameObject.AddComponent<PointerRelay>();
        pr.onLeftClick = () => Select(d);
        tiles.Add(new KeyValuePair<DuelistData, Image>(d, tile));
    }

    private void RefreshTiles()
    {
        WorldManager wm = WorldManager.Instance;
        foreach (var kv in tiles)
        {
            bool unlocked = wm == null || wm.IsUnlocked(kv.Key);
            kv.Value.transform.Find("Lock").gameObject.SetActive(!unlocked);
            Vector2Int rec = wm != null ? wm.RecordFor(kv.Key) : Vector2Int.zero;
            kv.Value.transform.Find("Status").GetComponent<TextMeshProUGUI>().text =
                unlocked ? $"WIN {rec.x}  LOSS {rec.y}" : "";
            kv.Value.sprite = kv.Key == selected ? UISkin.PanelLight : UISkin.PanelDark;
            Transform avt = kv.Value.transform.Find("Avatar");
            if (avt != null) Portraits.Apply(avt.GetComponent<Image>(), Portraits.Shown(kv.Key), Color.Lerp(kv.Key.themeColor, Color.white, 0.3f));
        }
        if (selected != null) Select(selected);
    }

    private void Select(DuelistData d)
    {
        selected = d;
        WorldManager wm = WorldManager.Instance;
        bool unlocked = wm == null || wm.IsUnlocked(d);
        foreach (var kv in tiles) kv.Value.sprite = kv.Key == d ? UISkin.PanelLight : UISkin.PanelDark;

        Portraits.Apply(dPortrait, Portraits.Shown(d), Color.Lerp(d.themeColor, Color.white, 0.3f));
        dName.text = d.DisplayName;
        string[] levels = { "Beginner", "Normal", "Expert" };
        string level = levels[Mathf.Clamp(d.aiLevel, 1, 3) - 1];
        Vector2Int rec = wm != null ? wm.RecordFor(d) : Vector2Int.zero;
        string extra = d.homeTerrain != null ? $"   ·   Field: <color=#9CFFB0>{d.homeTerrain.CleanName}</color>" : "";
        if (d.copiesPlayerDeck) extra += "\n<color=#FFCF7A>Duels with a copy of YOUR deck</color>";
        if (d.aiSeesHidden) extra += "\n<color=#FF9A8A>Sees your face-down cards</color>";
        dInfo.text = $"Duelist #{d.order:00}   ·   {level}{extra}\n" +
                     (unlocked ? $"WIN {rec.x}   LOSS {rec.y}" : "<color=#FF8A80>Locked - beat this duelist in the Campaign</color>") +
                     $"\n<i><color=#B0B0C0>\"{d.greetingLine}\"</color></i>";

        foreach (Transform c in dCards) Destroy(c.gameObject);
        var top = d.deckPool.Where(e => e.card != null && e.card.IsMonster)
                            .OrderByDescending(e => e.card.atk * 0.6f + e.weight * 4f).Take(4).ToList();
        for (int i = 0; i < top.Count; i++)
        {
            CardFace cf = CardFace.Create(dCards, top[i].card, 118);
            ((RectTransform)cf.transform).anchoredPosition = new Vector2(-195 + i * 130, 0);
        }
        duelButton.interactable = unlocked;
    }
}
