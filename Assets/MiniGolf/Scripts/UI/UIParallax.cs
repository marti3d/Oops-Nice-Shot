using UnityEngine;
using UnityEngine.InputSystem;

public sealed class UIParallax : MonoBehaviour
{
    [Tooltip("Vertical offset in canvas pixels when the cursor is at the top or bottom screen edge.")]
    [SerializeField] private float strength = 12f;
    [Tooltip("How quickly the layer follows the cursor.")]
    [SerializeField] private float followSpeed = 3f;

    private readonly UISpring pan = new();
    private RectTransform rect;
    private Vector2 rest;
    private float follow;

    public void Pan(int direction) => pan.Velocity -= direction * strength * 14f;

    private void Awake()
    {
        rect = (RectTransform)transform;
        rest = rect.anchoredPosition;
    }

    private void Update()
    {
        float dt = UISpring.DeltaTime;
        float target = 0f;
        if (Mouse.current != null && Screen.height > 0)
        {
            float mouseY = Mouse.current.position.ReadValue().y;
            target = (Mathf.Clamp01(mouseY / Screen.height) * 2f - 1f) * -strength;
        }
        follow = Mathf.Lerp(follow, target, 1f - Mathf.Exp(-followSpeed * dt));
        pan.Step(0f, dt, .9f, .7f);
        rect.anchoredPosition = rest + new Vector2(pan.Value, follow);
    }
}
