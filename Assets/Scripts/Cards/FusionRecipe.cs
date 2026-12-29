using UnityEngine;

[CreateAssetMenu(fileName = "NewFusionRecipe", menuName = "YuGiOh/FusionRecipe")]
public class FusionRecipe : ScriptableObject
{
    [Tooltip("First material — order does not matter")]
    public CardData materialA;

    [Tooltip("Second material — order does not matter")]
    public CardData materialB;

    [Tooltip("The card produced by this fusion")]
    public CardData result;
}