using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// Forbidden Memories style deck builder: the Trunk (all your cards) on the
/// left, your 50-card Deck on the right. Click to move cards between them.
public class DeckEditor : MonoBehaviour
{
    private RectTransform root, trunkContent, deckContent;
    private CardFace preview;
    private TextMeshProUGUI previewInfo, deckTitle, deckStats, trunkTitle;
    private Action onBack;
    private List<CardData> deck = new List<CardData>();
    private readonly Dictionary<CardData, TextMeshProUGUI> trunkBadges = new Dictionary<CardData, TextMeshProUGUI>();
    private readonly Dictionary<CardData, CardFace> trunkFaces = new Dictionary<CardData, CardFace>();

    private enum Filter { All, Monster, Magic, Trap }
    private enum Sort { Attack, Defense, Type, Name, Number }
    private Filter filter = Filter.All;
    private Sort sort = Sort.Attack;
    private readonly List<KeyValuePair<Button, Filter>> filterButtons = new List<KeyValuePair<Button, Filter>>();
    private Button sortButton;

    const int DeckSize = CardDatabase.StandardDeckSize, MaxCopies = 3;

    // Free mode ("Duel a Friend"): every card in the game is available, the button says READY
    private bool freeMode;
    private Action<List<CardData>> onReady;
    private Action savedBack;

    /// Leaves free mode (restores the normal BACK target).
    public void ExitFree()
    {
        if (!freeMode) return;
        freeMode = false;
        onBack = savedBack;
        Hide();
    }
    private Button saveButton;
    private TextMeshProUGUI titleText;

    private IEnumerable<CardData> Pool()
    {
        if (freeMode)
        {
            CardDatabase db = CardDatabase.Instance;
            return db != null ? db.cards.Where(c => c != null && c.fmId > 0) : Enumerable.Empty<CardData>();
        }
        WorldManager wm = WorldManager.Instance;
        return wm != null ? wm.collection.Where(c => c != null).Distinct() : Enumerable.Empty<CardData>();
    }

    private int Owned(CardData c)
    {
        if (freeMode) return MaxCopiesOf(c);
        WorldManager wm = WorldManager.Instance;
        return wm != null ? wm.CountInCollection(c) : 0;
    }

    /// Build a deck from ALL cards (online duels). onReady gets the finished 50-card deck.
    public void OpenFree(List<CardData> start, Action<List<CardData>> ready, Action back)
    {
        if (!freeMode) savedBack = onBack;
        freeMode = true;
        onReady = ready;
        onBack = back;
        deck = start != null ? start.Where(c => c != null).Take(DeckSize).ToList() : new List<CardData>();
        if (titleText != null) titleText.text = "BUILD YOUR DUEL DECK";
        if (saveButton != null) UISkin.SetButtonLabel(saveButton, "READY!");
        root.gameObject.SetActive(true);
        RebuildTrunk();
        RefreshAll();
        ShowPreview(deck.Count > 0 ? deck[0] : null);
    }

    // FM: the five Forbidden One pieces are limited to one copy each
    private static int MaxCopiesOf(CardData c) => c != null && c.fmId >= 17 && c.fmId <= 21 ? 1 : MaxCopies;

    public void Build(Transform canvas, Action back)
    {
        onBack = back;
        root = UISkin.Rect("DeckEditor", canvas);
        UISkin.Stretch(root);

        TextMeshProUGUI title = UISkin.Text("Title", root, "DECK EDITOR", UISkin.TitleFont, 52, UISkin.Gold);
        titleText = title;
        UISkin.Place(title.rectTransform, 0, 482, 1000, 70);

        // Preview (left)
        Image pv = UISkin.Panel9("Preview", root, UISkin.Panel);
        UISkin.Place(pv.rectTransform, -760, -20, 360, 900);
        preview = CardFace.Create(pv.transform, null, 300);
        ((RectTransform)preview.transform).anchoredPosition = new Vector2(0, 170);
        previewInfo = UISkin.Text("Info", pv.transform, "", UISkin.BodyFont, 19, UISkin.TextLight, TextAlignmentOptions.TopLeft);
        UISkin.Place(previewInfo.rectTransform, 0, -250, 320, 330);

        // Trunk (centre)
        Image trunk = UISkin.Panel9("Trunk", root, UISkin.PanelDark);
        UISkin.Place(trunk.rectTransform, -50, -20, 1020, 900);
        trunkTitle = UISkin.Text("TrunkTitle", trunk.transform, "TRUNK", UISkin.TitleFont, 26, UISkin.Gold, TextAlignmentOptions.Left);
        UISkin.Place(trunkTitle.rectTransform, -300, 412, 380, 40);

        float fx = 30;
        foreach (Filter f in new[] { Filter.All, Filter.Monster, Filter.Magic, Filter.Trap })
        {
            Filter cap = f;
            Button b = UISkin.Button(f.ToString().ToUpperInvariant(), trunk.transform, UISkin.ButtonStyle.Gray, () => { filter = cap; RebuildTrunk(); }, 16);
            UISkin.Place((RectTransform)b.transform, fx, 412, 104, 38);
            filterButtons.Add(new KeyValuePair<Button, Filter>(b, f));
            fx += 112;
        }
        sortButton = UISkin.Button("SORT: ATK", trunk.transform, UISkin.ButtonStyle.Blue, CycleSort, 16);
        RectTransform sbr = (RectTransform)sortButton.transform;
        sbr.anchorMin = sbr.anchorMax = new Vector2(0.5f, 0.5f);
        sbr.anchoredPosition = new Vector2(30 + 4 * 112 + 20, 412);
        sbr.sizeDelta = new Vector2(150, 38);

        BattleBoard.MakeScroll(trunk.transform, new Vector2(0, -24), new Vector2(980, 820), out trunkContent);
        GridLayoutGroup grid = trunkContent.gameObject.AddComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(140, 204);
        grid.spacing = new Vector2(16, 34);
        grid.padding = new RectOffset(14, 14, 14, 30);
        trunkContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // Deck (right)
        Image dk = UISkin.Panel9("Deck", root, UISkin.Panel);
        UISkin.Place(dk.rectTransform, 755, 40, 380, 780);
        deckTitle = UISkin.Text("DeckTitle", dk.transform, "", UISkin.TitleFont, 28, UISkin.Gold);
        UISkin.Place(deckTitle.rectTransform, 0, 355, 360, 40);
        deckStats = UISkin.Text("DeckStats", dk.transform, "", UISkin.BodyFont, 17, UISkin.TextDim);
        UISkin.Place(deckStats.rectTransform, 0, 322, 360, 26);
        BattleBoard.MakeScroll(dk.transform, new Vector2(0, -24), new Vector2(350, 680), out deckContent);
        VerticalLayoutGroup v = deckContent.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing = 4; v.padding = new RectOffset(6, 6, 6, 6);
        v.childControlHeight = false; v.childControlWidth = true; v.childForceExpandHeight = false;
        deckContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        Button save = UISkin.Button("SAVE DECK", root, UISkin.ButtonStyle.Gold, Save, 22);
        saveButton = save;
        UISkin.Place((RectTransform)save.transform, 660, -400, 190, 56);
        Button auto = UISkin.Button("AUTO BUILD", root, UISkin.ButtonStyle.Blue, AutoBuild, 18);
        UISkin.Place((RectTransform)auto.transform, 855, -400, 180, 56);
        Button clear = UISkin.Button("CLEAR", root, UISkin.ButtonStyle.Gray, () => { deck.Clear(); RefreshAll(); }, 18);
        UISkin.Place((RectTransform)clear.transform, 660, -466, 190, 50);
        Button backBtn = UISkin.Button("BACK", root, UISkin.ButtonStyle.Gray, () => { Hide(); onBack?.Invoke(); }, 18);
        UISkin.Place((RectTransform)backBtn.transform, 855, -466, 180, 50);

        root.gameObject.SetActive(false);
    }

    /// Where BACK goes (the title screen, or the story's card shop).
    public void SetBack(Action back) => onBack = back;

    public void Open()
    {
        freeMode = false;
        if (titleText != null) titleText.text = "DECK EDITOR";
        if (saveButton != null) UISkin.SetButtonLabel(saveButton, "SAVE DECK");
        WorldManager wm = WorldManager.Instance;
        if (wm != null) wm.EnsureFullDeck();
        deck = wm != null ? new List<CardData>(wm.activeDeck) : new List<CardData>();
        root.gameObject.SetActive(true);
        RebuildTrunk();
        RefreshAll();
        ShowPreview(deck.Count > 0 ? deck[0] : null);
    }

    public void Hide()
    {
        if (root != null) root.gameObject.SetActive(false);
    }

    void Update()
    {
        if (root != null && root.gameObject.activeSelf && Input.GetKeyDown(KeyCode.Escape)) { Hide(); onBack?.Invoke(); }
    }

    // ── Trunk ─────────────────────────────────────────────────────

    private void CycleSort()
    {
        sort = (Sort)(((int)sort + 1) % 5);
        string[] names = { "ATK", "DEF", "TYPE", "NAME", "No." };
        UISkin.SetButtonLabel(sortButton, "SORT: " + names[(int)sort]);
        RebuildTrunk();
    }

    private void RebuildTrunk()
    {
        foreach (Transform c in trunkContent) Destroy(c.gameObject);
        trunkBadges.Clear();
        trunkFaces.Clear();
        foreach (var kv in filterButtons)
            kv.Key.GetComponent<Image>().sprite = UISkin.Sprite(kv.Value == filter ? "btn_gold" : "btn_gray", 14);

        IEnumerable<CardData> owned = Pool();
        switch (filter)
        {
            case Filter.Monster: owned = owned.Where(c => c.IsMonster); break;
            case Filter.Magic: owned = owned.Where(c => c.cardType == CardType.Spell); break;
            case Filter.Trap: owned = owned.Where(c => c.cardType == CardType.Trap); break;
        }
        switch (sort)
        {
            case Sort.Attack: owned = owned.OrderByDescending(c => c.IsMonster ? c.atk : -1).ThenBy(c => c.CleanName); break;
            case Sort.Defense: owned = owned.OrderByDescending(c => c.IsMonster ? c.def : -1).ThenBy(c => c.CleanName); break;
            case Sort.Type: owned = owned.OrderBy(c => c.cardType).ThenBy(c => c.monsterType).ThenByDescending(c => c.atk); break;
            case Sort.Name: owned = owned.OrderBy(c => c.CleanName); break;
            default: owned = owned.OrderBy(c => c.fmId > 0 ? c.fmId : 9999); break;
        }

        int distinct = 0;
        foreach (CardData c in owned)
        {
            distinct++;
            CardData cap = c;
            CardFace cf = CardFace.Create(trunkContent, c, 140);
            Image hit = cf.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            cf.gameObject.AddComponent<HoverScale>().scale = 1.06f;
            PointerRelay pr = cf.gameObject.AddComponent<PointerRelay>();
            pr.onEnter = () => ShowPreview(cap);
            pr.onLeftClick = () => Add(cap);
            pr.onRightClick = () => Remove(cap);

            Image bb = UISkin.Image("BadgeBg", cf.transform, UISkin.Sprite("panel_dark", 26), Color.white);
            bb.type = Image.Type.Sliced;
            RectTransform br = bb.rectTransform;
            br.anchorMin = new Vector2(0, 0); br.anchorMax = new Vector2(1, 0);
            br.pivot = new Vector2(0.5f, 1f);
            br.anchoredPosition = new Vector2(0, -2); br.sizeDelta = new Vector2(0, 28);
            TextMeshProUGUI badge = UISkin.Text("Badge", bb.transform, "", UISkin.BoldFont, 16, UISkin.TextLight);
            UISkin.Stretch(badge.rectTransform);
            trunkBadges[c] = badge;
            trunkFaces[c] = cf;
        }
        trunkTitle.text = $"TRUNK  <size=70%><color=#A0A0B0>{distinct} cards</color></size>";
        RefreshBadges();
    }

    private void RefreshBadges()
    {
        foreach (var kv in trunkBadges)
        {
            int owned = Owned(kv.Key);
            int inDeck = deck.Count(c => c == kv.Key);
            kv.Value.text = freeMode ? $"In deck <color=#F2CC73>{inDeck}</color> / max {owned}"
                                     : $"In deck <color=#F2CC73>{inDeck}</color> / own {owned}";
            trunkFaces[kv.Key].SetDimmed(inDeck >= Mathf.Min(owned, MaxCopiesOf(kv.Key)));
        }
    }

    // ── Deck list ─────────────────────────────────────────────────

    private void RefreshDeck()
    {
        foreach (Transform c in deckContent) Destroy(c.gameObject);
        var sorted = deck.GroupBy(c => c).OrderBy(g => g.Key.cardType).ThenByDescending(g => g.Key.atk).ToList();
        foreach (var g in sorted)
        {
            CardData c = g.Key;
            Image row = UISkin.Image("Row", deckContent, UISkin.Sprite("panel_dark", 26), Color.white, true);
            row.type = Image.Type.Sliced;
            row.rectTransform.sizeDelta = new Vector2(330, 40);
            Image icon = UISkin.Image("Icon", row.transform, UISkin.AttributeIcon(c), Color.white);
            UISkin.Place(icon.rectTransform, -145, 0, 28, 28);
            icon.preserveAspect = true;
            icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            TextMeshProUGUI n = UISkin.Text("Name", row.transform, $"{c.CleanName}", UISkin.BodyFont, 17, UISkin.TextLight, TextAlignmentOptions.Left);
            UISkin.Place(n.rectTransform, -10, 0, 230, 34);
            n.textWrappingMode = TextWrappingModes.NoWrap;
            TextMeshProUGUI s = UISkin.Text("Stat", row.transform, c.IsMonster ? c.atk.ToString() : c.TypeLine, UISkin.BoldFont, 16, UISkin.Gold, TextAlignmentOptions.Right);
            UISkin.Place(s.rectTransform, 110, 0, 70, 34);
            TextMeshProUGUI x = UISkin.Text("Count", row.transform, "x" + g.Count(), UISkin.BoldFont, 17, UISkin.TextLight, TextAlignmentOptions.Right);
            UISkin.Place(x.rectTransform, 148, 0, 30, 34);

            PointerRelay pr = row.gameObject.AddComponent<PointerRelay>();
            pr.onEnter = () => ShowPreview(c);
            pr.onLeftClick = () => Remove(c);
            pr.onRightClick = () => Remove(c);
        }

        deckTitle.text = $"DECK  <color={(deck.Count == DeckSize ? "#7CFF8A" : "#FF8A80")}>{deck.Count}/{DeckSize}</color>";
        int monsters = deck.Count(c => c.IsMonster);
        float avg = monsters > 0 ? (float)deck.Where(c => c.IsMonster).Average(c => c.atk) : 0;
        deckStats.text = $"Monsters {monsters} · Magic {deck.Count(c => c.cardType == CardType.Spell)} · Traps {deck.Count(c => c.cardType == CardType.Trap)} · Avg ATK {avg:0}";
    }

    private void RefreshAll()
    {
        RefreshDeck();
        RefreshBadges();
    }

    // ── Actions ───────────────────────────────────────────────────

    private void Add(CardData c)
    {
        int inDeck = deck.Count(x => x == c);
        if (deck.Count >= DeckSize) { Flash($"Deck is full ({DeckSize})."); return; }
        if (inDeck >= MaxCopiesOf(c)) { Flash(MaxCopiesOf(c) == 1 ? "Only 1 copy of each Exodia piece." : "Max 3 copies of a card."); return; }
        if (inDeck >= Owned(c)) { Flash("You don't own more copies."); return; }
        deck.Add(c);
        RefreshAll();
    }

    private void Remove(CardData c)
    {
        if (deck.Remove(c)) RefreshAll();
    }

    private void AutoBuild()
    {
        var pool = new List<CardData>();
        foreach (CardData c in Pool())
            for (int i = 0; i < Mathf.Min(MaxCopiesOf(c), Owned(c)); i++) pool.Add(c);

        Func<CardData, float> value = c =>
        {
            if (c.IsMonster) return c.atk + c.def * 0.25f;
            switch (c.spellEffect)
            {
                case SpellEffect.DestroyAllEnemyMonsters: return 5000;
                case SpellEffect.DestroyEnemyAtkAtLeast: return 3500;
                case SpellEffect.PreventEnemyAttacks: return 3000;
                case SpellEffect.Equip: return c.effectValue >= 1000 ? 2600 : 1500;
                case SpellEffect.Field: return 1400;
                case SpellEffect.DestroyAllMonsters: return 1500;
                case SpellEffect.Ritual: return 0;
                default: return c.cardType == CardType.Trap ? (c.trapEffect == TrapEffect.None ? 0 : 1500 + c.effectValue * 0.5f) : 600;
            }
        };
        int magicSlots = 10;
        var magic = pool.Where(c => !c.IsMonster).OrderByDescending(value).Take(magicSlots).Where(c => value(c) > 0).ToList();
        var monsters = pool.Where(c => c.IsMonster).OrderByDescending(value).Take(DeckSize - magic.Count).ToList();
        deck = monsters.Concat(magic).ToList();
        if (deck.Count < DeckSize)
            deck.AddRange(pool.Except(deck).Take(DeckSize - deck.Count));
        RefreshAll();
    }

    private void Save()
    {
        if (deck.Count != DeckSize) { Flash($"A deck needs exactly {DeckSize} cards (now {deck.Count})."); return; }
        if (freeMode) { onReady?.Invoke(new List<CardData>(deck)); return; }
        WorldManager wm = WorldManager.Instance;
        wm.activeDeck = new List<CardData>(deck);
        wm.SaveProgress();
        Flash("Deck saved!", true);
    }

    private void ShowPreview(CardData c)
    {
        preview.Show(c);
        previewInfo.text = c == null ? "<color=#9A9AA8>Left-click a card to add it.\nRight-click (or click in the deck list) to remove it.</color>"
                                     : BattleBoard.InfoText(c, GuardianStar.None, 0, "") + "\n\n<color=#C8C8D0>" + c.description + "</color>";
    }

    private void Flash(string msg, bool good = false)
    {
        StartCoroutine(FlashRoutine(msg, good));
    }

    private System.Collections.IEnumerator FlashRoutine(string msg, bool good)
    {
        TextMeshProUGUI t = UISkin.Text("Flash", root, msg, UISkin.TitleFont, 30, good ? UISkin.Good : UISkin.Bad);
        UISkin.Place(t.rectTransform, 0, 0, 1000, 60);
        t.outlineWidth = 0.2f; t.outlineColor = new Color32(0, 0, 0, 255);
        yield return new WaitForSeconds(1.3f);
        Destroy(t.gameObject);
    }
}
