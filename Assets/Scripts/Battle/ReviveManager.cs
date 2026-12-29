using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class ReviveManager : MonoBehaviour
{
    public static ReviveManager Instance;

    [Header("References")]
    public BattleField battleField;
    public GameObject cardPrefab;

    [Header("Revive UI Panel")]
    public GameObject revivePanel;
    public Transform reviveListContainer;
    public GameObject reviveEntryPrefab;
    public Button closeButton;

    void Awake()
    {
        Instance = this;
        if (revivePanel != null) revivePanel.SetActive(false);
        if (closeButton != null) closeButton.onClick.AddListener(ClosePanel);
    }

    // ── Public API ────────────────────────────────────────────────

    /// Call this when the player activates a revival Spell card.
    /// Opens the graveyard picker and spawns the chosen monster on the field.
    public void OpenRevivePanel()
    {
        List<CardData> graveyard = battleField.GetPlayerGraveyard();
        List<CardData> monsters = graveyard.FindAll(
            c => c.cardType == CardType.Monster);

        if (monsters.Count == 0)
        {
            Debug.Log("[ReviveManager] No monsters in graveyard to revive.");
            return;
        }

        if (battleField.GetFirstEmptyPlayerMonsterZone() == null)
        {
            Debug.Log("[ReviveManager] No empty player zone to revive into.");
            return;
        }

        if (BattleBoard.Instance != null)
        {
            BattleManager.Instance.revivePanelOpen = true;
            var list = new List<CardData>(monsters);
            list.Reverse();
            BattleBoard.Instance.PickCard("MONSTER REBORN", "Choose a monster to revive", list, chosen =>
            {
                BattleManager.Instance.revivePanelOpen = false;
                ReviveMonster(chosen);
            }, "CANCEL");
            StartCoroutine(UnlockWhenClosed());
            return;
        }

        PopulateList(monsters);
        revivePanel.SetActive(true);

        // Lock the battle phase buttons while choosing
        BattleManager.Instance.revivePanelOpen = true;

        Debug.Log($"[ReviveManager] Opened revive panel — " +
                  $"{monsters.Count} monster(s) available.");
    }

    // ── UI population ─────────────────────────────────────────────

    private void PopulateList(List<CardData> monsters)
    {
        Debug.Log($"[ReviveManager] PopulateList: {monsters.Count} monsters, " +
                  $"container={reviveListContainer?.name ?? "NULL"}, " +
                  $"prefab={reviveEntryPrefab?.name ?? "NULL"}");

        foreach (Transform child in reviveListContainer)
            Destroy(child.gameObject);

        foreach (CardData data in monsters)
        {
            Debug.Log($"[ReviveManager] Spawning entry for {data.cardName}");

            GameObject entry = Instantiate(reviveEntryPrefab, reviveListContainer);
            ReviveEntry re = entry.GetComponent<ReviveEntry>();

            if (re != null)
            {
                re.Setup(data, OnEntryChosen);
            }
            else
            {
                Debug.LogWarning($"[ReviveManager] ReviveEntry component missing " +
                                 $"on prefab {reviveEntryPrefab.name}");

                // Fallback
                TextMeshProUGUI txt = entry.GetComponentInChildren<TextMeshProUGUI>();
                if (txt != null) txt.text = $"{data.cardName} (ATK {data.atk})";

                Button btn = entry.GetComponentInChildren<Button>();
                if (btn != null)
                {
                    CardData captured = data;
                    btn.onClick.AddListener(() => OnEntryChosen(captured));
                }
            }
        }
    }

    private void OnEntryChosen(CardData data)
    {
        ClosePanel();
        ReviveMonster(data);
    }

    // ── Revive logic ──────────────────────────────────────────────

    private void ReviveMonster(CardData data)
    {
        CardZone zone = battleField.GetFirstEmptyPlayerMonsterZone();
        if (zone == null)
        {
            Debug.LogWarning("[ReviveManager] No empty zone — cannot revive.");
            return;
        }

        // Remove from graveyard list
        battleField.RemoveFromGraveyard(data, true);

        // Spawn the card
        GameObject go = Instantiate(cardPrefab);
        CardInstance inst = go.GetComponent<CardInstance>();
        inst.Initialize(data);

        // Mark as placed so it cannot be dragged
        DragDropHandler drag = go.GetComponent<DragDropHandler>();
        if (drag != null)
        {
            drag.battleField = battleField;
            drag.handManager = null; // not from hand
        }

        zone.PlaceCard(inst);
        inst.GetComponent<CardPositionToggle>()?.SetAttack();
        RuntimeUI.Log($"{data.CleanName} was revived!");
        BattleManager.Instance.field.RefreshAllCards();

        Debug.Log($"[ReviveManager] {data.cardName} revived " +
                  $"in {zone.name} (ATK {data.atk})");
    }

    private System.Collections.IEnumerator UnlockWhenClosed()
    {
        yield return new WaitUntil(() => BattleBoard.Instance == null || !BattleBoard.Instance.ModalOpen);
        BattleManager.Instance.revivePanelOpen = false;
    }

    private void ClosePanel()
    {
        if (revivePanel != null) revivePanel.SetActive(false);
        BattleManager.Instance.revivePanelOpen = false;
    }
}