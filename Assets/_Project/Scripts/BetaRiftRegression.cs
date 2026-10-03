#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using Unity.XR.CoreUtils;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

/// <summary>Explicit Editor-only regression; all injected input disappears on Stop.</summary>
public sealed class BetaRiftRegression : MonoBehaviour
{
    public static string Status="Not run";
    bool running;
    int checks,errors;
    readonly System.Collections.Generic.HashSet<string> warnings=new System.Collections.Generic.HashSet<string>();
    public static BetaRiftRegression Get()
    {
        if(!Application.isPlaying)throw new InvalidOperationException("Play required");
        var found=FindFirstObjectByType<BetaRiftRegression>();
        return found?found:new GameObject("EditorOnly_BetaRiftRegression").AddComponent<BetaRiftRegression>();
    }
    public void Run(){if(!running)StartCoroutine(Wrap(Test()));}
    void Log(string message,string stack,LogType type){if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)errors++;if(type==LogType.Warning)warnings.Add(message);}
    IEnumerator Wrap(IEnumerator routine)
    {
        running=true;Status="Running";checks=errors=0;warnings.Clear();Application.logMessageReceived+=Log;
        var stack=new System.Collections.Generic.Stack<IEnumerator>();stack.Push(routine);
        try
        {
            while(stack.Count>0)
            {
                bool more=false;object next=null;Exception error=null;
                try{more=stack.Peek().MoveNext();if(more)next=stack.Peek().Current;}catch(Exception e){error=e;}
                if(error!=null){Status="FAILED: "+error;Debug.LogError("[BetaQA] "+Status);yield break;}
                if(!more){stack.Pop();continue;}if(next is IEnumerator child)stack.Push(child);else yield return next;
            }
            Status="COMPLETE "+checks+" checks; hardware confirmation pending";Debug.Log("[BetaQA] "+Status);
            Debug.Log("[FourFix] RUNTIME_WARNING_SUMMARY "+warnings.Count+" distinct warning(s): "+string.Join(" | ",warnings));
        }
        finally{while(stack.Count>0)(stack.Pop() as IDisposable)?.Dispose();Application.logMessageReceived-=Log;running=false;}
    }
    void Check(bool good,string label){if(!good)throw new InvalidOperationException(label);checks++;Debug.Log("[BetaQA] PASS "+label);}
    IEnumerator Until(Func<bool> condition,float seconds,string label)
    {
        float end=Time.realtimeSinceStartup+seconds;while(!condition()&&Time.realtimeSinceStartup<end)yield return null;
        Check(condition(),label);
    }
    IEnumerator Primary(RealityShiftController r){r.EditorPrimary(true);yield return new WaitForSecondsRealtime(.55f);r.EditorPrimary(false);yield return null;}
    IEnumerator Test()
    {
        Time.timeScale=1;
        var origin=FindFirstObjectByType<XROrigin>();var reality=FindFirstObjectByType<RealityShiftController>();
        var simulator=FindFirstObjectByType<XRInteractionSimulator>(FindObjectsInactive.Include);
        simulator.gameObject.SetActive(true);
        if(!origin.GetComponent<EditorSimulatorPose>())origin.gameObject.AddComponent<EditorSimulatorPose>();
        yield return new WaitForSecondsRealtime(3);
        Check(reality.Layer==RealityShiftController.RealityLayer.Laboratory&&!reality.network.Ready&&!reality.puzzle.CalibrationGranted,"fresh laboratory: MR and calibration reset");
        Check(reality.portal.Count==0&&!reality.portal.CrackVisible&&!reality.shard.gameObject.activeSelf&&reality.shard.InsertionCount==0,"fresh portal/shard/crack reset, no duplicate");
        var panel=FindFirstObjectByType<MRRoomSetupPanel>();
        Check(panel&&!panel.Root,"normal startup creates no room-setup Canvas");
        Check(!FindObjectsByType<Canvas>(FindObjectsInactive.Include,FindObjectsSortMode.None).Any(c=>c.transform.IsChildOf(origin.Camera.transform)),"no head-attached Canvas at startup");
        var checkDelegate=(Action<bool,string>)Check;
        var four=Type.GetType("QuestFourFixChecks, Assembly-CSharp-Editor");
        yield return (IEnumerator)four.GetMethod("Run").Invoke(null,new object[]{checkDelegate});
        var tracking=Type.GetType("BetaRiftTrackingChecks, Assembly-CSharp-Editor");
        tracking.GetMethod("Run").Invoke(null,new object[]{checkDelegate});
        var placement=Type.GetType("BetaRiftPlacementChecks, Assembly-CSharp-Editor");
        yield return (IEnumerator)placement.GetMethod("Run").Invoke(null,new object[]{checkDelegate});
        Check(FindObjectsByType<XROrigin>(FindObjectsSortMode.None).Length==1,"one existing XR rig");
        var gateway=GameObject.Find("LabRoot/Room_Entrance/Pf_Lab_Gateway");
        Check(!gateway.GetComponent<BoxCollider>().enabled&&gateway.GetComponent<MeshCollider>().enabled,"working airlock collision configuration preserved");
        // Feed a representative Floor HMD pose only in this explicit Editor test.
        // Exercise real gravity/body movement with the production shared correction.
        origin.Camera.GetComponent<TrackedPoseDriver>().enabled=false;
        origin.Camera.transform.localPosition=new Vector3(0,1.62f,0);
        origin.Camera.transform.localRotation=Quaternion.identity;
        origin.GetComponent<QuestTrackingBootstrap>().EditorApplyFloorCorrection(true,true);
        origin.GetComponent<QuestTrackingBootstrap>().AlignToEntrance();
        yield return WalkAirlock(origin);
        yield return new WaitForSecondsRealtime(.3f);
        Check(origin.transform.position.y>-.15f&&origin.CameraInOriginSpaceHeight>1.5f,"airlock traversal keeps floor and standing capsule");
        Check(Mathf.Abs(origin.CameraFloorOffsetObject.transform.localPosition.y-.18f)<.0001f&&Mathf.Abs(origin.CameraInOriginSpaceHeight-1.8f)<.005f,"real gravity/locomotion retains +.18 correction and 1.80m injected head height");

        var modality=FindFirstObjectByType<XRInputModalityManager>();if(modality)modality.enabled=false;
        foreach(var driver in origin.GetComponentsInChildren<TrackedPoseDriver>(true))
            if(driver.name=="Right Controller"||driver.name=="Left Controller")driver.gameObject.SetActive(true);
        FirstCycleQADriver.SlowMotion=false;FirstCycleQADriver.FollowCamera=false;FirstCycleQADriver.CaptureStage3Screenshots=false;
        var qa=FirstCycleQADriver.Get();qa.MoveToTomograph();yield return null;
        reality.EditorMissingSurfaces=true;yield return Primary(reality);
        yield return Until(()=>reality.RoomUnavailable&&!reality.LoadingRoom,8,"missing room ends automatic system-request simulation without loop");
        Check(reality.AutomaticSetupRequests==1&&!reality.network.Ready&&!reality.puzzle.CalibrationGranted,"one automatic request, no false calibration");
        yield return null;
        Check(panel.Root&&panel.Root.gameObject.activeSelf&&panel.GetComponentsInChildren<MRRoomSetupAction>().Length==1,"failure-only UI has one retry action and no Return button");
        yield return new WaitForSecondsRealtime(1);
        Check(reality.AutomaticSetupRequests==1,"cancelled/incomplete setup never auto-reopens");
        reality.CancelRoomSetup();yield return Until(()=>reality.Layer==RealityShiftController.RealityLayer.Laboratory,5,"failed setup can leave MR without awarding progress");
        reality.EditorMissingSurfaces=false;yield return Primary(reality);
        yield return Until(()=>reality.network.Ready,7,"saved-room/valid Editor room path places one network without setup");
        Check(reality.AutomaticSetupRequests==1&&!panel.Root.gameObject.activeSelf,"valid-room entry makes no extra system request and hides recovery UI");
        var network=reality.network;
        yield return (IEnumerator)four.GetMethod("CaptureNetwork").Invoke(null,new object[]{checkDelegate});
        Check(FindObjectsByType<PhaseCalibrationTarget>(FindObjectsInactive.Include,FindObjectsSortMode.None).Length==3,"exactly TWO side anchors and one core; no third small circle");
        network.EditorInput(1,true);yield return new WaitForSeconds(1);Check(network.CompletedAnchors==0,"wrong-order anchor rejected");
        network.EditorInput(0,true);yield return new WaitForSeconds(.3f);float charge=network.AnchorProgress;
        network.EditorInput(-1,false);yield return new WaitForSeconds(.2f);Check(network.AnchorProgress<charge,"lost aim decays charge");
        network.EditorReleaseInput();
        yield return AimAndTrigger(network.EditorTarget(0).GetComponent<XRSimpleInteractable>(),1.1f);
        Check(network.CompletedAnchors==1,"real existing Near/Far interactor + Trigger charges first anchor");
        Check(!network.BarrierOpen,"one anchor cannot open barrier");
        yield return AimAndTrigger(network.EditorTarget(1).GetComponent<XRSimpleInteractable>(),1.1f);
        Check(network.CompletedAnchors==2,"both existing rays/Trigger anchors counted, exactly two");
        network.EditorInput(-1,false);yield return Until(()=>network.BarrierOpen,3,"barrier opens normally");
        network.EditorInput(PhaseCalibrationNetwork.CoreIndex,true);yield return new WaitForSeconds(2.1f);network.EditorReleaseInput();
        Check(network.Calibrated&&network.CalibrationCount==1,"moving core grants calibration once");
        var before=origin.transform.position;var angle=origin.transform.rotation;
        yield return Primary(reality);yield return Until(()=>reality.Layer==RealityShiftController.RealityLayer.Laboratory,5,"MR return restores laboratory");
        Check(Vector3.Distance(before,origin.transform.position)<.001f&&Quaternion.Angle(angle,origin.transform.rotation)<.01f,"MR return does not add height or yaw");
        Check(reality.puzzle.CalibrationGranted&&!reality.puzzle.IsSolved,"calibration unlocks unsolved rings");
        var box=reality.shard.GetComponent<BoxCollider>();
        Check(box&&!box.isTrigger,"physical shard retains solid BoxCollider; actual active-vertex fit checked at startup");
        Check(Mathf.Abs(reality.shard.FlightSeconds-3.6f)<.001f,"authored 3.6-second main flight unchanged");
        FirstCycleQADriver.Status="Beta full cycle starting";qa.RunFullCycle();
        yield return (IEnumerator)four.GetMethod("ObserveMaterialization").Invoke(null,new object[]{checkDelegate});
        yield return Until(()=>FirstCycleQADriver.Status.StartsWith("PASS —")||FirstCycleQADriver.Status.StartsWith("FAILED"),140,"full scan/shard/flight regression finishes");
        Check(FirstCycleQADriver.Status.StartsWith("PASS —"),FirstCycleQADriver.Status);
        Check(errors==0,"no runtime errors during Beta checks");
        reality.EditorReleasePrimary();
    }
    IEnumerator WalkAirlock(XROrigin origin)
    {
        var move=origin.GetComponentInChildren<ContinuousMoveProvider>();
        var left=move.leftHandMoveInput;var right=move.rightHandMoveInput;
        var lm=left.inputSourceMode;var rm=right.inputSourceMode;var lv=left.manualValue;var rv=right.manualValue;
        try
        {
            left.inputSourceMode=right.inputSourceMode=XRInputValueReader.InputSourceMode.ManualValue;right.manualValue=Vector2.zero;
            foreach(var target in new[]{new Vector3(-2.7365f,0,-21.684f),new Vector3(-2.7365f,0,-12f)})
            {
                float until=Time.realtimeSinceStartup+55;
                while(Time.realtimeSinceStartup<until)
                {
                    var delta=target-origin.transform.position;delta.y=0;if(delta.magnitude<.06f)break;
                    var forward=PhaseRoomPlacement.Horizontal(origin.Camera.transform.forward);var side=Vector3.Cross(Vector3.up,forward);
                    left.manualValue=new Vector2(Vector3.Dot(delta.normalized,side),Vector3.Dot(delta.normalized,forward))*.4f;
                    yield return null;
                }
                left.manualValue=Vector2.zero;
            }
            Check(origin.transform.position.z>-12.15f,"actual continuous locomotion crosses both airlock doors after their normal animation");
        }
        finally{left.manualValue=lv;right.manualValue=rv;left.inputSourceMode=lm;right.inputSourceMode=rm;}
    }
    IEnumerator AimAndTrigger(XRSimpleInteractable target,float hold)
    {
        var hand=FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include,FindObjectsSortMode.None).Single(h=>h.GetComponentsInParent<Transform>(true).Any(t=>t.name=="Right Controller"));
        var driver=hand.GetComponentInParent<TrackedPoseDriver>(true);var previous=driver.enabled;var position=driver.transform.position;var rotation=driver.transform.rotation;
        var mode=hand.activateInput.inputSourceMode;
        var eye=FindFirstObjectByType<XROrigin>().Camera.transform;var eyeRotation=eye.rotation;
        try
        {
            driver.enabled=false;
            // Record the old forward-looking, cross-body test ray before taking a natural side-facing pose.
            var crossBody=eye.position+eye.right*.2f-eye.up*.2f;
            Debug.Log("[FourFix] CROSS_BODY_RAY "+string.Join(" / ",Physics.RaycastAll(crossBody,(target.transform.position-crossBody).normalized,Vector3.Distance(crossBody,target.transform.position),~0,QueryTriggerInteraction.Ignore).OrderBy(h=>h.distance).Select(h=>h.collider.name+":"+h.distance.ToString("F3"))));
            eye.rotation=Quaternion.LookRotation(target.transform.position-eye.position,Vector3.up);
            var p=eye.position+eye.right*.2f-eye.up*.2f;
            driver.transform.SetPositionAndRotation(p,Quaternion.LookRotation(target.transform.position-p,Vector3.up));
            yield return new WaitForSeconds(.5f);
            var cast=hand.farInteractionCaster.castOrigin;var effective=hand.curveOrigin;
            Debug.Log($"[FourFix] RAY target={target.name} active={hand.isActiveAndEnabled} far={hand.enableFarCasting} controller={driver.transform.position:F4} raw={cast.position:F4}/{cast.forward:F4} effective={effective.position:F4}/{effective.forward:F4} destination={target.transform.position:F4} hits="+string.Join(" / ",Physics.RaycastAll(effective.position,effective.forward,10,~0,QueryTriggerInteraction.Ignore).OrderBy(h=>h.distance).Select(h=>h.collider.name+":"+h.distance.ToString("F3"))));
            yield return Until(()=>target.isHovered,5,"Near/Far ray hovers the physical anchor collider");
            hand.activateInput.inputSourceMode=XRInputButtonReader.InputSourceMode.ManualValue;
            hand.activateInput.QueueManualState(false,0);yield return new WaitForSeconds(.2f);
            hand.activateInput.QueueManualState(true,1);yield return new WaitForSeconds(hold);
            hand.activateInput.QueueManualState(false,0);yield return null;
        }
        finally{hand.activateInput.manualPerformed=false;hand.activateInput.manualValue=0;hand.activateInput.inputSourceMode=mode;driver.transform.SetPositionAndRotation(position,rotation);driver.enabled=previous;eye.rotation=eyeRotation;}
    }
}
#endif
