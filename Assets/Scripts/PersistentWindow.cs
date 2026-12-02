using System;
using UnityEngine;

public class PersistentWindow : MonoBehaviour
{
    [SerializeField] private WindowIdentity windowIdentity;
    [SerializeField] private GameObject windowRoot;

    [Header("Day 3 IDE Routing")]
    [Tooltip("Enable on the desktop IDE launcher only. Keeps Wednesday routing working if the legacy IDE window is destroyed.")]
    [SerializeField] private bool routesToDay3Workshop;

    private string cachedWindowId;

    private void Awake()
    {
        CacheWindowDetails();
    }

    private void CacheWindowDetails()
    {
        if (windowIdentity == null && windowRoot != null)
            windowIdentity = windowRoot.GetComponent<WindowIdentity>();

        if (windowIdentity != null && windowIdentity.HasValidId)
            cachedWindowId = windowIdentity.Id;

        // Preserve the old IDE-name routing rule, but remember the result while
        // the scene object still exists. Other windows do not become IDEs.
        if (windowRoot != null &&
            windowRoot.name.IndexOf("IDE", StringComparison.OrdinalIgnoreCase) >= 0)
            routesToDay3Workshop = true;
    }

    private void Start()
    {
        CacheWindowDetails();
        if (string.IsNullOrWhiteSpace(cachedWindowId))
            Debug.LogWarning("PersistentWindow needs a valid WindowIdentity for normal window persistence.", this);
        // Existing windows remain closed initially. Opening is user-driven.
    }

    public void CloseWindow()
    {
        CacheWindowDetails();
        // V3 monitor changes keep this exact object alive. This cache update is
        // retained only for a later transition that truly unloads DesktopUI.
        var manager = GameManager.Instance;
        if (manager != null && !string.IsNullOrWhiteSpace(cachedWindowId))
        {
            manager.SetWindowOpen(cachedWindowId, false);
            manager.SetWindowMaximized(cachedWindowId, false);
        }

        if (windowRoot == null) return;
        NullProgrammer.Audio.GameAudio.Play(NullProgrammer.Audio.SfxCue.WindowClose);
        windowRoot.SetActive(false);
    }

    public void OpenWindow()
    {
        CacheWindowDetails();

        // Day 1: the UML icon may be clicked while Steve's SFML tutorial
        // is playing. Block only the UML window on the center monitor.
        // The window is available again as soon as the share ends or is skipped.
        if (windowRoot != null &&
            windowRoot.scene.name == SceneSwitcher.CenterMonitorScene &&
            windowRoot.GetComponent<UMLAppManager>() != null &&
            ZoomScreenShareController.IsDay1SfmlTutorialActive)
        {
            Debug.Log("[UML] Unavailable during Steve's Day 1 SFML tutorial.", this);
            return;
        }

        // Route before touching the legacy window. Unity considers a destroyed
        // GameObject null, even though a managed reference may still remain.
        if (routesToDay3Workshop &&
            NullProgrammer.Day3Workshop.WorkshopSession.TryOpenFromIDE())
            return;

        if (windowRoot == null)
        {
            Debug.LogWarning(
                "The window assigned to this launcher is missing or was destroyed. " +
                "For the desktop IDE, enable Routes To Day 3 Workshop on this component. " +
                "For other windows, assign a live Window Root in this scene.", this);
            return;
        }

        // Fallback bookkeeping for a future true DesktopUI reload.
        var manager = GameManager.Instance;
        if (manager != null && !string.IsNullOrWhiteSpace(cachedWindowId))
        {
            manager.SetWindowOpen(cachedWindowId, true);
            manager.BringWindowToFront(cachedWindowId);
        }

        NullProgrammer.Audio.GameAudio.Play(NullProgrammer.Audio.SfxCue.WindowOpen);
        windowRoot.SetActive(true);
    }
}
