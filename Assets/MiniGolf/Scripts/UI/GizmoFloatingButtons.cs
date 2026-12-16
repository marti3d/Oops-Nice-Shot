using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DefaultExecutionOrder(101)]
public sealed class GizmoFloatingButtons : MonoBehaviour, ISerializationCallbackReceiver
{
    [MiniGolfFoldout("Scene References")]
    [Tooltip("Controller that supplies selection, placement validity and current tool state.")]
    [SerializeField] private ObjectGizmoController gizmoController;
    [Tooltip("Panel containing the floating placement controls. Keep this component on an active parent outside this panel.")]
    [SerializeField] private GameObject buttonPanel;

    [MiniGolfFoldout("Floating Columns")]
    [SerializeField] private RectTransform toolRow;
    [SerializeField] private RectTransform secondaryRow;
    [Tooltip("Extra screen pixels left of the object's selection-time outline for the tool column.")]
    [UnityEngine.Serialization.FormerlySerializedAs("topRowPadding")]
    [Min(0f)][SerializeField] private float leftColumnPadding = 32f;
    [Tooltip("Extra screen pixels right of the object's selection-time outline for Place and Cancel.")]
    [UnityEngine.Serialization.FormerlySerializedAs("bottomRowPadding")]
    [Min(0f)][SerializeField] private float rightColumnPadding = 32f;
    [UnityEngine.Serialization.FormerlySerializedAs("ghostPadding")]
    [HideInInspector][SerializeField] private float buttonPadding = -1f;
    [Tooltip("Minimum screen pixels from the gizmo pivot to either column. The columns also stay clear of the handles.")]
    [Min(0f)][SerializeField] private float minimumGizmoClearance = 96f;
    [Tooltip("Minimum distance from the edge of the camera viewport in screen pixels.")]
    [Min(0f)][SerializeField] private float screenMargin = 12f;

    [MiniGolfFoldout("Edge Stack")]
    [Tooltip("Gap between the two columns when stacked, in canvas units.")]
    [Min(0f)][SerializeField] private float stackedRowSpacing = 5f;
    [Tooltip("Extra screen pixels of clearance required before returning to floating columns.")]
    [Min(0f)][SerializeField] private float edgeReturnMargin = 8f;
    [Tooltip("Seconds to slide between layouts, using unscaled time.")]
    [Min(0f)][SerializeField] private float edgeTransitionDuration = .18f;
    [Tooltip("Square size of the edge arrow in canvas units.")]
    [Min(1f)][SerializeField] private float edgeArrowSize = 34f;
    [Tooltip("Minimum gap between the arrow and the buttons in canvas units.")]
    [Min(0f)][SerializeField] private float edgeArrowGap = 12f;
    [SerializeField] private Texture2D edgeArrowIcon;
    [SerializeField] private Color edgeArrowColor = Color.white;

    [MiniGolfFoldout("Button Icons")]
    [SerializeField] private Button axisButton, cancelButton;
    [SerializeField] private Texture2D moveIcon, rotateIcon, worldIcon, localIcon, placeIcon, cancelIcon;
    [Tooltip("Optional button at the bottom of the tool column that puts the object back to its starting rotation. " +
             "Its click is wired in code.")]
    [SerializeField] private Button resetRotationButton;
    [SerializeField] private Texture2D resetRotationIcon;
    [SerializeField] private Texture2D buttonDisc, buttonFace;
    [Tooltip("Diameter of the button and its shadow within the column.")]
    [Min(1f)][SerializeField] private float buttonSize = 44f;
    [Min(0f)][SerializeField] private float buttonSpacing = 4f;
    [Min(0f)][SerializeField] private float buttonOutline = 3f;
    [Min(0f)][SerializeField] private float buttonShadowDepth = 2f;
    [Range(.1f, 1f)][SerializeField] private float iconScale = .78f;
    [SerializeField] private Color iconColor = new(.16f, .18f, .18f);
    [Tooltip("Face colour of a hovered button (same very light blue as the menu buttons).")]
    [SerializeField] private Color iconHoverFaceColor = new(.86f, .94f, 1f);

    private const float HandleGap = 12f;

    private Transform trackedPreview;
    private Bounds initialBoundsRelativeToPivot;
    private Canvas canvas;
    private readonly Vector3[] corners = new Vector3[4];
    private bool stacked;
    private bool positionedRows;
    private bool arrowRequested;
    private float transitionElapsed;
    private Vector2 toolPosition, actionPosition, toolStart, actionStart;
    private RawImage edgeArrow;
    private IconButton[] iconButtons;
    private int toolCount = 3;
    private int resetButtonIndex = -1;
    private float resetFlashUntil;
    private float axisFlashUntil;
    private bool iconLayoutDirty;

    void ISerializationCallbackReceiver.OnBeforeSerialize() { }

    void ISerializationCallbackReceiver.OnAfterDeserialize()
    {
        if (buttonPadding < 0f)
            return;

        leftColumnPadding = rightColumnPadding = buttonPadding;
        buttonPadding = -1f;
    }

    private void Awake()
    {
        canvas = GetComponentInParent<Canvas>();
        if (buttonPanel && edgeArrowIcon)
        {
            edgeArrow = CreateGraphic<RawImage>("Off-screen arrow", buttonPanel.transform);
            edgeArrow.texture = edgeArrowIcon;
            edgeArrow.color = edgeArrowColor;
            edgeArrow.gameObject.SetActive(false);
        }

        if (!toolRow || !secondaryRow || !moveButton || !rotateButton || !axisButton ||
            !placeButton || !cancelButton || !moveIcon || !rotateIcon || !worldIcon ||
            !localIcon || !placeIcon || !cancelIcon)
            return;

        var buttons = new System.Collections.Generic.List<IconButton>
        {
            new IconButton(moveButton, moveIcon, buttonDisc, buttonFace),
            new IconButton(rotateButton, rotateIcon, buttonDisc, buttonFace),
            new IconButton(axisButton, worldIcon, buttonDisc, buttonFace)
        };
        if (resetRotationButton && resetRotationIcon)
        {
            if (resetRotationButton.transform.parent != toolRow)
                resetRotationButton.transform.SetParent(toolRow, false);
            resetRotationButton.onClick.AddListener(() =>
            {
                if (gizmoController)
                    gizmoController.ResetPreviewRotation();
            });
            resetButtonIndex = buttons.Count;
            buttons.Add(new IconButton(resetRotationButton, resetRotationIcon, buttonDisc, buttonFace));
        }
        else if (resetRotationButton)
        {
            resetRotationButton.gameObject.SetActive(false);
        }
        toolCount = buttons.Count;
        buttons.Add(new IconButton(placeButton, placeIcon, buttonDisc, buttonFace));
        buttons.Add(new IconButton(cancelButton, cancelIcon, buttonDisc, buttonFace));
        iconButtons = buttons.ToArray();
        iconLayoutDirty = true;
    }

    private void OnValidate() => iconLayoutDirty = true;

    private void LayoutIconColumn(RectTransform column, int firstButton, int count)
    {
        float height = count * buttonSize + (count - 1) * buttonSpacing;
        column.anchorMin = column.anchorMax = column.pivot = new Vector2(.5f, .5f);
        column.sizeDelta = new Vector2(buttonSize, height);
        for (int i = 0; i < count; i++)
        {
            IconButton button = iconButtons[firstButton + i];
            RectTransform rect = button.Root;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = Vector2.one * buttonSize;
            rect.anchoredPosition = new Vector2(0, ((count - 1) * .5f - i) * (buttonSize + buttonSpacing));
            button.Layout(buttonSize, buttonOutline, buttonShadowDepth, iconScale);
        }
    }

    private sealed class IconButton
    {
        public readonly RectTransform Root;
        public readonly RawImage Icon;
        private readonly RawImage frame;
        private readonly RawImage face;
        private readonly Shadow shadow;
        private Color hoverColor;
        private Color activeColor;
        private bool hovered;
        private bool activeTool;

        public IconButton(Button button, Texture2D texture, Texture2D discTexture, Texture2D faceTexture)
        {
            hoverColor = Color.white;
            Root = (RectTransform)button.transform;
            button.transition = Selectable.Transition.None;
            var hoverTrigger = Root.gameObject.GetComponent<EventTrigger>();
            if (!hoverTrigger)
                hoverTrigger = Root.gameObject.AddComponent<EventTrigger>();
            if (hoverTrigger.triggers == null)
                hoverTrigger.triggers = new System.Collections.Generic.List<EventTrigger.Entry>();
            AddPointerEntry(hoverTrigger, EventTriggerType.PointerEnter, true);
            AddPointerEntry(hoverTrigger, EventTriggerType.PointerExit, false);
            if (button.targetGraphic)
                button.targetGraphic.enabled = false;
            foreach (TMP_Text label in button.GetComponentsInChildren<TMP_Text>(true))
                label.enabled = false;

            frame = CreateGraphic<RawImage>("Button rim", Root);
            frame.texture = discTexture;
            frame.raycastTarget = true;
            shadow = frame.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(.09f, .13f, .11f, .52f);

            face = CreateGraphic<RawImage>("Button face", frame.transform);
            face.texture = faceTexture ? faceTexture : discTexture;
            face.rectTransform.anchorMin = Vector2.zero;
            face.rectTransform.anchorMax = Vector2.one;
            Icon = CreateGraphic<RawImage>("Icon", face.transform);
            Icon.texture = texture;
            button.targetGraphic = face;
        }

        public void Layout(float size, float outline, float shadowDepth, float iconScale)
        {
            float depth = frame.texture ? Mathf.Min(shadowDepth, size * .2f) : 0f;
            float diameter = size - depth;
            frame.rectTransform.sizeDelta = Vector2.one * diameter;
            frame.rectTransform.anchoredPosition = Vector2.up * (depth * .5f);
            shadow.enabled = depth > 0f;
            shadow.effectDistance = Vector2.down * depth;

            float inset = Mathf.Min(outline, diameter * .45f);
            face.rectTransform.offsetMin = Vector2.one * inset;
            face.rectTransform.offsetMax = -Vector2.one * inset;
            Icon.rectTransform.sizeDelta = Vector2.one * (diameter - 2f * inset) * iconScale;
        }

        public void SetInk(Color color) => frame.color = Icon.color = color;

        public void SetFaceColors(Color hover, Color active, bool isActiveTool)
        {
            hoverColor = hover;
            activeColor = active;
            activeTool = isActiveTool;
            ApplyHoverFace();
        }

        private void SetHovered(bool value)
        {
            hovered = value;
            ApplyHoverFace();
        }

        private void AddPointerEntry(EventTrigger trigger, EventTriggerType eventType, bool value)
        {
            var entry = new EventTrigger.Entry { eventID = eventType };
            entry.callback.AddListener(_ => SetHovered(value));
            trigger.triggers.Add(entry);
        }

        private void ApplyHoverFace()
        {
            if (face)
                face.color = activeTool ? activeColor : hovered ? hoverColor : Color.white;
        }
    }

    private static T CreateGraphic<T>(string name, Transform parent) where T : Graphic
    {
        var child = new GameObject(name, typeof(RectTransform));
        child.layer = parent.gameObject.layer;
        child.transform.SetParent(parent, false);
        T graphic = child.AddComponent<T>();
        graphic.raycastTarget = false;
        return graphic;
    }

    [MiniGolfFoldout("Visibility")]
    [Tooltip("Time in seconds for a complete fade. Uses unscaled time so fades work during Pause.")]
    [Min(0f)][SerializeField] private float fadeDuration = .2f;

    private CanvasGroup panelGroup;

    [MiniGolfFoldout("Button Feedback")]
    [Tooltip("The two tool buttons whose backgrounds show the current tool.")]
    [SerializeField] private Button moveButton, rotateButton;
    [Tooltip("Button that confirms placement or triggers rejection feedback for an invalid preview.")]
    [SerializeField] private Button placeButton;
    [Tooltip("Optional label inside the Local / World toggle.")]
    [SerializeField] private TMP_Text axisLabel;
    [Tooltip("Face colour of the active tool button (same light blue as a pressed menu button).")]
    [SerializeField] private Color activeToolColor = new(.75f, .87f, .98f);

    [Tooltip("Place button tint when the preview cannot be placed.")]
    [SerializeField] private Color invalidPlaceColor = new Color32(220, 32, 32, 255);

    private Button styledPlaceButton;
    private ColorBlock defaultPlaceColors;

    [Tooltip("Seconds the Reset Rotation and World/Local buttons stay lit after they are used (key or click).")]
    [Min(0f)][SerializeField] private float resetFlashDuration = .2f;

    private void OnEnable()
    {
        HideImmediately();
        if (gizmoController)
        {
            gizmoController.RotationReset += FlashResetButton;
            gizmoController.AxisSpaceToggled += FlashAxisButton;
        }
    }

    private void OnDisable()
    {
        HideImmediately();
        if (gizmoController)
        {
            gizmoController.RotationReset -= FlashResetButton;
            gizmoController.AxisSpaceToggled -= FlashAxisButton;
        }
    }

    private void FlashResetButton() => resetFlashUntil = Time.unscaledTime + resetFlashDuration;

    private void FlashAxisButton() => axisFlashUntil = Time.unscaledTime + resetFlashDuration;

    private void LateUpdate()
    {
        if (!gizmoController || !gizmoController.isActiveAndEnabled || gizmoController.IsShotInputBlocked ||
            !gizmoController.SelectedObject || !gizmoController.PreviewTransform ||
            !buttonPanel || !placeButton || !toolRow || !secondaryRow || !canvas || !gizmoController.ViewCamera)
        {
            positionedRows = false;
            UpdatePlaceFeedback(false, false);
            SetVisible(false);
            return;
        }

        bool opening = !buttonPanel.activeInHierarchy || !panelGroup || panelGroup.alpha <= 0f;
        SetVisible(true);
        if (iconButtons != null && iconLayoutDirty)
        {
            LayoutIconColumn(toolRow, 0, toolCount);
            LayoutIconColumn(secondaryRow, toolCount, 2);
            iconLayoutDirty = false;
        }
        if (opening)
            Canvas.ForceUpdateCanvases();
        PositionRows();
        bool canPlace = gizmoController.HasGround && gizmoController.PreviewValid;
        UpdatePlaceFeedback(canPlace, true);
        if (iconButtons != null)
        {
            bool rotating = gizmoController.IsRotationTool;
            for (int i = 0; i < iconButtons.Length; i++)
                iconButtons[i].SetInk(iconColor);
            iconButtons[2].Icon.texture = gizmoController.IsLocalSpace ? localIcon : worldIcon;
            iconButtons[toolCount].SetInk(canPlace ? iconColor : invalidPlaceColor);
            bool resetLit = Time.unscaledTime < resetFlashUntil;
            bool axisLit = Time.unscaledTime < axisFlashUntil;
            for (int i = 0; i < iconButtons.Length; i++)
                iconButtons[i].SetFaceColors(iconHoverFaceColor, activeToolColor,
                    i == (rotating ? 1 : 0) || (resetLit && i == resetButtonIndex) || (axisLit && i == 2));
            return;
        }

        if (axisLabel)
        {
            string axis = gizmoController.IsLocalSpace ? "Local Axis" : "World Axis";
            if (axisLabel.text != axis)
                axisLabel.text = axis;
        }

        HighlightTool(moveButton, !gizmoController.IsRotationTool);
        HighlightTool(rotateButton, gizmoController.IsRotationTool);
    }

    private void PositionRows()
    {
        Camera view = gizmoController.ViewCamera;
        Camera uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        Transform preview = gizmoController.PreviewTransform;
        if (trackedPreview != preview)
        {
            trackedPreview = preview;
            Bounds initial = gizmoController.PreviewBounds;
            initialBoundsRelativeToPivot = new Bounds(initial.center - preview.position, initial.size);
            stacked = false;
            positionedRows = false;
        }

        Bounds bounds = initialBoundsRelativeToPivot;
        bounds.center += preview.position;
        Rect viewport = view.pixelRect;
        Vector3 projected = view.WorldToScreenPoint(bounds.center);
        Vector2 center = projected;
        Rect tools = RowOffsets(toolRow, uiCamera);
        Rect actions = RowOffsets(secondaryRow, uiCamera);
        float halfHeight = Mathf.Max(tools.height, actions.height) * .5f;
        bool inFront = projected.z > view.nearClipPlane;
        bool offScreen = !inFront || !viewport.Contains(center);
        Vector2 direction = center - viewport.center;

        if (!inFront)
        {
            Vector3 local = view.transform.InverseTransformPoint(bounds.center);
            direction = new Vector2(local.x, local.y);
            if (direction.sqrMagnitude < .0001f)
                direction = Vector2.down;
        }

        Rect footprint = new(center, Vector2.zero);
        bool clipsNearPlane = false;
        if (!offScreen)
        {
            for (int i = 0; i < 8; i++)
            {
                Vector3 point = new((i & 1) == 0 ? bounds.min.x : bounds.max.x,
                                    (i & 2) == 0 ? bounds.min.y : bounds.max.y,
                                    (i & 4) == 0 ? bounds.min.z : bounds.max.z);
                Vector3 pixel = view.WorldToScreenPoint(point);
                if (pixel.z <= view.nearClipPlane)
                {
                    clipsNearPlane = true;
                    continue;
                }
                footprint = Rect.MinMaxRect(Mathf.Min(footprint.xMin, pixel.x), Mathf.Min(footprint.yMin, pixel.y),
                                            Mathf.Max(footprint.xMax, pixel.x), Mathf.Max(footprint.yMax, pixel.y));
            }

            float widest = new Vector2(bounds.extents.x, bounds.extents.z).magnitude;
            float halfSpan = ScreenWidth(view, bounds.center, widest);
            footprint.xMin = Mathf.Min(footprint.xMin, center.x - halfSpan);
            footprint.xMax = Mathf.Max(footprint.xMax, center.x + halfSpan);
        }

        float leftEdge = footprint.xMin - leftColumnPadding;
        float rightEdge = footprint.xMax + rightColumnPadding;
        if (!offScreen)
        {
            Vector3 pivot = view.WorldToScreenPoint(preview.position);
            if (pivot.z > view.nearClipPlane)
            {
                float clearance = Mathf.Max(minimumGizmoClearance,
                    ScreenWidth(view, preview.position, gizmoController.GizmoReach) + HandleGap);
                leftEdge = Mathf.Min(leftEdge, pivot.x - clearance);
                rightEdge = Mathf.Max(rightEdge, pivot.x + clearance);
            }
        }

        float left = viewport.xMin + screenMargin - (leftEdge - tools.width);
        float right = rightEdge + actions.width - (viewport.xMax - screenMargin);
        float down = viewport.yMin + screenMargin - Mathf.Min(footprint.yMin, center.y - halfHeight);
        float up = Mathf.Max(footprint.yMax, center.y + halfHeight) - (viewport.yMax - screenMargin);
        float horizontalOverflow = Mathf.Max(left, right);
        float verticalOverflow = Mathf.Max(down, up);
        float overflow = Mathf.Max(horizontalOverflow, verticalOverflow);
        bool wasStacked = stacked;
        stacked = offScreen || clipsNearPlane || overflow > (wasStacked ? -edgeReturnMargin : 0f);

        bool showArrow = offScreen && edgeArrow && edgeArrowIcon;
        Rect arrowBounds = default;

        if (stacked)
        {
            Vector2 edge = horizontalOverflow > verticalOverflow
                ? (left > right ? Vector2.left : Vector2.right)
                : (down > up ? Vector2.down : Vector2.up);
            if (offScreen)
                center = PointOnEdge(viewport, direction, out edge);

            float scale = canvas.scaleFactor;
            float gap = stackedRowSpacing * scale;
            float halfWidth = (tools.width + actions.width + gap) * .5f;
            Vector2 halfSize = new(halfWidth, halfHeight);
            Vector2 edgeOffset = new(halfWidth * Mathf.Abs(edge.x), halfHeight * Mathf.Abs(edge.y));
            Vector2 target = center;
            if (showArrow)
            {
                edgeArrow.texture = edgeArrowIcon;
                edgeArrow.color = edgeArrowColor;
                RectTransform arrowRect = edgeArrow.rectTransform;
                arrowRect.sizeDelta = Vector2.one * edgeArrowSize;
                float radius = edgeArrowSize * .707107f * scale;
                float inset = Mathf.Min(radius + 3f, Mathf.Min(viewport.width, viewport.height) * .5f);
                Rect arrowArea = Rect.MinMaxRect(viewport.xMin + inset, viewport.yMin + inset,
                                                 viewport.xMax - inset, viewport.yMax - inset);
                Vector2 marker = PointOnEdge(arrowArea, direction, out _);
                arrowBounds = new Rect(marker - Vector2.one * radius, Vector2.one * (2f * radius));
                Vector2 facing = inFront ? (Vector2)projected - marker : direction;
                arrowRect.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg);
                PlaceRow(arrowRect, uiCamera, marker);
                target = marker - edge * (radius + edgeArrowGap * scale);
            }
            else if (!offScreen)
            {
                float clearance = Mathf.Max(minimumGizmoClearance, stackedRowSpacing * scale);
                if (edge.x != 0f)
                    target.x = edge.x < 0f ? footprint.xMax + clearance : footprint.xMin - clearance;
                else
                    target.y = edge.y < 0f ? footprint.yMax + clearance : footprint.yMin - clearance;
            }
            target -= Vector2.Scale(edge, edgeOffset);
            center.x = ClampToViewport(target.x, viewport.xMin + screenMargin + halfSize.x,
                                                  viewport.xMax - screenMargin - halfSize.x);
            center.y = ClampToViewport(target.y, viewport.yMin + screenMargin + halfSize.y,
                                                  viewport.yMax - screenMargin - halfSize.y);
            leftEdge = center.x - halfWidth + tools.width;
            rightEdge = leftEdge + gap;
        }

        Vector2 toolTarget = new(leftEdge - tools.xMax, center.y - tools.center.y);
        Vector2 actionTarget = new(rightEdge - actions.xMin, center.y - actions.center.y);
        if (!positionedRows)
            transitionElapsed = edgeTransitionDuration;
        else if (wasStacked != stacked || arrowRequested != showArrow)
        {
            toolStart = toolPosition;
            actionStart = actionPosition;
            transitionElapsed = 0f;
        }

        if (transitionElapsed < edgeTransitionDuration)
        {
            transitionElapsed = Mathf.Min(transitionElapsed + Time.unscaledDeltaTime, edgeTransitionDuration);
            float t = Mathf.SmoothStep(0f, 1f, transitionElapsed / edgeTransitionDuration);
            toolTarget = Vector2.Lerp(toolStart, toolTarget, t);
            actionTarget = Vector2.Lerp(actionStart, actionTarget, t);
        }

        toolPosition = KeepRowInViewport(toolTarget, tools, viewport);
        actionPosition = KeepRowInViewport(actionTarget, actions, viewport);
        positionedRows = true;
        arrowRequested = showArrow;
        PlaceRow(toolRow, uiCamera, toolPosition);
        PlaceRow(secondaryRow, uiCamera, actionPosition);
        if (edgeArrow)
        {
            bool clear = !arrowBounds.Overlaps(new Rect(toolPosition + tools.min, tools.size))
                && !arrowBounds.Overlaps(new Rect(actionPosition + actions.min, actions.size));
            edgeArrow.gameObject.SetActive(showArrow && clear);
        }
    }

    private static float ScreenWidth(Camera view, Vector3 from, float distance)
    {
        Vector3 start = view.WorldToScreenPoint(from);
        Vector3 end = view.WorldToScreenPoint(from + view.transform.right * distance);
        return Mathf.Abs(end.x - start.x);
    }

    private Vector2 KeepRowInViewport(Vector2 position, Rect row, Rect viewport) => new(
        ClampToViewport(position.x, viewport.xMin + screenMargin - row.xMin, viewport.xMax - screenMargin - row.xMax),
        ClampToViewport(position.y, viewport.yMin + screenMargin - row.yMin, viewport.yMax - screenMargin - row.yMax));

    private static Vector2 PointOnEdge(Rect rect, Vector2 direction, out Vector2 edge)
    {
        float xTime = direction.x == 0 ? float.PositiveInfinity : rect.width * .5f / Mathf.Abs(direction.x);
        float yTime = direction.y == 0 ? float.PositiveInfinity : rect.height * .5f / Mathf.Abs(direction.y);
        edge = xTime < yTime
            ? new Vector2(Mathf.Sign(direction.x), 0)
            : new Vector2(0, Mathf.Sign(direction.y));
        return rect.center + direction * Mathf.Min(xTime, yTime);
    }

    private Rect RowOffsets(RectTransform row, Camera camera)
    {
        Vector2 pivot = RectTransformUtility.WorldToScreenPoint(camera, row.position);
        row.GetWorldCorners(corners);
        Vector2 min = RectTransformUtility.WorldToScreenPoint(camera, corners[0]) - pivot;
        Vector2 max = min;
        for (int i = 1; i < corners.Length; i++)
        {
            Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, corners[i]) - pivot;
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    private static void PlaceRow(RectTransform row, Camera camera, Vector2 pivot)
    {
        if (RectTransformUtility.ScreenPointToWorldPointInRectangle((RectTransform)row.parent, pivot,
                                                                    camera, out Vector3 position))
            row.position = position;
    }

    private static float ClampToViewport(float value, float min, float max)
    {
        return min <= max ? Mathf.Clamp(value, min, max) : (min + max) * .5f;
    }

    private void UpdatePlaceFeedback(bool canPlace, bool previewActive)
    {
        if (!placeButton)
            return;

        if (iconButtons != null)
        {
            placeButton.interactable = previewActive;
            return;
        }

        if (styledPlaceButton != placeButton)
        {
            styledPlaceButton = placeButton;
            defaultPlaceColors = placeButton.colors;
        }

        ColorBlock colors = defaultPlaceColors;
        if (previewActive && !canPlace)
        {
            colors.normalColor = invalidPlaceColor;
            colors.highlightedColor = invalidPlaceColor;
            colors.pressedColor = invalidPlaceColor;
            colors.selectedColor = invalidPlaceColor;
        }
        colors.disabledColor = defaultPlaceColors.normalColor;
        if (!placeButton.colors.Equals(colors))
            placeButton.colors = colors;
        if (placeButton.interactable != previewActive)
            placeButton.interactable = previewActive;
    }

    private void EnsurePanelGroup()
    {
        if (!buttonPanel)
            return;
        if (!panelGroup || panelGroup.gameObject != buttonPanel)
        {
            panelGroup = buttonPanel.GetComponent<CanvasGroup>();
            if (!panelGroup)
                panelGroup = buttonPanel.AddComponent<CanvasGroup>();
        }
    }

    private void HideImmediately()
    {
        UpdatePlaceFeedback(false, false);
        EnsurePanelGroup();
        if (!panelGroup)
            return;
        panelGroup.alpha = 0f;
        panelGroup.interactable = false;
        panelGroup.blocksRaycasts = false;
    }

    private void SetVisible(bool visible)
    {
        EnsurePanelGroup();
        if (!panelGroup)
            return;

        if (visible && !buttonPanel.activeSelf)
            buttonPanel.SetActive(true);

        float targetAlpha = visible ? 1f : 0f;
        panelGroup.alpha = fadeDuration <= 0f ? targetAlpha
            : Mathf.MoveTowards(panelGroup.alpha, targetAlpha,
                                Time.unscaledDeltaTime / fadeDuration);
        panelGroup.interactable = visible && panelGroup.alpha > 0f;
        panelGroup.blocksRaycasts = visible && panelGroup.alpha > 0f;
    }

    private void HighlightTool(Button button, bool active)
    {
        if (button && button.targetGraphic)
            button.targetGraphic.color = active ? activeToolColor : button.colors.normalColor;
    }
}