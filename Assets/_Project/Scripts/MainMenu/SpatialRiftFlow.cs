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

    /// <summary>The intro portal collapsed in the lab and controls were returned.</summary>
    public static event Action IntroCompleted;
    /// <summary>Gameplay may start (after the intro, or immediately when Maingame_MR is opened directly).
    /// Hook a future run timer here; no timer is implemented.</summary>
    public static event Action GameplayStarted;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        IntroHandoffPending = false; IntroRunning = false; GameplayActive = false; IntroArrivals = 0;
        IntroCompleted = null; GameplayStarted = null;
    }

    public static void MarkIntroHandoff() { IntroHandoffPending = true; IntroRunning = true; GameplayActive = false; }

    public static bool ConsumeIntroHandoff()
    {
        if (!IntroHandoffPending) return false;
        IntroHandoffPending = false; return true;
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
        GameplayActive = true;
        Debug.Log("[SpatialRiftFlow] GameplayStarted");
        GameplayStarted?.Invoke();
    }
}
