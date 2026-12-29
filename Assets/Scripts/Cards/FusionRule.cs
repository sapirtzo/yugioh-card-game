using System.Collections.Generic;
using UnityEngine;

/// Forbidden Memories style "generic" fusion:
///   <tagA> + <tagB>  ->  the weakest card in <results> whose ATK is
///   higher than BOTH materials. If none is stronger, the fusion fails.
/// Tags are a card's MonsterType (e.g. "Dragon"), its FusionType, or any
/// of its extraFusionTags (e.g. "Female").
[CreateAssetMenu(fileName = "NewFusionRule", menuName = "YuGiOh/FusionRule")]
public class FusionRule : ScriptableObject
{
    public string tagA;
    public string tagB;
    public List<CardData> results = new List<CardData>();

    public bool Matches(CardData a, CardData b)
    {
        return (HasTag(a, tagA) && HasTag(b, tagB)) ||
               (HasTag(a, tagB) && HasTag(b, tagA));
    }

    private static bool HasTag(CardData c, string tag)
    {
        if (c == null || string.IsNullOrEmpty(tag)) return false;
        foreach (var t in c.FusionTags())
            if (string.Equals(t, tag, System.StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }
}
