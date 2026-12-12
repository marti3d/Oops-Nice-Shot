using UnityEditor;
using UnityEditor.UI;

[CustomEditor(typeof(MenuButton), true)]
[CanEditMultipleObjects]
internal sealed class MenuButtonEditor : ButtonEditor
{
    private static readonly string[] Fields =
    {
        "face", "animate", "hoverLift", "hoverScale", "pressDepth", "hoverOutline", "hoverZoomTarget", "hoverZoom",
        "hoverTargetLift", "hoverTargetTilt"
    };

    public override void OnInspectorGUI()
    {
        base.OnInspectorGUI();
        serializedObject.Update();
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Menu Button", EditorStyles.boldLabel);
        foreach (string field in Fields)
            EditorGUILayout.PropertyField(serializedObject.FindProperty(field));
        serializedObject.ApplyModifiedProperties();
    }
}
