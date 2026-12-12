using UnityEngine;
using UnityEngine.Rendering.Universal;

[DefaultExecutionOrder(1000)]
[RequireComponent(typeof(Camera))]
public sealed class CameraShadowFitter : MonoBehaviour
{
    [MiniGolfFoldout("Island Volume")]
    [Tooltip("Center of a sphere that encloses every island renderer (course, decoration, cliff).")]
    [SerializeField] private Transform islandCenter;
    [Tooltip("Offset from the Island Center transform to the sphere center, in world units.")]
    [SerializeField] private Vector3 centerOffset = Vector3.zero;
    [Min(1f)]
    [Tooltip("Radius of the sphere that encloses the island, in world units.")]
    [SerializeField] private float islandRadius = 42f;

    [MiniGolfFoldout("Water")]
    [Tooltip("Optional. Water surface. The near plane never cuts water visible at the bottom of the screen.")]
    [SerializeField] private Transform waterSurface;

    [MiniGolfFoldout("Fitting")]
    [Min(0f)]
    [Tooltip("Extra margin added in front of the near plane and behind the shadow distance, in world units.")]
    [SerializeField] private float padding = 4f;
    [Min(0.01f)]
    [Tooltip("Lowest near clip plane allowed.")]
    [SerializeField] private float minNearClip = 0.3f;
    [Tooltip("Write the fitted shadow distance into the URP asset while this component is enabled.")]
    [SerializeField] private bool fitShadowDistance = true;

    private static readonly Vector2[] BottomViewportCorners = { new(0f, 0f), new(1f, 0f), new(0.5f, 0f) };

    private Camera fittedCamera;
    private UniversalRenderPipelineAsset pipelineAsset;
    private float originalShadowDistance;
    private bool shadowDistanceOverridden;

    public float FittedNearClip { get; private set; }

    public float FittedShadowDistance { get; private set; }

    private void Awake()
    {
        fittedCamera = GetComponent<Camera>();
        if (islandCenter == null)
        {
            Debug.LogError($"{nameof(CameraShadowFitter)}: Island Center is not assigned.", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        pipelineAsset = UniversalRenderPipeline.asset;
        if (fitShadowDistance && pipelineAsset != null)
        {
            originalShadowDistance = pipelineAsset.shadowDistance;
            shadowDistanceOverridden = true;
        }
    }

    private void OnDisable()
    {
        if (shadowDistanceOverridden && pipelineAsset != null)
            pipelineAsset.shadowDistance = originalShadowDistance;
        shadowDistanceOverridden = false;
    }

    private void LateUpdate()
    {
        Transform view = fittedCamera.transform;
        Vector3 forward = view.forward;
        Vector3 center = islandCenter.position + centerOffset;
        float centerDepth = Vector3.Dot(center - view.position, forward);

        float near = centerDepth - islandRadius - padding;
        if (waterSurface != null)
            near = Mathf.Min(near, NearestVisibleWaterDepth(view.position, forward) - padding);
        near = Mathf.Max(minNearClip, near);
        fittedCamera.nearClipPlane = near;
        FittedNearClip = near;

        if (!shadowDistanceOverridden)
            return;
        float shadowDistance = Mathf.Max(near + 1f, centerDepth + islandRadius + padding);
        if (!Mathf.Approximately(pipelineAsset.shadowDistance, shadowDistance))
            pipelineAsset.shadowDistance = shadowDistance;
        FittedShadowDistance = shadowDistance;
    }

    private float NearestVisibleWaterDepth(Vector3 cameraPosition, Vector3 forward)
    {
        Plane water = new(Vector3.up, waterSurface.position);
        float nearest = float.PositiveInfinity;
        foreach (Vector2 corner in BottomViewportCorners)
        {
            Ray ray = fittedCamera.ViewportPointToRay(new Vector3(corner.x, corner.y, 0f));
            if (!fittedCamera.orthographic)
                ray.origin = cameraPosition;
            if (water.Raycast(ray, out float distance))
                nearest = Mathf.Min(nearest, Vector3.Dot(ray.GetPoint(distance) - cameraPosition, forward));
        }
        return nearest;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        if (islandCenter == null)
            return;
        Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.6f);
        Gizmos.DrawWireSphere(islandCenter.position + centerOffset, islandRadius);
    }
#endif
}
