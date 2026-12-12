using UnityEditor;
using UnityEngine;

internal static class GolfObstacleGizmos
{
    [InitializeOnLoadMethod]
    private static void Register() => SceneView.duringSceneGui += DrawSelected;

    private static void DrawSelected(SceneView view)
    {
        if (!view.drawGizmos || Event.current.type != EventType.Repaint)
            return;

        foreach (GameObject selected in Selection.gameObjects)
        {
            if (selected.TryGetComponent<GolfSpring>(out var spring))
                spring.DrawSceneGizmos();
            if (selected.TryGetComponent<GolfFan>(out var fan))
                fan.DrawSceneGizmos();
        }
    }
}
