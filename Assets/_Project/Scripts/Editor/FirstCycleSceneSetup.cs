#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>Explicit, undoable scene authoring. Never saves a scene or modifies a package asset.</summary>
public static class FirstCycleSceneSetup
{
    const string Folder = "Assets/_Project/FirstCycle";
    public static void Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Setup requires Edit Mode.");
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.name != "ARGame_Main_MR") throw new InvalidOperationException("Only ARGame_Main_MR is supported.");
        var portal = Find<PortalProgressController>();
        var puzzle = Find<RingPuzzleController>();
        var shard = Find<BlueShardGrabSequence>();
        if (!portal || !puzzle || !shard) throw new InvalidOperationException("Missing first-cycle references.");
        if (portal.transform.Find("FirstCycle_Authored")) { AlignCrack(portal); Debug.Log("[FirstCycleQA] Existing foundation retained; crack alignment refreshed. Scene UNSAVED."); return; }
        var frame = portal.transform.Find("PortalFrame");
        var crack = portal.GetComponentInChildren<SpriteRenderer>(true);
        if (!frame || !crack) throw new InvalidOperationException("PortalFrame or crack sprite missing.");
        Undo.IncrementCurrentGroup(); int undo = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Spatial Rift first-cycle foundation");
        Undo.RegisterFullObjectHierarchyUndo(portal.gameObject, "Portal foundation");
        Undo.RegisterFullObjectHierarchyUndo(puzzle.gameObject, "Puzzle foundation");
        EnsureFolder(Folder);
        var metal = Material("SocketMetal", "Universal Render Pipeline/Lit", new Color(.09f,.115f,.13f), Color.black);
        metal.SetFloat("_Metallic", .75f); metal.SetFloat("_Smoothness", .48f); AssetDatabase.SaveAssetIfDirty(metal);
        var dark = Material("InactiveSurface", "SpatialRift/PortalEnergy", new Color(.006f,.009f,.013f), Color.black);
        dark.SetFloat("_SurfaceNoise", 1); AssetDatabase.SaveAssetIfDirty(dark);
        var glow = Material("SocketEnergy", "SpatialRift/PortalEnergy", new Color(.012f,.018f,.025f), new Color(.018f,.033f,.043f));
        var railsMat = Material("FrameConduit", "SpatialRift/PortalEnergy", new Color(.015f,.021f,.03f), new Color(.018f,.027f,.033f));
        var socketMesh = MeshAsset("SocketCollar", Annulus(.25f,.15f,.15f));
        var rimMesh = MeshAsset("SocketRim", Annulus(.241f,.215f,.017f));
        var capMesh = MeshAsset("SocketBack", Annulus(.151f,0f,.012f));
        var authored = Child(portal.transform, "FirstCycle_Authored");
        // Keep original geometry intact for comparison / Undo, but render the consistent kit.
        foreach (var rootName in new[]{"ShardSockets_Left","ShardSockets_Right","ShardSockets_Top"})
        {
            var old = frame.Find(rootName);
            if (!old) continue;
            foreach (var r in old.GetComponentsInChildren<Renderer>(true)) { Undo.RecordObject(r,"Hide legacy socket visual"); r.enabled=false; }
            foreach (var c in old.GetComponentsInChildren<Collider>(true)) { Undo.RecordObject(c,"Disable legacy socket collision"); c.enabled=false; }
            foreach (var l in old.GetComponentsInChildren<Light>(true)) { Undo.RecordObject(l,"Disable socket point light"); l.enabled=false; }
        }
        var oldInactive = portal.transform.Find("Portal_Inactive_Gray");
        if (oldInactive) { Undo.RecordObject(oldInactive.gameObject,"Preserve old surface disabled"); oldInactive.gameObject.SetActive(false); }
        var active = portal.transform.Find("Portal_Active_Purple");
        if (active) { Undo.RecordObject(active.gameObject,"Keep portal inactive"); active.gameObject.SetActive(false); }
        var surface = Cube(authored, "PortalSurface_Inactive", new Vector3(0,1.71f,.005f), new Vector3(1.62f,2.57f,.018f), dark);
        var socketRoots = new Transform[3]; var rims = new MeshRenderer[3];
        var positions = new[]{new Vector3(.978f,1.8f,.24f),new Vector3(-.978f,1.8f,.24f),new Vector3(0,3.158f,.24f)};
        var rotations = new[]{new Vector3(-15,-10,0),new Vector3(-15,10,0),new Vector3(10,0,0)};
        for(int i=0;i<3;i++)
        {
            var root=Child(authored,new[]{"Socket_Blue","Socket_Future_Right","Socket_Future_Top"}[i]);
            root.localPosition=positions[i]; root.localRotation=Quaternion.Euler(rotations[i]); socketRoots[i]=root;
            var visuals=Child(root,"Visuals");
            MeshObject(visuals,"Collar",socketMesh,metal,Vector3.zero);
            rims[i]=MeshObject(visuals,"EnergyRim",rimMesh,glow,new Vector3(0,0,.083f));
            MeshObject(visuals,"Recess",capMesh,dark,new Vector3(0,0,-.063f));
            Cube(visuals,"FrameMount",new Vector3(0,0,-.12f),new Vector3(.28f,.21f,.18f),metal);
            for(int bolt=0;bolt<4;bolt++)
            {
                float angle=(45+90*bolt)*Mathf.Deg2Rad;
                Cube(visuals,"Fastener_"+bolt,new Vector3(Mathf.Cos(angle)*.197f,Mathf.Sin(angle)*.197f,.078f),Vector3.one*.029f,metal);
            }
            Child(root,"VFXAnchor").localPosition=new Vector3(0,0,.1f);
            Child(root,"Seat");
        }
        var shardSO=new SerializedObject(shard);
        var snap=(Transform)shardSO.FindProperty("snapPoint").objectReferenceValue;
        var approach=(Transform)shardSO.FindProperty("approachPoint").objectReferenceValue;
        if (!snap || !approach) throw new InvalidOperationException("Shard landing references missing.");
        var box=shard.GetComponentInChildren<BoxCollider>(true);
        Vector3 meshCenter=box ? shard.transform.InverseTransformPoint(box.transform.TransformPoint(box.center)) : new Vector3(-.152f,1.64f,.128f);
        Vector3 worldScale=shard.transform.lossyScale;
        var socket=socketRoots[0];
        Quaternion seatRotation=Quaternion.LookRotation(-socket.up,socket.forward);
        Vector3 center=socket.TransformPoint(new Vector3(0,0,.10f));
        Undo.SetTransformParent(snap,socket.Find("Seat"),"Align shard seat"); Undo.RecordObject(snap,"Align shard seat");
        snap.SetPositionAndRotation(center-seatRotation*Vector3.Scale(meshCenter,worldScale),seatRotation);
        snap.localScale=Vector3.one;
        Undo.SetTransformParent(approach,socket.Find("Seat"),"Align approach"); Undo.RecordObject(approach,"Align approach");
        approach.SetPositionAndRotation(snap.position+socket.forward*.38f,snap.rotation); approach.localScale=Vector3.one;
        var grab=shard.GetComponent<XRGrabInteractable>();
        Undo.RecordObject(grab,"Stable grab settings");
        grab.throwOnDetach=false; grab.useDynamicAttach=false; grab.attachEaseInTime=.18f;
        if(grab.attachTransform)
        {
            Undo.RecordObject(grab.attachTransform,"Center shard in palm");
            grab.attachTransform.localPosition=meshCenter-new Vector3(0,0,.30f);
            grab.attachTransform.localRotation=Quaternion.identity;
        }
        Set(shard,"holdDuration",2f);Set(shard,"returnDuration",.35f);Set(shard,"slipDuration",.35f);Set(shard,"flightDuration",3f);Set(shard,"insertionDuration",.55f);Set(shard,"arcHeight",.28f);
        // Authored doorway route, independent of camera position; no collision teleportation.
        var route=Child(authored,"BlueFlightRoute");
        var routePositions=new[]{new Vector3(-5.98f,1.65f,11.2f),new Vector3(-5.98f,1.65f,9.1f),new Vector3(-5.98f,1.65f,6.6f),new Vector3(-5.98f,1.65f,4.5f),new Vector3(-5.35f,1.65f,.25f)};
        var routeRefs=new List<UnityEngine.Object>();
        for(int i=0;i<routePositions.Length;i++){var t=Child(route,"Waypoint_"+i);t.position=routePositions[i];routeRefs.Add(t);}
        SetArray(shard,"flightWaypoints",routeRefs);
        var doors=UnityEngine.Object.FindObjectsByType<ARAutoDoor>(FindObjectsInactive.Exclude,FindObjectsSortMode.None).Where(d=>Mathf.Abs(d.transform.position.x+6)<1 && d.transform.position.z>4&&d.transform.position.z<11).Cast<UnityEngine.Object>().ToList();
        SetArray(shard,"transitDoors",doors);
        var idle=shard.GetComponent<BlueShardIdleEffect>();
        if(idle){Set(idle,"minimumEmission",.5f);Set(idle,"maximumEmission",1.25f);}
        Set(puzzle,"crumbsPerSecond",65); Set(puzzle,"maximumCrumbLifetime",1.0f);
        var manager=Find<XRInteractionManager>();
        foreach(var ring in puzzle.GetComponentsInChildren<RingPiece>(true))
        {
            var interactable=ring.GetComponent<XRSimpleInteractable>();
            Undo.RecordObject(interactable,"Use Trigger for rings"); interactable.interactionManager=manager;
            for(int i=interactable.selectEntered.GetPersistentEventCount()-1;i>=0;i--)
                if(interactable.selectEntered.GetPersistentTarget(i)==ring && interactable.selectEntered.GetPersistentMethodName(i)=="RotateOneStep") UnityEventTools.RemovePersistentListener(interactable.selectEntered,i);
            if(!ring.GetComponent<RingXRInput>()) Undo.AddComponent<RingXRInput>(ring.gameObject);
            Record(interactable);
        }
        var pulse=Undo.AddComponent<PortalFramePulse>(authored.gameObject);
        var rails=new List<UnityEngine.Object>();
        rails.Add(Cube(authored,"Conduit_Left",new Vector3(.814f,1.73f,.178f),new Vector3(.018f,2.54f,.012f),railsMat));
        rails.Add(Cube(authored,"Conduit_Right",new Vector3(-.814f,1.73f,.178f),new Vector3(.018f,2.54f,.012f),railsMat));
        rails.Add(Cube(authored,"Conduit_Top",new Vector3(0,2.997f,.178f),new Vector3(1.65f,.018f,.012f),railsMat));
        rails.Add(Cube(authored,"Conduit_Bottom",new Vector3(0,.46f,.178f),new Vector3(1.65f,.018f,.012f),railsMat));
        SetArray(pulse,"rails",rails);
        var burstRoot=Child(socket.Find("VFXAnchor"),"InsertionBurst");
        var burst=Undo.AddComponent<ParticleSystem>(burstRoot.gameObject);burst.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=burst.main;main.loop=false;main.playOnAwake=false;main.duration=.6f;main.startLifetime=new ParticleSystem.MinMaxCurve(.25f,.55f);main.startSpeed=new ParticleSystem.MinMaxCurve(.12f,.35f);main.startSize=new ParticleSystem.MinMaxCurve(.008f,.02f);main.maxParticles=24;main.startColor=new Color(.04f,.72f,1f);main.simulationSpace=ParticleSystemSimulationSpace.World;
        var em=burst.emission;em.rateOverTime=0;em.SetBursts(new[]{new ParticleSystem.Burst(0,18)});
        var shape=burst.shape;shape.shapeType=ParticleSystemShapeType.Sphere;shape.radius=.07f;
        burst.GetComponent<ParticleSystemRenderer>().sharedMaterial=glow;
        Set(portal,"inactivePortal",surface.gameObject);Set(portal,"activePortal",active?active.gameObject:null);Set(portal,"framePulse",pulse);Set(portal,"blueVfxAnchor",socket.Find("VFXAnchor"));Set(portal,"socketBurst",burst);Set(portal,"blueSocketRenderer",rims[0]);Set(portal,"blueSocketLight",(UnityEngine.Object)null);Set(portal,"supportedShardMask",1);
        Set(portal,"preFlashDuration",.18f);Set(portal,"crackRevealDuration",2.2f);Set(portal,"settleDuration",.65f);Set(portal,"fullReveal",1.1f);Set(portal,"revealEdgeIntensity",1.8f);Set(portal,"settledAlpha",.68f);Set(portal,"flashEmissionIntensity",2.1f);Set(portal,"settledEmissionIntensity",.38f);Set(portal,"idlePulseDuration",3.8f);Set(portal,"idleCrackAlphaBoost",.045f);Set(portal,"idleCrackBrightnessBoost",.07f);Set(portal,"idleEmissionBoost",.035f);
        var crackMat=new Material(crack.sharedMaterial){name="BlueCrack_FirstCycle"};
        var existing=AssetDatabase.LoadAssetAtPath<Material>(Folder+"/BlueCrack_FirstCycle.mat");
        if(existing){UnityEngine.Object.DestroyImmediate(crackMat);crackMat=existing;}else AssetDatabase.CreateAsset(crackMat,Folder+"/BlueCrack_FirstCycle.mat");
        crackMat.SetFloat("_UseSpatialReveal",1);crackMat.SetFloat("_RevealSpan",1.9f);AssetDatabase.SaveAssetIfDirty(crackMat);
        Undo.RecordObject(crack,"Crack presentation");crack.sharedMaterial=crackMat;
        Undo.RecordObject(crack.transform,"Crack plane");var cp=portal.transform.InverseTransformPoint(crack.transform.position);cp.z=.035f;crack.transform.position=portal.transform.TransformPoint(cp);
        Undo.RecordObject(crack.gameObject,"Hide initial crack");crack.gameObject.SetActive(false);
        AlignCrack(portal);
        foreach(var t in portal.GetComponentsInChildren<Transform>(true)) Record(t);
        Record(grab);Record(puzzle);Record(portal);Record(shard);
        EditorSceneManager.MarkSceneDirty(scene);Undo.CollapseUndoOperations(undo);
        Debug.Log($"[FirstCycleQA] Foundation authored, scene UNSAVED. Ring Trigger adapters=3, sockets=3, transit doors={doors.Count}. New assets: {Folder}");
    }

    static void AlignCrack(PortalProgressController portal)
    {
        var crack=portal.GetComponentInChildren<SpriteRenderer>(true);
        Undo.RecordObject(crack,"Orient blue crack from left socket");
        Undo.RecordObject(crack.transform,"Align blue crack");
        crack.flipX=true;
        var p=portal.transform.InverseTransformPoint(crack.transform.position);p.x=.175f;p.z=.035f;
        crack.transform.position=portal.transform.TransformPoint(p);
        Record(crack);Record(crack.transform);EditorSceneManager.MarkSceneDirty(portal.gameObject.scene);
    }

    static T Find<T>() where T:UnityEngine.Object => UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include,FindObjectsSortMode.None).FirstOrDefault();
    static void Record(UnityEngine.Object o){EditorUtility.SetDirty(o);if(PrefabUtility.IsPartOfPrefabInstance(o)) PrefabUtility.RecordPrefabInstancePropertyModifications(o);}
    static void EnsureFolder(string path){if(AssetDatabase.IsValidFolder(path))return;var parent=System.IO.Path.GetDirectoryName(path).Replace('\\','/');EnsureFolder(parent);AssetDatabase.CreateFolder(parent,System.IO.Path.GetFileName(path));}
    static Transform Child(Transform parent,string name){var g=new GameObject(name);Undo.RegisterCreatedObjectUndo(g,"Create "+name);g.transform.SetParent(parent,false);return g.transform;}
    static Material Material(string name,string shader,Color color,Color emission)
    {
        string path=Folder+"/"+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);if(m)return m;
        var s=Shader.Find(shader);if(!s)throw new InvalidOperationException("Missing shader "+shader);
        m=new Material(s){name=name};m.SetColor("_BaseColor",color);m.SetColor("_EmissionColor",emission);m.EnableKeyword("_EMISSION");AssetDatabase.CreateAsset(m,path);return m;
    }
    static Mesh MeshAsset(string name,Mesh mesh){string path=Folder+"/"+name+".asset";var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(old){UnityEngine.Object.DestroyImmediate(mesh);return old;}mesh.name=name;AssetDatabase.CreateAsset(mesh,path);return mesh;}
    static MeshRenderer MeshObject(Transform p,string name,Mesh mesh,Material mat,Vector3 pos){var t=Child(p,name);t.localPosition=pos;t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;var r=t.gameObject.AddComponent<MeshRenderer>();r.sharedMaterial=mat;r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;return r;}
    static MeshRenderer Cube(Transform p,string name,Vector3 pos,Vector3 scale,Material mat){var g=GameObject.CreatePrimitive(PrimitiveType.Cube);Undo.RegisterCreatedObjectUndo(g,"Create "+name);g.name=name;g.transform.SetParent(p,false);g.transform.localPosition=pos;g.transform.localScale=scale;UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());var r=g.GetComponent<MeshRenderer>();r.sharedMaterial=mat;r.shadowCastingMode=ShadowCastingMode.Off;return r;}
    static Mesh Annulus(float outer,float inner,float depth)
    {
        const int n=40;var v=new List<Vector3>();var tr=new List<int>();var uv=new List<Vector2>();
        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d){int k=v.Count;v.AddRange(new[]{a,b,c,d});uv.AddRange(new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up});tr.AddRange(new[]{k,k+1,k+2,k,k+2,k+3});}
        for(int i=0;i<n;i++){float a=i*2*Mathf.PI/n,b=(i+1)*2*Mathf.PI/n;Vector3 oa=new Vector3(Mathf.Cos(a)*outer,Mathf.Sin(a)*outer,0),ob=new Vector3(Mathf.Cos(b)*outer,Mathf.Sin(b)*outer,0),ia=oa*(inner/outer),ib=ob*(inner/outer),z=Vector3.forward*depth*.5f;Quad(oa+z,ob+z,ib+z,ia+z);Quad(ob-z,oa-z,ia-z,ib-z);Quad(ob+z,oa+z,oa-z,ob-z);if(inner>0)Quad(ia+z,ib+z,ib-z,ia-z);}
        var m=new Mesh();m.SetVertices(v);m.SetTriangles(tr,0);m.SetUVs(0,uv);m.RecalculateNormals();m.RecalculateBounds();return m;
    }
    internal static void Set(UnityEngine.Object target,string name,object value)
    {
        Undo.RecordObject(target,"Configure "+name);var so=new SerializedObject(target);var p=so.FindProperty(name);if(p==null)throw new InvalidOperationException("Missing field "+name);
        if(value is int i)p.intValue=i;else if(value is float f)p.floatValue=f;else if(value is bool b)p.boolValue=b;else p.objectReferenceValue=value as UnityEngine.Object;
        so.ApplyModifiedProperties();Record(target);
    }
    static void SetArray(UnityEngine.Object target,string name,List<UnityEngine.Object> values){Undo.RecordObject(target,"Configure "+name);var so=new SerializedObject(target);var p=so.FindProperty(name);p.arraySize=values.Count;for(int i=0;i<values.Count;i++)p.GetArrayElementAtIndex(i).objectReferenceValue=values[i];so.ApplyModifiedProperties();Record(target);}
}
#endif
