using UnityEngine;
using TMPro;
using UnityEngine.UI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using NullProgrammer.Day3Workshop;

/// <summary>Email state stays on the icon while the existing window is hidden/shown.</summary>
[DisallowMultipleComponent]
public sealed class IntegratedMailInbox : MonoBehaviour
{
    [SerializeField] private GameObject window;
    [SerializeField] private SpriteRenderer windowBody;
    [SerializeField] private SpriteRenderer titleBar;
    [SerializeField] private DraggableWindow drag;
    [SerializeField] private Canvas contentCanvas;
    [SerializeField] private Canvas notificationCanvas;
    [SerializeField] private RectTransform unreadBadge;
    [SerializeField] private SpriteRenderer day3IdeIcon;
    [SerializeField] private Text inboxLabel;
    [SerializeField] private TMP_Text inboxLabelTMP;
    [SerializeField] private Text rowLabel;
    [SerializeField] private TMP_Text rowLabelTMP;
    [SerializeField] private Text subjectLabel;
    [SerializeField] private TMP_Text subjectLabelTMP;
    [SerializeField] private Text senderLabel;
    [SerializeField] private TMP_Text senderLabelTMP;
    [SerializeField] private Text bodyLabel;
    [SerializeField] private TMP_Text bodyLabelTMP;
    [SerializeField] private GameObject readingPane;
    [SerializeField] private GameObject prompt;
    [SerializeField] private Button emailButton;
    [SerializeField] private ScrollRect bodyScroll;
    [SerializeField] private float worldUnitsPerPixel;

    [Header("Default email")]
    [SerializeField] private string sender = "Project Management";
    [SerializeField] private string subject = "Battleship Project - Day 1 Setup";

    [SerializeField, TextArea(8, 20)] private string body = "Hi,\n\n" +
    "You'll be leading development on our new Battleship game in C++ using SFML 3.0. " +
    "Steve will be working with you throughout the project, and we'll review the finished game before submission.\n\n" +
    "Today's goal is to get the development environment running. Set up the project, confirm that it builds, " +
    "and make sure you can open an SFML window. Once that's working, we can move on to drawing the board.\n\n" +
    "Steve will call to check where things stand. If you haven't started yet, " +
    "ask him to show you how he normally sets up an SFML project so you're both working from the same setup.\n\n" +
    "Best,\n" +
    "Project Management";
    [Header("Day 1: Project Brief (Editable)")]
    [SerializeField] private string day1Subject = "Battleship Project | One Week and Final Review";
    [SerializeField, TextArea(8, 22)] private string day1Body =
        "Hi Bjarne,\n\n" +
        "You're leading development on a new Battleship game in C++ using SFML 3.0. Steve will be working with you throughout the project.\n\n" +
        "You have five workdays to build and test a playable game. After the weekend, you'll present your finished work to management on a Zoom review call. " +
        "Be ready to demonstrate a complete match, explain how the board and turn logic work, and discuss how you tested the project.\n\n" +
        "For Day 1, get the development environment set up, confirm the project builds, and make sure you can open an SFML window. " +
        "Steve will call to coordinate the work. Keep him in the loop if you hit a blocker.\n\n" +
        "Best,\nProject Management";

    private const string Day5Sender = "Steve";
    private const string Day5Subject = "Battleship bug - can we talk?";
    private const string Day5Body =
        "Hey,\n\nI found a weird regression in Battleship. If the player sinks the computer's last ship, the computer can still fire one more shot before the game ends.\n\nI moved some of the turn logic around yesterday, so I'm reasonably sure this is my fault.\n\nCan you jump on the video call when you see this? I'll share my screen.\n\n- Steve";

    public bool IsRead { get; private set; }
    public GameObject WindowObject => window;
    public DraggableWindow Drag => drag;
    public Canvas ContentCanvas => contentCanvas;
    public SpriteRenderer WindowBody => windowBody;
    private RectTransform day3IdeBadge;

    private static void SetLabel(Text legacy, TMP_Text tmp, string value)
    {
        if (tmp != null) tmp.text = value;
        else if (legacy != null) legacy.text = value;
    }

    private void Awake()
    {
        if (window == null || windowBody == null || titleBar == null || drag == null ||
            contentCanvas == null || notificationCanvas == null || unreadBadge == null ||
            (inboxLabel == null && inboxLabelTMP == null) || (rowLabel == null && rowLabelTMP == null) || (subjectLabel == null && subjectLabelTMP == null) ||
            (senderLabel == null && senderLabelTMP == null) || (bodyLabel == null && bodyLabelTMP == null) || readingPane == null ||
            prompt == null || emailButton == null || bodyScroll == null)
        {
            Debug.LogError("Integrated Mail references are incomplete. Restore the missing objects or undo the installation.", this);
            enabled = false;
            return;
        }

        GameManager.EnsureInstance();
        IsRead = GetStoredReadState();
        emailButton.onClick.AddListener(ReadEmail);
        Refresh();
    }

    private void Start()
    {
        if (enabled) window.SetActive(false);
    }

    public void OpenInbox()
    {
        if (!enabled || window == null) return;

        IsRead = GetStoredReadState();
        readingPane.SetActive(false);
        prompt.SetActive(true);
        NullProgrammer.Audio.GameAudio.Play(NullProgrammer.Audio.SfxCue.WindowOpen);
        window.SetActive(true);
        drag.BringToFront();
        Refresh();
        FitContents();
    }

    public void RefreshForCurrentDay()
    {
        IsRead = GetStoredReadState();
        if (window != null) window.SetActive(false);
        Refresh();
    }

    public void ReadEmail()
    {
        if (!enabled) return;

        GameManager manager = GameManager.EnsureInstance();
        bool day5 = manager.CurrentDay == 5;
        bool wasAlreadyRead = day5 ? manager.Day5EmailRead : manager.EmailRead;

        IsRead = true;

        if (manager.CurrentDay == 3)
        {
            NullProgrammer.Day3Workshop.WorkshopSession.Get().emailRead = true;
        }
        else if (day5)
        {
            manager.MarkDay5EmailRead();

            // Day 5 begins by waiting for this. The call popup is triggered by the
            // following WaitUntilZoomCall step, so it cannot appear before the email is opened.
            if (!wasAlreadyRead || manager.CurrentStep == "Start")
            {
                GameplayEvents.TriggerNarrativeEvent(Day5NarrativeEvents.EmailRead);
            }
        }
        else
        {
            manager.MarkEmailRead();
        }

        prompt.SetActive(false);
        readingPane.SetActive(true);
        drag.BringToFront();
        Refresh();
        Canvas.ForceUpdateCanvases();
        bodyScroll.verticalNormalizedPosition = 1f;
    }

    private bool GetStoredReadState()
    {
        if (!Application.isPlaying || GameManager.Instance == null)
        {
            return IsRead;
        }
        
        if (GameManager.Instance.CurrentDay == 2)
            return GameManager.Instance.Day2EmailRead;

        if (GameManager.Instance.CurrentDay == 3)
            return NullProgrammer.Day3Workshop.WorkshopSession.Get().emailRead;
        
        if (GameManager.Instance.CurrentDay == 4)
            return GameManager.Instance.Day4EmailRead;

        return GameManager.Instance.CurrentDay == 5
            ? GameManager.Instance.Day5EmailRead
            : GameManager.Instance.EmailRead;
    }

    private bool IsDay5Message()
    {
        return Application.isPlaying &&
               GameManager.Instance != null &&
               GameManager.Instance.CurrentDay == 5;
    }

    private void GetCurrentMessage(out string currentSender, out string currentSubject, out string currentBody)
    {
        // Day 1's deadline is explicit so the final review is foreshadowed.
        // This field is editable on the IntegratedMailInbox in the Inspector.
        if (Application.isPlaying && GameManager.Instance != null && GameManager.Instance.CurrentDay == 1)
        {
            currentSender = sender;
            currentSubject = day1Subject;
            currentBody = day1Body;
            return;
        }
        
        if (Application.isPlaying && GameManager.Instance != null && GameManager.Instance.CurrentDay == 2)
        {
            currentSender = "Steve";
            currentSubject = "Tuesday: Battleship Board Improvements";
            currentBody = "Hey,\n\nI've been working on the Battleship board and ran into a few issues that I could use your help with.\n - Positioning: Some of the graphical elements aren't appearing where I expected them to.\n - Loops: I've noticed that some of my code is repetitive, and I think there might be a better way to generate the board using loops.\n - Resizing: I'm having trouble getting some of the graphical elements to display at the correct size.\n - Regression Testing: Once we've made these changes, I'd like to make sure we haven't accidentally broken anything that was already working.\nI'm still getting familiar with SFML, so I'd really appreciate your help figuring these things out. I've been looking through the documentation, but I'm not entirely sure how to approach some of these problems.\nLet me know when you're ready to get started!\nThanks,\nSteve";
            return;
        }

        if (Application.isPlaying && GameManager.Instance != null && GameManager.Instance.CurrentDay == 3)
        {
            currentSender = "Steve";
            currentSubject = "Wednesday: ship placement needs a check";
            currentBody = "Hey,\n\nTuesday's Tile grid is working. Today we need the Board to coordinate ship placement. The unfinished Battleship build has problems with orientation, edge checks, overlap, and drawing ships in the right place.\n\nPlease test the build in the IDE. A rejected placement must leave the board unchanged. Once that works, we can build attacks on top of it.\n\nRead this, close the inbox, and join my call.\n\n- Steve";
            return;
        }

        if (Application.isPlaying && GameManager.Instance != null && GameManager.Instance.CurrentDay == 4)
        {
            currentSender = "Steve";
            currentSubject = "Thursday: GameManager class";
            currentBody = "Hey, \n\nThe placement code we developed yesterday is working well. But overall our codebase is starting to get messy. I think it's about time we implement a GameManager class to organize our code and keep everything running smoothly. I'll give you a call soon.\n\n- Steve";

            return;
        }

        if (IsDay5Message())
        {
            currentSender = Day5Sender;
            currentSubject = Day5Subject;
            currentBody = Day5Body;
            return;
        }

        currentSender = sender;
        currentSubject = subject;
        currentBody = body;
    }

    private void Refresh()
    {
        GetCurrentMessage(out string currentSender, out string currentSubject, out string currentBody);

        unreadBadge.gameObject.SetActive(!IsRead);
        if (GameManager.Instance != null) NullProgrammer.Audio.GameAudio.EmailAvailable(GameManager.Instance.CurrentDay, IsRead);
        SetLabel(inboxLabel, inboxLabelTMP, IsRead ? "Inbox" : "Inbox (1 unread)");
        SetLabel(rowLabel, rowLabelTMP, (IsRead ? "READ" : "NEW") + "\n\n" + currentSender + "\n\n" + currentSubject);

        if (rowLabelTMP != null) rowLabelTMP.fontStyle = IsRead ? FontStyles.Normal : FontStyles.Bold;
        else if (rowLabel != null) rowLabel.fontStyle = IsRead ? FontStyle.Normal : FontStyle.Bold;

        SetLabel(subjectLabel, subjectLabelTMP, currentSubject);
        SetLabel(senderLabel, senderLabelTMP, "From: " + currentSender);
        SetLabel(bodyLabel, bodyLabelTMP, currentBody);
    }

    private void LateUpdate()
    {
        if (window != null && window.activeInHierarchy) FitContents();
        PositionBadge();
        UpdateDay3IdeBadge();
    }

    public void FitContents()
    {
        if (contentCanvas == null || windowBody == null || titleBar == null) return;
        Bounds b = windowBody.bounds;
        float padding = Mathf.Min(b.size.x, b.size.y) * .025f;
        float left = b.min.x + padding;
        float right = b.max.x - padding;
        float bottom = b.min.y + padding;
        float top = Mathf.Min(b.max.y, titleBar.bounds.min.y) - padding;
        if (top <= bottom || right <= left) return;
        if (worldUnitsPerPixel <= 0f) worldUnitsPerPixel = (right - left) / 900f;
        RectTransform rect = (RectTransform)contentCanvas.transform;
        Vector3 parentScale = rect.parent.lossyScale;
        rect.localScale = new Vector3(worldUnitsPerPixel / parentScale.x,
            worldUnitsPerPixel / parentScale.y, 1f / parentScale.z);
        rect.rotation = Quaternion.identity;
        rect.position = new Vector3((left + right) * .5f, (bottom + top) * .5f, b.center.z - .02f);
        rect.sizeDelta = new Vector2((right - left) / worldUnitsPerPixel, (top - bottom) / worldUnitsPerPixel);
        contentCanvas.worldCamera = Camera.main;
        SortingGroup group = window.GetComponent<SortingGroup>();
        if (group != null)
        {
            contentCanvas.sortingLayerID = group.sortingLayerID;
            contentCanvas.sortingOrder = group.sortingOrder + 1;
        }
    }

    public void PositionBadge()
    {
        if (unreadBadge == null || notificationCanvas == null || Camera.main == null) return;
        var sprite = GetComponent<SpriteRenderer>();
        Vector3 point = sprite != null ? sprite.bounds.max : transform.position;
        Vector3 screen = Camera.main.WorldToScreenPoint(point);
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            (RectTransform)notificationCanvas.transform, screen, null, out Vector2 local))
            unreadBadge.anchoredPosition = local;
    }

    private void UpdateDay3IdeBadge()
    {
        bool showBadge = day3IdeIcon != null && day3IdeIcon.enabled &&
            day3IdeIcon.gameObject.activeInHierarchy &&
            notificationCanvas != null && notificationCanvas.isActiveAndEnabled &&
            SceneManager.GetActiveScene() == gameObject.scene &&
            WorkshopSession.IsFirstExerciseWaitingForIDE;

        if (showBadge && TryPositionDay3Badge(out Vector2 position))
        {
            if (day3IdeBadge == null)
            {
                day3IdeBadge = Instantiate(unreadBadge, notificationCanvas.transform, false);
                day3IdeBadge.name = "Day 3 IDE Badge";
                foreach (var graphic in day3IdeBadge.GetComponentsInChildren<Graphic>(true))
                    graphic.raycastTarget = false;
            }

            day3IdeBadge.anchoredPosition = position;
            if (!day3IdeBadge.gameObject.activeSelf)
                day3IdeBadge.gameObject.SetActive(true);
        }
        else
        {
            HideDay3Badge();
        }
    }

    private bool TryPositionDay3Badge(out Vector2 position)
    {
        position = default;
        var camera = Camera.main;
        if (camera == null) return false;

        Vector3 corner = day3IdeIcon.bounds.max;
        corner.z = day3IdeIcon.bounds.center.z;
        Vector3 screen = camera.WorldToScreenPoint(corner);
        return screen.z > 0 && camera.pixelRect.Contains((Vector2)screen) &&
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                (RectTransform)notificationCanvas.transform, screen, null, out position);
    }

    private void OnDisable()
    {
        HideDay3Badge();
    }

    private void HideDay3Badge()
    {
        if (day3IdeBadge != null && day3IdeBadge.gameObject.activeSelf)
            day3IdeBadge.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (emailButton != null) emailButton.onClick.RemoveListener(ReadEmail);
        if (day3IdeBadge != null) Destroy(day3IdeBadge.gameObject);
    }

#if UNITY_EDITOR
    public void Configure(GameObject windowObject, SpriteRenderer windowSprite, SpriteRenderer bar,
        DraggableWindow draggable, Canvas canvas, Canvas badgeCanvas, RectTransform badge,
        Text heading, Text row, Text subjectText, Text fromText, Text messageText,
        GameObject pane, GameObject emptyPrompt, Button button, ScrollRect scroll)
    {
        window = windowObject; windowBody = windowSprite; titleBar = bar; drag = draggable;
        contentCanvas = canvas; notificationCanvas = badgeCanvas; unreadBadge = badge;
        inboxLabel = heading; rowLabel = row; subjectLabel = subjectText; senderLabel = fromText;
        bodyLabel = messageText; readingPane = pane; prompt = emptyPrompt;
        emailButton = button; bodyScroll = scroll;
        Refresh(); FitContents(); PositionBadge();
    }
#endif
}
