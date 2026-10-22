#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Verbs for SpatialRiftDevBridge (Editor-only development automation).</summary>
public static partial class SpatialRiftBridgeCommands
{
    public static string Ping(string a) => "pong compiling=" + EditorApplication.isCompiling + " playing=" + EditorApplication.isPlaying;

    public static string Status(string a)
    {
        var s = SceneManager.GetActiveScene();
        return $"playing={EditorApplication.isPlaying} paused={EditorApplication.isPaused} compiling={EditorApplication.isCompiling} updating={EditorApplication.isUpdating} scene={s.path} dirty={s.isDirty} time={EditorApplication.timeSinceStartup:F1}";
    }

    public static string Refresh(string a) { AssetDatabase.Refresh(); return "refresh requested"; }

    static readonly string[] AllowedGit = { "status", "log", "branch", "add", "commit", "switch", "rev-parse", "diff", "check-ignore", "ls-files", "show", "config", "lfs" };
    public static string Git(string a)
    {
        var first = a.Trim().Split(' ')[0];
        if (!AllowedGit.Contains(first)) return "REFUSED git " + first;
        if (a.Contains("--force") || a.Contains(" -f ") || a.Contains("push") || a.Contains("reset") || a.Contains("clean")) return "REFUSED unsafe git args";
        if (first == "config" && !a.Contains("--get") && !a.Contains("--list")) return "REFUSED config write";
        if (first == "lfs" && !(a.Contains("version") || a.Contains("status") || a.Contains("ls-files"))) return "REFUSED lfs subcommand";
        return SpatialRiftDevBridge.RunProcess("git", a, 180000);
    }

    public static string Play(string a) { if (EditorApplication.isPlaying) return "already playing"; EditorApplication.isPlaying = true; return "entering play"; }
    public static string Stop(string a) { if (!EditorApplication.isPlaying) return "not playing"; EditorApplication.isPlaying = false; return "exiting play"; }

    public static string SaveScene(string a)
    {
        if (EditorApplication.isPlaying) return "REFUSED: in play mode";
        var s = SceneManager.GetActiveScene();
        bool ok = EditorSceneManager.SaveScene(s);
        AssetDatabase.SaveAssets();
        return "saved=" + ok + " " + s.path;
    }

    public static string Focus(string a) { EditorApplication.ExecuteMenuItem("Window/General/Game"); return "game view"; }

    // ---------- Inspection ----------
    public static string Path(Transform t) => t.parent ? Path(t.parent) + "/" + t.name : t.name;

    public static Transform Find(string path)
    {
        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (root.name == path) return root.transform;
            if (path.StartsWith(root.name + "/"))
            {
                var t = root.transform.Find(path.Substring(root.name.Length + 1));
                if (t) return t;
            }
        }
        foreach (var t in Resources.FindObjectsOfTypeAll<Transform>())
            if (t.gameObject.scene.IsValid() && (t.name == path || Path(t).EndsWith(path))) return t;
        return null;
    }

    static string V(Vector3 v) => $"({v.x:F3},{v.y:F3},{v.z:F3})";

    public static string Tree(string a)
    {
        var parts = a.Split('|');
        var t = Find(parts[0].Trim());
        int depth = parts.Length > 1 ? int.Parse(parts[1]) : 2;
        if (!t) return "not found " + parts[0];
        var sb = new StringBuilder();
        Walk(t, 0, depth, sb);
        return sb.ToString();
    }

    static void Walk(Transform t, int d, int max, StringBuilder sb)
    {
        var comps = string.Join(",", t.GetComponents<Component>().Where(c => c && !(c is Transform)).Select(c => c.GetType().Name));
        sb.Append(new string(' ', d * 2)).Append(t.name).Append(t.gameObject.activeSelf ? "" : " (INACTIVE)")
          .Append(" pos=").Append(V(t.position)).Append(" eul=").Append(V(t.eulerAngles)).Append(" ls=").Append(V(t.lossyScale))
          .Append(" [").Append(comps).Append("]");
        var r = t.GetComponent<Renderer>(); if (r) sb.Append(" rb=").Append(V(r.bounds.center)).Append("/").Append(V(r.bounds.size));
        var c = t.GetComponent<Collider>(); if (c) sb.Append(" cb=").Append(V(c.bounds.center)).Append("/").Append(V(c.bounds.size)).Append(c.isTrigger ? " trig" : "");
        sb.AppendLine();
        if (d < max) foreach (Transform ch in t) Walk(ch, d + 1, max, sb);
        else if (t.childCount > 0) sb.Append(new string(' ', d * 2 + 2)).AppendLine("... " + t.childCount + " children");
    }

    /// <summary>Aggregated renderer/collider bounds of every direct child.</summary>
    public static string ChildBounds(string a)
    {
        var t = Find(a.Trim());
        if (!t) return "not found";
        var sb = new StringBuilder();
        foreach (Transform ch in t)
        {
            var b = Agg(ch);
            sb.AppendLine($"{ch.name} active={ch.gameObject.activeInHierarchy} pos={V(ch.position)} eul={V(ch.eulerAngles)} bounds={(b.HasValue ? V(b.Value.center) + "/" + V(b.Value.size) : "none")} colliders={ch.GetComponentsInChildren<Collider>(true).Length}");
        }
        var all = Agg(t);
        sb.AppendLine("TOTAL " + (all.HasValue ? V(all.Value.min) + " .. " + V(all.Value.max) : "none"));
        return sb.ToString();
    }

    public static Bounds? Agg(Transform t)
    {
        Bounds? b = null;
        foreach (var r in t.GetComponentsInChildren<Renderer>(false))
        {
            if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
            if (b.HasValue) { var x = b.Value; x.Encapsulate(r.bounds); b = x; } else b = r.bounds;
        }
        return b;
    }

    /// <summary>Lists colliders whose bounds intersect a world box: "cx,cy,cz|sx,sy,sz".</summary>
    public static string Colliders(string a)
    {
        var p = a.Split('|');
        Vector3 c = P(p[0]), s = P(p[1]);
        var box = new Bounds(c, s);
        var sb = new StringBuilder();
        foreach (var col in UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (col.enabled && box.Intersects(col.bounds))
                sb.AppendLine($"{Path(col.transform)} {col.GetType().Name} {(col.isTrigger ? "trig " : "")}b={V(col.bounds.center)}/{V(col.bounds.size)}");
        return sb.ToString();
    }

    public static Vector3 P(string s) { var f = s.Split(',').Select(x => float.Parse(x.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray(); return new Vector3(f[0], f[1], f[2]); }

    /// <summary>Horizontal raycast fan from a point: "x,y,z|count".</summary>
    public static string Fan(string a)
    {
        var p = a.Split('|'); var o = P(p[0]); int n = p.Length > 1 ? int.Parse(p[1]) : 16;
        var sb = new StringBuilder();
        for (int i = 0; i < n; i++)
        {
            float ang = i * 360f / n; var d = Quaternion.Euler(0, ang, 0) * Vector3.forward;
            if (Physics.Raycast(o, d, out var h, 30, ~0, QueryTriggerInteraction.Ignore))
                sb.AppendLine($"{ang:F0}° {h.distance:F2}m {Path(h.collider.transform)} at {V(h.point)}");
            else sb.AppendLine($"{ang:F0}° none");
        }
        return sb.ToString();
    }

    public static string Mesh(string a)
    {
        var t = Find(a.Trim()); if (!t) return "not found";
        var sb = new StringBuilder();
        foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true))
        {
            var m = mf.sharedMesh;
            var mr = mf.GetComponent<MeshRenderer>();
            sb.AppendLine($"{Path(mf.transform)} active={mf.gameObject.activeSelf} mesh={(m ? m.name + " v=" + m.vertexCount + " sub=" + m.subMeshCount + " readable=" + m.isReadable + " lb=" + V(m.bounds.center) + "/" + V(m.bounds.size) + " path=" + AssetDatabase.GetAssetPath(m) : "null")} lpos={V(mf.transform.localPosition)} leul={V(mf.transform.localEulerAngles)} lsc={V(mf.transform.localScale)} mats={(mr ? string.Join(",", mr.sharedMaterials.Select(x => x ? x.name + "(" + AssetDatabase.GetAssetPath(x) + ")" : "null")) : "")}");
        }
        foreach (var sr in t.GetComponentsInChildren<SpriteRenderer>(true))
            sb.AppendLine($"SPRITE {Path(sr.transform)} sprite={(sr.sprite ? sr.sprite.name + " tex=" + AssetDatabase.GetAssetPath(sr.sprite.texture) + " ppu=" + sr.sprite.pixelsPerUnit + " rect=" + sr.sprite.rect : "null")} color={sr.color} flip={sr.flipX},{sr.flipY} lpos={V(sr.transform.localPosition)} leul={V(sr.transform.localEulerAngles)} lsc={V(sr.transform.localScale)} mat={(sr.sharedMaterial ? AssetDatabase.GetAssetPath(sr.sharedMaterial) : "")} sort={sr.sortingOrder}");
        foreach (var col in t.GetComponentsInChildren<Collider>(true))
            sb.AppendLine($"COLLIDER {Path(col.transform)} {col.GetType().Name} b={V(col.bounds.center)}/{V(col.bounds.size)}" + (col is BoxCollider bc ? $" c={V(bc.center)} s={V(bc.size)}" : ""));
        return sb.ToString();
    }

    public static string Components(string a)
    {
        var t = Find(a.Trim()); if (!t) return "not found";
        var sb = new StringBuilder();
        foreach (var c in t.GetComponents<Component>())
        {
            if (!c) { sb.AppendLine("MISSING"); continue; }
            sb.AppendLine("== " + c.GetType().FullName);
            var so = new SerializedObject(c);
            var it = so.GetIterator(); bool enter = true;
            while (it.NextVisible(enter))
            {
                enter = false;
                string v = it.propertyType == SerializedPropertyType.ObjectReference ? (it.objectReferenceValue ? it.objectReferenceValue.name + " (" + it.objectReferenceValue.GetType().Name + ")" : "null")
                    : it.propertyType == SerializedPropertyType.Float ? it.floatValue.ToString("F3")
                    : it.propertyType == SerializedPropertyType.Integer ? it.intValue.ToString()
                    : it.propertyType == SerializedPropertyType.Boolean ? it.boolValue.ToString()
                    : it.propertyType == SerializedPropertyType.Vector3 ? V(it.vector3Value)
                    : it.propertyType == SerializedPropertyType.Color ? it.colorValue.ToString()
                    : it.propertyType == SerializedPropertyType.String ? it.stringValue
                    : it.isArray ? "array[" + it.arraySize + "]" : it.propertyType.ToString();
                sb.AppendLine("  " + it.propertyPath + " = " + v);
            }
        }
        return sb.ToString();
    }

    public static string Assets(string a)
    {
        var sb = new StringBuilder();
        foreach (var g in AssetDatabase.FindAssets(a)) sb.AppendLine(AssetDatabase.GUIDToAssetPath(g));
        return sb.ToString();
    }

    public static string ClearLogs(string a)
    {
        foreach (var f in new[] { "console_log.txt", "compile_log.txt" })
        { var p = System.IO.Path.Combine(SpatialRiftDevBridge.Dir, f); if (File.Exists(p)) File.WriteAllText(p, ""); }
        var logEntries = Type.GetType("UnityEditor.LogEntries, UnityEditor");
        logEntries?.GetMethod("Clear")?.Invoke(null, null);
        return "cleared";
    }

    public static string ConsoleCounts(string a)
    {
        var logEntries = Type.GetType("UnityEditor.LogEntries, UnityEditor");
        if (logEntries == null) return "n/a";
        var m = logEntries.GetMethod("GetCountsByType");
        object[] args = { 0, 0, 0 };
        m?.Invoke(null, args);
        return $"errors={args[0]} warnings={args[1]} logs={args[2]}";
    }
}
#endif
