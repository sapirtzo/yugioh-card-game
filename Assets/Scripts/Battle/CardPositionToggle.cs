using UnityEngine;

/// Visual helper that rotates a card for Attack (upright) or Defense (sideways).
/// Position changes are decided by DuelInput / AIController, not by clicks here.
[RequireComponent(typeof(CardInstance))]
public class CardPositionToggle : MonoBehaviour
{
    private CardInstance cardInstance;
    private const float DefenseRotation = 90f;

    void Awake()
    {
        cardInstance = GetComponent<CardInstance>();
    }

    private CardInstance Card
    {
        get
        {
            if (cardInstance == null) cardInstance = GetComponent<CardInstance>();
            return cardInstance;
        }
    }

    public void SetAttack()
    {
        Card.position = CardPosition.Attack;
        transform.localRotation = Quaternion.identity;
        if (!Card.inHand) transform.localScale = Vector3.one;
        Card.Refresh();
    }

    public void SetDefense()
    {
        Card.position = CardPosition.Defense;
        transform.localRotation = Quaternion.Euler(0f, 0f, DefenseRotation);
        transform.localScale = Vector3.one * 0.78f;   // fits between the neighbouring zones
        Card.Refresh();
    }

    public void SetFaceDownDefense()
    {
        Card.isFaceDown = true;
        SetDefense();
    }

    public void Apply(CardPosition pos)
    {
        if (pos == CardPosition.Attack) SetAttack(); else SetDefense();
    }
}
