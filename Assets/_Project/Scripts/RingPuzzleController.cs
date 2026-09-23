using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class RingPuzzleController : MonoBehaviour
{
    [Header("Tomograph")]
    [SerializeField] private Animator tomographAnimator;
    [SerializeField] private string scanStateName = "Tomograph_Scan";
    [SerializeField] private float scanWaitTimeout = 10f;

    [Header("Crumb particles")]
    [SerializeField] private ParticleSystem crumbParticles;
    [SerializeField] private int crumbsPerSecond = 150;

    [SerializeField] private float minimumCrumbSize = 0.008f;
    [SerializeField] private float maximumCrumbSize = 0.02f;

    [SerializeField] private float minimumCrumbLifetime = 0.8f;
    [SerializeField] private float maximumCrumbLifetime = 1.5f;

    [SerializeField] private float upwardSpeed = 0.12f;
    [SerializeField] private float outwardSpeed = 0.05f;

    [Header("Disintegration")]
    [SerializeField] private float disintegrationDuration = 2.2f;
    [SerializeField] private float finalScale = 0.9f;

    private RingPiece[] rings;
    private RingPuzzleInput puzzleInput;

    private Renderer[] puzzleRenderers;
    private Collider[] puzzleColliders;

    private Material[] fadeMaterials;
    private Color[] startBaseColors;
    private Color[] startEmissionColors;

    private CrumbSource[] crumbSources;

    private bool puzzleSolved;
    private int scanStateHash;
    private float crumbAccumulator;

    private class CrumbSource
    {
        public Transform sourceTransform;
        public Vector3[] vertices;
    }

    private void Awake()
    {
        rings = GetComponentsInChildren<RingPiece>();
        puzzleInput = GetComponent<RingPuzzleInput>();

        scanStateHash = Animator.StringToHash(scanStateName);

        CollectPuzzleRenderers();
        CollectPuzzleColliders();
        CollectFadeMaterials();
        CollectCrumbSources();
        ConfigureParticleSystem();
    }

    private void OnEnable()
    {
        foreach (RingPiece ring in rings)
            ring.Rotated += OnRingRotated;
    }

    private void OnDisable()
    {
        foreach (RingPiece ring in rings)
            ring.Rotated -= OnRingRotated;
    }

    private void Start()
    {
        if (tomographAnimator != null)
            tomographAnimator.SetTrigger("Action_1");
    }

    private void OnRingRotated(RingPiece rotatedRing)
    {
        if (puzzleSolved)
            return;

        foreach (RingPiece ring in rings)
        {
            if (!ring.IsSolved)
                return;
        }

        CompletePuzzle();
    }

    private void CompletePuzzle()
    {
        puzzleSolved = true;

        if (puzzleInput != null)
            puzzleInput.enabled = false;

        Debug.Log("Головоломка решена. Кольца отправляются на сканирование.");

        if (tomographAnimator != null)
            tomographAnimator.SetTrigger("Action_2");

        StartCoroutine(WaitForScanAndDisintegrate());
    }

    private IEnumerator WaitForScanAndDisintegrate()
    {
        if (tomographAnimator != null)
        {
            float waitedTime = 0f;

            // Ждём, пока Animator действительно войдёт в Tomograph_Scan.
            while (!IsScanStateActive() && waitedTime < scanWaitTimeout)
            {
                waitedTime += Time.deltaTime;
                yield return null;
            }

            if (IsScanStateActive())
            {
                // Ждём полного завершения сканирования и перехода
                // в следующее состояние Animator.
                while (IsScanStateActive() ||
                       tomographAnimator.IsInTransition(0))
                {
                    yield return null;
                }
            }
            else
            {
                Debug.LogWarning(
                    "Состояние Tomograph_Scan не было найдено. " +
                    "Распад запускается после тайм-аута."
                );
            }
        }

        yield return StartCoroutine(DisintegratePuzzle());
    }

    private bool IsScanStateActive()
    {
        if (tomographAnimator == null)
            return false;

        AnimatorStateInfo state =
            tomographAnimator.GetCurrentAnimatorStateInfo(0);

        return state.shortNameHash == scanStateHash;
    }

    private IEnumerator DisintegratePuzzle()
    {
        Debug.Log("Начинается распад колец на крошки.");

        foreach (Collider puzzleCollider in puzzleColliders)
            puzzleCollider.enabled = false;

        // Прозрачность включается только после окончания сканирования.
        foreach (Material material in fadeMaterials)
            PrepareMaterialForTransparency(material);

        if (crumbParticles != null)
        {
            crumbParticles.Stop(
                true,
                ParticleSystemStopBehavior.StopEmittingAndClear
            );

            crumbParticles.Play();
        }

        Vector3 startScale = transform.localScale;
        Vector3 endScale = startScale * finalScale;

        float elapsed = 0f;
        crumbAccumulator = 0f;

        while (elapsed < disintegrationDuration)
        {
            float deltaTime = Time.deltaTime;
            elapsed += deltaTime;

            float t = Mathf.Clamp01(
                elapsed / disintegrationDuration
            );

            float smoothT = t * t * (3f - 2f * t);

            // Небольшое сжатие создаёт ощущение разрушения,
            // но кольца не исчезают в одну точку.
            transform.localScale = Vector3.Lerp(
                startScale,
                endScale,
                smoothT
            );

            FadePuzzleMaterials(smoothT);
            EmitCrumbs(deltaTime);

            yield return null;
        }

        transform.localScale = endScale;

        foreach (Renderer puzzleRenderer in puzzleRenderers)
            puzzleRenderer.enabled = false;

        Debug.Log("Кольца полностью распались на крошки.");
    }

    private void EmitCrumbs(float deltaTime)
    {
        if (crumbParticles == null || crumbSources.Length == 0)
            return;

        crumbAccumulator += crumbsPerSecond * deltaTime;

        while (crumbAccumulator >= 1f)
        {
            EmitSingleCrumb();
            crumbAccumulator -= 1f;
        }
    }

    private void EmitSingleCrumb()
    {
        CrumbSource source =
            crumbSources[Random.Range(0, crumbSources.Length)];

        if (source.vertices == null || source.vertices.Length == 0)
            return;

        Vector3 localVertex =
            source.vertices[Random.Range(0, source.vertices.Length)];

        Vector3 worldPosition =
            source.sourceTransform.TransformPoint(localVertex);

        // Добавляем небольшое случайное смещение,
        // чтобы частицы не появлялись строго в одних точках.
        worldPosition += Random.insideUnitSphere * 0.006f;

        Vector3 outwardDirection =
            worldPosition - transform.position;

        outwardDirection.y = 0f;

        if (outwardDirection.sqrMagnitude > 0.001f)
            outwardDirection.Normalize();
        else
            outwardDirection = Random.insideUnitSphere;

        Vector3 velocity =
            Vector3.up * Random.Range(
                upwardSpeed * 0.6f,
                upwardSpeed * 1.4f
            );

        velocity += outwardDirection * Random.Range(
            0f,
            outwardSpeed
        );

        velocity += Random.insideUnitSphere * 0.015f;

        ParticleSystem.EmitParams emitParameters =
            new ParticleSystem.EmitParams();

        emitParameters.position = worldPosition;
        emitParameters.velocity = velocity;

        emitParameters.startLifetime = Random.Range(
            minimumCrumbLifetime,
            maximumCrumbLifetime
        );

        emitParameters.startSize = Random.Range(
            minimumCrumbSize,
            maximumCrumbSize
        );

        // Белый цвет сохраняет настоящий цвет материала M_RingCrumbs.
        emitParameters.startColor = Color.white;

        emitParameters.rotation =
            Random.Range(0f, 360f);

        emitParameters.angularVelocity =
            Random.Range(-180f, 180f);

        crumbParticles.Emit(emitParameters, 1);
    }

    private void FadePuzzleMaterials(float progress)
    {
        // Первые 15% времени кольца остаются видимыми,
        // но от них уже начинают отлетать частицы.
        float fadeProgress = Mathf.InverseLerp(
            0.15f,
            1f,
            progress
        );

        for (int i = 0; i < fadeMaterials.Length; i++)
        {
            Material material = fadeMaterials[i];

            if (material.HasProperty("_BaseColor"))
            {
                Color baseColor = startBaseColors[i];

                baseColor.a = Mathf.Lerp(
                    startBaseColors[i].a,
                    0f,
                    fadeProgress
                );

                material.SetColor("_BaseColor", baseColor);
            }

            if (material.HasProperty("_EmissionColor"))
            {
                Color emissionColor = Color.Lerp(
                    startEmissionColors[i],
                    Color.black,
                    fadeProgress
                );

                material.SetColor(
                    "_EmissionColor",
                    emissionColor
                );
            }
        }
    }

    private void CollectPuzzleRenderers()
    {
        Renderer[] allRenderers =
            GetComponentsInChildren<Renderer>(true);

        List<Renderer> renderers =
            new List<Renderer>();

        foreach (Renderer currentRenderer in allRenderers)
        {
            // Renderer частиц нельзя выключать вместе с кольцами.
            if (currentRenderer is ParticleSystemRenderer)
                continue;

            renderers.Add(currentRenderer);
        }

        puzzleRenderers = renderers.ToArray();
    }

    private void CollectPuzzleColliders()
    {
        puzzleColliders =
            GetComponentsInChildren<Collider>(true);
    }

    private void CollectFadeMaterials()
    {
        List<Material> materials =
            new List<Material>();

        foreach (Renderer puzzleRenderer in puzzleRenderers)
        {
            foreach (Material material in puzzleRenderer.materials)
                materials.Add(material);
        }

        fadeMaterials = materials.ToArray();

        startBaseColors =
            new Color[fadeMaterials.Length];

        startEmissionColors =
            new Color[fadeMaterials.Length];

        for (int i = 0; i < fadeMaterials.Length; i++)
        {
            Material material = fadeMaterials[i];

            if (material.HasProperty("_BaseColor"))
            {
                startBaseColors[i] =
                    material.GetColor("_BaseColor");
            }

            if (material.HasProperty("_EmissionColor"))
            {
                startEmissionColors[i] =
                    material.GetColor("_EmissionColor");
            }
        }
    }

    private void CollectCrumbSources()
    {
        MeshFilter[] meshFilters =
            GetComponentsInChildren<MeshFilter>(true);

        List<CrumbSource> sources =
            new List<CrumbSource>();

        foreach (MeshFilter meshFilter in meshFilters)
        {
            Mesh mesh = meshFilter.sharedMesh;

            if (mesh == null)
                continue;

            if (!mesh.isReadable)
                continue;

            Vector3[] vertices = mesh.vertices;

            if (vertices == null || vertices.Length == 0)
                continue;

            CrumbSource source = new CrumbSource
            {
                sourceTransform = meshFilter.transform,
                vertices = vertices
            };

            sources.Add(source);
        }

        crumbSources = sources.ToArray();
    }

    private void ConfigureParticleSystem()
    {
        if (crumbParticles == null)
            return;

        ParticleSystem.MainModule main =
            crumbParticles.main;

        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace =
            ParticleSystemSimulationSpace.World;

        main.startSpeed = 0f;
        main.maxParticles = 500;

        ParticleSystem.EmissionModule emission =
            crumbParticles.emission;

        // Частицы создаются кодом из поверхности колец.
        emission.enabled = false;

        ParticleSystem.ShapeModule shape =
            crumbParticles.shape;

        shape.enabled = false;

        ParticleSystem.ColorOverLifetimeModule colorOverLifetime =
            crumbParticles.colorOverLifetime;

        colorOverLifetime.enabled = true;

        Gradient colorGradient = new Gradient();

        colorGradient.SetKeys(
            new[]
            {
                new GradientColorKey(Color.white, 0f),
                new GradientColorKey(Color.white, 1f)
            },
            new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(1f, 0.55f),
                new GradientAlphaKey(0f, 1f)
            }
        );

        colorOverLifetime.color =
            new ParticleSystem.MinMaxGradient(colorGradient);

        ParticleSystem.SizeOverLifetimeModule sizeOverLifetime =
            crumbParticles.sizeOverLifetime;

        sizeOverLifetime.enabled = true;

        AnimationCurve sizeCurve = new AnimationCurve(
            new Keyframe(0f, 1f),
            new Keyframe(0.7f, 0.85f),
            new Keyframe(1f, 0f)
        );

        sizeOverLifetime.size =
            new ParticleSystem.MinMaxCurve(1f, sizeCurve);

        crumbParticles.Stop(
            true,
            ParticleSystemStopBehavior.StopEmittingAndClear
        );
    }

    private void PrepareMaterialForTransparency(Material material)
    {
        if (!material.HasProperty("_Surface"))
            return;

        material.SetFloat("_Surface", 1f);
        material.SetOverrideTag("RenderType", "Transparent");

        material.SetInt(
            "_SrcBlend",
            (int)BlendMode.SrcAlpha
        );

        material.SetInt(
            "_DstBlend",
            (int)BlendMode.OneMinusSrcAlpha
        );

        // Включённая запись глубины уменьшает мерцание
        // пересекающихся прозрачных колец.
        material.SetInt("_ZWrite", 1);

        material.DisableKeyword(
            "_SURFACE_TYPE_OPAQUE"
        );

        material.EnableKeyword(
            "_SURFACE_TYPE_TRANSPARENT"
        );

        material.renderQueue =
            (int)RenderQueue.Transparent;
    }
}