using System.Collections.Concurrent;
using Unity.Collections;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public sealed class ResistBallImpacts : MonoBehaviour
{
    private Rigidbody body;

    private void Awake() => body = GetComponent<Rigidbody>();
    private void OnEnable() => GolfBallImpactRules.SetProtected(body, true);
    private void OnDisable() => GolfBallImpactRules.SetProtected(body, false);
}

internal static class GolfBallImpactRules
{
    private static readonly ConcurrentDictionary<EntityId, byte> balls = new();
    private static readonly ConcurrentDictionary<EntityId, byte> protectedBodies = new();

    static GolfBallImpactRules()
    {
        Physics.ContactModifyEvent += ModifyContacts;
        Physics.ContactModifyEventCCD += ModifyContacts;
    }

    internal static void SetBall(Rigidbody body, bool registered) => Set(balls, body, registered);
    internal static void SetProtected(Rigidbody body, bool registered) => Set(protectedBodies, body, registered);
    internal static bool IsProtected(Rigidbody body) => protectedBodies.ContainsKey(body.GetEntityId());

    private static void Set(ConcurrentDictionary<EntityId, byte> bodies, Rigidbody body, bool registered)
    {
        if (!body)
            return;

        EntityId id = body.GetEntityId();
        if (registered)
            bodies.TryAdd(id, 0);
        else
            bodies.TryRemove(id, out _);
    }

    private static void ModifyContacts(PhysicsScene scene, NativeArray<ModifiableContactPair> pairs)
    {
        for (int i = 0; i < pairs.Length; i++)
        {
            ModifiableContactPair pair = pairs[i];
            if (balls.ContainsKey(pair.bodyEntityId) && protectedBodies.ContainsKey(pair.otherBodyEntityId))
            {
                var mass = pair.massProperties;
                mass.otherInverseMassScale = 0f;
                mass.otherInverseInertiaScale = 0f;
                pair.massProperties = mass;
            }
            else if (balls.ContainsKey(pair.otherBodyEntityId) && protectedBodies.ContainsKey(pair.bodyEntityId))
            {
                var mass = pair.massProperties;
                mass.inverseMassScale = 0f;
                mass.inverseInertiaScale = 0f;
                pair.massProperties = mass;
            }
        }
    }
}
