using System.Collections.Generic;
using UnityEngine;

public class HandManager : MonoBehaviour
{
    public List<CardInstance> cards = new List<CardInstance>();

    [Header("References")]
    public GameObject cardPrefab;       // prefab with CardInstance + CardDisplay
    public Transform handContainer;     // UI parent for hand cards
    public DeckManager deck;

    [Header("Settings")]
    public bool isEnemyHand = false;
    public int maxHandSize = 5;
    public float spacing = 120f;
    public float selectedRaise = 25f;
    public Vector2 cardSize = new Vector2(100f, 146f);
    [Tooltip("Cards squeeze together when the hand gets wider than this.")]
    public float maxWidth = 800f;
    [HideInInspector] public CardInstance hovered;

    /// Draw a single card. Returns null when the hand is full or the deck is empty.
    public CardInstance DrawCard(DeckManager sourceDeck = null)
    {
        DeckManager target = sourceDeck != null ? sourceDeck : deck;
        if (target == null || cards.Count >= maxHandSize) return null;

        CardData drawn = target.DrawCard();
        if (drawn == null) return null;

        Transform parent = handContainer != null ? handContainer : transform;
        GameObject go = Instantiate(cardPrefab, parent);
        ((RectTransform)go.transform).sizeDelta = cardSize;
        CardInstance instance = go.GetComponent<CardInstance>();
        instance.isEnemyCard = isEnemyHand;
        instance.Initialize(drawn);

        DragDropHandler drag = go.GetComponent<DragDropHandler>();
        if (drag != null)
        {
            drag.battleField = FindFirstObjectByType<BattleField>();
            drag.handManager = this;
        }

        cards.Add(instance);
        RefreshLayout();
        return instance;
    }

    public int MissingCards => Mathf.Max(0, maxHandSize - cards.Count);

    public void RemoveCard(CardInstance card)
    {
        if (card == null) return;
        cards.Remove(card);
        card.inHand = false;
        card.GetComponent<CardDisplay>()?.SetSelectionIndex(0);
        RefreshLayout();
    }

    /// Evenly space cards along the hand container; selected cards are raised.
    public void RefreshLayout(IList<CardInstance> selected = null, ICollection<CardInstance> fusable = null)
    {
        cards.RemoveAll(c => c == null);
        int count = cards.Count;
        if (count == 0) return;

        float step = spacing;
        if (count > 1 && (count - 1) * step + cardSize.x > maxWidth)
            step = (maxWidth - cardSize.x) / (count - 1);
        float startX = -(count - 1) * step / 2f;

        Transform container = handContainer != null ? handContainer : transform;
        for (int i = 0; i < count; i++)
        {
            RectTransform rt = cards[i].GetComponent<RectTransform>();
            if (rt == null) continue;
            // A card being dragged lives on the top canvas for the duration of the drag - leave it alone.
            if (rt.parent != container) continue;
            int sel = selected != null ? selected.IndexOf(cards[i]) + 1 : 0;
            float raise = sel > 0 ? selectedRaise : (cards[i] == hovered && !isEnemyHand ? selectedRaise * 0.6f : 0f);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = cardSize;
            rt.anchoredPosition = new Vector2(startX + i * step, 0f);
            rt.localRotation = Quaternion.identity;
            rt.localScale = Vector3.one;
            CardDisplay disp = cards[i].GetComponent<CardDisplay>();
            if (disp != null)
            {
                disp.SetSelectionIndex(sel);
                if (sel == 0 && fusable != null && fusable.Contains(cards[i])) disp.Face.SetGlow(true, "glow_blue");
                disp.Face.SetLift(raise);
            }
            rt.SetSiblingIndex(i);
        }
        if (hovered != null && cards.Contains(hovered) && hovered.transform.parent == container)
            hovered.transform.SetAsLastSibling();
    }
}
