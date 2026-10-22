#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Cycle 3 — stage 1, revision B (user clarification 2026-10-05: the capsule is VERTICAL).
///  • moves the horizontal capsule prototype and window v1 into the inactive archive (nothing deleted);
///  • builds a vertical oval capsule block-out: fixed technical base + fixed industrial frame with rails,
///    locks, cables, cold-smoke valves and a parking bay; a separate inner capsule carriage that will later
///    slide horizontally (+Z = to the LEFT as seen from the window); a fixed shard stand at chest height;
///  • rebuilds the observation window with a splayed reinforced reveal (same wall module, same operator-side
///    opening) so the whole capsule is visible from the operator position and the window does not read as a slit.
/// Layout only: no state machine, no smoke, no animation, no gameplay shard.
/// </summary>
public static partial class Cycle3Stage1Layout
{
    public const string VerticalName = "CapsuleInstallation_Vertical_Blockout";
    const string HorizontalName = "CapsuleInstallation_Blockout";
    const string WindowV1Prefix = "ObservationWindow_Large";
    const string WindowV2Name = "ObservationWindow_Splayed (v2, replaces v1)";
    const string RevisionManifestPath = "Assets/_Project/Cycle3/Layout/Stage1b_RevisionManifest.json";
    const string MeshDir = "Assets/_Project/Cycle3/Meshes";

    // ---- vertical installation (world metres) ----
    public static readonly Vector3 VCenterFloor = new Vector3(2.90f, 0f, 7.78f);
    public const float ShellHeight = 1.85f, ShellWidth = .90f, ShellDepth = .75f, ShellBottom = .52f, ShellExponent = 3f;
    public const float ShardHeight = 1.38f, VSlideTravel = 1.10f;        // slide +Z (north) = left as seen from the window
    const float BaseTop = .47f, PostX = .50f, PostZ = .63f, HeaderY = 2.52f, BayEndZ = 1.78f;
    static readonly Vector3 VReleasePostLocal = new Vector3(-.30f, 0f, -1.00f); // south (right for the player facing the installation)
    static float ShellCenterY => ShellBottom + ShellHeight * .5f;

    // ---- window v2 (splayed reveal) ----
    const float WinXControl = .158f, WinXGlass = .42f, WinXLab = 1.058f, FacePanel = .05f;
    public const float NearZ0 = 6.90f, NearZ1 = 8.66f, NearY0 = 1.18f, NearY1 = 2.70f;   // operator side (unchanged width)
    public const float FarZ0 = 6.82f, FarZ1 = 8.74f, FarY0 = .95f, FarY1 = 2.88f;       // containment side (opens out)
    const float CounterTop = 1.14f;

    [Serializable] class RevEntry { public string name, fromPath, toGroup; public int sibling; }
    [Serializable] class RevManifest { public string created; public List<RevEntry> entries = new List<RevEntry>(); }

    // =====================================================================================
    public static string ApplyVerticalRevision()
    {
        log = new StringBuilder();
        if (EditorApplication.isPlaying) return "REFUSED: playing";
        var scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath) return "REFUSED: open " + ScenePath;
        var lab = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "LabRoot");
        var root = lab ? lab.transform.Find(LayoutRootName) : null;
        var archive = lab ? lab.transform.Find(ArchiveName) : null;
        if (!root || !archive) return "REFUSED: stage-1 layout not applied";
        var controlRoot = root.Find("ControlRoom_Cycle3");
        var containmentRoot = root.Find("ContainmentRoom_Cycle3");
        if (containmentRoot.Find(VerticalName)) return "ALREADY APPLIED (vertical installation exists)";
        var horizontal = containmentRoot.Find(HorizontalName);
        var windowV1 = controlRoot.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith(WindowV1Prefix));
        if (!horizontal || !windowV1) return "REFUSED: horizontal prototype or window v1 not found";

        // ---- archive (inactive parent, not deleted) -------------------------------------------
        var rev = new RevManifest { created = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") };
        void ToArchive(Transform t, string group)
        {
            var g = archive.Find(group);
            if (!g) { g = new GameObject(group).transform; g.SetParent(archive, false); }
            rev.entries.Add(new RevEntry { name = t.name, fromPath = PathOf(t.parent), toGroup = group, sibling = t.GetSiblingIndex() });
            t.SetParent(g, true);
        }
        ToArchive(horizontal, "From_Stage1_HorizontalCapsulePrototype");
        ToArchive(windowV1, "From_Stage1_WindowV1");
        var guidesGo = scene.GetRootGameObjects().FirstOrDefault(x => x.name == GuidesName);
        if (guidesGo)
        {
            var old = guidesGo.transform.Find("Archived_HorizontalGuides (inactive)");
            if (!old) { old = new GameObject("Archived_HorizontalGuides (inactive)").transform; old.SetParent(guidesGo.transform, false); }
            foreach (var n in new[] { "Guide_FrontWorkZone (>=1 m)", "Guide_SlideClearance (+Z, travel + 0.8 m)", "Guide_InnerCapsule_Extended (ghost)", "Guide_ReleaseButtonStandSpot" })
            { var t = guidesGo.transform.Find(n); if (t) t.SetParent(old, true); }
            old.gameObject.SetActive(false);
        }
        L("archived: horizontal capsule prototype, window v1 (inactive); old capsule guides parked (inactive)");

        // ---- build ------------------------------------------------------------------------------
        var m = Materials(); AddRevisionMaterials(m);
        var meshes = ShellMeshes();
        var w = BuildWindowV2(controlRoot, m);
        w.SetSiblingIndex(0);
        var inst = BuildVertical(containmentRoot, m, meshes);
        inst.SetSiblingIndex(0);
        var approach = containmentRoot.Find("ContainmentApproachPoint (floor)");
        if (approach) approach.rotation = Quaternion.LookRotation(Flat(VCenterFloor - ContainmentDoorPoint), Vector3.up);
        if (guidesGo) BuildVerticalGuides(guidesGo.transform, m, meshes);

        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        var full = Path.GetFullPath(Path.Combine(Application.dataPath, "..", RevisionManifestPath));
        Directory.CreateDirectory(Path.GetDirectoryName(full));
        File.WriteAllText(full, JsonUtility.ToJson(rev, true));
        AssetDatabase.ImportAsset(RevisionManifestPath);
        L("scene saved=" + saved + "; revision manifest " + RevisionManifestPath);
        return log.ToString();
    }

    /// <summary>Undo revision B only: removes the vertical block-out / window v2 / new guides and returns the
    /// horizontal prototype and window v1 from the archive to their original parents.</summary>
    public static string RevertVerticalRevision()
    {
        log = new StringBuilder();
        if (EditorApplication.isPlaying) return "REFUSED: playing";
        var scene = SceneManager.GetActiveScene();
        var lab = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "LabRoot");
        var root = lab ? lab.transform.Find(LayoutRootName) : null;
        var archive = lab ? lab.transform.Find(ArchiveName) : null;
        if (!root || !archive) return "REFUSED: layout missing";
        var full = Path.GetFullPath(Path.Combine(Application.dataPath, "..", RevisionManifestPath));
        if (!File.Exists(full)) return "REFUSED: revision manifest missing";
        var rev = JsonUtility.FromJson<RevManifest>(File.ReadAllText(full));
        var v = root.Find("ContainmentRoom_Cycle3/" + VerticalName); if (v) UnityEngine.Object.DestroyImmediate(v.gameObject);
        var w2 = root.Find("ControlRoom_Cycle3/" + WindowV2Name); if (w2) UnityEngine.Object.DestroyImmediate(w2.gameObject);
        foreach (var e in Enumerable.Reverse(rev.entries))
        {
            var t = archive.Find(e.toGroup + "/" + e.name);
            var parent = GameObject.Find("/" + e.fromPath);
            if (!t || !parent) { L("  cannot resolve " + e.name); continue; }
            t.SetParent(parent.transform, true); t.SetSiblingIndex(Mathf.Min(e.sibling, parent.transform.childCount - 1));
            var g = archive.Find(e.toGroup); if (g && g.childCount == 0) UnityEngine.Object.DestroyImmediate(g.gameObject);
        }
        var guidesGo = scene.GetRootGameObjects().FirstOrDefault(x => x.name == GuidesName);
        if (guidesGo)
        {
            foreach (var t in guidesGo.transform.Cast<Transform>().Where(t => t.name.StartsWith("GuideV_")).ToList()) UnityEngine.Object.DestroyImmediate(t.gameObject);
            var old = guidesGo.transform.Find("Archived_HorizontalGuides (inactive)");
            if (old) { foreach (var t in old.Cast<Transform>().ToList()) t.SetParent(guidesGo.transform, true); UnityEngine.Object.DestroyImmediate(old.gameObject); }
        }
        EditorSceneManager.MarkSceneDirty(scene);
        L("revision B reverted; saved=" + EditorSceneManager.SaveScene(scene));
        return log.ToString();
    }

    // =====================================================================================
    static void AddRevisionMaterials(Dictionary<string, Material> d)
    {
        d["carriage"] = Lit("M_C3_Blockout_Carriage", new Color(.82f, .50f, .20f), .35f, .45f);
        d["cable"] = Lit("M_C3_Blockout_Cable", new Color(.07f, .07f, .08f), 0f, .45f);
        d["cold"] = Lit("M_C3_Blockout_ColdValve", new Color(.55f, .80f, .92f), .4f, .6f);
        d["capsuleGlass"] = TransparentLit("M_C3_Capsule_Glass", new Color(.60f, .80f, .88f, .26f), .92f);
        var shard = Lit("M_C3_Blockout_ShardMarker", new Color(.85f, .07f, .05f), 0f, .7f);
        shard.EnableKeyword("_EMISSION"); shard.SetColor("_EmissionColor", new Color(1.4f, .10f, .06f));
        shard.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; EditorUtility.SetDirty(shard);
        d["shard"] = shard;
        d["ghost"] = Guide("M_C3_Guide_SlideGhost", new Color(1f, .78f, .12f, .22f));
        d["arrow"] = Guide("M_C3_Guide_Arrow", new Color(1f, .45f, .05f, .85f));
    }

    static Material TransparentLit(string name, Color c, float smooth)
    {
        var path = MaterialDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool create = !m;
        if (create) m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0); m.SetOverrideTag("RenderType", "Transparent");
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = (int)RenderQueue.Transparent;
        m.SetColor("_BaseColor", c); m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", smooth);
        if (create) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
        return m;
    }

    // =====================================================================================
    // Procedural meshes: superellipse-of-revolution shell with an elliptical cross-section,
    // split into a glass mid-section and two opaque caps, plus thin steel bands at the seams.
    class ShellSet { public Mesh glass, capTop, capBottom, bandTop, bandBottom, whole; }
    const float SeamU = .62f;

    static ShellSet ShellMeshes()
    {
        EnsureFolder(MeshDir);
        float phiSeam = Mathf.Asin(Mathf.Pow(SeamU, ShellExponent * .5f));
        float a = ShellDepth * .5f, b = ShellWidth * .5f, h = ShellHeight * .5f;
        var s = new ShellSet
        {
            glass = MeshAsset("C3_CapsuleShell_GlassSection", mm => Lathe(mm, -phiSeam, phiSeam, 24, a, b, h, 1f)),
            capTop = MeshAsset("C3_CapsuleShell_CapTop", mm => Lathe(mm, phiSeam, Mathf.PI * .5f, 14, a, b, h, 1f)),
            capBottom = MeshAsset("C3_CapsuleShell_CapBottom", mm => Lathe(mm, -Mathf.PI * .5f, -phiSeam, 14, a, b, h, 1f)),
            bandTop = MeshAsset("C3_CapsuleShell_BandTop", mm => Lathe(mm, phiSeam - .045f, phiSeam + .045f, 3, a, b, h, 1.035f)),
            bandBottom = MeshAsset("C3_CapsuleShell_BandBottom", mm => Lathe(mm, -phiSeam - .045f, -phiSeam + .045f, 3, a, b, h, 1.035f)),
            whole = MeshAsset("C3_CapsuleShell_Whole", mm => Lathe(mm, -Mathf.PI * .5f, Mathf.PI * .5f, 48, a, b, h, 1f)),
        };
        return s;
    }

    static Mesh MeshAsset(string name, Action<Mesh> build)
    {
        var path = MeshDir + "/" + name + ".asset";
        var m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (m) { m.Clear(); build(m); EditorUtility.SetDirty(m); return m; }
        m = new Mesh { name = name }; build(m); AssetDatabase.CreateAsset(m, path); return m;
    }

    /// <summary>Superellipse profile |u|^p + r^p = 1 swept around Y with semi-axes a (x), b (z), half height h.</summary>
    static void Lathe(Mesh mesh, float phi0, float phi1, int rows, float a, float b, float h, float scale)
    {
        const int seg = 56; float p = ShellExponent;
        var v = new List<Vector3>(); var n = new List<Vector3>(); var tri = new List<int>();
        for (int i = 0; i <= rows; i++)
        {
            float phi = Mathf.Lerp(phi0, phi1, i / (float)rows);
            float sn = Mathf.Sin(phi), cs = Mathf.Cos(phi);
            float u = Mathf.Sign(sn) * Mathf.Pow(Mathf.Abs(sn), 2f / p);
            float r = Mathf.Pow(Mathf.Abs(cs), 2f / p);
            for (int j = 0; j <= seg; j++)
            {
                float th = j / (float)seg * Mathf.PI * 2f;
                float x = a * r * Mathf.Cos(th) * scale, z = b * r * Mathf.Sin(th) * scale, y = h * u;
                v.Add(new Vector3(x, y, z));
                // analytic normal of F = (rho)^p + |y/h|^p, rho = sqrt((x/a)^2+(z/b)^2)
                float rho = Mathf.Max(r, 1e-4f);
                float dr = Mathf.Pow(rho, p - 1f), dy = Mathf.Pow(Mathf.Abs(u), p - 1f) * Mathf.Sign(u);
                var nn = new Vector3(dr * Mathf.Cos(th) / a, dy / h, dr * Mathf.Sin(th) / b);
                if (r < 1e-3f) nn = new Vector3(0, Mathf.Sign(u), 0);
                n.Add(nn.normalized);
            }
        }
        for (int i = 0; i < rows; i++)
            for (int j = 0; j < seg; j++)
            {
                int A = i * (seg + 1) + j, B = (i + 1) * (seg + 1) + j, C = B + 1, D = A + 1;
                tri.Add(A); tri.Add(B); tri.Add(C); tri.Add(A); tri.Add(C); tri.Add(D);
            }
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetTriangles(tri, 0); mesh.RecalculateBounds();
    }

    static float ShellRadiusAt(float worldY)
    {
        float u = Mathf.Clamp((worldY - ShellCenterY) / (ShellHeight * .5f), -1f, 1f);
        return Mathf.Pow(1f - Mathf.Pow(Mathf.Abs(u), ShellExponent), 1f / ShellExponent);
    }

    static Transform MeshObject(string name, Transform parent, Mesh mesh, Material mat, Vector3 localPos)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = localPos;
        go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return go.transform;
    }

    static Transform BoxRot(string name, Transform parent, Material mat, Vector3 center, Vector3 size, Vector3 euler)
    {
        var t = BoxLocal(name, parent, mat, center, size); t.localRotation = Quaternion.Euler(euler); return t;
    }

    static Transform Rod(string name, Transform parent, Material mat, Vector3 a, Vector3 b, float d)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder); go.name = name;
        UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = (a + b) * .5f;
        go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
        go.transform.localScale = new Vector3(d, (b - a).magnitude * .5f, d);
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go.transform;
    }

    // =====================================================================================
    static Transform BuildVertical(Transform parent, Dictionary<string, Material> m, ShellSet sh)
    {
        var inst = Child(VerticalName, parent); inst.position = VCenterFloor; inst.rotation = Quaternion.identity;
        // ---------------- FIXED: technical base + industrial frame + parking bay ----------------
        var fx = Child("Fixed_BaseAndFrame (static)", inst);
        var bse = Child("TechnicalBase", fx);
        BoxLocal("Base_Foot", bse, m["dark"], new Vector3(0, .04f, 0), new Vector3(1.16f, .08f, 1.46f));
        BoxLocal("Base_Body", bse, m["grey"], new Vector3(0, .24f, 0), new Vector3(1.06f, .32f, 1.36f));
        BoxLocal("Base_TopPlate", bse, m["accentDark"], new Vector3(0, .43f, 0), new Vector3(1.10f, .08f, 1.40f));
        BoxLocal("Base_FrontBand (hazard)", bse, m["carriage"], new Vector3(-.535f, .30f, 0), new Vector3(.02f, .06f, 1.30f));
        BoxLocal("Base_ServiceHatch_Front", bse, m["dark"], new Vector3(-.535f, .17f, 0), new Vector3(.02f, .14f, .50f));
        // parking bay (the carriage parks here after the side slide) — rails continue over it
        var bay = Child("ParkingBay_SlideSide (+Z)", fx);
        BoxLocal("Bay_Plinth", bay, m["dark"], new Vector3(0, .235f, 1.25f), new Vector3(.62f, .47f, 1.14f));
        foreach (float x in new[] { -PostX, PostX })
        {
            BoxLocal("Bay_EndPost_" + (x < 0 ? "Front" : "Back"), bay, m["accentDark"], new Vector3(x, HeaderY * .5f, BayEndZ), new Vector3(.10f, HeaderY, .10f));
            BoxLocal("Bay_EndPost_Foot_" + (x < 0 ? "Front" : "Back"), bay, m["dark"], new Vector3(x, .02f, BayEndZ), new Vector3(.24f, .04f, .24f));
        }
        BoxLocal("Bay_EndStop (buffer)", bay, m["carriage"], new Vector3(0, .53f, BayEndZ - .06f), new Vector3(.50f, .08f, .06f));
        // frame: four corner posts on the base, header ring + header extension over the bay
        var fr = Child("IndustrialFrame", fx);
        foreach (float x in new[] { -PostX, PostX })
            foreach (float z in new[] { -PostZ, PostZ })
                BoxLocal($"Post_{(x < 0 ? "Front" : "Back")}_{(z < 0 ? "South" : "North")}", fr, m["accentDark"], new Vector3(x, (BaseTop + HeaderY) * .5f, z), new Vector3(.10f, HeaderY - BaseTop, .10f));
        float hy = HeaderY + .06f, zA = -PostZ - .05f, zB = BayEndZ + .05f;
        BoxLocal("Header_Front (over window side)", fr, m["grey"], new Vector3(-PostX, hy, (zA + zB) * .5f), new Vector3(.12f, .12f, zB - zA));
        BoxLocal("Header_Back", fr, m["grey"], new Vector3(PostX, hy, (zA + zB) * .5f), new Vector3(.12f, .12f, zB - zA));
        foreach (var (n, z) in new[] { ("South", -PostZ), ("North", PostZ), ("BayEnd", BayEndZ) })
            BoxLocal("Header_Cross_" + n, fr, m["grey"], new Vector3(0, hy, z), new Vector3(2 * PostX + .12f, .12f, .10f));
        BoxLocal("Frame_TopCover", fr, m["dark"], new Vector3(0, hy + .075f, 0), new Vector3(2 * PostX + .12f, .03f, 2 * PostZ + .12f));
        // rails: two bottom rails (the shard stand stands between them) + one top rail, all running into the bay
        var rails = Child("SlideRails (+Z, travel " + VSlideTravel.ToString("F2") + " m)", fx);
        float rz0 = -.55f, rz1 = BayEndZ - .08f;
        foreach (float x in new[] { -.22f, .22f })
            BoxLocal("Rail_Bottom_" + (x < 0 ? "Front" : "Back"), rails, m["accentDark"], new Vector3(x, BaseTop + .015f, (rz0 + rz1) * .5f), new Vector3(.05f, .03f, rz1 - rz0));
        BoxLocal("Rail_Top", rails, m["accentDark"], new Vector3(0, HeaderY - .025f, (rz0 + rz1) * .5f), new Vector3(.10f, .05f, rz1 - rz0));
        BoxLocal("SlideDrive_Motor (bay end)", rails, m["grey"], new Vector3(0, HeaderY - .03f, BayEndZ - .16f), new Vector3(.22f, .14f, .20f));
        BoxLocal("SlideDrive_Belt", rails, m["cable"], new Vector3(.08f, HeaderY - .02f, (rz0 + rz1) * .5f), new Vector3(.02f, .03f, rz1 - rz0));
        // locks: column on the south side (opposite to the slide) with three sequential locks
        var locks = Child("Locks (3, open sequentially before the slide)", fx);
        BoxLocal("LockColumn_South", locks, m["accentDark"], new Vector3(0, (BaseTop + HeaderY) * .5f, -PostZ), new Vector3(.34f, HeaderY - BaseTop, .06f));
        float[] lockY = { .95f, 1.45f, 1.95f };
        for (int i = 0; i < 3; i++)
        {
            float y = lockY[i], rz = ShellRadiusAt(y) * ShellWidth * .5f;
            BoxLocal($"Lock_{i + 1}_Body", locks, m["grey"], new Vector3(0, y, -PostZ + .07f), new Vector3(.24f, .15f, .09f));
            BoxLocal($"Lock_{i + 1}_Bolt (engaged)", locks, m["accent"], new Vector3(0, y, (-PostZ + .115f - rz - .035f) * .5f), new Vector3(.07f, .06f, Mathf.Abs(-PostZ + .115f + rz + .035f) + .01f));
            BoxLocal($"Lock_{i + 1}_StatusLamp", locks, m["accent"], new Vector3(-.13f, y + .05f, -PostZ + .07f), new Vector3(.02f, .03f, .03f));
        }
        // cables and conduits
        var cab = Child("Cables", fx);
        foreach (float z in new[] { -.30f, 0f, .30f })
            Rod("Conduit_ToCeiling_" + z.ToString("F1"), cab, m["cable"], new Vector3(PostX - .05f, hy + .06f, z), new Vector3(PostX - .05f, 3.06f, z), .06f);
        foreach (float z in new[] { -.52f, -.44f, .44f })
            Rod("Cable_Back_" + z.ToString("F2"), cab, m["cable"], new Vector3(PostX + .07f, BaseTop + .05f, z), new Vector3(PostX + .07f, HeaderY, z), .045f);
        Rod("Cable_Loop_Front", cab, m["cable"], new Vector3(-PostX - .07f, .55f, -PostZ + .05f), new Vector3(-PostX - .07f, HeaderY, -PostZ + .05f), .04f);
        BoxLocal("Cable_FloorRun_ToDesk", cab, m["cable"], new Vector3(.75f, .015f, -.25f), new Vector3(.44f, .03f, .16f));
        // technical nodes and cold-smoke valves (sideways and downward)
        var tech = Child("TechnicalNodes", fx);
        BoxLocal("CoolantUnit_Back", tech, m["grey"], new Vector3(.62f, .34f, -.10f), new Vector3(.16f, .52f, .62f));
        Rod("CoolantUnit_Gauge", tech, m["light"], new Vector3(.70f, .45f, .05f), new Vector3(.715f, .45f, .05f), .10f);
        BoxLocal("PressureNode_Header", tech, m["grey"], new Vector3(PostX - .02f, hy + .13f, -.48f), new Vector3(.18f, .14f, .22f));
        BoxLocal("StatusBeacon_Header_Front", tech, m["accent"], new Vector3(-PostX - .07f, hy, -.45f), new Vector3(.03f, .06f, .10f));
        var valves = Child("ColdSmokeValves (future smoke: sideways + down)", fx);
        Rod("ValveManifold_Front", valves, m["accentDark"], new Vector3(-.575f, .38f, -.62f), new Vector3(-.575f, .38f, .62f), .05f);
        foreach (float z in new[] { -.48f, -.16f, .16f, .48f })
            Rod("Valve_Front_" + z.ToString("F2"), valves, m["cold"], new Vector3(-.575f, .38f, z), new Vector3(-.66f, .30f, z), .045f);
        foreach (float x in new[] { -.30f, .30f })
        {
            Rod("Valve_SideSouth_" + x.ToString("F1"), valves, m["cold"], new Vector3(x, .38f, -.70f), new Vector3(x, .30f, -.79f), .045f);
            Rod("Valve_Header_Down_" + x.ToString("F1"), valves, m["cold"], new Vector3(x, HeaderY - .02f, -.48f), new Vector3(x, HeaderY - .13f, -.44f), .04f);
        }
        // fixed shard stand (stays in place when the carriage slides away)
        var stand = Child("ShardStand (fixed, between the bottom rails)", fx);
        Rod("Stand_Column", stand, m["accentDark"], new Vector3(0, BaseTop, 0), new Vector3(0, ShardHeight - .17f, 0), .05f);
        Rod("Stand_Cradle", stand, m["grey"], new Vector3(0, ShardHeight - .17f, 0), new Vector3(0, ShardHeight - .145f, 0), .13f);
        for (int i = 0; i < 3; i++)
        {
            float ang = i * 120f * Mathf.Deg2Rad; var o = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * .05f;
            Rod("Stand_Prong_" + (i + 1), stand, m["grey"], new Vector3(0, ShardHeight - .15f, 0) + o, new Vector3(0, ShardHeight - .06f, 0) + o * .55f, .012f);
        }
        var anchor = Child("ShardAnchor (chest height " + ShardHeight.ToString("F2") + " m)", inst); anchor.localPosition = new Vector3(0, ShardHeight, 0);
        var shard = GameObject.CreatePrimitive(PrimitiveType.Sphere); shard.name = "RedShard_Placeholder (marker only, not gameplay)";
        UnityEngine.Object.DestroyImmediate(shard.GetComponent<Collider>());
        shard.transform.SetParent(anchor, false); shard.transform.localScale = new Vector3(.085f, .22f, .085f);
        shard.GetComponent<MeshRenderer>().sharedMaterial = m["shard"];

        // ---------------- MOVING: inner vertical capsule carriage (separate object) ----------------
        var car = Child("Moving_InnerCapsule_Carriage (slides +Z " + VSlideTravel.ToString("F2") + " m = LEFT from the window)", inst);
        car.localPosition = Vector3.zero;
        var c = new Vector3(0, ShellCenterY, 0);
        MeshObject("Shell_GlassSection", car, sh.glass, m["capsuleGlass"], c);
        MeshObject("Shell_Cap_Top", car, sh.capTop, m["carriage"], c);
        MeshObject("Shell_Cap_Bottom", car, sh.capBottom, m["carriage"], c);
        MeshObject("Shell_Band_Top", car, sh.bandTop, m["accentDark"], c);
        MeshObject("Shell_Band_Bottom", car, sh.bandBottom, m["accentDark"], c);
        var shoeB = GameObject.CreatePrimitive(PrimitiveType.Cylinder); shoeB.name = "Carriage_BottomShoe (on the bottom rails)";
        UnityEngine.Object.DestroyImmediate(shoeB.GetComponent<Collider>());
        shoeB.transform.SetParent(car, false); shoeB.transform.localPosition = new Vector3(0, BaseTop + .045f, 0); shoeB.transform.localScale = new Vector3(.62f, .012f, .76f);
        shoeB.GetComponent<MeshRenderer>().sharedMaterial = m["carriage"];
        BoxLocal("Carriage_BottomShoe_Slot (stand passes when sliding)", car, m["cable"], new Vector3(0, BaseTop + .058f, -.19f), new Vector3(.07f, .004f, .38f));
        BoxLocal("Carriage_TopHanger (on the top rail)", car, m["carriage"], new Vector3(0, (ShellBottom + ShellHeight + HeaderY - .05f) * .5f, 0), new Vector3(.16f, HeaderY - .05f - (ShellBottom + ShellHeight) + .06f, .30f));
        BoxLocal("Carriage_TopTrolley", car, m["grey"], new Vector3(0, HeaderY - .065f, 0), new Vector3(.14f, .04f, .40f));
        for (int i = 0; i < 3; i++)
        {
            float y = lockY[i], rz = ShellRadiusAt(y) * ShellWidth * .5f;
            BoxLocal($"Carriage_LockLug_{i + 1} (south)", car, m["carriage"], new Vector3(0, y, -rz - .015f), new Vector3(.10f, .10f, .04f));
        }
        // side guide shoes on the north side lead the slide
        BoxLocal("Carriage_LeadingEdgeMark (+Z)", car, m["arrow"], new Vector3(0, ShellCenterY, ShellWidth * .5f + .005f), new Vector3(.05f, .5f, .01f));

        // ---------------- release post (manual button), south side toward the approach ----------------
        var post = Child("ReleasePost (manual button, south / right side)", inst);
        post.localPosition = VReleasePostLocal; post.localRotation = Quaternion.Euler(0, -35f, 0);
        BoxLocal("Post_Column", post, m["dark"], new Vector3(0, .50f, 0), new Vector3(.14f, 1.0f, .14f));
        BoxLocal("Post_Foot", post, m["dark"], new Vector3(0, .02f, 0), new Vector3(.26f, .04f, .26f));
        BoxRot("Post_Panel (tilted to the player)", post, m["grey"], new Vector3(-.02f, 1.03f, 0), new Vector3(.20f, .04f, .26f), new Vector3(0, 0, 20f));
        var btn = GameObject.CreatePrimitive(PrimitiveType.Cylinder); btn.name = "ReleaseButton (placeholder)";
        UnityEngine.Object.DestroyImmediate(btn.GetComponent<Collider>());
        btn.transform.SetParent(post, false); btn.transform.localPosition = new Vector3(-.035f, 1.065f, 0);
        btn.transform.localRotation = Quaternion.Euler(0, 0, 20f); btn.transform.localScale = new Vector3(.08f, .015f, .08f);
        btn.GetComponent<MeshRenderer>().sharedMaterial = m["accent"];
        BoxLocal("Post_CableGuard", post, m["cable"], new Vector3(.20f, .015f, 0), new Vector3(.30f, .03f, .10f));

        // ---------------- colliders (blockout volumes; no physics bodies) ----------------
        void Box(GameObject g, Vector3 center, Vector3 size) { var b = g.AddComponent<BoxCollider>(); b.center = center; b.size = size; }
        Box(fx.gameObject, new Vector3(0, BaseTop * .5f, 0), new Vector3(1.16f, BaseTop, 1.46f));                            // base
        Box(fx.gameObject, new Vector3(0, (BaseTop + HeaderY + .2f) * .5f, 0), new Vector3(2 * PostX + .14f, HeaderY + .2f - BaseTop, 2 * PostZ + .14f)); // frame volume
        Box(fx.gameObject, new Vector3(0, (HeaderY + .2f) * .5f, (PostZ + BayEndZ + .07f) * .5f + .035f), new Vector3(2 * PostX + .14f, HeaderY + .2f, BayEndZ + .07f - PostZ)); // parking bay volume
        Box(car.gameObject, new Vector3(0, ShellCenterY, 0), new Vector3(ShellDepth, ShellHeight, ShellWidth));
        Box(post.gameObject, new Vector3(0, .55f, 0), new Vector3(.24f, 1.1f, .24f));
        L($"vertical capsule: centre {VCenterFloor}, shell {ShellHeight:F2} H × {ShellWidth:F2} W × {ShellDepth:F2} D (superellipse p={ShellExponent}), bottom {ShellBottom:F2}, shard {ShardHeight:F2} m, slide +Z {VSlideTravel:F2} m");
        return inst;
    }

    // =====================================================================================
    static Transform BuildWindowV2(Transform parent, Dictionary<string, Material> m)
    {
        var w = Child(WindowV2Name, parent);
        float zm0 = ModuleZMin, zm1 = ModuleZMax, top = WallHeight;
        // control-room face panel (opening = near rectangle) and containment face panel (opening = far rectangle)
        float xa = WinXControl, xb = WinXControl + FacePanel;
        BoxWorld("Face_Control_Lower", w, m["wall"], new Vector3(xa, 0, zm0), new Vector3(xb, NearY0, zm1), true);
        BoxWorld("Face_Control_Upper", w, m["wallTop"], new Vector3(xa, NearY1, zm0), new Vector3(xb, top, zm1), true);
        BoxWorld("Face_Control_South", w, m["wall"], new Vector3(xa, NearY0, zm0), new Vector3(xb, NearY1, NearZ0), true);
        BoxWorld("Face_Control_North", w, m["wall"], new Vector3(xa, NearY0, NearZ1), new Vector3(xb, NearY1, zm1), true);
        float xc = WinXLab - FacePanel, xd = WinXLab;
        BoxWorld("Face_Containment_Lower", w, m["wall"], new Vector3(xc, 0, zm0), new Vector3(xd, FarY0, zm1), true);
        BoxWorld("Face_Containment_Upper", w, m["wallTop"], new Vector3(xc, FarY1, zm0), new Vector3(xd, top, zm1), true);
        BoxWorld("Face_Containment_South", w, m["wall"], new Vector3(xc, FarY0, zm0), new Vector3(xd, FarY1, FarZ0), true);
        BoxWorld("Face_Containment_North", w, m["wall"], new Vector3(xc, FarY0, FarZ1), new Vector3(xd, FarY1, zm1), true);
        // straight steel lining from the control face to the glass, then a splayed steel reveal to the containment face
        BoxWorld("Lining_Sill", w, m["frame"], new Vector3(xa, NearY0 - .04f, NearZ0 - .05f), new Vector3(WinXGlass, NearY0, NearZ1 + .05f), false);
        BoxWorld("Lining_Head", w, m["frame"], new Vector3(xa, NearY1, NearZ0 - .05f), new Vector3(WinXGlass, NearY1 + .04f, NearZ1 + .05f), false);
        BoxWorld("Lining_Jamb_South", w, m["frame"], new Vector3(xa, NearY0, NearZ0 - .05f), new Vector3(WinXGlass, NearY1, NearZ0), false);
        BoxWorld("Lining_Jamb_North", w, m["frame"], new Vector3(xa, NearY0, NearZ1), new Vector3(WinXGlass, NearY1, NearZ1 + .05f), false);
        var rev = new GameObject("Reveal_Splayed (opens toward the containment room)");
        rev.transform.SetParent(w, false);
        rev.AddComponent<MeshFilter>().sharedMesh = MeshAsset("C3_Window_SplayedReveal", RevealMesh);
        rev.AddComponent<MeshRenderer>().sharedMaterial = m["frame"];
        // glazing: two panes near the operator + one solid blocker (rays / hands cannot pass)
        var glassMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/LAB/Materials/M_Glass.mat");
        BoxWorld("Glass_Pane_Inner", w, glassMat, new Vector3(.300f, NearY0, NearZ0), new Vector3(.315f, NearY1, NearZ1), false);
        BoxWorld("Glass_Pane_Outer", w, glassMat, new Vector3(.400f, NearY0, NearZ0), new Vector3(.415f, NearY1, NearZ1), false);
        var blocker = new GameObject("GlassBlocker (solid collider, blocks rays)"); blocker.transform.SetParent(w, false);
        var bc = blocker.AddComponent<BoxCollider>();
        bc.center = new Vector3((.27f + .43f) * .5f, (NearY0 + NearY1) * .5f, (NearZ0 + NearZ1) * .5f);
        bc.size = new Vector3(.16f, NearY1 - NearY0, NearZ1 - NearZ0);
        // control-side reinforced frame: thick lips, a low nosing over the counter, bolts, corner gussets
        float lx0 = xa - .035f, lx1 = xa, P = .12f;
        BoxWorld("Lip_Control_Top", w, m["frame"], new Vector3(lx0, NearY1, NearZ0 - P), new Vector3(lx1, NearY1 + P, NearZ1 + P), false);
        BoxWorld("Lip_Control_South", w, m["frame"], new Vector3(lx0, CounterTop, NearZ0 - P), new Vector3(lx1, NearY1, NearZ0), false);
        BoxWorld("Lip_Control_North", w, m["frame"], new Vector3(lx0, CounterTop, NearZ1), new Vector3(lx1, NearY1, NearZ1 + P), false);
        BoxWorld("Lip_Control_Nosing (over the counter)", w, m["frame"], new Vector3(lx0, CounterTop, NearZ0), new Vector3(lx1, NearY0, NearZ1), false);
        for (int i = 0; i < 7; i++)
        {
            float z = Mathf.Lerp(NearZ0 + .05f, NearZ1 - .05f, i / 6f);
            BoxWorld("Bolt_Top_" + i, w, m["accentDark"], new Vector3(lx0 - .012f, NearY1 + .04f, z - .02f), new Vector3(lx0, NearY1 + .08f, z + .02f), false);
        }
        for (int i = 0; i < 5; i++)
        {
            float y = Mathf.Lerp(NearY0 + .12f, NearY1 - .12f, i / 4f);
            BoxWorld("Bolt_South_" + i, w, m["accentDark"], new Vector3(lx0 - .012f, y - .02f, NearZ0 - .08f), new Vector3(lx0, y + .02f, NearZ0 - .04f), false);
            BoxWorld("Bolt_North_" + i, w, m["accentDark"], new Vector3(lx0 - .012f, y - .02f, NearZ1 + .04f), new Vector3(lx0, y + .02f, NearZ1 + .08f), false);
        }
        foreach (var (n, y, z, rot) in new[] { ("TopSouth", NearY1 + P, NearZ0 - P, 45f), ("TopNorth", NearY1 + P, NearZ1 + P, -45f) })
        {
            var g = BoxWorld("Gusset_" + n, w, m["frame"], new Vector3(lx0 - .01f, y - .09f, z - .09f), new Vector3(lx1, y + .09f, z + .09f), false);
            g.rotation = Quaternion.Euler(rot, 0, 0); g.localScale = new Vector3(.045f, .26f, .07f);
        }
        // containment-side frame around the larger outer opening
        float ox0 = xd, ox1 = xd + .03f;
        BoxWorld("Lip_Containment_Bottom", w, m["frame"], new Vector3(ox0, FarY0 - P, FarZ0 - .10f), new Vector3(ox1, FarY0, FarZ1 + .10f), false);
        BoxWorld("Lip_Containment_Top", w, m["frame"], new Vector3(ox0, FarY1, FarZ0 - .10f), new Vector3(ox1, Mathf.Min(FarY1 + P, 3.05f), FarZ1 + .10f), false);
        BoxWorld("Lip_Containment_South", w, m["frame"], new Vector3(ox0, FarY0, FarZ0 - .10f), new Vector3(ox1, FarY1, FarZ0), false);
        BoxWorld("Lip_Containment_North", w, m["frame"], new Vector3(ox0, FarY0, FarZ1), new Vector3(ox1, FarY1, FarZ1 + .10f), false);
        for (int i = 0; i < 7; i++)
        {
            float z = Mathf.Lerp(FarZ0 + .05f, FarZ1 - .05f, i / 6f);
            BoxWorld("BoltC_B" + i, w, m["accentDark"], new Vector3(ox1, FarY0 - .08f, z - .02f), new Vector3(ox1 + .012f, FarY0 - .04f, z + .02f), false);
        }
        L($"window v2: operator-side opening {NearZ1 - NearZ0:F2} × {NearY1 - NearY0:F2} m (sill {NearY0:F2}, head {NearY1:F2}); containment-side opening {FarZ1 - FarZ0:F2} × {FarY1 - FarY0:F2} m (sill {FarY0:F2}, head {FarY1:F2}); splayed reveal");
        return w;
    }

    /// <summary>Four quads from the glass rectangle (x = WinXGlass) to the outer rectangle (x = WinXLab), both faces.</summary>
    static void RevealMesh(Mesh mesh)
    {
        Vector3 N(float y, float z) => new Vector3(WinXGlass, y, z);
        Vector3 F(float y, float z) => new Vector3(WinXLab, y, z);
        var quads = new[]
        {
            new[] { N(NearY0, NearZ0), F(FarY0, FarZ0), F(FarY0, FarZ1), N(NearY0, NearZ1) },  // sill
            new[] { N(NearY1, NearZ1), F(FarY1, FarZ1), F(FarY1, FarZ0), N(NearY1, NearZ0) },  // head
            new[] { N(NearY1, NearZ0), F(FarY1, FarZ0), F(FarY0, FarZ0), N(NearY0, NearZ0) },  // south jamb
            new[] { N(NearY0, NearZ1), F(FarY0, FarZ1), F(FarY1, FarZ1), N(NearY1, NearZ1) },  // north jamb
        };
        var v = new List<Vector3>(); var t = new List<int>();
        foreach (var q in quads)
            foreach (bool flip in new[] { false, true })
            {
                int b = v.Count; v.AddRange(q);
                if (!flip) t.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
                else t.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
            }
        mesh.SetVertices(v); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
    }

    // =====================================================================================
    static void BuildVerticalGuides(Transform root, Dictionary<string, Material> m, ShellSet sh)
    {
        var c = VCenterFloor; float fx = c.x - PostX - .14f;
        Floor("GuideV_FrontWorkZone (window wall → frame, >=1 m)", root, m["guideGreen"], new Vector3(WinXLab + .05f, 0, c.z - PostZ - .05f), new Vector3(fx, 0, c.z + PostZ + .05f));
        Floor("GuideV_SlideTravel (+Z, inside the parking bay)", root, m["guideYellow"], new Vector3(c.x - .55f, 0, c.z + PostZ + .07f), new Vector3(c.x + .55f, 0, c.z + BayEndZ + .07f));
        Floor("GuideV_SideClearance (+0.8 m beyond the bay)", root, m["ghost"], new Vector3(c.x - .55f, 0, c.z + BayEndZ + .09f), new Vector3(c.x + .55f, 0, c.z + BayEndZ + .89f));
        var ghost = Child("GuideV_Carriage_Extended (ghost, +" + VSlideTravel.ToString("F2") + " m)", root);
        ghost.position = c + new Vector3(0, 0, VSlideTravel);
        MeshObject("Ghost_Shell", ghost, sh.whole, m["ghost"], new Vector3(0, ShellCenterY, 0));
        // direction arrows: on the floor of the bay and floating over the header
        void Chevron(string n, Vector3 p, float size, float y)
        {
            var g = Child(n, root); g.position = new Vector3(p.x, y, p.z);
            BoxRot("A", g, m["arrow"], new Vector3(-size * .35f, 0, 0), new Vector3(size * .9f, .012f, .07f), new Vector3(0, -45f, 0));
            BoxRot("B", g, m["arrow"], new Vector3(size * .35f, 0, 0), new Vector3(size * .9f, .012f, .07f), new Vector3(0, 45f, 0));
            foreach (Transform t in g) t.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }
        Chevron("GuideV_Arrow_Floor_1", c + new Vector3(-.75f, 0, .95f), .40f, .02f);
        Chevron("GuideV_Arrow_Floor_2", c + new Vector3(-.75f, 0, 1.45f), .40f, .02f);
        Chevron("GuideV_Arrow_OverHeader", c + new Vector3(0, 0, 1.15f), .55f, HeaderY + .32f);
        var bp = c + Quaternion.Euler(0, -35f, 0) * new Vector3(-.50f, 0, 0) + VReleasePostLocal;
        Floor("GuideV_ReleaseButtonStandSpot", root, m["guideGreen"], bp - new Vector3(.22f, 0, .22f), bp + new Vector3(.22f, 0, .22f));
        Strip("GuideV_Route_ToButton", root, m["guideBlue"], new Vector3(1.75f, 0, 6.35f), bp, .32f);
    }

    // =====================================================================================
    public static string Verify()
    {
        var lab = SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == "LabRoot");
        if (lab && lab.transform.Find(LayoutRootName + "/ContainmentRoom_Cycle3/" + VerticalCName)) return VerifyRevisionC();
        var v = lab ? lab.transform.Find(LayoutRootName + "/ContainmentRoom_Cycle3/" + VerticalName) : null;
        return v ? VerifyVertical() : VerifyHorizontal();
    }

    static string VerifyVertical()
    {
        var sb = new StringBuilder(); int pass = 0, fail = 0;
        void Check(bool ok, string label) { if (ok) pass++; else fail++; sb.AppendLine((ok ? "PASS " : "FAIL ") + label); }
        void Note(string s) => sb.AppendLine("     " + s);
        var scene = SceneManager.GetActiveScene();
        var lab = scene.GetRootGameObjects().First(g => g.name == "LabRoot");
        var root = lab.transform.Find(LayoutRootName); var archive = lab.transform.Find(ArchiveName);
        Physics.SyncTransforms();
        Check(archive && !archive.gameObject.activeSelf, "archive group present and inactive (nothing deleted)");
        Note("archived top-level objects: " + archive.GetComponentsInChildren<Transform>(true).Count(t => t.parent && t.parent.parent == archive));
        Check(archive.Find("From_Stage1_HorizontalCapsulePrototype/" + HorizontalName), "horizontal capsule prototype kept in the inactive archive");
        Check(archive.Find("From_Stage1_WindowV1") && archive.Find("From_Stage1_WindowV1").childCount == 1, "window v1 kept in the inactive archive");
        var control = lab.transform.Find(ControlRoomName);
        var monitors = control.GetComponentsInChildren<MeshFilter>(false).Where(f => f.sharedMesh && f.sharedMesh.name.StartsWith("Computer")).ToArray();
        Check(monitors.Length == 1 && monitors[0].name == "Computer_3", "exactly one working monitor (Computer_3, left of the window)");
        Check(control.GetComponentsInChildren<Transform>(false).Count(t => t.name.StartsWith("Chair")) == 1, "one chair kept in the control room");
        var win = root.Find("ControlRoom_Cycle3/" + WindowV2Name);
        var blocker = win ? win.GetComponentsInChildren<BoxCollider>(true).FirstOrDefault(b => b.name.StartsWith("GlassBlocker")) : null;
        Check(blocker && !blocker.isTrigger && blocker.enabled, "solid glass blocker in the window v2 opening");
        Note($"window v2: operator side {NearZ1 - NearZ0:F2} × {NearY1 - NearY0:F2} m (sill {NearY0:F2} > counter {CounterTop:F2}); containment side {FarZ1 - FarZ0:F2} × {FarY1 - FarY0:F2} m");

        var inst = root.Find("ContainmentRoom_Cycle3/" + VerticalName);
        var car = inst.Cast<Transform>().First(t => t.name.StartsWith("Moving_InnerCapsule_Carriage"));
        var fixedT = inst.Find("Fixed_BaseAndFrame (static)");
        Check(car && fixedT && !car.IsChildOf(fixedT) && !fixedT.IsChildOf(car), "moving carriage is a separate object from the fixed base/frame");
        Check(Vector3.Angle(car.up, Vector3.up) < .1f, "capsule long axis is vertical");
        Check(ShellHeight >= 1.7f && ShellHeight <= 2.0f && ShellWidth >= .8f && ShellWidth <= 1.0f && ShellDepth >= .65f && ShellDepth <= .85f,
            $"capsule {ShellHeight:F2} H × {ShellWidth:F2} W × {ShellDepth:F2} D m (spec 1.7–2.0 × 0.8–1.0 × 0.65–0.85)");
        var anchor = inst.Cast<Transform>().First(t => t.name.StartsWith("ShardAnchor"));
        Check(anchor.position.y >= 1.25f && anchor.position.y <= 1.45f && Mathf.Abs(anchor.position.x - car.position.x) < .01f && Mathf.Abs(anchor.position.z - car.position.z) < .01f,
            $"shard inside the capsule at chest height ({anchor.position.y:F2} m)");

        // visibility from the operator: samples on the front half of the shell (bottom tip to top tip) + the shard
        Vector3 eye = OperatorPoint + Vector3.up * 1.62f;
        var pts = new List<(Vector3 p, string tag)>();
        foreach (float y in new[] { .60f, .75f, .95f, 1.20f, 1.45f, 1.70f, 1.95f, 2.15f, 2.30f })
        {
            float r = ShellRadiusAt(y);
            foreach (float k in new[] { -.8f, 0f, .8f })
            {
                float zz = k * r * ShellWidth * .5f, xx = -Mathf.Sqrt(Mathf.Max(0, 1 - k * k)) * r * ShellDepth * .5f * .98f;
                pts.Add((car.TransformPoint(new Vector3(xx, y, zz)), "shell"));
            }
        }
        pts.Add((anchor.position, "shard"));
        bool InRect(Vector3 a, Vector3 b, float x, float y0, float y1, float z0, float z1) { var d = b - a; float t = (x - a.x) / d.x; var q = a + d * t; return q.y > y0 && q.y < y1 && q.z > z0 && q.z < z1; }
        int seen = 0, monitorHits = 0; float lowest = 9;
        foreach (var (p, tag) in pts)
        {
            bool open = InRect(eye, p, WinXControl, NearY0, NearY1, NearZ0, NearZ1) && InRect(eye, p, WinXGlass, NearY0, NearY1, NearZ0, NearZ1) && InRect(eye, p, WinXLab, FarY0, FarY1, FarZ0, FarZ1);
            var d = p - eye;
            var hits = Physics.RaycastAll(eye, d.normalized, d.magnitude - .03f, ~0, QueryTriggerInteraction.Ignore);
            bool blocked = hits.Any(h => !h.collider.transform.IsChildOf(inst) && h.collider != blocker);
            if (hits.Any(h => h.collider.name.StartsWith("Computer"))) monitorHits++;
            if (open && !blocked) { seen++; } else lowest = Mathf.Min(lowest, p.y);
        }
        Note($"operator eye {eye}: {seen}/{pts.Count} capsule samples visible (shell y 0.60–2.30 m + shard); monitor hits {monitorHits}{(seen < pts.Count ? "; lowest hidden y " + lowest.ToString("F2") : "")}");
        Check(seen == pts.Count, "whole capsule (bottom cap to top cap) and the shard visible from the work position through the window");
        Check(monitorHits == 0, "monitor does not cover the capsule");
        var ghostC = VCenterFloor + new Vector3(0, ShellCenterY, VSlideTravel);
        Check(InRect(eye, ghostC, WinXControl, NearY0, NearY1, NearZ0, NearZ1) && InRect(eye, ghostC, WinXLab, FarY0, FarY1, FarZ0, FarZ1), "slid-out (parked) capsule centre still inside the window view");
        var button = inst.GetComponentsInChildren<Transform>().First(t => t.name.StartsWith("ReleaseButton")).position;
        Check(Physics.Raycast(eye, (button - eye).normalized, out var bh, (button - eye).magnitude, ~0, QueryTriggerInteraction.Ignore) && bh.collider == blocker, "ray from the control room toward the release button stops on the glass");
        Check(button.y >= 1.0f && button.y <= 1.2f, $"release button height {button.y:F2} m (1.0–1.2)");
        Vector3 eyeEntry = new Vector3(-6.0f, 1.62f, 6.3f); var cc = car.position + Vector3.up * ShellCenterY;
        Check(InRect(eyeEntry, cc, WinXControl, NearY0, NearY1, NearZ0, NearZ1), "capsule visible through the window when entering the control room");

        // free space
        bool Foreign(Collider x) => !x.transform.IsChildOf(inst);
        float frontFace = inst.GetComponentsInChildren<BoxCollider>().Min(b => b.bounds.min.x);
        frontFace = Mathf.Min(frontFace, inst.GetComponentsInChildren<Renderer>().Min(r => r.bounds.min.x));
        float frontDepth = frontFace - WinXLab;
        var front = Physics.OverlapBox(new Vector3((WinXLab + frontFace) * .5f, 1.0f, VCenterFloor.z), new Vector3(frontDepth * .5f - .03f, .85f, PostZ + .05f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore).Where(Foreign).ToArray();
        Note($"front work zone {frontDepth:F2} m deep (window wall → front-most part incl. valves); foreign colliders: {string.Join(", ", front.Select(x => x.name))}");
        Check(frontDepth >= 1f && front.Length == 0, "≥ 1 m free in front of the installation");
        var bay = Physics.OverlapBox(VCenterFloor + new Vector3(0, 1.25f, (PostZ + BayEndZ) * .5f), new Vector3(PostX, 1.1f, (BayEndZ - PostZ) * .5f - .05f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore).Where(Foreign).ToArray();
        Check(bay.Length == 0, $"slide path / parking bay ({VSlideTravel:F2} m travel) has no foreign colliders" + (bay.Length > 0 ? ": " + string.Join(", ", bay.Select(x => x.name)) : ""));
        var side = Physics.OverlapBox(VCenterFloor + new Vector3(0, 1.0f, BayEndZ + .08f + .40f), new Vector3(.55f, .9f, .40f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore).Where(Foreign).ToArray();
        Check(side.Length == 0, "0.8 m free beyond the parking bay on the slide side" + (side.Length > 0 ? ": " + string.Join(", ", side.Select(x => x.name)) : ""));
        float eastGap = 3.845f - (VCenterFloor.x + PostX + .14f);
        Note($"gap behind the installation to the east counter: {eastGap:F2} m (service side, not a walkway)");
        // route
        var bp = VCenterFloor + Quaternion.Euler(0, -35f, 0) * new Vector3(-.50f, 0, 0) + VReleasePostLocal;
        var route = new[] { new Vector3(-6.0f, 0, 6.6f), new Vector3(-6.0f, 0, 4.4f), new Vector3(-2.2f, 0, 3.35f), new Vector3(-.10f, 0, 3.33f), new Vector3(1.55f, 0, 4.4f), new Vector3(1.75f, 0, 6.35f), bp };
        var blockers = new HashSet<string>();
        for (int i = 0; i + 1 < route.Length; i++)
            for (int k = 0; k <= 20; k++)
            {
                var p = Vector3.Lerp(route[i], route[i + 1], k / 20f);
                foreach (var h in Physics.OverlapCapsule(p + Vector3.up * .45f, p + Vector3.up * 1.6f, .22f, ~0, QueryTriggerInteraction.Ignore)) blockers.Add(PathOf(h.transform));
            }
        Note("route blockers: " + (blockers.Count == 0 ? "none" : string.Join("; ", blockers)));
        Check(blockers.Count == 0, "route control room → hall → containment door → release-button spot is free (r 0.22 m)");
        Check(UnityEngine.Object.FindObjectsByType<Unity.XR.CoreUtils.XROrigin>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 1, "single XR Origin (rig untouched)");
        sb.Insert(0, $"Cycle 3 stage 1 (revision B, vertical capsule) verification — PASS {pass} / FAIL {fail}\n");
        return sb.ToString();
    }
}
#endif
