using UnityEngine;
using TMPro;

public class UMLAppManager : MonoBehaviour
{
    /// <summary>
    /// Closes the central-monitor UML window when Day 1 SFML screen sharing starts.
    /// Searches inactive objects too, since UML windows normally start closed.
    /// Uses PersistentWindow.CloseWindow() to keep GameManager window state in sync.
    /// </summary>
    public static void CloseOpenWindowsForTutorial()
    {
        if (!ZoomScreenShareController.IsDay1SfmlTutorialActive)
            return;

        UMLAppManager[] apps = FindObjectsByType<UMLAppManager>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (UMLAppManager app in apps)
        {
            if (app == null || !app.gameObject.activeInHierarchy ||
                app.gameObject.scene.name != SceneSwitcher.CenterMonitorScene)
                continue;

            PersistentWindow window = app.GetComponent<PersistentWindow>();
            if (window != null)
                window.CloseWindow();
            else
                app.gameObject.SetActive(false);
        }
    }

    [Header("Configuration")]
    public Transform umlCanvas;

    [Header("Description Panel UI")]
    public GameObject descriptionPanel;
    public TextMeshProUGUI descriptionTitleText;
    public TextMeshProUGUI descriptionBodyText;

    private UMLNode[] allNodes;

    private void Start()
    {
        if (descriptionPanel != null) descriptionPanel.SetActive(false);
    }

    public void OnAppOpened()
    {
        // The desktop-icon event also calls OnAppOpened; do not reveal UML content
        // after PersistentWindow has rejected the open request.
        if (gameObject.scene.name == SceneSwitcher.CenterMonitorScene &&
            ZoomScreenShareController.IsDay1SfmlTutorialActive)
            return;

        
        if (allNodes == null || allNodes.Length == 0)
        {
            if (umlCanvas != null)
            {
                allNodes = umlCanvas.GetComponentsInChildren<UMLNode>(true);
            }
        }

        if (allNodes == null || allNodes.Length == 0) return;
        int currentDay = GameManager.Instance != null ? GameManager.Instance.CurrentDay : 1;

        foreach (UMLNode node in allNodes)
        {
            node.CheckRevealState(currentDay);
        }
    }

    // Called by the node when it is clicked
    public void ShowDescription(string title, string body)
    {
        if (descriptionPanel != null)
        {
            descriptionPanel.SetActive(true);
            if (descriptionTitleText != null) descriptionTitleText.text = title + " Overview";
            if (descriptionBodyText != null) descriptionBodyText.text = body;
            
            // Pull the panel to the absolute front of the Canvas
            descriptionPanel.transform.SetAsLastSibling();
        }
    }

    public void CloseDescription()
    {
        if (descriptionPanel != null) descriptionPanel.SetActive(false);
    }
}