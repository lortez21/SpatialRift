#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Adds stage-2 state bindings to the approved revision-C installation, without rebuilding it.
/// Run on the saved, closed revision-C scene. The logic root remains outside LabRoot.
/// </summary>
public static class Cycle3Stage2Setup
{
    public const string LogicRootName = "Cycle3_CapsuleLogic";
    public const string MaterialDirectory = "Assets/_Project/Cycle3/Materials/Stage2";

    [MenuItem("Spatial Rift/Cycle 3/Stage 2/Apply state bindings")]
    static void ApplyFromMenu() => Debug.Log(Apply());

    /// <summary>Repairs only the three stage-2 preview assets; does not change scene bindings or user materials.</summary>
    public static string RepairPreviewMaterials()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return "REFUSED: stop Play Mode before repairing preview materials.";
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return "REFUSED: wait for Unity to finish importing/compiling.";
        var names = new[] { "M_C3_Stage2_ShardUnstable", "M_C3_Stage2_ShardStable", "M_C3_Stage2_StatusLamp" };
        var emissions = new[] { new Color(.7f, .055f, .025f), new Color(1.4f, .055f, .025f), new Color(.15f, .025f, .01f) };
        var materials = names.Select(name => AssetDatabase.LoadAssetAtPath<Material>(MaterialDirectory + "/" + name + ".mat")).ToArray();
        if (materials.Any(material => !material || !material.shader || material.shader.name != "Universal Render Pipeline/Lit"))
            return "REFUSED: all three named Stage2 preview assets must exist and use URP/Lit; nothing changed.";

        Undo.RecordObjects(materials, "Repair stage-2 preview emission");
        for (int i = 0; i < materials.Length; i++)
        {
            ConfigurePreviewEmission(materials[i], emissions[i]);
            AssetDatabase.SaveAssetIfDirty(materials[i]);
        }
        // Check the imported assets as well: a keyword set only on a live Material is insufficient.
        foreach (var name in names)
            AssetDatabase.ImportAsset(MaterialDirectory + "/" + name + ".mat", ImportAssetOptions.ForceUpdate);
        var report = new StringBuilder();
        int failures = 0;
        for (int i = 0; i < names.Length; i++)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialDirectory + "/" + names[i] + ".mat");
            bool emission = material.IsKeywordEnabled("_EMISSION")
                && (material.globalIlluminationFlags & MaterialGlobalIlluminationFlags.AnyEmissive) != 0
                && (material.globalIlluminationFlags & MaterialGlobalIlluminationFlags.EmissiveIsBlack) == 0;
            bool transparent = material.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT");
            bool expectedTransparent = i == 0;
            bool surfaceCorrect = transparent == expectedTransparent
                && Mathf.Approximately(material.GetFloat("_Surface"), expectedTransparent ? 1f : 0f)
                && Mathf.Approximately(material.GetFloat("_ZWrite"), expectedTransparent ? 0f : 1f)
                && material.GetTag("RenderType", false) == (expectedTransparent ? "Transparent" : "Opaque");
            if (expectedTransparent)
            {
                bool preserveSpecular = material.GetFloat("_BlendModePreserveSpecular") > 0f;
                surfaceCorrect &= material.renderQueue == (int)RenderQueue.Transparent
                    && Mathf.Approximately(material.GetFloat("_Blend"), 0f)
                    && Mathf.Approximately(material.GetFloat("_SrcBlend"), (float)(preserveSpecular ? BlendMode.One : BlendMode.SrcAlpha))
                    && Mathf.Approximately(material.GetFloat("_DstBlend"), (float)BlendMode.OneMinusSrcAlpha)
                    && material.IsKeywordEnabled("_ALPHAPREMULTIPLY_ON") == preserveSpecular;
            }
            if (!emission || !surfaceCorrect) failures++;
            report.AppendLine((emission && surfaceCorrect ? "PASS " : "FAIL ") + names[i]
                + ": emission=" + material.IsKeywordEnabled("_EMISSION")
                + ", GI=" + material.globalIlluminationFlags + ", transparent=" + transparent
                + ", surfaceValid=" + surfaceCorrect);
        }
        report.Insert(0, "Stage2 preview material repair: " + (3 - failures) + " passed, " + failures + " failed after reimport.\n");
        return report.ToString();
    }

    public static string Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return "REFUSED: stop Play Mode first.";
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return "REFUSED: wait for Unity to finish importing/compiling.";
        var scene = SceneManager.GetActiveScene();
        if (scene.path != Cycle3Stage1Layout.ScenePath) return "REFUSED: open " + Cycle3Stage1Layout.ScenePath;
        if (scene.isDirty) return "REFUSED: the scene has unsaved changes; save and back it up before applying stage 2.";

        var roots = scene.GetRootGameObjects();
        var labs = roots.Where(g => g.name == "LabRoot").ToArray();
        if (labs.Length != 1) return "REFUSED: expected exactly one LabRoot.";
        var lab = labs[0];
        var installation = lab ? lab.transform.Find(Cycle3Stage1Layout.LayoutRootName
            + "/ContainmentRoom_Cycle3/" + Cycle3Stage1Layout.VerticalCName) : null;
        if (!installation) return "REFUSED: the approved revision-C installation is missing.";

        var controllers = InScene<CapsuleStateController>(scene);
        var views = InScene<CapsuleStateView>(scene);
        var existingRoot = roots.FirstOrDefault(g => g.name == LogicRootName);
        if (existingRoot || controllers.Length != 0 || views.Length != 0)
        {
            if (existingRoot && controllers.Length == 1 && views.Length == 1
                && controllers[0].gameObject == existingRoot && views[0].transform == installation
                && controllers[0].view == views[0])
                return "ALREADY APPLIED: stage-2 logic and revision-C view are present; no scene or checkpoint changes made.";
            return "REFUSED: conflicting or incomplete stage-2 bindings already exist; inspect them before retrying.";
        }

        var errors = new List<string>();
        var progress = InScene<GameProgress>(scene);
        if (progress.Length != 1) errors.Add("Expected one existing GameProgress; found " + progress.Length + ".");
        var guideRoots = roots.Where(g => g.name == Cycle3Stage1Layout.GuidesName).ToArray();
        var guides = guideRoots.Length == 1 ? guideRoots[0] : null;
        if (!guides || !guides.CompareTag("EditorOnly")) errors.Add("The guides root must exist and carry the real EditorOnly tag.");
        if (Vector3.Distance(installation.position, Cycle3Stage1Layout.CCenterFloor) > .01f
            || Quaternion.Angle(installation.rotation, Quaternion.identity) > .05f)
            errors.Add("The revision-C installation no longer has its approved scene pose.");

        var carriages = installation.Cast<Transform>().Where(t => t.name.StartsWith(Cycle3Stage1Layout.CarriageCPrefix, StringComparison.Ordinal)).ToArray();
        var carriage = carriages.Length == 1 ? carriages[0] : null;
        if (!carriage) errors.Add("The revision-C moving outer carriage is missing.");
        else if (carriage.localPosition.sqrMagnitude > .000001f || Quaternion.Angle(carriage.localRotation, Quaternion.identity) > .05f)
            errors.Add("The carriage must be saved in the approved closed position before binding.");
        var fixedFrame = Required(installation, "Fixed_BaseAndFrame (static)", errors);
        var lockColumn = Required(fixedFrame, "SealSpine + Locks (3, open sequentially before the slide)", errors);
        var technicalNodes = Required(fixedFrame, "TechnicalNodes", errors);
        var releasePost = Required(installation, "ReleasePost (manual button, south / right side)", errors);
        var releaseButton = RequiredRenderer(releasePost, "ReleaseButton (placeholder)", errors);
        var shardAnchors = installation.Cast<Transform>().Where(t => t.name.StartsWith("ShardAnchor", StringComparison.Ordinal)).ToArray();
        var shardAnchor = shardAnchors.Length == 1 ? shardAnchors[0] : null;
        if (!shardAnchor || (carriage && shardAnchor.IsChildOf(carriage))) errors.Add("A fixed shard anchor outside the carriage is required.");
        var shard = RequiredRenderer(shardAnchor, "RedShard_Placeholder (marker only, not gameplay)", errors);
        var damagedParts = new[]
        {
            Required(carriage, "Shell_Glass_Upper", errors),
            Required(carriage, "Shell_Band_Upper", errors)
        };
        var bolts = new List<Transform>();
        var engagedPositions = new List<Vector3>();
        var retractedPositions = new List<Vector3>();
        var lamps = new List<Renderer>();
        for (int i = 1; i <= 3; i++)
        {
            var body = Required(lockColumn, "Lock_" + i + "_Body", errors);
            foreach (var side in new[] { "F", "B" })
            {
                var bolt = Required(lockColumn, "Lock_" + i + "_Bolt_" + side + " (engaged)", errors);
                if (!bolt || !body) continue;
                if (Quaternion.Angle(bolt.localRotation, Quaternion.identity) > .05f
                    || Quaternion.Angle(body.localRotation, Quaternion.identity) > .05f)
                    errors.Add("Unexpected rotation on lock " + i + "; cannot derive safe retracted position.");
                bolts.Add(bolt);
                engagedPositions.Add(bolt.localPosition);
                var retracted = bolt.localPosition;
                // Both primitives share a parent. Put the bolt's forward tip inside its fixed body.
                retracted.z = body.localPosition.z + body.localScale.z * .5f - bolt.localScale.z * .5f - .002f;
                retractedPositions.Add(retracted);
            }
            var lamp = RequiredRenderer(lockColumn, "Lock_" + i + "_StatusLamp", errors);
            if (lamp) lamps.Add(lamp);
        }
        var headerLamp = RequiredRenderer(technicalNodes, "StatusBeacon_Header_Front", errors);
        if (headerLamp) lamps.Add(headerLamp);
        if (bolts.Count != 6 || lamps.Count != 4) errors.Add("Expected six lock bolts and four status lamps.");
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (!shader) errors.Add("The project's URP/Lit shader is missing.");
        if (guides) ValidateGuides(scene, guides, errors);
        if (errors.Count != 0) return "REFUSED (nothing changed):\n" + string.Join("\n", errors);

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Cycle 3 stage 2 state bindings");
        var report = new StringBuilder();
        try
        {
            Undo.RegisterFullObjectHierarchyUndo(installation.gameObject, "Bind revision-C capsule states");
            Undo.RegisterFullObjectHierarchyUndo(guides, "Disable EditorOnly blockout guides");
            int removedColliders = 0;
            foreach (var collider in guides.GetComponentsInChildren<Collider>(true))
            {
                Undo.DestroyObjectImmediate(collider);
                removedColliders++;
            }
            guides.SetActive(false);

            EnsureFolder(MaterialDirectory);
            var unstableMaterial = ShardMaterial(shader, "M_C3_Stage2_ShardUnstable", true);
            var stableMaterial = ShardMaterial(shader, "M_C3_Stage2_ShardStable", false);
            var lampMaterial = LampMaterial(shader);
            var view = Undo.AddComponent<CapsuleStateView>(installation.gameObject);
            view.carriage = carriage;
            view.closedCarriagePosition = carriage.localPosition;
            view.openCarriagePosition = carriage.localPosition + Vector3.forward * Cycle3Stage1Layout.CTravel;
            view.lockBolts = bolts.ToArray();
            view.engagedBoltPositions = engagedPositions.ToArray();
            view.retractedBoltPositions = retractedPositions.ToArray();
            view.damagedHiddenParts = damagedParts.Select(t => t.gameObject).ToArray();
            view.shardMarker = shard;
            view.unstableShardMaterial = unstableMaterial;
            view.stableShardMaterial = stableMaterial;
            view.statusLamps = lamps.ToArray();
            view.releaseButton = releaseButton;
            view.stateLampMaterial = lampMaterial;
            foreach (var lamp in lamps) lamp.sharedMaterial = lampMaterial;
            releaseButton.sharedMaterial = lampMaterial;

            var logicRoot = new GameObject(LogicRootName);
            SceneManager.MoveGameObjectToScene(logicRoot, scene);
            Undo.RegisterCreatedObjectUndo(logicRoot, "Create capsule logic outside LabRoot");
            var controller = Undo.AddComponent<CapsuleStateController>(logicRoot);
            controller.progress = progress[0];
            controller.view = view;
            controller.checkpointKey = "cycle3-main";
            view.Apply(CapsuleState.Damaged, false, CapsuleSubsystem.None);
            EditorUtility.SetDirty(view);
            EditorUtility.SetDirty(controller);
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            Undo.CollapseUndoOperations(undoGroup);

            report.AppendLine("APPLIED: stage-2 controller outside LabRoot; view bound to existing revision-C installation.");
            report.AppendLine("Explicit bindings: one carriage, six bolts, four lamps, two damaged-state parts, fixed shard marker, placeholder button.");
            report.AppendLine("Closed local carriage pose preserved; released pose is +Z 1.10 m. Each retracted bolt tip fits inside its fixed body.");
            report.AppendLine("Guides verified EditorOnly, disabled by default; removed guide colliders: " + removedColliders + ". No external script references into guides.");
            report.AppendLine("Initial view: Damaged, closed, sector unavailable. No Reality Mode, console or physical release interaction added.");
            report.AppendLine("Existing frame/installation colliders and layout preserved. Stage-2 preview materials saved in " + MaterialDirectory + ".");
            report.AppendLine("Scene marked dirty; inspect the bindings and save it explicitly after verification. No checkpoint was written.");
        }
        catch (Exception exception)
        {
            Undo.RevertAllDownToGroup(undoGroup);
            return "FAILED: reverted scene edits from this operation. New Stage2 material assets may remain.\n" + exception;
        }
        return report.ToString();
    }

    static T[] InScene<T>(Scene scene) where T : Component => scene.GetRootGameObjects()
        .SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

    static Transform Required(Transform parent, string name, List<string> errors)
    {
        // These are literal direct-child names; some approved blockout names contain '/'.
        // Transform.Find would interpret that character as a hierarchy separator.
        var matches = parent ? parent.Cast<Transform>().Where(t => t.name == name).ToArray() : new Transform[0];
        var child = matches.Length == 1 ? matches[0] : null;
        if (!child) errors.Add((matches.Length == 0 ? "Missing binding: " : "Ambiguous binding: ")
            + (parent ? parent.name : "<missing parent>") + "/" + name);
        return child;
    }

    static Renderer RequiredRenderer(Transform parent, string name, List<string> errors)
    {
        var child = Required(parent, name, errors);
        var renderer = child ? child.GetComponent<Renderer>() : null;
        if (child && !renderer) errors.Add("Missing renderer: " + child.name);
        return renderer;
    }

    static void ValidateGuides(Scene scene, GameObject guides, List<string> errors)
    {
        var guideTransforms = new HashSet<Transform>(guides.GetComponentsInChildren<Transform>(true));
        foreach (var component in guides.GetComponentsInChildren<Component>(true))
        {
            if (!component) { errors.Add("Missing script under the guides root; inspect before disabling it."); continue; }
            if (!(component is Transform) && !(component is MeshFilter) && !(component is MeshRenderer) && !(component is Collider))
                errors.Add("Unexpected guide component " + component.GetType().Name + " on " + component.name + ".");
        }
        // Gameplay dependencies live on scripts. Do not traverse every serialized mesh/light field
        // in the large laboratory scene just to check the small blockout-guide subtree.
        foreach (var component in InScene<MonoBehaviour>(scene))
        {
            if (!component || guideTransforms.Contains(component.transform)) continue;
            using (var serialized = new SerializedObject(component))
            {
                var property = serialized.GetIterator();
                while (property.Next(true))
                {
                    if (property.propertyType != SerializedPropertyType.ObjectReference || !property.objectReferenceValue) continue;
                    var targetObject = property.objectReferenceValue;
                    var target = targetObject is GameObject go ? go.transform : targetObject is Component c ? c.transform : null;
                    if (target && guideTransforms.Contains(target))
                        errors.Add("External guide reference: " + component.name + " [" + component.GetType().Name + "." + property.propertyPath + "] → " + target.name);
                }
            }
        }
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/');
        var parent = path.Substring(0, slash);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
    }

    static Material ShardMaterial(Shader shader, string name, bool transparent)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Material>(MaterialDirectory + "/" + name + ".mat");
        if (existing) return existing;
        var material = new Material(shader) { name = name };
        material.SetColor("_BaseColor", new Color(.85f, .055f, .025f, transparent ? .32f : 1f));
        material.SetFloat("_Metallic", 0f);
        material.SetFloat("_Smoothness", .5f);
        if (transparent)
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetShaderPassEnabled("ShadowCaster", false);
            material.renderQueue = (int)RenderQueue.Transparent;
        }
        ConfigurePreviewEmission(material, new Color(transparent ? .7f : 1.4f, .055f, .025f));
        AssetDatabase.CreateAsset(material, MaterialDirectory + "/" + name + ".mat");
        return material;
    }

    static Material LampMaterial(Shader shader)
    {
        const string name = "M_C3_Stage2_StatusLamp";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(MaterialDirectory + "/" + name + ".mat");
        if (existing) return existing;
        var material = new Material(shader) { name = name };
        material.SetColor("_BaseColor", new Color(.20f, .025f, .01f));
        material.SetFloat("_Metallic", 0f);
        material.SetFloat("_Smoothness", .4f);
        ConfigurePreviewEmission(material, new Color(.15f, .025f, .01f));
        AssetDatabase.CreateAsset(material, MaterialDirectory + "/" + name + ".mat");
        return material;
    }

    static void ConfigurePreviewEmission(Material material, Color seedEmission)
    {
        material.SetColor("_EmissionColor", seedEmission);
        // This URP version enables _EMISSION only when AnyEmissive is set (BaseShaderGUI).
        // None or a black seed is stripped during validation even when the runtime MPB emits light.
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        BaseShaderGUI.SetMaterialKeywords(material, UnityEditor.Rendering.Universal.ShaderGUI.LitGUI.SetMaterialKeywords);
        EditorUtility.SetDirty(material);
    }
}
#endif
