#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

/// <summary>Diagnostic bridge verbs for cycle 3 stage 1 (Editor only; not part of the product).</summary>
public static partial class SpatialRiftBridgeCommands
{
    static string C3ShotDir => System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "AuditBackups", "20261005-Cycle3-Stage01", "Screenshots"));

    public static string C3Apply(string a) => Cycle3Stage1Layout.Apply();
    public static string C3Revise(string a) => Cycle3Stage1Layout.ApplyVerticalRevision();
    public static string C3Unrevise(string a) => Cycle3Stage1Layout.RevertVerticalRevision();
    public static string C3ReviseC(string a) => Cycle3Stage1Layout.ApplyRevisionC();
    public static string C3UnreviseC(string a) => Cycle3Stage1Layout.RevertRevisionC();
    public static string C3DarkRevealC(string a) => Cycle3Stage1Layout.DarkRevealC();
    /// <summary>"label|relPath1;relPath2;..." — copies project files (relative to the project root) into AuditBackups/20261006-Cycle3-Stage3to6/label/ with the same relative layout; reports SHA256.</summary>
    public static string C3BackupFiles(string a)
    {
        var p = a.Split('|');
        var proj = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, ".."));
        var dir = System.IO.Path.Combine(proj, "AuditBackups", "20261006-Cycle3-Stage3to6", p[0].Trim());
        var sb = new System.Text.StringBuilder();
        using (var sha = System.Security.Cryptography.SHA256.Create())
            foreach (var rel in p[1].Split(';'))
            {
                var r = rel.Trim(); if (r.Length == 0) continue;
                var src = System.IO.Path.Combine(proj, r);
                if (!File.Exists(src)) { sb.AppendLine("MISSING " + r); continue; }
                var dst = System.IO.Path.Combine(dir, r + ".backup");
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(dst));
                File.Copy(src, dst, true);
                var hash = System.BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(src))).Replace("-", "");
                sb.AppendLine("copied " + r + " sha256=" + hash);
            }
        return sb.ToString();
    }
    /// <summary>"label" — copies the saved main scene (+ .meta) into AuditBackups/20261005-Cycle3-Stage01/label/.</summary>
    public static string C3Backup(string a)
    {
        var proj = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, ".."));
        var src = System.IO.Path.Combine(proj, Cycle3Stage1Layout.ScenePath);
        var dir = System.IO.Path.Combine(proj, "AuditBackups", "20261005-Cycle3-Stage01", a.Trim());
        Directory.CreateDirectory(dir);
        var dst = System.IO.Path.Combine(dir, System.IO.Path.GetFileName(src) + ".backup");
        File.Copy(src, dst, true); File.Copy(src + ".meta", dst.Replace(".unity.backup", ".unity.meta.backup"), true);
        return "copied " + new FileInfo(dst).Length + " bytes → " + dst;
    }
    public static string C3Restore(string a) => Cycle3Stage1Layout.Restore();
    public static string C3Verify(string a)
    {
        var r = Cycle3Stage1Layout.Verify();
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(C3ShotDir));
        File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(C3ShotDir), "qa_stage1_layout" + (string.IsNullOrWhiteSpace(a) ? "" : "_" + a.Trim()) + ".txt"), r);
        return r;
    }

    /// <summary>"name|px,py,pz|tx,ty,tz|fov|cutY" perspective render; renderers whose bounds start above cutY
    /// (ceilings, ceiling lights) are hidden only for this frame when cutY &gt; 0.</summary>
    public static string C3Shot(string a)
    {
        var p = a.Split('|');
        string name = p[0].Trim(); var pos = P(p[1]); var target = P(p[2]); float fov = F(p[3]); float cut = p.Length > 4 ? F(p[4]) : 0;
        string flags = p.Length > 5 ? p[5] : "";
        // flags: "clean" = hide the EditorOnly guides root for this frame; "open" = carriage shifted by the travel for this frame
        GameObject guides = null; Transform car = null; Vector3 carPos = default;
        if (flags.Contains("clean")) { guides = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == Cycle3Stage1Layout.GuidesName && g.activeSelf); if (guides) guides.SetActive(false); }
        if (flags.Contains("open"))
        {
            car = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).FirstOrDefault(t => t.name.StartsWith(Cycle3Stage1Layout.CarriageCPrefix));
            if (car) { carPos = car.localPosition; car.localPosition = carPos + new Vector3(0, 0, Cycle3Stage1Layout.CTravel); }
        }
        try { return C3RenderShot(name, cut, pos, target, fov) + (flags.Length > 0 ? " [" + flags + (car ? "" : flags.Contains("open") ? " — carriage NOT found" : "") + "]" : ""); }
        finally { if (guides) guides.SetActive(true); if (car) car.localPosition = carPos; }
    }

    static string C3RenderShot(string name, float cut, Vector3 pos, Vector3 target, float fov)
    {
        return C3Render(name, cut, cam =>
        {
            if (fov < 0) { cam.orthographic = true; cam.orthographicSize = -fov; } else cam.fieldOfView = fov; // negative fov = orthographic half-height
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(target - pos, Vector3.up));
        }, 1600, 900);
    }

    /// <summary>"name|x0,z0,x1,z1|ppm|cutY" orthographic top view with ceilings cut away.</summary>
    public static string C3Top(string a)
    {
        var p = a.Split('|'); var r = p[1].Split(',');
        float x0 = F(r[0]), z0 = F(r[1]), x1 = F(r[2]), z1 = F(r[3]), ppm = F(p[2]), cut = F(p[3]);
        return C3Render(p[0].Trim(), cut, cam =>
        {
            cam.orthographic = true; cam.orthographicSize = (z1 - z0) * .5f;
            cam.transform.SetPositionAndRotation(new Vector3((x0 + x1) * .5f, 20f, (z0 + z1) * .5f), Quaternion.Euler(90, 0, 0));
        }, Mathf.RoundToInt((x1 - x0) * ppm), Mathf.RoundToInt((z1 - z0) * ppm));
    }

    static string C3Render(string name, float cut, System.Action<Camera> setup, int w, int h)
    {
        Directory.CreateDirectory(C3ShotDir);
        var hidden = new List<Renderer>();
        if (cut > 0)
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (r.enabled && r.bounds.min.y > cut) { r.enabled = false; hidden.Add(r); }
        var go = new GameObject("EditorOnly_C3Camera") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            var cam = go.AddComponent<Camera>();
            cam.nearClipPlane = .02f; cam.farClipPlane = 80; cam.aspect = (float)w / h;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.02f, .02f, .03f);
            setup(cam);
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var prev = RenderTexture.active;
            try
            {
                cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
                var path = System.IO.Path.Combine(C3ShotDir, name + ".png"); File.WriteAllBytes(path, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
                return "saved " + path + (hidden.Count > 0 ? " (hid " + hidden.Count + " renderers above y=" + cut + " for this frame)" : "");
            }
            finally { cam.targetTexture = null; RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); }
        }
        finally { foreach (var r in hidden) if (r) r.enabled = true; Object.DestroyImmediate(go); }
    }
}
#endif
