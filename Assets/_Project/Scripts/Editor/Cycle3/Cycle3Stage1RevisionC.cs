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
/// Cycle 3 — stage 1, revision C (user decisions 2026-10-05):
///  • slide to the LEFT as seen from the window (+Z); the right side (player route, button) stays free;
///  • the WHOLE outer protective capsule / carriage slides away; the red-shard pedestal stays fixed in the frame centre.
///    No visible slot in a bottom shoe: the pedestal rises from a FIXED lower cowl (the capsule's bottom dome belongs to
///    the base); the moving shell is open only on its trailing (south) side below shard height, and that opening is
///    covered by a FIXED seal spine carrying the three locks;
///  • wider observation window (2.10 m clear on the operator side): only the wall between the control room and the
///    containment room is rebuilt; its four original pilasters go to the inactive archive;
///  • ghost / arrows / zones stay Editor-only guides.
/// Layout only — no state machine, Reality Mode, smoke or release logic.
/// </summary>
public static partial class Cycle3Stage1Layout
{
    public const string VerticalCName = "CapsuleInstallation_Vertical_C_Blockout";
    const string WindowV3Name = "ObservationWindow_Wide (v3, replaces v2 and 4 wall pilasters)";
    const string RevCManifestPath = "Assets/_Project/Cycle3/Layout/Stage1c_RevisionManifest.json";
    public const string CarriageCPrefix = "Moving_OuterCapsule_Carriage";

    // ---- installation C (world metres) ----
    public static readonly Vector3 CCenterFloor = new Vector3(2.75f, 0f, 7.78f);
    public const float CShellH = 1.90f, CShellW = .95f, CShellD = .80f, CShellBottom = .52f, CTravel = 1.10f;
    public const float CShardY = 1.38f, CSlotTopY = 1.62f;
    const float CBaseTop = .47f, CPostX = .52f, CPostZ = .68f, CHeaderY = 2.56f, CBayEndZ = 1.80f, CSlotHalfDeg = 14f;
    static readonly Vector3 CReleasePostLocal = new Vector3(-.30f, 0f, -1.08f);
    static float CCenterY => CShellBottom + CShellH * .5f;
    static float CRimY => CCenterY - SeamU * CShellH * .5f;          // lower seam: fixed cowl below, moving shell above

    // ---- window v3 ----
    const float W3XControl = .158f, W3XGlassEnd = .30f, W3XLab = 1.058f;
    public const float W3NearZ0 = 6.73f, W3NearZ1 = 8.83f, W3NearY0 = 1.18f, W3NearY1 = 2.80f;
    public const float W3FarZ0 = 6.67f, W3FarZ1 = 8.89f, W3FarY0 = .90f, W3FarY1 = 2.97f;
    const float W3PanelZ0 = 6.62f, W3PanelZ1 = 8.93f;                 // face panels span the removed pilasters
    static readonly string[] PilasterPaths =
    {
        "Room_Tomograph_Control (головоломка3)/RTC_Walls/Pf_Wall_Connect (27)",
        "Room_Tomograph_Control (головоломка3)/RTC_Walls/Pf_Wall_Connect (6)",
        "Room_Laboratory/RL_Walls/Pf_Wall_Connect (28)",
        "Room_Laboratory/RL_Walls/Pf_Wall_Connect (38)",
    };

    [Serializable] class CEntry { public string group, name, originalPath, parentId, objectId, generatedFrom; public int sibling; public Vector3 localPosition, localScale; public Quaternion localRotation; public bool active; }
    [Serializable] class CManifest { public string created; public List<CEntry> entries = new List<CEntry>(); }

    // =====================================================================================
    public static string ApplyRevisionC()
    {
        log = new StringBuilder();
        if (EditorApplication.isPlaying) return "REFUSED: playing";
        var scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath) return "REFUSED: open " + ScenePath;
        var lab = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "LabRoot");
        var root = lab ? lab.transform.Find(LayoutRootName) : null;
        var archive = lab ? lab.transform.Find(ArchiveName) : null;
        if (!root || !archive) return "REFUSED: stage-1 layout missing";
        var controlRoot = root.Find("ControlRoom_Cycle3"); var containmentRoot = root.Find("ContainmentRoom_Cycle3");
        if (containmentRoot.Find(VerticalCName)) return "ALREADY APPLIED (revision C exists)";
        var instB = containmentRoot.Find(VerticalName); var winB = controlRoot.Find(WindowV2Name);
        if (!instB || !winB) return "REFUSED: revision B objects not found";
        var pilasters = new List<Transform>();
        foreach (var p in PilasterPaths) { var t = lab.transform.Find(p); if (!t) return "REFUSED: wall pilaster not found: " + p; pilasters.Add(t); }

        // references into the pilasters from the rest of the scene (must be 0 before archiving)
        var set = new HashSet<Transform>(pilasters.SelectMany(t => t.GetComponentsInChildren<Transform>(true)));
        var refs = ExternalReferences(scene, set);
        L("external references into the wall pilasters: " + refs.Count); foreach (var r in refs.Take(10)) L("  " + r);
        if (refs.Count > 0) return log + "REFUSED: pilasters are referenced";

        var man = new CManifest { created = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") };
        void ToArchive(Transform t, string group)
        {
            var g = archive.Find(group); if (!g) { g = new GameObject(group).transform; g.SetParent(archive, false); }
            man.entries.Add(new CEntry
            {
                group = group, name = t.name, originalPath = PathOf(t), sibling = t.GetSiblingIndex(),
                parentId = GlobalObjectId.GetGlobalObjectIdSlow(t.parent.gameObject).ToString(),
                objectId = GlobalObjectId.GetGlobalObjectIdSlow(t.gameObject).ToString(),
                localPosition = t.localPosition, localRotation = t.localRotation, localScale = t.localScale, active = t.gameObject.activeSelf
            });
            t.SetParent(g, true);
        }
        foreach (var t in pilasters) ToArchive(t, "From_Stage1c_WallPilasters (original modules)");
        ToArchive(instB, "From_Stage1b_VerticalBlockout");
        ToArchive(winB, "From_Stage1b_WindowV2");
        var guidesGo = scene.GetRootGameObjects().FirstOrDefault(x => x.name == GuidesName);
        if (guidesGo)
        {
            var old = guidesGo.transform.Find("Archived_RevB_Guides (inactive)");
            if (!old) { old = new GameObject("Archived_RevB_Guides (inactive)").transform; old.SetParent(guidesGo.transform, false); }
            foreach (var t in guidesGo.transform.Cast<Transform>().Where(t => t.name.StartsWith("GuideV_")).ToList()) t.SetParent(old, true);
            old.gameObject.SetActive(false);
        }
        L("archived: 4 original wall pilasters, revision-B capsule, window v2 (inactive); rev-B guides parked");

        var m = Materials(); AddRevisionMaterials(m);
        var sh = CMeshes();
        var w = BuildWindowV3(controlRoot, m); w.SetSiblingIndex(0);
        var inst = BuildVerticalC(containmentRoot, m, sh); inst.SetSiblingIndex(0);
        var approach = containmentRoot.Find("ContainmentApproachPoint (floor)");
        if (approach) approach.rotation = Quaternion.LookRotation(Flat(CCenterFloor - ContainmentDoorPoint), Vector3.up);
        if (guidesGo) BuildGuidesC(guidesGo.transform, m, sh);

        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        var full = Path.GetFullPath(Path.Combine(Application.dataPath, "..", RevCManifestPath));
        Directory.CreateDirectory(Path.GetDirectoryName(full));
        File.WriteAllText(full, JsonUtility.ToJson(man, true));
        File.WriteAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AuditBackups", "20261005-Cycle3-Stage01", "Stage1c_RevisionManifest.json")), JsonUtility.ToJson(man, true));
        AssetDatabase.ImportAsset(RevCManifestPath);
        L("scene saved=" + saved + "; manifest " + RevCManifestPath);
        return log.ToString();
    }

    /// <summary>Undo revision C only (exact parents, sibling indices and poses from the manifest).</summary>
    public static string RevertRevisionC()
    {
        log = new StringBuilder();
        if (EditorApplication.isPlaying) return "REFUSED: playing";
        var scene = SceneManager.GetActiveScene();
        var lab = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "LabRoot");
        var root = lab.transform.Find(LayoutRootName); var archive = lab.transform.Find(ArchiveName);
        var full = Path.GetFullPath(Path.Combine(Application.dataPath, "..", RevCManifestPath));
        if (!File.Exists(full)) return "REFUSED: manifest missing";
        var man = JsonUtility.FromJson<CManifest>(File.ReadAllText(full));
        foreach (var n in new[] { "ContainmentRoom_Cycle3/" + VerticalCName, "ControlRoom_Cycle3/" + WindowV3Name })
        { var t = root.Find(n); if (t) UnityEngine.Object.DestroyImmediate(t.gameObject); }
        int ok = 0;
        foreach (var e in Enumerable.Reverse(man.entries))
        {
            GlobalObjectId.TryParse(e.objectId, out var oid); GlobalObjectId.TryParse(e.parentId, out var pid);
            var go = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(oid) as GameObject;
            var parent = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(pid) as GameObject;
            if (!go || !parent) { L("  cannot resolve " + e.originalPath); continue; }
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = e.localPosition; go.transform.localRotation = e.localRotation; go.transform.localScale = e.localScale;
            go.transform.SetSiblingIndex(Mathf.Min(e.sibling, parent.transform.childCount - 1)); go.SetActive(e.active); ok++;
        }
        foreach (var g in archive.Cast<Transform>().Where(t => t.childCount == 0).ToList()) UnityEngine.Object.DestroyImmediate(g.gameObject);
        var guidesGo = scene.GetRootGameObjects().FirstOrDefault(x => x.name == GuidesName);
        if (guidesGo)
        {
            foreach (var t in guidesGo.transform.Cast<Transform>().Where(t => t.name.StartsWith("GuideC_")).ToList()) UnityEngine.Object.DestroyImmediate(t.gameObject);
            var old = guidesGo.transform.Find("Archived_RevB_Guides (inactive)");
            if (old) { foreach (var t in old.Cast<Transform>().ToList()) t.SetParent(guidesGo.transform, true); UnityEngine.Object.DestroyImmediate(old.gameObject); }
        }
        EditorSceneManager.MarkSceneDirty(scene);
        L($"revision C reverted: {ok}/{man.entries.Count} restored; saved={EditorSceneManager.SaveScene(scene)}");
        return log.ToString();
    }

    // =====================================================================================
    class CShells { public Mesh cowl, glassLow, glassHigh, capTop, bandRim, bandUpper, ghost; }

    static CShells CMeshes()
    {
        EnsureFolder(MeshDir);
        float a = CShellD * .5f, b = CShellW * .5f, h = CShellH * .5f;
        float phiSeam = Mathf.Asin(Mathf.Pow(SeamU, ShellExponent * .5f));
        float uSlot = (CSlotTopY - CCenterY) / h;
        float phiSlot = Mathf.Sign(uSlot) * Mathf.Asin(Mathf.Pow(Mathf.Abs(uSlot), ShellExponent * .5f));
        float gap = CSlotHalfDeg * Mathf.Deg2Rad;
        return new CShells
        {
            cowl = MeshAsset("C3C_FixedLowerCowl", mm => LatheGap(mm, -Mathf.PI * .5f, -phiSeam, 14, a, b, h, 1f, 0f)),
            glassLow = MeshAsset("C3C_Carriage_GlassLower_TrailingOpening", mm => LatheGap(mm, -phiSeam, phiSlot, 14, a, b, h, 1f, gap)),
            glassHigh = MeshAsset("C3C_Carriage_GlassUpper", mm => LatheGap(mm, phiSlot, phiSeam, 10, a, b, h, 1f, 0f)),
            capTop = MeshAsset("C3C_Carriage_CapTop", mm => LatheGap(mm, phiSeam, Mathf.PI * .5f, 14, a, b, h, 1f, 0f)),
            bandRim = MeshAsset("C3C_Carriage_RimBand", mm => LatheGap(mm, -phiSeam, -phiSeam + .07f, 2, a, b, h, 1.03f, gap)),
            bandUpper = MeshAsset("C3C_Carriage_UpperBand", mm => LatheGap(mm, phiSeam - .07f, phiSeam, 2, a, b, h, 1.03f, 0f)),
            ghost = MeshAsset("C3C_Carriage_Ghost", mm => LatheGap(mm, -phiSeam, Mathf.PI * .5f, 30, a, b, h, 1f, 0f)),
        };
    }

    /// <summary>Lathe like <see cref="Lathe"/>, optionally leaving an opening of ±gap radians centred on -Z (south / trailing side).</summary>
    static void LatheGap(Mesh mesh, float phi0, float phi1, int rows, float a, float b, float h, float scale, float gap)
    {
        const int seg = 64; float p = ShellExponent;
        float th0 = gap > 0 ? -Mathf.PI * .5f + gap : 0f, th1 = gap > 0 ? Mathf.PI * 1.5f - gap : Mathf.PI * 2f;
        var v = new List<Vector3>(); var n = new List<Vector3>(); var tri = new List<int>();
        for (int i = 0; i <= rows; i++)
        {
            float phi = Mathf.Lerp(phi0, phi1, i / (float)rows);
            float sn = Mathf.Sin(phi), cs = Mathf.Cos(phi);
            float u = Mathf.Sign(sn) * Mathf.Pow(Mathf.Abs(sn), 2f / p), r = Mathf.Pow(Mathf.Abs(cs), 2f / p);
            for (int j = 0; j <= seg; j++)
            {
                float th = Mathf.Lerp(th0, th1, j / (float)seg);
                v.Add(new Vector3(a * r * Mathf.Cos(th) * scale, h * u, b * r * Mathf.Sin(th) * scale));
                float dr = Mathf.Pow(Mathf.Max(r, 1e-4f), p - 1f), dy = Mathf.Pow(Mathf.Abs(u), p - 1f) * Mathf.Sign(u);
                var nn = r < 1e-3f ? new Vector3(0, Mathf.Sign(u), 0) : new Vector3(dr * Mathf.Cos(th) / a, dy / h, dr * Mathf.Sin(th) / b);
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

    static float CRadiusAt(float y)
    {
        float u = Mathf.Clamp((y - CCenterY) / (CShellH * .5f), -1f, 1f);
        return Mathf.Pow(1f - Mathf.Pow(Mathf.Abs(u), ShellExponent), 1f / ShellExponent);
    }

    // =====================================================================================
    static Transform BuildVerticalC(Transform parent, Dictionary<string, Material> m, CShells sh)
    {
        var inst = Child(VerticalCName, parent); inst.position = CCenterFloor; inst.rotation = Quaternion.identity;
        float b = CShellW * .5f, a = CShellD * .5f, rimY = CRimY, rimR = CRadiusAt(rimY + .001f);

        // ================= FIXED =================
        var fx = Child("Fixed_BaseAndFrame (static)", inst);
        var bse = Child("TechnicalBase", fx);
        BoxLocal("Base_Foot", bse, m["dark"], new Vector3(0, .04f, 0), new Vector3(1.20f, .08f, 1.58f));
        BoxLocal("Base_Body", bse, m["grey"], new Vector3(0, .24f, 0), new Vector3(1.10f, .32f, 1.48f));
        BoxLocal("Base_TopPlate", bse, m["accentDark"], new Vector3(0, .43f, 0), new Vector3(1.14f, .08f, 1.52f));
        BoxLocal("Base_FrontBand (hazard)", bse, m["carriage"], new Vector3(-.555f, .30f, 0), new Vector3(.02f, .06f, 1.40f));
        BoxLocal("Base_ServiceHatch_Front", bse, m["dark"], new Vector3(-.555f, .17f, 0), new Vector3(.02f, .14f, .50f));
        // fixed lower cowl = the capsule's bottom dome; the pedestal rises from its deck (no slot in any moving part)
        var cowl = Child("Fixed_LowerCowl + ShardPedestal (stay in the centre)", fx);
        MeshObject("Cowl_Dome (fixed)", cowl, sh.cowl, m["grey"], new Vector3(0, CCenterY, 0));
        var deck = GameObject.CreatePrimitive(PrimitiveType.Cylinder); deck.name = "Cowl_Deck";
        UnityEngine.Object.DestroyImmediate(deck.GetComponent<Collider>()); deck.transform.SetParent(cowl, false);
        deck.transform.localPosition = new Vector3(0, rimY - .006f, 0); deck.transform.localScale = new Vector3(2 * a * rimR * .985f, .006f, 2 * b * rimR * .985f);
        deck.GetComponent<MeshRenderer>().sharedMaterial = m["dark"];
        Rod("Cowl_Socket", cowl, m["accentDark"], new Vector3(0, CBaseTop, 0), new Vector3(0, CShellBottom + .02f, 0), .30f);
        Rod("Pedestal_Column", cowl, m["accentDark"], new Vector3(0, rimY, 0), new Vector3(0, CShardY - .17f, 0), .06f);
        Rod("Pedestal_Collar", cowl, m["grey"], new Vector3(0, rimY, 0), new Vector3(0, rimY + .05f, 0), .16f);
        Rod("Pedestal_Cradle", cowl, m["grey"], new Vector3(0, CShardY - .17f, 0), new Vector3(0, CShardY - .145f, 0), .14f);
        for (int i = 0; i < 3; i++)
        {
            float ang = (90f + i * 120f) * Mathf.Deg2Rad; var o = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * .055f;
            Rod("Pedestal_Prong_" + (i + 1), cowl, m["grey"], new Vector3(0, CShardY - .15f, 0) + o, new Vector3(0, CShardY - .06f, 0) + o * .55f, .012f);
        }
        // parking bay on the slide side (+Z = left from the window)
        var bay = Child("ParkingBay_SlideSide (+Z, left from the window)", fx);
        BoxLocal("Bay_Plinth", bay, m["dark"], new Vector3(0, .235f, (CPostZ + CBayEndZ) * .5f + .03f), new Vector3(.60f, .47f, CBayEndZ - CPostZ));
        foreach (float x in new[] { -CPostX, CPostX })
        {
            BoxLocal("Bay_EndPost_" + (x < 0 ? "Front" : "Back"), bay, m["accentDark"], new Vector3(x, CHeaderY * .5f, CBayEndZ), new Vector3(.09f, CHeaderY, .09f));
            BoxLocal("Bay_EndPost_Foot_" + (x < 0 ? "Front" : "Back"), bay, m["dark"], new Vector3(x, .02f, CBayEndZ), new Vector3(.22f, .04f, .22f));
        }
        BoxLocal("Bay_EndStop (buffer)", bay, m["carriage"], new Vector3(0, rimY + .05f, CBayEndZ - .07f), new Vector3(.40f, .08f, .06f));
        // frame: slim corner posts kept OUTSIDE the capsule silhouette, header ring + header over the bay
        var fr = Child("IndustrialFrame", fx);
        foreach (float x in new[] { -CPostX, CPostX })
            foreach (float z in new[] { -CPostZ, CPostZ })
                BoxLocal($"Post_{(x < 0 ? "Front" : "Back")}_{(z < 0 ? "South" : "North")}", fr, m["accentDark"], new Vector3(x, (CBaseTop + CHeaderY) * .5f, z), new Vector3(.08f, CHeaderY - CBaseTop, .08f));
        float hy = CHeaderY + .06f, zA = -CPostZ - .05f, zB = CBayEndZ + .05f;
        BoxLocal("Header_Front", fr, m["grey"], new Vector3(-CPostX, hy, (zA + zB) * .5f), new Vector3(.10f, .12f, zB - zA));
        BoxLocal("Header_Back", fr, m["grey"], new Vector3(CPostX, hy, (zA + zB) * .5f), new Vector3(.10f, .12f, zB - zA));
        foreach (var (n, z) in new[] { ("South", -CPostZ), ("North", CPostZ), ("BayEnd", CBayEndZ) })
            BoxLocal("Header_Cross_" + n, fr, m["grey"], new Vector3(0, hy, z), new Vector3(2 * CPostX + .10f, .12f, .09f));
        BoxLocal("Frame_TopCover", fr, m["dark"], new Vector3(0, hy + .075f, 0), new Vector3(2 * CPostX + .10f, .03f, 2 * CPostZ + .10f));
        // rails: lower guide rails at rim height (outside the cowl), top rail; both run into the bay
        var rails = Child("SlideRails (+Z, travel " + CTravel.ToString("F2") + " m)", fx);
        float rz0 = -.60f, rz1 = CBayEndZ - .08f, railX = a * rimR + .045f;
        foreach (float x in new[] { -railX, railX })
        {
            BoxLocal("Rail_Lower_" + (x < 0 ? "Front" : "Back"), rails, m["accentDark"], new Vector3(x, rimY - .02f, (rz0 + rz1) * .5f), new Vector3(.04f, .04f, rz1 - rz0));
            foreach (float z in new[] { -.52f, .52f, 1.15f, CBayEndZ - .12f })
                BoxLocal($"Rail_Support_{(x < 0 ? "F" : "B")}_{z:F2}", rails, m["dark"], new Vector3(x, (CBaseTop + rimY - .04f) * .5f - (z > .75f ? CBaseTop * .5f : 0), z), new Vector3(.05f, rimY - .04f - CBaseTop + (z > .75f ? CBaseTop : 0), .05f));
        }
        BoxLocal("Rail_Top", rails, m["accentDark"], new Vector3(0, CHeaderY - .025f, (rz0 + rz1) * .5f), new Vector3(.10f, .05f, rz1 - rz0));
        BoxLocal("SlideDrive_Motor (bay end)", rails, m["grey"], new Vector3(0, CHeaderY - .03f, CBayEndZ - .17f), new Vector3(.22f, .14f, .20f));
        BoxLocal("SlideDrive_Belt", rails, m["cable"], new Vector3(.08f, CHeaderY - .02f, (rz0 + rz1) * .5f), new Vector3(.02f, .03f, rz1 - rz0));
        // fixed seal spine covering the carriage's trailing opening + lock column with three locks
        var locks = Child("SealSpine + Locks (3, open sequentially before the slide)", fx);
        BoxLocal("LockColumn_South", locks, m["accentDark"], new Vector3(0, (CBaseTop + CHeaderY) * .5f, -CPostZ), new Vector3(.40f, CHeaderY - CBaseTop, .06f));
        float spineZ0 = -b - .012f, spineZ1 = -CPostZ + .03f;
        BoxLocal("SealSpine_Plate (covers the trailing opening)", locks, m["grey"], new Vector3(0, (rimY + CSlotTopY + .06f) * .5f, spineZ0 - .015f), new Vector3(.26f, CSlotTopY + .06f - rimY, .03f));
        BoxLocal("SealSpine_Web", locks, m["accentDark"], new Vector3(0, (rimY + CSlotTopY + .06f) * .5f, (spineZ0 - .03f + spineZ1) * .5f), new Vector3(.10f, CSlotTopY + .06f - rimY, Mathf.Abs(spineZ1 - spineZ0 + .03f)));
        float[] lockY = { 1.00f, 1.48f, 1.96f };
        for (int i = 0; i < 3; i++)
        {
            float y = lockY[i], rz = CRadiusAt(y) * b;
            BoxLocal($"Lock_{i + 1}_Body", locks, m["grey"], new Vector3(0, y, -CPostZ + .07f), new Vector3(.38f, .14f, .09f));
            foreach (float x in new[] { -.17f, .17f })
            {
                float zL = -rz * Mathf.Sqrt(Mathf.Max(0f, 1f - (x / (a * CRadiusAt(y))) * (x / (a * CRadiusAt(y))))) - .015f;
                float z0 = -CPostZ + .115f;
                BoxLocal($"Lock_{i + 1}_Bolt_{(x < 0 ? "F" : "B")} (engaged)", locks, m["accent"], new Vector3(x, y, (z0 + zL) * .5f), new Vector3(.05f, .05f, Mathf.Abs(zL - z0)));
            }
            BoxLocal($"Lock_{i + 1}_StatusLamp", locks, m["accent"], new Vector3(-.20f, y + .05f, -CPostZ + .07f), new Vector3(.02f, .03f, .03f));
        }
        // cables kept behind the posts (no lines across the capsule silhouette)
        var cab = Child("Cables", fx);
        foreach (float z in new[] { -.30f, 0f, .30f })
            Rod("Conduit_ToCeiling_" + z.ToString("F1"), cab, m["cable"], new Vector3(CPostX - .04f, hy + .06f, z), new Vector3(CPostX - .04f, 3.06f, z), .06f);
        foreach (float z in new[] { -.62f, -.56f, .62f })
            Rod("Cable_Back_" + z.ToString("F2"), cab, m["cable"], new Vector3(CPostX + .07f, CBaseTop + .05f, z), new Vector3(CPostX + .07f, CHeaderY, z), .04f);
        BoxLocal("Cable_FloorRun_ToDesk", cab, m["cable"], new Vector3(.78f, .015f, -.25f), new Vector3(.40f, .03f, .16f));
        var tech = Child("TechnicalNodes", fx);
        BoxLocal("CoolantUnit_Back", tech, m["grey"], new Vector3(.63f, .34f, -.10f), new Vector3(.14f, .52f, .62f));
        Rod("CoolantUnit_Gauge", tech, m["light"], new Vector3(.70f, .45f, .05f), new Vector3(.715f, .45f, .05f), .10f);
        BoxLocal("PressureNode_Header", tech, m["grey"], new Vector3(CPostX - .02f, hy + .13f, -.50f), new Vector3(.18f, .14f, .22f));
        BoxLocal("StatusBeacon_Header_Front", tech, m["accent"], new Vector3(-CPostX - .06f, hy, -.50f), new Vector3(.03f, .06f, .10f));
        // cold-smoke valves: recessed in the base front, on both sides, and from the header downward (outside the silhouette)
        var valves = Child("ColdSmokeValves (future smoke: sideways + down)", fx);
        Rod("ValveManifold_Front (recessed)", valves, m["accentDark"], new Vector3(-.53f, .40f, -.62f), new Vector3(-.53f, .40f, .62f), .04f);
        foreach (float z in new[] { -.48f, -.16f, .16f, .48f })
            Rod("Valve_Front_" + z.ToString("F2"), valves, m["cold"], new Vector3(-.53f, .40f, z), new Vector3(-.585f, .33f, z), .04f);
        foreach (float x in new[] { -.30f, .30f })
        {
            Rod("Valve_SideSouth_" + x.ToString("F1"), valves, m["cold"], new Vector3(x, .38f, -.76f), new Vector3(x, .31f, -.84f), .04f);
            Rod("Valve_SideNorth_" + x.ToString("F1"), valves, m["cold"], new Vector3(x, .38f, .76f), new Vector3(x, .31f, .84f), .04f);
            Rod("Valve_Header_Down_" + x.ToString("F1"), valves, m["cold"], new Vector3(x, CHeaderY - .02f, -.60f), new Vector3(x, CHeaderY - .14f, -.57f), .035f);
        }

        // shard marker on the fixed pedestal
        var anchor = Child("ShardAnchor (fixed pedestal, chest height " + CShardY.ToString("F2") + " m)", inst); anchor.localPosition = new Vector3(0, CShardY, 0);
        var shard = GameObject.CreatePrimitive(PrimitiveType.Sphere); shard.name = "RedShard_Placeholder (marker only, not gameplay)";
        UnityEngine.Object.DestroyImmediate(shard.GetComponent<Collider>());
        shard.transform.SetParent(anchor, false); shard.transform.localScale = new Vector3(.085f, .22f, .085f);
        shard.GetComponent<MeshRenderer>().sharedMaterial = m["shard"];

        // ================= MOVING: the whole outer protective capsule =================
        var car = Child(CarriageCPrefix + " (whole shell slides +Z " + CTravel.ToString("F2") + " m = LEFT from the window)", inst);
        var c = new Vector3(0, CCenterY, 0);
        MeshObject("Shell_Glass_Lower (trailing side open, covered by the seal spine)", car, sh.glassLow, m["capsuleGlass"], c);
        MeshObject("Shell_Glass_Upper", car, sh.glassHigh, m["capsuleGlass"], c);
        MeshObject("Shell_Cap_Top", car, sh.capTop, m["carriage"], c);
        MeshObject("Shell_Band_Rim", car, sh.bandRim, m["accentDark"], c);
        MeshObject("Shell_Band_Upper", car, sh.bandUpper, m["accentDark"], c);
        // edge seals along the trailing opening (visible only after the slide)
        float gap = CSlotHalfDeg * Mathf.Deg2Rad;
        foreach (float s in new[] { -1f, 1f })
        {
            float th = -Mathf.PI * .5f + s * gap;
            for (int k = 0; k < 6; k++)
            {
                float y0 = Mathf.Lerp(rimY, CSlotTopY, k / 6f), y1 = Mathf.Lerp(rimY, CSlotTopY, (k + 1) / 6f);
                Vector3 P(float y) { float r = CRadiusAt(y); return new Vector3(a * r * Mathf.Cos(th), y, b * r * Mathf.Sin(th)); }
                Rod($"Opening_EdgeSeal_{(s < 0 ? "F" : "B")}_{k}", car, m["carriage"], P(y0), P(y1), .022f);
            }
        }
        BoxLocal("Opening_TopLintel", car, m["carriage"], new Vector3(0, CSlotTopY + .015f, -b * CRadiusAt(CSlotTopY) + .01f), new Vector3(2 * Mathf.Sin(gap) * a + .06f, .03f, .03f));
        foreach (float x in new[] { -1f, 1f })
            BoxLocal("Carriage_GuideShoe_" + (x < 0 ? "Front" : "Back"), car, m["carriage"], new Vector3(x * (railX - .005f), rimY + .015f, 0), new Vector3(.06f, .05f, .30f));
        BoxLocal("Carriage_TopHanger", car, m["carriage"], new Vector3(0, (CShellBottom + CShellH + CHeaderY - .07f) * .5f, 0), new Vector3(.16f, CHeaderY - .07f - (CShellBottom + CShellH) + .05f, .30f));
        BoxLocal("Carriage_TopTrolley", car, m["grey"], new Vector3(0, CHeaderY - .07f, 0), new Vector3(.14f, .04f, .40f));
        for (int i = 0; i < 3; i++)
        {
            float y = lockY[i], rr = CRadiusAt(y);
            foreach (float x in new[] { -.17f, .17f })
            {
                float zL = -rr * b * Mathf.Sqrt(Mathf.Max(0f, 1f - (x / (a * rr)) * (x / (a * rr))));
                BoxLocal($"Carriage_LockLug_{i + 1}_{(x < 0 ? "F" : "B")}", car, m["carriage"], new Vector3(x, y, zL - .01f), new Vector3(.07f, .08f, .03f));
            }
        }

        // ================= release post (south, right side for the player) =================
        var post = Child("ReleasePost (manual button, south / right side)", inst);
        post.localPosition = CReleasePostLocal; post.localRotation = Quaternion.Euler(0, -35f, 0);
        BoxLocal("Post_Column", post, m["dark"], new Vector3(0, .50f, 0), new Vector3(.14f, 1.0f, .14f));
        BoxLocal("Post_Foot", post, m["dark"], new Vector3(0, .02f, 0), new Vector3(.26f, .04f, .26f));
        BoxRot("Post_Panel (tilted to the player)", post, m["grey"], new Vector3(-.02f, 1.03f, 0), new Vector3(.20f, .04f, .26f), new Vector3(0, 0, 20f));
        var btn = GameObject.CreatePrimitive(PrimitiveType.Cylinder); btn.name = "ReleaseButton (placeholder)";
        UnityEngine.Object.DestroyImmediate(btn.GetComponent<Collider>());
        btn.transform.SetParent(post, false); btn.transform.localPosition = new Vector3(-.035f, 1.065f, 0);
        btn.transform.localRotation = Quaternion.Euler(0, 0, 20f); btn.transform.localScale = new Vector3(.08f, .015f, .08f);
        btn.GetComponent<MeshRenderer>().sharedMaterial = m["accent"];
        BoxLocal("Post_CableGuard", post, m["cable"], new Vector3(.20f, .015f, 0), new Vector3(.30f, .03f, .10f));

        // ================= colliders (block-out volumes) =================
        void Box(GameObject g, Vector3 center, Vector3 size) { var bc = g.AddComponent<BoxCollider>(); bc.center = center; bc.size = size; }
        Box(fx.gameObject, new Vector3(0, CBaseTop * .5f, 0), new Vector3(1.20f, CBaseTop, 1.58f));
        Box(fx.gameObject, new Vector3(0, (CBaseTop + CHeaderY + .2f) * .5f, 0), new Vector3(2 * CPostX + .12f, CHeaderY + .2f - CBaseTop, 2 * CPostZ + .12f));
        Box(fx.gameObject, new Vector3(0, (CHeaderY + .2f) * .5f, (CPostZ + CBayEndZ + .06f) * .5f + .03f), new Vector3(2 * CPostX + .12f, CHeaderY + .2f, CBayEndZ + .06f - CPostZ));
        Box(car.gameObject, new Vector3(0, (rimY + CShellBottom + CShellH) * .5f, 0), new Vector3(CShellD, CShellBottom + CShellH - rimY, CShellW));
        Box(post.gameObject, new Vector3(0, .55f, 0), new Vector3(.24f, 1.1f, .24f));
        L($"capsule C: centre {CCenterFloor}, shell {CShellH:F2} H × {CShellW:F2} W × {CShellD:F2} D; fixed cowl below y {rimY:F2}; moving shell {rimY:F2}–{CShellBottom + CShellH:F2}; shard {CShardY:F2}; slide +Z {CTravel:F2} m");
        return inst;
    }

    // =====================================================================================
    static Transform BuildWindowV3(Transform parent, Dictionary<string, Material> m)
    {
        var w = Child(WindowV3Name, parent);
        float top = WallHeight, xa = W3XControl, xb = W3XControl + FacePanel, xc = W3XLab - FacePanel, xd = W3XLab;
        BoxWorld("Face_Control_Lower", w, m["wall"], new Vector3(xa, 0, W3PanelZ0), new Vector3(xb, W3NearY0, W3PanelZ1), true);
        BoxWorld("Face_Control_Upper", w, m["wallTop"], new Vector3(xa, W3NearY1, W3PanelZ0), new Vector3(xb, top, W3PanelZ1), true);
        BoxWorld("Face_Control_South", w, m["wall"], new Vector3(xa, W3NearY0, W3PanelZ0), new Vector3(xb, W3NearY1, W3NearZ0), true);
        BoxWorld("Face_Control_North", w, m["wall"], new Vector3(xa, W3NearY0, W3NearZ1), new Vector3(xb, W3NearY1, W3PanelZ1), true);
        BoxWorld("Face_Containment_Lower", w, m["wall"], new Vector3(xc, 0, W3PanelZ0), new Vector3(xd, W3FarY0, W3PanelZ1), true);
        BoxWorld("Face_Containment_Upper", w, m["wallTop"], new Vector3(xc, W3FarY1, W3PanelZ0), new Vector3(xd, top, W3PanelZ1), true);
        BoxWorld("Face_Containment_South", w, m["wall"], new Vector3(xc, W3FarY0, W3PanelZ0), new Vector3(xd, W3FarY1, W3FarZ0), true);
        BoxWorld("Face_Containment_North", w, m["wall"], new Vector3(xc, W3FarY0, W3FarZ1), new Vector3(xd, W3FarY1, W3PanelZ1), true);
        // closing strips where the pilasters were (wall cavity ends)
        BoxWorld("Cavity_End_South", w, m["wallTop"], new Vector3(xb, 0, W3PanelZ0), new Vector3(xc, top, W3PanelZ0 + .03f), false);
        BoxWorld("Cavity_End_North", w, m["wallTop"], new Vector3(xb, 0, W3PanelZ1 - .03f), new Vector3(xc, top, W3PanelZ1), false);
        // short steel lining at the glass, then a strongly splayed reveal (no deep narrow niche)
        BoxWorld("Lining_Sill", w, m["frame"], new Vector3(xa, W3NearY0 - .04f, W3NearZ0 - .04f), new Vector3(W3XGlassEnd, W3NearY0, W3NearZ1 + .04f), false);
        BoxWorld("Lining_Head", w, m["frame"], new Vector3(xa, W3NearY1, W3NearZ0 - .04f), new Vector3(W3XGlassEnd, W3NearY1 + .04f, W3NearZ1 + .04f), false);
        BoxWorld("Lining_Jamb_South", w, m["frame"], new Vector3(xa, W3NearY0, W3NearZ0 - .04f), new Vector3(W3XGlassEnd, W3NearY1, W3NearZ0), false);
        BoxWorld("Lining_Jamb_North", w, m["frame"], new Vector3(xa, W3NearY0, W3NearZ1), new Vector3(W3XGlassEnd, W3NearY1, W3NearZ1 + .04f), false);
        var rev = new GameObject("Reveal_Splayed (opens toward the containment room)"); rev.transform.SetParent(w, false);
        rev.AddComponent<MeshFilter>().sharedMesh = MeshAsset("C3C_Window_SplayedReveal", RevealMeshV3);
        rev.AddComponent<MeshRenderer>().sharedMaterial = m["dark"];   // dark matte reveal recedes: no bright "box" around the view
        var glassMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/LAB/Materials/M_Glass.mat");
        BoxWorld("Glass_Pane_Inner", w, glassMat, new Vector3(.200f, W3NearY0, W3NearZ0), new Vector3(.212f, W3NearY1, W3NearZ1), false);
        BoxWorld("Glass_Pane_Outer", w, glassMat, new Vector3(.262f, W3NearY0, W3NearZ0), new Vector3(.274f, W3NearY1, W3NearZ1), false);
        var blocker = new GameObject("GlassBlocker (solid collider, blocks rays)"); blocker.transform.SetParent(w, false);
        var bc = blocker.AddComponent<BoxCollider>();
        bc.center = new Vector3(.24f, (W3NearY0 + W3NearY1) * .5f, (W3NearZ0 + W3NearZ1) * .5f);
        bc.size = new Vector3(.11f, W3NearY1 - W3NearY0, W3NearZ1 - W3NearZ0);
        // operator-side reinforced frame: heavy top beam, side lips, nosing over the counter, bolts, corner brackets
        float lx0 = xa - .04f, lx1 = xa, Pt = .16f, Ps = .08f;
        BoxWorld("Frame_TopBeam", w, m["frame"], new Vector3(lx0, W3NearY1, W3NearZ0 - Ps), new Vector3(lx1, W3NearY1 + Pt, W3NearZ1 + Ps), false);
        BoxWorld("Frame_Side_South", w, m["frame"], new Vector3(lx0, CounterTop, W3NearZ0 - Ps), new Vector3(lx1, W3NearY1, W3NearZ0), false);
        BoxWorld("Frame_Side_North", w, m["frame"], new Vector3(lx0, CounterTop, W3NearZ1), new Vector3(lx1, W3NearY1, W3NearZ1 + Ps), false);
        BoxWorld("Frame_Nosing (over the counter)", w, m["frame"], new Vector3(lx0, CounterTop, W3NearZ0), new Vector3(lx1, W3NearY0, W3NearZ1), false);
        BoxWorld("Frame_TopBeam_Rib", w, m["accentDark"], new Vector3(lx0 - .015f, W3NearY1 + .11f, W3NearZ0 - Ps), new Vector3(lx0, W3NearY1 + .13f, W3NearZ1 + Ps), false);
        for (int i = 0; i < 9; i++)
        {
            float z = Mathf.Lerp(W3NearZ0 + .04f, W3NearZ1 - .04f, i / 8f);
            BoxWorld("Bolt_Top_" + i, w, m["accentDark"], new Vector3(lx0 - .012f, W3NearY1 + .04f, z - .02f), new Vector3(lx0, W3NearY1 + .08f, z + .02f), false);
        }
        for (int i = 0; i < 6; i++)
        {
            float y = Mathf.Lerp(W3NearY0 + .10f, W3NearY1 - .10f, i / 5f);
            BoxWorld("Bolt_South_" + i, w, m["accentDark"], new Vector3(lx0 - .012f, y - .02f, W3NearZ0 - .06f), new Vector3(lx0, y + .02f, W3NearZ0 - .02f), false);
            BoxWorld("Bolt_North_" + i, w, m["accentDark"], new Vector3(lx0 - .012f, y - .02f, W3NearZ1 + .02f), new Vector3(lx0, y + .02f, W3NearZ1 + .06f), false);
        }
        foreach (var (n, z, s) in new[] { ("South", W3NearZ0, 1f), ("North", W3NearZ1, -1f) })
        {
            var g = BoxWorld("Bracket_Top" + n, w, m["frame"], new Vector3(lx0 - .02f, W3NearY1 - .10f, z - .04f), new Vector3(lx0, W3NearY1, z + .04f), false);
            g.rotation = Quaternion.Euler(s * 45f, 0, 0); g.localScale = new Vector3(.02f, .20f, .05f);
            g.position = new Vector3(lx0 - .01f, W3NearY1 - .05f, z + s * .05f);
        }
        // containment-side frame
        float ox0 = xd, ox1 = xd + .03f;
        BoxWorld("Lip_Containment_Bottom", w, m["frame"], new Vector3(ox0, W3FarY0 - .12f, W3FarZ0 - .02f), new Vector3(ox1, W3FarY0, W3FarZ1 + .02f), false);
        BoxWorld("Lip_Containment_Top", w, m["frame"], new Vector3(ox0, W3FarY1, W3FarZ0 - .02f), new Vector3(ox1, 3.05f, W3FarZ1 + .02f), false);
        BoxWorld("Lip_Containment_South", w, m["frame"], new Vector3(ox0, W3FarY0, W3FarZ0 - .02f), new Vector3(ox1, W3FarY1, W3FarZ0), false);
        BoxWorld("Lip_Containment_North", w, m["frame"], new Vector3(ox0, W3FarY0, W3FarZ1), new Vector3(ox1, W3FarY1, W3FarZ1 + .02f), false);
        for (int i = 0; i < 9; i++)
        {
            float z = Mathf.Lerp(W3FarZ0 + .05f, W3FarZ1 - .05f, i / 8f);
            BoxWorld("BoltC_B" + i, w, m["accentDark"], new Vector3(ox1, W3FarY0 - .08f, z - .02f), new Vector3(ox1 + .012f, W3FarY0 - .04f, z + .02f), false);
        }
        L($"window v3: operator side {W3NearZ1 - W3NearZ0:F2} × {W3NearY1 - W3NearY0:F2} m (sill {W3NearY0:F2}, head {W3NearY1:F2}); containment side {W3FarZ1 - W3FarZ0:F2} × {W3FarY1 - W3FarY0:F2} m; glass at x {.20f:F2}–{.27f:F2}");
        return w;
    }

    static void RevealMeshV3(Mesh mesh)
    {
        Vector3 N(float y, float z) => new Vector3(W3XGlassEnd, y, z);
        Vector3 F(float y, float z) => new Vector3(W3XLab, y, z);
        var quads = new[]
        {
            new[] { N(W3NearY0, W3NearZ0), F(W3FarY0, W3FarZ0), F(W3FarY0, W3FarZ1), N(W3NearY0, W3NearZ1) },
            new[] { N(W3NearY1, W3NearZ1), F(W3FarY1, W3FarZ1), F(W3FarY1, W3FarZ0), N(W3NearY1, W3NearZ0) },
            new[] { N(W3NearY1, W3NearZ0), F(W3FarY1, W3FarZ0), F(W3FarY0, W3FarZ0), N(W3NearY0, W3NearZ0) },
            new[] { N(W3NearY0, W3NearZ1), F(W3FarY0, W3FarZ1), F(W3FarY1, W3FarZ1), N(W3NearY1, W3NearZ1) },
        };
        var v = new List<Vector3>(); var t = new List<int>();
        foreach (var q in quads)
            foreach (bool flip in new[] { false, true })
            {
                int b = v.Count; v.AddRange(q);
                t.AddRange(flip ? new[] { b, b + 2, b + 1, b, b + 3, b + 2 } : new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
            }
        mesh.SetVertices(v); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
    }

    /// <summary>One-off tweak on an already applied revision C: dark matte splayed reveal (same as the builder now does).</summary>
    public static string DarkRevealC()
    {
        var scene = SceneManager.GetActiveScene();
        var lab = scene.GetRootGameObjects().First(g => g.name == "LabRoot");
        var r = lab.transform.Find(LayoutRootName + "/ControlRoom_Cycle3/" + WindowV3Name + "/Reveal_Splayed (opens toward the containment room)");
        if (!r) return "reveal not found";
        r.GetComponent<MeshRenderer>().sharedMaterial = Materials()["dark"];
        EditorSceneManager.MarkSceneDirty(scene);
        return "reveal material = M_C3_Blockout_Dark; saved=" + EditorSceneManager.SaveScene(scene);
    }

    // =====================================================================================
    static Vector3 CButtonStandSpot() => CCenterFloor + CReleasePostLocal + Quaternion.Euler(0, -35f, 0) * new Vector3(-.50f, 0, 0);

    static void BuildGuidesC(Transform root, Dictionary<string, Material> m, CShells sh)
    {
        var c = CCenterFloor; float frontX = c.x - CPostX - .10f;
        Floor("GuideC_FrontWorkZone (window wall → frame)", root, m["guideGreen"], new Vector3(W3XLab + .05f, 0, c.z - CPostZ), new Vector3(frontX, 0, c.z + CPostZ));
        Floor("GuideC_SlideTravel (+Z, inside the parking bay)", root, m["guideYellow"], new Vector3(c.x - .55f, 0, c.z + CPostZ + .07f), new Vector3(c.x + .55f, 0, c.z + CBayEndZ + .06f));
        Floor("GuideC_SideClearance (+0.8 m beyond the bay)", root, m["ghost"], new Vector3(c.x - .55f, 0, c.z + CBayEndZ + .08f), new Vector3(c.x + .55f, 0, c.z + CBayEndZ + .88f));
        Floor("GuideC_RightSide_ApproachKeepFree", root, m["guideBlue"], new Vector3(W3XLab + .30f, 0, c.z - 2.10f), new Vector3(c.x + .40f, 0, c.z - .84f));
        var ghost = Child("GuideC_Carriage_Open (ghost, +" + CTravel.ToString("F2") + " m)", root);
        ghost.position = c + new Vector3(0, 0, CTravel);
        MeshObject("Ghost_Shell", ghost, sh.ghost, m["ghost"], new Vector3(0, CCenterY, 0));
        void Chevron(string n, Vector3 p, float size, float y)
        {
            var g = Child(n, root); g.position = new Vector3(p.x, y, p.z);
            BoxRot("A", g, m["arrow"], new Vector3(-size * .35f, 0, 0), new Vector3(size * .9f, .012f, .07f), new Vector3(0, -45f, 0));
            BoxRot("B", g, m["arrow"], new Vector3(size * .35f, 0, 0), new Vector3(size * .9f, .012f, .07f), new Vector3(0, 45f, 0));
            foreach (Transform t in g) t.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }
        Chevron("GuideC_Arrow_Floor_1", c + new Vector3(-.80f, 0, .95f), .40f, .02f);
        Chevron("GuideC_Arrow_Floor_2", c + new Vector3(-.80f, 0, 1.45f), .40f, .02f);
        Chevron("GuideC_Arrow_OverHeader", c + new Vector3(0, 0, 1.15f), .55f, CHeaderY + .32f);
        var bp = CButtonStandSpot();
        Floor("GuideC_ReleaseButtonStandSpot", root, m["guideGreen"], bp - new Vector3(.22f, 0, .22f), bp + new Vector3(.22f, 0, .22f));
        Strip("GuideC_Route_ToButton", root, m["guideBlue"], new Vector3(1.75f, 0, 6.35f), bp, .32f);
    }

    // =====================================================================================
    static string VerifyRevisionC()
    {
        var sb = new StringBuilder(); int pass = 0, fail = 0;
        void Check(bool ok, string label) { if (ok) pass++; else fail++; sb.AppendLine((ok ? "PASS " : "FAIL ") + label); }
        void Note(string s) => sb.AppendLine("     " + s);
        var scene = SceneManager.GetActiveScene();
        var lab = scene.GetRootGameObjects().First(g => g.name == "LabRoot");
        var root = lab.transform.Find(LayoutRootName); var archive = lab.transform.Find(ArchiveName);
        Physics.SyncTransforms();
        Check(archive && !archive.gameObject.activeSelf, "archive inactive (nothing deleted)");
        Note("archived top-level objects: " + archive.GetComponentsInChildren<Transform>(true).Count(t => t.parent && t.parent.parent == archive));
        var pil = archive.Find("From_Stage1c_WallPilasters (original modules)");
        Check(pil && pil.childCount == 4, "4 original wall pilasters kept in the archive");
        Check(archive.Find("From_Stage1b_VerticalBlockout/" + VerticalName) && archive.Find("From_Stage1_HorizontalCapsulePrototype/" + HorizontalName), "revision-B capsule and the horizontal prototype kept in the archive");
        var control = lab.transform.Find(ControlRoomName);
        var monitors = control.GetComponentsInChildren<MeshFilter>(false).Where(f => f.sharedMesh && f.sharedMesh.name.StartsWith("Computer")).ToArray();
        Check(monitors.Length == 1 && monitors[0].name == "Computer_3", "exactly one working monitor (Computer_3)");
        Check(control.GetComponentsInChildren<Transform>(false).Count(t => t.name.StartsWith("Chair")) == 1, "one chair in the control room");
        var win = root.Find("ControlRoom_Cycle3/" + WindowV3Name);
        var blocker = win.GetComponentsInChildren<BoxCollider>(true).First(x => x.name.StartsWith("GlassBlocker"));
        Check(blocker.enabled && !blocker.isTrigger, "solid glass blocker in window v3");
        Check(W3NearZ1 - W3NearZ0 >= 2.0f && W3NearZ1 - W3NearZ0 <= 2.2f, $"clear window width {W3NearZ1 - W3NearZ0:F2} m on the operator side (target 2.0–2.2)");
        Note($"operator side {W3NearZ1 - W3NearZ0:F2} × {W3NearY1 - W3NearY0:F2} m, sill {W3NearY0:F2} (counter {CounterTop:F2}); containment side {W3FarZ1 - W3FarZ0:F2} × {W3FarY1 - W3FarY0:F2} m; straight reveal depth only {W3XGlassEnd - W3XControl:F2} m, then splayed");
        // gaps: the wall stays closed around the window (rays at many heights just outside the frame hit wall colliders)
        int holes = 0;
        foreach (float z in new[] { W3PanelZ0 + .02f, W3NearZ0 - .05f, W3NearZ1 + .05f, W3PanelZ1 - .02f })
            foreach (float y in new[] { .3f, 1.0f, 2.0f, 2.95f })
            {
                bool inOpen = z > W3NearZ0 && z < W3NearZ1 && y > W3NearY0 && y < W3NearY1; if (inOpen) continue;
                if (!Physics.Raycast(new Vector3(.12f, y, z), Vector3.right, 1.2f, ~0, QueryTriggerInteraction.Ignore)) holes++;
            }
        Check(holes == 0, "wall closed around the widened window (no see-through gaps where the pilasters were)" + (holes > 0 ? $": {holes} open rays" : ""));

        var inst = root.Find("ContainmentRoom_Cycle3/" + VerticalCName);
        var car = inst.Cast<Transform>().First(t => t.name.StartsWith(CarriageCPrefix));
        var fixedT = inst.Find("Fixed_BaseAndFrame (static)");
        var anchor = inst.Cast<Transform>().First(t => t.name.StartsWith("ShardAnchor"));
        Check(!car.IsChildOf(fixedT) && !fixedT.IsChildOf(car) && !anchor.IsChildOf(car), "whole outer capsule is the moving object; pedestal + shard are fixed (not children of the carriage)");
        Check(car.GetComponentsInChildren<Transform>().All(t => !t.name.Contains("Slot")), "no slot / shoe cut-out in any moving part");
        Check(Vector3.Angle(car.up, Vector3.up) < .1f, "capsule long axis vertical");
        Check(CShellH >= 1.7f && CShellH <= 2.0f && CShellW >= .8f && CShellW <= 1.0f && CShellD >= .65f && CShellD <= .85f, $"capsule {CShellH:F2} H × {CShellW:F2} W × {CShellD:F2} D m (spec 1.7–2.0 × 0.8–1.0 × 0.65–0.85)");
        Check(anchor.position.y >= 1.25f && anchor.position.y <= 1.45f, $"shard at chest height {anchor.position.y:F2} m on the fixed pedestal");
        // the open state: carriage clear of the shard (trailing edge beyond the pedestal + margin)
        float trailingEdge = CTravel - CShellW * .5f;
        Check(trailingEdge >= .40f, $"open state: capsule trailing edge {trailingEdge:F2} m past the pedestal axis — shard exposed and reachable");

        // operator visibility of the closed capsule (cowl to top cap) + shard; monitor and front posts
        Vector3 eye = OperatorPoint + Vector3.up * 1.62f;
        bool InRect(Vector3 a0, Vector3 b0, float x, float y0, float y1, float z0, float z1) { var d = b0 - a0; float t = (x - a0.x) / d.x; var q = a0 + d * t; return q.y > y0 && q.y < y1 && q.z > z0 && q.z < z1; }
        var pts = new List<Vector3>();
        foreach (float y in new[] { .62f, .80f, 1.00f, 1.25f, 1.50f, 1.75f, 2.00f, 2.20f, 2.36f })
        {
            float r = CRadiusAt(y);
            foreach (float k in new[] { -.85f, -.4f, 0f, .4f, .85f })
                pts.Add(inst.TransformPoint(new Vector3(-Mathf.Sqrt(Mathf.Max(0, 1 - k * k)) * r * CShellD * .5f * .98f, y, k * r * CShellW * .5f)));
        }
        pts.Add(anchor.position);
        int seen = 0, monitorHits = 0, frameHits = 0;
        foreach (var p in pts)
        {
            bool open = InRect(eye, p, W3XControl, W3NearY0, W3NearY1, W3NearZ0, W3NearZ1) && InRect(eye, p, W3XGlassEnd, W3NearY0, W3NearY1, W3NearZ0, W3NearZ1) && InRect(eye, p, W3XLab, W3FarY0, W3FarY1, W3FarZ0, W3FarZ1);
            var d = p - eye; var hits = Physics.RaycastAll(eye, d.normalized, d.magnitude - .03f, ~0, QueryTriggerInteraction.Ignore);
            if (hits.Any(h => h.collider.name.StartsWith("Computer"))) monitorHits++;
            bool blocked = hits.Any(h => !h.collider.transform.IsChildOf(inst) && h.collider != blocker);
            if (open && !blocked) seen++;
        }
        // front posts: angular gap between each post and the capsule silhouette as seen from the operator
        foreach (var post in fixedT.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("Post_Front")))
        {
            var pc = post.position; var pz = pc.z; var capEdge = CCenterFloor.z + Mathf.Sign(pz - CCenterFloor.z) * CShellW * .5f;
            var toPost = new Vector2(pc.x - eye.x, pz - eye.z); var toEdge = new Vector2(CCenterFloor.x - CShellD * .5f - eye.x, capEdge - eye.z);
            float angPost = Mathf.Atan2(toPost.y, toPost.x) * Mathf.Rad2Deg, angEdge = Mathf.Atan2(toEdge.y, toEdge.x) * Mathf.Rad2Deg;
            bool outside = Mathf.Sign(angPost - angEdge) == Mathf.Sign(pz - CCenterFloor.z) || Mathf.Abs(angPost - angEdge) < .01f;
            if (!outside) frameHits++;
        }
        Note($"operator eye {eye}: {seen}/{pts.Count} closed-capsule samples visible (y 0.62–2.36 + shard); monitor hits {monitorHits}; front posts inside the capsule silhouette: {frameHits}");
        Check(seen == pts.Count, "whole capsule and shard visible from the work position");
        Check(monitorHits == 0, "monitor does not cover the installation");
        Check(frameHits == 0, "front frame posts stay outside the capsule silhouette (no vertical bars across the capsule)");
        var openC = CCenterFloor + new Vector3(0, CCenterY, CTravel);
        Check(InRect(eye, openC, W3XControl, W3NearY0, W3NearY1, W3NearZ0, W3NearZ1) && InRect(eye, openC, W3XLab, W3FarY0, W3FarY1, W3FarZ0, W3FarZ1), "open (slid-left) capsule still inside the window view");
        float angSize = 2f * Mathf.Atan(CShellH * .5f / Vector3.Distance(eye, CCenterFloor + Vector3.up * CCenterY + Vector3.left * CShellD * .5f)) * Mathf.Rad2Deg;
        Note($"capsule angular height from the work position ≈ {angSize:F1}° (revision B ≈ 27.8°)");
        var button = inst.GetComponentsInChildren<Transform>().First(t => t.name.StartsWith("ReleaseButton")).position;
        Check(Physics.Raycast(eye, (button - eye).normalized, out var bh, (button - eye).magnitude, ~0, QueryTriggerInteraction.Ignore) && bh.collider == blocker, "ray from the control room toward the release button stops on the glass");
        Check(button.y >= 1.0f && button.y <= 1.2f, $"release button height {button.y:F2} m");
        Vector3 eyeEntry = new Vector3(-6.0f, 1.62f, 6.3f);
        Check(InRect(eyeEntry, CCenterFloor + Vector3.up * CCenterY, W3XControl, W3NearY0, W3NearY1, W3NearZ0, W3NearZ1), "capsule visible when entering the control room");

        bool Foreign(Collider x) => !x.transform.IsChildOf(inst);
        float frontFace = Mathf.Min(inst.GetComponentsInChildren<BoxCollider>().Min(x => x.bounds.min.x), inst.GetComponentsInChildren<Renderer>().Min(r => r.bounds.min.x));
        float frontDepth = frontFace - W3XLab;
        var front = Physics.OverlapBox(new Vector3((W3XLab + frontFace) * .5f, 1.0f, CCenterFloor.z), new Vector3(frontDepth * .5f - .03f, .85f, CPostZ), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore).Where(Foreign).ToArray();
        Check(frontDepth >= 1f && front.Length == 0, $"≥ 1 m free in front of the installation ({frontDepth:F2} m)");
        var bay = Physics.OverlapBox(CCenterFloor + new Vector3(0, 1.3f, (CPostZ + CBayEndZ) * .5f), new Vector3(CPostX - .05f, 1.1f, (CBayEndZ - CPostZ) * .5f - .06f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore).Where(Foreign).ToArray();
        Check(bay.Length == 0, $"slide path / parking bay ({CTravel:F2} m, left from the window) free of foreign colliders");
        var side = Physics.OverlapBox(CCenterFloor + new Vector3(0, 1.0f, CBayEndZ + .48f), new Vector3(.55f, .9f, .40f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore).Where(Foreign).ToArray();
        Check(side.Length == 0, "0.8 m free beyond the parking bay");
        var right = Physics.OverlapBox(new Vector3((W3XLab + .30f + CCenterFloor.x + .40f) * .5f, 1.0f, CCenterFloor.z - 1.47f), new Vector3((CCenterFloor.x + .40f - W3XLab - .30f) * .5f, .85f, .63f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)
            .Where(x => Foreign(x) && !x.name.StartsWith("ReleasePost")).ToArray();
        Note($"right-side approach zone (x {W3XLab + .30f:F2}–{CCenterFloor.x + .40f:F2}, z {CCenterFloor.z - 2.10f:F2}–{CCenterFloor.z - .84f:F2}); foreign colliders: {string.Join(", ", right.Select(x => x.name))}");
        Check(right.Length == 0, "right side (player route, release button) stays free");
        Note($"gap behind the installation to the east counter: {3.845f - (CCenterFloor.x + .72f):F2} m (service side)");
        var bp = CButtonStandSpot();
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
        var guides = scene.GetRootGameObjects().FirstOrDefault(x => x.name == GuidesName);
        Check(guides && guides.CompareTag("EditorOnly") && !inst.GetComponentsInChildren<Transform>(true).Any(t => t.name.StartsWith("Guide")), "ghost / arrows / zones only under the EditorOnly guides root");
        Check(UnityEngine.Object.FindObjectsByType<Unity.XR.CoreUtils.XROrigin>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 1, "single XR Origin (rig untouched)");
        sb.Insert(0, $"Cycle 3 stage 1 (revision C) verification — PASS {pass} / FAIL {fail}\n");
        return sb.ToString();
    }
}
#endif
