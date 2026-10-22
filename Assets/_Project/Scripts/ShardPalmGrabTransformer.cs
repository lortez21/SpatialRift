using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

/// <summary>
/// Shards use the visible palm's grip pose rather than the ray's aim pose.
/// XRI still owns selection, attach ease-in and release; flight begins after release as before.
/// Other interactables, controller roots and aiming rays are not changed.
/// </summary>
[DisallowMultipleComponent]
public sealed class ShardPalmGrabTransformer : XRGeneralGrabTransformer
{
    GripHandVisualPose hand;
    Vector3 visualCenterLocal;
    public bool UsingPalmPose { get; private set; }

    public override void OnGrab(XRGrabInteractable grab)
    {
        base.OnGrab(grab);
        hand = null;
        UsingPalmPose = false;
        if (grab.interactorsSelecting.Count != 1) return;
        var group = grab.interactorsSelecting[0].transform.GetComponentInParent<XRInteractionGroup>();
        if (group) hand = group.GetComponentInChildren<GripHandVisualPose>(true);
        visualCenterLocal = grab.transform.InverseTransformPoint(ShardVisualGeometry.VisibleBounds(grab.gameObject).center);
    }

    public override void Process(XRGrabInteractable grab, XRInteractionUpdateOrder.UpdatePhase phase, ref Pose targetPose, ref Vector3 localScale)
    {
        base.Process(grab, phase, ref targetPose, ref localScale);
        UsingPalmPose = false;
        if (phase != XRInteractionUpdateOrder.UpdatePhase.Dynamic && phase != XRInteractionUpdateOrder.UpdatePhase.OnBeforeRender) return;
        if (grab.interactorsSelecting.Count != 1 || !hand || !hand.TryGetPalmPose(out var palm)) return;
        var parentScale = grab.transform.parent ? grab.transform.parent.lossyScale : Vector3.one;
        targetPose.rotation = palm.rotation;
        targetPose.position = palm.position - palm.rotation * Vector3.Scale(visualCenterLocal, Vector3.Scale(parentScale, localScale));
        UsingPalmPose = true;
    }
}
