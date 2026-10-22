using Meta.XR.MRUtilityKit;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Safe layout of the red Reality workshop in the measured room: prefer the assembly station 0.85–1.0 m in front of the
/// player, but retain the original 1.15–1.4 m safe bays when nearer positions collide with furniture. Near/far controls
/// remain usable at either distance. Core transfer uses a retractable tabletop module,
/// with a narrow three-tier rack carrying ten loose parts behind the worktop. Rack/bench bodies, supports and part
/// envelopes must fit the measured room. Never moves MRUK anchors, the room, the camera or the XR Origin.
/// </summary>
public static class RedWorkshopPlacement
{
    public const int HomeCount = 10;
    public const float StationDistanceMin = .85f, StationDistanceMax = 1.4f;
    // Distance is a preference, NOT a clearance rule. Removing the old distances broke previously valid rooms.
    static readonly float[] StationDistances = { .9f, StationDistanceMin, .95f, 1.0f, 1.05f, 1.1f, 1.15f, 1.20f, 1.25f, 1.30f, 1.35f, StationDistanceMax };
    static readonly float[] StationYaws = { 0f, 15f, -15f, 30f, -30f, 45f, -45f };
    // Second pass: finer positions, with furniture orientation independent of the direction to its centre.
    // Still in front of the player and still <=1.4m away: this is not teleportation or a room-scale relocation.
    static readonly float[] SearchBearings = { 0f, 7.5f, -7.5f, 15f, -15f, 22.5f, -22.5f, 30f, -30f,
        37.5f, -37.5f, 45f, -45f, 52.5f, -52.5f, 60f, -60f };
    static readonly float[] FacingOffsets = { 0f, 15f, -15f, 30f, -30f };
    // Local to the tabletop module (0,0.86,-0.47), not floor-level side pedestals.
    public static readonly Vector3[] WingLocal = { new Vector3(-.26f,0,.015f), new Vector3(0,0,.10f), new Vector3(.26f,0,.015f) };
    // Same ordering as RedWorkshop.RoamingOrder. Parts remain parented to the workshop root, not to this furniture.
    // The ring envelope includes BOTH two-hand grips; neighbouring cartridges do not occupy that reach space.
    static readonly Vector3[] StorageHomes =
    {
        new Vector3(-.33f,1.76f,.45f),new Vector3(-.36f,1.50f,.36f),
        new Vector3(-.40f,1.21f,.23f),new Vector3(-.13f,1.21f,.23f),new Vector3(.13f,1.21f,.23f),
        new Vector3(.20f,1.76f,.45f),new Vector3(.17f,1.50f,.36f),new Vector3(.40f,1.21f,.23f),
        new Vector3(-.07f,1.50f,.36f),new Vector3(.38f,1.50f,.36f)
    };
    static readonly Bounds[] StoragePartBounds =
    {
        new Bounds(new Vector3(0,.005f,0), new Vector3(.32f,.13f,.32f)),
        new Bounds(Vector3.zero, new Vector3(.23f,.16f,.23f)),
        new Bounds(Vector3.zero, new Vector3(.14f,.21f,.13f)),
        new Bounds(new Vector3(.015f,.02f,0), new Vector3(.17f,.26f,.14f)),
        new Bounds(new Vector3(0,.035f,0), new Vector3(.13f,.29f,.13f)),
        new Bounds(Vector3.zero, new Vector3(.52f,.10f,.43f)),
        new Bounds(Vector3.zero, new Vector3(.14f,.10f,.14f)),
        new Bounds(Vector3.zero, new Vector3(.11f,.20f,.11f)),
        new Bounds(Vector3.zero, new Vector3(.24f,.21f,.19f)),
        new Bounds(new Vector3(0,.03f,0), new Vector3(.20f,.15f,.11f))
    };
    public static Vector3 StorageHomeLocal(int index) => StorageHomes[index];
    public static Bounds StoragePartEnvelope(int index)
    {
        var b = StoragePartBounds[index]; b.center += StorageHomes[index]; return b;
    }
    // Includes the raised status display, shelf edges, rear feet and the entire space behind the worktop.
    public static Bounds StorageEnvelope => new Bounds(new Vector3(0,1.15f,.50f),new Vector3(1.14f,2.30f,.57f));
    public static Bounds TransferEnvelope => new Bounds(new Vector3(0,.94f,-.47f),new Vector3(1.06f,.68f,.48f));
    public static Bounds TransferHandEnvelope => new Bounds(new Vector3(0,1.24f,-.34f),new Vector3(1.22f,.62f,.82f));
    public static string LastPlacement { get; private set; } = "none";
    static string lastRejection;

    public struct Layout
    {
        public Pose station;   // floor point under the station centre; +Z points away from the player
        public int side;       // compatibility: compact tabletop layout always uses +1
        public Vector3[] homes;
        public float floor;
    }

    public static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude < 1e-6f ? Vector3.forward : v.normalized; }

    public static bool TryRoom(MRUKRoom room, Transform eye, Vector3 forward, out Layout layout)
    {
        layout = default;
        if (!PhaseRoomPlacement.HasRoom(room, eye)) { LastPlacement = "missing measured floor/walls or player outside room"; return false; }
        var f0 = Flat(forward); var e = eye.position;
        // Align to measured walls as well as gaze. In a narrow aisle even a few degrees of
        // accidental head yaw used to rotate the entire bench into a bed.
        var roomYaws = new List<float>();
        foreach(var wall in room.WallAnchors)
        {
            if(!wall)continue;
            foreach(float sign in new[]{1f,-1f})
            {
                var normal=wall.transform.forward*sign; normal.y=0;
                if(normal.sqrMagnitude<.01f)continue;
                float yaw=Vector3.SignedAngle(f0,normal.normalized,Vector3.up);
                if(Mathf.Abs(yaw)<=75f && !roomYaws.Exists(v=>Mathf.Abs(Mathf.DeltaAngle(v,yaw))<1f))roomYaws.Add(yaw);
            }
        }
        roomYaws.Sort((a,b)=>Mathf.Abs(a).CompareTo(Mathf.Abs(b)));
        var rejections = new Dictionary<string, int>(); int attempts = 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        void RecordRejection()
        {
            var reason = lastRejection ?? "unspecified clearance";
            rejections.TryGetValue(reason, out int count); rejections[reason] = count + 1;
        }
        bool TryCandidate(float dist, float bearing, float facingOffset, out Layout result)
        {
            result = default;
            var direction = Quaternion.Euler(0, bearing, 0) * f0;
            var p = e + direction * dist;
            if (!PhaseRoomPlacement.TryGetFloorHeight(room, p, out float floor))
            { attempts++; lastRejection = "no measured floor under candidate"; RecordRejection(); return false; }
            var f = Quaternion.Euler(0, facingOffset, 0) * direction;
            var station = new Pose(new Vector3(p.x, floor, p.z), Quaternion.LookRotation(f, Vector3.up));
            for (int side = 1; side >= 1; side -= 2)
                {
                    attempts++; lastRejection = null;
                    if (!StationClear(room, e, station, side)) { RecordRejection(); continue; }
                    bool homesClear = true;
                    for (int i = 0; i < HomeCount; i++)
                        if (!HomeClear(room, e, station, i)) { homesClear = false; break; }
                    if (!homesClear) { RecordRejection(); continue; }
                    result = new Layout { station = station, side = side, homes = Homes(station), floor = floor };
                    LastPlacement = $"room v4 reach-first tabletop: bearing {bearing:F1} facing offset {facingOffset:F1} dist {dist:F2}; checked {attempts} candidates; {watch.ElapsedMilliseconds} ms";
                    return true;
                }
            return false;
        }
        // Exhaust close safe compositions before considering a distant bay. Previously a
        // 1.4m radial candidate won before the 0.9m independent-facing pass was even tested.
        foreach (float dist in StationDistances)
        {
            foreach (float yaw in StationYaws)
                if (TryCandidate(dist, yaw, 0, out layout)) return true;
            foreach(float yaw in roomYaws)
                for(int step=0;step<=24;step++)
                {
                    float bearing=(step==0?0:((step+1)/2)*5f*(step%2==1?1:-1));
                    float offset=Mathf.DeltaAngle(bearing,yaw);
                    if(Mathf.Abs(offset)<=60f && TryCandidate(dist,bearing,offset,out layout))return true;
                }
            foreach (float bearing in SearchBearings)
                foreach (float offset in FacingOffsets)
                {
                    if (offset == 0 && System.Array.IndexOf(StationYaws, bearing) >= 0) continue;
                    if (TryCandidate(dist, bearing, offset, out layout)) return true;
                }
        }
        var detail = new StringBuilder($"room v4 reach-first tabletop: no safe composition after {attempts} candidates; {watch.ElapsedMilliseconds} ms; ");
        foreach (var rejected in rejections) detail.Append(rejected.Key).Append(" x").Append(rejected.Value).Append("; ");
        LastPlacement = detail.ToString(); return false;
    }

    static bool Reject(string reason) { lastRejection = reason; return false; }
    static bool RejectZone(string zone) => Reject(zone + ": " + lastRejection);

    static bool StationClear(MRUKRoom room, Vector3 eye, Pose st, int side)
    {
        // Check complete furniture volumes first, including supports below the worktop. A clear tabletop alone
        // does not authorize placing the legs or rack through a real chair, cabinet, low shelf or doorway.
        if (!RoomBoxClear(room, st, new Bounds(new Vector3(0,.45f,0),new Vector3(1.18f,.90f,.62f)))) return RejectZone("bench");
        if (!RoomBoxClear(room, st, TransferEnvelope)) return RejectZone("tabletop module / travel");
        if (!RoomBoxClear(room, st, TransferHandEnvelope)) return RejectZone("core carrier / hand clearance");
        // Also covers the diagnostic crank's pickup volume, which projects past the body when rotated.
        if (!RoomBoxClear(room, st, new Bounds(new Vector3(0,1.24f,-.08f),new Vector3(1.24f,.90f,.62f)))) return RejectZone("equipment / lid sweep");
        if (!RoomBoxClear(room, st, StorageEnvelope)) return RejectZone("rack");
        // Table footprint (1.1 × 0.55 m), its top and the space the player uses in front of it.
        foreach (var l in new[] { new Vector3(0, .9f, 0), new Vector3(-.5f, .9f, -.22f), new Vector3(.5f, .9f, -.22f), new Vector3(-.5f, .9f, .25f), new Vector3(.5f, .9f, .25f), new Vector3(0, 1.25f, .1f) })
            if (!PhaseRoomPlacement.FreeClear(room, eye, st.position + st.rotation * l, .2f)) return Reject("worktop clearance/visibility");
        foreach (var w in WingLocal)
        {
            var l = new Vector3(w.x,1.03f,w.z-.47f);
            if (!PhaseRoomPlacement.FreeClear(room, eye, st.position + st.rotation * l, .16f)) return Reject("tabletop checkpoint clearance/visibility");
        }
        return true;
    }

    static bool HomeClear(MRUKRoom room, Vector3 eye, Pose station, int index)
    {
        var envelope = StoragePartEnvelope(index);
        if (envelope.min.y < .58f || envelope.max.y > 1.94f) return Reject("part height " + index);
        if (!RoomBoxClear(room, station, envelope)) return RejectZone("part " + index);
        // The bay stays available to the existing near/far grab system; physical geometry cannot hide it.
        return PhaseRoomPlacement.Visible(room, eye, station.position + station.rotation * StorageHomes[index]) || Reject("part visibility " + index);
    }

    /// <summary>Room test for a complete oriented box, including its unsampled interior.</summary>
    static bool RoomBoxClear(MRUKRoom room, Pose station, Bounds local)
    {
        if (!room) return Reject("no room");
        var stationToWorld = Matrix4x4.TRS(station.position, station.rotation, Vector3.one);
        foreach (var anchor in room.Anchors)
        {
            if (!anchor) continue;
            bool aperture = anchor.PlaneRect.HasValue && anchor.HasAnyLabel(MRUKAnchor.SceneLabels.DOOR_FRAME | MRUKAnchor.SceneLabels.WINDOW_FRAME);
            if (!anchor.VolumeBounds.HasValue && !aperture) continue;
            var stationToAnchor = anchor.transform.worldToLocalMatrix * stationToWorld;
            if (anchor.VolumeBounds.HasValue)
            {
                var obstacle = anchor.VolumeBounds.Value; obstacle.Expand(.06f);
                if (BoxesIntersect(local, stationToAnchor, obstacle)) return Reject("real volume " + anchor.Label);
            }
            if (aperture)
            {
                var r = anchor.PlaneRect.Value;
                float depth = anchor.HasAnyLabel(MRUKAnchor.SceneLabels.DOOR_FRAME) ? .70f : .24f;
                var opening = new Bounds(new Vector3(r.center.x, r.center.y, 0), new Vector3(r.width + .20f, r.height + .20f, depth));
                if (BoxesIntersect(local, stationToAnchor, opening)) return Reject("aperture " + anchor.Label);
            }
        }
        // Sample the footprint throughout its area, not only the corners: room floor polygons can be concave.
        // Feet may touch the measured floor; all sampled points are at least 2 cm above it.
        int nx = Mathf.Max(1, Mathf.CeilToInt(local.size.x / .15f));
        int nz = Mathf.Max(1, Mathf.CeilToInt(local.size.z / .15f));
        for (int x = 0; x <= nx; x++)
            for (int z = 0; z <= nz; z++)
                for (int y = 0; y < 3; y++)
                {
                    var p = new Vector3(Mathf.Lerp(local.min.x, local.max.x, x / (float)nx),
                        Mathf.Max(.02f, Mathf.Lerp(local.min.y, local.max.y, y * .5f)),
                        Mathf.Lerp(local.min.z, local.max.z, z / (float)nz));
                    if (!room.IsPositionInRoom(station.position + station.rotation * p)) return Reject("outside room footprint/height");
                }
        return true;
    }

    // Full separating-axis test: 3 face normals from each box and 9 edge cross products.
    // Projecting a rotated box to an AABB alone only tests the obstacle's axes and falsely blocks corner gaps.
    // Half-edges preserve non-uniform scale/reflections in MRUK transforms; cross-product face normals also
    // handle affine shear. No per-pair arrays/allocations, and the existing 3cm furniture margin stays intact.
    static bool BoxesIntersect(Bounds local, Matrix4x4 localToObstacle, Bounds obstacle)
    {
        var c = localToObstacle.MultiplyPoint3x4(local.center) - obstacle.center;
        var x = localToObstacle.MultiplyVector(new Vector3(local.extents.x, 0, 0));
        var y = localToObstacle.MultiplyVector(new Vector3(0, local.extents.y, 0));
        var z = localToObstacle.MultiplyVector(new Vector3(0, 0, local.extents.z));
        var e = obstacle.extents;
        if (x.sqrMagnitude < 1e-12f || y.sqrMagnitude < 1e-12f || z.sqrMagnitude < 1e-12f) return true;
        bool Separated(Vector3 axis)
        {
            float length = axis.magnitude;
            if (length < 1e-7f) return false;
            axis /= length;
            float reach = Mathf.Abs(Vector3.Dot(x, axis)) + Mathf.Abs(Vector3.Dot(y, axis)) + Mathf.Abs(Vector3.Dot(z, axis))
                + e.x * Mathf.Abs(axis.x) + e.y * Mathf.Abs(axis.y) + e.z * Mathf.Abs(axis.z);
            return Mathf.Abs(Vector3.Dot(c, axis)) > reach + .00001f;
        }
        if (Separated(Vector3.right) || Separated(Vector3.up) || Separated(Vector3.forward)) return false;
        if (Separated(Vector3.Cross(y, z)) || Separated(Vector3.Cross(z, x)) || Separated(Vector3.Cross(x, y))) return false;
        if (Separated(Vector3.Cross(x, Vector3.right)) || Separated(Vector3.Cross(x, Vector3.up)) || Separated(Vector3.Cross(x, Vector3.forward))) return false;
        if (Separated(Vector3.Cross(y, Vector3.right)) || Separated(Vector3.Cross(y, Vector3.up)) || Separated(Vector3.Cross(y, Vector3.forward))) return false;
        if (Separated(Vector3.Cross(z, Vector3.right)) || Separated(Vector3.Cross(z, Vector3.up)) || Separated(Vector3.Cross(z, Vector3.forward))) return false;
        return true;
    }

    static Vector3[] Homes(Pose station)
    {
        var result = new Vector3[HomeCount];
        for (int i = 0; i < result.Length; i++) result[i] = station.position + station.rotation * StorageHomes[i];
        return result;
    }

    /// <summary>Fallback composition (Editor preview / no MRUK): same rules without room tests.</summary>
    public static Layout Fallback(Transform eye, Vector3 forward)
    {
        var e = eye.position; var f = Flat(forward); float floor = e.y - 1.62f;
        var p = e + f * .9f;
        var station = new Pose(new Vector3(p.x, floor, p.z), Quaternion.LookRotation(f, Vector3.up));
        var homes = Homes(station);
        LastPlacement = "fallback compact tabletop (no measured room)";
        return new Layout { station = station, side = 1, homes = homes, floor = floor };
    }

    public static bool TryDirection(MRUKRoom room, Transform eye, Vector3 direction, out Layout layout) => TryRoom(room, eye, direction, out layout);
}
