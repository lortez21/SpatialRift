using System;
using System.Globalization;
using UnityEngine;

/// <summary>Run result data, independent of its editable UI. Never stores a record from an Editor test.</summary>
public static class RunResults
{
    public const string BestKey = "SpatialRift.BestRunSeconds.v1";
    public const string ResultsScene = "FinalResults_MR";
    public static RunTimingLedger Clock { get; private set; } = new RunTimingLedger();
    public static double LastSeconds { get; private set; } = -1;
    public static double BestSeconds { get; private set; } = -1;
    public static int LastDetailedHints { get; private set; }
    public static bool NewBest { get; private set; }
    public static bool HasResult => LastSeconds >= 0;

    public static void ResetSession()
    {
        Clock = new RunTimingLedger(); LastSeconds = -1; LastDetailedHints = 0; NewBest = false;
        string saved = PlayerPrefs.GetString(BestKey, "");
        BestSeconds = double.TryParse(saved, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            && value > 0 && !double.IsInfinity(value) && !double.IsNaN(value) ? value : -1;
    }

    public static void Begin(double now) { Clock.Begin(now); LastSeconds = -1; LastDetailedHints = 0; NewBest = false; }

    /// <summary>Call only after the player confirms a paid/detailed hint. A stage counts at most once.</summary>
    public static bool RecordDetailedHint(string stageId) => Clock.RecordDetailedHint(stageId);

    public static void Finish(double acceptedAt)
    {
        if (!Clock.Complete(acceptedAt)) return;
        LastSeconds = Clock.Seconds; LastDetailedHints = Clock.DetailedHints;
        NewBest = LastSeconds > 0 && (BestSeconds < 0 || LastSeconds < BestSeconds);
        if (NewBest)
        {
            BestSeconds = LastSeconds;
#if !UNITY_EDITOR
            PlayerPrefs.SetString(BestKey, BestSeconds.ToString("R", CultureInfo.InvariantCulture));
            PlayerPrefs.Save();
#endif
        }
        Debug.Log($"[RunResults] Completed {RunTimingLedger.Format(LastSeconds)}; detailed hints={LastDetailedHints}; new best={NewBest}.");
    }
}
