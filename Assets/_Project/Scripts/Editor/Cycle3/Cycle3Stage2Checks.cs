#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Object = UnityEngine.Object;

/// <summary>
/// Stage-2 checks are explicitly invoked, never run on load and never save a scene. Live checks
/// borrow the installed view for one synchronous call, with a separate controller/checkpoint key;
/// the portal, older puzzle controllers, XR rig and actual capsule checkpoint are not modified.
/// These are synthetic Editor checks, not headset or final animation acceptance.
/// </summary>
public static class Cycle3Stage2Checks
{
    sealed class Report
    {
        readonly StringBuilder lines = new StringBuilder();
        readonly string label;
        int passed, failed;
        public Report(string label) { this.label = label; }
        public void Check(bool value, string description)
        {
            if (value) passed++; else failed++;
            lines.AppendLine((value ? "PASS " : "FAIL ") + description);
        }
        public void Exception(Exception exception)
        {
            failed++;
            lines.AppendLine("FAIL exception: " + exception);
        }
        public override string ToString() => $"Cycle 3 Stage 2 {label}\nPASS {passed} / FAIL {failed}\n" + lines;
    }

    static bool Equal(CapsuleCheckpoint a, CapsuleCheckpoint b) =>
        a.version == b.version && a.state == b.state && a.stabilizedSystems == b.stabilizedSystems;
    static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < .00001f;

    [MenuItem("Tools/Spatial Rift/Cycle 3/Stage 2/Run pure checks (Edit Mode)")]
    static void PureMenu() => Debug.Log(RunPure());
    [MenuItem("Tools/Spatial Rift/Cycle 3/Stage 2/Run isolated live checks (Play Mode)")]
    static void LiveMenu() => Debug.Log(RunLive());

    public static string RunPure()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return "REFUSED: pure/session reset checks require Edit Mode; live progress was not changed.";
        var r = new Report("pure state and session checks");
        string key = "editor-stage2-pure-" + Guid.NewGuid().ToString("N");
        Action resetHandler = null;
        try
        {
            var m = new CapsuleStateMachine();
            r.Check(m.State == CapsuleState.Damaged && m.StabilizedSystems == CapsuleSubsystem.None,
                "new machine starts damaged with no stabilized subsystem");
            var initial = m.Capture();
            r.Check(initial.IsValid, "new machine produces a valid versioned checkpoint");
            r.Check(!m.TryReconstruct(false), "repair denied before sector availability");
            foreach (var system in Systems)
                r.Check(!m.TrySetSubsystemStable(system, true, true), "stabilization before repair denied: " + system);
            r.Check(!m.TryRelease(true) && Equal(initial, m.Capture()),
                "early release and other wrong-order commands leave the entire initial snapshot unchanged");

            r.Check(m.TryReconstruct(true) && m.State == CapsuleState.ReconstructedUnstable,
                "available sector accepts one reconstruction");
            r.Check(!m.TryReconstruct(true), "duplicate reconstruction rejected");
            r.Check(!m.TryRelease(true), "reconstruction alone never permits release");
            var reconstructed = m.Capture();
            foreach (var invalid in new[] { CapsuleSubsystem.None, CapsuleSubsystem.All,
                CapsuleSubsystem.Power | CapsuleSubsystem.Cooling, (CapsuleSubsystem)8, (CapsuleSubsystem)(-1) })
                r.Check(!m.TrySetSubsystemStable(invalid, true, true) && Equal(reconstructed, m.Capture()),
                    "invalid or multi-subsystem command rejected atomically: " + (int)invalid);
            r.Check(!m.TrySetSubsystemStable(CapsuleSubsystem.Power, true, false),
                "lost sector availability blocks a valid stabilization command");
            r.Check(m.TrySetSubsystemStable(CapsuleSubsystem.Power, true, true), "first subsystem accepted");
            r.Check(!m.TrySetSubsystemStable(CapsuleSubsystem.Power, true, true), "duplicate subsystem result rejected");
            r.Check(m.TrySetSubsystemStable(CapsuleSubsystem.Cooling, true, true)
                && m.State == CapsuleState.ReconstructedUnstable, "two stable subsystems remain unstable/locked");
            r.Check(m.TrySetSubsystemStable(CapsuleSubsystem.Power, false, true)
                && m.StabilizedSystems == CapsuleSubsystem.Cooling, "partial stabilization can be revoked");
            r.Check(!m.TrySetSubsystemStable(CapsuleSubsystem.Power, false, true), "duplicate revocation is a no-op");
            r.Check(m.TrySetSubsystemStable(CapsuleSubsystem.Pressure, true, true)
                && m.State == CapsuleState.ReconstructedUnstable, "revoked result must be restored before stable");
            r.Check(!m.TryRelease(true), "two current results cannot release");
            r.Check(m.TrySetSubsystemStable(CapsuleSubsystem.Power, true, true)
                && m.State == CapsuleState.StableLocked && m.StabilizedSystems == CapsuleSubsystem.All,
                "third current result enters StableLocked, not Released");
            var stable = m.Capture();
            foreach (var system in Systems)
                r.Check(!m.TrySetSubsystemStable(system, false, true) && Equal(stable, m.Capture()),
                    "completed stabilization is latched against stale revocation: " + system);
            r.Check(!m.TryReconstruct(true) && !m.TryRelease(false) && Equal(stable, m.Capture()),
                "stable checkpoint survives repeated repair and unavailable manual release");
            var restored = new CapsuleStateMachine();
            r.Check(restored.TryRestore(stable) && restored.State == CapsuleState.StableLocked,
                "restoring stable progress preserves manual-release requirement");
            r.Check(restored.TryRelease(true) && restored.State == CapsuleState.Released,
                "only explicit available release command advances stable to released");
            var released = restored.Capture();
            r.Check(!restored.TryRelease(true) && !restored.TryReconstruct(true)
                && !restored.TrySetSubsystemStable(CapsuleSubsystem.Power, true, true)
                && Equal(released, restored.Capture()), "released state rejects duplicate and backward commands");

            var valid = new[]
            {
                initial, reconstructed,
                new CapsuleCheckpoint(CapsuleState.ReconstructedUnstable, CapsuleSubsystem.Cooling),
                new CapsuleCheckpoint(CapsuleState.ReconstructedUnstable, CapsuleSubsystem.Power | CapsuleSubsystem.Pressure),
                stable, released
            };
            foreach (var checkpoint in valid)
                r.Check(checkpoint.IsValid && m.TryRestore(checkpoint) && Equal(checkpoint, m.Capture()),
                    "valid checkpoint round trip: " + checkpoint.state + "/" + checkpoint.stabilizedSystems);
            var baseline = new CapsuleCheckpoint(CapsuleState.ReconstructedUnstable, CapsuleSubsystem.Cooling);
            m.TryRestore(baseline);
            foreach (var checkpoint in Malformed())
                r.Check(!checkpoint.IsValid && !m.TryRestore(checkpoint) && Equal(baseline, m.Capture()),
                    "malformed checkpoint rejected without partial restore: " + Describe(checkpoint));

            r.Check(!CapsuleSession.TryRead(key, out _), "new session key has no progress");
            r.Check(!CapsuleSession.TryWrite(null, stable) && !CapsuleSession.TryWrite(" ", stable),
                "empty session keys rejected");
            r.Check(CapsuleSession.TryWrite(key, stable), "valid session checkpoint written");
            var copy = stable;
            copy.state = CapsuleState.Released;
            r.Check(CapsuleSession.TryRead(key, out var stored) && Equal(stored, stable),
                "changing caller's value after write cannot change stored state");
            stored.state = CapsuleState.Released;
            r.Check(CapsuleSession.TryRead(key, out var storedAgain) && Equal(storedAgain, stable),
                "changing a read copy cannot change stored state");
            foreach (var checkpoint in Malformed())
                r.Check(!CapsuleSession.TryWrite(key, checkpoint)
                    && CapsuleSession.TryRead(key, out storedAgain) && Equal(storedAgain, stable),
                    "session rejects malformed replacement atomically: " + Describe(checkpoint));
            int resets = 0;
            resetHandler = () => resets++;
            CapsuleSession.Reset += resetHandler;
            CapsuleSession.Clear();
            r.Check(resets == 1 && !CapsuleSession.TryRead(key, out _),
                "explicit new-session reset clears progress and emits exactly one reset");
        }
        catch (Exception exception) { r.Exception(exception); }
        finally
        {
            if (resetHandler != null) CapsuleSession.Reset -= resetHandler;
            CapsuleSession.EditorRemove(key);
        }
        return r.ToString();
    }

    static readonly CapsuleSubsystem[] Systems =
        { CapsuleSubsystem.Power, CapsuleSubsystem.Cooling, CapsuleSubsystem.Pressure };

    static IEnumerable<CapsuleCheckpoint> Malformed()
    {
        yield return default;
        var oldVersion = new CapsuleCheckpoint(CapsuleState.Damaged, CapsuleSubsystem.None);
        oldVersion.version = -1;
        yield return oldVersion;
        oldVersion.version = CapsuleCheckpoint.CurrentVersion + 1;
        yield return oldVersion;
        yield return new CapsuleCheckpoint((CapsuleState)(-1), CapsuleSubsystem.None);
        yield return new CapsuleCheckpoint((CapsuleState)99, CapsuleSubsystem.All);
        yield return new CapsuleCheckpoint(CapsuleState.Damaged, CapsuleSubsystem.Power);
        yield return new CapsuleCheckpoint(CapsuleState.ReconstructedUnstable, CapsuleSubsystem.All);
        yield return new CapsuleCheckpoint(CapsuleState.ReconstructedUnstable, (CapsuleSubsystem)8);
        yield return new CapsuleCheckpoint(CapsuleState.ReconstructedUnstable, (CapsuleSubsystem)(-1));
        yield return new CapsuleCheckpoint(CapsuleState.StableLocked, CapsuleSubsystem.None);
        yield return new CapsuleCheckpoint(CapsuleState.StableLocked, CapsuleSubsystem.Cooling | CapsuleSubsystem.Pressure);
        yield return new CapsuleCheckpoint(CapsuleState.Released, CapsuleSubsystem.Power);
    }

    static string Describe(CapsuleCheckpoint c) =>
        $"v{c.version}, state={(int)c.state}, systems={(int)c.stabilizedSystems}";

    public static string RunLive()
    {
        if (!Application.isPlaying) return "REFUSED: live checks require Play Mode; scene was not changed.";
        var r = new Report("isolated live controller/view checks (Editor simulation)");
        var originals = Object.FindObjectsByType<CapsuleStateController>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(c => c.gameObject.scene.IsValid() && !c.name.StartsWith("EditorOnly_C3Stage2Test")).ToArray();
        if (originals.Length != 1) return "REFUSED: expected one installed capsule controller, found " + originals.Length;
        var original = originals[0];
        if (!original.isActiveAndEnabled) return "REFUSED: installed capsule controller must be active for live QA.";
        if (original.EditorSimulationActive) return "REFUSED: stop the manual capsule Editor simulation before isolated QA.";
        var view = original.view;
        if (!view || !view.carriage || !view.shardMarker)
            return "REFUSED: installed view, carriage and shard marker bindings are required.";

        string key = "editor-stage2-live-" + Guid.NewGuid().ToString("N");
        var originalCheckpoint = original.CaptureCheckpoint();
        bool hadSession = CapsuleSession.TryRead(original.checkpointKey, out var originalSession);
        bool originalEnabled = original.enabled, viewEnabled = view.enabled;
        bool viewActive = view.gameObject.activeSelf;
        int originalChanges = original.StateChangeCount, originalReleases = original.ReleaseCount;
        var progress = original.progress;
        var portal = progress ? progress.Portal : null;
        int portalCount = portal ? portal.Count : -1;
        bool portalActive = portal && portal.IsActive;
        int restoredBefore = progress ? progress.Restored : -1;
        int progressChanges = progress ? progress.StageChangeCount : -1;
        var rigs = Object.FindObjectsByType<XROrigin>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .SelectMany(x => x.GetComponentsInChildren<Transform>(true)).Distinct().ToArray();
        var rigPositions = rigs.Select(t => t.localPosition).ToArray();
        var rigRotations = rigs.Select(t => t.localRotation).ToArray();
        var rigScales = rigs.Select(t => t.localScale).ToArray();
        var marker = view.shardMarker.transform;
        var shardPosition = marker.position;
        var shardRotation = marker.rotation;
        var shardScale = marker.lossyScale;
        GameObject testRoot = null;
        CapsuleStateController test = null;
        try
        {
            bool actualAvailable = original.isActiveAndEnabled && progress && progress.isActiveAndEnabled && progress.Restored >= 2;
            r.Check(original.SectorAvailable == actualAvailable, "installed controller obeys current live progress gate");
            r.Check(!original.SectorAvailable || (portal && portal.Count >= 2),
                "installed controller cannot unlock ahead of actual portal 2/3");
            r.Check(!original.transform.IsChildOf(view.transform)
                && !original.GetComponentsInParent<Transform>(true).Any(t => t.name == "LabRoot"),
                "runtime controller lives outside LabRoot and replaceable presentation");
            r.Check(Near(view.openCarriagePosition - view.closedCarriagePosition, new Vector3(0, 0, 1.10f)),
                "installed shell travel is exactly local +Z 1.10 m");
            r.Check(!marker.IsChildOf(view.carriage), "shard marker is not parented to the moving shell");
            r.Check(view.lockBolts.Length > 0 && view.engagedBoltPositions.Length == view.lockBolts.Length
                && view.retractedBoltPositions.Length == view.lockBolts.Length && view.lockBolts.All(b => b),
                "all installed lock bolts have both engaged and retracted pose bindings");
            var unstableMaterial = view.unstableShardMaterial;
            r.Check(ValidShardMaterial(unstableMaterial, false),
                "unstable shard material retains valid imported rendering: transparent emissive URP preview or textured dim crimson crystal");
            var stableMaterial = view.stableShardMaterial;
            r.Check(ValidShardMaterial(stableMaterial, true) && DistinctShardStates(unstableMaterial, stableMaterial),
                "stable shard material retains opaque imported rendering and a distinct brighter stable state using the same crystal textures");
            r.Check(view.stateLampMaterial && view.stateLampMaterial.IsKeywordEnabled("_EMISSION"),
                "shared status-lamp material retains emission keyword after import");
            r.Check(view.stateLampMaterial && view.statusLamps.Length > 0
                && view.statusLamps.All(lamp => lamp && lamp.sharedMaterials.Length == 1
                    && lamp.sharedMaterial == view.stateLampMaterial)
                && view.releaseButton && view.releaseButton.sharedMaterials.Length == 1
                && view.releaseButton.sharedMaterial == view.stateLampMaterial,
                "every status lamp and release-button renderer uses the one bound status-lamp material");
            CheckNoninteractive(r, view);

            original.enabled = false;
            test = MakeController(ref testRoot, key, progress, view);
            int stateEvents = 0, progressEvents = 0, releaseEvents = 0;
            Action<CapsuleState> onState = state => { stateEvents++; if (state == CapsuleState.Released) releaseEvents++; };
            Action onProgress = () => progressEvents++;
            test.StateChanged += onState;
            test.ProgressChanged += onProgress;
            r.Check(!test.EditorSimulationActive && test.SectorAvailable == actualAvailable,
                "temporary controller initially reads the same real progress without a test override");
            test.progress = null;
            test.RefreshPresentation();
            r.Check(!test.SectorAvailable && !test.TryReconstruct(), "missing progress reference cannot unlock capsule");
            test.progress = progress;
            test.EditorSetSectorAvailable(false);
            r.Check(!test.TryReconstruct() && !test.TrySetSubsystemStable(CapsuleSubsystem.Power, true)
                && !test.TryRelease() && stateEvents == 0 && progressEvents == 0,
                "all transition commands rejected behind gate without notifications");

            var released = new CapsuleCheckpoint(CapsuleState.Released, CapsuleSubsystem.All);
            r.Check(test.TryRestoreCheckpoint(released) && test.CheckpointState == CapsuleState.Released
                && test.CurrentState == CapsuleState.Damaged && !test.CanRelease && !test.ContainmentUnlocked
                && !test.ShardAvailable && stateEvents == 0 && releaseEvents == 0,
                "saved Released is retained but cannot bypass current live gate or replay release");
            r.Check(view.PresentedState == CapsuleState.Damaged && Near(view.carriage.localPosition, view.closedCarriagePosition),
                "gated saved release presents damaged closed capsule");
            CheckBolts(r, view, false, "damaged");
            test.EditorSetSectorAvailable(true);
            r.Check(test.CurrentState == CapsuleState.Released && test.ShardAvailable
                && view.PresentedState == CapsuleState.Released && stateEvents == 0 && releaseEvents == 0,
                "restored release reappears when gate returns without running release event");
            r.Check(test.TryRestoreCheckpoint(new CapsuleCheckpoint(CapsuleState.Damaged, CapsuleSubsystem.None)),
                "isolated test starts a fresh capsule checkpoint");
            stateEvents = progressEvents = releaseEvents = 0;
            r.Check(!test.TryRelease() && !test.TrySetSubsystemStable(CapsuleSubsystem.Power, true),
                "available but damaged controller still blocks early release/stabilization");
            r.Check(test.TryReconstruct() && test.CurrentState == CapsuleState.ReconstructedUnstable
                && stateEvents == 1 && progressEvents == 1, "repair emits one state and one progress notification");
            CheckBolts(r, view, true, "reconstructed unstable");
            r.Check(view.damagedHiddenParts.Length > 0 && view.damagedHiddenParts.All(part => part && part.activeSelf),
                "reconstruction restores the bound missing blockout parts");
            r.Check(!test.TryReconstruct() && stateEvents == 1 && progressEvents == 1,
                "duplicate repair emits no notifications");
            foreach (var bad in new[] { CapsuleSubsystem.None, CapsuleSubsystem.All, (CapsuleSubsystem)8 })
                r.Check(!test.TrySetSubsystemStable(bad, true) && stateEvents == 1 && progressEvents == 1,
                    "invalid live stabilization signal ignored: " + bad);
            r.Check(test.TrySetSubsystemStable(CapsuleSubsystem.Power, true) && stateEvents == 1 && progressEvents == 2,
                "partial stabilization emits progress only");
            r.Check(test.TrySetSubsystemStable(CapsuleSubsystem.Cooling, true)
                && test.TrySetSubsystemStable(CapsuleSubsystem.Power, false)
                && test.StabilizedSystems == CapsuleSubsystem.Cooling && !test.CanRelease,
                "live partial result revocation removes only that result and keeps release locked");
            r.Check(test.TrySetSubsystemStable(CapsuleSubsystem.Pressure, true)
                && test.TrySetSubsystemStable(CapsuleSubsystem.Power, true)
                && test.CurrentState == CapsuleState.StableLocked && test.CanRelease
                && test.ContainmentUnlocked && !test.ShardAvailable && stateEvents == 2 && releaseEvents == 0,
                "all live results allow manual release but do not release automatically");
            int stableProgressEvents = progressEvents;
            r.Check(!test.TrySetSubsystemStable(CapsuleSubsystem.Power, true)
                && !test.TrySetSubsystemStable(CapsuleSubsystem.Power, false)
                && progressEvents == stableProgressEvents && stateEvents == 2,
                "duplicate and stale stable signals leave latched state and notifications unchanged");
            var stable = test.CaptureCheckpoint();
            test.EditorSetSectorAvailable(false);
            r.Check(!test.TryRelease() && Equal(stable, test.CaptureCheckpoint()),
                "temporary gate loss blocks manual release without losing stable checkpoint");
            test.EditorSetSectorAvailable(true);
            foreach (var malformed in Malformed())
                r.Check(!test.TryRestoreCheckpoint(malformed) && Equal(stable, test.CaptureCheckpoint())
                    && CapsuleSession.TryRead(key, out var saved) && Equal(stable, saved)
                    && progressEvents == stableProgressEvents && stateEvents == 2,
                    "malformed live restore is atomic and silent: " + Describe(malformed));

            test.view = null;
            Object.DestroyImmediate(testRoot);
            testRoot = null;
            test = MakeController(ref testRoot, key, progress, view);
            test.EditorSetSectorAvailable(true);
            r.Check(test.CheckpointState == CapsuleState.StableLocked && test.CanRelease && test.ReleaseCount == 0,
                "new controller with same session key resumes StableLocked without auto-release");
            stateEvents = progressEvents = releaseEvents = 0;
            test.StateChanged += onState;
            test.ProgressChanged += onProgress;
            r.Check(test.TryRelease() && test.CurrentState == CapsuleState.Released && test.ShardAvailable
                && stateEvents == 1 && releaseEvents == 1 && test.ReleaseCount == 1,
                "explicit release produces exactly one release transition");
            r.Check(Near(view.carriage.localPosition, view.openCarriagePosition), "release moves actual bound carriage to open endpoint");
            CheckBolts(r, view, false, "released");
            r.Check(Near(marker.position, shardPosition) && Quaternion.Angle(marker.rotation, shardRotation) < .0001f
                && Near(marker.lossyScale, shardScale), "actual shard transform stays fixed while shell opens");
            r.Check(!test.TryRelease() && !test.TryReconstruct() && stateEvents == 1 && progressEvents == 1
                && releaseEvents == 1 && test.ReleaseCount == 1, "duplicate release/repair cannot replay events");
            for (int i = 0; i < 8; i++) test.RefreshPresentation();
            r.Check(Near(view.carriage.localPosition, view.openCarriagePosition), "repeated presentation refresh has no accumulated shell travel");
            view.gameObject.SetActive(false);
            test.RefreshPresentation();
            view.gameObject.SetActive(true);
            view.enabled = false;
            test.RefreshPresentation();
            view.enabled = true;
            r.Check(test.CheckpointState == CapsuleState.Released && view.PresentedState == CapsuleState.Released
                && Near(view.carriage.localPosition, view.openCarriagePosition) && Near(marker.position, shardPosition)
                && releaseEvents == 1, "presentation object/component hide and return preserve state, shell pose and fixed shard");
            r.Check(test.TryRestoreCheckpoint(test.CaptureCheckpoint()) && releaseEvents == 1
                && test.ReleaseCount == 1 && stateEvents == 1, "explicit restore of Released does not replay release");
            test.enabled = false;
            test.enabled = true;
            r.Check(test.CheckpointState == CapsuleState.Released && Near(view.carriage.localPosition, view.openCarriagePosition)
                && releaseEvents == 1 && stateEvents == 1, "controller disable/enable restores session without repeated state event");
            test.EditorSetSectorAvailable(null);
            r.Check(!test.EditorSimulationActive && test.SectorAvailable == actualAvailable,
                "ending test override returns to the real live progress gate");
            CheckNoninteractive(r, view);
        }
        catch (Exception exception) { r.Exception(exception); }
        finally
        {
            if (test) test.view = null;
            if (testRoot) Object.DestroyImmediate(testRoot);
            CapsuleSession.EditorRemove(key);
            if (view)
            {
                view.gameObject.SetActive(viewActive);
                view.enabled = viewEnabled;
            }
            if (original)
            {
                original.enabled = originalEnabled;
                original.RefreshPresentation();
            }
        }
        r.Check(original && Equal(originalCheckpoint, original.CaptureCheckpoint())
            && original.StateChangeCount == originalChanges && original.ReleaseCount == originalReleases,
            "original controller checkpoint and event counters unchanged after isolated test");
        bool hasSessionAfter = CapsuleSession.TryRead(original.checkpointKey, out var sessionAfter);
        r.Check(hadSession == hasSessionAfter && (!hadSession || Equal(originalSession, sessionAfter)),
            "original session checkpoint remains untouched");
        r.Check((!portal || (portal.Count == portalCount && portal.IsActive == portalActive))
            && (!progress || (progress.Restored == restoredBefore && progress.StageChangeCount == progressChanges)),
            "old portal and GameProgress values/counters remain untouched");
        r.Check(rigs.Select((t, i) => t && Near(t.localPosition, rigPositions[i])
            && Quaternion.Angle(t.localRotation, rigRotations[i]) < .0001f && Near(t.localScale, rigScales[i])).All(x => x),
            "XR rig, camera, controllers and all child poses/scales remain untouched");
        r.Check(!CapsuleSession.TryRead(key, out _) && !Object.FindObjectsByType<CapsuleStateController>(
            FindObjectsInactive.Include, FindObjectsSortMode.None).Any(c => c.checkpointKey == key),
            "temporary controller and isolated session key fully cleaned up");
        return r.ToString();
    }

    static readonly string[] CrystalTextures = { "_AlbedoMask", "_Normal", "_Emission", "_MetallicSmoothness" };

    static bool ValidShardMaterial(Material material, bool stable)
    {
        if (!material || !material.shader || !material.shader.isSupported || material.passCount == 0
            || ShaderUtil.ShaderHasError(material.shader) || !AssetDatabase.Contains(material)) return false;
        if (material.shader.name == "Universal Render Pipeline/Lit")
            return material.HasProperty("_Surface")
                && Mathf.Approximately(material.GetFloat("_Surface"), stable ? 0f : 1f)
                && material.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") == !stable
                && (stable ? material.renderQueue <= (int)UnityEngine.Rendering.RenderQueue.GeometryLast
                    : material.renderQueue >= (int)UnityEngine.Rendering.RenderQueue.Transparent)
                && material.IsKeywordEnabled("_EMISSION");
        // Revision D uses the production crystal shader for both states. The unstable
        // state is a dim faceted solid; URP/Lit's transparency/emission keywords do not
        // control this shader, whose emission is an unconditional textured shader input.
        if (material.shader.name != "SineVFX/TranslucentCrystals/Crystal"
            || material.GetTag("RenderPipeline", false) != "UniversalPipeline"
            || material.GetTag("RenderType", false) != "Opaque"
            || material.renderQueue > (int)UnityEngine.Rendering.RenderQueue.GeometryLast
            || material.FindPass("Forward") < 0
            || !material.HasProperty("_EmissionColor") || !material.HasProperty("_EmissionPower")
            || !material.HasProperty("_ColorTint1") || !material.HasProperty("_ColorTint2")
            || !CrystalTextures.All(property => material.HasProperty(property)
                && material.GetTexture(property) is Texture2D texture && texture.width > 4 && texture.height > 4
                && AssetDatabase.Contains(texture) && !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(texture)))) return false;
        var emission = material.GetColor("_EmissionColor");
        var tint = material.GetColor("_ColorTint2");
        float power = material.GetFloat("_EmissionPower");
        return emission.r > .4f && emission.g < emission.r * .06f && emission.b < emission.r * .08f
            && tint.r > tint.g * 4f && tint.r > tint.b * 4f
            && power > 0 && power <= 2f && (!stable || power >= 1f);
    }

    static bool DistinctShardStates(Material unstable, Material stable)
    {
        if (!unstable || !stable || unstable == stable || unstable.shader != stable.shader) return false;
        if (stable.shader.name == "Universal Render Pipeline/Lit")
            return ValidShardMaterial(unstable, false);
        return ValidShardMaterial(unstable, false)
            && stable.GetFloat("_EmissionPower") > unstable.GetFloat("_EmissionPower")
            && stable.GetColor("_ColorTint1").r > unstable.GetColor("_ColorTint1").r
            && stable.GetColor("_ColorTint2").r > unstable.GetColor("_ColorTint2").r
            && CrystalTextures.All(property => stable.GetTexture(property) == unstable.GetTexture(property));
    }

    static CapsuleStateController MakeController(ref GameObject root, string key, GameProgress progress, CapsuleStateView view)
    {
        root = new GameObject("EditorOnly_C3Stage2Test") { hideFlags = HideFlags.DontSave, tag = "EditorOnly" };
        root.SetActive(false);
        var controller = root.AddComponent<CapsuleStateController>();
        controller.progress = progress;
        controller.view = view;
        controller.checkpointKey = key;
        root.SetActive(true);
        return controller;
    }

    static void CheckNoninteractive(Report report, CapsuleStateView view)
    {
        var marker = view.shardMarker;
        report.Check(marker && marker.GetComponentsInChildren<Collider>(true).Length == 0
            && marker.GetComponentsInChildren<Rigidbody>(true).Length == 0
            && marker.GetComponentsInChildren<XRBaseInteractable>(true).Length == 0
            && marker.GetComponentInParent<XRBaseInteractable>() == null,
            "red marker has no physics or XR interaction in the current state");
        report.Check(!view.releaseButton || (view.releaseButton.GetComponentsInChildren<XRBaseInteractable>(true).Length == 0
            && view.releaseButton.GetComponentInParent<XRBaseInteractable>() == null),
            "release-button blockout remains without a connected XR interaction");
    }

    static void CheckBolts(Report report, CapsuleStateView view, bool engaged, string state)
    {
        var positions = engaged ? view.engagedBoltPositions : view.retractedBoltPositions;
        report.Check(view.lockBolts.Length > 0 && positions.Length == view.lockBolts.Length
            && view.lockBolts.Select((bolt, i) => bolt && i < positions.Length && Near(bolt.localPosition, positions[i])).All(x => x),
            "actual lock bolts use " + (engaged ? "engaged" : "retracted") + " poses in " + state);
    }
}
#endif
