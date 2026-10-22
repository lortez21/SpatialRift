#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>Editor-only bridge verbs for cycle 2 assembly and QA.</summary>
public static partial class SpatialRiftBridgeCommands
{
    public static string BuildPuzzle2(string a) => Puzzle2SceneBuilder.Build();

    /// <summary>"label|blueFirst(1/0)|shots(1/0)" — starts the synthetic cycle-2 QA in Play Mode.</summary>
    public static string QA2(string a)
    {
        if (!EditorApplication.isPlaying) return "not playing";
        if (SecondCycleQADriver.Running) return "already running: " + SecondCycleQADriver.Status;
        var p = a.Split('|');
        var d = SecondCycleQADriver.Launch(p[0].Trim(), p.Length < 2 || p[1].Trim() == "1");
        if (p.Length > 2) d.captureShots = p[2].Trim() == "1";
        return "started " + p[0];
    }
    /// <summary>Compiles player scripts for Android (IL2CPP defines) into Temp — scripts only, no build/APK.</summary>
    public static string CompileAndroid(string a)
    {
        var dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "Temp", "SpatialRiftAndroidScriptCheck"));
        var settings = new UnityEditor.Build.Player.ScriptCompilationSettings { target = BuildTarget.Android, group = BuildTargetGroup.Android, options = UnityEditor.Build.Player.ScriptCompilationOptions.None };
        var result = UnityEditor.Build.Player.PlayerBuildInterface.CompilePlayerScripts(settings, dir);
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("assemblies=" + (result.assemblies == null ? 0 : result.assemblies.Count));
        if (result.assemblies != null) foreach (var x in result.assemblies) if (x.StartsWith("Assembly-CSharp")) sb.AppendLine("  " + x);
        return sb.ToString();
    }
    public static string QA2Status(string a) => (SecondCycleQADriver.Running ? "RUNNING " : "IDLE ") + SecondCycleQADriver.Status + " | blue: " + FirstCycleQADriver.Status;
}
#endif
