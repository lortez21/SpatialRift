using System.Linq;
using UnityEngine;

public sealed partial class RealityShiftController
{
    public bool FinalReturnInProgress { get; private set; }
    public bool RunCompleted { get; private set; }
    bool finalSnapshot;
    bool finalArWasEnabled;
    bool finalLocomotionRestorePending;

    public bool FinalPassthroughReady
    {
        get
        {
#if UNITY_EDITOR
            return FinalReturnInProgress;
#else
            return FinalReturnInProgress && arCamera && arCamera.subsystem != null && arCamera.subsystem.running;
#endif
        }
    }

    // This path deliberately never starts an MR puzzle or room capture workflow.
    public bool PrepareFinalReturn()
    {
        if (FinalReturnInProgress || RunCompleted || IsTransitioning || Layer != RealityLayer.Laboratory
            || !portal || !portal.Finale || !portal.Finale.IsOpen || !origin || !eye || !dissolve || !dissolve.labRoot
            || transform.IsChildOf(dissolve.labRoot) || origin.transform.IsChildOf(dissolve.labRoot)) return false;
#if !UNITY_EDITOR
        if (!arCamera) return false;
#endif
        var startup = origin.GetComponent<QuestTrackingBootstrap>();
        if (startup && !startup.CanInteract) return false;
        clearFlags=eye.clearFlags; background=eye.backgroundColor; hdr=eye.allowHDR;
        post=cameraData && cameraData.renderPostProcessing;
        locomotionEnabled=locomotion.Select(p=>p && p.enabled).ToArray();
        foreach(var p in locomotion) if(p) p.enabled=false;
        finalArWasEnabled=arCamera && arCamera.enabled;
        finalSnapshot=true; FinalReturnInProgress=true; Layer=RealityLayer.ReturningHome;
        HoldProgress=0; latched=true;
#if !UNITY_EDITOR
        arCamera.enabled=true;
#endif
        PublishPresentation();
        return true;
    }

    public void RevealFinalPassthrough()
    {
        if(!FinalPassthroughReady)return;
        eye.clearFlags=CameraClearFlags.SolidColor; eye.backgroundColor=Color.clear;
        eye.allowHDR=false; if(cameraData)cameraData.renderPostProcessing=false;
#if UNITY_EDITOR
        IsEditorPassthrough=true;
        eye.backgroundColor=new Color(.035f,.055f,.068f,1);
#endif
    }

    internal void CompleteFinalReturn(float acceptedAt)
    {
        // Caller validates subsystem readiness before synchronous final cleanup.
        KeepHomeTrackingStable();
        FinalReturnInProgress=false; RunCompleted=true; Layer=RealityLayer.Home;
        transientMessage=""; messageUntil=0; Message=""; HoldProgress=0; latched=true;
        PublishPresentation();
        SpatialRiftFlow.RaiseFinalPortalEntered(acceptedAt);
        SpatialRiftFlow.RaiseGameCompleted();
    }

    public void CancelFinalReturn()
    {
        if(!finalSnapshot || RunCompleted)return;
        if(arCamera)arCamera.enabled=finalArWasEnabled;
        eye.clearFlags=clearFlags; eye.backgroundColor=background; eye.allowHDR=hdr;
        if(cameraData)cameraData.renderPostProcessing=post;
        RestoreFinalLocomotion();
        IsEditorPassthrough=false; FinalReturnInProgress=false; Layer=RealityLayer.Laboratory;
        finalSnapshot=false; HoldProgress=0; latched=true;
        PublishPresentation();
    }

    void RestoreFinalLocomotion()
    {
        finalLocomotionRestorePending=true;
        TryRestoreFinalLocomotion();
    }

    void TryRestoreFinalLocomotion()
    {
        if(!finalLocomotionRestorePending)return;
        var startup=origin ? origin.GetComponent<QuestTrackingBootstrap>() : null;
        if(startup && !startup.CanInteract)return;
        finalLocomotionRestorePending=false;
        if(locomotionEnabled==null)return;
        for(int i=0;i<locomotion.Length && i<locomotionEnabled.Length;i++)
            if(locomotion[i])locomotion[i].enabled=locomotionEnabled[i];
    }

    public void KeepHomeTrackingStable()
    {
        // Physical tracking and hand/ray actions remain live. Artificial move/turn/gravity
        // must not move the tracking space after the laboratory floor is gone.
        if(!FinalReturnInProgress && !RunCompleted)return;
        foreach(var provider in locomotion)if(provider)provider.enabled=false;
    }
}
