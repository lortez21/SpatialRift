using System;
using UnityEngine;

/// <summary>
/// Cycle 3 temporary, replaceable sound set (procedural, low-gain, short attacks), same principle as the cycle-2
/// PhaseAudio: every cue may receive a final AudioClip in the Inspector. Pooled spatial voices; lives outside LabRoot
/// so MR cues keep working while the laboratory is dissolved.
/// </summary>
[DisallowMultipleComponent]
public sealed class RedAudio : MonoBehaviour
{
    public enum Cue
    {
        SectorAlarm, Grab, Place, Latch, Negative, Positive, DiagnosticCrank, DiagnosticSpin, Spark, GyroClick, GyroHum,
        Pump, Hiss, Piston, CoreUnstable, CoreSeat, Seal, Dissolve, SystemsHum, DoorUnlock, ButtonHold, ButtonConfirm,
        LockOpen, Vent, HeavySlide, ShardStabilize, Locked
    }

    [Serializable]
    public sealed class CueSettings
    {
        public Cue cue;
        public AudioClip clip;
        [Range(0f, 1f)] public float volume = .35f;
        [Min(.5f)] public float maxDistance = 6f;
    }

    [SerializeField] CueSettings[] cues = new CueSettings[0];
    [SerializeField, Range(0f, 1f)] float masterVolume = .8f;
    [SerializeField, Min(2)] int poolSize = 8;

    AudioSource[] pool; int next;
    AudioClip[] generated; CueSettings[] lookup;
    public int PlayCount { get; private set; }
    public Cue LastCue { get; private set; }

    void Awake()
    {
        int count = Enum.GetValues(typeof(Cue)).Length;
        lookup = new CueSettings[count]; generated = new AudioClip[count];
        foreach (var c in cues) if (c != null) lookup[(int)c.cue] = c;
        for (int i = 0; i < count; i++)
        {
            if (lookup[i] == null) lookup[i] = new CueSettings { cue = (Cue)i, volume = DefaultVolume((Cue)i), maxDistance = DefaultDistance((Cue)i) };
            if (!lookup[i].clip) generated[i] = Synthesize((Cue)i);
        }
        pool = new AudioSource[poolSize];
        for (int i = 0; i < pool.Length; i++) pool[i] = Source("Red cue voice " + (i + 1), transform);
    }

    static float DefaultVolume(Cue c) => c == Cue.SectorAlarm ? .16f : c == Cue.SystemsHum || c == Cue.GyroHum ? .18f : c == Cue.HeavySlide || c == Cue.Vent ? .38f : .3f;
    static float DefaultDistance(Cue c) => c == Cue.SectorAlarm || c == Cue.HeavySlide || c == Cue.Vent ? 12f : 6f;

    static AudioSource Source(string name, Transform parent)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        var s = go.AddComponent<AudioSource>(); s.playOnAwake = false; s.spatialBlend = 1; s.dopplerLevel = 0;
        s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = .4f; s.maxDistance = 6; return s;
    }

    public AudioClip Clip(Cue c) => lookup != null && lookup[(int)c].clip ? lookup[(int)c].clip : generated != null ? generated[(int)c] : null;

    public AudioSource Play(Cue cue, Vector3 at, float pitch = 1f, float volume = 1f)
    {
        if (pool == null) return null;
        var clip = Clip(cue); if (!clip) return null;
        var c = lookup[(int)cue]; var s = pool[next]; next = (next + 1) % pool.Length;
        s.Stop(); s.transform.position = at; s.clip = clip; s.loop = false; s.pitch = pitch;
        s.volume = c.volume * masterVolume * volume; s.maxDistance = c.maxDistance; s.Play();
        PlayCount++; LastCue = cue; return s;
    }

    public AudioSource Loop(Cue cue, Transform parent, string name)
    {
        var s = Source(name, parent ? parent : transform); s.clip = Clip(cue); s.loop = true; s.volume = 0;
        s.maxDistance = lookup != null ? lookup[(int)cue].maxDistance : 6; return s;
    }
    public float Volume(Cue cue) => lookup != null ? lookup[(int)cue].volume * masterVolume : .3f;

    void OnDestroy() { if (generated != null) foreach (var g in generated) if (g) Destroy(g); }

    // ---------- procedural placeholders ----------
    const int Rate = 22050;
    static AudioClip Synthesize(Cue cue)
    {
        switch (cue)
        {
            case Cue.SectorAlarm: return Build("Sector alarm", 1.6f, (t, n) => (Sq(t < .8f ? 660 : 520, t) * .5f) * Env(t, 1.6f, .02f, .2f) * .25f);
            case Cue.Grab: return Build("Grab", .18f, (t, n) => (Sin(420, t) + n * .25f) * Dec(t, 28) * .4f);
            case Cue.Place: return Build("Place", .25f, (t, n) => (Sin(160, t) * Dec(t, 16) + n * Dec(t, 60) * .4f) * .55f);
            case Cue.Latch: return Build("Latch", .2f, (t, n) => (Sin(1200, t) * Dec(t, 70) + Sin(220, t) * Dec(t, 25) * .7f + n * Dec(t, 90) * .5f) * .5f);
            case Cue.Negative: return Build("Negative", .4f, (t, n) => (Sweep(t, .4f, 300, 180) + .3f * Sweep(t, .4f, 600, 360)) * Env(t, .4f, .01f, .15f) * .26f);
            case Cue.Positive: return Build("Positive", .55f, (t, n) => (Sin(660, t) + .6f * Sin(990, t)) * Dec(t, 6) * Env(t, .55f, .005f, .1f) * .26f);
            case Cue.DiagnosticCrank: return Build("Crank tick", .09f, (t, n) => (Sin(900, t) * Dec(t, 90) + n * Dec(t, 120) * .6f) * .4f);
            case Cue.DiagnosticSpin: return Build("Diagnostic spin", 1.6f, (t, n) => Sweep(t, 1.6f, 220, 520) * (.8f + .2f * Mathf.Sin(t * 50)) * Env(t, 1.6f, .1f, .4f) * .22f);
            case Cue.Spark: return Build("Spark", .45f, (t, n) => n * Dec(t, 9) * (.5f + .5f * Mathf.Sin(t * 400)) * .4f);
            case Cue.GyroClick: return Build("Gyro click", .22f, (t, n) => (Sin(1500, t) * Dec(t, 60) + Sin(500, t) * Dec(t, 30)) * .35f);
            case Cue.GyroHum: return Loop("Gyro hum", 2f, (t, n) => (Sin(140, t) + .4f * Sin(280, t)) * .25f);
            case Cue.Pump: return Build("Pump", .35f, (t, n) => (Sweep(t, .35f, 120, 70) + n * .3f) * Env(t, .35f, .02f, .15f) * .4f);
            case Cue.Hiss: return Build("Hiss", .9f, (t, n) => n * Env(t, .9f, .05f, .4f) * .28f);
            case Cue.Piston: return Build("Piston", .2f, (t, n) => (Sin(260, t) * Dec(t, 30) + n * Dec(t, 70) * .3f) * .4f);
            case Cue.CoreUnstable: return Loop("Core unstable", 1.2f, (t, n) => (Sin(90, t) * (.6f + .4f * Mathf.Sin(t * 30)) + n * .15f) * .3f);
            case Cue.CoreSeat: return Build("Core seat", .9f, (t, n) => (Sin(330, t) + .7f * Sin(495, t) + .4f * Sin(660, t)) * Dec(t, 3.5f) * Env(t, .9f, .01f, .2f) * .22f);
            case Cue.Seal: return Build("Seal", 1.2f, (t, n) => (Sweep(t, 1.2f, 90, 45) * .7f + Sin(880, t) * Dec(t, 4) * .3f) * Env(t, 1.2f, .02f, .3f) * .4f);
            case Cue.Dissolve: return Build("Dissolve", 1.1f, (t, n) => (Sweep(t, 1.1f, 900, 1800) * .4f + n * .2f) * Env(t, 1.1f, .1f, .5f) * .18f);
            case Cue.SystemsHum: return Loop("Systems hum", 2f, (t, n) => (Sin(60, t) + .5f * Sin(120, t) + .2f * Sin(181, t)) * .25f);
            case Cue.DoorUnlock: return Build("Door unlock", .8f, (t, n) => (Sin(523, t) * Env(t, .4f, .01f, .1f) + (t > .25f ? Sin(784, t - .25f) * Dec(t - .25f, 4) : 0)) * .28f);
            case Cue.ButtonHold: return Build("Button hold", 1.1f, (t, n) => Sweep(t, 1.1f, 300, 760) * Env(t, 1.1f, .05f, .05f) * .2f);
            case Cue.ButtonConfirm: return Build("Button confirm", .4f, (t, n) => (Sin(880, t) + Sin(1320, t) * .5f) * Dec(t, 8) * .3f);
            case Cue.LockOpen: return Build("Heavy lock", .5f, (t, n) => (Sin(70, t) * Dec(t, 8) + n * Dec(t, 25) * .6f + Sin(1100, t) * Dec(t, 60) * .3f) * .6f);
            case Cue.Vent: return Build("Vent", 2.4f, (t, n) => n * Env(t, 2.4f, .03f, 1.2f) * (.7f + .3f * Mathf.Sin(t * 13)) * .4f);
            case Cue.HeavySlide: return Build("Heavy slide", 2.6f, (t, n) => (Sin(48, t) * .6f + n * .25f + Sin(96, t) * .2f) * Env(t, 2.6f, .25f, .45f) * .45f);
            case Cue.ShardStabilize: return Build("Shard stabilize", 1.6f, Motif);
            case Cue.Locked: return Build("Locked", .14f, (t, n) => (Sin(140, t) + n * .3f) * Dec(t, 35) * .35f);
        }
        return null;
    }
    static readonly float[] Notes = { 392f, 466.16f, 587.33f, 783.99f };
    static float Motif(float t, float n)
    {
        float v = 0;
        for (int i = 0; i < Notes.Length; i++) { float s = i * .2f; if (t < s) continue; float l = t - s; v += (Sin(Notes[i], l) + .35f * Sin(Notes[i] * 2, l)) * Dec(l, 3f) * Mathf.Min(1, l * 120); }
        return v * Env(t, 1.6f, .005f, .3f) * .15f;
    }
    static float Sin(float f, float t) => Mathf.Sin(2 * Mathf.PI * f * t);
    static float Sq(float f, float t) => Mathf.Sign(Mathf.Sin(2 * Mathf.PI * f * t)) * .6f + Sin(f, t) * .4f;
    static float Dec(float t, float k) => Mathf.Exp(-k * t);
    static float Env(float t, float len, float a, float r) => Mathf.Clamp01(t / Mathf.Max(.001f, a)) * Mathf.Clamp01((len - t) / Mathf.Max(.001f, r));
    static float Sweep(float t, float len, float f0, float f1) { float k = (f1 - f0) / len; return Mathf.Sin(2 * Mathf.PI * (f0 * t + .5f * k * t * t)); }
    static AudioClip Loop(string name, float seconds, Func<float, float, float> f) => Build(name, seconds, f);
    static AudioClip Build(string name, float seconds, Func<float, float, float> sample)
    {
        int count = Mathf.CeilToInt(seconds * Rate); var data = new float[count]; uint seed = 1234567u;
        for (int i = 0; i < count; i++) { seed = seed * 1664525u + 1013904223u; float noise = ((seed >> 9) / 8388608f) * 2f - 1f; data[i] = Mathf.Clamp(sample(i / (float)Rate, noise), -1, 1); }
        var clip = AudioClip.Create(name + " (temporary)", count, 1, Rate, false); clip.SetData(data, 0); return clip;
    }
}
