using Meta.XR.MRUtilityKit;
using UnityEngine;

/// <summary>
/// Cycle 3 director (red sector). The red Reality task for the shared RealityShiftController, and the glue between
/// the Stage-2 capsule state machine (the only progress authority for the capsule), the red workshop (Reality), the
/// operator monitor (stabilisation), the containment access, the lab capsule presenter (manual release) and the
/// physical red shard (PhaseShardSequence → portal 3/3). Lives outside LabRoot. Never grants portal progress itself.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(40)]
public sealed class RedCycleDirector : MonoBehaviour, IRealityPhase
{
    [Header("Systems")]
    public GameProgress progress;
    public CapsuleStateController capsule;
    public RealityShiftController reality;
    public PortalProgressController portal;
    public RedWorkshop workshop;
    public CapsuleMonitor monitor;
    public CapsuleLabPresenter presenter;
    public ContainmentAccess access;
    public PhaseShardSequence redShard;
    public RedAudio sfx;
    [Header("Reality task")]
    [ColorUsage(false, true)] public Color phaseColor = new Color(1.4f, .22f, .1f);
    public Material phaseParticleMaterial;
    [Tooltip("Operator / control room interior (Room_Tomograph_Control).")]
    public Bounds controlRoomBounds = new Bounds(new Vector3(-3.83f, 1.5f, 7.78f), new Vector3(8.67f, 3.4f, 5.35f));
    [Tooltip("Containment room interior.")]
    public Bounds containmentBounds = new Bounds(new Vector3(2.27f, 1.5f, 6.6f), new Vector3(5.38f, 3.4f, 10.8f));

    public RedCycleStage Stage => Lab.stage;
    public int StageChanges => Lab.stageChanges;
    public string PhaseName => "Red capsule container";
    public Color PhaseColor => phaseColor;
    public Material PhaseParticleMaterial => phaseParticleMaterial;
    public int RealityEntries { get; private set; }
    public int ReconstructCount { get; private set; }
    public bool ShardOffered { get; private set; }

    RedLabProgress Lab => RedCycleSession.Lab;
    bool started;

    void OnEnable()
    {
        RealityShiftController.RegisterPhase(this);
        RedCycleSession.Hook();
        if (presenter) { presenter.ReleaseFinished += OnReleaseFinished; presenter.Lifting += OnLift; }
        if (capsule) capsule.StateChanged += OnCapsuleState;
    }

    void OnDisable()
    {
        RealityShiftController.UnregisterPhase(this);
        if (presenter) { presenter.ReleaseFinished -= OnReleaseFinished; presenter.Lifting -= OnLift; }
        if (capsule) capsule.StateChanged -= OnCapsuleState;
    }

    void Start()
    {
        started = true;
        if (presenter && presenter.view && presenter.view.shardMarker) markerRest = presenter.view.shardMarker.transform.localPosition;
        // Session restore (scene reload within the same app run): present the restored checkpoint without replaying events.
        if (presenter) presenter.SnapToState();
        if (capsule && capsule.CheckpointState >= CapsuleState.StableLocked && monitor) monitor.MarkCommitted();
        if (redShard) PrepareShard(capsule && capsule.ShardAvailable);
        Refresh();
    }

    void OnCapsuleState(CapsuleState s) => Refresh();

    void Update()
    {
        if (!started) return;
        var eye = Camera.main ? Camera.main.transform.position : Vector3.zero;
        bool labVisible = !reality || reality.Layer == RealityShiftController.RealityLayer.Laboratory;
        if (labVisible && capsule && capsule.SectorAvailable && (controlRoomBounds.Contains(eye) || containmentBounds.Contains(eye)))
        {
            if (!Lab.sectorEntered) { Lab.sectorEntered = true; Debug.Log("[RedCycle] capsule sector entered"); }
            if (!Lab.diagnosticShown && monitor && monitor.Current != CapsuleMonitor.Screen.Diagnostic && capsule.CheckpointState == CapsuleState.Damaged) monitor.StartDiagnostic();
        }
        if (portal && portal.RedRegistered && !Lab.shardDelivered) { Lab.shardDelivered = true; Debug.Log("[RedCycle] red shard registered by the portal → " + portal.Count + "/3"); }
        if (labVisible) Refresh(); else UpdateStage();
    }

    /// <summary>Monitor screen + derived cycle stage from the authoritative states (no parallel progress system).</summary>
    void UpdateStage()
    {
        var next = ComputeStage();
        if (next != Lab.stage) { Lab.stage = next; Lab.stageChanges++; Debug.Log("[RedCycle] stage → " + next); }
    }

    void Refresh()
    {
        UpdateStage();
        if (!monitor) return;
        var s = monitor.Current;
        if (!capsule || !capsule.SectorAvailable) s = CapsuleMonitor.Screen.Off;
        else switch (capsule.CheckpointState)
            {
                case CapsuleState.Damaged:
                    if (monitor.Current == CapsuleMonitor.Screen.Diagnostic) break;
                    s = Lab.diagnosticShown ? CapsuleMonitor.Screen.AwaitPhase : CapsuleMonitor.Screen.Idle; break;
                case CapsuleState.ReconstructedUnstable: s = CapsuleMonitor.Screen.Stabilize; break;
                case CapsuleState.StableLocked: if (!monitor.Committed) monitor.MarkCommitted(); s = CapsuleMonitor.Screen.Complete; break;
                case CapsuleState.Released: s = Lab.shardDelivered ? CapsuleMonitor.Screen.Delivered : CapsuleMonitor.Screen.Released; break;
            }
        if (s != monitor.Current) monitor.SetScreen(s);
    }

    RedCycleStage ComputeStage()
    {
        if (!capsule || !capsule.SectorAvailable) return RedCycleStage.Locked;
        var p = RedCycleSession.Workshop;
        switch (capsule.CheckpointState)
        {
            case CapsuleState.Damaged:
                if (p.containerSealed) return RedCycleStage.RealityContainerSealed;
                if (p.shellOpen || p.coreCheckpoint >= 0) return RedCycleStage.RealityCoreTransfer;
                if (p.spawnCount > 0) return RedCycleStage.RealityAssembly;
                return Lab.diagnosticShown ? RedCycleStage.CapsuleDiagnostic : RedCycleStage.FindCapsuleSector;
            case CapsuleState.ReconstructedUnstable: return RedCycleStage.LabStabilization;
            case CapsuleState.StableLocked: return presenter && presenter.ReleaseRunning ? RedCycleStage.ManualRelease : RedCycleStage.ContainmentRoomUnlocked;
            default:
                if (Lab.shardDelivered || (redShard && redShard.IsInserted)) return RedCycleStage.RedShardDelivered;
                if (redShard && redShard.CriticalActive && redShard.State != PhaseShardSequence.ShardState.Held && redShard.State != PhaseShardSequence.ShardState.Returning) return RedCycleStage.RedShardFlying;
                return RedCycleStage.RedShardReady;
        }
    }

    // ---------------- shard ----------------
    /// <summary>The physical shard is inactive until the release has finished; until then the bound shard marker (a
    /// non-interactive crystal visual, Stage 2 contract) shows it inside the capsule.</summary>
    void PrepareShard(bool available)
    {
        if (!redShard) return;
        var marker = presenter && presenter.view ? presenter.view.shardMarker : null;
        float h = presenter ? presenter.liftHeight : .07f;
        if (available)
        {
            if (redShard.transform.parent == (presenter ? presenter.shardAnchor : null)) redShard.transform.localPosition = Vector3.up * h;
            if (!redShard.gameObject.activeSelf) redShard.gameObject.SetActive(true);
            redShard.SetAvailable(true);
        }
        else if (!redShard.IsInserted && !redShard.CriticalActive && redShard.gameObject.activeSelf) redShard.gameObject.SetActive(false);
        ShardOffered = available;
        if (marker) marker.enabled = !available && !redShard.IsInserted;
    }

    void OnLift(float height, float seconds)
    {
        var marker = presenter && presenter.view ? presenter.view.shardMarker : null;
        if (marker && isActiveAndEnabled) StartCoroutine(Lift(marker.transform, height, seconds));
    }

    System.Collections.IEnumerator Lift(Transform t, float height, float seconds)
    {
        var a = t.localPosition; var b = markerRest + Vector3.up * height;
        for (float e = 0; e < seconds; e += Time.deltaTime) { t.localPosition = Vector3.Lerp(a, b, Mathf.SmoothStep(0, 1, e / seconds)); yield return null; }
        t.localPosition = b;
    }
    Vector3 markerRest;

    void OnReleaseFinished()
    {
        // Access only after the release sequence ended and the state machine accepted Released.
        if (capsule && capsule.ShardAvailable) PrepareShard(true);
        Refresh();
    }

    // ---------------- IRealityPhase ----------------
    public bool IsAvailableAt(Vector3 eye)
    {
        if (!capsule || !capsule.SectorAvailable || capsule.CheckpointState != CapsuleState.Damaged) return false;
        if (!workshop || !Lab.diagnosticShown) return false;
        return controlRoomBounds.Contains(eye) || containmentBounds.Contains(eye);
    }
    public bool ShiftBlocked => (presenter && presenter.ReleaseRunning) || (redShard && redShard.CriticalActive)
        || (portal && portal.RedRegistered && !portal.RedSettled);
    public bool Ready => workshop && workshop.Spawned && workshop.PlacedThisEntry;
    public bool CanReturn => workshop && workshop.CanReturn;
    public string ReturnBlockedReason => workshop ? workshop.ReturnBlockedReason : "";
    public string Feedback => workshop ? workshop.CurrentObjective() : "";

    public void BeginReality(Transform eye)
    {
        RealityEntries++;
        if (workshop) workshop.BeginEntry();
        Debug.Log("[RedCycle] Reality entry " + RealityEntries + " (workshop spawned: " + (workshop && workshop.Spawned) + ")");
    }

    public bool PlaceInRoom(MRUKRoom room, Transform eye)
    {
        if (!workshop) return false;
        bool placed = RedWorkshopPlacement.TryRoom(room, eye, eye.forward, out var layout);
        RecordWorkshopPlacement(room, placed);
        if (!placed) return false;
        workshop.Spawn(layout); return true;
    }

    public bool PlaceInDirection(MRUKRoom room, Transform eye, Vector3 direction)
    {
        if (!workshop) return false;
        bool placed = RedWorkshopPlacement.TryDirection(room, eye, direction, out var layout);
        RecordWorkshopPlacement(room, placed);
        if (!placed) return false;
        workshop.Spawn(layout); return true;
    }

    // Also available in a release APK, where logcat may no longer contain the failed attempt.
    // Local diagnostic only: no room scan, images or personal data are uploaded or exported.
    void RecordWorkshopPlacement(MRUKRoom room, bool placed)
    {
        string detail = $"[RedCycle] placement={(placed ? "accepted" : "rejected")}; {RedWorkshopPlacement.LastPlacement}";
        Debug.Log(detail);
        try
        {
            string dimensions = room ? room.GetRoomBounds().size.ToString("F2") : "no room";
            string entry = System.DateTime.UtcNow.ToString("O") + "\n" + detail + "\nroom size=" + dimensions + "\n";
            System.IO.File.WriteAllText(System.IO.Path.Combine(Application.persistentDataPath, "red_workshop_placement.txt"), entry);
            // Preserve successive directions even when Android logcat has rolled over. Bounded local history;
            // only attempt outcomes/dimensions, no room meshes, camera images or network transmission.
            string historyPath = System.IO.Path.Combine(Application.persistentDataPath, "red_workshop_placement_history.txt");
            string history = System.IO.File.Exists(historyPath) ? System.IO.File.ReadAllText(historyPath) : "";
            if (history.Length > 24000)
            {
                int boundary = history.IndexOf('\n', history.Length - 16000);
                history = boundary >= 0 ? history.Substring(boundary + 1) : "";
            }
            System.IO.File.WriteAllText(historyPath, history + entry + "\n");
        }
        catch (System.Exception e) { Debug.LogWarning("[RedCycle] placement diagnostic unavailable: " + e.Message); }
    }

    public void PlaceEditorPreview(Transform eye)
    {
        if (!workshop) return;
        workshop.Spawn(RedWorkshopPlacement.Fallback(eye, eye.forward));
    }

    public void SetVisible(bool visible) { if (workshop) workshop.SetVisible(visible); }

    public void EndReality(bool cancelled)
    {
        if (workshop) workshop.SetVisible(false);
        // Called after LabPhaseDissolve.Restore(): lab-side changes are safe now.
        if (RedCycleSession.Workshop.containerSealed && capsule && capsule.CheckpointState == CapsuleState.Damaged)
        {
            if (capsule.TryReconstruct()) { ReconstructCount++; Debug.Log("[RedCycle] sealed container → capsule reconstructed (unstable)"); }
            else Debug.LogWarning("[RedCycle] container sealed but the capsule refused reconstruction (sector unavailable?)");
        }
        Refresh();
    }
}
