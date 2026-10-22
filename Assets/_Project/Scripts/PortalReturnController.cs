using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

/// <summary>Terminal, voluntary HMD crossing. Runs outside LabRoot and never writes a tracked pose.</summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(220)]
public sealed class PortalReturnController : MonoBehaviour
{
    public enum ReturnState { Waiting, PreparingPassthrough, Crossing, Home }
    public ReturnState Current { get; private set; }
    public float Clock { get; private set; }
    public float Approach { get; private set; }
    public int EntryCount { get; private set; }
    public int CompletionCount { get; private set; }
    public int FailureCount { get; private set; }
    public string LastFailure { get; private set; } = "";
    public bool Armed => gate.Armed;
    public bool Completed => Current == ReturnState.Home;
    public PortalReturnVisuals Visuals { get; private set; }
    public event Action CompletedOnce;
    readonly PortalHeadCrossingGate gate = new PortalHeadCrossingGate();
    PortalFinaleController finale;
    RealityShiftController reality;
    QuestTrackingBootstrap bootstrap;
    Camera eye;
    Transform portal, loop;
    Vector3 loopScale, loopPosition, entryPoint;
    Vector3 rigPosition;
    Quaternion rigRotation;
    Color priorPhaseColor;
    Material priorParticleMaterial;
    float prepareStarted, acceptedAt;
    bool initialized, captured, applicationPaused;
    GameObject soundRoot;
    AudioSource passageAudio;
    XRBaseInputInteractor[] inputHands;
    ContinuousMoveProvider[] moveProviders;
    CharacterController movementCapsule;
#if UNITY_EDITOR
    public bool EditorForcePassthroughFailure;
    public bool EditorForceTrackingLoss;
#endif

    public void Initialize(PortalFinaleController source, RealityShiftController shift)
    {
        if(initialized)return;
        finale=source; reality=shift;
        if(!finale || !reality || !reality.origin || !reality.origin.Camera)return;
        portal=finale.transform; eye=reality.origin.Camera;
        bootstrap=reality.origin.GetComponent<QuestTrackingBootstrap>();
        inputHands=reality.origin.GetComponentsInChildren<XRBaseInputInteractor>(true);
        moveProviders=reality.origin.GetComponentsInChildren<ContinuousMoveProvider>(true);
        movementCapsule=reality.origin.Origin.GetComponent<CharacterController>();
        initialized=true;
    }

    bool TrackingValid => !applicationPaused && (!bootstrap || bootstrap.CanInteract)
#if UNITY_EDITOR
        && !EditorForceTrackingLoss
#endif
        ;
    bool PassthroughReady => reality.FinalPassthroughReady
#if UNITY_EDITOR
        && !EditorForcePassthroughFailure
#endif
        ;

    void LateUpdate()
    {
        if(!initialized || !reality || !eye || !portal)return;
        if(Current==ReturnState.Home)
        {
            reality.KeepHomeTrackingStable();
            return;
        }
        float dt=Time.deltaTime;
        if(Current==ReturnState.Waiting)
        {
            bool open=finale && finale.IsOpen && reality.Layer==RealityShiftController.RealityLayer.Laboratory;
            Vector3 head=portal.InverseTransformPoint(eye.transform.position);
            float depth=(head.z-.15f)*Mathf.Abs(portal.lossyScale.z);
            float lateral=1-Mathf.SmoothStep(.5f,1.35f,Mathf.Abs(head.x));
            float target=open && TrackingValid && depth>=0 ? Mathf.Clamp01(1-depth/1.7f)*lateral : 0;
            Approach=Mathf.MoveTowards(Approach,target,Mathf.Min(dt,.06f)*1.8f);
            if(finale)finale.SetApproachResponse(Approach);
            if(open && Visuals==null)Visuals=new PortalReturnVisuals(eye,portal,new Vector3(0,1.58f,.15f));
            if(Visuals!=null)Visuals.Evaluate(-1,Approach);
            if(gate.Sample(head,reality.origin.transform.position,reality.origin.transform.rotation,
                TrackingValid && Time.timeScale>0,open,Time.unscaledDeltaTime,ContinuousMoveRequested(),
                movementCapsule && movementCapsule.enabled ? movementCapsule.stepOffset*Mathf.Abs(movementCapsule.transform.lossyScale.y)+.02f : 0))BeginReturn();
            return;
        }

        reality.KeepHomeTrackingStable();
        if(!TrackingValid || dt<=0)return;
        if(Current==ReturnState.PreparingPassthrough)
        {
            if(PassthroughReady)CommitReturn();
            else if(Time.realtimeSinceStartup-prepareStarted>4f)Fail("Passthrough camera did not start; laboratory preserved.");
            return;
        }
        if(!PassthroughReady){Fail("Passthrough camera stopped during return; laboratory restored.");return;}
        Clock+=Mathf.Min(dt,.06f);
        Visuals?.Evaluate(Clock,1);
        float retreat=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.12f,1.65f,Clock));
        reality.dissolve.SetProgress(retreat);
        if(Clock>=1.65f && !reality.dissolve.Hidden)reality.dissolve.Hide();
        if(loop)
        {
            float size=Mathf.Lerp(1,.001f,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.32f,1.45f,Clock)));
            loop.localScale=loopScale*size;
            loop.localPosition=loopPosition+new Vector3(0,1.69f,.15f)*(1-size);
        }
        if(loop && Clock>=1.45f)loop.gameObject.SetActive(false);
        if(passageAudio)passageAudio.volume=.36f*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.5f,3f,Clock)));
        if(Clock>=3f)Complete();
    }

    bool ContinuousMoveRequested()
    {
        if(moveProviders==null)return false;
        foreach(var provider in moveProviders)
            if(provider && provider.isActiveAndEnabled && provider.isLocomotionActive
                && (provider.leftHandMoveInput.ReadValue().sqrMagnitude>.0025f
                    || provider.rightHandMoveInput.ReadValue().sqrMagnitude>.0025f))return true;
        return false;
    }

    void BeginReturn()
    {
        if(!reality.PrepareFinalReturn()){gate.Reset();LastFailure="Final return is not ready.";return;}
        Current=ReturnState.PreparingPassthrough;
        prepareStarted=Time.realtimeSinceStartup; acceptedAt=Time.unscaledTime;
        entryPoint=eye.transform.position;
        rigPosition=reality.origin.transform.position; rigRotation=reality.origin.transform.rotation;
        LastFailure="";
    }

    void CommitReturn()
    {
        if(Visuals==null)Visuals=new PortalReturnVisuals(eye,portal,new Vector3(0,1.58f,.15f));
        if(!Visuals.Valid){Fail("Portal return shader is unavailable.");return;}
        finale.BeginReturnPresentation();
        loop=finale.AssetPresenter?.Root;
        if(loop){loopScale=loop.localScale;loopPosition=loop.localPosition;}
        priorPhaseColor=reality.dissolve.phaseColor;
        priorParticleMaterial=reality.dissolve.particleMaterial;
        reality.dissolve.SetPhaseStyle(new Color(.40f,.55f,1),null);
        reality.dissolve.Capture(entryPoint,loop,true); captured=true;
        reality.RevealFinalPassthrough();
        Clock=0; Current=ReturnState.Crossing; EntryCount++;
        BuildSound(); PulseHands(.18f,.16f);
        Debug.Log("[PortalReturn] Voluntary HMD passage accepted (physical or continuous locomotion); terminal passage started.");
    }

    void BuildSound()
    {
        if(soundRoot)Destroy(soundRoot);
        soundRoot=new GameObject("PortalReturn_Sound (runtime)");
        soundRoot.transform.position=entryPoint;
        passageAudio=soundRoot.AddComponent<AudioSource>();
        var assets=Resources.Load<PortalFinaleAudioSet>("PortalFinale/AudioSet");
        passageAudio.clip=assets ? (assets.returnHome ? assets.returnHome : assets.opening) : null;
        passageAudio.playOnAwake=false; passageAudio.loop=false; passageAudio.volume=.36f;
        passageAudio.spatialBlend=.55f; passageAudio.dopplerLevel=0; passageAudio.minDistance=.6f; passageAudio.maxDistance=8;
        SpatialRiftAudioRouter.Current?.RouteSfx(passageAudio);
        var echo=soundRoot.AddComponent<AudioEchoFilter>(); echo.delay=190; echo.decayRatio=.28f; echo.wetMix=.18f; echo.dryMix=.85f;
        if(passageAudio.clip)passageAudio.Play();
    }

    void Complete()
    {
        if(!PassthroughReady){Fail("Passthrough unavailable at completion; laboratory restored.");return;}
        reality.dissolve.Hide();
        reality.dissolve.Restore(); captured=false;
        reality.dissolve.SetPhaseStyle(priorPhaseColor,priorParticleMaterial);
        // Disable the world only after its visual retreat; all XR/return objects live outside it.
        // Restore the dissolve snapshot before Finale.OnDisable disposes its owned materials.
        reality.dissolve.labRoot.gameObject.SetActive(false);
        Visuals?.Dispose(); Visuals=null;
        if(soundRoot)Destroy(soundRoot); soundRoot=null;
        Current=ReturnState.Home; CompletionCount++;
        reality.CompleteFinalReturn(acceptedAt);
        PulseHands(.08f,.10f); CompletedOnce?.Invoke();
        float displacement=Vector3.Distance(rigPosition,reality.origin.transform.position);
        float angle=Quaternion.Angle(rigRotation,reality.origin.transform.rotation);
        Debug.Log($"[PortalReturn] Home. Completion={CompletionCount}; origin delta={displacement:F6}m/{angle:F5}deg; result presentation requested.");
    }

    void Fail(string reason)
    {
        FailureCount++; LastFailure=reason;
        if(captured)
        {
            reality.dissolve.Restore(); captured=false;
            reality.dissolve.SetPhaseStyle(priorPhaseColor,priorParticleMaterial);
        }
        if(loop){loop.localScale=loopScale;loop.localPosition=loopPosition;loop.gameObject.SetActive(true);}
        finale.ResumeAfterReturnFailure(); reality.CancelFinalReturn();
        Visuals?.Dispose(); Visuals=null;
        if(soundRoot)Destroy(soundRoot); soundRoot=null;
        Current=ReturnState.Waiting; Clock=0; Approach=0; gate.Reset();
        Debug.LogWarning("[PortalReturn] "+reason);
    }

    void PulseHands(float amplitude,float seconds)
    {
        // Ray and direct interactors can share one controller. Pulse at most one per handedness.
        bool left=false,right=false;
        foreach(var hand in inputHands)
        {
            if(!hand || !hand.isActiveAndEnabled)continue;
            if(hand.handedness==UnityEngine.XR.Interaction.Toolkit.Interactors.InteractorHandedness.Left)
            {if(left)continue;left=true;}
            else if(hand.handedness==UnityEngine.XR.Interaction.Toolkit.Interactors.InteractorHandedness.Right)
            {if(right)continue;right=true;}
            else continue;
            PhaseHaptics.Pulse(hand,amplitude,seconds);
        }
    }
    void OnApplicationPause(bool paused){applicationPaused=paused;gate.Reset();}
    void OnDisable()
    {
        gate.Reset();
        if(initialized && reality && (Current==ReturnState.PreparingPassthrough || Current==ReturnState.Crossing))
            Fail("Return component disabled before completion.");
        Visuals?.Dispose(); Visuals=null;
        if(soundRoot)Destroy(soundRoot);
    }
}
