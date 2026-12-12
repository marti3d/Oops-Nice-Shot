using System;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine.Rendering;
#endif

[RequireComponent(typeof(Rigidbody))]
public sealed class GolfSpring : MonoBehaviour
{
    [SerializeField] private Transform visual;
    [Tooltip("Unit-scale parent of the deforming spring body. Its local +Z points toward the moving end.")]
    [SerializeField] private Transform compressionFrame;
    [Tooltip("Fixed end of the spring. Keep this marker outside the compression frame.")]
    [SerializeField] private Transform fixedPivot;
    [Tooltip("Center of the exposed contact surface. Place it under Moving Plate, or under Compression Frame when no plate is assigned.")]
    [SerializeField] private Transform contactFace;
    [Tooltip("Collider on the moving plate when assigned. It can share the plate's object with its renderer.")]
    [SerializeField] private Collider contactCollider;
    [Tooltip("Optional rigid base. Keep it outside the compression frame and moving plate.")]
    [SerializeField] private Transform basePlate;
    [Tooltip("Optional rigid contact plate. Make it a sibling of Compression Frame and put its pivot where the spring joins the plate.")]
    [SerializeField] private Transform movingPlate;
    [SerializeField, Min(0f)] private float maxCompression = .65f;
    [SerializeField, Min(.01f)] private float compressionPerSpeed = .075f;
    [SerializeField, Min(.02f)] private float compressionTime = .08f;
    [SerializeField, Min(.02f)] private float extensionTime = .10f;
    [SerializeField, Range(0f, 1f)] private float restitution = .8f;
    [SerializeField, Range(0f, 1f)] private float minimumAlignment = .65f;
    [SerializeField, Min(0f)] private float faceTolerance = .08f;

    internal Transform Frame => compressionFrame;
    internal Transform Pivot => fixedPivot;
    internal Transform Face => contactFace;
    internal Collider Surface => contactCollider;
    internal Transform MovingPlate => movingPlate;
    internal int SettingsHash => HashCode.Combine(
        HashCode.Combine(compressionFrame, fixedPivot, contactFace, contactCollider, basePlate, movingPlate, isActiveAndEnabled),
        maxCompression, compressionPerSpeed, compressionTime, extensionTime, restitution, minimumAlignment, faceTolerance);

    internal bool IsConfigured
    {
        get
        {
            if (!Frame || !Frame.parent || !Frame.IsChildOf(transform) || !Pivot || !Face || !Surface)
                return false;

            if (movingPlate && (movingPlate == Frame || movingPlate.parent != Frame.parent ||
                Pivot.IsChildOf(movingPlate)))
                return false;

            if (basePlate && (!basePlate.IsChildOf(transform) || basePlate.IsChildOf(Frame) ||
                (movingPlate && (basePlate.IsChildOf(movingPlate) || movingPlate.IsChildOf(basePlate)))))
                return false;

            Transform contactBranch = movingPlate ? movingPlate : Frame;
            return !Pivot.IsChildOf(Frame) && Face.IsChildOf(contactBranch) &&
                Surface.transform.IsChildOf(contactBranch) && Surface.attachedRigidbody == GetComponent<Rigidbody>();
        }
    }

    internal State CreateState() => IsConfigured ? new(this, Frame, Pivot, Face, Surface, movingPlate) : null;

#if UNITY_EDITOR
    private void OnDrawGizmos() => DrawSceneGizmos();

    public void DrawSceneGizmos()
    {
        CompareFunction depth = Handles.zTest;
        using var scope = new Handles.DrawingScope(Handles.color);
        Handles.zTest = CompareFunction.Always;
        try
        {
            if (fixedPivot && contactFace)
            {
                Handles.color = Color.white;
                Handles.DrawDottedLine(fixedPivot.position, contactFace.position, 4f);
            }

            if (fixedPivot)
            {
                Handles.color = new Color(.53f, 1f, .12f);
                Handles.SphereHandleCap(0, fixedPivot.position, Quaternion.identity, .21f, EventType.Repaint);
                Handles.Label(fixedPivot.position + Vector3.down * .2f, "Spring pivot");
            }

            if (!contactFace || !compressionFrame)
            {
                Handles.color = Color.red;
                Handles.Label(transform.position, "Spring: assign Compression Frame and Contact Face");
                return;
            }

            Vector3 face = contactFace.position;
            Vector3 axis = compressionFrame.forward;
            Vector3 right = compressionFrame.right * .25f;
            Vector3 up = compressionFrame.up * .25f;
            Color pink = new(1f, .28f, .43f);

            if (fixedPivot && !Application.isPlaying)
            {
                Vector3 end = movingPlate ? movingPlate.position : face;
                float restLength = Mathf.Max(0f, Vector3.Dot(end - fixedPivot.position, axis));
                float travel = Mathf.Min(maxCompression, restLength * .95f);
                Vector3 limit = face - axis * travel;
                Color amber = new(1f, .76f, .06f);
                Color amberFill = new(amber.r, amber.g, amber.b, .08f);
                DrawShadedTube(face, limit, right, up, amberFill);
                Handles.color = amberFill;
                Handles.DrawSolidDisc(limit, axis, .25f);
                Handles.color = amber;
                Handles.DrawLine(face, limit, 4f);
                Handles.DrawWireDisc(limit, axis, .25f, 3f);
                Handles.Label(limit + Vector3.up * .3f, $"Max compression {travel:0.##}");
            }

            float hitAngle = Mathf.Acos(Mathf.Clamp01(minimumAlignment)) * Mathf.Rad2Deg;
            Handles.color = new Color(pink.r, pink.g, pink.b, .1f);
            Vector3 frameUp = compressionFrame.up;
            Vector3 frameRight = compressionFrame.right;
            Handles.DrawSolidArc(face, frameUp, Quaternion.AngleAxis(-hitAngle, frameUp) * axis, hitAngle * 2f, .6f);
            Handles.DrawSolidArc(face, frameRight, Quaternion.AngleAxis(-hitAngle, frameRight) * axis,
                hitAngle * 2f, .6f);

            Handles.color = new Color(pink.r, pink.g, pink.b, .18f);
            Handles.DrawSolidDisc(face, axis, .25f);
            Handles.color = pink;
            Handles.DrawWireDisc(face, axis, .25f, 3.5f);
            Handles.DrawLine(face - right, face + right, 3f);
            Handles.DrawLine(face - up, face + up, 3f);

            Vector3 tip = face + axis * .75f;
            Handles.DrawLine(face, tip, 4f);
            Handles.ConeHandleCap(0, tip, Quaternion.LookRotation(axis), .22f, EventType.Repaint);
            Handles.Label(tip + Vector3.up * .2f, $"Spring push (hit within {hitAngle:0}\u00b0)");
        }
        finally
        {
            Handles.zTest = depth;
        }
    }

    private static void DrawShadedTube(Vector3 from, Vector3 to, Vector3 right, Vector3 up, Color color)
    {
        const int segments = 24;
        var face = new Vector3[4];
        Handles.color = Color.white;
        for (int i = 0; i < segments; i++)
        {
            float a = i * Mathf.PI * 2f / segments;
            float b = (i + 1) * Mathf.PI * 2f / segments;
            Vector3 first = right * Mathf.Cos(a) + up * Mathf.Sin(a);
            Vector3 second = right * Mathf.Cos(b) + up * Mathf.Sin(b);
            face[0] = from + first;
            face[1] = from + second;
            face[2] = to + second;
            face[3] = to + first;
            Handles.DrawSolidRectangleWithOutline(face, color, Color.clear);
        }
    }
#endif

    internal sealed class State
    {
        private readonly GolfSpring settings;
        private readonly Transform frame, pivot, face, plate;
        private readonly Collider surface;
        private readonly RaycastHit[] sweepHits = new RaycastHit[16];
        private readonly Vector3 restPosition, restScale, plateRestPosition;
        private Vector3 incomingVelocity;
        private float time, travel, incomingSpeed, depth;
        private bool pending, active, latched, touching;

        internal bool IsMoving => pending || active;
        internal float ImpactSpeed => incomingSpeed;

        internal State(GolfSpring settings, Transform frame, Transform pivot, Transform face, Collider surface, Transform plate)
        {
            this.settings = settings;
            this.frame = frame;
            this.pivot = pivot;
            this.face = face;
            this.surface = surface;
            this.plate = plate;
            plateRestPosition = plate ? plate.localPosition : Vector3.zero;
            restPosition = frame.localPosition;
            restScale = frame.localScale;
        }

        internal void Record(Collision collision)
        {
            if (collision.collider != surface)
                return;

            touching = true;
            if (active || pending || latched || !settings.isActiveAndEnabled)
                return;

            Vector3 axis = frame.forward;
            float axialSpeed = -Vector3.Dot(incomingVelocity, axis);
            if (axialSpeed <= .001f || axialSpeed < incomingVelocity.magnitude * settings.minimumAlignment)
                return;

            for (int i = 0; i < collision.contactCount; i++)
            {
                ContactPoint contact = collision.GetContact(i);
                if (Vector3.Dot(contact.normal, axis) >= settings.minimumAlignment &&
                    Mathf.Abs(Vector3.Dot(contact.point - face.position, axis)) <= settings.faceTolerance)
                {
                    incomingSpeed = axialSpeed;
                    pending = true;
                    break;
                }
            }
        }

        private void Sweep(Rigidbody ball, SphereCollider sphere, float radius, float step)
        {
            Vector3 axis = frame.forward;
            Vector3 velocity = ball.linearVelocity;
            float speed = velocity.magnitude;
            float axialSpeed = -Vector3.Dot(velocity, axis);
            if (speed <= .001f || axialSpeed <= .001f || axialSpeed < speed * settings.minimumAlignment)
                return;

            Vector3 direction = velocity / speed;
            Vector3 center = ball.position + sphere.transform.TransformVector(sphere.center);
            var scene = ball.gameObject.scene.GetPhysicsScene();
            int count = scene.SphereCast(center, radius, direction, sweepHits, speed * step,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            RaycastHit hit = default;
            for (int i = 0; i < count; i++)
            {
                RaycastHit candidate = sweepHits[i];
                Collider other = candidate.collider;
                if (candidate.distance >= nearest || candidate.distance <= 0f || other.attachedRigidbody == ball ||
                    Physics.GetIgnoreLayerCollision(sphere.gameObject.layer, other.gameObject.layer) ||
                    Physics.GetIgnoreCollision(sphere, other) || Vector3.Dot(direction, candidate.normal) >= -.01f)
                    continue;
                nearest = candidate.distance;
                hit = candidate;
            }
            if (hit.collider != surface || Vector3.Dot(hit.normal, axis) < settings.minimumAlignment ||
                Mathf.Abs(Vector3.Dot(hit.point - face.position, axis)) > settings.faceTolerance)
                return;

            ball.position += Vector3.Project(direction * hit.distance, axis);
            incomingVelocity = velocity;
            incomingSpeed = axialSpeed;
            pending = true;
        }

        internal bool Step(Rigidbody ball, SphereCollider sphere, float radius, float step)
        {
            if (!settings.isActiveAndEnabled)
            {
                Reset();
                return false;
            }

            if (!surface.enabled || !surface.gameObject.activeInHierarchy || !surface.attachedRigidbody.detectCollisions)
            {
                Reset();
                return false;
            }

            if (!active && !pending && !latched)
                Sweep(ball, sphere, radius, step);

            Vector3 axis = frame.forward;
            Transform springEnd = plate ? plate : face;
            if (pending)
            {
                float length = Vector3.Dot(springEnd.position - pivot.position, axis);
                travel = Mathf.Min(incomingSpeed * settings.compressionPerSpeed,
                    settings.maxCompression, length * .95f);
                pending = false;
                active = travel > 0f;
                latched = true;
                time = 0f;
                if (active)
                    ball.linearVelocity = Vector3.ProjectOnPlane(incomingVelocity, axis);
            }
            else if (!touching && !active)
            {
                latched = false;
            }
            touching = false;

            bool moved = active;
            if (active)
            {
                float down = Mathf.Max(.001f, settings.compressionTime);
                float up = Mathf.Max(.001f, settings.extensionTime);
                time = time < down ? Mathf.Min(down, time + step) : Mathf.Min(down + up, time + step);
                if (time >= down + up - .000001f)
                    time = down + up;
                active = time < down + up;
                float nextDepth = active ? travel * (time <= down ? time / down : 1f - (time - down) / up) : 0f;
                ball.position += axis * (depth - nextDepth);
                float factor = 1f - nextDepth / (Vector3.Dot(springEnd.position - pivot.position, axis) + depth);
                Vector3 anchor = frame.parent.InverseTransformPoint(pivot.position);
                Vector3 localAxis = frame.parent.InverseTransformDirection(axis);
                frame.localPosition = restPosition + Vector3.Project(anchor - restPosition, localAxis) * (1f - factor);
                frame.localScale = new Vector3(restScale.x, restScale.y, restScale.z * factor);
                if (plate)
                    plate.localPosition = plateRestPosition - frame.parent.InverseTransformVector(axis * nextDepth);
                depth = nextDepth;

                Vector3 lateral = Vector3.ProjectOnPlane(ball.linearVelocity, axis);
                float rebound = Mathf.Min(incomingSpeed, travel / Mathf.Max(.001f, settings.compressionPerSpeed)) * settings.restitution;
                ball.linearVelocity = active ? lateral : lateral + axis * rebound;
                ball.WakeUp();
            }
            incomingVelocity = ball.linearVelocity;
            return moved;
        }

        internal void Reset()
        {
            if (depth > 0f && frame)
            {
                frame.localPosition = restPosition;
                frame.localScale = restScale;
                if (plate)
                    plate.localPosition = plateRestPosition;
            }
            pending = active = latched = touching = false;
            incomingVelocity = Vector3.zero;
            depth = 0f;
        }
    }
}