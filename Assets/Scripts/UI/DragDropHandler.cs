using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

/// Drag & drop for the hand:
///  * drop a card on another card in your hand  -> the two are fused (dragged card first)
///  * drop a card on a zone / one of your monsters -> it is played there, together with any
///    cards you had already selected (numbered) for a fusion.
[RequireComponent(typeof(CardInstance))]
public class DragDropHandler : MonoBehaviour,
    IBeginDragHandler, IDragHandler, IEndDragHandler
{
    private CardInstance cardInstance;
    private RectTransform rectTransform;
    private CanvasGroup canvasGroup;
    private Canvas rootCanvas;

    private Transform originalParent;
    private int originalSiblingIndex;
    private bool dragging;

    // Kept for compatibility with older code; face-down is now chosen in a dialog.
    public static bool nextPlacementFaceDown = false;

    /// True while any hand card is being dragged (hover effects pause meanwhile).
    public static bool IsDragging { get; private set; }
    public static CardInstance Current { get; private set; }

    [Header("References")]
    public BattleField battleField;
    public HandManager handManager;

    void Awake()
    {
        cardInstance = GetComponent<CardInstance>();
        rectTransform = GetComponent<RectTransform>();
        canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null) canvasGroup = gameObject.AddComponent<CanvasGroup>();
    }

    private bool CanDrag()
    {
        BattleManager bm = BattleManager.Instance;
        return bm != null && !bm.gameOver &&
               cardInstance.inHand && !cardInstance.isEnemyCard &&
               handManager != null && !handManager.isEnemyHand &&
               bm.currentState == GameState.PlayerMainPhase &&
               bm.CanPlayFromHand(true) && !bm.revivePanelOpen &&
               (RuntimeUI.Instance == null || !RuntimeUI.Instance.IsPromptOpen);
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        dragging = CanDrag();
        if (!dragging) return;
        IsDragging = true;
        Current = cardInstance;

        originalParent = transform.parent;
        originalSiblingIndex = transform.GetSiblingIndex();
        if (handManager != null && handManager.hovered == cardInstance) handManager.hovered = null;

        // Lift the card onto the top canvas so it draws above the board while it follows the mouse.
        rootCanvas = GetComponentInParent<Canvas>().rootCanvas;
        transform.SetParent(rootCanvas.transform, true);
        transform.SetAsLastSibling();
        transform.localScale = Vector3.one * 1.08f;
        CardDisplay disp = GetComponent<CardDisplay>();
        if (disp != null) disp.Face.SetLift(0f);

        canvasGroup.blocksRaycasts = false;
        canvasGroup.alpha = 0.9f;
        FollowPointer(eventData);
        DuelInput.Instance?.OnDragStarted(cardInstance);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!dragging) return;
        FollowPointer(eventData);
        transform.SetAsLastSibling();

        CardInstance overCard; CardZone overZone;
        FindUnderPointer(eventData, out overCard, out overZone);
        DuelInput.Instance?.UpdateDragPreview(cardInstance, overCard, overZone);
    }

    private void FindUnderPointer(PointerEventData eventData, out CardInstance otherHandCard, out CardZone zone)
    {
        otherHandCard = null; zone = null;
        var hits = new List<RaycastResult>();
        if (EventSystem.current != null) EventSystem.current.RaycastAll(eventData, hits);
        foreach (var h in hits)
        {
            if (h.gameObject == null) continue;
            CardInstance ci = h.gameObject.GetComponentInParent<CardInstance>();
            if (ci != null && ci != cardInstance && ci.inHand && !ci.isEnemyCard) { otherHandCard = ci; return; }
            CardZone z = h.gameObject.GetComponentInParent<CardZone>();
            if (z != null) { zone = z; return; }
        }
    }

    private void FollowPointer(PointerEventData eventData)
    {
        RectTransform canvasRt = (RectTransform)rootCanvas.transform;
        Camera cam = rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : rootCanvas.worldCamera;
        Vector3 world;
        if (RectTransformUtility.ScreenPointToWorldPointInRectangle(canvasRt, eventData.position, cam, out world))
            transform.position = world;
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (!dragging) return;
        dragging = false;
        IsDragging = false;
        Current = null;

        canvasGroup.blocksRaycasts = true;
        canvasGroup.alpha = 1f;
        transform.localScale = Vector3.one;

        // Work out what is under the pointer before anything moves.
        BattleBoard.Instance?.HideFusionPreview();
        CardZone zone;
        CardInstance otherHandCard;
        FindUnderPointer(eventData, out otherHandCard, out zone);

        // Always go back to the hand first; DuelInput moves the card if the play succeeds.
        transform.SetParent(originalParent, false);
        transform.SetSiblingIndex(Mathf.Min(originalSiblingIndex, originalParent.childCount - 1));
        DuelInput.Instance?.RefreshHand();

        if (DuelInput.Instance == null) return;
        if (otherHandCard != null) DuelInput.Instance.OnCardDroppedOnCard(cardInstance, otherHandCard);
        else if (zone != null) DuelInput.Instance.OnCardDroppedOnZone(cardInstance, zone);
    }

    void OnDisable()
    {
        if (dragging) { dragging = false; IsDragging = false; Current = null; BattleBoard.Instance?.HideFusionPreview(); }
    }
}
