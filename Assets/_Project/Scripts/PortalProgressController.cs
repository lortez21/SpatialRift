using System.Collections;
using UnityEngine;

public partial class PortalProgressController : MonoBehaviour
{
    public enum ShardId { Blue, Purple, Red }
    [Header("Progress (future shards stay disabled until implemented)")]
    [SerializeField] private GameObject inactivePortal;
    [SerializeField] private GameObject activePortal;
    [SerializeField] private PortalFramePulse framePulse;
    [SerializeField] private Transform blueVfxAnchor;
    [SerializeField] private ParticleSystem socketBurst;
    [SerializeField] private int supportedShardMask = 1;
    private int registeredMask;
    private Coroutine reaction;
    private bool settled;
    public int Count => ((registeredMask & 1) != 0 ? 1 : 0) + ((registeredMask & 2) != 0 ? 1 : 0) + ((registeredMask & 4) != 0 ? 1 : 0);
    public bool CanActivate => Count == 3 && !IsActive;
    public bool IsActive { get; private set; }
    public bool IsSettled => settled;
    public bool CrackVisible => blueCrackObject && blueCrackObject.activeSelf;
    public bool ActivePortalVisible => activePortal && activePortal.activeSelf;
    public event System.Action<int> ProgressChanged;
    [Header("Blue Shard")]
    [SerializeField] private GameObject blueCrackObject;
    [SerializeField] private SpriteRenderer blueCrackRenderer;
    [SerializeField] private Light blueSocketLight;
    [SerializeField] private MeshRenderer blueSocketRenderer;

    [Header("Crack Reveal")]
    [SerializeField] private float preFlashDuration = 0.2f;
    [SerializeField] private float crackRevealDuration = 2.5f;
    [SerializeField] private float settleDuration = 0.65f;

    [SerializeField] private float startReveal = -0.1f;
    [SerializeField] private float fullReveal = 0.45f;
    [SerializeField] private float revealEdgeIntensity = 4f;

    [SerializeField, Range(0f, 1f)]
    private float settledAlpha = 0.7f;

    [Header("Socket Light")]
    [SerializeField] private float flashLightIntensity = 5f;
    [SerializeField] private float settledLightIntensity = 0.15f;

    [Header("Socket Emission")]
    [ColorUsage(false, true)]
    [SerializeField] private Color socketEmissionColor =
        new Color(0f, 0.75f, 1f, 1f);

    [SerializeField] private float flashEmissionIntensity = 4f;
    [SerializeField] private float settledEmissionIntensity = 0.2f;

    [Header("Idle Energy Pulse")]
    [SerializeField] private float idlePulseDuration = 2f;
    [SerializeField] private float idleCrackAlphaBoost = 0.2f;
    [SerializeField] private float idleCrackBrightnessBoost = 0.35f;
    [SerializeField] private float idleLightBoost = 0.12f;
    [SerializeField] private float idleEmissionBoost = 0.2f;

    private static readonly int RevealId =
        Shader.PropertyToID("_Reveal");

    private static readonly int EdgeIntensityId =
        Shader.PropertyToID("_EdgeIntensity");

    private static readonly int TintId =
        Shader.PropertyToID("_Tint");

    private static readonly int ColorId =
        Shader.PropertyToID("_Color");

    private static readonly int BaseColorId =
        Shader.PropertyToID("_BaseColor");

    private Material crackMaterial;
    private Material socketMaterial;

    private Color crackRendererBaseColor = Color.white;
    private Color crackMaterialBaseTint = Color.white;

    private int crackTintPropertyId = -1;

    private float currentCrackAlpha = 1f;
    private float currentCrackBrightness = 1f;

    private bool blueShardRegistered;

    private void Awake()
    {
        registeredMask = 0;
        armedMask = 0;
        IsActive = false;
        if (activePortal) activePortal.SetActive(false);
        if (inactivePortal) inactivePortal.SetActive(true);
        PrepareCrack();
        PrepareSocket();

        if (blueCrackObject != null)
            blueCrackObject.SetActive(false);
    }

    private void PrepareCrack()
    {
        if (blueCrackRenderer == null)
            return;

        crackRendererBaseColor = blueCrackRenderer.color;

        if (blueCrackRenderer.sharedMaterial != null)
        {
            crackMaterial =
                new Material(blueCrackRenderer.sharedMaterial);

            blueCrackRenderer.sharedMaterial = crackMaterial;

            FindCrackTintProperty();

            SetCrackReveal(startReveal);
            SetCrackEdge(0f);
        }

        currentCrackBrightness = 1f;
        SetCrackAlpha(0f);
    }

    private void FindCrackTintProperty()
    {
        if (crackMaterial == null)
            return;

        if (crackMaterial.HasProperty(TintId))
        {
            crackTintPropertyId = TintId;
        }
        else if (crackMaterial.HasProperty(ColorId))
        {
            crackTintPropertyId = ColorId;
        }
        else if (crackMaterial.HasProperty(BaseColorId))
        {
            crackTintPropertyId = BaseColorId;
        }

        if (crackTintPropertyId != -1)
        {
            crackMaterialBaseTint =
                crackMaterial.GetColor(crackTintPropertyId);
        }
    }

    private void PrepareSocket()
    {
        SetSocketLight(0f);

        if (blueSocketRenderer == null ||
            blueSocketRenderer.sharedMaterial == null)
        {
            return;
        }

        socketMaterial =
            new Material(blueSocketRenderer.sharedMaterial);

        blueSocketRenderer.sharedMaterial = socketMaterial;
        socketMaterial.EnableKeyword("_EMISSION");

        SetSocketEmission(0f);
    }

    public void RegisterBlueShard()
    {
        TryRegisterShard(ShardId.Blue);
    }

    // Arrival anticipation never grants a shard, reveals the crack or opens the portal.
    public void SetBlueArrivalCue(float amount)
    {
        if (blueShardRegistered || !isActiveAndEnabled) return;
        SetSocketEmission(Mathf.Clamp01(amount) * .75f);
    }

    public bool TryRegisterShard(ShardId id)
    {
        int index = (int)id;
        if (index < 0 || index > 2 || !isActiveAndEnabled) return false;
        int bit = 1 << index;
        if ((supportedShardMask & bit) == 0 || (registeredMask & bit) != 0) return false;
        // Later colours need their own completed arrival and the previous colour (blue → purple → red).
        if (id != ShardId.Blue && !LaterShardAllowed(bit)) return false;
        registeredMask |= bit;
        if (id == ShardId.Blue)
        {
            blueShardRegistered = true;
            reaction = StartCoroutine(PlayBlueShardReaction());
        }
        else PlayLaterShardReaction(id);
        ProgressChanged?.Invoke(Count);
        return true;
    }

    // Separate explicit player action; registration never opens the final portal.
    public bool TryActivatePortal()
    {
        if (!CanActivate || !activePortal) return false;
        IsActive = true;
        activePortal.SetActive(true);
        if (inactivePortal) inactivePortal.SetActive(false);
        return true;
    }

    private IEnumerator PlayBlueShardReaction()
    {
        settled = false;
        if (framePulse && blueVfxAnchor) framePulse.Play(blueVfxAnchor.position, socketEmissionColor);
        if (socketBurst) socketBurst.Play();
        if (crackMaterial && blueVfxAnchor)
        {
            crackMaterial.SetVector("_OriginWorld", blueVfxAnchor.position);
            crackMaterial.SetFloat("_UseSpatialReveal", 1f);
        }
        // 1. Гнездо набирает энергию
        float timer = 0f;
        float duration = Mathf.Max(0.01f, preFlashDuration);

        while (timer < duration)
        {
            timer += Time.deltaTime;

            float t = Mathf.Clamp01(timer / duration);
            float smoothT = Mathf.SmoothStep(0f, 1f, t);

            SetSocketLight(
                Mathf.Lerp(
                    0f,
                    flashLightIntensity,
                    smoothT));

            SetSocketEmission(
                Mathf.Lerp(
                    0f,
                    flashEmissionIntensity,
                    smoothT));

            yield return null;
        }

        // 2. Включаем трещину
        if (blueCrackObject != null)
            blueCrackObject.SetActive(true);

        SetCrackBrightness(1f);
        SetCrackAlpha(1f);
        SetCrackReveal(startReveal);
        SetCrackEdge(revealEdgeIntensity);

        // 3. Трещина собирается из фрагментов
        timer = 0f;
        duration = Mathf.Max(0.01f, crackRevealDuration);

        while (timer < duration)
        {
            timer += Time.deltaTime;

            float t = Mathf.Clamp01(timer / duration);
            float smoothT = Mathf.SmoothStep(0f, 1f, t);

            SetCrackReveal(
                Mathf.Lerp(
                    startReveal,
                    fullReveal,
                    smoothT));

            float energyPulse = Mathf.Lerp(1f, settledEmissionIntensity / Mathf.Max(0.01f, flashEmissionIntensity), Mathf.SmoothStep(0, 1, t / 0.28f));

            SetSocketLight(
                flashLightIntensity * energyPulse);

            SetSocketEmission(
                flashEmissionIntensity * energyPulse);

            yield return null;
        }

        // 4. Короткий финальный разряд
        SetCrackReveal(fullReveal);
        SetCrackAlpha(1f);
        SetCrackBrightness(1.25f);
        SetCrackEdge(revealEdgeIntensity);

        SetSocketLight(settledLightIntensity);
        SetSocketEmission(settledEmissionIntensity * 1.2f);

        yield return new WaitForSeconds(0.08f);

        // 5. Энергия успокаивается
        timer = 0f;
        duration = Mathf.Max(0.01f, settleDuration);

        while (timer < duration)
        {
            timer += Time.deltaTime;

            float t = Mathf.Clamp01(timer / duration);
            float smoothT = Mathf.SmoothStep(0f, 1f, t);

            SetCrackAlpha(
                Mathf.Lerp(
                    1f,
                    settledAlpha,
                    smoothT));

            SetCrackBrightness(
                Mathf.Lerp(
                    1.25f,
                    1f,
                    smoothT));

            SetCrackEdge(
                Mathf.Lerp(
                    revealEdgeIntensity,
                    0f,
                    smoothT));

            SetSocketLight(
                Mathf.Lerp(
                    settledLightIntensity,
                    settledLightIntensity,
                    smoothT));

            SetSocketEmission(
                Mathf.Lerp(
                    settledEmissionIntensity * 1.2f,
                    settledEmissionIntensity,
                    smoothT));

            yield return null;
        }

        SetCrackReveal(fullReveal);
        SetCrackAlpha(settledAlpha);
        SetCrackBrightness(1f);
        SetCrackEdge(0f);

        SetSocketLight(settledLightIntensity);
        SetSocketEmission(settledEmissionIntensity);

        settled = true;
        reaction = null;
    }

    private void Update()
    {
        if (!settled) return;
        float pulse = 0.5f - 0.5f * Mathf.Cos(Time.time * Mathf.PI * 2f / Mathf.Max(0.1f, idlePulseDuration));
        SetCrackAlpha(settledAlpha + pulse * idleCrackAlphaBoost);
        SetCrackBrightness(1f + pulse * idleCrackBrightnessBoost);
        SetSocketEmission(settledEmissionIntensity + pulse * idleEmissionBoost);
    }

    private void OnDisable()
    {
        if (reaction != null) StopCoroutine(reaction);
        reaction = null;
    }

    private void OnEnable()
    {
        if (!blueShardRegistered) return;
        if (blueCrackObject) blueCrackObject.SetActive(true);
        SetCrackReveal(fullReveal);
        SetCrackEdge(0f);
        settled = true;
    }

    private IEnumerator IdleBlueEnergyPulse()
    {
        float elapsed = 0f;
        float duration = Mathf.Max(0.1f, idlePulseDuration);

        while (true)
        {
            elapsed += Time.deltaTime;

            float phase =
                (elapsed % duration) / duration;

            float pulse =
                0.5f -
                0.5f *
                Mathf.Cos(phase * Mathf.PI * 2f);

            SetCrackAlpha(
                Mathf.Clamp01(
                    settledAlpha +
                    pulse * idleCrackAlphaBoost));

            SetCrackBrightness(
                1f +
                pulse * idleCrackBrightnessBoost);

            SetSocketLight(
                settledLightIntensity +
                pulse * idleLightBoost);

            SetSocketEmission(
                settledEmissionIntensity +
                pulse * idleEmissionBoost);

            yield return null;
        }
    }

    private void SetCrackAlpha(float alpha)
    {
        currentCrackAlpha = Mathf.Clamp01(alpha);
        ApplyCrackVisual();
    }

    private void SetCrackBrightness(float brightness)
    {
        currentCrackBrightness = Mathf.Max(0f, brightness);
        ApplyCrackVisual();
    }

    private void ApplyCrackVisual()
    {
        if (blueCrackRenderer != null)
        {
            Color rendererColor = crackRendererBaseColor;

            // Если материал имеет Tint, прозрачностью управляет материал.
            // Иначе используем обычный цвет SpriteRenderer.
            rendererColor.a =
                crackTintPropertyId == -1
                    ? currentCrackAlpha
                    : crackRendererBaseColor.a;

            blueCrackRenderer.color = rendererColor;
        }

        if (crackMaterial == null ||
            crackTintPropertyId == -1)
        {
            return;
        }

        Color tint = crackMaterialBaseTint;

        tint.r *= currentCrackBrightness;
        tint.g *= currentCrackBrightness;
        tint.b *= currentCrackBrightness;
        tint.a *= currentCrackAlpha;

        crackMaterial.SetColor(
            crackTintPropertyId,
            tint);
    }

    private void SetCrackReveal(float value)
    {
        if (crackMaterial == null ||
            !crackMaterial.HasProperty(RevealId))
        {
            return;
        }

        crackMaterial.SetFloat(RevealId, value);
    }

    private void SetCrackEdge(float value)
    {
        if (crackMaterial == null ||
            !crackMaterial.HasProperty(EdgeIntensityId))
        {
            return;
        }

        crackMaterial.SetFloat(
            EdgeIntensityId,
            value);
    }

    private void SetSocketLight(float intensity)
    {
        if (blueSocketLight == null)
            return;

        blueSocketLight.intensity = intensity;
        blueSocketLight.enabled = intensity > 0.001f;
    }

    private void SetSocketEmission(float intensity)
    {
        if (socketMaterial == null ||
            !socketMaterial.HasProperty("_EmissionColor"))
        {
            return;
        }

        socketMaterial.SetColor(
            "_EmissionColor",
            socketEmissionColor * intensity);
    }

    private void OnDestroy()
    {
        if (crackMaterial != null)
            Destroy(crackMaterial);

        if (socketMaterial != null)
            Destroy(socketMaterial);
    }
}
