using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class ClickableZoomOut : MonoBehaviour
{
    [SerializeField] private CameraZoom cameraZoom;

    private void OnMouseDown()
    {
        // Use the same camera that can actually see/click THIS zoom-out collider.
        // In this project there can be multiple monitor cameras, so Camera.main or
        // a Canvas.worldCamera is not necessarily the camera that produced OnMouseDown.
        Camera clickCamera = FindCameraForThisClick();

        // Block zoom-out when the pointer is inside the active messaging reply
        // panel, including the gaps between individual reply buttons.
        if (clickCamera != null && PointerIsInsideMessageReplyChoice(clickCamera))
            return;

        if (DialogueManager.BlocksMonitorClick() || RefactoFightApp.IsFightActive
            || GameEndManager.IsEndScreenActive || GameEndEvaluator.IsPresentationActive)
            return;

        cameraZoom.ZoomOut();
    }

    /// <summary>
    /// Reads the current pointer position through Unity's new Input System.
    /// Returns false if no mouse is currently available.
    /// </summary>
    private static bool TryGetMousePosition(out Vector2 mousePosition)
    {
        if (Mouse.current == null)
        {
            mousePosition = Vector2.zero;
            return false;
        }

        mousePosition = Mouse.current.position.ReadValue();
        return true;
    }

    /// <summary>
    /// Finds the active camera whose mouse ray intersects this object's collider.
    /// If more than one camera qualifies, the highest-depth camera wins.
    /// </summary>
    private Camera FindCameraForThisClick()
    {
        if (!TryGetMousePosition(out Vector2 mousePosition))
            return null;

        Collider collider3D = GetComponent<Collider>();
        Collider2D collider2D = GetComponent<Collider2D>();

        Camera bestCamera = null;
        float bestDepth = float.NegativeInfinity;

        Camera[] cameras = Camera.allCameras;
        foreach (Camera camera in cameras)
        {
            if (camera == null || !camera.isActiveAndEnabled)
                continue;

            // Ignore cameras that do not render this object's layer.
            if ((camera.cullingMask & (1 << gameObject.layer)) == 0)
                continue;

            Ray ray = camera.ScreenPointToRay(mousePosition);
            bool hitsThisCollider = false;

            if (collider3D != null)
            {
                hitsThisCollider = collider3D.Raycast(
                    ray,
                    out RaycastHit _,
                    Mathf.Max(camera.farClipPlane, 1000f));
            }
            else if (collider2D != null)
            {
                RaycastHit2D[] hits = Physics2D.GetRayIntersectionAll(
                    ray,
                    Mathf.Max(camera.farClipPlane, 1000f));

                foreach (RaycastHit2D hit in hits)
                {
                    if (hit.collider == collider2D)
                    {
                        hitsThisCollider = true;
                        break;
                    }
                }
            }

            if (hitsThisCollider && camera.depth >= bestDepth)
            {
                bestDepth = camera.depth;
                bestCamera = camera;
            }
        }

        return bestCamera;
    }

    private static bool PointerIsInsideMessageReplyChoice(Camera clickCamera)
    {
        if (!TryGetMousePosition(out Vector2 mousePosition))
            return false;

        Button[] buttons = Object.FindObjectsByType<Button>(
            FindObjectsInactive.Exclude,
            FindObjectsSortMode.None);

        foreach (Button button in buttons)
        {
            if (button == null ||
                !button.gameObject.activeInHierarchy ||
                button.gameObject.name != "External Reply Choice")
            {
                continue;
            }

            // The reply buttons are children of the shared background panel created
            // by ExternalMessageReplyBar. Test that whole panel instead of only the
            // individual button rectangles so clicks in the gaps cannot zoom out.
            RectTransform replyPanel = button.transform.parent as RectTransform;
            if (replyPanel == null ||
                !replyPanel.gameObject.activeInHierarchy ||
                replyPanel.gameObject.name != "External Message Replies")
            {
                continue;
            }

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    replyPanel,
                    mousePosition,
                    clickCamera,
                    out Vector2 localPoint) &&
                replyPanel.rect.Contains(localPoint))
            {
                return true;
            }
        }

        return false;
    }
}
