using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum RedPart { Frame, Gyro, Power, Cooling, Pressure, Ring, Lens, Burnt, Shell, PinTriangle, PinCircle, PinDiamond, Carrier, Cassette, Count }
public enum RedDiag { Unknown, Healthy, Repairable, Rejected }

/// <summary>Cycle-3 milestones (spec §17). Monotonic; derived from capsule + workshop + shard state.</summary>
public enum RedCycleStage
{
    Locked, FindCapsuleSector, CapsuleDiagnostic, RealityAssembly, RealityCoreTransfer, RealityContainerSealed,
    LabStabilization, ContainmentRoomUnlocked, ManualRelease, RedShardReady, RedShardFlying, RedShardDelivered
}

/// <summary>Everything the red Reality workshop must remember between entries / scene reloads (no transforms of loose items).</summary>
[Serializable]
public sealed class RedWorkshopProgress
{
    public const int Version = 1;
    public int version = Version;
    public int spawnCount, placementCount;
    // A — station frame
    public bool frameDocked, levelled, frameLocked;
    public bool[] legs = new bool[3];
    // B — discovery
    public int discoveredMask;
    // C — diagnosis (indexed by RedPart)
    public RedDiag[] diag = new RedDiag[(int)RedPart.Count];
    public int diagRuns;
    // D — repairs
    public float[] gyroRings = { 70f, -110f, 150f };
    public bool[] gyroRingLocked = new bool[3];
    public bool gyroRepaired;
    public float[] powerSegments = { 90f, 180f, 270f };
    public bool powerRepaired;
    public float coolingValve;
    public int coolingStrokes;
    public bool coolingRepaired;
    public float[] pistons = { .2f, .1f, .3f };
    public bool pressureRepaired;
    public bool[] ringPins = new bool[3];
    public bool ringRepaired;
    // E — assembly
    public bool gyroInstalled, gyroTwisted, powerInstalled, coolingInstalled, pressureInstalled, lidClosed, ringMounted;
    public bool[] preLatch = new bool[3];
    // F — core extraction
    public bool shellDocked, shellOpen;
    public bool transferModuleDeployed;
    public bool[] clamps = new bool[2];
    // G — transfer: -1 shell cradle, 0 stand I, 1 stand II, 2 container
    public int coreCheckpoint = -1;
    public bool coreInstalled;
    public int coreDrops, directTouches;
    // H — sealing
    public bool lidPressed, ringTight, leverLocked, containerSealed;
    public int finalLatches;
    public float ringTurn, leverAngle;
    // errors (for local hints)
    public int wrongSockets, latchOrderErrors, lockedTouches;

    public bool IsValid => version == Version && diag != null && diag.Length == (int)RedPart.Count && legs != null && legs.Length == 3
        && gyroRings != null && gyroRings.Length == 3 && gyroRingLocked != null && gyroRingLocked.Length == 3
        && powerSegments != null && powerSegments.Length == 3 && pistons != null && pistons.Length == 3
        && ringPins != null && ringPins.Length == 3 && preLatch != null && preLatch.Length == 3 && clamps != null && clamps.Length == 2
        && coreCheckpoint >= -1 && coreCheckpoint <= 2 && finalLatches >= 0 && finalLatches <= 3;

    public bool Repaired(RedPart p) => p == RedPart.Gyro ? gyroRepaired : p == RedPart.Power ? powerRepaired : p == RedPart.Cooling ? coolingRepaired
        : p == RedPart.Pressure ? pressureRepaired : p == RedPart.Ring ? ringRepaired : false;
    public bool ContainerAssembled => frameLocked && gyroTwisted && powerInstalled && coolingInstalled && pressureInstalled && lidClosed
        && preLatch[0] && preLatch[1] && preLatch[2] && ringMounted;
    public int RepairedCount => (gyroRepaired ? 1 : 0) + (powerRepaired ? 1 : 0) + (coolingRepaired ? 1 : 0) + (pressureRepaired ? 1 : 0) + (ringRepaired ? 1 : 0);
    public int DiagnosedCount { get { int n = 0; foreach (var d in diag) if (d != RedDiag.Unknown) n++; return n; } }

    public RedWorkshopProgress Clone() => JsonUtility.FromJson<RedWorkshopProgress>(JsonUtility.ToJson(this));
}

/// <summary>Stabilisation settings remembered while the player walks around (spec: three lab parameters).</summary>
[Serializable]
public sealed class RedLabProgress
{
    public float power = 35f, cooling = 30f, release = 10f;
    public float holdSeconds;
    public bool stabilized, releaseStarted, releaseFinished, shardDelivered, diagnosticShown, sectorEntered, doorOpened;
    public RedCycleStage stage = RedCycleStage.Locked;
    public int stageChanges;
}

/// <summary>
/// Cycle-3 memory for the current app / Play session, with the same boundaries as CapsuleSession: survives scene
/// reloads, cleared by the main menu (CapsuleSession.Reset) and by a new app / Play session. No disk save.
/// </summary>
public static class RedCycleSession
{
    public static RedWorkshopProgress Workshop { get; private set; } = new RedWorkshopProgress();
    public static RedLabProgress Lab { get; private set; } = new RedLabProgress();
    public static int ResetCount { get; private set; }
    public static event Action Reset;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Initialize()
    {
        Workshop = new RedWorkshopProgress(); Lab = new RedLabProgress(); Reset = null; ResetCount = 0;
        SceneManager.sceneLoaded -= OnSceneLoaded; SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode) { if (scene.name == SpatialRiftFlow.MenuScene) Clear(); }

    /// <summary>Follow explicit capsule-session resets too (initialisation order between static classes is undefined, so hook lazily).</summary>
    public static void Hook() { CapsuleSession.Reset -= Clear; CapsuleSession.Reset += Clear; }

    public static void Clear()
    {
        Workshop = new RedWorkshopProgress(); Lab = new RedLabProgress(); ResetCount++;
        Reset?.Invoke();
    }

    /// <summary>Validates and replaces the workshop record atomically (used by tests / future save integration).</summary>
    public static bool TryRestore(RedWorkshopProgress p)
    {
        if (p == null || !p.IsValid) return false;
        Workshop = p.Clone(); return true;
    }

#if UNITY_EDITOR
    public static void EditorReplace(RedWorkshopProgress w, RedLabProgress l) { Workshop = w ?? new RedWorkshopProgress(); Lab = l ?? new RedLabProgress(); }
#endif
}
