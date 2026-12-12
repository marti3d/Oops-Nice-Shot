using System;
using UnityEngine;

[Serializable]
public sealed class UISpring
{
    private const float MaxStep = 1f / 120f;

    public float Value;
    public float Velocity;

    public UISpring(float value = 0f) => Value = value;

    public static float DeltaTime => Mathf.Min(Time.unscaledDeltaTime, 1f / 20f);

    public void Reset(float value)
    {
        Value = value;
        Velocity = 0f;
    }

    public bool IsSettled(float target, float epsilon = .001f) =>
        Mathf.Abs(Value - target) < epsilon && Mathf.Abs(Velocity) < epsilon * 10f;

    public float Step(float target, float deltaTime, float frequency, float damping)
    {
        float omega = 2f * Mathf.PI * Mathf.Max(.01f, frequency);
        float zeta = Mathf.Max(0f, damping);
        while (deltaTime > 0f)
        {
            float dt = Mathf.Min(deltaTime, MaxStep);
            Velocity += (-2f * zeta * omega * Velocity - omega * omega * (Value - target)) * dt;
            Value += Velocity * dt;
            deltaTime -= dt;
        }
        return Value;
    }
}
