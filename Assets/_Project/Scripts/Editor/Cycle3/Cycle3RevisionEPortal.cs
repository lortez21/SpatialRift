#if UNITY_EDITOR
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Red-only textured central lightning. Retains revision-D shard sizing and seating.</summary>
public static class Cycle3RevisionEPortal
{
    const string Directory = "Assets/_Project/Cycle3/RevisionE/Portal";
    const string TexturePath = "Assets/_Project/Textures/Portal.png";
    const string MaterialPath = Directory + "/M_C3E_CentralRedLightning.mat";

    public static string Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return "REFUSED: stop Play Mode.";
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != Cycle3Stage3Setup.ScenePath) return "REFUSED: open Maingame_MR.";
        var portal = Object.FindFirstObjectByType<PortalProgressController>(FindObjectsInactive.Include);
        var cracks = portal ? portal.transform.Find("PortalCracks") : null;
        var old = cracks ? cracks.Find("Crack_Red") : null;
        var oldRenderer = old ? old.GetComponent<SpriteRenderer>() : null;
        var shader = Shader.Find("SpatialRift/RevisionE/RedCentralLightning");
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Cycle3/RevisionD/Portal/RedFissure_UnitSprite.asset");
        if (!portal || !portal.RedReaction || !oldRenderer || !texture || !sprite || !shader)
            return "REFUSED: missing revision-D red crack, reaction, unit sprite, source lightning texture or shader.";
        if (ShaderUtil.ShaderHasError(shader)) return "REFUSED: revision-E lightning shader has an import error.";

        EnsureFolder(Directory);
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (!material)
        {
            material = new Material(shader) { name = "M_C3E_CentralRedLightning" };
            AssetDatabase.CreateAsset(material, MaterialPath);
        }
        material.SetTexture("_CrackTex", texture);
        material.SetColor("_Color", new Color(1.15f, .006f, .020f, 1));
        material.SetFloat("_Reveal", -.1f);
        material.SetFloat("_EdgeIntensity", 0);
        material.SetFloat("_CoreIntensity", 1.35f);
        material.SetFloat("_HaloIntensity", .38f);
        material.SetFloat("_BranchSpread", 1.08f);
        material.SetFloat("_CenterBow", .14f);
        EditorUtility.SetDirty(material);

        Vector3 position = old.position;
        Quaternion rotation = old.rotation;
        float height = oldRenderer.bounds.size.y;
        if (height < 1) return "REFUSED: red crack height is not the full portal presentation.";
        bool same = oldRenderer.sharedMaterial == material;
        if (!same)
        {
            var archive = Child(cracks, "RevisionE_RedCrack_Archive (EditorOnly)");
            archive.gameObject.tag = "EditorOnly";
            archive.gameObject.SetActive(false);
            Undo.SetTransformParent(old, archive, "Archive revision-D red filament");
            old.name = "Crack_Red_RevisionD_Filament";
            old.gameObject.SetActive(false);
        }
        var current = same ? old : Child(cracks, "Crack_Red");
        var renderer = current.GetComponent<SpriteRenderer>();
        if (!renderer) renderer = Undo.AddComponent<SpriteRenderer>(current.gameObject);
        Undo.RecordObjects(new Object[] { current, renderer, portal.RedReaction }, "Revision E central red lightning");
        current.SetPositionAndRotation(position, rotation);
        current.localScale = Vector3.one;
        Vector3 inheritedScale = current.lossyScale;
        const float width = .66f;
        current.localScale = new Vector3(width / Mathf.Abs(inheritedScale.x), height / Mathf.Abs(inheritedScale.y), 1 / Mathf.Abs(inheritedScale.z));
        renderer.sprite = sprite;
        renderer.sharedMaterial = material;
        renderer.color = Color.white;
        renderer.sortingOrder = 12;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        current.gameObject.SetActive(false);

        var reaction = new SerializedObject(portal.RedReaction);
        reaction.FindProperty("crackObject").objectReferenceValue = current.gameObject;
        reaction.FindProperty("crackRenderer").objectReferenceValue = renderer;
        reaction.FindProperty("revealEdgeIntensity").floatValue = 2.4f;
        reaction.ApplyModifiedProperties();
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        var report = new StringBuilder("Revision E central textured red lightning applied.\n");
        report.AppendLine("Existing texture reused without edits: " + TexturePath + " (" + texture.width + " x " + texture.height + ").");
        report.AppendLine("Presentation " + width.ToString("F3") + " x " + height.ToString("F3") + " m; original fine filament with crimson corona, broad silhouette centering, alpha compositing and top-to-bottom reveal.");
        report.AppendLine("Blue/purple sprites, materials and reaction settings untouched. Shard size, colliders, flight route and seated pose untouched.");
        report.AppendLine("Previous D red filament preserved in disabled EditorOnly archive; no portal activation.");
        return report.ToString();
    }

    static Transform Child(Transform parent, string name)
    {
        var found = parent.Cast<Transform>().FirstOrDefault(t => t.name == name);
        if (found) return found;
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Create revision-E portal visual");
        go.transform.SetParent(parent, false);
        return go.transform;
    }
    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int split = path.LastIndexOf('/');
        EnsureFolder(path.Substring(0, split));
        AssetDatabase.CreateFolder(path.Substring(0, split), path.Substring(split + 1));
    }
}
#endif
