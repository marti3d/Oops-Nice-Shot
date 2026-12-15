using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine.Rendering;
#endif

[DefaultExecutionOrder(105)]
[RequireComponent(typeof(Rigidbody), typeof(SphereCollider))]
public sealed class GolfShotController : MonoBehaviour
{
    [Header("Scene references")]
    [SerializeField] private Transform holeTarget;
    [SerializeField] private ObjectGizmoController gizmo;
    [SerializeField] private GolfTrajectoryGuide trajectoryGuide;
    [SerializeField] private MenuButton shootButton;
    [Tooltip("Key that does the same as pressing the Shoot button. None disables it.")]
    [SerializeField] private Key shootKey = Key.Space;
    [SerializeField] private GolfHoleVictory victory;
    [SerializeField] private GolfSpring spring;
    [SerializeField] private GolfFan fan;
    [Tooltip("Optional. Refocused on the ball when it respawns. Defaults to the Main Camera's controller.")]
    [SerializeField] private CameraController cameraController;
    [SerializeField] private Color blockedColor = new(220f / 255f, 32f / 255f, 32f / 255f);
    [SerializeField] private LayerMask playableLayers;

    [Header("Zones")]
    [Tooltip("Where the ball spawns. Its marker is the target of the opening shot.")]
    [SerializeField] private GolfAimZone startZone;
    [Tooltip("Checkpoint Areas in course order: Area 1 first.")]
    [SerializeField] private GolfAimZone[] areas = Array.Empty<GolfAimZone>();
    [Tooltip("While this zone is active, shots aim at the Hole Target.")]
    [SerializeField] private GolfZone holeZone;
    [Tooltip("When the ball stops, a zone it reached during the shot still counts if the ball is within this " +
             "horizontal distance of it. Further back, the zone the ball is in counts instead.")]
    [SerializeField, Min(0f)] private float rollbackMargin = 1.5f;

    [Header("Hole Zone aim by horizontal distance")]
    [SerializeField, Min(0f)] private float nearDistance = 2f;
    [SerializeField, Range(0f, 90f)] private float nearAngle = 10f;
    [SerializeField, Min(0f)] private float farDistance = 10f;
    [SerializeField, Range(0f, 90f)] private float farAngle = 20f;
    [SerializeField, Min(0f)] private float wallRecoveryDistance = .7f;

    [Header("Hole avoidance")]
    [Tooltip("When the ball stops, simulate the next shot and pick another aim if the ball would end in the hole " +
             "on its own. In the Hole Zone, a ball that can't reach the hole aims anywhere inside the spread.")]
    [SerializeField] private bool avoidHole = true;
    [Tooltip("Passing this close to the cup's opening (beyond its capture radius) also counts as going in, " +
             "to cover small differences between the prediction and the real shot.")]
    [SerializeField, Min(0f)] private float nearMissMargin = .05f;
    [Tooltip("Random aims tried inside the zone's limits before turning further away from the hole.")]
    [SerializeField, Range(2, 16)] private int randomAttempts = 6;
    [Tooltip("Degrees added at each try when every aim inside the limits goes in.")]
    [SerializeField, Range(1f, 45f)] private float escapeStep = 5f;
    [Tooltip("Largest angle tried when turning away from the hole. If nothing misses, the first pick is kept.")]
    [SerializeField, Range(0f, 180f)] private float escapeLimit = 90f;

    [Header("Shot physics")]
    [SerializeField] private GolfShotMotion motion = new();
    [Header("Hole capture")]
    [SerializeField] private GolfHoleCapture holeCapture = new();

    public bool IsShooting { get; private set; }
    public event Action ShootRejected;
    public event Action<float> SpringTriggered;

    private Rigidbody ball;
    private SphereCollider sphere;
    private bool previousModifiableContacts;
    private readonly RaycastHit[] aimHits = new RaycastHit[16];
    private GolfShotContacts contacts;
    private GolfSpring.State springState;
    private GolfShotPrediction prediction;
    private float slowTime;
    private GolfHoleCapture.State captureState;
    private float aimSide;
    private float aimAngle;
    private bool aimPending;
    private GolfZone[] route;
    private int activeZone;
    private int furthestZone;
    private int shotStartZone;
    private bool openingShot = true;
    private bool springWasMoving;
    private bool snapTracking;
    private Vector3 trackedPosition;
    private bool guideDirty = true;
    private bool wasPlacementBusy;
    private float lastMaxLength;
    private Vector3 lastBallPosition, lastAim;

    private bool HasWon => victory && victory.HasWon;
    private bool PlacementBusy => gizmo.SelectedObject || gizmo.HasPendingTransfer;
    private float Radius => sphere.radius * Mathf.Max(Mathf.Abs(sphere.transform.lossyScale.x),
        Mathf.Abs(sphere.transform.lossyScale.y), Mathf.Abs(sphere.transform.lossyScale.z));
    private Vector3 BallCenter => ball.position + sphere.transform.TransformVector(sphere.center);
    private bool InHoleZone => activeZone == route.Length - 1;
    private Vector3 TargetPosition => !InHoleZone && route[activeZone] is GolfAimZone zone && zone && zone.AimMarker
        ? zone.AimMarker.position : holeTarget.position;

    private void Awake()
    {
        if (!holeTarget || !gizmo || !trajectoryGuide || !shootButton || !startZone || !holeZone
            || playableLayers.value == 0)
        {
            Debug.LogError("Assign the shot controller's scene references and playable layers.", this);
            enabled = false;
            return;
        }

        route = BuildRoute();
        for (int i = 0; i < route.Length - 1; i++)
        {
            var zone = route[i] as GolfAimZone;
            if (zone && zone.AimMarker)
                continue;

            Debug.LogError(i == 0 ? "Assign the Start Zone's Aim Marker."
                : $"Assign Area {i} and its Aim Marker, or remove the empty list entry.", this);
            enabled = false;
            return;
        }

        ball = GetComponent<Rigidbody>();
        sphere = GetComponent<SphereCollider>();
        contacts = gameObject.AddComponent<GolfShotContacts>();
        contacts.PlayableLayers = playableLayers;
        springState = spring ? spring.CreateState() : null;
        contacts.Spring = springState;
    }

    private void OnEnable()
    {
        contacts.Clear();
        snapTracking = true;
        previousModifiableContacts = sphere.hasModifiableContacts;
        sphere.hasModifiableContacts = true;
        GolfBallImpactRules.SetBall(ball, true);
        gizmo.BodyRespawned += OnBodyRespawned;
        if (victory)
            victory.Won += LockAfterVictory;
        Prepare();
        if (HasWon)
            LockAfterVictory();
    }

    private void Start() => gizmo.RegisterSpawn(ball);

    private void OnDisable()
    {
        if (!contacts)
            return;

        if (victory)
            victory.Won -= LockAfterVictory;
        GolfBallImpactRules.SetBall(ball, false);
        if (sphere)
            sphere.hasModifiableContacts = previousModifiableContacts;
        if (gizmo)
        {
            gizmo.BodyRespawned -= OnBodyRespawned;
            gizmo.SetShotInputBlocked(false);
        }
        SetShooting(false);
        springState?.Reset();
        if (shootButton)
            shootButton.interactable = false;
        if (trajectoryGuide)
            trajectoryGuide.Hide();
        prediction?.Dispose();
        prediction = null;
    }

    private void OnValidate()
    {
        farDistance = Mathf.Max(nearDistance + .01f, farDistance);
        guideDirty = true;
    }

    public void RequestShot()
    {
        if (!isActiveAndEnabled || Time.timeScale <= 0f || IsShooting || HasWon ||
            springState?.IsMoving == true)
            return;
        if (PlacementBusy)
        {
            ShootRejected?.Invoke();
            return;
        }
        if (aimPending)
            ChooseAim();

        gizmo.SetShotInputBlocked(true);
        trajectoryGuide.Hide();
        shootButton.interactable = false;
        SetShooting(true);
        slowTime = 0f;
        captureState = default;
        contacts.Clear();
        motion.Launch(ball, AimDirection());
        openingShot = false;
    }

    private GolfZone[] BuildRoute()
    {
        int count = areas?.Length ?? 0;
        var zones = new GolfZone[count + 2];
        zones[0] = startZone;
        for (int i = 0; i < count; i++)
            zones[i + 1] = areas[i];
        zones[count + 1] = holeZone;
        return zones;
    }

    private void TrackZones()
    {
        if (snapTracking)
        {
            Physics.SyncTransforms();
            trackedPosition = BallCenter;
            snapTracking = false;
        }

        // Remember the furthest zone touched this shot, even while the ball rolls out of control.
        Vector3 position = BallCenter;
        for (int i = furthestZone + 1; i < route.Length; i++)
        {
            if (route[i] && (route[i].Contains(position) || route[i].TryGetEntry(trackedPosition, position, out _)))
                furthestZone = i;
        }
        trackedPosition = position;

        if (!IsShooting && springState?.IsMoving != true)
            ResolveZone();
    }

    // From the furthest zone reached back to the start, the first one the ball is in or within
    // rollbackMargin of (horizontally) becomes active. If none, the zone the shot started from stays.
    private void ResolveZone()
    {
        Vector3 position = BallCenter;
        int resolved = shotStartZone;
        for (int i = furthestZone; i >= 0; i--)
        {
            if (route[i] && route[i].HorizontalDistance(position) <= rollbackMargin)
            {
                resolved = i;
                break;
            }
        }
        activeZone = furthestZone = shotStartZone = resolved;
    }

    private Vector3 DirectionToTarget(Vector3 from, out float distance)
    {
        Vector3 delta = TargetPosition - from;
        delta.y = 0f;
        distance = delta.magnitude;
        return distance > .001f ? delta / distance : Vector3.forward;
    }

    private void AngleLimits(float distance, out float minimum, out float maximum)
    {
        if (!InHoleZone && route[activeZone] is GolfAimZone zone && zone)
        {
            minimum = zone.MinimumAngle;
            maximum = zone.MaximumAngle;
            return;
        }

        minimum = maximum = Mathf.Lerp(nearAngle, farAngle, Mathf.InverseLerp(nearDistance, farDistance, distance));
    }

    private Vector3 IntendedDirection() => DirectionFromAngle(aimAngle);

    private Vector3 DirectionFromAngle(float angle)
    {
        Vector3 forward = DirectionToTarget(ball.position, out _);
        return Quaternion.AngleAxis(angle, Vector3.up) * forward;
    }

    private Vector3 AimDirection() => RecoverFromWall(IntendedDirection(), aimSide);

    private Vector3 RecoverFromWall(Vector3 direction, float side)
    {
        if (wallRecoveryDistance <= 0f)
            return direction;

        PhysicsScene scene = gameObject.scene.GetPhysicsScene();
        Vector3 center = BallCenter;
        float radius = Radius * .85f;
        if (WallClearance(scene, center, radius, direction) >= wallRecoveryDistance)
            return direction;

        Vector3 escape = -direction;
        float clearance = WallClearance(scene, center, radius, escape);
        if (clearance >= wallRecoveryDistance)
            return escape;

        Vector3 best = escape;
        for (int i = 0; i < 2; i++)
        {
            float turn = i == 0 ? 50f : -50f;
            Vector3 candidate = Quaternion.AngleAxis(side * turn, Vector3.up) * escape;
            float candidateClearance = WallClearance(scene, center, radius, candidate);
            if (candidateClearance >= wallRecoveryDistance)
                return candidate;
            if (candidateClearance > clearance)
            {
                best = candidate;
                clearance = candidateClearance;
            }
        }
        return best;
    }

    private float WallClearance(PhysicsScene scene, Vector3 center, float radius, Vector3 direction)
    {
        int count = scene.SphereCast(center, radius, direction, aimHits, wallRecoveryDistance,
            Physics.AllLayers, QueryTriggerInteraction.Ignore);
        float clearance = wallRecoveryDistance;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = aimHits[i];
            Collider surface = hit.collider;
            if (surface.attachedRigidbody == ball || Physics.GetIgnoreLayerCollision(gameObject.layer, surface.gameObject.layer)
                || Physics.GetIgnoreCollision(sphere, surface))
                continue;

            // Placeable objects (ramp, spring, fan) have their own Rigidbody. Only static walls
            // should turn the aim around; the ball keeps its normal aim when facing an object.
            if (surface.attachedRigidbody)
                continue;

            if (hit.normal.y < .5f && Vector3.Dot(direction, hit.normal) < -.45f)
                clearance = Mathf.Min(clearance, hit.distance);
        }
        return clearance;
    }

    private static float RandomSide() => UnityEngine.Random.value < .5f ? -1f : 1f;

    private void SetAim(float angle)
    {
        aimAngle = angle;
        if (angle != 0f)
            aimSide = Mathf.Sign(angle);
    }

    private bool WouldEndInHole(float angle)
    {
        float side = angle < 0f ? -1f : angle > 0f ? 1f : aimSide;
        Vector3 direction = RecoverFromWall(DirectionFromAngle(angle), side);
        return prediction.EndsInHole(direction, motion, playableLayers, Radius, holeCapture, nearMissMargin);
    }

    private bool TryAim(float angle)
    {
        if (WouldEndInHole(angle))
            return false;
        SetAim(angle);
        return true;
    }

    // Runs once each time the ball comes to rest (and after a respawn). Objects moved afterwards
    // change the trajectory guide but never this aim, so the player can still steer the ball in.
    private void ChooseAim()
    {
        aimPending = false;
        aimSide = RandomSide();
        DirectionToTarget(ball.position, out float distance);
        AngleLimits(distance, out float minimum, out float maximum);
        float firstPick = openingShot ? 0f
            : aimSide * Mathf.Lerp(minimum, maximum, UnityEngine.Random.value);
        SetAim(firstPick);
        if (!avoidHole)
            return;

        prediction ??= new GolfShotPrediction(ball, spring, fan);
        Physics.SyncTransforms();

        if (openingShot)
        {
            if (!WouldEndInHole(0f))
                return;
        }
        else if (InHoleZone && !WouldEndInHole(0f))
        {
            // Even a straight shot can't reach the hole: aim anywhere inside the spread.
            for (int i = 0; i < randomAttempts; i++)
            {
                if (TryAim(UnityEngine.Random.Range(-maximum, maximum)))
                    return;
            }
        }
        else
        {
            // A side and an angle between the limits, as usual, but never one that ends in the hole.
            // The second try is the same angle on the other side; later tries are new random picks.
            int attempts = maximum - minimum < .01f ? 2 : randomAttempts;
            for (int i = 0; i < attempts; i++)
            {
                float angle = i == 0 ? firstPick : i == 1 ? -firstPick
                    : RandomSide() * Mathf.Lerp(minimum, maximum, UnityEngine.Random.value);
                if (TryAim(angle))
                    return;
            }
        }

        // Every aim inside the limits ends in the hole: turn further away until one misses.
        float startAngle = openingShot ? 0f : maximum;
        for (float angle = startAngle + escapeStep; angle <= escapeLimit; angle += escapeStep)
        {
            float side = RandomSide();
            if (TryAim(side * angle) || TryAim(-side * angle))
                return;
        }

        // Nothing misses: keep the first pick.
        SetAim(firstPick);
    }

    private void FixedUpdate()
    {
        if (contacts.InvalidContact && gizmo.Respawn(ball))
            return;

        TrackZones();

        if (IsShooting)
        {
            if (motion.Advance(ball, contacts.SupportNormal, Radius, Time.fixedDeltaTime, ref slowTime,
                    holeCapture, ref captureState) && springState?.IsMoving != true)
            {
                ball.linearVelocity = Vector3.zero;
                ball.angularVelocity = Vector3.zero;
                ball.Sleep();
                Prepare();
            }
            else if (ball.IsSleeping())
            {
                ball.WakeUp();
            }
        }
        if (springState?.Step(ball, sphere, Radius, Time.fixedDeltaTime) == true)
            Physics.SyncTransforms();
        bool springMoving = springState?.IsMoving == true;
        if (springMoving && !springWasMoving)
            SpringTriggered?.Invoke(springState.ImpactSpeed);
        springWasMoving = springMoving;
        if (IsShooting && fan)
            fan.Apply(ball, fan.Airflow);
        contacts.Clear();
    }

    // The shoot key acts like a click on the Shoot button: ignored while a tutorial panel, menu or the
    // victory screen is up (the button cannot be clicked then either).
    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || shootKey == Key.None || !keyboard[shootKey].wasPressedThisFrame)
            return;
        if (gizmo.IsPaused || !shootButton || !shootButton.isActiveAndEnabled || !shootButton.interactable)
            return;

        RequestShot();
    }

    private void LateUpdate()
    {
        if (HasWon)
            return;

        bool placementBusy = PlacementBusy;
        shootButton.SetBlockedFeedback(placementBusy, blockedColor);
        shootButton.interactable = !IsShooting && Time.timeScale > 0f;

        guideDirty |= wasPlacementBusy != placementBusy || gizmo.HasPendingTransfer;
        wasPlacementBusy = placementBusy;
        if (IsShooting || springState?.IsMoving == true)
            return;
        if (Time.timeScale <= 0f)
            return;
        if (gizmo.HasPendingTransfer)
        {
            trajectoryGuide.HoldForPlacement();
            return;
        }
        if (aimPending)
            ChooseAim();

        float maxLength = trajectoryGuide.MaxLength;
        if (!guideDirty && maxLength == lastMaxLength && (ball.position - lastBallPosition).sqrMagnitude <= .000001f &&
            (IntendedDirection() - lastAim).sqrMagnitude <= .000001f && !prediction.GeometryChanged())
            return;

        prediction ??= new GolfShotPrediction(ball, spring, fan);
        Physics.SyncTransforms();
        var points = prediction.Simulate(AimDirection(), motion, playableLayers, Radius, maxLength, holeCapture);
        trajectoryGuide.Show(points);
        lastBallPosition = ball.position;
        lastAim = IntendedDirection();
        lastMaxLength = maxLength;
        guideDirty = false;
    }

    private void OnBodyRespawned(Rigidbody body)
    {
        guideDirty = true;
        if (body == ball || (spring && body == spring.GetComponent<Rigidbody>()))
            springState?.Reset();
        if (body == ball)
        {
            contacts.Clear();
            activeZone = furthestZone = shotStartZone = 0;
            openingShot = true;
            snapTracking = true;
            Prepare();
            FocusCameraOnBall();
        }
    }

    private void FocusCameraOnBall()
    {
        if (!cameraController && Camera.main)
            Camera.main.TryGetComponent(out cameraController);
        if (cameraController)
            cameraController.FocusOn(BallCenter);
    }

    private void SetShooting(bool value)
    {
        IsShooting = value;
        if (fan)
            fan.SetRunning(value);
    }

    private void Prepare()
    {
        SetShooting(false);
        ResolveZone();
        if (HasWon)
            return;

        gizmo.SetShotInputBlocked(false);
        aimPending = true;
        guideDirty = true;
    }

    private void LockAfterVictory()
    {
        gizmo.SetShotInputBlocked(true);
        shootButton.interactable = false;
        trajectoryGuide.Hide();
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        CompareFunction depth = Handles.zTest;
        using var scope = new Handles.DrawingScope(Color.white);
        Handles.zTest = CompareFunction.Always;
        DrawRouteGizmos();
        DrawAimGizmos();
        Handles.zTest = depth;
    }

    private void DrawRouteGizmos()
    {
        DrawZoneGizmo(startZone, "Start", Color.green);

        Color[] areaColors = { Color.cyan, new(.3f, .55f, 1f), new(.65f, .45f, 1f) };
        for (int i = 0; i < (areas?.Length ?? 0); i++)
        {
            DrawZoneGizmo(areas[i], $"Area {i + 1}", areaColors[i % areaColors.Length]);
        }

        if (holeZone)
            holeZone.DrawBounds(Color.magenta, "Hole Zone");

        if (rollbackMargin > 0f)
        {
            foreach (GolfZone zone in BuildRoute())
            {
                if (zone)
                    zone.DrawMargin(rollbackMargin, new Color(1f, 1f, 1f, .4f));
            }
        }

        if (!holeTarget)
            return;

        Vector3 hole = holeTarget.position;
        Handles.color = Color.magenta;
        Handles.SphereHandleCap(0, hole, Quaternion.identity, .2f, EventType.Repaint);
        Handles.DrawWireDisc(hole, Vector3.up, .35f);
        Handles.Label(hole + Vector3.up * .35f, "Hole Target");

        Handles.color = new Color(1f, 0f, 1f, .5f);
        Handles.DrawWireDisc(hole, Vector3.up, nearDistance);
        Handles.DrawWireDisc(hole, Vector3.up, farDistance);
        Handles.Label(hole + Vector3.forward * nearDistance, $"{nearAngle:0.#}\u00b0 within {nearDistance:0.#} m");
        Handles.Label(hole + Vector3.forward * farDistance, $"{farAngle:0.#}\u00b0 beyond {farDistance:0.#} m");

        DrawCoursePath(hole);
    }

    private void DrawCoursePath(Vector3 hole)
    {
        Handles.color = Color.white;
        GolfZone previous = null;
        foreach (GolfZone zone in BuildRoute())
        {
            if (!zone)
                continue;
            if (previous)
                DrawPathSegment(previous.Center, zone.Center);
            previous = zone;
        }

        if (!previous)
            return;

        DrawPathSegment(previous.Center, hole);
        if (startZone)
            Handles.Label(startZone.Center + Vector3.down * .2f, "Course path");
    }

    private static void DrawPathSegment(Vector3 from, Vector3 to)
    {
        Handles.DrawDottedLine(from, to, 5f);
        DrawArrowHead(from, to);
    }

    private static void DrawZoneGizmo(GolfAimZone zone, string label, Color color)
    {
        if (!zone)
            return;

        zone.DrawBounds(color, label);
        if (!zone.AimMarker)
        {
            Handles.color = Color.red;
            Handles.Label(zone.Center, $"{label}: no Aim Marker assigned");
            return;
        }

        Vector3 center = zone.Center;
        Vector3 marker = zone.AimMarker.position;
        Handles.color = color;
        Handles.DrawLine(center, marker, 2f);
        DrawArrowHead(center, marker);
        Handles.SphereHandleCap(0, marker, Quaternion.identity, .25f, EventType.Repaint);
        Handles.DrawWireDisc(marker, Vector3.up, .3f);
        Handles.Label(marker + Vector3.up * .3f, $"{label} marker");

        Vector3 forward = marker - center;
        forward.y = 0f;
        if (forward.sqrMagnitude <= .000001f)
            return;

        forward.Normalize();
        float minimum = zone.MinimumAngle;
        float maximum = zone.MaximumAngle;
        Handles.color = new Color(color.r, color.g, color.b, .25f);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 inner = Quaternion.AngleAxis(side * minimum, Vector3.up) * forward;
            Handles.DrawSolidArc(center, Vector3.up, inner, side * (maximum - minimum), 1f);
        }
        Handles.color = color;
        Handles.Label(center + forward, $"{minimum:0.#} to {maximum:0.#}\u00b0");
    }

    private static void DrawArrowHead(Vector3 from, Vector3 to)
    {
        Vector3 direction = to - from;
        if (direction.sqrMagnitude > .000001f)
            Handles.ConeHandleCap(0, Vector3.Lerp(from, to, .75f), Quaternion.LookRotation(direction), .25f,
                EventType.Repaint);
    }

    private void DrawAimGizmos()
    {
        bool playing = Application.isPlaying;
        if (!holeTarget || (playing ? !ball || route == null : !startZone || !startZone.AimMarker))
            return;

        if (!playing)
            route = BuildRoute();

        Vector3 origin = playing ? ball.position : transform.position;
        Vector3 forward = DirectionToTarget(origin, out float distance);
        float length = Mathf.Clamp(distance, 1f, 3f);
        string targetName = InHoleZone ? "Hole" : activeZone == 0 ? "Start marker" : $"Area {activeZone} marker";

        Handles.color = Color.yellow;
        Handles.DrawLine(origin, TargetPosition, 3f);
        Handles.Label(origin + forward * length, $"Current target: {targetName}");

        if (!playing || !openingShot)
        {
            AngleLimits(distance, out float minimum, out float maximum);
            Handles.color = new Color(1f, .55f, 0f);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 inner = Quaternion.AngleAxis(side * minimum, Vector3.up) * forward;
                Vector3 outer = Quaternion.AngleAxis(side * maximum, Vector3.up) * forward;
                Handles.DrawLine(origin, origin + inner * length, 1.5f);
                Handles.DrawLine(origin, origin + outer * length, 1.5f);
                Handles.DrawWireArc(origin, Vector3.up, inner, side * (maximum - minimum), length);
            }
            string limits = InHoleZone ? $"{minimum:0.#}\u00b0" : $"{minimum:0.#} to {maximum:0.#}\u00b0";
            Handles.Label(origin + Quaternion.AngleAxis(maximum, Vector3.up) * forward * length,
                playing ? $"Random limits: {limits}" : $"After opening shot: {limits}");
        }

        if (playing && IsShooting)
        {
            string reached = furthestZone == route.Length - 1 ? "Hole Zone"
                : furthestZone == 0 ? "Start" : $"Area {furthestZone}";
            Handles.color = Color.white;
            Handles.Label(origin + Vector3.up * .6f, $"Furthest reached: {reached}");
        }

        if (!playing || IsShooting || HasWon)
            return;

        Vector3 shot = AimDirection();
        Handles.color = Color.red;
        Handles.DrawLine(origin, origin + shot * length, 5f);
        Handles.Label(origin + shot * length * .6f, openingShot ? "Next shot (opening)" : "Next shot");
    }
#endif
}