#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>Editor-only review. Commands never save a scene or manufacture progression.</summary>
public static partial class SpatialRiftBridgeCommands
{
    static C3FinaleReviewObserver FinaleObserver() => Resources.FindObjectsOfTypeAll<C3FinaleReviewObserver>()
        .FirstOrDefault(o => o && o.gameObject.scene.IsValid() && o.gameObject.scene.isLoaded);

    public static string C3FinaleInspect(string args)
    {
        var portal = Object.FindFirstObjectByType<PortalProgressController>(FindObjectsInactive.Include);
        if (!portal) return "REFUSED: portal not found";
        string file = C3FinaleReviewCapture.FilePath("QA", C3FinaleReviewCapture.Unique("inspect_" + args), ".txt");
        File.WriteAllText(file, C3FinaleReviewCapture.Inspect(portal));
        return "Read-only finale inspection: " + file;
    }

    public static string C3FinaleWatch(string args)
    {
        if (!Application.isPlaying) return "REFUSED: Play Mode required";
        var existing = FinaleObserver();
        if (existing) return "Already observing. " + existing.Summary;
        var portal = Object.FindFirstObjectByType<PortalProgressController>(FindObjectsInactive.Include);
        if (!portal || !C3FinaleReviewCapture.Finale(portal)) return "REFUSED: portal finale is not available";
        if (portal.Count != 0 || portal.IsActive) return "REFUSED: start passive watch at fresh 0/3 before non-fast C3QA";
        return CreateFinaleObserver(args, portal).SaveReport();
    }

    static C3FinaleReviewObserver CreateFinaleObserver(string label, PortalProgressController portal)
    {
        var go = new GameObject("EditorOnly_PortalFinaleReviewObserver") { hideFlags = HideFlags.DontSave, tag = "EditorOnly" };
        var observer = go.AddComponent<C3FinaleReviewObserver>();
        observer.Begin(label, portal);
        return observer;
    }

    /// <summary>Explicit synthetic player press, not an observer side effect. No progress is granted.</summary>
    public static string C3FinaleStart(string args)
    {
        if (!Application.isPlaying) return "REFUSED: Play Mode required";
        if (Cycle3RedQADriver.Running || SecondCycleQADriver.Running) return "REFUSED: wait for cycle QA to finish and restore its rig first";
        var portal = Object.FindFirstObjectByType<PortalProgressController>(FindObjectsInactive.Include);
        var finale = C3FinaleReviewCapture.Finale(portal);
        if (!portal || !finale) return "REFUSED: portal finale is not available";
        if (portal.Count != 3 || !portal.IsSettled || !portal.PurpleSettled || !portal.RedSettled)
            return "REFUSED: all three naturally delivered shards must have settled";
        if (!C3FinaleReviewCapture.Bool(finale, "CanBegin"))
            return "REFUSED: finale is not ready (wait for all reactions/frame pulse, laboratory layer and valid tracking)";
        if (C3FinaleReviewCapture.Int(finale, "ActivationCount") != 0 || portal.IsActive)
            return "REFUSED: activation already requested; use C3FinaleReport";
        var observer = FinaleObserver();
        if (!observer) observer = CreateFinaleObserver(args, portal);
        return observer.RequestStart();
    }

    /// <summary>Explicit negative gate check; cannot activate because it refuses 3/3.</summary>
    public static string C3FinaleChecks(string args)
    {
        if (!Application.isPlaying) return "REFUSED: Play Mode required";
        if (Cycle3RedQADriver.Running || SecondCycleQADriver.Running) return "REFUSED: another QA driver is running";
        var portal = Object.FindFirstObjectByType<PortalProgressController>(FindObjectsInactive.Include);
        var finale = C3FinaleReviewCapture.Finale(portal);
        if (!portal || !finale || portal.Count >= 3 || portal.IsActive) return "REFUSED: this explicit negative check requires 0, 1 or 2 shards";
        var observer = FinaleObserver();
        if (!observer) observer = CreateFinaleObserver(args, portal);
        return observer.CheckEarlyGate();
    }

    public static string C3FinaleReport(string args)
    {
        var observer = FinaleObserver();
        return observer ? observer.SaveReport() : "No finale observer. Use C3FinaleWatch at fresh 0/3.";
    }
}

static class C3FinaleReviewCapture
{
    internal static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AuditBackups", "20261011-Portal-RetainedFrame"));
    internal static string Safe(string text) => new string((text ?? "").Select(c => Path.GetInvalidFileNameChars().Contains(c) || char.IsWhiteSpace(c) ? '_' : c).ToArray());
    internal static string Unique(string prefix) => Safe(string.IsNullOrWhiteSpace(prefix) ? "finale" : prefix) + "_"
        + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture) + "_" + Guid.NewGuid().ToString("N").Substring(0, 8);
    internal static string FilePath(string folder, string label, string extension)
    {
        string path = Path.Combine(Root, folder, Safe(label) + extension);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        return path;
    }
    internal static string Hierarchy(Transform t) => !t ? "MISSING" : (t.parent ? Hierarchy(t.parent) + "/" : "") + t.name;
    internal static object Read(object target, string member)
    {
        if (target == null) return null;
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        var type = target.GetType();
        var property = type.GetProperty(member, flags);
        if (property != null && property.GetIndexParameters().Length == 0) return property.GetValue(target);
        return type.GetField(member, flags)?.GetValue(target);
    }
    internal static Component Finale(PortalProgressController portal) => portal ? Read(portal, "Finale") as Component ?? portal.GetComponent("PortalFinaleController") : null;
    internal static object Visuals(Component finale) => Read(finale, "Visuals");
    internal static object Presenter(Component finale) => Read(finale, "AssetPresenter");
    internal static Transform VisualRoot(object visuals)
    {
        var root = Read(visuals, "Root");
        if (root is Transform transform) return transform;
        if (root is GameObject go) return go.transform;
        if (root is Component component) return component.transform;
        return visuals is Component own ? own.transform : null;
    }
    internal static string Text(object target, string member) => Read(target, member)?.ToString() ?? "MISSING";
    internal static bool Bool(object target, string member) => Read(target, member) is bool value && value;
    internal static int Int(object target, string member) => Read(target, member) is int value ? value : -1;
    internal static float Float(object target, string member) => Read(target, member) is float value ? value : float.NaN;
    internal static GameObject SerializedObjectReference(PortalProgressController portal, string field)
    {
        var property = new SerializedObject(portal).FindProperty(field);
        return property != null ? property.objectReferenceValue as GameObject : null;
    }
    internal static bool Trigger(Component finale, bool held)
    {
        var method = finale.GetType().GetMethod("EditorTrigger", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, new[] { typeof(bool) }, null);
        if (method == null) throw new MissingMethodException("PortalFinaleController.EditorTrigger(bool) is required for an explicit synthetic press");
        int before = Int(finale, "ActivationCount");
        object result = method.Invoke(finale, new object[] { held });
        return result is bool value ? value : Int(finale, "ActivationCount") > before;
    }

    internal static string State(PortalProgressController portal)
    {
        var finale = Finale(portal);
        return "UTC=" + DateTime.UtcNow.ToString("o") + " frame=" + Time.frameCount + " time=" + Time.time.ToString("F4")
            + " count=" + portal.Count + " blueSettled=" + portal.IsSettled + " purpleSettled=" + portal.PurpleSettled + " redSettled=" + portal.RedSettled
            + " portalActive=" + portal.IsActive + " activePortalVisible=" + portal.ActivePortalVisible
            + " finale=" + Text(finale, "Current") + " clock=" + Text(finale, "Clock") + " canBegin=" + Text(finale, "CanBegin")
            + " activationCount=" + Text(finale, "ActivationCount") + " denied=" + Text(finale, "DeniedCount") + " lastDenial=" + Text(finale, "LastDenial")
            + " convergence=" + Text(finale, "Convergence") + " opening=" + Text(finale, "Opening") + " dissolution=" + Text(finale, "Dissolution")
            + " frameRenderers=" + Text(finale, "FrameRendererCount") + " frameVisible=" + Text(finale, "FrameVisibleCount")
            + " frameCollidersDisabled=" + Text(finale, "FrameCollidersDisabled") + " originalSourceVisible=" + Text(finale, "LegacyPortalVisible")
            + " panelRenderers=" + Text(finale, "PanelRendererCount") + " panelVisible=" + Text(finale, "PanelVisibleCount")
            + " panelCollidersDisabled=" + Text(finale, "PanelCollidersDisabled")
            + " assetValid=" + Text(Presenter(finale), "Valid") + " assetVisible=" + Text(Presenter(finale), "IsVisible")
            + " assetStable=" + Text(Presenter(finale), "IsStable") + " liveParticles=" + Text(Presenter(finale), "LiveParticleCount");
    }

    internal static string Inspect(PortalProgressController portal)
    {
        var finale = Finale(portal); var visuals = Visuals(finale);
        var result = new StringBuilder("READ-ONLY PORTAL FINALE INSPECTION\n" + State(portal) + "\n");
        result.AppendLine("ColourSpace=" + QualitySettings.activeColorSpace + " pipeline=" + GraphicsSettings.currentRenderPipeline);
        result.AppendLine("Portal=" + Hierarchy(portal.transform) + " world=" + portal.transform.position.ToString("F5")
            + " rotation=" + portal.transform.rotation.ToString("F5") + " scale=" + portal.transform.lossyScale.ToString("F5"));
        var visualRoot = VisualRoot(visuals);
        result.AppendLine("Finale=" + (finale ? Hierarchy(finale.transform) : "MISSING") + " Visuals=" + (visualRoot ? Hierarchy(visualRoot) : "NONE (not created before activation)")
            + " valid=" + Text(visuals, "Valid") + " ownedMaterials=" + Text(visuals, "OwnedMaterialCount")
            + " ownedMeshes=" + Text(visuals, "OwnedMeshCount") + " (inactive panel/cracks only; retained metal frame/socket shards are not overridden)");
        result.AppendLine(AssetEvidence(Presenter(finale), SerializedObjectReference(portal, "activePortal")));
        var node = Read(finale, "ActivationNode") as Component;
        result.AppendLine("ActivationNode=" + (node ? Hierarchy(node.transform) + " " + node.GetType().FullName : "MISSING"));
        foreach (string field in new[] { "inactivePortal", "activePortal" })
        {
            var item = SerializedObjectReference(portal, field);
            result.AppendLine(field + "=" + (item ? Hierarchy(item.transform) + " activeSelf=" + item.activeSelf + " activeHierarchy=" + item.activeInHierarchy : "MISSING"));
        }
        foreach (var renderer in portal.GetComponentsInChildren<Renderer>(true))
        {
            result.AppendLine("Renderer " + Hierarchy(renderer.transform) + " enabled=" + renderer.enabled + " active=" + renderer.gameObject.activeInHierarchy + " bounds=" + renderer.bounds);
            if (renderer is ParticleSystemRenderer particles)
            {
                var system = particles.GetComponent<ParticleSystem>();
                result.AppendLine("  particleRenderMode=" + particles.renderMode + " trails=" + (system ? system.trails.enabled.ToString() : "MISSING SYSTEM"));
            }
            if (NonDrawingParticle(renderer))
            {
                result.AppendLine("  NON_DRAW: ParticleSystem renderMode=None and trails disabled; no body or trail material is required. Emitter/light state is inspected separately.");
                continue;
            }
            var drawMaterials = DrawingMaterials(renderer);
            if (drawMaterials.Length == 0) result.AppendLine("  MISSING draw material slots");
            foreach (var material in drawMaterials)
            {
                if (!material || !material.shader) { result.AppendLine("  MISSING material/shader"); continue; }
                result.AppendLine("  material=" + material.name + " shader=" + material.shader.name + " supported=" + material.shader.isSupported
                    + " errors=" + ShaderUtil.ShaderHasError(material.shader) + " queue=" + material.renderQueue + " asset=" + AssetDatabase.GetAssetPath(material));
                foreach (string p in new[] { "_Convergence", "_Opening", "_Dissolve", "_Dissolution", "_Reveal", "_Clock", "_Intensity" })
                    if (material.HasProperty(p)) result.AppendLine("    " + p + "=" + material.GetFloat(p).ToString("F5"));
            }
        }
        foreach (var collider in portal.GetComponentsInChildren<Collider>(true))
            result.AppendLine("Collider " + Hierarchy(collider.transform) + " type=" + collider.GetType().Name + " enabled=" + collider.enabled
                + " active=" + collider.gameObject.activeInHierarchy + " trigger=" + collider.isTrigger + " bounds=" + collider.bounds);
        foreach (var light in portal.GetComponentsInChildren<Light>(true))
            result.AppendLine("Light " + Hierarchy(light.transform) + " enabled=" + light.enabled + " active=" + light.gameObject.activeInHierarchy
                + " color=" + light.color + " intensity=" + light.intensity + " range=" + light.range + " shadows=" + light.shadows);
        foreach (var audio in portal.GetComponentsInChildren<AudioSource>(true))
            result.AppendLine("Audio " + Hierarchy(audio.transform) + " enabled=" + audio.enabled + " playing=" + audio.isPlaying
                + " clip=" + (audio.clip ? audio.clip.name : "NONE") + " volume=" + audio.volume + " spatial=" + audio.spatialBlend);
        result.AppendLine("Loaded XR rigs=" + Object.FindObjectsByType<XROrigin>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length);
        result.AppendLine("Inspection does not evaluate perceived sound, haptics, stereoscopy, headset performance, or passthrough.");
        return result.ToString();
    }

    internal static bool NonDrawingParticle(Renderer renderer)
    {
        if (!(renderer is ParticleSystemRenderer particles)) return false;
        var system = particles.GetComponent<ParticleSystem>();
        return system && particles.renderMode == ParticleSystemRenderMode.None && !system.trails.enabled;
    }

    internal static Material[] DrawingMaterials(Renderer renderer)
    {
        if (!(renderer is ParticleSystemRenderer particles)) return renderer.sharedMaterials;
        var required = new List<Material>();
        // Particle bodies and trails have separate draw materials. None disables only
        // the body, never a trail. Inactivity/renderer.enabled do not waive validation.
        if (particles.renderMode != ParticleSystemRenderMode.None) required.Add(particles.sharedMaterial);
        var system = particles.GetComponent<ParticleSystem>();
        if (system && system.trails.enabled) required.Add(particles.trailMaterial);
        return required.ToArray();
    }

    internal static string AssetEvidence(object presenter, GameObject authored)
    {
        var root = VisualRoot(presenter);
        var result = new StringBuilder("ORIGINAL ASSET EVIDENCE\n");
        var source = authored ? PrefabUtility.GetCorrespondingObjectFromSource(authored) : null;
        result.AppendLine("AuthoredSceneSource=" + (authored ? Hierarchy(authored.transform) : "MISSING")
            + " prefab=" + (source ? AssetDatabase.GetAssetPath(source) : "unavailable")
            + " activeSelf=" + (authored && authored.activeSelf));
        result.AppendLine("Presenter=" + (presenter == null ? "NONE before explicit activation" : presenter.GetType().FullName)
            + " root=" + Hierarchy(root) + " valid=" + Text(presenter, "Valid") + " visible=" + Text(presenter, "IsVisible")
            + " stable=" + Text(presenter, "IsStable") + " originalVisible=" + Text(presenter, "OriginalVisible")
            + " liveParticles=" + Text(presenter, "LiveParticleCount"));
        foreach (string member in new[] { "SourceAssetPath", "LoopAssetPath", "AuthoredPortal", "LoopRoot", "SourcePrefab", "LoopPrefab",
            "DistortionRenderer", "DistortionMaterial", "DistortionAdapterInstalled", "OwnedMaterialCount", "OwnedMeshCount" })
            result.AppendLine(member + "=" + Text(presenter, member));
        if (Read(presenter, "DistortionOriginalMaterials") is Material[] distortionOriginals)
            foreach (var original in distortionOriginals)
                result.AppendLine("DistortionOriginalMaterial=" + (original ? AssetDatabase.GetAssetPath(original) + " #" + original.GetInstanceID() : "MISSING"));
        var masked = Read(presenter, "DistortionMaterial") as Material;
        if (masked) result.AppendLine("ApprovedDistortionAdapter=" + masked.name + " #" + masked.GetInstanceID()
            + " shader=" + (masked.shader ? masked.shader.name : "MISSING") + " shaderAsset=" + AssetDatabase.GetAssetPath(masked.shader));
        foreach (var particle in (authored ? authored.GetComponentsInChildren<ParticleSystem>(true) : Array.Empty<ParticleSystem>())
            .Concat(root ? root.GetComponentsInChildren<ParticleSystem>(true) : Array.Empty<ParticleSystem>()).Distinct())
        {
            var renderer = particle.GetComponent<ParticleSystemRenderer>();
            result.AppendLine("Particle " + Hierarchy(particle.transform) + " active=" + particle.gameObject.activeInHierarchy
                + " playing=" + particle.isPlaying + " alive=" + particle.IsAlive(false) + " count=" + particle.particleCount
                + " loop=" + particle.main.loop + " time=" + particle.time.ToString("F4"));
            if (renderer) foreach (var material in renderer.sharedMaterials)
                result.AppendLine("  authoredMaterial=" + (material ? AssetDatabase.GetAssetPath(material) : "MISSING")
                    + " name=" + (material ? material.name : "MISSING") + " shader=" + (material && material.shader ? material.shader.name : "MISSING"));
        }
        return result.ToString();
    }

    internal static bool OriginalFamilyMaterials(object presenter, GameObject authored)
    {
        var root = VisualRoot(presenter);
        if (!root || !authored) return false;
        if (!DistortionAdapterValid(presenter, authored)) return false;
        var distortionRenderer = Read(presenter, "DistortionRenderer") as Renderer;
        var distortionOriginals = Read(presenter, "DistortionOriginalMaterials") as Material[];
        var original = authored.GetComponentsInChildren<ParticleSystemRenderer>(true)
            .SelectMany(r => r == distortionRenderer ? distortionOriginals : r.sharedMaterials).Where(m => m).Distinct().ToArray();
        var continuation = root.GetComponentsInChildren<ParticleSystemRenderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m).Distinct().ToArray();
        const string family = "Assets/Vefects/Dark Portal VFX URP/";
        return original.Length > 0 && continuation.Length > 0
            && original.Concat(continuation).All(m => AssetDatabase.GetAssetPath(m).Replace('\\', '/').StartsWith(family, StringComparison.Ordinal))
            && continuation.All(m => original.Contains(m))
            && Read(presenter, "SourcePrefab") is GameObject source && AssetDatabase.GetAssetPath(source) == Text(presenter, "SourceAssetPath")
            && Read(presenter, "LoopPrefab") is GameObject loop && AssetDatabase.GetAssetPath(loop) == Text(presenter, "LoopAssetPath");
    }

    internal static bool DistortionAdapterValid(object presenter, GameObject authored)
    {
        if (presenter == null || !authored) return false;
        var renderer = Read(presenter, "DistortionRenderer") as Renderer;
        var clone = Read(presenter, "DistortionMaterial") as Material;
        var originals = Read(presenter, "DistortionOriginalMaterials") as Material[];
        var originalBlock = Read(presenter, "DistortionOriginalBlock") as MaterialPropertyBlock;
        if (!renderer || !clone || originals == null || originals.Length == 0 || !originals[0] || originalBlock == null
            || renderer.transform != authored.transform.Find("Distortion")
            || Int(presenter, "OwnedMaterialCount") != 1 || Int(presenter, "OwnedMeshCount") != 0
            || clone.name != "Finale_OriginalDistortion_Masked_Runtime" || !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(clone))
            || !clone.shader || clone.shader != Resources.Load<Shader>("PortalFinale/MaskedDistortion")
            || clone.shader.name != "SpatialRift/PortalFinale/MaskedDistortion" || !clone.shader.isSupported || ShaderUtil.ShaderHasError(clone.shader)) return false;
        var actual = renderer.sharedMaterials;
        bool installed = Bool(presenter, "DistortionAdapterInstalled");
        if (actual.Length != originals.Length) return false;
        for (int slot = 0; slot < actual.Length; slot++)
            if (actual[slot] != (installed && slot == 0 ? clone : originals[slot])) return false;
        // No allowance for runtime clones on any other surface or on the Loop continuation.
        var root = VisualRoot(presenter);
        if (!root) return false;
        foreach (var other in authored.GetComponentsInChildren<Renderer>(true).Concat(root.GetComponentsInChildren<Renderer>(true)))
            if (other != renderer && other.sharedMaterials.Any(m => m == clone)) return false;
        return installed == Bool(presenter, "OriginalVisible");
    }

    internal static string Capture(PortalProgressController portal, string label, string detail, Vector3 target, bool angle = false, bool visualFixture = false)
    {
        string shot = Shot(label, target, angle);
        string metadata = FilePath("Outputs", label, ".txt");
        File.WriteAllText(metadata, (visualFixture ? "VISUAL FIXTURE ONLY; NOT NATURAL PROGRESSION OR A HEADSET TEST\n" : "NATURAL RUNTIME TIMELINE, SYNTHETIC EDITOR INPUT; NOT A HEADSET TEST\n") + detail + "\n" + State(portal)
            + "\nIndependent 1920x1080 camera, project-default sRGB render/readback, no gamma post-transform. "
            + "Independent capture color/depth textures stay On for vendor refraction; production XR camera releases its extra color-copy override at the steady Loop handoff and retains depth until finale cleanup. "
            + (visualFixture ? "Temporary reversible art-material/renderer overrides; no progression changes.\n" : "No material or progression overrides.\n")
            + "CLEAN ART CAPTURE: only renderers under existing XR Origin objects are temporarily excluded with forceRenderingOff for Camera.Render, then restored synchronously in finally. Gameplay objects, inputs, HMD pose and the laboratory state stay live and unchanged.\n"
            + "Target=" + target.ToString("F5") + " angle=" + angle + "\n" + shot + "\n" + Inspect(portal));
        return shot + "\n" + metadata;
    }

    static string Shot(string label, Vector3 target, bool angle)
    {
        const int width = 1920, height = 1080;
        var go = new GameObject("EditorOnly_PortalFinaleReviewCamera") { hideFlags = HideFlags.HideAndDontSave, tag = "EditorOnly" };
        var camera = go.AddComponent<Camera>(); camera.enabled = false;
        // Match the runtime finale camera's required textures for the vendor refraction.
        var cameraData = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        cameraData.requiresColorOption = UnityEngine.Rendering.Universal.CameraOverrideOption.On;
        cameraData.requiresDepthOption = UnityEngine.Rendering.Universal.CameraOverrideOption.On;
        camera.fieldOfView = 54; camera.aspect = width / (float)height; camera.nearClipPlane = .015f; camera.farClipPlane = 80;
        camera.allowMSAA = true; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.02f, .025f, .03f);
        Vector3 position = target + new Vector3(angle ? 1.3f : 0, angle ? .05f : 0, 3.3f);
        camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, Vector3.up));
        var previous = RenderTexture.active;
        var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
        Texture2D texture = null;
        try
        {
            camera.targetTexture = rt;
            var rigRenderers = Object.FindObjectsByType<XROrigin>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .SelectMany(rig => rig.GetComponentsInChildren<Renderer>(true)).Where(r => r).Distinct().ToArray();
            var renderingOffBefore = rigRenderers.Select(r => r.forceRenderingOff).ToArray();
            try
            {
                foreach (var renderer in rigRenderers) renderer.forceRenderingOff = true;
                camera.Render();
            }
            finally
            {
                // This exclusion belongs only to the independent still render. Restore before readback,
                // without disabling objects, XR input, tracking or changing any material/state values.
                for (int i = 0; i < rigRenderers.Length; i++)
                    if (rigRenderers[i]) rigRenderers[i].forceRenderingOff = renderingOffBefore[i];
            }
            RenderTexture.active = rt;
            texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0); texture.Apply();
            string file = FilePath("Outputs", label, ".png"); File.WriteAllBytes(file, texture.EncodeToPNG()); return file;
        }
        finally
        {
            camera.targetTexture = null; RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt);
            if (texture) Object.DestroyImmediate(texture); Object.DestroyImmediate(go);
        }
    }
}

/// <summary>Independent protected-frame baseline, captured at settled 3/3 before the explicit Trigger.</summary>
sealed class C3RetainedFrameSnapshot
{
    sealed class SavedRenderer
    {
        internal Renderer renderer; internal Material[] materials; internal MaterialPropertyBlock block;
        internal MaterialPropertyBlock[] slots; internal bool enabled, active;
        internal Vector3 position, scale; internal Quaternion rotation;
        internal PhaseShardSequence pulseOwner;
        internal Color pulseTint;
        internal float pulseMin, pulseMax;
    }
    readonly SavedRenderer[] renderers;
    readonly Collider[] colliders;
    readonly bool[] colliderEnabled, colliderActive;
    internal int RendererCount => renderers.Length;
    internal int VisibleCount => renderers.Count(s => s.enabled && s.active);
    internal Renderer[] Renderers => renderers.Select(s => s.renderer).ToArray();
    internal C3RetainedFrameSnapshot(PortalProgressController portal)
    {
        var source = C3FinaleReviewCapture.SerializedObjectReference(portal, "activePortal");
        var panel = C3FinaleReviewCapture.SerializedObjectReference(portal, "inactivePortal");
        var node = portal.Finale && portal.Finale.ActivationNode ? portal.Finale.ActivationNode.transform : null;
        bool Protected(Transform t) => (!source || !t.IsChildOf(source.transform)) && (!panel || !t.IsChildOf(panel.transform)) && (!node || !t.IsChildOf(node));
        renderers = portal.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled && r.gameObject.activeInHierarchy && Protected(r.transform))
            .Select(r =>
            {
                var block = new MaterialPropertyBlock(); r.GetPropertyBlock(block);
                var materials = r.sharedMaterials; var slots = new MaterialPropertyBlock[materials.Length];
                for (int i = 0; i < slots.Length; i++) { slots[i] = new MaterialPropertyBlock(); r.GetPropertyBlock(slots[i], i); }
                var saved = new SavedRenderer { renderer = r, materials = materials, block = block, slots = slots, enabled = r.enabled,
                    active = r.gameObject.activeInHierarchy, position = r.transform.localPosition, rotation = r.transform.localRotation, scale = r.transform.localScale };
                var owner = r.GetComponentInParent<PhaseShardSequence>();
                if (owner && owner.isActiveAndEnabled && owner.IsInserted && block.HasProperty("_EmissionColor"))
                {
                    var serialized = new SerializedObject(owner);
                    var bindings = serialized.FindProperty("shardRenderers");
                    bool bound = Enumerable.Range(0, bindings.arraySize)
                        .Any(i => bindings.GetArrayElementAtIndex(i).objectReferenceValue == r);
                    if (bound)
                    {
                        saved.pulseOwner = owner;
                        saved.pulseTint = serialized.FindProperty("emissionColor").colorValue;
                        saved.pulseMin = serialized.FindProperty("minimumEmission").floatValue;
                        saved.pulseMax = serialized.FindProperty("maximumEmission").floatValue;
                    }
                }
                return saved;
            }).ToArray();
        colliders = portal.GetComponentsInChildren<Collider>(true).Where(c => Protected(c.transform)).ToArray();
        colliderEnabled = colliders.Select(c => c.enabled).ToArray(); colliderActive = colliders.Select(c => c.gameObject.activeInHierarchy).ToArray();
    }
    internal void Validate(string phase, Action<string, bool, string> check)
    {
        check(phase + " protected frame binding", renderers.Length > 0, "Independent retained-frame baseline contains visible metal/socket renderers.");
        for (int i = 0; i < renderers.Length; i++)
        {
            var s = renderers[i]; var r = s.renderer; string key = phase + " retained renderer " + i;
            check(key + " materials", r && r.sharedMaterials.SequenceEqual(s.materials), "Exact original material identities: " + (r ? r.name : "MISSING"));
            check(key + " visibility/pose", r && r.enabled == s.enabled && r.gameObject.activeInHierarchy == s.active
                && Vector3.Distance(r.transform.localPosition, s.position) < .00001f && Quaternion.Angle(r.transform.localRotation, s.rotation) < .001f
                && Vector3.Distance(r.transform.localScale, s.scale) < .00001f, "Metal frame and socket shards retain visible geometry and local pose.");
            if (!r) continue;
            var block = new MaterialPropertyBlock(); r.GetPropertyBlock(block);
            bool verifiedPulse = false;
            if (s.pulseOwner)
            {
                // Independent prediction of the pre-existing PhaseShardSequence.Update pulse.
                // Do not exempt emission on metal, on another renderer, or in per-material slots.
                float wave = .5f + .5f * Mathf.Sin(Time.time * 1.4f * Mathf.PI);
                var expected = s.pulseTint * (Mathf.Lerp(s.pulseMin, s.pulseMax, wave)
                    * (1 + s.pulseOwner.HoldProgress * .9f));
                verifiedPulse = s.pulseOwner.isActiveAndEnabled && s.pulseOwner.IsInserted
                    && s.pulseOwner.State == PhaseShardSequence.ShardState.Inserted
                    && block.HasProperty("_EmissionColor")
                    && EmissionMatches(block.GetColor("_EmissionColor"), expected);
                check(key + " authored emission pulse", verifiedPulse,
                    "Bound inserted PhaseShardSequence must produce its original time-dependent emission; no arbitrary colour/intensity exemption.");
            }
            bool same = C3FinaleMpbDiagnostics.ShaderAndOwnedPropertiesEqual(s.block, block, s.materials,
                verifiedPulse ? "_EmissionColor" : null);
            for (int slot = 0; slot < s.slots.Length; slot++)
            {
                block.Clear(); r.GetPropertyBlock(block, slot);
                same &= C3FinaleMpbDiagnostics.ShaderAndOwnedPropertiesEqual(s.slots[slot], block, new[] { s.materials[slot] });
            }
            check(key + " MPBs", same, "Global/per-slot presence and all static/finale-owned properties remain unchanged; only independently verified authored global shard emission may animate.");
        }
        for (int i = 0; i < colliders.Length; i++)
            check(phase + " retained collider " + i, colliders[i] && colliders[i].enabled == colliderEnabled[i]
                && colliders[i].gameObject.activeInHierarchy == colliderActive[i], "Retained frame/socket collider flags remain at baseline.");
    }
    internal static bool EmissionMatches(Color actual, Color expected) =>
        Vector4.Distance((Vector4)actual, (Vector4)expected) < .001f;
}

[DefaultExecutionOrder(1200)]
sealed class C3FinaleReviewObserver : MonoBehaviour
{
    readonly StringBuilder notes = new StringBuilder();
    readonly HashSet<string> passed = new HashSet<string>(), failed = new HashSet<string>(), coverage = new HashSet<string>(), captured = new HashSet<string>();
    PortalProgressController portal; Component finale; XROrigin[] rigs;
    GameObject oldActive, oldInactive; Collider[] panelColliders; bool[] panelColliderEnabled;
    C3RetainedFrameSnapshot retainedFrame;
    Transform portalParent; Vector3 portalLocalPosition, portalLocalScale, rootPosition; Quaternion portalLocalRotation, rootRotation;
    string label, previousState; int previousCount = -1, observations, consoleErrors;
    Vector3 captureCenter, originalRigPosition; Quaternion originalRigRotation;
    float nextCheck, explicitStartRealtime; bool complete, requested, duplicateChecked, rigPoseSaved;
    public string Summary => "pass=" + passed.Count + " fail=" + failed.Count + " consoleErrors=" + consoleErrors + " captures=" + captured.Count
        + " observations=" + observations + " complete=" + complete + " run=" + label;

    public void Begin(string requestedLabel, PortalProgressController source)
    {
        portal = source; finale = C3FinaleReviewCapture.Finale(portal); label = C3FinaleReviewCapture.Unique(requestedLabel);
        rigs = Object.FindObjectsByType<XROrigin>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        oldActive = C3FinaleReviewCapture.SerializedObjectReference(portal, "activePortal");
        oldInactive = C3FinaleReviewCapture.SerializedObjectReference(portal, "inactivePortal");
        panelColliders = oldInactive ? oldInactive.GetComponentsInChildren<Collider>(true) : Array.Empty<Collider>();
        panelColliderEnabled = panelColliders.Select(c => c.enabled).ToArray();
        portalParent = portal.transform.parent; portalLocalPosition = portal.transform.localPosition;
        portalLocalRotation = portal.transform.localRotation; portalLocalScale = portal.transform.localScale;
        // Frame the complete authored portal including its floor edge. Follow the installation
        // transform rather than the old lightning sprite bounds or hard-coded world coordinates.
        captureCenter = portal.transform.TransformPoint(new Vector3(0, 1.6f, .15f));
        notes.AppendLine("PASSIVE OBSERVER. No shard grants, material overrides, forced visuals, rig changes, or automatic activation. C3FinaleStart is an explicit separate synthetic player press and temporarily stages only XR Origin at the player side.");
        notes.AppendLine("Camera renders may delay the Editor. Timestamps are observed runtime samples, not headset timing or performance proof.");
        notes.AppendLine("Clean art stills exclude only XR Origin renderers during the independent Camera.Render using synchronously restored forceRenderingOff flags. No gameplay object, input, HMD local transform, material or lab visibility is changed for capture.");
        notes.AppendLine("Late-start observers honestly report unavailable 0/1/2 coverage. No record/result scene or exit transition is exercised here.");
        notes.AppendLine(C3FinaleReviewCapture.Inspect(portal));
        Application.logMessageReceived += OnLog;
        Check("finale observable API present", new[] { "Current", "Clock", "ActivationCount", "CanBegin", "FrameRendererCount", "FrameVisibleCount", "FrameCollidersDisabled", "PanelRendererCount", "PanelVisibleCount", "PanelCollidersDisabled", "LegacyPortalVisible" }
            .All(p => C3FinaleReviewCapture.Read(finale, p) != null), "Required runtime status properties are present; missing reflection values cannot silently become passing false checks.");
        Validate(); SaveReport();
    }

    public string CheckEarlyGate()
    {
        int before = C3FinaleReviewCapture.Int(finale, "ActivationCount"), count = portal.Count;
        bool direct = portal.TryActivatePortal();
        C3FinaleReviewCapture.Trigger(finale, false);
        bool trigger = C3FinaleReviewCapture.Trigger(finale, true);
        C3FinaleReviewCapture.Trigger(finale, false);
        coverage.Add("explicit early gate " + count);
        Check("explicit early gate " + count, !direct && !trigger && !portal.IsActive && C3FinaleReviewCapture.Int(finale, "ActivationCount") == before,
            "Explicit production activation request and synthetic Trigger both refused at " + count + "/3; no registration or reveal is changed.");
        return SaveReport();
    }

    public string RequestStart()
    {
        if (rigs.Length != 1 || !rigs[0] || !rigs[0].Camera) return "REFUSED: exactly one existing XR Origin with a camera is required";
        var origin = rigs[0].transform; var eye = rigs[0].Camera.transform;
        originalRigPosition = origin.position; originalRigRotation = origin.rotation; rigPoseSaved = true;
        Vector3 eyeLocalPosition = eye.localPosition; Quaternion eyeLocalRotation = eye.localRotation;
        Vector3 targetEye = portal.transform.TransformPoint(new Vector3(0, 1.8f, 3.4f));
        Vector3 desiredForward = Vector3.ProjectOnPlane(captureCenter - targetEye, Vector3.up).normalized;
        Vector3 currentForward = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
        if (currentForward.sqrMagnitude > .1f && desiredForward.sqrMagnitude > .1f)
            origin.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(currentForward, desiredForward, Vector3.up), Vector3.up) * origin.rotation;
        origin.position += targetEye - eye.position;
        rootPosition = origin.position; rootRotation = origin.rotation;
        notes.AppendLine("SYNTHETIC INPUT SETUP: existing XR Origin temporarily staged to eye world=" + eye.position.ToString("F5")
            + "; saved origin=" + originalRigPosition.ToString("F5") + ". Camera local transform and tracking driver unchanged; restore after stable-loop evidence >=20 s or on observer destroy.");
        Check("HMD local untouched by staging", Vector3.Distance(eye.localPosition, eyeLocalPosition) < .00001f
            && Quaternion.Angle(eye.localRotation, eyeLocalRotation) < .001f, "Only XR Origin changed during explicit input setup.");
        int before = C3FinaleReviewCapture.Int(finale, "ActivationCount");
        explicitStartRealtime = Time.realtimeSinceStartup;
        notes.AppendLine("EXPLICIT C3FinaleStart " + C3FinaleReviewCapture.State(portal));
        bool began;
        retainedFrame = new C3RetainedFrameSnapshot(portal);
        notes.AppendLine("RETAINED FRAME baseline captured immediately before explicit Trigger at settled 3/3: visible renderers=" + retainedFrame.VisibleCount + ". Not the earlier 0/3 socket state.");
        try
        {
            C3FinaleReviewCapture.Trigger(finale, false);
            began = C3FinaleReviewCapture.Trigger(finale, true);
            C3FinaleReviewCapture.Trigger(finale, false);
        }
        catch { RestoreRig(); throw; }
        requested = began || C3FinaleReviewCapture.Int(finale, "ActivationCount") == before + 1;
        Check("explicit settled Trigger accepted", requested, "All three shards settled, QA drivers stopped; activation requested through EditorTrigger, no direct state assignment.");
        if (!requested)
        {
            notes.AppendLine("NOT STARTED: " + C3FinaleReviewCapture.State(portal) + ". Restoring staged XR Origin immediately.");
            RestoreRig();
        }
        if (requested)
        {
            coverage.Add("explicit start");
            bool duplicate = C3FinaleReviewCapture.Trigger(finale, true);
            C3FinaleReviewCapture.Trigger(finale, false);
            bool duplicateDirect = portal.TryActivatePortal();
            duplicateChecked = true;
            Check("duplicate start rejected", !duplicate && !duplicateDirect && C3FinaleReviewCapture.Int(finale, "ActivationCount") == before + 1,
                "A repeated Trigger edge and repeated production request do not launch another sequence.");
        }
        return SaveReport();
    }

    void LateUpdate()
    {
        if (!portal || !finale || string.IsNullOrEmpty(label) || complete) return;
        observations++;
        string state = C3FinaleReviewCapture.Text(finale, "Current");
        if (previousCount != portal.Count || previousState != state)
        {
            previousCount = portal.Count; previousState = state;
            coverage.Add("count " + portal.Count); coverage.Add("state " + state);
            notes.AppendLine(C3FinaleReviewCapture.State(portal)); SaveReport();
        }
        if (Time.unscaledTime >= nextCheck) { nextCheck = Time.unscaledTime + .1f; Validate(); }
        if (state == "Ready" && portal.Count == 3 && portal.IsSettled && portal.PurpleSettled && portal.RedSettled && !requested)
            Capture("ready_3of3", "Three naturally delivered shards settled; activation still awaits an explicit player request.");
        if (!requested) return;
        float clock = C3FinaleReviewCapture.Float(finale, "Clock");
        if (clock >= 1.7f) Capture("converging", "Natural activation clock crossed 1.7 s; the original three lightning sprites converge, without generated ribbons or aperture.");
        if (clock >= 3.5f) Capture("opening_frame", "Natural activation clock crossed 3.5 s; original portal reveal and inactive-panel dissolution are in progress. Metal frame and socket shards remain intact.");
        var handoffAsset = C3FinaleReviewCapture.Presenter(finale);
        // The controller caps advancement at .06s. Start this window .08s before the
        // 5.4s handoff, so an ordinary frame step cannot skip the last Full sample.
        if (clock >= 5.32f && clock < 5.4f && C3FinaleReviewCapture.Bool(handoffAsset, "OriginalVisible"))
            Capture("handoff_full_before", "Observed last Full-reveal sample near 5.35s, before the 5.4s exclusive handoff. Exact clock is recorded below; no forced seek.");
        if (clock >= 5.4f && !C3FinaleReviewCapture.Bool(handoffAsset, "OriginalVisible") && C3FinaleReviewCapture.Bool(handoffAsset, "IsVisible"))
            Capture("handoff_loop_after", "Observed first live Loop sample after the 5.4s exclusive handoff. Exact clock is recorded below; no forced seek or overlap surface.");
        // Clock may intentionally clamp at the last animation key; real elapsed time still permits stable-open evidence.
        float elapsed = Time.realtimeSinceStartup - explicitStartRealtime;
        if (state == "Open" && (clock >= 6.9f || elapsed >= 6.9f))
        {
            Capture("open_front", "Natural full-open state; no entry or lab removal triggered.");
            Capture("open_angle", "Second independent camera at the natural full-open state to inspect the original asset in context.", true);
            if (clock >= 20f)
            {
                var asset = C3FinaleReviewCapture.Presenter(finale);
                Check("stable original-family portal at 20 seconds", C3FinaleReviewCapture.Bool(asset, "Valid")
                    && C3FinaleReviewCapture.Bool(asset, "IsVisible") && C3FinaleReviewCapture.Bool(asset, "IsStable")
                    && C3FinaleReviewCapture.Int(asset, "LiveParticleCount") > 0 && portal.IsActive,
                    "At observed runtime clock >=20 s, the original-family continuation still has live particles; this is not the one-shot's first visible frame.");
                Capture("hold_20s", "Natural clock >=20 seconds: original-family portal remains open and visible after the initial reveal's one-shot lifetime.");
                Validate(); complete = true; RestoreRig(); SaveReport();
            }
        }
    }

    void Validate()
    {
        if (!portal || !finale) return;
        var state = C3FinaleReviewCapture.Text(finale, "Current");
        Check("one XR rig", rigs.Length == 1 && rigs[0], "One pre-existing XR Origin; capture cameras are not XR rigs.");
        Check("portal pose unchanged", portal.transform.parent == portalParent && Vector3.Distance(portal.transform.localPosition, portalLocalPosition) < .00001f
            && Quaternion.Angle(portal.transform.localRotation, portalLocalRotation) < .001f && Vector3.Distance(portal.transform.localScale, portalLocalScale) < .00001f,
            "Portal installation root local pose is unchanged.");
        if (!requested) Check("no automatic activation", !portal.IsActive && C3FinaleReviewCapture.Int(finale, "ActivationCount") == 0,
            "Natural shard delivery/reveal does not activate the portal.");
        if (portal.Count < 3)
            Check("not ready at " + portal.Count, !C3FinaleReviewCapture.Bool(finale, "CanBegin"), "Finale is not startable at " + portal.Count + "/3.");
        if (state != "Open") Check("not active before Open", !portal.IsActive, "Gameplay activation remains false until the full-open state.");
        if (requested)
        {
            Check("single activation", C3FinaleReviewCapture.Int(finale, "ActivationCount") == 1, "One sequence was launched.");
            Check("frame bindings present", retainedFrame != null && C3FinaleReviewCapture.Int(finale, "FrameRendererCount") == retainedFrame.RendererCount
                && C3FinaleReviewCapture.Int(finale, "FrameRendererCount") > 0, "Activation retained-frame binding matches the independently captured pre-Trigger baseline.");
            retainedFrame?.Validate("throughout finale", Check);
            Check("frame stays visible", retainedFrame != null && C3FinaleReviewCapture.Int(finale, "FrameVisibleCount") == retainedFrame.VisibleCount,
                "All originally visible retained metal/socket renderers remain visible, including at Open and HOLD20.");
            Check("frame collider disable never requested", !C3FinaleReviewCapture.Bool(finale, "FrameCollidersDisabled"), "Only the inactive panel is removable, never retained frame colliders.");
            Check("panel bindings present", C3FinaleReviewCapture.Int(finale, "PanelRendererCount") > 0, "Actual inactivePortal binding supplies the dissolving panel.");
            if (rigs.Length == 1 && rigs[0]) Check("XR root stationary during finale", Vector3.Distance(rigs[0].transform.position, rootPosition) < .0001f
                && Quaternion.Angle(rigs[0].transform.rotation, rootRotation) < .001f, "Sequence does not teleport or rotate XR Origin; HMD local pose is untouched by this helper.");
        }
        if (!requested) Check("original source hidden before activation", oldActive && !oldActive.activeSelf,
            "Authored Portal_Active_Purple stays hidden until explicit settled activation; it is deliberately used during the reveal, not suppressed.");
        var presenter = C3FinaleReviewCapture.Presenter(finale);
        if (requested)
        {
            Check("original asset presenter valid", presenter != null && C3FinaleReviewCapture.Bool(presenter, "Valid")
                && C3FinaleReviewCapture.VisualRoot(presenter), "Original asset presenter has a valid owned continuation root.");
            Check("original scene asset bound", C3FinaleReviewCapture.Read(presenter, "AuthoredPortal") is GameObject authored && authored == oldActive,
                "Presenter binds the existing scene Portal_Active_Purple, not a custom replacement aperture.");
            Check("original-family materials preserved", C3FinaleReviewCapture.OriginalFamilyMaterials(presenter, oldActive),
                "Original reveal and stable continuation preserve vendor material references; only exact source Distortion slot0 may use the approved scoped masked adapter.");
            Check("scoped Distortion adapter only", C3FinaleReviewCapture.DistortionAdapterValid(presenter, oldActive),
                "Exactly one owned masked material, only on the original Distortion child during Full reveal; originals reinstated at hidden/Loop states.");
            if (C3FinaleReviewCapture.Bool(presenter, "OriginalVisible")) coverage.Add("original reveal visible");
        }
        float dissolved = C3FinaleReviewCapture.Float(finale, "Dissolution");
        if (C3FinaleReviewCapture.Bool(finale, "PanelCollidersDisabled"))
            Check("panel blockers removed only after panel gone", C3FinaleReviewCapture.Int(finale, "PanelVisibleCount") == 0 || dissolved >= .999f,
                "Only inactive-panel collider flags are removable after its visual dissolution.");
        if (panelColliders.Length > 0 && dissolved <= .001f)
            for (int i = 0; i < panelColliders.Length; i++)
                if (panelColliders[i]) Check("panel collider before dissolution " + i, panelColliders[i].enabled == panelColliderEnabled[i],
                    "Panel collider enabled flag unchanged before panel dissolution.");
        if (state == "Open")
        {
            if (!coverage.Contains("fresh final rig count"))
            {
                coverage.Add("fresh final rig count");
                Check("one XR rig at Open", Object.FindObjectsByType<XROrigin>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 1,
                    "Fresh full-open inventory confirms no additional XR rig was created.");
            }
            Check("active at Open", portal.IsActive, "Gameplay IsActive becomes true at full opening.");
            Check("original-family asset visible at Open", C3FinaleReviewCapture.Bool(presenter, "IsVisible")
                && C3FinaleReviewCapture.Bool(presenter, "IsStable") && C3FinaleReviewCapture.Int(presenter, "LiveParticleCount") > 0,
                "Stable original-family particle portal is visibly alive at full opening.");
            Check("inactive panel absent at Open", C3FinaleReviewCapture.Int(finale, "PanelVisibleCount") == 0, "Only the old inactive panel is absent at full opening; metal frame remains.");
            Check("panel blockers removed at Open", C3FinaleReviewCapture.Bool(finale, "PanelCollidersDisabled"), "Inactive panel removal has completed, including any panel-only blocking colliders.");
            for (int i = 0; i < panelColliders.Length; i++)
                if (panelColliders[i]) Check("panel collider off at Open " + i, !panelColliders[i].enabled || !panelColliders[i].gameObject.activeInHierarchy,
                    "Inactive-panel collider no longer blocks the aperture; retained frame colliders are checked separately against their baseline.");
        }
        var visuals = C3FinaleReviewCapture.Visuals(finale);
        var visualRoot = C3FinaleReviewCapture.VisualRoot(visuals);
        if (requested) Check("visual system valid", visuals != null && C3FinaleReviewCapture.Bool(visuals, "Valid") && visualRoot,
            "Owned finale visual system reports valid and has a live root.");
        var assetRoot = C3FinaleReviewCapture.VisualRoot(presenter);
        foreach (var inspectedRoot in new[] { visualRoot, assetRoot, oldActive ? oldActive.transform : null }.Where(t => t).Distinct())
            foreach (var renderer in inspectedRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (C3FinaleReviewCapture.NonDrawingParticle(renderer))
                {
                    string key = "NON_DRAW " + C3FinaleReviewCapture.Hierarchy(renderer.transform);
                    if (coverage.Add(key)) notes.AppendLine(key + ": renderMode=None AND trails disabled; intentionally no drawn body/trail. No material assertion waived for actual draw geometry.");
                    continue;
                }
                var materials = C3FinaleReviewCapture.DrawingMaterials(renderer);
                Check("draw material slots " + C3FinaleReviewCapture.Hierarchy(renderer.transform), materials.Length > 0,
                    "Every drawing renderer has a body and/or enabled-trail material slot; no inactive-object exemption.");
                foreach (var material in materials)
                    Check("shader " + (material ? material.name : renderer.name + " missing"), material && material.shader && material.shader.isSupported && !ShaderUtil.ShaderHasError(material.shader),
                        "Every required body/trail material has a supported shader without import errors.");
            }
    }

    void Capture(string key, string detail, bool angle = false)
    {
        if (!captured.Add(key)) return;
        coverage.Add("capture " + key);
        try { notes.AppendLine(C3FinaleReviewCapture.Capture(portal, label + "_" + key, detail, captureCenter, angle)); }
        catch (Exception error) { Check("capture " + key, false, error.ToString()); }
    }
    void Check(string key, bool ok, string detail)
    {
        if ((ok ? passed : failed).Add(key)) notes.AppendLine((ok ? "PASS " : "FAIL ") + key + ": " + detail);
    }
    void OnLog(string message, string stack, LogType type)
    {
        if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
        consoleErrors++; notes.AppendLine("CONSOLE " + type + ": " + message + "\n" + stack);
    }
    void OnDestroy()
    {
        Application.logMessageReceived -= OnLog;
        RestoreRig();
        if (!complete && !string.IsNullOrEmpty(label)) SaveReport();
    }
    void RestoreRig()
    {
        if (!rigPoseSaved) return;
        rigPoseSaved = false;
        if (rigs.Length == 1 && rigs[0])
        {
            rigs[0].transform.SetPositionAndRotation(originalRigPosition, originalRigRotation);
            notes.AppendLine("RESTORED existing XR Origin world pose after explicit finale review. HMD local pose never assigned.");
            Check("staged XR root restored", Vector3.Distance(rigs[0].transform.position, originalRigPosition) < .00001f
                && Quaternion.Angle(rigs[0].transform.rotation, originalRigRotation) < .001f, "Exact pre-review root pose restored.");
        }
    }
    public string SaveReport()
    {
        string[] needed = { "count 0", "count 1", "count 2", "count 3", "state Ready", "state Converging", "state Opening", "state Open", "explicit start",
            "capture ready_3of3", "capture converging", "capture opening_frame", "capture handoff_full_before", "capture handoff_loop_after",
            "capture open_front", "capture open_angle", "original reveal visible", "capture hold_20s" };
        var missing = needed.Where(s => !coverage.Contains(s)).ToArray();
        string file = C3FinaleReviewCapture.FilePath("QA", label + "_review", ".txt");
        File.WriteAllText(file, "PORTAL FINALE EDITOR REVIEW\n" + Summary + "\ncoverage=" + (needed.Length - missing.Length) + "/" + needed.Length
            + "\nduplicatePressChecked=" + duplicateChecked + "\nexplicit negative gates observed=" + string.Join(",", coverage.Where(c => c.StartsWith("explicit early gate")))
            + "\n" + (missing.Length == 0 ? "All requested timeline categories observed." : "NOT OBSERVED: " + string.Join("; ", missing))
            + "\n" + notes + (portal ? "\nFINAL " + C3FinaleReviewCapture.State(portal) : "\nPortal no longer available"));
        return Summary + " coverage=" + (needed.Length - missing.Length) + "/" + needed.Length + "\n" + file;
    }
}
#endif
