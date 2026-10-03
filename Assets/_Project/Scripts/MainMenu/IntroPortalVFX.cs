using UnityEngine;

/// <summary>
/// Controller for the project wrapper prefab around the purchased Vefects "Dark Portal 01" effect
/// (Assets/Vefects/Dark Portal VFX URP/VFX/Dark Portal/Particles/Loop/VFX_Dark_Portal_01_Loop_Fade_In / _Loop /
/// _Loop_Fade_Out — nested instances with close-range wrapper overrides). Used only for the TEMPORARY free-standing intro portal
/// (menu prologue and the arrival collapse in the lab). It is never placed in PortalSystem, never touches
/// PortalProgressController, sockets or Portal_Active_Purple.
/// <para>Sequence: Open() plays Fade In, then Loop holds the portal; Close() swaps to Fade Out. Instability
/// (unstable intro look) = subtle scale/position tremor + faster particle simulation — the colour of the
/// Vefects effect is never changed. Growth scales around the visual centre (pivot child offset).</para>
/// No per-frame allocations; all particle modules are cached.
/// </summary>
[DisallowMultipleComponent]
public sealed class IntroPortalVFX : MonoBehaviour
{
    public enum Phase { Hidden, Opening, Open, Closing, Closed }

    [Tooltip("Scaled for growth/collapse; its child 'Pivot' offsets the Vefects origin so scaling happens around the visual centre.")]
    public Transform scaleRoot;
    public GameObject fadeIn, loop, fadeOut;
    [Tooltip("Seconds after Open() when the Loop instance takes over from Fade In.")]
    public float loopDelay = 1.6f;
    [Tooltip("Seconds after Open() when the portal is clearly readable (Fade In particles fully grown).")]
    public float readableDelay = 1.2f;
    [Tooltip("Approximate visual height in metres at growth 1 (measured by the builder from the Vefects mesh).")]
    public float visualHeight = 2f;
    public float visualWidth = 1.2f;
    [Range(0, 1)] public float instability = .4f;
    public float growth = 1f;

    public Phase Current { get; private set; } = Phase.Hidden;
    public float OpenedAt { get; private set; } = -1;
    public bool Readable => Current == Phase.Open || (Current == Phase.Opening && Time.time - OpenedAt >= readableDelay);
    public int DisabledAudioSources { get; private set; }

    ParticleSystem[] systems;
    Vector3 baseScale = Vector3.one, basePosition;
    float seed;

    void Awake()
    {
        if (!scaleRoot) scaleRoot = transform;
        baseScale = scaleRoot.localScale; basePosition = scaleRoot.localPosition;
        systems = GetComponentsInChildren<ParticleSystem>(true);
        // Project sounds only: any AudioSource that a Vefects prefab might carry is silenced here (none in Portal 01).
        foreach (var inst in new[] { fadeIn, loop, fadeOut })
            if (inst) foreach (var a in inst.GetComponentsInChildren<AudioSource>(true)) { a.playOnAwake = false; a.enabled = false; DisabledAudioSources++; }
        seed = Random.value * 10f;
        if (Current == Phase.Hidden) HideAll();
    }

    public void HideAll()
    {
        if (fadeIn) fadeIn.SetActive(false);
        if (loop) loop.SetActive(false);
        if (fadeOut) fadeOut.SetActive(false);
        Current = Phase.Hidden;
    }

    /// <summary>Plays Vefects Fade In, then Loop.</summary>
    public void Open()
    {
        HideAll();
        fadeIn.SetActive(true);
        OpenedAt = Time.time; Current = Phase.Opening;
    }

    /// <summary>Starts directly in the held Loop state (used under black on arrival).</summary>
    public void ShowOpen()
    {
        HideAll();
        loop.SetActive(true);
        OpenedAt = Time.time - readableDelay; Current = Phase.Open;
    }

    /// <summary>Vefects Fade Out replaces the Loop (standard closing of Portal 01).</summary>
    public void Close()
    {
        if (fadeIn) fadeIn.SetActive(false);
        if (loop) loop.SetActive(false);
        fadeOut.SetActive(true);
        Current = Phase.Closing;
    }

    void Update()
    {
        if (Current == Phase.Hidden || Current == Phase.Closed) return;
        if (Current == Phase.Opening && Time.time - OpenedAt >= loopDelay)
        {
            fadeIn.SetActive(false); // never render two complete portal surfaces on top of one another
            loop.SetActive(true);
            Current = Phase.Open;
        }
        float t = Time.time + seed;
        float tremor = instability * (Mathf.PerlinNoise(t * 7f, seed) - .5f);
        scaleRoot.localScale = baseScale * (growth * (1f + tremor * .08f));
        scaleRoot.localPosition = basePosition + new Vector3(Mathf.PerlinNoise(seed, t * 5f) - .5f, Mathf.PerlinNoise(t * 4f, seed + 2) - .5f, 0) * (.012f * instability);
        float speed = 1f + instability * .9f;
        for (int i = 0; i < systems.Length; i++)
        {
            var m = systems[i].main;
            if (!Mathf.Approximately(m.simulationSpeed, speed)) m.simulationSpeed = speed;
        }
    }

    /// <summary>Disables the whole temporary portal (no Vefects particles keep running in the background).</summary>
    public void Shutdown()
    {
        HideAll();
        Current = Phase.Closed;
        gameObject.SetActive(false);
    }
}
