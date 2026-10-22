using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

/// <summary>
/// MainMenu_MR: waits for the scene's own (single) XR rig to be tracked, enables passthrough through
/// the rig's existing ARCameraManager, places the world-locked menu once in the direction the player
/// actually faces, and drives Main / Settings / START / EXIT. Listeners are added once in Awake.
/// Locomotion and turning stay locked in the menu; only the UI rays act.
/// </summary>
[DefaultExecutionOrder(-19000)]
[DisallowMultipleComponent]
public sealed partial class MainMenuController : MonoBehaviour
{
    public enum MenuState { WaitingForTracking, Appearing, Main, Settings, Transition, Starting, Results }

    [Header("Existing rig (this scene's only XR Origin)")]
    public XROrigin origin;
    public QuestTrackingBootstrap bootstrap;
    public ARCameraManager arCamera;

    [Header("Placement")]
    public Transform menuAnchor;
    public float distance = 1.5f;
    [Tooltip("Menu anchor height below the eyes (logo above, buttons below).")]
    public float belowEyes = .1f;
    public Color editorPassthroughStandIn = new Color(.035f, .055f, .068f, 1);

    [Header("UI")]
    public CanvasGroup canvasGroup;
    public CanvasGroup mainPanel, settingsPanel;
    public Button startButton, settingsButton, exitButton, backButton;
    public Slider sfxSlider, musicSlider;
    public Image sfxFill, musicFill;
    [Tooltip("Visible horizontal span of Slider_Fill.png inside its rect (normalized).")]
    public Vector2 fillVisibleRange = new Vector2(26f / 1665f, 1639f / 1665f);
    public MenuLogoAnimator logo;
    public GameObject workspace;
    public float appearSeconds = .7f, panelSwapSeconds = .3f;

    [Header("Audio")]
    public AudioMixer mixer;
    public AudioSource clickSource;
    public MenuMusicLooper music;

    [Header("Intro")]
    public IntroPortalSequence intro;

    public MenuState State { get; private set; } = MenuState.WaitingForTracking;
    public bool Placed { get; private set; }
    public Pose PlacedPose { get; private set; }
    public Vector3 PlacementHead { get; private set; }
    public Vector3 PlacementForward { get; private set; }
    public int ClickCount { get; private set; }
    public int StartPressCount { get; private set; }
    public int StartAccepted { get; private set; }
    public int ExitPressCount { get; private set; }
    public bool PassthroughRequested { get; private set; }
    public int ListenerSetups { get; private set; }

    public Vector3 CanvasBaseScale { get; private set; } = Vector3.one * .001f;
    Camera eye;
    UniversalAdditionalCameraData cameraData;
    LocomotionProvider[] locomotion;

    void Awake()
    {
        if (!origin) origin = FindFirstObjectByType<XROrigin>();
        if (!origin || !origin.Camera)
        {
            Debug.LogWarning("[MainMenu] Layout-only scene: preview/edit the Canvas here; run the game from MainMenu_MR or Maingame_MR.");
            enabled = false; return;
        }
        if (!bootstrap && origin) bootstrap = origin.GetComponent<QuestTrackingBootstrap>();
        eye = origin ? origin.Camera : Camera.main;
        if (!arCamera && eye) arCamera = eye.GetComponent<ARCameraManager>();
        if (arCamera && !results) arCamera.enabled = false; // final-home keeps the existing passthrough uninterrupted
        cameraData = eye ? eye.GetComponent<UniversalAdditionalCameraData>() : null;
        locomotion = origin ? origin.GetComponentsInChildren<LocomotionProvider>(true) : new LocomotionProvider[0];
        if (menuAnchor) menuAnchor.gameObject.SetActive(false);
        if (canvasGroup) CanvasBaseScale = canvasGroup.transform.localScale; // world-space canvas scale (mm units)

        // Listeners: exactly once per scene load.
        startButton.onClick.AddListener(OnStart);
        settingsButton.onClick.AddListener(OnSettings);
        exitButton.onClick.AddListener(OnExit);
        backButton.onClick.AddListener(OnBack);
        sfxSlider.onValueChanged.AddListener(OnSfxChanged);
        musicSlider.onValueChanged.AddListener(OnMusicChanged);
        ListenerSetups++;
    }

    void Update()
    {
        // Menu is MR-only: keep move/turn/teleport providers off. Runs before the providers (order -19000)
        // and after QuestTrackingBootstrap (-20000), which may release them once tracking is ready.
        for (int i = 0; i < locomotion.Length; i++) if (locomotion[i] && locomotion[i].enabled) locomotion[i].enabled = false;
    }

    IEnumerator Start()
    {
        sfxSlider.SetValueWithoutNotify(SpatialRiftAudioSettings.Sfx);
        musicSlider.SetValueWithoutNotify(SpatialRiftAudioSettings.Music);
        UpdateFill(sfxFill, sfxSlider.value); UpdateFill(musicFill, musicSlider.value);
        SpatialRiftAudioSettings.Apply(mixer);
        if (results) { yield return ShowFinalResults(); yield break; }
        SetGroup(canvasGroup, 0, false); SetGroup(mainPanel, 1, true); SetGroup(settingsPanel, 0, false);
        settingsPanel.gameObject.SetActive(false);

        yield return WaitForTrackedView();
        EnablePassthrough();
        yield return null;
        PlaceOnce();
        State = MenuState.Appearing;
        menuAnchor.gameObject.SetActive(true);
        for (float t = 0; t < appearSeconds; t += Time.unscaledDeltaTime)
        {
            float k = Mathf.SmoothStep(0, 1, t / appearSeconds);
            canvasGroup.alpha = k; canvasGroup.transform.localScale = CanvasBaseScale * Mathf.Lerp(.96f, 1f, k);
            yield return null;
        }
        canvasGroup.transform.localScale = CanvasBaseScale;
        SetGroup(canvasGroup, 1, true);
        State = MenuState.Main;
        if (music) music.Play();
        Debug.Log($"[MainMenu] Menu shown at {PlacedPose.position:F3} facing {PlacementForward:F2} ({distance:F2} m in front of head {PlacementHead:F3}).");
    }

    IEnumerator WaitForTrackedView()
    {
        State = MenuState.WaitingForTracking;
#if UNITY_ANDROID && !UNITY_EDITOR
        // QuestTrackingBootstrap owns startup: valid Floor tracking, one alignment, reveal. Never a second bootstrap.
        while (!bootstrap || !bootstrap.Ready || bootstrap.StartupViewHidden) yield return null;
        yield return new WaitForSecondsRealtime(.3f);
#else
        // Editor: XR Interaction Simulator (if enabled) needs a couple of frames to lift the head.
        float until = Time.realtimeSinceStartup + 1.5f;
        for (int i = 0; i < 3; i++) yield return null;
        while (Time.realtimeSinceStartup < until && eye.transform.position.y - origin.transform.position.y < .5f) yield return null;
#endif
    }

    void EnablePassthrough()
    {
        if (!eye) return;
        eye.clearFlags = CameraClearFlags.SolidColor;
        eye.backgroundColor = Color.clear;
        eye.allowHDR = false;
        if (cameraData) cameraData.renderPostProcessing = false;
#if UNITY_EDITOR
        eye.backgroundColor = editorPassthroughStandIn; // no passthrough camera in the Editor
#else
        if (arCamera) arCamera.enabled = true;
#endif
        PassthroughRequested = true;
        Debug.Log("[MainMenu] Passthrough requested through the rig's existing ARCameraManager (transparent clear, HDR/post off).");
    }

    void PlaceOnce()
    {
        if (Placed) return;
        var head = eye.transform.position;
        var forward = Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up);
        if (forward.sqrMagnitude < .01f) forward = Vector3.ProjectOnPlane(eye.transform.up, Vector3.up); // looking straight down/up
        if (forward.sqrMagnitude < .01f) forward = origin.transform.forward;
        forward.Normalize();
        float floor = origin.transform.position.y;
        float y = Mathf.Clamp(head.y - belowEyes, floor + 1.0f, floor + 1.85f);
        var position = head + forward * distance; position.y = y;
        var rotation = Quaternion.LookRotation(forward, Vector3.up); // rotate toward the player once, then world-locked
        menuAnchor.SetPositionAndRotation(position, rotation);
        PlacedPose = new Pose(position, rotation); PlacementHead = head; PlacementForward = forward; Placed = true;
    }

    // ---------- buttons ----------
    bool Busy => State == MenuState.Transition || State == MenuState.Starting || State == MenuState.Appearing || State == MenuState.WaitingForTracking;

    public void PlayClick()
    {
        if (clickSource && clickSource.clip) { clickSource.PlayOneShot(clickSource.clip); ClickCount++; }
    }

    void OnStart()
    {
        StartPressCount++;
        if (Busy || State != MenuState.Main) return; // double-START / cross-button protection
        BeginRun();
    }

    void BeginRun()
    {
        State = MenuState.Starting;
        StartAccepted++;
        PlayClick();
        SpatialRiftAudioSettings.Save();
        // Block every button; START keeps its pressed sprite (its disabled state), the others stay idle.
        startButton.interactable = false;
        if (results) { results.replayButton.interactable = false; results.menuButton.interactable = false; }
        canvasGroup.blocksRaycasts = false; canvasGroup.interactable = false;
        intro.Begin(this);
    }

    void OnSettings()
    {
        if (Busy || State != MenuState.Main) return;
        PlayClick();
        StartCoroutine(SwapPanels(mainPanel, settingsPanel, MenuState.Settings));
    }

    void OnBack()
    {
        if (Busy || State != MenuState.Settings) return;
        PlayClick();
        SpatialRiftAudioSettings.Save();
        StartCoroutine(SwapPanels(settingsPanel, mainPanel, MenuState.Main));
    }

    void OnExit()
    {
        ExitPressCount++;
        if (Busy || State != MenuState.Main) return;
        PlayClick();
        SpatialRiftAudioSettings.Save();
#if UNITY_EDITOR
        Debug.Log("[MainMenu] EXIT pressed: Application.Quit() is ignored in the Unity Editor (on Quest the application closes).");
#else
        Application.Quit();
#endif
    }

    IEnumerator SwapPanels(CanvasGroup from, CanvasGroup to, MenuState target)
    {
        State = MenuState.Transition;
        SetGroup(from, 1, false);
        to.gameObject.SetActive(true); SetGroup(to, 0, false);
        for (float t = 0; t < panelSwapSeconds; t += Time.unscaledDeltaTime)
        {
            float k = Mathf.SmoothStep(0, 1, t / panelSwapSeconds);
            from.alpha = 1 - k; to.alpha = k;
            from.transform.localScale = Vector3.one * Mathf.Lerp(1, .97f, k);
            to.transform.localScale = Vector3.one * Mathf.Lerp(.97f, 1, k);
            yield return null;
        }
        from.transform.localScale = to.transform.localScale = Vector3.one;
        SetGroup(from, 0, false); from.gameObject.SetActive(false);
        SetGroup(to, 1, true);
        State = target;
    }

    /// <summary>Raycast blocking only: Selectable visuals stay in their normal state during fades.</summary>
    static void SetGroup(CanvasGroup g, float alpha, bool raycasts)
    {
        if (!g) return;
        g.alpha = alpha; g.interactable = true; g.blocksRaycasts = raycasts;
    }

    // ---------- settings ----------
    void OnSfxChanged(float v) { SpatialRiftAudioSettings.SetSfx(mixer, v, false); UpdateFill(sfxFill, v); }
    void OnMusicChanged(float v) { SpatialRiftAudioSettings.SetMusic(mixer, v, false); UpdateFill(musicFill, v); }
    void UpdateFill(Image fill, float v) { if (fill) fill.fillAmount = v <= 0 ? 0 : Mathf.Lerp(fillVisibleRange.x, fillVisibleRange.y, v); }

    void OnApplicationPause(bool paused) { if (paused) SpatialRiftAudioSettings.Save(); }
    void OnDestroy() { SpatialRiftAudioSettings.Save(); }

    /// <summary>Called by the intro once the canvas has dissolved.</summary>
    public void HideCanvas() { SetGroup(canvasGroup, 0, false); canvasGroup.gameObject.SetActive(false); }
}
