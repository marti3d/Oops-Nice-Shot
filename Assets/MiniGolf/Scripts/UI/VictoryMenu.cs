using System.Collections;
using UnityEngine;

public sealed class VictoryMenu : MonoBehaviour
{
    [SerializeField] private GolfHoleVictory victory;
    [SerializeField] private GameObject victoryPanel;
    [SerializeField] private CameraController cameraController;
    [SerializeField] private PauseMenu pauseMenu;
    [Tooltip("Real-time seconds between the win and the panel appearing. Keep it equal to LevelAudio's " +
             "Victory Delay so the panel appears with the victory jingle. Shot and gizmo input lock at once.")]
    [SerializeField, Min(0f)] private float showDelay = 1f;

    private bool showing;
    private bool cameraInputBeforeVictory;
    private Coroutine pendingShow;

    private void OnEnable()
    {
        victory.Won += OnWon;
        if (victory.HasWon)
            Show();
    }

    private void OnWon()
    {
        if (showDelay <= 0f)
            Show();
        else if (pendingShow == null)
            pendingShow = StartCoroutine(ShowAfterDelay());
    }

    private IEnumerator ShowAfterDelay()
    {
        yield return new WaitForSecondsRealtime(showDelay);
        pendingShow = null;
        Show();
    }

    private void Show()
    {
        if (showing)
            return;

        pauseMenu.ContinueGame();
        cameraInputBeforeVictory = cameraController.InputEnabled;
        cameraController.InputEnabled = false;
        showing = true;
        victoryPanel.SetActive(true);
    }

    private void OnDisable()
    {
        victory.Won -= OnWon;
        if (pendingShow != null)
        {
            StopCoroutine(pendingShow);
            pendingShow = null;
        }
        if (!showing)
            return;

        showing = false;
        if (cameraController)
            cameraController.InputEnabled = cameraInputBeforeVictory;
        if (victoryPanel)
            victoryPanel.SetActive(false);
    }
}
