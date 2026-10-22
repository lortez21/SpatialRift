#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>Isolated Play Mode visual fixtures. Never save these as gameplay or use them as progression QA.</summary>
public static partial class SpatialRiftBridgeCommands
{
    const int FReviewLayer = 30;
    static string FReviewDir => System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath,
        "..", "AuditBackups", "20261010-Cycle3-VisualRevisionF"));

    public static string C3FPreview(string args)
    {
        if (!Application.isPlaying) return "REFUSED: Play Mode required; stop afterwards to clear fixture";
        if (Resources.FindObjectsOfTypeAll<Transform>()
            .Any(t => t.gameObject.scene.IsValid() && t.name == "EditorOnly_F_ReviewStage"))
            return "REFUSED: fixture already exists; stop/restart";
        var workshop = Object.FindFirstObjectByType<RedWorkshop>(FindObjectsInactive.Include);
        var director = Object.FindFirstObjectByType<RedCycleDirector>(FindObjectsInactive.Include);
        if (!workshop || !workshop.kit) return "REFUSED: workshop/kit missing";
        if (director) director.enabled = false;
        // Fixture changes exist in Play Mode only. Keep the user's XR camera and saved scene intact.
        foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) light.enabled = false;
        var stage = new GameObject("EditorOnly_F_ReviewStage") { hideFlags = HideFlags.DontSave };
        var eye = new GameObject("Fixture placement eye") { hideFlags = HideFlags.DontSave };
        eye.transform.SetParent(stage.transform, false);
        eye.transform.position = new Vector3(0, 1.62f, -1.25f);
        workshop.gameObject.SetActive(true);
        workshop.Spawn(RedWorkshopPlacement.Fallback(eye.transform, Vector3.forward));
        workshop.SetVisible(true);
        workshop.EditorSetGuidanceEye(eye.transform);
        foreach (var light in workshop.Root.GetComponentsInChildren<Light>(true)) light.enabled = true;
        foreach (var t in workshop.Root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = FReviewLayer;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(.24f, .27f, .31f);
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit"))
            { name = "Editor-only neutral review floor", hideFlags = HideFlags.DontSave };
        material.SetColor("_BaseColor", new Color(.16f, .18f, .20f));
        material.SetFloat("_Smoothness", .12f);
        stage.AddComponent<C3FReviewCleanup>().ownedMaterial = material;
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "Neutral review floor (NOT passthrough)";
        floor.transform.SetParent(stage.transform, false);
        floor.transform.position = new Vector3(0, -.042f, 0);
        floor.transform.localScale = new Vector3(12, .08f, 12);
        floor.layer = FReviewLayer;
        Object.Destroy(floor.GetComponent<Collider>());
        floor.GetComponent<Renderer>().sharedMaterial = material;
        return "VISUAL FIXTURE ONLY. Runtime workshop on a neutral Editor floor, not headset passthrough. " +
            "No progress claimed. Stop Play Mode afterwards. " + C3FInspect("");
    }

    public static string C3FShot(string args)
    {
        if (!Application.isPlaying) return "REFUSED: preview requires Play Mode";
        var p = args.Split('|');
        var label = p[0].Trim();
        if (label.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0) return "REFUSED: invalid label";
        var view = p.Length > 1 ? p[1].Trim() : "front";
        var pos = new Vector3(0, 1.62f, -2.35f);
        var target = new Vector3(-.23f, 1.03f, .14f);
        float fov = 51;
        if (view == "quarter") { pos = new Vector3(1.65f, 1.75f, -1.9f); target = new Vector3(-.12f, 1.03f, .14f); fov = 52; }
        if (view == "close") { pos = new Vector3(.85f, 1.52f, -.85f); target = new Vector3(.12f, 1.02f, .13f); fov = 57; }
        if (view == "player") { pos = new Vector3(0, 1.62f, -1.25f); target = new Vector3(0, 1.12f, .18f); fov = 73; }
        var go = new GameObject("EditorOnly_F_ReviewCamera") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        cam.nearClipPlane = .02f; cam.farClipPlane = 40; cam.fieldOfView = fov;
        cam.aspect = 16f / 9; cam.cullingMask = 1 << FReviewLayer;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.105f, .13f, .16f);
        cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(target - pos));
        const int width = 1920, height = 1080;
        // Preserve project colour-space conversion on readback; a default descriptor is linear here.
        var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
        var previous = RenderTexture.active;
        var workshop = Object.FindFirstObjectByType<RedWorkshop>(FindObjectsInactive.Include);
        var previousEye = workshop ? workshop.EditorGuidanceEye : null;
        Texture2D texture = null;
        try
        {
            if (workshop) workshop.EditorSetGuidanceEye(go.transform);
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0); texture.Apply();
            var output = System.IO.Path.Combine(FReviewDir, "Outputs", label + ".png");
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(output));
            File.WriteAllBytes(output, texture.EncodeToPNG());
            return "VISUAL FIXTURE saved " + output;
        }
        finally
        {
            if (workshop) workshop.EditorSetGuidanceEye(previousEye);
            cam.targetTexture = null; RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            if (texture) Object.DestroyImmediate(texture);
            Object.DestroyImmediate(go);
        }
    }

    public static string C3FInspect(string args)
    {
        var workshop = Object.FindFirstObjectByType<RedWorkshop>(FindObjectsInactive.Include);
        if (!workshop || !workshop.Root) return "workshop not spawned";
        var report = new StringBuilder();
        report.AppendLine("visible=" + workshop.Visible + " items=" + workshop.AllItems.Count());
        report.AppendLine("renderPipeline=" + GraphicsSettings.currentRenderPipeline.name + " fog=" + RenderSettings.fog +
            " ambient=" + RenderSettings.ambientMode + " ambientIntensity=" + RenderSettings.ambientIntensity);
        int vertices = 0, triangles = 0;
        var renderers = workshop.Root.GetComponentsInChildren<MeshRenderer>();
        foreach (var r in renderers)
        {
            if (!r.enabled) continue;
            var filter = r.GetComponent<MeshFilter>();
            if (!filter || !filter.sharedMesh) continue;
            vertices += filter.sharedMesh.vertexCount; triangles += filter.sharedMesh.triangles.Length / 3;
        }
        report.AppendLine("activeMeshRenderers=" + renderers.Count(r => r.enabled) + " triangles=" + triangles + " vertices=" + vertices);
        foreach (var item in workshop.AllItems)
            report.AppendLine(item.name + " local=" + item.transform.localPosition.ToString("F3") + " held=" + item.Held);
        report.AppendLine("guide=" + workshop.QAGuideTitle);
        foreach (var text in workshop.Root.GetComponentsInChildren<TMPro.TextMeshPro>())
        {
            text.ForceMeshUpdate();
            if (text.isTextOverflowing || text.isTextTruncated) report.AppendLine("TEXT OVERFLOW: " + text.name + " " + text.text);
        }
        return report.ToString();
    }
}

public sealed class C3FReviewCleanup : MonoBehaviour
{
    public Material ownedMaterial;
    void OnDestroy() { if (ownedMaterial) Object.Destroy(ownedMaterial); }
}
#endif
