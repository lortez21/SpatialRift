#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Meta.XR.MRUtilityKit;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Explicit Play-only MRUK geometry checks. No saved scene, asset or gameplay state writes.</summary>
public static class BetaRiftPlacementChecks
{
    public static int LastCheckCount { get; private set; }
    public static int LastFailureCount { get; private set; }
    public static string Summary { get; private set; }
    const string Prefabs = "Packages/com.meta.xr.mrutilitykit/Core/Rooms/Prefabs/";

    sealed class Fixture
    {
        public string name;
        public GameObject source;
        public bool fallback;
        public MRUKRoom room;
    }

    public static IEnumerator Run(Action<bool, string> check)
    {
        LastCheckCount = 0; LastFailureCount = 0; Summary = "Running";
        void Report(bool ok, string label)
        {
            LastCheckCount++; if (!ok) LastFailureCount++;
            check?.Invoke(ok, "MRUK geometry: " + label);
        }
        Report(Application.isPlaying, "explicit Play Mode fixture run");
        if (!Application.isPlaying) yield break;
        var reality = Object.FindFirstObjectByType<RealityShiftController>();
        var utility = reality ? reality.roomUtility : Object.FindFirstObjectByType<MRUK>(FindObjectsInactive.Include);
        Report(utility, "existing MRUK instance available; no second rig or utility created");
        if (!utility) yield break;
        // Refuse to destroy pre-existing loaded room data just to run an Editor test.
        Report(utility.Rooms.Count == 0, "room service has no pre-existing room data to overwrite");
        if (utility.Rooms.Count != 0) yield break;
        bool wasActive = utility.gameObject.activeSelf, cleanupSafe = false;
        var collection = new GameObject("EditorOnly_BetaRiftPlacementFixtures") { tag = "EditorOnly", hideFlags = HideFlags.DontSave };
        var probe = new GameObject("EditorOnly_BetaRiftPlacementProbe") { tag = "EditorOnly", hideFlags = HideFlags.DontSave };
        var fixtures = new List<Fixture>();
        try
        {
            string[] names = { "Bedroom/Bedroom00", "Other/OtherRoom09_LargeSpace", "Other/OtherRoom04_empty", "Other/OtherRoom04_empty" };
            for (int i = 0; i < names.Length; i++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + names[i] + ".prefab");
                Report(prefab, "SDK room prefab exists: " + names[i]);
                if (!prefab) yield break;
                var clone = Object.Instantiate(prefab, collection.transform);
                clone.name = "Fixture_" + i; clone.transform.position += new Vector3(100 + i * 70, 0, 100);
                foreach (var collider in clone.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                foreach (var renderer in clone.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
                bool fallback = i == names.Length - 1;
                if (fallback)
                {
                    // Deliberate negative fixture: every physical wall is a marked window area.
                    // No side wall is usable: reject placement rather than create floating anchors.
                    foreach (var wall in clone.GetComponentsInChildren<Transform>().Where(t => t.name == "WALL_FACE").ToArray())
                    {
                        var window = new GameObject("WINDOW_FRAME").transform;
                        window.SetParent(clone.transform, false); window.SetPositionAndRotation(wall.position, wall.rotation);
                        window.localScale = wall.localScale + new Vector3(.10f, .10f, 0);
                    }
                }
                fixtures.Add(new Fixture { name = names[i] + (fallback ? " [all-wall aperture exclusion variant]" : ""), source = clone, fallback = fallback });
            }
            utility.gameObject.SetActive(true); yield return null;
            // One collection / one discovery. Never clear rooms between active discovery callbacks.
            var load = utility.LoadSceneFromPrefab(collection, false);
            float deadline = Time.realtimeSinceStartup + 20;
            while (!load.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
            Report(load.IsCompleted, "native prefab discovery completed before timeout");
            if (!load.IsCompleted) yield break;
            Report(load.IsCompletedSuccessfully && load.Result == MRUK.LoadDeviceResult.Success,
                "native MRUK geometry loaded successfully" + (load.IsCompletedSuccessfully ? ": " + load.Result : ""));
            if (!load.IsCompletedSuccessfully || load.Result != MRUK.LoadDeviceResult.Success) yield break;
            yield return null; yield return null; yield return null;
            cleanupSafe = true;
            Report(utility.Rooms.Count == fixtures.Count, "all four isolated runtime fixtures loaded in one discovery");
            if (utility.Rooms.Count != fixtures.Count) yield break;
            var unmatched = new List<MRUKRoom>(utility.Rooms);
            foreach (var fixture in fixtures)
            {
                fixture.room = unmatched.OrderBy(r => (r.GetRoomBounds().center - fixture.source.transform.position).sqrMagnitude).First();
                unmatched.Remove(fixture.room);
                Report(fixture.room.FloorAnchors.Count > 0 && fixture.room.WallAnchors.Count > 0, "measured floor and walls: " + fixture.name);
            }
            bool foundDoorWalls = false, foundFallback = false;
            int accepted = 0, rejected = 0;
            foreach (var fixture in fixtures)
            {
                var room = fixture.room; var bounds = room.GetRoomBounds();
                Pose[] exemplar = null; MRUKAnchor exemplarDoor = null; MRUKAnchor[] exemplarWalls = null;
                Vector3 exemplarEye = default; bool useful = false;
                foreach (float x in new[] { 0f, -.25f, .25f })
                {
                    foreach (float z in new[] { 0f, -.25f, .25f })
                    {
                        var position = new Vector3(bounds.center.x + bounds.size.x * x, bounds.center.y, bounds.center.z + bounds.size.z * z);
                        if (!PhaseRoomPlacement.TryGetFloorHeight(room, position, out float floor)) continue;
                        position.y = floor + 1.65f;
                        if (!room.IsPositionInRoom(position) || room.IsPositionInSceneVolume(position, .15f)) continue;
                        probe.transform.position = position;
                        for (int yaw = 0; yaw < 8; yaw++)
                        {
                            probe.transform.rotation = Quaternion.Euler(0, yaw * 45, 0);
                            Pose[] poses;
                            bool placed = fixture.fallback ? PhaseRoomPlacement.TryDirection(room, probe.transform, probe.transform.forward, out poses) :
                                PhaseRoomPlacement.TryPlace(room, probe.transform, out poses);
                            if (!placed) { rejected++; continue; }
                            accepted++;
                            Report(PhaseRoomPlacement.ValidateLayout(room, position, poses, out string reason), "accepted composition validates: " + fixture.name + " / " + reason);
                            if (exemplar == null || (!fixture.fallback && PhaseRoomPlacement.LastDoor && PhaseRoomPlacement.LastWallSensorCount == 2))
                            {
                                exemplar = poses; exemplarEye = position; exemplarDoor = PhaseRoomPlacement.LastDoor;
                                exemplarWalls = PhaseRoomPlacement.LastSensorWalls.ToArray();
                            }
                            useful = !fixture.fallback && PhaseRoomPlacement.LastWallSensorCount == 2;
                            if (useful) break;
                        }
                        yield return null;
                        if (useful) break;
                    }
                    if (useful) break;
                }
                if(fixture.fallback)
                {
                    foundFallback=exemplar==null;
                    Report(foundFallback,"all side walls excluded: reject layout instead of floating front-wall cluster");
                    continue;
                }
                Report(exemplar != null, "at least one safe layout in " + fixture.name);
                if (exemplar == null) continue;
                VerifyGeometry(room, exemplarEye, exemplar, exemplarWalls, Report);
                VerifyInvalidLayouts(room, exemplarEye, exemplar, Report);
                probe.transform.position = exemplarEye;
                if (exemplarDoor && exemplarWalls.All(w => w))
                {
                    foundDoorWalls = true;
                    var toDoor = PhaseRoomPlacement.Horizontal(exemplarDoor.GetAnchorCenter() - exemplarEye);
                    probe.transform.rotation = Quaternion.LookRotation(-toDoor);
                    bool behind = PhaseRoomPlacement.TryPlace(room, probe.transform, out var behindPoses);
                    Report(Vector3.Dot(probe.transform.forward, toDoor) < -.999f && behind && PhaseRoomPlacement.LastDoor == exemplarDoor,
                        "semantic door is still chosen when behind current head direction");
                    Report(behind && SamePoses(exemplar, behindPoses), "door-relative composition is stable when looking away");
                    bool stable = true;
                    for (int yaw = 0; yaw < 8; yaw++)
                    {
                        probe.transform.rotation = Quaternion.Euler(0, yaw * 45, 0);
                        stable &= PhaseRoomPlacement.TryPlace(room, probe.transform, out var repeated) && SamePoses(exemplar, repeated);
                        yield return null;
                    }
                    Report(stable, "all eight head yaws preserve semantic doorway composition");
                    var local = exemplarDoor.transform.InverseTransformPoint(exemplar[0].position);
                    Report(Mathf.Abs(local.z) >= .80f, "anomaly remains indoors away from the doorway plane");
                    Report(!PhaseRoomPlacement.HasApertureClearance(room, exemplarDoor.GetAnchorCenter(), .20f), "door opening itself is rejected as a target");
                }
                probe.transform.position = bounds.max + Vector3.one * 10;
                Report(!PhaseRoomPlacement.TryPlace(room, probe.transform, out _) && !PhaseRoomPlacement.TryDirection(room, probe.transform, Vector3.forward, out _),
                    "player outside room is rejected: " + fixture.name);
                Debug.Log($"[BetaRiftPlacement] FIXTURE {fixture.name}; exemplarDoor={exemplarDoor}; walls={exemplarWalls.Count(w => w)}; bounds={bounds}");
            }
            Report(foundDoorWalls, "SDK fixtures exercise real DOOR_FRAME plus two physical SIDE wall targets");
            Report(foundFallback, "SDK exclusion fixture cannot spawn unsafe or floating anchors");
            Summary = $"{LastCheckCount} geometry checks, {LastFailureCount} failures; {accepted} accepted candidate layouts, {rejected} safely rejected; four SDK-derived rooms, one discovery.";
            Debug.Log("[BetaRiftPlacement] COMPLETE " + Summary);
        }
        finally
        {
            PhaseRoomPlacement.ResetDiagnostics();
            if (cleanupSafe)
            {
                utility.ClearScene();
                utility.gameObject.SetActive(wasActive);
            }
            // On timeout, do not clear/deactivate a native discovery still in flight. Stop Play to dispose it.
            else if (utility && utility.Rooms.Count == 0) Debug.LogWarning("[BetaRiftPlacement] Fixture did not reach safe discovery completion; no ClearScene was issued.");
            if (collection) Object.Destroy(collection);
            if (probe) Object.Destroy(probe);
        }
        yield return null;
    }

    static bool SamePoses(Pose[] a, Pose[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
            if (Vector3.Distance(a[i].position, b[i].position) > .002f || Quaternion.Angle(a[i].rotation, b[i].rotation) > .05f) return false;
        return true;
    }
    static void VerifyGeometry(MRUKRoom room, Vector3 eye, Pose[] poses, MRUKAnchor[] walls, Action<bool, string> report)
    {
        var forward = PhaseRoomPlacement.Horizontal(-(poses[0].rotation * Vector3.forward));
        var right = Vector3.Cross(Vector3.up, forward);
        report(poses.Length==3 && Vector3.Dot(poses[1].position - poses[0].position, right) <= -.799f &&
            Vector3.Dot(poses[2].position - poses[0].position, right) >= .799f, "exactly one center, one left and one right anchor");
        report(Vector3.Dot(poses[1].rotation*Vector3.forward,right)>.649f&&Vector3.Dot(poses[2].rotation*Vector3.forward,-right)>.649f,
            "independent wall normals prove opposite SIDE walls, not two points on the front wall");
        for (int i = 1; i < 3; i++)
        {
            bool floorHit = room.Raycast(new Ray(poses[i].position + Vector3.up * .1f, Vector3.down), 4,
                new LabelFilter(MRUKAnchor.SceneLabels.FLOOR), out var hit);
            float height = poses[i].position.y - hit.point.y;
            report(floorHit && height >= 1.19f && height <= 1.51f, "sensor " + i + " floor height independently checked by MRUK floor ray");
            report(PhaseRoomPlacement.HasApertureClearance(room, poses[i].position, .24f), "sensor " + i + " avoids door/window aperture");
            report(!room.IsPositionInSceneVolume(poses[i].position, .23f), "sensor " + i + " does not intersect annotated furniture");
            if (walls[i - 1])
            {
                var wall = walls[i - 1]; var local = wall.transform.InverseTransformPoint(poses[i].position);
                report(room.WallAnchors.Contains(wall) && Mathf.Abs(Mathf.Abs(local.z) - PhaseRoomPlacement.WallInset) < .025f,
                    "sensor " + i + " has actual physical wall provenance and inset");
                report(PhaseRoomPlacement.WallSensorSafe(room, eye, wall, poses[i]), "sensor " + i + " wall contour, inward facing and visibility valid");
            }
        }
        report(Vector3.Distance(poses[1].position, poses[2].position) >= 1.59f,
            "two opposite target hit regions are separated");
    }
    static void VerifyInvalidLayouts(MRUKRoom room, Vector3 eye, Pose[] valid, Action<bool, string> report)
    {
        report(!PhaseRoomPlacement.ValidateLayout(room, eye, null, out _), "null layout rejected");
        report(!PhaseRoomPlacement.ValidateLayout(room, eye, valid.Concat(new[]{valid[2]}).ToArray(), out _),"third side anchor is rejected by layout contract");
        var wrong = (Pose[])valid.Clone(); wrong[2] = wrong[1];
        report(!PhaseRoomPlacement.ValidateLayout(room, eye, wrong, out _), "duplicate/overlapping targets rejected");
        wrong = (Pose[])valid.Clone(); (wrong[1], wrong[2]) = (wrong[2], wrong[1]);
        report(!PhaseRoomPlacement.ValidateLayout(room, eye, wrong, out _), "swapped left/right order rejected");
        wrong = (Pose[])valid.Clone(); wrong[1].position -= Vector3.up;
        report(!PhaseRoomPlacement.ValidateLayout(room, eye, wrong, out _), "floor-level target rejected");
        wrong = (Pose[])valid.Clone(); wrong[0].position = room.GetRoomBounds().max + Vector3.one * 5;
        report(!PhaseRoomPlacement.ValidateLayout(room, eye, wrong, out _), "anomaly outside room rejected");
    }
}
#endif
