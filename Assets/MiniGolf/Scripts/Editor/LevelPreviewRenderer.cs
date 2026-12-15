using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

internal static class LevelPreviewRenderer
{
    private static readonly string[] Levels = { "Level1", "Level2", "Level3", "Level4", "Tutorial_Ramp" };
    private const string ScenesFolder = "Assets/MiniGolf/Scenes/";
    private const string ModelFolder = "Assets/MiniGolf/Art/Meshes/Previews/";
    private const string OutputFolder = "Assets/MiniGolf/Art/UI/Previews/";
    private const int Width = 1024, Height = 720;
    private const int OutlinePixels = 6;
    private static readonly Color OutlineColor = new(.16f, .18f, .18f, 1f);

    [MenuItem("Tools/Render Level Previews")]
    private static void RenderAll()
    {
        if (Application.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        string previous = SceneManager.GetActiveScene().path;
        try
        {
            for (int i = 0; i < Levels.Length; i++)
            {
                EditorUtility.DisplayProgressBar("Level previews", Levels[i], (float)i / Levels.Length);
                Render(Levels[i]);
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            if (!string.IsNullOrEmpty(previous))
                EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        }
        AssetDatabase.Refresh();
        foreach (string level in Levels)
            ConfigureImporter(OutputFolder + "UI_Preview_" + level + ".png");
        Debug.Log("Level previews rendered to " + OutputFolder);
    }

    private static void Render(string level)
    {
        Scene scene = EditorSceneManager.OpenScene(ScenesFolder + level + ".unity", OpenSceneMode.Single);
        Camera levelCamera = Camera.main;
        if (!levelCamera)
        {
            Debug.LogError("Level preview: no Main Camera in " + level + ".");
            return;
        }

        var kept = new List<Renderer>();
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + "Preview_" + level + ".prefab");
        foreach (Renderer renderer in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
        {
            bool keep = !model && renderer is MeshRenderer && IsScenery(renderer);
            renderer.enabled = keep;
            if (keep)
                kept.Add(renderer);
        }
        if (model)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
            kept.AddRange(instance.GetComponentsInChildren<Renderer>());
        }
        if (kept.Count == 0)
        {
            Debug.LogError("Level preview: nothing to render in " + level + ".");
            return;
        }

        Bounds bounds = kept[0].bounds;
        foreach (Renderer renderer in kept)
            bounds.Encapsulate(renderer.bounds);

        var cameraObject = new GameObject("Preview Camera");
        SceneManager.MoveGameObjectToScene(cameraObject, scene);
        var camera = cameraObject.AddComponent<Camera>();
        camera.enabled = false;
        camera.orthographic = true;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
        camera.allowHDR = false;
        camera.cullingMask = levelCamera.cullingMask;
        var data = cameraObject.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = false;
        data.antialiasing = AntialiasingMode.None;
        Fit(camera, levelCamera.transform.rotation, bounds);

        var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
        camera.targetTexture = target;
        camera.Render();
        RenderTexture.active = target;
        var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
        texture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
        texture.Apply();
        RenderTexture.active = null;
        camera.targetTexture = null;

        Texture2D cropped = CropToAlpha(texture, OutlinePixels + 3);
        Texture2D outlined = AddOutline(cropped, OutlinePixels, OutlineColor);
        Directory.CreateDirectory(OutputFolder);
        File.WriteAllBytes(OutputFolder + "UI_Preview_" + level + ".png", outlined.EncodeToPNG());
        Object.DestroyImmediate(outlined);
        if (cropped != texture)
            Object.DestroyImmediate(cropped);
        Object.DestroyImmediate(texture);
        target.Release();
        Object.DestroyImmediate(target);
    }

    private static Texture2D CropToAlpha(Texture2D source, int margin)
    {
        Color32[] pixels = source.GetPixels32();
        int w = source.width, h = source.height;
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            if (pixels[y * w + x].a < 8)
                continue;
            minX = Mathf.Min(minX, x);
            maxX = Mathf.Max(maxX, x);
            minY = Mathf.Min(minY, y);
            maxY = Mathf.Max(maxY, y);
        }
        if (maxX < 0)
            return source;
        minX = Mathf.Max(0, minX - margin);
        minY = Mathf.Max(0, minY - margin);
        maxX = Mathf.Min(w - 1, maxX + margin);
        maxY = Mathf.Min(h - 1, maxY + margin);
        var result = new Texture2D(maxX - minX + 1, maxY - minY + 1, TextureFormat.RGBA32, false);
        result.SetPixels(source.GetPixels(minX, minY, result.width, result.height));
        result.Apply();
        return result;
    }

    private static Texture2D AddOutline(Texture2D source, int radius, Color color)
    {
        int w = source.width, h = source.height;
        Color[] pixels = source.GetPixels();
        var result = new Color[pixels.Length];
        var offsets = new List<(int x, int y, float weight)>();
        for (int y = -radius - 1; y <= radius + 1; y++)
        for (int x = -radius - 1; x <= radius + 1; x++)
        {
            float weight = Mathf.Clamp01(radius + .5f - Mathf.Sqrt(x * x + y * y));
            if (weight > 0f)
                offsets.Add((x, y, weight));
        }

        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float outline = 0f;
            foreach ((int ox, int oy, float weight) in offsets)
            {
                int sx = x + ox, sy = y + oy;
                if (sx < 0 || sy < 0 || sx >= w || sy >= h)
                    continue;
                outline = Mathf.Max(outline, pixels[sy * w + sx].a * weight);
                if (outline >= 1f)
                    break;
            }
            Color top = pixels[y * w + x];
            float alpha = Mathf.Max(outline, top.a);
            Color mixed = alpha > 0f ? (color * (alpha - top.a) + top) / alpha : Color.clear;
            mixed.a = alpha;
            result[y * w + x] = mixed;
        }

        var texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
        texture.SetPixels(result);
        texture.Apply();
        return texture;
    }

    private static readonly string[] HiddenNames = { "water", "respawn" };

    private static bool IsScenery(Renderer renderer)
    {
        if (renderer.GetComponentInParent<Rigidbody>(true))
            return false;
        GameObject source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(renderer.gameObject);
        foreach (string hidden in HiddenNames)
            if (renderer.name.IndexOf(hidden, System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                (source && source.name.IndexOf(hidden, System.StringComparison.OrdinalIgnoreCase) >= 0))
                return false;
        return true;
    }

    private static void Fit(Camera camera, Quaternion rotation, Bounds bounds)
    {
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        Quaternion inverse = Quaternion.Inverse(rotation);
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3(
                (i & 1) == 0 ? bounds.min.x : bounds.max.x,
                (i & 2) == 0 ? bounds.min.y : bounds.max.y,
                (i & 4) == 0 ? bounds.min.z : bounds.max.z);
            Vector3 local = inverse * (corner - bounds.center);
            min = Vector3.Min(min, local);
            max = Vector3.Max(max, local);
        }
        Vector3 centre = bounds.center + rotation * ((min + max) * .5f);
        float aspect = (float)Width / Height;
        float halfHeight = Mathf.Max((max.y - min.y) * .5f, (max.x - min.x) * .5f / aspect) * 1.06f;
        float depth = bounds.extents.magnitude;
        camera.transform.SetPositionAndRotation(centre - rotation * Vector3.forward * (depth * 2f), rotation);
        camera.orthographicSize = halfHeight;
        camera.aspect = aspect;
        camera.nearClipPlane = .1f;
        camera.farClipPlane = depth * 4f;
    }

    private static void ConfigureImporter(string path)
    {
        if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
            return;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.maxTextureSize = 1024;
        importer.SaveAndReimport();
    }
}
