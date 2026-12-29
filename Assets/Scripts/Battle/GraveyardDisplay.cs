using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class GraveyardDisplay : MonoBehaviour
{
    [Header("References")]
    public GameObject viewerPanel;
    public Transform cardListContainer;
    public GameObject cardEntryPrefab;
    public TextMeshProUGUI graveyardCountText;
    public Button openButton;
    public Button closeButton;

    private List<CardData> graveyardCards = new List<CardData>();

    void Start()
    {
        openButton.onClick.AddListener(OpenViewer);
        closeButton.onClick.AddListener(CloseViewer);
        viewerPanel.SetActive(false);
        UpdateCount();
    }

    // Called by BattleField with CardData (not CardInstance)
    public void AddCard(CardData data)
    {
        graveyardCards.Add(data);
        UpdateCount();
    }

    public void RemoveCard(CardData data)
    {
        graveyardCards.Remove(data);
        UpdateCount();

        // Refresh the viewer if it is open
        if (viewerPanel.activeSelf)
            RefreshList();
    }
    private void OpenViewer()
    {
        viewerPanel.SetActive(true);
        RefreshList();
    }

    private void CloseViewer()
    {
        viewerPanel.SetActive(false);
    }

    private void RefreshList()
    {
        foreach (Transform child in cardListContainer)
            Destroy(child.gameObject);

        foreach (CardData data in graveyardCards)
        {
            GameObject entry = Instantiate(cardEntryPrefab, cardListContainer);

            TextMeshProUGUI nameText =
                entry.GetComponentInChildren<TextMeshProUGUI>();
            if (nameText != null)
                nameText.text = data.cardName;

            // Find the artwork Image — skip the root Image (background)
            Image[] images = entry.GetComponentsInChildren<Image>();
            foreach (Image img in images)
            {
                if (img.gameObject.name == "EntryArtwork")
                {
                    img.sprite = data.artwork;
                    break;
                }
            }
        }
    }

    private void UpdateCount()
    {
        if (graveyardCountText != null)
            graveyardCountText.text = $"GY: {graveyardCards.Count}";
    }
}