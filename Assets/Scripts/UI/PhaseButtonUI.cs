using UnityEngine;
using UnityEngine.UI;
using TMPro;

// NOTE: the class name must match the file name (PhaseButtonUI.cs) or Unity
// can't attach it - that was why the phase buttons never worked before.
public class PhaseButtonUI : MonoBehaviour
{
    [Header("Buttons")]
    public Button endMainPhaseButton;      // -> "Battle Phase"
    public Button endBattlePhaseButton;    // -> "End Turn"
    [Tooltip("Re-used as an 'End Turn' button during the Main Phase.")]
    public Button placeFaceDownButton;

    [Header("Phase label")]
    public TextMeshProUGUI phaseLabel;

    private GameState lastState = (GameState)(-1);

    void Start()
    {
        if (endMainPhaseButton != null) endMainPhaseButton.onClick.AddListener(OnEndMainPhase);
        if (endBattlePhaseButton != null) endBattlePhaseButton.onClick.AddListener(OnEndTurn);
        if (placeFaceDownButton != null) placeFaceDownButton.onClick.AddListener(OnEndTurn);

        SetLabel(endMainPhaseButton, "Battle");
        SetLabel(endBattlePhaseButton, "End Turn");
        SetLabel(placeFaceDownButton, "End Turn");
        Refresh();
    }

    private static void SetLabel(Button b, string text)
    {
        if (b == null) return;
        TextMeshProUGUI t = b.GetComponentInChildren<TextMeshProUGUI>(true);
        if (t != null) { t.text = text; return; }
        Text legacy = b.GetComponentInChildren<Text>(true);
        if (legacy != null) legacy.text = text;
    }

    void Update()
    {
        if (BattleManager.Instance == null) return;
        GameState current = BattleManager.Instance.currentState;
        if (current == lastState) return;
        lastState = current;
        Refresh();
    }

    public void Refresh()
    {
        if (BattleManager.Instance == null) return;
        GameState state = BattleManager.Instance.currentState;

        if (phaseLabel != null) phaseLabel.text = LabelFor(state);

        bool main = state == GameState.PlayerMainPhase;
        bool battle = state == GameState.PlayerBattlePhase;
        if (endMainPhaseButton != null) endMainPhaseButton.gameObject.SetActive(main);
        if (placeFaceDownButton != null) placeFaceDownButton.gameObject.SetActive(main);
        if (endBattlePhaseButton != null) endBattlePhaseButton.gameObject.SetActive(battle);
    }

    private static string LabelFor(GameState s)
    {
        switch (s)
        {
            case GameState.PlayerDrawPhase: return "Draw Phase";
            case GameState.PlayerMainPhase: return "Main Phase";
            case GameState.PlayerBattlePhase: return "Battle Phase";
            case GameState.PlayerEndPhase: return "End Phase";
            case GameState.EnemyTurn: return "Opponent's Turn";
            case GameState.Victory: return "Victory!";
            case GameState.Defeat: return "Defeated...";
            default: return "";
        }
    }

    private bool Busy => BattleManager.Instance == null || BattleManager.Instance.revivePanelOpen ||
                         (RuntimeUI.Instance != null && RuntimeUI.Instance.IsPromptOpen);

    private void OnEndMainPhase()
    {
        if (Busy || BattleManager.Instance.currentState != GameState.PlayerMainPhase) return;
        DuelInput.Instance?.ResetAll();
        BattleManager.Instance.currentState = GameState.PlayerBattlePhase;
    }

    private void OnEndTurn()
    {
        if (Busy) return;
        GameState s = BattleManager.Instance.currentState;
        if (s != GameState.PlayerMainPhase && s != GameState.PlayerBattlePhase) return;
        DuelInput.Instance?.ResetAll();
        BattleManager.Instance.currentState = GameState.PlayerEndPhase;
    }
}
