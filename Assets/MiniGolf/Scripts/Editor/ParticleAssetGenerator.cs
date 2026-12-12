using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class ParticleAssetGenerator
{
    private const string TextureFolder = "Assets/MiniGolf/Art/VFX/Textures";
    private const string MaterialFolder = "Assets/MiniGolf/Art/VFX/Materials";
    private const string ParticleShader = "Universal Render Pipeline/Particles/Unlit";

    private static readonly Color Dark = new(.15f, .14f, .17f, 1f);

    [MenuItem("Tools/MiniGolf/Generate Particle Assets")]
    public static void GenerateAll()
    {
        Directory.CreateDirectory(TextureFolder);
        Directory.CreateDirectory(MaterialFolder);

        Save("T_VFX_Butterfly", Sheet(4, 1, 128, 128, Butterfly));
        AssetDatabase.Refresh();

        CreateMaterial("Butterfly");
        AssetDatabase.SaveAssets();
        Debug.Log("Particle assets generated in " + TextureFolder + " and " + MaterialFolder + ".");
    }

    private static Texture2D Sheet(int columns, int rows, int frameWidth, int frameHeight,
                                   Func<int, Vector2, Color> shape)
    {
        const int samples = 4;
        var texture = new Texture2D(columns * frameWidth, rows * frameHeight, TextureFormat.RGBA32, false);
        var pixels = new Color[texture.width * texture.height];
        float aspect = (float)frameWidth / frameHeight;
        for (int row = 0; row < rows; row++)
        for (int column = 0; column < columns; column++)
        {
            int frame = row * columns + column;
            for (int y = 0; y < frameHeight; y++)
            for (int x = 0; x < frameWidth; x++)
            {
                Color sum = Color.clear;
                Color rgb = Color.clear;
                float rgbWeight = 0f;
                for (int sy = 0; sy < samples; sy++)
                for (int sx = 0; sx < samples; sx++)
                {
                    var p = new Vector2(((x + (sx + .5f) / samples) / frameWidth - .5f) * aspect,
                                        (y + (sy + .5f) / samples) / frameHeight - .5f);
                    Color c = shape(frame, p);
                    sum.a += c.a;
                    rgb += c * c.a;
                    rgbWeight += c.a;
                }
                float alpha = sum.a / (samples * samples);
                Color final = rgbWeight > 0f ? rgb / rgbWeight : Color.white;
                final.a = alpha;
                int px = column * frameWidth + x;
                int py = (rows - 1 - row) * frameHeight + y;
                pixels[py * texture.width + px] = final;
            }
        }
        texture.SetPixels(pixels);
        return texture;
    }

    private static void Save(string name, Texture2D texture)
    {
        string path = TextureFolder + "/" + name + ".png";
        File.WriteAllBytes(path, texture.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Default;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Bilinear;
        importer.sRGBTexture = true;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();
    }

    private static void CreateMaterial(string name)
    {
        string path = MaterialFolder + "/M_VFX_" + name + ".mat";
        var shader = Shader.Find(ParticleShader);
        if (!shader)
        {
            Debug.LogError("Shader not found: " + ParticleShader);
            return;
        }
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = shader;
        material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TextureFolder + "/T_VFX_" + name + ".png"));
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_Cull", 0f);
        material.SetFloat("_ColorMode", 0f);
        material.SetFloat("_ZWrite", 0f);
        material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        material.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.SetOverrideTag("RenderType", "Transparent");
        material.SetFloat("_QueueOffset", 0f);
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        material.SetShaderPassEnabled("DepthOnly", false);
        material.SetShaderPassEnabled("ShadowCaster", false);
        EditorUtility.SetDirty(material);
    }

    private static float Ellipse(Vector2 p, Vector2 center, Vector2 radii, float degrees)
    {
        Vector2 q = Rotate(p - center, -degrees);
        float k = new Vector2(q.x / radii.x, q.y / radii.y).magnitude;
        return (k - 1f) * Mathf.Min(radii.x, radii.y);
    }

    private static float Segment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-8f, ab.sqrMagnitude));
        return (p - (a + ab * t)).magnitude;
    }

    private static Vector2 Rotate(Vector2 v, float degrees)
    {
        float r = degrees * Mathf.Deg2Rad;
        float c = Mathf.Cos(r), s = Mathf.Sin(r);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }

    private static Color Butterfly(int frame, Vector2 p)
    {
        float open = frame switch { 0 => 1f, 1 => .62f, 2 => .25f, _ => .62f };
        Vector2 m = new(Mathf.Abs(p.x), p.y);
        float fore = Ellipse(m, new Vector2(.04f + .15f * open, .08f), new Vector2(.15f * open + .01f, .16f), 0f);
        float hind = Ellipse(m, new Vector2(.04f + .1f * open, -.12f), new Vector2(.1f * open + .01f, .11f), 0f);
        float body = Segment(p, new Vector2(0f, -.2f), new Vector2(0f, .17f)) - .04f;
        float antennae = Mathf.Min(Segment(m, new Vector2(.015f, .2f), new Vector2(.09f, .33f)) - .012f,
                                   (m - new Vector2(.09f, .33f)).magnitude - .028f);
        if (Mathf.Min(body, antennae) < 0f)
            return Dark;
        return Mathf.Min(fore, hind) < 0f ? Color.white : new Color(Dark.r, Dark.g, Dark.b, 0f);
    }
}
