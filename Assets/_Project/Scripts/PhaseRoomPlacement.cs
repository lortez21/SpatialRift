using System.Collections.Generic;
using UnityEngine;
using Meta.XR.MRUtilityKit;

/// <summary>Measured-room placement only. Never moves MRUK anchors or awards calibration.</summary>
public static class PhaseRoomPlacement
{
    public const float SensorRadius = .20f;
    public const float WallInset = .045f;
    public const float MinimumSensorSeparation = .60f;
    public const float MinimumFallbackLateral = .80f;
    const float EdgeMargin = .26f, CenterRadius = .43f;
    static readonly float[] Heights = { 1.35f, 1.50f, 1.20f };
    static readonly float[] Fractions = { .5f, .35f, .65f, .2f, .8f, .08f, .92f };
    static readonly Vector3[] Samples = {
        Vector3.zero, Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back,
        new Vector3(1,1,1).normalized, new Vector3(-1,1,1).normalized,
        new Vector3(1,-1,1).normalized, new Vector3(-1,-1,1).normalized,
        new Vector3(1,1,-1).normalized, new Vector3(-1,1,-1).normalized,
        new Vector3(1,-1,-1).normalized, new Vector3(-1,-1,-1).normalized
    };
    public static string LastPlacement { get; private set; }
    public static MRUKAnchor LastDoor { get; private set; }
    public static int LastWallSensorCount { get; private set; }
    public static IReadOnlyList<MRUKAnchor> LastSensorWalls => sensorWalls;
    static MRUKAnchor[] sensorWalls = new MRUKAnchor[2];

    // Diagnostic references, not a pose cache. Clear them even with domain reload disabled.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ResetDiagnostics()
    {
        LastPlacement = "No placement"; LastDoor = null; LastWallSensorCount = 0;
        sensorWalls = new MRUKAnchor[2];
    }
    public static Vector3 Horizontal(Vector3 direction)
    {
        direction = Vector3.ProjectOnPlane(direction, Vector3.up);
        return direction.sqrMagnitude > .01f ? direction.normalized : Vector3.forward;
    }
    // Compatibility / Editor preview only. Device placement uses measured floor height.
    public static Pose[] Composition(Vector3 eye, Vector3 forward, float distance)
    {
        forward = Horizontal(forward); var center = eye + forward * distance;
        center.y = eye.y - .30f;
        // Simulator preview represents two actual side walls, not three circles on the front wall.
        var right = Vector3.Cross(Vector3.up, forward);
        return new[] { new Pose(center, Quaternion.LookRotation(-forward, Vector3.up)),
            new Pose(eye - right * 2.185f + forward * .5f - Vector3.up * .30f, Quaternion.LookRotation(right, Vector3.up)),
            new Pose(eye + right * 2.185f + forward * .5f - Vector3.up * .30f, Quaternion.LookRotation(-right, Vector3.up)) };
    }
    public static Pose Guidance(Pose center) => new Pose(center.position + Vector3.up * .64f,
        center.rotation * Quaternion.Euler(0, 180, 0));
    public static bool HasRoom(MRUKRoom room, Transform eye) => room && eye &&
        room.FloorAnchors != null && room.FloorAnchors.Count > 0 &&
        room.WallAnchors != null && room.WallAnchors.Count > 0 && room.IsPositionInRoom(eye.position, false);

    public static bool TryPlace(MRUKRoom room, Transform eye, out Pose[] poses)
    {
        ResetDiagnostics(); poses = null;
        if (!HasRoom(room, eye)) { LastPlacement = "Missing room / player outside room"; return false; }
        var doors = new List<MRUKAnchor>();
        foreach (var anchor in room.Anchors)
            if (anchor.HasAnyLabel(MRUKAnchor.SceneLabels.DOOR_FRAME) && anchor.PlaneRect.HasValue &&
                Mathf.Abs(anchor.transform.forward.y) < .2f) doors.Add(anchor);
        // Independent of head yaw and anchor enumeration; same room prefers the same doorway.
        doors.Sort((a, b) => {
            int width = b.PlaneRect.Value.width.CompareTo(a.PlaneRect.Value.width);
            return width != 0 ? width : CompareAnchors(a, b);
        });
        foreach (var door in doors)
        {
            var doorway = door.GetAnchorCenter();
            if (!InwardNormal(room, door, doorway, out var inward)) continue;
            // Floor polygons need not include points exactly on their boundary.
            if (!TryGetFloorHeight(room, doorway + inward * .15f, out float floor)) continue;
            doorway.y = floor + 1.35f;
            foreach (float setback in new[] { 1.05f, 1.35f, 1.65f, .85f })
            {
                var center = doorway + inward * setback;
                if (!TryComposition(room, eye.position, center, -inward, floor, out poses, out var walls)) continue;
                Record(door, walls, "DOOR_FRAME " + AnchorKey(door) + "; indoor setback " + setback.ToString("F2") + "m");
                return true;
            }
        }
        return TryDirection(room, eye, eye.forward, out poses);
    }
    public static bool TryDirection(MRUKRoom room, Transform eye, Vector3 direction, out Pose[] poses)
    {
        ResetDiagnostics(); poses = null;
        if (!HasRoom(room, eye)) { LastPlacement = "Missing room / player outside room"; return false; }
        direction = Horizontal(direction);
        foreach (float distance in new[] { 1.9f, 1.65f, 1.4f, 1.2f })
        {
            var center = eye.position + direction * distance;
            if (!TryGetFloorHeight(room, center, out float floor)) continue;
            center.y = floor + 1.35f;
            if (!TryComposition(room, eye.position, center, direction, floor, out poses, out var walls)) continue;
            Record(null, walls, "Entry/look direction fallback; measured floor; distance " + distance.ToString("F2") + "m");
            return true;
        }
        LastPlacement = "No safe composition: room bounds, aperture, furniture or visibility rejected candidates";
        return false;
    }
    static void Record(MRUKAnchor door, MRUKAnchor[] walls, string source)
    {
        LastDoor = door; sensorWalls = walls; LastWallSensorCount = 0;
        foreach (var wall in walls) if (wall) LastWallSensorCount++;
        LastPlacement = source + "; physical side-wall anchors, left / right: " +
            AnchorKey(walls[0]) + " / " + AnchorKey(walls[1]) + "; floor-relative height 1.2–1.5m";
    }
    static bool TryComposition(MRUKRoom room, Vector3 eye, Vector3 center, Vector3 forward, float floor,
        out Pose[] poses, out MRUKAnchor[] walls)
    {
        poses = null; walls = new MRUKAnchor[2];
        if (Vector3.Distance(eye, center) < .8f || Vector3.Distance(eye, center) > 4.5f) return false;
        if (Vector3.Dot(-forward, Horizontal(eye - center)) < .15f) return false;
        var centerPose = new Pose(center, Quaternion.LookRotation(-forward, Vector3.up));
        if (!FreeClear(room, eye, center, CenterRadius) ||
            !FreeClear(room, eye, Guidance(centerPose).position, MRGuidancePanel.WorldSize.magnitude * .5f + .03f)) return false;
        // Do not silently fall back to a cluster floating beside the central circle.
        // A room without two safe side walls goes through the existing retry/direction UI.
        return TryWalls(room, eye, centerPose, forward, out poses, out walls);
    }
    struct WallPoint { public MRUKAnchor wall; public Pose pose; public int sample; }
    static bool TryWalls(MRUKRoom room, Vector3 eye, Pose center, Vector3 forward,
        out Pose[] poses, out MRUKAnchor[] selectedWalls)
    {
        poses = null; selectedWalls = new MRUKAnchor[2]; var right = Vector3.Cross(Vector3.up, forward);
        var left = new List<WallPoint>(); var rightSide = new List<WallPoint>();
        var orderedWalls = new List<MRUKAnchor>(room.WallAnchors); orderedWalls.Sort(CompareAnchors);
        foreach (var wall in orderedWalls)
        {
            if (!wall || !wall.PlaneRect.HasValue || Mathf.Abs(wall.transform.forward.y) > .2f) continue;
            var rect = wall.PlaneRect.Value;
            if (rect.width < EdgeMargin * 2 || rect.height < EdgeMargin * 2) continue;
            int sample = 0;
            foreach (float fraction in Fractions)
                foreach (float height in Heights)
                {
                    sample++;
                    float x = Mathf.Lerp(rect.xMin + EdgeMargin, rect.xMax - EdgeMargin, fraction);
                    var surface = wall.transform.TransformPoint(new Vector3(x, rect.center.y, 0));
                    if (!InwardNormal(room, wall, surface, out var inward)) continue;
                    if (!TryGetFloorHeight(room, surface + inward * .15f, out float floor)) continue;
                    surface.y = floor + height;
                    surface -= wall.transform.forward * Vector3.Dot(surface - wall.transform.position, wall.transform.forward);
                    var pose = new Pose(surface + inward * WallInset, Quaternion.LookRotation(inward, Vector3.up));
                    if (!WallSensorSafe(room, eye, wall, pose)) continue;
                    float side = Vector3.Dot(pose.position - center.position, right);
                    if (Mathf.Abs(side) < .80f || Vector3.Distance(pose.position, center.position) < 1.0f) continue;
                    // A left/right point on the FRONT wall is not a left/right SIDE wall.
                    if (side < 0 ? Vector3.Dot(inward, right) < .65f : Vector3.Dot(inward, -right) < .65f) continue;
                    var point = new WallPoint { wall = wall, pose = pose, sample = sample };
                    if (side < 0) left.Add(point); else rightSide.Add(point);
                }
        }
        if (left.Count == 0 || rightSide.Count == 0) return false;
        var desiredLeft = center.position - right * 1.25f - forward * .2f;
        var desiredRight = center.position + right * 1.25f - forward * .2f;
        left.Sort((a, b) => ComparePoints(a, b, desiredLeft));
        rightSide.Sort((a, b) => ComparePoints(a, b, desiredRight));
        var bestA = left[0]; var bestB = rightSide[0];
        poses = new[] { center, bestA.pose, bestB.pose };
        if (!ValidateLayout(room, eye, poses, out _)) { poses = null; return false; }
        selectedWalls = new[] { bestA.wall, bestB.wall }; return true;
    }
    static int ComparePoints(WallPoint a, WallPoint b, Vector3 desired)
    {
        int score = (a.pose.position - desired).sqrMagnitude.CompareTo((b.pose.position - desired).sqrMagnitude);
        if (score != 0) return score;
        int anchor = CompareAnchors(a.wall, b.wall); return anchor != 0 ? anchor : a.sample.CompareTo(b.sample);
    }
    static int CompareAnchors(MRUKAnchor a, MRUKAnchor b) => string.CompareOrdinal(AnchorKey(a), AnchorKey(b));
    static string AnchorKey(MRUKAnchor anchor) => anchor ? anchor.Anchor.Uuid.ToString("N") : "none";
    static bool Separated(Vector3 a, Vector3 b) => Vector3.Distance(a, b) >= MinimumSensorSeparation;

    public static bool TryGetFloorHeight(MRUKRoom room, Vector3 point, out float height)
    {
        height = 0; bool found = false; float nearest = float.PositiveInfinity;
        if (!room || room.FloorAnchors == null) return false;
        foreach (var floor in room.FloorAnchors)
        {
            var n = floor.transform.forward;
            if (Mathf.Abs(n.y) < .7f) continue;
            var p = new Vector3(point.x, 0, point.z);
            p.y = Vector3.Dot(n, floor.transform.position - p) / n.y;
            var local = floor.transform.InverseTransformPoint(p);
            if (!WithinPlane(floor, new Vector2(local.x, local.y), 0)) continue;
            float difference = Mathf.Abs(point.y - p.y);
            if (difference >= nearest) continue;
            height = p.y; nearest = difference; found = true;
        }
        return found;
    }
    public static bool InwardNormal(MRUKRoom room, MRUKAnchor wall, Vector3 surface, out Vector3 inward)
    {
        inward = Horizontal(wall.transform.forward);
        if (room.IsPositionInRoom(surface + inward * .12f, false)) return true;
        inward = -inward; return room.IsPositionInRoom(surface + inward * .12f, false);
    }
    public static bool WithinPlane(MRUKAnchor anchor, Vector2 p, float margin)
    {
        if (!anchor.PlaneRect.HasValue) return false;
        var rect = anchor.PlaneRect.Value;
        if (p.x < rect.xMin + margin || p.x > rect.xMax - margin ||
            p.y < rect.yMin + margin || p.y > rect.yMax - margin) return false;
        if (anchor.PlaneBoundary2D == null || anchor.PlaneBoundary2D.Count < 3) return true;
        if (!anchor.IsPositionInBoundary(p)) return false;
        if (margin <= 0) return true;
        var boundary = anchor.PlaneBoundary2D;
        for (int i = 0; i < boundary.Count; i++)
        {
            var a = boundary[i]; var edge = boundary[(i + 1) % boundary.Count] - a;
            float t = edge.sqrMagnitude > .000001f ? Mathf.Clamp01(Vector2.Dot(p - a, edge) / edge.sqrMagnitude) : 0;
            if (Vector2.Distance(p, a + edge * t) < margin) return false;
        }
        return true;
    }
    public static bool HasApertureClearance(MRUKRoom room, Vector3 point, float radius)
    {
        if (!room) return false;
        foreach (var anchor in room.Anchors)
        {
            bool door = anchor.HasAnyLabel(MRUKAnchor.SceneLabels.DOOR_FRAME);
            if ((!door && !anchor.HasAnyLabel(MRUKAnchor.SceneLabels.WINDOW_FRAME)) || !anchor.PlaneRect.HasValue) continue;
            var p = anchor.transform.InverseTransformPoint(point); var rect = anchor.PlaneRect.Value;
            float margin = radius + .10f;
            if (Mathf.Abs(p.z) < radius + (door ? .35f : .12f) &&
                p.x > rect.xMin - margin && p.x < rect.xMax + margin &&
                p.y > rect.yMin - margin && p.y < rect.yMax + margin) return false;
        }
        return true;
    }
    public static bool Visible(MRUKRoom room, Vector3 eye, Vector3 point)
    {
        var ray = point - eye; float distance = ray.magnitude;
        return distance > .35f && !room.Raycast(new Ray(eye, ray / distance), Mathf.Max(0, distance - .035f), out _);
    }
    public static bool WallSensorSafe(MRUKRoom room, Vector3 eye, MRUKAnchor wall, Pose pose)
    {
        if (!room || !wall || !wall.PlaneRect.HasValue) return false;
        if (!TryGetFloorHeight(room, pose.position, out float floor) ||
            pose.position.y - floor < 1.19f || pose.position.y - floor > 1.51f) return false;
        var local = wall.transform.InverseTransformPoint(pose.position);
        if (Mathf.Abs(Mathf.Abs(local.z) - WallInset) > .025f || !WithinPlane(wall, new Vector2(local.x, local.y), EdgeMargin)) return false;
        var surface = wall.transform.TransformPoint(new Vector3(local.x, local.y, 0));
        if (!InwardNormal(room, wall, surface, out var normal) || Vector3.Dot(pose.rotation * Vector3.forward, normal) < .95f ||
            Vector3.Dot(pose.position - surface, normal) < .015f || Vector3.Dot(normal, (eye - pose.position).normalized) < .08f) return false;
        if (!room.IsPositionInRoom(pose.position) || !HasApertureClearance(room, pose.position, SensorRadius + .04f) ||
            room.IsPositionInSceneVolume(pose.position, SensorRadius + .04f)) return false;
        var tangent = Vector3.Cross(Vector3.up, normal).normalized;
        foreach (var offset in new[] { Vector3.zero, tangent * SensorRadius, -tangent * SensorRadius,
            Vector3.up * SensorRadius, Vector3.down * SensorRadius })
        {
            var p = pose.position + offset;
            if (!room.IsPositionInRoom(p) || room.IsPositionInSceneVolume(p, .04f) || !Visible(room, eye, p)) return false;
        }
        return true;
    }
    public static bool FreeClear(MRUKRoom room, Vector3 eye, Vector3 point, float radius)
    {
        if (!HasApertureClearance(room, point, radius) || room.IsPositionInSceneVolume(point, radius)) return false;
        foreach (var direction in Samples)
        {
            var p = point + direction * radius;
            if (!room.IsPositionInRoom(p) || room.IsPositionInSceneVolume(p, .03f) || !Visible(room, eye, p)) return false;
        }
        return true;
    }
    /// <summary>Independent regression checks; does not rely on LastPlacement metadata.</summary>
    public static bool ValidateLayout(MRUKRoom room, Vector3 eye, Pose[] poses, out string reason)
    {
        reason = "";
        if (!room || poses == null || poses.Length != 3) { reason = "Expected one center and exactly two anchors"; return false; }
        if (!FreeClear(room, eye, poses[0].position, CenterRadius) ||
            !FreeClear(room, eye, Guidance(poses[0]).position, MRGuidancePanel.WorldSize.magnitude * .5f + .03f))
        { reason = "Anomaly or guidance clearance"; return false; }
        var forward = Horizontal(-(poses[0].rotation * Vector3.forward)); var right = Vector3.Cross(Vector3.up, forward);
        for (int i = 1; i < 3; i++)
        {
            var p = poses[i].position;
            if (!TryGetFloorHeight(room, p, out float floor) || p.y - floor < 1.19f || p.y - floor > 1.51f)
            { reason = "Sensor height outside measured 1.2–1.5m range"; return false; }
            float side = Vector3.Dot(p - poses[0].position, right);
            if (i == 1 ? side > -.80f : side < .80f) { reason = "Expected one left and one right anchor"; return false; }
            bool attached = false;
            foreach (var wall in room.WallAnchors) if (WallSensorSafe(room, eye, wall, poses[i]) &&
                Vector3.Dot(poses[i].rotation * Vector3.forward, i==1?right:-right) >= .65f) { attached = true; break; }
            if (!attached) { reason = "Anchor requires a safe physical SIDE wall"; return false; }
            if (Vector3.Distance(p, poses[0].position) < 1.0f) { reason = "Sensor overlaps central composition"; return false; }
            for (int j = 1; j < i; j++) if (!Separated(p, poses[j].position))
            { reason = "Sensor separation"; return false; }
        }
        return true;
    }
#if UNITY_EDITOR
    public static Pose[] EditorTestWalls(Transform eye) => Composition(eye.position, eye.forward, 1.9f);
#endif
}
