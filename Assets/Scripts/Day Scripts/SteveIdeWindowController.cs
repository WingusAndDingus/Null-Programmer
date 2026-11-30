using TMPro;
using UnityEngine;

public class SteveIdeWindowController : MonoBehaviour
{
    public static SteveIdeWindowController Instance { get; private set; }

    [Header("UI References")]
    [SerializeField] private GameObject idePanel;
    [SerializeField] private TMP_Text fileTab;
    [SerializeField] private DirectCodeTyping codeTyping;

    [Header("Display Settings")]
    [SerializeField] private string defaultFileName = "main.cpp";

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            if (SteveScreenShareManager.HasPendingChallenge && codeTyping != null)
                SteveScreenShareManager.SaveEditingState(codeTyping.CurrentCode, codeTyping.CursorIndex);
            Instance = null;
        }
    }

    private void Start()
    {
        if (codeTyping == null)
            codeTyping = GetComponentInChildren<DirectCodeTyping>(true);

        // Decide whether the window should be open BEFORE disabling its root.
        // The script can be attached to IDE Window itself, so starting a coroutine
        // after SetActive(false) would fail with "GameObject is inactive".
        bool challengePending = SteveScreenShareManager.HasPendingChallenge;
        bool normalWindowWasOpen = false;
        if (!challengePending)
        {
            var identity = GetComponent<WindowIdentity>();
            var manager = GameManager.Instance;
            normalWindowWasOpen = identity != null && identity.HasValidId &&
                manager != null && manager.TryGetWindowOpen(identity.Id, out bool wasOpen) && wasOpen;
        }

        if (idePanel != null && !challengePending)
            idePanel.SetActive(normalWindowWasOpen);
        // If a Steve challenge is pending, leave the IDE hierarchy active so
        // SteveScreenShareManager.Start can run its own restoration coroutine.
    }

    public DirectCodeTyping CodeTyping => codeTyping;

    public void OpenIde(SteveChallengeData challenge)
    {
        if (idePanel != null)
        {
            idePanel.SetActive(true);
            Canvas canvas = idePanel.GetComponent<Canvas>();
            if (canvas != null)
            {
                canvas.overrideSorting = true;
                canvas.sortingOrder = 9;
            }
            UnityEngine.Rendering.SortingGroup sortingGroup =
                idePanel.GetComponent<UnityEngine.Rendering.SortingGroup>();
            if (sortingGroup != null)
                sortingGroup.sortingOrder = 9;
        }

        if (fileTab != null) fileTab.text = defaultFileName;
        if (codeTyping == null) codeTyping = GetComponentInChildren<DirectCodeTyping>(true);
        if (codeTyping != null)
            codeTyping.StartEditing(challenge != null ? challenge.startingCode : "");
        else
            Debug.LogError("[SteveIdeWindowController] DirectCodeTyping component not assigned or found!");
    }

    public void CloseIde()
    {
        if (idePanel != null) idePanel.SetActive(false);
    }
}
