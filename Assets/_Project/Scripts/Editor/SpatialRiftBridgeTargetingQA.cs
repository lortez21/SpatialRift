#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class SpatialRiftBridgeCommands
{
    // FindFirstObjectByType deliberately excludes DontSave objects. The observer is a Play-only helper,
    // so inspect the live scene instances explicitly and prefer the one with the longest observation.
    static C3TargetingAuditObserver FindTargetingObserver() => Resources.FindObjectsOfTypeAll<C3TargetingAuditObserver>()
        .Where(o => o && o.gameObject.scene.IsValid() && o.gameObject.scene.isLoaded)
        .OrderByDescending(o => o.AuditedCount).FirstOrDefault();

    /// <summary>Read-only ownership/raycast audit of the currently constructed workshop.</summary>
    public static string C3TargetingCheck(string args)
    {
        if (!Application.isPlaying) return "REFUSED: Play Mode required";
        var workshop = Object.FindFirstObjectByType<RedWorkshop>(FindObjectsInactive.Include);
        return workshop && workshop.Spawned ? workshop.QATargetingAudit() : "workshop not spawned";
    }

    /// <summary>Start before C3QA. Observes its naturally earned phases; never changes progress or selections.</summary>
    public static string C3TargetingWatch(string args)
    {
        if (!Application.isPlaying) return "REFUSED: Play Mode required";
        var existing = FindTargetingObserver();
        if (existing) return "already observing: " + existing.Summary;
        var observer = new GameObject("EditorOnly_TargetOwnershipAudit") { hideFlags = HideFlags.DontSave }
            .AddComponent<C3TargetingAuditObserver>();
        return "Target ownership/raycast observer started. " + observer.Summary;
    }

    public static string C3TargetingReport(string args)
    {
        var observer = FindTargetingObserver();
        return observer ? observer.Report() : "targeting observer not running";
    }
}

/// <summary>Independent of manual-select QA: every stable observed phase uses physics hits and the real XRI map.</summary>
public sealed class C3TargetingAuditObserver : MonoBehaviour
{
    readonly HashSet<string> audited = new HashSet<string>();
    readonly StringBuilder records = new StringBuilder();
    string pending = "";
    float pendingSince;
    int failedSnapshots;
    public int AuditedCount => audited.Count;
    public string Summary => "TARGET OBSERVER: " + audited.Count + " stable phases / " + failedSnapshots + " failing phases";

    void LateUpdate()
    {
        var workshop = Object.FindFirstObjectByType<RedWorkshop>(FindObjectsInactive.Include);
        if (!workshop || !workshop.Spawned || !workshop.Visible) return;
        var signature = workshop.QATargetingSignature;
        if (signature != pending) { pending = signature; pendingSince = Time.unscaledTime; return; }
        if (Time.unscaledTime - pendingSince < .20f || audited.Contains(signature)
            || workshop.AnythingHeld || workshop.AllItems.Any(item => item.Moving)) return;
        audited.Add(signature);
        var result = workshop.QATargetingAudit();
        if (result.Split('\n').Any(line => line.StartsWith("FAIL "))) failedSnapshots++;
        records.AppendLine("--- " + workshop.QAGuideTitle + " ---");
        records.AppendLine(result);
    }

    public string Report()
    {
        var path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AuditBackups",
            "20261010-Cycle3-VisualRevisionF", "targeting_audit.txt"));
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, Summary + "\n" + records);
        return Summary + "\n" + path + "\n" + records;
    }
}
#endif
