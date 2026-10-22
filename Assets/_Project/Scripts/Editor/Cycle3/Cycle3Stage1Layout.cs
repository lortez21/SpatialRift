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
/// Cycle 3 — stage 1 (layout only, no gameplay). Editor tool that:
///  • archives surplus decor of the control room and the containment room into ONE inactive group
///    (nothing is deleted; every move is recorded in a manifest and can be restored);
///  • replaces the small control-room window module with a taller reinforced observation window
///    assembled from separate wall / frame / glass parts (the original module is archived, not stretched);
///  • adds a grey block-out of the horizontal capsule installation (fixed housing, inner capsule, rails,
///    clamps, release-button post) and Editor-only floor guides for the work zone, slide clearance and route.
/// It does not touch the XR rig, transitions, cycles 1–2, the portal or any other room.
/// Apply is idempotent (refuses when the layout root exists); Restore returns the scene to the pre-stage state.
/// </summary>
public static partial class Cycle3Stage1Layout
{
    public const string ScenePath = "Assets/_Project/Scenes/Maingame_MR.unity";
    const string ControlRoomName = "Room_Tomograph_Control (головоломка3)";
    const string ContainmentRoomName = "Room_Laboratory";
    public const string LayoutRootName = "Sector3_CapsuleSector (cycle 3 layout)";
    public const string ArchiveName = "Sector3_ArchivedDecor (stage 1, inactive)";
    public const string GuidesName = "Sector3_BlockoutGuides (EditorOnly)";
    const string MaterialDir = "Assets/_Project/Cycle3/Materials";
    const string ManifestPath = "Assets/_Project/Cycle3/Layout/Stage1_ArchiveManifest.json";

    // ---- layout constants (world metres; the lab is axis-aligned here) ----
    // Shared wall between the control room (x < 0.16) and the containment room (x > 1.06).
    public const float WallX = .608f, WallHalfThickness = .45f;
    public const float ModuleZMin = 6.777f, ModuleZMax = 8.777f;          // the replaced 2 m window module
    public const float OpenZMin = 6.90f, OpenZMax = 8.66f;                 // clear glass opening (was 6.91–8.64)
    public const float OpenYMin = 1.29f, OpenYMax = 2.70f;                 // was 1.285–2.115 (0.83 m tall); sill kept above the desk top (1.16 m)
    const float FrameProfile = .07f, LipProfile = .12f, LipDepth = .03f, WallHeight = 3.2f;
    // Capsule installation (long axis along z = parallel to the window).
    public static readonly Vector3 CapsuleCenterFloor = new Vector3(3.00f, 0f, 7.78f);
    public const float CapsuleLength = 2.10f, CapsuleDepth = .85f, CapsuleAxisHeight = 1.25f, HousingDiameter = .66f;
    public const float InnerDiameter = .48f, InnerLength = 1.60f, SlideTravel = .95f;
    public static readonly Vector3 OperatorPoint = new Vector3(-1.20f, 0f, 7.95f);   // monitor at the left, window straight ahead
    public static readonly Vector3 ContainmentDoorPoint = new Vector3(-.10f, 0f, 3.33f);
    public static readonly Vector3 ReleasePostLocal = new Vector3(-.62f, 0f, -.80f); // front (-x) right (-z)

    static readonly string[] ControlRoomArchive =
    {
        // second / third monitors (with their keyboards) and the clutter on every desk
        "Computer_1", "Computer_2",
        "Pf_Binder_Blue (2)", "Pf_Binder_Black", "Pf_Binder_Red (1)", "Pf_Scale (2)", "Pf_Flask_Holder (2)",
        "Pf_Bio_Scanner (1)", "Pf_Flask_Holder",
        "Pf_Pipette_Multy", "Pf_Jet_Injector", "Pf_Flask_05", "Pf_Scale (1)",
        "Pf_Pipette", "Pf_Microscope", "Pf_Flask_04 (1)", "Pf_Pipette_Multy (1)", "Pf_Flask_Holder (3)",
        "Furniture/Pf_Binder_Black",
        // keep one chair (Chair_1 at the north desk, outside the route)
        "Chair_2", "Chair_3",
    };
    static readonly string[] ContainmentArchive =
    {
        "Computer_3 (1)", "Computer_3 (2)",
        "Pf_Binder_Blue (1)", "Pf_Binder_Red", "Pf_Binder_Red (1)",
        "Pf_Microscope", "Pf_Microscope (1)", "Pf_Microscope (2)",
        "Pf_Pipette_Multy", "Pf_Pipette_Multy (1)", "Pf_Pipette_Multy (2)", "Pf_Pipette", "Pf_Pipette (1)",
        "Pf_Scale (1)", "Pf_Centrifuge (1)", "Pf_Jet_Injector", "Pf_Autoclave (1)",
        "Pf_Wireless_Microscope", "Pf_Wireless_Microscope (1)",
        "Pf_Flask_Holder", "Pf_Flask_Holder (1)", "Pf_Flask_Holder (2)", "Pf_Flask_Holder (3)", "Pf_Flask_Holder (4)", "Pf_Flask_Holder (5)",
        "Pf_Flask_01", "Pf_Flask_03 (1)", "Pf_Flask_05", "Pf_Flask_04", "Pf_Flask_04 (1)", "Pf_Flask_05 (1)", "Pf_Flask_05 (2)",
        "Chair_01", "Chair_02", "Chair_03", "Chair_04", "Chair_05",
        "Pf_Trash_Can (1)", "Pf_Trash_Can (2)",
    };
    static readonly string[] WindowArchive = { "RTC_Walls/Pf_Wall_Window (1)" };

    [Serializable] class Entry { public string group, name, originalPath, parentId, objectId; public int sibling; public Vector3 localPosition, localScale; public Quaternion localRotation; public bool active; }
    [Serializable] class Manifest { public string created, scene; public List<Entry> entries = new List<Entry>(); }

    static StringBuilder log;
    static void L(string s) { log.AppendLine(s); }

    // =====================================================================================
    public static string Apply()
    {
        log = new StringBuilder();
        if (EditorApplication.isPlaying) return "REFUSED: playing";
        var scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath) return "REFUSED: open " + ScenePath + " (active " + scene.path + ")";
        var lab = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "LabRoot");
        if (!lab) return "REFUSED: LabRoot missing";
        if (lab.transform.Find(LayoutRootName) || lab.transform.Find(ArchiveName)) return "ALREADY APPLIED (layout root exists) — use C3Restore first";
        var control = lab.transform.Find(ControlRoomName);
        var containment = lab.transform.Find(ContainmentRoomName);
        if (!control || !containment) return "REFUSED: rooms not found";

        // ---- collect archive targets -------------------------------------------------------
        var targets = new List<(string group, Transform t)>();
        void Collect(string group, Transform room, IEnumerable<string> names)
        {
            foreach (var n in names)
            {
                var t = room.Find(n);
                if (!t) { L("  missing (skipped): " + room.name + "/" + n); continue; }
                if (targets.Any(x => x.t == t)) continue;
                targets.Add((group, t));
            }
        }
        Collect("From_ControlRoom", control, ControlRoomArchive);
        Collect("From_ContainmentRoom", containment, ContainmentArchive);
        Collect("From_ObservationWindow", control, WindowArchive);

        // ---- references from the rest of the scene into the archived objects ----------------
        var archivedSet = new HashSet<Transform>(targets.SelectMany(x => x.t.GetComponentsInChildren<Transform>(true)));
        var refs = ExternalReferences(scene, archivedSet);
        L("external serialized references into archived objects: " + refs.Count);
        foreach (var r in refs.Take(20)) L("  " + r);

        // ---- archive (inactive group, original poses recorded) ------------------------------
        var manifest = new Manifest { created = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), scene = ScenePath };
        var archive = new GameObject(ArchiveName);
        archive.transform.SetParent(lab.transform, false);
        var groups = new Dictionary<string, Transform>();
        foreach (var (group, t) in targets)
        {
            if (!groups.TryGetValue(group, out var g))
            { g = new GameObject(group).transform; g.SetParent(archive.transform, false); groups[group] = g; }
            manifest.entries.Add(new Entry
            {
                group = group, name = t.name, originalPath = PathOf(t),
                parentId = GlobalObjectId.GetGlobalObjectIdSlow(t.parent.gameObject).ToString(),
                objectId = GlobalObjectId.GetGlobalObjectIdSlow(t.gameObject).ToString(),
                sibling = t.GetSiblingIndex(), localPosition = t.localPosition, localRotation = t.localRotation, localScale = t.localScale, active = t.gameObject.activeSelf
            });
            t.SetParent(g, true);
        }
        archive.SetActive(false);
        L($"archived {manifest.entries.Count} objects into LabRoot/{ArchiveName} (inactive)");

        // ---- new layout ---------------------------------------------------------------------
        var mats = Materials();
        var root = new GameObject(LayoutRootName).transform; root.SetParent(lab.transform, false);
        root.position = Vector3.zero; root.rotation = Quaternion.identity;
        var controlRoot = Child("ControlRoom_Cycle3", root);
        var containmentRoot = Child("ContainmentRoom_Cycle3", root);
        BuildWindow(controlRoot, mats);
        var op = Child("OperatorWorkPoint (floor)", controlRoot); op.position = OperatorPoint;
        op.rotation = Quaternion.LookRotation(Flat(new Vector3(WallX, 0, (OpenZMin + OpenZMax) * .5f) - OperatorPoint), Vector3.up);
        BuildCapsule(containmentRoot, mats);
        var approach = Child("ContainmentApproachPoint (floor)", containmentRoot); approach.position = ContainmentDoorPoint;
        approach.rotation = Quaternion.LookRotation(Flat(CapsuleCenterFloor - ContainmentDoorPoint), Vector3.up);

        // ---- Editor-only guides (stripped from player builds by the EditorOnly tag) ----------
        var guides = new GameObject(GuidesName) { tag = "EditorOnly" };
        BuildGuides(guides.transform, mats);

        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        WriteManifest(manifest);
        L("scene saved=" + saved + "; manifest " + ManifestPath);
        return log.ToString();
    }

    // =====================================================================================
    public static string Restore()
    {
        log = new StringBuilder();
        if (EditorApplication.isPlaying) return "REFUSED: playing";
        var scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath) return "REFUSED: open " + ScenePath;
        var lab = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "LabRoot");
        var full = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ManifestPath));
        if (!File.Exists(full)) return "REFUSED: manifest missing";
        var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(full));
        int restored = 0;
        // undo in reverse archive order so every recorded sibling index is valid again (exact hierarchy order)
        foreach (var e in Enumerable.Reverse(manifest.entries))
        {
            GlobalObjectId.TryParse(e.objectId, out var oid); GlobalObjectId.TryParse(e.parentId, out var pid);
            var go = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(oid) as GameObject;
            var parent = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(pid) as GameObject;
            if (!go || !parent) { L("  cannot resolve " + e.originalPath); continue; }
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = e.localPosition; go.transform.localRotation = e.localRotation; go.transform.localScale = e.localScale;
            go.transform.SetSiblingIndex(Mathf.Min(e.sibling, parent.transform.childCount - 1));
            go.SetActive(e.active); restored++;
        }
        foreach (var n in new[] { LayoutRootName, ArchiveName })
        { var t = lab ? lab.transform.Find(n) : null; if (t) UnityEngine.Object.DestroyImmediate(t.gameObject); }
        var g = scene.GetRootGameObjects().FirstOrDefault(x => x.name == GuidesName); if (g) UnityEngine.Object.DestroyImmediate(g);
        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        L($"restored {restored}/{manifest.entries.Count}; layout removed; saved={saved}");
        return log.ToString();
    }

    // =====================================================================================
    static void BuildWindow(Transform parent, Dictionary<string, Material> m)
    {
        var w = Child("ObservationWindow_Large (replaces Pf_Wall_Window (1))", parent);
        float x0 = WallX - WallHalfThickness, x1 = WallX + WallHalfThickness, depth = x1 - x0;
        float fz0 = OpenZMin - FrameProfile, fz1 = OpenZMax + FrameProfile, fy0 = OpenYMin - FrameProfile, fy1 = OpenYMax + FrameProfile;
        // wall infill around the opening (same footprint and thickness as the original 2 m module)
        BoxWorld("Wall_Lower", w, m["wall"], new Vector3(x0, 0, ModuleZMin), new Vector3(x1, fy0, ModuleZMax), true);
        BoxWorld("Wall_Upper", w, m["wallTop"], new Vector3(x0, fy1, ModuleZMin), new Vector3(x1, WallHeight, ModuleZMax), true);
        BoxWorld("Wall_Side_South", w, m["wall"], new Vector3(x0, fy0, ModuleZMin), new Vector3(x1, fy1, fz0), true);
        BoxWorld("Wall_Side_North", w, m["wall"], new Vector3(x0, fy0, fz1), new Vector3(x1, fy1, ModuleZMax), true);
        // deep steel jamb lining (reinforced frame through the full wall thickness)
        float e = .015f;
        BoxWorld("Frame_Sill", w, m["frame"], new Vector3(x0 - e, fy0, fz0), new Vector3(x1 + e, OpenYMin, fz1), false);
        BoxWorld("Frame_Head", w, m["frame"], new Vector3(x0 - e, OpenYMax, fz0), new Vector3(x1 + e, fy1, fz1), false);
        BoxWorld("Frame_Jamb_South", w, m["frame"], new Vector3(x0 - e, OpenYMin, fz0), new Vector3(x1 + e, OpenYMax, OpenZMin), false);
        BoxWorld("Frame_Jamb_North", w, m["frame"], new Vector3(x0 - e, OpenYMin, OpenZMax), new Vector3(x1 + e, OpenYMax, fz1), false);
        // raised face lips on both sides (thick border, not a stretched texture)
        foreach (var (side, xs) in new[] { ("Control", x0 - e - LipDepth), ("Containment", x1 + e) })
        {
            float xa = xs, xb = xs + LipDepth, lz0 = fz0 - (LipProfile - FrameProfile), lz1 = fz1 + (LipProfile - FrameProfile), ly0 = fy0 - (LipProfile - FrameProfile), ly1 = fy1 + (LipProfile - FrameProfile);
            BoxWorld("Lip_" + side + "_Bottom", w, m["frame"], new Vector3(xa, ly0, lz0), new Vector3(xb, OpenYMin, lz1), false);
            BoxWorld("Lip_" + side + "_Top", w, m["frame"], new Vector3(xa, OpenYMax, lz0), new Vector3(xb, ly1, lz1), false);
            BoxWorld("Lip_" + side + "_South", w, m["frame"], new Vector3(xa, OpenYMin, lz0), new Vector3(xb, OpenYMax, OpenZMin), false);
            BoxWorld("Lip_" + side + "_North", w, m["frame"], new Vector3(xa, OpenYMin, OpenZMax), new Vector3(xb, OpenYMax, lz1), false);
            // bolt strips (reinforcement) along the top and bottom lips
            for (int i = 0; i < 6; i++)
            {
                float z = Mathf.Lerp(OpenZMin + .1f, OpenZMax - .1f, i / 5f);
                float bx = side == "Control" ? xa - .012f : xb;
                BoxWorld("Bolt_" + side + "_B" + i, w, m["accentDark"], new Vector3(bx, ly0 + .03f, z - .02f), new Vector3(bx + .012f, ly0 + .07f, z + .02f), false);
                BoxWorld("Bolt_" + side + "_T" + i, w, m["accentDark"], new Vector3(bx, ly1 - .07f, z - .02f), new Vector3(bx + .012f, ly1 - .03f, z + .02f), false);
            }
        }
        // double observation glass (existing project glass material) + one solid blocker: rays and the
        // player cannot pass, so the capsule can never be reached / pressed through the window.
        var glassMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/LAB/Materials/M_Glass.mat");
        BoxWorld("Glass_ControlSide", w, glassMat, new Vector3(WallX - .21f, OpenYMin, OpenZMin), new Vector3(WallX - .19f, OpenYMax, OpenZMax), false);
        BoxWorld("Glass_ContainmentSide", w, glassMat, new Vector3(WallX + .19f, OpenYMin, OpenZMin), new Vector3(WallX + .21f, OpenYMax, OpenZMax), false);
        var blocker = new GameObject("GlassBlocker (solid collider, blocks rays)");
        blocker.transform.SetParent(w, false);
        var bc = blocker.AddComponent<BoxCollider>();
        bc.center = new Vector3(WallX, (OpenYMin + OpenYMax) * .5f, (OpenZMin + OpenZMax) * .5f);
        bc.size = new Vector3(.44f, OpenYMax - OpenYMin, OpenZMax - OpenZMin);
        L($"window: opening {OpenZMax - OpenZMin:F2} × {OpenYMax - OpenYMin:F2} m (was 1.73 × 0.83 glass), sill {OpenYMin:F2} m, head {OpenYMax:F2} m");
    }

    static void BuildCapsule(Transform parent, Dictionary<string, Material> m)
    {
        var inst = Child("CapsuleInstallation_Blockout", parent);
        inst.position = CapsuleCenterFloor; inst.rotation = Quaternion.identity;
        float hz = CapsuleLength * .5f;
        // fixed parts
        BoxLocal("Base_Plinth", inst, m["dark"], new Vector3(0, .16f, 0), new Vector3(CapsuleDepth, .32f, CapsuleLength));
        float cradleTop = CapsuleAxisHeight - HousingDiameter * .5f + .04f, cradleH = cradleTop - .32f;
        BoxLocal("Cradle_South", inst, m["grey"], new Vector3(0, .32f + cradleH * .5f, -hz + .14f), new Vector3(CapsuleDepth - .08f, cradleH, .24f));
        BoxLocal("Cradle_North", inst, m["grey"], new Vector3(0, .32f + cradleH * .5f, hz - .14f), new Vector3(CapsuleDepth - .08f, cradleH, .24f));
        BoxLocal("Rail_West", inst, m["accentDark"], new Vector3(-.17f, .335f, 0), new Vector3(.05f, .03f, CapsuleLength - .1f));
        BoxLocal("Rail_East", inst, m["accentDark"], new Vector3(.17f, .335f, 0), new Vector3(.05f, .03f, CapsuleLength - .1f));
        CylinderLocal("OuterHousing (fixed)", inst, m["grey"], new Vector3(0, CapsuleAxisHeight, 0), HousingDiameter, CapsuleLength - .2f);
        CylinderLocal("Housing_Ring_South", inst, m["dark"], new Vector3(0, CapsuleAxisHeight, -hz + .12f), HousingDiameter + .06f, .08f);
        CylinderLocal("Housing_Ring_North (open end)", inst, m["dark"], new Vector3(0, CapsuleAxisHeight, hz - .12f), HousingDiameter + .06f, .08f);
        // the inner capsule / carriage that will slide out to the north (+z) end in stage 5
        CylinderLocal("InnerCapsule (slides +Z, stage 5)", inst, m["light"], new Vector3(0, CapsuleAxisHeight, .04f), InnerDiameter, InnerLength);
        CylinderLocal("InnerCapsule_EndCap", inst, m["accent"], new Vector3(0, CapsuleAxisHeight, .04f + InnerLength * .5f + .01f), InnerDiameter * .82f, .03f);
        // three mechanical locks on top of the housing
        for (int i = 0; i < 3; i++)
            BoxLocal("LockClamp_" + (i + 1), inst, m["accent"], new Vector3(0, CapsuleAxisHeight + HousingDiameter * .5f + .03f, -.55f + i * .55f), new Vector3(.20f, .07f, .12f));
        // shard placeholder position (not a gameplay object)
        var shardMark = new GameObject("ShardAnchor (inside inner capsule)").transform; shardMark.SetParent(inst, false); shardMark.localPosition = new Vector3(0, CapsuleAxisHeight, .04f);
        // manual release post at the front-right corner (front = -x toward the window, right = -z for the player facing it)
        BoxLocal("ReleasePost", inst, m["dark"], ReleasePostLocal + new Vector3(0, .52f, 0), new Vector3(.16f, 1.04f, .16f));
        BoxLocal("ReleasePost_Panel", inst, m["grey"], ReleasePostLocal + new Vector3(-.02f, 1.08f, 0), new Vector3(.20f, .10f, .22f));
        CylinderLocal("ReleaseButton (placeholder)", inst, m["accent"], ReleasePostLocal + new Vector3(-.02f, 1.145f, 0), .09f, .03f, vertical: true);
        // one solid collider for the whole fixed installation (no physics on the parts)
        var col = inst.gameObject.AddComponent<BoxCollider>();
        float top = CapsuleAxisHeight + HousingDiameter * .5f + .07f;
        col.center = new Vector3(0, top * .5f, 0); col.size = new Vector3(CapsuleDepth, top, CapsuleLength);
        var post = inst.gameObject.AddComponent<BoxCollider>();
        post.center = ReleasePostLocal + new Vector3(0, .6f, 0); post.size = new Vector3(.22f, 1.2f, .22f);
        L($"capsule block-out: centre {CapsuleCenterFloor}, {CapsuleLength:F2} × {CapsuleDepth:F2} m, axis {CapsuleAxisHeight:F2} m, housing Ø{HousingDiameter:F2}, inner Ø{InnerDiameter:F2} × {InnerLength:F2}, planned slide +Z {SlideTravel:F2} m");
    }

    static void BuildGuides(Transform root, Dictionary<string, Material> m)
    {
        float hx = CapsuleDepth * .5f, hz = CapsuleLength * .5f;
        var c = CapsuleCenterFloor;
        // ≥1 m free work zone in front (-x side) of the installation, up to the window wall
        Floor("Guide_FrontWorkZone (>=1 m)", root, m["guideGreen"], new Vector3(WallX + WallHalfThickness + .05f, 0, c.z - hz), new Vector3(c.x + ReleasePostLocal.x - .12f, 0, c.z + hz));
        // slide-out side (+z): inner capsule travel + 0.8 m kept free
        Floor("Guide_SlideClearance (+Z, travel + 0.8 m)", root, m["guideYellow"], new Vector3(c.x - hx, 0, c.z + hz + .02f), new Vector3(c.x + hx, 0, c.z + hz + SlideTravel + .8f));
        CylinderLocal("Guide_InnerCapsule_Extended (ghost)", root, m["guideYellow"], new Vector3(c.x, CapsuleAxisHeight, c.z + .04f + SlideTravel), InnerDiameter, InnerLength);
        // player route: control-room south door → hall → containment door → front-right of the installation
        var route = new[]
        {
            new Vector3(-6.0f, 0, 6.6f), new Vector3(-6.0f, 0, 4.4f), new Vector3(-2.2f, 0, 3.35f), new Vector3(-.10f, 0, 3.33f),
            new Vector3(1.55f, 0, 4.4f), new Vector3(1.75f, 0, 6.35f)
        };
        for (int i = 0; i + 1 < route.Length; i++) Strip("Guide_Route_" + (i + 1), root, m["guideBlue"], route[i], route[i + 1], .32f);
        // operator spot and release-button spot markers
        Floor("Guide_OperatorSpot", root, m["guideBlue"], OperatorPoint - new Vector3(.25f, 0, .25f), OperatorPoint + new Vector3(.25f, 0, .25f));
        var bp = c + ReleasePostLocal + new Vector3(-.45f, 0, 0);
        Floor("Guide_ReleaseButtonStandSpot", root, m["guideGreen"], bp - new Vector3(.22f, 0, .22f), bp + new Vector3(.22f, 0, .22f));
    }

    // =====================================================================================
    // Static verification (no Play Mode needed): visibility through the window, blocked rays,
    // free zones, route, archive state, single monitor.
    public static string VerifyHorizontal()
    {
        var sb = new StringBuilder(); int pass = 0, fail = 0;
        void Check(bool ok, string label) { if (ok) pass++; else fail++; sb.AppendLine((ok ? "PASS " : "FAIL ") + label); }
        void Note(string s) => sb.AppendLine("     " + s);
        var scene = SceneManager.GetActiveScene();
        var lab = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "LabRoot");
        var root = lab ? lab.transform.Find(LayoutRootName) : null;
        var archive = lab ? lab.transform.Find(ArchiveName) : null;
        Check(root, "layout root present");
        Check(archive && !archive.gameObject.activeSelf, "archive group present and inactive (nothing deleted)");
        if (!root || !archive) return sb.ToString();
        Physics.SyncTransforms();
        int archived = archive.GetComponentsInChildren<Transform>(true).Count(t => t.parent && t.parent.parent == archive);
        Note("archived top-level objects: " + archived);
        var control = lab.transform.Find(ControlRoomName);
        var monitors = control.GetComponentsInChildren<MeshFilter>(false).Where(f => f.sharedMesh && f.sharedMesh.name.StartsWith("Computer")).ToArray();
        Note("active monitors in the control room: " + string.Join(", ", monitors.Select(x => x.name)));
        Check(monitors.Length == 1 && monitors[0].name == "Computer_3", "exactly one working monitor (Computer_3, left of the window)");
        var chairs = control.GetComponentsInChildren<Transform>(false).Where(t => t.name.StartsWith("Chair")).ToArray();
        Check(chairs.Length == 1, "one chair kept in the control room (" + string.Join(",", chairs.Select(x => x.name)) + ")");
        var oldWindow = control.Find("RTC_Walls/Pf_Wall_Window (1)");
        Check(!oldWindow, "old small window module moved out of the wall (archived)");
        var blocker = root.GetComponentsInChildren<BoxCollider>(true).FirstOrDefault(b => b.name.StartsWith("GlassBlocker"));
        Check(blocker && !blocker.isTrigger && blocker.enabled, "solid glass blocker collider in the opening");
        Note($"opening {OpenZMax - OpenZMin:F2} m × {OpenYMax - OpenYMin:F2} m; sill {OpenYMin:F2} m above the floor (desk top ≈ 1.14 m); head {OpenYMax:F2} m");

        // visibility: operator eye → sample points on the capsule housing
        var inst = root.Find("ContainmentRoom_Cycle3/CapsuleInstallation_Blockout");
        Vector3 eyeOp = OperatorPoint + Vector3.up * 1.62f;
        var samples = new List<Vector3>();
        foreach (float z in new[] { -.95f, -.5f, 0f, .5f, .95f })
            foreach (float y in new[] { CapsuleAxisHeight - HousingDiameter * .45f, CapsuleAxisHeight, CapsuleAxisHeight + HousingDiameter * .45f })
                samples.Add(inst.TransformPoint(new Vector3(-HousingDiameter * .45f, y, z)));
        int seen = 0, throughOpening = 0, hitMonitor = 0;
        foreach (var p in samples)
        {
            var d = p - eyeOp; float t = (WallX - eyeOp.x) / d.x; var cross = eyeOp + d * t;
            bool inOpening = cross.z > OpenZMin && cross.z < OpenZMax && cross.y > OpenYMin && cross.y < OpenYMax;
            if (inOpening) throughOpening++;
            var hits = Physics.RaycastAll(eyeOp, d.normalized, d.magnitude - .05f, ~0, QueryTriggerInteraction.Ignore);
            bool blocked = hits.Any(h => !h.collider.transform.IsChildOf(inst) && h.collider != blocker);
            if (hits.Any(h => h.collider.name.StartsWith("Computer"))) hitMonitor++;
            if (inOpening && !blocked) seen++;
        }
        Note($"operator eye {eyeOp}: {seen}/{samples.Count} housing sample points visible through the window (in opening {throughOpening}, monitor hits {hitMonitor})");
        Check(seen == samples.Count, "whole capsule housing visible from the operator position through the window");
        Check(hitMonitor == 0, "monitor does not cover the capsule in the window");
        // ray from the operator to the release button must stop on the glass blocker
        var button = inst.Find("ReleaseButton (placeholder)").position;
        bool rayBlocked = Physics.Raycast(eyeOp, (button - eyeOp).normalized, out var bh, (button - eyeOp).magnitude, ~0, QueryTriggerInteraction.Ignore) && bh.collider == blocker;
        Check(rayBlocked, "controller ray from the control room toward the release button is stopped by the glass");
        // entry view (control room south door): capsule centre visible
        Vector3 eyeEntry = new Vector3(-6.0f, 1.62f, 6.3f);
        var cc = inst.TransformPoint(new Vector3(0, CapsuleAxisHeight, 0));
        var dE = cc - eyeEntry; float tE = (WallX - eyeEntry.x) / dE.x; var crossE = eyeEntry + dE * tE;
        Note($"entry view (south door): line to capsule centre crosses the window plane at z {crossE.z:F2}, y {crossE.y:F2}");
        Check(crossE.z > OpenZMin && crossE.z < OpenZMax && crossE.y > OpenYMin && crossE.y < OpenYMax, "capsule visible through the window when entering the control room");

        // free zones
        float hx = CapsuleDepth * .5f, hz = CapsuleLength * .5f; var c = CapsuleCenterFloor;
        float frontFace = inst.GetComponents<BoxCollider>().Min(b => b.bounds.min.x);
        float frontDepth = frontFace - (WallX + WallHalfThickness);
        var front = Physics.OverlapBox(new Vector3((WallX + WallHalfThickness + frontFace) * .5f, 1.0f, c.z), new Vector3(frontDepth * .5f - .03f, .85f, hz), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)
            .Where(x => !x.transform.IsChildOf(inst)).ToArray();
        Note($"front work zone depth {frontDepth:F2} m (window wall face → front-most part incl. release post); other colliders inside: {string.Join(", ", front.Select(x => x.name))}");
        Check(frontDepth >= 1f && front.Length == 0, "≥ 1 m free work space in front of the installation");
        var slide = Physics.OverlapBox(new Vector3(c.x, 1.0f, c.z + hz + (SlideTravel + .8f) * .5f + .02f), new Vector3(hx, .8f, (SlideTravel + .8f) * .5f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        Note($"slide side (+Z) zone {SlideTravel + .8f:F2} m; colliders inside: {string.Join(", ", slide.Select(x => x.name))}");
        Check(slide.Length == 0, "slide-out side free (travel + 0.8 m)");
        Check(CapsuleLength >= 1.8f && CapsuleLength <= 2.2f && CapsuleDepth >= .7f && CapsuleDepth <= .9f && CapsuleAxisHeight >= 1f && CapsuleAxisHeight <= 1.25f, $"installation {CapsuleLength:F2} × {CapsuleDepth:F2} m, axis {CapsuleAxisHeight:F2} m (spec 1.8–2.2 × 0.7–0.9, 1.0–1.25)");
        var post = inst.Find("ReleaseButton (placeholder)");
        Check(post && post.position.y >= 1.0f && post.position.y <= 1.2f, $"release button height {post.position.y:F2} m (1.0–1.2)");

        // route: player capsule (r 0.22 m) along the planned path
        var route = new[] { new Vector3(-6.0f, 0, 6.6f), new Vector3(-6.0f, 0, 4.4f), new Vector3(-2.2f, 0, 3.35f), new Vector3(-.10f, 0, 3.33f), new Vector3(1.55f, 0, 4.4f), new Vector3(1.75f, 0, 6.35f) };
        var blockers = new HashSet<string>();
        for (int i = 0; i + 1 < route.Length; i++)
            for (int k = 0; k <= 20; k++)
            {
                var p = Vector3.Lerp(route[i], route[i + 1], k / 20f);
                foreach (var h in Physics.OverlapCapsule(p + Vector3.up * .45f, p + Vector3.up * 1.6f, .22f, ~0, QueryTriggerInteraction.Ignore)) blockers.Add(PathOf(h.transform));
            }
        Note("route blockers: " + (blockers.Count == 0 ? "none" : string.Join("; ", blockers)));
        Check(blockers.Count == 0, "route control room → hall → containment door → installation is free (player capsule r 0.22 m)");
        Check(UnityEngine.Object.FindObjectsByType<Unity.XR.CoreUtils.XROrigin>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 1, "single XR Origin (rig untouched)");
        sb.Insert(0, $"Cycle 3 stage 1 layout verification — PASS {pass} / FAIL {fail}\n");
        return sb.ToString();
    }

    // =====================================================================================
    static List<string> ExternalReferences(Scene scene, HashSet<Transform> archived)
    {
        var result = new List<string>();
        foreach (var rootGo in scene.GetRootGameObjects())
            foreach (var comp in rootGo.GetComponentsInChildren<Component>(true))
            {
                if (!comp || comp is Transform || archived.Contains(comp.transform)) continue;
                var so = new SerializedObject(comp); var it = so.GetIterator();
                while (it.Next(true))
                {
                    if (it.propertyType != SerializedPropertyType.ObjectReference || !it.objectReferenceValue) continue;
                    Transform target = it.objectReferenceValue is GameObject g ? g.transform : it.objectReferenceValue is Component c ? c.transform : null;
                    if (target && archived.Contains(target)) result.Add($"{PathOf(comp.transform)} [{comp.GetType().Name}.{it.propertyPath}] → {PathOf(target)}");
                }
            }
        return result;
    }

    static void WriteManifest(Manifest m)
    {
        var full = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ManifestPath));
        Directory.CreateDirectory(Path.GetDirectoryName(full));
        File.WriteAllText(full, JsonUtility.ToJson(m, true));
        var audit = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AuditBackups", "20261005-Cycle3-Stage01", "Stage1_ArchiveManifest.json"));
        Directory.CreateDirectory(Path.GetDirectoryName(audit));
        File.WriteAllText(audit, JsonUtility.ToJson(m, true));
        AssetDatabase.ImportAsset(ManifestPath);
    }

    static Dictionary<string, Material> Materials()
    {
        EnsureFolder(MaterialDir);
        var d = new Dictionary<string, Material>
        {
            ["grey"] = Lit("M_C3_Blockout_Grey", new Color(.56f, .57f, .59f), .25f, .35f),
            ["light"] = Lit("M_C3_Blockout_Light", new Color(.74f, .75f, .77f), .15f, .4f),
            ["dark"] = Lit("M_C3_Blockout_Dark", new Color(.24f, .25f, .27f), .3f, .3f),
            ["accent"] = Lit("M_C3_Blockout_RedMarker", new Color(.62f, .12f, .10f), .1f, .35f),
            ["accentDark"] = Lit("M_C3_Blockout_Steel", new Color(.17f, .18f, .19f), .75f, .5f),
            ["wall"] = Lit("M_C3_WindowWallPanel", new Color(.50f, .58f, .59f), .05f, .3f),
            ["wallTop"] = Lit("M_C3_WindowWallPanel_Upper", new Color(.30f, .33f, .34f), .1f, .3f),
            ["frame"] = Lit("M_C3_WindowFrame_Steel", new Color(.40f, .42f, .44f), .75f, .55f),
            ["guideGreen"] = Guide("M_C3_Guide_WorkZone", new Color(.2f, .85f, .35f, .35f)),
            ["guideYellow"] = Guide("M_C3_Guide_SlideZone", new Color(1f, .8f, .15f, .35f)),
            ["guideBlue"] = Guide("M_C3_Guide_Route", new Color(.2f, .55f, 1f, .4f)),
        };
        return d;
    }

    static Material Lit(string name, Color c, float metallic, float smooth)
    {
        var path = MaterialDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool create = !m;
        if (create) m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        m.SetColor("_BaseColor", c); m.SetFloat("_Metallic", metallic); m.SetFloat("_Smoothness", smooth);
        if (create) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
        return m;
    }

    static Material Guide(string name, Color c)
    {
        var path = MaterialDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m) return m;
        m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = name };
        m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); m.SetFloat("_ZWrite", 0);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = (int)RenderQueue.Transparent;
        m.SetColor("_BaseColor", c);
        AssetDatabase.CreateAsset(m, path); return m;
    }

    static void EnsureFolder(string path)
    {
        var parts = path.Split('/'); var cur = parts[0];
        for (int i = 1; i < parts.Length; i++) { var next = cur + "/" + parts[i]; if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]); cur = next; }
    }

    static Transform Child(string name, Transform parent) { var t = new GameObject(name).transform; t.SetParent(parent, false); return t; }
    static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude < 1e-6f ? Vector3.forward : v.normalized; }

    static Transform BoxWorld(string name, Transform parent, Material mat, Vector3 min, Vector3 max, bool collider)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.position = (min + max) * .5f; go.transform.rotation = Quaternion.identity;
        go.transform.localScale = new Vector3(Mathf.Abs(max.x - min.x), Mathf.Abs(max.y - min.y), Mathf.Abs(max.z - min.z));
        if (!collider) UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go.transform;
    }

    static Transform BoxLocal(string name, Transform parent, Material mat, Vector3 center, Vector3 size)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name;
        go.transform.SetParent(parent, false); go.transform.localPosition = center; go.transform.localScale = size;
        UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go.transform;
    }

    /// <summary>Cylinder along local Z (or vertical) with given diameter and length.</summary>
    static Transform CylinderLocal(string name, Transform parent, Material mat, Vector3 center, float diameter, float length, bool vertical = false)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder); go.name = name;
        go.transform.SetParent(parent, false); go.transform.localPosition = center;
        go.transform.localRotation = vertical ? Quaternion.identity : Quaternion.Euler(90, 0, 0);
        go.transform.localScale = new Vector3(diameter, length * .5f, diameter);
        UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go.transform;
    }

    static void Floor(string name, Transform parent, Material mat, Vector3 a, Vector3 b)
    {
        var t = BoxWorld(name, parent, mat, new Vector3(Mathf.Min(a.x, b.x), .006f, Mathf.Min(a.z, b.z)), new Vector3(Mathf.Max(a.x, b.x), .016f, Mathf.Max(a.z, b.z)), false);
        t.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
    }

    static void Strip(string name, Transform parent, Material mat, Vector3 a, Vector3 b, float width)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name;
        go.transform.SetParent(parent, false);
        UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        var d = b - a; d.y = 0;
        go.transform.position = (a + b) * .5f + Vector3.up * .012f;
        go.transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
        go.transform.localScale = new Vector3(width, .01f, d.magnitude);
        var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off;
    }

    public static string PathOf(Transform t) => t.parent ? PathOf(t.parent) + "/" + t.name : t.name;
}
#endif
