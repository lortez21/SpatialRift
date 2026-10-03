#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Unity.XR.CoreUtils;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using Object=UnityEngine.Object;

/// <summary>Explicit Editor-only synthetic checks and Game captures, not proof of Quest tracking/controller fit.</summary>
public static class QuestFourFixChecks
{
    [UnityEditor.MenuItem("Tools/Spatial Rift/Inspect live simulator hands (read only) %#F9")]
    public static void InspectLiveSimulatorHands()
    {
        if(!Application.isPlaying)throw new InvalidOperationException("Play Mode required; this inspection does not start or alter simulation.");
        var rig=Object.FindFirstObjectByType<XROrigin>();
        if(!rig||!rig.CameraFloorOffsetObject)throw new InvalidOperationException("A live XR Origin and tracking space are required.");
        var grips=rig.GetComponentsInChildren<GripHandVisualPose>(true);
        if(grips.Length!=2||grips.Count(g=>g.hand==UnityEngine.XR.XRNode.LeftHand)!=1||grips.Count(g=>g.hand==UnityEngine.XR.XRNode.RightHand)!=1)
            throw new InvalidOperationException("Expected exactly one left and one right hand visual.");
        foreach(var grip in grips)
        {
            bool left=grip.hand==UnityEngine.XR.XRNode.LeftHand;
            var device=left?UnityEngine.InputSystem.XR.XRController.leftHand:UnityEngine.InputSystem.XR.XRController.rightHand;
            if(!(device is UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation.XRSimulatedController))
                throw new InvalidOperationException("Expected an existing XRSimulatedController; no device was injected.");
            if(!grip.isActiveAndEnabled||!grip.HasTrackedPose)throw new InvalidOperationException("Live visual tracking must be active, not replaced by QA poses.");
            var space=rig.CameraFloorOffsetObject.transform;
            var rawP=device.devicePosition.ReadValue();var rawR=device.deviceRotation.ReadValue();
            var expectedP=space.TransformPoint(rawP+rawR*grip.authoredLocalPosition);
            var expectedR=space.rotation*rawR*Quaternion.Euler(-90,0,0)*grip.authoredLocalRotation;
            string side=left?"l":"r";var bones=grip.GetComponentsInChildren<Transform>(true);
            var ix=bones.Single(t=>t.name=="hands:b_"+side+"_index1");var pk=bones.Single(t=>t.name=="hands:b_"+side+"_pinky1");var wr=bones.Single(t=>t.name=="hands:b_"+side+"_hand");
            float positionError=Vector3.Distance(expectedP,grip.transform.position),rotationError=Quaternion.Angle(expectedR,grip.transform.rotation);
            float fingersForward=Vector3.Dot(((ix.position+pk.position)*.5f-wr.position).normalized,space.rotation*rawR*Vector3.forward);
            float thumbUp=Vector3.Dot((ix.position-pk.position).normalized,space.rotation*rawR*Vector3.up);
            Debug.Log($"[SimulatorHands] LIVE {grip.hand}: device={device.layout} rawEuler={rawR.eulerAngles:F2}; positionError={positionError:F7} rotationError={rotationError:F5}; fingersVsAim={fingersForward:F4} thumbVsUp={thumbUp:F4}; scenePoseUntouched=true");
            if(positionError>.0001f||rotationError>.05f||fingersForward<.8f||thumbUp<.99f)
                throw new InvalidOperationException("Live simulator hand axes/position do not match the pointing frame.");
        }
        Debug.Log("[SimulatorHands] PASS both existing live devices; no pose/input/animator/renderer overrides were used.");
    }

    const string Directory="C:/Users/lugov/Documents/Codex/2026-09-29/unity-play-mode-markdown-unity-hierarchy/quest-four-review/editor";
    static GameObject Hologram(RingPuzzleController p)=>(GameObject)typeof(RingPuzzleController).GetField("hologramShard",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(p);
    public static IEnumerator Run(Action<bool,string> check)
    {
        var rig=Object.FindFirstObjectByType<XROrigin>();var boot=rig.GetComponent<QuestTrackingBootstrap>();
        check(Mathf.Abs(rig.transform.position.y-boot.spawnFloor.y)<.10f,"fresh Origin near authored floor, not at old 1.656 m eye-height offset");
        var eye=rig.Camera.transform;var eyeDriver=eye.GetComponent<TrackedPoseDriver>();
        var oldDriver=eyeDriver.enabled;eyeDriver.enabled=false;
        var transforms=rig.GetComponentsInChildren<Transform>(true);
        var positions=transforms.Select(t=>t.localPosition).ToArray();var rotations=transforms.Select(t=>t.localRotation).ToArray();
        var fields=typeof(QuestTrackingBootstrap).GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly).Where(f=>!f.IsInitOnly).ToDictionary(f=>f,f=>f.GetValue(boot));
        var camera=rig.Camera;int mask=camera.cullingMask;var clear=camera.clearFlags;var background=camera.backgroundColor;
        GameObject blocker=null;
        try
        {
            boot.EditorResetTrackingState();boot.EditorHideStartupView();
            check(boot.StartupViewHidden&&camera.cullingMask==0,"untracked world stays hidden without a head Canvas");
            var raw=new Vector3(.21f,1.62f,-.28f);var rot=Quaternion.Euler(12,73,0);
            eye.localPosition=new Vector3(3,0,3);eye.localRotation=Quaternion.Euler(80,-10,0);
            var staleP=eye.localPosition;var staleR=eye.localRotation;
            boot.EditorSimulateFloorFrame(false,true,raw,rot,0);boot.EditorSimulateFloorFrame(true,false,raw,rot,1);
            check(!boot.Ready&&boot.StartupAlignmentCount==0,"invalid Floor/head never promotes startup");
            boot.EditorSimulateFloorFrame(true,true,raw,rot,2);
            boot.EditorSimulateFloorFrame(true,true,raw,rot,2.76f);
            check(boot.Ready&&boot.StartupAlignmentCount==1,"valid stable RAW sample aligns despite deliberately stale camera Transform");
            var predicted=rig.CameraFloorOffsetObject.transform.TransformPoint(raw);
            check(Vector3.ProjectOnPlane(predicted-boot.spawnFloor,Vector3.up).magnitude<.001f&&Mathf.Abs(predicted.y-boot.spawnFloor.y-1.8f)<.001f,"raw head lands at safe spawn XZ / 1.80 m, shared +0.18 preserved");
            check(Vector3.Dot(PhaseRoomPlacement.Horizontal(rig.CameraFloorOffsetObject.transform.rotation*rot*Vector3.forward),PhaseRoomPlacement.Horizontal(boot.startupForward.forward))>.9999f,"startup raw yaw points toward dedicated working-exit direction");
            check(eye.localPosition==staleP&&eye.localRotation==staleR&&!boot.EditorTryRevealTrackedView(raw),"bootstrap never writes local HMD pose or reveals stale camera frame");
            eye.localPosition=raw;eye.localRotation=rot;
            check(boot.EditorTryRevealTrackedView(raw)&&camera.cullingMask==mask&&!boot.StartupViewHidden,"only consumed, collider-safe tracked camera reveals the scene");
            var onceP=rig.transform.position;var onceR=rig.transform.rotation;
            for(int i=0;i<10;i++)boot.EditorSimulateFloorFrame(true,true,raw,rot,4+i);
            check(boot.StartupAlignmentCount==1&&Vector3.Distance(onceP,rig.transform.position)<.00001f&&onceR==rig.transform.rotation,"no repeated spawn/yaw correction after first reveal");
            blocker=GameObject.CreatePrimitive(PrimitiveType.Cube);blocker.name="EditorOnly_StartupObstruction";
            blocker.transform.position=boot.spawnFloor+Vector3.up;blocker.transform.localScale=Vector3.one*.3f;Physics.SyncTransforms();
            boot.EditorResetTrackingState();boot.EditorHideStartupView();
            boot.EditorSimulateFloorFrame(true,true,raw,rot,20);boot.EditorSimulateFloorFrame(true,true,raw,rot,21);
            check(!boot.Ready&&boot.StartupViewHidden&&boot.StartupAlignmentCount==0,"intentional blocking collider prevents unsafe reveal/alignment");
        }
        finally
        {
            if(blocker)Object.DestroyImmediate(blocker);
            boot.EditorRevealStartupView();boot.EditorResetTrackingState();
            foreach(var f in fields)f.Key.SetValue(boot,f.Value);
            for(int i=0;i<transforms.Length;i++){transforms[i].localPosition=positions[i];transforms[i].localRotation=rotations[i];}
            camera.cullingMask=mask;camera.clearFlags=clear;camera.backgroundColor=background;eyeDriver.enabled=oldDriver;Physics.SyncTransforms();
        }
        var puzzle=Object.FindFirstObjectByType<RingPuzzleController>();var h=ShardVisualGeometry.VisibleBounds(Hologram(puzzle));var p=ShardVisualGeometry.VisibleBounds(puzzle.PhysicalShard);
        check(Vector3.Distance(h.center,p.center)<.0001f&&Vector3.Distance(h.size,p.size)<.0001f,"actual active-mesh bounds: hologram and physical centre/size identical before reveal");
        Debug.Log($"[FourFix] GEOMETRY centre={p.center:F7} size={p.size:F7}; centreError={Vector3.Distance(h.center,p.center):F8} sizeError={Vector3.Distance(h.size,p.size):F8}");
        CheckCollider(puzzle.PhysicalShard,check);
        yield return Hands(rig,check);
    }
    static void CheckCollider(GameObject physical,Action<bool,string> check)
    {
        var box=physical.GetComponent<BoxCollider>();var mesh=physical.GetComponentsInChildren<MeshFilter>(true).Single(m=>m.gameObject.activeSelf);
        using(var data=UnityEditor.MeshUtility.AcquireReadOnlyMeshData(mesh.sharedMesh))
        using(var points=new Unity.Collections.NativeArray<Vector3>(data[0].vertexCount,Unity.Collections.Allocator.Temp))
        {
            data[0].GetVertices(points);float excess=0;Bounds actual=new Bounds(mesh.transform.TransformPoint(points[0]),Vector3.zero);
            foreach(var vertex in points)
            {
                var world=mesh.transform.TransformPoint(vertex);actual.Encapsulate(world);
                var local=box.transform.InverseTransformPoint(world)-box.center;
                excess=Mathf.Max(excess,Mathf.Abs(local.x)-box.size.x*.5f,Mathf.Abs(local.y)-box.size.y*.5f,Mathf.Abs(local.z)-box.size.z*.5f);
            }
            Debug.Log($"[FourFix] EXACT_VERTICES actualCentre={actual.center:F7} size={actual.size:F7}; colliderLocalExcess={excess:F7}; boxCentre={box.center:F7} boxSize={box.size:F7}");
            check(excess<.002f,"physical collider contains all actual active mesh vertices");
        }
    }
    static IEnumerator Hands(XROrigin rig,Action<bool,string> check)
    {
        var grips=rig.GetComponentsInChildren<GripHandVisualPose>(true);var eye=rig.Camera.transform;var space=rig.CameraFloorOffsetObject.transform;
        var modality=Object.FindFirstObjectByType<XRInputModalityManager>();bool modalityEnabled=modality&&modality.enabled;
        var controllers=grips.Select(g=>g.transform.parent.gameObject).ToArray();var active=controllers.Select(g=>g.activeSelf).ToArray();
        var rotations=new[]{Quaternion.Euler(-65,0,0),Quaternion.Euler(-90,0,0),Quaternion.Euler(-65,0,70),Quaternion.Euler(-65,45,0),Quaternion.Euler(-65,0,0),Quaternion.Euler(-65,0,0)};
        var enabled=grips.Select(g=>g.enabled).ToArray();var localP=grips.Select(g=>g.transform.localPosition).ToArray();var localR=grips.Select(g=>g.transform.localRotation).ToArray();
        var renderers=grips.SelectMany(g=>g.GetComponentsInChildren<Renderer>(true)).ToArray();var visible=renderers.Select(r=>r.enabled).ToArray();
        var rays=rig.GetComponentsInChildren<LineRenderer>(true);var raysHidden=rays.Select(r=>r.forceRenderingOff).ToArray();
        var handInputs=rig.GetComponentsInChildren<HandAnimator>(true);var inputsEnabled=handInputs.Select(h=>h.enabled).ToArray();
        var animators=grips.SelectMany(g=>g.GetComponentsInChildren<Animator>(true)).ToArray();var triggers=animators.Select(a=>a.GetFloat("Trigger")).ToArray();var squeezes=animators.Select(a=>a.GetFloat("Grip")).ToArray();
        try
        {
            if(modality)modality.enabled=false;
            foreach(var c in controllers)c.SetActive(true);
            foreach(var g in grips)g.enabled=false;
            foreach(var h in handInputs)h.enabled=false;
            foreach(var r in renderers)r.enabled=true;
            for(int k=0;k<rotations.Length;k++)
            {
                foreach(var a in animators){a.SetFloat("Grip",k>=4?1:0);a.SetFloat("Trigger",k==5?1:0);a.Update(0);}
                foreach(var grip in grips)
                {
                    bool left=grip.hand==UnityEngine.XR.XRNode.LeftHand;string side=left?"l":"r";
                    var worldP=eye.position+eye.forward*(k==1?.65f:.5f)+eye.right*(left?-.18f:.18f)-Vector3.up*.08f;
                    var rawRotation=Quaternion.Inverse(space.rotation)*Quaternion.LookRotation(PhaseRoomPlacement.Horizontal(eye.forward))*rotations[k];
                    grip.EditorApplyGripPose(space.InverseTransformPoint(worldP),rawRotation);
                    var bones=grip.GetComponentsInChildren<Transform>(true);
                    var ix=bones.Single(t=>t.name=="hands:b_"+side+"_index1");var pk=bones.Single(t=>t.name=="hands:b_"+side+"_pinky1");var wr=bones.Single(t=>t.name=="hands:b_"+side+"_hand");
                    check(Vector3.Dot((ix.position-pk.position).normalized,space.rotation*rawRotation*Vector3.forward)>.995f&&
                        Vector3.Dot(Vector3.Cross(ix.position-wr.position,pk.position-wr.position).normalized,space.rotation*rawRotation*Vector3.right)>.995f,
                        grip.hand+" anatomical thumb-side/palm axes follow grip in pose "+k+"; hardware fit still pending");
                }
                foreach(var ray in rays)ray.forceRenderingOff=true;
                yield return Capture("hands-"+k);
            }
        }
        finally
        {
            for(int i=0;i<grips.Length;i++){grips[i].transform.localPosition=localP[i];grips[i].transform.localRotation=localR[i];grips[i].enabled=enabled[i];}
            for(int i=0;i<renderers.Length;i++)renderers[i].enabled=visible[i];
            for(int i=0;i<rays.Length;i++)rays[i].forceRenderingOff=raysHidden[i];
            for(int i=0;i<handInputs.Length;i++)handInputs[i].enabled=inputsEnabled[i];
            for(int i=0;i<animators.Length;i++){animators[i].SetFloat("Trigger",triggers[i]);animators[i].SetFloat("Grip",squeezes[i]);}
            for(int i=0;i<controllers.Length;i++)controllers[i].SetActive(active[i]);
            if(modality)modality.enabled=modalityEnabled;
        }
    }
    public static IEnumerator CaptureNetwork(Action<bool,string> check)
    {
        var network=Object.FindFirstObjectByType<PhaseCalibrationNetwork>();var camera=Object.FindFirstObjectByType<XROrigin>().Camera;
        var old=camera.transform.rotation;var driver=camera.GetComponent<TrackedPoseDriver>();bool on=driver.enabled;driver.enabled=false;
        try
        {
            check(network.CompletedAnchors==0&&network.EditorTarget(0)&&network.EditorTarget(1)&&network.EditorTarget(2)&&Object.FindObjectsByType<PhaseCalibrationTarget>(FindObjectsInactive.Include,FindObjectsSortMode.None).Length==3,"network exposes exactly targets 0/1 plus core 2");
            foreach(var i in new[]{0,2,1})
            {
                camera.transform.rotation=Quaternion.LookRotation(network.EditorTarget(i).transform.position-camera.transform.position,Vector3.up);
                yield return Capture("mr-target-"+i);
            }
        }
        finally{camera.transform.rotation=old;driver.enabled=on;}
    }
    public static IEnumerator ObserveMaterialization(Action<bool,string> check)
    {
        var puzzle=Object.FindFirstObjectByType<RingPuzzleController>();var holo=Hologram(puzzle);var physical=puzzle.PhysicalShard;
        float deadline=Time.realtimeSinceStartup+90;
        while(puzzle.State!=RingPuzzleController.CycleState.Hologram&&Time.realtimeSinceStartup<deadline)yield return null;
        check(puzzle.State==RingPuzzleController.CycleState.Hologram,"normal scanner reaches hologram stage");
        var expected=ShardVisualGeometry.VisibleBounds(physical);var hb=ShardVisualGeometry.VisibleBounds(holo);
        var rootCentre=physical.transform.InverseTransformPoint(expected.center);
        check(Vector3.Distance(hb.center,expected.center)<.0001f&&Vector3.Distance(hb.size,expected.size)<.0001f,"hologram visible bounds match full physical source during actual normal cycle");
        yield return Capture("shard-hologram");
        while(puzzle.State==RingPuzzleController.CycleState.Hologram)yield return null;
        float maxCentreError=0,maxRatio=0;int frames=0;bool captured=false;
        while(puzzle.State==RingPuzzleController.CycleState.Materializing)
        {
            var b=ShardVisualGeometry.VisibleBounds(physical);var h=ShardVisualGeometry.VisibleBounds(holo);
            // The authored tomograph desk is moving. Compare in its current physical-root frame,
            // and compare the two visible centres directly; do not demand a frozen world-space desk.
            var expectedNow=physical.transform.TransformPoint(rootCentre);
            maxCentreError=Mathf.Max(maxCentreError,Vector3.Distance(b.center,expectedNow),Vector3.Distance(h.center,b.center));
            var ratio=b.size.y/expected.size.y;maxRatio=Mathf.Max(maxRatio,ratio);frames++;
            if(!captured&&ratio>.6f){captured=true;yield return Capture("shard-materializing");}else yield return null;
        }
        Debug.Log($"[FourFix] MATERIALIZATION frames={frames} maxCentreError={maxCentreError:F8} maxScaleRatio={maxRatio:F7}");
        check(frames>5&&maxCentreError<.0002f&&maxRatio<=1.0001f,"materialization stays at shared visual centre with no size overshoot, sampled "+frames+" frames");
        check(puzzle.MaterializationCount==1&&puzzle.State==RingPuzzleController.CycleState.ShardAvailable,"one physical shard becomes available after normal reveal");
        yield return Capture("shard-physical");
    }
    static IEnumerator Capture(string name)
    {
        System.IO.Directory.CreateDirectory(Directory);
        yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Directory+"/"+name+".png");yield return null;
    }
}
#endif
