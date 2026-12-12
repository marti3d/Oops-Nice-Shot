using System;
using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public sealed class GolfHoleVictory : MonoBehaviour
{
    [SerializeField] private Rigidbody ball;
    [SerializeField] private Transform mouth;
    [Tooltip("World-space distance from the center of the octagonal opening to a vertex.")]
    [SerializeField, Min(.01f)] private float openingRadius = .3327f;
    [Tooltip("How far below the mouth the ball center must be, in world units.")]
    [SerializeField, Min(.001f)] private float minimumDepth = .08f;

    public bool HasWon { get; private set; }
    public event Action Won;

    private void Reset() => GetComponent<BoxCollider>().isTrigger = true;

    private void OnTriggerEnter(Collider other) => CheckBall(other);

    private void OnTriggerStay(Collider other) => CheckBall(other);

    private void CheckBall(Collider other)
    {
        if (!isActiveAndEnabled || HasWon || !ball || !mouth || other.attachedRigidbody != ball)
            return;

        Vector3 offset = Quaternion.Inverse(mouth.rotation) * (ball.worldCenterOfMass - mouth.position);
        float x = Mathf.Abs(offset.x);
        float z = Mathf.Abs(offset.z);
        if (offset.y > -minimumDepth || Mathf.Max(x, z) + (Mathf.Sqrt(2f) - 1f) * Mathf.Min(x, z) >= openingRadius)
            return;

        HasWon = true;
        Won?.Invoke();
    }
}
