using UnityEngine;
using System.Collections.Generic;

[DisallowMultipleComponent]
public class MaximizeWindow : MonoBehaviour
{
    [Header("Fallback Scene-Reload Persistence")]
    [SerializeField] private WindowIdentity windowIdentity;

    [Header("Required")]
    [SerializeField] private DraggableWindow draggableWindow;
    [SerializeField] private SpriteRenderer windowBody;
    [SerializeField] private SpriteRenderer titleBar;

    [Header("Optional IDE parts")]
    [SerializeField] private SpriteRenderer codePanel;
    [SerializeField] private SpriteRenderer fileTab;

    [Header("Optional IDE text alignment")]
    [Tooltip("Assign CodeText to keep it aligned with the resized IDE artwork.")]
    [SerializeField] private Transform codeText;
    [Tooltip("Assign FileName so the IDE-specific alignment fields remain explicit in the Inspector.")]
    [SerializeField] private Transform fileNameText;

    [Header("Optional IDE maximize fine tuning")]
    [Tooltip("Small horizontal correction applied to CodeText after automatic alignment. Negative moves it left; positive moves it right.")]
    [SerializeField] private float codeTextMaximizedXOffset = 0f;
    [Tooltip("Moves the FileTab and its FileName child together while maximized. Negative moves them left; positive moves them right.")]
    [SerializeField] private float fileTabMaximizedXOffset = 0f;
    [Tooltip("Extra horizontal size for the FileTab while maximized. 1 = normal width; 1.15 = 15% wider.")]
    [Min(1f)]
    [SerializeField] private float fileTabMaximizedWidthScale = 1f;

    [Header("Controls that stay at the top right")]
    [Tooltip("Add the Close Button and Maximize Button objects, not their text children.")]
    [SerializeField] private Transform[] topRightControls = new Transform[0];

    public bool IsMaximized { get; private set; }

    private readonly List<PartState> savedLayout = new List<PartState>();
    private bool previousDraggingAllowed;
    private const float MinimumSize = 0.0001f;
    
    private class PartState
    {
        public Transform part;
        public Vector3 localPosition;
        public Vector3 localScale;
        public Vector3 worldPosition;
        public Vector3 worldScale;
        public SpriteRenderer sprite;
        public Bounds spriteBounds;
    }

    private void Awake()
    {
        if (windowIdentity == null)
        {
            windowIdentity = GetComponent<WindowIdentity>();
        }
    }

    private void Start()
    {
        // V3 monitor switching keeps this component alive, so this restore path is
        // only needed when DesktopUI was truly unloaded and a fresh instance starts.
        if (GameManager.Instance == null ||
            windowIdentity == null)
        {
            return;
        }

        if (GameManager.Instance.IsWindowMaximized(
            windowIdentity.Id))
        {
            // Restore maximized state without changing
            // persistent foreground order.
            ApplyMaximize(false);
        }
    }

    private void Reset()
    {
        windowIdentity = GetComponent<WindowIdentity>();

        windowBody = GetComponent<SpriteRenderer>();
        draggableWindow =
            GetComponentInChildren<DraggableWindow>(true);

        if (draggableWindow != null)
            titleBar =
                draggableWindow.GetComponent<SpriteRenderer>();
    }

    public void ToggleMaximize()
    {
        if (!isActiveAndEnabled)
            return;

        if (IsMaximized)
            Restore();
        else
            Maximize();
    }

    public void BringToFront()
    {
        if (draggableWindow != null)
            draggableWindow.BringToFront();
    }

    public void Maximize()
    {
        ApplyMaximize(true);
    }

    private void ApplyMaximize(bool bringToFront)
    {
        if (IsMaximized || !isActiveAndEnabled || !ValidateSetup())
            return;

        if (!draggableWindow.TryGetWindowBounds(out Bounds originalBounds))
        {
            Debug.LogError("No visible window renderers were found.", this);
            return;
        }

        Vector3 a = draggableWindow.DesktopBottomLeft.position;
        Vector3 b = draggableWindow.DesktopTopRight.position;
        Rect desktop = Rect.MinMaxRect(
            Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y),
            Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));

        float extraWidth = desktop.width - originalBounds.size.x;
        float extraHeight = desktop.height - originalBounds.size.y;
        if (desktop.width < MinimumSize || desktop.height < MinimumSize
                                        || extraWidth < -MinimumSize || extraHeight < -MinimumSize)
        {
            Debug.LogWarning("The normal window must fit inside the desktop markers "
                             + "before it can be maximized. Check its size and both markers.", this);
            return;
        }
        Vector3 topLeftShift = new Vector3(
            desktop.xMin - originalBounds.min.x,
            desktop.yMax - originalBounds.max.y, 0f);
        Vector3 topRightShift = new Vector3(
            desktop.xMax - originalBounds.max.x, topLeftShift.y, 0f);

        savedLayout.Clear();
        CaptureLayout(transform); // Explicit parent-before-child order.

        previousDraggingAllowed = draggableWindow.DraggingAllowed;
        draggableWindow.SetDraggingAllowed(false);
        
        if (bringToFront)
        {
            BringToFront();
        }

        foreach (PartState state in savedLayout)
        {
            Vector3 targetPosition = state.worldPosition +
                                     (IsTopRightControl(state.part) ? topRightShift : topLeftShift);
            Vector3 targetScale = state.worldScale;

            bool resizeBoth = state.sprite != null
                              && (state.sprite == windowBody || state.sprite == codePanel);
            // FileTab is intentionally not resized. Its gray tab background should
            // keep its normal size even when the IDE window expands.
            bool resizeWidth = state.sprite != null
                               && (resizeBoth || state.sprite == titleBar);

            if (resizeWidth)
            {
                Bounds bounds = state.spriteBounds;
                float width = bounds.size.x + extraWidth;
                float height = bounds.size.y + (resizeBoth ? extraHeight : 0f);
                Vector3 ratio = new Vector3(
                    width / bounds.size.x, height / bounds.size.y, 1f);

                Vector3 newCenter = new Vector3(
                    bounds.min.x + topLeftShift.x + width * 0.5f,
                    bounds.max.y + topLeftShift.y - height * 0.5f,
                    bounds.center.z);

                // If sprite pivot is not at its center
                Vector3 pivotToCenter = bounds.center - state.worldPosition;
                targetPosition = newCenter - Vector3.Scale(pivotToCenter, ratio);
                targetScale = Vector3.Scale(state.worldScale, ratio);
            }

            // A parent has already been resized. Compensate scale to
            // keep this child's world size equal to its chosen target size.
            Vector3 parentScale = state.part.parent != null
                ? state.part.parent.lossyScale : Vector3.one;
            state.part.localScale = new Vector3(
                targetScale.x / parentScale.x,
                targetScale.y / parentScale.y,
                targetScale.z / parentScale.z);
            state.part.position = targetPosition;
        }

        // The IDE's code and file-name labels are separate TextMeshPro overlays.
        // The normal maximize pass preserves their old world positions while the
        // artwork underneath them changes size. Remap only these explicitly
        // assigned overlays to the same relative point inside the resized sprite.
        // Their world scale is preserved, so the text itself is not stretched.
        AlignOverlayToResizedSprite(codeText, windowBody);

        // Fine-tune only the explicitly assigned IDE overlay. This is deliberately
        // separate from the general maximize algorithm so other windows are unchanged.
        if (codeText != null && Mathf.Abs(codeTextMaximizedXOffset) > MinimumSize)
            codeText.position += Vector3.right * codeTextMaximizedXOffset;

        // FileTab is no longer resized. Move the tab itself instead of remapping
        // FileName independently, so the gray tab and its label stay together.
        if (fileTab != null && fileNameText != null && Mathf.Abs(fileTabMaximizedXOffset) > MinimumSize)
            fileTab.transform.position += Vector3.right * fileTabMaximizedXOffset;

        // Optionally widen only the gray FileTab while maximized. Preserve the
        // FileName child's world position and world size so the text does not
        // stretch or drift when its parent tab is scaled.
        if (fileTab != null && fileNameText != null
            && fileTabMaximizedWidthScale > 1f + MinimumSize)
        {
            Vector3 savedFileNamePosition = fileNameText.position;
            Vector3 savedFileNameWorldScale = fileNameText.lossyScale;

            Vector3 tabScale = fileTab.transform.localScale;
            tabScale.x *= fileTabMaximizedWidthScale;
            fileTab.transform.localScale = tabScale;

            Vector3 fileNameParentScale = fileNameText.parent != null
                ? fileNameText.parent.lossyScale : Vector3.one;
            fileNameText.localScale = new Vector3(
                savedFileNameWorldScale.x / fileNameParentScale.x,
                savedFileNameWorldScale.y / fileNameParentScale.y,
                savedFileNameWorldScale.z / fileNameParentScale.z);
            fileNameText.position = savedFileNamePosition;
        }

        IsMaximized = true;

        // Fallback state for a future true DesktopUI reload.
        if (GameManager.Instance != null)
        {
            GameManager.Instance.SetWindowMaximized(windowIdentity.Id, true);
        }
    }

    public void Restore()
    {
        RestoreLayout();

        // Keep fallback state synchronized if DesktopUI is later recreated.
        if (GameManager.Instance != null)
        {
            GameManager.Instance.SetWindowMaximized(windowIdentity.Id, false);
        }

        if (isActiveAndEnabled)
            BringToFront();
    }

    private void OnDisable()
    {
        // Closing and reopening a window returns it to its normal layout.
        RestoreLayout();
    }
    
    private void RestoreLayout()
    {
        if (!IsMaximized)
            return;

        foreach (PartState state in savedLayout)
        {
            if (state.part == null)
                continue;
            state.part.localScale = state.localScale;
            state.part.localPosition = state.localPosition;
        }

        savedLayout.Clear();
        IsMaximized = false;
        if (draggableWindow != null)
            draggableWindow.SetDraggingAllowed(previousDraggingAllowed);
    }
    
    private void CaptureLayout(Transform part)
    {
        // Canvas layout follows the resized body independently. Don't capture and
        // reposition its anchored UI elements as though they were loose sprites.
        if (part != transform && part.GetComponent<Canvas>() != null)
            return;
        SpriteRenderer sprite = part.GetComponent<SpriteRenderer>();
        savedLayout.Add(new PartState
        {
            part = part,
            localPosition = part.localPosition,
            localScale = part.localScale,
            worldPosition = part.position,
            worldScale = part.lossyScale,
            sprite = sprite,
            spriteBounds = sprite != null ? sprite.bounds : default
        });

        for (int i = 0; i < part.childCount; i++)
            CaptureLayout(part.GetChild(i));
    }
    
    private void AlignOverlayToResizedSprite(Transform overlay, SpriteRenderer referenceSprite)
    {
        if (overlay == null || referenceSprite == null)
            return;

        PartState overlayState = null;
        PartState referenceState = null;

        foreach (PartState state in savedLayout)
        {
            if (state.part == overlay)
                overlayState = state;

            if (state.part == referenceSprite.transform)
                referenceState = state;
        }

        if (overlayState == null || referenceState == null)
            return;

        Bounds oldBounds = referenceState.spriteBounds;
        Bounds newBounds = referenceSprite.bounds;

        if (oldBounds.size.x < MinimumSize || newBounds.size.x < MinimumSize)
            return;

        // TextMeshPro objects use RectTransforms whose pivot is commonly centered,
        // while the visible text is left-aligned. Mapping the pivot made the text
        // move too far to the right. Instead, map the RectTransform's LEFT EDGE to
        // the same horizontal point in the resized artwork.
        float oldLeftX = overlayState.worldPosition.x;
        float currentLeftX = overlay.position.x;

        if (overlay is RectTransform rectTransform)
        {
            oldLeftX += rectTransform.rect.xMin * overlayState.worldScale.x;
            currentLeftX += rectTransform.rect.xMin * overlay.lossyScale.x;
        }

        float normalizedX = (oldLeftX - oldBounds.min.x) / oldBounds.size.x;
        float targetLeftX = newBounds.min.x + normalizedX * newBounds.size.x;

        Vector3 alignedPosition = overlay.position;
        alignedPosition.x += targetLeftX - currentLeftX;
        overlay.position = alignedPosition;

        // Preserve the text's original world size. Only its horizontal placement
        // is adjusted; vertical placement and font size remain unchanged.
        Vector3 parentScale = overlay.parent != null
            ? overlay.parent.lossyScale : Vector3.one;
        overlay.localScale = new Vector3(
            overlayState.worldScale.x / parentScale.x,
            overlayState.worldScale.y / parentScale.y,
            overlayState.worldScale.z / parentScale.z);
    }

    private bool IsTopRightControl(Transform part)
    {
        foreach (Transform control in topRightControls)
        {
            // Include the control's label and any other nested objects.
            if (control != null && (part == control || part.IsChildOf(control)))
                return true;
        }
        return false;
    }
    
    private bool ValidateSetup()
    {
        if (draggableWindow == null || !draggableWindow.isActiveAndEnabled
            || draggableWindow.WindowRoot != transform
            || windowBody == null || titleBar == null)
        {
            Debug.LogError("Put WindowMaximizer on the Window Root. Assign its body, "
                + "title bar, and that title bar's enabled DraggableWindow component.", this);
            return false;
        }

        Transform bottomLeft = draggableWindow.DesktopBottomLeft;
        Transform topRight = draggableWindow.DesktopTopRight;
        if (bottomLeft == null || topRight == null
            || bottomLeft.IsChildOf(transform) || topRight.IsChildOf(transform))
        {
            Debug.LogError("Assign both desktop markers on DraggableWindow. "
                + "Keep the markers outside the moving window's hierarchy.", this);
            return false;
        }

        SpriteRenderer[] resizable = { windowBody, titleBar, codePanel, fileTab };
        var assigned = new HashSet<SpriteRenderer>();
        foreach (SpriteRenderer sprite in resizable)
        {
            if (sprite == null)
                continue;
            if (!assigned.Add(sprite) || !sprite.transform.IsChildOf(transform)
                || sprite.sprite == null || !sprite.enabled
                || !sprite.gameObject.activeInHierarchy
                || sprite.bounds.size.x < MinimumSize || sprite.bounds.size.y < MinimumSize)
            {
                Debug.LogError("Each assigned sprite must be a different, visible part "
                    + "of this window. Leave unused optional fields empty.", this);
                return false;
            }
        }

        foreach (Transform control in topRightControls)
        {
            if (control == null || control == transform || !control.IsChildOf(transform))
            {
                Debug.LogError("Top Right Controls must contain this window's button "
                    + "objects. Remove empty entries from the list.", this);
                return false;
            }
            foreach (SpriteRenderer sprite in assigned)
            {
                if (sprite.transform == control || sprite.transform.IsChildOf(control))
                {
                    Debug.LogError("A Top Right Control cannot contain the window body "
                        + "or a resizable panel. Assign only the button objects.", this);
                    return false;
                }
            }
        }

        // World-scale compensation assumes the flat, unrotated hierarchy used desktop
        // Reject unsupported geometry before changing anything.
        foreach (Transform part in GetComponentsInChildren<Transform>(true))
        {
            Vector3 scale = part.lossyScale;
            if (Quaternion.Angle(part.rotation, Quaternion.identity) > 0.01f
                || scale.x < MinimumSize || scale.y < MinimumSize || scale.z < MinimumSize)
            {
                Debug.LogError("WindowMaximizer needs unrotated window parts with "
                    + "positive, nonzero scales.", part);
                return false;
            }
        }
        return true;
    }


}
