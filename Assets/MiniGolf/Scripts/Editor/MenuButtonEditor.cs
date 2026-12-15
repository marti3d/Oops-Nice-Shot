using UnityEditor;
using UnityEditor.UI;

[CustomEditor(typeof(MenuButton), true)]
[CanEditMultipleObjects]
internal sealed class MenuButtonEditor : ButtonEditor
{
    private static readonly string[] Fields =
    {
        "face", "animate", "hoverScale", "pressDepth", "hoverOutline", "hoverZoomTarget", "hoverZoom",
        "hoverTargetLift", "hoverTargetTilt"
    };

    public override void OnInspectorGUI()
    {
        base.OnInspectorGUI();
        serializedObject.Update();
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Menu Button", EditorStyles.boldLabel);
        foreach (string field in Fields)
        {
            SerializedProperty property = serializedObject.FindProperty(field);
            if (property != null)
                EditorGUILayout.PropertyField(property);
            else
                EditorGUILayout.HelpBox($"MenuButton has no serialized field '{field}'. " +
                                        "Update the list in MenuButtonEditor.", MessageType.Warning);
        }
        serializedObject.ApplyModifiedProperties();
    }
}
