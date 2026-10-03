#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using UnityEngine;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;

public sealed partial class FirstCycleQADriver
{
    public void RunRealityOnly()=>StartTask(RealityRoutine());
    public void PreviewReality()=>StartTask(PreviewRealityRoutine());
    IEnumerator PreviewRealityRoutine()
    {
        var reality=FindFirstObjectByType<RealityShiftController>();
        MoveToTomograph();yield return null;yield return Primary(reality,.5f);
        yield return Until(()=>reality.network.Ready,8,"visual preview ready");
        reality.EditorReleasePrimary();Status="Reality visual preview. Use real simulator ray / Trigger or restart for full QA.";
    }
    public void InspectStartPose()
    {
        var simulator=FindFirstObjectByType<XRInteractionSimulator>();
        Check(simulator!=null,"existing XR Interaction Simulator present");
        Transform left=simulator.leftControllerTransform,right=simulator.rightControllerTransform;
        Vector3 h=origin.transform.InverseTransformPoint(eye.transform.position),l=origin.transform.InverseTransformPoint(left.position),r=origin.transform.InverseTransformPoint(right.position);
        Debug.Log($"[RealityQA] START head={h:F3}, left={l:F3}, right={r:F3}; head rotation={eye.transform.localEulerAngles:F2}, left={left.localEulerAngles:F2}, right={right.localEulerAngles:F2}; floor offset={origin.CameraFloorOffsetObject.transform.localPosition:F3}; mode={origin.RequestedTrackingOriginMode}");
        Check(h.y>1.35f&&h.y<1.95f,"natural simulator head height before QA camera movement");
        Check(l.y>.75f&&r.y>.75f&&l.y<h.y+.2f&&r.y<h.y+.2f,"both simulated controllers above floor / below head");
        Check(Vector3.Dot(left.position-eye.transform.position,eye.transform.right)<0&&Vector3.Dot(right.position-eye.transform.position,eye.transform.right)>0,"left and right controller sides correct");
        Check(left.IsChildOf(origin.transform)&&right.IsChildOf(origin.transform),"controllers remain children of original rig");
        Check(FindObjectsByType<XROrigin>(FindObjectsSortMode.None).Length==1&&FindObjectsByType<Camera>(FindObjectsSortMode.None).Count(c=>c.CompareTag("MainCamera"))==1,"one XR Origin / main camera after MRUK adapter");
        var presentation=FindFirstObjectByType<MRGuidancePanel>();
        if(presentation)
        {
            var holo=FindFirstObjectByType<TomographStatusHologram>();var lore=presentation.GetComponent<ScientistLoreEchoes>();
            Check(holo&&holo.State==TomographStatusHologram.Status.Locked&&holo.UnlockCount==0,"Stage3 fresh / STOP-START hologram reset");
            Check(!presentation.IsVisible&&presentation.CompletedNodes==0&&presentation.NodeUpdates==0,"Stage3 fresh / STOP-START panel reset");
            Check(lore.ActiveCount==0&&!lore.Instance,"Stage3 fresh / STOP-START lore reset");
            Check(portal.Count==0&&!portal.IsActive&&!shard.gameObject.activeSelf,"Stage3 fresh / STOP-START rewards reset");
            Check(NoOldHUD(),"Stage3 fresh / STOP-START no production camera HUD");
        }
    }
    IEnumerator Primary(RealityShiftController reality,float duration)
    {reality.EditorPrimary(true);yield return new WaitForSecondsRealtime(duration);reality.EditorPrimary(false);yield return null;}
    IEnumerator Aim(PhaseCalibrationNetwork network,int target,bool held,float duration)
    {network.EditorInput(target,held);yield return new WaitForSeconds(duration);}
    IEnumerator RealityRoutine()
    {
        var reality=FindFirstObjectByType<RealityShiftController>();
        Check(reality!=null,"Reality controller authored outside LabRoot");
        var network=reality.network;
        Debug.Log("[RealityQA] Primary binding controls: "+reality.EditorPrimaryControls);
        Check(!string.IsNullOrEmpty(reality.EditorPrimaryControls),"local X action resolves a real simulated controller control");
        InspectStartPose();
        if(reality.GetComponent<MRGuidancePanel>())yield return Stage3Locked(reality);
        Check(reality.Layer==RealityShiftController.RealityLayer.Laboratory&&!network.Ready&&!network.Calibrated,"fresh lab state, no stale network or calibration");
        Check(!puzzle.InteractionEnabled&&!puzzle.CalibrationGranted,"rings calibration-gated on first frame");
        puzzle.SetInteractionEnabled(true);
        foreach(var lockedRing in puzzle.Rings)lockedRing.SetInteractionEnabled(true);
        Check(!puzzle.InteractionEnabled&&puzzle.Rings.All(r=>!r.TryRotateOneStep(1)),"generic enable / direct rotation cannot bypass calibration");
        yield return puzzle.EditorSolveRings();Check(!puzzle.IsSolved,"legacy Editor solve cannot bypass calibration");
        yield return Primary(reality,.55f);
        Check(reality.Layer==RealityShiftController.RealityLayer.Laboratory,"X before tomograph cannot skip introduction");
        MoveToTomograph();yield return null;
        Check(reality.Stage==RealityShiftController.CalibrationStage.ShiftRequired,"approach requests calibration");
        yield return Stage3CaptureLocked();
        yield return Primary(reality,.15f);
        Check(reality.TransitionCount==0&&reality.HoldProgress==0,"short X ignored, release resets progress");
        Vector3 before=origin.transform.position;Quaternion rotation=origin.transform.rotation;
        reality.EditorMissingSurfaces=true;
        reality.EditorPrimary(true);yield return new WaitForSecondsRealtime(.5f);
        Check(reality.IsTransitioning&&reality.TransitionCount==1,"0.4 second hold begins exactly one transition");
        yield return Primary(reality,.6f);
        yield return Until(()=>reality.Layer==RealityShiftController.RealityLayer.Reality&&!reality.LoadingRoom,8,"Reality transition completes");
        Check(reality.TransitionCount==1&&reality.IsEditorPassthrough,"repeated input ignored; clearly Editor-only passthrough stand-in");
        Check(reality.RoomUnavailable&&!network.Ready&&!network.Calibrated,"missing surfaces handled without automatic calibration");
        if(reality.GetComponent<MRGuidancePanel>())yield return Stage3Missing(reality);
        Check(reality.dissolve.Hidden&&reality.dissolve.VisibleColliderCount==0,"lab invisible and colliders do not block rays");
        Check(locomotion.All(l=>!l.enabled),"virtual locomotion disabled in Reality");
        Check(Vector3.Distance(origin.transform.position,before)<.00001f&&Quaternion.Angle(origin.transform.rotation,rotation)<.001f,"XR Origin pose unchanged on entry");
        reality.EditorMissingSurfaces=false;yield return Primary(reality,.5f);
        yield return Until(()=>network.Ready,4,"retry places central anomaly and two side-wall anchors");
        Check(network.CompletedAnchors==0&&network.LineCount==0&&!network.BarrierOpen,"initial calibration network 0/2 / barrier closed");
        if(reality.GetComponent<MRGuidancePanel>())yield return Stage3Network(reality);
        // Exercise the actual existing Far caster and target collider before using
        // deterministic negative-path input. Only a runtime reader value is injected.
        yield return ValidateFarRay(network,0);
        yield return Primary(reality,.5f);
        Check(reality.Layer==RealityShiftController.RealityLayer.Reality&&reality.TransitionCount==1,"early return blocked with feedback");
        yield return Aim(network,1,true,1.1f);Check(network.CompletedAnchors==0&&network.AnchorProgress==0,"wrong anchor cannot be credited");
        yield return Aim(network,0,true,.35f);float progress=network.AnchorProgress;
        Check(progress>.15f&&progress<1,"partial Trigger hold accumulates charge");
        yield return Aim(network,0,false,.15f);Check(network.AnchorProgress>0&&network.AnchorProgress<progress,"early Trigger release decays smoothly");
        progress=network.AnchorProgress;yield return Aim(network,-1,true,.1f);Check(network.AnchorProgress<progress,"losing aim while held also decays charge");
        for(int i=0;i<PhaseCalibrationNetwork.AnchorCount;i++)
        {
            yield return Aim(network,i,true,1.05f);
            Check(network.CompletedAnchors==i+1&&network.LineCount==i+1,"anchor and conduit count "+(i+1)+"/2");
            Stage3Nodes(network,i+1);
            yield return Aim(network,i,true,.9f);
            Check(network.CompletedAnchors==i+1,"completed anchor cannot be credited again "+(i+1));
        }
        yield return Until(()=>network.BarrierOpen,3,"two connections break barrier");
        yield return ValidateFarRay(network,PhaseCalibrationNetwork.CoreIndex);
        if(reality.GetComponent<MRGuidancePanel>())yield return Stage3Core(reality);
        Vector3 coreStart=network.CorePosition;yield return Aim(network,-1,false,.5f);
        Check(Vector3.Distance(coreStart,network.CorePosition)>.025f,"core moves predictably inside anomaly");
        yield return Aim(network,PhaseCalibrationNetwork.CoreIndex,true,.75f);progress=network.CoreProgress;
        yield return Aim(network,-1,true,.2f);
        Check(network.CoreProgress>0&&network.CoreProgress<progress,"core progress decays, does not reset on brief aim loss");
        yield return Aim(network,PhaseCalibrationNetwork.CoreIndex,true,2.1f);Check(network.Calibrated&&network.CalibrationCount==1,"calibration awarded once");
        yield return Aim(network,PhaseCalibrationNetwork.CoreIndex,true,2.1f);Check(network.CalibrationCount==1,"repeated core input does not duplicate calibration");
        if(reality.GetComponent<MRGuidancePanel>())yield return Stage3Won(reality);
        network.EditorReleaseInput();
        yield return Primary(reality,.5f);
        yield return Until(()=>reality.Layer==RealityShiftController.RealityLayer.Laboratory,6,"reverse wave returns laboratory");
        if(reality.GetComponent<MRGuidancePanel>())yield return Stage3Returned(reality);
        Check(reality.TransitionCount==2&&!reality.dissolve.Hidden&&!reality.IsEditorPassthrough,"exactly two transitions; passthrough disabled on return");
        Check(Vector3.Distance(origin.transform.position,before)<.00001f&&Quaternion.Angle(origin.transform.rotation,rotation)<.001f,"XR Origin pose unchanged on return");
        Check(puzzle.CalibrationGranted&&puzzle.InteractionEnabled&&!puzzle.IsSolved,"calibration unlocks rings, preserves unsolved angles");
        Check(!shard.gameObject.activeSelf&&portal.Count==0,"no shard or portal reward before solving rings");
        yield return Primary(reality,.5f);Check(reality.TransitionCount==2,"additional shift cannot interrupt ring / flight cycle");
        reality.EditorReleasePrimary();
        Status="Reality negative and success checks passed. Ready for rings.";
        Debug.Log("[RealityQA] Calibration / negative path PASS.");
    }
    IEnumerator ValidateFarRay(PhaseCalibrationNetwork network,int index)
    {
        network.EditorReleaseInput();
        var target=network.EditorTarget(index);
        var oldMode=hand.activateInput.inputSourceMode;
        bool poseEnabled=handPoseDriver&&handPoseDriver.enabled;
        Vector3 oldPosition=handPoseDriver.transform.position;Quaternion oldRotation=handPoseDriver.transform.rotation;
        try
        {
            handPoseDriver.enabled=false;
            Vector3 position=eye.transform.position+eye.transform.right*.22f-eye.transform.up*.23f;
            handPoseDriver.transform.SetPositionAndRotation(position,Quaternion.LookRotation(target.transform.position-position,Vector3.up));
            yield return Until(()=>target.IsAimed,5,"existing XRI Far Ray actually hovers calibration target");
            hand.activateInput.inputSourceMode=XRInputButtonReader.InputSourceMode.ManualValue;
            hand.activateInput.QueueManualState(true,1);
            yield return new WaitForSeconds(.3f);
            float charge=index==PhaseCalibrationNetwork.CoreIndex?network.CoreProgress:network.AnchorProgress;
            Check(target.IsHeld&&charge>.08f&&!network.Calibrated,"existing XRI Activate reader drives real hover target / partial charge "+index);
            Stage3Charge(network,index);
            hand.activateInput.QueueManualState(false,0);
            yield return new WaitForSeconds(.7f);
            Check((index==PhaseCalibrationNetwork.CoreIndex?network.CoreProgress:network.AnchorProgress)==0,"real XRI Trigger release decays to zero "+index);
        }
        finally
        {
            hand.activateInput.manualPerformed=false;hand.activateInput.manualValue=0;hand.activateInput.inputSourceMode=oldMode;
            handPoseDriver.transform.SetPositionAndRotation(oldPosition,oldRotation);handPoseDriver.enabled=poseEnabled;
        }
    }
}
#endif
