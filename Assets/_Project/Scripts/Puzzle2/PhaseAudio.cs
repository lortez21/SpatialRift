using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Temporary, replaceable cycle-2 sound set. Every cue has an optional AudioClip override in the
/// Inspector; when it is empty a soft layered procedural tone is generated once in Awake.
/// A fixed pool of spatial sources is created once (no AudioSource per frame, no stray objects).
/// Lives outside LabRoot so MR cues keep playing while the laboratory is dissolved.
/// </summary>
[DisallowMultipleComponent]
public sealed class PhaseAudio : MonoBehaviour
{
    public enum Cue
    {
        GeneratorHum, TraceScan, ScanComplete, TraceLine, ReflectorRotate, CorrectReflection, ReceiverHit,
        GeneratorCharge, Materialize, ShardGrab, HoldCharge, Slip, Flyby, PortalApproach, LandingImpact,
        SocketResonance, SuccessMotif, Denied, Locked
    }

    [Serializable]
    public sealed class CueSettings
    {
        public Cue cue;
        [Tooltip("Optional final sound. Empty = temporary procedural tone.")] public AudioClip clip;
        [Range(0f, 1f)] public float volume = .35f;
        [Range(.5f, 2f)] public float pitch = 1f;
        [Min(.5f)] public float maxDistance = 8f;
    }

    [SerializeField] CueSettings[] cues = new CueSettings[0];
    [SerializeField, Range(0f, 1f)] float masterVolume = .8f;
    [SerializeField, Min(2)] int poolSize = 6;

    AudioSource[] pool;
    int next;
    AudioClip[] generated;
    CueSettings[] lookup;
    static readonly CueSettings Fallback = new CueSettings();
    public int PlayCount { get; private set; }
    public int GeneratedClipCount { get; private set; }
    public int PoolSize => pool != null ? pool.Length : 0;
    public Cue LastCue { get; private set; }

    void Awake()
    {
        int count = Enum.GetValues(typeof(Cue)).Length;
        lookup = new CueSettings[count]; generated = new AudioClip[count];
        foreach (var c in cues) if (c != null) lookup[(int)c.cue] = c;
        for (int i = 0; i < count; i++)
        {
            if (lookup[i] == null) lookup[i] = new CueSettings { cue = (Cue)i };
            if (!lookup[i].clip) { generated[i] = Synthesize((Cue)i); GeneratedClipCount++; }
        }
        pool = new AudioSource[poolSize];
        for (int i = 0; i < pool.Length; i++) pool[i] = CreateSource("Phase audio voice " + (i + 1), transform);
    }

    static AudioSource CreateSource(string name, Transform parent)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        var s = go.AddComponent<AudioSource>();
        s.playOnAwake = false; s.spatialBlend = 1; s.dopplerLevel = 0; s.rolloffMode = AudioRolloffMode.Linear;
        s.minDistance = .4f; s.maxDistance = 8; return s;
    }

    public AudioClip Clip(Cue cue) { var c = Settings(cue); return c.clip ? c.clip : generated != null ? generated[(int)cue] : null; }
    CueSettings Settings(Cue cue) => lookup != null ? lookup[(int)cue] : Fallback;

    /// <summary>One-shot at a world position. Missing clips are ignored.</summary>
    public AudioSource Play(Cue cue, Vector3 position, float pitchScale = 1f, float volumeScale = 1f)
    {
        if (pool == null) return null;
        var clip = Clip(cue); if (!clip) return null;
        var c = Settings(cue);
        var s = pool[next]; next = (next + 1) % pool.Length;
        s.Stop(); s.transform.position = position; s.clip = clip; s.loop = false;
        s.volume = c.volume * masterVolume * volumeScale; s.pitch = c.pitch * pitchScale; s.maxDistance = c.maxDistance;
        s.Play(); PlayCount++; LastCue = cue; return s;
    }

    /// <summary>Creates (once) a dedicated looping source for long sounds (hum, flight).</summary>
    public AudioSource CreateLoop(Cue cue, Transform parent, string name)
    {
        var s = CreateSource(name, parent ? parent : transform);
        var c = Settings(cue); s.clip = Clip(cue); s.loop = true; s.volume = 0; s.pitch = c.pitch; s.maxDistance = c.maxDistance;
        return s;
    }
    public float CueVolume(Cue cue) => Settings(cue).volume * masterVolume;

    public void StopAll() { if (pool != null) foreach (var s in pool) if (s) s.Stop(); }

    void OnDestroy() { if (generated != null) foreach (var g in generated) if (g) Destroy(g); }

    // ---------- Temporary procedural sounds (soft, low-gain, short attacks) ----------
    const int Rate = 22050;
    static AudioClip Synthesize(Cue cue)
    {
        switch (cue)
        {
            case Cue.GeneratorHum: return Build("Purple generator hum", 2f, true, (t, n) => .55f * (Sin(55, t) + .55f * Sin(110, t) + .2f * Sin(165, t)) * (.8f + .2f * Mathf.Sin(t * Mathf.PI)) * .5f);
            case Cue.TraceScan: return Build("Trace scan", 1f, false, (t, n) => Sweep(t, 1f, 300, 620) * Env(t, 1f, .05f, .2f) * .35f);
            case Cue.ScanComplete: return Build("Trace scan complete", .7f, false, (t, n) => (Sin(660, t) + .6f * Sin(990, t)) * Decay(t, 5f) * Env(t, .7f, .005f, .1f) * .3f);
            case Cue.TraceLine: return Build("Trace line", .55f, false, (t, n) => (Sweep(t, .55f, 420, 860) * .6f + n * .15f) * Env(t, .55f, .08f, .25f) * .28f);
            case Cue.ReflectorRotate: return Build("Reflector rotate", .2f, false, (t, n) => (Sin(180, t) * Decay(t, 25f) + n * Decay(t, 60f) * .5f) * Env(t, .2f, .002f, .05f) * .45f);
            case Cue.CorrectReflection: return Build("Correct reflection", .5f, false, (t, n) => (Sin(880, t) + .5f * Sin(1320, t)) * Decay(t, 7f) * Env(t, .5f, .004f, .1f) * .28f);
            case Cue.ReceiverHit: return Build("Receiver hit", .8f, false, (t, n) => Sweep(t, .8f, 330, 660) * Env(t, .8f, .08f, .3f) * .32f);
            case Cue.GeneratorCharge: return Build("Generator charge", 2.2f, false, (t, n) => (Sweep(t, 2.2f, 80, 330) + .4f * Sweep(t, 2.2f, 160, 660)) * Env(t, 2.2f, .3f, .3f) * .3f);
            case Cue.Materialize: return Build("Materialization", 2.6f, false, (t, n) => Sweep(t, 2.6f, 520, 1040) * (.7f + .3f * Mathf.Sin(t * 40f)) * Env(t, 2.6f, .2f, .5f) * .22f);
            case Cue.ShardGrab: return Build("Shard grab", .3f, false, (t, n) => (Sin(600, t) + .4f * Sin(900, t)) * Decay(t, 14f) * Env(t, .3f, .003f, .05f) * .3f);
            case Cue.HoldCharge: return Build("Shard hold charge", 2f, false, (t, n) => (Sweep(t, 2f, 300, 820) + .3f * Sweep(t, 2f, 600, 1640)) * Env(t, 2f, .15f, .08f) * .22f);
            case Cue.Slip: return Build("Shard slip", .45f, false, (t, n) => (Sweep(t, .45f, 820, 480) + n * .2f) * Env(t, .45f, .02f, .2f) * .25f);
            case Cue.Flyby: return Build("Shard flyby", 3.8f, false, (t, n) => Sweep(t, 3.8f, 620, 400) * (1 + .15f * Mathf.Sin(t * 30f)) * Env(t, 3.8f, .2f, .6f) * .2f);
            case Cue.PortalApproach: return Build("Portal approach", .9f, false, (t, n) => Sweep(t, .9f, 400, 920) * Env(t, .9f, .1f, .2f) * .25f);
            case Cue.LandingImpact: return Build("Landing impact", .7f, false, (t, n) => (Sin(90, t) * Decay(t, 6f) + n * Decay(t, 30f) * .35f) * Env(t, .7f, .003f, .2f) * .55f);
            case Cue.SocketResonance: return Build("Right socket resonance", 1.8f, false, (t, n) => (Sin(523.25f, t) + .7f * Sin(784f, t) + .3f * Sin(786.5f, t)) * Decay(t, 1.6f) * Env(t, 1.8f, .02f, .4f) * .2f);
            case Cue.SuccessMotif: return Build("Purple success motif", 1.5f, false, Motif);
            case Cue.Denied: return Build("Phase denied", .32f, false, (t, n) => (Sweep(t, .32f, 230, 175) + .3f * Sweep(t, .32f, 460, 350)) * Env(t, .32f, .01f, .12f) * .22f);
            case Cue.Locked: return Build("Locked tick", .14f, false, (t, n) => (Sin(140, t) + n * .3f) * Decay(t, 35f) * Env(t, .14f, .002f, .04f) * .35f);
        }
        return null;
    }
    static readonly float[] MotifNotes = { 440f, 523.25f, 659.25f, 880f };
    static float Motif(float t, float n)
    {
        // A-minor arpeggio, soft bell partials (purple cycle motif).
        var notes = MotifNotes;
        float v = 0;
        for (int i = 0; i < notes.Length; i++)
        {
            float start = i * .18f; if (t < start) continue;
            float local = t - start;
            v += (Sin(notes[i], local) + .35f * Sin(notes[i] * 2, local)) * Decay(local, 3.2f) * Mathf.Min(1, local * 120);
        }
        return v * Env(t, 1.5f, .005f, .3f) * .16f;
    }
    static float Sin(float f, float t) => Mathf.Sin(2 * Mathf.PI * f * t);
    static float Decay(float t, float k) => Mathf.Exp(-k * t);
    static float Env(float t, float length, float attack, float release) => Mathf.Clamp01(t / Mathf.Max(.001f, attack)) * Mathf.Clamp01((length - t) / Mathf.Max(.001f, release));
    // Phase-continuous linear sweep.
    static float Sweep(float t, float length, float from, float to)
    {
        float k = (to - from) / length;
        return Mathf.Sin(2 * Mathf.PI * (from * t + .5f * k * t * t));
    }
    static AudioClip Build(string name, float seconds, bool loop, Func<float, float, float> sample)
    {
        int count = Mathf.CeilToInt(seconds * Rate);
        var data = new float[count];
        uint seed = 22695477u;
        for (int i = 0; i < count; i++)
        {
            seed = seed * 1664525u + 1013904223u;
            float noise = ((seed >> 9) / 8388608f) * 2f - 1f;
            data[i] = Mathf.Clamp(sample(i / (float)Rate, noise), -1f, 1f);
        }
        var clip = AudioClip.Create(name + " (temporary)", count, 1, Rate, false);
        clip.SetData(data, 0); return clip;
    }
}

/// <summary>Comfort-limited controller haptics shared by cycle-2 presenters.</summary>
public static class PhaseHaptics
{
    public static int RequestCount { get; private set; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCount() => RequestCount = 0;
    public static void Pulse(XRBaseInputInteractor input, float amplitude, float seconds)
    {
        if (!input) return;
        RequestCount++;
#if UNITY_EDITOR
        // Simulated controllers have no physical haptics; do not request unsupported capabilities.
        if (!UnityEngine.XR.XRSettings.isDeviceActive) return;
#endif
        input.SendHapticImpulse(Mathf.Clamp(amplitude, 0f, .6f), Mathf.Clamp(seconds, .01f, .25f));
    }
}
