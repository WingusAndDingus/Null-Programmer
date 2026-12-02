using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Fits dynamically-created Day 2/Day 3 exercise interfaces inside the physical
/// central monitor on DesktopUI, using BottomLeft (1) and TopRight (1).
///
/// Scales the authored UI uniformly (so fonts, cells and hit targets retain
/// their proportions), then expands the design rectangle to match the physical
/// monitor aspect ratio. Anchored panels can use the additional horizontal or
/// vertical space without introducing letterboxing.
///
/// This component is created automatically by the two exercise windows. No scene
/// or Inspector changes are necessary.
/// </summary>
[DisallowMultipleComponent]
public sealed class MonitorExerciseViewport : MonoBehaviour
{
    private const string CenterScene = "DesktopUI";
    private const float EdgePaddingPixels = 0f;

    private RectTransform canvasRect;
    private RectTransform viewportRect;
    private RectTransform designRect;
    private Vector2 referenceSize;
    // Both exercise windows now use zero external viewport padding.
    private float edgePaddingPixels = EdgePaddingPixels;
    private Transform bottomLeft;
    private Transform topRight;
    private bool warnedAboutMissingMarkers;
    private bool warnedAboutCamera;

    /// <summary>
    /// Creates a masked viewport underneath a screen-space overlay Canvas and a
    /// reference-sized design canvas for the caller to build its existing UI in.
    /// </summary>
    public static RectTransform Install(GameObject canvasObject, Vector2 designResolution, float edgePaddingPixels = EdgePaddingPixels)
    {
        var viewportObject = new GameObject(
            "Central Monitor Bounds", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        viewportObject.transform.SetParent(canvasObject.transform, false);

        RectTransform viewport = (RectTransform)viewportObject.transform;
        viewport.anchorMin = viewport.anchorMax = new Vector2(.5f, .5f);
        viewport.pivot = new Vector2(.5f, .5f);
        viewport.anchoredPosition = Vector2.zero;
        viewport.sizeDelta = designResolution;

        Image background = viewportObject.GetComponent<Image>();
        // Darken only the physical central monitor, never the entire desktop/desk.
        background.color = new Color(.016f, .032f, .048f, .96f);
        background.raycastTarget = true;

        var designObject = new GameObject("Reference-sized exercise UI", typeof(RectTransform));
        designObject.transform.SetParent(viewport, false);
        RectTransform design = (RectTransform)designObject.transform;
        design.anchorMin = design.anchorMax = new Vector2(.5f, .5f);
        design.pivot = new Vector2(.5f, .5f);
        design.anchoredPosition = Vector2.zero;
        design.sizeDelta = designResolution;
        design.localScale = Vector3.one;

        var fitter = canvasObject.AddComponent<MonitorExerciseViewport>();
        fitter.canvasRect = canvasObject.GetComponent<RectTransform>();
        fitter.viewportRect = viewport;
        fitter.designRect = design;
        fitter.referenceSize = designResolution;
        fitter.edgePaddingPixels = Mathf.Max(0f, edgePaddingPixels);
        fitter.UpdateBounds();
        return design;
    }

    private void OnEnable() { UpdateBounds(); }

    // The scene camera can zoom during gameplay and the Game view resolution can
    // change. Projection is cheap; keep the viewport aligned with the 3D markers.
    private void LateUpdate() { UpdateBounds(); }

    private void UpdateBounds()
    {
        if (canvasRect == null || viewportRect == null || designRect == null)
            return;

        Vector2 a, b;
        if (TryGetScreenCorners(out a, out b))
        {
            // Clamp visible UI to the display if the camera is zoomed in farther
            // than the physical monitor. The marker projection still decides edges.
            a.x = Mathf.Clamp(a.x, 0f, Screen.width);
            a.y = Mathf.Clamp(a.y, 0f, Screen.height);
            b.x = Mathf.Clamp(b.x, 0f, Screen.width);
            b.y = Mathf.Clamp(b.y, 0f, Screen.height);
        }
        else
        {
            // Preview/test scenes sometimes do not contain DesktopUI markers.
            // Keep those standalone tools working with the old fullscreen layout.
            a = Vector2.zero;
            b = new Vector2(Screen.width, Screen.height);
        }

        Vector2 localA, localB;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, a, null, out localA) ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, b, null, out localB))
            return;

        Vector2 minimum = Vector2.Min(localA, localB);
        Vector2 maximum = Vector2.Max(localA, localB);
        float canvasUnitsPerPixelX = canvasRect.rect.width / Mathf.Max(1, Screen.width);
        float canvasUnitsPerPixelY = canvasRect.rect.height / Mathf.Max(1, Screen.height);
        Vector2 pad = new Vector2(edgePaddingPixels * canvasUnitsPerPixelX,
                                  edgePaddingPixels * canvasUnitsPerPixelY);
        minimum += pad;
        maximum -= pad;
        Vector2 area = maximum - minimum;
        if (area.x < 1f || area.y < 1f) return;

        // Anchors are center/center, so account for the canvas root's pivot when
        // expressing the center as an anchoredPosition.
        Vector2 canvasCenter = new Vector2(
            (.5f - canvasRect.pivot.x) * canvasRect.rect.width,
            (.5f - canvasRect.pivot.y) * canvasRect.rect.height);
        viewportRect.anchoredPosition = (minimum + maximum) * .5f - canvasCenter;
        viewportRect.sizeDelta = area;

        // Fit the reference UI by its more restrictive axis; expand the other
        // design axis so the whole viewport is used (rather than centering a
        // reference-aspect rectangle inside it and leaving empty side bands).
        float scale = Mathf.Min(area.x / referenceSize.x, area.y / referenceSize.y);
        if (scale <= 0f) return;
        Vector2 responsiveSize = area / scale;
        if ((designRect.sizeDelta - responsiveSize).sqrMagnitude > .0001f)
            designRect.sizeDelta = responsiveSize;
        Vector3 targetScale = new Vector3(scale, scale, 1f);
        if ((designRect.localScale - targetScale).sqrMagnitude > .0001f)
            designRect.localScale = targetScale;
        if (designRect.anchoredPosition.sqrMagnitude > .0001f)
            designRect.anchoredPosition = Vector2.zero;
    }

    private bool TryGetScreenCorners(out Vector2 a, out Vector2 b)
    {
        a = b = Vector2.zero;
        if (bottomLeft == null || topRight == null)
            FindMarkers();
        if (bottomLeft == null || topRight == null) return false;

        Camera camera = Camera.main;
        if (camera == null)
        {
            if (!warnedAboutCamera)
            {
                Debug.LogWarning("[MonitorExerciseViewport] No MainCamera found; using fullscreen preview.", this);
                warnedAboutCamera = true;
            }
            return false;
        }

        Vector3 lower = camera.WorldToScreenPoint(bottomLeft.position);
        Vector3 upper = camera.WorldToScreenPoint(topRight.position);
        if (lower.z <= 0f || upper.z <= 0f) return false;
        a = new Vector2(lower.x, lower.y);
        b = new Vector2(upper.x, upper.y);
        return true;
    }

    // NP_CustomMonitorMarkers_ZeroPadding_V1
    // Use the NEW marker pair only, preferring children of background1_0.
    private void FindMarkers()
    {
        Scene scene = SceneManager.GetSceneByName(CenterScene);
        if (!scene.IsValid() || !scene.isLoaded) return;

        const string lowerName = "BottomLeft (1)";
        const string upperName = "TopRight (1)";

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
            {
                if (candidate.name != "background1_0") continue;
                Transform low = null, high = null;
                foreach (Transform child in candidate.GetComponentsInChildren<Transform>(true))
                {
                    if (child.name == lowerName) low = child;
                    else if (child.name == upperName) high = child;
                }
                if (low != null && high != null)
                {
                    bottomLeft = low;
                    topRight = high;
                    return;
                }
            }
        }

        // The new markers may have been placed elsewhere in DesktopUI.
        Transform sceneLow = null, sceneHigh = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
            {
                if (candidate.name == lowerName) sceneLow = candidate;
                else if (candidate.name == upperName) sceneHigh = candidate;
            }
        }
        if (sceneLow != null && sceneHigh != null)
        {
            bottomLeft = sceneLow;
            topRight = sceneHigh;
            return;
        }

        if (!warnedAboutMissingMarkers)
        {
            Debug.LogWarning(
                "[MonitorExerciseViewport] Cannot find 'BottomLeft (1)' and " +
                "'TopRight (1)' in DesktopUI. Using fullscreen preview.", this);
            warnedAboutMissingMarkers = true;
        }
    }
}
