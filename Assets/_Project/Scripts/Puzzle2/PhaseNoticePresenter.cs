using UnityEngine;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Small world-space toast shown when X is held without a phase task ("Фазовый сигнал не
/// обнаружен") or while a shift is blocked. Quiet negative tone + weak haptic. Never opens
/// passthrough. Built lazily once; no per-frame allocations.
/// </summary>
[DisallowMultipleComponent]
public sealed class PhaseNoticePresenter : MonoBehaviour
{
    public RealityShiftController reality;
    public XROrigin origin;
    public Transform leftController;
    public XRBaseInputInteractor leftInteractor;
    public TMP_FontAsset font;
    public Material glassMaterial;
    public Material energyMaterial;
    public PhaseAudio audioSet;
    [ColorUsage(false, true)] public Color color = new Color(.62f, .24f, 1f);
    [Min(.5f)] public float showSeconds = 1.8f;

    public string Text => label ? label.text : "";
    public bool IsVisible => root && root.gameObject.activeSelf;
    public int ShowCount { get; private set; }

    Transform root;
    TextMeshPro label;
    MeshRenderer plate;
    LineRenderer edge;
    MaterialPropertyBlock block;
    float shownAt = -10;
    bool subscribed;

    void OnEnable() { if (reality && !subscribed) { reality.ShiftDenied += Show; subscribed = true; } }
    void OnDisable() { if (reality && subscribed) reality.ShiftDenied -= Show; subscribed = false; }

    void Build()
    {
        block = new MaterialPropertyBlock();
        root = PhaseVisuals.Child("Phase notice (world space)", transform).transform;
        plate = PhaseVisuals.Plate("Glass", root, glassMaterial, .24f, .06f, .008f);
        edge = PhaseVisuals.Line("Edge", root, energyMaterial, .0009f, new Vector3(-.112f, .03f, -.002f), new Vector3(.112f, .03f, -.002f), new Vector3(.12f, .022f, -.002f), new Vector3(.12f, -.022f, -.002f), new Vector3(.112f, -.03f, -.002f), new Vector3(-.112f, -.03f, -.002f), new Vector3(-.12f, -.022f, -.002f), new Vector3(-.12f, .022f, -.002f), new Vector3(-.112f, .03f, -.002f));
        label = PhaseVisuals.Text("Notice", root, font, "", .13f, new Vector2(.23f, .05f));
        label.transform.localPosition = new Vector3(0, 0, -.004f);
        root.gameObject.SetActive(false);
    }

    public void Show(string message)
    {
        if (!root) Build();
        ShowCount++; shownAt = Time.unscaledTime;
        label.text = string.IsNullOrEmpty(message) ? RealityShiftController.NoPhaseSignal : message;
        var eye = origin ? origin.Camera.transform : Camera.main ? Camera.main.transform : null;
        Vector3 at;
        if (leftController && leftController.gameObject.activeInHierarchy) at = leftController.position + Vector3.up * .11f;
        else if (eye) at = eye.position + PhaseRoomPlacement.Horizontal(eye.forward) * .55f - Vector3.up * .25f;
        else at = transform.position;
        Vector3 look = eye ? at - eye.position : Vector3.forward;
        root.SetPositionAndRotation(at, Quaternion.LookRotation(look.sqrMagnitude > .0001f ? look : Vector3.forward, Vector3.up));
        root.gameObject.SetActive(true);
        if (audioSet) audioSet.Play(PhaseAudio.Cue.Denied, at);
        PhaseHaptics.Pulse(leftInteractor, .05f, .05f);
    }

    void Update()
    {
        if (!root || !root.gameObject.activeSelf) return;
        float age = Time.unscaledTime - shownAt;
        float fade = Mathf.Clamp01(age / .12f) * Mathf.Clamp01((showSeconds - age) / .35f);
        // The shared notice keeps its original purple theme outside the red task. Never mutate the
        // serialized purple materials: the active red phase supplies only a per-renderer presentation tint.
        bool redPhase = reality && reality.ActivePhase is RedCycleDirector;
        var accent = redPhase ? reality.ActivePhase.PhaseColor : color;
        var background = redPhase ? new Color(.035f, .009f, .014f, .94f) : new Color(.02f, .01f, .035f, .9f);
        PhaseVisuals.Tint(plate, block, background, fade, 1 - fade);
        PhaseGlyphs.Tint(edge, block, accent * (.6f * fade));
        label.alpha = fade;
        if (age >= showSeconds) root.gameObject.SetActive(false);
    }
}
