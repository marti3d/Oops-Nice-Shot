using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

internal sealed class GolfShotPrediction : IDisposable
{
    private readonly Scene sourceScene;
    private readonly Scene previewScene;
    private readonly PhysicsScene physicsScene;
    private readonly Transform root;
    private readonly Dictionary<Transform, Transform> transforms = new();
    private readonly Dictionary<Rigidbody, Rigidbody> bodies = new();
    private readonly Dictionary<Collider, Collider> colliders = new();
    private readonly HashSet<Collider> respawnTriggers = new();
    private readonly List<GameObject> sceneRoots = new();
    private readonly List<Collider> sceneColliders = new();
    private readonly List<Vector3> points = new();
    private readonly Rigidbody ballSource;
    private readonly Rigidbody ball;
    private readonly SphereCollider sourceBallCollider;
    private readonly GolfShotContacts contacts;
    private readonly GolfSpring spring;
    private readonly GolfFan fan;
    private int springSettings, fanSettings;
    private const float PositionTolerance = .001f;

    internal GolfShotPrediction(Rigidbody sourceBall, GolfSpring spring, GolfFan fan)
    {
        this.spring = spring;
        this.fan = fan;
        ballSource = sourceBall;
        sourceBallCollider = sourceBall.GetComponent<SphereCollider>();
        sourceScene = sourceBall.gameObject.scene;
        previewScene = SceneManager.CreateScene($"Golf Shot Prediction ({sourceBall.GetEntityId()})",
            new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        physicsScene = previewScene.GetPhysicsScene();
        root = new GameObject("Prediction Physics").transform;
        root.gameObject.SetActive(false);
        SceneManager.MoveGameObjectToScene(root.gameObject, previewScene);

        ball = GetBody(sourceBall);
        GolfBallImpactRules.SetBall(ball, true);
        contacts = ball.gameObject.AddComponent<GolfShotContacts>();
        contacts.RespawnTriggers = respawnTriggers;
    }

    internal bool GeometryChanged()
    {
        if ((spring ? spring.SettingsHash : 0) != springSettings || (fan ? fan.SettingsHash : 0) != fanSettings)
            return true;

        foreach (var pair in transforms)
        {
            Transform source = pair.Key;
            Transform copy = pair.Value;
            if (!source)
            {
                if (copy.gameObject.activeSelf)
                    return true;
                continue;
            }
            if (source.gameObject.activeSelf != copy.gameObject.activeSelf ||
                source.gameObject.layer != copy.gameObject.layer || source.localScale != copy.localScale)
                return true;

            if (source.TryGetComponent(out Rigidbody body) && bodies.ContainsKey(body))
                continue;
            if (PoseChanged(source.localPosition, source.localRotation, copy.localPosition, copy.localRotation))
                return true;
        }

        foreach (var pair in colliders)
            if (pair.Key ? pair.Key.enabled != pair.Value.enabled || !ShapeMatches(pair.Key, pair.Value) : pair.Value.enabled)
                return true;

        foreach (var pair in bodySnapshots)
        {
            Rigidbody source = pair.Key;
            if (source == ballSource)
                continue;
            BodySnapshot state = pair.Value;
            if (!source)
                continue;
            if (source.detectCollisions != state.Collisions || source.isKinematic != state.Kinematic
                || GolfBallImpactRules.IsProtected(source) != GolfBallImpactRules.IsProtected(bodies[source])
                || PoseChanged(source.position, source.rotation, state.Position, state.Rotation)
                || (source.linearVelocity - state.Velocity).sqrMagnitude > .0025f
                || (source.angularVelocity - state.AngularVelocity).sqrMagnitude > .01f)
                return true;
        }
        return false;
    }

    private static bool PoseChanged(Vector3 position, Quaternion rotation, Vector3 previous, Quaternion previousRotation)
        => (position - previous).sqrMagnitude > PositionTolerance * PositionTolerance ||
           Quaternion.Angle(rotation, previousRotation) > .05f;

    private readonly Dictionary<Rigidbody, BodySnapshot> bodySnapshots = new();
    private readonly struct BodySnapshot
    {
        internal readonly Vector3 Position, Velocity, AngularVelocity;
        internal readonly Quaternion Rotation;
        internal readonly bool Collisions, Kinematic;

        internal BodySnapshot(Rigidbody source)
        {
            Position = source.position;
            Rotation = source.rotation;
            Velocity = source.linearVelocity;
            AngularVelocity = source.angularVelocity;
            Collisions = source.detectCollisions;
            Kinematic = source.isKinematic;
        }
    }

    // Whether the last simulation ended with the ball in the hole (or, when a margin was given, close to it).
    internal bool ReachedHole { get; private set; }

    // Simulates the whole shot, not just the part the guide draws, and says whether it ends in the hole.
    internal bool EndsInHole(Vector3 direction, GolfShotMotion motion, LayerMask allowedLayers, float radius,
        GolfHoleCapture holeCapture, float nearMissMargin)
    {
        Simulate(direction, motion, allowedLayers, radius, float.PositiveInfinity, holeCapture,
            Mathf.Max(0f, nearMissMargin));
        return ReachedHole;
    }

    internal IReadOnlyList<Vector3> Simulate(Vector3 direction, GolfShotMotion motion, LayerMask allowedLayers,
        float radius, float maxLength, GolfHoleCapture holeCapture = null, float nearMissMargin = -1f)
    {
        springSettings = spring ? spring.SettingsHash : 0;
        fanSettings = fan ? fan.SettingsHash : 0;
        Transform airflow = fan && fan.Airflow ? GetTransform(fan.Airflow) : null;
        Transform springPlate = null;
        if (spring && spring.isActiveAndEnabled && spring.IsConfigured)
        {
            GetTransform(spring.Frame);
            GetTransform(spring.Pivot);
            GetTransform(spring.Face);
            if (spring.MovingPlate)
                springPlate = GetTransform(spring.MovingPlate);
        }
        Synchronize();
        GolfSpring.State springState = null;
        if (spring && spring.isActiveAndEnabled && spring.IsConfigured && colliders.TryGetValue(spring.Surface, out Collider surface))
            springState = new GolfSpring.State(spring, transforms[spring.Frame], transforms[spring.Pivot],
                transforms[spring.Face], surface, springPlate);
        var sphere = (SphereCollider)colliders[sourceBallCollider];
        contacts.Spring = springState;
        contacts.PlayableLayers = allowedLayers;
        contacts.Clear();
        motion.Launch(ball, direction);

        // A margin of 0 or more turns on the hole check: stop as soon as the ball drops in or passes that close.
        bool checkHole = holeCapture != null && nearMissMargin >= 0f;
        ReachedHole = false;

        points.Clear();
        Vector3 previous = ball.position;
        points.Add(previous);
        float distance = 0f;
        float slowTime = 0f;
        GolfHoleCapture.State captureState = default;
        float step = Time.fixedDeltaTime;
        int maxSteps = Mathf.CeilToInt(12f / step);
        for (int i = 0; i < maxSteps; i++)
        {
            if (motion.Advance(ball, contacts.SupportNormal, radius, step, ref slowTime, holeCapture, ref captureState)
                && springState?.IsMoving != true)
                break;
            if (captureState.started)
            {
                ReachedHole = true;
                if (checkHole)
                    break;
            }
            contacts.Clear();
            if (ball.IsSleeping())
                ball.WakeUp();
            if (springState?.Step(ball, sphere, radius, step) == true)
                Physics.SyncTransforms();
            if (fan)
                fan.Apply(ball, airflow);
            Vector3 stepStart = ball.position;
            physicsScene.Simulate(step);
            Vector3 current = ball.position;
            if (checkHole && holeCapture.PassesNear(stepStart, current, radius, nearMissMargin))
            {
                ReachedHole = true;
                break;
            }
            float segment = Vector3.Distance(previous, current);
            if (segment > 0f)
            {
                if (distance + segment >= maxLength)
                {
                    points.Add(Vector3.Lerp(previous, current, (maxLength - distance) / segment));
                    break;
                }
                points.Add(current);
                distance += segment;
                previous = current;
            }
            if (contacts.InvalidContact)
                break;
        }

        springState?.Reset();
        contacts.Spring = null;
        root.gameObject.SetActive(false);
        return points;
    }

    private void Synchronize()
    {
        root.gameObject.SetActive(false);
        sourceScene.GetRootGameObjects(sceneRoots);
        foreach (GameObject sourceRoot in sceneRoots)
        {
            sourceRoot.GetComponentsInChildren(true, sceneColliders);
            foreach (Collider source in sceneColliders)
                SynchronizeCollider(source);
        }

        foreach (var pair in colliders)
            if (!pair.Key)
                pair.Value.enabled = false;
        foreach (var pair in transforms)
        {
            Transform source = pair.Key;
            Transform copy = pair.Value;
            copy.gameObject.SetActive(source && source.gameObject.activeSelf);
            if (!source)
                continue;
            copy.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
            copy.localScale = source.localScale;
            copy.gameObject.layer = source.gameObject.layer;
        }

        root.gameObject.SetActive(true);
        foreach (var pair in bodies)
        {
            Rigidbody source = pair.Key;
            Rigidbody copy = pair.Value;
            GolfBallImpactRules.SetProtected(copy, source && GolfBallImpactRules.IsProtected(source));
            if (!source)
                continue;
            CopyBodySettings(source, copy);
            var state = new BodySnapshot(source);
            bodySnapshots[source] = state;
            copy.position = state.Position;
            copy.rotation = state.Rotation;
            if (!copy.isKinematic && copy.gameObject.activeInHierarchy)
            {
                copy.linearVelocity = state.Velocity;
                copy.angularVelocity = state.AngularVelocity;
                if (source.IsSleeping())
                    copy.Sleep();
                else
                    copy.WakeUp();
            }
        }
        Physics.SyncTransforms();

        Collider ballCollider = colliders[sourceBallCollider];
        ballCollider.hasModifiableContacts = true;
        foreach (var pair in colliders)
        {
            Collider source = pair.Key;
            if (source && source.enabled && pair.Value.enabled && pair.Value.gameObject.activeInHierarchy
                && source.attachedRigidbody != ballSource)
            {
                bool ignored = Physics.GetIgnoreCollision(sourceBallCollider, source);
                if (ignored != Physics.GetIgnoreCollision(ballCollider, pair.Value))
                    Physics.IgnoreCollision(ballCollider, pair.Value, ignored);
            }
        }
    }

    private void SynchronizeCollider(Collider source)
    {
        bool respawnTrigger = source.isTrigger && source.TryGetComponent<ObjectRespawnTrigger>(out _);
        if (source.isTrigger && !respawnTrigger)
            return;

        if (!colliders.TryGetValue(source, out Collider copy))
        {
            if (source.attachedRigidbody)
                GetBody(source.attachedRigidbody);
            copy = AddCollider(source, GetTransform(source.transform).gameObject);
            if (!copy)
                return;
            colliders.Add(source, copy);
            if (respawnTrigger)
                respawnTriggers.Add(copy);
        }

        if (!ShapeMatches(source, copy))
            CopyShape(source, copy);
        copy.enabled = source.enabled;
        copy.sharedMaterial = source.sharedMaterial;
        copy.isTrigger = source.isTrigger;
        copy.contactOffset = source.contactOffset;
        copy.includeLayers = source.includeLayers;
        copy.excludeLayers = source.excludeLayers;
        copy.layerOverridePriority = source.layerOverridePriority;
    }

    private Transform GetTransform(Transform source)
    {
        if (transforms.TryGetValue(source, out Transform copy))
            return copy;

        Transform parent = source.parent ? GetTransform(source.parent) : root;
        copy = new GameObject(source.name).transform;
        copy.SetParent(parent, false);
        transforms.Add(source, copy);
        return copy;
    }

    private Rigidbody GetBody(Rigidbody source)
    {
        if (bodies.TryGetValue(source, out Rigidbody copy))
            return copy;
        copy = GetTransform(source.transform).gameObject.AddComponent<Rigidbody>();
        bodies.Add(source, copy);
        return copy;
    }

    private static void CopyBodySettings(Rigidbody source, Rigidbody copy)
    {
        copy.isKinematic = source.isKinematic;
        copy.detectCollisions = source.detectCollisions;
        copy.collisionDetectionMode = source.collisionDetectionMode;
        copy.mass = source.mass;
        copy.linearDamping = source.linearDamping;
        copy.angularDamping = source.angularDamping;
        copy.useGravity = source.useGravity;
        copy.constraints = source.constraints;
        copy.includeLayers = source.includeLayers;
        copy.excludeLayers = source.excludeLayers;
        copy.solverIterations = source.solverIterations;
        copy.solverVelocityIterations = source.solverVelocityIterations;
        copy.sleepThreshold = source.sleepThreshold;
        copy.maxAngularVelocity = source.maxAngularVelocity;
        copy.maxLinearVelocity = source.maxLinearVelocity;
        copy.maxDepenetrationVelocity = source.maxDepenetrationVelocity;
        copy.automaticCenterOfMass = source.automaticCenterOfMass;
        if (!source.automaticCenterOfMass)
            copy.centerOfMass = source.centerOfMass;
        copy.automaticInertiaTensor = source.automaticInertiaTensor;
        if (!source.automaticInertiaTensor)
        {
            copy.inertiaTensor = source.inertiaTensor;
            copy.inertiaTensorRotation = source.inertiaTensorRotation;
        }
    }

    private static Collider AddCollider(Collider source, GameObject target) => source switch
    {
        BoxCollider => target.AddComponent<BoxCollider>(),
        SphereCollider => target.AddComponent<SphereCollider>(),
        CapsuleCollider => target.AddComponent<CapsuleCollider>(),
        MeshCollider => target.AddComponent<MeshCollider>(),
        TerrainCollider => target.AddComponent<TerrainCollider>(),
        _ => null
    };

    private static bool ShapeMatches(Collider source, Collider copy) => (source, copy) switch
    {
        (BoxCollider box, BoxCollider other) => box.center.Equals(other.center) && box.size.Equals(other.size),
        (SphereCollider sphere, SphereCollider other) => sphere.center.Equals(other.center) && sphere.radius == other.radius,
        (CapsuleCollider capsule, CapsuleCollider other) => capsule.center.Equals(other.center) &&
            capsule.radius == other.radius && capsule.height == other.height && capsule.direction == other.direction,
        (MeshCollider mesh, MeshCollider other) => mesh.sharedMesh == other.sharedMesh &&
            mesh.cookingOptions == other.cookingOptions && mesh.convex == other.convex,
        (TerrainCollider terrain, TerrainCollider other) => terrain.terrainData == other.terrainData,
        _ => true
    };

    private static void CopyShape(Collider source, Collider copy)
    {
        switch (source, copy)
        {
            case (BoxCollider box, BoxCollider boxCopy):
                boxCopy.center = box.center;
                boxCopy.size = box.size;
                break;
            case (SphereCollider sphere, SphereCollider sphereCopy):
                sphereCopy.center = sphere.center;
                sphereCopy.radius = sphere.radius;
                break;
            case (CapsuleCollider capsule, CapsuleCollider capsuleCopy):
                capsuleCopy.center = capsule.center;
                capsuleCopy.radius = capsule.radius;
                capsuleCopy.height = capsule.height;
                capsuleCopy.direction = capsule.direction;
                break;
            case (MeshCollider mesh, MeshCollider meshCopy):
                meshCopy.cookingOptions = mesh.cookingOptions;
                meshCopy.convex = mesh.convex;
                meshCopy.sharedMesh = mesh.sharedMesh;
                break;
            case (TerrainCollider terrain, TerrainCollider terrainCopy):
                terrainCopy.terrainData = terrain.terrainData;
                break;
        }
    }

    public void Dispose()
    {
        GolfBallImpactRules.SetBall(ball, false);
        foreach (Rigidbody clone in bodies.Values)
            GolfBallImpactRules.SetProtected(clone, false);
        if (previewScene.IsValid() && previewScene.isLoaded)
            SceneManager.UnloadSceneAsync(previewScene);
    }
}
