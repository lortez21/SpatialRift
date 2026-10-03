using UnityEngine;

/// <summary>
/// Seamless 2D loop of the single main-menu track without editing the file. Two AudioSources on
/// the Music mixer group alternate: each new pass is scheduled on the DSP clock while the previous
/// pass is inside its own authored fade-out tail (≈55.5–58.5 s) and fades in briefly, so neither the
/// abrupt first sample nor the end of the file produces a click or a gap. A source is only
/// rescheduled after its tail has finished (never cut). No per-frame allocations.
/// </summary>
[DisallowMultipleComponent]
public sealed class MenuMusicLooper : MonoBehaviour
{
    public AudioClip clip;
    public AudioSource sourceA, sourceB;
    [Range(0, 1)] public float volume = .2f;
    [Tooltip("Track time at which the next pass starts.")]
    public float loopStartAt = 55.5f;
    public float firstFadeIn = 1.2f, loopFadeIn = .15f;
    public bool Playing { get; private set; }
    public int PassCount { get; private set; }
    public float Envelope => master;
    public AudioSource Current => current;

    AudioSource current, outgoing, scheduled;
    double currentStartDsp, scheduledDsp;
    float master, masterTarget, masterSpeed, fadeInStart = -1, fadeInDuration = .5f;

    float LoopLength => Mathf.Min(loopStartAt, clip ? clip.length - .05f : loopStartAt);

    void Awake()
    {
        Prepare(sourceA); Prepare(sourceB);
    }

    void Prepare(AudioSource s)
    {
        if (!s) return;
        s.playOnAwake = false; s.loop = false; s.spatialBlend = 0; s.clip = clip; s.volume = 0; s.priority = 32;
        s.dopplerLevel = 0; s.bypassReverbZones = true;
    }

    public void Play()
    {
        if (Playing || !clip || !sourceA || !sourceB) return;
        Playing = true; master = 0; masterTarget = 1; masterSpeed = 1f / Mathf.Max(.01f, firstFadeIn);
        currentStartDsp = AudioSettings.dspTime + .1;
        current = sourceA; current.volume = 0; current.PlayScheduled(currentStartDsp);
        fadeInStart = -1; fadeInDuration = .02f; // first pass: the master fade-in is the envelope
        Schedule(sourceB, currentStartDsp + LoopLength);
        PassCount = 1;
        Debug.Log($"[MenuMusic] MUS_MainMenu_SpatialRift started (2D, Music group, crossfade loop at {LoopLength:F1} s).");
    }

    void Schedule(AudioSource s, double dsp)
    {
        scheduled = s; scheduledDsp = dsp; s.volume = 0; s.PlayScheduled(dsp);
    }

    /// <summary>Fade the whole music out (START). Sources stop once silent.</summary>
    public void FadeOut(float seconds)
    {
        if (!Playing) return;
        masterTarget = 0; masterSpeed = 1f / Mathf.Max(.01f, seconds);
    }

    void Update()
    {
        if (!Playing) return;
        master = Mathf.MoveTowards(master, masterTarget, masterSpeed * Time.unscaledDeltaTime);
        double now = AudioSettings.dspTime;
        if (scheduled && now >= scheduledDsp)
        {
            outgoing = current; current = scheduled; currentStartDsp = scheduledDsp; scheduled = null;
            fadeInStart = -1; fadeInDuration = loopFadeIn; PassCount++;
        }
        if (!scheduled && (!outgoing || !outgoing.isPlaying))
        {
            var free = outgoing ? outgoing : (current == sourceA ? sourceB : sourceA);
            outgoing = null;
            Schedule(free, currentStartDsp + LoopLength);
        }
        float inGain = 1;
        if (fadeInStart < 0) fadeInStart = Time.unscaledTime;
        inGain = Mathf.Clamp01((Time.unscaledTime - fadeInStart) / Mathf.Max(.01f, fadeInDuration));
        float v = volume * master;
        current.volume = v * inGain;
        if (outgoing) outgoing.volume = v;
        if (scheduled) scheduled.volume = 0;
        if (master <= 0 && masterTarget <= 0)
        {
            sourceA.Stop(); sourceB.Stop(); Playing = false; scheduled = outgoing = null;
            Debug.Log("[MenuMusic] Faded out and stopped.");
        }
    }
}
