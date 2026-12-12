using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class MenuButton : Button
{
    private static readonly Color HoverTint = new(.86f, .94f, 1f);
    private static readonly Color PressedTint = new(.75f, .87f, .98f);
    private const float EntranceScale = .85f;
    private const float EntranceDrop = 10f;
    private const float PressSquash = .022f;

    [Tooltip("White face inside the rim, tinted by state. Its outline grows while hovered.")]
    [UnityEngine.Serialization.FormerlySerializedAs("paperFace")]
    [SerializeField] private Graphic face;

    [MiniGolfFoldout("Motion")]
    [Tooltip("Springy scale, squash and shadow motion on hover and press (unscaled time).")]
    [SerializeField] private bool animate = true;
    [Tooltip("Scale while hovered, from the centre of the button.")]
    [SerializeField] private float hoverScale = 1.04f;
    [Tooltip("Pixels the button sinks while pressed, so it lands on its shadow.")]
    [SerializeField] private float pressDepth = 2f;
    [Tooltip("Extra outline per side while hovered, in pixels: the face shrinks inside the rim.")]
    [SerializeField] private float hoverOutline = 1.5f;
    [Tooltip("Optional graphic that zooms in while hovered, such as a level preview.")]
    [SerializeField] private RectTransform hoverZoomTarget;
    [Tooltip("Scale of Hover Zoom Target while hovered.")]
    [SerializeField] private float hoverZoom = 1.08f;
    [Tooltip("Pixels Hover Zoom Target rises while hovered.")]
    [SerializeField] private float hoverTargetLift;
    [Tooltip("Degrees Hover Zoom Target turns while hovered.")]
    [SerializeField] private float hoverTargetTilt;

    private readonly UISpring lift = new();
    private readonly UISpring scale = new(1f);
    private readonly UISpring squash = new();
    private readonly UISpring shadowSpring = new(1f);
    private readonly UISpring outline = new();
    private readonly UISpring zoom = new(1f);

    private bool pointerInside;
    private bool firm;
    private bool blockedFeedback;
    private Color blockedColor;

    private bool captured;
    private bool moving;
    private Vector2 appliedOffset;
    private float entranceDelay = -1f;
    private Vector3 restScale = Vector3.one;
    private Vector3 restZoomScale = Vector3.one;
    private Vector2 restZoomPosition;
    private Quaternion restZoomRotation = Quaternion.identity;
    private Vector2 restFaceSize;
    private Vector2 restShadow;
    private Shadow shadow;

    public void SetBlockedFeedback(bool blocked, Color tint)
    {
        if (blockedFeedback == blocked && blockedColor == tint)
            return;

        blockedFeedback = blocked;
        blockedColor = tint;
        DoStateTransition(currentSelectionState, true);
    }

    public void PlayEntrance(float delay)
    {
        if (!Application.isPlaying || !animate)
            return;
        Capture();
        entranceDelay = Mathf.Max(0f, delay);
        scale.Reset(EntranceScale);
        lift.Reset(-EntranceDrop);
        firm = true;
        moving = true;
        Apply();
    }

    protected override void Awake()
    {
        if (targetGraphic)
            targetGraphic.color = Color.white;
        base.Awake();
    }

    public override void OnPointerEnter(PointerEventData eventData)
    {
        pointerInside = true;
        if (entranceDelay <= 0f && !IsPressed())
            firm = false;
        moving = true;
        base.OnPointerEnter(eventData);
    }

    public override void OnPointerExit(PointerEventData eventData)
    {
        pointerInside = false;
        moving = true;
        base.OnPointerExit(eventData);
    }

    public override void OnPointerDown(PointerEventData eventData)
    {
        firm = true;
        moving = true;
        base.OnPointerDown(eventData);
    }

    public override void OnPointerUp(PointerEventData eventData)
    {
        moving = true;
        base.OnPointerUp(eventData);
    }

    protected override void OnDisable()
    {
        pointerInside = false;
        if (captured)
        {
            entranceDelay = -1f;
            lift.Reset(0f);
            scale.Reset(1f);
            squash.Reset(0f);
            shadowSpring.Reset(1f);
            outline.Reset(0f);
            zoom.Reset(1f);
            Apply();
            moving = false;
        }
        base.OnDisable();
    }

    private void Update()
    {
        if (!Application.isPlaying || !animate || !moving)
            return;
        Capture();

        float dt = UISpring.DeltaTime;
        if (entranceDelay > 0f)
        {
            entranceDelay -= dt;
            Apply();
            return;
        }

        bool pressed = IsPressed();
        bool hover = pointerInside && IsInteractable();
        float liftTarget = pressed ? -pressDepth : 0f;
        float scaleTarget = pressed ? .97f : hover ? hoverScale : 1f;
        float squashTarget = pressed ? PressSquash : 0f;
        float shadowTarget = pressed ? .2f : 1f;
        float outlineTarget = hover || pressed ? 1f : 0f;
        float zoomTarget = hover || pressed ? hoverZoom : 1f;

        lift.Step(liftTarget, dt, 4.5f, firm ? .62f : .42f);
        scale.Step(scaleTarget, dt, 5f, firm ? .62f : .38f);
        squash.Step(squashTarget, dt, 6f, .65f);
        shadowSpring.Step(shadowTarget, dt, 6f, .6f);
        outline.Step(outlineTarget, dt, 8f, .8f);
        zoom.Step(zoomTarget, dt, 4f, .55f);
        Apply();

        if (lift.IsSettled(liftTarget, .01f) && scale.IsSettled(scaleTarget) && squash.IsSettled(squashTarget) &&
            shadowSpring.IsSettled(shadowTarget) && outline.IsSettled(outlineTarget) && zoom.IsSettled(zoomTarget))
        {
            moving = false;
            firm = false;
        }
    }

    private void Capture()
    {
        if (captured)
            return;
        captured = true;
        restScale = transform.localScale;
        if (face)
            restFaceSize = face.rectTransform.sizeDelta;
        if (hoverZoomTarget)
        {
            restZoomScale = hoverZoomTarget.localScale;
            restZoomPosition = hoverZoomTarget.anchoredPosition;
            restZoomRotation = hoverZoomTarget.localRotation;
        }
        shadow = GetComponent<Shadow>();
        if (shadow)
            restShadow = shadow.effectDistance;
    }

    private void Apply()
    {
        var rect = (RectTransform)transform;
        float s = entranceDelay > 0f ? 0f : Mathf.Max(0f, scale.Value);
        var factor = new Vector2(s * (1f + squash.Value), s * (1f - squash.Value));
        rect.localScale = Vector3.Scale(restScale, new Vector3(factor.x, factor.y, 1f));

        Vector2 toCentre = Vector2.Scale(Vector2.one * .5f - rect.pivot, rect.rect.size);
        Vector2 offset = Vector2.Scale(toCentre, Vector2.Scale(restScale, Vector2.one - factor)) +
                         Vector2.up * lift.Value;
        if (offset != appliedOffset)
        {
            rect.anchoredPosition += offset - appliedOffset;
            appliedOffset = offset;
        }

        if (shadow)
            shadow.effectDistance = restShadow * Mathf.Max(0f, shadowSpring.Value);
        if (face)
            face.rectTransform.sizeDelta = restFaceSize - Vector2.one * (2f * hoverOutline * outline.Value);
        if (hoverZoomTarget)
        {
            hoverZoomTarget.localScale = restZoomScale * zoom.Value;
            float amount = Mathf.Approximately(hoverZoom, 1f) ? 0f : (zoom.Value - 1f) / (hoverZoom - 1f);
            hoverZoomTarget.anchoredPosition = restZoomPosition + Vector2.up * (hoverTargetLift * amount);
            hoverZoomTarget.localRotation = restZoomRotation * Quaternion.Euler(0f, 0f, hoverTargetTilt * amount);
        }
    }

    protected override void DoStateTransition(SelectionState state, bool instant)
    {
        if (state == SelectionState.Selected)
            state = pointerInside ? SelectionState.Highlighted : SelectionState.Normal;

        base.DoStateTransition(state, instant);
        if (!gameObject.activeInHierarchy)
            return;
        if (blockedFeedback && targetGraphic)
            targetGraphic.CrossFadeColor(blockedColor, 0f, true, true);
        else if (face && targetGraphic && state is SelectionState.Highlighted or SelectionState.Pressed)
            targetGraphic.CrossFadeColor(colors.normalColor * colors.colorMultiplier, 0f, true, true);
        if (!face)
            return;

        Color tint = state switch
        {
            SelectionState.Highlighted => HoverTint,
            SelectionState.Pressed => PressedTint,
            SelectionState.Disabled => new Color(.78f, .78f, .76f),
            _ => Color.white
        };
        if (blockedFeedback)
            tint = Color.Lerp(tint, blockedColor, .18f);
        face.CrossFadeColor(tint, instant ? 0f : colors.fadeDuration, true, true);
    }
}
