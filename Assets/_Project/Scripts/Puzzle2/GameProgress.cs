using System;
using UnityEngine;

/// <summary>
/// Scene-lifetime progress of the three sectors. Observes the portal only (never rewrites the
/// blue cycle). No static state: a scene reload or Stop→Play always starts from 0/3.
/// Lives outside LabRoot so it keeps running while the laboratory is dissolved.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-40)]
public sealed class GameProgress : MonoBehaviour
{
    public enum Stage { BlueCycle, PurpleUnlocked, AwaitingRed }
    public enum RealityTask { None, BlueCalibration, PurpleGenerator }

    [SerializeField] PortalProgressController portal;

    public Stage Current { get; private set; } = Stage.BlueCycle;
    public int Restored { get; private set; }
    public int StageChangeCount { get; private set; }
    public int SubscriptionCount { get; private set; }
    public event Action<Stage> StageChanged;
    public PortalProgressController Portal => portal;

    /// <summary>Sector 1 is always open; 2 after 1/3; 3 after 2/3 (cycle 3 is not implemented here).</summary>
    public bool SectorUnlocked(int sector) => sector <= 1 || Restored >= sector - 1;

    /// <summary>The Reality task the story currently expects (purple generator may still be gated by distance).</summary>
    public RealityTask ActiveRealityTask => Current == Stage.BlueCycle ? RealityTask.BlueCalibration
        : Current == Stage.PurpleUnlocked ? RealityTask.PurpleGenerator : RealityTask.None;

    bool subscribed;

    void OnEnable()
    {
        if (!portal || subscribed) return;
        portal.ProgressChanged += OnProgress;
        subscribed = true; SubscriptionCount++;
        Apply(portal.Count);
    }

    void OnDisable()
    {
        if (portal && subscribed) portal.ProgressChanged -= OnProgress;
        subscribed = false;
    }

    void OnProgress(int count) => Apply(count);

    void Apply(int count)
    {
        Restored = Mathf.Clamp(count, 0, 3);
        var next = Restored >= 2 ? Stage.AwaitingRed : Restored >= 1 ? Stage.PurpleUnlocked : Stage.BlueCycle;
        if (next == Current) return;
        Current = next; StageChangeCount++;
        Debug.Log($"[GameProgress] {Restored}/3 → {Current}");
        StageChanged?.Invoke(Current);
    }
}
