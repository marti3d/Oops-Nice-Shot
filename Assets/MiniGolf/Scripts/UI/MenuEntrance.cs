using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class MenuEntrance : MonoBehaviour
{
    private static readonly List<MenuEntrance> Active = new();

    [MiniGolfFoldout("Entrance")]
    [Tooltip("Optional card or panel that pops in first (Pause Card, Options Card...).")]
    [SerializeField] private RectTransform card;
    [Tooltip("Pop the buttons in one after another. Off = they are already in place when the card opens.")]
    [SerializeField] private bool popButtons = true;
    [Tooltip("Buttons popped in one after another. Empty = every MenuButton below this object, top to bottom.")]
    [SerializeField] private MenuButton[] buttons;
    [Tooltip("Seconds before the first button appears (unscaled).")]
    [SerializeField] private float startDelay = .08f;
    [Tooltip("Seconds between two buttons.")]
    [SerializeField] private float stagger = .07f;

    [MiniGolfFoldout("Slide")]
    [Tooltip("This screen slides in and out between menu scenes (SceneChange with a Slide transition).")]
    [SerializeField] private bool slides;
    [Tooltip("Content moved by the slide. Empty = this object.")]
    [SerializeField] private RectTransform slideContent;
    [Tooltip("Slide distance as a fraction of the canvas width.")]
    [SerializeField] private float slideDistance = .55f;

    private readonly UISpring cardScale = new(1f);
    private readonly UISpring slideSpring = new();
    private CanvasGroup slideGroup;
    private Vector3 cardRestScale = Vector3.one;
    private bool cardCaptured;
    private float appliedSlide;
    private float slideOutFrom, slideOutTo, slideOutTime, slideOutElapsed = -1f;
    private bool animating;

    public static void SlideAllOut(int direction, float duration)
    {
        foreach (MenuEntrance entrance in Active)
            if (entrance.slides)
                entrance.SlideOut(direction, duration);
    }

    private RectTransform Content => slideContent ? slideContent : (RectTransform)transform;

    private void OnEnable()
    {
        Active.Add(this);
        Play();
    }

    private void OnDisable()
    {
        Active.Remove(this);
        slideSpring.Reset(0f);
        slideOutElapsed = -1f;
        ApplySlide(1f);
        if (card && cardCaptured)
            card.localScale = cardRestScale;
        cardScale.Reset(1f);
        animating = false;
    }

    private void Play()
    {
        int direction = slides ? ScreenTransition.TakeIncomingSlide() : 0;
        if (direction != 0)
        {
            slideSpring.Reset(direction * Width() * slideDistance);
            ApplySlide(0f);
        }

        if (card)
        {
            if (!cardCaptured)
            {
                cardRestScale = card.localScale;
                cardCaptured = true;
            }
            cardScale.Reset(.9f);
        }

        animating = true;
        if (!popButtons)
            return;
        float delay = startDelay + (direction != 0 ? .12f : 0f) + (card ? .08f : 0f);
        MenuButton[] list = buttons != null && buttons.Length > 0 ? buttons : CollectButtons();
        for (int i = 0; i < list.Length; i++)
            if (list[i])
                list[i].PlayEntrance(delay + i * stagger);
        animating = true;
    }

    private MenuButton[] CollectButtons()
    {
        MenuButton[] found = GetComponentsInChildren<MenuButton>();
        System.Array.Sort(found, (a, b) =>
        {
            Vector3 pa = a.transform.position, pb = b.transform.position;
            return Mathf.Abs(pa.y - pb.y) > 1f ? pb.y.CompareTo(pa.y) : pa.x.CompareTo(pb.x);
        });
        return found;
    }

    private void SlideOut(int direction, float duration)
    {
        slideOutFrom = slideSpring.Value;
        slideOutTo = direction * Width() * slideDistance;
        slideOutTime = Mathf.Max(.01f, duration);
        slideOutElapsed = 0f;
        animating = true;
    }

    private void Update()
    {
        if (!animating)
            return;
        float dt = UISpring.DeltaTime;
        bool done = true;

        if (slideOutElapsed >= 0f)
        {
            slideOutElapsed += dt;
            float t = Mathf.Clamp01(slideOutElapsed / slideOutTime);
            slideSpring.Reset(Mathf.LerpUnclamped(slideOutFrom, slideOutTo, t * t));
            ApplySlide(1f - t);
            done = false;
        }
        else
        {
            slideSpring.Step(0f, dt, 1.6f, .78f);
            float distance = Mathf.Max(1f, Width() * slideDistance);
            ApplySlide(1f - Mathf.Clamp01(Mathf.Abs(slideSpring.Value) / distance));
            done &= slideSpring.IsSettled(0f, .1f);
        }

        if (card && cardCaptured)
        {
            cardScale.Step(1f, dt, 4.5f, .62f);
            card.localScale = cardRestScale * cardScale.Value;
            done &= cardScale.IsSettled(1f);
        }

        if (done)
        {
            slideSpring.Reset(0f);
            ApplySlide(1f);
            animating = false;
        }
    }

    private void ApplySlide(float alpha)
    {
        RectTransform content = Content;
        content.anchoredPosition += Vector2.right * (slideSpring.Value - appliedSlide);
        appliedSlide = slideSpring.Value;
        if (!slides)
            return;
        if (!slideGroup && !content.TryGetComponent(out slideGroup))
            slideGroup = content.gameObject.AddComponent<CanvasGroup>();
        slideGroup.alpha = alpha;
    }

    private float Width()
    {
        var canvas = GetComponentInParent<Canvas>();
        return canvas ? ((RectTransform)canvas.rootCanvas.transform).rect.width : 1920f;
    }
}
