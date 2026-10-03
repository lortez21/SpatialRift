using System.Collections;
using UnityEngine;

/// <summary>
/// Socket + crack reaction for a later shard (purple: right socket, Crack_Purple). Follows the
/// blue CrackReveal principle on its own, correctly named objects; the blue crack is untouched.
/// Idle pulse uses the same period/phase formula as the blue crack so both pulse together.
/// </summary>
[DisallowMultipleComponent]
public sealed class PortalShardReaction : MonoBehaviour
{
    [SerializeField] GameObject crackObject;
    [SerializeField] SpriteRenderer crackRenderer;
    [SerializeField] Renderer socketRenderer;
    [SerializeField] Transform vfxAnchor;
    [SerializeField] ParticleSystem impactBurst;
    [SerializeField] LineRenderer impactRing;
    [SerializeField] PhaseAudio audioSet;
    [SerializeField, ColorUsage(false, true)] Color socketColor = new Color(.62f, .24f, 1f);
    [Header("Crack reveal (same principle as blue)")]
    [SerializeField] float preFlashDuration = .2f;
    [SerializeField] float crackRevealDuration = 2.5f;
    [SerializeField] float settleDuration = .65f;
    [SerializeField] float startReveal = -.1f;
    [SerializeField] float fullReveal = .45f;
    [SerializeField] float revealEdgeIntensity = 4f;
    [SerializeField, Range(0, 1)] float settledAlpha = .7f;
    [Header("Socket emission")]
    [SerializeField] float flashEmissionIntensity = 4f;
    [SerializeField] float settledEmissionIntensity = .2f;
    [Header("Idle pulse (matches blue)")]
    [SerializeField] float idlePulseDuration = 2f;
    [SerializeField] float idleCrackAlphaBoost = .2f;
    [SerializeField] float idleCrackBrightnessBoost = .35f;
    [SerializeField] float idleEmissionBoost = .2f;

    public bool Settled { get; private set; }
    public bool Playing => routine != null;
    public int PlayCount { get; private set; }
    public bool CrackVisible => crackObject && crackObject.activeSelf;
    public float CurrentReveal { get; private set; }

    Material crackMaterial, socketMaterial;
    Color crackBaseTint = Color.white;
    float alpha = 1, brightness = 1, ringStart = -10;
    Coroutine routine;
    bool registered;
    static readonly int RevealId = Shader.PropertyToID("_Reveal");
    static readonly int EdgeId = Shader.PropertyToID("_EdgeIntensity");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    void Awake()
    {
        Settled = false; registered = false;
        if (crackRenderer && crackRenderer.sharedMaterial)
        {
            crackMaterial = new Material(crackRenderer.sharedMaterial) { name = crackRenderer.sharedMaterial.name + " (runtime)" };
            crackRenderer.sharedMaterial = crackMaterial;
            if (crackMaterial.HasProperty(ColorId)) crackBaseTint = crackMaterial.GetColor(ColorId);
            SetReveal(startReveal); SetEdge(0);
        }
        alpha = 0; ApplyCrack();
        if (socketRenderer && socketRenderer.sharedMaterial)
        {
            socketMaterial = new Material(socketRenderer.sharedMaterial) { name = socketRenderer.sharedMaterial.name + " (runtime)" };
            socketRenderer.sharedMaterial = socketMaterial; socketMaterial.EnableKeyword("_EMISSION");
        }
        SetSocket(0);
        if (crackObject) crackObject.SetActive(false);
        if (impactRing) impactRing.enabled = false;
    }

    /// <summary>Arrival anticipation only: never reveals the crack or registers anything.</summary>
    public void SetArrivalCue(float amount) { if (!registered && isActiveAndEnabled) SetSocket(Mathf.Clamp01(amount) * .75f); }

    public void Play(PortalFramePulse framePulse)
    {
        if (registered) return;
        registered = true; PlayCount++;
        if (framePulse && vfxAnchor) framePulse.Play(vfxAnchor.position, socketColor);
        routine = StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        Settled = false;
        if (impactBurst) { impactBurst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); impactBurst.Play(); }
        ringStart = Time.time; if (impactRing) impactRing.enabled = true;
        if (audioSet && vfxAnchor) audioSet.Play(PhaseAudio.Cue.SocketResonance, vfxAnchor.position);
        if (crackMaterial && vfxAnchor) { crackMaterial.SetVector("_OriginWorld", vfxAnchor.position); crackMaterial.SetFloat("_UseSpatialReveal", 1f); }
        // 1. Socket flash.
        for (float t = 0; t < preFlashDuration; t += Time.deltaTime) { SetSocket(Mathf.Lerp(0, flashEmissionIntensity, Mathf.SmoothStep(0, 1, t / preFlashDuration))); yield return null; }
        // 2–4. Crack grows from the right socket toward the centre, approaching the blue one.
        if (crackObject) crackObject.SetActive(true);
        brightness = 1; alpha = 1; ApplyCrack(); SetReveal(startReveal); SetEdge(revealEdgeIntensity);
        for (float t = 0; t < crackRevealDuration; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0, 1, t / crackRevealDuration);
            SetReveal(Mathf.Lerp(startReveal, fullReveal, k));
            float energy = Mathf.Lerp(1f, settledEmissionIntensity / Mathf.Max(.01f, flashEmissionIntensity), Mathf.SmoothStep(0, 1, (t / crackRevealDuration) / .28f));
            SetSocket(flashEmissionIntensity * energy);
            yield return null;
        }
        SetReveal(fullReveal); brightness = 1.25f; ApplyCrack();
        if (audioSet && vfxAnchor) audioSet.Play(PhaseAudio.Cue.SuccessMotif, vfxAnchor.position);
        yield return new WaitForSeconds(.08f);
        // 5. Settles into the shared stable pulse.
        for (float t = 0; t < settleDuration; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0, 1, t / settleDuration);
            alpha = Mathf.Lerp(1, settledAlpha, k); brightness = Mathf.Lerp(1.25f, 1, k); ApplyCrack();
            SetEdge(Mathf.Lerp(revealEdgeIntensity, 0, k)); SetSocket(Mathf.Lerp(settledEmissionIntensity * 1.2f, settledEmissionIntensity, k));
            yield return null;
        }
        SetReveal(fullReveal); alpha = settledAlpha; brightness = 1; ApplyCrack(); SetEdge(0); SetSocket(settledEmissionIntensity);
        Settled = true; routine = null;
    }

    void Update()
    {
        if (impactRing && impactRing.enabled)
        {
            float t = (Time.time - ringStart) / .6f;
            if (t >= 1) impactRing.enabled = false;
            else
            {
                PhaseVisuals.Arc(impactRing, Mathf.Lerp(.05f, .42f, Mathf.SmoothStep(0, 1, t)), 1, 40);
                var c = Color.Lerp(Color.white, socketColor, t); c.a = 1 - t; impactRing.startColor = impactRing.endColor = c;
            }
        }
        if (!Settled) return;
        // Identical formula to the blue crack idle pulse → both pulse in phase.
        float pulse = .5f - .5f * Mathf.Cos(Time.time * Mathf.PI * 2f / Mathf.Max(.1f, idlePulseDuration));
        alpha = settledAlpha + pulse * idleCrackAlphaBoost; brightness = 1 + pulse * idleCrackBrightnessBoost; ApplyCrack();
        SetSocket(settledEmissionIntensity + pulse * idleEmissionBoost);
    }

    void OnEnable()
    {
        if (!registered) return;
        if (crackObject) crackObject.SetActive(true);
        SetReveal(fullReveal); SetEdge(0); Settled = true;
    }
    void OnDisable() { if (routine != null) StopCoroutine(routine); routine = null; }

    void ApplyCrack()
    {
        if (!crackMaterial || !crackMaterial.HasProperty(ColorId)) return;
        var c = crackBaseTint; c.r *= brightness; c.g *= brightness; c.b *= brightness; c.a *= Mathf.Clamp01(alpha);
        crackMaterial.SetColor(ColorId, c);
    }
    void SetReveal(float v) { CurrentReveal = v; if (crackMaterial && crackMaterial.HasProperty(RevealId)) crackMaterial.SetFloat(RevealId, v); }
    void SetEdge(float v) { if (crackMaterial && crackMaterial.HasProperty(EdgeId)) crackMaterial.SetFloat(EdgeId, v); }
    void SetSocket(float intensity) { if (socketMaterial && socketMaterial.HasProperty(EmissionId)) socketMaterial.SetColor(EmissionId, socketColor * intensity); }
    void OnDestroy() { if (crackMaterial) Destroy(crackMaterial); if (socketMaterial) Destroy(socketMaterial); }
}
