using System;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>Two DSP-scheduled voices; overlap an authored interior section, not the silent outro.</summary>
public sealed class GameMusicLoop
{
    [Serializable]
    public sealed class Settings
    {
        public AudioClip clip;
        [Min(0)] public float introStart;
        [Min(0)] public float loopStart;
        [Min(0)] public float loopEnd;
        [Min(.1f)] public float overlap = 5;
        [Range(0, 1)] public float volume = .075f;
        [Header("World-space background sound")]
        [Min(.1f)] public float minDistance = 8;
        [Min(1)] public float maxDistance = 45;
        [Range(0, 360)] public float spread = 100;

        public bool Valid => clip && introStart >= 0 && loopStart >= 0 && overlap >= .1f
            && loopEnd <= clip.length && loopEnd > introStart + overlap * 2
            && loopEnd > loopStart + overlap * 2;
    }

    sealed class Voice
    {
        public AudioSource source;
        public AudioLowPassFilter filter;
        public double start, end;
        public float offset;
        public bool scheduled, fadeIn;
    }

    const double Lead = .15;
    readonly Settings settings;
    readonly Voice[] voices = new Voice[2];
    int latest;
    double next;
    bool running, suspended, fadingRestart;
    float cursor;
    double restartAt;
    public int ScheduledCount { get; private set; }
    public bool Running => running;
    public bool Suspended => suspended;
    public int PlayingVoices => (voices[0].source.isPlaying ? 1 : 0) + (voices[1].source.isPlaying ? 1 : 0);
    public float Cursor => running && !suspended ? Position(AudioSettings.dspTime) : cursor;

    public GameMusicLoop(Transform parent, string name, Settings config, AudioMixerGroup output)
    {
        settings = config;
        for (int i = 0; i < 2; i++)
        {
            var go = new GameObject(name + (i == 0 ? " A (runtime)" : " B (runtime)"));
            go.transform.SetParent(parent, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false; source.loop = false; source.volume = 0;
            source.spatialBlend = 1; source.dopplerLevel = 0; source.priority = 96;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = Mathf.Max(.1f, settings.minDistance);
            source.maxDistance = Mathf.Max(source.minDistance + 1, settings.maxDistance);
            source.spread = settings.spread;
            source.outputAudioMixerGroup = output; source.clip = settings.clip;
            source.bypassReverbZones = true;
            // Use the project's Meta XR HRTF, but do not add room reverb to an
            // already reverberant recording. Both crossfade voices share one location.
            var spatializer = go.AddComponent<MetaXRAudioSource>();
            spatializer.EnableSpatialization = true;
            spatializer.EnableAcoustics = false;
            spatializer.GainBoostDb = 0;
            spatializer.UpdateParameters();
            var filter = go.AddComponent<AudioLowPassFilter>();
            filter.cutoffFrequency = 22000; filter.lowpassResonanceQ = 1;
            voices[i] = new Voice { source = source, filter = filter };
        }
        if (settings.clip && settings.clip.loadState == AudioDataLoadState.Unloaded) settings.clip.LoadAudioData();
    }

    public void SetPosition(Vector3 worldPosition)
    {
        foreach (var v in voices) if (v.source) v.source.transform.position = worldPosition;
    }

    public void Play()
    {
        if (running || !settings.Valid || settings.clip.loadState != AudioDataLoadState.Loaded) return;
        running = true; suspended = false; cursor = settings.introStart;
        StartAt(cursor, false);
    }

    void StartAt(float offset, bool fade)
    {
        StopVoices();
        double now = AudioSettings.dspTime;
        // If the old voice was already inside the overlap, resume the incoming voice
        // at its equivalent position instead of jumping back to the loop start.
        offset = ResumeOffset(offset, settings.loopStart, settings.loopEnd, settings.overlap);
        latest = 0;
        Schedule(voices[0], now + Lead, offset, false);
        next = voices[0].end - settings.overlap;
        restartAt = now + Lead; fadingRestart = fade;
    }

    public static float ResumeOffset(float offset, float loopStart, float loopEnd, float overlap)
    {
        return offset >= loopEnd - overlap ? loopStart + offset - (loopEnd - overlap) : offset;
    }

    void Schedule(Voice voice, double start, float offset, bool fadeIn)
    {
        voice.source.Stop(); voice.source.volume = 0;
        voice.source.timeSamples = Mathf.Clamp(Mathf.RoundToInt(offset * settings.clip.frequency), 0, settings.clip.samples - 1);
        voice.offset = offset; voice.start = start;
        voice.end = start + settings.loopEnd - offset;
        voice.fadeIn = fadeIn; voice.scheduled = true;
        voice.source.PlayScheduled(voice.start);
        voice.source.SetScheduledEndTime(voice.end);
        ScheduledCount++;
    }

    public static float Envelope(double now, double start, double end, float overlap, bool fadeIn)
    {
        if (now < start || now >= end) return 0;
        float enter = fadeIn ? Mathf.Clamp01((float)(now - start) / overlap) : 1;
        float leave = Mathf.Clamp01((float)(end - now) / overlap);
        return Mathf.Sin(Mathf.Min(enter, leave) * Mathf.PI * .5f);
    }

    public void Tick(float gain, float cutoff)
    {
        if (!running || suspended) return;
        double now = AudioSettings.dspTime;
        if (now >= next - 1)
        {
            if (now > next - .03)
            {
                // Recover from a long frame/device audio reset; never queue audio in the past.
                StartAt(Position(now), true);
            }
            else
            {
                latest = 1 - latest;
                Schedule(voices[latest], next, settings.loopStart, true);
                next = voices[latest].end - settings.overlap;
            }
        }
        float recovery = fadingRestart ? Mathf.Clamp01((float)(now - restartAt) / .35f) : 1;
        foreach (var v in voices)
        {
            v.source.volume = Mathf.Clamp01(gain * settings.volume * recovery)
                * (v.scheduled ? Envelope(now, v.start, v.end, settings.overlap, v.fadeIn) : 0);
            v.filter.cutoffFrequency = cutoff;
        }
    }

    float Position(double now)
    {
        var v = voices[latest];
        if (now < v.start && voices[1 - latest].scheduled) v = voices[1 - latest];
        float position = v.offset + Mathf.Max(0, (float)(now - v.start));
        if (position >= settings.loopEnd)
            position = settings.loopStart + (position - settings.loopEnd) % (settings.loopEnd - settings.loopStart);
        return position;
    }

    public void Suspend(bool value)
    {
        if (!running || suspended == value) return;
        if (value) { cursor = Position(AudioSettings.dspTime); StopVoices(); }
        else StartAt(cursor, true);
        suspended = value;
    }

    void StopVoices()
    {
        foreach (var v in voices)
        {
            if (v.source) { v.source.Stop(); v.source.volume = 0; }
            v.scheduled = false;
        }
    }
    public void Stop() { StopVoices(); running = suspended = false; cursor = settings.introStart; }
    public void Dispose()
    {
        Stop();
        foreach (var v in voices) if (v.source) UnityEngine.Object.Destroy(v.source.gameObject);
    }
}
