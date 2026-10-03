using System;
using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// One rotating beam reflector. Ray + Trigger (XRI Activate) turns the head 45° in one direction;
/// 8 discrete positions. Not grabbable. Locked until the purple route is known.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(XRSimpleInteractable))]
public sealed class ReflectorUnit : MonoBehaviour
{
    public const int Steps = 8;
    [Tooltip("Rotating part (mirror + frame). Its +Z axis is the mirror normal.")]
    public Transform head;
    [Range(0, Steps - 1)] public int initialStep;
    [Range(0, Steps - 1)] public int correctStep;
    public int glyph;
    [Min(.05f)] public float rotateSeconds = .22f;
    public Renderer[] highlightRenderers = new Renderer[0];
    public Renderer mirrorRenderer;
    public LineRenderer[] glyphLines = new LineRenderer[0];
    public Renderer glyphFrame;
    [ColorUsage(false, true)] public Color color = new Color(.62f, .24f, 1f);
    [Tooltip("Mirror half-width used by the beam (metres).")] public float mirrorHalfWidth = .17f;
    [Tooltip("Blocking radius of the head frame (metres).")] public float bodyRadius = .14f;

    public int Step { get; private set; }
    public bool Unlocked { get; private set; }
    public bool Rotating { get; private set; }
    public bool SymbolActive { get; private set; }
    public int RotationCount { get; private set; }
    public int LockedPressCount { get; private set; }
    public XRBaseInputInteractor LastInteractor { get; private set; }
    public bool IsHovered => interactable && interactable.isHovered;
    public event Action<ReflectorUnit> Rotated;
    public event Action<ReflectorUnit> LockedPressed;
    public PhaseAudio audioSet;

    XRSimpleInteractable interactable;
    MaterialPropertyBlock block;
    float flash, symbolGlow, hoverGlow;
    int lastPressFrame = -1;
    Coroutine turning;
    float baseYaw;

    /// <summary>Horizontal mirror normal of the current (animated) head pose.</summary>
    public Vector3 Normal { get { var f = head.forward; f.y = 0; return f.sqrMagnitude > .0001f ? f.normalized : Vector3.forward; } }
    public Vector3 Center => head.position;
    public static Vector3 NormalForStep(float baseYaw, int step) => Quaternion.Euler(0, baseYaw + step * 45f, 0) * Vector3.forward;
    public float BaseYaw => baseYaw;

    void Awake()
    {
        interactable = GetComponent<XRSimpleInteractable>();
        block = new MaterialPropertyBlock();
        baseYaw = transform.eulerAngles.y;
        ResetState();
    }

    public void ResetState()
    {
        if (turning != null) StopCoroutine(turning);
        turning = null; Rotating = false;
        Step = initialStep; Unlocked = false; SymbolActive = false; symbolGlow = 0; flash = 0;
        ApplyYaw(Step);
        UpdateVisuals(true);
    }

    void ApplyYaw(float step) => head.localRotation = Quaternion.Euler(0, step * 45f, 0);

    public void SetUnlocked(bool value) { Unlocked = value; if (!value) hoverGlow = 0; }
    public void SetSymbolActive(bool value) => SymbolActive = value;
    public void Flash(float amount = 1f) => flash = Mathf.Max(flash, amount);

    void Update()
    {
        foreach (var hover in interactable.interactorsHovering)
            if (hover is XRBaseInputInteractor input && input.activateInput.ReadWasPerformedThisFrame()) Press(input);
        UpdateVisuals(false);
    }

    /// <summary>One Trigger press. Same-frame duplicates and presses during the 45° animation are ignored.</summary>
    public bool Press(XRBaseInputInteractor input = null)
    {
        if (lastPressFrame == Time.frameCount) return false;
        lastPressFrame = Time.frameCount;
        if (input) LastInteractor = input;
        if (!Unlocked)
        {
            LockedPressCount++;
            if (audioSet) audioSet.Play(PhaseAudio.Cue.Locked, head.position);
            LockedPressed?.Invoke(this);
            return false;
        }
        if (Rotating) return false;
        int from = Step;
        Step = (Step + 1) % Steps; RotationCount++;
        turning = StartCoroutine(Turn(from));
        if (audioSet) audioSet.Play(PhaseAudio.Cue.ReflectorRotate, head.position, .95f + .1f * (Step % 2));
        PhaseHaptics.Pulse(input, .06f, .03f);
        return true;
    }

    IEnumerator Turn(int from)
    {
        Rotating = true;
        for (float t = 0; t < rotateSeconds; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0, 1, t / rotateSeconds);
            ApplyYaw(from + k);
            Rotated?.Invoke(this);
            yield return null;
        }
        ApplyYaw(Step); Rotating = false; turning = null;
        Rotated?.Invoke(this);
    }

    void UpdateVisuals(bool force)
    {
        float dt = Time.deltaTime;
        flash = Mathf.Max(0, flash - dt * 2.2f);
        symbolGlow = Mathf.MoveTowards(symbolGlow, SymbolActive ? 1 : 0, dt / .8f);
        hoverGlow = Mathf.MoveTowards(hoverGlow, IsHovered && Unlocked ? 1 : 0, dt / .12f);
        if (!force && Time.frameCount % 2 == 1 && flash <= 0 && hoverGlow <= 0 && (symbolGlow <= 0 || symbolGlow >= 1)) return;
        var highlight = color * (hoverGlow * .55f + flash * 1.6f);
        foreach (var r in highlightRenderers)
        {
            if (!r) continue;
            block.Clear(); block.SetColor("_EmissionColor", highlight); r.SetPropertyBlock(block);
        }
        if (mirrorRenderer)
        {
            block.Clear(); block.SetColor("_EmissionColor", color * (.08f + flash * .9f + hoverGlow * .15f)); mirrorRenderer.SetPropertyBlock(block);
        }
        float glow = Mathf.Lerp(.04f, 1.1f, symbolGlow) + flash * .8f;
        foreach (var g in glyphLines) PhaseGlyphs.Tint(g, block, color * glow);
        if (glyphFrame) PhaseGlyphs.Tint(glyphFrame, block, color * Mathf.Lerp(.03f, .35f, symbolGlow));
    }

#if UNITY_EDITOR
    public bool EditorPress() => Press(null);
    public void EditorSetStep(int step) { if (turning != null) StopCoroutine(turning); turning = null; Rotating = false; Step = ((step % Steps) + Steps) % Steps; ApplyYaw(Step); Rotated?.Invoke(this); }
#endif
}
