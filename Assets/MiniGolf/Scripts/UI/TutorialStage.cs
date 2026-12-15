using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Runs one stage of the tutorial (Ramp, Spring, Fan): the three scenes share the same island.
// - Intro Pages open when the tutorial is entered from another scene (not when the stage is reset).
// - The first time the stage's object is picked up its Info Pages open. Resetting the stage shows them again.
// - Sinking the ball, or pressing Skip, goes straight to Next Scene with the hole transition (no victory screen).
public sealed class TutorialStage : MonoBehaviour
{
    [MiniGolfFoldout("Scene References")]
    [SerializeField] private TutorialPanel tutorialPanel;
    [SerializeField] private ObjectGizmoController gizmoController;
    [SerializeField] private GolfHoleVictory victory;
    [Tooltip("The hole transition closes on this point (the cup). Screen centre when empty.")]
    [SerializeField] private Transform transitionFocus;
    [Tooltip("Optional. Button under Shoot that skips to the next stage. Its click is wired in code.")]
    [SerializeField] private Button skipButton;

    [MiniGolfFoldout("Pages")]
    [Tooltip("Shown when the tutorial starts. Leave empty on the later stages.")]
    [SerializeField] private TutorialSequence introPages;
    [Tooltip("The object this stage teaches (its Rigidbody).")]
    [SerializeField] private Rigidbody infoObject;
    [Tooltip("Shown the first time Info Object is picked up.")]
    [SerializeField] private TutorialSequence infoPages;

    [MiniGolfFoldout("Flow")]
    [Tooltip("Scene loaded when the ball goes in or Skip is pressed. Must be enabled in the Build Profile's Scene List.")]
    [SerializeField] private string nextScene;
    [Tooltip("Real-time seconds between the ball dropping in and the transition, so the drop is seen and heard.")]
    [SerializeField, Min(0f)] private float nextDelay = .6f;
    [Tooltip("Longest wait for the picked object to finish rising before its info opens.")]
    [SerializeField, Min(0f)] private float maxLiftWait = 1f;

    private static string currentScene;
    private static string previousScene;

    private bool infoShown;
    private bool leaving;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void TrackScenes()
    {
        currentScene = previousScene = null;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single)
            return;
        previousScene = currentScene;
        currentScene = scene.name;
    }

    private void OnEnable()
    {
        if (gizmoController)
            gizmoController.ObjectPicked += OnObjectPicked;
        if (victory)
            victory.Won += OnWon;
        if (skipButton)
            skipButton.onClick.AddListener(Skip);
    }

    private void OnDisable()
    {
        if (gizmoController)
            gizmoController.ObjectPicked -= OnObjectPicked;
        if (victory)
            victory.Won -= OnWon;
        if (skipButton)
            skipButton.onClick.RemoveListener(Skip);
    }

    // sceneLoaded runs after Awake/OnEnable and before Start, so the previous scene is known here.
    private void Start()
    {
        bool resetOfThisStage = previousScene == gameObject.scene.name;
        if (introPages && tutorialPanel && !resetOfThisStage)
            tutorialPanel.Open(introPages);
    }

    private void OnObjectPicked(Rigidbody body)
    {
        if (infoShown || leaving || !infoPages || !tutorialPanel || body != infoObject)
            return;

        infoShown = true;
        StartCoroutine(OpenInfoAfterLift());
    }

    // Opening the panel pauses the gizmo, which would freeze the copy mid-rise, so wait for it to settle.
    private IEnumerator OpenInfoAfterLift()
    {
        float until = Time.unscaledTime + maxLiftWait;
        while (gizmoController && gizmoController.IsLifting && Time.unscaledTime < until)
            yield return null;
        if (!leaving)
            tutorialPanel.Open(infoPages);
    }

    private void OnWon() => StartCoroutine(LeaveAfter(nextDelay));

    public void Skip()
    {
        if (tutorialPanel && tutorialPanel.IsOpen)
            return;
        StartCoroutine(LeaveAfter(0f));
    }

    private IEnumerator LeaveAfter(float delay)
    {
        if (leaving)
            yield break;
        leaving = true;
        if (skipButton)
            skipButton.interactable = false;

        if (delay > 0f)
            yield return new WaitForSecondsRealtime(delay);

        string destination = nextScene?.Trim();
        if (string.IsNullOrEmpty(destination) || !Application.CanStreamedLevelBeLoaded(destination))
        {
            Debug.LogError($"Tutorial stage: next scene '{destination}' is unavailable. Add and enable it in the " +
                           "active Build Profile's Scene List.", this);
            yield break;
        }

        ScreenTransition screen = ScreenTransition.Instance;
        if (screen && screen.Load(destination, SceneTransitionStyle.Hole, FocusPoint()))
            yield break;
        SceneManager.LoadSceneAsync(destination, LoadSceneMode.Single);
    }

    private Vector2 FocusPoint()
    {
        var center = new Vector2(Screen.width * .5f, Screen.height * .5f);
        Camera view = gizmoController ? gizmoController.ViewCamera : Camera.main;
        if (!transitionFocus || !view)
            return center;
        Vector3 point = view.WorldToScreenPoint(transitionFocus.position);
        return point.z > 0f ? (Vector2)point : center;
    }
}
