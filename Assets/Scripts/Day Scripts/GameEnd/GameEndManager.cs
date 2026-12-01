using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections;
using UnityEngine.SceneManagement; 

public class GameEndManager : MonoBehaviour
{
    public static bool IsEndScreenActive { get; private set; } = false;

    [Header("UI References")]
    public CanvasGroup canvasGroup;
    public TextMeshProUGUI endingTitleText;
    public TextMeshProUGUI feedbackText;

    [Header("Full-Screen Viewer")]
    public GameObject fullScreenPanel;
    public Image fullScreenDisplayImage;

    [Header("Settings")]
    public float fadeDuration = 1.5f;

    private Sprite standardUmlSprite;
    private bool showUml = true;

    [Header("High-quality ending reward")]
    [SerializeField] private string battleshipSourceUrl = "https://github.com/jcooper-6/battleship-sfml";
    private Button battleshipSourceButton;

    void Start()
    {
        if (canvasGroup != null) canvasGroup.alpha = 0f;
        if (fullScreenPanel != null) fullScreenPanel.SetActive(false);
    }

    
    public void SetupEndScreen(string title, string feedback, Sprite standardUML, Color titleColor,
        bool showUml = true, bool showSourceCode = false)
    {
        IsEndScreenActive = true;
        
        endingTitleText.text = title;
        endingTitleText.color = titleColor; 
        feedbackText.text = feedback;
        
        standardUmlSprite = standardUML;
        this.showUml = showUml;
        SetUmlButtonVisible(showUml);
        ConfigureBattleshipSourceButton(showSourceCode);

        if (canvasGroup != null) StartCoroutine(FadeInRoutine());
    }

    private IEnumerator FadeInRoutine()
    {
        float elapsedTime = 0f;
        while (elapsedTime < fadeDuration)
        {
            elapsedTime += Time.deltaTime;
            canvasGroup.alpha = Mathf.Clamp01(elapsedTime / fadeDuration);
            yield return null;
        }
        canvasGroup.alpha = 1f;
    }

    private void SetUmlButtonVisible(bool visible)
    {
        foreach (Button button in GetComponentsInChildren<Button>(true))
        {
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
            {
                if (button.onClick.GetPersistentTarget(i) == this &&
                    button.onClick.GetPersistentMethodName(i) == nameof(OpenSteveUML))
                {
                    button.gameObject.SetActive(visible);
                    break;
                }
            }
        }
    }

    // Reuse the existing UML button style and horizontal layout. No Unity scene
    // hierarchy edits or new serialized scene references are necessary.
    private void ConfigureBattleshipSourceButton(bool visible)
    {
        if (battleshipSourceButton == null)
        {
            Button template = null;
            foreach (Button button in GetComponentsInChildren<Button>(true))
            {
                if (button.gameObject.name == "ViewSteveUML")
                {
                    template = button;
                    break;
                }
            }

            if (template == null)
            {
                Debug.LogWarning("[GameEndManager] ViewSteveUML button not found; source link cannot be created.", this);
                return;
            }

            GameObject copy = Instantiate(template.gameObject, template.transform.parent, false);
            copy.name = "ViewBattleshipSourceButton";
            copy.transform.SetAsLastSibling();
            battleshipSourceButton = copy.GetComponent<Button>();
            // Clear the clone's inspector-bound OpenSteveUML action before adding ours.
            battleshipSourceButton.onClick = new Button.ButtonClickedEvent();
            battleshipSourceButton.onClick.AddListener(OpenBattleshipSource);

            TMP_Text label = copy.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = "VIEW BATTLESHIP SOURCE";
            else Debug.LogWarning("[GameEndManager] Source button has no TMP text child.", this);
        }

        battleshipSourceButton.gameObject.SetActive(visible);
    }

    public void OpenBattleshipSource()
    {
        if (!string.IsNullOrWhiteSpace(battleshipSourceUrl))
            Application.OpenURL(battleshipSourceUrl);
    }

    // --- Button Methods ---

    public void OpenSteveUML()
    {
        if (!showUml) return;

        fullScreenDisplayImage.sprite = standardUmlSprite;
        fullScreenPanel.SetActive(true);
    }

    public void CloseUMLViewer()
    {
        fullScreenPanel.SetActive(false);
    }

    public void RecompileGame()
    {
        IsEndScreenActive = false;
        RefactoFightApp.ResetAppLock();
        // 1. Destroy the current GameManager
        if (GameManager.Instance != null)
        {
            Destroy(GameManager.Instance.gameObject);
        }

        // 2. Wipe PlayerPrefs to completely reset all saved Personality Skill points
        PlayerPrefs.DeleteAll();
        PlayerPrefs.Save();

        // 3. Restart the game
        SceneManager.LoadScene("StartScreen", LoadSceneMode.Single);
    }

    private void OnDestroy()
    {
        IsEndScreenActive = false;
    }
}
