using UnityEngine;
using UnityEngine.Audio;

/// <summary>Scene-owned score. Does not change gameplay, portal timings, SFX or menu/result music.</summary>
[DefaultExecutionOrder(250)]
[DisallowMultipleComponent]
public sealed class SpatialRiftGameMusic : MonoBehaviour
{
    public enum MusicState { Silent, Laboratory, Reality, Finale, Returning, Completed }
    [Header("Existing Music mixer channel")]
    public AudioMixerGroup musicGroup;
    public RealityShiftController reality;
    public PortalProgressController portal;
    [Header("Emitters anchored to the scene, never to the player's head")]
    public Transform laboratoryAnchor;
    public Vector3 laboratoryLocalPosition;
    public Vector3 portalLocalPosition = new Vector3(0, 1.58f, .15f);
    public Vector3 LaboratoryPosition => laboratoryAnchor
        ? laboratoryAnchor.TransformPoint(laboratoryLocalPosition) : transform.position;
    public Vector3 FinalePosition => portal
        ? portal.transform.TransformPoint(portalLocalPosition) : LaboratoryPosition;
    [Header("Original approved recordings; times in seconds")]
    public GameMusicLoop.Settings laboratory = new GameMusicLoop.Settings
        { loopStart = 14, loopEnd = 74, overlap = 5, volume = .075f,
          minDistance = 8, maxDistance = 45, spread = 100 };
    public GameMusicLoop.Settings finale = new GameMusicLoop.Settings
        { loopStart = 40, loopEnd = 112, overlap = 6, volume = .11f,
          minDistance = 2.5f, maxDistance = 30, spread = 70 };
    [Header("Transitions")]
    [Min(.1f)] public float crossfadeSeconds = 2.2f;
    [Min(.1f)] public float returnFadeSeconds = 1.6f;
    [Range(0, 1)] public float realityLevel = .55f;
    [Range(500, 22000)] public float realityLowPassHz = 2600;
    public MusicState Current { get; private set; }
    public float LaboratoryGain { get; private set; }
    public float FinaleGain { get; private set; }
    public float FilterHz { get; private set; } = 22000;
    public GameMusicLoop LaboratoryLoop { get; private set; }
    public GameMusicLoop FinaleLoop { get; private set; }
    public bool IsSuspended { get; private set; }
    PortalReturnController passage;
    bool appPaused, focusLost, terminal;
    float filterBlend;
#if UNITY_EDITOR
    // Explicit, nonserialized test input. Never part of a player build or a saved scene.
    public MusicState? EditorStateOverride { get; set; }
#endif

    void OnEnable()
    {
        terminal = false;
        if (!musicGroup || !laboratory.Valid || !finale.Valid)
        {
            Debug.LogError("[GameMusic] Assign Music mixer and valid clip windows before enabling.", this);
            enabled = false; return;
        }
        LaboratoryLoop = new GameMusicLoop(transform, "Laboratory", laboratory, musicGroup);
        FinaleLoop = new GameMusicLoop(transform, "Finale", finale, musicGroup);
        UpdateEmitterPositions();
        SpatialRiftFlow.GameCompleted += OnCompleted;
        AudioSettings.OnAudioConfigurationChanged += OnAudioConfigurationChanged;
    }

    public static MusicState Resolve(bool gameplay, bool completed, RealityShiftController.RealityLayer layer,
        PortalFinaleController.State portalState, PortalReturnController.ReturnState returnState)
    {
        if (completed || layer == RealityShiftController.RealityLayer.Home) return MusicState.Completed;
        if (!gameplay) return MusicState.Silent;
        // Preparing passthrough is reversible and not yet a crossing: retain the finale.
        if (returnState == PortalReturnController.ReturnState.Crossing) return MusicState.Returning;
        if (portalState == PortalFinaleController.State.Converging || portalState == PortalFinaleController.State.Opening
            || portalState == PortalFinaleController.State.Open) return MusicState.Finale;
        if (layer == RealityShiftController.RealityLayer.Reality || layer == RealityShiftController.RealityLayer.TransitionToReality)
            return MusicState.Reality;
        return MusicState.Laboratory;
    }

    void LateUpdate()
    {
        if (LaboratoryLoop == null || FinaleLoop == null) return;
        UpdateEmitterPositions();
        if (!passage && reality) passage = reality.GetComponent<PortalReturnController>();
        var target = Resolve(SpatialRiftFlow.GameplayActive, terminal || SpatialRiftFlow.IsGameCompleted,
            reality ? reality.Layer : RealityShiftController.RealityLayer.Laboratory,
            portal && portal.Finale ? portal.Finale.Current : PortalFinaleController.State.Dormant,
            passage ? passage.Current : PortalReturnController.ReturnState.Waiting);
#if UNITY_EDITOR
        if (EditorStateOverride.HasValue) target = EditorStateOverride.Value;
#endif
        Current = target;
        bool suspended = appPaused || focusLost || Time.timeScale <= 0 || AudioListener.pause;
        LaboratoryLoop.Suspend(suspended); FinaleLoop.Suspend(suspended);
        IsSuspended = suspended;
        if (suspended) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime, .1f);
        bool lab = target == MusicState.Laboratory || target == MusicState.Reality;
        bool end = target == MusicState.Finale;
        if (lab) LaboratoryLoop.Play();
        if (end) FinaleLoop.Play();
        float labTarget = lab ? (target == MusicState.Reality ? realityLevel : 1) : 0;
        float seconds = target == MusicState.Returning ? returnFadeSeconds : crossfadeSeconds;
        LaboratoryGain = Mathf.MoveTowards(LaboratoryGain, labTarget, dt / Mathf.Max(.1f, seconds));
        FinaleGain = Mathf.MoveTowards(FinaleGain, end ? 1 : 0, dt / Mathf.Max(.1f, seconds));
        filterBlend = Mathf.MoveTowards(filterBlend, target == MusicState.Reality ? 1 : 0, dt);
        FilterHz = Mathf.Exp(Mathf.Lerp(Mathf.Log(22000), Mathf.Log(realityLowPassHz), filterBlend));
        LaboratoryLoop.Tick(LaboratoryGain, FilterHz);
        FinaleLoop.Tick(FinaleGain, 22000);
        // A failed crossing can recover the same score position. Stop only after confirmed completion.
        if (target == MusicState.Completed || target == MusicState.Silent)
        {
            if (LaboratoryGain <= 0) LaboratoryLoop.Stop();
            if (FinaleGain <= 0) FinaleLoop.Stop();
        }
        else if (end && LaboratoryGain <= 0) LaboratoryLoop.Stop();
        else if (lab && FinaleGain <= 0) FinaleLoop.Stop();
    }

    void UpdateEmitterPositions()
    {
        // LabRoot can be hidden in Reality Mode. The independent audio system
        // retains its anchored position and continues the same recording quietly.
        LaboratoryLoop?.SetPosition(LaboratoryPosition);
        FinaleLoop?.SetPosition(FinalePosition);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(.3f, .8f, 1);
        Gizmos.DrawWireSphere(LaboratoryPosition, .25f);
        Gizmos.color = new Color(.8f, .4f, 1);
        Gizmos.DrawWireSphere(FinalePosition, .25f);
    }

    void OnCompleted()
    {
        terminal = true;
        // Results load additively: never leak the game score into the existing menu/result soundtrack.
        LaboratoryGain = FinaleGain = 0;
        LaboratoryLoop?.Stop(); FinaleLoop?.Stop();
    }
    void OnApplicationPause(bool value) { appPaused = value; if (value) SuspendNow(); }
    void OnApplicationFocus(bool focused)
    {
#if !UNITY_EDITOR
        focusLost = !focused; if (!focused) SuspendNow();
#endif
    }
    void SuspendNow() { LaboratoryLoop?.Suspend(true); FinaleLoop?.Suspend(true); }
    void OnAudioConfigurationChanged(bool changed) { SuspendNow(); }
    void OnDisable()
    {
        SpatialRiftFlow.GameCompleted -= OnCompleted;
        AudioSettings.OnAudioConfigurationChanged -= OnAudioConfigurationChanged;
        LaboratoryLoop?.Dispose(); FinaleLoop?.Dispose();
        LaboratoryLoop = FinaleLoop = null;
        LaboratoryGain = FinaleGain = 0; Current = MusicState.Silent;
    }
}
