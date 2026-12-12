using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

public sealed class GolfAimZone : GolfZone
{
    [Tooltip("Target for shots taken while this zone is active. Place it toward the next zone.")]
    [SerializeField] private Transform aimMarker;
    [Tooltip("Smallest random angle to either side of the marker.")]
    [SerializeField, Range(0f, 90f)] private float minimumAngle = 10f;
    [Tooltip("Largest random angle to either side of the marker.")]
    [SerializeField, Range(0f, 90f)] private float maximumAngle = 20f;

    internal Transform AimMarker => aimMarker;
    internal float MinimumAngle => minimumAngle;
    internal float MaximumAngle => Mathf.Max(minimumAngle, maximumAngle);

    private void OnValidate() => maximumAngle = Mathf.Max(minimumAngle, maximumAngle);

#if UNITY_EDITOR
    protected override void OnDrawGizmosSelected()
    {
        base.OnDrawGizmosSelected();
        if (!aimMarker)
            return;

        using (new Handles.DrawingScope(Color.white))
        {
            Handles.DrawLine(Center, aimMarker.position, 4f);
            Handles.DrawWireDisc(aimMarker.position, Vector3.up, .3f);
        }
    }
#endif
}
