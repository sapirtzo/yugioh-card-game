using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// One physical card in the duel (in a hand or on the field).
public class CardInstance : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public CardData data;
    public CardPosition position;
    public bool isFaceDown;
    public bool hasAttackedThisTurn;
    [HideInInspector] public bool switchedAfterAttack;   // went to defense after attacking this turn
    public bool positionChangedThisTurn;
    public bool wasFlippedFaceUp;

    [Tooltip("True if the computer owns this card (kept for the whole duel).")]
    public bool isEnemyCard = false;
    [Tooltip("True while the card sits in a hand.")]
    public bool inHand = true;

    [Header("Forbidden Memories state")]
    public GuardianStar guardianStar = GuardianStar.None;
    public int equipBonus;           // permanent ATK/DEF bonus from equips (+500 per equip level)
    public int levelPenalty;         // Spellbinding Circle / Shadow Spell (removed by Cursebreaker)

    public bool IsPlayerOwned => !isEnemyCard;

    // ── Stats ─────────────────────────────────────────────────────

    /// ATK including equips and the active field (no Guardian Star bonus).
    public int CurrentAtk => data == null ? 0 : Mathf.Clamp(data.atk + equipBonus - levelPenalty + FieldModifier(), 0, 9999);
    public int CurrentDef => data == null ? 0 : Mathf.Clamp(data.def + equipBonus - levelPenalty + FieldModifier(), 0, 9999);

    private int FieldModifier()
    {
        if (BattleManager.Instance == null || inHand) return 0;
        return BattleManager.Instance.FieldModifierFor(data);
    }

    // ── Setup ─────────────────────────────────────────────────────

    public void Initialize(CardData cardData)
    {
        data = cardData;
        position = CardPosition.Attack;
        hasAttackedThisTurn = false;
        positionChangedThisTurn = false;
        wasFlippedFaceUp = false;
        isFaceDown = false;
        inHand = true;
        equipBonus = 0;
        levelPenalty = 0;
        guardianStar = cardData != null ? cardData.guardianStar1 : GuardianStar.None;

        GetComponent<CardPositionToggle>()?.SetAttack();
        Refresh();
    }

    public void Refresh() => GetComponent<CardDisplay>()?.Refresh(this);

    void Awake()
    {
        Button btn = GetComponent<Button>();
        if (btn == null) btn = gameObject.AddComponent<Button>();

        ColorBlock cb = btn.colors;
        cb.highlightedColor = Color.white;
        cb.pressedColor = new Color(0.9f, 0.9f, 0.9f);
        cb.selectedColor = Color.white;
        btn.colors = cb;
        btn.transition = Selectable.Transition.None;
        btn.onClick.AddListener(OnCardClicked);
    }

    void Update()
    {
        // Right-click a card to flip it / inspect it
        if (Input.GetMouseButtonDown(1))
        {
            RectTransform rt = GetComponent<RectTransform>();
            Canvas c = GetComponentInParent<Canvas>();
            Camera cam = (c != null && c.renderMode != RenderMode.ScreenSpaceOverlay)
                ? c.worldCamera : null;
            if (rt != null && RectTransformUtility.RectangleContainsScreenPoint(rt, Input.mousePosition, cam))
                DuelInput.Instance?.OnCardRightClicked(this);
        }
    }

    public void OnPointerEnter(PointerEventData e)
    {
        BattleBoard.Instance?.ShowPreview(this);
        if (DragDropHandler.IsDragging) return;
        if (inHand && !isEnemyCard)
        {
            HandManager h = GetComponentInParent<HandManager>();
            if (h == null && BattleManager.Instance != null) h = BattleManager.Instance.playerHand;
            if (h != null) { h.hovered = this; DuelInput.Instance?.RefreshHand(); }
        }
    }

    public void OnPointerExit(PointerEventData e)
    {
        if (DragDropHandler.IsDragging) return;
        if (inHand && !isEnemyCard && BattleManager.Instance != null && BattleManager.Instance.playerHand.hovered == this)
        {
            BattleManager.Instance.playerHand.hovered = null;
            DuelInput.Instance?.RefreshHand();
        }
    }

    public void OnCardClicked()
    {
        if (DuelInput.Instance == null) return;

        if (inHand)
        {
            DuelInput.Instance.OnHandCardClicked(this);
            return;
        }

        CardZone zone = GetComponentInParent<CardZone>();
        if (zone != null) DuelInput.Instance.OnZoneClicked(zone);
    }

    // ── Face up / down ────────────────────────────────────────────

    public void FlipFaceUp()
    {
        if (!isFaceDown) return;
        isFaceDown = false;
        wasFlippedFaceUp = true;
        Refresh();
    }

    public void PlaceFaceDown()
    {
        isFaceDown = true;
        Refresh();
    }
}

public enum CardPosition { Attack, Defense }
