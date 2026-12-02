using UnityEngine;
using UnityEngine.SceneManagement;

public class CameraZoom : MonoBehaviour
{
    [SerializeField] private Camera mainCamera;

    [Header("Zoom")]
    [SerializeField] private float zoomedOutSize = 8f;
    [SerializeField] private float zoomedInSize = 5f;

    [Header("Camera Positions")]
    [SerializeField] private Vector2 zoomedOutPosition;
    [SerializeField] private Vector2 zoomedInPosition;

    // DesktopUI stays loaded while viewing a side monitor, so Start() does not
    // run again when the player returns. Refresh the camera on every switch.
    private void OnEnable()
    {
        SceneManager.activeSceneChanged += HandleActiveMonitorChanged;
    }

    private void OnDisable()
    {
        SceneManager.activeSceneChanged -= HandleActiveMonitorChanged;
    }

    private void HandleActiveMonitorChanged(Scene oldScene, Scene newScene)
    {
        if (gameObject.scene == newScene && SceneSwitcher.IsMonitorScene(newScene.name))
            ApplyCurrentView();
    }

    private void Start()
    {
        GameManager game = GameManager.Instance;
        if (game == null) return;

        // Day 7 can inherit the zoomed-out view from the previous desktop scene.
        if (game.CurrentDay == 7 && gameObject.scene.name == SceneSwitcher.CenterMonitorScene
            && !game.IsZoomedIn)
        {
            game.SetZoomedIn(true);
        }

        ApplyCurrentView();
    }

    public void ZoomIn()
    {
        GameManager game = GameManager.Instance;
        if (game == null) return;

        if (!game.IsZoomedIn)
            game.SetZoomedIn(true);

        // Even if the shared flag already says "in", repair a stale camera.
        SyncAllLoadedMonitorCameras();
    }

    public void ZoomOut()
    {
        GameManager game = GameManager.Instance;
        if (game == null || game.CurrentDay == 7) return;

        if (game.IsZoomedIn)
            game.SetZoomedIn(false);

        SyncAllLoadedMonitorCameras();
    }

    // GameManager stores one shared zoom state, but each monitor has its own
    // camera. Include the suppressed DesktopUI scene so its camera is ready
    // before the player returns from the left or right monitor.
    private static void SyncAllLoadedMonitorCameras()
    {
        CameraZoom[] controllers = UnityEngine.Object.FindObjectsByType<CameraZoom>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (CameraZoom controller in controllers)
        {
            if (controller == null) continue;
            Scene scene = controller.gameObject.scene;
            if (scene.IsValid() && scene.isLoaded && SceneSwitcher.IsMonitorScene(scene.name))
                controller.ApplyCurrentView();
        }
    }

    private void ApplyCurrentView()
    {
        if (mainCamera == null || GameManager.Instance == null) return;
        Vector3 currentPosition = mainCamera.transform.position;

        if (GameManager.Instance.IsZoomedIn)
        {
            mainCamera.orthographicSize = zoomedInSize;

            mainCamera.transform.position = new Vector3(
                zoomedInPosition.x,
                zoomedInPosition.y,
                currentPosition.z
            );
        }
        else
        {
            mainCamera.orthographicSize = zoomedOutSize;

            mainCamera.transform.position = new Vector3(
                zoomedOutPosition.x,
                zoomedOutPosition.y,
                currentPosition.z
            );
        }
    }
}
