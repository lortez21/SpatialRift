using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Cycle 3 asset references (assigned by the Editor setup) plus small procedural shape helpers used by the
/// red Reality workshop and the laboratory presenters. Lives on Cycle3_CapsuleLogic (outside LabRoot).
/// No static mutable state except cached generated meshes.
/// </summary>
[DisallowMultipleComponent]
public sealed class RedKit : MonoBehaviour
{
    [Header("Opaque")]
    public Material metal;          // light machined steel
    public Material darkMetal;      // dark anodised steel
    public Material redPaint;       // red enamel for part bodies
    public Material rubber;         // grips / cables
    public Material charred;        // burnt cartridge
    [Header("Emissive / transparent")]
    public Material energy;         // line renderer energy (red, additive)
    public Material whiteEnergy;    // line renderer energy (white)
    public Material glass;          // transparent glass
    public Material crystal;        // red crystal (shell / core)
    public Material outline;        // transparent soft highlight (snap ghost)
    public Material particle;       // red sparks
    public Material smoke;          // soft alpha-blended smoke puff
    public Material panelGlass;     // dark readable text backplate
    public TMP_FontAsset font;

    public static readonly Color Red = new Color(.92f, .008f, .035f);
    public static readonly Color RedSoft = new Color(.8f, .075f, .12f);
    public static readonly Color White = new Color(.92f, .95f, 1f);
    public static readonly Color Ok = new Color(.25f, .95f, .55f);
    public static readonly Color Warn = new Color(1f, .62f, .12f);
    public static readonly Color Cold = new Color(.55f, .85f, 1f);
}

public static class RedShapes
{
    static readonly Dictionary<string, Mesh> cache = new Dictionary<string, Mesh>();

    public static Transform Node(string name, Transform parent, Vector3 localPos, Quaternion? localRot = null)
    {
        var t = new GameObject(name).transform; t.SetParent(parent, false);
        t.localPosition = localPos; t.localRotation = localRot ?? Quaternion.identity; return t;
    }

    public static MeshRenderer Prim(PrimitiveType type, string name, Transform parent, Material m, Vector3 localPos, Vector3 scale, Quaternion? rot = null, bool keepCollider = false)
    {
        var go = GameObject.CreatePrimitive(type); go.name = name;
        if (!keepCollider) Object.Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos; go.transform.localRotation = rot ?? Quaternion.identity; go.transform.localScale = scale;
        var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; return r;
    }
    public static MeshRenderer Box(string name, Transform parent, Material m, Vector3 p, Vector3 s, Quaternion? r = null) => Prim(PrimitiveType.Cube, name, parent, m, p, s, r);
    /// <summary>Cylinder along local Y with diameter d and full height h.</summary>
    public static MeshRenderer Cyl(string name, Transform parent, Material m, Vector3 p, float d, float h, Quaternion? r = null) => Prim(PrimitiveType.Cylinder, name, parent, m, p, new Vector3(d, h * .5f, d), r);
    public static MeshRenderer Ball(string name, Transform parent, Material m, Vector3 p, Vector3 s) => Prim(PrimitiveType.Sphere, name, parent, m, p, s);

    public static MeshRenderer Mesh(string name, Transform parent, Mesh mesh, Material m, Vector3 p, Quaternion? r = null, Vector3? s = null)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        go.transform.localPosition = p; go.transform.localRotation = r ?? Quaternion.identity; go.transform.localScale = s ?? Vector3.one;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = m; mr.shadowCastingMode = ShadowCastingMode.Off; return mr;
    }

    /// <summary>Torus in the local XZ plane (axis = local Y).</summary>
    public static Mesh Torus(float major, float minor, int segU = 40, int segV = 10)
    {
        string key = "torus" + major + "_" + minor + "_" + segU + "_" + segV;
        if (cache.TryGetValue(key, out var m) && m) return m;
        m = new Mesh { name = key };
        var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
        for (int i = 0; i <= segU; i++)
        {
            float a = i / (float)segU * Mathf.PI * 2; var c = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            for (int j = 0; j <= segV; j++)
            {
                float b = j / (float)segV * Mathf.PI * 2; var nn = c * Mathf.Cos(b) + Vector3.up * Mathf.Sin(b);
                v.Add(c * major + nn * minor); n.Add(nn);
            }
        }
        for (int i = 0; i < segU; i++)
            for (int j = 0; j < segV; j++)
            {
                int a = i * (segV + 1) + j, b = (i + 1) * (segV + 1) + j;
                t.Add(a); t.Add(a + 1); t.Add(b); t.Add(b); t.Add(a + 1); t.Add(b + 1);
            }
        m.SetVertices(v); m.SetNormals(n); m.SetTriangles(t, 0); m.RecalculateBounds();
        cache[key] = m; return m;
    }

    /// <summary>Faceted crystal (elongated octahedron family), centred, height h along Y.</summary>
    public static Mesh Crystal(float radius, float height, int sides = 6, float jitter = .12f)
    {
        string key = "crystal" + radius + "_" + height + "_" + sides;
        if (cache.TryGetValue(key, out var m) && m) return m;
        m = new Mesh { name = key };
        var v = new List<Vector3>(); var t = new List<int>();
        var top = new Vector3(0, height * .5f, 0); var bottom = new Vector3(0, -height * .5f, 0);
        var ring = new Vector3[sides];
        for (int i = 0; i < sides; i++)
        {
            float a = i / (float)sides * Mathf.PI * 2, r = radius * (1 + ((i * 37 % 7) / 7f - .5f) * jitter);
            ring[i] = new Vector3(Mathf.Cos(a) * r, ((i % 2) - .5f) * height * .08f, Mathf.Sin(a) * r);
        }
        for (int i = 0; i < sides; i++)
        {
            var a = ring[i]; var b = ring[(i + 1) % sides];
            int k = v.Count; v.Add(top); v.Add(b); v.Add(a); t.Add(k); t.Add(k + 1); t.Add(k + 2);
            k = v.Count; v.Add(bottom); v.Add(a); v.Add(b); t.Add(k); t.Add(k + 1); t.Add(k + 2);
        }
        m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
        cache[key] = m; return m;
    }

    public static LineRenderer Line(string name, Transform parent, Material m, float width, Color color, params Vector3[] pts)
    {
        var l = PhaseVisuals.Line(name, parent, m, width, pts);
        l.startColor = l.endColor = color; return l;
    }

    public static TextMeshPro Text(string name, Transform parent, TMP_FontAsset font, string text, float size, Vector2 box, Vector3 localPos, Color color)
    {
        var t = PhaseVisuals.Text(name, parent, font, text, size, box);
        t.transform.localPosition = localPos; t.color = color; return t;
    }

    public static void Tint(Renderer r, MaterialPropertyBlock block, Color baseColor, Color emission)
    {
        if (!r) return;
        r.GetPropertyBlock(block); block.SetColor("_BaseColor", baseColor); block.SetColor("_EmissionColor", emission); r.SetPropertyBlock(block); block.Clear();
    }
    public static void Emit(Renderer r, MaterialPropertyBlock block, Color emission)
    {
        if (!r) return;
        r.GetPropertyBlock(block); block.SetColor("_EmissionColor", emission); r.SetPropertyBlock(block); block.Clear();
    }

    public static BoxCollider BoxCol(GameObject go, Vector3 center, Vector3 size, bool trigger = false)
    {
        var c = go.AddComponent<BoxCollider>(); c.center = center; c.size = size; c.isTrigger = trigger; return c;
    }
}

/// <summary>Stroke symbols drawn with line renderers (readable without colour: shape carries the meaning).</summary>
public static class RedGlyphs
{
    public enum Glyph { Lightning, Snowflake, Dial, Triangle, Circle, Diamond, One, Two, Three, Cross, Check, Lock }

    public static LineRenderer[] Draw(Glyph g, Transform parent, Material m, float size, float width, Color color)
    {
        var root = RedShapes.Node("Glyph " + g, parent, Vector3.zero);
        var list = new List<LineRenderer>();
        void L(params Vector2[] p)
        {
            var pts = new Vector3[p.Length]; for (int i = 0; i < p.Length; i++) pts[i] = new Vector3(p[i].x * size, p[i].y * size, 0);
            list.Add(RedShapes.Line("stroke", root, m, width, color, pts));
        }
        void Circle(float r, int seg = 28, float cx = 0, float cy = 0)
        {
            var p = new Vector2[seg + 1]; for (int i = 0; i <= seg; i++) { float a = i / (float)seg * Mathf.PI * 2; p[i] = new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r); }
            L(p);
        }
        switch (g)
        {
            case Glyph.Lightning: L(new Vector2(.12f, .5f), new Vector2(-.18f, .02f), new Vector2(.08f, .02f), new Vector2(-.12f, -.5f)); break;
            case Glyph.Snowflake:
                for (int i = 0; i < 3; i++) { float a = i * Mathf.PI / 3; var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * .48f; L(-d, d); }
                for (int i = 0; i < 6; i++) { float a = i * Mathf.PI / 3; var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); var b = d * .3f; var s = new Vector2(-d.y, d.x) * .12f; L(b + s + d * .1f, b, b - s + d * .1f); }
                break;
            case Glyph.Dial: Circle(.45f); L(Vector2.zero, new Vector2(.25f, .25f)); for (int i = 0; i < 5; i++) { float a = Mathf.PI * (1.15f - i * .325f); var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); L(d * .34f, d * .45f); } break;
            case Glyph.Triangle: L(new Vector2(0, .48f), new Vector2(.44f, -.32f), new Vector2(-.44f, -.32f), new Vector2(0, .48f)); break;
            case Glyph.Circle: Circle(.4f); break;
            case Glyph.Diamond: L(new Vector2(0, .5f), new Vector2(.34f, 0), new Vector2(0, -.5f), new Vector2(-.34f, 0), new Vector2(0, .5f)); break;
            case Glyph.One: L(new Vector2(0, .45f), new Vector2(0, -.45f)); break;
            case Glyph.Two: L(new Vector2(-.12f, .45f), new Vector2(-.12f, -.45f)); L(new Vector2(.12f, .45f), new Vector2(.12f, -.45f)); break;
            case Glyph.Three: L(new Vector2(-.22f, .45f), new Vector2(-.22f, -.45f)); L(new Vector2(0, .45f), new Vector2(0, -.45f)); L(new Vector2(.22f, .45f), new Vector2(.22f, -.45f)); break;
            case Glyph.Cross: L(new Vector2(-.4f, .4f), new Vector2(.4f, -.4f)); L(new Vector2(-.4f, -.4f), new Vector2(.4f, .4f)); break;
            case Glyph.Check: L(new Vector2(-.42f, 0), new Vector2(-.12f, -.32f), new Vector2(.45f, .38f)); break;
            case Glyph.Lock: L(new Vector2(-.3f, .05f), new Vector2(.3f, .05f), new Vector2(.3f, -.45f), new Vector2(-.3f, -.45f), new Vector2(-.3f, .05f)); L(new Vector2(-.18f, .05f), new Vector2(-.18f, .3f), new Vector2(0, .44f), new Vector2(.18f, .3f), new Vector2(.18f, .05f)); break;
        }
        return list.ToArray();
    }

    public static void Color(LineRenderer[] lines, Color c) { if (lines != null) foreach (var l in lines) if (l) l.startColor = l.endColor = c; }
}
