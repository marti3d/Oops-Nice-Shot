using UnityEngine;

[System.Serializable]
internal sealed class GolfHoleCapture
{
    [SerializeField] private Transform cup;
    [SerializeField] private float mouthHeightOffset = .211f;
    [SerializeField, Min(.01f)] private float captureRadius = .21f;
    [SerializeField, Min(0f)] private float heightTolerance = .08f;
    [SerializeField, Min(.01f)] private float centeringSpeed = 2.4f;
    [SerializeField, Min(.01f)] private float dropSpeed = 2f;

    internal struct State
    {
        internal bool started;
        internal float elapsed;
    }

    internal bool Advance(Rigidbody ball, float ballRadius, float step, ref State state)
    {
        if (!cup)
            return false;

        Vector3 mouth = cup.position + Vector3.up * mouthHeightOffset;
        Vector3 velocity = ball.linearVelocity;
        Vector3 toCenter = mouth - ball.position;
        float height = -toCenter.y;
        toCenter.y = 0f;
        if (!state.started)
        {
            Vector3 offset = velocity * step;
            Vector3 horizontal = new(offset.x, 0f, offset.z);
            float distanceSquared = horizontal.sqrMagnitude;
            float closest = distanceSquared > 0f ? Mathf.Clamp01(Vector3.Dot(toCenter, horizontal) / distanceSquared) : 0f;
            float crossingHeight = height + offset.y * closest;
            if ((toCenter - horizontal * closest).sqrMagnitude > captureRadius * captureRadius
                || crossingHeight > ballRadius + heightTolerance || crossingHeight < -ballRadius)
                return false;

            state.started = true;
        }

        if (height < -ballRadius || state.elapsed >= .5f)
        {
            state.elapsed = .5f;
            return false;
        }

        state.elapsed += step;
        Vector3 centered = Vector3.ClampMagnitude(toCenter / step, centeringSpeed);
        float centeredRadius = Mathf.Min(ballRadius * .6f, captureRadius * .5f);
        centered.y = toCenter.sqrMagnitude <= centeredRadius * centeredRadius
            ? Mathf.Min(velocity.y, -dropSpeed)
            : velocity.y;
        ball.linearVelocity = centered;
        return true;
    }

    // True if the ball, moving between two positions in one step, passes within the capture radius plus
    // margin of the cup's mouth at a height where it could drop in.
    internal bool PassesNear(Vector3 from, Vector3 to, float ballRadius, float margin)
    {
        if (!cup)
            return false;

        Vector3 mouth = cup.position + Vector3.up * mouthHeightOffset;
        Vector3 start = from - mouth;
        Vector3 move = to - from;
        Vector3 horizontal = new(move.x, 0f, move.z);
        float lengthSquared = horizontal.sqrMagnitude;
        float t = lengthSquared > 0f
            ? Mathf.Clamp01(-Vector3.Dot(new Vector3(start.x, 0f, start.z), horizontal) / lengthSquared)
            : 0f;
        Vector3 closest = start + move * t;
        float reach = captureRadius + margin;
        return closest.x * closest.x + closest.z * closest.z <= reach * reach
            && closest.y <= ballRadius + heightTolerance && closest.y >= -ballRadius;
    }
}
