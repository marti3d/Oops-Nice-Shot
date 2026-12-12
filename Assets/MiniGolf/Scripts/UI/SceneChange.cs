using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class SceneChange : MonoBehaviour
{
    [Tooltip("Enabled scene name from the Build Profiles Scene List. Use the asset path if names repeat.")]
    [SerializeField] private string sceneName;

    [Tooltip("Hole: a cup-shaped hole closes on this button and opens on the new scene. Slide Forward / Back: " +
             "menu content slides sideways over the shared sky (only between menu scenes). None: plain cut.")]
    [SerializeField] private SceneTransitionStyle transition = SceneTransitionStyle.Hole;

    private static AsyncOperation pendingLoad;

    public void LoadScene()
    {
        if ((pendingLoad != null && !pendingLoad.isDone) || ScreenTransition.IsBusy)
            return;

        string destination = sceneName?.Trim();
        if (string.IsNullOrEmpty(destination) || !Application.CanStreamedLevelBeLoaded(destination))
        {
            Debug.LogError($"Scene '{destination}' is unavailable. Add and enable it in the active Build Profile's Scene List.", this);
            return;
        }

        ScreenTransition screen = ScreenTransition.Instance;
        if (transition != SceneTransitionStyle.None && screen && screen.Load(destination, transition, ScreenPoint()))
            return;

        pendingLoad = SceneManager.LoadSceneAsync(destination, LoadSceneMode.Single);
    }

    private Vector2 ScreenPoint()
    {
        var canvas = GetComponentInParent<Canvas>();
        if (!canvas || !(transform is RectTransform))
            return new Vector2(Screen.width * .5f, Screen.height * .5f);
        Camera camera = canvas.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.rootCanvas.worldCamera;
        return RectTransformUtility.WorldToScreenPoint(camera, transform.position);
    }
}
