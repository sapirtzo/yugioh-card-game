using System.Collections;
using UnityEngine;
using TMPro;
using UnityEngine.UI;

public class DialogueManager : MonoBehaviour
{
    public static DialogueManager Instance;

    [Header("UI Elements")]
    public GameObject dialoguePanel;
    public TextMeshProUGUI speakerNameText;
    public TextMeshProUGUI bodyText;
    public Image portraitImage;
    public GameObject continuePrompt;   // blinking "press A" indicator

    [Header("Typewriter Settings")]
    public float charDelay = 0.03f;

    private bool isTyping = false;
    private bool skipRequested = false;
    private string fullLine = "";

    void Awake() => Instance = this;

    void Start() => dialoguePanel.SetActive(false);

    // ── Public API ────────────────────────────────────────────────

    /// Show a single line of dialogue and wait for player to confirm
    public IEnumerator ShowLine(string speaker, string line, Sprite portrait = null)
    {
        dialoguePanel.SetActive(true);
        continuePrompt.SetActive(false);

        speakerNameText.text = speaker;
        portraitImage.sprite = portrait;
        portraitImage.gameObject.SetActive(portrait != null);

        yield return StartCoroutine(TypeLine(line));

        continuePrompt.SetActive(true);
        yield return null;
        yield return new WaitUntil(ContinuePressed);
        continuePrompt.SetActive(false);
    }

    /// Show multiple lines in sequence
    public IEnumerator ShowConversation(DuelistData duelist, DialogueType type)
    {
        string line;
        switch (type)
        {
            case DialogueType.Greeting: line = duelist.greetingLine; break;
            case DialogueType.Defeat: line = duelist.defeatLine; break;
            case DialogueType.Victory: line = duelist.victoryLine; break;
            default: line = ""; break;
        }

        yield return ShowLine(duelist.duelistName, line, duelist.portrait);

        dialoguePanel.SetActive(false);
    }

    // ── Typewriter effect ─────────────────────────────────────────

    private IEnumerator TypeLine(string line)
    {
        fullLine = line;
        isTyping = true;
        skipRequested = false;
        bodyText.text = "";

        foreach (char c in line)
        {
            if (skipRequested)
            {
                bodyText.text = line;
                break;
            }

            bodyText.text += c;
            yield return new WaitForSeconds(charDelay);
        }

        isTyping = false;
    }

    // Enter / Space / Z / left mouse button all advance the dialogue
    private static bool ContinuePressed()
    {
        return Input.GetButtonDown("Submit") || Input.GetKeyDown(KeyCode.Z) ||
               Input.GetMouseButtonDown(0);
    }

    void Update()
    {
        // Let the player skip the typewriter effect
        if (isTyping && ContinuePressed())
            skipRequested = true;
    }
}

public enum DialogueType { Greeting, Defeat, Victory }