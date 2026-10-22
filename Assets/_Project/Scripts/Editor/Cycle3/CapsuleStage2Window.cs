#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>Disposable Play Mode test controls. No in-game panel or Reality Mode wiring.</summary>
public sealed class CapsuleStage2Window : EditorWindow
{
    [MenuItem("Tools/Spatial Rift/Cycle 3/Capsule Stage 2")]
    static void Open() => GetWindow<CapsuleStage2Window>("Capsule Stage 2");

    void OnInspectorUpdate() => Repaint();

    void OnGUI()
    {
        EditorGUILayout.HelpBox("Stage 2 test controls. Use Play Mode. Simulated 2/3 affects only the capsule; "
            + "it never changes the real portal or starts Reality Mode. Stop → Play clears capsule checkpoints.", MessageType.Info);
        var controller = Object.FindFirstObjectByType<CapsuleStateController>();
        if (!controller)
        {
            EditorGUILayout.LabelField("No capsule controller in the active scene.");
            return;
        }
        EditorGUILayout.ObjectField("Controller", controller, typeof(CapsuleStateController), true);
        EditorGUILayout.LabelField("Portal", controller.progress ? controller.progress.Restored + "/3" : "not assigned");
        EditorGUILayout.LabelField("Stored checkpoint", controller.CheckpointState.ToString());
        EditorGUILayout.LabelField("Effective state", controller.CurrentState.ToString());
        EditorGUILayout.LabelField("Confirmed systems", controller.StabilizedSystems.ToString());
        EditorGUILayout.LabelField("Release permission", controller.CanRelease.ToString());
        using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
        {
            bool simulated = controller.EditorSimulationActive;
            bool requested = EditorGUILayout.Toggle("Simulate capsule access 2/3", simulated);
            if (requested != simulated) controller.EditorSetSectorAvailable(requested ? (bool?)true : null);
            if (simulated) EditorGUILayout.HelpBox("TEST INPUT ACTIVE — real portal progress is unchanged.", MessageType.Warning);
            using (new EditorGUI.DisabledScope(!controller.SectorAvailable || controller.CheckpointState != CapsuleState.Damaged))
                if (GUILayout.Button("1. Confirm reconstructed capsule")) controller.TryReconstruct();
            using (new EditorGUI.DisabledScope(!controller.SectorAvailable || controller.CheckpointState != CapsuleState.ReconstructedUnstable))
            {
                foreach (var system in new[] { CapsuleSubsystem.Power, CapsuleSubsystem.Cooling, CapsuleSubsystem.Pressure })
                {
                    bool current = (controller.StabilizedSystems & system) != 0;
                    bool next = EditorGUILayout.Toggle(system.ToString(), current);
                    if (next != current) controller.TrySetSubsystemStable(system, next);
                }
            }
            using (new EditorGUI.DisabledScope(!controller.CanRelease))
                if (GUILayout.Button("2. Manual test release (instant pose)")) controller.TryRelease();
            if (GUILayout.Button("Reset capsule test checkpoint to Damaged"))
                controller.TryRestoreCheckpoint(new CapsuleCheckpoint(CapsuleState.Damaged, CapsuleSubsystem.None));
        }
    }
}
#endif
