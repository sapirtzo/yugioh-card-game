using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class RewardScreen : MonoBehaviour
{
    public static RewardScreen Instance;

    [Header("Panel")]
    public GameObject panel;

    [Header("Card Display")]
    public Image cardArtwork;
    public TextMeshProUGUI cardNameText;
    public TextMeshProUGUI cardAtkText;
    public TextMeshProUGUI cardDefText;
    public TextMeshProUGUI cardDescText;

    [Header("Star Chips")]
    public TextMeshProUGUI starChipText;
    public TextMeshProUGUI starChipGainText; // shows "+ N star chips"

    [Header("Animation")]
    public Animator panelAnimator;    // optional — attach an Animator
    public float autoCloseDelay = 0f; // 0 = wait for input

    [Header("Confirm Button")]
    public Button confirmButton;

    private bool confirmed = false;

    void Awake()
    {
        Instance = this;
        panel.SetActive(false);
        confirmButton.onClick.AddListener(OnConfirm);
    }

    // ── Public API ────────────────────────────────────────────────

    /// Show the reward screen and wait until the player confirms
    public IEnumerator Show(CardData rewardCard, int starChipsGained)
    {
        confirmed = false;
        panel.SetActive(true);
        PlayerController.InputLocked = true;

        PopulateCard(rewardCard);
        PopulateStarChips(starChipsGained);

        // Trigger intro animation if one is set up
        if (panelAnimator != null)
            panelAnimator.SetTrigger("Show");

        if (autoCloseDelay > 0f)
        {
            yield return new WaitForSeconds(autoCloseDelay);
            Close();
        }
        else
        {
            yield return new WaitUntil(() => confirmed);
            Close();
        }
    }

    // ── Private helpers ───────────────────────────────────────────

    private void PopulateCard(CardData card)
    {
        if (card == null)
        {
            cardArtwork.gameObject.SetActive(false);
            cardNameText.text = "No card reward";
            cardAtkText.text = "";
            cardDefText.text = "";
            cardDescText.text = "";
            return;
        }

        cardArtwork.gameObject.SetActive(true);
        cardArtwork.sprite = card.artwork;
        cardNameText.text = card.cardName;
        cardDescText.text = card.description;

        if (card.cardType == CardType.Monster)
        {
            cardAtkText.text = $"ATK  {card.atk}";
            cardDefText.text = $"DEF  {card.def}";
        }
        else
        {
            cardAtkText.text = "";
            cardDefText.text = card.cardType.ToString();
        }
    }

    private void PopulateStarChips(int gained)
    {
        starChipText.text = $"Star Chips: {WorldManager.Instance.starChips}";
        starChipGainText.text = gained > 0 ? $"+ {gained}" : "";
    }

    private void OnConfirm()
    {
        confirmed = true;
    }

    private void Close()
    {
        panel.SetActive(false);
        PlayerController.InputLocked = false;
    }
}