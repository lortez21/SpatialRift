using System.Collections.Generic;
using UnityEngine;
using Meta.XR.MRUtilityKit;

/// <summary>
/// Places the three purple MR traces on measured walls (MRUK). Reuses the blue placement rules
/// (aperture, furniture volume, visibility, wall inset) through PhaseRoomPlacement. Never moves
/// MRUK anchors, the room or the XR Origin. Always returns three distinct, separated poses or fails.
/// </summary>
public static class PhaseTracePlacement
{
    public const float TraceRadius = .18f;
    public const float MinimumSeparation = .9f;
    const float EdgeMargin = .30f;
    static readonly float[] PrimaryHeights = { 1.35f, 1.25f, 1.45f, 1.2f, 1.5f };
    static readonly float[] FallbackHeights = { 1.1f, 1.6f, 1.0f, 1.7f, 1.8f };
    static readonly float[] Fractions = { .5f, .32f, .68f, .18f, .82f };
    public static string LastPlacement { get; private set; } = "No placement";
    public static int LastDistinctWalls { get; private set; }

    struct Candidate { public MRUKAnchor wall; public Pose pose; public float score; public float azimuth; }

    public static bool TryPlace(MRUKRoom room, Transform eye, Vector3 forward, out Pose[] poses)
    {
        poses = null; LastDistinctWalls = 0;
        if (!PhaseRoomPlacement.HasRoom(room, eye)) { LastPlacement = "Missing room / player outside room"; return false; }
        forward = PhaseRoomPlacement.Horizontal(forward);
        if (TryWalls(room, eye, forward, PrimaryHeights, 1.19f, 1.51f, out poses)) { LastPlacement = "Walls, 1.2–1.5 m; distinct walls " + LastDistinctWalls; return true; }
        if (TryWalls(room, eye, forward, FallbackHeights, .99f, 1.81f, out poses)) { LastPlacement = "Walls, fallback 1.0–1.8 m; distinct walls " + LastDistinctWalls; return true; }
        if (TryFront(room, eye, forward, out poses)) { LastPlacement = "Safe front composition (insufficient free walls)"; return true; }
        LastPlacement = "No safe composition"; return false;
    }

    static bool TryWalls(MRUKRoom room, Transform eye, Vector3 forward, float[] heights, float minH, float maxH, out Pose[] poses)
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
                    if (Mathf.Abs(azimuth) > 125f) continue; // never behind the player
                    float distance = Vector3.Distance(eye.position, pose.position);
                    if (distance < 1f || distance > 4.6f) continue;
                    float score = Mathf.Abs(azimuth) / 180f + Mathf.Abs(height - 1.35f) * .6f + Mathf.Abs(distance - 2.2f) * .08f;
                    list.Add(new Candidate { wall = wall, pose = pose, score = score, azimuth = azimuth });
                }
        }
        list.Sort((a, b) => a.score.CompareTo(b.score));
        var chosen = new List<Candidate>(3);
        // Prefer three different walls, then allow a shared wall with wider spacing.
        foreach (bool distinctWalls in new[] { true, false })
        {
            chosen.Clear();
            foreach (var c in list)
            {
                bool ok = true;
                foreach (var other in chosen)
                    if ((distinctWalls && other.wall == c.wall) || Vector3.Distance(other.pose.position, c.pose.position) < (other.wall == c.wall ? 1.05f : MinimumSeparation)) { ok = false; break; }
                if (!ok) continue;
                chosen.Add(c); if (chosen.Count == 3) break;
            }
            if (chosen.Count == 3) break;
        }
        if (chosen.Count < 3) return false;
        chosen.Sort((a, b) => a.azimuth.CompareTo(b.azimuth)); // left → right reading order
        var distinct = new HashSet<MRUKAnchor>();
        foreach (var c in chosen) distinct.Add(c.wall);
        LastDistinctWalls = distinct.Count;
        poses = new[] { chosen[0].pose, chosen[1].pose, chosen[2].pose };
        return true;
    }

    /// <summary>Same tests as the blue wall sensors, with a configurable floor-relative height band.</summary>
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

    static bool TryFront(MRUKRoom room, Transform eye, Vector3 forward, out Pose[] poses)
    {
        poses = null;
        foreach (float yaw in new[] { 0f, -35f, 35f, -70f, 70f })
        {
            var f = Quaternion.Euler(0, yaw, 0) * forward;
            var right = Vector3.Cross(Vector3.up, f);
            foreach (float distance in new[] { 1.7f, 1.4f, 1.15f })
            {
                var center = eye.position + f * distance;
                if (!PhaseRoomPlacement.TryGetFloorHeight(room, center, out float floor)) continue;
                center.y = floor + 1.3f;
                var result = new Pose[3]; bool ok = true;
                for (int i = 0; i < 3; i++)
                {
                    var p = center + right * ((i - 1) * .95f) + Vector3.up * (i == 1 ? .12f : 0f);
                    if (!PhaseRoomPlacement.FreeClear(room, eye.position, p, TraceRadius + .02f)) { ok = false; break; }
                    result[i] = new Pose(p, Quaternion.LookRotation(PhaseRoomPlacement.Horizontal(eye.position - p), Vector3.up));
                }
                if (!ok) continue;
                poses = result; return true;
            }
        }
        return false;
    }

    public static bool TryDirection(MRUKRoom room, Transform eye, Vector3 direction, out Pose[] poses)
    {
        poses = null;
        if (!PhaseRoomPlacement.HasRoom(room, eye)) { LastPlacement = "Missing room / player outside room"; return false; }
        if (TryFront(room, eye, PhaseRoomPlacement.Horizontal(direction), out poses)) { LastPlacement = "Look-direction composition"; return true; }
        LastPlacement = "Look direction rejected"; return false;
    }

    /// <summary>Editor simulator stand-in: three virtual walls (left / front / right) around the player.</summary>
    public static Pose[] EditorPoses(Transform eye, out Vector3 forward, out Vector3 floor)
    {
        forward = PhaseRoomPlacement.Horizontal(eye.forward);
        var right = Vector3.Cross(Vector3.up, forward);
        floor = eye.position - Vector3.up * 1.65f;
        float y = floor.y + 1.35f;
        Vector3 At(Vector3 p) { p.y = y; return p; }
        LastPlacement = "Editor test walls (left / front / right)"; LastDistinctWalls = 3;
        return new[]
        {
            new Pose(At(eye.position - right * 2.18f + forward * .9f), Quaternion.LookRotation(right, Vector3.up)),
            new Pose(At(eye.position + forward * 2.38f - right * .2f), Quaternion.LookRotation(-forward, Vector3.up)),
            new Pose(At(eye.position + right * 2.18f + forward * .7f), Quaternion.LookRotation(-right, Vector3.up))
        };
    }

    static string Key(MRUKAnchor a) => a ? a.Anchor.Uuid.ToString("N") : "none";
}
