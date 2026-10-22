#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Meta.XR.MRUtilityKit;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class SpatialRiftBridgeCommands
{
    public static string C3PlacementQA(string args)
    {
        if (!Application.isPlaying) return "REFUSED: explicit Play Mode required";
        if (Object.FindFirstObjectByType<RedPlacementQA>()) return "already running";
        new GameObject("EditorOnly_RedPlacementQA") { hideFlags = HideFlags.DontSave }.AddComponent<RedPlacementQA>().Begin(args);
        return "placement QA started";
    }
}

// Real native MRUK prefab geometry, not the no-room Editor fallback used by puzzle interaction QA.
public sealed class RedPlacementQA : MonoBehaviour
{
    readonly StringBuilder report = new StringBuilder();
    int passes, failures;
    string label;
    public void Begin(string value) { label = string.IsNullOrEmpty(value) ? "placement" : value; StartCoroutine(Run()); }
    void Check(bool ok, string text)
    {
        if (ok) passes++; else failures++;
        report.AppendLine((ok ? "PASS " : "FAIL ") + text);
    }
    static Transform Part(Transform parent, string name, Vector3 pos, Vector3 size, float yaw = 0)
    {
        var t = new GameObject(name).transform; t.SetParent(parent, false);
        t.localPosition = pos; t.localScale = size; t.localRotation = Quaternion.Euler(0, yaw, 0); return t;
    }
    static GameObject Room(Transform parent, int index, float width, float depth, float height)
    {
        var root = new GameObject("PlacementRoom_" + index); root.transform.SetParent(parent, false);
        root.transform.position = new Vector3(100 + index * 30, 0, 100);
        // Prefab quads face outwards; MRUK converts the normals to face into the room.
        Part(root.transform, "WALL_FACE", new Vector3(0,height/2,depth/2), new Vector3(width,height,1));
        Part(root.transform, "WALL_FACE", new Vector3(width/2,height/2,0), new Vector3(depth,height,1),90);
        Part(root.transform, "WALL_FACE", new Vector3(0,height/2,-depth/2), new Vector3(width,height,1),180);
        Part(root.transform, "WALL_FACE", new Vector3(-width/2,height/2,0), new Vector3(depth,height,1),270);
        return root;
    }
    static bool ExactClear(MRUKRoom room, Transform eye, Pose pose, int side)
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        if (!(bool)typeof(RedWorkshopPlacement).GetMethod("StationClear", flags).Invoke(null, new object[] { room, eye.position, pose, side })) return false;
        for (int i=0; i<RedWorkshopPlacement.HomeCount; i++)
            if (!(bool)typeof(RedWorkshopPlacement).GetMethod("HomeClear", flags).Invoke(null, new object[] { room, eye.position, pose, i })) return false;
        return true;
    }
    // Independent oracle: PhysX's oriented box collision, NOT the placement routine being tested.
    // A rotated, separated pair whose projected AABBs overlap must not consume real free floor space.
    void CheckRotatedFurniture(MRUKRoom room)
    {
        var anchor=room.Anchors.Single(a=>a.HasAnyLabel(MRUKAnchor.SceneLabels.TABLE));
        var obstacleGO=new GameObject("EditorOnly_GeometryObstacle") { hideFlags=HideFlags.DontSave };
        var candidateGO=new GameObject("EditorOnly_GeometryCandidate") { hideFlags=HideFlags.DontSave };
        try
        {
            obstacleGO.transform.SetParent(anchor.transform,false);
            var obstacle=obstacleGO.AddComponent<BoxCollider>(); obstacle.isTrigger=true;
            var padded=anchor.VolumeBounds.Value; padded.Expand(.06f);
            obstacle.center=padded.center; obstacle.size=padded.size;
            var candidate=candidateGO.AddComponent<BoxCollider>(); candidate.isTrigger=true;
            var local=new Bounds(new Vector3(0,.45f,0),new Vector3(1.18f,.90f,.62f));
            candidate.center=local.center; candidate.size=local.size;
            var method=typeof(RedWorkshopPlacement).GetMethod("RoomBoxClear",BindingFlags.Static|BindingFlags.NonPublic);
            var center=anchor.transform.TransformPoint(padded.center); var floor=room.GetRoomBounds().min.y;
            Physics.SyncTransforms();
            report.AppendLine($"INFO oracle obstacle center={center:F3}, local={padded}, scale={anchor.transform.lossyScale:F3}");
            int falseBlocks=0,missed=0,clearCases=0,blockedCases=0;
            string first="";
            foreach(float yaw in new[]{0f,15f,30f,45f,60f,75f,90f})
                for(int x=-7;x<=7;x++) for(int z=-7;z<=7;z++)
                {
                    var pose=new Pose(new Vector3(center.x+x*.15f,floor,center.z+z*.15f),Quaternion.Euler(0,yaw,0));
                    bool inside=true;
                    for(int i=0;i<8;i++)
                    {
                        var corner=new Vector3((i&1)==0?local.min.x:local.max.x,(i&2)==0?.02f:local.max.y,(i&4)==0?local.min.z:local.max.z);
                        inside &= room.IsPositionInRoom(pose.position+pose.rotation*corner);
                    }
                    if(!inside)continue;
                    candidateGO.transform.SetPositionAndRotation(pose.position,pose.rotation);
                    bool collision=Physics.ComputePenetration(candidate,pose.position,pose.rotation,
                        obstacle,obstacle.transform.position,obstacle.transform.rotation,out _,out float penetration);
                    if(collision && penetration<.002f)continue; // exact-contact tolerance is not this regression
                    bool accepted=(bool)method.Invoke(null,new object[]{room,pose,local});
                    if(collision){blockedCases++;if(accepted)missed++;}
                    else {clearCases++;if(!accepted){falseBlocks++;if(first.Length==0)first=$"position={pose.position:F3}, yaw={yaw}";}}
                }
            report.AppendLine($"INFO PhysX box oracle: clear={clearCases}, blocked={blockedCases}, false-blocks={falseBlocks}, unsafe={missed}; first false-block: {first}");
            Check(clearCases>100 && blockedCases>100,"rotated furniture oracle covers both free and occupied configurations");
            Check(falseBlocks==0,"separated rotated furniture is not rejected by an enlarged axis-aligned projection");
            Check(missed==0,"all actual oriented furniture intersections remain blocked");
        }
        finally { Object.Destroy(obstacleGO); Object.Destroy(candidateGO); }
    }
    void CheckBoxMath()
    {
        var aGO=new GameObject("EditorOnly_BoxA") { hideFlags=HideFlags.DontSave };
        var bGO=new GameObject("EditorOnly_BoxB") { hideFlags=HideFlags.DontSave };
        try
        {
            var a=aGO.AddComponent<BoxCollider>(); a.isTrigger=true;
            var b=bGO.AddComponent<BoxCollider>(); b.isTrigger=true;
            var random=new System.Random(1022);
            float Range(float lo,float hi)=>(float)(lo+random.NextDouble()*(hi-lo));
            Vector3 Scale()=>new Vector3(Range(.6f,1.7f),Range(.6f,1.7f),Range(.6f,1.7f));
            Quaternion Rotation()=>Quaternion.Euler(Range(-80,80),Range(-180,180),Range(-80,80));
            var method=typeof(RedWorkshopPlacement).GetMethod("BoxesIntersect",BindingFlags.Static|BindingFlags.NonPublic);
            int mismatch=0,asymmetric=0,overlap=0,clear=0;
            for(int i=0;i<600;i++)
            {
                a.center=new Vector3(.08f,-.11f,.03f); a.size=new Vector3(.7f,.4f,1.1f);
                b.center=new Vector3(-.05f,.07f,.09f); b.size=new Vector3(.8f,.7f,.4f);
                aGO.transform.SetPositionAndRotation(new Vector3(1000,1000,1000),Rotation()); aGO.transform.localScale=Scale();
                bGO.transform.SetPositionAndRotation(aGO.transform.position+new Vector3(Range(-1.4f,1.4f),Range(-1,1),Range(-1.4f,1.4f)),Rotation()); bGO.transform.localScale=Scale();
                Physics.SyncTransforms();
                bool hit=Physics.ComputePenetration(a,a.transform.position,a.transform.rotation,b,b.transform.position,b.transform.rotation,out _,out float depth);
                if(hit && depth<.002f)continue;
                if(hit)overlap++;else clear++;
                bool ab=(bool)method.Invoke(null,new object[]{new Bounds(a.center,a.size),b.transform.worldToLocalMatrix*a.transform.localToWorldMatrix,new Bounds(b.center,b.size)});
                bool ba=(bool)method.Invoke(null,new object[]{new Bounds(b.center,b.size),a.transform.worldToLocalMatrix*b.transform.localToWorldMatrix,new Bounds(a.center,a.size)});
                if(ab!=hit)mismatch++; if(ab!=ba)asymmetric++;
            }
            report.AppendLine($"INFO independent 3D PhysX cases: clear={clear}, overlapping={overlap}, mismatches={mismatch}, asymmetric={asymmetric}");
            Check(clear>100 && overlap>100,"3D geometry tests cover tilted and non-uniformly scaled boxes");
            Check(mismatch==0,"15-axis box test agrees with independent PhysX collision results");
            Check(asymmetric==0,"box intersection is symmetric under swapping both objects");
        }
        finally { Object.Destroy(aGO); Object.Destroy(bGO); }
    }
    IEnumerator Run()
    {
        var utility = Object.FindFirstObjectByType<MRUK>(FindObjectsInactive.Include);
        Check(utility && utility.Rooms.Count == 0, "existing MRUK has no loaded room data to overwrite");
        if (!utility || utility.Rooms.Count != 0) { Finish(); yield break; }
        bool active = utility.gameObject.activeSelf, loaded = false;
        int roomsChecked=0;
        var collection = new GameObject("EditorOnly_RedPlacementRooms") { hideFlags = HideFlags.DontSave };
        var probe = new GameObject("EditorOnly_RedPlacementEye") { hideFlags = HideFlags.DontSave };
        var rig = Object.FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>();
        var rigPosition = rig ? rig.transform.position : Vector3.zero;
        var rigRotation = rig ? rig.transform.rotation : Quaternion.identity;
        try
        {
            var sources = new GameObject[9];
            sources[0] = Room(collection.transform,0,6,6,2.7f);
            sources[1] = Room(collection.transform,1,4,6,2.7f);
            // Same legacy room: the compact rack can now use the previously obstructed near position.
            foreach (float side in new[] {-1f,1f})
                Part(sources[1].transform,"BED",new Vector3(side*1.25f,.3f,.25f),new Vector3(1.20f,.60f,1.90f));
            sources[2] = Room(collection.transform,2,6,6,2.7f);
            Part(sources[2].transform,"STORAGE",new Vector3(0,1.3f,0),new Vector3(5.9f,2.6f,5.9f));
            sources[3] = Room(collection.transform,3,6,6,2.15f);
            sources[4] = Room(collection.transform,4,6,6,2.7f);
            Part(sources[4].transform,"DOOR_FRAME",new Vector3(0,1.1f,1.25f),new Vector3(1.4f,2.2f,1));
            sources[5] = Room(collection.transform,5,6,6,2.7f);
            Part(sources[5].transform,"TABLE",new Vector3(0,.8f,1.25f),new Vector3(.7f,.2f,.6f),35);
            sources[6] = Room(collection.transform,6,5.69f,4.96f,2.52f);
            // Furnished-room aisle: the player is offset from its centre. The bench fits straight,
            // but forcing it to face radially away from the eye rotates its wide rack into bed/couch.
            Part(sources[6].transform,"BED",new Vector3(-1.6f,.3f,.6f),new Vector3(1.4f,.6f,3.6f));
            Part(sources[6].transform,"COUCH",new Vector3(1.6f,.3f,.6f),new Vector3(1.4f,.6f,3.6f));
            // Conservative measured aisle: 145 +/-3 cm -> 142 cm. Fixed right-hand seat remains present.
            sources[7]=Room(collection.transform,7,4.42f,6,2.7f);
            sources[8]=Room(collection.transform,8,4.42f,5.8f,2.7f);
            foreach(int index in new[]{7,8})
            {
                Part(sources[index].transform,"BED",new Vector3(-1.46f,.32f,.5f),new Vector3(1.5f,.64f,3.8f));
                Part(sources[index].transform,"COUCH",new Vector3(1.46f,.32f,.5f),new Vector3(1.5f,.64f,3.8f));
                Part(sources[index].transform,"TABLE",new Vector3(1.01f,.40f,1.7f),new Vector3(.60f,.80f,.60f));
            }
            Part(sources[8].transform,"STORAGE",new Vector3(0,.60f,.55f),new Vector3(1.38f,1.2f,.60f));
            utility.gameObject.SetActive(true); yield return null;
            var load = utility.LoadSceneFromPrefab(collection,false);
            float until = Time.realtimeSinceStartup + 25;
            while(!load.IsCompleted && Time.realtimeSinceStartup<until) yield return null;
            Check(load.IsCompletedSuccessfully && load.Result == MRUK.LoadDeviceResult.Success,"native MRUK discovery completed");
            if(!load.IsCompletedSuccessfully || load.Result != MRUK.LoadDeviceResult.Success) yield break;
            loaded=true; yield return null; yield return null;
            // Scene bootstrap / MRUK world-locking may translate imported room roots during discovery.
            // Evaluate from their actual measured bounds, never from the authoring prefab's coordinates.
            rigPosition = rig ? rig.transform.position : Vector3.zero;
            rigRotation = rig ? rig.transform.rotation : Quaternion.identity;
            Check(utility.Rooms.Count==sources.Length,"nine native rooms loaded");
            foreach(var source in sources)
            {
                int index=Array.IndexOf(sources,source);
                var room=utility.Rooms.Single(r => index>=7 ? Mathf.Abs(Mathf.Min(r.GetRoomBounds().size.x,r.GetRoomBounds().size.z)-4.42f)<.02f && Mathf.Abs(Mathf.Max(r.GetRoomBounds().size.x,r.GetRoomBounds().size.z)-(index==7?6:5.8f))<.02f
                    : Mathf.Abs(Mathf.Min(r.GetRoomBounds().size.x,r.GetRoomBounds().size.z)-4.42f)<.02f ? false
                    : index==1 ? r.Anchors.Any(a=>a.HasAnyLabel(MRUKAnchor.SceneLabels.BED)) && !r.Anchors.Any(a=>a.HasAnyLabel(MRUKAnchor.SceneLabels.COUCH))
                    : index==2 ? r.Anchors.Any(a=>a.HasAnyLabel(MRUKAnchor.SceneLabels.STORAGE))
                    : index==3 ? r.GetRoomBounds().size.y<2.2f
                    : index==4 ? r.Anchors.Any(a=>a.HasAnyLabel(MRUKAnchor.SceneLabels.DOOR_FRAME))
                    : index==5 ? r.Anchors.Any(a=>a.HasAnyLabel(MRUKAnchor.SceneLabels.TABLE))
                    : index==6 ? r.Anchors.Any(a=>a.HasAnyLabel(MRUKAnchor.SceneLabels.COUCH))
                    : r.GetRoomBounds().size.y>2.5f && !r.Anchors.Any(a=>a.VolumeBounds.HasValue || a.HasAnyLabel(MRUKAnchor.SceneLabels.DOOR_FRAME)));
                var bounds=room.GetRoomBounds();
                var floorCenter=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
                report.AppendLine("INFO bounds "+index+" "+bounds+" source="+source.transform.position);
                var forward=Vector3.forward;
                var directional=room.Anchors.Where(a=>a.HasAnyLabel(MRUKAnchor.SceneLabels.BED|MRUKAnchor.SceneLabels.COUCH|MRUKAnchor.SceneLabels.DOOR_FRAME|MRUKAnchor.SceneLabels.TABLE)).ToArray();
                if(index>=7)directional=room.Anchors.Where(a=>a.HasAnyLabel(MRUKAnchor.SceneLabels.BED|MRUKAnchor.SceneLabels.COUCH)).ToArray();
                if(directional.Length>0)
                {
                    var center=Vector3.zero; foreach(var a in directional) center+=a.GetAnchorCenter(); center/=directional.Length;
                    forward=RedWorkshopPlacement.Flat(center-floorCenter);
                }
                probe.transform.SetPositionAndRotation(floorCenter+Vector3.up*1.65f,Quaternion.LookRotation(forward));
                if(index==6) probe.transform.position += Vector3.Cross(Vector3.up,forward)*.32f-forward*.3f;
                Check(PhaseRoomPlacement.HasRoom(room,probe.transform),"valid native floor/walls and eye inside fixture "+index);
                var exact=new Pose(floorCenter+forward*1.25f,Quaternion.LookRotation(forward));
                bool exactOK=ExactClear(room,probe.transform,exact,1)||ExactClear(room,probe.transform,exact,-1);
                report.AppendLine("INFO fixture "+index+" exact1.25="+exactOK);
                bool placed=RedWorkshopPlacement.TryRoom(room,probe.transform,forward,out var layout);
                report.AppendLine("INFO fixture "+index+": "+RedWorkshopPlacement.LastPlacement);
                if(index==0) Check(placed && Mathf.Abs(Vector3.Distance(layout.station.position,floorCenter)-.9f)<.01f,"empty room prefers close 0.9m station");
                if(index==1)
                {
                    Check(exactOK,"furniture regression: original 1.25m position really is clear");
                    bool nearClear=false;
                    foreach(float distance in new[]{.9f,.85f,1f})
                        foreach(float yaw in new[]{0f,15f,-15f,30f,-30f,45f,-45f})
                        {
                            var facing=Quaternion.Euler(0,yaw,0)*forward;
                            var pose=new Pose(floorCenter+facing*distance,Quaternion.LookRotation(facing));
                            nearClear |= ExactClear(room,probe.transform,pose,1)||ExactClear(room,probe.transform,pose,-1);
                        }
                    Check(nearClear,"compact rack fits a near candidate in the former wide-rack regression room");
                    Check(placed,"furniture regression: search finds available bay rather than false no-space");
                    if(placed) Check(Vector3.Distance(layout.station.position,floorCenter)<=1.01f,"compact layout no longer requires the distant bay in this fixture");
                }
                if(index==2) Check(!placed,"solid furniture still rejects every candidate");
                if(index==3) Check(!placed,"ceiling below 2.3m rack still rejects rather than clipping");
                if(index==4) Check(!exactOK,"door opening cannot be occupied by the workstation");
                if(index==5)
                {
                    Check(!exactOK,"rotated real tabletop intersection remains blocked");
                    CheckRotatedFurniture(room);
                }
                if(index==6)
                {
                    bool oldSearchClear=false;
                    foreach(float distance in new[]{.9f,.85f,1f,1.1f,1.15f,1.25f,1.4f})
                        foreach(float yaw in new[]{0f,15f,-15f,30f,-30f,45f,-45f})
                        {
                            var facing=Quaternion.Euler(0,yaw,0)*forward;
                            var position=probe.transform.position+facing*distance; position.y=bounds.min.y;
                            var oldPose=new Pose(position,Quaternion.LookRotation(facing));
                            oldSearchClear |= ExactClear(room,probe.transform,oldPose,1)||ExactClear(room,probe.transform,oldPose,-1);
                        }
                    report.AppendLine("INFO compact layout fits legacy coupled candidates="+oldSearchClear);
                    var safePose=new Pose(floorCenter+forward*.91f,Quaternion.LookRotation(forward));
                    Check(ExactClear(room,probe.transform,safePose,1)||ExactClear(room,probe.transform,safePose,-1),"offset aisle has an independently validated straight free position");
                    Check(placed,"independent position/facing search finds the furnished aisle");
                }
                if(index==7)
                {
                    Check(exactOK,"142cm aisle: straight tabletop layout clears both beds and fixed right seat");
                    Check(placed,"142cm aisle: automatic placement finds safe compact layout without ignoring furniture");
                    foreach(float headYaw in new[]{-27f,-11f,3f,11f,27f})
                    {
                        var gaze=Quaternion.Euler(0,headYaw,0)*forward;
                        bool found=RedWorkshopPlacement.TryRoom(room,probe.transform,gaze,out var yawLayout);
                        Check(found,"142cm aisle: head yaw "+headYaw+" still finds a safe wall-aligned composition");
                        if(found)
                        {
                            Check(ExactClear(room,probe.transform,yawLayout.station,yawLayout.side),"head yaw "+headYaw+" retains every clearance check");
                            var reach=yawLayout.station.position-probe.transform.position; reach.y=0;
                            Check(reach.magnitude<=1.01f,"head yaw "+headYaw+" chooses a close bay before distant candidates");
                            report.AppendLine("INFO head yaw "+headYaw+": "+RedWorkshopPlacement.LastPlacement);
                        }
                    }
                }
                if(index==8)Check(!exactOK,"142cm aisle: real cabinet in module travel zone blocks the same straight pose");
                if(placed)
                {
                    Check(ExactClear(room,probe.transform,layout.station,layout.side),"accepted layout retains all furniture/room/visibility checks "+index);
                    var delta=layout.station.position-probe.transform.position; delta.y=0;
                    Check(delta.magnitude>=.85f-.001f && delta.magnitude<=1.4f+.001f && Vector3.Angle(forward,delta)<=60.01f,
                        "accepted layout remains within safe near/far reach and in front of player "+index);
                    var before=layout.station;
                    Check(RedWorkshopPlacement.TryDirection(room,probe.transform,forward,out var again) && Vector3.Distance(before.position,again.station.position)<.001f,"manual retry matches automatic placement "+index);
                }
                probe.transform.position=room.GetRoomBounds().max+Vector3.one*10;
                Check(!RedWorkshopPlacement.TryRoom(room,probe.transform,Vector3.forward,out _),"out-of-room player rejected "+index);
                roomsChecked++;
                yield return null;
            }
            Check(!rig || (Vector3.Distance(rig.transform.position,rigPosition)<.001f && Quaternion.Angle(rig.transform.rotation,rigRotation)<.01f),"placement does not move XR Origin");
            CheckBoxMath();
        }
        finally
        {
            Check(roomsChecked==9,"all nine room fixtures completed without interruption");
            if(loaded) { utility.ClearScene(); utility.gameObject.SetActive(active); }
            Object.Destroy(collection); Object.Destroy(probe); Finish();
        }
    }
    void Finish()
    {
        report.AppendLine($"TOTAL {passes} PASS / {failures} FAIL");
        Directory.CreateDirectory("AuditBackups/20261022-QuestPlacementGeometry/QA");
        File.WriteAllText("AuditBackups/20261022-QuestPlacementGeometry/QA/"+label+".txt",report.ToString());
        Debug.Log("[RedPlacementQA] "+label+$" {passes} PASS / {failures} FAIL");
        Object.Destroy(gameObject);
    }
}
#endif
