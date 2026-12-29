using UnityEngine;
using UnityEngine.UI;

public class CardZone : MonoBehaviour
{
    public bool IsOccupied => currentCard != null;
    public CardInstance currentCard;

    [Header("Highlight")]
    public Image highlightOverlay;

    private Button zoneButton;

    [Header("Graveyard mode - stack cards, only show top")]
    public bool isGraveyardZone = false;

    void Awake()
    {
        zoneButton = GetComponent<Button>();
        if (zoneButton == null)
            zoneButton = gameObject.AddComponent<Button>();

        ColorBlock cb = zoneButton.colors;
        cb.highlightedColor = Color.white;
        cb.pressedColor = Color.white;
        cb.selectedColor = Color.white;
        zoneButton.colors = cb;

        zoneButton.onClick.AddListener(OnZoneButtonClicked);

        // Some zones in the scene have no overlay assigned - make a simple one.
        if (highlightOverlay == null && !isGraveyardZone)
        {
            GameObject go = new GameObject("HighlightOverlay (auto)", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(transform, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(-5f, -5f); rt.offsetMax = new Vector2(5f, 5f);
            highlightOverlay = go.GetComponent<Image>();
            highlightOverlay.color = new Color(1f, 0.9f, 0.2f, 0.35f);
            highlightOverlay.raycastTarget = false;
        }
        if (highlightOverlay != null) highlightOverlay.raycastTarget = false;
        SetHighlight(false);
    }

    public void OnZoneButtonClicked()
    {
        if (isGraveyardZone) return;
        if (DuelInput.Instance != null) DuelInput.Instance.OnZoneClicked(this);
    }

    public void PlaceCard(CardInstance card)
    {
        if (card == null) return;
        currentCard = card;
        card.inHand = false;
        card.transform.SetParent(transform, false);
        card.transform.SetAsLastSibling();

        RectTransform rt = card.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            Vector2 zs = ((RectTransform)transform).sizeDelta;
            rt.sizeDelta = zs.x > 10f ? zs - new Vector2(6f, 6f) : new Vector2(112f, 166f);
            rt.localScale = Vector3.one;
        }

        CanvasGroup cg = card.GetComponent<CanvasGroup>();
        if (cg != null) { cg.alpha = 1f; cg.blocksRaycasts = true; }

        card.Refresh();
    }

    public CardInstance RemoveCard()
    {
        CardInstance card = currentCard;
        currentCard = null;
        return card;
    }

    public void SetHighlight(bool on)
    {
        if (highlightOverlay == null) return;
        highlightOverlay.gameObject.SetActive(on);
        if (on) highlightOverlay.transform.SetAsLastSibling();   // draw on top of the card
    }
}
