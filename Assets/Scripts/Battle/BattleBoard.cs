using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// Builds the duel screen in code (1920x1080 reference, scales to any screen):
///   * arena background, field mat, 5+5 zones per side, deck / graveyard piles, field slot
///   * left: opponent panel, big card preview, player panel
///   * right: turn/phase, Battle / End Turn, duel log, actions
///   * overlays: turn banners, fusion reveal, attack / destroy animations,
///     damage numbers, graveyard viewer, card picker, duelist dialogue, results.
/// Existing scene objects (zones, hands, managers) are re-used and repositioned.
public class BattleBoard : MonoBehaviour
{
    public static BattleBoard Instance;

    // ── Layout constants (pixels, origin = screen centre) ─────────
    public const float SlotW = 118f, SlotH = 172f;
    static readonly float[] ColX = { -272f, -136f, 0f, 136f, 272f };
    const float EnemyST = 372f, EnemyM = 190f, PlayerM = -30f, PlayerST = -212f;
    const float PileX = 452f;
    const float LeftX = -775f, RightX = 775f, PanelW = 330f;

    // ── Built objects ─────────────────────────────────────────────
    private BattleManager bm;
    private Canvas canvas;
    private RectTransform bgLayer, boardLayer, hudLayer, fxLayer, modalLayer;
    public RectTransform LogContainer { get; private set; }
    public RectTransform ActionContainer { get; private set; }
    public RectTransform ModalLayer => modalLayer;
    public RectTransform FxLayer => fxLayer;

    private SidePanel enemyPanel, playerPanel;
    private CardFace previewCard;
    private TextMeshProUGUI previewInfo, turnText, phaseText, fieldLabel;
    private Image phasePanel;
    private Button battleButton, endTurnButton;
    private Pile playerDeckPile, enemyDeckPile, playerGY, enemyGY;
    private CardFace fieldCard;
    private CanvasGroup previewGroup;

    private int shownPlayerLP = -1, shownEnemyLP = -1;
    private float lpTimer;

    public bool IsAnimating => animating > 0;
    private int animating;

    // ── Setup ─────────────────────────────────────────────────────

    void Awake()
    {
        Instance = this;
        bm = GetComponent<BattleManager>();
    }

    private bool built;

    void Start() => EnsureBuilt();

    public void EnsureBuilt()
    {
        if (built) return;
        built = true;
        if (bm == null || bm.playerHand == null || bm.playerHand.handContainer == null) return;
        canvas = bm.playerHand.handContainer.GetComponentInParent<Canvas>().rootCanvas;
        DestroyEditorPreviews(canvas.transform);

        CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler == null) scaler = canvas.gameObject.AddComponent<CanvasScaler>();
        UISkin.ConfigureScaler(scaler);

        HideLegacy();
        BuildLayers();
        BuildBackground();
        LayoutField();
        foreach (var n in new[] { "PlayerMonsterZones", "PlayerSpellZones", "EnemyMonsterZones", "EnemySpellZones" })
        {
            Transform t = FindDeep(canvas.transform, n);
            if (t != null && t.childCount == 0) t.gameObject.SetActive(false);
        }
        BuildLeftPanel();
        BuildRightPanel();
        BuildLPPlates();
        PinPanelsToScreenEdges();

        // Existing scene objects go between the board and the HUD
        hudLayer.SetAsLastSibling();
        fxLayer.SetAsLastSibling();
        modalLayer.SetAsLastSibling();
    }

    // ── Editor preview ────────────────────────────────────────────
    // In the Unity editor (before pressing Play) the scene shows a copy of the duel board,
    // built by this same code, so the scene looks the same before and after Play.
    // The copy is never saved into the scene and is removed when Play starts.

    public const string PreviewName = "Duel Board Preview (editor only)";
    private bool previewMode;
    private RectTransform previewRoot;

    public static void BuildEditorPreview(BattleManager manager)
    {
        if (Application.isPlaying || manager == null || manager.playerHand == null ||
            manager.playerHand.handContainer == null || manager.field == null) return;
        Canvas c = manager.playerHand.handContainer.GetComponentInParent<Canvas>();
        if (c == null) return;
        Canvas root = c.rootCanvas;
        DestroyEditorPreviews(root.transform);

        // Same reference resolution as in play mode
        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        if (scaler != null) UISkin.ConfigureScaler(scaler);

        var host = new GameObject("BoardPreviewBuilder");
        host.hideFlags = HideFlags.HideAndDontSave;
        BattleBoard b = host.AddComponent<BattleBoard>();
        try
        {
            b.bm = manager;
            b.canvas = root;
            b.previewMode = true;
            b.previewRoot = UISkin.Rect(PreviewName, root.transform);
            UISkin.Stretch(b.previewRoot);
            b.previewRoot.SetAsLastSibling();         // covers the old editor-only layout
            b.BuildLayers();
            b.BuildBackground();
            b.LayoutField();
            b.BuildLeftPanel();
            b.BuildRightPanel();
            b.BuildLPPlates();
            b.PinPanelsToScreenEdges();
            b.PreviewHud();
            foreach (var g in b.previewRoot.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
            foreach (var t in b.previewRoot.GetComponentsInChildren<Transform>(true))
                t.gameObject.hideFlags = HideFlags.DontSave | HideFlags.NotEditable;
        }
        finally
        {
            DestroyImmediate(host);
        }
    }

    public static void DestroyEditorPreviews(Transform canvasRoot)
    {
        if (canvasRoot == null) return;
        var doomed = new List<GameObject>();
        foreach (Transform t in canvasRoot) if (t.name == PreviewName) doomed.Add(t.gameObject);
        foreach (var g in doomed)
        {
            if (Application.isPlaying) Destroy(g); else DestroyImmediate(g);
        }
    }

    /// Fill the static HUD with what the first turn shows.
    private void PreviewHud()
    {
        turnText.text = "TURN 1  ·  YOUR TURN";
        phaseText.text = PhaseName(GameState.PlayerMainPhase);
        phaseText.color = UISkin.Gold;
        battleButton.gameObject.SetActive(false);
        endTurnButton.gameObject.SetActive(false);
        int lp = bm.maxLP > 0 ? bm.maxLP : 8000;
        playerPanel.SetLP(lp); enemyPanel.SetLP(lp);
        playerPlate.SetLP(lp); enemyPlate.SetLP(lp);
        playerPanel.SetCounts(bm.deckSize, 0); enemyPanel.SetCounts(bm.deckSize, 0);
        playerPanel.SetActiveTurn(true); enemyPanel.SetActiveTurn(false);
        playerDeckPile.SetCount(bm.deckSize, null); enemyDeckPile.SetCount(bm.deckSize, null);
        playerGY.SetCount(0, null); enemyGY.SetCount(0, null);
    }

    private void HideLegacy()
    {
        string[] names = { "PlayerLP_Text", "EnemyLP_Text", "PlayerLP_Bar", "EnemyLP_Bar", "PhaseUI", "PhaseBanner",
                           "DirectAttackText", "DamagePopup", "EndScreenPanel", "DialoguePanel",
                           "GraveyardViewer_Player", "GraveyardViewer_Enemy", "RevivePanel",
                           "Graveyard_Player", "Graveyard_Enemy" };
        foreach (var n in names)
        {
            Transform t = FindDeep(canvas.transform, n);
            if (t != null) t.gameObject.SetActive(false);
        }
    }

    private static Transform FindDeep(Transform root, string name)
    {
        if (root.name == name) return root;
        foreach (Transform c in root)
        {
            Transform r = FindDeep(c, name);
            if (r != null) return r;
        }
        return null;
    }

    private RectTransform Layer(string n)
    {
        RectTransform r = UISkin.Rect(n, previewMode ? (Transform)previewRoot : canvas.transform);
        UISkin.Stretch(r);
        return r;
    }

    private void BuildLayers()
    {
        bgLayer = Layer("BG Layer"); bgLayer.SetAsFirstSibling();
        boardLayer = Layer("Board Layer"); boardLayer.SetSiblingIndex(1);
        hudLayer = Layer("HUD Layer");
        fxLayer = Layer("FX Layer");
        modalLayer = Layer("Modal Layer");
    }

    private void BuildBackground()
    {
        Image bg = UISkin.Image("Arena", bgLayer, UISkin.Sprite("arena"), Color.white);
        arenaImage = bg;
        UISkin.Stretch(bg.rectTransform);
        if (bg.sprite == null) bg.color = new Color(0.08f, 0.07f, 0.12f);
        else bg.color = new Color(0.55f, 0.52f, 0.5f);
        bg.preserveAspect = false;

        Image dark = UISkin.Image("Darken", bgLayer, UISkin.White, new Color(0.02f, 0.02f, 0.06f, 0.45f));
        UISkin.Stretch(dark.rectTransform);
        Image vig = UISkin.Image("Vignette", bgLayer, UISkin.Sprite("vignette"), Color.white);
        UISkin.Stretch(vig.rectTransform);

        // Field mats
        Mat(new Vector2(0, (EnemyST + EnemyM) / 2f), new Color(0.6f, 0.15f, 0.12f, 0.14f));
        Mat(new Vector2(0, (PlayerST + PlayerM) / 2f), new Color(0.12f, 0.3f, 0.65f, 0.14f));

        // Centre line
        Image line = UISkin.Image("CentreLine", boardLayer, UISkin.White, new Color(1f, 0.85f, 0.5f, 0.35f));
        UISkin.Place(line.rectTransform, 0, (EnemyM + PlayerM) / 2f, 760, 2);
    }

    private readonly List<Image> sideTints = new List<Image>(), fieldTints = new List<Image>();
    private readonly List<Color> sideColors = new List<Color>();
    private Image arenaImage;
    private CardData shownField;
    private bool fieldInit;
    private Coroutine fieldRoutine;

    private void Mat(Vector2 c, Color col)
    {
        Image m = UISkin.Panel9("Mat", boardLayer, UISkin.Sprite("panel_dark", 26), new Color(1, 1, 1, 0.55f));
        UISkin.Place(m.rectTransform, c.x, c.y, 760, 400);
        Image tint = UISkin.Image("Tint", m.transform, UISkin.White, col);
        UISkin.Stretch(tint.rectTransform, 8, 8);
        // Field-spell colour wash on top of the side colour (Forest = green, Umi = sea blue ...)
        Image ft = UISkin.Image("FieldTint", m.transform, UISkin.White, new Color(1, 1, 1, 0));
        UISkin.Stretch(ft.rectTransform, 8, 8);
        sideTints.Add(tint); sideColors.Add(col); fieldTints.Add(ft);
    }

    /// Colour of a field card's terrain. Unknown fields use the average colour of their artwork.
    public static Color FieldColor(CardData f)
    {
        if (f == null) return new Color(1, 1, 1, 0);
        string n = f.CleanName.ToLowerInvariant();
        if (n.Contains("forest")) return new Color(0.16f, 0.62f, 0.22f);
        if (n.Contains("wasteland")) return new Color(0.80f, 0.46f, 0.18f);
        if (n.Contains("mountain")) return new Color(0.58f, 0.52f, 0.44f);
        if (n.Contains("sogen")) return new Color(0.62f, 0.82f, 0.25f);
        if (n.Contains("umi")) return new Color(0.08f, 0.50f, 0.92f);
        if (n.Contains("yami")) return new Color(0.42f, 0.10f, 0.62f);
        Sprite art = UISkin.ArtFor(f);
        try
        {
            if (art != null && art.texture != null && art.texture.isReadable)
            {
                Color32[] px = art.texture.GetPixels32();
                long r = 0, g = 0, b = 0; int step = Mathf.Max(1, px.Length / 512), k = 0;
                for (int i = 0; i < px.Length; i += step) { r += px[i].r; g += px[i].g; b += px[i].b; k++; }
                if (k > 0) return new Color(r / (255f * k), g / (255f * k), b / (255f * k));
            }
        }
        catch { }
        return new Color(0.85f, 0.7f, 0.35f);
    }

    /// Fades the field mats (and a little of the arena) to the active field card's colour.
    private void UpdateFieldColors(CardData field)
    {
        if (fieldInit && field == shownField) return;
        bool first = !fieldInit;
        fieldInit = true;
        shownField = field;
        if (fieldRoutine != null) StopCoroutine(fieldRoutine);
        if (first || !Application.isPlaying) ApplyFieldColors(field, 1f);
        else
        {
            fieldRoutine = StartCoroutine(FieldColorRoutine(field));
            if (field != null) Toast(field.CleanName.ToUpperInvariant(), FieldColor(field) * 1.3f);
        }
    }

    private IEnumerator FieldColorRoutine(CardData field)
    {
        var fromField = new List<Color>(); var fromSide = new List<Color>();
        foreach (var t in fieldTints) fromField.Add(t.color);
        foreach (var t in sideTints) fromSide.Add(t.color);
        Color fromArena = arenaImage != null ? arenaImage.color : Color.white;
        for (float x = 0; x < 0.9f; x += Time.deltaTime)
        {
            float k = UISkin.EaseInOut(x / 0.9f);
            ApplyFieldColors(field, k, fromField, fromSide, fromArena);
            yield return null;
        }
        ApplyFieldColors(field, 1f);
        fieldRoutine = null;
    }

    private void ApplyFieldColors(CardData field, float k, List<Color> fromField = null, List<Color> fromSide = null, Color? fromArena = null)
    {
        Color fc = FieldColor(field);
        Color fieldTarget = field != null ? new Color(fc.r, fc.g, fc.b, 0.42f) : new Color(fc.r, fc.g, fc.b, 0f);
        for (int i = 0; i < fieldTints.Count; i++)
        {
            Color sideTarget = sideColors[i];
            if (field != null) sideTarget.a *= 0.35f;                     // keep a hint of red / blue
            fieldTints[i].color = fromField != null ? Color.Lerp(fromField[i], fieldTarget, k) : fieldTarget;
            sideTints[i].color = fromSide != null ? Color.Lerp(fromSide[i], sideTarget, k) : sideTarget;
        }
        if (arenaImage != null && arenaImage.sprite != null)
        {
            Color baseCol = new Color(0.55f, 0.52f, 0.5f);
            Color target = field != null ? Color.Lerp(baseCol, new Color(fc.r * 0.8f, fc.g * 0.8f, fc.b * 0.8f), 0.3f) : baseCol;
            arenaImage.color = fromArena.HasValue ? Color.Lerp(fromArena.Value, target, k) : target;
        }
    }

    // ── Field ─────────────────────────────────────────────────────

    private void LayoutField()
    {
        BattleField f = bm.field;
        PlaceRow(f.enemySpellZones, EnemyST, "zone_spell");
        PlaceRow(f.enemyMonsterZones, EnemyM, "zone_monster");
        PlaceRow(f.playerMonsterZones, PlayerM, "zone_monster");
        PlaceRow(f.playerSpellZones, PlayerST, "zone_spell");

        if (previewMode)
        {
            // Opening hands as they sit after the first draw (shown face-down here)
            PreviewHand(new Vector2(0, -440), new Vector2(150, 219), 158f);
            PreviewHand(new Vector2(0, 532), new Vector2(92, 134), 100f);
            BuildPiles();
            return;
        }

        // Hands
        RectTransform ph = (RectTransform)bm.playerHand.handContainer;
        ph.SetParent(boardLayer, false);
        UISkin.Place(ph, 0, -440, 900, 220);
        bm.playerHand.cardSize = new Vector2(150, 219);
        bm.playerHand.spacing = 158f;
        bm.playerHand.maxWidth = 860f;
        bm.playerHand.selectedRaise = 34f;

        if (bm.enemyAI != null && bm.enemyAI.aiHand != null)
        {
            RectTransform eh = UISkin.Rect("EnemyHandArea", boardLayer);
            UISkin.Place(eh, 0, 532, 700, 140);
            bm.enemyAI.aiHand.handContainer = eh;
            bm.enemyAI.aiHand.cardSize = new Vector2(92, 134);
            bm.enemyAI.aiHand.spacing = 100f;
            bm.enemyAI.aiHand.maxWidth = 620f;
            bm.enemyAI.aiHand.selectedRaise = 0f;
        }

        BuildPiles();
    }

    private void PreviewHand(Vector2 centre, Vector2 size, float step)
    {
        for (int i = 0; i < 5; i++)
        {
            Image back = UISkin.Image("HandCard", boardLayer, UISkin.Sprite("card_back"), Color.white);
            UISkin.Place(back.rectTransform, centre.x + (i - 2) * step, centre.y, size.x, size.y);
        }
    }

    /// Deck / graveyard piles and the shared field-spell slot.
    private void BuildPiles()
    {
        // Piles
        playerGY = new Pile(boardLayer, "Graveyard", new Vector2(PileX, PlayerM), true, () => OpenGraveyard(true));
        playerDeckPile = new Pile(boardLayer, "Deck", new Vector2(PileX, PlayerST), false, null);
        enemyGY = new Pile(boardLayer, "Graveyard", new Vector2(PileX, EnemyM), true, () => OpenGraveyard(false));
        enemyDeckPile = new Pile(boardLayer, "Deck", new Vector2(PileX, EnemyST), false, null);

        // Field spell slot (shared by both players, like FM)
        Image fs = UISkin.Image("FieldSlot", boardLayer, UISkin.Sprite("zone_other"), Color.white);
        UISkin.Place(fs.rectTransform, -PileX, (EnemyM + PlayerM) / 2f, SlotW, SlotH);
        fieldLabel = UISkin.Text("FieldLabel", fs.transform, "NORMAL FIELD", UISkin.TitleFont, 15, UISkin.TextDim);
        UISkin.Place(fieldLabel.rectTransform, 0, -SlotH / 2 - 14, 160, 24);
        fieldCard = CardFace.Create(fs.transform, null, SlotW - 8);
        fieldCard.gameObject.SetActive(false);
        AddPreviewHover(fieldCard.gameObject, () => fieldCard.Data);
    }

    private void PlaceRow(CardZone[] zones, float y, string sprite)
    {
        for (int i = 0; i < zones.Length && i < ColX.Length; i++)
        {
            CardZone z = zones[i];
            if (previewMode)
            {
                Image copy = UISkin.Image("Zone", boardLayer, UISkin.Sprite(sprite), Color.white);
                UISkin.Place(copy.rectTransform, ColX[i], y, SlotW, SlotH);
                continue;
            }
            if (z == null) continue;
            RectTransform rt = (RectTransform)z.transform;
            rt.SetParent(boardLayer, false);
            UISkin.Place(rt, ColX[i], y, SlotW, SlotH);
            rt.localRotation = Quaternion.identity;
            rt.localScale = Vector3.one;

            Image img = z.GetComponent<Image>();
            if (img == null) img = z.gameObject.AddComponent<Image>();
            img.sprite = UISkin.Sprite(sprite);
            img.type = Image.Type.Simple;
            img.color = Color.white;
            img.raycastTarget = true;

            if (z.highlightOverlay != null)
            {
                Image h = z.highlightOverlay;
                h.sprite = UISkin.Sprite("glow_gold", 40);
                h.type = Image.Type.Sliced;
                // Only a thin frame glows around the slot, so the card under it stays visible
                h.fillCenter = false;
                h.pixelsPerUnitMultiplier = 2f;
                h.color = Color.white;
                h.raycastTarget = false;
                RectTransform hr = h.rectTransform;
                hr.anchorMin = Vector2.zero; hr.anchorMax = Vector2.one;
                hr.offsetMin = new Vector2(-20, -20); hr.offsetMax = new Vector2(20, 20);
            }
            if (z.IsOccupied) z.PlaceCard(z.currentCard);
        }
    }

    // ── Left panel: opponent, preview, player ─────────────────────

    private void BuildLeftPanel()
    {
        DuelistData opp = BattleManager.PendingDuelist;
        enemyPanel = new SidePanel(hudLayer, new Vector2(LeftX, 400), opp != null ? opp.DisplayName : (bm != null ? bm.Opponent : "Opponent"),
                                   opp != null ? Portraits.Shown(opp) : null, UISkin.EnemyRed,
                                   opp != null ? opp.themeColor : UISkin.EnemyRed);
        playerPanel = new SidePanel(hudLayer, new Vector2(LeftX, -400), PlayerName(), Portraits.Player(), UISkin.PlayerBlue, UISkin.PlayerBlue);

        Image pv = UISkin.Panel9("PreviewPanel", hudLayer, UISkin.Panel);
        UISkin.Place(pv.rectTransform, LeftX, 0, PanelW, 560);
        previewGroup = pv.gameObject.AddComponent<CanvasGroup>();
        previewCard = CardFace.Create(pv.transform, null, 250);
        ((RectTransform)previewCard.transform).anchoredPosition = new Vector2(0, 85);
        previewInfo = UISkin.Text("Info", pv.transform, "", UISkin.BodyFont, 18, UISkin.TextLight, TextAlignmentOptions.TopLeft);
        UISkin.Place(previewInfo.rectTransform, 0, -205, PanelW - 30, 130);
        previewInfo.overflowMode = TextOverflowModes.Ellipsis;
        ShowPreview((CardData)null);
    }

    private static string PlayerName()
    {
        return "You";
    }

    public void ShowPreview(CardInstance c)
    {
        if (previewCard == null) return;
        if (c == null || c.data == null) { ShowPreview((CardData)null); return; }
        bool hidden = c.isEnemyCard && (c.inHand || c.isFaceDown);
        if (hidden)
        {
            previewCard.Show(c.data, 0, 0, true, false, GuardianStar.None, false);
            previewInfo.text = "<color=#AAAAAA>An unknown card.</color>";
            return;
        }
        previewCard.Show(c.data, c.CurrentAtk, c.CurrentDef, false, false, c.guardianStar, c.inHand);
        previewInfo.text = InfoText(c.data, c.inHand ? GuardianStar.None : c.guardianStar, c.equipBonus,
                                    c.inHand ? "" : $"{c.position}{(c.isFaceDown ? " · face-down" : "")}");
    }

    // ── Drag fusion preview (floating, above the card you hover while dragging) ──

    private RectTransform fusionPop;
    private CardFace fusionPopCard;
    private TextMeshProUGUI fusionPopLabel, fusionPopNone;

    /// result == null -> "NO FUSION". worldPos = where to show it (the hovered card / zone).
    public void ShowFusionPreview(Vector3 worldPos, CardData result, int atk, int def, string label)
    {
        if (fxLayer == null) return;
        if (fusionPop == null)
        {
            fusionPop = UISkin.Rect("FusionPreview", fxLayer);
            Image bg = UISkin.Panel9("Bg", fusionPop, UISkin.PanelDark, new Color(1, 1, 1, 0.95f));
            UISkin.Stretch(bg.rectTransform);
            fusionPopLabel = UISkin.Text("Label", fusionPop, "", UISkin.TitleFont, 20, UISkin.Gold);
            fusionPopLabel.alignment = TextAlignmentOptions.Center;
            UISkin.Place(fusionPopLabel.rectTransform, 0, 128, 170, 30);
            fusionPopCard = CardFace.Create(fusionPop, null, 140);
            ((RectTransform)fusionPopCard.transform).anchoredPosition = new Vector2(0, -12);
            fusionPopNone = UISkin.Text("None", fusionPop, "NO FUSION", UISkin.TitleFont, 26, UISkin.Bad);
            fusionPopNone.alignment = TextAlignmentOptions.Center;
            UISkin.Place(fusionPopNone.rectTransform, 0, -10, 170, 160);
            foreach (var g in fusionPop.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
        }
        fusionPop.gameObject.SetActive(true);
        fusionPop.SetAsLastSibling();
        bool ok = result != null;
        UISkin.Place(fusionPop, 0, 0, 180, ok ? 280 : 110);
        fusionPopCard.gameObject.SetActive(ok);
        fusionPopNone.gameObject.SetActive(!ok);
        fusionPopLabel.gameObject.SetActive(ok);
        if (ok)
        {
            fusionPopLabel.text = label;
            fusionPopCard.Show(result, atk, def, false, false, GuardianStar.None, true);
        }
        else fusionPopNone.text = string.IsNullOrEmpty(label) ? "NO FUSION" : label;

        // Sit above the hovered card, kept inside the screen
        Vector3 local = fxLayer.InverseTransformPoint(worldPos);
        float h = ok ? 280 : 110;
        Rect area = fxLayer.rect;
        float x = Mathf.Clamp(local.x, area.xMin + 100, area.xMax - 100);
        float y = Mathf.Clamp(local.y + 130 + h / 2f, area.yMin + h / 2f, area.yMax - h / 2f);
        fusionPop.anchoredPosition = new Vector2(x, y);
    }

    public void HideFusionPreview()
    {
        if (fusionPop != null) fusionPop.gameObject.SetActive(false);
    }

    public void ShowPreview(CardData d)
    {
        if (previewCard == null) return;
        if (d == null)
        {
            previewCard.Show(null);
            previewInfo.text = "<color=#9A9AA8>Hover a card to see its details.\nRight-click for more options.</color>";
            return;
        }
        previewCard.Show(d);
        previewInfo.text = InfoText(d, GuardianStar.None, 0, "");
    }

    public static string InfoText(CardData d, GuardianStar active, int bonus, string state)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append($"<b><color=#F2CC73>{d.CleanName}</color></b>\n");
        if (d.IsMonster)
        {
            sb.Append($"{d.TypeLine} · {d.attribute} · Lv {d.starLevel}\n");
            sb.Append($"<b>ATK {d.atk}  DEF {d.def}</b>");
            if (bonus != 0) sb.Append($"  <color=#7CFF8A>(+{bonus})</color>");
            if (GuardianStars.Enabled)
                sb.Append($"\nStars: {GuardianStars.Symbol(d.guardianStar1)} / {GuardianStars.Symbol(d.guardianStar2)}");
            if (GuardianStars.Enabled && active != GuardianStar.None) sb.Append($"  (active: <b>{GuardianStars.Symbol(active)}</b>)");
        }
        else sb.Append(d.TypeLine + " card");
        if (!string.IsNullOrEmpty(state)) sb.Append($"\n<color=#B8C4FF>{state}</color>");
        if (d.fmId > 0) sb.Append($"\n<size=80%><color=#8888A0>#{d.fmId:000}</color></size>");
        return sb.ToString();
    }

    public void AddPreviewHover(GameObject go, Func<CardData> getter)
    {
        PointerRelay pr = go.GetComponent<PointerRelay>();
        if (pr == null) pr = go.AddComponent<PointerRelay>();
        pr.onEnter = () => ShowPreview(getter());
    }

    // ── Right panel: turn, phase buttons, log, actions ────────────

    private void BuildRightPanel()
    {
        phasePanel = UISkin.Panel9("PhasePanel", hudLayer, UISkin.Panel);
        UISkin.Place(phasePanel.rectTransform, RightX, 462, PanelW, 110);
        turnText = UISkin.Text("Turn", phasePanel.transform, "TURN 1", UISkin.TitleFont, 18, UISkin.TextDim);
        UISkin.Place(turnText.rectTransform, 0, 26, PanelW - 20, 26);
        phaseText = UISkin.Text("Phase", phasePanel.transform, "", UISkin.TitleFont, 32, UISkin.Gold);
        UISkin.Place(phaseText.rectTransform, 0, -14, PanelW - 20, 46);
        phaseText.enableAutoSizing = true; phaseText.fontSizeMin = 14; phaseText.fontSizeMax = 32;

        battleButton = UISkin.Button("BATTLE", hudLayer, UISkin.ButtonStyle.Red, OnBattlePressed, 24);
        UISkin.Place((RectTransform)battleButton.transform, RightX - 84, 370, 158, 54);
        endTurnButton = UISkin.Button("END TURN", hudLayer, UISkin.ButtonStyle.Gold, OnEndTurnPressed, 22);
        UISkin.Place((RectTransform)endTurnButton.transform, RightX + 84, 370, 158, 54);

        Image log = UISkin.Panel9("LogPanel", hudLayer, UISkin.PanelDark);
        UISkin.Place(log.rectTransform, RightX, 95, PanelW, 450);
        TextMeshProUGUI lt = UISkin.Text("LogTitle", log.transform, "DUEL LOG", UISkin.TitleFont, 16, UISkin.GoldDark);
        UISkin.Place(lt.rectTransform, 0, 205, PanelW - 20, 24);
        LogContainer = UISkin.Rect("LogBody", log.transform);
        UISkin.Place(LogContainer, 0, -12, PanelW - 26, 400);

        Image act = UISkin.Panel9("ActionPanel", hudLayer, UISkin.Panel);
        UISkin.Place(act.rectTransform, RightX, -330, PanelW, 400);
        ActionContainer = (RectTransform)act.transform;
    }

    private void OnBattlePressed()
    {
        if (Busy || bm.currentState != GameState.PlayerMainPhase) return;
        DuelInput.Instance?.ResetAll();
        bm.currentState = GameState.PlayerBattlePhase;
    }

    private void OnEndTurnPressed()
    {
        if (Busy) return;
        if (bm.currentState != GameState.PlayerMainPhase && bm.currentState != GameState.PlayerBattlePhase) return;
        DuelInput.Instance?.ResetAll();
        bm.currentState = GameState.PlayerEndPhase;
    }

    private bool Busy => bm.revivePanelOpen || IsAnimating || modalOpen ||
                         (RuntimeUI.Instance != null && RuntimeUI.Instance.IsPromptOpen);

    // ── Per-frame HUD refresh ─────────────────────────────────────

    void Update()
    {
        if (bm == null || phaseText == null) return;

        GameState st = bm.currentState;
        bool mine = st == GameState.PlayerMainPhase || st == GameState.PlayerBattlePhase || st == GameState.PlayerDrawPhase;
        turnText.text = $"TURN {Mathf.Max(1, bm.turnNumber)}  ·  {(mine ? "YOUR TURN" : st == GameState.EnemyTurn ? "OPPONENT'S TURN" : "")}";
        phaseText.text = st == GameState.PlayerMainPhase && bm.HasAttackedThisTurn(true) ? "BATTLE" : PhaseName(st);
        phaseText.color = mine ? UISkin.Gold : st == GameState.EnemyTurn ? UISkin.EnemyRed : UISkin.TextLight;

        battleButton.gameObject.SetActive(false);
        endTurnButton.gameObject.SetActive(st == GameState.PlayerMainPhase || st == GameState.PlayerBattlePhase);
        endTurnButton.interactable = !Busy;
        RectTransform et = (RectTransform)endTurnButton.transform;
        et.anchoredPosition = new Vector2(et.anchorMin.x > 0.99f ? RightX - 960f : RightX, 370);
        et.sizeDelta = new Vector2(300, 58);

        // LP count-up/down animation
        lpTimer += Time.deltaTime;
        if (lpTimer > 0.016f)
        {
            lpTimer = 0;
            shownPlayerLP = StepLP(shownPlayerLP, bm.playerLP);
            shownEnemyLP = StepLP(shownEnemyLP, bm.enemyLP);
        }
        playerPanel.SetLP(shownPlayerLP);
        enemyPanel.SetLP(shownEnemyLP);
        if (playerPlate != null)
        {
            playerPlate.SetLP(shownPlayerLP); enemyPlate.SetLP(shownEnemyLP);
            playerPlate.SetSwords(bm.AttackBlockTurns(true));
            enemyPlate.SetSwords(bm.AttackBlockTurns(false));
        }

        HandManager eh = bm.enemyAI != null ? bm.enemyAI.aiHand : null;
        playerPanel.SetCounts(bm.playerDeck != null ? bm.playerDeck.CardsRemaining : 0, bm.playerHand.cards.Count);
        enemyPanel.SetCounts(bm.enemyAI != null && bm.enemyAI.aiDeck != null ? bm.enemyAI.aiDeck.CardsRemaining : 0,
                             eh != null ? eh.cards.Count : 0);
        playerPanel.SetActiveTurn(mine);
        enemyPanel.SetActiveTurn(st == GameState.EnemyTurn);

        playerDeckPile.SetCount(bm.playerDeck != null ? bm.playerDeck.CardsRemaining : 0, null);
        enemyDeckPile.SetCount(bm.enemyAI != null && bm.enemyAI.aiDeck != null ? bm.enemyAI.aiDeck.CardsRemaining : 0, null);
        var pg = bm.field.Graveyard(true); var eg = bm.field.Graveyard(false);
        playerGY.SetCount(pg.Count, pg.Count > 0 ? pg[pg.Count - 1] : null);
        enemyGY.SetCount(eg.Count, eg.Count > 0 ? eg[eg.Count - 1] : null);

        UpdateFieldColors(bm.activeField);
        if (bm.activeField != null)
        {
            if (fieldCard.Data != bm.activeField) { fieldCard.gameObject.SetActive(true); fieldCard.Show(bm.activeField); }
            fieldLabel.text = bm.activeField.CleanName.ToUpperInvariant();
        }
        else if (fieldCard.gameObject.activeSelf) { fieldCard.gameObject.SetActive(false); fieldLabel.text = "NORMAL FIELD"; }
    }

    private static int StepLP(int shown, int target)
    {
        if (shown < 0) return target;
        if (shown == target) return shown;
        int step = Mathf.Max(10, Mathf.Abs(target - shown) / 8);
        return shown < target ? Mathf.Min(target, shown + step) : Mathf.Max(target, shown - step);
    }

    private static string PhaseName(GameState s)
    {
        switch (s)
        {
            case GameState.PlayerDrawPhase: return "DRAW PHASE";
            case GameState.PlayerMainPhase: return "MAIN PHASE";
            case GameState.PlayerBattlePhase: return "FIELD PHASE";
            case GameState.PlayerEndPhase: return "END PHASE";
            case GameState.EnemyTurn: return "OPPONENT";
            case GameState.Victory: return "VICTORY";
            case GameState.Defeat: return "DEFEAT";
            default: return "";
        }
    }

    // ── Effects ───────────────────────────────────────────────────

    public IEnumerator TurnBanner(string text, Color color)
    {
        animating++;
        RectTransform band = UISkin.Rect("Banner", fxLayer);
        UISkin.Place(band, 0, (EnemyM + PlayerM) / 2f, 1920, 120);
        CanvasGroup g = band.gameObject.AddComponent<CanvasGroup>();
        g.blocksRaycasts = false;
        Image bg = UISkin.Image("Bg", band, UISkin.Sprite("glow_gold", 40), new Color(color.r * 0.4f, color.g * 0.4f, color.b * 0.4f, 0.9f));
        bg.type = Image.Type.Sliced;
        UISkin.Stretch(bg.rectTransform, 0, 10);
        TextMeshProUGUI t = UISkin.Text("Text", band, text, UISkin.TitleFont, 64, Color.white);
        UISkin.Stretch(t.rectTransform);
        t.characterSpacing = 12;
        t.outlineWidth = 0.15f;
        t.outlineColor = new Color32(0, 0, 0, 200);
        t.fontStyle = FontStyles.Bold;
        t.color = Color.Lerp(color, Color.white, 0.35f);

        g.alpha = 0;
        float time = 0.25f;
        for (float x = 0; x < time; x += Time.deltaTime)
        {
            g.alpha = x / time;
            t.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-300, 0, UISkin.EaseOut(x / time)), 0);
            yield return null;
        }
        g.alpha = 1; t.rectTransform.anchoredPosition = Vector2.zero;
        yield return new WaitForSeconds(0.6f);
        yield return UISkin.Fade(g, 1, 0, 0.25f);
        Destroy(band.gameObject);
        animating--;
    }

    /// Forbidden Memories style fusion: the materials fly to the centre, whirl around each
    /// other faster and faster, spin into one with a flash, and the result appears.
    public IEnumerator FusionReveal(CardData result, int atk, int def, List<CardData> materials = null, CardInstance placed = null)
    {
        animating++;
        // The fused monster is already on the board (game state) but stays invisible until the
        // animation lands it in its zone.
        CanvasGroup placedGroup = null;
        if (placed != null)
        {
            placedGroup = placed.GetComponent<CanvasGroup>();
            if (placedGroup == null) placedGroup = placed.gameObject.AddComponent<CanvasGroup>();
            placedGroup.alpha = 0f;
        }
        RectTransform root = UISkin.Rect("FusionFX", fxLayer);
        UISkin.Stretch(root);
        CanvasGroup g = root.gameObject.AddComponent<CanvasGroup>();
        g.blocksRaycasts = false;
        Image dim = UISkin.Image("Dim", root, UISkin.White, new Color(0, 0, 0, 0.6f));
        UISkin.Stretch(dim.rectTransform);
        TextMeshProUGUI t = UISkin.Text("Title", root, "FUSION!", UISkin.TitleFont, 72, UISkin.Gold);
        UISkin.Place(t.rectTransform, 0, 330, 900, 100);
        t.fontStyle = FontStyles.Bold; t.characterSpacing = 18;
        t.outlineWidth = 0.15f;
        t.alpha = 0;

        g.alpha = 0;
        yield return UISkin.Fade(g, 0, 1, 0.18f);

        // ── 1. Materials gather and whirl ──
        var mats = new List<RectTransform>();
        if (materials != null)
            foreach (var m in materials)
            {
                if (m == null) continue;
                CardFace f = CardFace.Create(root, m, 200);
                f.Show(m, m.atk, m.def, false, false, GuardianStar.None, true);
                mats.Add((RectTransform)f.transform);
            }

        if (mats.Count > 0)
        {
            int n = mats.Count;
            float spread = 240f;
            var start = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                start[i] = new Vector2((i - (n - 1) / 2f) * spread, -40f);
                mats[i].anchoredPosition = start[i] + new Vector2(0, -500f);
            }
            // slide up into a row
            for (float x = 0; x < 0.35f; x += Time.deltaTime)
            {
                float k = UISkin.EaseOut(x / 0.35f);
                for (int i = 0; i < n; i++) mats[i].anchoredPosition = Vector2.Lerp(start[i] + new Vector2(0, -500f), start[i], k);
                yield return null;
            }
            yield return new WaitForSeconds(0.2f);

            // whirl: orbit the centre, speeding up, the circle tightening, cards spinning
            Vector2 centre = new Vector2(0, -40f);
            float baseR = Mathf.Max(170f, spread * (n - 1) / 2f);
            float dur = 1.5f, angle = 0f;
            for (float x = 0; x < dur; x += Time.deltaTime)
            {
                float k = x / dur;
                float speed = Mathf.Lerp(120f, 1300f, k * k);          // degrees per second
                angle += speed * Time.deltaTime;
                float r = baseR * (1f - UISkin.EaseInOut(k));
                for (int i = 0; i < n; i++)
                {
                    float a = (angle + i * 360f / n) * Mathf.Deg2Rad;
                    // elliptical orbit reads like the PS1 spin
                    mats[i].anchoredPosition = centre + new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r * 0.45f);
                    float spinY = Mathf.Cos(a * 2f);                    // card turns edge-on and back
                    float sc = Mathf.Lerp(1f, 0.55f, k);
                    mats[i].localScale = new Vector3(sc * Mathf.Max(0.08f, Mathf.Abs(spinY)), sc, 1f);
                    mats[i].localRotation = Quaternion.Euler(0, 0, Mathf.Sin(a) * 12f * (1f - k));
                }
                if (k > 0.35f) t.alpha = Mathf.Clamp01((k - 0.35f) * 3f);
                yield return null;
            }
            foreach (var m in mats) Destroy(m.gameObject);
        }
        else t.alpha = 1f;

        // ── 2. Flash ──
        Image flash = UISkin.Image("Flash", root, UISkin.Sprite("glow_gold", 40), Color.white);
        UISkin.Place(flash.rectTransform, 0, -40, 60, 60);
        for (float x = 0; x < 0.28f; x += Time.deltaTime)
        {
            float k = x / 0.28f;
            float sz = Mathf.Lerp(60f, 900f, UISkin.EaseOut(k));
            flash.rectTransform.sizeDelta = new Vector2(sz, sz);
            flash.color = new Color(1f, 0.95f, 0.75f, 1f - k);
            yield return null;
        }
        Destroy(flash.gameObject);

        // ── 3. The fused monster ──
        t.alpha = 1f;
        CardFace cf = CardFace.Create(root, result, 280);
        cf.Show(result, atk, def, false, false, GuardianStar.None, true);
        cf.SetGlow(true);
        RectTransform crt = (RectTransform)cf.transform;
        crt.anchoredPosition = new Vector2(0, -40);
        // spins out of the flash (a few half-turns slowing down) while growing
        for (float x = 0; x < 0.55f; x += Time.deltaTime)
        {
            float k = UISkin.EaseOut(x / 0.55f);
            float turn = (1f - k) * 3f * Mathf.PI;
            crt.localScale = new Vector3(Mathf.Lerp(0.2f, 1f, k) * Mathf.Max(0.06f, Mathf.Abs(Mathf.Cos(turn))), Mathf.Lerp(0.2f, 1f, k), 1f);
            yield return null;
        }
        crt.localScale = Vector3.one;
        TextMeshProUGUI nm = UISkin.Text("Name", root, result != null ? result.CleanName : "", UISkin.TitleFont, 34, Color.white);
        UISkin.Place(nm.rectTransform, 0, -270, 900, 50);
        nm.outlineWidth = 0.2f; nm.outlineColor = new Color32(0, 0, 0, 220);
        yield return new WaitForSeconds(1.0f);

        if (placed != null && placedGroup != null)
        {
            // Fly the card down into its zone while the dimmer fades away
            RectTransform prt = (RectTransform)placed.transform;
            Vector3 startLocal = crt.anchoredPosition;
            float startW = crt.rect.width > 0 ? crt.rect.width : 280f;
            float endScale = Mathf.Max(0.1f, (prt.rect.width > 0 ? prt.rect.width : 112f) / startW);
            float endRot = placed.position == CardPosition.Defense ? 90f : 0f;
            Color dim0 = dim.color;
            for (float x = 0; x < 0.45f; x += Time.deltaTime)
            {
                if (placed == null || prt == null) break;
                float k = UISkin.EaseInOut(x / 0.45f);
                Vector3 endLocal = root.InverseTransformPoint(prt.TransformPoint(prt.rect.center));
                crt.anchoredPosition = Vector2.Lerp(startLocal, endLocal, k);
                crt.localScale = Vector3.one * Mathf.Lerp(1f, endScale, k);
                crt.localRotation = Quaternion.Euler(0, 0, Mathf.Lerp(0, endRot, k));
                dim.color = new Color(dim0.r, dim0.g, dim0.b, dim0.a * (1 - k));
                t.alpha = 1 - k; nm.alpha = 1 - k;
                yield return null;
            }
            if (placedGroup != null) placedGroup.alpha = 1f;
            Destroy(root.gameObject);
        }
        else
        {
            if (placedGroup != null) placedGroup.alpha = 1f;
            yield return UISkin.Fade(g, 1, 0, 0.25f);
            Destroy(root.gameObject);
        }
        animating--;
    }

    public IEnumerator AnimateAttack(CardInstance attacker, Vector3 targetWorld)
    {
        if (attacker == null) yield break;
        animating++;
        Transform tr = attacker.transform;
        Vector3 start = tr.position;
        Vector3 dir = targetWorld - start;
        Vector3 hit = start + dir * 0.82f;
        int sib = tr.GetSiblingIndex();
        Transform parent = tr.parent;
        tr.SetParent(fxLayer, true);

        yield return UISkin.MoveWorld(tr, start, start - dir.normalized * 18f * canvas.scaleFactor, 0.08f);
        yield return UISkin.MoveWorld(tr, tr.position, hit, 0.16f);
        StartCoroutine(Flash(targetWorld));
        StartCoroutine(Shake(0.18f, 7f));
        yield return new WaitForSeconds(0.06f);
        if (tr != null)
        {
            yield return UISkin.MoveWorld(tr, tr.position, start, 0.2f);
            if (tr != null && parent != null)
            {
                tr.SetParent(parent, true);
                tr.SetSiblingIndex(sib);
                ((RectTransform)tr).anchoredPosition = Vector2.zero;
            }
        }
        animating--;
    }

    private IEnumerator Flash(Vector3 world)
    {
        Image f = UISkin.Image("Flash", fxLayer, UISkin.Sprite("glow_gold", 40), new Color(1, 1, 1, 0.9f));
        f.type = Image.Type.Sliced;
        f.rectTransform.position = world;
        f.rectTransform.sizeDelta = new Vector2(80, 80);
        for (float t = 0; t < 0.25f; t += Time.deltaTime)
        {
            float k = t / 0.25f;
            f.rectTransform.sizeDelta = Vector2.one * Mathf.Lerp(80, 260, k);
            f.color = new Color(1, 1, 1, 1 - k);
            yield return null;
        }
        Destroy(f.gameObject);
    }

    private IEnumerator Shake(float time, float strength)
    {
        Vector2 basePos = boardLayer.anchoredPosition;
        for (float t = 0; t < time; t += Time.deltaTime)
        {
            boardLayer.anchoredPosition = basePos + UnityEngine.Random.insideUnitCircle * strength * (1 - t / time);
            yield return null;
        }
        boardLayer.anchoredPosition = basePos;
    }

    /// Detaches a card from the board and plays a shrink/fade before destroying it.
    public void AnimateDestroy(CardInstance card)
    {
        if (card == null) return;
        card.transform.SetParent(fxLayer, true);
        CanvasGroup g = card.GetComponent<CanvasGroup>();
        if (g == null) g = card.gameObject.AddComponent<CanvasGroup>();
        g.blocksRaycasts = false;
        StartCoroutine(DestroyRoutine(card.gameObject, g));
    }

    private IEnumerator DestroyRoutine(GameObject go, CanvasGroup g)
    {
        Transform tr = go.transform;
        Vector3 s0 = tr.localScale;
        for (float t = 0; t < 0.4f; t += Time.deltaTime)
        {
            if (go == null) yield break;
            float k = t / 0.4f;
            tr.localScale = s0 * Mathf.Lerp(1f, 0.6f, k);
            tr.localRotation = Quaternion.Euler(0, 0, tr.localEulerAngles.z + 2f);
            g.alpha = 1 - k;
            yield return null;
        }
        if (go != null) Destroy(go);
    }

    public void RevealOpponentPortrait(DuelistData d)
    {
        if (enemyPanel == null || enemyPanel.av == null || d == null) return;
        Portraits.Apply(enemyPanel.av, Portraits.For(d), Color.Lerp(d.themeColor, Color.white, 0.3f));
    }

    public Vector3 SidePanelWorld(bool player)
    {
        return (player ? playerPanel : enemyPanel).Root.position;
    }

    public void DamageNumber(bool toPlayer, int amount)
    {
        StartCoroutine(DamageRoutine(toPlayer, amount));
        StartCoroutine(Shake(0.22f, 10f));
    }

    private IEnumerator DamageRoutine(bool toPlayer, int amount)
    {
        TextMeshProUGUI t = UISkin.Text("Damage", fxLayer, "-" + amount, UISkin.TitleFont, 64, UISkin.Bad);
        t.fontStyle = FontStyles.Bold;
        t.outlineWidth = 0.2f; t.outlineColor = new Color32(40, 0, 0, 255);
        RectTransform rt = t.rectTransform;
        UISkin.Place(rt, 0, 0, 400, 90);
        // pops up right above the LP plate it comes off
        LPPlate plate = toPlayer ? playerPlate : enemyPlate;
        Vector3 local = plate != null ? fxLayer.InverseTransformPoint(plate.Root.position) : new Vector3(-PileX, toPlayer ? -160 : 320, 0);
        rt.anchoredPosition = new Vector2(local.x, local.y + 70);
        Vector2 p0 = rt.anchoredPosition;
        for (float x = 0; x < 1.2f; x += Time.deltaTime)
        {
            float k = x / 1.2f;
            rt.anchoredPosition = p0 + new Vector2(0, 60 * UISkin.EaseOut(k));
            t.alpha = k < 0.7f ? 1 : 1 - (k - 0.7f) / 0.3f;
            yield return null;
        }
        Destroy(t.gameObject);
    }

    public void Toast(string text, Color color)
    {
        StartCoroutine(ToastRoutine(text, color));
    }

    /// A short panel in the middle of the field: "Attacker 1800  vs  DEF 1500 Defender" + the result.
    public void BattleResult(string line, string result, bool good)
    {
        StartCoroutine(BattleResultRoutine(line, result, good));
    }

    private IEnumerator BattleResultRoutine(string line, string result, bool good)
    {
        Image bg = UISkin.Panel9("BattleResult", fxLayer, UISkin.PanelDark, new Color(1, 1, 1, 0.92f));
        UISkin.Place(bg.rectTransform, 0, (EnemyM + PlayerM) / 2f, 1000, 120);
        bg.raycastTarget = false;
        CanvasGroup g = bg.gameObject.AddComponent<CanvasGroup>();
        g.blocksRaycasts = false;
        TextMeshProUGUI a = UISkin.Text("Line", bg.transform, line, UISkin.TitleFont, 30, UISkin.TextLight);
        UISkin.Place(a.rectTransform, 0, 22, 960, 44);
        a.enableAutoSizing = true; a.fontSizeMin = 14; a.fontSizeMax = 30;
        a.textWrappingMode = TextWrappingModes.NoWrap; a.overflowMode = TextOverflowModes.Overflow;
        TextMeshProUGUI r = UISkin.Text("Result", bg.transform, result, UISkin.BodyFont, 26, good ? UISkin.Good : UISkin.Bad);
        UISkin.Place(r.rectTransform, 0, -26, 960, 40);
        r.textWrappingMode = TextWrappingModes.NoWrap; r.overflowMode = TextOverflowModes.Overflow;
        yield return new WaitForSeconds(2.0f);
        for (float x = 0; x < 0.3f; x += Time.deltaTime) { g.alpha = 1 - x / 0.3f; yield return null; }
        Destroy(bg.gameObject);
    }

    private IEnumerator ToastRoutine(string text, Color color)
    {
        TextMeshProUGUI t = UISkin.Text("Toast", fxLayer, text, UISkin.TitleFont, 40, color);
        t.fontStyle = FontStyles.Bold;
        t.outlineWidth = 0.2f; t.outlineColor = new Color32(0, 0, 0, 220);
        UISkin.Place(t.rectTransform, 0, (EnemyM + PlayerM) / 2f, 1100, 70);
        yield return new WaitForSeconds(1.1f);
        for (float x = 0; x < 0.3f; x += Time.deltaTime) { t.alpha = 1 - x / 0.3f; yield return null; }
        Destroy(t.gameObject);
    }

    // ── Modals: graveyard viewer / card picker ────────────────────

    private bool modalOpen;
    public bool ModalOpen => modalOpen;

    private void OpenGraveyard(bool player)
    {
        if (modalOpen) return;
        var list = new List<CardData>(bm.field.Graveyard(player));
        list.Reverse();
        PickCard(player ? "YOUR GRAVEYARD" : "OPPONENT'S GRAVEYARD",
                 list.Count == 0 ? "The graveyard is empty." : $"{list.Count} card(s), newest first",
                 list, null, "CLOSE");
    }

    /// Shows a grid of cards. If onPick is null it's view-only.
    public void PickCard(string title, string subtitle, List<CardData> cards, Action<CardData> onPick, string closeLabel = "CANCEL")
    {
        modalOpen = true;
        RectTransform root = UISkin.Rect("CardGridModal", modalLayer);
        UISkin.Stretch(root);
        Image dim = UISkin.Image("Dim", root, UISkin.White, new Color(0, 0, 0, 0.7f), true);
        UISkin.Stretch(dim.rectTransform);

        Image box = UISkin.Panel9("Box", root, UISkin.Panel);
        UISkin.Place(box.rectTransform, 0, 0, 1200, 760);
        TextMeshProUGUI tt = UISkin.Text("Title", box.transform, title, UISkin.TitleFont, 38, UISkin.Gold);
        UISkin.Place(tt.rectTransform, 0, 336, 1100, 54);
        TextMeshProUGUI st = UISkin.Text("Sub", box.transform, subtitle, UISkin.BodyFont, 20, UISkin.TextDim);
        UISkin.Place(st.rectTransform, 0, 296, 1100, 30);

        MakeScroll(box.transform, new Vector2(0, -10), new Vector2(1140, 560), out RectTransform content);
        GridLayoutGroup grid = content.gameObject.AddComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(150, 219);
        grid.spacing = new Vector2(14, 14);
        grid.padding = new RectOffset(10, 10, 10, 10);
        grid.childAlignment = TextAnchor.UpperCenter;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        Action close = () => { modalOpen = false; Destroy(root.gameObject); };

        foreach (CardData c in cards)
        {
            CardFace cf = CardFace.Create(content, c, 150);
            CardData captured = c;
            Image hit = cf.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            PointerRelay pr = cf.gameObject.AddComponent<PointerRelay>();
            pr.onEnter = () => { ShowPreview(captured); cf.SetGlow(onPick != null); };
            pr.onExit = () => cf.SetGlow(false);
            if (onPick != null)
            {
                cf.gameObject.AddComponent<HoverScale>();
                pr.onLeftClick = () => { close(); onPick(captured); };
            }
        }

        Button b = UISkin.Button(closeLabel, box.transform, UISkin.ButtonStyle.Gray, () => { close(); }, 22);
        UISkin.Place((RectTransform)b.transform, 0, -340, 220, 52);
    }

    public static ScrollRect MakeScroll(Transform parent, Vector2 pos, Vector2 size, out RectTransform content)
    {
        RectTransform view = UISkin.Rect("Scroll", parent);
        UISkin.Place(view, pos.x, pos.y, size.x, size.y);
        Image vb = view.gameObject.AddComponent<Image>();
        vb.color = new Color(0, 0, 0, 0.25f);
        view.gameObject.AddComponent<RectMask2D>();
        ScrollRect sr = view.gameObject.AddComponent<ScrollRect>();
        sr.horizontal = false;
        sr.scrollSensitivity = 40f;
        sr.movementType = ScrollRect.MovementType.Clamped;
        content = UISkin.Rect("Content", view);
        content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1);
        content.pivot = new Vector2(0.5f, 1);
        content.offsetMin = content.offsetMax = Vector2.zero;
        sr.content = content;
        sr.viewport = view;
        return sr;
    }

    // ── Duelist dialogue ──────────────────────────────────────────

    public IEnumerator Dialogue(DuelistData d, string line)
    {
        if (d == null || string.IsNullOrEmpty(line)) yield break;
        animating++;
        RectTransform root = UISkin.Rect("Dialogue", modalLayer);
        UISkin.Place(root, 0, -330, 1000, 190);
        Image box = UISkin.Panel9("Box", root, UISkin.Panel);
        UISkin.Stretch(box.rectTransform);
        Image portrait = UISkin.Image("Portrait", root, UISkin.Sprite("avatar"), Color.white);
        UISkin.Place(portrait.rectTransform, -420, 0, 130, 130);
        Portraits.Apply(portrait, Portraits.Shown(d), Color.Lerp(d.themeColor, Color.white, 0.25f));
        TextMeshProUGUI n = UISkin.Text("Name", root, d.DisplayName, UISkin.TitleFont, 28, UISkin.Gold, TextAlignmentOptions.Left);
        UISkin.Place(n.rectTransform, 80, 56, 760, 40);
        TextMeshProUGUI t = UISkin.Text("Line", root, "", UISkin.BodyFont, 28, UISkin.TextLight, TextAlignmentOptions.TopLeft);
        UISkin.Place(t.rectTransform, 80, -14, 760, 100);
        TextMeshProUGUI hint = UISkin.Text("Hint", root, "click to continue  >", UISkin.BodyFont, 16, UISkin.TextDim, TextAlignmentOptions.Right);
        UISkin.Place(hint.rectTransform, 340, -74, 280, 24);

        CanvasGroup g = root.gameObject.AddComponent<CanvasGroup>();
        yield return UISkin.Fade(g, 0, 1, 0.2f);
        for (int i = 0; i <= line.Length; i++)
        {
            t.text = line.Substring(0, i);
            if (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space))
            { t.text = line; yield return null; break; }
            yield return new WaitForSeconds(0.022f);
        }
        float wait = 0;
        while (wait < 6f && !(Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space)))
        { wait += Time.deltaTime; yield return null; }
        yield return UISkin.Fade(g, 1, 0, 0.15f);
        Destroy(root.gameObject);
        animating--;
    }

    // ── Results screen ────────────────────────────────────────────

    public class ResultInfo
    {
        public bool won;
        public string reason;
        public string rank;
        public int points;
        public List<string> statLines = new List<string>();
        public CardData reward;
        public int starchips;
        public int totalStarchips;
        public string continueLabel = "CONTINUE";
    }

    public IEnumerator Results(ResultInfo r)
    {
        bool done = false;
        RectTransform root = UISkin.Rect("Results", modalLayer);
        UISkin.Stretch(root);
        Image dim = UISkin.Image("Dim", root, UISkin.White, new Color(0, 0, 0, 0.78f), true);
        UISkin.Stretch(dim.rectTransform);
        CanvasGroup g = root.gameObject.AddComponent<CanvasGroup>();

        TextMeshProUGUI title = UISkin.Text("Title", root, r.won ? "VICTORY" : "DEFEAT", UISkin.TitleFont, 110,
                                            r.won ? UISkin.Gold : UISkin.Bad);
        UISkin.Place(title.rectTransform, 0, 410, 1400, 140);
        title.overflowMode = TextOverflowModes.Overflow;   // Ellipsis hides a line that is taller than its box
        title.fontStyle = FontStyles.Bold; title.characterSpacing = 20;
        title.outlineWidth = 0.15f; title.outlineColor = new Color32(0, 0, 0, 255);
        TextMeshProUGUI reason = UISkin.Text("Reason", root, r.reason, UISkin.BodyFont, 26, UISkin.TextLight);
        UISkin.Place(reason.rectTransform, 0, 330, 1400, 40);

        Image stats = UISkin.Panel9("Stats", root, UISkin.Panel);
        UISkin.Place(stats.rectTransform, -300, -40, 640, 600);
        TextMeshProUGUI rt = UISkin.Text("RankTitle", stats.transform, "DUEL RANK", UISkin.TitleFont, 22, UISkin.TextDim);
        UISkin.Place(rt.rectTransform, 0, 255, 600, 30);
        TextMeshProUGUI rank = UISkin.Text("Rank", stats.transform, r.won ? r.rank : "—", UISkin.TitleFont, 84, UISkin.Gold);
        UISkin.Place(rank.rectTransform, 0, 185, 600, 100);
        rank.overflowMode = TextOverflowModes.Overflow;
        rank.fontStyle = FontStyles.Bold;
        TextMeshProUGUI lines = UISkin.Text("Lines", stats.transform, string.Join("\n", r.statLines), UISkin.BodyFont, 22, UISkin.TextLight, TextAlignmentOptions.TopLeft);
        UISkin.Place(lines.rectTransform, 0, -95, 560, 400);
        lines.lineSpacing = 8;

        Image rew = UISkin.Panel9("Reward", root, UISkin.Panel);
        UISkin.Place(rew.rectTransform, 360, -40, 560, 600);
        TextMeshProUGUI rwt = UISkin.Text("RewardTitle", rew.transform, r.won ? "CARD OBTAINED" : "NO REWARD", UISkin.TitleFont, 26, UISkin.Gold);
        UISkin.Place(rwt.rectTransform, 0, 255, 520, 34);
        rwt.overflowMode = TextOverflowModes.Overflow;
        if (r.reward != null)
        {
            CardFace cf = CardFace.Create(rew.transform, r.reward, 250);
            ((RectTransform)cf.transform).anchoredPosition = new Vector2(0, 20);
            cf.SetGlow(true);
            StartCoroutine(UISkin.Scale(cf.transform, Vector3.one * 0.3f, Vector3.one, 0.45f));
        }
        string chips = r.won ? $"+{r.starchips} Starchips   (total {r.totalStarchips})" : $"Starchips: {r.totalStarchips}";
        TextMeshProUGUI sc = UISkin.Text("Chips", rew.transform, chips, UISkin.BoldFont, 24, UISkin.TextLight);
        UISkin.Place(sc.rectTransform, 0, -250, 520, 34);

        Button b = UISkin.Button(r.continueLabel, root, UISkin.ButtonStyle.Gold, () => done = true, 28);
        UISkin.Place((RectTransform)b.transform, 0, -420, 320, 70);

        yield return UISkin.Fade(g, 0, 1, 0.35f);
        yield return new WaitUntil(() => done);
        Destroy(root.gameObject);
    }

    // ── Small view classes ────────────────────────────────────────

    // ── Life point plates beside the field (always on screen) ─────

    private LPPlate playerPlate, enemyPlate;

    private void BuildLPPlates()
    {
        DuelistData opp = BattleManager.PendingDuelist;
        // Left of the field, level with each side's back row (the field-spell slot sits between them)
        enemyPlate = new LPPlate(boardLayer, new Vector2(-PileX, (EnemyST + EnemyM) / 2f + 40),
                                 opp != null ? opp.DisplayName : (bm != null ? bm.Opponent : "Opponent"), UISkin.EnemyRed);
        playerPlate = new LPPlate(boardLayer, new Vector2(-PileX, (PlayerST + PlayerM) / 2f - 40), "You", UISkin.PlayerBlue);
    }

    /// Side panels hug the screen edges so they stay visible on any window shape.
    private void PinPanelsToScreenEdges()
    {
        foreach (Transform t in hudLayer)
        {
            RectTransform rt = t as RectTransform;
            if (rt == null || rt.anchorMin != new Vector2(0.5f, 0.5f) || rt.anchorMax != new Vector2(0.5f, 0.5f)) continue;
            Vector2 p = rt.anchoredPosition;
            if (p.x <= LeftX + 1f)
            {
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
                rt.anchoredPosition = new Vector2(p.x + 960f, p.y);
            }
            else if (p.x >= RightX - 90f)
            {
                rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
                rt.anchoredPosition = new Vector2(p.x - 960f, p.y);
            }
        }
    }

    /// Big numbers must never be hidden: no wrapping/ellipsis, just draw (a tall font line
    /// used to make TMP hide the whole LP number).
    private static void NumberText(TextMeshProUGUI t)
    {
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        t.outlineWidth = 0.18f;
        t.outlineColor = new Color32(0, 0, 0, 200);
    }

    private class LPPlate
    {
        private readonly TextMeshProUGUI lp;
        private readonly Image fill;
        private readonly TextMeshProUGUI swords;
        private int shownSwords = -1;
        public RectTransform Root;

        public LPPlate(Transform parent, Vector2 pos, string name, Color accent)
        {
            Image bg = UISkin.Panel9("LPPlate_" + name, parent, UISkin.PanelDark);
            UISkin.Place(bg.rectTransform, pos.x, pos.y, 200, 104);
            Root = bg.rectTransform;
            Image stripe = UISkin.Image("Accent", bg.transform, UISkin.White, accent);
            UISkin.Place(stripe.rectTransform, 0, 44, 184, 4);
            TextMeshProUGUI n = UISkin.Text("Name", bg.transform, name.ToUpperInvariant(), UISkin.TitleFont, 15, accent);
            UISkin.Place(n.rectTransform, 0, 28, 184, 22);
            n.enableAutoSizing = true; n.fontSizeMin = 10; n.fontSizeMax = 15;
            lp = UISkin.Text("LP", bg.transform, "8000", UISkin.TitleFont, 40, Color.white);
            UISkin.Place(lp.rectTransform, 0, -4, 184, 56);
            lp.fontStyle = FontStyles.Bold;
            NumberText(lp);
            TextMeshProUGUI l = UISkin.Text("Label", bg.transform, "LP", UISkin.BodyFont, 13, UISkin.TextDim);
            UISkin.Place(l.rectTransform, 78, -10, 30, 20);
            Image barBg = UISkin.Image("BarBg", bg.transform, UISkin.White, new Color(0, 0, 0, 0.6f));
            UISkin.Place(barBg.rectTransform, 0, -38, 176, 10);
            fill = UISkin.Image("Bar", barBg.transform, UISkin.White, accent);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            UISkin.Stretch(fill.rectTransform, 1, 1);
            // Swords of Revealing Light: "can't attack" badge under the plate
            swords = UISkin.Text("Swords", bg.transform, "", UISkin.BodyFont, 14, UISkin.Gold);
            UISkin.Place(swords.rectTransform, 0, -66, 220, 22);
            NumberText(swords);
            swords.gameObject.SetActive(false);
        }

        public void SetSwords(int turns)
        {
            if (turns == shownSwords) return;
            shownSwords = turns;
            swords.gameObject.SetActive(turns > 0);
            if (turns > 0) swords.text = $"SWORDS - can't attack: {turns} turn{(turns == 1 ? "" : "s")}";
        }

        public void SetLP(int v)
        {
            v = Mathf.Max(0, v);
            lp.text = v.ToString();
            fill.fillAmount = Mathf.Clamp01(v / 8000f);
            lp.color = v <= 2000 ? UISkin.Bad : Color.white;
        }
    }

    private class SidePanel
    {
        public RectTransform Root;
        public Image av;
        private TextMeshProUGUI lp, counts;
        private Image lpFill, frame;
        private readonly Color accent;

        public SidePanel(Transform parent, Vector2 pos, string name, Sprite portrait, Color accent, Color theme)
        {
            this.accent = accent;
            frame = UISkin.Panel9("SidePanel_" + name, parent, UISkin.Panel);
            Root = frame.rectTransform;
            UISkin.Place(Root, pos.x, pos.y, PanelW, 230);

            Image ring = UISkin.Image("Ring", Root, UISkin.White, accent);
            UISkin.Place(ring.rectTransform, -98, 30, 114, 114);
            av = UISkin.Image("Portrait", Root, UISkin.Sprite("avatar"), Color.white);
            UISkin.Place(av.rectTransform, -98, 30, 106, 106);
            Portraits.Apply(av, portrait, Color.Lerp(theme, Color.white, 0.3f));
            ring.sprite = UISkin.Sprite("avatar"); ring.color = accent;

            TextMeshProUGUI n = UISkin.Text("Name", Root, name, UISkin.TitleFont, 22, UISkin.Gold, TextAlignmentOptions.Left);
            UISkin.Place(n.rectTransform, 60, 66, 190, 34);
            n.enableAutoSizing = true; n.fontSizeMin = 12; n.fontSizeMax = 22;
            TextMeshProUGUI lpl = UISkin.Text("LPLabel", Root, "LIFE POINTS", UISkin.BodyFont, 14, UISkin.TextDim, TextAlignmentOptions.Left);
            UISkin.Place(lpl.rectTransform, 60, 38, 190, 20);
            lp = UISkin.Text("LP", Root, "8000", UISkin.TitleFont, 46, Color.white, TextAlignmentOptions.Left);
            UISkin.Place(lp.rectTransform, 60, 0, 190, 64);
            lp.fontStyle = FontStyles.Bold;
            NumberText(lp);

            Image barBg = UISkin.Image("LPBarBg", Root, UISkin.White, new Color(0, 0, 0, 0.6f));
            UISkin.Place(barBg.rectTransform, 0, -60, PanelW - 36, 16);
            lpFill = UISkin.Image("LPBar", barBg.transform, UISkin.White, accent);
            lpFill.type = Image.Type.Filled;
            lpFill.fillMethod = Image.FillMethod.Horizontal;
            UISkin.Stretch(lpFill.rectTransform, 2, 2);

            counts = UISkin.Text("Counts", Root, "", UISkin.BodyFont, 18, UISkin.TextDim);
            UISkin.Place(counts.rectTransform, 0, -90, PanelW - 30, 24);
        }

        public void SetLP(int v)
        {
            v = Mathf.Max(0, v);
            lp.text = v.ToString();
            lpFill.fillAmount = Mathf.Clamp01(v / 8000f);
            lp.color = v <= 2000 ? UISkin.Bad : Color.white;
        }

        public void SetCounts(int deck, int hand)
        {
            counts.text = $"Deck  <b>{deck}</b>      Hand  <b>{hand}</b>";
        }

        public void SetActiveTurn(bool on)
        {
            frame.sprite = on ? UISkin.PanelLight : UISkin.Panel;
        }
    }

    private class Pile
    {
        private readonly CardFace top;
        private readonly Image back;
        private readonly TextMeshProUGUI label;
        private readonly bool showFace;

        public Pile(Transform parent, string title, Vector2 pos, bool faceUp, Action onClick)
        {
            showFace = faceUp;
            Image slot = UISkin.Image("Pile_" + title, parent, UISkin.Sprite("zone_other"), Color.white, true);
            UISkin.Place(slot.rectTransform, pos.x, pos.y, SlotW, SlotH);
            back = UISkin.Image("Back", slot.transform, UISkin.Sprite("card_back"), Color.white);
            UISkin.Place(back.rectTransform, 0, 0, SlotW - 8, SlotH - 8);
            for (int i = 1; i <= 3; i++)
            {
                Image layer = UISkin.Image("Layer" + i, slot.transform, UISkin.Sprite("card_back"), new Color(0.6f, 0.6f, 0.6f));
                UISkin.Place(layer.rectTransform, -i * 2, -i * 2, SlotW - 8, SlotH - 8);
                layer.transform.SetAsFirstSibling();
            }
            top = CardFace.Create(slot.transform, null, SlotW - 8);
            top.gameObject.SetActive(false);
            Image cb = UISkin.Image("CountBg", slot.transform, UISkin.Sprite("panel_dark", 26), Color.white);
            cb.type = Image.Type.Sliced;
            UISkin.Place(cb.rectTransform, 0, -SlotH / 2 + 2, 92, 30);
            label = UISkin.Text("Count", cb.transform, "", UISkin.BoldFont, 18, UISkin.TextLight);
            UISkin.Stretch(label.rectTransform);
            TextMeshProUGUI t = UISkin.Text("Title", slot.transform, title.ToUpperInvariant(), UISkin.TitleFont, 13, UISkin.TextDim);
            UISkin.Place(t.rectTransform, 0, SlotH / 2 + 12, 160, 20);

            PointerRelay pr = slot.gameObject.AddComponent<PointerRelay>();
            pr.onLeftClick = onClick;
            pr.onEnter = () => { if (Instance != null && top.gameObject.activeSelf) Instance.ShowPreview(top.Data); };
            if (onClick != null) slot.gameObject.AddComponent<HoverScale>();
        }

        public void SetCount(int n, CardData topCard)
        {
            label.text = n.ToString();
            back.gameObject.SetActive(!showFace && n > 0);
            foreach (Transform t in back.transform.parent)
                if (t.name.StartsWith("Layer")) t.gameObject.SetActive(n > 1);
            if (showFace)
            {
                bool has = topCard != null;
                if (top.gameObject.activeSelf != has) top.gameObject.SetActive(has);
                if (has && top.Data != topCard) top.Show(topCard);
            }
        }
    }
}
