using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// One per scene. Applies the saved volumes to the mixer and routes every AudioSource that has no
/// mixer output yet to the SFX group (sources already assigned, e.g. the menu music, are kept).
/// Sweeps at scene start and then every sweepSeconds — never per frame.
/// Lives in its own file so Unity serializes a real script reference (a MonoBehaviour declared in a
/// file with a different name is stored as an inline MonoScript and breaks in player builds).
/// </summary>
[DefaultExecutionOrder(-500)]
[DisallowMultipleComponent]
public sealed class SpatialRiftAudioRouter : MonoBehaviour
{
    public AudioMixer mixer;
    public AudioMixerGroup musicGroup;
    public AudioMixerGroup sfxGroup;
    public static SpatialRiftAudioRouter Current { get; private set; }
    public int RoutedCount { get; private set; }

    void OnEnable() => Current = this;
    void OnDisable() { if (Current == this) Current = null; }

    System.Collections.IEnumerator Start()
    {
        SpatialRiftAudioSettings.Apply(mixer); // mixer parameters cannot be set in Awake
        RouteAll();
        // Pools created in other components' Start (e.g. lab presentation) are caught one frame later.
        yield return null; yield return null;
        RouteAll();
        // Lazily built presentations (e.g. the blue shard flight) add sources later. A slow sweep
        // (one small array every few seconds, never per frame) keeps them on the SFX slider.
        var wait = new WaitForSecondsRealtime(sweepSeconds);
        while (sweepSeconds > 0) { yield return wait; RouteAll(); }
    }
    [Tooltip("Seconds between low-frequency sweeps for lazily created AudioSources (0 = start only).")]
    public float sweepSeconds = 3f;

    public void RouteAll()
    {
        if (!sfxGroup) return;
        var sources = FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int routed = 0;
        foreach (var s in sources)
            if (s && s.gameObject.scene == gameObject.scene && s.outputAudioMixerGroup == null) { s.outputAudioMixerGroup = sfxGroup; routed++; }
        RoutedCount += routed;
        if (routed > 0) Debug.Log($"[SpatialRiftAudio] Routed {routed} AudioSource(s) to the SFX group in {gameObject.scene.name}.");
    }

    public void RouteSfx(AudioSource source) { if (source && sfxGroup && !source.outputAudioMixerGroup) source.outputAudioMixerGroup = sfxGroup; }
}
