using UnityEngine;

/// <summary>
/// Visual state of the purple generator, receiver and floor cables. Presentation only:
/// never awards progress. Uses property blocks (no per-frame material instances).
/// </summary>
[DisallowMultipleComponent]
public sealed class GeneratorPresentation : MonoBehaviour
{
    [ColorUsage(false, true)] public Color color = new Color(.62f, .24f, 1f);
    public Renderer[] coreRenderers = new Renderer[0];
    public Transform[] coils = new Transform[0];
    public Renderer[] coilRenderers = new Renderer[0];
    public Renderer[] cableRenderers = new Renderer[0];
    public Renderer[] receiverEnergy = new Renderer[0];
    public LineRenderer receiverFill;
    public Light accentLight;
    public Transform pulseOrigin;
    [Min(.1f)] public float accentRange = 4.5f;
    [Min(0f)] public float accentPeak = 2.2f;

    public float Power { get; private set; }          // 0 off, .3 unstable, 1 tuned
    public float Charge { get; private set; }         // completion boost 0..1
    public float ReceiverFill { get; private set; }
    public float CoilSpeed { get; private set; }
    public int PulseCount { get; private set; }

    MaterialPropertyBlock block;
    float targetPower, pulseStart = -10, accentStart = -10, coilAngle;
    bool unstable;
    static readonly int Emission = Shader.PropertyToID("_EmissionColor");
    static readonly int PulseOriginId = Shader.PropertyToID("_PulseOrigin");
    static readonly int PulseColorId = Shader.PropertyToID("_PulseColor");
    static readonly int PulseDistanceId = Shader.PropertyToID("_PulseDistance");
    static readonly int PulseWidthId = Shader.PropertyToID("_PulseWidth");

    void Awake() { block = new MaterialPropertyBlock(); ResetState(); }

    public void ResetState()
    {
        Power = targetPower = 0; Charge = 0; ReceiverFill = 0; CoilSpeed = 0; unstable = false; pulseStart = -10; accentStart = -10;
        if (accentLight) { accentLight.enabled = false; accentLight.intensity = 0; }
        Apply(0);
    }

    public void SetMode(float power, bool flicker) { targetPower = power; unstable = flicker; }
    public void SetCharge(float value) => Charge = Mathf.Clamp01(value);
    public void SetReceiverFill(float value) => ReceiverFill = Mathf.Clamp01(value);
    public void PlayPulse() { pulseStart = Time.time; PulseCount++; }
    public void PlayAccent() { accentStart = Time.time; }

    /// <summary>Called only while the laboratory is visible (the dissolve owns renderer states in Reality).</summary>
    public void Tick(float dt)
    {
        Power = Mathf.MoveTowards(Power, targetPower, dt / .6f);
        float flicker = unstable ? .55f + .45f * Mathf.PerlinNoise(Time.time * 7f, .3f) : 1f;
        float k = Power * flicker * (1f + Charge * 3f);
        CoilSpeed = Mathf.Lerp(Power * 18f, 260f, Charge);
        coilAngle += CoilSpeed * dt;
        for (int i = 0; i < coils.Length; i++) if (coils[i]) coils[i].localRotation = Quaternion.Euler(0, (i % 2 == 0 ? 1 : -1) * coilAngle, 0);
        if (accentLight)
        {
            float a = Time.time - accentStart;
            float v = a < 0 || a > 1.4f ? 0 : (a < .25f ? a / .25f : 1f - (a - .25f) / 1.15f);
            v = Mathf.Clamp01(v) * accentPeak;
            if (accentLight.enabled != v > .01f) accentLight.enabled = v > .01f;
            accentLight.intensity = v; accentLight.range = accentRange; accentLight.color = color;
        }
        Apply(k);
    }

    void Apply(float k)
    {
        if (block == null) block = new MaterialPropertyBlock();
        float pulseDistance = Time.time - pulseStart < 1.6f ? (Time.time - pulseStart) * 6.5f : -10f;
        Vector3 origin = pulseOrigin ? pulseOrigin.position : transform.position;
        Set(coreRenderers, color * (.15f + k * 1.4f), origin, pulseDistance);
        Set(coilRenderers, color * (.08f + k * .9f), origin, pulseDistance);
        Set(cableRenderers, color * (.03f + k * .35f), origin, pulseDistance);
        Set(receiverEnergy, color * (.04f + ReceiverFill * 1.6f + Charge * .8f), origin, pulseDistance);
        if (receiverFill)
        {
            PhaseVisuals.Arc(receiverFill, .13f, ReceiverFill, 40);
            PhaseGlyphs.Tint(receiverFill, block, Color.Lerp(color, Color.white, .25f) * 1.3f);
        }
    }

    void Set(Renderer[] renderers, Color emission, Vector3 origin, float pulseDistance)
    {
        foreach (var r in renderers)
        {
            if (!r) continue;
            block.Clear();
            block.SetColor(Emission, emission);
            block.SetVector(PulseOriginId, origin);
            block.SetColor(PulseColorId, Color.Lerp(color, Color.white, .35f) * 2.2f);
            block.SetFloat(PulseDistanceId, pulseDistance);
            block.SetFloat(PulseWidthId, .35f);
            r.SetPropertyBlock(block);
        }
    }
}
