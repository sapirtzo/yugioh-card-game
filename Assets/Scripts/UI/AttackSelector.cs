using UnityEngine;

/// Kept so the existing BattleScene component still loads.
/// All attack selection now lives in DuelInput.
public class AttackSelector : MonoBehaviour
{
    public static AttackSelector Instance;

    void Awake() => Instance = this;

    public void OnZoneClicked(CardZone zone)
    {
        if (DuelInput.Instance != null) DuelInput.Instance.OnZoneClicked(zone);
    }
}
