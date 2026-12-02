using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Video;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public enum SteveExpression
{
    DefaultSteve,
    ImpressedSteve,
    SuspiciousSteve,
    HelloSteve,
    ByeSteve,
    SteveWatchingOk,
    SteveWatchingSus
}
[System.Serializable]
public struct SteveSpriteMapping
{
    public SteveExpression expression;
    public Sprite expressionSprite;
}
[System.Serializable]
public class VideoDialogueCue
{
    [Tooltip("Timestamp in seconds when this dialogue triggers")]
    public double triggerTimestampSeconds;

    [Tooltip("If checked, the video freezes while dialogue plays. If unchecked, the video continues playing.")]
    public bool pauseVideo = true;

    public DialogueLine dialogue;
}

public class ZoomScreenShareController : MonoBehaviour
{
    public static ZoomScreenShareController Instance;

    [Header("UI & Window Panels")]
    [SerializeField] private GameObject incomingCallPopup;   // Popup with "Accept Call" button
    [SerializeField] private GameObject zoomPanel;           // Steve's avatar/Zoom window frame
    [SerializeField] private GameObject screensharePopup;    // "Steve is screen sharing..." notification
    [SerializeField] private GameObject screenShareDisplay;  // Game Object containing the VideoPlayer / Quad / SpriteRenderer

    [Header("Tutorial Skip Button")]
    [SerializeField] private GameObject skipTutorialButton;

    [Header("Video Settings")]
    [SerializeField] private VideoPlayer screenShareVideoPlayer;

    [Header("Day 5 Screen Share")]
    [SerializeField] private Day5CodeSnippetDisplay day5CodeSnippetDisplay;

    [Header("Script Header / Sequence Configuration")]
    [Tooltip("Define all pauses and dialogue directly in the inspector")]
    public List<VideoDialogueCue> dialogueCues = new List<VideoDialogueCue>();

    private int currentCueIndex = 0;
    private bool isPausedForDialogue = false;
    private Task pausedDialogue;
    private bool isScreenSharingActive = false;
    private bool useVideoForCurrentShare = true;
    private bool shareStarting;
    private bool restoring;
    private bool initialized;
    // True only when the Day 1 video was paused because the player moved
    // away from the center monitor. This is separate from dialogue pauses.
    private bool pausedForMonitorSwitch;
    private SteveExpression currentExpression;
    private bool hasExpression;

    public bool IsReady => initialized && !restoring;

    // Evaluated from the live session, not a separate saved flag, so skipping,
    // video completion and scene changes cannot leave the UML window locked.
    // shareStarting locks the UML window during the incoming-share popup as well.
    public static bool IsDay1SfmlTutorialActive =>
        Instance != null &&
        GameManager.Instance != null &&
        GameManager.Instance.CurrentDay == 1 &&
        Instance.useVideoForCurrentShare &&
        (Instance.shareStarting || Instance.isScreenSharingActive);

    [Header("Steve Expressions")]
    [SerializeField] private SpriteRenderer zoomAvatarImage; // The SpriteRenderer displaying Steve's Zoom camera image
    [SerializeField] private List<SteveSpriteMapping> expressionMappings = new List<SteveSpriteMapping>();
    [Tooltip("Keep differently-sized Steve expression sprites at the same displayed height.")]
    [SerializeField] private bool normalizeSteveExpressionSize = true;
    [Tooltip("Expression whose sprite size is used as the reference for all other Steve expressions.")]
    [SerializeField] private SteveExpression sizeReferenceExpression = SteveExpression.DefaultSteve;

    private Vector3 zoomAvatarBaseScale = Vector3.one;
    private float referenceSteveSpriteHeight;
    private bool steveExpressionSizingInitialized;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void Start()
    {
        InitializeSteveExpressionSizing();

        if (incomingCallPopup != null) incomingCallPopup.SetActive(false);
        if (zoomPanel != null) zoomPanel.SetActive(false);
        if (screensharePopup != null) screensharePopup.SetActive(false);
        if (screenShareDisplay != null) screenShareDisplay.SetActive(false);

        GameManager gm = GameManager.Instance;
        if (gm != null && gm.ZoomState != null && gm.ZoomState.day == gm.CurrentDay)
            StartCoroutine(RestoreZoomSession(gm.ZoomState));
        initialized = true;
    }

    private void LateUpdate()
    {
        if (!restoring) SaveZoomSession();
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        // Latest snapshot was saved while objects were still active in LateUpdate.
        // Do not overwrite it with deactivated scene objects during destruction.
        if (screenShareVideoPlayer != null)
            screenShareVideoPlayer.loopPointReached -= OnVideoEnd;
        Instance = null;
    }

    private void SaveZoomSession()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null) return;
        // During a video restore, time can temporarily be zero; never overwrite the snapshot then.
        gm.SaveZoomState(new GameManager.ZoomShareState
        {
            day = gm.CurrentDay,
            callVisible = zoomPanel != null && zoomPanel.activeSelf,
            incomingCallVisible = incomingCallPopup != null && incomingCallPopup.activeSelf,
            shareActive = isScreenSharingActive,
            shareStarting = shareStarting,
            usesVideo = useVideoForCurrentShare,
            videoTime = screenShareVideoPlayer != null && useVideoForCurrentShare && isScreenSharingActive
                ? screenShareVideoPlayer.time : 0,
            videoWasPlaying = screenShareVideoPlayer != null && screenShareVideoPlayer.isPlaying,
            videoPausedForDialogue = isPausedForDialogue,
            pausedVideoDialogue = pausedDialogue,
            nextVideoCueIndex = currentCueIndex,
            expression = currentExpression,
            hasExpression = hasExpression
        });
    }

    private IEnumerator RestoreZoomSession(GameManager.ZoomShareState state)
    {
        // Wait a frame so the scene's UI components can initialize.
        restoring = true;
        yield return null;
        if (zoomPanel != null) zoomPanel.SetActive(state.callVisible);
        if (incomingCallPopup != null) incomingCallPopup.SetActive(state.incomingCallVisible);
        if (state.hasExpression) SetSteveExpression(state.expression);
        if (state.shareStarting && !state.shareActive)
        {
            shareStarting = true;
            useVideoForCurrentShare = state.usesVideo;
            if (IsDay1SfmlTutorialActive)
                UMLAppManager.CloseOpenWindowsForTutorial();
            StartCoroutine(ScreenShareRoutine());
        }
        else if (state.shareActive)
        {
            isScreenSharingActive = true;
            useVideoForCurrentShare = state.usesVideo;
            if (IsDay1SfmlTutorialActive)
                UMLAppManager.CloseOpenWindowsForTutorial();
            currentCueIndex = state.nextVideoCueIndex;

            // Restore the Skip button only for video-based screen shares.
            // Day 5's IDE screen share must not be skippable.
            GameObject skipBtnObj = FindSkipButtonObject();
            if (skipBtnObj != null)
            {
                skipBtnObj.SetActive(useVideoForCurrentShare);
            }

            if (screenShareDisplay != null) screenShareDisplay.SetActive(true);
            if (useVideoForCurrentShare)
            {
                if (screenShareVideoPlayer == null)
                    Debug.LogError("[Zoom] Cannot restore Day 1: VideoPlayer is not assigned.");
                else
                {
                    screenShareVideoPlayer.enabled = true;
                    screenShareVideoPlayer.loopPointReached -= OnVideoEnd;
                    screenShareVideoPlayer.loopPointReached += OnVideoEnd;
                    screenShareVideoPlayer.Prepare();
                    while (!screenShareVideoPlayer.isPrepared) yield return null;
                    screenShareVideoPlayer.time = state.videoTime;
                    // Unity seeks asynchronously; let the video player apply the requested time.
                    yield return null;
                    screenShareVideoPlayer.Play();
                    if (!state.videoWasPlaying || state.videoPausedForDialogue)
                        screenShareVideoPlayer.Pause();
                    isPausedForDialogue = state.videoPausedForDialogue;
                    if (isPausedForDialogue)
                    {
                        pausedDialogue = state.pausedVideoDialogue;
                        StartCoroutine(ResumeVideoAfterDialogue(pausedDialogue));
                    }
                }
            }
            else
            {
                if (screenShareVideoPlayer != null) screenShareVideoPlayer.enabled = false;
                if (day5CodeSnippetDisplay != null)
                    day5CodeSnippetDisplay.ShowDay5ScreenShare();
            }
        }
        restoring = false;
        SaveZoomSession();
    }

    private void Update()
    {
        if (restoring || !isScreenSharingActive || !useVideoForCurrentShare)
            return;

        bool centerMonitorActive =
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().name ==
            SceneSwitcher.CenterMonitorScene;

        // The tutorial Skip button should only be visible on the center monitor.
        if (skipTutorialButton != null)
        {
            skipTutorialButton.SetActive(centerMonitorActive);
        }
        else
        {
            GameObject skipBtnObj = FindSkipButtonObject();
            if (skipBtnObj != null)
            {
                skipBtnObj.SetActive(centerMonitorActive);
            }
        }

        // Day 1's SFML tutorial belongs to the center monitor. Pause only the
        // video timeline while another monitor is active so it cannot reach a
        // new dialogue cue there. Existing dialogue suspension remains owned
        // by DialogueManager.
        if (!centerMonitorActive)
        {
            if (!isPausedForDialogue &&
                !pausedForMonitorSwitch &&
                screenShareVideoPlayer != null &&
                screenShareVideoPlayer.enabled &&
                screenShareVideoPlayer.isPlaying)
            {
                screenShareVideoPlayer.Pause();
                pausedForMonitorSwitch = true;
            }

            return;
        }

        // Resume only a monitor-induced pause. A dialogue-induced pause must
        // still be released by ResumeVideoAfterDialogue().
        if (pausedForMonitorSwitch)
        {
            pausedForMonitorSwitch = false;

            if (!isPausedForDialogue &&
                screenShareVideoPlayer != null &&
                screenShareVideoPlayer.enabled)
            {
                screenShareVideoPlayer.Play();
            }
        }

        if (isPausedForDialogue || currentCueIndex >= dialogueCues.Count)
            return;

        if (screenShareVideoPlayer != null && screenShareVideoPlayer.time >= dialogueCues[currentCueIndex].triggerTimestampSeconds)
        {
            VideoDialogueCue currentCue = dialogueCues[currentCueIndex];
            currentCueIndex++;

            if (currentCue.pauseVideo)
            {
                PauseForDialogue(currentCue);
            }
            else
            {
                StartCoroutine(DialogueManager.Instance.PlayDialogueLine(currentCue.dialogue));
            }
        }
    }

    // ------------------------------------------------------------------------
    // 1. ZOOM CALL FLOW FUNCTIONS
    // ------------------------------------------------------------------------

    public void TriggerIncomingCall()
    {
        NullProgrammer.Audio.GameAudio.Play(NullProgrammer.Audio.SfxCue.IncomingCall);
        if (incomingCallPopup != null) incomingCallPopup.SetActive(true);
        SaveZoomSession();
    }

    public void AcceptZoomCall()
    {
        if (incomingCallPopup != null) incomingCallPopup.SetActive(false);
        if (zoomPanel != null) zoomPanel.SetActive(true);

        GameplayEvents.TriggerZoomCallStarted();
        SaveZoomSession();

        int currentDay = GameManager.EnsureInstance().CurrentDay;

        // Days 2 and 5 own their greeting in DaySequenceData.
        if (currentDay == 2 || currentDay == 3 || currentDay == 5 || currentDay == 4)
        {
            return;
        }

        DialogueLine initialGreeting = new DialogueLine
        {
            speakerName = "Steve",
            personality = HeadPersonality.None,
            text = "Hey! Thanks for jumping on the call. Let's get your C++ project environment configured.",
            displayDuration = 3.5f
        };

        //StartCoroutine(DialogueManager.Instance.PlayDialogueLine(initialGreeting));
    }

    public void EndZoomCall()
    {
        if (incomingCallPopup != null) incomingCallPopup.SetActive(false);
        if (zoomPanel != null) zoomPanel.SetActive(false);
        GameplayEvents.TriggerZoomCallEnded();
        SaveZoomSession();
    }

    // ------------------------------------------------------------------------
    // 2. SCREEN SHARE FLOW FUNCTIONS
    // ------------------------------------------------------------------------

    public void StartScreenShare()
    {
        if (shareStarting || isScreenSharingActive) return;
        shareStarting = true;
        pausedForMonitorSwitch = false;
        int currentDay = GameManager.EnsureInstance().CurrentDay;

        useVideoForCurrentShare = currentDay != 5;

        // Close an already-open UML window before the SFML video/popup appears.
        if (IsDay1SfmlTutorialActive)
            UMLAppManager.CloseOpenWindowsForTutorial();

        // Stop the old video before activating the shared-screen mesh.
        // This prevents Play On Awake / OnEnable behavior from restarting
        // the Day 1 SFML video during Day 5.
        if (screenShareVideoPlayer != null)
        {
            screenShareVideoPlayer.Stop();

            if (!useVideoForCurrentShare)
            {
                screenShareVideoPlayer.enabled = false;
            }
            else
            {
                screenShareVideoPlayer.enabled = true;
            }
        }

        SaveZoomSession();
        StartCoroutine(ScreenShareRoutine());
    }

    private IEnumerator ScreenShareRoutine()
    {
        if (screensharePopup != null)
        {
            screensharePopup.SetActive(true);
        }

        yield return new WaitForSeconds(2.0f);

        if (screensharePopup != null)
        {
            screensharePopup.SetActive(false);
        }

        // Keep the existing screen-share mesh/window visible.
        if (screenShareDisplay != null)
        {
            screenShareDisplay.SetActive(true);
        }
        // Robust search that finds the button even if it is currently inactive/disabled
        // The Skip button is only for video-based tutorial screen shares.
        // Day 5 uses Steve's interactive IDE screen share and must not be skippable.
        GameObject skipBtnObj = FindSkipButtonObject();

        if (skipBtnObj != null)
        {
            skipBtnObj.SetActive(useVideoForCurrentShare);
        }
        else if (useVideoForCurrentShare)
        {
            Debug.LogWarning("[Zoom] Could not find 'SkipButton' in the scene hierarchy!");
        }

        isScreenSharingActive = true;
        shareStarting = false;
        currentCueIndex = 0;

        if (useVideoForCurrentShare)
        {
            // Normal Day 1 / other-day video behavior.
            if (screenShareVideoPlayer != null)
            {
                screenShareVideoPlayer.enabled = true;

                screenShareVideoPlayer.loopPointReached -= OnVideoEnd;
                screenShareVideoPlayer.loopPointReached += OnVideoEnd;

                screenShareVideoPlayer.Play();
            }
        }
        else
        {
            // Day 5: show our separate World Space IDE Canvas.
            if (day5CodeSnippetDisplay != null)
            {
                day5CodeSnippetDisplay.ShowDay5ScreenShare();
            }
        }
    }

    private void OnVideoEnd(VideoPlayer vp)
    {
        vp.loopPointReached -= OnVideoEnd;
        EndScreenShare();
    }

    public void EndScreenShare()
    {
        bool wasActive =
            isScreenSharingActive ||
            (screenShareDisplay != null && screenShareDisplay.activeSelf) ||
            (screensharePopup != null && screensharePopup.activeSelf);

        isScreenSharingActive = false;
        shareStarting = false;
        isPausedForDialogue = false;
        pausedDialogue = null;
        pausedForMonitorSwitch = false;
        // Find and hide the skip button when tutorial ends
        GameObject skipBtnObj = FindSkipButtonObject();
        if (skipBtnObj != null)
        {
            skipBtnObj.SetActive(false);
        }

        if (screenShareVideoPlayer != null && screenShareVideoPlayer.enabled)
        {
            screenShareVideoPlayer.loopPointReached -= OnVideoEnd;
            screenShareVideoPlayer.Stop();

            // Restore the component so earlier/later days can use it normally.
            screenShareVideoPlayer.enabled = true;
        }

        if (day5CodeSnippetDisplay != null)
        {
            day5CodeSnippetDisplay.HideDay5ScreenShare();
        }

        if (screenShareDisplay != null)
        {
            screenShareDisplay.SetActive(false);
        }

        if (screensharePopup != null)
        {
            screensharePopup.SetActive(false);
        }

        SaveZoomSession();
        if (wasActive)
        {
            GameplayEvents.TriggerScreenShareEnded();
        }
    }

    private GameObject FindSkipButtonObject()
    {
        // First look for the button under the current DialogueManager.
        if (DialogueManager.Instance != null)
        {
            var buttons = DialogueManager.Instance
                .GetComponentsInChildren<Button>(true);

            foreach (var button in buttons)
            {
                if (button.name == "SkipButton")
                {
                    skipTutorialButton = button.gameObject;
                    return skipTutorialButton;
                }
            }
        }

        // Otherwise search all loaded scene objects,
        // including inactive GameObjects.
        foreach (var button in Resources.FindObjectsOfTypeAll<Button>())
        {
            if (button == null || button.name != "SkipButton")
                continue;

            var scene = button.gameObject.scene;

            if (!scene.IsValid() || !scene.isLoaded)
                continue;

            skipTutorialButton = button.gameObject;
            return skipTutorialButton;
        }

        // Clear any reference to a destroyed scene object.
        skipTutorialButton = null;
        return null;
    }


    // ------------------------------------------------------------------------
    // 3. DIALOGUE CUE EXECUTION
    // ------------------------------------------------------------------------

    private void PauseForDialogue(VideoDialogueCue cue)
    {
        isPausedForDialogue = true;
        pausedDialogue = DialogueManager.Instance.DisplayLineAndWaitAsync(cue.dialogue);

        if (screenShareVideoPlayer != null && screenShareVideoPlayer.enabled)
        {
            screenShareVideoPlayer.Pause();
        }

        SaveZoomSession();
        StartCoroutine(ResumeVideoAfterDialogue(pausedDialogue));
    }

    private IEnumerator ResumeVideoAfterDialogue(Task line)
    {
        while (line != null && !line.IsCompleted && isPausedForDialogue && pausedDialogue == line)
            yield return null;
        if (!isPausedForDialogue || pausedDialogue != line) yield break;
        if (screenShareVideoPlayer != null && useVideoForCurrentShare)
        {
            screenShareVideoPlayer.Play();
        }

        isPausedForDialogue = false;
        pausedDialogue = null;
    }
    /// <summary>
    /// Captures the avatar's authored scale and the height of the chosen reference
    /// expression. Sprite.bounds is measured in Unity world units, so this also
    /// compensates for different source pixel dimensions and Pixels Per Unit values.
    /// </summary>
    private void InitializeSteveExpressionSizing()
    {
        if (steveExpressionSizingInitialized || zoomAvatarImage == null)
            return;

        zoomAvatarBaseScale = zoomAvatarImage.transform.localScale;

        Sprite referenceSprite = null;
        foreach (var mapping in expressionMappings)
        {
            if (mapping.expression == sizeReferenceExpression && mapping.expressionSprite != null)
            {
                referenceSprite = mapping.expressionSprite;
                break;
            }
        }

        // Fall back to the currently assigned sprite, then the first valid mapping.
        if (referenceSprite == null)
            referenceSprite = zoomAvatarImage.sprite;

        if (referenceSprite == null)
        {
            foreach (var mapping in expressionMappings)
            {
                if (mapping.expressionSprite != null)
                {
                    referenceSprite = mapping.expressionSprite;
                    break;
                }
            }
        }

        referenceSteveSpriteHeight = referenceSprite != null ? referenceSprite.bounds.size.y : 0f;
        steveExpressionSizingInitialized = true;
    }

    /// <summary>
    /// Changes Steve's active Zoom window image based on the selected expression enum.
    /// Differently-sized source sprites are normalized to the reference expression's
    /// displayed height without changing their aspect ratio.
    /// </summary>
    public void SetSteveExpression(SteveExpression expression)
    {
        currentExpression = expression;
        hasExpression = true;
        Sprite targetSprite = null;

        foreach (var mapping in expressionMappings)
        {
            if (mapping.expression == expression)
            {
                targetSprite = mapping.expressionSprite;
                break;
            }
        }

        if (zoomAvatarImage != null && targetSprite != null)
        {
            InitializeSteveExpressionSizing();
            zoomAvatarImage.sprite = targetSprite;

            if (normalizeSteveExpressionSize &&
                referenceSteveSpriteHeight > 0f &&
                targetSprite.bounds.size.y > 0f)
            {
                float scaleFactor = referenceSteveSpriteHeight / targetSprite.bounds.size.y;
                zoomAvatarImage.transform.localScale = new Vector3(
                    zoomAvatarBaseScale.x * scaleFactor,
                    zoomAvatarBaseScale.y * scaleFactor,
                    zoomAvatarBaseScale.z);
            }
            else
            {
                zoomAvatarImage.transform.localScale = zoomAvatarBaseScale;
            }
        }
        else
        {
            Debug.LogWarning($"[ZoomScreenShareController] No sprite found for expression: {expression}");
        }
    }

    /// <summary>
    /// Instantly stops active video dialogue cues, halts the video, and ends the screen share tutorial.
    /// Wire this method up to your Skip Button's OnClick() event in the Unity Inspector.
    /// </summary>
    public void SkipTutorial()
    {
        // Stop any active dialogue coroutine running on DialogueManager so it doesn't linger
        if (DialogueManager.Instance != null)
        {
            DialogueManager.Instance.HideDialogueUI();
        }

        // Stop any active pause-and-dialogue routines running on this controller
        StopAllCoroutines();

        // End the screen share session immediately
        EndScreenShare();
    }
}
