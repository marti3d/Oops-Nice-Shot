using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class ScreenTransition : MonoBehaviour
{
    private const string ResourcePath = "ScreenTransition";

    private static readonly int CenterId = Shader.PropertyToID("_Center");
    private static readonly int RadiusId = Shader.PropertyToID("_Radius");
    private static readonly int AspectId = Shader.PropertyToID("_Aspect");
    private static readonly int RimWidthId = Shader.PropertyToID("_RimWidth");

    [MiniGolfFoldout("Hole")]
    [Tooltip("Full-screen RawImage with a HoleTransition material, on this object's own overlay Canvas.")]
    [SerializeField] private RawImage hole;
    [Tooltip("Seconds for the hole to close on the clicked button (unscaled).")]
    [SerializeField] private float closeTime = .55f;
    [Tooltip("Seconds the screen stays closed once the next scene is loaded.")]
    [SerializeField] private float holdTime = .1f;
    [Tooltip("Seconds for the hole to open on the new scene.")]
    [SerializeField] private float openTime = .6f;

    [MiniGolfFoldout("Slide")]
    [Tooltip("Seconds for the old menu content to slide away before the next menu scene loads.")]
    [SerializeField] private float slideOutTime = .28f;

    private static ScreenTransition instance;
    private static int incomingSlide;

    private Material material;
    private bool busy;

    public static ScreenTransition Instance => instance;

    public static bool IsBusy => instance && instance.busy;

    public static int TakeIncomingSlide()
    {
        int direction = incomingSlide;
        incomingSlide = 0;
        return direction;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        incomingSlide = 0;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void CreateInstance()
    {
        if (instance)
            return;
        var prefab = Resources.Load<ScreenTransition>(ResourcePath);
        if (!prefab)
        {
            Debug.LogError($"Screen Transition: prefab Resources/{ResourcePath} not found. Scenes change without transitions.");
            return;
        }
        Instantiate(prefab).name = prefab.name;
    }

    private void Awake()
    {
        if (instance && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        if (!hole || !hole.material)
        {
            Debug.LogError("Screen Transition: assign the Hole RawImage and its HoleTransition material.", this);
            enabled = false;
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
        material = new Material(hole.material);
        hole.material = material;
        hole.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (material)
            Destroy(material);
        if (instance == this)
            instance = null;
    }

    public bool Load(string sceneName, SceneTransitionStyle style, Vector2 screenPoint)
    {
        if (busy || !isActiveAndEnabled)
            return false;
        StartCoroutine(Run(sceneName, style, screenPoint));
        return true;
    }

    private IEnumerator Run(string sceneName, SceneTransitionStyle style, Vector2 screenPoint)
    {
        busy = true;
        hole.gameObject.SetActive(true);
        Vector2 center = new(screenPoint.x / Screen.width, screenPoint.y / Screen.height);
        SetHole(center, CoverRadius(center));

        if (style == SceneTransitionStyle.Hole)
        {
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / Mathf.Max(.01f, closeTime))
            {
                SetHole(center, CoverRadius(center) * (1f - EaseInBack(t)));
                yield return null;
            }
            SetHole(center, -1f);
        }
        else if (style is SceneTransitionStyle.SlideForward or SceneTransitionStyle.SlideBack)
        {
            int direction = style == SceneTransitionStyle.SlideForward ? 1 : -1;
            MenuEntrance.SlideAllOut(-direction, slideOutTime);
            MenuBackdrop.Pan(direction);
            for (float t = 0f; t < slideOutTime; t += Time.unscaledDeltaTime)
                yield return null;
            incomingSlide = direction;
        }

        AsyncOperation load = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
        while (load != null && !load.isDone)
            yield return null;
        yield return null;

        if (style == SceneTransitionStyle.Hole)
        {
            for (float t = 0f; t < holdTime; t += Time.unscaledDeltaTime)
                yield return null;
            var middle = new Vector2(.5f, .5f);
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / Mathf.Max(.01f, openTime))
            {
                SetHole(middle, CoverRadius(middle) * EaseOutCubic(t));
                yield return null;
            }
        }

        hole.gameObject.SetActive(false);
        busy = false;
    }

    private void SetHole(Vector2 center, float radius)
    {
        float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 1f;
        material.SetVector(CenterId, center);
        material.SetFloat(AspectId, aspect);
        material.SetFloat(RadiusId, radius);
        material.SetFloat(RimWidthId, radius < 0f ? 0f : .014f);
    }

    private static float CoverRadius(Vector2 center)
    {
        float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 1f;
        float dx = Mathf.Max(center.x, 1f - center.x) * aspect;
        float dy = Mathf.Max(center.y, 1f - center.y);
        return Mathf.Sqrt(dx * dx + dy * dy) + .05f;
    }

    private static float EaseInBack(float t)
    {
        t = Mathf.Clamp01(t);
        const float c1 = 1.70158f, c3 = c1 + 1f;
        return c3 * t * t * t - c1 * t * t;
    }

    private static float EaseOutCubic(float t)
    {
        t = 1f - Mathf.Clamp01(t);
        return 1f - t * t * t;
    }
}
