#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.OpenXR;
using Unity.XR.CoreUtils;
using Meta.XR.MRUtilityKit;
using TMPro;

/// <summary>Explicit Undo-backed authoring. Does not save the scene or alter the flight.</summary>
public static class RealitySceneSetup
{
    const string Folder="Assets/_Project/RealityMode";
    public static void Apply()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Stop Play Mode first.");
        var scene=EditorSceneManager.GetActiveScene();
        if(scene.name!="ARGame_Main_MR")throw new InvalidOperationException("Unexpected scene.");
        var existing=UnityEngine.Object.FindFirstObjectByType<RealityShiftController>();
        if(existing) { Presentation(existing);InspectPlatform();Debug.Log("[RealitySetup] Existing system reused; presentation references refreshed. Scene NOT saved.");return; }
        var origin=Single<XROrigin>();var puzzle=Single<RingPuzzleController>();
        var portal=Single<PortalProgressController>();var shard=Single<BlueShardGrabSequence>();
        var lab=scene.GetRootGameObjects().SelectMany(x=>x.GetComponentsInChildren<Transform>(true)).Single(t=>t.name=="LabRoot");
        if(!portal.transform.Find("FirstCycle_Authored"))throw new InvalidOperationException("Saved Stage 1 is missing.");
        if(!AssetDatabase.IsValidFolder(Folder))AssetDatabase.CreateFolder("Assets/_Project","RealityMode");
        var energy=AssetDatabase.LoadAssetAtPath<Material>(Folder+"/PhaseEnergy.mat");
        if(!energy){energy=new Material(Shader.Find("SpatialRift/PortalEnergy"));energy.SetColor("_BaseColor",Color.black);energy.SetColor("_EmissionColor",new Color(.03f,.5f,.75f));AssetDatabase.CreateAsset(energy,Folder+"/PhaseEnergy.mat");}
        var particles=AssetDatabase.LoadAssetAtPath<Material>(Folder+"/PhaseParticles.mat");
        if(!particles){particles=new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));particles.SetColor("_BaseColor",new Color(.15f,.65f,.8f));AssetDatabase.CreateAsset(particles,Folder+"/PhaseParticles.mat");}
        var root=new GameObject("RealityMode_System");Undo.RegisterCreatedObjectUndo(root,"Author Reality Mode");
        var phase=Undo.AddComponent<LabPhaseDissolve>(root);phase.labRoot=lab;phase.dissolveShader=Shader.Find("SpatialRift/LabPhaseDissolve");phase.particleMaterial=particles;
        if(!phase.dissolveShader)throw new InvalidOperationException("Dissolve shader was not imported.");
        var network=Undo.AddComponent<PhaseCalibrationNetwork>(root);network.energyMaterial=energy;network.particleMaterial=particles;
        var shift=Undo.AddComponent<RealityShiftController>(root);shift.origin=origin;shift.puzzle=puzzle;shift.portal=portal;shift.shard=shard;shift.dissolve=phase;shift.network=network;
        var ovr=UnityEngine.Object.FindObjectsByType<OVRCameraRig>(FindObjectsInactive.Include,FindObjectsSortMode.None);
        if(ovr.Length>1)throw new InvalidOperationException("Existing duplicate OVR rigs; not safe to continue.");
        if(ovr.Length==0)
        {
            var adapter=Undo.AddComponent<XriMRUKCameraRig>(origin.gameObject);
            adapter.leftController=origin.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Left Controller");
            adapter.rightController=origin.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Right Controller");
            PrefabUtility.RecordPrefabInstancePropertyModifications(adapter);
        }
        var mruks=UnityEngine.Object.FindObjectsByType<MRUK>(FindObjectsInactive.Include,FindObjectsSortMode.None);
        if(mruks.Length>1)throw new InvalidOperationException("Existing duplicate MRUK components.");
        MRUK mruk;
        if(mruks.Length==0)
        {
            var go=new GameObject("MRUK_DeviceRoom");go.transform.SetParent(root.transform,false);go.SetActive(false);
            mruk=Undo.AddComponent<MRUK>(go);mruk.SceneSettings=new MRUK.MRUKSettings{LoadSceneOnStartup=false,DataSource=MRUK.SceneDataSource.Device};
        }
        else{mruk=mruks[0];Undo.RecordObject(mruk,"Configure MRUK for XRI");}
        mruk.EnableWorldLock=false;shift.roomUtility=mruk;
        var ar=origin.Camera.GetComponent<ARCameraManager>();
        if(!ar)ar=Undo.AddComponent<ARCameraManager>(origin.Camera.gameObject);
        Undo.RecordObject(ar,"Passthrough starts off in laboratory");ar.enabled=false;shift.arCamera=ar;
        PrefabUtility.RecordPrefabInstancePropertyModifications(ar);
        Undo.RecordObject(origin,"Explicit floor tracking without double height");origin.RequestedTrackingOriginMode=XROrigin.TrackingOriginMode.Floor;origin.CameraYOffset=1.65f;
        PrefabUtility.RecordPrefabInstancePropertyModifications(origin);
        var puzzleSO=new SerializedObject(puzzle);puzzleSO.FindProperty("requiresCalibration").boolValue=true;puzzleSO.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(scene);Selection.activeGameObject=root;
        Presentation(shift);
        Debug.Log("[RealitySetup] Stage 2 authored in UNSAVED scene. Existing Origin/camera reused; no route, door, binding or portal edits.");
        InspectPlatform();
    }
    static void Presentation(RealityShiftController shift)
    {
        var font=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Folder+"/PhaseGuidanceFont.asset");
        if(!font)
        {
            var source=AssetDatabase.LoadAssetAtPath<Font>("Assets/TextMesh Pro/Fonts/LiberationSans.ttf");
            font=TMP_FontAsset.CreateFontAsset(source,64,8,UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,1024,1024,AtlasPopulationMode.Dynamic);
            font.name="PhaseGuidanceFont";AssetDatabase.CreateAsset(font,Folder+"/PhaseGuidanceFont.asset");
            font.TryAddCharacters("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя.,!?:; /—…()+-",out string missing);
            if(!string.IsNullOrEmpty(missing))Debug.LogWarning("[RealitySetup] Font missing: "+missing);
            foreach(var texture in font.atlasTextures)if(texture&&!AssetDatabase.Contains(texture))AssetDatabase.AddObjectToAsset(texture,font);
            if(font.material&&!AssetDatabase.Contains(font.material))AssetDatabase.AddObjectToAsset(font.material,font);
            EditorUtility.SetDirty(font);AssetDatabase.SaveAssetIfDirty(font);
        }
        var membrane=AssetDatabase.LoadAssetAtPath<Material>(Folder+"/PhaseBarrier.mat");
        if(!membrane){membrane=new Material(Shader.Find("SpatialRift/PhaseBarrier"));AssetDatabase.CreateAsset(membrane,Folder+"/PhaseBarrier.mat");}
        Undo.RecordObject(shift,"Assign phase guidance font");Undo.RecordObject(shift.network,"Assign calibration presentation");
        shift.guidanceFont=font;shift.network.guidanceFont=font;shift.network.barrierMaterial=membrane;
        EditorSceneManager.MarkSceneDirty(shift.gameObject.scene);
    }
    static T Single<T>() where T:UnityEngine.Object=>UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include,FindObjectsSortMode.None).Single();
    public static void InspectPlatform()
    {
        var settings=OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        foreach(var feature in settings.GetFeatures<UnityEngine.XR.OpenXR.Features.OpenXRFeature>())
            if(feature&& (feature.name.Contains("Camera")||feature.name.Contains("Meta")||feature.name.Contains("Anchor")))Debug.Log($"[RealitySetup] Android {feature.GetType().FullName}: enabled={feature.enabled}");
        var config=OVRProjectConfig.CachedProjectConfig;
        Debug.Log($"[RealitySetup] Meta Scene Support={config.sceneSupport}; passthrough={config.insightPassthroughSupport}; config={AssetDatabase.GetAssetPath(config)}");
    }
}
#endif
