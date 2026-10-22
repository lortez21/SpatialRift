using System;
using UnityEngine;

/// <summary>
/// Game-flow handoff between MainMenu_MR and Maingame_MR, plus the public gameplay events.
/// Static state only (no DontDestroyOnLoad objects): the menu sets the handoff right before
/// activating Maingame_MR under a fully black frame; IntroArrival consumes it exactly once.
/// </summary>
public static class SpatialRiftFlow
{
    public const string MenuScene = "MainMenu_MR";
    public const string GameScene = "Maingame_MR";

    /// <summary>True between START's scene activation and IntroArrival consuming it.</summary>
    public static bool IntroHandoffPending { get; private set; }
    /// <summary>Number of completed intro arrivals in this app session (diagnostics / QA).</summary>
    public static int IntroArrivals { get; private set; }
    public static bool IntroRunning { get; private set; }
    public static bool GameplayActive { get; private set; }
    public static bool IsGameCompleted { get; private set; }
    public static float FinalPortalEnteredAt { get; private set; } = -1;
    public static event Action FinalPortalEntered;
    public static event Action GameCompleted;

    /// <summary>The intro portal collapsed in the lab and controls were returned.</summary>
    public static event Action IntroCompleted;
    /// <summary>Gameplay may start (after the intro, or immediately when Maingame_MR is opened directly).
    /// Starts run timing after the intro, never while the menu or result panel is visible.</summary>
    public static event Action GameplayStarted;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        IntroHandoffPending = false; IntroRunning = false; GameplayActive = false; IntroArrivals = 0;
        IntroCompleted = null; GameplayStarted = null;
        IsGameCompleted = false; FinalPortalEnteredAt = -1;
        FinalPortalEntered = null; GameCompleted = null;
        RunResults.ResetSession();
    }

    public static void MarkIntroHandoff() { IntroHandoffPending = true; IntroRunning = true; GameplayActive = false; IsGameCompleted=false; FinalPortalEnteredAt=-1; }

    public static bool ConsumeIntroHandoff()
    {
        if (!IntroHandoffPending) return false;
        IntroHandoffPending = false;
        // IntroArrival consumes this in its early Awake, after the previous scene is gone
        // and before the new capsule/workshop restore their checkpoints. Both Replay and
        // Main Menu -> Start use this boundary; ordinary scene reloads / Reality returns do not.
        // Resetting when the outgoing intro merely requests activation would let its old
        // directors write completed progress back before the scene actually unloads.
        RedCycleSession.Hook();
        CapsuleSession.Clear();
        return true;
    }

    public static void RaiseIntroCompleted()
    {
        IntroRunning = false; IntroArrivals++;
        Debug.Log("[SpatialRiftFlow] IntroCompleted");
        IntroCompleted?.Invoke();
        RaiseGameplayStarted();
    }

    public static void RaiseGameplayStarted()
    {
        if (GameplayActive) return;
        IsGameCompleted = false; FinalPortalEnteredAt = -1;
        GameplayActive = true;
        RunResults.Begin(Time.unscaledTimeAsDouble);
        Debug.Log("[SpatialRiftFlow] GameplayStarted");
        GameplayStarted?.Invoke();
    }

    internal static void RaiseFinalPortalEntered(float acceptedAt)
    {
        if (FinalPortalEnteredAt >= 0 || IsGameCompleted) return;
        FinalPortalEnteredAt = acceptedAt;
        RunResults.Finish(acceptedAt);
        FinalPortalEntered?.Invoke();
    }

    internal static void RaiseGameCompleted()
    {
        if (IsGameCompleted) return;
        IsGameCompleted = true; GameplayActive = false;
        Debug.Log("[SpatialRiftFlow] GameCompleted; home passthrough ready.");
        GameCompleted?.Invoke();
    }

}
