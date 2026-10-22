#if UNITY_EDITOR
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class SpatialRiftBridgeCommands
{
    /// <summary>label|opening 0..1|clock 0..30; reversible synchronous art-only fixture.</summary>
    public static string C3FinaleFixture(string args)
    {
        if (EditorApplication.isCompiling || (EditorApplication.isPlayingOrWillChangePlaymode && !Application.isPlaying))
            return "REFUSED: wait for a stable Edit/Play state";
        var portal = Object.FindFirstObjectByType<PortalProgressController>(FindObjectsInactive.Include);
        if (!portal) return "REFUSED: no portal controller";
        if (Application.isPlaying && (Cycle3RedQADriver.Running || SecondCycleQADriver.Running)) return "REFUSED: another QA driver is running";
        if (Application.isPlaying && (!portal.Finale || portal.Finale.Current != PortalFinaleController.State.Ready))
            return "REFUSED: Play fixture requires Ready, never Running/Open";
        if (portal.IsActive || (portal.Finale && (portal.Finale.IsRunning || portal.Finale.IsOpen)))
            return "REFUSED: a real finale is active";
        if (portal.GetComponentsInChildren<Transform>(true).Any(t => t.name == "PortalFinale_RuntimeVisuals" || t.name == "PortalFinale_OriginalAsset_Runtime"))
            return "REFUSED: another visual instance exists";
        var fields = (args ?? "").Split('|');
        float opening, clock;
        if (fields.Length != 3 || !float.TryParse(fields[1], NumberStyles.Float, CultureInfo.InvariantCulture, out opening)
            || !float.TryParse(fields[2], NumberStyles.Float, CultureInfo.InvariantCulture, out clock)
            || float.IsNaN(opening) || float.IsInfinity(opening) || opening < 0 || opening > 1
            || float.IsNaN(clock) || float.IsInfinity(clock) || clock < 0 || clock > 30)
            return "Use label|opening (0..1)|clock (0..30), with decimal points.";
        var channels = C3LightningReviewCapture.Channels(portal);
        if (channels.Length != 3 || channels.Any(c => !c.Valid)) return "REFUSED: all three authored channel bindings are required";
        var legacy = C3FinaleReviewCapture.SerializedObjectReference(portal, "activePortal");
        if (!legacy || legacy.activeSelf) return "REFUSED: original authored portal must exist and be inactive before the fixture";
        bool sourceActiveBefore = legacy.activeSelf;
        var sourceTransforms = legacy.GetComponentsInChildren<Transform>(true);
        var sourcePositions = sourceTransforms.Select(t => t.localPosition).ToArray();
        var sourceRotations = sourceTransforms.Select(t => t.localRotation).ToArray();
        var sourceScales = sourceTransforms.Select(t => t.localScale).ToArray();
        var sourceActiveFlags = sourceTransforms.Select(t => t.gameObject.activeSelf).ToArray();
        var sourceSystems = legacy.GetComponentsInChildren<ParticleSystem>(true);
        var sourceParticles = sourceSystems.Select(p => p.particleCount).ToArray();
        var sourceSeeds = sourceSystems.Select(p => p.randomSeed).ToArray();
        var sourceAutoSeeds = sourceSystems.Select(p => p.useAutoRandomSeed).ToArray();
        var sourcePlaying = sourceSystems.Select(p => p.isPlaying).ToArray();
        var sourcePaused = sourceSystems.Select(p => p.isPaused).ToArray();
        var inactiveSurface = C3FinaleReviewCapture.SerializedObjectReference(portal, "inactivePortal");
        if (!inactiveSurface) return "REFUSED: actual inactivePortal panel binding is missing";
        var panelRenderers = inactiveSurface.GetComponentsInChildren<MeshRenderer>(true).Cast<Renderer>().ToArray();
        if (panelRenderers.Length == 0) return "REFUSED: inactive panel has no bound renderers";
        var retainedFrame = new C3RetainedFrameSnapshot(portal);
        var renderers = panelRenderers.Concat(retainedFrame.Renderers).Concat(channels.Select(c => (Renderer)c.renderer))
            .Concat(legacy.GetComponentsInChildren<Renderer>(true)).Distinct().ToArray();
        var materialsBefore = renderers.Select(r => r.sharedMaterials).ToArray();
        var enabledBefore = renderers.Select(r => r.enabled).ToArray();
        var blocksBefore = renderers.Select(r => { var block = new MaterialPropertyBlock(); r.GetPropertyBlock(block); return block; }).ToArray();
        int countBefore = portal.Count; bool activeBefore = portal.IsActive;
        Vector3 posBefore = portal.transform.position; Quaternion rotBefore = portal.transform.rotation;
        string label = C3FinaleReviewCapture.Unique("VISUAL_FIXTURE_" + fields[0]);
        var report = new StringBuilder("SYNCHRONOUS ART FIXTURE ONLY. Explicit authored particles and inactive-panel/crack presentation. Retained metal frame/socket shards must remain unchanged throughout. No progression, registration, input, collider or gameplay activation changes. Not a natural timeline or headset test.\n");
        void FrameCheck(string key, bool ok, string detail) => report.AppendLine((ok ? "PASS " : "FAIL ") + key + ": " + detail);
        PortalFinaleVisuals visuals = null;
        PortalFinaleAssetPresenter presenter = null;
        Material distortionClone = null;
        string result = "";
        try
        {
            const BindingFlags geometryFlags = BindingFlags.Static | BindingFlags.NonPublic;
            var center = (Vector3)typeof(PortalFinaleController).GetField("ApertureCenter", geometryFlags).GetValue(null);
            var size = (Vector2)typeof(PortalFinaleController).GetField("ApertureSize", geometryFlags).GetValue(null);
            visuals = new PortalFinaleVisuals(portal.transform, center, size,
                channels.Select(c => c.anchor).ToArray(), panelRenderers, channels.Select(c => c.renderer).ToArray());
            if (!visuals.Valid) return "REFUSED: visual resources are invalid";
            presenter = new PortalFinaleAssetPresenter(portal.transform, legacy);
            if (!presenter.Valid) return "REFUSED: original asset resources are invalid";
            distortionClone = C3FinaleReviewCapture.Read(presenter, "DistortionMaterial") as Material;
            float dissolution = opening >= .9999f ? 1 : Mathf.SmoothStep(0, 1, Mathf.InverseLerp(2.5f, 5.6f, clock));
            float convergence = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, 2.4f, clock));
            visuals.Evaluate(convergence, opening, dissolution, clock);
            presenter.Evaluate(clock);
            retainedFrame.Validate("during fixture", FrameCheck);
            if (dissolution >= .9999f) FrameCheck("inactive panel hidden", panelRenderers.All(r => r && (!r.enabled || !r.gameObject.activeInHierarchy)),
                "Only actual inactivePortal panel renderers disappear; retained frame baseline is checked independently.");
            string detail = "VISUAL FIXTURE: explicitly evaluated convergence=" + convergence.ToString("F5", CultureInfo.InvariantCulture) + " opening=" + opening.ToString("F5", CultureInfo.InvariantCulture)
                + " panelDissolution=" + dissolution.ToString("F5", CultureInfo.InvariantCulture) + " clock=" + clock.ToString("F5", CultureInfo.InvariantCulture)
                + ". Portal progression remains unchanged. Temporary visuals are disposed in finally (owned Play-mode roots destroy at frame end); all original renderers and original particle baseline restored.\n"
                + C3FinaleReviewCapture.AssetEvidence(presenter, legacy);
            report.AppendLine((C3FinaleReviewCapture.OriginalFamilyMaterials(presenter, legacy) ? "PASS " : "FAIL ") + "original-family source and loop prefab/material references; scoped Distortion slot0 is the only approved runtime adapter");
            report.AppendLine((C3FinaleReviewCapture.DistortionAdapterValid(presenter, legacy) ? "PASS " : "FAIL ")
                + "exact one-material masked Distortion adapter ownership/install scope");
            if (clock >= 6.4f) report.AppendLine((presenter.IsVisible && presenter.IsStable && presenter.LiveParticleCount > 0 ? "PASS " : "FAIL ")
                + "fixture stable original-family particles present at requested clock " + clock);
            Vector3 target = portal.transform.TransformPoint(new Vector3(0, 1.6f, .15f));
            result = C3FinaleReviewCapture.Capture(portal, label + "_front", detail, target, false, true)
                + "\n" + C3FinaleReviewCapture.Capture(portal, label + "_angle", detail, target, true, true);
            report.AppendLine(detail);
        }
        finally
        {
            presenter?.Dispose();
            if (presenter != null)
            {
                report.AppendLine((presenter.OwnedMaterialCount == 0 ? "PASS " : "FAIL ") + "Distortion adapter ownership released on disposal");
                if (!Application.isPlaying) report.AppendLine((!distortionClone ? "PASS " : "FAIL ") + "owned masked Distortion native material destroyed synchronously in Edit fixture");
                else report.AppendLine("NOT ASSESSED in synchronous Play fixture: native clone destruction is deferred to the frame boundary; dedicated runtime robustness verifies destruction after two frames.");
            }
            if (visuals != null)
            {
                if (visuals.Root) visuals.Root.gameObject.SetActive(false);
                visuals.Dispose();
            }
            retainedFrame.Validate("after fixture disposal", FrameCheck);
            for (int i = 0; i < renderers.Length; i++)
            {
                var renderer = renderers[i]; if (!renderer) continue;
                var actual = new MaterialPropertyBlock(); renderer.GetPropertyBlock(actual);
                bool materialOk = renderer.sharedMaterials.SequenceEqual(materialsBefore[i]);
                bool enabledOk = renderer.enabled == enabledBefore[i];
                bool blockEmptyOk = actual.isEmpty == blocksBefore[i].isEmpty;
                bool blockOwnedOk = C3FinaleMpbDiagnostics.OwnedPropertiesEqual(blocksBefore[i], actual);
                report.AppendLine((materialOk && enabledOk && blockEmptyOk && blockOwnedOk ? "PASS " : "FAIL ")
                    + renderer.name + " restored materialIdentity=" + materialOk + " enabled=" + enabledOk + " MPBEmpty=" + blockEmptyOk
                    + " finaleOwnedMPBPresenceAndValues=" + blockOwnedOk);
                if (renderer is SpriteRenderer)
                {
                    report.AppendLine("  BEFORE " + C3FinaleMpbDiagnostics.Describe(blocksBefore[i]));
                    report.AppendLine("  AFTER  " + C3FinaleMpbDiagnostics.Describe(actual));
                }
            }
            report.AppendLine((legacy.activeSelf == sourceActiveBefore ? "PASS " : "FAIL ") + "original authored source activeSelf restored");
            for (int i = 0; i < sourceTransforms.Length; i++)
            {
                var t = sourceTransforms[i];
                bool exact = t && Vector3.Distance(t.localPosition, sourcePositions[i]) < .00001f
                    && Quaternion.Angle(t.localRotation, sourceRotations[i]) < .001f && Vector3.Distance(t.localScale, sourceScales[i]) < .00001f
                    && t.gameObject.activeSelf == sourceActiveFlags[i];
                report.AppendLine((exact ? "PASS " : "FAIL ") + "original source hierarchy transform/active flag preserved " + (t ? t.name : "MISSING"));
            }
            for (int i = 0; i < sourceSystems.Length; i++)
            {
                var p = sourceSystems[i];
                bool exact = p && p.particleCount == sourceParticles[i] && p.randomSeed == sourceSeeds[i] && p.useAutoRandomSeed == sourceAutoSeeds[i]
                    && p.isPlaying == sourcePlaying[i] && p.isPaused == sourcePaused[i];
                report.AppendLine((exact ? "PASS " : "FAIL ") + "original particle count/seed/playback flags restored " + (p ? p.name : "MISSING"));
            }
            report.AppendLine((portal.Count == countBefore && portal.IsActive == activeBefore && Vector3.Distance(portal.transform.position, posBefore) < .00001f
                && Quaternion.Angle(portal.transform.rotation, rotBefore) < .001f ? "PASS " : "FAIL ") + "portal progression, active flag and root pose unchanged");
            File.WriteAllText(C3FinaleReviewCapture.FilePath("QA", label + "_restoration", ".txt"), report.ToString());
        }
        return result + "\n" + C3FinaleReviewCapture.FilePath("QA", label + "_restoration", ".txt");
    }

    public static string C3FinaleMpbInspect(string args)
    {
        var portal = Object.FindFirstObjectByType<PortalProgressController>(FindObjectsInactive.Include);
        if (!portal) return "REFUSED: no portal controller";
        var report = new StringBuilder("READ-ONLY SPRITE MPB DIAGNOSTICS\n" + C3FinaleReviewCapture.State(portal) + "\n");
        foreach (var channel in C3LightningReviewCapture.Channels(portal))
        {
            if (!channel.Valid) continue;
            var block = new MaterialPropertyBlock(); channel.renderer.GetPropertyBlock(block);
            report.AppendLine(channel.name + " enabled=" + channel.renderer.enabled + " color=" + channel.renderer.color.ToString("F7"));
            report.AppendLine(C3FinaleMpbDiagnostics.Describe(block));
        }
        string file = C3FinaleReviewCapture.FilePath("QA", C3FinaleReviewCapture.Unique("mpb_" + args), ".txt");
        File.WriteAllText(file, report.ToString()); return file;
    }
}

static class C3FinaleMpbDiagnostics
{
    internal static bool ShaderAndOwnedPropertiesEqual(MaterialPropertyBlock saved, MaterialPropertyBlock actual, Material[] materials,
        string verifiedAnimatedProperty = null)
    {
        if (!OwnedPropertiesEqual(saved, actual)) return false;
        if (saved.isEmpty && actual.isEmpty) return true;
        foreach (var shader in materials.Where(m => m && m.shader).Select(m => m.shader).Distinct())
            for (int i = 0; i < shader.GetPropertyCount(); i++)
            {
                string property = shader.GetPropertyName(i);
                if (saved.HasProperty(property) != actual.HasProperty(property)) return false;
                if (!saved.HasProperty(property)) continue;
                // Callers may exempt one value only after independently validating its
                // animation and owner. Presence, all other properties and per-slot blocks stay strict.
                if (property == verifiedAnimatedProperty) continue;
                switch (shader.GetPropertyType(i))
                {
                    case UnityEngine.Rendering.ShaderPropertyType.Color:
                    case UnityEngine.Rendering.ShaderPropertyType.Vector:
                        if (Vector4.Distance(saved.GetVector(property), actual.GetVector(property)) >= .00001f) return false;
                        break;
                    case UnityEngine.Rendering.ShaderPropertyType.Texture:
                        if (saved.GetTexture(property) != actual.GetTexture(property)) return false;
                        break;
                    case UnityEngine.Rendering.ShaderPropertyType.Int:
                        if (saved.GetInteger(property) != actual.GetInteger(property)) return false;
                        break;
                    default:
                        if (Mathf.Abs(saved.GetFloat(property) - actual.GetFloat(property)) >= .00001f) return false;
                        break;
                }
            }
        return true;
    }
    internal static bool OwnedPropertiesEqual(MaterialPropertyBlock saved, MaterialPropertyBlock actual)
    {
        if (saved == null || actual == null || saved.isEmpty != actual.isEmpty) return false;
        foreach (string name in new[] { "_Reveal", "_Dissolve", "_Opening", "_Convergence", "_Clock", "_EdgeIntensity", "_FinalePull", "_FinaleClock", "_FinalePhase" })
            if (saved.HasProperty(name) != actual.HasProperty(name) || Mathf.Abs(saved.GetFloat(name) - actual.GetFloat(name)) >= .00001f) return false;
        foreach (string name in new[] { "_Color", "_Tint", "_BaseColor", "_OriginWorld", "_PortalCenter", "_FinaleCenter", "_FinaleRight", "_FinaleUp" })
            if (saved.HasProperty(name) != actual.HasProperty(name) || Vector4.Distance(saved.GetVector(name), actual.GetVector(name)) >= .00001f) return false;
        return true;
    }
    internal static string Describe(MaterialPropertyBlock block)
    {
        if (block == null) return "NULL";
        var result = new StringBuilder("empty=" + block.isEmpty);
        foreach (string name in new[] { "_Color", "_Tint", "_BaseColor", "_RendererColor", "unity_SpriteColor", "unity_SpriteProps", "_Flip", "_OriginWorld", "_PortalCenter", "_FinaleCenter", "_FinaleRight", "_FinaleUp" })
            result.Append(" | " + name + " has=" + block.HasProperty(name) + " vector=" + block.GetVector(name).ToString("F7"));
        foreach (string name in new[] { "_Reveal", "_Dissolve", "_Opening", "_Convergence", "_Clock", "_EdgeIntensity", "_EnableExternalAlpha", "_FinalePull", "_FinaleClock", "_FinalePhase" })
            result.Append(" | " + name + " has=" + block.HasProperty(name) + " float=" + block.GetFloat(name).ToString("F7"));
        foreach (string name in new[] { "_MainTex", "_AlphaTex" })
        {
            var texture = block.GetTexture(name);
            result.Append(" | " + name + " has=" + block.HasProperty(name) + " texture=" + (texture ? texture.name + " #" + texture.GetInstanceID() : "NULL"));
        }
        return result.ToString();
    }
}
#endif
