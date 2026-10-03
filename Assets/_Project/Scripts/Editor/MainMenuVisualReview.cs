#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>Repeatable visual inspection of the actual purchased effect, without editing either game scene.</summary>
public static class MainMenuVisualReview
{
    public static string OutputDirectory => Path.GetFullPath("AuditBackups/20261003-Codex-VisualRebuild");

    public static string Menu(string args)
    {
        if (EditorApplication.isPlaying) return "REFUSED: editor layout preview only";
        var menu = UnityEngine.Object.FindFirstObjectByType<MainMenuController>(FindObjectsInactive.Include);
        if (!menu) return "Open MainMenu_MR first";
        bool settings = args.Contains("settings");
        bool oldMain = menu.mainPanel.gameObject.activeSelf, oldSettings = menu.settingsPanel.gameObject.activeSelf;
        var go = new GameObject("LayoutPreviewCamera") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            menu.mainPanel.gameObject.SetActive(!settings); menu.settingsPanel.gameObject.SetActive(settings);
            var cam = go.AddComponent<Camera>();
            cam.transform.SetPositionAndRotation(menu.menuAnchor.position - menu.menuAnchor.forward * menu.distance + Vector3.up * menu.belowEyes, menu.menuAnchor.rotation);
            cam.fieldOfView = 60; cam.nearClipPlane = .03f; cam.farClipPlane = 20;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = menu.editorPassthroughStandIn; cam.allowHDR = false;
            return Capture(cam, args);
        }
        finally
        {
            menu.mainPanel.gameObject.SetActive(oldMain); menu.settingsPanel.gameObject.SetActive(oldSettings);
            UnityEngine.Object.DestroyImmediate(go);
        }
    }

    public static string GameFrame(string name)
    {
        if (!EditorApplication.isPlaying) return "REFUSED: enter Play Mode first";
        Directory.CreateDirectory(OutputDirectory);
        string file = Path.Combine(OutputDirectory, name + ".png");
        ScreenCapture.CaptureScreenshot(file);
        return "Native Game view capture queued (no replacement camera, no hidden renderers): " + file;
    }

    // source(raw|wrapper)|phase(loop|fadein|fadeout)|time|scale|alignment(original|local)|name
    public static string Portal(string args)
    {
        if (EditorApplication.isPlaying) return "REFUSED: stop Play Mode first";
        var p = args.Split('|');
        float time = float.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture);
        float scale = float.Parse(p[3], System.Globalization.CultureInfo.InvariantCulture);
        string suffix = p[1] == "fadein" ? "_Fade_In" : p[1] == "fadeout" ? "_Fade_Out" : "";
        string path = p[0] == "raw"
            ? "Assets/Vefects/Dark Portal VFX URP/VFX/Dark Portal/Particles/Loop/VFX_Dark_Portal_01_Loop" + suffix + ".prefab"
            : MainMenuSceneBuilder.IntroPortalPrefabPath;
        var previous = SceneManager.GetActiveScene();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        var report = new StringBuilder();
        try
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path), scene);
            go.transform.position = new Vector3(100, p[0] == "raw" ? 0 : 1.05f, 0);
            go.transform.localScale = Vector3.one * scale;
            var wrapper = go.GetComponent<IntroPortalVFX>();
            GameObject target = go;
            if (wrapper)
            {
                target = p[1] == "fadein" ? wrapper.fadeIn : p[1] == "fadeout" ? wrapper.fadeOut : wrapper.loop;
                target.SetActive(true);
            }
            var cam = new GameObject("VisualReviewCamera").AddComponent<Camera>();
            cam.transform.SetPositionAndRotation(new Vector3(100, 1.15f, -4.5f), Quaternion.identity);
            cam.fieldOfView = 55; cam.nearClipPlane = .03f; cam.farClipPlane = 20;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.02f, .028f, .045f, 1);
            cam.allowHDR = false; cam.GetUniversalAdditionalCameraData().requiresDepthOption = CameraOverrideOption.On;
            foreach (var r in target.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                if (p[4] == "local" && r.renderMode == ParticleSystemRenderMode.Mesh) r.alignment = ParticleSystemRenderSpace.Local;
                if (r.name == "Distortion") r.gameObject.SetActive(false);
            }
            target.GetComponent<ParticleSystem>().Simulate(time, true, true, true);
            foreach (var r in target.GetComponentsInChildren<ParticleSystemRenderer>())
            {
                var ps = r.GetComponent<ParticleSystem>();
                var particles = new ParticleSystem.Particle[ps.particleCount]; ps.GetParticles(particles);
                report.AppendLine(r.name + " count=" + ps.particleCount + " alignment=" + r.alignment + " scale=" + r.transform.lossyScale);
                if (particles.Length > 0) report.AppendLine("  particle=" + particles[0].position + " size=" + particles[0].GetCurrentSize3D(ps) + " rotation=" + particles[0].rotation3D);
                if (r.mesh) report.AppendLine("  source mesh=" + r.mesh.name + " bounds=" + r.mesh.bounds);
                foreach (var mat in r.sharedMaterials)
                {
                    if (!mat) continue;
                    report.AppendLine("  material=" + AssetDatabase.GetAssetPath(mat));
                    foreach (var prop in mat.GetTexturePropertyNames())
                    {
                        var tex = mat.GetTexture(prop);
                        if (tex) report.AppendLine("    " + prop + "=" + tex.name + " " + tex.width + "x" + tex.height);
                    }
                }
                if (r.renderMode == ParticleSystemRenderMode.None) continue;
                var baked = new Mesh();
                r.BakeMesh(baked, cam, ParticleSystemBakeMeshOptions.BakeRotationAndScale);
                report.AppendLine("  baked " + baked.bounds + " origin=" + r.transform.position);
                UnityEngine.Object.DestroyImmediate(baked);
            }
            report.AppendLine(Capture(cam, p[5]));
        }
        finally { EditorSceneManager.CloseScene(scene, true); SceneManager.SetActiveScene(previous); }
        return report.ToString();
    }

    public static string MissingScripts()
    {
        var report = new StringBuilder();
        foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>())
        {
            if (!go.scene.IsValid() || EditorUtility.IsPersistent(go)) continue;
            int n = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
            if (n > 0) report.AppendLine(go.scene.path + ": " + go.name + " missing=" + n);
        }
        return report.Length == 0 ? "No missing scene MonoBehaviour components" : report.ToString();
    }

    public static string Capture(Camera cam, string name)
    {
        Directory.CreateDirectory(OutputDirectory);
        var rt = RenderTexture.GetTemporary(1600, 1000, 24, RenderTextureFormat.ARGB32);
        var previous = RenderTexture.active; var oldTarget = cam.targetTexture;
        var tex = new Texture2D(1600, 1000, TextureFormat.RGB24, false);
        try
        {
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0); tex.Apply();
            var file = Path.Combine(OutputDirectory, name + ".png"); File.WriteAllBytes(file, tex.EncodeToPNG()); return file;
        }
        finally { cam.targetTexture = oldTarget; RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt); UnityEngine.Object.DestroyImmediate(tex); }
    }
}
#endif
