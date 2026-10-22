using System;
using UnityEngine;

/// <summary>
/// Lives outside LabRoot. Observes live 2/3 progress but never changes the portal, earlier cycles,
/// RealityShift, doors, XR input, or the shard. Stage 2 exposes guarded commands for later stages.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(20)]
public sealed class CapsuleStateController : MonoBehaviour
{
    public GameProgress progress;
    public CapsuleStateView view;
    public string checkpointKey = "cycle3-main";

    CapsuleStateMachine machine = new CapsuleStateMachine();
    GameProgress subscribedProgress;
    bool lastAvailable;

    public CapsuleState CheckpointState => machine.State;
    public CapsuleState CurrentState => SectorAvailable ? machine.State : CapsuleState.Damaged;
    public CapsuleSubsystem StabilizedSystems => machine.StabilizedSystems;
    public int StateChangeCount { get; private set; }
    public int ReleaseCount { get; private set; }
    public bool SectorAvailable
    {
        get
        {
            if (!isActiveAndEnabled) return false;
#if UNITY_EDITOR
            if (editorSectorOverride.HasValue) return editorSectorOverride.Value;
#endif
            return progress && progress.isActiveAndEnabled && progress.Restored >= 2;
        }
    }
    public bool CanRelease => SectorAvailable && machine.State == CapsuleState.StableLocked;
    public bool ContainmentUnlocked => SectorAvailable && machine.State >= CapsuleState.StableLocked;
    // Permission for a future shard presenter; no interactable is created/enabled at stage 2.
    public bool ShardAvailable => SectorAvailable && machine.State == CapsuleState.Released;
    public event Action<CapsuleState> StateChanged;
    public event Action ProgressChanged;

    void OnEnable()
    {
        machine = new CapsuleStateMachine();
        if (CapsuleSession.TryRead(checkpointKey, out var saved)) machine.TryRestore(saved);
        subscribedProgress = progress;
        if (subscribedProgress) subscribedProgress.StageChanged += OnGameProgress;
        CapsuleSession.Reset += OnSessionReset;
        RefreshPresentation();
    }

    void OnDisable()
    {
        if (subscribedProgress) subscribedProgress.StageChanged -= OnGameProgress;
        subscribedProgress = null;
        CapsuleSession.Reset -= OnSessionReset;
        // Never write on destruction/disable: an old scene must not overwrite a newer checkpoint.
        RefreshPresentation();
    }

    void OnGameProgress(GameProgress.Stage _) => RefreshPresentation();

    // Handles progress component enable/disable and reference loss without relying on a stage event.
    void Update()
    {
        if (lastAvailable != SectorAvailable) RefreshPresentation();
    }

    void OnSessionReset()
    {
#if UNITY_EDITOR
        editorSectorOverride = null;
#endif
        machine = new CapsuleStateMachine();
        StateChangeCount = 0;
        ReleaseCount = 0;
        RefreshPresentation();
        ProgressChanged?.Invoke();
    }

    public bool TryReconstruct()
    {
        if (string.IsNullOrWhiteSpace(checkpointKey)) return false;
        var before = machine.State;
        return Commit(machine.TryReconstruct(SectorAvailable), before);
    }

    /// <summary>Later stabilization logic reports confirmed subsystem results, not raw slider values.</summary>
    public bool TrySetSubsystemStable(CapsuleSubsystem system, bool stable)
    {
        if (string.IsNullOrWhiteSpace(checkpointKey)) return false;
        var before = machine.State;
        return Commit(machine.TrySetSubsystemStable(system, stable, SectorAvailable), before);
    }

    public bool TryRelease()
    {
        if (string.IsNullOrWhiteSpace(checkpointKey)) return false;
        var before = machine.State;
        return Commit(machine.TryRelease(SectorAvailable), before);
    }

    bool Commit(bool changed, CapsuleState before)
    {
        if (!changed) return false;
        CapsuleSession.TryWrite(checkpointKey, machine.Capture());
        bool stateChanged = before != machine.State;
        if (stateChanged)
        {
            StateChangeCount++;
            if (machine.State == CapsuleState.Released) ReleaseCount++;
        }
        RefreshPresentation();
        if (stateChanged) StateChanged?.Invoke(machine.State);
        ProgressChanged?.Invoke();
        return true;
    }

    public CapsuleCheckpoint CaptureCheckpoint() => machine.Capture();

    /// <summary>Explicit load API. Validates atomically; never replays a release or bypasses live 2/3.</summary>
    public bool TryRestoreCheckpoint(CapsuleCheckpoint checkpoint)
    {
        if (!isActiveAndEnabled || string.IsNullOrWhiteSpace(checkpointKey) || !checkpoint.IsValid) return false;
        if (!machine.TryRestore(checkpoint)) return false;
        CapsuleSession.TryWrite(checkpointKey, checkpoint);
        RefreshPresentation();
        ProgressChanged?.Invoke();
        return true;
    }

    public void RefreshPresentation()
    {
        lastAvailable = SectorAvailable;
        if (view) view.Apply(machine.State, lastAvailable, machine.StabilizedSystems);
    }

#if UNITY_EDITOR
    [NonSerialized] bool? editorSectorOverride;
    public bool EditorSimulationActive => editorSectorOverride.HasValue;
    public bool? EditorSectorAvailabilityOverride => editorSectorOverride;
    /// <summary>Editor-only test input. Never compiled into Android; never changes portal progress.</summary>
    public void EditorSetSectorAvailable(bool? available)
    {
        editorSectorOverride = available;
        RefreshPresentation();
    }
#endif
}
