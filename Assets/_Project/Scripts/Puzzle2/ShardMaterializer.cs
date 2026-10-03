using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Reusable shard materializer (cycles 2 and 3): projector on → hologram forms → stabilizes →
/// the physical crystal grows inside it → hologram yields → projector off → shard grabbable.
/// The hologram copies the physical mesh children (same centre, rotation, final size), so there
/// is no position jump and no scale overshoot. Does not touch the blue RingPuzzleController.
/// </summary>
[DisallowMultipleComponent]
public sealed class ShardMaterializer : MonoBehaviour
{
    public enum Phase { Idle, ProjectorOn, Forming, Stabilizing, Revealing, ProjectorOff, Done }
    public GameObject projector;
    public Renderer[] projectorBeams = new Renderer[0];
    public Transform[] projectorRings = new Transform[0];
    public GameObject hologram;
    public GameObject physical;
    public PhaseShardSequence sequence;
    public PhaseAudio audioSet;
    [ColorUsage(false, true)] public Color color = new Color(.62f, .24f, 1f);
    [Min(.05f)] public float projectorOnSeconds = .55f;
    [Min(.05f)] public float formSeconds = 1.25f;
    [Min(0f)] public float stabilizeSeconds = .8f;
    [Min(.05f)] public float revealSeconds = 1.7f;
    [Min(.05f)] public float projectorOffSeconds = .55f;

    public Phase Current { get; private set; }
    public int MaterializationCount { get; private set; }
    public float MaxScaleSeen { get; private set; }
    public float CenterDrift { get; private set; }
    public bool Running => routine != null;
    public event Action Completed;

    Coroutine routine;
    MaterialPropertyBlock block;
    Renderer[] hologramRenderers;
    static readonly int HologramColor = Shader.PropertyToID("_Hologram_Color");
    static readonly int Intensity = Shader.PropertyToID("_Intensity");
    Color hologramBase;

    void Awake()
    {
        block = new MaterialPropertyBlock();
        ResetState();
    }

    public void ResetState()
    {
        if (routine != null) StopCoroutine(routine);
        routine = null; Current = Phase.Idle;
        if (projector) projector.SetActive(false);
        if (hologram) hologram.SetActive(false);
        if (physical) physical.SetActive(false);
    }

    public bool Begin()
    {
        if (Running || MaterializationCount > 0 || !physical || !hologram) return false;
        MaterializationCount++;
        routine = StartCoroutine(Run());
        return true;
    }

    IEnumerator Run()
    {
        // Same geometry source for both variants (validated: matching direct mesh children).
        ShardVisualGeometry.MatchHologram(hologram, physical);
        hologramRenderers = hologram.GetComponentsInChildren<Renderer>(true);
        var mat = hologramRenderers.Length > 0 ? hologramRenderers[0].sharedMaterial : null;
        hologramBase = mat && mat.HasProperty(HologramColor) ? mat.GetColor(HologramColor) : color;
        var physicalReveal = new ShardVisualGeometry.Reveal(physical);
        var hologramReveal = new ShardVisualGeometry.Reveal(hologram);
        Vector3 finalCenter = ShardVisualGeometry.VisibleBounds(physical).center;
        if (sequence) sequence.SetAvailable(false);

        // 1. Projector on.
        Current = Phase.ProjectorOn;
        if (projector) projector.SetActive(true);
        if (audioSet) audioSet.Play(PhaseAudio.Cue.Materialize, finalCenter);
        for (float t = 0; t < projectorOnSeconds; t += Time.deltaTime) { SetProjector(Mathf.SmoothStep(0, 1, t / projectorOnSeconds), t); yield return null; }
        SetProjector(1, 0);

        // 2. Hologram forms from its own centre (grows, flickers in).
        Current = Phase.Forming;
        hologramReveal.Set(0); hologram.SetActive(true);
        for (float t = 0; t < formSeconds; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0, 1, t / formSeconds);
            hologramReveal.Set(k);
            SetHologram(Mathf.Lerp(.2f, 1f, k) * (.75f + .25f * Mathf.PerlinNoise(t * 18f, .5f)));
            SetProjector(1, t);
            Track(hologram, finalCenter);
            yield return null;
        }
        hologramReveal.Set(1); SetHologram(1);
        Track(hologram, finalCenter, true);

        // 3. Stabilizes.
        Current = Phase.Stabilizing;
        for (float t = 0; t < stabilizeSeconds; t += Time.deltaTime) { SetHologram(.9f + .1f * Mathf.Sin(t * 9f)); SetProjector(1, t); yield return null; }

        // 4. Physical crystal grows at the hologram centre; hologram yields (fades, same size).
        Current = Phase.Revealing;
        physicalReveal.Set(0); physical.SetActive(true);
        if (sequence) sequence.SetAvailable(false);
        for (float t = 0; t < revealSeconds; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0, 1, t / revealSeconds);
            physicalReveal.Set(k);
            SetHologram(1f - Mathf.SmoothStep(.35f, 1f, k));
            SetProjector(1f - .4f * k, t);
            Track(physical, finalCenter);
            yield return null;
        }
        physicalReveal.Set(1);
        Track(physical, finalCenter, true);
        hologram.SetActive(false); hologramReveal.Set(1); SetHologram(1);

        // 5. Projector off.
        Current = Phase.ProjectorOff;
        for (float t = 0; t < projectorOffSeconds; t += Time.deltaTime) { SetProjector(.6f * (1f - t / projectorOffSeconds), t); yield return null; }
        if (projector) projector.SetActive(false);

        // 6. Grabbable.
        Current = Phase.Done; routine = null;
        if (sequence) sequence.SetAvailable(true);
        Completed?.Invoke();
    }

    MeshFilter[] trackedFilters;
    void Track(GameObject go, Vector3 finalCenter, bool measureCenter = false)
    {
        // Cheap per-frame overshoot check on cached filters; bounds centre only at checkpoints.
        if (trackedFilters == null || trackedFilters.Length == 0 || trackedFilters[0].transform.parent != go.transform)
            trackedFilters = go.GetComponentsInChildren<MeshFilter>(true);
        foreach (var f in trackedFilters) if (f) MaxScaleSeen = Mathf.Max(MaxScaleSeen, f.transform.localScale.x);
        if (!measureCenter) return;
        var b = ShardVisualGeometry.VisibleBounds(go);
        if (b.size.sqrMagnitude > 1e-8f) CenterDrift = Mathf.Max(CenterDrift, Vector3.Distance(b.center, finalCenter));
    }

    void SetHologram(float alpha)
    {
        if (hologramRenderers == null) return;
        var c = hologramBase; c.a *= Mathf.Clamp01(alpha);
        foreach (var r in hologramRenderers) { if (!r) continue; block.Clear(); block.SetColor(HologramColor, c); r.SetPropertyBlock(block); }
    }

    void SetProjector(float strength, float time)
    {
        foreach (var r in projectorBeams) { if (!r) continue; block.Clear(); block.SetFloat(Intensity, strength * (.9f + .1f * Mathf.Sin(time * 14f))); r.SetPropertyBlock(block); }
        for (int i = 0; i < projectorRings.Length; i++)
            if (projectorRings[i]) projectorRings[i].localRotation = Quaternion.Euler(0, (i % 2 == 0 ? 1 : -1) * time * 90f, 0);
    }
}
