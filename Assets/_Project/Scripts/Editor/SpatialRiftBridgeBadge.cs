#if UNITY_EDITOR
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static partial class SpatialRiftBridgeCommands
{
    // Targeted menu-only change: leaves the manually adjusted canvas and the other props alone.
    public static string PolishResearchBadge(string args)
    {
        if (EditorApplication.isPlaying) return "REFUSED: stop Play Mode first";
        var menu = Object.FindFirstObjectByType<MainMenuController>(FindObjectsInactive.Include);
        if (!menu || !menu.workspace) return "Menu not open";
        var ws = menu.workspace.transform;
        var binder = ws.GetComponentsInChildren<Transform>(true).First(t => t.name == "Prop_RedResearchBinder");
        var badge = ws.GetComponentsInChildren<Transform>(true).First(t => t.name == "Prop_ResearcherBadge");
        var cover = binder.GetComponentsInChildren<MeshFilter>().First(t => t.name == "Binder");
        var font = badge.GetComponentInChildren<TMP_Text>(true).font;
        Undo.RegisterFullObjectHierarchyUndo(binder.gameObject, "Polish menu research badge");
        Undo.RegisterFullObjectHierarchyUndo(badge.gameObject, "Polish menu research badge");

        var paper = BadgeMaterial("M_MenuBadgeIvory", new Color(.72f, .84f, .87f, 1));
        var ink = BadgeMaterial("M_MenuBadgeInk", new Color(.025f, .09f, .13f, 1));
        var cyan = BadgeMaterial("M_MenuBadgeCyan", new Color(.08f, .57f, .66f, 1));
        var old = badge.Find("ReadableBadge"); if (old) Object.DestroyImmediate(old.gameObject);
        foreach (Transform child in badge) child.gameObject.SetActive(false);
        badge.SetParent(binder, true);
        badge.position = cover.transform.TransformPoint(new Vector3(.16f, cover.sharedMesh.bounds.min.y - .018f, .43f));
        badge.rotation = binder.rotation * Quaternion.Euler(-90, 0, 0);
        badge.localScale = Vector3.one / binder.lossyScale.x;
        var floating = badge.GetComponent<FloatingProp>(); if (floating) floating.enabled = false;
        var intro = menu.intro;
        if (intro) { Undo.RecordObject(intro, "Attach research badge to dossier"); intro.props = intro.props.Where(p => p && p.transform != badge).ToArray(); }

        var root = new GameObject("ReadableBadge").transform; root.SetParent(badge, false);
        var mesh = BadgeCardMesh();
        GameObject Card(string name, Vector3 pos, Vector3 scale, Material mat)
        {
            var g = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)); g.transform.SetParent(root, false);
            g.transform.localPosition = pos; g.transform.localScale = scale;
            g.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return g;
        }
        void Shape(string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
        {
            var g = GameObject.CreatePrimitive(type); g.name = name; g.transform.SetParent(root, false);
            g.transform.localPosition = pos; g.transform.localScale = scale; Object.DestroyImmediate(g.GetComponent<Collider>());
            var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        }
        void Label(string name, string text, Vector3 pos, Vector2 size, float fontSize, Color color)
        {
            var g = new GameObject(name, typeof(TextMeshPro)); g.transform.SetParent(root, false); g.transform.localPosition = pos;
            var t = g.GetComponent<TextMeshPro>(); t.font = font; t.text = text; t.fontSize = fontSize;
            t.fontStyle = FontStyles.Bold; t.color = color; t.alignment = TextAlignmentOptions.Center;
            t.rectTransform.sizeDelta = size; t.textWrappingMode = TextWrappingModes.NoWrap;
            var r = t.GetComponent<MeshRenderer>(); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            t.ForceMeshUpdate();
        }
        var navy = new Color(.025f, .09f, .13f, 1);
        Card("ProtectiveRim", Vector3.zero, new Vector3(.118f, .164f, .003f), ink);
        Card("IdentityCard", new Vector3(0, 0, -.0018f), new Vector3(.112f, .158f, .001f), paper);
        Shape("Header", PrimitiveType.Cube, new Vector3(0, .048f, -.0026f), new Vector3(.109f, .035f, .0008f), ink);
        Label("AccessTitle", "LAB ACCESS", new Vector3(0, .048f, -.0033f), new Vector2(.102f, .025f), .16f, new Color(.83f, .97f, 1));
        Shape("HeaderRule", PrimitiveType.Cube, new Vector3(0, .029f, -.0026f), new Vector3(.108f, .003f, .0008f), cyan);
        Shape("PortraitPanel", PrimitiveType.Cube, new Vector3(-.027f, -.001f, -.0026f), new Vector3(.038f, .043f, .0008f), cyan);
        Shape("PortraitHead", PrimitiveType.Sphere, new Vector3(-.027f, .0055f, -.0034f), new Vector3(.014f, .017f, .0012f), ink);
        Shape("PortraitShoulders", PrimitiveType.Sphere, new Vector3(-.027f, -.012f, -.0034f), new Vector3(.027f, .014f, .0012f), ink);
        Label("Role", "RIFT\nRESEARCH", new Vector3(.021f, .002f, -.0033f), new Vector2(.057f, .039f), .108f, navy);
        Label("Identification", "ID  SR-017", new Vector3(0, -.038f, -.0033f), new Vector2(.096f, .020f), .135f, navy);
        for (int i = 0; i < 15; i++)
            Shape("Barcode_" + i, PrimitiveType.Cube, new Vector3(-.04f + i * .0056f, -.060f, -.0026f), new Vector3(i % 3 == 0 ? .003f : .0015f, .012f, .0008f), ink);
        // A short opaque clip overlaps the top edge, with a visible punched slot in the card.
        Card("ClipBody", new Vector3(0, .082f, -.003f), new Vector3(.021f, .031f, .004f), ink);
        Card("ClipMetalFace", new Vector3(0, .084f, -.0055f), new Vector3(.014f, .021f, .001f), paper);
        Shape("ClipSlot", PrimitiveType.Cube, new Vector3(0, .084f, -.0062f), new Vector3(.007f, .005f, .001f), ink);
        EditorSceneManager.MarkSceneDirty(menu.gameObject.scene);
        AssetDatabase.SaveAssets();
        return "Badge: opaque ID card 118 x 164 mm, parent=" + badge.parent.name + "; independent hover=" + (floating && floating.enabled) + "; suction roots=" + (intro ? intro.props.Length : -1) + "; scene not saved";
    }

    static Material BadgeMaterial(string name, Color color)
    {
        string path = "Assets/_Project/MainMenu/Materials/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat) { mat = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(mat, path); }
        mat.SetColor("_BaseColor", color); mat.SetFloat("_Cull", 0); EditorUtility.SetDirty(mat); return mat;
    }

    static Mesh BadgeCardMesh()
    {
        const string path = "Assets/_Project/MainMenu/Prefabs/MenuBadgeBeveledCard.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path); if (mesh) return mesh;
        var corners = new[] { new Vector2(-.44f,-.5f), new Vector2(.44f,-.5f), new Vector2(.5f,-.44f), new Vector2(.5f,.44f), new Vector2(.44f,.5f), new Vector2(-.44f,.5f), new Vector2(-.5f,.44f), new Vector2(-.5f,-.44f) };
        var vertices = new Vector3[18]; vertices[16] = new Vector3(0,0,-.5f); vertices[17] = new Vector3(0,0,.5f);
        var triangles = new System.Collections.Generic.List<int>();
        for (int i=0; i<8; i++) { vertices[i]=new Vector3(corners[i].x,corners[i].y,-.5f); vertices[i+8]=new Vector3(corners[i].x,corners[i].y,.5f); }
        for (int i=0; i<8; i++) { int j=(i+1)%8; triangles.AddRange(new[] {16,j,i,17,i+8,j+8,i,j,j+8,i,j+8,i+8}); }
        mesh = new Mesh { name="MenuBadgeBeveledCard", vertices=vertices, triangles=triangles.ToArray() }; mesh.RecalculateNormals(); mesh.RecalculateBounds(); AssetDatabase.CreateAsset(mesh,path); return mesh;
    }

    public static string BadgeCloseup(string args)
    {
        var menu = Object.FindFirstObjectByType<MainMenuController>(FindObjectsInactive.Include);
        if (!menu) return "Menu not open";
        var badge = menu.workspace.GetComponentsInChildren<Transform>(true).First(t => t.name == "Prop_ResearcherBadge");
        var go = new GameObject("BadgeReviewCamera") { hideFlags=HideFlags.HideAndDontSave };
        try {
            var cam = go.AddComponent<Camera>(); cam.transform.SetPositionAndRotation(badge.position - badge.forward*.5f + badge.up*.026f, badge.rotation);
            cam.fieldOfView=30; cam.nearClipPlane=.01f; cam.farClipPlane=10; cam.clearFlags=CameraClearFlags.SolidColor; cam.backgroundColor=menu.editorPassthroughStandIn; cam.allowHDR=false;
            return MainMenuVisualReview.Capture(cam,args);
        } finally { Object.DestroyImmediate(go); }
    }
}
#endif
