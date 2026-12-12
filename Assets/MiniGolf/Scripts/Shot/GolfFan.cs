using System;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine.Rendering;
#endif

public sealed class GolfFan : MonoBehaviour
{
    [Header("Visual")]
    [SerializeField] private Transform visual;
    [Tooltip("Visual-only rotor. Keep physics colliders on a separate branch.")]
    [SerializeField] private Transform blades;
    [Tooltip("Local offset from the imported pivot to the center of the rotor.")]
    [SerializeField] private Vector3 bladeCenter;
    [Tooltip("Axis in the blade object's local coordinates.")]
    [SerializeField] private Vector3 bladeAxis = Vector3.forward;
    [Tooltip("Signed revolutions per minute. Change the sign to reverse the rotation.")]
    [SerializeField] private float bladeRpm = 360f;
    [SerializeField, Min(.01f)] private float spinUpTime = .4f;
    [SerializeField, Min(.01f)] private float spinDownTime = .65f;

    [Header("Airflow")]
    [Tooltip("Outlet center. Local +Z points in the direction of the push.")]
    [SerializeField] private Transform airflow;
    [SerializeField, Min(0f)] private float radius = 1f;
    [SerializeField, Min(0f)] private float length = 5f;
    [SerializeField, Min(0f)] private float force = 9f;

    private bool running;
    private float spin;
    private bool HasBladeAxis => blades && blades != transform && blades.IsChildOf(transform) &&
        (!airflow || !airflow.IsChildOf(blades)) && bladeAxis.sqrMagnitude > .000001f;

    internal void SetRunning(bool value) => running = value;

    private void Update()
    {
        float deltaTime = Time.deltaTime;
        if (!HasBladeAxis || deltaTime <= 0f || (!running && spin <= 0f))
            return;

        float previousSpeed = Mathf.SmoothStep(0f, 1f, spin);
        float duration = running ? spinUpTime : spinDownTime;
        spin = Mathf.MoveTowards(spin, running ? 1f : 0f, deltaTime / Mathf.Max(.01f, duration));
        float speed = (previousSpeed + Mathf.SmoothStep(0f, 1f, spin)) * .5f;

        Vector3 offset = Vector3.Scale(bladeCenter, blades.localScale);
        Vector3 center = blades.localPosition + blades.localRotation * offset;
        Quaternion rotation = blades.localRotation *
            Quaternion.AngleAxis(bladeRpm * 6f * speed * deltaTime, bladeAxis.normalized);
        blades.SetLocalPositionAndRotation(center - rotation * offset, rotation);
    }

    internal Transform Airflow => airflow;
    internal int SettingsHash => HashCode.Combine(airflow, radius, length, force, isActiveAndEnabled);

    internal void Apply(Rigidbody ball, Transform origin)
    {
        if (isActiveAndEnabled && Contains(ball.worldCenterOfMass, origin))
            ball.AddForce(origin.forward * force, ForceMode.Force);
    }

    internal bool Contains(Vector3 point, Transform origin)
    {
        if (!origin)
            return false;

        Vector3 axis = origin.forward;
        Vector3 offset = point - origin.position;
        float axial = Vector3.Dot(offset, axis);
        return axial >= 0f && axial <= length && (offset - axis * axial).sqrMagnitude <= radius * radius;
    }

#if UNITY_EDITOR
    private void OnDrawGizmos() => DrawSceneGizmos();

    public void DrawSceneGizmos()
    {
        CompareFunction depth = Handles.zTest;
        using var scope = new Handles.DrawingScope(Handles.color);
        Handles.zTest = CompareFunction.Always;
        try
        {
            if (HasBladeAxis)
            {
                Vector3 axis = blades.TransformDirection(bladeAxis.normalized);
                Vector3 center = blades.TransformPoint(bladeCenter);
                Handles.color = new Color(1f, .65f, .2f, .15f);
                Handles.DrawSolidDisc(center, axis, .13f);
                Handles.color = new Color(1f, .65f, .2f);
                Handles.DrawWireDisc(center, axis, .13f, 3f);
                Handles.DrawLine(center - axis * .30f, center + axis * .30f, 3f);
                Handles.Label(center + Vector3.up * .2f, "Fan rotor");
            }

            if (!airflow)
            {
                Handles.color = Color.red;
                Handles.Label(transform.position, "Fan: no Airflow assigned");
                return;
            }

            Color color = new(.05f, .96f, 1f);
            Color fill = new(color.r, color.g, color.b, .05f);
            Vector3 axisOut = airflow.forward;
            Vector3 start = airflow.position;
            Vector3 end = start + axisOut * length;
            Vector3 right = airflow.right * radius;
            Vector3 up = airflow.up * radius;
            DrawShadedTube(start, end, right, up, fill);
            Handles.color = fill;
            Handles.DrawSolidDisc(start, axisOut, radius);
            Handles.DrawSolidDisc(end, axisOut, radius);

            Handles.color = color;
            Handles.DrawWireDisc(start, axisOut, radius, 3f);
            Handles.DrawWireDisc(end, axisOut, radius, 3f);
            Handles.DrawLine(start + right, end + right, 2f);
            Handles.DrawLine(start - right, end - right, 2f);
            Handles.DrawLine(start + up, end + up, 2f);
            Handles.DrawLine(start - up, end - up, 2f);
            Handles.DrawLine(start, end, 3f);
            Handles.SphereHandleCap(0, start, Quaternion.identity, .18f, EventType.Repaint);
            for (int i = 1; i <= 3; i++)
            {
                Vector3 point = Vector3.Lerp(start, end, i * .25f);
                Handles.color = new Color(color.r, color.g, color.b, .35f);
                Handles.DrawWireDisc(point, axisOut, radius, 1f);
                Handles.color = color;
                if (length > 0f)
                    Handles.ConeHandleCap(0, point, Quaternion.LookRotation(axisOut), .25f, EventType.Repaint);
            }

            Handles.Label(start + Vector3.up * .3f, "Fan airflow");
            Handles.Label(end + Vector3.up * .3f, $"Force {force:0.#}, length {length:0.#}, radius {radius:0.#}");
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
}