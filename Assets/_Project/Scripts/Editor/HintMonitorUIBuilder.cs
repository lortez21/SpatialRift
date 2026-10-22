#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using Object = UnityEngine.Object;

public static class HintMonitorUIBuilder
{
    public const string Root = "Assets/_Project/HintMonitor";
    public const string FontPath = Root + "/Fonts/Geologica-VariableFont_CRSV,SHRP,slnt,wght SDF.asset";
    public const string CatalogPath = Root + "/HintCatalog.asset";
    public const string OriginalTitlePath = Root + "/Art/AchievementsTitle_Original.png";
    public const string Backup = "AuditBackups/20261020-HintUI";
    static readonly Color Ink = Gray(.91f), Muted = Gray(.63f);
    static Color Gray(float value, float alpha = 1) => new Color(value, value, value, alpha);

    public static string Build()
    {
        if (Application.isPlaying || SceneManager.GetActiveScene().path != "Assets/_Project/Scenes/Maingame_MR.unity") return "REFUSED: Maingame_MR in Edit Mode required";
        var monitor = HintMonitorWallMountBuilder.Target();
        if (!monitor || monitor.name != "HintMonitor_Wall") return "REFUSED: missing wall monitor";
        if (monitor.GetComponentInChildren<HintMonitorPresenter>(true)) return "REFUSED: already built; preserve manual layout edits";
        var systems = Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (!systems.Any(s => s.isActiveAndEnabled && s.GetComponent<XRUIInputModule>())) return "REFUSED: existing active XR UI input module is required";
        var saved = SpatialRiftBridgeCommands.SaveSceneCopy(Backup + "/Before/Maingame_before_canvas.unity");
        if (!saved.StartsWith("copied")) return saved;
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (!font || !font.sourceFontFile || font.faceInfo.familyName != "Geologica") throw new InvalidOperationException("Original Geologica font and source are required");
        var catalog = AssetDatabase.LoadAssetAtPath<HintCatalog>(CatalogPath);
        if (!catalog)
        {
            catalog = ScriptableObject.CreateInstance<HintCatalog>(); catalog.entries = Defaults();
            catalog.themeIcons = new[] { Sprite("01_rings_color.png"), Sprite("02_reflectors_color.png"), Sprite("03_capsule_color.png") };
            catalog.questionMark = Sprite("question-sign_original.png");
            AssetDatabase.CreateAsset(catalog, CatalogPath);
        }
        // Retain the original face/style. Prewarm every UI character, including Cyrillic, for Android.
        font.isMultiAtlasTexturesEnabled = true;
        string chars = string.Concat(Enumerable.Range(32, 95).Select(i => (char)i))
            + string.Concat(Enumerable.Range(0x410, 64).Select(i => (char)i)) + "Ёё—…·«»";
        if (!font.TryAddCharacters(chars, out string missing) && !string.IsNullOrEmpty(missing)) throw new InvalidOperationException("Geologica missing glyphs: " + missing);
        foreach (var texture in font.atlasTextures) if (texture) EditorUtility.SetDirty(texture);
        EditorUtility.SetDirty(font); if (font.material) EditorUtility.SetDirty(font.material);

        var go = new GameObject("HintMonitor_Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup), typeof(TrackedDeviceGraphicRaycaster));
        Undo.RegisterCreatedObjectUndo(go, "Add editable hint screen");
        var rt = (RectTransform)go.transform; rt.SetParent(monitor, false);
        rt.sizeDelta = new Vector2(1600, 918); rt.localPosition = new Vector3(0, .393746f, .0545f);
        rt.localRotation = Quaternion.Euler(0, 180, 0); rt.localScale = Vector3.one * (.787832f * .984f / 1600f);
        var p = go.AddComponent<HintMonitorPresenter>(); p.catalog = catalog; p.font = font;
        p.canvas = go.GetComponent<Canvas>(); p.canvas.renderMode = RenderMode.WorldSpace; p.canvas.worldCamera = Camera.main;
        go.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2;
        p.screenGroup = go.GetComponent<CanvasGroup>();
        p.raycaster = go.GetComponent<TrackedDeviceGraphicRaycaster>(); p.raycaster.ignoreReversedGraphics = true;
        p.raycaster.checkFor3DOcclusion = true; p.raycaster.raycastTriggerInteraction = QueryTriggerInteraction.Ignore;
        p.reality = Object.FindFirstObjectByType<RealityShiftController>(FindObjectsInactive.Include);
        p.blue = Object.FindFirstObjectByType<RingPuzzleController>(FindObjectsInactive.Include);
        p.purple = Object.FindFirstObjectByType<GeneratorPuzzleController>(FindObjectsInactive.Include);
        p.red = Object.FindFirstObjectByType<RedCycleDirector>(FindObjectsInactive.Include);
        p.portal = Object.FindFirstObjectByType<PortalProgressController>(FindObjectsInactive.Include);
        p.tracking = Object.FindFirstObjectByType<QuestTrackingBootstrap>(FindObjectsInactive.Include);
        if (!p.reality || !p.blue || !p.purple || !p.red || !p.portal) throw new InvalidOperationException("Missing game binding");

        Image("00_Background", rt, 0, 0, 1600, 918, Gray(.035f));
        p.accentLine = Image("01_TopAccent", rt, 60, 6, 1480, 3, Color.clear);
        var header = Rect("02_Header", rt, 60, 28, 1480, 162);
        p.sectorText = Text("Sector", header, font, "", 0, 0, 1000, 32, 25, Muted);
        p.progressText = Text("ShardProgress", header, font, "", 1140, 0, 340, 32, 25, Muted, TextAlignmentOptions.Right);
        ConfigureOriginalTitle(Rect("Title", header, 0, 42, 1480, 108));
        Image("HeaderDivider", rt, 60, 190, 1480, 2, Gray(.18f));
        p.progressMarks = new Image[3];
        for (int i = 0; i < 3; i++) p.progressMarks[i] = Image("Progress_" + (i + 1), header, 1330 + i * 52, 44, 42, 4, p.pendingMark);

        var task = Rect("03_CurrentTask", rt, 60, 214, 1480, 238);
        Image("Background", task, 0, 0, 1480, 238, Gray(.055f));
        p.taskStripe = Image("Accent", task, 0, 0, 4, 238, Color.clear);
        p.taskIcon = Image("ColoredIcon", task, 31, 18, 206, 206, Color.white, catalog.themeIcons[0]);
        Text("SectionLabel", task, font, "ТЕКУЩАЯ ЗАДАЧА", 276, 15, 1100, 32, 25, Muted);
        p.taskTitle = Text("TaskTitle", task, font, "", 272, 58, 1150, 62, 46, Ink);
        p.taskBody = Text("TaskBody", task, font, "", 276, 130, 1138, 90, 34, Ink);

        var detail = Rect("04_DetailedHint", rt, 60, 474, 1480, 326);
        Image("Background", detail, 0, 0, 1480, 326, Gray(.07f));
        p.detailStripe = Image("Accent", detail, 0, 0, 4, 326, Color.clear);
        Image("SilhouetteBacking", detail, 31, 55, 206, 216, Gray(.16f));
        p.detailIcon = Image("Icon_SameSprite_BlackTint", detail, 40, 68, 188, 188, Color.black, catalog.themeIcons[0]);
        p.questionIcon = Image("Question_OriginalUserSprite", detail, 87, 107, 94, 110, Color.white, catalog.questionMark);
        p.detailStatus = Text("DetailStatus", detail, font, "", 276, 19, 1140, 32, 24, Muted);
        p.detailTitle = Text("DetailTitle", detail, font, "", 272, 59, 1150, 54, 40, Ink);
        p.detailBody = Text("DetailBody", detail, font, "", 276, 123, 1138, 174, 32, Muted);
        p.openButton = Button("Button_OpenHint", detail, font, "Открыть подсказку", 1064, 238, 360, 66);

        var footer = Rect("05_Footer", rt, 60, 831, 1480, 48);
        Image("Divider", footer, 0, -12, 1480, 2, Gray(.18f));
        p.footerText = Text("ProgressNote", footer, font, "", 0, 4, 950, 35, 25, Muted);
        p.countText = Text("HintCount", footer, font, "", 940, 4, 540, 35, 25, Muted, TextAlignmentOptions.Right);

        var modal = Rect("06_Confirmation_YesNo", rt, 0, 0, 1600, 918); p.confirmationPanel = modal.gameObject;
        var scrim = Image("InputBlocker", modal, 0, 0, 1600, 918, Gray(.01f, .95f)); scrim.raycastTarget = true;
        var dialog = Rect("Dialog", modal, 230, 165, 1140, 590);
        Image("Border", dialog, 0, 0, 1140, 590, Gray(.22f));
        Image("Panel", dialog, 2, 2, 1136, 586, Gray(.055f));
        Image("Question_OriginalUserSprite", dialog, 526, 30, 88, 100, Color.white, catalog.questionMark);
        Text("Title", dialog, font, "Открыть подсказку?", 60, 149, 1020, 76, 56, Ink, TextAlignmentOptions.Center);
        p.confirmStage = Text("CurrentStage", dialog, font, "", 55, 232, 1030, 60, 32, Gray(.75f), TextAlignmentOptions.Center);
        Text("Consequence", dialog, font, "Она подскажет, что делать дальше.\nЭто добавит 1 подсказку к результату.", 65, 306, 1010, 94, 34, Ink, TextAlignmentOptions.Center);
        p.noButton = Button("Button_No", dialog, font, "Нет", 86, 444, 440, 94);
        p.yesButton = Button("Button_Yes", dialog, font, "Да", 614, 444, 440, 94);
        p.yesButton.image.color = Gray(.24f);
        SetButtonColors(p.yesButton);

        // The scene's existing XR EventSystem owns both rays. Never create another rig or input module.
        p.EditorPreview(HintStage.FindTomograph, 0); Canvas.ForceUpdateCanvases();
        EditorUtility.SetDirty(p); EditorSceneManager.MarkSceneDirty(go.scene);
        AssetDatabase.SaveAssets(); EditorSceneManager.SaveScene(go.scene); Select();
        return "Built editable HintMonitor_Canvas. Original Geologica; original question mark; " + catalog.entries.Length + " stages; existing XR input modules=" + systems.Length;
    }

    public static void ConfigureOriginalTitle(RectTransform title)
    {
        // Keep the user's PNG byte-for-byte. UV framing excludes its transparent margins only.
        AssetDatabase.ImportAsset(OriginalTitlePath, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(OriginalTitlePath);
        if (!importer) throw new InvalidOperationException("Original achievements title image is required");
        importer.textureType = TextureImporterType.Default;
        importer.alphaIsTransparency = true; importer.mipmapEnabled = true;
        importer.filterMode = FilterMode.Trilinear; importer.sRGBTexture = true;
        importer.maxTextureSize = 2048; importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.isReadable = true; importer.SaveAndReimport();
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(OriginalTitlePath);
        var pixels = texture.GetPixels32(); int w = texture.width, h = texture.height;
        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (pixels[y * w + x].a > 8)
        { x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); }
        if (x1 < x0) throw new InvalidOperationException("Original title image is empty");
        x0 = Math.Max(0, x0 - 2); y0 = Math.Max(0, y0 - 2); x1 = Math.Min(w - 1, x1 + 2); y1 = Math.Min(h - 1, y1 + 2);
        var uv = new Rect((float)x0 / w, (float)y0 / h, (float)(x1 - x0 + 1) / w, (float)(y1 - y0 + 1) / h);
        importer.isReadable = false; importer.SaveAndReimport();
        var oldText = title.GetComponent<TMP_Text>(); if (oldText) Undo.DestroyObjectImmediate(oldText);
        var image = title.GetComponent<RawImage>(); if (!image) image = Undo.AddComponent<RawImage>(title.gameObject);
        image.texture = AssetDatabase.LoadAssetAtPath<Texture2D>(OriginalTitlePath);
        image.uvRect = uv; image.color = Color.white; image.raycastTarget = false;
        float height = 108, width = height * (x1 - x0 + 1f) / (y1 - y0 + 1f);
        title.sizeDelta = new Vector2(width, height); title.anchoredPosition = new Vector2((1480 - width) * .5f, -42);
        EditorUtility.SetDirty(image); EditorUtility.SetDirty(title);
    }

    static Sprite Sprite(string name)
    {
        string path = Root + "/Art/" + name; AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true; importer.mipmapEnabled = true; importer.filterMode = FilterMode.Trilinear;
        importer.sRGBTexture = true; importer.maxTextureSize = 2048; importer.textureCompression = TextureImporterCompression.Uncompressed;
        var settings = new TextureImporterSettings(); importer.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect; settings.spriteGenerateFallbackPhysicsShape = false;
        importer.SetTextureSettings(settings); importer.SaveAndReimport(); return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }
    static RectTransform Rect(string name, Transform parent, float x, float y, float w, float h)
    {
        var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); r.SetParent(parent, false);
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1); r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h); return r;
    }
    static Image Image(string name, Transform parent, float x, float y, float w, float h, Color color, Sprite sprite = null)
    {
        var r = Rect(name, parent, x, y, w, h); var image = r.gameObject.AddComponent<Image>();
        image.color = color; image.sprite = sprite; image.preserveAspect = sprite; image.raycastTarget = false; return image;
    }
    static TMP_Text Text(string name, Transform parent, TMP_FontAsset font, string value, float x, float y, float w, float h, float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.Left)
    {
        var r = Rect(name, parent, x, y, w, h); var t = r.gameObject.AddComponent<TextMeshProUGUI>();
        t.font = font; t.text = value; t.fontSize = size; t.color = color; t.alignment = align;
        t.enableAutoSizing = false; t.textWrappingMode = TextWrappingModes.Normal; t.overflowMode = TextOverflowModes.Overflow; t.raycastTarget = false;
        return t;
    }
    static Button Button(string name, Transform parent, TMP_FontAsset font, string label, float x, float y, float w, float h)
    {
        var image = Image(name, parent, x, y, w, h, Gray(.16f)); image.raycastTarget = true;
        var button = image.gameObject.AddComponent<Button>(); button.targetGraphic = image; button.navigation = new Navigation { mode = Navigation.Mode.None };
        SetButtonColors(button);
        Text("Label", image.transform, font, label, 14, 3, w - 28, h - 6, h > 80 ? 42 : 28, Ink, TextAlignmentOptions.Center);
        return button;
    }
    static void SetButtonColors(Button b)
    {
        // Color tint multiplies the authored background; use white for the idle multiplier.
        var c = ColorBlock.defaultColorBlock; c.normalColor = Color.white;
        c.highlightedColor = Gray(1.45f); c.pressedColor = Gray(.75f); c.selectedColor = Color.white;
        c.disabledColor = new Color(.5f, .5f, .5f); c.colorMultiplier = 1; c.fadeDuration = .09f; b.colors = c;
    }

    public static void ApplyGraphitePalette(HintMonitorPresenter p)
    {
        // Color-only migration: preserve user's authored transforms, text, fonts, sprites and click bindings.
        p.ink = Ink; p.muted = Muted; p.pendingMark = Gray(.25f);
        void Paint(string path, Color color) => p.transform.Find(path).GetComponent<Graphic>().color = color;
        Paint("00_Background", Gray(.035f));
        Paint("03_CurrentTask/Background", Gray(.055f));
        Paint("04_DetailedHint/Background", Gray(.07f));
        Paint("04_DetailedHint/SilhouetteBacking", Gray(.16f));
        Paint("HeaderDivider", Gray(.18f)); Paint("05_Footer/Divider", Gray(.18f));
        Paint("06_Confirmation_YesNo/InputBlocker", Gray(.01f, .95f));
        Paint("06_Confirmation_YesNo/Dialog/Border", Gray(.22f));
        Paint("06_Confirmation_YesNo/Dialog/Panel", Gray(.055f));
        p.accentLine.color = p.taskStripe.color = p.detailStripe.color = Color.clear;
        foreach (var t in p.GetComponentsInChildren<TMP_Text>(true)) t.color = Muted;
        foreach (var t in new[] { p.taskTitle, p.taskBody, p.detailTitle }) t.color = Ink;
        Paint("06_Confirmation_YesNo/Dialog/Title", Ink);
        Paint("06_Confirmation_YesNo/Dialog/Consequence", Ink); p.confirmStage.color = Gray(.75f);
        foreach (var b in new[] { p.openButton, p.noButton, p.yesButton })
        {
            b.image.color = b == p.yesButton ? Gray(.24f) : Gray(.16f); SetButtonColors(b);
            b.GetComponentInChildren<TMP_Text>(true).color = Ink; EditorUtility.SetDirty(b);
        }
        foreach (var g in p.GetComponentsInChildren<Graphic>(true)) EditorUtility.SetDirty(g);
        EditorUtility.SetDirty(p);
    }
    [MenuItem("Spatial Rift/Hint Monitor/Select editable Canvas")]
    public static void Select()
    {
        var p = Object.FindFirstObjectByType<HintMonitorPresenter>(FindObjectsInactive.Include); if (!p) return;
        Selection.activeGameObject = p.gameObject;
        var view = SceneView.lastActiveSceneView; if (!view) return;
        view.LookAtDirect(p.transform.position, p.transform.rotation, 1.8f); view.orthographic = false; view.Focus(); view.Repaint();
    }

    static HintEntry H(HintStage stage, int theme, string title, string objective, string detailed = "") => new HintEntry { stage = stage, theme = theme, title = title, objective = objective, detailed = detailed };
    public static HintEntry[] Defaults() => new[]
    {
        H(HintStage.FindTomograph, 0, "Найдите томограф", "Осмотрите лабораторию и найдите установку\nс тремя калибровочными кольцами.", "Ищите большой круглый сканер. Подойдите к кольцам перед ним: установка сообщит, чего не хватает для запуска."),
        H(HintStage.BlueShift, 0, "Восстановите калибровку", "Калибровочный сигнал находится\nв другом слое реальности.", "Удерживайте X рядом с томографом. В другом слое просканируйте два боковых узла голубой аномалии, затем её центр."),
        H(HintStage.BlueAnchors, 0, "Исследуйте голубую аномалию", "Восстановите связи с боковыми узлами.", "Наведите луч на доступный боковой узел и удерживайте Trigger до заполнения индикатора. Повторите со вторым узлом."),
        H(HintStage.BlueCore, 0, "Стабилизируйте сигнал", "Барьер открыт. Завершите калибровку\nцентрального узла.", "Удерживайте луч и Trigger на центральном ядре. Не уводите луч, пока сканирование не завершится."),
        H(HintStage.BlueReturn, 0, "Вернитесь к томографу", "Калибровка восстановлена.\nПродолжите работу в лаборатории.", "Удерживайте X, чтобы вернуться. Кольца томографа теперь доступны для настройки."),
        H(HintStage.BlueRings, 0, "Соедините энергетический контур", "Поверните три кольца так, чтобы\nих светящиеся участки совпали.", "Наведите луч на кольцо и нажимайте Trigger для поворота. Сопоставляйте светящиеся участки соседних колец, пока контур не замкнётся."),
        H(HintStage.BlueProcessing, 0, "Томограф работает", "Дождитесь завершения сканирования\nи появления голубого осколка."),
        H(HintStage.BlueShard, 0, "Активируйте голубой осколок", "Осколок готов. Возьмите его в руку.", "Возьмите осколок кнопкой Grip и удерживайте пару секунд. После активации он сам направится к порталу."),
        H(HintStage.FindGenerator, 1, "Найдите генератор", "Один осколок установлен.\nИсследуйте сектор генератора.", "Ищите установку с фиолетовым лучом и отражателями. Подойдите к её пульту и проверьте сообщение о маршруте."),
        H(HintStage.PurpleRoute, 1, "Восстановите фазовый маршрут", "Энергетические следы рассеяны\nмежду слоями реальности.", "Удерживайте X рядом с генератором. Сравнивайте символ в центре с доступными следами и сканируйте совпадающий. Повторите для всех звеньев."),
        H(HintStage.PurpleReturn, 1, "Вернитесь к генератору", "Маршрут восстановлен.\nНастройте отражатели в лаборатории.", "Удерживайте X для возврата. Используйте восстановленный порядок символов при настройке отражателей."),
        H(HintStage.PurpleReflectors, 1, "Направьте луч к приёмнику", "Проведите энергию через отражатели\nв восстановленном порядке.", "Поворачивайте отражатели лучом и Trigger. Начните с того, на который падает луч; направляйте его дальше по символам, затем к приёмнику."),
        H(HintStage.PurpleProcessing, 1, "Генератор накапливает энергию", "Маршрут замкнут.\nДождитесь появления фиолетового осколка."),
        H(HintStage.PurpleShard, 1, "Активируйте фиолетовый осколок", "Второй осколок готов к переносу.", "Возьмите осколок кнопкой Grip и удерживайте пару секунд. Не нужно нести его к раме — после активации он полетит сам."),
        H(HintStage.FindCapsule, 2, "Найдите сектор стабилизации", "Два осколка установлены.\nОсмотрите капсулу через операторскую.", "Найдите операторскую с окном на капсулу. Подойдите к монитору: диагностика покажет состояние контейнера."),
        H(HintStage.RedShift, 2, "Восстановите контейнер", "Компоненты контейнера смещены\nв другой слой реальности.", "Удерживайте X в операторской. На сборочном стенде подготовьте основание, проверяйте компоненты в приборе и собирайте исправные узлы."),
        H(HintStage.RedFrame, 2, "Подготовьте сборочный стенд", "Разложите опоры и выровняйте основание.", "Возьмите красные ручки опор кнопкой Grip и отогните их до упора. Затем поверните регулятор уровня, совместив точку с центром кольца."),
        H(HintStage.RedComponents, 2, "Проверьте компоненты", "Определите, какие детали исправны\nи какие требуют ремонта.", "Поместите компонент в прибор, закройте крышку и сделайте два оборота рукояткой вперёд. Следуйте результату проверки; неподходящие детали не устанавливайте."),
        H(HintStage.RedAssembly, 2, "Соберите контейнер", "Установите восстановленные узлы\nи закрепите оболочку.", "Совмещайте символы картриджей и гнёзд. Зафиксируйте гироскоп поворотом, закройте крышку и защёлки, затем установите восстановленное кольцо."),
        H(HintStage.RedCore, 2, "Перенесите ядро", "Используйте переносчик и промежуточные\nподставки. Ядро нестабильно.", "Закрепите оболочку и раскройте её двумя руками. Возьмите обе рукояти переносчика на Grip и перемещайте ядро через подставки I и II к контейнеру."),
        H(HintStage.RedSeal, 2, "Герметизируйте контейнер", "Ядро внутри. Закройте замки\nи завершите фиксацию.", "Прижмите крышку, закройте замки I, II и III по порядку. Затяните кольцо обеими руками и переведите рычаг в положение LOCK."),
        H(HintStage.RedReturn, 2, "Вернитесь в операторскую", "Контейнер собран.\nЗавершите стабилизацию в лаборатории.", "Удерживайте X для возврата. На мониторе операторской станут доступны питание, охлаждение и давление."),
        H(HintStage.RedStabilization, 2, "Стабилизируйте капсулу", "Удержите питание, охлаждение и давление\nв допустимых диапазонах.", "Сначала настройте питание, затем охлаждение и сброс давления. Параметры влияют друг на друга: удерживайте все три индикатора в норме до завершения проверки."),
        H(HintStage.RedRelease, 2, "Выполните ручной выпуск", "Капсула стабильна.\nПерейдите в камеру содержания.", "Пройдите через открывшуюся дверь к капсуле. Нажмите кнопку на стойке рядом с ней и дождитесь сброса давления и открытия оболочки."),
        H(HintStage.RedOpening, 2, "Капсула открывается", "Идёт сброс давления.\nДождитесь завершения открытия."),
        H(HintStage.RedShard, 2, "Активируйте красный осколок", "Последний осколок доступен\nв открытой капсуле.", "Возьмите красный осколок кнопкой Grip и удерживайте пару секунд. После активации он сам займёт последнее гнездо портала."),
        H(HintStage.ShardTransit, 0, "Осколок направляется к порталу", "Дождитесь его установки в гнездо."),
        H(HintStage.PortalActivate, 2, "Активируйте портал", "Все три осколка на месте.\nВернитесь к портальной установке.", "Дождитесь окончания реакции осколка. Наведите луч на центральный узел портала и нажмите Trigger."),
        H(HintStage.PortalOpening, 2, "Портал раскрывается", "Три канала объединяются.\nДождитесь устойчивого прохода."),
        H(HintStage.PortalEnter, 2, "Пора возвращаться", "Портал стабилен.\nПройдите через него, когда будете готовы.", "Подойдите к порталу спереди и физически шагните через центр. Касание рукой не завершает переход."),
        H(HintStage.Completed, 2, "Вы вернулись", "Прохождение завершено.")
    };
}

public static partial class SpatialRiftBridgeCommands
{
    public static string HintUIBuild(string a) => HintMonitorUIBuilder.Build();
    public static string HintUISelect(string a) { HintMonitorUIBuilder.Select(); return "Editable hint Canvas selected"; }
    public static string HintUIPreview(string a)
    {
        if (Application.isPlaying) return "REFUSED: edit preview only";
        var p = Object.FindFirstObjectByType<HintMonitorPresenter>(FindObjectsInactive.Include);
        var parts = a.Split('|'); var stage = (HintStage)Enum.Parse(typeof(HintStage), parts[0]);
        p.EditorPreview(stage, parts.Length > 1 ? int.Parse(parts[1]) : 0); Canvas.ForceUpdateCanvases();
        return "Preview only: " + stage + "; no gameplay progress changed";
    }
}
#endif
