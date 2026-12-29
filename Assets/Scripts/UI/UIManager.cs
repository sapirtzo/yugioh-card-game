using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class UIManager : MonoBehaviour
{
    public static UIManager Instance;

    [Header("Life Points")]
    public TextMeshProUGUI playerLPText;
    public TextMeshProUGUI enemyLPText;
    public Slider playerLPBar;
    public Slider enemyLPBar;

    [Header("Damage Popup")]
    public TextMeshProUGUI damagePopupText;
    public float popupDuration = 1.2f;

    [Header("Phase Banner")]
    public TextMeshProUGUI phaseBannerText;

    [Header("End Screen")]
    public GameObject endScreenPanel;
    public TextMeshProUGUI endScreenText;

    [Header("Direct Attack")]
    public TextMeshProUGUI directAttackText;

    private int playerMaxLP = 8000;
    private int enemyMaxLP = 8000;
    private Coroutine popupRoutine;
    private Coroutine directRoutine;

    void Awake() => Instance = this;

    void Start()
    {
        if (endScreenPanel != null) endScreenPanel.SetActive(false);
        if (damagePopupText != null) damagePopupText.gameObject.SetActive(false);
        if (directAttackText != null) directAttackText.gameObject.SetActive(false);
        RefreshLP();
    }

    // ── Life Points ──────────────────────────────────────────────

    public void RefreshLP()
    {
        if (BattleManager.Instance == null) return;
        int playerLP = BattleManager.Instance.playerLP;
        int enemyLP = BattleManager.Instance.enemyLP;

        if (playerLPText != null) playerLPText.text = $"LP: {playerLP}";
        if (enemyLPText != null) enemyLPText.text = $"LP: {enemyLP}";

        if (playerLPBar != null) playerLPBar.value = Mathf.Clamp01((float)playerLP / playerMaxLP);
        if (enemyLPBar != null) enemyLPBar.value = Mathf.Clamp01((float)enemyLP / enemyMaxLP);
    }

    // ── Popups ────────────────────────────────────────────────────

    public void ShowDamage(int amount)
    {
        if (BattleBoard.Instance != null) return;   // the board shows damage numbers
        RefreshLP();
        ShowPopup($"-{amount}", popupDuration);
    }

    public void ShowDirectAttack()
    {
        if (BattleBoard.Instance != null) return;
        RefreshLP();
        if (directAttackText == null) return;
        if (directRoutine != null) StopCoroutine(directRoutine);
        directRoutine = StartCoroutine(DirectAttackRoutine());
    }

    private IEnumerator DirectAttackRoutine()
    {
        directAttackText.gameObject.SetActive(true);
        yield return new WaitForSeconds(1f);
        directAttackText.gameObject.SetActive(false);
    }

    public void ShowHandFull() => ShowPopup("Hand full!", 1.5f);

    public void ShowMessage(string message)
    {
        RuntimeUI.Log(message);
        if (BattleBoard.Instance != null) { BattleBoard.Instance.Toast(message, UISkin.TextLight); return; }
        ShowPopup(message, 2f);
    }

    private void ShowPopup(string text, float duration)
    {
        if (damagePopupText == null) return;
        if (popupRoutine != null) StopCoroutine(popupRoutine);
        popupRoutine = StartCoroutine(PopupRoutine(text, duration));
    }

    private IEnumerator PopupRoutine(string text, float duration)
    {
        damagePopupText.text = text;
        damagePopupText.gameObject.SetActive(true);
        yield return new WaitForSeconds(duration);
        damagePopupText.gameObject.SetActive(false);
    }

    // ── End Screen ────────────────────────────────────────────────

    public void ShowEndScreen(GameState result) => ShowEndScreen(result, "");

    public void ShowEndScreen(GameState result, string reason)
    {
        if (endScreenPanel != null) endScreenPanel.SetActive(true);
        if (endScreenText != null)
        {
            string title = result == GameState.Victory ? "You Win!" : "You Lose!";
            endScreenText.text = string.IsNullOrEmpty(reason)
                ? title : $"{title}\n<size=50%>{reason}</size>";
        }
    }
}
