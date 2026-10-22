#if UNITY_EDITOR
using System;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Revision E instrument UI assets, retaining the once-applied Revision D monitor enlargement.</summary>
public static class Cycle3MonitorVisualRevision
{
    const string AssetFolder = "Assets/_Project/Cycle3/VisualRevisionD/Monitor";
    const string Marker = "C3_Monitor_RevisionD_30Percent";

    public static string Apply()
    {
        if (Application.isPlaying) return "REFUSED: stop Play Mode before changing the monitor.";
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != "Assets/_Project/Scenes/Maingame_MR.unity") return "REFUSED: expected Maingame_MR.";
        var monitor = UnityEngine.Object.FindObjectsByType<CapsuleMonitor>(FindObjectsInactive.Include, FindObjectsSortMode.None).SingleOrDefault();
        if (!monitor || !monitor.displayRoot || !monitor.displayRoot.parent) return "REFUSED: existing CapsuleMonitor/display missing.";
        var computer = monitor.displayRoot.parent;
        if (computer.name != "Computer_3") return "REFUSED: monitor is not attached to Computer_3.";
        EnsureFolder(AssetFolder);
        var font = Font();
        var surface = AssetDatabase.LoadAssetAtPath<Material>(AssetFolder + "/C3_Monitor_Unlit.mat");
        if (!surface)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader) throw new InvalidOperationException("URP Unlit shader unavailable.");
            surface = new Material(shader) { name = "C3_Monitor_Unlit" };
            surface.SetColor("_BaseColor", Color.white);
            surface.SetFloat("_Cull", 0);
            AssetDatabase.CreateAsset(surface, AssetFolder + "/C3_Monitor_Unlit.mat");
        }
        Undo.RecordObject(monitor, "Assign Revision E instrument UI");
        monitor.uiFont = font;
        monitor.uiSurface = surface;
        EditorUtility.SetDirty(monitor);
        var log = new StringBuilder("Monitor Revision E: graphical capsule schematic, real system-status cards, contextual task/action badge and live instruments. Inter Regular Cyrillic + opaque palette assigned.\n");
        if (!computer.Find(Marker))
        {
            var original = PhysicalBounds(computer, monitor.displayRoot);
            Undo.RecordObject(computer, "Enlarge operator monitor 30 percent");
            computer.localScale *= 1.30f;
            var enlarged = PhysicalBounds(computer, monitor.displayRoot);
            // Keep the physical stand planted at the same point on the desktop.
            computer.position += new Vector3(original.center.x - enlarged.center.x, original.min.y - enlarged.min.y, original.center.z - enlarged.center.z);
            var stamp = new GameObject(Marker); Undo.RegisterCreatedObjectUndo(stamp, "Record monitor enlargement");
            stamp.transform.SetParent(computer, false);
            log.AppendLine($"Computer_3 enlarged by 30%. Stand bottom maintained at y={original.min.y:F3}; bounds {original.size:F3} -> {PhysicalBounds(computer, monitor.displayRoot).size:F3}.");
        }
        else log.AppendLine("Physical monitor already enlarged; scale left unchanged.");
        log.AppendLine($"Display local size {monitor.size}; runtime layout fits that rectangle. Existing ray collider clearance retained.");
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        return log.ToString();
    }

    static Bounds PhysicalBounds(Transform computer, Transform display)
    {
        bool found = false;
        var result = new Bounds(computer.position, Vector3.zero);
        foreach (var mesh in computer.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mesh.sharedMesh || mesh.transform.IsChildOf(display)) continue;
            var b = mesh.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var p = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                p = mesh.transform.TransformPoint(p);
                if (!found) { result = new Bounds(p, Vector3.zero); found = true; } else result.Encapsulate(p);
            }
        }
        if (!found) throw new InvalidOperationException("Computer_3 physical mesh bounds unavailable.");
        return result;
    }

    static TMP_FontAsset Font()
    {
        string path = AssetFolder + "/C3_Monitor_InterRegular.asset";
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        if (font) return font;
        var source = AssetDatabase.LoadAssetAtPath<UnityEngine.Font>("Assets/MobileARTemplateAssets/UI/Fonts/Inter-Regular.ttf");
        if (!source) throw new InvalidOperationException("Bundled Inter Regular font not found.");
        font = TMP_FontAsset.CreateFontAsset(source, 72, 8, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic);
        font.name = "C3 Monitor Inter Regular";
        AssetDatabase.CreateAsset(font, path);
        string characters = "";
        for (int c = 32; c <= 126; c++) characters += (char)c;
        for (int c = 0x410; c <= 0x44f; c++) characters += (char)c;
        characters += "Ёё—–…·№°×";
        if (!font.TryAddCharacters(characters, out string missing)) throw new InvalidOperationException("Inter font missing required monitor characters: " + missing);
        foreach (var atlas in font.atlasTextures) if (atlas && !AssetDatabase.Contains(atlas)) AssetDatabase.AddObjectToAsset(atlas, font);
        if (font.material && !AssetDatabase.Contains(font.material)) AssetDatabase.AddObjectToAsset(font.material, font);
        font.material.SetFloat("_OutlineWidth", 0);
        font.material.SetFloat("_FaceDilate", 0);
        font.material.SetFloat("_GlowPower", 0);
        font.atlasPopulationMode = AtlasPopulationMode.Static;
        EditorUtility.SetDirty(font);
        return font;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/');
        EnsureFolder(path.Substring(0, slash));
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }
}
#endif
