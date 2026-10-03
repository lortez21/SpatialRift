using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>Reads the existing interactor's Trigger/Activate action while hovered.
/// Never changes production Select/Grip bindings.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RingPiece), typeof(XRSimpleInteractable))]
public sealed class RingXRInput : MonoBehaviour
{
    RingPiece ring;
    RingPuzzleController controller;
    XRSimpleInteractable interactable;
    Renderer[] visuals;
    MaterialPropertyBlock highlight;
    bool interactionEnabled = true;
    bool wasHighlighted;
    int lastTriggerFrame = -1;
    public bool IsXRHovered => interactable && interactable.isHovered;

    void Awake()
    {
        ring = GetComponent<RingPiece>();
        controller = GetComponentInParent<RingPuzzleController>();
        interactable = GetComponent<XRSimpleInteractable>();
        visuals = GetComponentsInChildren<MeshRenderer>();
        highlight = new MaterialPropertyBlock();
    }
    void Update()
    {
        if (!interactionEnabled && !(controller && controller.IsCalibrationLocked)) return;
        foreach (var hover in interactable.interactorsHovering)
            if (hover is XRBaseInputInteractor input && input.activateInput.ReadWasPerformedThisFrame()) TriggerPress(input);
        SetHighlight(IsXRHovered && ring.CanInteract);
    }
    bool TriggerPress(XRBaseInputInteractor input=null)
    {
        if (lastTriggerFrame == Time.frameCount) return false;
        lastTriggerFrame = Time.frameCount;
        if (!interactionEnabled) { if(controller)controller.NotifyLockedAttempt(input);return false; }
        return ring.TryRotateOneStep(1);
    }
    public void SetInteractionEnabled(bool value)
    {
        interactionEnabled = value;
        if (!interactable) interactable = GetComponent<XRSimpleInteractable>();
        if(!controller)controller=GetComponentInParent<RingPuzzleController>();
        // Hover remains available for local denial feedback; rotation stays gated.
        interactable.enabled = value || (controller && controller.IsCalibrationLocked);
        if (!value) SetHighlight(false);
    }
    void SetHighlight(bool value)
    {
        if (wasHighlighted == value || visuals == null) return;
        wasHighlighted = value;
        highlight.Clear();
        if (value) highlight.SetColor("_EmissionColor", new Color(0.06f, 0.85f, 1.2f));
        foreach (var r in visuals) if (r) r.SetPropertyBlock(value ? highlight : null);
    }
    void OnDisable() => SetHighlight(false);
#if UNITY_EDITOR
    public bool EditorTriggerPress() => TriggerPress();
#endif
}
