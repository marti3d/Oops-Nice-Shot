using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[DefaultExecutionOrder(110)]
public sealed class GolfTrajectoryGuide : MonoBehaviour
{
    [SerializeField] private Camera viewCamera;
    [SerializeField] private Material material;
    [SerializeField, Min(.01f)] private float maxLength = 6f;
    [SerializeField, Min(.01f)] private float fadeLength = 2f;
    [SerializeField, Min(.001f)] private float width = .075f;
    [SerializeField] private Color color = new(1f, 1f, 1f, .95f);
    [SerializeField, Min(.01f)] private float transitionTime = .28f;
    [SerializeField, Range(.3f, 1f)] private float placementOpacity = .7f;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private readonly List<Vector3> path = new();
    private readonly List<float> distances = new();
    private readonly List<Vector3> outgoingPath = new();
    private readonly List<float> outgoingDistances = new();
    private readonly List<Vector3> vertices = new();
    private readonly List<Color> colors = new();
    private readonly List<Vector2> uv = new();
    private readonly List<int> indices = new();
    private Mesh mesh;
    private Mesh outgoingMesh;
    private MaterialPropertyBlock drawProperties;
    private bool visible;
    private bool dirty;
    private bool holding;
    private float opacity = 1f;
    private float transitionElapsed;
    private float outgoingOpacity;
    private Vector3 lastCameraPosition;
    private Quaternion lastCameraRotation;

    internal float MaxLength => maxLength;

    private void Awake() => drawProperties = new MaterialPropertyBlock();

    internal void Show(IReadOnlyList<Vector3> points)
    {
        bool released = holding;
        holding = false;
        if (released && visible)
        {
            outgoingPath.Clear();
            outgoingPath.AddRange(path);
            outgoingDistances.Clear();
            outgoingDistances.AddRange(distances);
        }

        path.Clear();
        distances.Clear();
        visible = points.Count > 1;
        if (visible)
            CopyPath(points);
        if (released)
        {
            if (SamePath())
            {
                outgoingPath.Clear();
            }
            else
            {
                transitionElapsed = 0f;
                outgoingOpacity = opacity;
            }
        }
        if (!released && !visible)
            outgoingPath.Clear();
        dirty = true;
    }

    private void CopyPath(IReadOnlyList<Vector3> points)
    {
        float length = 0f;
        for (int i = 1; i < points.Count; i++)
            length += Vector3.Distance(points[i - 1], points[i]);

        float fadeStart = Mathf.Max(0f, length - fadeLength);
        AddPoint(points[0], 0f);
        float distance = 0f;
        for (int i = 1; i < points.Count; i++)
        {
            float segment = Vector3.Distance(points[i - 1], points[i]);
            if (distance < fadeStart && distance + segment > fadeStart)
                AddPoint(Vector3.Lerp(points[i - 1], points[i], (fadeStart - distance) / segment), fadeStart);
            distance += segment;
            AddPoint(points[i], distance);
        }
    }

    private bool SamePath()
    {
        if (path.Count != outgoingPath.Count)
            return false;
        for (int i = 0; i < path.Count; i++)
            if ((path[i] - outgoingPath[i]).sqrMagnitude > .0004f)
                return false;
        return true;
    }

    private void AddPoint(Vector3 point, float distance)
    {
        path.Add(point);
        distances.Add(distance);
    }

    internal void HoldForPlacement() => holding = true;

    internal void Hide()
    {
        visible = false;
        holding = false;
        opacity = 1f;
        outgoingPath.Clear();
    }

    private void LateUpdate()
    {
        if ((!visible && outgoingPath.Count == 0) || !viewCamera || !material)
            return;

        opacity = Mathf.MoveTowards(opacity, holding ? placementOpacity : 1f, Time.deltaTime / transitionTime);
        Transform view = viewCamera.transform;
        if (dirty || view.position != lastCameraPosition || view.rotation != lastCameraRotation)
        {
            lastCameraPosition = view.position;
            lastCameraRotation = view.rotation;
            if (visible)
                RebuildMesh(ref mesh, path, distances);
            if (outgoingPath.Count > 1)
                RebuildMesh(ref outgoingMesh, outgoingPath, outgoingDistances);
            dirty = false;
        }

        float blend = 1f;
        if (outgoingPath.Count > 1)
        {
            blend = Mathf.SmoothStep(0f, 1f, transitionElapsed / transitionTime);
            Draw(outgoingMesh, (1f - blend) * outgoingOpacity);
            transitionElapsed += Time.deltaTime;
            if (blend >= 1f)
                outgoingPath.Clear();
        }
        if (visible)
            Draw(mesh, blend * opacity);
    }

    private void Draw(Mesh ribbon, float alpha)
    {
        if (alpha <= 0f)
            return;
        Color tint = material.GetColor(BaseColorId);
        tint.a *= alpha;
        drawProperties.SetColor(BaseColorId, tint);
        Graphics.DrawMesh(ribbon, Matrix4x4.identity, material, gameObject.layer, viewCamera,
            0, drawProperties, ShadowCastingMode.Off, false);
    }

    private void RebuildMesh(ref Mesh ribbon, List<Vector3> points, List<float> alongPath)
    {
        if (!ribbon)
        {
            ribbon = new Mesh { name = "Golf trajectory guide" };
            ribbon.MarkDynamic();
        }

        vertices.Clear();
        colors.Clear();
        uv.Clear();
        indices.Clear();
        float length = alongPath[^1];
        float fade = Mathf.Min(length, fadeLength);
        Vector3 previousSide = viewCamera.transform.right;
        for (int i = 0; i < points.Count; i++)
        {
            Vector3 tangent = points[Mathf.Min(i + 1, points.Count - 1)] - points[Mathf.Max(0, i - 1)];
            Vector3 view = viewCamera.orthographic ? -viewCamera.transform.forward : lastCameraPosition - points[i];
            Vector3 side = Vector3.Cross(tangent.normalized, view.normalized).normalized;
            if (side == Vector3.zero)
                side = previousSide;
            if (Vector3.Dot(side, previousSide) < 0f)
                side = -side;
            previousSide = side;
            Vector3 offset = side * (width * .5f);
            vertices.Add(points[i] - offset);
            vertices.Add(points[i] + offset);

            float u = alongPath[i] / length;
            Color tint = color;
            tint.a *= Mathf.Clamp01((length - alongPath[i]) / fade);
            colors.Add(tint);
            colors.Add(tint);
            uv.Add(new Vector2(u, 0f));
            uv.Add(new Vector2(u, 1f));
            if (i == 0)
                continue;
            int edge = i * 2;
            indices.Add(edge - 2);
            indices.Add(edge);
            indices.Add(edge - 1);
            indices.Add(edge);
            indices.Add(edge + 1);
            indices.Add(edge - 1);
        }

        ribbon.Clear();
        ribbon.SetVertices(vertices);
        ribbon.SetColors(colors);
        ribbon.SetUVs(0, uv);
        ribbon.SetTriangles(indices, 0);
    }

    private void OnDestroy()
    {
        if (mesh)
            Destroy(mesh);
        if (outgoingMesh)
            Destroy(outgoingMesh);
    }
}
