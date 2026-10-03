using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class RingPuzzleController : MonoBehaviour
{
    public enum CycleState { Rings, Scanning, Disintegrating, Hologram, Materializing, ShardAvailable }
    CycleState state;
    public CycleState State { get => state; private set { if(state==value)return;state=value;StateChanged?.Invoke(value); } }
    public event System.Action<CycleState> StateChanged;
    public event System.Action CalibrationRestored;
    public event System.Action<UnityEngine.XR.Interaction.Toolkit.Interactors.XRBaseInputInteractor> LockedInteractionAttempted;
    public bool IsCalibrationLocked => requiresCalibration && !CalibrationGranted && !puzzleSolved;
    float lastLockedAttempt=-10;
    public void NotifyLockedAttempt(UnityEngine.XR.Interaction.Toolkit.Interactors.XRBaseInputInteractor input=null)
    {
        if(!IsCalibrationLocked||Time.unscaledTime-lastLockedAttempt<.3f)return;
        lastLockedAttempt=Time.unscaledTime;LockedInteractionAttempted?.Invoke(input);
    }
    public bool IsSolved => puzzleSolved;
    public bool InteractionEnabled { get; private set; } = true;
    public RingPiece[] Rings => rings;
    public GameObject PhysicalShard => physicalShard;
    public Animator TomographAnimator => tomographAnimator;
    public int MaterializationCount { get; private set; }
    [SerializeField] private bool requiresCalibration;
    public bool CalibrationGranted { get; private set; }
    private const float CrumbLifetimeReferenceDuration = 2.2f;

    [Header("Tomograph")]
    [SerializeField] private Animator tomographAnimator;

    [Header("Puzzle objects")]
    [SerializeField] private GameObject energyCore;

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

    [Header("Shard materialization")]
    [SerializeField] private GameObject hologramShard;
    [SerializeField] private GameObject physicalShard;

    // Сюда назначается весь родительский VFX_ShardProjector.
    [SerializeField] private GameObject projectorRoot;

    // Сколько секунд показывается только голограмма с дымом.
    [SerializeField] private float hologramPreviewDuration = 3f;

    // Продолжительность появления физического осколка.
    [SerializeField] private float shardRevealDuration = 1.5f;

    // С какого момента голограмма начинает сжиматься.
    [SerializeField, Range(0f, 1f)]
    private float hologramShrinkStart = 0.75f;

    private RingPiece[] rings;
    private RingPuzzleInput puzzleInput;

    private Renderer[] puzzleRenderers;
    private Collider[] puzzleColliders;

    private Material[] fadeMaterials;
    private Color[] startBaseColors;
    private Color[] startEmissionColors;

    private CrumbSource[] crumbSources;

    private Vector3[] ringStartScales;
    private Vector3 hologramShardStartScale;

    private bool puzzleSolved;
    private bool disintegrationStarted;
    private float crumbAccumulator;

    private class CrumbSource
    {
        public Transform sourceTransform;
        public Vector3[] vertices;
    }

    private void Awake()
    {
        rings = GetComponentsInChildren<RingPiece>(true);
        puzzleInput = GetComponent<RingPuzzleInput>();

        FindEnergyCoreIfNeeded();
        CacheRingScales();
        CollectPuzzleRenderers();
        CollectPuzzleColliders();
        CollectFadeMaterials();
        CollectCrumbSources();
        ConfigureParticleSystem();
        ConfigureInitialShardState();
        SetInteractionEnabled(!requiresCalibration);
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

    private void FindEnergyCoreIfNeeded()
    {
        if (energyCore != null)
            return;

        Transform foundEnergyCore =
            transform.Find("EnergyCore");

        if (foundEnergyCore != null)
        {
            energyCore = foundEnergyCore.gameObject;
        }
        else
        {
            Debug.LogWarning(
                "EnergyCore не найден внутри RingPuzzleRoot."
            );
        }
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
        if (puzzleSolved) return;
        puzzleSolved = true;
        State = CycleState.Scanning;
        SetInteractionEnabled(false);

        Debug.Log(
            "Головоломка решена. Кольца отправляются на сканирование."
        );

        if (tomographAnimator != null)
            tomographAnimator.SetTrigger("Action_2");
    }

    public void SetInteractionEnabled(bool value)
    {
        InteractionEnabled = value && !puzzleSolved && (!requiresCalibration || CalibrationGranted);
        if (puzzleInput) puzzleInput.enabled = InteractionEnabled;
        foreach (var ring in rings)
        {
            ring.SetInteractionEnabled(InteractionEnabled);
            var xr = ring.GetComponent<RingXRInput>();
            if (xr) xr.SetInteractionEnabled(InteractionEnabled);
        }
    }

    public void GrantCalibration()
    {
        if (CalibrationGranted) return;
        CalibrationGranted = true;
        SetInteractionEnabled(true);
        CalibrationRestored?.Invoke();
    }

#if UNITY_EDITOR
    public IEnumerator EditorSolveRings()
    {
        if (puzzleSolved || !InteractionEnabled) yield break;
        foreach (var ring in rings)
        {
            while (ring.IsRotating) yield return null;
            while (!ring.IsSolved)
            {
                if (!InteractionEnabled) yield break;
                var xr = ring.GetComponent<RingXRInput>();
                if (xr) xr.EditorTriggerPress(); else ring.TryRotateOneStep(1);
                do { yield return null; } while (ring.IsRotating);
            }
        }
    }
#endif

    public void BeginDisintegrationFromAnimationEvent()
    {
        if (!puzzleSolved || disintegrationStarted)
            return;

        disintegrationStarted = true;
        State = CycleState.Disintegrating;

        Debug.Log(
            "Получено событие: доска полностью внутри томографа."
        );

        StartCoroutine(DisintegratePuzzle());
    }

    private IEnumerator DisintegratePuzzle()
    {
        Debug.Log("Начинается распад колец на крошки.");

        foreach (Collider puzzleCollider in puzzleColliders)
            puzzleCollider.enabled = false;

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

            ScaleRings(smoothT);
            FadePuzzleMaterials(smoothT);
            EmitCrumbs(deltaTime);

            yield return null;
        }

        ScaleRings(1f);

        foreach (Renderer puzzleRenderer in puzzleRenderers)
            puzzleRenderer.enabled = false;

        Debug.Log("Кольца полностью распались на крошки.");

        yield return MaterializePhysicalShard();
    }

    private void CacheRingScales()
    {
        ringStartScales = new Vector3[rings.Length];

        for (int i = 0; i < rings.Length; i++)
            ringStartScales[i] = rings[i].transform.localScale;
    }

    private void ConfigureInitialShardState()
    {
        ShardVisualGeometry.MatchHologram(hologramShard, physicalShard);
        if (hologramShard != null)
        {
            hologramShardStartScale =
                hologramShard.transform.localScale;

            hologramShard.SetActive(false);
        }

        if (physicalShard != null)
        {
            physicalShard.SetActive(false);
        }

        // Скрываем сразу луч, дым, свет и подставку.
        if (projectorRoot != null)
            projectorRoot.SetActive(false);
    }

    private void ScaleRings(float progress)
    {
        for (int i = 0; i < rings.Length; i++)
        {
            Vector3 startScale = ringStartScales[i];
            Vector3 endScale = startScale * finalScale;

            rings[i].transform.localScale = Vector3.Lerp(
                startScale,
                endScale,
                progress
            );
        }
    }

    private IEnumerator MaterializePhysicalShard()
    {
        if (physicalShard == null)
        {
            Debug.LogWarning(
                "Физический осколок не назначен в RingPuzzleController."
            );

            yield break;
        }

        // Включаем голографический осколок.
        State = CycleState.Hologram;
        // Re-read the physical source before each presentation; future mesh-size edits cannot diverge.
        ShardVisualGeometry.MatchHologram(hologramShard, physicalShard);
        if (hologramShard != null)
        {
            hologramShard.transform.localScale =
                hologramShardStartScale;

            hologramShard.SetActive(true);
        }

        // Включаем подставку, луч, дым и освещение.
        if (projectorRoot != null)
            projectorRoot.SetActive(true);

        // Даём игроку рассмотреть голограмму.
        if (hologramPreviewDuration > 0f)
        {
            yield return new WaitForSeconds(
                hologramPreviewDuration
            );
        }

        // Начинаем появление физического осколка.
        State = CycleState.Materializing;
        MaterializationCount++;
        var shardSequence = physicalShard.GetComponent<BlueShardGrabSequence>();
        shardSequence?.SetAvailable(false);
        var physicalReveal = new ShardVisualGeometry.Reveal(physicalShard);
        var hologramReveal = hologramShard ? new ShardVisualGeometry.Reveal(hologramShard) : null;
        physicalReveal.Set(0);
        physicalShard.SetActive(true);
        shardSequence?.SetAvailable(false);
        var materializingIdle = physicalShard.GetComponent<BlueShardIdleEffect>();
        materializingIdle?.PauseMovement();

        float duration = Mathf.Max(
            0.01f,
            shardRevealDuration
        );

        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;

            float t = Mathf.Clamp01(
                elapsed / duration
            );

            // Grow at the matched visual centre, not the old root below the crystal; no overshoot.
            physicalReveal.Set(Mathf.SmoothStep(0, 1, t));

            // В конце материализации голограмма сжимается.
            if (
                hologramShard != null &&
                t >= hologramShrinkStart
            )
            {
                float shrinkProgress = Mathf.InverseLerp(
                    hologramShrinkStart,
                    1f,
                    t
                );

                shrinkProgress = Mathf.SmoothStep(
                    0f,
                    1f,
                    shrinkProgress
                );

                hologramReveal?.Set(1 - shrinkProgress);
            }

            yield return null;
        }

        physicalReveal.Set(1);

        if (hologramShard != null)
        {
            hologramShard.SetActive(false);
            hologramReveal?.Set(1);

            hologramShard.transform.localScale =
                hologramShardStartScale;
        }

        // Убираем весь голографический проектор.
        if (projectorRoot != null)
            projectorRoot.SetActive(false);

        // Убираем голубой EnergyCore под осколком.
        if (energyCore != null)
            energyCore.SetActive(false);

        materializingIdle?.ResumeMovementFromCurrentPosition();
        shardSequence?.SetAvailable(true);
        State = CycleState.ShardAvailable;

        Debug.Log(
            "Голограмма материализовалась в физический осколок."
        );
    }

    private float EaseOutBack(float t)
    {
        const float overshoot = 1.70158f;
        const float shiftedOvershoot = overshoot + 1f;

        float shiftedT = t - 1f;

        return 1f +
            shiftedOvershoot * shiftedT * shiftedT * shiftedT +
            overshoot * shiftedT * shiftedT;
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

        float lifetimeScale = Mathf.Max(
            0.1f,
            disintegrationDuration /
            CrumbLifetimeReferenceDuration
        );

        emitParameters.startLifetime = Random.Range(
            minimumCrumbLifetime,
            maximumCrumbLifetime
        ) * lifetimeScale;

        emitParameters.startSize = Random.Range(
            minimumCrumbSize,
            maximumCrumbSize
        );

        emitParameters.startColor = Color.white;

        emitParameters.rotation =
            Random.Range(0f, 360f);

        emitParameters.angularVelocity =
            Random.Range(-180f, 180f);

        crumbParticles.Emit(emitParameters, 1);
    }

    private void FadePuzzleMaterials(float progress)
    {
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

                material.SetColor(
                    "_BaseColor",
                    baseColor
                );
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
        HashSet<Renderer> renderers =
            new HashSet<Renderer>();

        foreach (RingPiece ring in rings)
        {
            Renderer[] ringRenderers =
                ring.GetComponentsInChildren<Renderer>(true);

            foreach (Renderer currentRenderer in ringRenderers)
            {
                if (currentRenderer is ParticleSystemRenderer)
                    continue;

                renderers.Add(currentRenderer);
            }
        }

        puzzleRenderers = new Renderer[renderers.Count];
        renderers.CopyTo(puzzleRenderers);
    }

    private void CollectPuzzleColliders()
    {
        HashSet<Collider> colliders =
            new HashSet<Collider>();

        foreach (RingPiece ring in rings)
        {
            Collider[] ringColliders =
                ring.GetComponentsInChildren<Collider>(true);

            foreach (Collider ringCollider in ringColliders)
                colliders.Add(ringCollider);
        }

        puzzleColliders = new Collider[colliders.Count];
        colliders.CopyTo(puzzleColliders);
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
        List<CrumbSource> sources =
            new List<CrumbSource>();

        HashSet<MeshFilter> meshFilters =
            new HashSet<MeshFilter>();

        foreach (RingPiece ring in rings)
        {
            MeshFilter[] ringMeshFilters =
                ring.GetComponentsInChildren<MeshFilter>(true);

            foreach (MeshFilter meshFilter in ringMeshFilters)
                meshFilters.Add(meshFilter);
        }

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
        main.maxParticles = 160;

        ParticleSystem.EmissionModule emission =
            crumbParticles.emission;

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
            new ParticleSystem.MinMaxCurve(
                1f,
                sizeCurve
            );

        crumbParticles.Stop(
            true,
            ParticleSystemStopBehavior.StopEmittingAndClear
        );
    }

    private void PrepareMaterialForTransparency(
        Material material
    )
    {
        if (!material.HasProperty("_Surface"))
            return;

        material.SetFloat("_Surface", 1f);

        material.SetOverrideTag(
            "RenderType",
            "Transparent"
        );

        material.SetInt(
            "_SrcBlend",
            (int)BlendMode.SrcAlpha
        );

        material.SetInt(
            "_DstBlend",
            (int)BlendMode.OneMinusSrcAlpha
        );

        material.SetInt("_ZWrite", 0);

        material.DisableKeyword(
            "_SURFACE_TYPE_OPAQUE"
        );

        material.EnableKeyword(
            "_SURFACE_TYPE_TRANSPARENT"
        );

        material.renderQueue =
            (int)RenderQueue.Transparent;
    }

    private void OnDestroy()
    {
        if (fadeMaterials == null) return;
        foreach (var material in fadeMaterials) if (material) Destroy(material);
    }
}
