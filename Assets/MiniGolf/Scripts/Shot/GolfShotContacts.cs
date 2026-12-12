using System.Collections.Generic;
using UnityEngine;

internal sealed class GolfShotContacts : MonoBehaviour
{
    internal LayerMask PlayableLayers { get; set; }
    internal GolfSpring.State Spring { get; set; }
    internal HashSet<Collider> RespawnTriggers { get; set; }
    internal bool InvalidContact { get; private set; }
    internal Vector3 SupportNormal { get; private set; }

    internal void Clear()
    {
        InvalidContact = false;
        SupportNormal = Vector3.zero;
    }

    private void OnCollisionEnter(Collision collision) => Record(collision);
    private void OnCollisionStay(Collision collision) => Record(collision);

    private void Record(Collision collision)
    {
        if ((PlayableLayers.value & (1 << collision.collider.gameObject.layer)) == 0)
        {
            InvalidContact = true;
            return;
        }

        Spring?.Record(collision);
        for (int i = 0; i < collision.contactCount; i++)
        {
            Vector3 normal = collision.GetContact(i).normal;
            if (normal.y > .25f && normal.y > SupportNormal.y)
                SupportNormal = normal;
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (RespawnTriggers != null && RespawnTriggers.Contains(other))
            InvalidContact = true;
    }
}

[System.Serializable]
internal sealed class GolfShotMotion
{
    [Min(.01f)] public float initialSpeed = 12f;
    [Min(0f)] public float groundBraking = 1.8f;
    [Min(0f)] public float airBraking = .12f;
    [Min(.001f)] public float stopSpeed = .12f;
    [Min(.01f)] public float stopTime = .3f;
    [Range(0f, 20f)] public float restingSlope = 2f;

    internal void Launch(Rigidbody body, Vector3 direction)
    {
        body.WakeUp();
        body.angularVelocity = Vector3.zero;
        body.linearVelocity = direction * initialSpeed;
    }

    internal bool Advance(Rigidbody body, Vector3 normal, float radius, float step, ref float slowTime,
        GolfHoleCapture holeCapture, ref GolfHoleCapture.State captureState)
    {
        if (holeCapture != null && holeCapture.Advance(body, radius, step, ref captureState))
        {
            slowTime = 0f;
            return false;
        }

        bool grounded = normal != Vector3.zero;
        Vector3 velocity = body.linearVelocity;
        grounded &= Vector3.Dot(velocity, normal) < stopSpeed;
        Vector3 rolling = grounded ? Vector3.ProjectOnPlane(velocity, normal)
            : new Vector3(velocity.x, 0f, velocity.z);

        bool canRest = grounded && normal.y >= Mathf.Cos(restingSlope * Mathf.Deg2Rad);
        float braking = grounded ? groundBraking : airBraking;
        if (grounded && !canRest)
        {
            Vector3 downhill = Vector3.ProjectOnPlane(Physics.gravity, normal);
            braking = Mathf.Min(braking, downhill.magnitude * .35f);
        }

        Vector3 slowed = Vector3.MoveTowards(rolling, Vector3.zero, braking * step);
        if (rolling != slowed)
        {
            body.linearVelocity = velocity + slowed - rolling;
            if (grounded)
                body.angularVelocity *= Mathf.Clamp01(slowed.magnitude / rolling.magnitude);
        }

        bool slow = body.linearVelocity.sqrMagnitude <= stopSpeed * stopSpeed
            && body.angularVelocity.sqrMagnitude * radius * radius <= stopSpeed * stopSpeed;
        if (canRest && slowed.sqrMagnitude <= stopSpeed * stopSpeed && radius > 0f)
            body.angularVelocity = Vector3.MoveTowards(body.angularVelocity, Vector3.zero, braking * step / radius);

        slowTime = canRest && slow ? slowTime + step : 0f;
        return slowTime >= stopTime;
    }
}
