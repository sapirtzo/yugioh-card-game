using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class DeckSlot : MonoBehaviour
{
    [Header("References")]
    public Image artworkImage;
    public TextMeshProUGUI nameText;
    public TextMeshProUGUI atkDefText;
    public Button removeButton;

    private CardData cardData;
    private DeckBuilderUI deckBuilder;

    public void Setup(CardData data, DeckBuilderUI builder)
    {
        cardData = data;
        deckBuilder = builder;

        artworkImage.sprite = data.artwork;
        nameText.text = data.cardName;

        atkDefText.text = data.cardType == CardType.Monster
            ? $"{data.atk} / {data.def}"
            : data.cardType.ToString();

        removeButton.onClick.AddListener(OnRemoveClicked);
    }

    private void OnRemoveClicked()
    {
        deckBuilder.RemoveFromDeck(cardData, this);
    }
}