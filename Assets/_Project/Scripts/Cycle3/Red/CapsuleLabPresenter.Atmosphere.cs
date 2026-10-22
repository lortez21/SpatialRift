using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class CapsuleLabPresenter
{
    // One renderer, one owned material and a hard particle budget. The release coroutine remains
    // responsible for timing/rate; this module only changes the appearance of its existing emissions.
    const int CapsuleVaporLimit = 96;
    Material capsuleVaporMaterial;

    void BuildCapsuleAtmosphere()
    {
        if (smoke || !installation) return;
        var shader = Resources.Load<Shader>("Cycle3/CapsuleVapor");
        if (shader && shader.isSupported)
        {
            capsuleVaporMaterial = new Material(shader) { name = "Capsule cold vapor (runtime owned)" };
        }
        else
        {
            // A textured particle material is a safe fallback. Never fall back to an opaque,
            // textureless quad (the old cold-smoke asset could otherwise produce white rectangles).
            Material source = kit ? kit.smoke : null;
            Texture texture = source && source.HasProperty("_BaseMap") ? source.GetTexture("_BaseMap") : null;
            if (!texture && source && source.HasProperty("_MainTex")) texture = source.GetTexture("_MainTex");
            if (!source || !source.shader || !source.shader.isSupported || !texture)
            {
                Debug.LogWarning("[CapsulePresenter] Cold-vapor shader unavailable and no textured smoke fallback; vapor omitted.");
                return;
            }
            capsuleVaporMaterial = new Material(source) { name = "Capsule cold vapor fallback (runtime owned)" };
            if (capsuleVaporMaterial.HasProperty("_Surface")) capsuleVaporMaterial.SetFloat("_Surface", 1);
            if (capsuleVaporMaterial.HasProperty("_SrcBlend")) capsuleVaporMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (capsuleVaporMaterial.HasProperty("_DstBlend")) capsuleVaporMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (capsuleVaporMaterial.HasProperty("_ZWrite")) capsuleVaporMaterial.SetFloat("_ZWrite", 0);
            if (capsuleVaporMaterial.HasProperty("_BaseColor")) capsuleVaporMaterial.SetColor("_BaseColor", Color.white);
            if (capsuleVaporMaterial.HasProperty("_Color")) capsuleVaporMaterial.SetColor("_Color", Color.white);
            capsuleVaporMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            capsuleVaporMaterial.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            capsuleVaporMaterial.SetOverrideTag("RenderType", "Transparent");
            Debug.LogWarning("[CapsulePresenter] Procedural cold-vapor shader unavailable; using the textured smoke fallback.");
        }
        capsuleVaporMaterial.renderQueue = (int)RenderQueue.Transparent;
        smoke = PhaseVisuals.Particles(installation, capsuleVaporMaterial, CapsuleVaporLimit);
        smoke.name = "VentSmoke (runtime, cold pressure wisps, limited)";

        var main = smoke.main;
        main.maxParticles = CapsuleVaporLimit;
        main.startLifetime = 1.2f;
        main.gravityModifier = .032f;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.scalingMode = ParticleSystemScalingMode.Shape;

        var renderer = smoke.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.lengthScale = 1.65f;
        renderer.velocityScale = .16f;
        renderer.cameraVelocityScale = 0f;
        renderer.sortMode = ParticleSystemSortMode.Distance;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

        var color = smoke.colorOverLifetime;
        color.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(new Color(.78f, .82f, .85f), 0), new GradientColorKey(new Color(.59f, .65f, .70f), 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.85f, .10f), new GradientAlphaKey(.46f, .40f), new GradientAlphaKey(.13f, .72f), new GradientAlphaKey(0, 1) });
        color.color = gradient;

        // The exit is a pencil-thin pressurised stream. Only the ageing tail spreads into vapor.
        var size = smoke.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0, .20f), new Keyframe(.13f, .60f), new Keyframe(.45f, 1.75f), new Keyframe(1, 3.2f)));
        var noise = smoke.noise;
        noise.enabled = true;
        noise.strength = .027f;
        noise.frequency = 1.4f;
        noise.scrollSpeed = .19f;
        noise.octaveCount = 1;
        noise.quality = ParticleSystemNoiseQuality.Low;
        var limit = smoke.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.limit = .48f;
        limit.dampen = .08f;

        // World simulation avoids a moving plume following the carriage. Parenting is deliberately
        // inside LabRoot: LabPhaseDissolve disables ParticleSystemRenderer at the start of a shift,
        // leaves particles ageing while hidden, and restores its original enabled state on return.
    }

    void EmitCapsuleVapor(Transform valve, int count)
    {
        if (!smoke || !valve || LabHidden || count <= 0) return;
        int available = Mathf.Min(count, CapsuleVaporLimit - smoke.particleCount);
        for (int i = 0; i < available; i++)
        {
            var direction = (valve.up + UnityEngine.Random.insideUnitSphere * .065f).normalized;
            var emitted = new ParticleSystem.EmitParams
            {
                position = valve.position + direction * .012f,
                velocity = direction * UnityEngine.Random.Range(.40f, .60f),
                startLifetime = UnityEngine.Random.Range(.95f, 1.40f),
                startSize = UnityEngine.Random.Range(.060f, .086f),
                // RGB is neutral/cold, not additive cyan. The lifetime gradient owns the fade.
                startColor = new Color(1f, 1f, 1f, UnityEngine.Random.Range(.25f, .34f)),
                rotation = 0f
            };
            smoke.Emit(emitted, 1);
        }
        SmokeParticlePeak = Mathf.Max(SmokeParticlePeak, smoke.particleCount);
    }

    void DisposeCapsuleAtmosphere()
    {
        if (smoke) Destroy(smoke.gameObject);
        smoke = null;
        if (capsuleVaporMaterial) Destroy(capsuleVaporMaterial);
        capsuleVaporMaterial = null;
    }
}
