using System;
using UnityEngine;

public enum HintStage
{
    FindTomograph, BlueShift, BlueAnchors, BlueCore, BlueReturn, BlueRings, BlueProcessing, BlueShard,
    FindGenerator, PurpleRoute, PurpleReturn, PurpleReflectors, PurpleProcessing, PurpleShard,
    FindCapsule, RedShift, RedFrame, RedComponents, RedAssembly, RedCore, RedSeal, RedReturn,
    RedStabilization, RedRelease, RedOpening, RedShard, ShardTransit, PortalActivate, PortalOpening, PortalEnter, Completed
}

[Serializable]
public sealed class HintEntry
{
    public HintStage stage;
    [Range(0, 2)] public int theme;
    public string title;
    [TextArea(2, 4)] public string objective;
    [TextArea(3, 6)] public string detailed;
    public bool HasDetail => !string.IsNullOrWhiteSpace(detailed);
    // Stable language-independent identity; renaming displayed copy cannot charge the same hint twice.
    public string Id => "hint.v1." + stage;
}

[CreateAssetMenu(menuName = "Spatial Rift/Hint catalog")]
public sealed class HintCatalog : ScriptableObject
{
    public HintEntry[] entries;
    public Sprite[] themeIcons = new Sprite[3];
    public Sprite questionMark;
    public Color[] accents = { new Color(.16f, .77f, .92f), new Color(.73f, .45f, .97f), new Color(1f, .28f, .34f) };
    public HintEntry Find(HintStage stage) => Array.Find(entries ?? Array.Empty<HintEntry>(), e => e != null && e.stage == stage);
    public Color Accent(int theme) => accents != null && theme >= 0 && theme < accents.Length ? accents[theme] : Color.white;
    public Sprite Icon(int theme) => themeIcons != null && theme >= 0 && theme < themeIcons.Length ? themeIcons[theme] : null;
}

/// <summary>A confirmation belongs to one stage AND one run. No gameplay progress is written here.</summary>
public sealed class HintConfirmation
{
    public string PendingId { get; private set; }
    RunTimingLedger pendingClock;
    int pendingRun;
    public bool Pending => PendingId != null;

    public bool Ask(string id, bool eligible, RunTimingLedger clock)
    {
        Cancel();
        if (!eligible || string.IsNullOrWhiteSpace(id) || clock == null || !clock.Running || clock.HasDetailedHint(id)) return false;
        PendingId = id; pendingClock = clock; pendingRun = clock.RunSerial; return true;
    }
    public void Cancel() { PendingId = null; pendingClock = null; pendingRun = -1; }
    public bool IsValid(string currentId, bool eligible, RunTimingLedger clock) => Pending && eligible
        && currentId == PendingId && ReferenceEquals(clock, pendingClock) && clock.Running && clock.RunSerial == pendingRun;
    public bool Confirm(string currentId, bool eligible, RunTimingLedger clock)
    {
        bool valid = IsValid(currentId, eligible, clock); Cancel();
        return valid && (clock.HasDetailedHint(currentId) || clock.RecordDetailedHint(currentId));
    }
}

/// <summary>Value snapshot makes every route testable without moving the player or solving a puzzle.</summary>
public struct HintProgressSnapshot
{
    public int shards;
    public bool completed, blueSolved, blueShardReady, blueTransit, purpleNearby, purpleRouteDone, purpleTransit, redTransit;
    public RealityShiftController.CalibrationStage blueStage;
    public GeneratorPuzzleController.Stage purpleStage;
    public RedCycleStage redStage;
    public PortalFinaleController.State finale;
    public bool redFrameLocked, redComponentsReady, redContainerAssembled, redCoreInstalled, redSealed;
}

public static class HintStageResolver
{
    public static HintStage Resolve(HintProgressSnapshot s)
    {
        if (s.completed) return HintStage.Completed;
        if (s.shards >= 3)
            return s.finale == PortalFinaleController.State.Open ? HintStage.PortalEnter
                : s.finale == PortalFinaleController.State.Converging || s.finale == PortalFinaleController.State.Opening
                    ? HintStage.PortalOpening : HintStage.PortalActivate;
        if (s.shards >= 2)
        {
            if (s.redTransit || s.redStage == RedCycleStage.RedShardFlying || s.redStage == RedCycleStage.RedShardDelivered) return HintStage.ShardTransit;
            switch (s.redStage)
            {
                case RedCycleStage.RedShardReady: return HintStage.RedShard;
                case RedCycleStage.ManualRelease: return HintStage.RedOpening;
                case RedCycleStage.ContainmentRoomUnlocked: return HintStage.RedRelease;
                case RedCycleStage.LabStabilization: return HintStage.RedStabilization;
                case RedCycleStage.RealityContainerSealed: return HintStage.RedReturn;
                case RedCycleStage.RealityCoreTransfer: return s.redCoreInstalled ? HintStage.RedSeal : HintStage.RedCore;
                case RedCycleStage.RealityAssembly:
                    if (s.redSealed) return HintStage.RedReturn;
                    if (s.redCoreInstalled) return HintStage.RedSeal;
                    if (s.redContainerAssembled) return HintStage.RedCore;
                    if (!s.redFrameLocked) return HintStage.RedFrame;
                    return s.redComponentsReady ? HintStage.RedAssembly : HintStage.RedComponents;
                case RedCycleStage.CapsuleDiagnostic: return HintStage.RedShift;
                default: return HintStage.FindCapsule;
            }
        }
        if (s.shards == 1)
        {
            if (s.purpleTransit || s.purpleStage == GeneratorPuzzleController.Stage.Delivering || s.purpleStage == GeneratorPuzzleController.Stage.Delivered) return HintStage.ShardTransit;
            switch (s.purpleStage)
            {
                case GeneratorPuzzleController.Stage.ShardReady: return HintStage.PurpleShard;
                case GeneratorPuzzleController.Stage.Materializing:
                case GeneratorPuzzleController.Stage.Charging: return HintStage.PurpleProcessing;
                case GeneratorPuzzleController.Stage.Tuning: return HintStage.PurpleReflectors;
                default: return s.purpleRouteDone ? HintStage.PurpleReturn : s.purpleNearby ? HintStage.PurpleRoute : HintStage.FindGenerator;
            }
        }
        if (s.blueTransit) return HintStage.ShardTransit;
        if (s.blueShardReady) return HintStage.BlueShard;
        if (s.blueSolved) return HintStage.BlueProcessing;
        switch (s.blueStage)
        {
            case RealityShiftController.CalibrationStage.NotRequested: return HintStage.FindTomograph;
            case RealityShiftController.CalibrationStage.ShiftRequired: return HintStage.BlueShift;
            case RealityShiftController.CalibrationStage.Anchors: return HintStage.BlueAnchors;
            case RealityShiftController.CalibrationStage.BarrierOpen:
            case RealityShiftController.CalibrationStage.Stabilizing: return HintStage.BlueCore;
            case RealityShiftController.CalibrationStage.Calibrated: return HintStage.BlueReturn;
            default: return HintStage.BlueRings;
        }
    }
}
