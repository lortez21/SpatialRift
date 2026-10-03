using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[RequireComponent(typeof(XRSimpleInteractable))]
public sealed class PhaseCalibrationTarget : MonoBehaviour
{
    XRSimpleInteractable interactable;
    void Awake()=>interactable=GetComponent<XRSimpleInteractable>();
    public bool IsAimed => interactable && interactable.isHovered;
    public bool IsHeld
    {
        get
        {
            if(!interactable||!interactable.enabled)return false;
            foreach(var hover in interactable.interactorsHovering)
                if(hover is XRBaseInputInteractor input && input.activateInput.ReadIsPerformed())return true;
            return false;
        }
    }
    public void SetInteractable(bool value){if(interactable)interactable.enabled=value;GetComponent<Collider>().enabled=value;}
}
