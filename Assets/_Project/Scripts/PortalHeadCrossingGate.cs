using UnityEngine;

/// <summary>
/// Pure, one-shot gate for tracked HMD movement through the portal's safe opening.
/// localHead is expressed in PortalSystem coordinates; origin is the XR Origin's world pose.
/// The caller must supply HMD tracking validity and real sample elapsed time, never hand poses.
/// </summary>
public sealed class PortalHeadCrossingGate
{
    public const float PlaneZ = .15f;
    public const float ApertureCenterY = 1.69f;
    public const float ApertureHalfWidth = .76f;
    public const float ApertureHalfHeight = 1.18f;
    public const float ArmFrontDepth = .20f;
    public const float ArmSeconds = .15f;
    public const float ConfirmRearDepth = .035f;
    public const float MaximumSampleSeconds = .20f;
    public const float MaximumHeadStep = .45f;
    public const float MaximumOriginTranslation = .001f;
    public const float MaximumOriginRotation = .10f;
    public const float MaximumContinuousOriginStep = .18f;

    public bool Armed { get; private set; }

    bool hasBaseline, pendingCrossing, fired;
    float frontSeconds;
    Vector3 previousHead, stableOriginPosition;
    Quaternion stableOriginRotation;

    /// <summary>Explicitly begin a fresh attempt, including after a completed game is restarted.</summary>
    public void Reset()
    {
        fired = false;
        ClearContinuity();
    }

    public bool Sample(Vector3 localHead, Vector3 originPosition, Quaternion originRotation,
        bool validTracking, bool portalOpen, float dt, bool continuousMove = false, float continuousStepHeight = 0)
    {
        if (fired) return false;
        if (!validTracking || !portalOpen || !Finite(localHead) || !Finite(originPosition)
            || !Finite(originRotation) || !Finite(dt) || dt <= 0 || dt > MaximumSampleSeconds
            || !TryNormalize(originRotation, out var normalizedRotation))
        {
            ClearContinuity();
            return false;
        }

        if (!hasBaseline)
        {
            SetBaseline(localHead, originPosition, normalizedRotation);
            return false;
        }

        // Only an active continuous-move provider may advance the origin baseline. Unrequested
        // root changes, snap turns, teleports and tracking rebases still invalidate continuity.
        float originLimit = continuousMove ? Mathf.Min(MaximumContinuousOriginStep, 3.5f * dt + .005f)
            : MaximumOriginTranslation;
        var originDelta=originPosition-stableOriginPosition;
        bool originJump=originDelta.magnitude>originLimit;
        if(continuousMove)
        {
            // CharacterController legitimately steps up the retained frame's low sill.
            // Bound that vertical correction by its configured step height; horizontal
            // teleport/recenter rejection must NOT inherit the larger vertical allowance.
            float stepHeight=Finite(continuousStepHeight)?Mathf.Clamp(continuousStepHeight,0,.35f):0;
            originJump=new Vector2(originDelta.x,originDelta.z).magnitude>originLimit
                || Mathf.Abs(originDelta.y)>Mathf.Max(originLimit,stepHeight);
        }
        if (originJump
            || Quaternion.Angle(normalizedRotation, stableOriginRotation) > MaximumOriginRotation
            || Vector3.Distance(localHead, previousHead) > MaximumHeadStep)
        {
            ClearContinuity();
            SetBaseline(localHead, originPosition, normalizedRotation);
            return false;
        }
        if (continuousMove) stableOriginPosition = originPosition;

        float previousDepth = previousHead.z - PlaneZ;
        float depth = localHead.z - PlaneZ;
        if (!Armed)
        {
            // Both endpoints must be in the front holding zone. No time is inferred across
            // a closed portal, tracking loss, pause, root movement or initial acquisition.
            frontSeconds = depth >= ArmFrontDepth && previousDepth >= ArmFrontDepth
                ? frontSeconds + dt : 0;
            if (frontSeconds >= ArmSeconds) Armed = true;
            previousHead = localHead;
            return false;
        }

        if (depth > 0) pendingCrossing = false;

        if (previousDepth > 0 && depth <= 0)
        {
            float fraction = previousDepth / (previousDepth - depth);
            Vector3 planePoint = Vector3.LerpUnclamped(previousHead, localHead, fraction);
            pendingCrossing = InsideOpening(planePoint);
            if (!pendingCrossing) Disarm();
        }

        if (pendingCrossing)
        {
            // Crossing the plane is insufficient: the head must remain inside the opening
            // while it reaches a small rear confirmation depth. A lateral skim is rejected.
            if (!InsideOpening(localHead)) Disarm();
            else if (depth <= -ConfirmRearDepth)
            {
                fired = true;
                Armed = false;
                pendingCrossing = false;
                previousHead = localHead;
                return true;
            }
        }
        else if (depth <= 0) Disarm();

        previousHead = localHead;
        return false;
    }

    public static bool InsideOpening(Vector3 point)
    {
        return Finite(point) && Mathf.Abs(point.x) < ApertureHalfWidth
            && Mathf.Abs(point.y - ApertureCenterY) < ApertureHalfHeight;
    }

    void SetBaseline(Vector3 head, Vector3 originPosition, Quaternion originRotation)
    {
        hasBaseline = true;
        previousHead = head;
        stableOriginPosition = originPosition;
        stableOriginRotation = originRotation;
    }

    void Disarm()
    {
        Armed = false;
        pendingCrossing = false;
        frontSeconds = 0;
    }

    void ClearContinuity()
    {
        Disarm();
        hasBaseline = false;
        previousHead = stableOriginPosition = Vector3.zero;
        stableOriginRotation = Quaternion.identity;
    }

    static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
    static bool Finite(Quaternion value) => Finite(value.x) && Finite(value.y) && Finite(value.z) && Finite(value.w);

    static bool TryNormalize(Quaternion value, out Quaternion result)
    {
        float squared = value.x * value.x + value.y * value.y + value.z * value.z + value.w * value.w;
        if (!Finite(squared) || squared < .000001f)
        {
            result = Quaternion.identity;
            return false;
        }
        float inverse = 1f / Mathf.Sqrt(squared);
        result = new Quaternion(value.x * inverse, value.y * inverse, value.z * inverse, value.w * inverse);
        return true;
    }
}
