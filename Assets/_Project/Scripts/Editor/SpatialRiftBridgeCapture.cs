#if UNITY_EDITOR
using System.Globalization;
using System.IO;
using UnityEngine;

/// <summary>Editor-only camera captures for layout inspection and QA screenshots (written outside Assets).</summary>
public static partial class SpatialRiftBridgeCommands
{
    public static string ShotDir => System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "AuditBackups", "20261003-Puzzle2-Purple", "Screenshots"));

    static float F(string s) => float.Parse(s.Trim(), CultureInfo.InvariantCulture);

    /// <summary>"x0,z0,x1,z1|camY|pixelsPerMeter|name" orthographic top-down render.</summary>
    public static string TopView(string a)
    {
        var p = a.Split('|');
        var r = p[0].Split(',');
        float x0 = F(r[0]), z0 = F(r[1]), x1 = F(r[2]), z1 = F(r[3]);
        float y = F(p[1]); float ppm = F(p[2]); string name = p[3].Trim();
        var go = new GameObject("EditorOnly_TopViewCamera") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = (z1 - z0) * .5f;
            cam.aspect = (x1 - x0) / (z1 - z0);
            cam.transform.SetPositionAndRotation(new Vector3((x0 + x1) * .5f, y, (z0 + z1) * .5f), Quaternion.Euler(90, 0, 0));
            cam.nearClipPlane = .01f; cam.farClipPlane = y + 1;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            int w = Mathf.RoundToInt((x1 - x0) * ppm), h = Mathf.RoundToInt((z1 - z0) * ppm);
            return Render(cam, w, h, name);
        }
        finally { Object.DestroyImmediate(go); }
    }

    /// <summary>"px,py,pz|tx,ty,tz|fov|w|h|name" perspective render from an arbitrary viewpoint.</summary>
    public static string View(string a)
    {
        var p = a.Split('|');
        var pos = P(p[0]); var target = P(p[1]);
        var go = new GameObject("EditorOnly_ViewCamera") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = F(p[2]);
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(target - pos, Vector3.up));
            cam.nearClipPlane = .02f; cam.farClipPlane = 60;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.02f, .02f, .03f);
            return Render(cam, int.Parse(p[3]), int.Parse(p[4]), p[5].Trim());
        }
        finally { Object.DestroyImmediate(go); }
    }

    public static string Render(Camera cam, int w, int h, string name)
    {
        Directory.CreateDirectory(ShotDir);
        var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
        var prev = RenderTexture.active;
        try
        {
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            var path = System.IO.Path.Combine(ShotDir, name + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            return "saved " + path;
        }
        finally { cam.targetTexture = null; RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); }
    }
}
#endif
