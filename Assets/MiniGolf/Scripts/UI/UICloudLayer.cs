using UnityEngine;

[DisallowMultipleComponent]
public sealed class UICloudLayer : MonoBehaviour
{
    [Tooltip("Canvas pixels per second. Negative drifts left.")]
    [SerializeField] private float speed = 15f;
    [Tooltip("Minimum empty space between two clouds of this layer, in canvas pixels.")]
    [Min(0f)][SerializeField] private float minGap = 120f;

    private RectTransform rect;
    private RectTransform[] clouds;
    private float maxWidth;
    private float phase;

    private void Awake()
    {
        rect = (RectTransform)transform;
        clouds = new RectTransform[transform.childCount];
        for (int i = 0; i < clouds.Length; i++)
        {
            clouds[i] = (RectTransform)transform.GetChild(i);
            maxWidth = Mathf.Max(maxWidth, clouds[i].rect.width * Mathf.Abs(clouds[i].localScale.x));
        }
        phase = Random.value * 1000f;
    }

    private void Update()
    {
        if (clouds.Length == 0)
            return;
        phase += speed * Time.unscaledDeltaTime;
        float loop = Mathf.Max(rect.rect.width + 2f * maxWidth, clouds.Length * (maxWidth + minGap));
        float step = loop / clouds.Length;
        for (int i = 0; i < clouds.Length; i++)
        {
            Vector2 position = clouds[i].anchoredPosition;
            position.x = Mathf.Repeat(phase + i * step, loop) - loop * .5f;
            clouds[i].anchoredPosition = position;
        }
    }
}
