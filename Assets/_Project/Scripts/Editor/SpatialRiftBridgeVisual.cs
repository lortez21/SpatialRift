#if UNITY_EDITOR
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static partial class SpatialRiftBridgeCommands
{
    public static string VisualPortal(string args) => MainMenuVisualReview.Portal(args);
    public static string VisualMenu(string args) => MainMenuVisualReview.Menu(args);
    public static string NativeGameFrame(string args) => MainMenuVisualReview.GameFrame(args);
    public static string VisualMissing(string args) => MainMenuVisualReview.MissingScripts();

    /// <summary>Renders LAB flask prefabs 01..06 from left to right in a temporary scene.</summary>
    public static string VisualFlasks(string args)
    {
        if (EditorApplication.isPlaying) return "REFUSED: stop Play Mode first";
        var previous = SceneManager.GetActiveScene();
        var scratch = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scratch);
        var report = new StringBuilder();
        try
        {
            for (int i = 1; i <= 6; i++)
            {
                string path = $"Assets/LAB/Prefabs/Pf_Flask_{i:00}.prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!prefab) { report.AppendLine("missing " + path); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scratch);
                go.name = $"Flask_{i:00}";
                foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                var rs = go.GetComponentsInChildren<Renderer>(true);
                if (rs.Length == 0) continue;
                var b = rs[0].bounds; foreach (var rr in rs.Skip(1)) b.Encapsulate(rr.bounds);
                float max = Mathf.Max(b.size.x, b.size.y, b.size.z);
                go.transform.localScale *= .38f / Mathf.Max(max, .0001f);
                b = rs[0].bounds; foreach (var rr in rs.Skip(1)) b.Encapsulate(rr.bounds);
                float x = 100f + (i - 3.5f) * .42f;
                go.transform.position += new Vector3(x - b.center.x, .12f - b.min.y, -b.center.z);
                go.transform.rotation = Quaternion.Euler(0, -18, 0);
                report.AppendLine($"{i}: {path} bounds={b.size:F3}");
            }
            var lightGo = new GameObject("LineupLight");
            var light = lightGo.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.35f;
            light.color = new Color(.86f, .93f, 1f); lightGo.transform.rotation = Quaternion.Euler(38, -28, 0);
            var cam = new GameObject("LineupCamera").AddComponent<Camera>();
            cam.transform.SetPositionAndRotation(new Vector3(100f, .48f, -3.2f), Quaternion.identity);
            cam.fieldOfView = 38; cam.nearClipPlane = .03f; cam.farClipPlane = 10;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.02f, .028f, .045f, 1);
            report.AppendLine(MainMenuVisualReview.Capture(cam, string.IsNullOrWhiteSpace(args) ? "flask_lineup" : args.Trim()));
        }
        finally
        {
            EditorSceneManager.CloseScene(scratch, true);
            SceneManager.SetActiveScene(previous);
        }
        return report.ToString();
    }

    /// <summary>Non-destructive-in-disk workspace composition pass. Marks the open menu scene dirty but does not save it.</summary>
    public static string DesignScientistWorkspace(string args)
    {
        if (EditorApplication.isPlaying) return "REFUSED: stop Play Mode first";
        var menu = Object.FindFirstObjectByType<MainMenuController>(FindObjectsInactive.Include);
        if (!menu || !menu.workspace) return "MainMenu_MR / ScientistWorkspace not found";
        var ws = menu.workspace.transform;
        Transform Find(string name) => ws.Cast<Transform>().FirstOrDefault(t => t.name == name);
        void Pose(string name, Vector3 p, Vector3 r, float scale)
        {
            var t = Find(name); if (!t) throw new System.Exception("missing " + name);
            t.localPosition = p; t.localRotation = Quaternion.Euler(r); t.localScale = Vector3.one * scale;
            var f = t.GetComponent<FloatingProp>();
            if (f) { f.bobHeight = name == "Prop_UnstableCrystal" ? .008f : .003f; f.swayDegrees = name == "Prop_UnstableCrystal" ? 2.5f : .7f; }
        }

        // Keep one coherent research story on each side instead of nine equally weighted icons.
        // The old dark stack of blueprint papers was hard to read in passthrough, so the brighter
        // line-drawn portal schematic takes its place.
        var blueprints = Find("Prop_PortalBlueprints"); if (blueprints) blueprints.gameObject.SetActive(false);
        var schematic = Find("Prop_PortalSchematics"); if (schematic) schematic.gameObject.SetActive(true);
        var formula2 = Find("Prop_FormulaSheet_2"); if (formula2) formula2.gameObject.SetActive(false);

        Pose("Prop_UnstableCrystal", new Vector3(.55f, .28f, -.06f), new Vector3(8, 18, -18), 1.04f);
        Pose("Prop_FormulaSheet_1", new Vector3(-.57f, .28f, .025f), new Vector3(0, -5, 1), .96f);
        Pose("Prop_PortalSchematics", new Vector3(-.57f, -.035f, -.015f), new Vector3(0, -5, 1), 1.58f);
        Pose("Prop_HoloMiniature_LabInstallation", new Vector3(-.57f, -.37f, -.04f), new Vector3(0, -5, 0), 1f);
        Pose("Prop_RedResearchBinder", new Vector3(.54f, -.035f, .07f), new Vector3(70, -8, -9), .72f);
        Pose("Prop_ResearcherBadge", new Vector3(.59f, -.105f, -.065f), new Vector3(8, -7, -6), .76f);
        Pose("Prop_EnergyFlask", new Vector3(.56f, -.38f, -.03f), new Vector3(-4, -14, 5), 1f);

        // Make the portal diagram read as a holographic technical drawing, not a black card.
        if (schematic)
        {
            var darkBacking = schematic.Find("Sheet_Panel_Background"); if (darkBacking) darkBacking.gameObject.SetActive(false);
            foreach (var lr in schematic.GetComponentsInChildren<LineRenderer>(true))
            {
                lr.widthMultiplier = .0033f;
                var c = lr.startColor; c.a = 1f; lr.startColor = lr.endColor = c;
            }
            var oldTitle = schematic.Find("TechnicalTitle"); if (oldTitle) Object.DestroyImmediate(oldTitle.gameObject);
            var titleGo = new GameObject("TechnicalTitle", typeof(TextMeshPro)); titleGo.transform.SetParent(schematic, false);
            titleGo.transform.localPosition = new Vector3(0, .112f, -.004f);
            var title = titleGo.GetComponent<TextMeshPro>();
            title.font = Object.FindFirstObjectByType<TextMeshProUGUI>(FindObjectsInactive.Include)?.font;
            title.text = "PORTAL ARRAY // 3-CORE"; title.fontSize = .135f; title.fontStyle = FontStyles.Bold;
            title.alignment = TextAlignmentOptions.Center; title.color = new Color(.55f, .9f, 1f, .95f);
            title.rectTransform.sizeDelta = new Vector2(.28f, .04f); title.textWrappingMode = TextWrappingModes.NoWrap;
            title.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // Replace the test tube with a recognisable Erlenmeyer flask from the existing LAB pack.
        var flaskHolder = Find("Prop_EnergyFlask");
        foreach (Transform child in flaskHolder.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
        var flaskPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/LAB/Prefabs/Pf_Flask_05.prefab");
        var flask = (GameObject)PrefabUtility.InstantiatePrefab(flaskPrefab, ws.gameObject.scene);
        flask.name = "Pf_Flask_05_Menu"; flask.transform.SetParent(flaskHolder, false);
        foreach (var c in flask.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        foreach (var c in flask.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(c);
        NormalizeForMenu(flaskHolder, flask.transform, .205f);

        // A contained cyan energy volume makes the glass object legible at menu distance.
        var temp = GameObject.CreatePrimitive(PrimitiveType.Sphere); var sphereMesh = temp.GetComponent<MeshFilter>().sharedMesh; Object.DestroyImmediate(temp);
        var liquid = new GameObject("EnergyLiquid"); liquid.transform.SetParent(flaskHolder, false);
        liquid.transform.localPosition = new Vector3(0, -.047f, 0); liquid.transform.localScale = new Vector3(.057f, .026f, .057f);
        liquid.AddComponent<MeshFilter>().sharedMesh = sphereMesh;
        liquid.AddComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/MainMenu/Materials/M_MenuHologramSheet.mat");

        // Replace the homemade cylinder base with the installed hologram projector mesh.
        var holo = Find("Prop_HoloMiniature_LabInstallation");
        foreach (var n in new[] { "Base", "EmitterRing", "HoloBeam" }) { var old = holo.Find(n); if (old) old.gameObject.SetActive(false); }
        var oldProjector = holo.Find("ProjectorMesh_Real"); if (oldProjector) Object.DestroyImmediate(oldProjector.gameObject);
        var projectorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Assets/Holograms/Prefabs/ProjectorMesh.prefab");
        var projector = (GameObject)PrefabUtility.InstantiatePrefab(projectorPrefab, ws.gameObject.scene);
        projector.name = "ProjectorMesh_Real"; projector.transform.SetParent(holo, false);
        projector.transform.localPosition = new Vector3(0, -.038f, 0); projector.transform.localRotation = Quaternion.identity; projector.transform.localScale = Vector3.one * .075f;
        var model = holo.Find("HoloModel"); if (model) model.gameObject.SetActive(false);
        var oldModel = holo.Find("PortalModel3D"); if (oldModel) Object.DestroyImmediate(oldModel.gameObject);
        var model3d = new GameObject("PortalModel3D").transform; model3d.SetParent(holo, false); model3d.localPosition = new Vector3(0, .008f, -.005f);
        var metal = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/MainMenu/Materials/M_MenuInstallationMetal.mat");
        var glow = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/MainMenu/Materials/M_MenuHologramSheet.mat");

        // Turn the plain red binder into an identifiable research dossier.  The overlay is parented
        // to the binder so it remains attached during its subtle idle motion and portal suction.
        var binder = Find("Prop_RedResearchBinder");
        var oldAccents = binder ? binder.Find("DossierAccents") : null; if (oldAccents) Object.DestroyImmediate(oldAccents.gameObject);
        if (binder)
        {
            var accents = new GameObject("DossierAccents").transform; accents.SetParent(binder, false);
            accents.position = ws.TransformPoint(new Vector3(.54f, .005f, -.035f));
            accents.rotation = ws.rotation * Quaternion.Euler(0, -5, -5);
            accents.localScale = Vector3.one / .72f;
            GameObject AccentCube(string name, Vector3 p, Vector3 s, Material mat)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = name; g.transform.SetParent(accents, false);
                g.transform.localPosition = p; g.transform.localScale = s;
                var col = g.GetComponent<Collider>(); if (col) Object.DestroyImmediate(col);
                var rr = g.GetComponent<MeshRenderer>(); rr.sharedMaterial = mat; rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; rr.receiveShadows = false;
                return g;
            }
            AccentCube("LabelPlate", Vector3.zero, new Vector3(.145f, .058f, .004f), metal);
            AccentCube("CyanRule", new Vector3(0, .025f, -.003f), new Vector3(.132f, .004f, .003f), glow);
            AccentCube("IndexMark", new Vector3(-.064f, 0, -.003f), new Vector3(.004f, .043f, .003f), glow);
            var textGo = new GameObject("DossierText", typeof(TextMeshPro)); textGo.transform.SetParent(accents, false);
            textGo.transform.localPosition = new Vector3(.006f, -.004f, -.004f);
            var textMesh = textGo.GetComponent<TextMeshPro>();
            textMesh.font = Object.FindFirstObjectByType<TextMeshProUGUI>(FindObjectsInactive.Include)?.font;
            textMesh.text = "RIFT RESEARCH\nDOSSIER 03"; textMesh.fontSize = .105f; textMesh.fontStyle = FontStyles.Bold;
            textMesh.alignment = TextAlignmentOptions.Center; textMesh.color = new Color(.72f, .94f, 1f, .96f);
            textMesh.rectTransform.sizeDelta = new Vector2(.13f, .045f); textMesh.textWrappingMode = TextWrappingModes.NoWrap;
            textMesh.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var bf = binder.GetComponent<FloatingProp>(); var badge = Find("Prop_ResearcherBadge"); var idf = badge ? badge.GetComponent<FloatingProp>() : null;
            if (bf && idf) { idf.phase = bf.phase; idf.bobHeight = bf.bobHeight; idf.swayDegrees = bf.swayDegrees; }
        }
        GameObject Part(string name, PrimitiveType type, Vector3 p, Vector3 s, Quaternion q, Material mat)
        {
            var g = GameObject.CreatePrimitive(type); g.name = name; g.transform.SetParent(model3d, false);
            g.transform.localPosition = p; g.transform.localScale = s; g.transform.localRotation = q;
            var col = g.GetComponent<Collider>(); if (col) Object.DestroyImmediate(col);
            var rr = g.GetComponent<MeshRenderer>(); rr.sharedMaterial = mat; rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; rr.receiveShadows = false;
            return g;
        }
        Part("FrameLeft", PrimitiveType.Cube, new Vector3(-.052f, .065f, 0), new Vector3(.010f, .145f, .010f), Quaternion.identity, glow);
        Part("FrameRight", PrimitiveType.Cube, new Vector3(.052f, .065f, 0), new Vector3(.010f, .145f, .010f), Quaternion.identity, glow);
        Part("FrameTop", PrimitiveType.Cube, new Vector3(0, .138f, 0), new Vector3(.115f, .010f, .010f), Quaternion.identity, glow);
        Part("FrameBottom", PrimitiveType.Cube, new Vector3(0, -.008f, 0), new Vector3(.115f, .010f, .010f), Quaternion.identity, glow);
        Part("RiftSurface", PrimitiveType.Sphere, new Vector3(0, .064f, -.004f), new Vector3(.041f, .061f, .006f), Quaternion.identity, glow);
        var face = Quaternion.Euler(90, 0, 0);
        Part("SocketLeft", PrimitiveType.Cylinder, new Vector3(-.071f, .060f, -.002f), new Vector3(.017f, .004f, .017f), face, glow);
        Part("SocketRight", PrimitiveType.Cylinder, new Vector3(.071f, .060f, -.002f), new Vector3(.017f, .004f, .017f), face, glow);
        Part("SocketTop", PrimitiveType.Cylinder, new Vector3(0, .160f, -.002f), new Vector3(.017f, .004f, .017f), face, glow);

        // Preserve the intro: crystal first, then the six visible supporting props.
        var intro = Object.FindFirstObjectByType<IntroPortalSequence>(FindObjectsInactive.Include);
        var visibleNames = new[] { "Prop_UnstableCrystal", "Prop_FormulaSheet_1", "Prop_PortalSchematics", "Prop_HoloMiniature_LabInstallation", "Prop_RedResearchBinder", "Prop_ResearcherBadge", "Prop_EnergyFlask" };
        var visible = visibleNames.Select(Find).Where(t => t).Select(t => t.GetComponent<FloatingProp>()).Where(f => f).ToArray();
        for (int i = 0; i < visible.Length; i++) visible[i].suctionOrder = i;
        if (intro) intro.props = visible;
        EditorSceneManager.MarkSceneDirty(ws.gameObject.scene);
        return "workspace v4 applied in memory; visible=" + string.Join(", ", visible.Select(v => v.name)) + "; scene dirty=" + ws.gameObject.scene.isDirty;
    }

    static void NormalizeForMenu(Transform holder, Transform content, float size)
    {
        content.localPosition = Vector3.zero; content.localRotation = Quaternion.identity; content.localScale = Vector3.one;
        var rs = content.GetComponentsInChildren<Renderer>(true); if (rs.Length == 0) return;
        var b = rs[0].bounds; foreach (var r in rs.Skip(1)) b.Encapsulate(r.bounds);
        content.localScale *= size / Mathf.Max(b.size.x, b.size.y, b.size.z);
        b = rs[0].bounds; foreach (var r in rs.Skip(1)) b.Encapsulate(r.bounds);
        content.localPosition -= holder.InverseTransformVector(b.center - holder.position);
    }
}
#endif
