using UnityEngine;
using Meta.XR.MRUtilityKit;

/// <summary>
/// An additional Reality-Mode task driven by the single shared RealityShiftController
/// (cycle 2 and later). The blue calibration is not an IRealityPhase: it stays the
/// controller's built-in default path.
/// </summary>
public interface IRealityPhase
{
    string PhaseName { get; }
    Color PhaseColor { get; }
    Material PhaseParticleMaterial { get; }
    /// <summary>True when this task is open and the player stands where it can be started.</summary>
    bool IsAvailableAt(Vector3 eyePosition);
    /// <summary>A critical presentation is running (materialization, shard hold/flight, registration).</summary>
    bool ShiftBlocked { get; }
    /// <summary>Traces exist in the measured room (no second spawn on re-entry).</summary>
    bool Ready { get; }
    bool CanReturn { get; }
    string ReturnBlockedReason { get; }
    string Feedback { get; }
    void BeginReality(Transform eye);
    bool PlaceInRoom(MRUKRoom room, Transform eye);
    bool PlaceInDirection(MRUKRoom room, Transform eye, Vector3 direction);
    void PlaceEditorPreview(Transform eye);
    void SetVisible(bool visible);
    void EndReality(bool cancelled);
}
