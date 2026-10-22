#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

public static partial class SpatialRiftBridgeCommands
{
    public static string C3FinaleRobustness(string args)
    {
        if (!Application.isPlaying) return "REFUSED: Play Mode required";
        if (Cycle3RedQADriver.Running || SecondCycleQADriver.Running) return "REFUSED: finish cycle QA first";
        var existing = Object.FindFirstObjectByType<C3FinaleRobustnessDriver>();
        if (existing) return existing.Report();
        var portal = Object.FindFirstObjectByType<PortalProgressController>(FindObjectsInactive.Include);
        if (!portal || !portal.Finale || !portal.Finale.IsOpen || portal.Count != 3)
            return "REFUSED: finish and capture the natural 3/3 Open sequence first";
        var reality = Object.FindFirstObjectByType<RealityShiftController>();
        if (!reality || !reality.origin || !reality.origin.Camera || reality.Layer != RealityShiftController.RealityLayer.Laboratory)
            return "REFUSED: original laboratory XR Origin required";
        var observer = Resources.FindObjectsOfTypeAll<C3FinaleReviewObserver>().FirstOrDefault(o => o && o.gameObject.scene.IsValid());
        if (observer && !(C3FinaleReviewCapture.Read(observer, "complete") is bool complete && complete))
            return "REFUSED: first timeline capture is still running";
        var go = new GameObject("EditorOnly_PortalFinaleRobustness") { hideFlags = HideFlags.DontSave, tag = "EditorOnly" };
        var driver = go.AddComponent<C3FinaleRobustnessDriver>(); driver.Begin(args, portal, reality);
        return "Dedicated robustness run started; original screenshot report is untouched. " + driver.Report();
    }
    public static string C3FinaleRobustnessReport(string args)
    {
        var driver = Object.FindFirstObjectByType<C3FinaleRobustnessDriver>();
        return driver ? driver.Report() : "No dedicated finale robustness run.";
    }
}

sealed class C3FinaleRobustnessDriver : MonoBehaviour
{
    sealed class RendererSnapshot
    {
        public Renderer renderer; public Material[] originalMaterials; public bool originalEnabled;
        public MaterialPropertyBlock block;
    }
    sealed class OwnedSnapshot
    {
        public Transform root;
        public Transform assetRoot;
        public GameObject originalAsset;
        public RendererSnapshot[] originalAssetRenderers;
        public Vector3 sourcePosition, sourceScale; public Quaternion sourceRotation;
        public Camera eye;
        public UniversalAdditionalCameraData cameraData;
        public CameraOverrideOption originalColorOption, originalDepthOption;
        public bool cameraDataCreated;
        public Material[] materials; public Mesh[] meshes;
        public RendererSnapshot[] housing, cracks;
        public Collider[] colliders; public bool[] colliderEnabled;
        public Collider[] panelColliders; public bool[] panelColliderEnabled;
    }
    PortalProgressController portal; PortalFinaleController finale; RealityShiftController reality;
    Transform origin; Vector3 originalPosition; Quaternion originalRotation; bool poseSaved, done, success;
    bool portalEnabled, finaleEnabled; int pass, fail, errors, initialActivations;
    float started, finishedAt; string label, reportPath;
    readonly StringBuilder notes = new StringBuilder();
    int baseMaterialCount, baseMeshCount;
    C3RetainedFrameSnapshot retainedFrame;

    public void Begin(string requested, PortalProgressController p, RealityShiftController r)
    {
        portal = p; finale = p.Finale; reality = r; origin = r.origin.transform;
        retainedFrame = new C3RetainedFrameSnapshot(portal);
        portalEnabled = portal.enabled; finaleEnabled = finale.enabled; initialActivations = finale.ActivationCount;
        originalPosition = origin.position; originalRotation = origin.rotation; poseSaved = true;
        var eye = reality.origin.Camera.transform;
        Vector3 eyeLocal = eye.localPosition; Quaternion eyeRot = eye.localRotation;
        Vector3 targetEye = portal.transform.TransformPoint(new Vector3(0, 1.8f, 3.4f));
        Vector3 desired = Vector3.ProjectOnPlane(portal.transform.TransformPoint(new Vector3(0, 1.7f, .15f)) - targetEye, Vector3.up).normalized;
        Vector3 current = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
        if (desired.sqrMagnitude > .1f && current.sqrMagnitude > .1f)
            origin.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(current, desired, Vector3.up), Vector3.up) * origin.rotation;
        origin.position += targetEye - eye.position;
        label = C3FinaleReviewCapture.Unique("robustness_" + requested);
        reportPath = C3FinaleReviewCapture.FilePath("QA", label, ".txt");
        notes.AppendLine("EXPLICIT, SYNTHETIC EDITOR ROBUSTNESS AFTER THE FIRST OPEN CAPTURES. No shard grants, progress assignments, scene saves or headset claims.");
        notes.AppendLine("Cancels and restarts production presentation through normal enabled lifecycle and Trigger handlers. A separate report; first screenshot evidence is not rewritten.");
        Check(Vector3.Distance(eye.localPosition, eyeLocal) < .00001f && Quaternion.Angle(eye.localRotation, eyeRot) < .001f,
            "input staging changes existing XR Origin only, never camera local pose");
        Application.logMessageReceived += OnLog;
        started = Time.realtimeSinceStartup;
        StartCoroutine(Wrap());
    }

    IEnumerator Wrap()
    {
        var stack = new Stack<IEnumerator>(); stack.Push(Run());
        while (stack.Count > 0)
        {
            if (Time.realtimeSinceStartup - started > 19f) { Check(false, "bounded run timed out at 19 s"); break; }
            bool more = false; object value = null; Exception error = null;
            try { more = stack.Peek().MoveNext(); if (more) value = stack.Peek().Current; }
            catch (Exception ex) { error = ex; }
            if (error != null) { Check(false, "exception: " + error); break; }
            if (!more) { stack.Pop(); continue; }
            if (value is IEnumerator nested) stack.Push(nested); else yield return value;
        }
        if ((fail != 0 || errors != 0) && finale) { finale.enabled = false; finale.enabled = finaleEnabled; }
        Restore();
        success = fail == 0 && errors == 0;
        finishedAt = Time.realtimeSinceStartup; done = true; Save();
    }

    IEnumerator Run()
    {
        Check(portal.IsActive && finale.IsOpen, "starts after natural complete opening");
        CheckRetained("initial Open");
        var first = Snapshot(); baseMaterialCount = first.materials.Length; baseMeshCount = first.meshes.Length;
        var panel = C3FinaleReviewCapture.SerializedObjectReference(portal, "inactivePortal");
        Check(panel && first.housing.Length > 0 && first.housing.Length == finale.PanelRendererCount
            && first.housing.All(s => s.renderer && s.renderer.transform.IsChildOf(panel.transform)) && first.cracks.Length == 3,
            "only actual inactive-panel renderer restoration snapshots and all three cracks are owned by visual presentation");
        Check(baseMeshCount == 0 && finale.Visuals.OwnedMeshCount == 0,
            "reversible panel/crack presentation creates no custom aperture mesh");
        yield return XBlocked("Open");

        finale.enabled = false;
        LogCrackBlocks(first, "component disable immediate (before next Update)");
        yield return TwoFrames();
        LogCrackBlocks(first, "component disable after two frames");
        CheckCleanup(first, "component disable");
        int count = finale.ActivationCount;
        finale.EditorTrigger(false);
        bool heldAttempt = finale.EditorTrigger(true);
        Check(!heldAttempt && !portal.IsActive, "Trigger first pressed while component disabled is refused");
        finale.enabled = true;
        yield return null;
        Check(finale.CanBegin && finale.Current == PortalFinaleController.State.Ready, "re-enabled settled portal returns to Ready");
        for (int i = 0; i < 5; i++)
        {
            Check(!finale.EditorTrigger(true) && finale.ActivationCount == count && !portal.IsActive,
                "held Trigger does not become a fresh edge on Ready, frame " + i);
            yield return null;
        }
        finale.EditorTrigger(false);
        bool resumed = finale.EditorTrigger(true); finale.EditorTrigger(false);
        Check(resumed && finale.ActivationCount == count + 1, "release then new Trigger edge starts exactly one sequence");
        if (!resumed) yield break;
        // Visuals intentionally defer original panel snapshots/replacement material allocation
        // until the first non-zero Evaluate. Compare complete ownership, not constructor-only state.
        yield return TwoFrames();
        yield return Until(() => finale.Clock > 0, 1f, "first restarted visuals evaluated before ownership snapshot");
        if (finale.Clock <= 0) yield break;
        var second = Snapshot();
        Check(second.materials.Length == baseMaterialCount && second.meshes.Length == baseMeshCount, "restart creates the same bounded number of owned materials and meshes");
        yield return Until(() => finale.Clock >= 2.6f, 5f, "natural restart reaches Opening");
        Check(finale.AssetPresenter != null && finale.AssetPresenter.OriginalVisible, "opening camera-texture check samples the authored Full reveal");
        CheckCameraTexturesOn("authored Full reveal at " + finale.Clock.ToString("F3"));
        CheckRetained("restarted Opening");
        yield return XBlocked("Opening");

        portal.enabled = false;
        yield return TwoFrames();
        LogCrackBlocks(second, "owner disable after two frames");
        CheckCleanup(second, "owner disable");
        Check(!portal.IsActive && !finale.IsRunning && !finale.IsOpen, "disabled owner cancels animation and resets gameplay active flag");
        portal.enabled = true;
        yield return TwoFrames();
        Check(finale.CanBegin, "owner re-enable restores readiness without losing three delivered shards");
        Check(portal.Count == 3 && portal.RegisteredMask == 7, "all progression remains naturally delivered 3/3 through cancellation");
        finale.EditorTrigger(false);
        bool again = finale.EditorTrigger(true); finale.EditorTrigger(false);
        Check(again && finale.ActivationCount == initialActivations + 2, "second fresh restart starts once, no automatic restart");
        if (!again) yield break;
        yield return TwoFrames();
        yield return Until(() => finale.Clock > 0, 1f, "second restarted visuals evaluated before ownership snapshot");
        if (finale.Clock <= 0) yield break;
        var third = Snapshot();
        Check(third.materials.Length == baseMaterialCount && third.meshes.Length == baseMeshCount, "second restart owned-asset counts match initial presentation");
        yield return Until(() => finale.IsOpen, 9f, "second restarted presentation reaches Open");
        Check(portal.IsActive && !finale.FrameCollidersDisabled && finale.FrameVisibleCount == retainedFrame.VisibleCount
            && finale.PanelRendererCount > 0 && finale.PanelVisibleCount == 0 && finale.PanelCollidersDisabled,
            "restarted Open retains metal frame/socket shards and their colliders; only inactive panel is removed");
        CheckRetained("restarted Open");
        foreach (var collider in third.panelColliders)
            Check(collider && (!collider.enabled || !collider.gameObject.activeInHierarchy), "panel-only blocker removed at restarted Open");
        CheckCameraTexturesOn("restarted Open");
        Check(CountRoots("PortalFinale_RuntimeVisuals") == 1 && CountRoots("PortalFinale_Feedback (runtime)") == 1,
            "only one visuals root and one feedback root survive after two restarts");
        Check(finale.AssetPresenter != null && finale.AssetPresenter.Valid && finale.AssetPresenter.IsVisible
            && finale.AssetPresenter.IsStable && finale.AssetPresenter.LiveParticleCount > 0,
            "restarted Open owns a visible stable original-family asset presenter");
        Check(third.assetRoot && CountRoots(third.assetRoot.name) == 1 && !first.assetRoot && !second.assetRoot,
            "original-family continuation owns one root; both disposed continuation roots are destroyed");
        Check(C3FinaleReviewCapture.OriginalFamilyMaterials(finale.AssetPresenter, third.originalAsset),
            "restarted asset references remain in the original material family");
        Check(CountRoots("PortalFinale_CentralNode (runtime)") == 1, "activation node is reused without duplication");
        Check(first.materials.All(m => !m) && first.meshes.All(m => !m) && second.materials.All(m => !m) && second.meshes.All(m => !m),
            "all native objects owned by both disposed presentations are destroyed");
        foreach (var material in third.materials)
            Check(material && material.shader && material.shader.isSupported && !ShaderUtil.ShaderHasError(material.shader),
                "recreated material shader supported: " + (material ? material.name : "MISSING"));
        notes.AppendLine("FINAL " + C3FinaleReviewCapture.State(portal));
    }

    IEnumerator XBlocked(string state)
    {
        int transitions = reality.TransitionCount, denied = reality.DeniedCount;
        var layer = reality.Layer;
        reality.EditorPrimary(false); yield return null;
        reality.EditorPrimary(true);
        float until = Time.realtimeSinceStartup + Mathf.Clamp(reality.holdSeconds + .18f, .3f, 1.3f);
        while (Time.realtimeSinceStartup < until) yield return null;
        reality.EditorPrimary(false); yield return null; reality.EditorReleasePrimary();
        Check(reality.Layer == layer && layer == RealityShiftController.RealityLayer.Laboratory && reality.TransitionCount == transitions
            && reality.DeniedCount > denied, "real X-hold handler blocks Reality shift during " + state);
    }

    OwnedSnapshot Snapshot()
    {
        var visual = finale.Visuals;
        if (visual == null || !visual.Valid) throw new InvalidOperationException("Expected live valid visual ownership snapshot");
        var asset = finale.AssetPresenter;
        var originalAsset = C3FinaleReviewCapture.SerializedObjectReference(portal, "activePortal");
        if (asset == null || !asset.Valid || !asset.Root || !originalAsset)
            throw new InvalidOperationException("Expected valid original-asset presenter and original scene binding");
        var eye = C3FinaleReviewCapture.Read(finale, "eye") as Camera;
        if (!eye || !(C3FinaleReviewCapture.Read(finale, "originalColorOption") is CameraOverrideOption colorBefore)
            || !(C3FinaleReviewCapture.Read(finale, "originalDepthOption") is CameraOverrideOption depthBefore)
            || !(C3FinaleReviewCapture.Read(finale, "cameraDataCreated") is bool dataCreated))
            throw new InvalidOperationException("Camera texture ownership snapshot API missing; cannot silently skip restoration checks");
        CheckCameraTexturesOn("ownership snapshot at " + finale.Current);
        Check(C3FinaleReviewCapture.DistortionAdapterValid(asset, originalAsset),
            "ownership snapshot permits only the approved one-material Distortion adapter at " + finale.Current);
        var distortionRenderer = C3FinaleReviewCapture.Read(asset, "DistortionRenderer") as Renderer;
        var distortionOriginals = C3FinaleReviewCapture.Read(asset, "DistortionOriginalMaterials") as Material[];
        var distortionBlock = C3FinaleReviewCapture.Read(asset, "DistortionOriginalBlock") as MaterialPropertyBlock;
        var distortionClone = C3FinaleReviewCapture.Read(asset, "DistortionMaterial") as Material;
        if (!distortionRenderer || distortionOriginals == null || distortionOriginals.Length == 0 || distortionBlock == null || !distortionClone)
            throw new InvalidOperationException("Distortion adapter baseline/ownership API missing; cleanup evidence cannot use the installed clone as its baseline");
        Check(asset.OwnedMaterialCount == 1 && asset.OwnedMeshCount == 0,
            "asset presenter owns exactly its masked Distortion material and no custom portal meshes");
        notes.AppendLine(C3FinaleReviewCapture.AssetEvidence(asset, originalAsset));
        RendererSnapshot[] SnapshotStates(string field, bool housing)
        {
            var enumerable = C3FinaleReviewCapture.Read(visual, field) as IEnumerable;
            return enumerable == null ? Array.Empty<RendererSnapshot>() : enumerable.Cast<object>().Select(s => new RendererSnapshot
            {
                renderer = C3FinaleReviewCapture.Read(s, "renderer") as Renderer,
                originalMaterials = housing ? C3FinaleReviewCapture.Read(s, "materials") as Material[]
                    : new[] { C3FinaleReviewCapture.Read(s, "originalMaterial") as Material },
                originalEnabled = C3FinaleReviewCapture.Read(s, "enabled") is bool value && value,
                block = C3FinaleReviewCapture.Read(s, "block") as MaterialPropertyBlock
            }).ToArray();
        }
        return new OwnedSnapshot
        {
            root = visual.Root,
            assetRoot = asset.Root,
            originalAsset = originalAsset,
            sourcePosition = originalAsset.transform.localPosition, sourceRotation = originalAsset.transform.localRotation,
            sourceScale = originalAsset.transform.localScale,
            eye = eye, cameraData = eye.GetComponent<UniversalAdditionalCameraData>(), cameraDataCreated = dataCreated,
            originalColorOption = colorBefore, originalDepthOption = depthBefore,
            originalAssetRenderers = originalAsset.GetComponentsInChildren<Renderer>(true).Select(r =>
            {
                var block = new MaterialPropertyBlock(); r.GetPropertyBlock(block);
                return new RendererSnapshot { renderer = r, originalEnabled = r.enabled,
                    originalMaterials = r == distortionRenderer ? distortionOriginals.ToArray() : r.sharedMaterials,
                    block = r == distortionRenderer ? distortionBlock : block };
            }).ToArray(),
            materials = ((IEnumerable)C3FinaleReviewCapture.Read(visual, "ownedMaterials")).Cast<Material>()
                .Concat(new[] { distortionClone }).Distinct().ToArray(),
            meshes = visual.Root.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh).Where(m => m).Distinct().ToArray(),
            housing = SnapshotStates("housingStates", true), cracks = SnapshotStates("crackStates", false),
            colliders = ((Collider[])C3FinaleReviewCapture.Read(finale, "frameColliders")).ToArray(),
            colliderEnabled = ((bool[])C3FinaleReviewCapture.Read(finale, "colliderStates")).ToArray(),
            panelColliders = ((Collider[])C3FinaleReviewCapture.Read(finale, "panelColliders")).ToArray(),
            panelColliderEnabled = ((bool[])C3FinaleReviewCapture.Read(finale, "panelColliderStates")).ToArray()
        };
    }

    void CheckCleanup(OwnedSnapshot snapshot, string phase)
    {
        Check(finale.Visuals == null && !snapshot.root && !portal.IsActive && !finale.FrameCollidersDisabled && !finale.PanelCollidersDisabled,
            phase + ": panel/visual ownership and active flag reset without disabling frame colliders");
        CheckRetained(phase);
        var restoredCameraData = snapshot.eye ? snapshot.eye.GetComponent<UniversalAdditionalCameraData>() : null;
        Check(snapshot.eye && !finale.CameraTextureRestorePending && (snapshot.cameraDataCreated ? !restoredCameraData
            : restoredCameraData && restoredCameraData == snapshot.cameraData
                && restoredCameraData.requiresColorOption == snapshot.originalColorOption
                && restoredCameraData.requiresDepthOption == snapshot.originalDepthOption),
            phase + ": exact pre-finale camera color/depth options restored (color=" + snapshot.originalColorOption
            + ", depth=" + snapshot.originalDepthOption + ", originally created=" + snapshot.cameraDataCreated + ")");
        foreach (var saved in snapshot.housing)
        {
            Check(saved.renderer && saved.renderer.sharedMaterials.SequenceEqual(saved.originalMaterials), phase + ": original material identities restored for " + (saved.renderer ? saved.renderer.name : "MISSING"));
            Check(saved.renderer && saved.renderer.enabled == saved.originalEnabled, phase + ": renderer visibility restored for " + (saved.renderer ? saved.renderer.name : "MISSING"));
            if (saved.renderer) CheckBlock(saved, phase);
        }
        foreach (var saved in snapshot.cracks)
        {
            Check(saved.renderer && saved.renderer.sharedMaterials.SequenceEqual(saved.originalMaterials), phase + ": original crack material identity restored for " + (saved.renderer ? saved.renderer.name : "MISSING"));
            Check(saved.renderer && saved.renderer.enabled == saved.originalEnabled, phase + ": crack visibility restored for " + (saved.renderer ? saved.renderer.name : "MISSING"));
            if (saved.renderer) CheckBlock(saved, phase);
        }
        for (int i = 0; i < snapshot.colliders.Length; i++)
            Check(snapshot.colliders[i] && snapshot.colliders[i].enabled == snapshot.colliderEnabled[i], phase + ": retained frame collider flag unchanged " + i);
        for (int i = 0; i < snapshot.panelColliders.Length; i++)
            Check(snapshot.panelColliders[i] && snapshot.panelColliders[i].enabled == snapshot.panelColliderEnabled[i], phase + ": panel collider flag restored " + i);
        Check(snapshot.materials.All(m => !m) && snapshot.meshes.All(m => !m), phase + ": owned materials and meshes destroyed after frame boundary");
        Check(CountRoots("PortalFinale_RuntimeVisuals") == 0 && CountRoots("PortalFinale_Feedback (runtime)") == 0, phase + ": no orphan visual/audio/light root");
        Check(finale.AssetPresenter == null && !snapshot.assetRoot, phase + ": original-family continuation disposed without orphan root");
        Check(snapshot.originalAsset && !snapshot.originalAsset.activeSelf && !finale.LegacyPortalVisible,
            phase + ": authored original source returns to the inactive pre-activation baseline");
        Check(snapshot.originalAsset && Vector3.Distance(snapshot.originalAsset.transform.localPosition, snapshot.sourcePosition) < .00001f
            && Quaternion.Angle(snapshot.originalAsset.transform.localRotation, snapshot.sourceRotation) < .001f
            && Vector3.Distance(snapshot.originalAsset.transform.localScale, snapshot.sourceScale) < .00001f,
            phase + ": authored source local pose and scale are preserved");
        foreach (var saved in snapshot.originalAssetRenderers)
        {
            Check(saved.renderer && saved.renderer.sharedMaterials.SequenceEqual(saved.originalMaterials),
                phase + ": authored source material identities preserved for " + (saved.renderer ? saved.renderer.name : "MISSING"));
            Check(saved.renderer && saved.renderer.enabled == saved.originalEnabled,
                phase + ": authored source renderer enabled flag preserved for " + (saved.renderer ? saved.renderer.name : "MISSING"));
            if (saved.renderer) CheckBlock(saved, phase);
        }
    }
    void CheckRetained(string phase)
    {
        retainedFrame.Validate(phase, (key, ok, detail) => Check(ok, key + ": " + detail));
        Check(!finale.FrameCollidersDisabled && finale.FrameRendererCount == retainedFrame.RendererCount
            && finale.FrameVisibleCount == retainedFrame.VisibleCount, phase + ": retained frame counts and never-disabled collider state match baseline");
    }
    void CheckCameraTexturesOn(string phase)
    {
        var eye = C3FinaleReviewCapture.Read(finale, "eye") as Camera;
        var data = eye ? eye.GetComponent<UniversalAdditionalCameraData>() : null;
        if (!(C3FinaleReviewCapture.Read(finale, "originalColorOption") is CameraOverrideOption originalColor))
            throw new InvalidOperationException("Original camera color-option snapshot is unavailable");
        bool steadyLoop = finale.AssetPresenter != null && finale.AssetPresenter.IsVisible && !finale.AssetPresenter.OriginalVisible;
        var expectedColor = steadyLoop ? originalColor : CameraOverrideOption.On;
        Check(eye && eye == reality.origin.Camera && data && finale.CameraTextureRestorePending
            && data.requiresColorOption == expectedColor && data.requiresDepthOption == CameraOverrideOption.On,
            phase + ": original XR camera color=" + expectedColor + " and depth=On; Full reveal owns color copy, stable Loop restores its original color option");
    }
    void CheckBlock(RendererSnapshot saved, string phase)
    {
        var now = new MaterialPropertyBlock(); saved.renderer.GetPropertyBlock(now);
        bool same = saved.block != null && now.isEmpty == saved.block.isEmpty;
        if (saved.block != null)
        {
            // Presence matters: a stale zero-valued override must not compare equal to a missing property.
            // Includes every property owned by the finale presentation, plus pre-existing crack controls.
            foreach (string p in new[] { "_Reveal", "_Dissolve", "_Opening", "_Convergence", "_Clock", "_EdgeIntensity", "_FinalePull", "_FinaleClock", "_FinalePhase" })
                same &= now.HasProperty(p) == saved.block.HasProperty(p) && Mathf.Abs(now.GetFloat(p) - saved.block.GetFloat(p)) < .00001f;
            foreach (string p in new[] { "_Color", "_Tint", "_BaseColor", "_OriginWorld", "_PortalCenter", "_FinaleCenter", "_FinaleRight", "_FinaleUp" })
                same &= now.HasProperty(p) == saved.block.HasProperty(p) && Vector4.Distance(now.GetVector(p), saved.block.GetVector(p)) < .00001f;
        }
        Check(same, phase + ": MPB emptiness and all finale-owned property presence/values restored for " + saved.renderer.name);
    }
    void LogCrackBlocks(OwnedSnapshot snapshot, string phase)
    {
        foreach (var saved in snapshot.cracks)
        {
            if (!saved.renderer) continue;
            var actual = new MaterialPropertyBlock(); saved.renderer.GetPropertyBlock(actual);
            notes.AppendLine("MPB DIAGNOSTIC " + phase + " renderer=" + saved.renderer.name
                + " savedEnabled=" + saved.originalEnabled + " currentEnabled=" + saved.renderer.enabled);
            notes.AppendLine("  SAVED " + DescribeBlock(saved.block));
            notes.AppendLine("  ACTUAL " + DescribeBlock(actual));
            if (saved.renderer is SpriteRenderer sprite)
                notes.AppendLine("  SpriteRenderer.color=" + sprite.color.ToString("F7") + " spriteTexture=" + (sprite.sprite && sprite.sprite.texture ? sprite.sprite.texture.name : "NONE"));
            var material = saved.renderer.sharedMaterial;
            if (material && material.HasProperty("_Color")) notes.AppendLine("  live material _Color=" + material.GetColor("_Color").ToString("F7"));
        }
    }
    static string DescribeBlock(MaterialPropertyBlock block)
    {
        if (block == null) return "NULL";
        var result = new StringBuilder("empty=" + block.isEmpty);
        foreach (string name in new[] { "_Color", "_Tint", "_BaseColor", "_RendererColor", "unity_SpriteColor", "unity_SpriteProps", "_Flip", "_OriginWorld", "_PortalCenter", "_FinaleCenter", "_FinaleRight", "_FinaleUp" })
        {
            int id = Shader.PropertyToID(name);
            result.Append(" | " + name + " has=" + block.HasProperty(id) + " vector=" + block.GetVector(id).ToString("F7"));
        }
        foreach (string name in new[] { "_Reveal", "_Dissolve", "_Opening", "_Convergence", "_Clock", "_EdgeIntensity", "_EnableExternalAlpha", "_FinalePull", "_FinaleClock", "_FinalePhase" })
        {
            int id = Shader.PropertyToID(name);
            result.Append(" | " + name + " has=" + block.HasProperty(id) + " float=" + block.GetFloat(id).ToString("F7"));
        }
        foreach (string name in new[] { "_MainTex", "_AlphaTex" })
        {
            int id = Shader.PropertyToID(name); var texture = block.GetTexture(id);
            result.Append(" | " + name + " has=" + block.HasProperty(id) + " texture=" + (texture ? texture.name + " #" + texture.GetInstanceID() : "NULL"));
        }
        return result.ToString();
    }
    int CountRoots(string name) => portal.GetComponentsInChildren<Transform>(true).Count(t => t && t.name == name);
    IEnumerator TwoFrames() { yield return null; yield return null; }
    IEnumerator Until(Func<bool> predicate, float seconds, string description)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (!predicate() && Time.realtimeSinceStartup < until) yield return null;
        Check(predicate(), description);
    }
    void Check(bool ok, string description) { if (ok) pass++; else fail++; notes.AppendLine((ok ? "PASS " : "FAIL ") + description); }
    void OnLog(string message, string stack, LogType type)
    {
        if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
        errors++; notes.AppendLine("CONSOLE " + type + ": " + message + "\n" + stack);
    }
    void Restore()
    {
        if (reality) { reality.EditorPrimary(false); reality.EditorReleasePrimary(); }
        if (portal) portal.enabled = portalEnabled;
        if (finale) { finale.EditorTrigger(false); finale.enabled = finaleEnabled; }
        if (poseSaved && origin)
        {
            origin.SetPositionAndRotation(originalPosition, originalRotation); poseSaved = false;
            Check(Vector3.Distance(origin.position, originalPosition) < .00001f && Quaternion.Angle(origin.rotation, originalRotation) < .001f,
                "pre-review XR Origin pose restored, HMD local pose untouched");
        }
    }
    void OnDestroy()
    {
        Application.logMessageReceived -= OnLog;
        if (!done) { Restore(); Save(); }
    }
    void Save()
    {
        if (string.IsNullOrEmpty(reportPath)) return;
        File.WriteAllText(reportPath, "PORTAL FINALE ROBUSTNESS — SYNTHETIC EDITOR ONLY\n" + Summary + "\n" + notes);
    }
    string Summary => "pass=" + pass + " fail=" + fail + " consoleErrors=" + errors + " done=" + done + " success=" + success
        + " elapsed=" + ((done ? finishedAt : Time.realtimeSinceStartup) - started).ToString("F2") + "s";
    public string Report() { Save(); return Summary + "\n" + reportPath; }
}
#endif
