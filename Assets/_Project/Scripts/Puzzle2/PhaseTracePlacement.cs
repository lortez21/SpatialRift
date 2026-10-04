using System.Collections.Generic;
using UnityEngine;
using Meta.XR.MRUtilityKit;

/// <summary>
/// Places the purple route hub and five reusable candidate slots.
/// Composition rules (04.10.2026 visual fix):
/// • hub 1.25–1.45 m from the head, centre at eye level up to +0.10 m (never down between the hands);
/// • every candidate ≥ 18° from the eye→hub direction and ≥ 14° away from it in azimuth, so nothing sits
///   behind, above or below the hub (its text and progress indicators);
/// • candidates ≥ 16° apart from each other (and ≥ 0.58 m), all inside the ±80° front sector.
/// Wall candidates avoid apertures and scene volumes. If measured walls cannot provide five slots that
/// satisfy these rules, a front-facing floating composition with the same rules is used.
/// This class never moves MRUK anchors, the room, the camera or the XR Origin.
/// </summary>
public static class PhaseTracePlacement
{
    public const int SlotCount = 5;
    public const float TraceRadius = .18f;
    public const float MinimumSeparation = .58f;
    public const float MaximumAzimuth = 80f;
    /// <summary>Minimum angle between the eye→hub and eye→candidate directions.</summary>
    public const float MinimumHubAngle = 18f;
    /// <summary>Minimum azimuth gap to the hub (keeps candidates out of the hub's text/indicator column).</summary>
    public const float MinimumHubAzimuthGap = 14f;
    /// <summary>Minimum angle between two candidate directions as seen from the eye.</summary>
    public const float MinimumCandidateAngle = 16f;
    /// <summary>Hub distances (head → hub centre) tried in order; was 1.1 / 0.9 / 1.3 m.</summary>
    public static readonly float[] HubDistances = { 1.35f, 1.25f, 1.45f };
    /// <summary>Hub centre height relative to the eye; was −0.08 / −0.22 / +0.06 m.</summary>
    public static readonly float[] HubRaise = { .04f, 0f, .08f };
    const float HubClearRadius = .27f;
    const float EdgeMargin = .30f;
    static readonly float[] PrimaryHeights = { 1.18f, 1.38f, 1.58f, 1.28f, 1.48f };
    static readonly float[] FallbackHeights = { 1.02f, 1.22f, 1.42f, 1.62f, 1.78f };
    static readonly float[] Fractions = { .5f, .28f, .72f, .14f, .86f, .4f, .6f };
    // Front composition (fallback and Editor): slot 0 far left, 1–4 near the centre so that the first
    // round (slots 1, 2, 4) is visible from the start pose without turning.
    static readonly float[] FrontYaw = { -58f, -38f, -19f, 19f, 38f };
    static readonly float[] FrontHeights = { 1.40f, 1.22f, 1.46f, 1.30f, 1.34f };
    public static string LastPlacement { get; private set; } = "No placement";
    public static int LastDistinctWalls { get; private set; }

    struct Candidate
    {
        public MRUKAnchor wall;
        public Pose pose;
        public float score;
        public float azimuth;
    }

    public static bool TryPlace(MRUKRoom room, Transform eye, Vector3 forward, out Pose hub, out Pose[] slots)
    {
        hub = default; slots = null; LastDistinctWalls = 0;
        if (!PhaseRoomPlacement.HasRoom(room, eye)) { LastPlacement = "Missing room / player outside room"; return false; }
        forward = PhaseRoomPlacement.Horizontal(forward);
        if (!TryHub(room, eye, forward, out hub)) { LastPlacement = "No safe central hub position"; return false; }
        if (TryWalls(room, eye, forward, hub.position, PrimaryHeights, 1.0f, 1.7f, out slots))
        { LastPlacement = "Five front wall slots, 1.0–1.7 m; distinct walls " + LastDistinctWalls; return true; }
        if (TryWalls(room, eye, forward, hub.position, FallbackHeights, .92f, 1.84f, out slots))
        { LastPlacement = "Five front wall slots, fallback .9–1.85 m; distinct walls " + LastDistinctWalls; return true; }
        if (TryFront(room, eye, forward, hub.position, out slots))
        { LastPlacement = "Safe front five-slot composition (insufficient free walls)"; return true; }
        LastPlacement = "No safe five-slot composition"; return false;
    }

    static bool TryHub(MRUKRoom room, Transform eye, Vector3 forward, out Pose hub)
    {
        hub = default;
        foreach (float distance in HubDistances)
            foreach (float raise in HubRaise)
            {
                var point = eye.position + forward * distance + Vector3.up * raise;
                if (!room.IsPositionInRoom(point) || !PhaseRoomPlacement.FreeClear(room, eye.position, point, HubClearRadius)) continue;
                hub = HubPose(eye.position, point);
                return true;
            }
        return false;
    }

    /// <summary>The hub's forward axis points at the player's eye (horizontal). PhaseTraceNetwork turns
    /// its text, target symbol and indicators 180° around local Y so they read from that side.</summary>
    public static Pose HubPose(Vector3 eye, Vector3 point) =>
        new Pose(point, Quaternion.LookRotation(PhaseRoomPlacement.Horizontal(eye - point), Vector3.up));

    /// <summary>Angle between the eye→hub and eye→point directions.</summary>
    public static float HubAngle(Vector3 eye, Vector3 hub, Vector3 point) => Vector3.Angle(hub - eye, point - eye);

    /// <summary>Absolute azimuth difference between the eye→hub and eye→point directions.</summary>
    public static float HubAzimuthGap(Vector3 eye, Vector3 hub, Vector3 point) =>
        Mathf.Abs(Vector3.SignedAngle(PhaseRoomPlacement.Horizontal(hub - eye), PhaseRoomPlacement.Horizontal(point - eye), Vector3.up));

    /// <summary>True when the point keeps the required angular distance from the hub.</summary>
    public static bool ClearOfHub(Vector3 eye, Vector3 hub, Vector3 point) =>
        HubAngle(eye, hub, point) >= MinimumHubAngle && HubAzimuthGap(eye, hub, point) >= MinimumHubAzimuthGap;

    /// <summary>True when two candidate points are far enough apart in space and in view angle.</summary>
    public static bool Separated(Vector3 eye, Vector3 a, Vector3 b, float extraDistance = 0) =>
        Vector3.Distance(a, b) >= MinimumSeparation + extraDistance && Vector3.Angle(a - eye, b - eye) >= MinimumCandidateAngle;

    static bool TryWalls(MRUKRoom room, Transform eye, Vector3 forward, Vector3 hub, float[] heights, float minH, float maxH, out Pose[] poses)
    {
        poses = null;
        var list = new List<Candidate>();
        var walls = new List<MRUKAnchor>(room.WallAnchors);
        walls.Sort((a, b) => string.CompareOrdinal(Key(a), Key(b)));
        foreach (var wall in walls)
        {
            if (!wall || !wall.PlaneRect.HasValue || Mathf.Abs(wall.transform.forward.y) > .2f) continue;
            var rect = wall.PlaneRect.Value;
            if (rect.width < EdgeMargin * 2 + .1f) continue;
            foreach (float fraction in Fractions)
                foreach (float height in heights)
                {
                    float x = Mathf.Lerp(rect.xMin + EdgeMargin, rect.xMax - EdgeMargin, fraction);
                    var surface = wall.transform.TransformPoint(new Vector3(x, rect.center.y, 0));
                    if (!PhaseRoomPlacement.InwardNormal(room, wall, surface, out var inward)) continue;
                    if (!PhaseRoomPlacement.TryGetFloorHeight(room, surface + inward * .15f, out float floor)) continue;
                    surface.y = floor + height;
                    surface -= wall.transform.forward * Vector3.Dot(surface - wall.transform.position, wall.transform.forward);
                    var pose = new Pose(surface + inward * PhaseRoomPlacement.WallInset, Quaternion.LookRotation(inward, Vector3.up));
                    if (!Safe(room, eye.position, wall, pose, minH, maxH)) continue;
                    var flat = PhaseRoomPlacement.Horizontal(pose.position - eye.position);
                    float azimuth = Vector3.SignedAngle(forward, flat, Vector3.up);
                    if (Mathf.Abs(azimuth) > MaximumAzimuth) continue;
                    float distance = Vector3.Distance(eye.position, pose.position);
                    if (distance < 1f || distance > 4.6f) continue;
                    if (!ClearOfHub(eye.position, hub, pose.position)) continue;
                    float score = Mathf.Abs(azimuth) / 150f + Mathf.Abs(height - 1.38f) * .38f + Mathf.Abs(distance - 2.2f) * .08f;
                    list.Add(new Candidate { wall = wall, pose = pose, score = score, azimuth = azimuth });
                }
        }

        list.Sort((a, b) => a.score.CompareTo(b.score));
        var chosen = new List<Candidate>(SlotCount);
        foreach (var c in list)
        {
            bool ok = true;
            foreach (var other in chosen)
                if (!Separated(eye.position, other.pose.position, c.pose.position, other.wall == c.wall ? .10f : 0)) { ok = false; break; }
            if (!ok) continue;
            chosen.Add(c);
            if (chosen.Count == SlotCount) break;
        }
        if (chosen.Count < SlotCount) return false;

        chosen.Sort((a, b) =>
        {
            int az = a.azimuth.CompareTo(b.azimuth);
            return az != 0 ? az : a.pose.position.y.CompareTo(b.pose.position.y);
        });
        var distinct = new HashSet<MRUKAnchor>();
        foreach (var c in chosen) distinct.Add(c.wall);
        LastDistinctWalls = distinct.Count;
        poses = new Pose[SlotCount];
        for (int i = 0; i < SlotCount; i++) poses[i] = chosen[i].pose;
        return true;
    }

    /// <summary>Same safety tests as the blue wall sensors, with a floor-relative height band.</summary>
    public static bool Safe(MRUKRoom room, Vector3 eye, MRUKAnchor wall, Pose pose, float minH, float maxH)
    {
        if (!room || !wall || !wall.PlaneRect.HasValue) return false;
        if (!PhaseRoomPlacement.TryGetFloorHeight(room, pose.position, out float floor)) return false;
        float h = pose.position.y - floor; if (h < minH || h > maxH) return false;
        var local = wall.transform.InverseTransformPoint(pose.position);
        if (!PhaseRoomPlacement.WithinPlane(wall, new Vector2(local.x, local.y), EdgeMargin * .8f)) return false;
        var surface = wall.transform.TransformPoint(new Vector3(local.x, local.y, 0));
        if (!PhaseRoomPlacement.InwardNormal(room, wall, surface, out var normal) || Vector3.Dot(normal, (eye - pose.position).normalized) < .08f) return false;
        if (!room.IsPositionInRoom(pose.position) || !PhaseRoomPlacement.HasApertureClearance(room, pose.position, TraceRadius + .04f) ||
            room.IsPositionInSceneVolume(pose.position, TraceRadius + .04f)) return false;
        var tangent = Vector3.Cross(Vector3.up, normal).normalized;
        foreach (var offset in new[] { Vector3.zero, tangent * TraceRadius, -tangent * TraceRadius, Vector3.up * TraceRadius, Vector3.down * TraceRadius })
        {
            var p = pose.position + offset;
            if (!room.IsPositionInRoom(p) || room.IsPositionInSceneVolume(p, .04f) || !PhaseRoomPlacement.Visible(room, eye, p)) return false;
        }
        return true;
    }

    static bool TryFront(MRUKRoom room, Transform eye, Vector3 forward, Vector3 hub, out Pose[] poses)
    {
        poses = null;
        foreach (float distance in new[] { 1.9f, 1.7f, 2.2f })
        {
            var result = new Pose[SlotCount]; bool ok = true;
            for (int i = 0; i < SlotCount && ok; i++)
            {
                var direction = Quaternion.Euler(0, FrontYaw[i], 0) * forward;
                var p = eye.position + direction * distance;
                if (!PhaseRoomPlacement.TryGetFloorHeight(room, p, out float floor)) { ok = false; break; }
                p.y = floor + FrontHeights[i];
                if (!PhaseRoomPlacement.FreeClear(room, eye.position, p, TraceRadius + .02f) || !ClearOfHub(eye.position, hub, p)) { ok = false; break; }
                for (int j = 0; j < i; j++) if (!Separated(eye.position, result[j].position, p)) { ok = false; break; }
                result[i] = new Pose(p, Quaternion.LookRotation(PhaseRoomPlacement.Horizontal(eye.position - p), Vector3.up));
            }
            if (!ok) continue;
            poses = result; LastDistinctWalls = 0; return true;
        }
        return false;
    }

    public static bool TryDirection(MRUKRoom room, Transform eye, Vector3 direction, out Pose hub, out Pose[] poses)
    {
        hub = default; poses = null;
        if (!PhaseRoomPlacement.HasRoom(room, eye)) { LastPlacement = "Missing room / player outside room"; return false; }
        var forward = PhaseRoomPlacement.Horizontal(direction);
        if (!TryHub(room, eye, forward, out hub)) { LastPlacement = "Look-direction hub rejected"; return false; }
        if (TryFront(room, eye, forward, hub.position, out poses)) { LastPlacement = "Look-direction five-slot composition"; return true; }
        LastPlacement = "Look direction rejected"; return false;
    }

    /// <summary>Editor stand-in layout: the front composition projected onto the Editor-only test walls
    /// (front wall 2.43 m ahead, side walls 2.23 m left/right; see PhaseTraceNetwork.EditorCreateTestWalls).</summary>
    public static Pose[] EditorPoses(Transform eye, out Pose hub, out Vector3 forward, out Vector3 floor)
    {
        forward = PhaseRoomPlacement.Horizontal(eye.forward);
        var right = Vector3.Cross(Vector3.up, forward);
        floor = eye.position - Vector3.up * 1.65f;
        hub = HubPose(eye.position, eye.position + forward * HubDistances[0] + Vector3.up * HubRaise[0]);
        const float front = 2.38f, side = 2.18f, usableFront = side - EdgeMargin;
        var poses = new Pose[SlotCount];
        for (int i = 0; i < SlotCount; i++)
        {
            float tan = Mathf.Tan(FrontYaw[i] * Mathf.Deg2Rad);
            Vector3 p; Quaternion facing;
            if (Mathf.Abs(front * tan) <= usableFront)
            { p = eye.position + forward * front + right * (front * tan); facing = Quaternion.LookRotation(-forward, Vector3.up); }
            else
            {
                float s = Mathf.Sign(tan);
                p = eye.position + right * (s * side) + forward * (side / Mathf.Abs(tan));
                facing = Quaternion.LookRotation(-s * right, Vector3.up);
            }
            p.y = floor.y + FrontHeights[i];
            poses[i] = new Pose(p, facing);
        }
        LastPlacement = "Editor test walls (front composition: hub " + HubDistances[0].ToString("F2") + " m, five slots at " +
            string.Join("/", System.Array.ConvertAll(FrontYaw, y => y.ToString("F0"))) + "°)";
        LastDistinctWalls = 3;
        return poses;
    }

    static string Key(MRUKAnchor a) => a ? a.Anchor.Uuid.ToString("N") : "none";
}
