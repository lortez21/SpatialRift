#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Unity.XR.CoreUtils;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>Compiled and created only in Editor Play Mode; absent from all player builds.</summary>
public sealed partial class FirstCycleQADriver : MonoBehaviour
{
    public static string Status="Ready. Scene is not saved by QA.";
    public static bool SlowMotion = false;
    public static bool FollowCamera = false;
    RingPuzzleController puzzle;
    PortalProgressController portal;
    BlueShardGrabSequence shard;
    NearFarInteractor hand;
    XROrigin origin;
    Camera eye;
    TrackedPoseDriver poseDriver;
    TrackedPoseDriver handPoseDriver;
    bool handPoseWasEnabled;
    bool poseWasEnabled;
    bool keepSelectedWas;
    UnityEngine.XR.Interaction.Toolkit.Locomotion.LocomotionProvider[] locomotion;
    bool[] locomotionWasEnabled;
    bool busy;
    public bool IsRunning => busy;
    bool followFlight;
    bool followInsertion;
    float oldTimeScale;
    int errors;
    int assertions;
    Vector3 previousShardPosition;
    readonly System.Collections.Generic.HashSet<string> overlaps=new System.Collections.Generic.HashSet<string>();
    readonly System.Collections.Generic.HashSet<BlueShardGrabSequence.ShardState> flightStates=new System.Collections.Generic.HashSet<BlueShardGrabSequence.ShardState>();
    Vector3 flightEyePosition;
    Quaternion flightEyeRotation;
    float maxFlightEyeDelta,maxFlightEyeAngle;

    public static FirstCycleQADriver Get()
    {
        if(!Application.isPlaying) throw new InvalidOperationException("QA requires Play Mode.");
        var driver=FindFirstObjectByType<FirstCycleQADriver>();
        if(!driver){var g=new GameObject("EditorOnly_FirstCycleQA"){hideFlags=HideFlags.DontSave};driver=g.AddComponent<FirstCycleQADriver>();}
        return driver;
    }
    void Awake()
    {
        puzzle=FindFirstObjectByType<RingPuzzleController>();portal=FindFirstObjectByType<PortalProgressController>();
        shard=FindObjectsByType<BlueShardGrabSequence>(FindObjectsInactive.Include,FindObjectsSortMode.None).Single();
        origin=FindFirstObjectByType<XROrigin>();eye=origin.Camera;
        poseDriver=eye.GetComponent<TrackedPoseDriver>();poseWasEnabled=poseDriver&&poseDriver.enabled;
        hand=FindObjectsByType<NearFarInteractor>(FindObjectsSortMode.None).First(x=>Path(x.transform).Contains("Right Controller"));
        keepSelectedWas=hand.keepSelectedTargetValid;
        handPoseDriver=hand.GetComponentInParent<TrackedPoseDriver>();
        handPoseWasEnabled=handPoseDriver&&handPoseDriver.enabled;
        shard.EditorBeforeScriptedRelease+=ReleaseManualSelection;
        locomotion=origin.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Locomotion.LocomotionProvider>(true);
        locomotionWasEnabled=locomotion.Select(p=>p.enabled).ToArray();
        oldTimeScale=Time.timeScale;
        Application.logMessageReceived+=OnLog;
    }
    static string Path(Transform t)=>t.parent?Path(t.parent)+"/"+t.name:t.name;
    void OnLog(string message,string trace,LogType type){if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)errors++;}
    void OnDestroy()
    {
        Application.logMessageReceived-=OnLog;
        if(shard) shard.EditorBeforeScriptedRelease-=ReleaseManualSelection;
        ReleaseManualSelection();
        if(hand)hand.keepSelectedTargetValid=keepSelectedWas;
        if(handPoseDriver)handPoseDriver.enabled=handPoseWasEnabled;
        if(poseDriver)poseDriver.enabled=poseWasEnabled;
        for(int i=0;i<locomotion.Length;i++) if(locomotion[i]) locomotion[i].enabled=locomotionWasEnabled[i];
        Time.timeScale=oldTimeScale;
    }
    void ReleaseManualSelection(){if(hand&&hand.isPerformingManualInteraction&&hand.hasSelection)hand.EndManualInteraction();}
    void View(Vector3 position,Vector3 target)
    {
        if(poseDriver)poseDriver.enabled=false;
        foreach(var provider in locomotion) provider.enabled=false;
        // Keep a real body height relative to the Origin, not a zero-height camera
        // translated by raising the whole rig. Never toggle the CharacterController.
        eye.transform.position=origin.Origin.transform.TransformPoint(new Vector3(0,1.65f,0));
        eye.transform.rotation=Quaternion.LookRotation(target-position,Vector3.up);
        origin.MoveCameraToWorldLocation(position);
    }
    public void MoveToTomograph(){View(new Vector3(-5.8f,1.65f,13.55f),new Vector3(-3.8f,.95f,13.52f));ShowGame();}
    public void MoveToPortal(){View(portal.transform.TransformPoint(new Vector3(0,1.95f,4.2f)),portal.transform.TransformPoint(new Vector3(0,1.85f,0)));ShowGame();}
    void ShowGame()=>EditorApplication.ExecuteMenuItem("Window/General/Game");
    void StartTask(IEnumerator task)
    {
        if(busy)return;
        busy=true;
        // Status is static and survives a scene-only replay. Clear a previous PASS before
        // the first coroutine yield so the caller cannot mistake it for this run's result.
        Status="Running first-cycle QA.";
        StartCoroutine(Wrap(task));
    }
    IEnumerator Wrap(IEnumerator task)
    {
        var stack=new System.Collections.Generic.Stack<IEnumerator>();stack.Push(task);
        try
        {
            while(stack.Count>0)
            {
                bool more=false;object next=null;Exception failure=null;
                try{more=stack.Peek().MoveNext();if(more)next=stack.Peek().Current;}catch(Exception e){failure=e;}
                if(failure!=null){Status="FAILED: "+failure.Message;Debug.LogException(failure);break;}
                if(!more){stack.Pop();continue;}
                if(next is IEnumerator nested)stack.Push(nested);else yield return next;
            }
        }
        finally{busy=false;followFlight=false;Time.timeScale=oldTimeScale;}
    }
    public void Solve()=>StartTask(puzzle.EditorSolveRings());
    public void Materialize(){if(puzzle.IsSolved)puzzle.BeginDisintegrationFromAnimationEvent();else Status="Solve rings before materialization.";}
    public void Hold(bool success)=>StartTask(HoldRoutine(success));
    public void RunFullCycle()=>StartTask(FullCycle());
    void Check(bool value,string label)
    {
        assertions++;
        if(!value){Status="FAILED: "+label;Debug.LogError("[FirstCycleQA] FAIL "+label);throw new InvalidOperationException(label);}
        Debug.Log("[FirstCycleQA] PASS "+label);
    }
    IEnumerator Until(Func<bool> predicate,float timeout,string label)
    {
        float end=Time.realtimeSinceStartup+timeout;
        while(!predicate()&&Time.realtimeSinceStartup<end)yield return null;
        Check(predicate(),label);
    }
    IEnumerator FullCycle()
    {
        assertions=0;errors=0;overlaps.Clear();
        Check(portal.Count==0&&!portal.CrackVisible&&!portal.ActivePortalVisible,"initial portal 0/3, crack hidden, active VFX off");
        Check(!shard.gameObject.activeSelf&&shard.InsertionCount==0,"no initial shard / previous insertion");
        yield return null;
        Check(puzzle.Rings.Length==3&&puzzle.Rings.All(r=>!r.IsSolved),"three independently scrambled rings");
        var reality=FindFirstObjectByType<RealityShiftController>();
        if(reality&&!puzzle.CalibrationGranted)yield return RealityRoutine();
        puzzle.SetInteractionEnabled(false);
        Check(puzzle.Rings.All(r=>!r.TryRotateOneStep(1)),"central interaction lock rejects all rings");
        puzzle.SetInteractionEnabled(true);
        var ring=puzzle.Rings[0];var input=ring.GetComponent<RingXRInput>();int before=ring.CurrentStep;
        Check(input.EditorTriggerPress(),"Trigger hook accepts one step");
        Check(!input.EditorTriggerPress()&&ring.CurrentStep==(before+1)%ring.StepsCount,"same-frame duplicate press rejected");
        yield return null;
        Check(!ring.TryRotateOneStep(1),"rotation-in-progress rejects repeat input");
        yield return Until(()=>!ring.IsRotating,3,"ring animation finishes");
        MoveToTomograph();Status="Solving rings with normal 45-degree turns.";
        yield return puzzle.EditorSolveRings();
        Check(puzzle.IsSolved&&!puzzle.InteractionEnabled,"solution runs once and locks all rings");
        yield return Stage3Completed();
        Status="Normal scan: waiting for animation relay, disintegration, hologram and reveal.";
        yield return Until(()=>puzzle.State==RingPuzzleController.CycleState.ShardAvailable,50,"full scan and materialization completed");
        Check(puzzle.MaterializationCount==1,"exactly one materialization");
        Check(FindObjectsByType<BlueShardGrabSequence>(FindObjectsInactive.Include,FindObjectsSortMode.None).Length==1,"one physical shard instance");
        puzzle.BeginDisintegrationFromAnimationEvent();
        Check(puzzle.MaterializationCount==1,"repeated materialization event ignored");
        yield return HoldRoutine(false);
        yield return new WaitForSeconds(.75f);
        yield return CancelFlight(BlueShardGrabSequence.ShardState.Preparing);
        yield return CancelFlight(BlueShardGrabSequence.ShardState.Flying);
        yield return HoldRoutine(true);
        yield return Until(()=>portal.IsSettled,12,"socket reaction and crack settled");
        AssertResult();
        Check(errors==0,"no runtime errors during cycle");
        Status=$"PASS — {assertions} assertions. Sequence {shard.LastTravelSeconds:F3}s / main flight {shard.LastMainFlightSeconds:F3}s. Snap {shard.SnapPositionError:F6}m / {shard.SnapAngleError:F5}deg. Overlaps {overlaps.Count}.";
        Debug.Log("[FirstCycleQA] RESULT "+Status);
    }
    IEnumerator HoldRoutine(bool success)
    {
        Check(shard.State==BlueShardGrabSequence.ShardState.Available,"shard is available for selection");
        Status=success?"XRI select: holding two seconds, then VR flight presentation.":"XRI select: early release at 0.65 seconds.";
        if(handPoseDriver)
        {
            handPoseDriver.enabled=false;
            handPoseDriver.transform.SetPositionAndRotation(eye.transform.position+eye.transform.forward*.43f+eye.transform.right*.23f-Vector3.up*.30f,Quaternion.LookRotation(eye.transform.forward,Vector3.up));
        }
        hand.keepSelectedTargetValid=true;
        hand.StartManualInteraction((UnityEngine.XR.Interaction.Toolkit.Interactables.IXRSelectInteractable)shard.Grab);
        yield return null;
        Check(shard.State==BlueShardGrabSequence.ShardState.Held&&shard.Grab.isSelected,"existing right Near/Far interactor holds shard");
        if(!success)
        {
            yield return new WaitForSeconds(.65f);
            Check(shard.HoldProgress<1&&!shard.IsInserted,"early release before threshold");
            hand.EndManualInteraction();
            yield return Until(()=>shard.State==BlueShardGrabSequence.ShardState.Available,4,"early release returned home");
            Check(shard.ReturnCount==1&&shard.Grab.enabled,"returned shard can be grabbed again");
        }
        else
        {
            flightStates.Clear();maxFlightEyeDelta=0;maxFlightEyeAngle=0;
            flightEyePosition=eye.transform.position;flightEyeRotation=eye.transform.rotation;
            followFlight=true;previousShardPosition=shard.transform.position;
            yield return Until(()=>shard.IsInserted,90,"two-second hold and complete flight inserted shard");
            followFlight=false;followInsertion=false;
            Check(shard.LastMainFlightSeconds>=3.5f&&shard.LastMainFlightSeconds<3.8f,"main flight lasts 3.6 game seconds");
            Check(shard.LastTravelSeconds>=5.85f&&shard.LastTravelSeconds<6.3f,"preparation through precise seating lasts approximately 5.9 seconds");
            Check(new[]{BlueShardGrabSequence.ShardState.Preparing,BlueShardGrabSequence.ShardState.Slipping,BlueShardGrabSequence.ShardState.Signaling,BlueShardGrabSequence.ShardState.Flying,BlueShardGrabSequence.ShardState.Approaching,BlueShardGrabSequence.ShardState.Inserting}.All(flightStates.Contains),"all six presentation stages observed");
            if(!FollowCamera)Check(maxFlightEyeDelta<.0001f&&maxFlightEyeAngle<.01f,"head camera remains unchanged for entire flight");
            Check(shard.FlightVFX&&shard.FlightVFX.LandingCount==1&&!shard.FlightVFX.TrailEmitting,"one landing effect, trail stops at socket");
            ReleaseManualSelection();
            MoveToPortal();
            yield return Until(()=>portal.IsSettled,40,"slow-motion portal reveal completed");
            Time.timeScale=oldTimeScale;
        }
    }
    void LateUpdate()
    {
        if(!followFlight||!shard)return;
        if(flightStates.Add(shard.State))
        {
            Debug.Log($"[FlightQA] State {shard.State}, time {Time.time:F3}, position {shard.transform.position:F3}");
            if(CaptureStage3Screenshots)StartCoroutine(CaptureFlightFrame(shard.State));
        }
        maxFlightEyeDelta=Mathf.Max(maxFlightEyeDelta,Vector3.Distance(eye.transform.position,flightEyePosition));
        maxFlightEyeAngle=Mathf.Max(maxFlightEyeAngle,Quaternion.Angle(eye.transform.rotation,flightEyeRotation));
        bool travelling=shard.State==BlueShardGrabSequence.ShardState.Slipping||shard.State==BlueShardGrabSequence.ShardState.Signaling||shard.State==BlueShardGrabSequence.ShardState.Flying||shard.State==BlueShardGrabSequence.ShardState.Approaching||shard.State==BlueShardGrabSequence.ShardState.Inserting;
        var center=shard.GetComponentInChildren<MeshRenderer>().bounds.center;
        if(!travelling){previousShardPosition=center;return;}
        // Editor observation speed only; gameplay duration remains measured in game seconds.
        Time.timeScale = SlowMotion ? .1f : oldTimeScale;
        if(FollowCamera)
        {
            if(shard.State==BlueShardGrabSequence.ShardState.Inserting){if(!followInsertion){MoveToPortal();followInsertion=true;}}
            else View(center+new Vector3(.85f,.48f,1.15f),center+new Vector3(0,.12f,0));
        }
        foreach(var hit in Physics.SphereCastAll(previousShardPosition,.10f,(center-previousShardPosition).normalized,Vector3.Distance(center,previousShardPosition),~0,QueryTriggerInteraction.Ignore))
        {
            if(hit.collider.transform.IsChildOf(shard.transform)||hit.collider.transform.IsChildOf(origin.transform)||hit.collider.transform.IsChildOf(portal.transform))continue;
            string path=Path(hit.collider.transform);
            if(overlaps.Add(path))Debug.LogWarning("[FirstCycleQA] Flight clearance hit: "+path);
        }
        previousShardPosition=center;
    }
    public void AssertResult()
    {
        Check(shard.IsInserted&&shard.InsertionCount==1,"single insertion");
        Check(shard.SnapPositionError<.0001f&&shard.SnapAngleError<.01f,"exact landing position and rotation");
        Check(!shard.Grab.enabled,"re-grab disabled after insertion");
        Check(portal.Count==1&&portal.CrackVisible&&!portal.ActivePortalVisible&&!portal.IsActive,"stable 1/3, crack visible, active portal off");
        Check(!portal.TryRegisterShard(PortalProgressController.ShardId.Blue)&&portal.Count==1,"duplicate shard registration rejected");
        Check(!portal.TryRegisterShard(PortalProgressController.ShardId.Purple)&&!portal.TryRegisterShard(PortalProgressController.ShardId.Red),"unfinished colors cannot auto-activate");
        Check(!portal.TryActivatePortal(),"final activation rejected at 1/3");
        Check(overlaps.Count==0,"flight clearance through lab geometry");
        Check(shard.FlightVFX&&shard.FlightVFX.EffectsIdle&&shard.FlightVFX.ParticleCount==0,"flight effects settle without residual particles or cue");
    }

    IEnumerator CancelFlight(BlueShardGrabSequence.ShardState at)
    {
        hand.StartManualInteraction((UnityEngine.XR.Interaction.Toolkit.Interactables.IXRSelectInteractable)shard.Grab);
        yield return Until(()=>shard.State==at,8,"reach interruptible presentation stage "+at);
        ReleaseManualSelection();shard.enabled=false;yield return null;shard.enabled=true;yield return null;
        Check(shard.State==BlueShardGrabSequence.ShardState.Available&&shard.Grab.enabled&&!shard.IsInserted&&portal.Count==0,"interrupted "+at+" returns available without reward");
        Check(shard.FlightVFX.EffectsIdle&&shard.FlightVFX.ParticleCount==0,"interrupted "+at+" clears bounded effects");
    }
}
#endif
