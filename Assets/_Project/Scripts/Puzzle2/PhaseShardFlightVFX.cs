using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Generic shard flight presentation (purple / red), configured by colour. Bounded transparency:
/// one trail, one route pulse line, one palm ring, one landing ring, ≤40 particles.
/// Never owns camera or gameplay state. Its root lives outside the shard (not under LabRoot).
/// </summary>
[DisallowMultipleComponent]
public sealed class PhaseShardFlightVFX : MonoBehaviour
{
    public Material energyMaterial;
    public Transform effectsParent;
    [ColorUsage(false, true)] public Color color = new Color(.62f, .24f, 1f);
    public Color coreColor = new Color(1f, .88f, 1f);

    Transform root;
    TrailRenderer trail;
    LineRenderer signal, halo, landingRing;
    ParticleSystem sparks;
    MeshRenderer body;
    float nextSpark, ringStart = -10, fadeAt = -1;
    bool flying;
    Vector3 ringCenter, ringNormal;
    public bool TrailEmitting => trail && trail.emitting;
    public bool SignalVisible => signal && signal.enabled;
    public int ParticleCount => sparks ? sparks.particleCount : 0;
    public bool EffectsIdle => !flying && !TrailEmitting && !SignalVisible && (!halo || !halo.enabled) && (!landingRing || !landingRing.enabled);
    public int LaunchCount { get; private set; }
    public int LandingCount { get; private set; }
    public const int MaxParticles = 40;
    Vector3 Center => body ? body.bounds.center : transform.position;

    void Build()
    {
        if (root) return;
        body = GetComponentInChildren<MeshRenderer>();
        root = new GameObject("Purple shard flight presentation").transform;
        if (effectsParent) root.SetParent(effectsParent, false);
        root.position = Center;
        trail = root.gameObject.AddComponent<TrailRenderer>();
        trail.sharedMaterial = energyMaterial; trail.time = .45f; trail.minVertexDistance = .03f;
        trail.widthCurve = new AnimationCurve(new Keyframe(0, .034f), new Keyframe(.25f, .02f), new Keyframe(1, 0));
        trail.colorGradient = new Gradient
        {
            colorKeys = new[] { new GradientColorKey(coreColor, 0), new GradientColorKey(color, .3f), new GradientColorKey(color * .5f, 1) },
            alphaKeys = new[] { new GradientAlphaKey(.9f, 0), new GradientAlphaKey(.45f, .4f), new GradientAlphaKey(0, 1) }
        };
        trail.numCapVertices = 2; trail.numCornerVertices = 2; trail.emitting = false;
        trail.shadowCastingMode = ShadowCastingMode.Off; trail.receiveShadows = false;
        signal = PhaseVisuals.Line("Route pulse", root, energyMaterial, .011f); signal.useWorldSpace = true; signal.enabled = false; signal.positionCount = 24;
        signal.startColor = new Color(color.r, color.g, color.b, 0); signal.endColor = new Color(coreColor.r, coreColor.g, coreColor.b, .75f);
        halo = PhaseVisuals.Line("Palm charge ring", root, energyMaterial, .005f); PhaseVisuals.Arc(halo, .085f, 1); halo.enabled = false;
        halo.transform.localRotation = Quaternion.Euler(90, 0, 0);
        landingRing = PhaseVisuals.Line("Landing ring", root, energyMaterial, .008f); landingRing.useWorldSpace = false; landingRing.enabled = false;
        sparks = PhaseVisuals.Particles(root, energyMaterial, MaxParticles);
        var r = sparks.GetComponent<ParticleSystemRenderer>(); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
    }

    public void Begin()
    {
        Build(); ResetEffects(); root.position = Center; halo.enabled = true; nextSpark = 0;
    }

    public void Charge(float t)
    {
        Build(); halo.enabled = true; halo.transform.localScale = Vector3.one * Mathf.Lerp(.6f, 1.2f, t);
        var c = Color.Lerp(color, coreColor, t * .5f); c.a = .25f + .55f * t; halo.startColor = halo.endColor = c;
        Emit(1, .07f, .3f + t * .4f);
    }

    public void Signal(Vector3[] route, int count, float progress)
    {
        halo.enabled = false; signal.enabled = true;
        Vector3 offset = Center - transform.position;
        for (int i = 0; i < 24; i++)
        {
            float f = Mathf.Clamp01(progress * 1.2f - .2f + i / 23f * .2f) * (count - 1);
            int n = Mathf.Min(count - 2, Mathf.FloorToInt(f));
            signal.SetPosition(i, Vector3.Lerp(route[n], route[n + 1], f - n) + offset);
        }
    }

    public void StartFlight()
    {
        signal.enabled = false; halo.enabled = false; trail.Clear(); trail.emitting = true; flying = true; LaunchCount++;
    }

    /// <summary>progress 0..1 of the main flight; nearPortal 0..1 boosts glow toward the socket.</summary>
    public void Flight(float progress, float nearPortal)
    {
        trail.time = Mathf.Lerp(.5f, .32f, progress);
        trail.widthMultiplier = 1f + nearPortal * .6f;
        Emit(nearPortal > .5f ? 2 : 1, .04f, .6f + nearPortal * .4f);
    }

    public void Approach() { trail.emitting = true; trail.widthMultiplier = 1.5f; }

    public void Land(Vector3 at, Vector3 normal)
    {
        LandingCount++; trail.emitting = false; flying = false;
        PhaseVisuals.Burst(sparks, at, Color.Lerp(color, coreColor, .4f), 16);
        ringCenter = at; ringNormal = normal.sqrMagnitude > .01f ? normal.normalized : Vector3.forward; ringStart = Time.time;
        landingRing.enabled = true; fadeAt = Time.time + .9f;
    }

    void Emit(int count, float radius, float brightness)
    {
        if (Time.time < nextSpark) return; nextSpark = Time.time + .06f;
        var c = color * brightness; c.a = .8f;
        for (int i = 0; i < count; i++) sparks.Emit(new ParticleSystem.EmitParams { position = Center + Random.insideUnitSphere * radius, velocity = Random.insideUnitSphere * .08f, startLifetime = .35f, startSize = Random.Range(.004f, .01f), startColor = c }, 1);
    }

    void LateUpdate()
    {
        if (!root) return;
        if (flying || trail.emitting) root.position = Center;
        if (landingRing && landingRing.enabled)
        {
            float t = (Time.time - ringStart) / .55f;
            if (t >= 1) landingRing.enabled = false;
            else
            {
                landingRing.transform.SetPositionAndRotation(ringCenter, Quaternion.LookRotation(ringNormal));
                PhaseVisuals.Arc(landingRing, Mathf.Lerp(.04f, .38f, Mathf.SmoothStep(0, 1, t)), 1, 40);
                var c = Color.Lerp(coreColor, color, t); c.a = 1 - t; landingRing.startColor = landingRing.endColor = c;
            }
        }
        if (fadeAt >= 0 && Time.time >= fadeAt) { trail.Clear(); sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); fadeAt = -1; }
    }

    public void ResetEffects()
    {
        flying = false; fadeAt = -1;
        if (trail) { trail.emitting = false; trail.Clear(); trail.widthMultiplier = 1; }
        if (signal) signal.enabled = false; if (halo) halo.enabled = false; if (landingRing) landingRing.enabled = false;
        if (sparks) sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }
    void OnDisable() => ResetEffects();
    void OnDestroy() { if (root) Destroy(root.gameObject); }
}
