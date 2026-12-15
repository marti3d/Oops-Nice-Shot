using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(Camera))]
public sealed class WaterlineTintController : MonoBehaviour
{
    [MiniGolfFoldout("Material")]
    [Tooltip("M_WaterlineTint, the material used by the Waterline Tint renderer feature.")]
    [SerializeField] private Material waterlineTintMaterial;

    [MiniGolfFoldout("Tint")]
    [Tooltip("Colour multiplied over the walls at the waterline.")]
    [SerializeField] private Color tintColor = new(0.22f, 0.32f, 0.55f, 1f);
    [Range(0f, 1f)]
    [Tooltip("How strongly the tint is applied at the waterline. 0 turns the effect off.")]
    [SerializeField] private float strength = 0.85f;

    [MiniGolfFoldout("Height")]
    [Tooltip("Optional. Water surface; its Y position is used as the waterline. Leave empty to use Water Height.")]
    [SerializeField] private Transform waterSurface;
    [Tooltip("World Y of the waterline, used when Water Surface is not assigned.")]
    [SerializeField] private float waterHeight = 2.9f;
    [Range(0.1f, 20f)]
    [Tooltip("Height above the waterline where the tint has completely faded out, in world units.")]
    [SerializeField] private float fadeHeight = 8f;
    [Range(0.25f, 4f)]
    [Tooltip("Shape of the fade: 1 is linear, higher values keep the tint closer to the water.")]
    [SerializeField] private float falloff = 1f;

    [MiniGolfFoldout("Surfaces")]
    [Range(0.05f, 0.95f)]
    [Tooltip("Surfaces whose normal Y is below this value count as walls. Lower = only steeper walls.")]
    [SerializeField] private float wallThreshold = 0.5f;

    private static readonly int TintColorId = Shader.PropertyToID("_TintColor");
    private static readonly int StrengthId = Shader.PropertyToID("_Strength");
    private static readonly int WaterHeightId = Shader.PropertyToID("_WaterHeight");
    private static readonly int FadeHeightId = Shader.PropertyToID("_FadeHeight");
    private static readonly int FalloffId = Shader.PropertyToID("_Falloff");
    private static readonly int WallMinId = Shader.PropertyToID("_WallMin");

    public float WaterlineHeight => waterSurface != null ? waterSurface.position.y : waterHeight;

    public float Strength
    {
        get => strength;
        set
        {
            strength = Mathf.Clamp01(value);
            ApplyToMaterial();
        }
    }

    private void Awake()
    {
        if (Application.isPlaying && waterlineTintMaterial == null)
        {
            Debug.LogError($"{nameof(WaterlineTintController)}: Waterline Tint Material is not assigned.", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        ApplyToMaterial();
    }

    private void OnValidate()
    {
        ApplyToMaterial();
    }

    private void LateUpdate()
    {
        if (waterlineTintMaterial != null && waterSurface != null
            && !Mathf.Approximately(waterlineTintMaterial.GetFloat(WaterHeightId), WaterlineHeight))
        {
            waterlineTintMaterial.SetFloat(WaterHeightId, WaterlineHeight);
        }
    }

    private void ApplyToMaterial()
    {
        if (waterlineTintMaterial == null)
            return;

        if (waterlineTintMaterial.GetColor(TintColorId) != tintColor)
            waterlineTintMaterial.SetColor(TintColorId, tintColor);
        SetIfChanged(StrengthId, strength);
        SetIfChanged(WaterHeightId, WaterlineHeight);
        SetIfChanged(FadeHeightId, fadeHeight);
        SetIfChanged(FalloffId, falloff);
        SetIfChanged(WallMinId, wallThreshold);
    }

    // Writing an unchanged value still dirties the material asset, so skip it.
    private void SetIfChanged(int id, float value)
    {
        if (waterlineTintMaterial.GetFloat(id) != value)
            waterlineTintMaterial.SetFloat(id, value);
    }
}
