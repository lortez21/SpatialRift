#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>
/// Editor-only, re-runnable assembly of the main menu / intro portal:
/// 1) ImportAssets — audio import settings, UI kit sprites (Sprite 2D/UI, alpha, 9-slice borders), shared
///    AudioMixer (Music + SFX, exposed MusicVolume / SFXVolume), own materials.
/// 2) Build — creates MainMenu_MR.unity (copy of the existing rig, menu canvas, workspace props, systems), the
///    project wrapper VFX_IntroPortal01 around the purchased Vefects Dark Portal 01 (Fade In / Loop / Fade Out —
///    nested prefabs with close-range presentation overrides), the free-standing temporary intro portal in both scenes (never inside
///    PortalSystem), writes the Build scene order, saves. Arrival in Maingame_MR uses the EXISTING entrance start.
/// Third-party assets are never modified: props are instanced copies stripped in the new scene only,
/// materials are new assets under Assets/_Project/MainMenu.
/// </summary>
public static class MainMenuSceneBuilder
{
    public const string Root = "Assets/_Project/MainMenu";
    public const string SpriteDir = "Assets/_Project/UI/MainMenu/Sprites";
    public const string MenuScenePath = "Assets/_Project/Scenes/MainMenu_MR.unity";
    public const string GameScenePath = "Assets/_Project/Scenes/Maingame_MR.unity";
    public const string MixerPath = "Assets/_Project/Audio/SpatialRift_Master.mixer";
    const string MusicPath = "Assets/_Project/Audio/Music/MUS_MainMenu_SpatialRift.wav";
    const string VoicePath = "Assets/_Project/Audio/Voice/VO_Player_WhatIsThis_RU.mp3";
    const string ClickPath = "Assets/_Project/Audio/SFX/SFX_UI_Click.wav";
    const string SpawnPath = "Assets/_Project/Audio/SFX/SFX_IntroPortal_Spawn.wav";
    const string SuctionPath = "Assets/_Project/Audio/SFX/SFX_IntroPortal_Suction.wav";
    const string CollapsePath = "Assets/_Project/Audio/SFX/SFX_IntroPortal_Collapse.wav";
    const string FontPath = "Assets/_Project/RealityMode/Fonts/Exo2MediumItalic_SDF.asset";
    const string PropSetPath = "Assets/_Project/RealityMode/Presentation/ScientistLorePropSet.prefab";
    const string CrystalPrefabPath = "Assets/_Project/Assets/SineVFX/TranslucentCrystals/Prefabs/Crystalsv01.prefab";
    const string CrystalMaterialSource = "Assets/_Project/Puzzle2/Materials/M_Shard_Crystal_Purple.mat";
    const string HoloMaterialSource = "Assets/_Project/Assets/Holograms/Materials/Examples/Basic/Grid_Hologram_Empty.mat";
    const string ButtonPrefabPath = Root + "/Prefabs/UI_MenuButton.prefab";
    public const string IntroPortalPrefabPath = Root + "/Prefabs/VFX_IntroPortal01.prefab";
    const string VefectsDir = "Assets/Vefects/Dark Portal VFX URP/VFX/Dark Portal/Particles/Loop/";
    const string VefectsFadeIn = VefectsDir + "VFX_Dark_Portal_01_Loop_Fade_In.prefab";
    const string VefectsLoop = VefectsDir + "VFX_Dark_Portal_01_Loop.prefab";
    const string VefectsFadeOut = VefectsDir + "VFX_Dark_Portal_01_Loop_Fade_Out.prefab";
    /// <summary>Mesh envelope height; the visible aperture floats in front of the tracked gaze.</summary>
    const float IntroPortalHeight = 1.9f;

    static readonly Dictionary<string, Vector4> Borders = new Dictionary<string, Vector4>
    {   // L, B, R, T in pixels (transparent padding included)
        { "Button_Idle", new Vector4(200, 230, 200, 230) }, { "Button_Hover", new Vector4(200, 230, 200, 230) }, { "Button_Pressed", new Vector4(200, 230, 200, 230) },
        { "Panel_MainMenu", new Vector4(170, 200, 170, 200) }, { "Panel_Settings", new Vector4(170, 200, 170, 200) },
        { "Panel_Background", new Vector4(180, 180, 180, 180) }, { "Settings_Row_Background", new Vector4(230, 200, 230, 200) },
        { "Slider_Track", new Vector4(80, 200, 80, 200) },
    };
    static readonly string[] SpriteNames = { "Button_Hover", "Button_Idle", "Button_Pressed", "Logo_Rift_Backdrop", "Logo_SpatialRift", "Panel_Background",
        "Panel_MainMenu", "Panel_Settings", "Settings_Row_Background", "Shard_Blue", "Shard_Purple", "Shard_Red", "Slider_Fill", "Slider_Handle", "Slider_Track" };

    static StringBuilder log;
    static void L(string s) { log.AppendLine(s); }

    // =====================================================================================
    // 1. Assets
    // =====================================================================================
    public static string ImportAssets()
    {
        log = new StringBuilder();
        if (EditorApplication.isPlaying) return "REFUSED: playing";
        foreach (var d in new[] { Root, Root + "/Materials", Root + "/Prefabs", Root + "/Textures", Root + "/Shaders" }) EnsureFolder(d);

        // Audio: canonical files placed by hand (no substitutes). Import settings only.
        SetAudio(MusicPath, AudioClipLoadType.CompressedInMemory, .7f, false);
        SetAudio(VoicePath, AudioClipLoadType.DecompressOnLoad, .8f, true);
        foreach (var p in new[] { ClickPath, SpawnPath, SuctionPath, CollapsePath }) SetAudio(p, AudioClipLoadType.DecompressOnLoad, .8f, false);

        // UI kit: every PNG separately as Sprite (2D and UI), alpha transparency, 9-slice borders.
        foreach (var n in SpriteNames)
        {
            var path = SpriteDir + "/" + n + ".png";
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!ti) { L("MISSING sprite " + path); continue; }
            ti.textureType = TextureImporterType.Sprite; ti.spriteImportMode = SpriteImportMode.Single;
            ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.alphaIsTransparency = true; ti.sRGBTexture = true;
            ti.mipmapEnabled = true; ti.filterMode = FilterMode.Trilinear; ti.wrapMode = TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.maxTextureSize = 2048; ti.spritePixelsPerUnit = 100;
            ti.spriteBorder = Borders.TryGetValue(n, out var b) ? b : Vector4.zero;
            var s = new TextureImporterSettings(); ti.ReadTextureSettings(s);
            s.spriteMeshType = SpriteMeshType.FullRect; s.spriteGenerateFallbackPhysicsShape = false; s.spriteAlignment = (int)SpriteAlignment.Center;
            ti.SetTextureSettings(s);
            ti.SaveAndReimport();
            L($"sprite {n}: border {ti.spriteBorder}");
        }
        var mote = AssetImporter.GetAtPath(Root + "/Textures/T_RiftMote.png") as TextureImporter;
        if (mote) { mote.textureType = TextureImporterType.Default; mote.alphaSource = TextureImporterAlphaSource.FromInput; mote.alphaIsTransparency = true; mote.wrapMode = TextureWrapMode.Clamp; mote.mipmapEnabled = true; mote.SaveAndReimport(); }

        var mixer = CreateMixer();
        L("mixer: " + (mixer ? AssetDatabase.GetAssetPath(mixer) + " groups=" + string.Join(",", mixer.FindMatchingGroups("").Select(g => g.name)) : "FAILED"));

        // Own materials.
        var overlayMat = MakeMaterial("M_ComfortOverlay", Shader.Find("SpatialRift/ComfortOverlay"));
        var particles = MakeMaterial("M_RiftParticles", Shader.Find("Universal Render Pipeline/Particles/Unlit"));
        ConfigureAdditiveParticles(particles, AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/T_RiftMote.png"), new Color(.55f, .75f, 1f, 1));
        var lines = MakeMaterial("M_MenuHoloLine", Shader.Find("Universal Render Pipeline/Particles/Unlit"));
        ConfigureAdditiveParticles(lines, null, new Color(.45f, .85f, 1f, 1));
        var metal = MakeMaterial("M_MenuInstallationMetal", Shader.Find("Universal Render Pipeline/Lit"));
        metal.SetColor("_BaseColor", new Color(.16f, .18f, .21f)); metal.SetFloat("_Metallic", .7f); metal.SetFloat("_Smoothness", .55f);
        metal.EnableKeyword("_EMISSION"); metal.SetColor("_EmissionColor", new Color(.02f, .06f, .1f)); EditorUtility.SetDirty(metal);
        CopyMaterial(HoloMaterialSource, "M_MenuHologramSheet", new Color(.35f, .8f, 1f, 1));
        CopyMaterial(CrystalMaterialSource, "M_MenuCrystalUnstable", null);
        AssetDatabase.SaveAssets();
        L($"materials: overlay={(bool)overlayMat} particles={(bool)particles}");
        return log.ToString();
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        var parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/'); EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }

    static void SetAudio(string path, AudioClipLoadType load, float quality, bool mono)
    {
        var ai = AssetImporter.GetAtPath(path) as AudioImporter;
        if (!ai) { L("MISSING audio " + path); return; }
        var s = ai.defaultSampleSettings;
        s.loadType = load; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = quality;
        s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate; s.preloadAudioData = true;
        ai.defaultSampleSettings = s; ai.forceToMono = mono; ai.loadInBackground = false;
        ai.SaveAndReimport();
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        L($"audio {path}: {(clip ? clip.length.ToString("F2") + " s, " + clip.channels + " ch, " + clip.frequency + " Hz" : "?")} load={load}");
    }

    static Material MakeMaterial(string name, Shader shader)
    {
        var path = Root + "/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!shader) { L("MISSING shader for " + name); return m; }
        if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        else m.shader = shader;
        EditorUtility.SetDirty(m); return m;
    }

    static void CopyMaterial(string source, string name, Color? tint)
    {
        var src = AssetDatabase.LoadAssetAtPath<Material>(source);
        var path = Root + "/Materials/" + name + ".mat";
        if (!src) { L("MISSING material source " + source); return; }
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(src) { name = name }; AssetDatabase.CreateAsset(m, path); }
        else { m.shader = src.shader; m.CopyPropertiesFromMaterial(src); }
        if (tint.HasValue)
            for (int i = 0; i < m.shader.GetPropertyCount(); i++)
                if (m.shader.GetPropertyType(i) == UnityEngine.Rendering.ShaderPropertyType.Color && m.shader.GetPropertyName(i).IndexOf("color", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var c = tint.Value; var old = m.GetColor(m.shader.GetPropertyName(i));
                    m.SetColor(m.shader.GetPropertyName(i), new Color(c.r * Mathf.Max(1, old.maxColorComponent), c.g * Mathf.Max(1, old.maxColorComponent), c.b * Mathf.Max(1, old.maxColorComponent), old.a));
                    L($"  {name}.{m.shader.GetPropertyName(i)} tinted");
                }
        EditorUtility.SetDirty(m);
    }

    static void ConfigureAdditiveParticles(Material m, Texture2D tex, Color color)
    {
        if (!m) return;
        m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 2); // transparent, additive
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.One);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_ZWrite", 0); m.renderQueue = (int)RenderQueue.Transparent;
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.EnableKeyword("_BLENDMODE_ADD");
        if (tex) m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", color);
        EditorUtility.SetDirty(m);
    }

    // ---------- AudioMixer through the Editor's own mixer controller (same as Create ▸ Audio Mixer) ----------
    static MethodInfo Method(Type t, string name, int args) =>
        t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static).FirstOrDefault(m => m.Name == name && m.GetParameters().Length == args);

    static object FindGuid(object o, int depth)
    {
        if (o == null || depth > 2) return null;
        if (o is GUID) return o;
        foreach (var f in o.GetType().GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        {
            if (f.FieldType == typeof(GUID)) return f.GetValue(o);
            if (!f.FieldType.IsPrimitive && f.FieldType != typeof(string)) { var r = FindGuid(f.GetValue(o), depth + 1); if (r != null) return r; }
        }
        return null;
    }

    public static AudioMixer CreateMixer()
    {
        var existing = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
        if (existing && existing.FindMatchingGroups("Music").Length > 0 && existing.FindMatchingGroups("SFX").Length > 0) return existing;
        EnsureFolder("Assets/_Project/Audio");
        var ctlType = typeof(Editor).Assembly.GetType("UnityEditor.Audio.AudioMixerController");
        // An incomplete mixer can only be one this builder created moments ago: recreate it cleanly.
        if (existing) { AssetDatabase.DeleteAsset(MixerPath); L("recreating incomplete mixer"); }
        object ctl = Method(ctlType, "CreateMixerControllerAtPath", 1).Invoke(null, new object[] { MixerPath });
        var master = ctlType.GetProperty("masterGroup", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).GetValue(ctl);
        var create = Method(ctlType, "CreateNewGroup", 2);
        var addChild = Method(ctlType, "AddChildToParent", 2);
        var expose = Method(ctlType, "AddExposedParameter", 1);
        var names = new Dictionary<string, string> { { "Music", SpatialRiftAudioSettings.MusicParameter }, { "SFX", SpatialRiftAudioSettings.SfxParameter } };
        var guids = new Dictionary<string, object>();
        foreach (var kv in names)
        {
            var g = create.Invoke(ctl, new object[] { kv.Key, false });
            addChild.Invoke(ctl, new[] { g, master });
            var guid = Method(g.GetType(), "GetGUIDForVolume", 0).Invoke(g, null);
            var ptype = expose.GetParameters()[0].ParameterType;
            object arg = guid;
            if (!ptype.IsInstanceOfType(guid))
            {
                // Unity 6: AddExposedParameter(AudioParameterPath) — volume path of this group.
                var pathType = ptype.Assembly.GetTypes().FirstOrDefault(t => t.Name == "AudioGroupParameterPath" && ptype.IsAssignableFrom(t));
                var ctor = pathType?.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).FirstOrDefault(c => c.GetParameters().Length == 2);
                if (ctor == null) throw new InvalidOperationException("No AudioGroupParameterPath(group, guid) constructor; ctors: " + string.Join("; ", (pathType?.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) ?? new ConstructorInfo[0]).Select(c => c.ToString())));
                arg = ctor.Invoke(new[] { g, guid });
            }
            expose.Invoke(ctl, new[] { arg });
            guids[kv.Value] = guid;
        }
        var prop = ctlType.GetProperty("exposedParameters", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        var arr = (Array)prop.GetValue(ctl);
        for (int i = 0; i < arr.Length; i++)
        {
            var el = arr.GetValue(i); var et = el.GetType();
            var nf = et.GetField("name", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            var elGuid = FindGuid(el, 0);
            foreach (var kv in guids) if (elGuid != null && elGuid.Equals(kv.Value)) { nf.SetValue(el, kv.Key); arr.SetValue(el, i); }
        }
        prop.SetValue(ctl, arr);
        Method(ctlType, "OnChangedExposedParameter", 0)?.Invoke(ctl, null);
        EditorUtility.SetDirty((UnityEngine.Object)ctl);
        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(MixerPath);
        return AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
    }

    // =====================================================================================
    // 2. Scenes
    // =====================================================================================
    public static string Build()
    {
        log = new StringBuilder();
        if (EditorApplication.isPlaying) return "REFUSED: playing";
        var game = SceneManager.GetActiveScene();
        if (game.path != GameScenePath) return "REFUSED: open " + GameScenePath + " first (active: " + game.path + ")";
        if (SceneManager.sceneCount != 1) return "REFUSED: close other scenes first";
        if (game.isDirty) return "REFUSED: Maingame_MR has unsaved changes";

        var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
        var music = mixer ? mixer.FindMatchingGroups("Music").FirstOrDefault() : null;
        var sfx = mixer ? mixer.FindMatchingGroups("SFX").FirstOrDefault() : null;
        if (!mixer || !music || !sfx) return "REFUSED: mixer missing — run ImportAssets";
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        CopyMaterial(CrystalMaterialSource, "M_MenuCrystalUnstable", null);
        var sp = SpriteNames.ToDictionary(n => n, n => AssetDatabase.LoadAssetAtPath<Sprite>(SpriteDir + "/" + n + ".png"));
        foreach (var kv in sp) if (!kv.Value) return "REFUSED: sprite missing " + kv.Key;
        var mats = new Dictionary<string, Material>();
        foreach (var n in new[] { "M_ComfortOverlay", "M_RiftParticles", "M_MenuHoloLine", "M_MenuInstallationMetal", "M_MenuHologramSheet", "M_MenuCrystalUnstable" })
        {
            mats[n] = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/" + n + ".mat");
            if (!mats[n]) return "REFUSED: material missing " + n;
        }
        var meshes = BuiltinMeshes();
        var clip = new Func<string, AudioClip>(p => AssetDatabase.LoadAssetAtPath<AudioClip>(p));

        var buttonPrefab = BuildButtonPrefab(sp, font);
        var portalPrefab = BuildIntroPortalPrefab();
        if (!portalPrefab) return "REFUSED: Vefects Portal 01 prefabs missing\n" + log;

        // ---------------- MainMenu_MR ----------------
        var srcSetup = game.GetRootGameObjects().First(g => g.name == "XR_Setup");
        var srcSim = game.GetRootGameObjects().FirstOrDefault(g => g.name == "XR Interaction Simulator");
        var menuScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(menuScene);

        var setup = CopyInto(srcSetup, menuScene);
        GameObject sim = srcSim ? CopyInto(srcSim, menuScene) : null;
        if (sim) sim.SetActive(false);
        var origin = setup.GetComponentInChildren<XROrigin>(true);
        origin.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        var eye = origin.Camera;
        var forwardMarker = new GameObject("MainMenu_StartupForward").transform; // +Z; spawn floor at the world origin
        SceneManager.MoveGameObjectToScene(forwardMarker.gameObject, menuScene);
        var boot = origin.GetComponent<QuestTrackingBootstrap>();
        boot.entrance = forwardMarker; boot.startupForward = forwardMarker; boot.spawnFloor = Vector3.zero;
        var map = new Dictionary<GameObject, GameObject> { { srcSetup, setup } };
        if (srcSim && sim) map[srcSim] = sim;
        int crossRefs = FixCrossSceneReferences(menuScene, map);
        L($"menu rig copied: XR_Setup (+simulator inactive={sim != null}); cross-scene refs cleared={crossRefs}");

        // Invisible floor safety collider (the menu has no geometry; keeps the capsule stable). Not visible, no renderer.
        var floor = new GameObject("MenuFloorSafety");
        SceneManager.MoveGameObjectToScene(floor, menuScene);
        var fc = floor.AddComponent<BoxCollider>(); fc.size = new Vector3(30, .02f, 30); fc.center = new Vector3(0, -.01f, 0);

        // Lighting for the props: one soft directional light, no shadows; flat cool ambient; no skybox.
        RenderSettings.skybox = null; RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.55f, .6f, .7f);
        RenderSettings.fog = false;
        var lightGo = new GameObject("MenuSoftLight"); SceneManager.MoveGameObjectToScene(lightGo, menuScene);
        var light = lightGo.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.1f; light.color = new Color(.85f, .92f, 1f);
        light.shadows = LightShadows.None; lightGo.transform.rotation = Quaternion.Euler(40, -30, 0);

        // Systems root.
        var system = new GameObject("MainMenu_System"); SceneManager.MoveGameObjectToScene(system, menuScene);
        var router = system.AddComponent<SpatialRiftAudioRouter>(); router.mixer = mixer; router.musicGroup = music; router.sfxGroup = sfx;
        var controller = system.AddComponent<MainMenuController>();
        var intro = system.AddComponent<IntroPortalSequence>();
        var looper = system.AddComponent<MenuMusicLooper>();
        looper.clip = clip(MusicPath); looper.volume = .2f; looper.loopStartAt = 55.5f; looper.loopFadeIn = .15f; looper.firstFadeIn = 1.2f;
        looper.sourceA = Source(system.transform, "Music Pass A", music, 0, .2f); looper.sourceB = Source(system.transform, "Music Pass B", music, 0, .2f);
        var clickSrc = Source(system.transform, "UI Click (2D)", sfx, 0, .9f); clickSrc.clip = clip(ClickPath);
        var voice = Source(system.transform, "VO Player (2D)", sfx, 0, 1f); voice.clip = clip(VoicePath);

        // Menu anchor (placed once at runtime).
        var anchor = new GameObject("MenuAnchor").transform; SceneManager.MoveGameObjectToScene(anchor.gameObject, menuScene);
        anchor.position = new Vector3(0, 1.55f, 1.5f); // edit-time preview only; MainMenuController places it once at runtime

        // ---- Canvas ----
        var canvasGo = new GameObject("MainMenu_Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(TrackedDeviceGraphicRaycaster), typeof(CanvasGroup));
        canvasGo.layer = 0; // Default: the rig camera's culling mask is not changed for the menu
        var crt = canvasGo.GetComponent<RectTransform>(); crt.SetParent(anchor, false);
        crt.sizeDelta = new Vector2(1000, 1000); crt.localScale = Vector3.one * .001f; crt.localPosition = Vector3.zero;
        var canvas = canvasGo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = eye;
        var scaler = canvasGo.GetComponent<CanvasScaler>(); scaler.dynamicPixelsPerUnit = 2; scaler.referencePixelsPerUnit = 100;
        var raycaster = canvasGo.GetComponent<TrackedDeviceGraphicRaycaster>(); raycaster.ignoreReversedGraphics = true;
        var canvasGroup = canvasGo.GetComponent<CanvasGroup>();

        // Native portrait artwork, with a shared header and a spacious navigation column.
        // Do not flatten the supplied panel to fit a prescribed rectangle.
        var panelSize = new Vector2(820, 820 * sp["Panel_MainMenu"].rect.height / sp["Panel_MainMenu"].rect.width);
        var panelPos = new Vector2(0, -40);
        var mainPanel = UIImage("Panel_MainMenu", crt, sp["Panel_MainMenu"], panelPos, panelSize, false).rectTransform;
        var mainGroup = mainPanel.gameObject.AddComponent<CanvasGroup>();
        // Logo belongs to the whole canvas (stays during SETTINGS), joined to the top edge of the panel.
        var logoRoot = new GameObject("LogoRoot", typeof(RectTransform), typeof(Canvas)).GetComponent<RectTransform>();
        logoRoot.SetParent(crt, false); logoRoot.anchoredPosition = new Vector2(0, 335); logoRoot.sizeDelta = new Vector2(740, 390);
        var backdrop = UIImage("Logo_Rift_Backdrop", logoRoot, sp["Logo_Rift_Backdrop"], new Vector2(0, -6), new Vector2(740, 740 * 887f / 1774f), false);
        backdrop.color = new Color(1, 1, 1, .7f);
        var logoImg = UIImage("Logo_SpatialRift", logoRoot, sp["Logo_SpatialRift"], new Vector2(0, 4), new Vector2(680, 680 * 943f / 1717f), false);
        var shardBlue = Shard("Shard_Blue", logoRoot, sp["Shard_Blue"], new Vector2(-334, 48), 76, 1343f / 908f, 12, new Color(.45f, .8f, 1f, .3f));
        var shardPurple = Shard("Shard_Purple", logoRoot, sp["Shard_Purple"], new Vector2(268, 132), 62, 1259f / 1207f, -8, new Color(.75f, .5f, 1f, .3f));
        var shardRed = Shard("Shard_Red", logoRoot, sp["Shard_Red"], new Vector2(339, -65), 68, 1289f / 1162f, 18, new Color(1f, .4f, .45f, .3f));
        var logoAnim = logoRoot.gameObject.AddComponent<MenuLogoAnimator>();
        logoAnim.backdrop = backdrop;
        logoAnim.shards = new[]
        {
            new MenuLogoAnimator.Shard { rect = shardBlue.rect, glow = shardBlue.glow, phase = 0f, floatAmplitude = 8, swayDegrees = 4 },
            new MenuLogoAnimator.Shard { rect = shardPurple.rect, glow = shardPurple.glow, phase = 2.1f, floatAmplitude = 7, swayDegrees = 5 },
            new MenuLogoAnimator.Shard { rect = shardRed.rect, glow = shardRed.glow, phase = 4.2f, floatAmplitude = 8, swayDegrees = 4 },
        };
        var start = ButtonInstance(buttonPrefab, mainPanel, "Button_START", "START", new Vector2(0, 105), sp, true);
        var settings = ButtonInstance(buttonPrefab, mainPanel, "Button_SETTINGS", "SETTINGS", new Vector2(0, -70), sp, false);
        var exit = ButtonInstance(buttonPrefab, mainPanel, "Button_EXIT", "EXIT", new Vector2(0, -245), sp, false);

        // Panel_Settings: same place and visual volume as the main panel.
        var setPanel = UIImage("Panel_Settings", crt, sp["Panel_Settings"], panelPos, panelSize, false).rectTransform;
        var setGroup = setPanel.gameObject.AddComponent<CanvasGroup>();
        var title = Text("Title_SETTINGS", setPanel, font, "SETTINGS", 38, new Vector2(0, 165), new Vector2(560, 55), TextAlignmentOptions.Center);
        title.characterSpacing = 8;
        var rowSfx = Row("Row_SoundEffects", setPanel, sp, font, "SOUND EFFECTS", new Vector2(0, 15), out var sfxSlider, out var sfxFill);
        var rowMusic = Row("Row_Music", setPanel, sp, font, "MUSIC", new Vector2(0, -170), out var musicSlider, out var musicFill);
        var back = ButtonInstance(buttonPrefab, setPanel, "Button_BACK", "BACK", new Vector2(0, -360), sp, false);
        setPanel.gameObject.SetActive(false);
        // One shared header must render above BOTH panels, including while SETTINGS crossfades.
        logoRoot.SetAsLastSibling();
        L($"canvas: native portrait panel {panelSize.x / 1000f:F2}x{panelSize.y / 1000f:F2} m, logo 0.68 m, buttons 0.60 m");

        // ---- Workspace props (3D, not part of the canvas) ----
        var workspace = new GameObject("ScientistWorkspace").transform; workspace.SetParent(anchor, false);
        var props = BuildWorkspace(workspace, mats, meshes, sp, font);

        // ---- Temporary intro portal (real Vefects Portal 01 wrapper), free-standing; placed at START ----
        var portalGo = (GameObject)PrefabUtility.InstantiatePrefab(portalPrefab, menuScene);
        portalGo.name = "IntroPortal_Vefects01";
        portalGo.transform.SetParent(anchor, false); portalGo.transform.localPosition = new Vector3(0, -.5f, -.3f); portalGo.transform.localRotation = Quaternion.identity;
        var portal = portalGo.GetComponent<IntroPortalVFX>();
        var wind = WindParticles(portalGo.transform, mats["M_RiftParticles"]);
        var pa = Source(portalGo.transform, "Portal SFX A (3D)", sfx, .8f, .85f);
        var pb = Source(portalGo.transform, "Portal SFX B (3D)", sfx, .8f, .85f);
        var ambient = AmbientMotes(workspace, mats["M_RiftParticles"]);

        // ---- Wiring ----
        controller.origin = origin; controller.bootstrap = boot; controller.arCamera = eye.GetComponent<ARCameraManager>();
        controller.menuAnchor = anchor; controller.canvasGroup = canvasGroup; controller.mainPanel = mainGroup; controller.settingsPanel = setGroup;
        controller.startButton = start; controller.settingsButton = settings; controller.exitButton = exit; controller.backButton = back;
        controller.sfxSlider = sfxSlider; controller.musicSlider = musicSlider; controller.sfxFill = sfxFill; controller.musicFill = musicFill;
        controller.logo = logoAnim; controller.workspace = workspace.gameObject; controller.mixer = mixer; controller.clickSource = clickSrc;
        controller.music = looper; controller.intro = intro;
        intro.portalRoot = portalGo.transform; intro.portal = portal; intro.windParticles = wind; intro.ambientParticles = ambient; intro.portalDistance = 1.3f;
        intro.props = props; intro.startButton = start.transform as RectTransform; intro.startButtonGlow = start.transform.Find("Glow").GetComponent<Image>();
        intro.portalAudio = pa; intro.portalAudio2 = pb; intro.voice = voice;
        intro.spawnClip = clip(SpawnPath); intro.suctionClip = clip(SuctionPath); intro.voiceClip = clip(VoicePath);
        intro.overlaySphere = meshes["Sphere"]; intro.overlayMaterial = mats["M_ComfortOverlay"];

        EditorSceneManager.MarkSceneDirty(menuScene);
        bool menuSaved = EditorSceneManager.SaveScene(menuScene, MenuScenePath);
        L("MainMenu_MR saved=" + menuSaved);

        // ---------------- Maingame_MR arrival ----------------
        SceneManager.SetActiveScene(game);
        EditorSceneManager.CloseScene(menuScene, true);
        L(BuildArrival(game, portalPrefab, mats, meshes, mixer, music, sfx, clip(CollapsePath)));
        L(Verify(game));
        EditorSceneManager.MarkSceneDirty(game);
        bool gameSaved = EditorSceneManager.SaveScene(game);
        L("Maingame_MR saved=" + gameSaved);

        // ---------------- Build order ----------------
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(MenuScenePath, true), new EditorBuildSettingsScene(GameScenePath, true) };
        AssetDatabase.SaveAssets();
        L("Build scenes: " + string.Join(" | ", EditorBuildSettings.scenes.Select(s => s.path)));
        return log.ToString();
    }

    static Dictionary<string, Mesh> BuiltinMeshes()
    {
        var d = new Dictionary<string, Mesh>();
        foreach (var t in new[] { PrimitiveType.Quad, PrimitiveType.Sphere, PrimitiveType.Cylinder, PrimitiveType.Cube })
        {
            var g = GameObject.CreatePrimitive(t); d[t.ToString()] = g.GetComponent<MeshFilter>().sharedMesh; UnityEngine.Object.DestroyImmediate(g);
        }
        return d;
    }

    static GameObject CopyInto(GameObject src, Scene scene)
    {
        var copy = UnityEngine.Object.Instantiate(src);
        copy.name = src.name;
        SceneManager.MoveGameObjectToScene(copy, scene);
        return copy;
    }

    static string RelPath(Transform t, Transform root) => t == root ? "" : (t.parent == root ? t.name : RelPath(t.parent, root) + "/" + t.name);

    /// <summary>Remaps serialized references from the copies to their own copied counterparts; anything else
    /// that still points into Maingame_MR is cleared (logged). Never leaves a cross-scene reference.</summary>
    static int FixCrossSceneReferences(Scene scene, Dictionary<GameObject, GameObject> map)
    {
        int n = 0;
        UnityEngine.Object Remap(GameObject target, UnityEngine.Object o)
        {
            foreach (var kv in map)
            {
                if (!target.transform.IsChildOf(kv.Key.transform)) continue;
                var rel = RelPath(target.transform, kv.Key.transform);
                var copy = rel.Length == 0 ? kv.Value.transform : kv.Value.transform.Find(rel);
                if (!copy) return null;
                if (o is GameObject) return copy.gameObject;
                var comps = target.GetComponents(o.GetType()); int idx = Array.IndexOf(comps, o);
                var copies = copy.GetComponents(o.GetType());
                return idx >= 0 && idx < copies.Length ? copies[idx] : null;
            }
            return null;
        }
        foreach (var root in map.Values)
        {
            if (!root) continue;
            foreach (var c in root.GetComponentsInChildren<Component>(true))
            {
                if (!c) continue;
                var so = new SerializedObject(c); var it = so.GetIterator(); bool changed = false;
                while (it.Next(true))
                {
                    if (it.propertyType != SerializedPropertyType.ObjectReference) continue;
                    var o = it.objectReferenceValue;
                    if (!o || EditorUtility.IsPersistent(o)) continue;
                    var go = o is GameObject g ? g : o is Component cc ? cc.gameObject : null;
                    if (go && go.scene != scene)
                    {
                        var mapped = Remap(go, o);
                        L($"  cross-scene ref {c.GetType().Name}.{it.propertyPath} → {go.name}: {(mapped ? "remapped to copy" : "cleared")}");
                        it.objectReferenceValue = mapped; changed = true; n++;
                    }
                }
                if (changed) so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
        return n;
    }

    static AudioSource Source(Transform parent, string name, AudioMixerGroup group, float spatial, float volume)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        var s = go.AddComponent<AudioSource>();
        s.playOnAwake = false; s.loop = false; s.outputAudioMixerGroup = group; s.spatialBlend = spatial; s.volume = volume; s.dopplerLevel = 0;
        s.rolloffMode = AudioRolloffMode.Logarithmic; s.minDistance = 1.5f; s.maxDistance = 20;
        return s;
    }

    // ---------- UI helpers ----------
    static Image UIImage(string name, Transform parent, Sprite sprite, Vector2 pos, Vector2 size, bool sliced)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        var rt = go.GetComponent<RectTransform>(); rt.SetParent(parent, false); rt.anchoredPosition = pos; rt.sizeDelta = size;
        var img = go.GetComponent<Image>(); img.sprite = sprite; img.raycastTarget = false;
        if (sliced && sprite.border != Vector4.zero) { img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = sprite.rect.width / size.x; img.fillCenter = true; }
        else img.preserveAspect = true;
        return img;
    }

    static TextMeshProUGUI Text(string name, Transform parent, TMP_FontAsset font, string text, float size, Vector2 pos, Vector2 box, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        var rt = go.GetComponent<RectTransform>(); rt.SetParent(parent, false); rt.anchoredPosition = pos; rt.sizeDelta = box;
        var t = go.GetComponent<TextMeshProUGUI>(); t.text = text; t.font = font; t.fontSize = size; t.alignment = align; t.raycastTarget = false;
        t.color = new Color(.86f, .96f, 1f); t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Overflow;
        return t;
    }

    struct ShardParts { public RectTransform rect; public Image glow; }
    static ShardParts Shard(string name, RectTransform parent, Sprite sprite, Vector2 pos, float height, float aspect, float rotation, Color glowColor)
    {
        var img = UIImage(name, parent, sprite, pos, new Vector2(height * aspect, height), false);
        img.rectTransform.localRotation = Quaternion.Euler(0, 0, rotation);
        var glow = UIImage(name + "_Glow", img.rectTransform, sprite, Vector2.zero, new Vector2(height * aspect, height) * 1.35f, false);
        glow.color = glowColor; glow.transform.SetAsFirstSibling();
        return new ShardParts { rect = img.rectTransform, glow = glow };
    }

    static GameObject BuildButtonPrefab(Dictionary<string, Sprite> sp, TMP_FontAsset font)
    {
        var size = new Vector2(600, 600 * 732f / 1860f);
        var go = new GameObject("UI_MenuButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        var rt = go.GetComponent<RectTransform>(); rt.sizeDelta = size;
        var img = go.GetComponent<Image>(); img.sprite = sp["Button_Idle"]; img.type = Image.Type.Simple; img.preserveAspect = true; img.raycastTarget = true;
        // Raycast only on the visible bar, not the transparent padding.
        img.raycastPadding = new Vector4(0, size.y * 210f / 732f, 0, size.y * 189f / 732f);
        var b = go.GetComponent<Button>(); b.transition = Selectable.Transition.SpriteSwap; b.targetGraphic = img;
        b.spriteState = new SpriteState { highlightedSprite = sp["Button_Hover"], pressedSprite = sp["Button_Pressed"], selectedSprite = sp["Button_Idle"], disabledSprite = sp["Button_Idle"] };
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        var glow = new GameObject("Glow", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        var grt = glow.GetComponent<RectTransform>(); grt.SetParent(rt, false); grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one; grt.sizeDelta = Vector2.zero;
        var gi = glow.GetComponent<Image>(); gi.sprite = sp["Button_Hover"]; gi.type = Image.Type.Simple; gi.preserveAspect = true; gi.raycastTarget = false; gi.color = new Color(.75f, .95f, 1f, 0);
        var label = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        var lrt = label.GetComponent<RectTransform>(); lrt.SetParent(rt, false); lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one; lrt.sizeDelta = Vector2.zero; lrt.anchoredPosition = new Vector2(0, 2);
        var t = label.GetComponent<TextMeshProUGUI>(); t.font = font; t.text = "BUTTON"; t.fontSize = 56; t.characterSpacing = 8; t.alignment = TextAlignmentOptions.Center;
        t.color = new Color(.86f, .96f, 1f); t.raycastTarget = false; t.textWrappingMode = TextWrappingModes.NoWrap;
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, ButtonPrefabPath);
        UnityEngine.Object.DestroyImmediate(go);
        L("button prefab: " + ButtonPrefabPath);
        return prefab;
    }

    static Button ButtonInstance(GameObject prefab, Transform parent, string name, string label, Vector2 pos, Dictionary<string, Sprite> sp, bool isStart)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.name = name;
        var rt = go.GetComponent<RectTransform>(); rt.anchoredPosition = pos;
        go.transform.Find("Label").GetComponent<TextMeshProUGUI>().text = label;
        var b = go.GetComponent<Button>();
        if (isStart) { var s = b.spriteState; s.disabledSprite = sp["Button_Pressed"]; b.spriteState = s; } // START stays pressed while the intro runs
        return b;
    }

    static RectTransform Row(string name, RectTransform panel, Dictionary<string, Sprite> sp, TMP_FontAsset font, string label, Vector2 pos, out Slider slider, out Image fill)
    {
        // Labels occupy their own line; the full-width slider sits underneath, inside the supplied row art.
        var row = UIImage(name, panel, sp["Settings_Row_Background"], pos, new Vector2(640, 640 * 677f / 1966f), false).rectTransform;
        var text = Text("Label", row, font, label, 38, new Vector2(0, 96), new Vector2(570, 55), TextAlignmentOptions.Left);
        text.characterSpacing = 4;
        const float W = 500;
        var sgo = new GameObject("Slider_" + label.Replace(" ", ""), typeof(RectTransform), typeof(Slider));
        var srt = sgo.GetComponent<RectTransform>(); srt.SetParent(row, false); srt.anchoredPosition = new Vector2(0, 0); srt.sizeDelta = new Vector2(W, 80);
        var track = UIImage("Slider_Track", srt, sp["Slider_Track"], Vector2.zero, new Vector2(W, W * 489f / 2071f), false);
        track.raycastTarget = true; track.raycastPadding = new Vector4(0, 10, 0, 10);
        fill = UIImage("Slider_Fill", srt, sp["Slider_Fill"], Vector2.zero, new Vector2(W, W * 664f / 1665f), false);
        fill.preserveAspect = false; fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Horizontal; fill.fillOrigin = (int)Image.OriginHorizontal.Left; fill.fillAmount = 1;
        var area = new GameObject("Handle Slide Area", typeof(RectTransform)).GetComponent<RectTransform>();
        area.SetParent(srt, false); area.anchorMin = Vector2.zero; area.anchorMax = Vector2.one;
        // Handle travel = visible span of Slider_Fill, so the ring sits exactly on the end of the fill.
        float padL = W * 26f / 1665f, padR = W * (1665f - 1639f) / 1665f; area.offsetMin = new Vector2(padL, 0); area.offsetMax = new Vector2(-padR, 0);
        var handle = UIImage("Slider_Handle", area, sp["Slider_Handle"], Vector2.zero, new Vector2(70, 70 * 352f / 384f), false);
        handle.raycastTarget = true;
        slider = sgo.GetComponent<Slider>();
        slider.direction = Slider.Direction.LeftToRight; slider.minValue = 0; slider.maxValue = 1; slider.wholeNumbers = false;
        slider.handleRect = handle.rectTransform; slider.fillRect = null; slider.targetGraphic = handle;
        slider.transition = Selectable.Transition.None; slider.navigation = new Navigation { mode = Navigation.Mode.None };
        slider.value = 1;
        return row;
    }

    // ---------- temporary intro portal = project wrapper around the purchased Vefects Dark Portal 01 ----------
    /// <summary>
    /// VFX_IntroPortal01: root (visual centre, IntroPortalVFX) → ScaleRoot → Pivot (offset so the Vefects origin
    /// matches the measured mesh centre) → three NESTED Vefects prefab instances (Fade In / Loop /
    /// Fade Out), inactive. Close-range overrides live in this project wrapper; vendor assets remain untouched.
    /// </summary>
    static GameObject BuildIntroPortalPrefab()
    {
        var fin = AssetDatabase.LoadAssetAtPath<GameObject>(VefectsFadeIn);
        var loop = AssetDatabase.LoadAssetAtPath<GameObject>(VefectsLoop);
        var fout = AssetDatabase.LoadAssetAtPath<GameObject>(VefectsFadeOut);
        if (!fin || !loop || !fout) { L("MISSING Vefects Portal 01 prefabs under " + VefectsDir); return null; }
        // Measure Portal 01's actual mesh, particle rotation, size and spawn offset. The lab frame is
        // unrelated to these bounds. Facing alignment rotates the tall mesh towards each eye at close
        // range; Local keeps one stable physical plane shared by both eyes.
        var probe = UnityEngine.Object.Instantiate(loop);
        var dark = probe.transform.Find("Dark Portal").GetComponent<ParticleSystem>();
        dark.Simulate(1f, false, true, true);
        var sample = new ParticleSystem.Particle[1]; dark.GetParticles(sample);
        var bounds = dark.GetComponent<ParticleSystemRenderer>().mesh.bounds;
        var rotation = Quaternion.Euler(sample[0].rotation3D);
        var particleScale = sample[0].GetCurrentSize3D(dark);
        var matrix = Matrix4x4.TRS(sample[0].position, rotation, particleScale);
        var measured = new Bounds(matrix.MultiplyPoint3x4(bounds.min), Vector3.zero);
        for (int i = 0; i < 8; i++) measured.Encapsulate(matrix.MultiplyPoint3x4(new Vector3(
            (i & 1) == 0 ? bounds.min.x : bounds.max.x,
            (i & 2) == 0 ? bounds.min.y : bounds.max.y,
            (i & 4) == 0 ? bounds.min.z : bounds.max.z)));
        Vector3 centre = measured.center, size = measured.size;
        UnityEngine.Object.DestroyImmediate(probe);
        float k = IntroPortalHeight / Mathf.Max(.01f, size.y);
        L($"Vefects Portal 01 'Dark Portal' visual at scale 1: centre {centre:F2}, size {size:F2} → wrapper scale {k:F3}");
        var root = new GameObject("VFX_IntroPortal01");
        var vfx = root.AddComponent<IntroPortalVFX>();
        var sourceMaterial = loop.transform.Find("Dark Portal").GetComponent<ParticleSystemRenderer>().sharedMaterial;
        CopyMaterial(AssetDatabase.GetAssetPath(sourceMaterial), "M_IntroPortal01", null);
        var introMaterial = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/M_IntroPortal01.mat");
        // Preserve Portal 01's colour and shader. Its 1 m depth fade belongs to a large demo stage,
        // not a portal within arm's reach of the player or near the lab entrance wall.
        introMaterial.SetFloat("_DepthFade", .05f); EditorUtility.SetDirty(introMaterial);
        var scaleRoot = new GameObject("ScaleRoot").transform; scaleRoot.SetParent(root.transform, false); scaleRoot.localScale = Vector3.one * k;
        var pivot = new GameObject("Pivot").transform; pivot.SetParent(scaleRoot, false); pivot.localPosition = -centre;
        GameObject Inst(GameObject src, string name)
        {
            var g = (GameObject)PrefabUtility.InstantiatePrefab(src, pivot);
            g.name = name; g.SetActive(false);
            // Distortion (screen grab refraction) is not used on Quest passthrough; disabled as an instance override.
            var dist = g.transform.Find("Distortion"); if (dist) dist.gameObject.SetActive(false);
            // Floor-wide shockwaves and metre-long tendrils are authored for a distant showcase camera.
            // The close MR version keeps the purchased portal mesh + smoke, without geometry crossing the head.
            foreach (Transform child in g.transform)
                if (child.name == "Base" || child.name == "Dark Portal Base Souler Out" || child.name == "Light Spawn" || child.name.StartsWith("Tendrils")) child.gameObject.SetActive(false);
            var surface = g.transform.Find("Dark Portal").GetComponent<ParticleSystemRenderer>();
            surface.alignment = ParticleSystemRenderSpace.Local;
            surface.sharedMaterial = introMaterial;
            foreach (var ps in g.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (ps.name.StartsWith("Smoke"))
                {
                    var main = ps.main; main.startSizeMultiplier *= .3f;
                    var color = main.startColor; color.color = new Color(.22f, .10f, .4f, .12f); main.startColor = color;
                }
            }
            foreach (var a in g.GetComponentsInChildren<AudioSource>(true)) { a.playOnAwake = false; a.enabled = false; L("  disabled Vefects AudioSource on " + a.name); }
            return g;
        }
        vfx.scaleRoot = scaleRoot;
        vfx.fadeIn = Inst(fin, "Portal01_FadeIn");
        vfx.loop = Inst(loop, "Portal01_Loop");
        vfx.fadeOut = Inst(fout, "Portal01_FadeOut");
        vfx.visualHeight = IntroPortalHeight; vfx.visualWidth = size.x * k;
        vfx.readableDelay = 1.1f; vfx.loopDelay = 1.5f; vfx.instability = .4f;
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, IntroPortalPrefabPath);
        UnityEngine.Object.DestroyImmediate(root);
        L($"intro portal wrapper: {IntroPortalPrefabPath} (height {IntroPortalHeight:F2} m, width {size.x * k:F2} m)");
        return prefab;
    }

    static GameObject FindInactive(string name) =>
        UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(t => t.gameObject).FirstOrDefault(g => g.name == name);

    static void Quiet(Renderer r)
    {
        r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off; r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
    }

    static ParticleSystem WindParticles(Transform portal, Material mat)
    {
        var ps = new GameObject("Wind_Inflow").AddComponent<ParticleSystem>(); ps.transform.SetParent(portal, false);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main; main.loop = true; main.playOnAwake = false; main.startLifetime = new ParticleSystem.MinMaxCurve(.9f, 1.4f);
        main.startSpeed = 0; main.startSize = new ParticleSystem.MinMaxCurve(.006f, .016f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(.6f, .85f, 1f, .7f), new Color(.65f, .5f, 1f, .7f));
        main.maxParticles = 150; main.simulationSpace = ParticleSystemSimulationSpace.Local;
        var em = ps.emission; em.rateOverTime = 0;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 2.2f; sh.radiusThickness = .25f; sh.position = new Vector3(0, 0, -.8f);
        var vol = ps.velocityOverLifetime; vol.enabled = true; vol.space = ParticleSystemSimulationSpace.Local;
        vol.radial = new ParticleSystem.MinMaxCurve(-1.6f); vol.orbitalZ = new ParticleSystem.MinMaxCurve(.8f);
        var col = ps.colorOverLifetime; col.enabled = true;
        var grad = new Gradient(); grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.8f, .3f), new GradientAlphaKey(0, 1) });
        col.color = grad;
        var r = ps.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = .06f; r.lengthScale = 2; Quiet(r);
        return ps;
    }

    static ParticleSystem AmbientMotes(Transform parent, Material mat)
    {
        var ps = new GameObject("Workspace_Motes").AddComponent<ParticleSystem>(); ps.transform.SetParent(parent, false);
        ps.transform.localPosition = new Vector3(0, 0, .15f);
        var main = ps.main; main.loop = true; main.playOnAwake = true; main.startLifetime = new ParticleSystem.MinMaxCurve(4, 7);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.005f, .02f); main.startSize = new ParticleSystem.MinMaxCurve(.004f, .01f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(.55f, .8f, 1f, .35f), new Color(.7f, .55f, 1f, .3f));
        main.maxParticles = 40; main.prewarm = true; main.simulationSpace = ParticleSystemSimulationSpace.Local;
        var em = ps.emission; em.rateOverTime = 6;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(1.7f, .9f, .5f);
        var col = ps.colorOverLifetime; col.enabled = true;
        var grad = new Gradient(); grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .3f), new GradientAlphaKey(0, 1) });
        col.color = grad;
        var r = ps.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; Quiet(r);
        return ps;
    }

    // ---------- floating scientist workspace ----------
    static FloatingProp[] BuildWorkspace(Transform ws, Dictionary<string, Material> mats, Dictionary<string, Mesh> meshes, Dictionary<string, Sprite> sp, TMP_FontAsset font)
    {
        var list = new List<FloatingProp>();
        // Unstable 3D crystal (mesh from the project crystal set, own material copy).
        var crystalPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CrystalPrefabPath);
        var crystalMesh = crystalPrefab ? crystalPrefab.GetComponentsInChildren<MeshFilter>(true).Select(m => m.sharedMesh).FirstOrDefault(m => m) : null;
        var crystal = new GameObject("Prop_UnstableCrystal");
        var cm = new GameObject("Mesh"); cm.transform.SetParent(crystal.transform, false);
        cm.AddComponent<MeshFilter>().sharedMesh = crystalMesh ? crystalMesh : meshes["Cube"];
        var cmr = cm.AddComponent<MeshRenderer>(); cmr.sharedMaterial = mats["M_MenuCrystalUnstable"]; Quiet(cmr);
        Normalize(crystal.transform, cm.transform, .20f);
        // Accent close to the centre: right of the logo, above the right cluster, never over the buttons.
        list.Add(Place(crystal.transform, ws, new Vector3(.63f, .32f, -.08f), new Vector3(10, 20, -25), 0, true, 0));

        // Existing scientist lore props (red binder, flask, badge, portal blueprints): stripped copies.
        var setPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PropSetPath);
        if (setPrefab)
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(setPrefab, ws.gameObject.scene);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            var set = inst.GetComponent<ScientistLorePropSet>();
            (Transform t, string name, float size, Vector3 pos, Vector3 rot)[] picks =
            {
                // Right cluster: binder, flask, badge (+ one formula sheet below). Left cluster: blueprints.
                (set.researchBinder, "Prop_RedResearchBinder", .29f, new Vector3(.70f, -.05f, .10f), new Vector3(65, -12, -12)),
                (set.energyFlask, "Prop_EnergyFlask", .24f, new Vector3(.67f, -.38f, -.06f), new Vector3(0, 0, -12)),
                (set.portalBlueprints, "Prop_PortalBlueprints", .32f, new Vector3(-.70f, -.07f, .04f), new Vector3(12, 12, 8)),
                (set.researcherBadge, "Prop_ResearcherBadge", .14f, new Vector3(.86f, -.24f, .10f), new Vector3(12, -15, 12)),
            };
            int i = 1;
            foreach (var p in picks)
            {
                if (!p.t) { L("lore prop missing: " + p.name); continue; }
                var holder = new GameObject(p.name).transform;
                p.t.SetParent(holder, true);
                p.t.localPosition = Vector3.zero;
                p.t.localRotation = Quaternion.identity;
                Strip(p.t.gameObject);
                Normalize(holder, p.t, p.size);
                list.Add(Place(holder, ws, p.pos, p.rot, i * 1.3f, false, i++));
            }
            UnityEngine.Object.DestroyImmediate(inst);
        }
        else L("ScientistLorePropSet prefab missing");

        // Decorative holographic miniature of the LAB INSTALLATION (frame + three sockets drawn as hologram lines).
        // Purely decorative: no portal shader, no portal logic — it cannot be mistaken for the intro/final portal.
        var inst2 = new GameObject("Prop_HoloMiniature_LabInstallation").transform;
        Primitive("Base", inst2, meshes["Cylinder"], mats["M_MenuInstallationMetal"], new Vector3(0, 0, 0), new Vector3(.12f, .015f, .12f));
        Primitive("EmitterRing", inst2, meshes["Cylinder"], mats["M_MenuHologramSheet"], new Vector3(0, .018f, 0), new Vector3(.095f, .003f, .095f));
        Primitive("HoloBeam", inst2, meshes["Cylinder"], mats["M_MenuHologramSheet"], new Vector3(0, .07f, 0), new Vector3(.07f, .05f, .07f));
        var model = new GameObject("HoloModel").transform; model.SetParent(inst2, false); model.localPosition = new Vector3(0, .17f, 0);
        var holoMat = mats["M_MenuHoloLine"];
        Line("Frame", model, holoMat, new Color(.45f, .85f, 1f, .95f), new Vector3(-.045f, -.07f, 0), new Vector3(-.045f, .07f, 0), new Vector3(.045f, .07f, 0), new Vector3(.045f, -.07f, 0), new Vector3(-.045f, -.07f, 0));
        Ellipse("Opening", model, holoMat, Vector3.zero, .032f, .055f, new Color(.55f, .6f, 1f, .8f));
        Ellipse("Socket_L", model, holoMat, new Vector3(-.06f, 0, 0), .009f, .009f, new Color(.3f, .7f, 1f, 1f));
        Ellipse("Socket_R", model, holoMat, new Vector3(.06f, 0, 0), .009f, .009f, new Color(.7f, .45f, 1f, 1f));
        Ellipse("Socket_T", model, holoMat, new Vector3(0, .085f, 0), .009f, .009f, new Color(1f, .4f, .45f, 1f));
        Normalize(inst2, inst2, .26f);
        list.Add(Place(inst2, ws, new Vector3(-.70f, -.43f, -.04f), new Vector3(0, -8, 0), 2.7f, false, 5));

        // Formula sheets (virtual holographic sheets with formulas).
        string[] formulas =
        {
            "PHASE COHERENCE\n\nR(t) = R0 e^(kt)\ndPhi = 2pi n / 3",
            "RIFT RESONANCE\n\nS1 + S2 + S3\nE = h f"
        };
        for (int s = 0; s < 2; s++)
        {
            var sheet = new GameObject("Prop_FormulaSheet_" + (s + 1)).transform;
            // A floating diagram in room space, not an opaque cyan rectangle.
            Line("TopRule", sheet, holoMat, new Color(.25f, .75f, 1, .65f), new Vector3(-.14f, .11f, 0), new Vector3(.14f, .11f, 0));
            Line("LowerRule", sheet, holoMat, new Color(.25f, .75f, 1, .3f), new Vector3(-.14f, -.105f, 0), new Vector3(.07f, -.105f, 0));
            var tgo = new GameObject("Formulas", typeof(TextMeshPro)); tgo.transform.SetParent(sheet, false); tgo.transform.localPosition = new Vector3(0, 0, -.002f);
            var tmp = tgo.GetComponent<TextMeshPro>(); tmp.font = font; tmp.text = formulas[s]; tmp.fontSize = .28f; tmp.alignment = TextAlignmentOptions.Left;
            tmp.color = new Color(.57f, .87f, 1f, .78f); tmp.rectTransform.sizeDelta = new Vector2(.28f, .22f); tmp.textWrappingMode = TextWrappingModes.NoWrap;
            var tr = tgo.GetComponent<MeshRenderer>(); Quiet(tr);
            // Sheet 1 in the left cluster, sheet 2 completes the right cluster.
            list.Add(Place(sheet, ws, s == 0 ? new Vector3(-.75f, .16f, .17f) : new Vector3(.74f, .57f, .17f), new Vector3(0, s == 0 ? -8 : 8, s == 0 ? 3 : -3), 1.9f + s * 1.7f, false, 6 + s));
        }

        // Portal schematics: Panel_Background as a virtual sheet with a line drawing of the frame and sockets.
        var schem = new GameObject("Prop_PortalSchematics").transform;
        var srGo = new GameObject("Sheet_Panel_Background"); srGo.transform.SetParent(schem, false);
        var sr = srGo.AddComponent<SpriteRenderer>(); sr.sprite = sp["Panel_Background"]; sr.color = new Color(1, 1, 1, .85f);
        srGo.transform.localScale = Vector3.one * (.36f / (sp["Panel_Background"].rect.width / sp["Panel_Background"].pixelsPerUnit));
        Quiet(sr);
        var lineMat = mats["M_MenuHoloLine"];
        Ellipse("RiftOutline", schem, lineMat, new Vector3(-.03f, 0, -.003f), .045f, .065f, new Color(.55f, .6f, 1f, .9f));
        Line("Frame", schem, lineMat, new Color(.45f, .85f, 1f, .9f), new Vector3(-.085f, -.075f, -.003f), new Vector3(-.085f, .075f, -.003f), new Vector3(.025f, .075f, -.003f), new Vector3(.025f, -.075f, -.003f), new Vector3(-.085f, -.075f, -.003f));
        Ellipse("Socket_Blue", schem, lineMat, new Vector3(.06f, .04f, -.003f), .012f, .012f, new Color(.3f, .7f, 1f, 1f));
        Ellipse("Socket_Purple", schem, lineMat, new Vector3(.06f, .0f, -.003f), .012f, .012f, new Color(.7f, .45f, 1f, 1f));
        Ellipse("Socket_Red", schem, lineMat, new Vector3(.06f, -.04f, -.003f), .012f, .012f, new Color(1f, .4f, .45f, 1f));
        list.Add(Place(schem, ws, new Vector3(-.71f, .42f, .10f), new Vector3(0, -10, 5), 3.4f, false, 8));

        foreach (var r in ws.GetComponentsInChildren<Renderer>(true)) { r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; }
        L("workspace props: " + string.Join(", ", list.Select(p => p.name)));
        return list.ToArray();
    }

    static GameObject Primitive(string name, Transform parent, Mesh mesh, Material mat, Vector3 pos, Vector3 scale)
    {
        var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.localPosition = pos; g.transform.localScale = scale;
        g.AddComponent<MeshFilter>().sharedMesh = mesh; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; Quiet(r);
        return g;
    }

    static void Line(string name, Transform parent, Material mat, Color color, params Vector3[] pts)
    {
        var g = new GameObject(name); g.transform.SetParent(parent, false);
        var lr = g.AddComponent<LineRenderer>(); lr.useWorldSpace = false; lr.positionCount = pts.Length; lr.SetPositions(pts);
        lr.widthMultiplier = .0018f; lr.sharedMaterial = mat; lr.startColor = lr.endColor = color; lr.numCapVertices = 0; Quiet(lr);
    }

    static void Ellipse(string name, Transform parent, Material mat, Vector3 c, float rx, float ry, Color color)
    {
        var pts = new Vector3[33];
        for (int i = 0; i <= 32; i++) { float a = i / 32f * Mathf.PI * 2; pts[i] = c + new Vector3(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry, 0); }
        Line(name, parent, mat, color, pts);
    }

    /// <summary>Removes physics/interaction/gameplay behaviours from a copied prop (renderers and meshes stay).</summary>
    static void Strip(GameObject go)
    {
        // Behaviours first (interactables depend on rigidbodies), then physics/audio/lights.
        foreach (var c in go.GetComponentsInChildren<MonoBehaviour>(true).Reverse())
            if (c && !(c is TMP_Text)) UnityEngine.Object.DestroyImmediate(c);
        foreach (var c in go.GetComponentsInChildren<Component>(true).Reverse())
            if (c is Joint || c is Collider || c is AudioSource || c is Light) UnityEngine.Object.DestroyImmediate(c);
        foreach (var c in go.GetComponentsInChildren<Rigidbody>(true)) UnityEngine.Object.DestroyImmediate(c);
    }

    /// <summary>Uniformly scales <paramref name="content"/> so the holder's bounds fit <paramref name="size"/> and centres it on the holder.</summary>
    static void Normalize(Transform holder, Transform content, float size)
    {
        holder.position = Vector3.zero; holder.rotation = Quaternion.identity; holder.localScale = Vector3.one;
        var rs = content.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return;
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        float max = Mathf.Max(b.size.x, b.size.y, b.size.z);
        if (max < 1e-5f) return;
        float k = size / max;
        content.localScale *= k;
        var b2 = rs[0].bounds; foreach (var r in rs) b2.Encapsulate(r.bounds);
        content.position -= b2.center; // holder sits at the world origin while normalizing
    }

    static FloatingProp Place(Transform prop, Transform ws, Vector3 pos, Vector3 euler, float phase, bool unstable, int order)
    {
        prop.SetParent(ws, false); prop.localPosition = pos; prop.localRotation = Quaternion.Euler(euler);
        var f = prop.gameObject.AddComponent<FloatingProp>();
        f.phase = phase; f.unstable = unstable; f.suctionOrder = order;
        // Papers and labels stay readable even if the player spends several minutes in SETTINGS.
        f.spinDegreesPerSecond = unstable ? new Vector3(4, 16, 0) : Vector3.zero;
        f.swayDegrees = unstable ? 3 : 2;
        f.bobHeight = unstable ? .01f : .006f;
        return f;
    }

    // ---------------- Maingame_MR arrival objects ----------------
    /// <summary>
    /// IntroArrival_System (root object, NOT under PortalSystem): audio router, IntroArrival and the temporary
    /// free-standing Vefects Portal 01 wrapper (inactive; placed at runtime in front of the player at the
    /// existing entrance start). No spawn point of its own: QuestTrackingBootstrap's spawnFloor/QuestStartupForward
    /// are used unchanged.
    /// </summary>
    static string BuildArrival(Scene game, GameObject portalPrefab, Dictionary<string, Material> mats, Dictionary<string, Mesh> meshes, AudioMixer mixer, AudioMixerGroup music, AudioMixerGroup sfx, AudioClip collapse)
    {
        var sb = new StringBuilder();
        foreach (var old in game.GetRootGameObjects().Where(g => g.name == "IntroArrival_System").ToArray()) { UnityEngine.Object.DestroyImmediate(old); sb.AppendLine("replaced previous IntroArrival_System (removed old LabArrivalSpawn / IntroPortal_InFrame)"); }
        foreach (var stray in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(t => t && (t.name == "IntroPortal_InFrame" || t.name == "LabArrivalSpawn")).ToArray())
        { sb.AppendLine("removed stray " + stray.name); UnityEngine.Object.DestroyImmediate(stray.gameObject); }
        var root = new GameObject("IntroArrival_System");
        SceneManager.MoveGameObjectToScene(root, game);
        var router = root.AddComponent<SpatialRiftAudioRouter>(); router.mixer = mixer; router.musicGroup = music; router.sfxGroup = sfx;
        var arrival = root.AddComponent<IntroArrival>();
        var p = (GameObject)PrefabUtility.InstantiatePrefab(portalPrefab, game);
        p.name = "IntroTemporaryPortal_Vefects01"; p.transform.SetParent(root.transform, false);
        p.SetActive(false);
        var src = Source(p.transform, "Collapse SFX (3D)", sfx, .85f, .9f);
        arrival.origin = UnityEngine.Object.FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
        arrival.bootstrap = arrival.origin ? arrival.origin.GetComponent<QuestTrackingBootstrap>() : null;
        arrival.reality = UnityEngine.Object.FindFirstObjectByType<RealityShiftController>(FindObjectsInactive.Include);
        arrival.portal = p.GetComponent<IntroPortalVFX>(); arrival.portalDistance = 1.3f; arrival.minPortalDistance = .95f;
        arrival.collapseAudio = src; arrival.collapseClip = collapse;
        arrival.overlaySphere = meshes["Sphere"]; arrival.overlayMaterial = mats["M_ComfortOverlay"];
        sb.Append($"Maingame arrival: existing start spawnFloor={(arrival.bootstrap ? arrival.bootstrap.spawnFloor.ToString("F3") : "?")}, temporary portal root-level under IntroArrival_System, reality={(bool)arrival.reality}");
        return sb.ToString();
    }

    /// <summary>Structural checks after a build: the temporary portal is never inside PortalSystem, the permanent
    /// installation is untouched, no hand-made portal assets are referenced.</summary>
    static string Verify(Scene game)
    {
        var sb = new StringBuilder("verify:");
        var ps = GameObject.Find("PortalSystem");
        var temp = UnityEngine.Object.FindObjectsByType<IntroPortalVFX>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        sb.Append($" tempPortals={temp.Length} insidePortalSystem={temp.Count(t => ps && t.transform.IsChildOf(ps.transform))}");
        var active = ps ? ps.transform.Find("Portal_Active_Purple") : null;
        var surf = ps ? ps.transform.Find("FirstCycle_Authored/PortalSurface_Inactive") : null;
        sb.Append($" Portal_Active_Purple.activeSelf={(active ? active.gameObject.activeSelf.ToString() : "?")} PortalSurface_Inactive.activeSelf={(surf ? surf.gameObject.activeSelf.ToString() : "?")}");
        sb.Append($" LabArrivalSpawn={(GameObject.Find("LabArrivalSpawn") != null)} IntroPortal_InFrame={(UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(t => t.name == "IntroPortal_InFrame"))}");
        return sb.ToString();
    }

    /// <summary>Deletes the superseded hand-made portal assets once nothing references them.</summary>
    public static string CleanupLegacyPortal()
    {
        var sb = new StringBuilder();
        foreach (var path in new[] { Root + "/Prefabs/VFX_RiftPortal.prefab", Root + "/Materials/M_RiftPortal.mat", Root + "/Shaders/RiftPortal.shader", "Assets/_Project/Scripts/MainMenu/RiftPortalVisual.cs" })
        {
            if (AssetDatabase.LoadMainAssetAtPath(path) == null) { sb.AppendLine("absent " + path); continue; }
            var guid = AssetDatabase.AssetPathToGUID(path);
            var users = new List<string>();
            foreach (var f in Directory.EnumerateFiles(Application.dataPath, "*.*", SearchOption.AllDirectories))
            {
                var ext = System.IO.Path.GetExtension(f).ToLowerInvariant();
                if (ext != ".unity" && ext != ".prefab" && ext != ".mat" && ext != ".asset") continue;
                if (File.ReadAllText(f).Contains(guid)) users.Add(f.Substring(Application.dataPath.Length - 6));
            }
            users.RemoveAll(u => u.Replace('\\', '/') == path);
            if (users.Count > 0) { sb.AppendLine("KEPT " + path + " (referenced by " + string.Join(", ", users) + ")"); continue; }
            sb.AppendLine((AssetDatabase.DeleteAsset(path) ? "deleted " : "FAILED delete ") + path);
        }
        AssetDatabase.SaveAssets();
        return sb.ToString();
    }
}
#endif
