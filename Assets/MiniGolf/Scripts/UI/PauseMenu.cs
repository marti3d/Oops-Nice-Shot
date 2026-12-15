using UnityEngine;
using UnityEngine.InputSystem;

public sealed class PauseMenu : MonoBehaviour
{
    [Tooltip("Full-screen panel containing Go to Menu and Continue. Keep this component outside the panel.")]
    [SerializeField] private GameObject pausePanel;

    [Tooltip("Optional camera controller. Camera input is suspended while the panel is open.")]
    [SerializeField] private CameraController cameraController;

    [Tooltip("The scene's Object Gizmo Controller, on Main Camera.")]
    [SerializeField] private ObjectGizmoController gizmoController;
    [SerializeField] private GolfHoleVictory victory;

    [Tooltip("Optional. The scene's Options menu. While it is open, Escape closes it first and the pause panel stays.")]
    [SerializeField] private OptionsMenu optionsMenu;

    [Tooltip("Optional. The scene's Tutorial panel. While it is open the pause menu cannot be opened.")]
    [SerializeField] private TutorialPanel tutorialPanel;

    private bool paused;
    private float previousTimeScale;

    private void Awake()
    {
        if (pausePanel)
            pausePanel.SetActive(false);
    }

    private void Update()
    {
        if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame)
            return;

        if (optionsMenu && (optionsMenu.IsOpen || optionsMenu.ClosedByEscapeThisFrame))
            return;

        // A scene is loading: don't open or resume the pause menu mid-transition.
        if (ScreenTransition.IsBusy)
            return;

        if (paused)
            ContinueGame();
        else
            Open();
    }

    public void Open()
    {
        if (!isActiveAndEnabled || paused || !pausePanel || (victory && victory.HasWon) ||
            (tutorialPanel && tutorialPanel.IsOpen))
            return;

        previousTimeScale = Time.timeScale;
        if (cameraController)
            cameraController.SetPauseInputBlocked(true);
        if (gizmoController)
            gizmoController.SetPaused(true);

        paused = true;
        Time.timeScale = 0f;
        pausePanel.SetActive(true);
        RestoreIfPanelHidden();
    }

    public void ContinueGame()
    {
        if (!paused)
            return;

        RestoreGameplay();
        if (pausePanel)
            pausePanel.SetActive(false);
    }

    private void LateUpdate() => RestoreIfPanelHidden();

    private void RestoreIfPanelHidden()
    {
        if (!paused || (pausePanel && pausePanel.activeInHierarchy))
            return;

        string reason = !pausePanel ? "the panel reference is missing"
            : pausePanel.activeSelf ? "a parent of the panel is inactive"
            : "the panel was deactivated";
        Debug.LogWarning($"Pause Menu resumed gameplay because {reason}.", pausePanel ? pausePanel : gameObject);
        ContinueGame();
    }

    private void OnDisable() => ContinueGame();

    private void RestoreGameplay()
    {
        paused = false;
        Time.timeScale = previousTimeScale;
        if (gizmoController)
            gizmoController.SetPaused(false);
        if (cameraController)
            cameraController.SetPauseInputBlocked(false);
    }
}
