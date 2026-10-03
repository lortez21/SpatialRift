using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// Persistent volume settings (PlayerPrefs) for the shared SpatialRift_Master mixer.
/// MUSIC drives the Music group; SOUND EFFECTS drives the SFX group (UI, portal, voice, lab SFX).
/// </summary>
public static class SpatialRiftAudioSettings
{
    public const string MusicKey = "SR_Volume_Music";
    public const string SfxKey = "SR_Volume_SFX";
    public const string MusicParameter = "MusicVolume";
    public const string SfxParameter = "SFXVolume";
    public const float DefaultMusic = .8f, DefaultSfx = 1f;

    public static float Music => Mathf.Clamp01(PlayerPrefs.GetFloat(MusicKey, DefaultMusic));
    public static float Sfx => Mathf.Clamp01(PlayerPrefs.GetFloat(SfxKey, DefaultSfx));

    /// <summary>Linear slider value (0..1) to mixer attenuation in dB.</summary>
    public static float ToDecibels(float linear) => linear <= .0001f ? -80f : Mathf.Max(-80f, 20f * Mathf.Log10(linear));

    public static void SetMusic(AudioMixer mixer, float value, bool save)
    {
        value = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(MusicKey, value);
        if (mixer) mixer.SetFloat(MusicParameter, ToDecibels(value));
        if (save) PlayerPrefs.Save();
    }

    public static void SetSfx(AudioMixer mixer, float value, bool save)
    {
        value = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(SfxKey, value);
        if (mixer) mixer.SetFloat(SfxParameter, ToDecibels(value));
        if (save) PlayerPrefs.Save();
    }

    public static void Apply(AudioMixer mixer)
    {
        if (!mixer) return;
        mixer.SetFloat(MusicParameter, ToDecibels(Music));
        mixer.SetFloat(SfxParameter, ToDecibels(Sfx));
    }

    public static void Save() => PlayerPrefs.Save();
}
