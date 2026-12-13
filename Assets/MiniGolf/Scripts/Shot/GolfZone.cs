using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public class GolfZone : MonoBehaviour
{
    private BoxCollider box;
    private BoxCollider Box => box ? box : box = GetComponent<BoxCollider>();

    internal Vector3 Center => transform.TransformPoint(Box.center);

    private Vector3 HalfSize
    {
        get
        {
            Vector3 size = Box.size;
            return new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) * .5f;
        }
    }

    private void Reset() => DisableCollider();

    private void Awake() => DisableCollider();

    private void DisableCollider()
    {
        Box.isTrigger = true;
        Box.enabled = false;
    }

    private Vector3 ToBox(Vector3 worldPoint) => transform.InverseTransformPoint(worldPoint) - Box.center;

    internal bool Contains(Vector3 worldPoint)
    {
        Vector3 point = ToBox(worldPoint);
        Vector3 half = HalfSize;
        return Mathf.Abs(point.x) <= half.x && Mathf.Abs(point.y) <= half.y && Mathf.Abs(point.z) <= half.z;
    }

    internal float HorizontalDistance(Vector3 worldPoint)
    {
        Vector3 point = ToBox(worldPoint);
        Vector3 half = HalfSize;
        Vector3 closest = new(Mathf.Clamp(point.x, -half.x, half.x), point.y, Mathf.Clamp(point.z, -half.z, half.z));
        Vector3 delta = worldPoint - transform.TransformPoint(closest + Box.center);
        delta.y = 0f;
        return delta.magnitude;
    }

    internal bool TryGetEntry(Vector3 from, Vector3 to, out float entry)
    {
        entry = 0f;
        if (Contains(from))
            return false;

        Vector3 start = ToBox(from);
        Vector3 delta = ToBox(to) - start;
        Vector3 half = HalfSize;
        float exit = 1f;
        for (int axis = 0; axis < 3; axis++)
        {
            if (Mathf.Abs(delta[axis]) < 1e-8f)
            {
                if (Mathf.Abs(start[axis]) > half[axis])
                    return false;
                continue;
            }

            float near = (-half[axis] - start[axis]) / delta[axis];
            float far = (half[axis] - start[axis]) / delta[axis];
            if (near > far)
                (near, far) = (far, near);
            entry = Mathf.Max(entry, near);
            exit = Mathf.Min(exit, far);
            if (entry > exit)
                return false;
        }
        return true;
    }

#if UNITY_EDITOR
    internal void DrawBounds(Color color, string label)
    {
        Vector3 center = Box.center;
        Vector3 half = HalfSize;
        Color fill = new(color.r, color.g, color.b, .07f);
        using (new Handles.DrawingScope(Color.white, transform.localToWorldMatrix))
        {
            var face = new Vector3[4];
            for (int axis = 0; axis < 3; axis++)
            {
                int u = (axis + 1) % 3;
                int v = (axis + 2) % 3;
                for (int side = -1; side <= 1; side += 2)
                {
                    for (int corner = 0; corner < 4; corner++)
                    {
                        Vector3 offset = Vector3.zero;
                        offset[axis] = side * half[axis];
                        offset[u] = corner == 1 || corner == 2 ? half[u] : -half[u];
                        offset[v] = corner >= 2 ? half[v] : -half[v];
                        face[corner] = center + offset;
                    }
                    Handles.DrawSolidRectangleWithOutline(face, fill, color);
                }
            }
        }

        using (new Handles.DrawingScope(color))
        {
            Handles.SphereHandleCap(0, Center, Quaternion.identity, .1f, EventType.Repaint);
            Handles.Label(Center + Vector3.up * .2f, label);
        }
    }

    internal void DrawMargin(float margin, Color color)
    {
        Vector3 scale = transform.lossyScale;
        Vector3 half = HalfSize;
        float x = half.x + margin / Mathf.Max(Mathf.Abs(scale.x), .0001f);
        float z = half.z + margin / Mathf.Max(Mathf.Abs(scale.z), .0001f);
        Vector3 c = Box.center;
        using (new Handles.DrawingScope(color, transform.localToWorldMatrix))
        {
            Handles.DrawPolyLine(c + new Vector3(-x, 0f, -z), c + new Vector3(x, 0f, -z),
                c + new Vector3(x, 0f, z), c + new Vector3(-x, 0f, z), c + new Vector3(-x, 0f, -z));
        }
    }

    protected virtual void OnDrawGizmosSelected()
    {
        using (new Handles.DrawingScope(Color.white, transform.localToWorldMatrix))
            Handles.DrawWireCube(Box.center, Box.size);
    }
#endif
}
