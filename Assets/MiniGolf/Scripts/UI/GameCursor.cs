using UnityEngine;
using UnityEngine.InputSystem;

// Replaces the system cursor in every scene. Loaded from Resources before the first scene and kept
// across scene loads. The cursor art is white, so a held mouse button tints it light blue.
// Uses the hardware cursor (no lag behind the mouse); the normal and tinted versions are built once at
// start, scaled down from the source art, since a hardware cursor cannot be tinted on the fly.
public sealed class GameCursor : MonoBehaviour
{
    private const string ResourcePath = "GameCursor";
    private static GameCursor instance;

    [Tooltip("Cursor art. White parts take the tint; black and transparent parts stay as they are.")]
    [SerializeField] private Texture2D cursorTexture;
    [Tooltip("Size of the cursor on screen, in pixels.")]
    [Range(16, 128)][SerializeField] private int size = 40;
    [Tooltip("Tip of the arrow, as a fraction of the image (0,0 = top left).")]
    [SerializeField] private Vector2 hotspot = new(.255f, .14f);
    [Tooltip("Tint while a mouse button is held (same light blue as a pressed menu button).")]
    [SerializeField] private Color pressedTint = new(.75f, .87f, .98f);
    [Tooltip("Also tint while the right or middle button is held (orbiting and panning the camera).")]
    [SerializeField] private bool tintOnAnyButton;

    private Texture2D normal, pressed;
    private bool showingPressed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void CreateInstance()
    {
        if (instance)
            return;
        var prefab = Resources.Load<GameCursor>(ResourcePath);
        if (!prefab)
        {
            Debug.LogError($"Game Cursor: prefab Resources/{ResourcePath} not found. Using the system cursor.");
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

        instance = this;
        DontDestroyOnLoad(gameObject);
        if (!cursorTexture)
        {
            Debug.LogError("Game Cursor needs a cursor texture.", this);
            enabled = false;
            return;
        }

        normal = Build(Color.white);
        pressed = Build(pressedTint);
        Apply(false);
    }

    private void Update()
    {
        Mouse mouse = Mouse.current;
        bool held = mouse != null && (mouse.leftButton.isPressed ||
            tintOnAnyButton && (mouse.rightButton.isPressed || mouse.middleButton.isPressed));
        if (held != showingPressed)
            Apply(held);
    }

    // Unity can drop a custom hardware cursor when the window loses focus; set it again on return.
    private void OnApplicationFocus(bool focus)
    {
        if (focus && normal)
            Apply(showingPressed);
    }

    private void OnDestroy()
    {
        if (instance != this)
            return;
        instance = null;
        Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
        if (normal)
            Destroy(normal);
        if (pressed)
            Destroy(pressed);
    }

    private void Apply(bool isPressed)
    {
        showingPressed = isPressed;
        Cursor.SetCursor(isPressed ? pressed : normal, new Vector2(hotspot.x * size, hotspot.y * size),
            CursorMode.Auto);
    }

    // Scales the art down on the GPU (the mipmaps keep it smooth) and reads it back, multiplied by the tint.
    // This way the source texture needs neither Read/Write nor the Cursor import type.
    private Texture2D Build(Color tint)
    {
        RenderTexture previous = RenderTexture.active;
        RenderTexture target = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32,
            RenderTextureReadWrite.sRGB);
        Graphics.Blit(cursorTexture, target);
        RenderTexture.active = target;

        var result = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Game Cursor" };
        result.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(target);

        Color32[] pixels = result.GetPixels32();
        Color32 tint32 = tint;
        for (int i = 0; i < pixels.Length; i++)
        {
            Color32 p = pixels[i];
            pixels[i] = new Color32((byte)(p.r * tint32.r / 255), (byte)(p.g * tint32.g / 255),
                (byte)(p.b * tint32.b / 255), p.a);
        }
        result.SetPixels32(pixels);
        result.Apply(false);
        return result;
    }
}
