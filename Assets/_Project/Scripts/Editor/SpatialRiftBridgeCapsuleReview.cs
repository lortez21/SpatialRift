#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class SpatialRiftBridgeCommands
{
    static C3CapsuleReviewObserver CapsuleObserver() => Resources.FindObjectsOfTypeAll<C3CapsuleReviewObserver>()
        .FirstOrDefault(o => o && o.gameObject.scene.IsValid() && o.gameObject.scene.isLoaded);

    /// <summary>Read-only inspection, in either Edit or Play Mode. Optional report filename label.</summary>
    public static string C3CapsuleInspect(string args)
    {
        var p = Object.FindFirstObjectByType<CapsuleLabPresenter>(FindObjectsInactive.Include);
        if (!p || !p.installation) return "REFUSED: capsule installation is not bound";
        string file = System.IO.Path.Combine(C3CapsuleReviewCapture.Root, "QA",
            C3CapsuleReviewCapture.Unique("inspect_" + args) + ".txt");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file));
        File.WriteAllText(file, C3CapsuleReviewCapture.Inspect(p));
        return "Saved read-only installation inspection: " + file + "\n" + C3CapsuleReviewCapture.State(p);
    }

    /// <summary>label|full, front, quarter, operator, detail, or all. Does not change any presentation/state.</summary>
    public static string C3CapsuleShot(string args)
    {
        var p = Object.FindFirstObjectByType<CapsuleLabPresenter>(FindObjectsInactive.Include);
        if (!p || !p.installation) return "REFUSED: capsule installation is not bound";
        if (!C3CapsuleReviewCapture.LabVisible(p)) return "REFUSED: laboratory is hidden; visibility is never forced";
        var fields = (args ?? "").Split('|');
        string label = C3CapsuleReviewCapture.Unique(fields[0]);
        string angle = fields.Length > 1 ? fields[1].Trim().ToLowerInvariant() : "quarter";
        if (!new[] { "full", "front", "quarter", "operator", "detail", "all" }.Contains(angle))
            return "Use label|full, label|front, label|quarter, label|operator, label|detail, or label|all";
        return C3CapsuleReviewCapture.Capture(p, label, angle == "all"
            ? new[] { "full", "front", "quarter", "operator", "detail" } : new[] { angle });
    }

    /// <summary>Passive observer only. Start before a fresh non-fast C3QA; does not start a QA run.</summary>
    public static string C3CapsuleWatch(string args)
    {
        if (!Application.isPlaying) return "REFUSED: Play Mode required";
        var existing = CapsuleObserver();
        if (existing) return "Already watching. " + existing.Summary;
        var go = new GameObject("EditorOnly_CapsuleReviewObserver") { hideFlags = HideFlags.DontSave, tag = "EditorOnly" };
        var observer = go.AddComponent<C3CapsuleReviewObserver>();
        observer.Begin(args);
        return "Passive capsule observer started. No fixture state, lighting or visibility overrides. " + observer.Summary;
    }

    public static string C3CapsuleReport(string args)
    {
        var observer = CapsuleObserver();
        return observer ? observer.SaveReport() : "No passive capsule observer; start C3CapsuleWatch before a fresh non-fast C3QA.";
    }
}

/// <summary>Temporary perspective camera renders using current scene objects, existing lights, and colour space.</summary>
static class C3CapsuleReviewCapture
{
    internal static string Root => System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath,
        "..", "AuditBackups", "20261011-Cycle3-CapsuleReview"));
    internal static string Unique(string prefix) => Safe(string.IsNullOrWhiteSpace(prefix) ? "capsule" : prefix)
        + "_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture)
        + "_" + Guid.NewGuid().ToString("N").Substring(0, 8);
    internal static string Safe(string value) => new string((value ?? "").Select(c =>
        System.IO.Path.GetInvalidFileNameChars().Contains(c) || char.IsWhiteSpace(c) ? '_' : c).ToArray());
    internal static string Hierarchy(Transform t) => !t ? "MISSING" : (t.parent ? Hierarchy(t.parent) + "/" : "") + t.name;
    internal static string V(Vector3 v) => v.ToString("F4");
    internal static bool LabVisible(CapsuleLabPresenter p) => p && p.installation && p.installation.gameObject.activeInHierarchy
        && (!Application.isPlaying || !p.reality || p.reality.Layer == RealityShiftController.RealityLayer.Laboratory);
    internal static float Travel(Vector3 current, Vector3 closed, Vector3 open)
    { var axis = open - closed; return axis.sqrMagnitude > .0000001f ? Vector3.Dot(current - closed, axis) / axis.sqrMagnitude : float.NaN; }

    internal static string State(CapsuleLabPresenter p)
    {
        var v = p.view;
        var d = p.GetComponent<RedCycleDirector>();
        return "UTC=" + DateTime.UtcNow.ToString("o") + " time=" + Time.time.ToString("F3")
            + " frame=" + Time.frameCount + " play=" + Application.isPlaying
            + " state=" + (p.capsule ? p.capsule.CurrentState.ToString() : "MISSING")
            + " checkpoint=" + (p.capsule ? p.capsule.CheckpointState.ToString() : "MISSING")
            + " available=" + (p.capsule && p.capsule.SectorAvailable)
            + " layer=" + (p.reality ? p.reality.Layer.ToString() : "missing")
            + " release=" + p.Phase + " running=" + p.ReleaseRunning + " runs=" + p.ReleaseRuns
            + " smokeAlive=" + p.EditorSmokeAlive + " smokePeak=" + p.SmokeParticlePeak
            + " carriage=" + (v && v.carriage ? V(v.carriage.localPosition) : "missing")
            + " shellFraction=" + (v && v.carriage ? Travel(v.carriage.localPosition, v.closedCarriagePosition, v.openCarriagePosition).ToString("F4") : "missing")
            + " shard=" + (d && d.redShard ? d.redShard.State.ToString() : "missing");
    }

    internal static string Inspect(CapsuleLabPresenter p)
    {
        var b = new StringBuilder("CAPSULE READ-ONLY INSPECTION\n");
        b.AppendLine(State(p));
        b.AppendLine("ColourSpace=" + QualitySettings.activeColorSpace + " installation=" + Hierarchy(p.installation));
        b.AppendLine("Local basis: front=-X, up=+Y, shell travel=+Z (left from observation window).");
        var v = p.view;
        if (v)
        {
            b.AppendLine("VIEW=" + Hierarchy(v.transform) + " presented=" + v.PresentedState + " motionLocked=" + v.MotionLocked);
            b.AppendLine("carriage=" + Hierarchy(v.carriage) + " closed=" + V(v.closedCarriagePosition) + " open=" + V(v.openCarriagePosition));
            for (int i = 0; i < v.lockBolts.Length; i++)
                b.AppendLine("BOLT " + i + " " + Hierarchy(v.lockBolts[i]) + " local=" + (v.lockBolts[i] ? V(v.lockBolts[i].localPosition) : "missing")
                    + " engaged=" + (i < v.engagedBoltPositions.Length ? V(v.engagedBoltPositions[i]) : "missing")
                    + " retracted=" + (i < v.retractedBoltPositions.Length ? V(v.retractedBoltPositions[i]) : "missing"));
            foreach (var part in v.damagedHiddenParts) b.AppendLine("DAMAGED_HIDDEN " + (part ? Hierarchy(part.transform) : "missing"));
            b.AppendLine("shardMarker=" + (v.shardMarker ? Hierarchy(v.shardMarker.transform) : "missing"));
        }
        b.AppendLine("releaseButton=" + Hierarchy(p.releaseButton) + " hit=" + (p.releaseHit ? Hierarchy(p.releaseHit.transform) : "missing"));
        for (int i = 0; i < p.smokeVents.Length; i++)
            b.AppendLine("VENT " + i + " " + Hierarchy(p.smokeVents[i]) + (p.smokeVents[i]
                ? " world=" + V(p.smokeVents[i].position) + " jet=" + V(p.smokeVents[i].up) : ""));
        foreach (var t in p.installation.GetComponentsInChildren<Transform>(true))
        {
            b.AppendLine("NODE " + Hierarchy(t) + " activeSelf=" + t.gameObject.activeSelf + " activeHierarchy=" + t.gameObject.activeInHierarchy
                + " localPos=" + V(t.localPosition) + " localEuler=" + V(t.localEulerAngles) + " localScale=" + V(t.localScale)
                + " world=" + V(t.position) + " lossyScale=" + V(t.lossyScale));
            foreach (var r in t.GetComponents<Renderer>())
            {
                b.AppendLine(" RENDER " + r.GetType().Name + " enabled=" + r.enabled + " boundsCenter=" + V(r.bounds.center)
                    + " boundsSize=" + V(r.bounds.size) + " sorting=" + r.sortingOrder);
                foreach (var m in r.sharedMaterials)
                    b.AppendLine("  MATERIAL " + (m ? m.name + " shader=" + (m.shader ? m.shader.name : "MISSING")
                        + " queue=" + m.renderQueue + " source=" + AssetDatabase.GetAssetPath(m) : "MISSING"));
                var mf = r.GetComponent<MeshFilter>();
                if (mf && mf.sharedMesh) b.AppendLine("  MESH " + mf.sharedMesh.name + " vertices=" + mf.sharedMesh.vertexCount
                    + " boundsSize=" + V(mf.sharedMesh.bounds.size));
            }
            foreach (var c in t.GetComponents<Collider>())
                b.AppendLine(" COLLIDER " + c.GetType().Name + " enabled=" + c.enabled + " trigger=" + c.isTrigger
                    + " boundsCenter=" + V(c.bounds.center) + " boundsSize=" + V(c.bounds.size));
            foreach (var ps in t.GetComponents<ParticleSystem>())
                b.AppendLine(" PARTICLES count=" + ps.particleCount + " cap=" + ps.main.maxParticles + " simulation=" + ps.main.simulationSpace
                    + " emissionEnabled=" + ps.emission.enabled + " alive=" + ps.IsAlive());
        }
        b.AppendLine("SHARD GEOMETRY (mesh bounds transformed without rotation; excludes particle/trail envelopes):");
        foreach (var shard in Object.FindObjectsByType<PhaseShardSequence>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            ShardGeometry(b, shard.transform, shard.Id + " state=" + shard.State);
        foreach (var shard in Object.FindObjectsByType<BlueShardGrabSequence>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            ShardGeometry(b, shard.transform, "Blue");
        return b.ToString();
    }

    static void ShardGeometry(StringBuilder b, Transform root, string label)
    {
        b.AppendLine("SHARD " + label + " " + Hierarchy(root));
        foreach (var f in root.GetComponentsInChildren<MeshFilter>(true))
            if (f.sharedMesh)
                b.AppendLine(" " + Hierarchy(f.transform) + " mesh=" + f.sharedMesh.name + " vertices=" + f.sharedMesh.vertexCount
                    + " meshSize=" + V(f.sharedMesh.bounds.size) + " lossyScale=" + V(f.transform.lossyScale)
                    + " physicalAxisLengths=" + V(Vector3.Scale(f.sharedMesh.bounds.size, f.transform.lossyScale)));
    }

    internal static string Capture(CapsuleLabPresenter p, string label, string[] angles)
    {
        if (!LabVisible(p)) return "SKIPPED: laboratory hidden";
        string state = State(p);
        var b = new StringBuilder();
        foreach (string angle in angles) b.AppendLine(Shot(p, label + "_" + angle, angle));
        string metadata = System.IO.Path.Combine(Root, "Outputs", label + ".txt");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(metadata));
        File.WriteAllText(metadata, state + "\nActual current state; no scene lighting/material/visibility changes.\n"
            + "Separate perspective cameras, not headset validation. Colour readback uses project-default sRGB render target, no extra gamma transform.\n" + b);
        return b.ToString().TrimEnd();
    }

    static string Shot(CapsuleLabPresenter p, string label, string angle)
    {
        const int width = 1920, height = 1080;
        var installation = p.installation;
        Vector3 targetLocal = new Vector3(0, 1.40f, .28f), cameraLocal;
        float fov;
        switch (angle)
        {
            // Account for the near frame plane at local X=-0.59, not only the central capsule.
            case "full": cameraLocal = new Vector3(-2.05f, 1.40f, .35f); targetLocal = new Vector3(0, 1.35f, .35f); fov = 90; break;
            case "front": cameraLocal = new Vector3(-1.68f, 1.62f, .28f); fov = 76; break;
            case "operator": cameraLocal = new Vector3(-3.95f, 1.62f, -.19f); fov = 49; break;
            case "detail": cameraLocal = new Vector3(-1.20f, 1.37f, -.95f); targetLocal = new Vector3(0, 1.33f, -.25f); fov = 59; break;
            default: cameraLocal = new Vector3(-1.40f, 1.74f, -1.52f); fov = 68; break;
        }
        Vector3 target = installation.TransformPoint(targetLocal), position = installation.TransformPoint(cameraLocal);
        var go = new GameObject("EditorOnly_CapsuleReviewCamera") { hideFlags = HideFlags.HideAndDontSave, tag = "EditorOnly" };
        var camera = go.AddComponent<Camera>();
        camera.enabled = false; camera.fieldOfView = fov; camera.aspect = width / (float)height;
        camera.nearClipPlane = .015f; camera.farClipPlane = 80; camera.allowMSAA = true;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.02f, .025f, .03f);
        camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, installation.up));
        var previous = RenderTexture.active;
        var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
        Texture2D texture = null;
        try
        {
            camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
            texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0); texture.Apply();
            string file = System.IO.Path.Combine(Root, "Outputs", Safe(label) + ".png");
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)); File.WriteAllBytes(file, texture.EncodeToPNG());
            return file;
        }
        finally
        {
            camera.targetTexture = null; RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt);
            if (texture) Object.DestroyImmediate(texture);
            Object.DestroyImmediate(go);
        }
    }
}

/// <summary>Passive telemetry and finite natural-state capture. Never calls gameplay or fixture APIs.</summary>
[DefaultExecutionOrder(1000)]
sealed class C3CapsuleReviewObserver : MonoBehaviour
{
    readonly StringBuilder notes = new StringBuilder();
    readonly HashSet<string> checks = new HashSet<string>(), captures = new HashSet<string>(), coverage = new HashSet<string>();
    readonly HashSet<int> checkedMaterials = new HashSet<int>();
    readonly Dictionary<ParticleSystemRenderer, bool> vaporEnabledBeforeShift = new Dictionary<ParticleSystemRenderer, bool>();
    RealityShiftController.RealityLayer previousLayer = RealityShiftController.RealityLayer.Laboratory;
    string label, previousPhase = "", previousState = "";
    int pass, fail, burstFrames, maxSmoke, observations;
    float nextBurst, nextCheck, phaseSince, layerSince;
    bool vaporShiftObserved;
    CapsuleLabPresenter presenter;
    ParticleSystem[] particleSystems = new ParticleSystem[0];
    public string Summary => "pass=" + pass + " fail=" + fail + " captures=" + captures.Count + " burst=" + burstFrames
        + " smokePeakObserved=" + maxSmoke + " observations=" + observations + " run=" + label;

    public void Begin(string requestedLabel)
    {
        label = C3CapsuleReviewCapture.Unique(string.IsNullOrWhiteSpace(requestedLabel) ? "capsule_review" : requestedLabel);
        notes.AppendLine("PASSIVE REVIEW; no gameplay grants, pose writes, visibility overrides, lights or scene saves.");
        notes.AppendLine("Burst frames are synchronous still renders at first available frame >=0.12 s spacing; they can slow Editor playback and are not a frame-time benchmark.");
        SaveReport();
    }

    void LateUpdate()
    {
        if (string.IsNullOrEmpty(label)) return;
        if (!presenter) presenter = Object.FindFirstObjectByType<CapsuleLabPresenter>(FindObjectsInactive.Include);
        var p = presenter;
        if (!p || !p.installation || !p.view || !p.capsule) return;
        observations++;
        string state = p.capsule.CurrentState + "/" + p.capsule.SectorAvailable;
        string phase = p.Phase;
        if (state != previousState || phase != previousPhase)
        {
            notes.AppendLine(C3CapsuleReviewCapture.State(p));
            if (phase != previousPhase) phaseSince = Time.unscaledTime;
            previousState = state; previousPhase = phase;
        }
        maxSmoke = Mathf.Max(maxSmoke, p.EditorSmokeAlive);
        if (Time.unscaledTime >= nextCheck)
        {
            nextCheck = Time.unscaledTime + .12f;
            Validate(p);
        }
        if (!C3CapsuleReviewCapture.LabVisible(p) || !p.capsule.SectorAvailable) return;
        string key = p.capsule.CurrentState.ToString();
        if (!p.ReleaseRunning)
        {
            Capture(p, "state_" + key, new[] { "full", "front", "quarter", "operator" });
            coverage.Add(key);
        }
        else
        {
            coverage.Add("release " + phase);
            // Let each phase actually advance before its close-detail still.
            if (Time.unscaledTime - phaseSince >= .12f)
                Capture(p, "phase_" + phase, phase == "vent" ? new[] { "detail", "full" } : new[] { "quarter" });
            if ((phase == "vent" || phase == "slide") && Time.unscaledTime >= nextBurst && burstFrames < 34)
            {
                nextBurst = Time.unscaledTime + .12f;
                Capture(p, "burst_" + (++burstFrames).ToString("000") + "_" + phase, new[] { "quarter" });
                notes.AppendLine("BURST " + burstFrames + " " + C3CapsuleReviewCapture.State(p));
            }
        }
    }

    void Validate(CapsuleLabPresenter p)
    {
        var v = p.view;
        Check("view bindings", v.carriage && v.lockBolts.Length > 0 && v.lockBolts.Length == v.engagedBoltPositions.Length
            && v.lockBolts.Length == v.retractedBoltPositions.Length && v.lockBolts.All(t => t), "Carriage and all lock endpoints bound.");
        var lab = p.reality && p.reality.dissolve ? p.reality.dissolve.labRoot : null;
        Check("installation ancestry", lab && p.installation.IsChildOf(lab), "Installation belongs to dissolving LabRoot.");
        Check("travel envelope", Vector3.Distance(v.closedCarriagePosition, v.openCarriagePosition) > 1.0f
            && Vector3.Distance(v.closedCarriagePosition, v.openCarriagePosition) < 1.2f, "Shell endpoints retain approximately 1.10 m travel.");
        if (v.carriage)
        {
            float fraction = C3CapsuleReviewCapture.Travel(v.carriage.localPosition, v.closedCarriagePosition, v.openCarriagePosition);
            Check("carriage finite envelope", !float.IsNaN(fraction) && !float.IsInfinity(fraction) && fraction >= -.02f && fraction <= 1.02f,
                "Actual shell travel remains inside its allowed envelope.");
            if (!p.ReleaseRunning && p.capsule.CurrentState == CapsuleState.Released)
                Check("settled open carriage", Vector3.Distance(v.carriage.localPosition, v.openCarriagePosition) < .001f, "Released carriage at bound open endpoint.");
        }
        Check("vent binding", p.smokeVents.Length > 0 && p.smokeVents.All(t => t && t.IsChildOf(p.installation)), "Every vent is bound under installation.");
        particleSystems = p.installation.GetComponentsInChildren<ParticleSystem>(true);
        foreach (var ps in particleSystems)
        {
            if (!ps.name.ToLowerInvariant().Contains("smoke") && !ps.name.ToLowerInvariant().Contains("vapor")) continue;
            coverage.Add("vapor system");
            var m = ps.main;
            Check("vapor cap " + ps.name, m.maxParticles > 0 && m.maxParticles <= 96 && ps.particleCount <= m.maxParticles,
                "Bounded vapor system " + ps.name + " cap=" + m.maxParticles + " alive=" + ps.particleCount + ".");
            Check("vapor world " + ps.name, m.simulationSpace == ParticleSystemSimulationSpace.World, "Vapor uses world-space simulation: " + ps.name);
            var r = ps.GetComponent<Renderer>();
            Check("vapor shader " + ps.name, r && r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.isSupported
                && !ShaderUtil.ShaderHasError(r.sharedMaterial.shader), "Vapor material supported with no shader errors: " + ps.name);
        }
        var runtimeArt = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(t => t.name.StartsWith("U_CapsuleArt"))
            .Where(t => !t.parent || !t.parent.name.StartsWith("U_CapsuleArt")).ToArray();
        foreach (var art in runtimeArt)
        {
            coverage.Add("runtime art");
            Check("art collider free " + art.name, art.GetComponentsInChildren<Collider>(true).Length == 0,
                "New capsule art is collider-free: " + C3CapsuleReviewCapture.Hierarchy(art));
            Check("art interaction free " + art.name,
                art.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>(true).Length == 0,
                "New capsule art has no independent interactables: " + art.name);
            Check("art lab ancestry " + art.name, lab && art.IsChildOf(lab), "New capsule art belongs to LabRoot: " + art.name);
        }
        var upperSeal = runtimeArt.FirstOrDefault(t => t.name == "U_CapsuleArt upper seal (state-bound)");
        Check("upper seal state binding", upperSeal && upperSeal.parent && upperSeal.parent.name == "Shell_Band_Upper"
            && v.damagedHiddenParts.Contains(upperSeal.parent.gameObject) && upperSeal.IsChildOf(v.carriage),
            "New upper seal inherits the original damaged-hidden upper-band state and moving carriage.");
        if (C3CapsuleReviewCapture.LabVisible(p))
        {
            bool damaged = p.capsule.CurrentState == CapsuleState.Damaged;
            Check("upper seal visibility " + p.capsule.CurrentState, upperSeal && upperSeal.gameObject.activeInHierarchy == !damaged,
                "Upper seal " + (damaged ? "hidden while damaged" : "visible after reconstruction") + ": " + p.capsule.CurrentState + ".");
            coverage.Add(damaged ? "damaged upper seal hidden" : "reconstructed upper seal visible");
            foreach (var r in runtimeArt.SelectMany(t => t.GetComponentsInChildren<Renderer>(true)).Concat(p.glassRenderers).Where(r => r).Distinct())
                ValidateMaterial(r);
            if (p.glassRenderers.Length > 0) coverage.Add("art and glass shaders");
        }
        ObserveVaporVisibility(p);
        if (p.capsule.CurrentState == CapsuleState.Released && !p.ReleaseRunning)
        {
            for (int i = 0; i < v.lockBolts.Length; i++)
                if (v.lockBolts[i] && i < v.retractedBoltPositions.Length)
                    Check("settled bolt " + i, Vector3.Distance(v.lockBolts[i].localPosition, v.retractedBoltPositions[i]) < .001f,
                        "Released bolt " + i + " at its retracted endpoint.");
        }
    }

    void ValidateMaterial(Renderer renderer)
    {
        var materials = renderer.sharedMaterials;
        Check("material binding " + renderer.GetInstanceID(), materials.Length > 0 && materials.All(m => m),
            "Art/glass renderer has all materials bound: " + C3CapsuleReviewCapture.Hierarchy(renderer.transform));
        foreach (var material in materials)
        {
            if (!material || !checkedMaterials.Add(material.GetInstanceID())) continue;
            var shader = material.shader;
            Check("art glass shader " + material.GetInstanceID(), shader && shader.name != "Hidden/InternalErrorShader"
                && shader.isSupported && !ShaderUtil.ShaderHasError(shader)
                && !ShaderUtil.GetShaderMessages(shader).Any(m => m.severity.ToString() == "Error"),
                "Art/glass shader supported and error-free: " + material.name + " / " + (shader ? shader.name : "MISSING"));
        }
    }

    void ObserveVaporVisibility(CapsuleLabPresenter p)
    {
        if (!p.reality || !p.reality.dissolve) return;
        var layer = p.reality.Layer;
        if (layer != previousLayer)
        {
            notes.AppendLine("VAPOR VISIBILITY " + previousLayer + " -> " + layer + " @ " + Time.unscaledTime.ToString("F3"));
            previousLayer = layer; layerSince = Time.unscaledTime;
        }
        var vaporRenderers = particleSystems.Where(ps => ps && (ps.name.ToLowerInvariant().Contains("smoke") || ps.name.ToLowerInvariant().Contains("vapor")))
            .Select(ps => ps.GetComponent<ParticleSystemRenderer>()).Where(r => r).ToArray();
        Check("single vapor budget", vaporRenderers.Length == 1
            && vaporRenderers.Sum(r => r.GetComponent<ParticleSystem>().particleCount) <= 96,
            "One bounded capsule vapor renderer, with total live particles <=96.");
        if (layer == RealityShiftController.RealityLayer.Laboratory)
        {
            if (p.reality.dissolve.Hidden || Time.unscaledTime - layerSince < .12f) return;
            if (vaporShiftObserved)
            {
                if (vaporEnabledBeforeShift.Count > 0)
                {
                    coverage.Add("vapor restored in Lab");
                    foreach (var item in vaporEnabledBeforeShift)
                        Check("vapor renderer restored " + p.reality.TransitionCount + (item.Key ? item.Key.GetInstanceID() : 0),
                            item.Key && item.Key.enabled == item.Value,
                            "Vapor renderer-enabled state restored after Reality transition: " + (item.Key ? item.Key.name : "MISSING"));
                }
                else notes.AppendLine("NOT OBSERVED: vapor renderer before transition, so restoration cannot be certified.");
                vaporShiftObserved = false; vaporEnabledBeforeShift.Clear();
            }
            if (vaporEnabledBeforeShift.Count == 0)
                foreach (var r in vaporRenderers) vaporEnabledBeforeShift[r] = r.enabled;
        }
        else
        {
            vaporShiftObserved = true;
            if (layer != RealityShiftController.RealityLayer.Reality || Time.unscaledTime - layerSince < .12f) return;
            coverage.Add("vapor hidden in Reality");
            Check("vapor hidden " + p.reality.TransitionCount, p.reality.dissolve.Hidden && vaporRenderers.Length > 0 && vaporRenderers.All(r => !r.enabled),
                "Every capsule vapor renderer is disabled in settled Reality Mode.");
        }
    }

    void Capture(CapsuleLabPresenter p, string key, string[] angles)
    {
        if (!captures.Add(key)) return;
        try { notes.AppendLine("CAPTURE " + key + "\n" + C3CapsuleReviewCapture.Capture(p, label + "_" + C3CapsuleReviewCapture.Safe(key), angles)); }
        catch (Exception e) { Check("capture " + key, false, "Capture failed: " + e); }
    }

    void Check(string key, bool ok, string text)
    {
        if (!checks.Add(key + "|" + ok)) return;
        if (ok) pass++; else fail++;
        notes.AppendLine((ok ? "PASS " : "FAIL ") + text);
    }

    public string SaveReport()
    {
        string file = System.IO.Path.Combine(C3CapsuleReviewCapture.Root, "QA", (label ?? "capsule") + "_observer.txt");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file));
        var required = new[] { "Damaged", "ReconstructedUnstable", "StableLocked", "Released", "release calm", "release lock 1",
            "release lock 2", "release lock 3", "release vent", "release slide", "release stabilise", "vapor system", "runtime art",
            "damaged upper seal hidden", "reconstructed upper seal visible", "art and glass shaders", "vapor hidden in Reality", "vapor restored in Lab" };
        string missing = string.Join(", ", required.Where(x => !coverage.Contains(x)));
        File.WriteAllText(file, "CAPSULE REVIEW " + Summary + "\nMissing coverage: " + (missing.Length == 0 ? "none" : missing)
            + "\nNot headset or aesthetic acceptance; not a standalone progression test.\n" + notes);
        return Summary + " | missing=" + (missing.Length == 0 ? "none" : missing) + "\n" + file;
    }

    void OnDisable() { if (!string.IsNullOrEmpty(label)) SaveReport(); }
}
#endif
