using UnityEngine;

public sealed partial class ObjectGizmoController
{
    private void Confirm()
    {
        if (paused || IsShotInputBlocked || Time.timeScale == 0f || !ghost)
            return;
        if (!HasGround || !PreviewValid)
        {
            rejectedUntil = Time.time + rejectDuration;
            return;
        }
        EndDrag();
        var t = new Transfer
        {
            body = selected,
            preview = ghost,
            shapes = shapes,
            start = new Pose(selected.position, selected.rotation),
            end = new Pose(ghost.Root.position, ghost.Root.rotation),
            gravity = savedGravity,
            ccd = savedCcd,
            interpolation = savedInterpolation,
            collisions = selected.detectCollisions
        };
        bool lift = transferLiftHeight > 0f && transferLiftDuration > 0f;
        t.lifted = t.start.position + (lift ? Vector3.up * transferLiftHeight : Vector3.zero);
        t.liftDuration = lift ? transferLiftDuration : 0f;
        t.duration = Mathf.Clamp(
            Vector3.Distance(t.lifted, t.end.position) / Mathf.Max(.01f, transferSpeed), .1f, .5f);
        selected.detectCollisions = false;
        ghost.SetAppearance(validColor, 0);
        transfers.Add(t);
        ghost = null;
        previewRenderers = null;
        selected = null;
        shapes = null;
        remainingLift = 0;
        hover = -1;
        selectedObjectSize = 1;
        ReleaseSelectionOutlines();
        HasGround = PreviewValid = false;
    }
    private void UpdateTransfers()
    {
        for (int i = transfers.Count - 1; i >= 0; i--)
        {
            var t = transfers[i];
            if (!t.body)
            {
                if (t.preview)
                    Destroy(t.preview.gameObject);
                transfers.RemoveAt(i);
                continue;
            }
            if (!t.arrived)
            {
                t.elapsed += Time.deltaTime;
                float total = t.liftDuration + t.duration;
                if (t.elapsed < t.liftDuration)
                {
                    float r = 1f - t.elapsed / t.liftDuration;
                    t.body.position = Vector3.Lerp(t.start.position, t.lifted, 1f - r * r);
                }
                else
                {
                    float u = Mathf.Clamp01((t.elapsed - t.liftDuration) / t.duration);
                    u = u * u * (3 - 2 * u);
                    t.body.position = Vector3.Lerp(t.lifted, t.end.position, u);
                    t.body.rotation = Quaternion.Slerp(t.start.rotation, t.end.rotation, u);
                }
                if (t.preview)
                {
                    Color tint = validColor;
                    tint.a *= 1f - Mathf.Clamp01(t.elapsed / total);
                    t.preview.SetAppearance(tint, 0f);
                }
                if (t.elapsed < total)
                    continue;

                if (!TransferDestinationClear(t))
                {
                    FinishTransfer(t);
                    transfers.RemoveAt(i);
                    continue;
                }
                t.arrived = true;
                t.body.detectCollisions = t.collisions;
                if (t.preview)
                    Destroy(t.preview.gameObject);
                t.preview = null;
                continue;
            }
            t.hold += Time.deltaTime;
            if (t.hold >= releaseDelay)
            {
                FinishTransfer(t);
                transfers.RemoveAt(i);
            }
        }
    }
    private bool TransferDestinationClear(Transfer t)
    {
        t.body.detectCollisions = true;
        Physics.SyncTransforms();
        return probe.CanPlace(t.body, t.shapes, t.body.position, t.body.rotation, obstacleLayers,
                              collisionClearance);
    }
    private void FinishTransfer(Transfer t)
    {
        if (t.preview)
            Destroy(t.preview.gameObject);
        if (!t.body)
            return;
        if (!t.arrived)
        {
            t.body.position = t.start.position;
            t.body.rotation = t.start.rotation;
        }
        t.body.detectCollisions = t.collisions;
        RestoreDynamicBody(t.body, t.gravity, t.ccd, t.interpolation);
        if (t.arrived)
            ObjectReleased?.Invoke(t.body);
    }
    private static void RestoreDynamicBody(Rigidbody body, bool gravity, CollisionDetectionMode ccd,
                                           RigidbodyInterpolation interpolation)
    {
        body.isKinematic = false;
        body.collisionDetectionMode = ccd;
        body.interpolation = interpolation;
        body.useGravity = gravity;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.WakeUp();
    }
    public void RegisterSpawn(Rigidbody rb)
    {
        int respawnLayers = selectableLayers.value | additionalRespawnLayers.value;
        if (rb && !rb.isKinematic && !spawnPoses.ContainsKey(rb) &&
            (respawnLayers & (1 << rb.gameObject.layer)) != 0)
            spawnPoses.Add(rb, new Pose(rb.position, rb.rotation));
    }
    public bool Respawn(Rigidbody rb)
    {
        if (!rb || !spawnPoses.TryGetValue(rb, out var pose))
            return false;
        if (rb == selected)
            ClearSelection();
        for (int i = transfers.Count - 1; i >= 0; i--)
            if (transfers[i].body == rb)
            {
                FinishTransfer(transfers[i]);
                transfers.RemoveAt(i);
            }
        if (rb.isKinematic)
            return false;
        rb.position = pose.position;
        rb.rotation = pose.rotation;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.WakeUp();
        BodyRespawned?.Invoke(rb);
        return true;
    }
}
