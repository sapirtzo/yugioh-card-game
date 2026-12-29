using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class DeckBuilderUI : MonoBehaviour
{
    // ── Inspector references ──────────────────────────────────────

    [Header("Panel")]
    public GameObject panel;

    [Header("Deck side")]
    public Transform deckSlotsContainer;
    public GameObject deckSlotPrefab;
    public TextMeshProUGUI deckCountText;    // "Deck: 20 / 40"

    [Header("Collection side")]
    public Transform collectionContainer;
    public GameObject collectionSlotPrefab;

    [Header("Filter")]
    public TMP_InputField searchInput;
    public Button filterMonsterBtn;
    public Button filterSpellBtn;
    public Button filterTrapBtn;
    public Button filterAllBtn;

    [Header("Action buttons")]
    public Button saveButton;
    public Button closeButton;

    [Header("Settings")]
    public int minDeckSize = CardDatabase.StandardDeckSize;   // Forbidden Memories decks are exactly 40
    public int maxDeckSize = CardDatabase.StandardDeckSize;
    public int maxCopies = 3;   // max copies of one card in the deck

    // ── Runtime state ─────────────────────────────────────────────

    private List<CardData> deckList = new List<CardData>();
    private CardType? activeFilter = null;
    private string searchQuery = "";

    // ── Lifecycle ─────────────────────────────────────────────────

    void Start()
    {
        saveButton.onClick.AddListener(OnSave);
        closeButton.onClick.AddListener(OnClose);

        filterAllBtn.onClick.AddListener(() => SetFilter(null));
        filterMonsterBtn.onClick.AddListener(() => SetFilter(CardType.Monster));
        filterSpellBtn.onClick.AddListener(() => SetFilter(CardType.Spell));
        filterTrapBtn.onClick.AddListener(() => SetFilter(CardType.Trap));

        searchInput.onValueChanged.AddListener(OnSearchChanged);

        panel.SetActive(false);
    }

    // ── Public API ────────────────────────────────────────────────

    public void Open()
    {
        panel.SetActive(true);
        PlayerController.InputLocked = true;

        // Copy the current active deck so edits can be cancelled
        deckList = new List<CardData>(WorldManager.Instance.activeDeck);

        RefreshDeckPanel();
        RefreshCollectionPanel();
    }

    public void AddToDeck(CardData card)
    {
        if (deckList.Count >= maxDeckSize)
        {
            Debug.LogWarning("Deck is full.");
            return;
        }

        int copies = deckList.Count(c => c == card);
        int owned = WorldManager.Instance.collection.Count(c => c == card);
        if (copies >= maxCopies || copies >= owned)
        {
            Debug.LogWarning($"Already have {maxCopies} copies of {card.cardName}.");
            return;
        }

        deckList.Add(card);
        RefreshDeckPanel();
        RefreshCollectionPanel();
    }

    public void RemoveFromDeck(CardData card, DeckSlot slot)
    {
        deckList.Remove(card);
        Destroy(slot.gameObject);
        RefreshDeckCounter();
        RefreshCollectionPanel(); // re-enable add buttons if under copy limit
    }

    // ── Filter & search ───────────────────────────────────────────

    private void SetFilter(CardType? type)
    {
        activeFilter = type;
        RefreshCollectionPanel();
    }

    private void OnSearchChanged(string query)
    {
        searchQuery = query.ToLower();
        RefreshCollectionPanel();
    }

    // ── Refresh ───────────────────────────────────────────────────

    private void RefreshDeckPanel()
    {
        foreach (Transform child in deckSlotsContainer)
            Destroy(child.gameObject);

        foreach (CardData card in deckList)
        {
            GameObject go = Instantiate(deckSlotPrefab, deckSlotsContainer);
            DeckSlot slot = go.GetComponent<DeckSlot>();
            slot.Setup(card, this);
        }

        RefreshDeckCounter();
    }

    private void RefreshDeckCounter()
    {
        deckCountText.text = $"Deck: {deckList.Count} / {maxDeckSize}";

        // Tint red when below minimum
        deckCountText.color = deckList.Count < minDeckSize
            ? Color.red
            : Color.white;
    }

    private void RefreshCollectionPanel()
    {
        foreach (Transform child in collectionContainer)
            Destroy(child.gameObject);

        // Group collection into distinct cards + counts
        Dictionary<CardData, int> counts = new Dictionary<CardData, int>();
        foreach (CardData card in WorldManager.Instance.collection)
        {
            if (!counts.ContainsKey(card)) counts[card] = 0;
            counts[card]++;
        }

        foreach (var pair in counts)
        {
            CardData card = pair.Key;
            int count = pair.Value;

            // Apply type filter
            if (activeFilter.HasValue && card.cardType != activeFilter.Value)
                continue;

            // Apply search filter
            if (!string.IsNullOrEmpty(searchQuery) &&
                !card.cardName.ToLower().Contains(searchQuery))
                continue;

            GameObject go = Instantiate(collectionSlotPrefab, collectionContainer);
            CollectionSlot slot = go.GetComponent<CollectionSlot>();
            slot.Setup(card, count, this);

            // Disable add button if deck is full or copy limit reached
            int copiesInDeck = deckList.Count(c => c == card);
            slot.SetAddable(
                deckList.Count < maxDeckSize &&
                copiesInDeck < maxCopies &&
                copiesInDeck < count);
        }
    }

    // ── Save / Close ──────────────────────────────────────────────

    private void OnSave()
    {
        if (deckList.Count < minDeckSize)
        {
            Debug.LogWarning(
                $"Deck needs at least {minDeckSize} cards. " +
                $"Currently has {deckList.Count}.");
            return;
        }

        WorldManager.Instance.activeDeck = new List<CardData>(deckList);
        WorldManager.Instance.SaveProgress();
        Debug.Log("Deck saved.");
        OnClose();
    }

    private void OnClose()
    {
        panel.SetActive(false);
        PlayerController.InputLocked = false;
    }
}