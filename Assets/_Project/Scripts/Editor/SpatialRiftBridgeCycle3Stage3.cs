#if UNITY_EDITOR
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Diagnostic bridge verbs for cycle 3 stages 3–6 (Editor only; not part of the product).</summary>
public static partial class SpatialRiftBridgeCommands
{
    public static GameObject C3Find(string path)
    {
        var parts = path.Trim().Split('/');
        var scene = SceneManager.GetActiveScene();
        var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == parts[0]);
        if (!root) return null;
        var t = root.transform;
        for (int i = 1; i < parts.Length && t; i++)
        {
            Transform next = null;
            foreach (Transform c in t) if (c.name == parts[i]) { next = c; break; }
            t = next;
        }
        return t ? t.gameObject : null;
    }

    /// <summary>"path|depth|fields(0/1)" — hierarchy with world poses, components and (optionally) serialized fields.</summary>
    public static string C3Dump(string a)
    {
        var p = a.Split('|');
        var go = C3Find(p[0]);
        if (!go) return "NOT FOUND " + p[0];
        int depth = p.Length > 1 && int.TryParse(p[1], out var d) ? d : 1;
        bool fields = p.Length > 2 && p[2].Trim() == "1";
        var sb = new StringBuilder();
        Dump(go.transform, 0, depth, fields, sb);
        return sb.ToString();
    }

    static void Dump(Transform t, int level, int depth, bool fields, StringBuilder sb)
    {
        string ind = new string(' ', level * 2);
        sb.Append(ind).Append(t.name).Append(t.gameObject.activeSelf ? "" : " (INACTIVE)").Append(" tag=").Append(t.tag)
          .Append($" pos={F(t.position)} eul={F(t.eulerAngles)} lpos={F(t.localPosition)} leul={F(t.localEulerAngles)} ls={F(t.localScale)}");
        sb.Append(" [").Append(string.Join(",", t.GetComponents<Component>().Where(c => c && !(c is Transform)).Select(c => c.GetType().Name + (c is Behaviour b && !b.enabled ? "(off)" : "")))).Append("]");
        foreach (var c in t.GetComponents<Collider>()) sb.Append($" col:{c.GetType().Name}{(c.enabled ? "" : "(off)")}{(c.isTrigger ? "(trig)" : "")} b={F(c.bounds.center)}/{F(c.bounds.size)}");
        var r = t.GetComponent<Renderer>(); if (r) sb.Append($" rb={F(r.bounds.center)}/{F(r.bounds.size)} mats=" + string.Join(";", r.sharedMaterials.Select(m => m ? m.name + "(" + (m.shader ? m.shader.name : "-") + ")" : "null")));
        var mf = t.GetComponent<MeshFilter>(); if (mf && mf.sharedMesh) sb.Append(" mesh=" + mf.sharedMesh.name + " lb=" + F(mf.sharedMesh.bounds.center) + "/" + F(mf.sharedMesh.bounds.size));
        sb.AppendLine();
        if (fields)
            foreach (var c in t.GetComponents<Component>())
            {
                if (!c || c is Transform || c is MeshFilter || c is MeshRenderer) continue;
                var so = new SerializedObject(c); var it = so.GetIterator(); int n = 0;
                if (!it.NextVisible(true)) continue;
                var line = new StringBuilder(ind + "    {" + c.GetType().Name + "} ");
                do
                {
                    if (it.name == "m_Script" || n++ > 60) continue;
                    line.Append(it.propertyPath).Append('=').Append(Val(it)).Append("; ");
                } while (it.NextVisible(false));
                sb.AppendLine(line.ToString());
            }
        if (level >= depth) return;
        foreach (Transform c in t) Dump(c, level + 1, depth, fields, sb);
    }

    static string Val(SerializedProperty p)
    {
        switch (p.propertyType)
        {
            case SerializedPropertyType.ObjectReference: return p.objectReferenceValue ? p.objectReferenceValue.name + "<" + p.objectReferenceValue.GetType().Name + ">" : "null";
            case SerializedPropertyType.Float: return p.floatValue.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            case SerializedPropertyType.Integer: return p.intValue.ToString();
            case SerializedPropertyType.Boolean: return p.boolValue ? "1" : "0";
            case SerializedPropertyType.Enum: return p.enumValueIndex >= 0 && p.enumValueIndex < p.enumDisplayNames.Length ? p.enumDisplayNames[p.enumValueIndex] : p.intValue.ToString();
            case SerializedPropertyType.String: return "\"" + p.stringValue + "\"";
            case SerializedPropertyType.Vector3: return F(p.vector3Value);
            case SerializedPropertyType.Color: return p.colorValue.ToString();
            case SerializedPropertyType.Bounds: return p.boundsValue.ToString();
            default:
                if (p.isArray && p.propertyType == SerializedPropertyType.Generic)
                {
                    var items = Enumerable.Range(0, Mathf.Min(p.arraySize, 12)).Select(i => { var e = p.GetArrayElementAtIndex(i); return e.propertyType == SerializedPropertyType.ObjectReference ? (e.objectReferenceValue ? e.objectReferenceValue.name : "null") : e.propertyType.ToString(); });
                    return "[" + p.arraySize + ": " + string.Join(", ", items) + "]";
                }
                return p.propertyType.ToString();
        }
    }

    static string F(Vector3 v) => string.Format(System.Globalization.CultureInfo.InvariantCulture, "({0:0.###},{1:0.###},{2:0.###})", v.x, v.y, v.z);

    /// <summary>Android player assembly audit for cycle 3 (run CompileAndroid first).</summary>
    public static string C3PlayerAudit(string a)
    {
        var path = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "Temp", "SpatialRiftAndroidScriptCheck", "Assembly-CSharp.dll"));
        if (!System.IO.File.Exists(path)) return "REFUSED: run CompileAndroid first";
        var sb = new StringBuilder(); int pass = 0, fail = 0;
        void Check(bool ok, string label) { if (ok) pass++; else fail++; sb.AppendLine((ok ? "PASS " : "FAIL ") + label); }
        using (var asm = Mono.Cecil.AssemblyDefinition.ReadAssembly(path))
        {
            var types = asm.MainModule.Types;
            foreach (var n in new[] { "RedCycleDirector", "RedWorkshop", "CapsuleMonitor", "CapsuleStabilizationModel", "CapsuleLabPresenter", "ContainmentAccess", "RedCycleSession", "RedAudio", "RedKit" })
                Check(types.Any(t => t.Name == n), "Android contains " + n);
            Check(!types.Any(t => t.Name == "Cycle3RedQADriver" || t.Name.StartsWith("Cycle3Stage3") || t.Name.StartsWith("SpatialRiftBridge")), "Android excludes the cycle-3 QA driver, setup/checks and the bridge");
            var ws = types.FirstOrDefault(t => t.Name == "RedWorkshop");
            Check(ws != null && !ws.Methods.Any(m => m.Name.Contains("QA")) && !ws.Properties.Any(pr => pr.Name.StartsWith("QA")), "RedWorkshop QA accessors are Editor-only");
            var input = types.FirstOrDefault(t => t.Name == "RedInput");
            Check(input != null && !input.Fields.Any(f => f.Name.StartsWith("Editor")), "RedInput Editor hooks (EditorTrigger / EditorRayOverride) excluded");
            var mon = types.FirstOrDefault(t => t.Name == "CapsuleMonitor");
            Check(mon != null && !mon.Methods.Any(m => m.Name.StartsWith("Editor")), "CapsuleMonitor Editor setter excluded");
            Check(!asm.MainModule.AssemblyReferences.Any(r => r.Name.StartsWith("UnityEditor")), "no UnityEditor reference");
        }
        var text = "Cycle 3 Android assembly audit — PASS " + pass + " / FAIL " + fail + "\n" + sb;
        var dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "AuditBackups", "20261006-Cycle3-Stage3to6"));
        System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "qa_cycle3_android_assembly.txt"), text);
        return text;
    }
    public static string C3Stage3Setup(string a) => Cycle3Stage3Setup.Apply(a);
    public static string C3Stage3Check(string a) => Cycle3Stage3Checks.RunEditMode();
    /// <summary>"label|shots(1/0)" — starts the synthetic cycle-3 QA in Play Mode (runs cycles 1–2 first when below 2/3).</summary>
    public static string C3QA(string a)
    {
        if (!UnityEditor.EditorApplication.isPlaying) return "not playing";
        if (Cycle3RedQADriver.Running) return "already running: " + Cycle3RedQADriver.Status;
        var p = a.Split('|');
        Cycle3RedQADriver.Launch(p[0].Trim(), p.Length < 2 || p[1].Trim() == "1");
        return "started " + p[0];
    }
    public static string C3QADiag(string a) { if (!UnityEditor.EditorApplication.isPlaying) return "not playing"; Cycle3RedQADriver.LaunchDiag(); return "diag started"; }
    public static string C3QADiagText(string a) => Cycle3RedQADriver.DiagText;
    public static string C3QAStatus(string a) => (Cycle3RedQADriver.Running ? "RUNNING " : "IDLE ") + Cycle3RedQADriver.Status + " | c12: " + SecondCycleQADriver.Status;
}
#endif
