using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Camera))]
public sealed class CameraController : MonoBehaviour
{
    public enum ProjectionMode { Perspective, Orthographic }

    [MiniGolfFoldout("Scene References")]
    [Tooltip("Optional. Camera starts focused here. Its Y also defines the horizontal navigation plane.")]
    [SerializeField] private Transform islandCenter;

    [Tooltip("Optional. Any convex collider (Box, Sphere, Capsule, convex Mesh). Mark it 'Is Trigger'. " +
             "Its vertical range should include the navigation plane height.")]
    [SerializeField] private Collider movementBounds;

    [MiniGolfFoldout("Projection Mode")]
    [Tooltip("Choose Perspective for depth scaling or Orthographic for a parallel view.")]
    [SerializeField] private ProjectionMode projectionMode = ProjectionMode.Perspective;

    [MiniGolfFoldout("Camera Framing")]
    [Min(0.1f)]
    [Tooltip("Physical distance from the camera to its focus point. Does not change while zooming.")]
    [SerializeField] private float cameraDistance = 250f;
    [Tooltip("Starting heading around the focus point, in degrees.")]
    [SerializeField] private float initialYaw = 0f;
    [Tooltip("Starting downward tilt in degrees, clamped to the orbit pitch limits.")]
    [Range(1f, 89f)][SerializeField] private float initialPitch = 45f;

    [MiniGolfFoldout("Panning (Middle Mouse)")]
    [Tooltip("Multiplier for how far the camera pans during a middle-mouse drag.")]
    [Min(0.01f)][SerializeField] private float panSensitivity = 1f;
    [Min(0f)]
    [Tooltip("Seconds. 0 = exact tracking.")]
    [SerializeField] private float panSmoothTime = 0.06f;

    [MiniGolfFoldout("Orbiting (Right Mouse)")]
    [Min(0.01f)]
    [Tooltip("Degrees per pixel.")]
    [SerializeField] private float rotationSensitivity = 0.2f;
    [Tooltip("Time in seconds for orbit rotation to settle. Zero responds immediately.")]
    [Min(0f)][SerializeField] private float rotationSmoothTime = 0.08f;
    [Tooltip("Shallowest downward tilt allowed while orbiting, in degrees.")]
    [Range(1f, 89f)][SerializeField] private float minPitch = 25f;
    [Tooltip("Steepest downward tilt allowed while orbiting, in degrees.")]
    [Range(1f, 89f)][SerializeField] private float maxPitch = 65f;

    [MiniGolfFoldout("Soft Bounds (Rubber Band)")]
    [Range(0f, 0.5f)]
    [Tooltip("Maximum overshoot past the bounds as a fraction of the visible view height.")]
    [SerializeField] private float maxOvershoot = 0.1f;
    [Min(0f)]
    [Tooltip("Seconds it takes to ease back inside after releasing the mouse.")]
    [SerializeField] private float boundsReturnSmoothTime = 0.18f;

    [MiniGolfFoldout("Perspective Zoom")]
    [Tooltip("Starting vertical field of view in Perspective mode, in degrees.")]
    [Range(0.1f, 179f)][SerializeField] private float initialFieldOfView = 8f;
    [Tooltip("Narrowest field of view in Perspective mode. This is the closest zoom.")]
    [Range(0.1f, 179f)][SerializeField] private float minFieldOfView = 3f;
    [Tooltip("Widest field of view in Perspective mode. This is the farthest zoom.")]
    [Range(0.1f, 179f)][SerializeField] private float maxFieldOfView = 18f;

    [MiniGolfFoldout("Orthographic Zoom")]
    [Tooltip("Starting half-height of the Orthographic view, in world units.")]
    [Min(0.01f)][SerializeField] private float initialOrthographicSize = 17.5f;
    [Tooltip("Smallest Orthographic half-height. This is the closest zoom.")]
    [Min(0.01f)][SerializeField] private float minOrthographicSize = 6.5f;
    [Tooltip("Largest Orthographic half-height. This is the farthest zoom.")]
    [Min(0.01f)][SerializeField] private float maxOrthographicSize = 40f;

    [MiniGolfFoldout("Zoom Feel")]
    [Tooltip("How much one scroll notch changes the zoom.")]
    [Min(0.001f)][SerializeField] private float zoomSensitivity = 0.12f;
    [Tooltip("Time in seconds for zoom to settle. Zero responds immediately.")]
    [Min(0f)][SerializeField] private float zoomSmoothTime = 0.12f;
    [Min(1f)]
    [Tooltip("Raw scroll units that count as one notch (120 on Windows mice).")]
    [SerializeField] private float scrollUnitsPerNotch = 120f;

    [MiniGolfFoldout("Refocus")]
    [Tooltip("Seconds the camera takes to glide to a new focus (e.g. the ball after a respawn). 0 = instant.")]
    [Min(0f)][SerializeField] private float refocusSmoothTime = 0.35f;
    [Tooltip("Zoom the camera moves to when refocusing. 0 = closest zoom, 1 = farthest zoom.")]
    [Range(0f, 1f)][SerializeField] private float refocusZoom = 0.5f;

    public bool InputEnabled { get; set; } = true;

    public ProjectionMode Projection
    {
        get => projectionMode;
        set => projectionMode = value;
    }

    private bool pauseInputBlocked;
    private bool dragInputBlocked;

    public void SetPauseInputBlocked(bool blocked)
    {
        pauseInputBlocked = blocked;
        if (blocked)
            panActive = orbitActive = false;
    }

    public void SetDragInputBlocked(bool blocked)
    {
        dragInputBlocked = blocked;
        if (blocked)
            panActive = orbitActive = false;
    }

    private Camera controlledCamera;
    private float groundY;

    private Vector3 rawFocus, focus, focusVelocity;
    private float yaw, targetYaw, yawVelocity;
    private float pitch, targetPitch, pitchVelocity;
    private float viewHalfHeight, targetViewHalfHeight, zoomVelocity;

    private ProjectionMode appliedProjection;
    private Vector2 previousMouse;
    private bool panActive, orbitActive;
    private bool warnedBounds;
    private bool refocusing;

    /// <summary>
    /// Glides the camera so the given world point sits at the center of the view, at the
    /// Refocus Zoom level and the same orbit angle the level starts with.
    /// </summary>
    public void FocusOn(Vector3 worldPoint)
    {
        // Back to the starting heading and tilt. Yaw takes the shortest way round.
        targetYaw += Mathf.DeltaAngle(targetYaw, initialYaw);
        targetPitch = Mathf.Clamp(initialPitch, minPitch, maxPitch);

        // Zoom is multiplicative (each scroll notch scales it), so blend on a log scale
        // so the slider feels even across its range.
        float closest = ClampHalfHeight(0f);
        float farthest = ClampHalfHeight(float.MaxValue);
        targetViewHalfHeight = closest * Mathf.Pow(farthest / closest, refocusZoom);

        // Slide the point along the view direction onto the navigation plane, so a point
        // above or below the plane still ends up in the middle of the screen.
        Vector3 forward = Quaternion.Euler(targetPitch, targetYaw, 0f) * Vector3.forward;
        Vector3 target = worldPoint;
        if (forward.y < -1e-4f)
            target += forward * ((groundY - worldPoint.y) / forward.y);
        target.y = groundY;

        panActive = false;
        rawFocus = ClampToBounds(target);
        refocusing = true;
    }

    private void Awake()
    {
        controlledCamera = GetComponent<Camera>();
        if (GameSettings.HasCameraProjection)
            projectionMode = GameSettings.CameraProjection;
        appliedProjection = projectionMode;
        controlledCamera.orthographic = projectionMode == ProjectionMode.Orthographic;
        controlledCamera.farClipPlane = Mathf.Max(controlledCamera.farClipPlane, cameraDistance * 2f);
        controlledCamera.nearClipPlane = Mathf.Max(0.1f, Mathf.Min(controlledCamera.nearClipPlane, cameraDistance * 0.5f));

        Vector3 start = islandCenter != null ? islandCenter.position : Vector3.zero;
        groundY = start.y;
        start.y = groundY;
        rawFocus = focus = ClampToBounds(start);

        yaw = targetYaw = initialYaw;
        pitch = targetPitch = Mathf.Clamp(initialPitch, minPitch, maxPitch);
        viewHalfHeight = targetViewHalfHeight = ClampHalfHeight(
            projectionMode == ProjectionMode.Orthographic
                ? initialOrthographicSize
                : HalfHeightFromFov(initialFieldOfView));

        ApplyCameraTransform();
    }

    private void OnEnable() => GameSettings.Changed += ApplySavedProjection;

    private void OnDisable() => GameSettings.Changed -= ApplySavedProjection;

    private void ApplySavedProjection()
    {
        if (GameSettings.HasCameraProjection)
            projectionMode = GameSettings.CameraProjection;
    }

    private void Update()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null) { panActive = orbitActive = false; return; }

        Vector2 mousePos = mouse.position.ReadValue();

        if (!InputEnabled || pauseInputBlocked || dragInputBlocked)
        {
            panActive = orbitActive = false;
            previousMouse = mousePos;
            return;
        }

        if (mouse.middleButton.wasPressedThisFrame) panActive = !IsPointerOverUI();
        if (!mouse.middleButton.isPressed) panActive = false;
        if (mouse.rightButton.wasPressedThisFrame) orbitActive = !IsPointerOverUI();
        if (!mouse.rightButton.isPressed) orbitActive = false;

        if (orbitActive && !mouse.rightButton.wasPressedThisFrame)
        {
            Vector2 delta = mousePos - previousMouse;
            targetYaw += delta.x * rotationSensitivity;
            targetPitch = Mathf.Clamp(targetPitch - delta.y * rotationSensitivity, minPitch, maxPitch);
        }

        if (panActive && !mouse.middleButton.wasPressedThisFrame)
        {
            if (TryGroundPoint(previousMouse, rawFocus, targetYaw, targetPitch, targetViewHalfHeight, out Vector3 a) &&
                TryGroundPoint(mousePos, rawFocus, targetYaw, targetPitch, targetViewHalfHeight, out Vector3 b))
            {
                Vector3 d = (a - b) * panSensitivity;
                d.y = 0f;
                rawFocus = LimitOvershoot(rawFocus + d);
            }
        }

        float notches = Mathf.Clamp(mouse.scroll.ReadValue().y / scrollUnitsPerNotch, -3f, 3f);
        if (!Mathf.Approximately(notches, 0f) &&
            controlledCamera.pixelRect.Contains(mousePos) && !IsPointerOverUI())
        {
            bool hadBefore = TryGroundPoint(mousePos, rawFocus, targetYaw, targetPitch,
                                            targetViewHalfHeight, out Vector3 before);
            targetViewHalfHeight = ClampHalfHeight(targetViewHalfHeight * Mathf.Exp(-notches * zoomSensitivity));
            if (hadBefore && TryGroundPoint(mousePos, rawFocus, targetYaw, targetPitch,
                                            targetViewHalfHeight, out Vector3 after))
            {
                Vector3 d = before - after;
                d.y = 0f;
                rawFocus += d;
            }
        }

        previousMouse = mousePos;
    }

    private void LateUpdate()
    {
        if (appliedProjection != projectionMode)
        {
            appliedProjection = projectionMode;
            controlledCamera.orthographic = projectionMode == ProjectionMode.Orthographic;
            targetViewHalfHeight = ClampHalfHeight(targetViewHalfHeight);
            viewHalfHeight = ClampHalfHeight(viewHalfHeight);
            zoomVelocity = 0f;
        }

        float dt = Time.unscaledDeltaTime;
        if (dt <= 0f) return;

        Vector3 inside = ClampToBounds(rawFocus);
        if (!panActive) rawFocus = inside;
        Vector3 offset = rawFocus - inside;
        offset.y = 0f;
        Vector3 desired = inside + RubberBand(offset);
        desired.y = groundY;

        if (refocusing && (panActive || orbitActive ||
                           ((focus - desired).sqrMagnitude < 0.0001f &&
                            Mathf.Abs(viewHalfHeight - targetViewHalfHeight) < 0.001f &&
                            Mathf.Abs(yaw - targetYaw) < 0.01f && Mathf.Abs(pitch - targetPitch) < 0.01f)))
            refocusing = false;

        bool outside = (focus - inside).sqrMagnitude > 0.0001f;
        float focusSmooth = panActive ? panSmoothTime
                          : refocusing ? refocusSmoothTime
                          : outside ? boundsReturnSmoothTime
                          : zoomSmoothTime;
        focus = focusSmooth <= 0f
            ? desired
            : Vector3.SmoothDamp(focus, desired, ref focusVelocity, focusSmooth, Mathf.Infinity, dt);

        float rotationSmooth = refocusing ? refocusSmoothTime : rotationSmoothTime;
        yaw = rotationSmooth <= 0f ? targetYaw
            : Mathf.SmoothDamp(yaw, targetYaw, ref yawVelocity, rotationSmooth, Mathf.Infinity, dt);
        pitch = rotationSmooth <= 0f ? targetPitch
            : Mathf.SmoothDamp(pitch, targetPitch, ref pitchVelocity, rotationSmooth, Mathf.Infinity, dt);
        float zoomSmooth = refocusing ? refocusSmoothTime : zoomSmoothTime;
        viewHalfHeight = zoomSmooth <= 0f ? targetViewHalfHeight
            : Mathf.SmoothDamp(viewHalfHeight, targetViewHalfHeight, ref zoomVelocity, zoomSmooth, Mathf.Infinity, dt);

        ApplyCameraTransform();
    }

    private void ApplyCameraTransform()
    {
        Quaternion orientation = Quaternion.Euler(pitch, yaw, 0f);
        transform.SetPositionAndRotation(focus + orientation * (Vector3.back * cameraDistance), orientation);

        bool ortho = projectionMode == ProjectionMode.Orthographic;
        controlledCamera.orthographic = ortho;
        if (ortho) controlledCamera.orthographicSize = viewHalfHeight;
        else controlledCamera.fieldOfView = 2f * Mathf.Atan(viewHalfHeight / cameraDistance) * Mathf.Rad2Deg;
    }

    private bool TryGroundPoint(Vector2 screen, Vector3 focusPos, float yawDeg, float pitchDeg,
                                float halfHeight, out Vector3 point)
    {
        point = default;
        Rect rect = controlledCamera.pixelRect;
        if (rect.width <= 0f || rect.height <= 0f) return false;

        float nx = (screen.x - rect.x) / rect.width * 2f - 1f;
        float ny = (screen.y - rect.y) / rect.height * 2f - 1f;
        float aspect = rect.width / rect.height;

        Quaternion rot = Quaternion.Euler(pitchDeg, yawDeg, 0f);
        Vector3 camPos = focusPos + rot * (Vector3.back * cameraDistance);
        Vector3 origin, dir;
        if (projectionMode == ProjectionMode.Orthographic)
        {
            origin = camPos + rot * new Vector3(nx * halfHeight * aspect, ny * halfHeight, 0f);
            dir = rot * Vector3.forward;
        }
        else
        {
            origin = camPos;
            dir = rot * new Vector3(nx * aspect * halfHeight / cameraDistance,
                                    ny * halfHeight / cameraDistance, 1f);
            dir.Normalize();
        }

        if (dir.y > -1e-4f) return false;
        float t = (groundY - origin.y) / dir.y;
        if (t < 0f) return false;
        point = origin + dir * t;
        return true;
    }

    private bool BoundsUsable()
    {
        if (movementBounds == null || !movementBounds.enabled || !movementBounds.gameObject.activeInHierarchy)
            return false;
        if ((movementBounds is MeshCollider mc && !mc.convex) || movementBounds is TerrainCollider)
        {
            if (!warnedBounds)
            {
                warnedBounds = true;
                Debug.LogWarning("CameraController: bounds collider must be Box, Sphere, Capsule " +
                                 "or a CONVEX Mesh collider. Bounds are ignored.", this);
            }
            return false;
        }
        return true;
    }

    private Vector3 ClampToBounds(Vector3 p)
    {
        if (!BoundsUsable()) return p;
        Bounds b = movementBounds.bounds;
        float y = (groundY >= b.min.y && groundY <= b.max.y) ? groundY : b.center.y;
        Vector3 closest = movementBounds.ClosestPoint(new Vector3(p.x, y, p.z));
        return new Vector3(closest.x, groundY, closest.z);
    }

    private float MaxOvershootDistance() => maxOvershoot * 2f * targetViewHalfHeight;

    private Vector3 RubberBand(Vector3 offset)
    {
        float max = MaxOvershootDistance();
        float d = offset.magnitude;
        if (max <= 0f || d < 1e-5f) return Vector3.zero;
        return offset * (max * (1f - Mathf.Exp(-d / max)) / d);
    }

    private Vector3 LimitOvershoot(Vector3 raw)
    {
        Vector3 inside = ClampToBounds(raw);
        Vector3 off = raw - inside;
        off.y = 0f;
        float limit = MaxOvershootDistance() * 3f;
        float d = off.magnitude;
        if (limit <= 0f) return inside;
        if (d > limit) raw = inside + off * (limit / d);
        return raw;
    }

    internal static float WorldViewHeightAt(Camera camera, Vector3 position)
    {
        float depth = Mathf.Max(camera.nearClipPlane,
                                Vector3.Dot(position - camera.transform.position, camera.transform.forward));
        return camera.orthographic ? 2f * camera.orthographicSize
                                   : 2f * depth * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f);
    }

    private float HalfHeightFromFov(float degrees) =>
        cameraDistance * Mathf.Tan(0.5f * degrees * Mathf.Deg2Rad);

    private float ClampHalfHeight(float h) =>
        projectionMode == ProjectionMode.Orthographic
            ? Mathf.Clamp(h, minOrthographicSize, maxOrthographicSize)
            : Mathf.Clamp(h, HalfHeightFromFov(minFieldOfView), HalfHeightFromFov(maxFieldOfView));

    private static bool IsPointerOverUI() =>
        EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

    private void OnValidate()
    {
        cameraDistance = Mathf.Max(0.1f, cameraDistance);
        minPitch = Mathf.Clamp(minPitch, 1f, 89f);
        maxPitch = Mathf.Clamp(maxPitch, minPitch, 89f);
        initialPitch = Mathf.Clamp(initialPitch, minPitch, maxPitch);
        minFieldOfView = Mathf.Clamp(minFieldOfView, 0.1f, 179f);
        maxFieldOfView = Mathf.Clamp(maxFieldOfView, minFieldOfView, 179f);
        initialFieldOfView = Mathf.Clamp(initialFieldOfView, minFieldOfView, maxFieldOfView);
        minOrthographicSize = Mathf.Max(0.01f, minOrthographicSize);
        maxOrthographicSize = Mathf.Max(minOrthographicSize, maxOrthographicSize);
        initialOrthographicSize = Mathf.Clamp(initialOrthographicSize, minOrthographicSize, maxOrthographicSize);

        if (movementBounds is MeshCollider mc && !mc.convex)
            Debug.LogWarning("Movement bounds: MeshCollider must be Convex.", this);
    }
}