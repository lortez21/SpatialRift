using System;

public enum CapsuleState { Damaged, ReconstructedUnstable, StableLocked, Released }

[Flags]
public enum CapsuleSubsystem { None = 0, Power = 1, Cooling = 2, Pressure = 4, All = 7 }

/// <summary>A value snapshot of the capsule only; never contains portal or XR progress.</summary>
[Serializable]
public struct CapsuleCheckpoint
{
    public const int CurrentVersion = 1;
    public int version;
    public CapsuleState state;
    public CapsuleSubsystem stabilizedSystems;

    public CapsuleCheckpoint(CapsuleState state, CapsuleSubsystem systems)
    {
        version = CurrentVersion;
        this.state = state;
        stabilizedSystems = systems;
    }

    public bool IsValid
    {
        get
        {
            if (version != CurrentVersion || (int)state < 0 || (int)state > (int)CapsuleState.Released
                || (stabilizedSystems & ~CapsuleSubsystem.All) != 0) return false;
            switch (state)
            {
                case CapsuleState.Damaged: return stabilizedSystems == CapsuleSubsystem.None;
                case CapsuleState.ReconstructedUnstable: return stabilizedSystems != CapsuleSubsystem.All;
                default: return stabilizedSystems == CapsuleSubsystem.All;
            }
        }
    }
}

/// <summary>
/// Four-state capsule contract. Future assembly/stabilization/release systems call these guarded
/// commands; this class does not implement Reality Mode, a panel, a button, or a physical shard.
/// </summary>
public sealed class CapsuleStateMachine
{
    public CapsuleState State { get; private set; } = CapsuleState.Damaged;
    public CapsuleSubsystem StabilizedSystems { get; private set; }

    public bool TryReconstruct(bool sectorAvailable)
    {
        if (!sectorAvailable || State != CapsuleState.Damaged) return false;
        State = CapsuleState.ReconstructedUnstable;
        return true;
    }

    public bool TrySetSubsystemStable(CapsuleSubsystem system, bool stable, bool sectorAvailable)
    {
        if (!sectorAvailable || State != CapsuleState.ReconstructedUnstable
            || (system != CapsuleSubsystem.Power && system != CapsuleSubsystem.Cooling
                && system != CapsuleSubsystem.Pressure)) return false;
        var next = stable ? StabilizedSystems | system : StabilizedSystems & ~system;
        if (next == StabilizedSystems) return false;
        StabilizedSystems = next;
        if (next == CapsuleSubsystem.All) State = CapsuleState.StableLocked;
        return true;
    }

    public bool TryRelease(bool sectorAvailable)
    {
        if (!sectorAvailable || State != CapsuleState.StableLocked) return false;
        State = CapsuleState.Released;
        return true;
    }

    public CapsuleCheckpoint Capture() => new CapsuleCheckpoint(State, StabilizedSystems);

    /// <summary>Loading a checkpoint does not run transitions or emit a release event.</summary>
    public bool TryRestore(CapsuleCheckpoint checkpoint)
    {
        if (!checkpoint.IsValid) return false;
        State = checkpoint.state;
        StabilizedSystems = checkpoint.stabilizedSystems;
        return true;
    }
}
