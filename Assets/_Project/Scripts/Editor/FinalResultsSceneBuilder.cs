#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using Object = UnityEngine.Object;

/// <summary>One-time assembly, never run on startup: the resulting scene is the editable source of truth.</summary>
public static class FinalResultsSceneBuilder
{
    public const string ScenePath = "Assets/_Project/Scenes/FinalResults_MR.unity";
    public const string ArtPath = "Assets/_Project/FinalResults/Art/ResultsPanel.png";
    const string FontPath = "Assets/_Project/FinalResults/Results_Inter_SDF.asset";

    [MenuItem("Spatial Rift/Final Results/Open editable scene")]
    public static void OpenEditable()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("Stop Play Mode before editing the result layout."); return; }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene(ScenePath);
        SelectCanvas();
    }

    public static void SelectCanvas()
    {
        var ui = Object.FindFirstObjectByType<FinalResultsPresenter>(FindObjectsInactive.Include);
        if (!ui || !ui.resultsCanvas) return;
        Selection.activeGameObject = ui.resultsCanvas.gameObject;
        var view = SceneView.lastActiveSceneView;
        if (view)
        {
            var t = ui.resultsCanvas.transform;
            view.orthographic = false; view.LookAtDirect(t.position, t.rotation, 1.0f); view.Focus(); view.Repaint();
        }
    }

    public static string Build()
    {
        if (EditorApplication.isPlaying) return "REFUSED: stop Play Mode";
        if (File.Exists(ScenePath)) return "REFUSED: final scene already exists; preserve manual edits";
        var active = SceneManager.GetActiveScene();
        if (active.isDirty) return "REFUSED: active scene has unsaved changes";
        AssetDatabase.ImportAsset(ArtPath, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(ArtPath);
        importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true; importer.mipmapEnabled = true; importer.sRGBTexture = true;
        importer.maxTextureSize = 2048; importer.filterMode = FilterMode.Trilinear;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        var settings = new TextureImporterSettings(); importer.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect; settings.spriteGenerateFallbackPhysicsShape = false;
        importer.SetTextureSettings(settings); importer.SaveAndReimport();
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (!font)
        {
            var source = AssetDatabase.LoadAssetAtPath<Font>("Assets/MobileARTemplateAssets/UI/Fonts/Inter-Regular.ttf");
            font = TMP_FontAsset.CreateFontAsset(source, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
                2048, 2048, AtlasPopulationMode.Dynamic, true);
            font.name = "Results_Inter_SDF";
            AssetDatabase.CreateAsset(font, FontPath);
            AssetDatabase.AddObjectToAsset(font.material, font);
            foreach (var tex in font.atlasTextures) if (tex) AssetDatabase.AddObjectToAsset(tex, font);
            string chars = string.Concat(Enumerable.Range(32, 95).Select(i => (char)i))
                + string.Concat(Enumerable.Range(0x400, 96).Select(i => (char)i)) + "—…";
            font.TryAddCharacters(chars, out string missing);
            if (!string.IsNullOrEmpty(missing)) Debug.LogWarning("[FinalResults] Font missing optional characters: " + missing);
            EditorUtility.SetDirty(font);
        }
        var target = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(target);
        var sourceScene = EditorSceneManager.OpenPreviewScene(MainMenuSceneBuilder.MenuScenePath);
        try
        {
            // Clone the intact authored menu hierarchy as a unit so all internal references remap.
            // This preview scene is discarded; MainMenu_MR on disk is never changed.
            var sourceRoot = new GameObject("FinalHome_Presentation");
            SceneManager.MoveGameObjectToScene(sourceRoot, sourceScene);
            foreach (var go in sourceScene.GetRootGameObjects())
                if (go.name == "MainMenu_System" || go.name == "MenuAnchor" || go.name == "MenuSoftLight")
                    go.transform.SetParent(sourceRoot.transform, true);
            var root = Object.Instantiate(sourceRoot);
            root.name = "FinalHome_Presentation"; SceneManager.MoveGameObjectToScene(root, target);
            var menu = root.GetComponentInChildren<MainMenuController>(true);
            if (!menu || !menu.intro || !menu.workspace || !menu.menuAnchor) throw new InvalidOperationException("Incomplete original menu");
            menu.origin = null; menu.bootstrap = null; menu.arCamera = null;
            // The main scene already owns the audio router. Every copied source retains its mixer group.
            foreach (var router in root.GetComponentsInChildren<SpatialRiftAudioRouter>(true)) Object.DestroyImmediate(router);
            var oldCanvas = menu.canvasGroup;
            var uiRoot = new GameObject("UI_Presentation", typeof(RectTransform), typeof(CanvasGroup));
            uiRoot.transform.SetParent(menu.menuAnchor, false);
            oldCanvas.transform.SetParent(uiRoot.transform, false);
            menu.canvasGroup = uiRoot.GetComponent<CanvasGroup>();
            menu.distance = 1.85f;
            menu.menuAnchor.position = new Vector3(0, 1.55f, 1.85f);
            var softLight = root.GetComponentsInChildren<Light>(true).FirstOrDefault(l => l.name == "MenuSoftLight");
            if (softLight) softLight.transform.SetParent(menu.menuAnchor, false);
            // Preserve the props themselves; give the wider result panel comfortable clearance.
            foreach (Transform prop in menu.workspace.transform)
            {
                if (!prop.GetComponent<FloatingProp>()) continue;
                var pos = prop.localPosition; pos.x += Mathf.Sign(pos.x) * (pos.x < 0 ? .27f : .16f); prop.localPosition = pos;
            }
            var presenter = menu.gameObject.AddComponent<FinalResultsPresenter>(); menu.results = presenter;
            presenter.menuGroup = oldCanvas;
            var canvasGo = new GameObject("FinalResults_Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(TrackedDeviceGraphicRaycaster), typeof(CanvasGroup));
            canvasGo.transform.SetParent(uiRoot.transform, false);
            var rt = (RectTransform)canvasGo.transform; rt.localScale = Vector3.one * .001f; rt.sizeDelta = new Vector2(1400, 880);
            var canvas = canvasGo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace;
            var scaler = canvasGo.GetComponent<CanvasScaler>(); scaler.dynamicPixelsPerUnit = 2;
            canvasGo.GetComponent<TrackedDeviceGraphicRaycaster>().ignoreReversedGraphics = true;
            presenter.resultsCanvas = canvas; presenter.resultGroup = canvasGo.GetComponent<CanvasGroup>();
            foreach (var c in root.GetComponentsInChildren<Canvas>(true)) c.worldCamera = null;
            var artwork = AssetDatabase.LoadAssetAtPath<Sprite>(ArtPath);
            Image("01_Background", rt, artwork, Vector2.zero, new Vector2(1320, 792), Color.white);
            Text("02_Title", rt, font, "ВЫ ВЕРНУЛИСЬ", new Vector2(0, 248), new Vector2(1120, 86), 61, TextAlignmentOptions.Center, true);
            presenter.recordText = Text("03_RecordStatus", rt, font, "ПРОХОЖДЕНИЕ ЗАВЕРШЕНО", new Vector2(0, 185), new Vector2(1120, 42), 24, TextAlignmentOptions.Center, false);
            presenter.recordText.color = new Color(.48f, .77f, .85f);
            var data = Rect("04_ResultData", rt, new Vector2(0, 15), new Vector2(1110, 268));
            Image("Backing", data, null, Vector2.zero, new Vector2(1110, 268), new Color(.015f, .025f, .035f, .5f));
            Image("Divider_Vertical", data, null, new Vector2(140, 0), new Vector2(1.5f, 238), new Color(.35f, .49f, .55f, .65f));
            Image("Divider_Right", data, null, new Vector2(355, 0), new Vector2(375, 1.5f), new Color(.35f, .49f, .55f, .65f));
            Image("Underline", data, null, new Vector2(0, -134), new Vector2(1110, 2), new Color(.15f, .7f, .8f, .6f));
            Text("Time_Label", data, font, "ВРЕМЯ ПРОХОЖДЕНИЯ", new Vector2(-212, 94), new Vector2(600, 42), 28, TextAlignmentOptions.Left, true);
            presenter.elapsedText = Text("Time_Value", data, font, "18:42", new Vector2(-205, -24), new Vector2(620, 200), 118, TextAlignmentOptions.Left, true);
            Text("Best_Label", data, font, "ЛУЧШЕЕ ВРЕМЯ", new Vector2(355, 100), new Vector2(375, 35), 25, TextAlignmentOptions.Left, true);
            presenter.bestText = Text("Best_Value", data, font, "17:36", new Vector2(355, 48), new Vector2(375, 80), 50, TextAlignmentOptions.Left, true);
            Text("Hints_Label", data, font, "ПОДРОБНЫЕ ПОДСКАЗКИ", new Vector2(355, -32), new Vector2(375, 35), 22, TextAlignmentOptions.Left, true);
            presenter.hintText = Text("Hints_Value", data, font, "2", new Vector2(355, -82), new Vector2(375, 80), 50, TextAlignmentOptions.Left, true);
            var actions = Rect("05_Actions", rt, new Vector2(0, -245), new Vector2(1120, 220));
            presenter.replayButton = Button("Button_Replay", "ПОВТОРИТЬ", actions, font, new Vector2(-285, 0));
            presenter.menuButton = Button("Button_MainMenu", "ГЛАВНОЕ МЕНЮ", actions, font, new Vector2(285, 0));
            var line = Image("06_TransitionSweep", rt, null, new Vector2(0, 320), new Vector2(1140, 2), new Color(.5f, .88f, 1f));
            presenter.transitionLine = line.rectTransform;
            presenter.transitionGroup = line.gameObject.AddComponent<CanvasGroup>(); presenter.transitionGroup.alpha = 0; presenter.transitionGroup.blocksRaycasts = false;
            oldCanvas.gameObject.SetActive(false);
            RenderSettings.skybox = null; RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.55f, .6f, .7f); RenderSettings.fog = false;
            EditorSceneManager.SaveScene(target, ScenePath);
            var scenes = EditorBuildSettings.scenes.ToList();
            if (!scenes.Any(s => s.path == ScenePath)) scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = canvasGo;
            return "Built " + ScenePath + "; source menu unchanged; " + menu.intro.props.Length + " original props; original VO=" + menu.intro.voiceClip.name;
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(sourceScene);
            SceneManager.SetActiveScene(active);
            EditorSceneManager.CloseScene(target, true);
        }
    }

    static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); rt.SetParent(parent, false);
        rt.anchoredPosition = position; rt.sizeDelta = size; return rt;
    }
    static Image Image(string name, Transform parent, Sprite sprite, Vector2 position, Vector2 size, Color color)
    {
        var rt = Rect(name, parent, position, size); var image = rt.gameObject.AddComponent<Image>();
        image.sprite = sprite; image.color = color; image.raycastTarget = false; image.preserveAspect = sprite; return image;
    }
    static TMP_Text Text(string name, Transform parent, TMP_FontAsset font, string value, Vector2 pos, Vector2 size, float pointSize, TextAlignmentOptions alignment, bool bold)
    {
        var rt = Rect(name, parent, pos, size); var text = rt.gameObject.AddComponent<TextMeshProUGUI>();
        text.font = font; text.text = value; text.fontSize = pointSize; text.alignment = alignment;
        text.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
        text.color = new Color(.9f, .94f, .97f); text.raycastTarget = false;
        text.textWrappingMode = TextWrappingModes.NoWrap; text.overflowMode = TextOverflowModes.Ellipsis;
        return text;
    }
    static Button Button(string name, string label, Transform parent, TMP_FontAsset font, Vector2 position)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/MainMenu/Prefabs/UI_MenuButton.prefab");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent); go.name = name;
        var rt = (RectTransform)go.transform; rt.anchoredPosition = position; rt.sizeDelta = new Vector2(530, 530 * 732f / 1860f);
        var image = go.GetComponent<Image>(); image.raycastPadding = new Vector4(0, rt.sizeDelta.y * 210f / 732f, 0, rt.sizeDelta.y * 189f / 732f);
        var text = go.GetComponentInChildren<TMP_Text>(); text.text = label; text.font = font; text.fontSize = 31;
        text.characterSpacing = 1; text.fontStyle = FontStyles.Bold; text.overflowMode = TextOverflowModes.Ellipsis;
        return go.GetComponent<Button>();
    }
}

public static partial class SpatialRiftBridgeCommands
{
    public static string ResultsBuild(string a) => FinalResultsSceneBuilder.Build();
    public static string ResultsOpen(string a)
    {
        if (EditorApplication.isPlaying || SceneManager.GetActiveScene().isDirty) return "REFUSED: playing or unsaved scene";
        EditorSceneManager.OpenScene(FinalResultsSceneBuilder.ScenePath); FinalResultsSceneBuilder.SelectCanvas();
        return "Editable final Canvas selected; Play stopped.";
    }
    public static string ResultsState(string a)
    {
        var menu = Object.FindFirstObjectByType<MainMenuController>(FindObjectsInactive.Include);
        return $"gameplay={SpatialRiftFlow.GameplayActive} completed={SpatialRiftFlow.IsGameCompleted} clock={RunResults.Clock.Running} result={RunResults.LastSeconds:F2} best={RunResults.BestSeconds:F2} hints={RunResults.LastDetailedHints} menu={(menu ? menu.State.ToString() : "none")} scenes={SceneManager.sceneCount}";
    }
}
#endif
