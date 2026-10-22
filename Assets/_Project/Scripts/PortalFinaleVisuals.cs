using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Reversible original-lightning choreography and inactive-panel dissolution.
/// The housing argument contains ONLY the inactive inner panel, never structural frame/sockets.
/// The final portal surface belongs exclusively to PortalFinaleAssetPresenter.</summary>
public sealed class PortalFinaleVisuals : IDisposable
{
    private sealed class HousingState
    {
        public Renderer renderer;
        public Material[] materials, replacements;
        public MaterialPropertyBlock block;
        public MaterialPropertyBlock[] slotBlocks;
        public bool enabled;
    }
    private sealed class CrackState
    {
        public SpriteRenderer renderer;
        public MaterialPropertyBlock block;
        public Material originalMaterial, presentationMaterial;
        public Color tint;
        public bool enabled;
        public int channel;
    }
    private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
    private static readonly int ClockId = Shader.PropertyToID("_Clock");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private readonly List<Material> ownedMaterials = new List<Material>();
    private readonly List<HousingState> housingStates = new List<HousingState>();
    private readonly List<CrackState> crackStates = new List<CrackState>();
    private readonly Renderer[] housing;
    private readonly SpriteRenderer[] cracks;
    private readonly Shader dissolveShader;
    private bool presentationStarted, housingApplied, disposed;

    public bool Valid { get; private set; }
    public Transform Root { get; private set; }
    // Kept for tooling compatibility; no generated portal surface exists.
    public Renderer SurfaceRenderer => null;
    public int OwnedMaterialCount => ownedMaterials.Count;
    public int OwnedMeshCount => 0;

    public PortalFinaleVisuals(Transform parent, Vector3 centerLocal, Vector2 apertureSize,
        Transform[] anchors, Renderer[] housing, SpriteRenderer[] cracks)
    {
        this.housing = housing ?? new Renderer[0];
        this.cracks = cracks ?? new SpriteRenderer[0];
        dissolveShader = Resources.Load<Shader>("PortalFinale/FrameDissolve");
        if (!parent || !dissolveShader || !dissolveShader.isSupported) return;
        var rootObject = new GameObject("PortalFinale_RuntimeVisuals") { hideFlags = HideFlags.DontSave };
        Root = rootObject.transform;
        Root.SetParent(parent, false);
        Root.localPosition = centerLocal;
        Valid = true;
    }

    public void Evaluate(float convergence, float opening, float dissolution, float clock)
    {
        if (!Valid || disposed || !Root) return;
        convergence = Mathf.Clamp01(convergence);
        opening = Mathf.Clamp01(opening);
        dissolution = Mathf.Clamp01(dissolution);
        if (!presentationStarted && (convergence > 0 || opening > 0 || dissolution > 0))
        {
            CaptureOriginals();
            presentationStarted = true;
        }
        if (!presentationStarted) return;
        if (!housingApplied && dissolution > 0)
        {
            foreach (var state in housingStates)
            {
                if (!state.renderer) continue;
                state.renderer.SetPropertyBlock(null);
                for (int slot = 0; slot < state.replacements.Length; slot++)
                    state.renderer.SetPropertyBlock(null, slot);
                state.renderer.sharedMaterials = state.replacements;
            }
            housingApplied = true;
        }
        foreach (var state in housingStates)
        {
            if (!state.renderer) continue;
            foreach (var material in state.replacements)
            {
                if (!material) continue;
                material.SetFloat(DissolveId, dissolution);
                material.SetFloat(ClockId, clock);
            }
            state.renderer.enabled = state.enabled && dissolution < .9999f;
        }

        // Sequential blue/purple/red responses become a synchronized inward surge.
        // Preserve the original branch textures and completed reveal; no new wire effects.
        float pull = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.45f, 2.8f, clock));
        float opacity = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(2.6f, 4.4f, clock));
        foreach (var state in crackStates)
        {
            if (!state.renderer) continue;
            float beat = Mathf.Exp(-Mathf.Pow((clock - (.35f + state.channel * .32f)) / .16f, 2));
            float joined = Mathf.Exp(-Mathf.Pow((clock - 2.1f) / .32f, 2));
            Color color = state.tint;
            float gain = 1 + beat * .45f + joined * .38f;
            color.r *= gain; color.g *= gain; color.b *= gain;
            color.a *= opacity;
            // Keep SpriteRenderer's native per-draw texture/flip/instancing data intact.
            // Avoid switching the sprite to a custom per-renderer override path in XR.
            // Each channel owns one disposable material instead; idle shard controllers
            // keep updating their original material, ready for cancellation/restoration.
            var material = state.presentationMaterial;
            material.SetColor(ColorId, color);
            material.SetFloat("_FinalePull", pull);
            material.SetFloat("_FinaleClock", clock);
            material.SetFloat("_FinalePhase", state.channel);
            material.SetVector("_FinaleCenter", Root.position);
            material.SetVector("_FinaleRight", Root.right);
            material.SetVector("_FinaleUp", Root.up);
            state.renderer.enabled = state.enabled && opacity > .001f;
        }
    }

    private void CaptureOriginals()
    {
        var unique = new HashSet<Renderer>();
        foreach (var renderer in housing)
        {
            if (!renderer || !unique.Add(renderer) || renderer is SpriteRenderer) continue;
            var state = new HousingState { renderer = renderer, materials = renderer.sharedMaterials,
                enabled = renderer.enabled, block = new MaterialPropertyBlock() };
            renderer.GetPropertyBlock(state.block);
            state.slotBlocks = new MaterialPropertyBlock[state.materials.Length];
            state.replacements = new Material[state.materials.Length];
            for (int slot = 0; slot < state.materials.Length; slot++)
            {
                state.slotBlocks[slot] = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(state.slotBlocks[slot], slot);
                var original = state.materials[slot];
                if (!original) continue;
                var material = new Material(dissolveShader) { name = original.name + "_FinaleDissolve", hideFlags = HideFlags.DontSave };
                ownedMaterials.Add(material);
                material.SetColor("_BaseColor", original.HasProperty("_BaseColor") ? original.GetColor("_BaseColor")
                    : original.HasProperty("_Color") ? original.GetColor("_Color") : Color.gray);
                material.SetFloat("_Metallic", original.HasProperty("_Metallic") ? original.GetFloat("_Metallic") : 0);
                material.SetFloat("_Smoothness", original.HasProperty("_Smoothness") ? original.GetFloat("_Smoothness")
                    : original.HasProperty("_Glossiness") ? original.GetFloat("_Glossiness") : .35f);
                string map = original.HasProperty("_BaseMap") ? "_BaseMap" : original.HasProperty("_MainTex") ? "_MainTex" : null;
                if (map != null && original.GetTexture(map))
                {
                    material.SetTexture("_BaseMap", original.GetTexture(map));
                    material.SetTextureScale("_BaseMap", original.GetTextureScale(map));
                    material.SetTextureOffset("_BaseMap", original.GetTextureOffset(map));
                }
                material.SetColor("_EmissionColor", original.HasProperty("_EmissionColor") ? original.GetColor("_EmissionColor") : Color.black);
                material.SetVector("_PortalCenter", Root.position);
                state.replacements[slot] = material;
            }
            housingStates.Add(state);
        }
        for (int channel = 0; channel < cracks.Length; channel++)
        {
            var renderer = cracks[channel];
            if (!renderer || !unique.Add(renderer)) continue;
            var state = new CrackState { renderer = renderer, enabled = renderer.enabled, channel = channel,
                block = new MaterialPropertyBlock(), originalMaterial = renderer.sharedMaterial };
            renderer.GetPropertyBlock(state.block);
            var material = renderer.sharedMaterial;
            state.tint = state.block.HasProperty(ColorId) ? state.block.GetColor(ColorId)
                : material && material.HasProperty(ColorId) ? material.GetColor(ColorId) : Color.white;
            state.presentationMaterial = new Material(material)
                { name = material.name + "_FinaleChannel", hideFlags = HideFlags.DontSave };
            ownedMaterials.Add(state.presentationMaterial);
            renderer.sharedMaterial = state.presentationMaterial;
            crackStates.Add(state);
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (var state in housingStates)
        {
            if (!state.renderer) continue;
            state.renderer.sharedMaterials = state.materials;
            state.renderer.enabled = state.enabled;
            state.renderer.SetPropertyBlock(state.block.isEmpty ? null : state.block);
            for (int slot = 0; slot < state.slotBlocks.Length; slot++)
                state.renderer.SetPropertyBlock(state.slotBlocks[slot].isEmpty ? null : state.slotBlocks[slot], slot);
        }
        foreach (var state in crackStates)
        {
            if (!state.renderer) continue;
            state.renderer.sharedMaterial = state.originalMaterial;
            state.renderer.enabled = state.enabled;
            state.renderer.SetPropertyBlock(state.block.isEmpty ? null : state.block);
        }
        if (Root) DestroyOwned(Root.gameObject);
        foreach (var material in ownedMaterials) if (material) DestroyOwned(material);
        ownedMaterials.Clear(); housingStates.Clear(); crackStates.Clear();
        Root = null; Valid = false;
    }
    private static void DestroyOwned(UnityEngine.Object target)
    {
        if (Application.isPlaying) UnityEngine.Object.Destroy(target);
        else UnityEngine.Object.DestroyImmediate(target);
    }
}
