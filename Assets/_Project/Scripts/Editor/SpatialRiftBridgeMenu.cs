#if UNITY_EDITOR
using System;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Editor-only bridge verbs for the main menu / intro task (inspection, scene ops, QA).</summary>
public static partial class SpatialRiftBridgeCommands
{
    public static string Roots(string a)
    {
        var sb = new StringBuilder();
        for (int s = 0; s < SceneManager.sceneCount; s++)
        {
            var scene = SceneManager.GetSceneAt(s);
            sb.AppendLine("SCENE " + scene.path + " loaded=" + scene.isLoaded + " dirty=" + scene.isDirty + " active=" + (scene == SceneManager.GetActiveScene()));
            if (!scene.isLoaded) continue;
            foreach (var g in scene.GetRootGameObjects())
                sb.AppendLine("  " + g.name + (g.activeSelf ? "" : " (INACTIVE)") + " [" + string.Join(",", g.GetComponents<Component>().Where(c => c).Select(c => c.GetType().Name)) + "]");
        }
        return sb.ToString();
    }

    /// <summary>"TypeName" — every object (incl. inactive) carrying a component whose type name matches.</summary>
    public static string FindType(string a)
    {
        var name = a.Trim(); var sb = new StringBuilder();
        foreach (var c in Resources.FindObjectsOfTypeAll<Component>())
        {
            if (!c || !c.gameObject.scene.IsValid() || EditorUtility.IsPersistent(c)) continue;
            var t = c.GetType(); bool match = false;
            for (var x = t; x != null; x = x.BaseType) if (x.Name == name) { match = true; break; }
            if (!match) continue;
            sb.AppendLine(c.gameObject.scene.name + ": " + Path(c.transform) + (c.gameObject.activeInHierarchy ? "" : " (inactive)") + " <" + t.Name + "> pos=" + c.transform.position.ToString("F3") + " rot=" + c.transform.eulerAngles.ToString("F1"));
        }
        return sb.Length == 0 ? "none" : sb.ToString();
    }

    public static string BuildScenes(string a)
    {
        var sb = new StringBuilder();
        foreach (var s in EditorBuildSettings.scenes) sb.AppendLine((s.enabled ? "[x] " : "[ ] ") + s.path + " " + s.guid);
        sb.AppendLine("activeBuildProfile=" + (UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile() ? AssetDatabase.GetAssetPath(UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile()) : "none"));
        return sb.ToString();
    }

    public static string OpenScene(string a)
    {
        if (EditorApplication.isPlaying) return "REFUSED: playing";
        var p = a.Split('|'); var mode = p.Length > 1 && p[1].Trim() == "additive" ? OpenSceneMode.Additive : OpenSceneMode.Single;
        if (mode == OpenSceneMode.Single && SceneManager.GetActiveScene().isDirty) return "REFUSED: active scene dirty";
        var scene = EditorSceneManager.OpenScene(p[0].Trim(), mode);
        return "opened " + scene.path + " mode=" + mode;
    }

    public static string MenuImport(string a) => MainMenuSceneBuilder.ImportAssets();
    public static string MenuBuild(string a) => MainMenuSceneBuilder.Build();
    /// <summary>"phase|seconds|camDist" — renders the VFX_IntroPortal01 wrapper in a temporary scratch scene (never saved):
    /// phase = loop|fadein|fadeout; reports particle renderer bounds.</summary>
    public static string PortalPreview(string a)
    {
        if (EditorApplication.isPlaying) return "REFUSED: playing";
        var p = a.Split('|'); string phase = p[0].Trim(); float secs = p.Length > 1 ? float.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture) : 1.5f;
        float dist = p.Length > 2 ? float.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture) : 1.2f;
        var active = SceneManager.GetActiveScene();
        var scratch = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scratch);
        var sb = new StringBuilder();
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MainMenuSceneBuilder.IntroPortalPrefabPath);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scratch);
            var vfx = go.GetComponent<IntroPortalVFX>();
            go.transform.SetPositionAndRotation(new Vector3(40, vfx.visualHeight * .5f, dist), Quaternion.identity);
            var target = phase == "fadein" ? vfx.fadeIn : phase == "fadeout" ? vfx.fadeOut : vfx.loop;
            target.SetActive(true);
            var ps = target.GetComponent<ParticleSystem>();
            ps.Simulate(secs, true, true);
            var rs = target.GetComponentsInChildren<ParticleSystemRenderer>().Where(r => r.enabled).ToArray();
            foreach (var r in rs) sb.AppendLine($"  {r.name}: bounds c={r.bounds.center:F2} s={r.bounds.size:F2}");
            var lightGo = new GameObject("l"); var l = lightGo.AddComponent<Light>(); l.type = LightType.Directional;
            var floorGo = GameObject.CreatePrimitive(PrimitiveType.Plane); floorGo.transform.position = new Vector3(40, 0, 0); floorGo.transform.localScale = Vector3.one * .5f;
            sb.AppendLine(View($"40,1.65,0|40,1.05,{dist.ToString(System.Globalization.CultureInfo.InvariantCulture)}|80|1280|720|portal_preview_{phase}"));
            sb.AppendLine(View($"42.5,1.4,{(dist - 1.2f).ToString(System.Globalization.CultureInfo.InvariantCulture)}|40,1.05,{dist.ToString(System.Globalization.CultureInfo.InvariantCulture)}|60|1280|720|portal_preview_{phase}_side"));
        }
        finally
        {
            EditorSceneManager.CloseScene(scratch, true);
            SceneManager.SetActiveScene(active);
        }
        return sb.ToString();
    }
    public static string MenuCleanup(string a) => MainMenuSceneBuilder.CleanupLegacyPortal();

    /// <summary>"label|first(1/0)|seam(1/0)|shots(1/0)" — starts the menu/intro QA in Play Mode (MainMenu_MR open).</summary>
    public static string QAMenu(string a)
    {
        if (!EditorApplication.isPlaying) return "not playing";
        if (MainMenuQADriver.Running) return "already running: " + MainMenuQADriver.Status;
        var p = a.Split('|');
        var d = MainMenuQADriver.Launch(p[0].Trim(), p.Length < 2 || p[1].Trim() == "1", p.Length > 2 && p[2].Trim() == "1");
        if (p.Length > 3) d.captureShots = p[3].Trim() == "1";
        return "started " + p[0];
    }
    /// <summary>"label|first|seam|shots": arms the QA and enters Play so it starts with the scene (before menu placement).</summary>
    public static string QAMenuPlay(string a)
    {
        if (EditorApplication.isPlaying) return "already playing";
        MainMenuQADriver.Arm(a); EditorApplication.isPlaying = true; return "armed + entering play: " + a;
    }
    public static string QAMenuStatus(string a) => (MainMenuQADriver.Running ? "RUNNING " : "IDLE ") + MainMenuQADriver.Status;
    public static string Prefs(string a) => $"music={PlayerPrefs.GetFloat(SpatialRiftAudioSettings.MusicKey, -1):F3} sfx={PlayerPrefs.GetFloat(SpatialRiftAudioSettings.SfxKey, -1):F3}";
    public static string Mixer(string a)
    {
        var m = AssetDatabase.LoadAssetAtPath<UnityEngine.Audio.AudioMixer>(MainMenuSceneBuilder.MixerPath);
        if (!m) return "no mixer";
        var sb = new StringBuilder("groups: " + string.Join(", ", m.FindMatchingGroups("").Select(g => g.name)) + "\n");
        foreach (var n in new[] { SpatialRiftAudioSettings.MusicParameter, SpatialRiftAudioSettings.SfxParameter }) sb.AppendLine(n + " exposed=" + m.GetFloat(n, out var v) + " value=" + v);
        return sb.ToString();
    }

    /// <summary>"backupPath" — saves a copy of the active scene (incl. unsaved in-memory changes) without touching the original.</summary>
    public static string SaveSceneCopy(string a)
    {
        if (EditorApplication.isPlaying) return "REFUSED: playing";
        var sc = SceneManager.GetActiveScene();
        var full = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", a.Trim()));
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full));
        // SaveScene(copy) only accepts paths inside the project; write a temp asset then move it out.
        var tmp = "Assets/__tmp_scene_copy.unity";
        bool ok = EditorSceneManager.SaveScene(sc, tmp, true);
        if (!ok) return "copy failed";
        System.IO.File.Copy(System.IO.Path.GetFullPath(tmp), full, true);
        AssetDatabase.DeleteAsset(tmp);
        return "copied " + sc.path + " dirty=" + sc.isDirty + " → " + full;
    }
    /// <summary>"path" — reopen a scene from disk, discarding unsaved in-memory changes (use after SaveSceneCopy).</summary>
    public static string ReloadDiscard(string a)
    {
        if (EditorApplication.isPlaying) return "REFUSED: playing";
        var scene = EditorSceneManager.OpenScene(a.Trim(), OpenSceneMode.Single);
        return "reloaded " + scene.path + " dirty=" + scene.isDirty;
    }
    /// <summary>"assetPath" — hierarchy, components, particle timing, materials/shaders, audio of a prefab (read-only).</summary>
    public static string PrefabInfo(string a)
    {
        var root = PrefabUtility.LoadPrefabContents(a.Trim());
        var sb = new StringBuilder();
        try
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                sb.Append(Path(t) + (t.gameObject.activeSelf ? "" : " (INACTIVE)") + " lp=" + t.localPosition.ToString("F3") + " le=" + t.localEulerAngles.ToString("F1") + " ls=" + t.localScale.ToString("F3") + " [");
                sb.Append(string.Join(",", t.GetComponents<Component>().Where(c => c).Select(c => c.GetType().Name))); sb.AppendLine("]");
                var ps = t.GetComponent<ParticleSystem>();
                if (ps) { var m = ps.main; sb.AppendLine($"    PS dur={m.duration} loop={m.loop} prewarm={m.prewarm} play={m.playOnAwake} life={m.startLifetime.constantMax:F2} size={m.startSize.constantMax:F2} max={m.maxParticles} space={m.simulationSpace} scaling={m.scalingMode} stopAction={m.stopAction}"); }
                var r = t.GetComponent<Renderer>();
                if (r) foreach (var mat in r.sharedMaterials) sb.AppendLine("    MAT " + (mat ? mat.name + " shader=" + (mat.shader ? mat.shader.name : "null") + " q=" + mat.renderQueue + " path=" + AssetDatabase.GetAssetPath(mat) : "null"));
                var pr = t.GetComponent<ParticleSystemRenderer>();
                if (pr) sb.AppendLine($"    PSR mode={pr.renderMode} align={pr.alignment} mesh={(pr.mesh ? pr.mesh.name : "-")}");
                var au = t.GetComponent<AudioSource>();
                if (au) sb.AppendLine($"    AUDIO clip={(au.clip ? au.clip.name : "null")} playOnAwake={au.playOnAwake} loop={au.loop}");
                var anim = t.GetComponent<Animator>();
                if (anim) sb.AppendLine("    ANIMATOR " + (anim.runtimeAnimatorController ? anim.runtimeAnimatorController.name : "null"));
                foreach (var mb in t.GetComponents<MonoBehaviour>()) if (mb) { var so = new SerializedObject(mb); var it = so.GetIterator(); it.NextVisible(true); var f = new StringBuilder(); while (it.NextVisible(false)) f.Append(it.name + "=" + (it.propertyType == SerializedPropertyType.ObjectReference ? (it.objectReferenceValue ? it.objectReferenceValue.name : "null") : it.propertyType == SerializedPropertyType.Float ? it.floatValue.ToString() : it.propertyType == SerializedPropertyType.Boolean ? it.boolValue.ToString() : it.propertyType.ToString()) + " "); sb.AppendLine("    MB " + mb.GetType().Name + ": " + f); }
            }
            var rs = root.GetComponentsInChildren<Renderer>(true);
            if (rs.Length > 0) { var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); sb.AppendLine("bounds " + b.center.ToString("F2") + " / " + b.size.ToString("F2")); }
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        return sb.ToString();
    }
    /// <summary>"regex|maxLines" — lines from the Editor.log matching a pattern.</summary>
    public static string LogGrep(string a)
    {
        var p = a.Split('|'); int max = p.Length > 1 ? int.Parse(p[1]) : 60;
        var path = Application.consoleLogPath;
        var rx = new System.Text.RegularExpressions.Regex(p[0]);
        var sb = new StringBuilder("log=" + path + "\n"); int n = 0, total = 0;
        using (var fs = new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite))
        using (var sr = new System.IO.StreamReader(fs))
        { string line; while ((line = sr.ReadLine()) != null) if (rx.IsMatch(line)) { total++; if (n < max) { sb.AppendLine(line.Length > 300 ? line.Substring(0, 300) : line); n++; } } }
        sb.AppendLine("total matches=" + total);
        return sb.ToString();
    }
    /// <summary>"guid" — project files under Assets/ that reference a GUID (text search).</summary>
    public static string FindRefs(string a)
    {
        var g = a.Trim(); var sb = new StringBuilder();
        foreach (var f in System.IO.Directory.EnumerateFiles(Application.dataPath, "*.*", System.IO.SearchOption.AllDirectories))
        {
            var ext = System.IO.Path.GetExtension(f).ToLowerInvariant();
            if (ext != ".unity" && ext != ".prefab" && ext != ".mat" && ext != ".asset" && ext != ".controller" && ext != ".cs") continue;
            if (System.IO.File.ReadAllText(f).Contains(g)) sb.AppendLine(f.Substring(Application.dataPath.Length - 6));
        }
        return sb.Length == 0 ? "no references" : sb.ToString();
    }
    public static string Guid(string a) => AssetDatabase.AssetPathToGUID(a.Trim());

    public static string SaveAllScenes(string a)
    {
        if (EditorApplication.isPlaying) return "REFUSED: playing";
        bool ok = EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();
        var sb = new StringBuilder("saved=" + ok + "\n");
        for (int s = 0; s < SceneManager.sceneCount; s++) { var sc = SceneManager.GetSceneAt(s); sb.AppendLine(sc.path + " dirty=" + sc.isDirty); }
        return sb.ToString();
    }
}
#endif
