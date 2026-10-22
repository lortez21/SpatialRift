using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Owned, reversible visual accompaniment to voluntary portal entry. The world trace
/// survives LabRoot being hidden; the peripheral veil follows the tracked eye without
/// changing any XR transform. Call Evaluate after tracking (normally LateUpdate).
/// </summary>
public sealed class PortalReturnVisuals : IDisposable
{
    static readonly int ClockId = Shader.PropertyToID("_Clock");
    static readonly int StrengthId = Shader.PropertyToID("_Strength");
    static readonly int ProgressId = Shader.PropertyToID("_Progress");
    readonly Camera eye;
    readonly Transform portal;
    readonly Vector3 apertureLocalCenter;
    readonly Material[] materials = new Material[2];
    readonly Mesh[] meshes = new Mesh[2];
    Transform skin, veil;
    MeshRenderer skinRenderer, veilRenderer;
    Vector3 entryPosition, entryScale;
    Quaternion entryRotation;
    bool entered, disposed;

    public bool Valid { get; private set; }
    public Transform Root { get; private set; }

    public PortalReturnVisuals(Camera eye, Transform portal, Vector3 apertureLocalCenter)
    {
        this.eye = eye;
        this.portal = portal;
        this.apertureLocalCenter = apertureLocalCenter;
        Shader shader = Resources.Load<Shader>("PortalFinale/ReturnVeil");
        if (!eye || !portal || !shader || !shader.isSupported) return;

        var root = new GameObject("PortalReturn_RuntimeVisuals") { hideFlags = HideFlags.DontSave };
        // Deliberately not a descendant of the laboratory or the XR rig.
        Root = root.transform;
        if (eye.gameObject.scene.IsValid() && eye.gameObject.scene.isLoaded)
            SceneManager.MoveGameObjectToScene(root, eye.gameObject.scene);
        meshes[0] = CreateApertureMesh();
        meshes[1] = CreatePeripheralShell();
        for (int index = 0; index < materials.Length; index++)
        {
            materials[index] = new Material(shader)
            {
                name = index == 0 ? "PortalReturn_SpatialTrace" : "PortalReturn_PeripheralVeil",
                hideFlags = HideFlags.DontSave
            };
            materials[index].SetFloat("_Mode", index);
            materials[index].SetFloat("_ZTest", index == 0 ? (float)CompareFunction.LessEqual : (float)CompareFunction.Always);
            materials[index].renderQueue = index == 0 ? 3150 : 3190;
        }
        skinRenderer = CreateRenderer("ApertureEnergySkin", meshes[0], materials[0]);
        veilRenderer = CreateRenderer("PeripheralFold", meshes[1], materials[1]);
        skin = skinRenderer.transform;
        veil = veilRenderer.transform;
        Valid = true;
        Evaluate(-1, 0);
    }

    public void Evaluate(float seconds, float approach)
    {
        if (!Valid || disposed || !Root || !eye) return;
        if (float.IsNaN(seconds) || float.IsInfinity(seconds)) seconds = -1;
        if (float.IsNaN(approach) || float.IsInfinity(approach)) approach = 0;
        approach = Mathf.Clamp01(approach);
        if (seconds < 0)
        {
            entered = false;
            veilRenderer.enabled = false;
            if (!portal)
            {
                skinRenderer.enabled = false;
                return;
            }
            skin.SetPositionAndRotation(portal.TransformPoint(apertureLocalCenter), portal.rotation);
            skin.localScale = PortalScale();
            materials[0].SetFloat(ClockId, Time.unscaledTime * .65f);
            materials[0].SetFloat(StrengthId, Mathf.SmoothStep(0, 1, approach) * .22f);
            materials[0].SetFloat(ProgressId, 0);
            skinRenderer.enabled = approach > .005f;
            return;
        }

        if (!entered)
        {
            entered = true;
            entryPosition = portal ? portal.TransformPoint(apertureLocalCenter) : skin.position;
            entryRotation = portal ? portal.rotation : skin.rotation;
            entryScale = portal ? PortalScale() : skin.localScale;
        }
        if (seconds >= 3f)
        {
            skinRenderer.enabled = veilRenderer.enabled = false;
            return;
        }

        // A brief, smooth fold in the periphery, then a long soft release. The centre
        // has no geometry and remains transparent throughout the transition.
        float fold = Smooth(0, .22f, seconds) * (1 - Smooth(.48f, 1.65f, seconds));
        float progress = Smooth(0, 1.7f, seconds);
        veil.SetPositionAndRotation(eye.transform.position, eye.transform.rotation);
        // Accommodate unusually large configured near planes without editing camera state.
        float radius = Mathf.Max(.42f, eye.nearClipPlane * 1.8f);
        veil.localScale = Vector3.one * radius;
        materials[1].SetFloat(ClockId, seconds);
        materials[1].SetFloat(StrengthId, fold * .78f);
        materials[1].SetFloat(ProgressId, progress);
        veilRenderer.enabled = fold > .001f;

        // The spatial afterimage stays at the portal, so turning the head does not
        // drag the last traces around the room. No frame or source portal is edited.
        float trace = (1 - Smooth(.35f, 2.9f, seconds)) * Mathf.Lerp(.28f, .62f, Smooth(0, .24f, seconds));
        float collapse = Smooth(.60f, 2.8f, seconds);
        skin.SetPositionAndRotation(entryPosition, entryRotation);
        skin.localScale = Vector3.Scale(entryScale,
            new Vector3(Mathf.Lerp(1, .065f, collapse), Mathf.Lerp(1, .13f, collapse), 1));
        materials[0].SetFloat(ClockId, seconds + 1.8f);
        materials[0].SetFloat(StrengthId, trace);
        materials[0].SetFloat(ProgressId, collapse);
        skinRenderer.enabled = trace > .001f;
    }

    Vector3 PortalScale()
    {
        Vector3 s = portal.lossyScale;
        return new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
    }

    MeshRenderer CreateRenderer(string name, Mesh mesh, Material material)
    {
        var item = new GameObject(name) { hideFlags = HideFlags.DontSave, layer = eye.gameObject.layer };
        // The camera object's layer can be excluded from its own culling mask. Choose
        // an existing visible layer rather than changing the camera culling mask.
        if ((eye.cullingMask & (1 << item.layer)) == 0)
            for (int layer = 0; layer < 32; layer++)
                if ((eye.cullingMask & (1 << layer)) != 0) { item.layer = layer; break; }
        item.transform.SetParent(Root, false);
        item.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = item.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.allowOcclusionWhenDynamic = false;
        renderer.enabled = false;
        return renderer;
    }

    static Mesh CreateApertureMesh()
    {
        var mesh = new Mesh { name = "PortalReturn_ApertureSkin", hideFlags = HideFlags.DontSave };
        mesh.vertices = new[] { new Vector3(-1.02f, -1.88f, 0), new Vector3(1.02f, -1.88f, 0),
            new Vector3(-1.02f, 1.88f, 0), new Vector3(1.02f, 1.88f, 0) };
        mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
        mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        mesh.RecalculateBounds();
        mesh.UploadMeshData(true);
        return mesh;
    }

    static Mesh CreatePeripheralShell()
    {
        const int around = 64, outward = 14;
        var vertices = new Vector3[(around + 1) * (outward + 1)];
        var uv = new Vector2[vertices.Length];
        var indices = new int[around * outward * 6];
        for (int ring = 0; ring <= outward; ring++)
        {
            float v = (float)ring / outward;
            float polar = Mathf.Lerp(22, 108, v) * Mathf.Deg2Rad;
            for (int edge = 0; edge <= around; edge++)
            {
                float u = (float)edge / around;
                float angle = u * Mathf.PI * 2;
                int vertex = ring * (around + 1) + edge;
                vertices[vertex] = new Vector3(Mathf.Cos(angle) * Mathf.Sin(polar),
                    Mathf.Sin(angle) * Mathf.Sin(polar), Mathf.Cos(polar));
                uv[vertex] = new Vector2(u, v);
            }
        }
        int next = 0;
        for (int ring = 0; ring < outward; ring++)
            for (int edge = 0; edge < around; edge++)
            {
                int a = ring * (around + 1) + edge, b = a + around + 1;
                indices[next++] = a; indices[next++] = b; indices[next++] = a + 1;
                indices[next++] = a + 1; indices[next++] = b; indices[next++] = b + 1;
            }
        var mesh = new Mesh { name = "PortalReturn_PeripheralShell", hideFlags = HideFlags.DontSave };
        mesh.vertices = vertices;
        mesh.uv = uv;
        mesh.triangles = indices;
        mesh.RecalculateBounds();
        mesh.UploadMeshData(true);
        return mesh;
    }

    static float Smooth(float from, float to, float value) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, value));

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        // Disable synchronously even when Unity defers destruction until frame end.
        if (Root) { Root.gameObject.SetActive(false); DestroyOwned(Root.gameObject); }
        foreach (var material in materials) if (material) DestroyOwned(material);
        foreach (var mesh in meshes) if (mesh) DestroyOwned(mesh);
        Root = null;
        Valid = false;
    }

    static void DestroyOwned(UnityEngine.Object value)
    {
        if (Application.isPlaying) UnityEngine.Object.Destroy(value);
        else UnityEngine.Object.DestroyImmediate(value);
    }
}
