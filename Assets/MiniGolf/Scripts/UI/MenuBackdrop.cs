using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class MenuBackdrop : MonoBehaviour
{
    private static MenuBackdrop instance;

    private Scene claimedScene;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    public static void Pan(int direction)
    {
        if (!instance)
            return;
        foreach (UIParallax layer in instance.GetComponentsInChildren<UIParallax>())
            layer.Pan(direction);
    }

    private void Awake()
    {
        if (instance && instance != this)
        {
            instance.claimedScene = gameObject.scene;
            Destroy(gameObject);
            return;
        }

        if (transform.parent)
        {
            Debug.LogError("Menu Backdrop must be a scene root object to persist between menu scenes.", this);
            enabled = false;
            return;
        }

        instance = this;
        claimedScene = gameObject.scene;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        if (instance != this)
            return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        instance = null;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single)
            return;
        if (scene != claimedScene)
            Destroy(gameObject);
    }
}
