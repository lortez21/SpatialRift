using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Plays the actual scene Full asset, then exclusively hands off to its purchased Loop sibling.
/// Does not generate a portal surface, recolor the asset, or modify a source prefab/material.
/// Particle age is clock-driven; vendor shader-time animation remains engine-time driven.
/// </summary>
public sealed class PortalFinaleAssetPresenter : IDisposable
{
    private sealed class ParticleState
    {
        public ParticleSystem system;
        public ParticleSystem.PlaybackState playback;
        public ParticleSystem.Particle[] particles;
        public uint randomSeed;
        public bool autoSeed;
        public bool playing;
        public bool paused;
        public ParticleSystemCullingMode culling;
    }

    public const string SourceAssetPath = "Assets/Vefects/Dark Portal VFX URP/VFX/Dark Portal/Particles/VFX_Dark_Portal_01_Full.prefab";
    public const string LoopAssetPath = "Assets/Vefects/Dark Portal VFX URP/VFX/Dark Portal/Particles/Loop/VFX_Dark_Portal_01_Loop.prefab";
    public const string MaskedDistortionShaderName = "SpatialRift/PortalFinale/MaskedDistortion";
    private readonly GameObject authoredPortal;
    private readonly bool originalActiveSelf;
    private readonly ParticleSystem[] originalSystems;
    private readonly ParticleSystem[] loopSystems;
    private readonly List<ParticleState> originalParticles = new List<ParticleState>();
    private readonly PortalFinaleAssetResources assets;
    private float lastFullAge = -1f;
    private float lastLoopAge = -1f;
    private bool started;
    private bool disposed;
    private MaterialPropertyBlock[] distortionOriginalSlotBlocks;
    private Material[] distortionReplacementMaterials;

    public bool Valid { get; private set; }
    public Transform Root { get; private set; }
    public Transform LoopRoot { get; private set; }
    public GameObject AuthoredPortal => authoredPortal;
    public GameObject SourcePrefab => assets ? assets.fullPrefab : null;
    public GameObject LoopPrefab => assets ? assets.loopPrefab : null;
    public bool IsVisible { get; private set; }
    public bool IsStable { get; private set; }
    public bool OriginalVisible => authoredPortal && authoredPortal.activeInHierarchy;
    public Renderer DistortionRenderer { get; private set; }
    public Material DistortionMaterial { get; private set; }
    public Material[] DistortionOriginalMaterials { get; private set; }
    public MaterialPropertyBlock DistortionOriginalBlock { get; private set; }
    public bool DistortionAdapterInstalled { get; private set; }
    public int OwnedMaterialCount => DistortionMaterial ? 1 : 0;
    public int OwnedMeshCount => 0;
    public string Phase { get; private set; } = "Hidden";
    public int LiveParticleCount
    {
        get
        {
            int count = 0;
            if (OriginalVisible && originalSystems != null)
                foreach (ParticleSystem system in originalSystems)
                    if (system && system.gameObject.activeInHierarchy) count += system.particleCount;
            if (LoopRoot && LoopRoot.gameObject.activeInHierarchy && loopSystems != null)
                foreach (ParticleSystem system in loopSystems)
                    if (system && system.gameObject.activeInHierarchy) count += system.particleCount;
            return count;
        }
    }

    public PortalFinaleAssetPresenter(Transform parent, GameObject authoredPortal)
    {
        this.authoredPortal = authoredPortal;
        assets = Resources.Load<PortalFinaleAssetResources>("PortalFinale/OriginalPortalAssets");
        if (!parent || !authoredPortal || !assets || !assets.fullPrefab || !assets.loopPrefab || !ValidTimetable(assets)) return;
        originalActiveSelf = authoredPortal.activeSelf;
        originalSystems = authoredPortal.GetComponentsInChildren<ParticleSystem>(true);
        if (originalSystems.Length == 0) return;
        foreach (ParticleSystem system in originalSystems)
        {
            var particles = new ParticleSystem.Particle[system.particleCount];
            system.GetParticles(particles);
            originalParticles.Add(new ParticleState
            {
                system = system, playback = system.GetPlaybackState(), particles = particles,
                randomSeed = system.randomSeed, autoSeed = system.useAutoRandomSeed,
                playing = system.isPlaying, paused = system.isPaused, culling = system.main.cullingMode
            });
            var main = system.main;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        }

        var rootObject = new GameObject("PortalFinale_OriginalAsset_Runtime");
        rootObject.hideFlags = HideFlags.DontSave;
        Root = rootObject.transform;
        Root.SetParent(parent, false);
        // Keep the hierarchy inactive while Instantiating: no unwanted play-on-awake frame.
        rootObject.SetActive(false);
        GameObject loop = UnityEngine.Object.Instantiate(assets.loopPrefab, Root, false);
        loop.name = "OriginalPortal_01_Loop_Runtime";
        LoopRoot = loop.transform;
        MatchSceneOverrides(authoredPortal.transform, assets.fullPrefab.transform, LoopRoot);
        LoopRoot.position = authoredPortal.transform.position;
        LoopRoot.rotation = authoredPortal.transform.rotation;
        Vector3 parentScale = Root.lossyScale;
        Vector3 sourceScale = authoredPortal.transform.lossyScale;
        LoopRoot.localScale = new Vector3(SafeScale(sourceScale.x, parentScale.x),
            SafeScale(sourceScale.y, parentScale.y), SafeScale(sourceScale.z, parentScale.z));
        foreach (Transform child in loop.GetComponentsInChildren<Transform>(true))
            child.gameObject.hideFlags = HideFlags.DontSave;
        loopSystems = loop.GetComponentsInChildren<ParticleSystem>(true);
        foreach (ParticleSystem system in loopSystems)
        {
            var main = system.main; main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            SetDeterministicSeed(system, LoopRoot);
        }
        loop.SetActive(false);
        rootObject.SetActive(true);
        Valid = loopSystems.Length > 0;
        if (Valid && !PrepareDistortionAdapter()) Valid = false;
    }

    /// <summary>May be called synchronously in Edit or Play mode; supports backward seeking.</summary>
    public void Evaluate(float clock)
    {
        if (!Valid || disposed || !authoredPortal || !LoopRoot) return;
        clock = Mathf.Max(0f, clock);
        if (!started)
        {
            foreach (ParticleSystem system in originalSystems)
            {
                system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                SetDeterministicSeed(system, authoredPortal.transform);
            }
            started = true;
        }
        IsStable = false;
        if (clock < assets.revealClock)
        {
            authoredPortal.SetActive(false);
            RestoreDistortionAdapter();
            LoopRoot.gameObject.SetActive(false);
            lastFullAge = lastLoopAge = -1f;
            IsVisible = false;
            Phase = "Hidden";
            return;
        }

        if (clock < assets.handoffClock)
        {
            // Hide the loop before revealing the original: never two portal surfaces.
            LoopRoot.gameObject.SetActive(false);
            InstallDistortionAdapter();
            authoredPortal.SetActive(true);
            // The short one-shot is reconstructed at its exact presentation age.
            // This avoids relying on a paused/offscreen emitter's incremental catch-up
            // between XR cameras. The long-lived loop remains incremental (bounded cost).
            SimulateSystems(originalSystems, clock - assets.revealClock, ref lastFullAge, true);
            lastLoopAge = -1f;
            IsVisible = true;
            Phase = "OriginalFullReveal";
            return;
        }

        // Warm the purchased steady variant in the same synchronous call, with no
        // overlap frame. Its infinite-lifetime surface particles do not collapse.
        authoredPortal.SetActive(false);
        RestoreDistortionAdapter();
        bool freshLoop = !LoopRoot.gameObject.activeSelf || lastLoopAge < 0f;
        LoopRoot.gameObject.SetActive(true);
        SimulateSystems(loopSystems, assets.loopWarmup + clock - assets.handoffClock, ref lastLoopAge, freshLoop);
        lastFullAge = -1f;
        IsVisible = true;
        IsStable = clock >= assets.stableClock && LiveParticleCount > 0;
        Phase = IsStable ? "OriginalLoopStable" : "OriginalLoopHandoff";
    }

    private static void SimulateSystems(ParticleSystem[] systems, float age, ref float previousAge, bool fresh)
    {
        age = Mathf.Max(0f, age);
        bool restart = fresh || previousAge < 0f || age < previousAge;
        float step = restart ? age : Mathf.Max(0f, age - previousAge);
        if (step > 0f || restart)
        {
            foreach (ParticleSystem system in systems)
            {
                if (!system || !system.gameObject.activeInHierarchy) continue;
                // false children avoids simulating each nested emitter twice.
                // Use the supplied fractional clock delta; do not quantize fast
                // editor frames or paused fixture seeks to the physics timestep.
                system.Simulate(step, false, restart, false);
                system.Pause(false);
            }
        }
        previousAge = age;
    }

    private static void SetDeterministicSeed(ParticleSystem system, Transform root)
    {
        string path = RelativePath(system.transform, root);
        uint seed = 2166136261;
        foreach (char character in path) seed = (seed ^ character) * 16777619;
        system.useAutoRandomSeed = false;
        system.randomSeed = seed == 0 ? 1u : seed;
    }

    private static void MatchSceneOverrides(Transform sceneRoot, Transform fullRoot, Transform loopRoot)
    {
        foreach (Transform target in loopRoot.GetComponentsInChildren<Transform>(true))
        {
            if (target == loopRoot) continue;
            string path = RelativePath(target, loopRoot);
            Transform scene = sceneRoot.Find(path);
            Transform baseline = fullRoot.Find(path);
            if (!scene || !baseline) continue;
            if (scene.localPosition != baseline.localPosition) target.localPosition = scene.localPosition;
            if (scene.localRotation != baseline.localRotation) target.localRotation = scene.localRotation;
            if (scene.localScale != baseline.localScale) target.localScale = scene.localScale;
            if (scene.gameObject.activeSelf != baseline.gameObject.activeSelf)
                target.gameObject.SetActive(scene.gameObject.activeSelf);
            target.gameObject.layer = scene.gameObject.layer;

            Renderer source = scene.GetComponent<Renderer>();
            Renderer original = baseline.GetComponent<Renderer>();
            Renderer destination = target.GetComponent<Renderer>();
            if (!source || !original || !destination) continue;
            Material[] sceneMaterials = source.sharedMaterials;
            Material[] baselineMaterials = original.sharedMaterials;
            Material[] loopMaterials = destination.sharedMaterials;
            for (int slot = 0; slot < Mathf.Min(sceneMaterials.Length, loopMaterials.Length); slot++)
                if (slot >= baselineMaterials.Length || sceneMaterials[slot] != baselineMaterials[slot])
                    loopMaterials[slot] = sceneMaterials[slot];
            destination.sharedMaterials = loopMaterials;
            if (source.enabled != original.enabled) destination.enabled = source.enabled;
            destination.sortingLayerID = source.sortingLayerID;
            destination.sortingOrder = source.sortingOrder;
            var block = new MaterialPropertyBlock();
            source.GetPropertyBlock(block);
            if (!block.isEmpty) destination.SetPropertyBlock(block);
            for (int slot = 0; slot < Mathf.Min(sceneMaterials.Length, loopMaterials.Length); slot++)
            {
                block.Clear();
                source.GetPropertyBlock(block, slot);
                if (!block.isEmpty) destination.SetPropertyBlock(block, slot);
            }
        }
    }

    private static string RelativePath(Transform child, Transform root)
    {
        if (child == root) return string.Empty;
        string path = child.name;
        while (child.parent && child.parent != root)
        {
            child = child.parent;
            path = child.name + "/" + path;
        }
        return path;
    }

    private static float SafeScale(float numerator, float denominator)
        => Mathf.Abs(denominator) < 0.0001f ? numerator : numerator / denominator;

    private static bool ValidTimetable(PortalFinaleAssetResources resources)
    {
        return Finite(resources.revealClock) && Finite(resources.handoffClock)
            && Finite(resources.stableClock) && Finite(resources.loopWarmup)
            && resources.revealClock >= 0f && resources.handoffClock > resources.revealClock
            && resources.stableClock >= resources.handoffClock && resources.loopWarmup >= 0f;
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    private bool PrepareDistortionAdapter()
    {
        Transform distortion = authoredPortal.transform.Find("Distortion");
        if (!distortion) return true;
        DistortionRenderer = distortion.GetComponent<ParticleSystemRenderer>();
        if (!DistortionRenderer) return true;
        DistortionOriginalMaterials = DistortionRenderer.sharedMaterials;
        if (DistortionOriginalMaterials.Length == 0 || !DistortionOriginalMaterials[0]) return true;
        Shader shader = Resources.Load<Shader>("PortalFinale/MaskedDistortion");
        if (!shader || !shader.isSupported) return false;

        DistortionOriginalBlock = new MaterialPropertyBlock();
        DistortionRenderer.GetPropertyBlock(DistortionOriginalBlock);
        distortionOriginalSlotBlocks = new MaterialPropertyBlock[DistortionOriginalMaterials.Length];
        for (int slot = 0; slot < distortionOriginalSlotBlocks.Length; slot++)
        {
            distortionOriginalSlotBlocks[slot] = new MaterialPropertyBlock();
            DistortionRenderer.GetPropertyBlock(distortionOriginalSlotBlocks[slot], slot);
        }
        // Clone just the authored distortion material, retaining its actual texture
        // references, channel selection and particle UV animation parameters.
        DistortionMaterial = new Material(DistortionOriginalMaterials[0])
        {
            name = "Finale_OriginalDistortion_Masked_Runtime",
            hideFlags = HideFlags.DontSave,
            shader = shader
        };
        DistortionMaterial.SetFloat("_RefractionStrength", 0.006f);
        DistortionMaterial.SetFloat("_MaskOpacity", 0.5f);
        distortionReplacementMaterials = (Material[])DistortionOriginalMaterials.Clone();
        distortionReplacementMaterials[0] = DistortionMaterial;
        return true;
    }

    private void InstallDistortionAdapter()
    {
        if (DistortionAdapterInstalled || !DistortionRenderer || !DistortionMaterial) return;
        DistortionRenderer.sharedMaterials = distortionReplacementMaterials;
        // Original property blocks remain installed, unchanged.
        DistortionAdapterInstalled = true;
    }

    private void RestoreDistortionAdapter()
    {
        if (!DistortionAdapterInstalled || !DistortionRenderer) return;
        DistortionRenderer.sharedMaterials = DistortionOriginalMaterials;
        DistortionRenderer.SetPropertyBlock(DistortionOriginalBlock.isEmpty ? null : DistortionOriginalBlock);
        for (int slot = 0; slot < distortionOriginalSlotBlocks.Length; slot++)
            DistortionRenderer.SetPropertyBlock(distortionOriginalSlotBlocks[slot].isEmpty ? null : distortionOriginalSlotBlocks[slot], slot);
        DistortionAdapterInstalled = false;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (var state in originalParticles)
            if (state.system) { var main = state.system.main; main.cullingMode = state.culling; }
        RestoreDistortionAdapter();
        if (LoopRoot) LoopRoot.gameObject.SetActive(false);
        if (started && authoredPortal)
        {
            // Restore exactly the original scene object, not a prefab replacement.
            authoredPortal.SetActive(originalActiveSelf);
            foreach (ParticleState state in originalParticles)
            {
                if (!state.system) continue;
                state.system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                state.system.randomSeed = state.randomSeed;
                state.system.useAutoRandomSeed = state.autoSeed;
                state.system.SetPlaybackState(state.playback);
                state.system.SetParticles(state.particles, state.particles.Length);
                if (state.playing) state.system.Play(false);
                else if (state.paused) state.system.Pause(false);
            }
        }
        if (Root)
        {
            Root.gameObject.SetActive(false);
            if (Application.isPlaying) UnityEngine.Object.Destroy(Root.gameObject);
            else UnityEngine.Object.DestroyImmediate(Root.gameObject);
        }
        Root = null;
        LoopRoot = null;
        if (DistortionMaterial)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(DistortionMaterial);
            else UnityEngine.Object.DestroyImmediate(DistortionMaterial);
        }
        DistortionMaterial = null;
        IsVisible = IsStable = Valid = false;
        Phase = "Disposed";
    }
}
