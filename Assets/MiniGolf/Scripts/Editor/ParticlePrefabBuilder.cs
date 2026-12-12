using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class ParticlePrefabBuilder
{
    private const string PrefabFolder = "Assets/MiniGolf/Prefabs/VFX";
    private const string MaterialFolder = "Assets/MiniGolf/Art/VFX/Materials";

    private static readonly Color Yellow = new(1f, .86f, .32f);
    private static readonly Color Blue = new(.52f, .76f, 1f);
    private static readonly Color Pink = new(1f, .6f, .74f);
    private static readonly Color Cream = new(1f, .98f, .92f);

    [MenuItem("Tools/MiniGolf/Build Particle Prefabs")]
    public static void BuildMissing()
    {
        Directory.CreateDirectory(PrefabFolder);
        Build("VFX_Butterflies", BuildButterflies);
        AssetDatabase.SaveAssets();
    }

    private static void Build(string name, System.Action<GameObject> setup)
    {
        string path = PrefabFolder + "/" + name + ".prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path))
        {
            Debug.Log("Particle prefab kept (already exists): " + path);
            return;
        }
        var root = new GameObject(name);
        try
        {
            setup(root);
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Debug.Log("Particle prefab built: " + path);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static void BuildButterflies(GameObject root)
    {
        var system = NewSystem(root, null, "Butterfly", ParticleSystemSimulationSpace.World);
        var main = system.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(8f, 11f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(.7f, .8f);
        main.startRotation = new ParticleSystem.MinMaxCurve(-25f * Mathf.Deg2Rad, 25f * Mathf.Deg2Rad);
        main.startColor = RandomColors(Yellow, Blue, Pink, Cream);
        main.maxParticles = 3;
        main.prewarm = true;
        Emission(system, .3f);
        var shape = system.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 1.2f;
        shape.scale = new Vector3(1f, .35f, 1f);
        var velocity = system.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.Local;
        velocity.x = 0f;
        velocity.y = 0f;
        velocity.z = 0f;
        velocity.orbitalX = new ParticleSystem.MinMaxCurve(0f, 0f);
        velocity.orbitalY = new ParticleSystem.MinMaxCurve(-.7f, .7f);
        velocity.orbitalZ = new ParticleSystem.MinMaxCurve(0f, 0f);
        velocity.radial = 0f;
        var noise = Noise(system, .5f, .5f, .5f);
        noise.separateAxes = true;
        noise.strengthX = .5f;
        noise.strengthY = .08f;
        noise.strengthZ = .5f;
        Fade(system, 1f, .06f, .94f);
        Sheet(system, 4, 1, ParticleSystemAnimationTimeMode.FPS, 22f, true);
        var collision = system.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.World;
        collision.mode = ParticleSystemCollisionMode.Collision3D;
        collision.collidesWith = LayerMask.GetMask("Default", "Golf", "Hole", "StaticMeshes");
        collision.quality = ParticleSystemCollisionQuality.High;
        collision.enableDynamicColliders = false;
        collision.dampen = .3f;
        collision.bounce = .3f;
        collision.lifetimeLoss = 0f;
        collision.minKillSpeed = 0f;
        collision.radiusScale = .5f;
        collision.colliderForce = 0f;
        collision.sendCollisionMessages = false;
        var limit = system.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.separateAxes = true;
        limit.space = ParticleSystemSimulationSpace.World;
        limit.limitX = 1f;
        limit.limitY = .15f;
        limit.limitZ = 1f;
        limit.dampen = .5f;
    }

    private static ParticleSystem NewSystem(GameObject root, string childName, string material,
                                            ParticleSystemSimulationSpace space)
    {
        GameObject host = root;
        if (childName != null)
        {
            host = new GameObject(childName);
            host.transform.SetParent(root.transform, false);
        }
        var system = host.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main;
        main.duration = 5f;
        main.loop = true;
        main.playOnAwake = true;
        main.useUnscaledTime = false;
        main.simulationSpace = space;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        var shape = system.shape;
        shape.enabled = false;
        var renderer = host.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = LoadMaterial(material);
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.maxParticleSize = 1f;
        return system;
    }

    private static Material LoadMaterial(string name)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/M_VFX_" + name + ".mat");
        if (!material)
            Debug.LogError("Missing particle material M_VFX_" + name + ". Run Tools > MiniGolf > Generate Particle Assets first.");
        return material;
    }

    private static void Emission(ParticleSystem system, float rate)
    {
        var emission = system.emission;
        emission.enabled = true;
        emission.rateOverTime = rate;
    }

    private static ParticleSystem.NoiseModule Noise(ParticleSystem system, float strength, float frequency, float scroll)
    {
        var noise = system.noise;
        noise.enabled = true;
        noise.strength = strength;
        noise.frequency = frequency;
        noise.scrollSpeed = scroll;
        noise.damping = true;
        noise.octaveCount = 1;
        noise.quality = ParticleSystemNoiseQuality.Medium;
        return noise;
    }

    private static void Fade(ParticleSystem system, float peak, float fadeIn, float fadeOut)
    {
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[]
                         {
                             new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peak, fadeIn),
                             new GradientAlphaKey(peak, fadeOut), new GradientAlphaKey(0f, 1f)
                         });
        var color = system.colorOverLifetime;
        color.enabled = true;
        color.color = gradient;
    }

    private static void Sheet(ParticleSystem system, int columns, int rows, ParticleSystemAnimationTimeMode timeMode,
                              float fps, bool randomStart)
    {
        var sheet = system.textureSheetAnimation;
        sheet.enabled = true;
        sheet.mode = ParticleSystemAnimationMode.Grid;
        sheet.numTilesX = columns;
        sheet.numTilesY = rows;
        sheet.animation = ParticleSystemAnimationType.WholeSheet;
        sheet.timeMode = timeMode;
        if (timeMode == ParticleSystemAnimationTimeMode.FPS)
            sheet.fps = fps;
        sheet.startFrame = randomStart ? new ParticleSystem.MinMaxCurve(0f, columns * rows - .01f) : 0f;
    }

    private static ParticleSystem.MinMaxGradient RandomColors(params Color[] colors)
    {
        var keys = new GradientColorKey[colors.Length];
        for (int i = 0; i < colors.Length; i++)
            keys[i] = new GradientColorKey(colors[i], (i + 1f) / colors.Length);
        var gradient = new Gradient { mode = GradientMode.Fixed };
        gradient.SetKeys(keys, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        return new ParticleSystem.MinMaxGradient(gradient) { mode = ParticleSystemGradientMode.RandomColor };
    }
}
