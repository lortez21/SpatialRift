#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEngine;

public static partial class SpatialRiftBridgeCommands
{
    const string MonitorStyleAssetPath = "Assets/_Project/Cycle3/Resources/Cycle3/MonitorStyle.asset";
    const string MonitorStyleInterPath = "Assets/_Project/Cycle3/VisualRevisionD/Monitor/C3_Monitor_InterRegular.asset";

    /// <summary>Creates only the missing profile. Never replaces an asset or saves a scene.</summary>
    public static string C3MonitorStyleCreate(string args)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return "REFUSED: stop Play Mode before creating the monitor style asset.";
        var existing = AssetDatabase.LoadMainAssetAtPath(MonitorStyleAssetPath);
        if (existing)
            return existing is CapsuleMonitorStyle current
                ? "UNCHANGED: monitor style already exists; no fields overwritten. " + MonitorStyleAssetPath + " | Revision " + current.Revision
                : "REFUSED: the destination is already occupied by a different asset. " + MonitorStyleAssetPath;
        // Do not overwrite an on-disk asset that the database has not imported or cannot load.
        string absolutePath = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", MonitorStyleAssetPath));
        if (System.IO.File.Exists(absolutePath))
            return "REFUSED: an existing file occupies the style path but is not a loaded asset. " + MonitorStyleAssetPath;

        string parent = "Assets";
        foreach (var folder in new[] { "_Project", "Cycle3", "Resources", "Cycle3" })
        {
            string path = parent + "/" + folder;
            if (!AssetDatabase.IsValidFolder(path) && string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, folder)))
                return "REFUSED: could not create asset folder " + path;
            parent = path;
        }

        var style = ScriptableObject.CreateInstance<CapsuleMonitorStyle>();
        style.name = "MonitorStyle";
        style.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(MonitorStyleInterPath);
        AssetDatabase.CreateAsset(style, MonitorStyleAssetPath);
        EditorUtility.SetDirty(style);
        AssetDatabase.SaveAssetIfDirty(style);
        return "CREATED: " + MonitorStyleAssetPath + " | Resources.Load<CapsuleMonitorStyle>(\"" + CapsuleMonitorStyle.ResourcePath
            + "\") | font=" + (style.font ? MonitorStyleInterPath : "not assigned; monitor font fallback remains")
            + " | Revision " + style.Revision + ". No scene changed or saved.";
    }

    /// <summary>Selects the existing profile for manual Inspector editing; does not create or modify it.</summary>
    public static string C3MonitorStyleOpen(string args)
    {
        var style = AssetDatabase.LoadAssetAtPath<CapsuleMonitorStyle>(MonitorStyleAssetPath);
        if (!style) return "REFUSED: monitor style is missing; use C3MonitorStyleCreate in Edit Mode first.";
        Selection.activeObject = style;
        EditorGUIUtility.PingObject(style);
        return "SELECTED: " + MonitorStyleAssetPath + " | Revision " + style.Revision + ". Asset values and scene unchanged.";
    }
}
#endif
