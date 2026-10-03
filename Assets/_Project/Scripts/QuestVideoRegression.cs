#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>Explicit Editor-only checks; does not solve rings, materialize a shard or run its flight.</summary>
public sealed class QuestVideoRegression : MonoBehaviour
{
    bool running;
    int checks;
    public static QuestVideoRegression Get()
    {
        var test=FindFirstObjectByType<QuestVideoRegression>();
        return test?test:new GameObject("EditorOnly_QuestVideoRegression").AddComponent<QuestVideoRegression>();
    }
    public void Run(){if(!running)StartCoroutine(Test());}
    void Check(bool good,string label){if(!good)throw new Exception("[QuestVideo] FAIL "+label);checks++;Debug.Log("[QuestVideo] PASS "+label);}
    IEnumerator Until(Func<bool> condition,float seconds,string label)
    {
        float end=Time.realtimeSinceStartup+seconds;
        while(!condition()&&Time.realtimeSinceStartup<end)yield return null;
        Check(condition(),label);
    }
    IEnumerator Primary(RealityShiftController reality)
    {reality.EditorPrimary(true);yield return new WaitForSecondsRealtime(.55f);reality.EditorPrimary(false);yield return null;}
    IEnumerator Test()
    {
        running=true;
        var origin=FindFirstObjectByType<XROrigin>();var reality=FindFirstObjectByType<RealityShiftController>();
        var sim=FindFirstObjectByType<XRInteractionSimulator>(FindObjectsInactive.Include);sim.gameObject.SetActive(true);
        if(!origin.GetComponent<EditorSimulatorPose>())origin.gameObject.AddComponent<EditorSimulatorPose>();
        yield return new WaitForSecondsRealtime(3);
        Check(!reality.network.Ready&&!reality.puzzle.CalibrationGranted&&reality.portal.Count==0&&!reality.shard.gameObject.activeSelf,"fresh Play resets calibration, shard and portal");
        Check(!FindFirstObjectByType<MRRoomSetupPanel>().Root.gameObject.activeSelf,"fresh Play hides setup assistance");
        var gateway=GameObject.Find("LabRoot/Room_Entrance/Pf_Lab_Gateway");
        Check(!gateway.GetComponent<BoxCollider>().enabled&&gateway.GetComponent<MeshCollider>().enabled,"airlock shell retained; solid BoxCollider stays disabled");
        Check(FindObjectsByType<XROrigin>(FindObjectsSortMode.None).Length==1,"one XR Origin");
        Check(origin.CameraInOriginSpaceHeight>1.5f&&origin.CameraInOriginSpaceHeight<1.8f,"simulator head is standing, not floor-level");
        var boot=origin.GetComponent<QuestTrackingBootstrap>();Check(boot&&boot.entrance,"authored startup and path references valid");
        Check(boot.EditorVerifyTrackingGate(),"tracking gate disables actual child body transformer and restores provider states");
        var rotation=origin.Camera.transform.localRotation;
        boot.AlignToEntrance();yield return null;
        Check(Quaternion.Angle(rotation,origin.Camera.transform.localRotation)<.01f,"startup yaw leaves tracked camera local rotation untouched");
        Check(Vector3.Dot(PhaseRoomPlacement.Horizontal(origin.Camera.transform.forward),PhaseRoomPlacement.Horizontal(boot.entrance.position-boot.spawnFloor))>.999f,"startup yaw points toward working airlock");
        Check(Mathf.Abs(origin.transform.position.y-boot.spawnFloor.y)<.03f,"origin floor matches measured lab floor");
        Check(Mathf.Abs(origin.transform.lossyScale.x-1)<.001f,"rig scale unchanged");
        foreach(var p in origin.GetComponentsInChildren<LocomotionProvider>(true))p.enabled=false;
        QuestTrackingBootstrap.ApplyYaw(origin,Vector3.right);
        origin.MoveCameraToWorldLocation(new Vector3(-5.8f,1.65f,13.55f));yield return null;
        reality.EditorMissingSurfaces=true;yield return Primary(reality);
        yield return Until(()=>reality.RoomUnavailable&&!reality.LoadingRoom,7,"missing room produces actionable failure");
        var setup=FindFirstObjectByType<MRRoomSetupPanel>();
        Check(setup&&setup.Root.gameObject.activeSelf,"Spatial Rift room setup panel visible");
        yield return Until(()=>setup.GetComponentsInChildren<MRRoomSetupAction>().Length==2,1,"real XR ray/Trigger action and return buttons visible");
        Check(!reality.network.Ready&&!reality.puzzle.CalibrationGranted,"no room cannot award calibration");
        yield return PressRoomButton(setup.GetComponentsInChildren<MRRoomSetupAction>().Single(a=>a.name=="Return to laboratory"));
        yield return Until(()=>reality.Layer==RealityShiftController.RealityLayer.Laboratory,5,"real XR Trigger on cancel restores laboratory");
        Check(!reality.puzzle.CalibrationGranted&&!reality.puzzle.InteractionEnabled,"cancel cannot bypass calibration");
        reality.EditorMissingSurfaces=false;yield return Primary(reality);
        yield return Until(()=>reality.network.Ready,7,"retry creates exactly one network");
        var network=reality.network;
        var forward=PhaseRoomPlacement.Horizontal(origin.Camera.transform.forward);
        for(int i=0;i<3;i++)
        {
            var delta=network.EditorTarget(i).transform.position-origin.Camera.transform.position;
            Check(Vector3.Dot(forward,delta.normalized)>.80f,"anchor "+i+" remains in front cone");
            Check(delta.magnitude<2.4f,"anchor "+i+" remains reachable by near/far ray");
        }
        Check(FindObjectsByType<PhaseCalibrationTarget>(FindObjectsInactive.Include,FindObjectsSortMode.None).Length==4,"three anchors and one core, no duplicates");
        var panel=FindFirstObjectByType<MRGuidancePanel>();yield return null;
        Check(panel.IsVisible&&Vector3.Distance(panel.PanelRoot.position,reality.GuidancePose.position)<.001f,"guidance panel uses validated composition pose");
        network.EditorInput(1,true);yield return new WaitForSeconds(1);
        Check(network.CompletedAnchors==0,"wrong anchor rejected");
        network.EditorInput(0,true);yield return new WaitForSeconds(.3f);float charge=network.AnchorProgress;
        network.EditorInput(-1,false);yield return new WaitForSeconds(.2f);
        Check(network.AnchorProgress<charge,"lost aim decays charge");
        for(int i=0;i<3;i++){network.EditorInput(i,true);yield return new WaitForSeconds(1);Check(network.CompletedAnchors==i+1,"ordered anchor "+(i+1));}
        network.EditorInput(-1,false);yield return Until(()=>network.BarrierOpen,3,"existing barrier opens");
        network.EditorInput(3,true);yield return new WaitForSeconds(2.1f);network.EditorReleaseInput();
        Check(network.Calibrated&&network.CalibrationCount==1,"existing moving core grants once");
        yield return Primary(reality);yield return Until(()=>reality.Layer==RealityShiftController.RealityLayer.Laboratory,5,"success restores laboratory");
        Check(reality.puzzle.CalibrationGranted&&!reality.puzzle.IsSolved,"rings unlocked but not solved or changed");
        Check(!reality.shard.gameObject.activeSelf&&reality.portal.Count==0,"shard and portal not advanced");
        yield return PlacementRooms(reality);
        reality.EditorReleasePrimary();running=false;
        Debug.Log($"[QuestVideo] COMPLETE {checks} checks. Hardware permission/setup/recenter still require standalone Quest.");
    }
    IEnumerator PlacementRooms(RealityShiftController reality)
    {
        var utility=reality.roomUtility;utility.gameObject.SetActive(true);yield return null;
        var view=new GameObject("EditorOnly_PlacementProbe").transform;
        foreach(var name in new[]{"Bedroom/Bedroom00","Other/OtherRoom09_LargeSpace"})
        {
            var prefab=UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Packages/com.meta.xr.mrutilitykit/Core/Rooms/Prefabs/"+name+".prefab");
            Check(prefab,"SDK synthetic test room available: "+name);
            var task=utility.LoadSceneFromPrefab(prefab);
            yield return Until(()=>task.IsCompleted,10,"synthetic room loading completed");
            Check(task.IsCompletedSuccessfully&&task.Result==Meta.XR.MRUtilityKit.MRUK.LoadDeviceResult.Success,"synthetic MRUK data loaded successfully");
            var room=utility.Rooms.Single();var bounds=room.GetRoomBounds();
            int safe=0,rejected=0;
            foreach(float x in new[]{-.25f,0,.25f})foreach(float z in new[]{-.25f,0,.25f})
            {
                view.position=new Vector3(bounds.center.x+bounds.size.x*x,room.FloorAnchors[0].transform.position.y+1.65f,bounds.center.z+bounds.size.z*z);
                for(int a=0;a<8;a++)
                {
                    view.rotation=Quaternion.Euler(0,a*45,0);
                    if(PhaseRoomPlacement.TryDirection(room,view,view.forward,out var poses))
                    {
                        safe++;
                        Check(poses.All(p=>Vector3.Dot(PhaseRoomPlacement.Horizontal(view.forward),(p.position-view.position).normalized)>.7f),"synthetic placement remains forward-facing");
                    }
                    else rejected++;
                }
            }
            Debug.Log($"[QuestVideo] MRUK_ROOM {name} safe={safe} rejected={rejected} bounds={bounds}");
            Check(safe>0,"safe layout found in "+name);
            view.position=bounds.max+Vector3.one*5;
            Check(!PhaseRoomPlacement.TryDirection(room,view,view.forward,out _),"outside room rejected");
            yield return new WaitForSecondsRealtime(.25f); // Let native room discovery dispatch its completion before clearing.
        }
        Destroy(view.gameObject);utility.ClearScene();utility.gameObject.SetActive(false);
    }
    IEnumerator PressRoomButton(MRRoomSetupAction button)
    {
        var all=FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include,FindObjectsSortMode.None);
        foreach(var h in all)Debug.Log("[QuestVideo] RAY "+string.Join("/",h.GetComponentsInParent<Transform>(true).Reverse().Select(t=>t.name))+" active="+h.gameObject.activeInHierarchy+" enabled="+h.enabled);
        var hand=all.Single(h=>h.GetComponentsInParent<Transform>(true).Any(t=>t.name=="Right Controller"));
        var driver=hand.GetComponentInParent<TrackedPoseDriver>(true);
        var modality=FindFirstObjectByType<UnityEngine.XR.Interaction.Toolkit.Inputs.XRInputModalityManager>();
        bool modalityEnabled=modality&&modality.enabled,active=driver.gameObject.activeSelf;
        var oldMode=hand.activateInput.inputSourceMode;bool enabled=driver.enabled;
        var oldPosition=driver.transform.position;var oldRotation=driver.transform.rotation;
        try
        {
            // Explicit QA-only pose/input injection; never serialized and never in Android.
            if(modality)modality.enabled=false;
            driver.gameObject.SetActive(true);
            driver.enabled=false;
            var eye=FindFirstObjectByType<XROrigin>().Camera.transform;
            var position=eye.position+eye.right*.2f-eye.up*.2f;
            driver.transform.SetPositionAndRotation(position,Quaternion.LookRotation(button.transform.position-position,Vector3.up));
            yield return Until(()=>button.GetComponent<XRSimpleInteractable>().isHovered,5,"existing Near/Far Ray hovers room button");
            hand.activateInput.inputSourceMode=XRInputButtonReader.InputSourceMode.ManualValue;
            hand.activateInput.QueueManualState(false,0);yield return new WaitForSeconds(.4f);
            hand.activateInput.QueueManualState(true,1);yield return new WaitForSeconds(.2f);
            hand.activateInput.QueueManualState(false,0);yield return null;
        }
        finally
        {
            hand.activateInput.manualPerformed=false;hand.activateInput.manualValue=0;hand.activateInput.inputSourceMode=oldMode;
            driver.transform.SetPositionAndRotation(oldPosition,oldRotation);driver.enabled=enabled;
            driver.gameObject.SetActive(active);if(modality)modality.enabled=modalityEnabled;
        }
    }
}
#endif
