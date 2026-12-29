using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// Card visuals for a CardInstance. Uses CardFace to draw the full
/// Forbidden Memories style card; the prefab's old simple children are hidden.
public class CardDisplay : MonoBehaviour
{
    [Header("Legacy child references (hidden at runtime)")]
    public Image artworkImage;
    public TextMeshProUGUI nameText;
    public TextMeshProUGUI atkText;
    public TextMeshProUGUI defText;

    [Header("Card back sprite (optional - the skin's back is used if empty)")]
    public Sprite cardBackSprite;

    private CardFace face;

    public CardFace Face
    {
        get
        {
            if (face == null) Setup();
            return face;
        }
    }

    private void Setup()
    {
        if (artworkImage != null) artworkImage.gameObject.SetActive(false);
        if (nameText != null) nameText.gameObject.SetActive(false);
        if (atkText != null) atkText.gameObject.SetActive(false);
        if (defText != null) defText.gameObject.SetActive(false);

        // Keep a transparent root graphic so the card still receives clicks
        Image rootImg = GetComponent<Image>();
        if (rootImg == null) rootImg = gameObject.AddComponent<Image>();
        rootImg.sprite = null;
        rootImg.color = new Color(0, 0, 0, 0);
        rootImg.raycastTarget = true;

        face = gameObject.AddComponent<CardFace>();
    }

    public void Refresh(CardInstance instance)
    {
        if (instance == null || instance.data == null) return;

        bool hidden = instance.isEnemyCard && (instance.inHand || instance.isFaceDown);
        bool ownFaceDown = !instance.isEnemyCard && instance.isFaceDown;
        bool showBoth = instance.inHand;
        Face.Show(instance.data, instance.CurrentAtk, instance.CurrentDef, hidden, ownFaceDown,
                  instance.guardianStar, showBoth);
        // FM dims a card that has already acted this turn
        Face.SetDimmed(!instance.inHand && instance.hasAttackedThisTurn && instance.data.IsMonster && !hidden);
    }

    public void SetSelectionIndex(int index)
    {
        Face.SetBadge(index);
        Face.SetGlow(index > 0);
    }
}
