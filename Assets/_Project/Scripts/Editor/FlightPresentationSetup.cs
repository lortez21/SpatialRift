#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class FlightPresentationSetup
{
    [MenuItem("Tools/Spatial Rift/Apply flight presentation (UNSAVED)")]
    public static void Apply()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Stop Play Mode first.");
        var scene=EditorSceneManager.GetActiveScene();if(scene.name!="ARGame_Main_MR")throw new InvalidOperationException("Wrong scene.");
        var shard=UnityEngine.Object.FindObjectsByType<BlueShardGrabSequence>(FindObjectsInactive.Include,FindObjectsSortMode.None).Single();
        var portal=UnityEngine.Object.FindFirstObjectByType<PortalProgressController>();
        if(!portal)throw new InvalidOperationException("Portal reference missing.");
        Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("Readable VR shard flight");
        var vfx=shard.GetComponent<BlueShardFlightVFX>();if(!vfx)vfx=Undo.AddComponent<BlueShardFlightVFX>(shard.gameObject);
        const string path="Assets/_Project/FirstCycle/ShardFlightEnergy.mat";
        var material=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!material)
        {
            var shader=Shader.Find("SpatialRift/ShardFlightEnergy");if(!shader)throw new InvalidOperationException("Flight shader not compiled.");
            material=new Material(shader){name="ShardFlightEnergy"};AssetDatabase.CreateAsset(material,path);
        }
        Undo.RecordObject(vfx,"Flight presentation material");vfx.energyMaterial=material;
        var so=new SerializedObject(shard);
        so.FindProperty("flightVFX").objectReferenceValue=vfx;so.FindProperty("portal").objectReferenceValue=portal;
        void Set(string name,float value)=>so.FindProperty(name).floatValue=value;
        Set("preparationDuration",.5f);Set("slipDuration",.5f);Set("slipLift",.10f);Set("slipTowardSocket",.12f);
        Set("signalDuration",.4f);Set("flightDuration",3.6f);Set("approachDuration",.6f);Set("insertionDuration",.3f);
        so.ApplyModifiedProperties();
        PrefabUtility.RecordPrefabInstancePropertyModifications(shard);PrefabUtility.RecordPrefabInstancePropertyModifications(vfx);
        EditorSceneManager.MarkSceneDirty(scene);Undo.CollapseUndoOperations(group);
        Debug.Log("[FlightPresentation] UNSAVED: preparation 0.5 + slip 0.5 + cue 0.4 + main flight 3.6 + approach 0.6 + seating 0.3 = 5.9 game seconds after the 2 second hold. UI scale 1.35. Doorway waypoints and snap transform retained.");
    }
}
#endif
