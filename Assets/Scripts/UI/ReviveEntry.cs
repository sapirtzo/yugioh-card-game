using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.EventSystems;

public class ReviveEntry : MonoBehaviour, IPointerClickHandler
{
    [Header("Wire in Inspector")]
    public Image artworkImage;
    public TextMeshProUGUI nameText;
    public TextMeshProUGUI statsText;

    private Action<CardData> onChosen;
    private CardData cardData;

    private float lastClickTime = 0f;
    private const float DoubleClickThreshold = 0.35f;

    public void Setup(CardData data, Action<CardData> callback)
    {
        cardData = data;
        onChosen = callback;

        if (artworkImage != null && data.artwork != null)
            artworkImage.sprite = data.artwork;

        if (nameText != null) nameText.text = data.cardName;
        if (statsText != null) statsText.text = $"ATK {data.atk}  /  DEF {data.def}";
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        float timeSinceLastClick = Time.time - lastClickTime;

        if (timeSinceLastClick <= DoubleClickThreshold)
        {
            onChosen?.Invoke(cardData);
            lastClickTime = 0f;
        }
        else
        {
            lastClickTime = Time.time;
        }
    }
}