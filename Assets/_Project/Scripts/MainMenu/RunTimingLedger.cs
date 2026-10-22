using System;
using System.Collections.Generic;

/// <summary>Clock-independent run accounting. Completion can be backdated to accepted head entry.</summary>
public sealed class RunTimingLedger
{
    struct Pause { public double start, end; }
    readonly List<Pause> pauses = new List<Pause>();
    readonly HashSet<string> detailedStages = new HashSet<string>(StringComparer.Ordinal);
    double started, pauseStarted;
    bool paused;
    public bool Running { get; private set; }
    public bool Completed { get; private set; }
    public double Seconds { get; private set; }
    public int DetailedHints => detailedStages.Count;
    public int RunSerial { get; private set; }
    public bool HasDetailedHint(string stageId) => !string.IsNullOrEmpty(stageId) && detailedStages.Contains(stageId);

    public void Begin(double now)
    {
        RunSerial++;
        started = now; paused = false; Running = true; Completed = false; Seconds = 0;
        pauses.Clear(); detailedStages.Clear();
    }

    public void SetPaused(bool value, double now)
    {
        if (!Running || paused == value) return;
        if (value) pauseStarted = now;
        else pauses.Add(new Pause { start = pauseStarted, end = Math.Max(pauseStarted, now) });
        paused = value;
    }

    public bool RecordDetailedHint(string stageId)
    {
        return Running && !string.IsNullOrWhiteSpace(stageId) && detailedStages.Add(stageId);
    }

    public double ElapsedAt(double now)
    {
        double end = Math.Max(started, now), excluded = 0;
        foreach (var p in pauses) excluded += Math.Max(0, Math.Min(end, p.end) - Math.Max(started, p.start));
        if (paused) excluded += Math.Max(0, end - Math.Max(started, pauseStarted));
        return Math.Max(0, end - started - excluded);
    }

    public bool Complete(double acceptedAt)
    {
        if (!Running) return false;
        Seconds = ElapsedAt(acceptedAt); Running = false; Completed = true; return true;
    }

    public static string Format(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) return "—";
        long total = (long)Math.Floor(seconds);
        return total >= 3600 ? $"{total / 3600}:{total / 60 % 60:00}:{total % 60:00}" : $"{total / 60:00}:{total % 60:00}";
    }
}
