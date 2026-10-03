using System.Collections.Generic;
using UnityEngine;

public class BlueShardIdleEffect : MonoBehaviour
{
    [Header("Hover")]
    [SerializeField] private float hoverHeight = 0.008f;
    [SerializeField] private float hoverSpeed = 0.8f;

    [Header("Rotation")]
    [SerializeField] private float rotationSpeed = 20f;

    [Header("Light pulse")]
    [SerializeField] private Light shardLight;

    [SerializeField, Range(0f, 2f)]
    private float pulseStrength = 0.6f;

    [SerializeField] private float pulseSpeed = 1.3f;

    [Header("Material pulse")]
    [SerializeField] private Renderer[] shardRenderers;

    [SerializeField, ColorUsage(true, true)]
    private Color pulseEmissionColor =
        new Color(0f, 0.65f, 1f, 1f);

    [SerializeField] private float minimumEmission = 0.6f;
    [SerializeField] private float maximumEmission = 3.5f;

    [SerializeField, Range(0f, 0.5f)]
    private float baseColorPulse = 0.18f;

    private Vector3 startLocalPosition;
    private float baseLightIntensity;
    private float effectTime;
    private bool initialized;
    private bool movementEnabled = true;
    private float activation;
    public void SetActivation(float value) => activation = Mathf.Clamp01(value);

    private readonly List<MaterialState> materialStates =
        new List<MaterialState>();

    private class MaterialState
    {
        public Material material;

        public string baseColorProperty;
        public Color originalBaseColor;

        public bool hasEmission;
        public Color originalEmissionColor;
    }

    private void Awake()
    {
        if (shardLight == null)
            shardLight = GetComponentInChildren<Light>(true);

        FindShardRenderers();
        CacheMaterials();
    }

    private void OnEnable()
    {
        startLocalPosition = transform.localPosition;
        effectTime = 0f;
        initialized = true;
        movementEnabled = true;

        if (shardLight != null)
        {
            baseLightIntensity = shardLight.intensity;
            shardLight.enabled = true;
        }
    }

    private void Update()
    {
        if (!initialized)
            return;

        effectTime += Time.deltaTime;

        if (movementEnabled)
            UpdateMovement();

        float pulse =
            (Mathf.Sin(
                effectTime *
                pulseSpeed *
                Mathf.PI *
                2f
            ) + 1f) * 0.5f;

        UpdateLightPulse(pulse);
        UpdateMaterialPulse(pulse);
    }

    public void PauseMovement()
    {
        movementEnabled = false;
    }

    public void ResumeMovementFromCurrentPosition()
    {
        startLocalPosition = transform.localPosition;
        effectTime = 0f;
        movementEnabled = true;
    }

    private void UpdateMovement()
    {
        float hoverPhase =
            effectTime *
            hoverSpeed *
            Mathf.PI *
            2f;

        float verticalOffset =
            Mathf.Sin(hoverPhase) *
            hoverHeight;

        transform.localPosition =
            startLocalPosition +
            Vector3.up * verticalOffset;

        transform.Rotate(
            Vector3.up,
            rotationSpeed * Time.deltaTime,
            Space.Self
        );
    }

    private void UpdateLightPulse(float pulse)
    {
        if (shardLight == null)
            return;

        shardLight.intensity =
            baseLightIntensity *
            Mathf.Lerp(
                1f,
                1f + pulseStrength,
                pulse
            );
    }

    private void UpdateMaterialPulse(float pulse)
    {
        float baseMultiplier = Mathf.Lerp(
            1f - baseColorPulse,
            1f + baseColorPulse,
            pulse
        );

        float emissionStrength = Mathf.Lerp(
            minimumEmission,
            maximumEmission,
            pulse
        );
        emissionStrength *= 1f + activation * 0.65f;

        foreach (MaterialState state in materialStates)
        {
            if (state.material == null)
                continue;

            if (!string.IsNullOrEmpty(state.baseColorProperty))
            {
                Color baseColor =
                    state.originalBaseColor *
                    baseMultiplier;

                baseColor.a =
                    state.originalBaseColor.a;

                state.material.SetColor(
                    state.baseColorProperty,
                    baseColor
                );
            }

            if (state.hasEmission)
            {
                Color emissionColor =
                    pulseEmissionColor *
                    emissionStrength;

                emissionColor.a = 1f;

                state.material.SetColor(
                    "_EmissionColor",
                    emissionColor
                );
            }
        }
    }

    private void FindShardRenderers()
    {
        if (
            shardRenderers != null &&
            shardRenderers.Length > 0
        )
        {
            return;
        }

        Renderer[] allRenderers =
            GetComponentsInChildren<Renderer>(true);

        List<Renderer> validRenderers =
            new List<Renderer>();

        foreach (Renderer currentRenderer in allRenderers)
        {
            if (currentRenderer is ParticleSystemRenderer)
                continue;

            validRenderers.Add(currentRenderer);
        }

        shardRenderers = validRenderers.ToArray();
    }

    private void CacheMaterials()
    {
        materialStates.Clear();

        HashSet<Material> cachedMaterials =
            new HashSet<Material>();

        foreach (Renderer shardRenderer in shardRenderers)
        {
            if (shardRenderer == null)
                continue;

            Material[] materials =
                shardRenderer.materials;

            foreach (Material material in materials)
            {
                if (
                    material == null ||
                    cachedMaterials.Contains(material)
                )
                {
                    continue;
                }

                string baseColorProperty = null;

                if (material.HasProperty("_BaseColor"))
                    baseColorProperty = "_BaseColor";
                else if (material.HasProperty("_Color"))
                    baseColorProperty = "_Color";

                bool hasEmission =
                    material.HasProperty("_EmissionColor");

                if (
                    baseColorProperty == null &&
                    !hasEmission
                )
                {
                    continue;
                }

                MaterialState state =
                    new MaterialState();

                state.material = material;
                state.baseColorProperty =
                    baseColorProperty;
                state.hasEmission = hasEmission;

                if (baseColorProperty != null)
                {
                    state.originalBaseColor =
                        material.GetColor(
                            baseColorProperty
                        );
                }

                if (hasEmission)
                {
                    state.originalEmissionColor =
                        material.GetColor(
                            "_EmissionColor"
                        );

                    material.EnableKeyword("_EMISSION");
                }

                materialStates.Add(state);
                cachedMaterials.Add(material);
            }
        }

        if (materialStates.Count == 0)
        {
            Debug.LogWarning(
                "BlueShardIdleEffect: у материалов осколка " +
                "не найдены свойства цвета или свечения."
            );
        }
    }

    private void OnDisable()
    {
        if (!initialized)
            return;

        if (movementEnabled) transform.localPosition = startLocalPosition;

        if (shardLight != null)
        {
            shardLight.intensity =
                baseLightIntensity;
        }

        RestoreMaterials();
    }

    private void RestoreMaterials()
    {
        foreach (MaterialState state in materialStates)
        {
            if (state.material == null)
                continue;

            if (!string.IsNullOrEmpty(state.baseColorProperty))
            {
                state.material.SetColor(
                    state.baseColorProperty,
                    state.originalBaseColor
                );
            }

            if (state.hasEmission)
            {
                state.material.SetColor(
                    "_EmissionColor",
                    state.originalEmissionColor
                );
            }
        }
    }

    private void OnDestroy()
    {
        foreach (var state in materialStates) if (state.material) Destroy(state.material);
        materialStates.Clear();
    }
}
