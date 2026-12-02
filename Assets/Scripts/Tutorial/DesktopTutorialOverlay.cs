using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// A one-step, modal Day 1 desktop walkthrough. If no instance is authored in
/// DesktopUI, ShowAndWaitAsync creates a ready-to-use tutorial automatically.
/// Optional authoredRoot/closeButton allow replacing the appearance in-editor.
/// </summary>
public sealed class DesktopTutorialOverlay : MonoBehaviour
{
    private static DesktopTutorialOverlay instance;
    public static bool IsOpen => instance != null && instance.open;

    [Header("Optional custom UI (both fields required)")]
    [SerializeField] private GameObject authoredRoot;
    [SerializeField] private Button authoredCloseButton;

    [Header("Generated tutorial appearance")]
    [SerializeField, Range(0.3f, 0.95f)] private float backgroundOpacity = 0.78f;
    [SerializeField] private Color panelColor = new Color(0.045f, 0.21f, 0.32f, 0.98f);
    [SerializeField] private Color accentColor = new Color(0.30f, 0.86f, 1f, 1f);

    private GameObject displayedRoot;
    private GameObject ownEventSystem;
    private bool autoCreated;
    private bool open;
    private readonly List<Collider2D> disabled2D = new List<Collider2D>();
    private readonly List<Collider> disabled3D = new List<Collider>();

    public static async Task ShowAndWaitAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        DesktopTutorialOverlay overlay = FindFirstObjectByType<DesktopTutorialOverlay>(FindObjectsInactive.Include);
        if (overlay != null && !overlay.gameObject.activeInHierarchy)
        {
            Debug.LogWarning("[Day1Tutorial] An inactive authored overlay controller was found; using an automatically created one instead.");
            overlay = null;
        }
        if (overlay == null)
        {
            // The shipped version requires no scene changes: only the narrative step.
            var host = new GameObject("Day 1 Desktop Tutorial",
                typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            overlay = host.AddComponent<DesktopTutorialOverlay>();
            overlay.autoCreated = true;
        }
        overlay.Open();
        if (!overlay.open)
        {
            Debug.LogError("[Day1Tutorial] Could not open the tutorial overlay. Check its configured UI root.");
            if (overlay.autoCreated) Destroy(overlay.gameObject);
            throw new System.InvalidOperationException("Day 1 tutorial overlay failed to open.");
        }
        Debug.Log("[Day1Tutorial] Overlay opened. Click X to continue.");
        try
        {
            while (overlay != null && overlay.open)
            {
                token.ThrowIfCancellationRequested();
                await Task.Yield();
            }
        }
        finally
        {
            if (overlay != null)
            {
                overlay.Close();
                if (overlay.autoCreated)
                    Destroy(overlay.gameObject);
            }
        }
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Debug.LogWarning("[DesktopTutorialOverlay] Duplicate controller; using the first instance.");
            enabled = false;
            return;
        }
        instance = this;

        if (authoredRoot != null && authoredCloseButton != null)
        {
            displayedRoot = authoredRoot;
            authoredCloseButton.onClick.AddListener(Close);
        }
        else
        {
            BuildGeneratedUI();
        }
        if (displayedRoot != null && displayedRoot != gameObject)
            displayedRoot.SetActive(false);
    }

    private void Open()
    {
        if (open) return;
        if (displayedRoot == null) return;

        EnsureEventSystem();
        // Physics OnMouseDown ignores UI raycasts, so block scene colliders as well.
        foreach (Collider2D c in FindObjectsByType<Collider2D>(FindObjectsSortMode.None))
            if (c != null && c.enabled) { disabled2D.Add(c); c.enabled = false; }
        foreach (Collider c in FindObjectsByType<Collider>(FindObjectsSortMode.None))
            if (c != null && c.enabled) { disabled3D.Add(c); c.enabled = false; }

        open = true;
        displayedRoot.SetActive(true);
    }

    public void Close()
    {
        if (!open) return;
        open = false;
        foreach (Collider2D c in disabled2D)
            if (c != null) c.enabled = true;
        foreach (Collider c in disabled3D)
            if (c != null) c.enabled = true;
        disabled2D.Clear();
        disabled3D.Clear();
        if (displayedRoot != null) displayedRoot.SetActive(false);
        if (ownEventSystem != null) Destroy(ownEventSystem);
        ownEventSystem = null;
    }

    private void OnDisable()
    {
        if (open) Close();
    }

    private void OnDestroy()
    {
        if (open) Close();
        if (authoredCloseButton != null)
            authoredCloseButton.onClick.RemoveListener(Close);
        if (instance == this) instance = null;
    }

    private void EnsureEventSystem()
    {
        if (EventSystem.current != null) return;
        ownEventSystem = new GameObject("Desktop Tutorial Input",
            typeof(EventSystem), typeof(InputSystemUIInputModule));
    }

    private void BuildGeneratedUI()
    {
        // Keep the controller + root Canvas active. Hide a CHILD instead.
        GameObject ui = gameObject;
        Canvas canvas = ui.GetComponent<Canvas>();
        if (canvas == null)
        {
            ui = new GameObject("Tutorial Canvas", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            ui.transform.SetParent(transform, false);
            canvas = ui.GetComponent<Canvas>();
        }
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 5500; // Above ordinary game UI; below F12 showcase controls.
        CanvasScaler scaler = ui.GetComponent<CanvasScaler>();
        if (scaler == null) scaler = ui.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600f, 900f);
        scaler.matchWidthOrHeight = 0.5f;
        if (ui.GetComponent<GraphicRaycaster>() == null)
            ui.AddComponent<GraphicRaycaster>();

        RectTransform contents = Rect(ui.transform, "Tutorial Contents", Vector2.zero,
            Vector2.one, Vector2.zero, Vector2.zero);
        displayedRoot = contents.gameObject;
        RectTransform background = Rect(contents, "Dimmed Desktop", Vector2.zero,
            Vector2.one, Vector2.zero, Vector2.zero);
        Image dim = background.gameObject.AddComponent<Image>();
        dim.color = new Color(0.012f, 0.025f, 0.05f, backgroundOpacity);
        dim.raycastTarget = true;

        MakeText(background, "WELCOME TO YOUR DESKTOP", 35f, FontStyles.Bold,
            accentColor, new Vector2(0.5f, 0.936f), new Vector2(1200f, 64f));
        MakeText(background, "Three monitors. One project. A life to piece back together.",
            20f, FontStyles.Normal, Color.white,
            new Vector2(0.5f, 0.870f), new Vector2(1300f, 44f));

        CreateCard(background, new Vector2(0.18f, 0.676f),
            "LEFT MONITOR", "DOCUMENTATION",
            "Read/navigate the actual SFML documentation website whenever you need.");
        CreateCard(background, new Vector2(0.5f, 0.676f),
            "CENTER MONITOR", "WORK & CODE",
            "Write C++, use the IDE, and talk with Steve on Zoom. You can use the UML app for an overview of how the project is advancing.");
        CreateCard(background, new Vector2(0.82f, 0.676f),
            "RIGHT MONITOR", "MESSAGES",
            "Reply to friends and family to discover who Bjarne was.");

        // Large contrasting arrow markers show which physical monitor each
        // callout describes; artwork under the dimmer remains visible.
        foreach (float x in new[] { 0.18f, 0.50f, 0.82f })
        {
            MakeText(background, "▼", 39f, FontStyles.Bold, accentColor,
                new Vector2(x, 0.526f), new Vector2(72f, 60f));
        }

        RectTransform footer = Rect(background, "Navigation Tips",
            new Vector2(0.14f, 0.07f), new Vector2(0.86f, 0.326f),
            Vector2.zero, Vector2.zero);
        Image footerImage = footer.gameObject.AddComponent<Image>();
        footerImage.color = new Color(0.04f, 0.16f, 0.24f, 0.95f);
        footerImage.raycastTarget = false;
        MakeText(footer, "HOW TO MOVE AROUND", 25f, FontStyles.Bold, accentColor,
            new Vector2(0.5f, 0.77f), new Vector2(960f, 44f));
        MakeText(footer, "Click a monitor to zoom in. Click the desk below to zoom out.",
            20f, FontStyles.Normal, Color.white,
            new Vector2(0.5f, 0.51f), new Vector2(970f, 40f));
        MakeText(footer, "Click the left or right edges to switch monitors.",
            20f, FontStyles.Normal, Color.white,
            new Vector2(0.5f, 0.31f), new Vector2(970f, 38f));
        MakeText(footer, "Your messages matter: respond when you can.",
            19f, FontStyles.Bold, new Color(0.8f, 0.94f, 1f),
            new Vector2(0.5f, 0.11f), new Vector2(970f, 36f));

        RectTransform closeRect = Rect(background, "Close Tutorial X",
            new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-80f, -72f), new Vector2(62f, 62f));
        closeRect.pivot = new Vector2(0.5f, 0.5f);
        var closeImage = closeRect.gameObject.AddComponent<Image>();
        closeImage.color = new Color(0.10f, 0.39f, 0.55f, 1f);
        var button = closeRect.gameObject.AddComponent<Button>();
        button.targetGraphic = closeImage;
        MakeText(closeRect, "×", 42f, FontStyles.Bold, Color.white,
            new Vector2(0.5f, 0.5f), new Vector2(60f, 60f));
        button.onClick.AddListener(Close);
    }

    private void CreateCard(Transform parent, Vector2 anchor,
        string heading, string tag, string description)
    {
        RectTransform card = Rect(parent, heading,
            anchor, anchor, Vector2.zero, new Vector2(420f, 187f));
        card.pivot = new Vector2(0.5f, 0.5f);
        Image img = card.gameObject.AddComponent<Image>();
        img.color = panelColor;
        img.raycastTarget = false;
        MakeText(card, heading, 22f, FontStyles.Bold, accentColor,
            new Vector2(0.5f, 0.80f), new Vector2(382f, 40f));
        MakeText(card, tag, 17f, FontStyles.Bold, new Color(0.83f, 0.95f, 1f),
            new Vector2(0.5f, 0.59f), new Vector2(380f, 32f));
        MakeText(card, description, 18f, FontStyles.Normal, Color.white,
            new Vector2(0.5f, 0.27f), new Vector2(380f, 76f));
    }

    private static RectTransform Rect(Transform parent, string name,
        Vector2 min, Vector2 max, Vector2 position, Vector2 size)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    private static void MakeText(Transform parent, string text,
        float fontSize, FontStyles style, Color color,
        Vector2 anchor, Vector2 size)
    {
        RectTransform rect = Rect(parent, "Text: " + text.Substring(0, Mathf.Min(20, text.Length)),
            anchor, anchor, Vector2.zero, size);
        TextMeshProUGUI tmp = rect.gameObject.AddComponent<TextMeshProUGUI>();
        tmp.font = TMP_Settings.defaultFontAsset;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.raycastTarget = false;
    }
}
