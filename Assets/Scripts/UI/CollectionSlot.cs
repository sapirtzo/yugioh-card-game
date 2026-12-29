using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class CollectionSlot : MonoBehaviour
{
    [Header("References")]
    public Image artworkImage;
    public TextMeshProUGUI nameText;
    public TextMeshProUGUI atkDefText;
    public TextMeshProUGUI countText;   // shows "x2" if duplicates exist
    public Button addButton;

    private CardData cardData;
    private DeckBuilderUI deckBuilder;

    public void Setup(CardData data, int count, DeckBuilderUI builder)
    {
        cardData = data;
        deckBuilder = builder;

        artworkImage.sprite = data.artwork;
        nameText.text = data.cardName;
        countText.text = count > 1 ? $"x{count}" : "";

        atkDefText.text = data.cardType == CardType.Monster
            ? $"{data.atk} / {data.def}"
            : data.cardType.ToString();

        addButton.onClick.AddListener(OnAddClicked);
    }

    private void OnAddClicked()
    {
        deckBuilder.AddToDeck(cardData);
    }

    public void SetAddable(bool canAdd)
    {
        addButton.interactable = canAdd;
    }
}