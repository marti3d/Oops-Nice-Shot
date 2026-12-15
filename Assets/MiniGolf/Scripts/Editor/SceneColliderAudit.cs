using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Tools > Collider & Layer List.
/// Lists every object in the chosen scenes that has a mesh or a collider: its layer, and which colliders it has.
/// Objects can be checked in the list and given a MeshCollider in one go.
/// </summary>
internal sealed class SceneColliderAudit : EditorWindow
{
    private const string ScenesFolder = "Assets/MiniGolf/Scenes";

    private enum Filter { All, WithCollider, WithoutCollider }

    private sealed class Entry
    {
        public string ScenePath, Path, Layer, Colliders, GlobalId;
        public bool HasMesh, HasCollider, HasMeshCollider, Inactive, Checked;
        public bool Checkable => HasMesh && !HasMeshCollider;
    }

    private sealed class SceneResult
    {
        public string Name, Path;
        public readonly List<Entry> Entries = new();
        public bool Foldout = true;
    }

    private readonly List<SceneResult> results = new();
    private readonly Dictionary<string, bool> layerFoldouts = new();
    private List<string> scenePaths = new();
    private HashSet<string> chosenScenes = new();
    private Filter show = Filter.All;
    private string layerFilter = "All layers";
    private string search = "";
    private Vector2 scroll;

    [MenuItem("Tools/Collider & Layer List")]
    private static void Open() => GetWindow<SceneColliderAudit>("Collider List").Show();

    private void OnEnable() => RefreshSceneList();

    private void RefreshSceneList()
    {
        var build = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path);
        var folder = Directory.Exists(ScenesFolder)
            ? AssetDatabase.FindAssets("t:Scene", new[] { ScenesFolder }).Select(AssetDatabase.GUIDToAssetPath)
            : Enumerable.Empty<string>();
        scenePaths = build.Concat(folder).Distinct().ToList();
        chosenScenes = new HashSet<string>(scenePaths);
    }

    // ---------------------------------------------------------------- GUI
    private void OnGUI()
    {
        DrawSceneChooser();
        EditorGUILayout.Space(4);
        DrawToolbar();

        if (results.Count == 0)
        {
            EditorGUILayout.HelpBox("Choose scenes and press List. Click an object to select it.", MessageType.None);
            return;
        }

        scroll = EditorGUILayout.BeginScrollView(scroll);
        foreach (var r in results) DrawScene(r);
        EditorGUILayout.EndScrollView();
    }

    private void DrawSceneChooser()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            foreach (var path in scenePaths)
            {
                bool on = chosenScenes.Contains(path);
                bool now = GUILayout.Toggle(on, Path.GetFileNameWithoutExtension(path), "Button");
                if (now != on) { if (now) chosenScenes.Add(path); else chosenScenes.Remove(path); }
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Refresh", GUILayout.Width(60))) RefreshSceneList();
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            GUI.enabled = chosenScenes.Count > 0;
            if (GUILayout.Button("List chosen scenes", GUILayout.Height(24))) ListScenes(scenePaths.Where(chosenScenes.Contains).ToList());
            GUI.enabled = true;
            if (GUILayout.Button("List open scenes", GUILayout.Height(24), GUILayout.Width(140))) ListOpenScenes();
        }
    }

    private void DrawToolbar()
    {
        var layers = new[] { "All layers" }.Concat(results.SelectMany(r => r.Entries).Select(e => e.Layer).Distinct().OrderBy(l => l)).ToArray();
        int layerIndex = Mathf.Max(0, Array.IndexOf(layers, layerFilter));

        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            show = (Filter)GUILayout.Toolbar((int)show, new[] { "All", "With collider", "Without collider" }, EditorStyles.toolbarButton);
            GUILayout.Space(8);
            layerFilter = layers[EditorGUILayout.Popup(layerIndex, layers, EditorStyles.toolbarPopup, GUILayout.Width(130))];
            GUILayout.Space(8);
            search = GUILayout.TextField(search, EditorStyles.toolbarSearchField, GUILayout.MinWidth(120));
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Copy list", EditorStyles.toolbarButton)) EditorGUIUtility.systemCopyBuffer = BuildReport();
        }

        if (results.Count == 0) return;
        int checkedCount = results.Sum(r => r.Entries.Count(e => e.Checked));
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            if (GUILayout.Button("Check all shown", EditorStyles.toolbarButton))
                foreach (var e in results.SelectMany(r => r.Entries).Where(e => Visible(e) && e.Checkable)) e.Checked = true;
            if (GUILayout.Button("Uncheck all", EditorStyles.toolbarButton))
                foreach (var e in results.SelectMany(r => r.Entries)) e.Checked = false;
            GUILayout.Label($"{checkedCount} checked", EditorStyles.miniLabel);
            GUILayout.FlexibleSpace();
            GUI.enabled = checkedCount > 0;
            if (GUILayout.Button($"Add MeshCollider to {checkedCount} checked", EditorStyles.toolbarButton))
            {
                AddMeshColliders();
                GUIUtility.ExitGUI(); // the list changed under this GUI pass, start a fresh one
            }
            GUI.enabled = true;
        }
    }

    private void DrawScene(SceneResult r)
    {
        int with = r.Entries.Count(e => e.HasCollider);
        r.Foldout = EditorGUILayout.BeginFoldoutHeaderGroup(r.Foldout,
            $"{r.Name}   —   {r.Entries.Count} objects, {with} with collider, {r.Entries.Count - with} without");
        if (r.Foldout)
        {
            foreach (var group in r.Entries.Where(Visible).GroupBy(e => e.Layer).OrderBy(g => g.Key))
            {
                string key = r.Path + "|" + group.Key;
                if (!layerFoldouts.TryGetValue(key, out bool open)) open = true;
                int gWith = group.Count(e => e.HasCollider);
                var checkable = group.Where(e => e.Checkable).ToList();
                using (new EditorGUILayout.HorizontalScope())
                {
                    open = EditorGUILayout.Foldout(open,
                        $"Layer: {group.Key}   ({group.Count()} — {gWith} with collider, {group.Count() - gWith} without)", true);
                    GUILayout.FlexibleSpace();
                    GUI.enabled = checkable.Count > 0;
                    bool all = checkable.Count > 0 && checkable.All(e => e.Checked);
                    if (GUILayout.Toggle(all, "Check layer", EditorStyles.miniButton, GUILayout.Width(90)) != all)
                        foreach (var e in checkable) e.Checked = !all;
                    GUI.enabled = true;
                }
                layerFoldouts[key] = open;
                if (!open) continue;

                EditorGUI.indentLevel++;
                foreach (var e in group) DrawEntry(e);
                EditorGUI.indentLevel--;
            }
        }
        EditorGUILayout.EndFoldoutHeaderGroup();
        EditorGUILayout.Space(6);
    }

    private static void DrawEntry(Entry e)
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Space(18);
            GUI.enabled = e.Checkable;
            e.Checked = GUILayout.Toggle(e.Checked && e.Checkable, GUIContent.none, GUILayout.Width(16));
            GUI.enabled = true;
            var old = GUI.contentColor;
            GUI.contentColor = e.HasCollider ? new Color(.55f, .9f, .55f) : new Color(1f, .55f, .5f);
            GUILayout.Label(e.HasCollider ? "✔" : "✘", GUILayout.Width(16));
            GUI.contentColor = old;

            if (GUILayout.Button(e.Path + (e.Inactive ? "  (inactive)" : ""), EditorStyles.linkLabel)) Select(e);
            GUILayout.FlexibleSpace();
            GUILayout.Label(e.Colliders + (e.HasMesh ? "" : "  · no mesh"), EditorStyles.miniLabel);
        }
    }

    private bool Visible(Entry e)
    {
        if (show == Filter.WithCollider && !e.HasCollider) return false;
        if (show == Filter.WithoutCollider && e.HasCollider) return false;
        if (layerFilter != "All layers" && e.Layer != layerFilter) return false;
        return string.IsNullOrEmpty(search) ||
               e.Path.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
               e.Colliders.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static void Select(Entry e)
    {
        var scene = SceneManager.GetSceneByPath(e.ScenePath);
        if (!scene.isLoaded)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(e.ScenePath, OpenSceneMode.Single);
        }

        if (GlobalObjectId.TryParse(e.GlobalId, out var id) &&
            GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) is GameObject go)
        {
            Selection.activeGameObject = go;
            EditorGUIUtility.PingObject(go);
        }
    }

    // ---------------------------------------------------------------- Listing
    private void ListScenes(List<string> paths)
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        results.Clear();
        try
        {
            for (int i = 0; i < paths.Count; i++)
            {
                string path = paths[i];
                EditorUtility.DisplayProgressBar("Collider List", Path.GetFileNameWithoutExtension(path), (float)i / paths.Count);
                var scene = SceneManager.GetSceneByPath(path);
                bool wasLoaded = scene.isLoaded;
                if (!wasLoaded) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                results.Add(ListScene(scene));
                if (!wasLoaded) EditorSceneManager.CloseScene(scene, true);
            }
        }
        finally { EditorUtility.ClearProgressBar(); }
        Repaint();
    }

    private void ListOpenScenes()
    {
        results.Clear();
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            var s = SceneManager.GetSceneAt(i);
            if (s.isLoaded) results.Add(ListScene(s));
        }
        Repaint();
    }

    private static SceneResult ListScene(Scene scene)
    {
        var r = new SceneResult { Name = scene.name, Path = scene.path };
        foreach (var t in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)))
        {
            var go = t.gameObject;
            bool hasMesh = HasMesh(go);
            var colliders = go.GetComponents<Collider>();
            if (!hasMesh && colliders.Length == 0) continue;

            string layer = LayerMask.LayerToName(go.layer);
            r.Entries.Add(new Entry
            {
                ScenePath = scene.path,
                Path = HierarchyPath(t),
                Layer = string.IsNullOrEmpty(layer) ? $"Layer {go.layer}" : layer,
                HasMesh = hasMesh,
                HasCollider = colliders.Length > 0,
                HasMeshCollider = colliders.Any(c => c is MeshCollider),
                Colliders = colliders.Length == 0 ? "No collider" : string.Join(", ", colliders.Select(Describe)),
                Inactive = !go.activeInHierarchy,
                GlobalId = GlobalObjectId.GetGlobalObjectIdSlow(go).ToString()
            });
        }
        r.Entries.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        return r;
    }

    // ---------------------------------------------------------------- Adding colliders
    private void AddMeshColliders()
    {
        var byScene = results.SelectMany(r => r.Entries).Where(e => e.Checked && e.Checkable)
                             .GroupBy(e => e.ScenePath).ToList();
        int total = byScene.Sum(g => g.Count());
        var closed = byScene.Where(g => !SceneManager.GetSceneByPath(g.Key).isLoaded)
                            .Select(g => Path.GetFileNameWithoutExtension(g.Key)).ToList();

        string message = $"Add a MeshCollider to {total} object(s) in {byScene.Count} scene(s)?";
        if (closed.Count > 0)
            message += $"\n\nThese scenes aren't open, so they will be opened, changed and saved: {string.Join(", ", closed)}.";
        if (closed.Count < byScene.Count)
            message += "\n\nOpen scenes are changed but not saved (Ctrl+Z undoes it).";
        if (!EditorUtility.DisplayDialog("Add MeshColliders", message, "Add", "Cancel")) return;

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Add MeshColliders");
        int group = Undo.GetCurrentGroup();
        int added = 0;

        try
        {
            int i = 0;
            foreach (var sceneGroup in byScene)
            {
                EditorUtility.DisplayProgressBar("Add MeshColliders", Path.GetFileNameWithoutExtension(sceneGroup.Key), (float)i++ / byScene.Count);
                var scene = SceneManager.GetSceneByPath(sceneGroup.Key);
                bool wasLoaded = scene.isLoaded;
                if (!wasLoaded) scene = EditorSceneManager.OpenScene(sceneGroup.Key, OpenSceneMode.Additive);

                foreach (var e in sceneGroup)
                {
                    if (!GlobalObjectId.TryParse(e.GlobalId, out var id) ||
                        GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) is not GameObject go ||
                        go.GetComponent<MeshCollider>())
                        continue;

                    var mesh = MeshOf(go);
                    if (!mesh) continue;
                    var collider = Undo.AddComponent<MeshCollider>(go);
                    collider.sharedMesh = mesh;
                    added++;
                }

                EditorSceneManager.MarkSceneDirty(scene);
                if (!wasLoaded)
                {
                    EditorSceneManager.SaveScene(scene);
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }
        finally { EditorUtility.ClearProgressBar(); }

        Undo.CollapseUndoOperations(group);
        Debug.Log($"Collider List: added {added} MeshCollider(s).");
        RefreshResults(byScene.Select(g => g.Key));
    }

    // Re-read the changed scenes so the list shows the new colliders.
    private void RefreshResults(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            int index = results.FindIndex(r => r.Path == path);
            if (index < 0) continue;
            var scene = SceneManager.GetSceneByPath(path);
            bool wasLoaded = scene.isLoaded;
            if (!wasLoaded) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            bool foldout = results[index].Foldout;
            results[index] = ListScene(scene);
            results[index].Foldout = foldout;
            if (!wasLoaded) EditorSceneManager.CloseScene(scene, true);
        }
        Repaint();
    }

    private static Mesh MeshOf(GameObject go)
    {
        if (go.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh) return mf.sharedMesh;
        return go.TryGetComponent<SkinnedMeshRenderer>(out var smr) ? smr.sharedMesh : null;
    }

    private static string Describe(Collider c)
    {
        string name = c.GetType().Name;
        var tags = new List<string>();
        if (c.isTrigger) tags.Add("trigger");
        if (c is MeshCollider mc && mc.convex) tags.Add("convex");
        if (!c.enabled) tags.Add("disabled");
        return tags.Count == 0 ? name : $"{name} ({string.Join(", ", tags)})";
    }

    private static bool HasMesh(GameObject go) =>
        go.GetComponent<SkinnedMeshRenderer>() ||
        (go.GetComponent<MeshRenderer>() && go.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh);

    private static string HierarchyPath(Transform t)
    {
        var sb = new StringBuilder(t.name);
        for (var p = t.parent; p; p = p.parent) sb.Insert(0, p.name + "/");
        return sb.ToString();
    }

    private string BuildReport()
    {
        var sb = new StringBuilder();
        foreach (var r in results)
        {
            sb.AppendLine($"## {r.Name}");
            foreach (var group in r.Entries.Where(Visible).GroupBy(e => e.Layer).OrderBy(g => g.Key))
            {
                sb.AppendLine($"  Layer: {group.Key}");
                foreach (var e in group)
                    sb.AppendLine($"    [{(e.HasCollider ? "X" : " ")}] {e.Path}{(e.Inactive ? " (inactive)" : "")} — {e.Colliders}{(e.HasMesh ? "" : " · no mesh")}");
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }
}
