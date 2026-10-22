#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Cycle 3 stages 3–6 scene integration (idempotent, additive, reversible from the AuditBackups copy).
/// Adds components to Cycle3_CapsuleLogic (outside LabRoot), the operator monitor display on Computer_3, the release
/// button hit area, lights, the containment door (copy of the corridor door; the frame-only object is archived, not
/// deleted), the red shard (copy of the purple one), its flight route, the top portal socket reaction and Crack_Red.
/// Never touches the XR rig, cycles 1–2 logic, the menu, room setup, third-party assets or the window.
/// </summary>
public static class Cycle3Stage3Setup
{
    public const string ScenePath = "Assets/_Project/Scenes/Maingame_MR.unity";
    public const string MatDir = "Assets/_Project/Cycle3/Materials/Stage3";
    const string InstallationPath = "LabRoot/Sector3_CapsuleSector (cycle 3 layout)/ContainmentRoom_Cycle3/CapsuleInstallation_Vertical_C_Blockout";
    static readonly Color Red = new Color(1f, .16f, .08f, 1f);
    static StringBuilder log;

    public static string Apply(string args)
    {
        if (Application.isPlaying) return "REFUSED: stop Play Mode first.";
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath) return "REFUSED: open " + ScenePath;
        if (scene.isDirty && (args ?? "").Trim() != "force") return "REFUSED: scene has unsaved changes (pass 'force' to continue).";
        log = new StringBuilder("Cycle3Stage3Setup " + DateTime.Now.ToString("HH:mm:ss") + "\n");
        try
        {
            var labRoot = Root("LabRoot"); var logic = Root("Cycle3_CapsuleLogic"); var purpleSys = Root("Puzzle2_Purple_System");
            if (!labRoot || !logic || !purpleSys) return "REFUSED: LabRoot / Cycle3_CapsuleLogic / Puzzle2_Purple_System missing.";
            var installation = SpatialRiftBridgeCommands.C3Find(InstallationPath);
            var view = installation ? installation.GetComponent<CapsuleStateView>() : null;
            var capsule = logic.GetComponent<CapsuleStateController>();
            var reality = Find<RealityShiftController>();
            var portal = Find<PortalProgressController>();
            var progress = purpleSys.GetComponent<GameProgress>();
            var purpleShard = UnityEngine.Object.FindObjectsByType<PhaseShardSequence>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(s => s.Id == PortalProgressController.ShardId.Purple);
            if (!view || !capsule || !reality || !portal || !progress || !purpleShard) return "REFUSED: missing installation/view/controller/reality/portal/progress/purple shard.";
            var notice = purpleSys.GetComponent<PhaseNoticePresenter>();

            var mats = Materials();
            var kit = Add<RedKit>(logic);
            kit.metal = mats["metal"]; kit.darkMetal = mats["darkMetal"]; kit.redPaint = mats["redPaint"]; kit.rubber = mats["rubber"]; kit.charred = mats["charred"];
            kit.energy = mats["energy"]; kit.whiteEnergy = mats["whiteEnergy"]; kit.glass = mats["glass"]; kit.crystal = mats["crystal"]; kit.outline = mats["outline"];
            kit.particle = mats["particle"]; kit.smoke = mats["smoke"]; kit.panelGlass = mats["panelGlass"];
            kit.font = AssetByName<TMP_FontAsset>("Exo 2 Medium Italic SDF");
            var sfx = Add<RedAudio>(logic);
            var workshop = Add<RedWorkshop>(logic); workshop.kit = kit; workshop.sfx = sfx;

            var monitor = SetupMonitor(labRoot.transform, logic, kit, sfx, capsule, reality);
            var presenter = SetupPresenter(logic, installation.transform, view, capsule, reality, kit, sfx, mats);
            var access = SetupAccess(labRoot.transform, logic, capsule, reality, sfx, view, mats);
            var redShard = SetupShardAndPortal(logic, installation.transform, view, purpleShard, portal, access, mats);
            RestructureColliders(installation.transform, view);
            FinishMaterials(installation.transform);

            var director = Add<RedCycleDirector>(logic);
            director.progress = progress; director.capsule = capsule; director.reality = reality; director.portal = portal; director.workshop = workshop;
            director.monitor = monitor; director.presenter = presenter; director.access = access; director.redShard = redShard; director.sfx = sfx;
            director.phaseParticleMaterial = mats["phaseParticles"];
            EditorUtility.SetDirty(director);
            foreach (var c in logic.GetComponents<MonoBehaviour>()) EditorUtility.SetDirty(c);

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene);
            log.AppendLine("scene saved: " + saved);
            return log.ToString();
        }
        catch (Exception e) { return log + "\nEXCEPTION " + e; }
    }

    // ---------------- monitor (stage 4) ----------------
    const string DisplayName = "C3_MonitorDisplay (Stage 4, runtime UI)";
    static CapsuleMonitor SetupMonitor(Transform labRoot, GameObject logic, RedKit kit, RedAudio sfx, CapsuleStateController capsule, RealityShiftController reality)
    {
        // The operator computer in the control room (another "Computer_3" exists in the hall furniture).
        var operatorPoint = new Vector3(-0.47f, 1.15f, 9.06f);
        var computers = labRoot.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Computer_3").OrderBy(t => Vector3.Distance(t.position, operatorPoint)).ToArray();
        var computer = computers.FirstOrDefault(t => Vector3.Distance(t.position, operatorPoint) < 1.5f);
        foreach (var other in computers) if (other != computer) { var stray = other.Find(DisplayName); if (stray) { UnityEngine.Object.DestroyImmediate(stray.gameObject); log.AppendLine("removed a display created by an earlier run on the wrong computer: " + Path(other)); } }
        if (!computer) { log.AppendLine("WARN control-room Computer_3 not found near " + operatorPoint + " — monitor not created"); return null; }
        var loadScreen = computer.Find("Load_Screen");
        // Screen rectangle from the boot screen sprite (computer-local), fallback to the mesh proportions.
        Vector3 center = new Vector3(0, .39f, .05f); Vector2 size = new Vector2(.66f, .46f);
        var screen = loadScreen ? loadScreen.Find("Screen") : null;
        var sr = screen ? screen.GetComponent<SpriteRenderer>() : null;
        if (sr && sr.sprite)
        {
            var lb = sr.sprite.bounds; var sz = Vector3.Scale(lb.size, screen.localScale);
            center = computer.InverseTransformPoint(screen.TransformPoint(lb.center)) + Vector3.forward * .008f;
            size = new Vector2(Mathf.Clamp(Mathf.Abs(sz.x) * .96f, .45f, .8f), Mathf.Clamp(Mathf.Abs(sz.y) * .96f, .3f, .55f));
        }
        var display = Child(computer, DisplayName);
        display.localPosition = center; display.localRotation = Quaternion.Euler(0, 180, 0); display.localScale = Vector3.one;
        // The computer box collider must not sit in front of the display (it would block the slider rays).
        var box = computer.GetComponent<BoxCollider>();
        if (box)
        {
            float front = box.center.z + box.size.z * .5f, limit = center.z - .03f;
            if (front > limit)
            {
                log.AppendLine($"Computer_3 BoxCollider shortened: center {box.center} size {box.size} → front at z {limit:F3} (was {front:F3})");
                float back = box.center.z - box.size.z * .5f;
                box.size = new Vector3(box.size.x, box.size.y, Mathf.Max(.02f, limit - back));
                box.center = new Vector3(box.center.x, box.center.y, (limit + back) * .5f);
                EditorUtility.SetDirty(box);
            }
        }
        var monitor = Add<CapsuleMonitor>(logic);
        monitor.kit = kit; monitor.sfx = sfx; monitor.capsule = capsule; monitor.reality = reality; monitor.displayRoot = display;
        monitor.hideWhileActive = loadScreen ? loadScreen.gameObject : null; monitor.size = size;
        EditorUtility.SetDirty(monitor);
        log.AppendLine($"monitor display on {Path(computer)} local {center} size {size}");
        return monitor;
    }

    // ---------------- capsule presenter (stage 5) ----------------
    static CapsuleLabPresenter SetupPresenter(GameObject logic, Transform inst, CapsuleStateView view, CapsuleStateController capsule, RealityShiftController reality, RedKit kit, RedAudio sfx, Dictionary<string, Material> mats)
    {
        var p = Add<CapsuleLabPresenter>(logic);
        p.capsule = capsule; p.view = view; p.reality = reality; p.kit = kit; p.sfx = sfx; p.installation = inst;
        p.shardAnchor = inst.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("ShardAnchor"));
        p.glassRenderers = view.carriage.GetComponentsInChildren<Renderer>(true).Where(r => r.name.Contains("Glass")).ToArray();
        p.lockLamps = Enumerable.Range(1, 3).Select(i => Deep(inst, "Lock_" + i + "_StatusLamp")).Select(t => t ? t.GetComponent<Renderer>() : null).ToArray();
        var beacon = Deep(inst, "StatusBeacon_Header_Front"); p.statusBeacon = beacon ? beacon.GetComponent<Renderer>() : null;
        // vent tips: sideways + down from each valve
        var valves = inst.Cast<Transform>().SelectMany(t => t.GetComponentsInChildren<Transform>(true)).FirstOrDefault(t => t.name.StartsWith("ColdSmokeValves"));
        var tips = new List<Transform>();
        if (valves)
        {
            var group = Child(valves, "VentTips (Stage 5)");
            foreach (Transform v in valves)
            {
                if (!v.name.StartsWith("Valve_")) continue;
                var r = v.GetComponent<Renderer>(); var at = r ? r.bounds.center : v.position;
                var outward = at - inst.position; outward.y = 0; outward = outward.sqrMagnitude > 1e-4f ? outward.normalized : Vector3.left;
                var dir = v.name.Contains("Header") ? (Vector3.down + outward * .35f).normalized : (outward + Vector3.down * .45f).normalized;
                var tip = Child(group, "VentTip_" + v.name);
                tip.position = at + dir * .04f; tip.rotation = Quaternion.FromToRotation(Vector3.up, dir);
                tips.Add(tip);
            }
        }
        p.smokeVents = tips.ToArray();
        // interior light (fixed, inside the shell)
        var lightT = Child(inst, "C3_CapsuleInteriorLight (Stage 5)");
        lightT.position = inst.position + new Vector3(0, 1.98f, 0);
        var light = Get<Light>(lightT.gameObject);
        light.type = LightType.Point; light.range = 1.5f; light.intensity = 0; light.color = Red; light.shadows = LightShadows.None;
        p.interiorLight = light;
        // release button: separate XR hit area (the Stage 2 cap renderer stays non-interactive)
        var post = inst.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("ReleasePost"));
        var cap = post ? post.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("ReleaseButton")) : null;
        p.releaseButton = cap;
        if (post && cap)
        {
            var hit = Child(post, "ReleaseButton_HitArea (Stage 5, Trigger hold)");
            hit.position = cap.position + cap.up * .045f; hit.rotation = cap.rotation; hit.localScale = Vector3.one;
            bool was = hit.gameObject.activeSelf; hit.gameObject.SetActive(false);
            var bc = Get<BoxCollider>(hit.gameObject);
            bc.size = new Vector3(.16f, .12f, .16f); bc.center = Vector3.zero;
            var simple = Get<XRSimpleInteractable>(hit.gameObject);
            simple.colliders.Clear(); simple.colliders.Add(bc);
            hit.gameObject.SetActive(true);
            p.releaseHit = simple;
            EditorUtility.SetDirty(simple);
        }
        p.containmentBounds = new Bounds(new Vector3(2.27f, 1.5f, 6.6f), new Vector3(5.38f, 3.4f, 10.8f));
        EditorUtility.SetDirty(p);
        log.AppendLine($"presenter: glass {p.glassRenderers.Length}, lamps {p.lockLamps.Count(l => l)}, vents {tips.Count}, button {(p.releaseHit ? "ok" : "MISSING")}");
        return p;
    }

    // ---------------- containment access (stage 4/5) ----------------
    static ContainmentAccess SetupAccess(Transform labRoot, GameObject logic, CapsuleStateController capsule, RealityShiftController reality, RedAudio sfx, CapsuleStateView view, Dictionary<string, Material> mats)
    {
        var a = Add<ContainmentAccess>(logic);
        a.capsule = capsule; a.reality = reality; a.sfx = sfx;
        var wall = SpatialRiftBridgeCommands.C3Find("LabRoot/Room_Laboratory/RL_Walls/Pf_Wall_Door (1)");
        var template = SpatialRiftBridgeCommands.C3Find("LabRoot/Room_Corridor/RC_Walls/Pf_Wall_Door (1)/Pf_Lab_Doors (1)");
        if (wall && template)
        {
            const string doorName = "Pf_Lab_Doors_Containment (C3 Stage 5, copy of corridor door)";
            var door = wall.transform.Find(doorName);
            if (!door)
            {
                var copy = (GameObject)UnityEngine.Object.Instantiate(template, wall.transform, false);
                copy.name = doorName; door = copy.transform;
                door.localPosition = template.transform.localPosition; door.localRotation = template.transform.localRotation; door.localScale = template.transform.localScale;
                log.AppendLine("containment door created from " + Path(template.transform));
            }
            var frame = wall.transform.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("Pf_Lab_Door_Frame (1)"));
            if (frame && frame.gameObject.activeSelf)
            {
                frame.gameObject.SetActive(false);
                if (!frame.name.Contains("[archived")) frame.name += " [archived C3 Stage 5: replaced by the door copy]";
                log.AppendLine("frame-only doorway archived (inactive, not deleted): " + frame.name);
            }
            a.door = door.GetComponent<ARAutoDoor>(); a.doorAnimator = door.GetComponent<Animator>();
            if (a.door) { a.door.enabled = false; EditorUtility.SetDirty(a.door); } // locked by default; ContainmentAccess unlocks at StableLocked
            var lamps = new List<Renderer>();
            foreach (var side in new[] { 1, -1 })
            {
                var lamp = Child(door, side > 0 ? "C3_DoorLamp_A" : "C3_DoorLamp_B");
                lamp.localPosition = new Vector3(0, 2.86f, .2f * side); lamp.localRotation = Quaternion.identity;
                lamps.Add(Cube(lamp, new Vector3(.32f, .05f, .03f), view.stateLampMaterial ? view.stateLampMaterial : mats["lamp"]));
            }
            a.doorLamps = lamps.ToArray();
        }
        else log.AppendLine("WARN door wall/template not found");
        // floor route (outside the door → release post)
        var sector = SpatialRiftBridgeCommands.C3Find("LabRoot/Sector3_CapsuleSector (cycle 3 layout)/ContainmentRoom_Cycle3");
        var route = Child(sector.transform, "C3_RouteLights (Stage 5)");
        var path = new[] { new Vector3(-1.7f, 0, 3.33f), new Vector3(-0.1f, 0, 3.33f), new Vector3(1.0f, 0, 4.6f), new Vector3(1.85f, 0, 5.75f), new Vector3(2.2f, 0, 6.3f) };
        var strips = new List<Renderer>();
        float total = 0; for (int i = 1; i < path.Length; i++) total += Vector3.Distance(path[i - 1], path[i]);
        int count = 12;
        for (int k = 0; k < count; k++)
        {
            float d = (k + .5f) / count * total; int s = 1;
            while (s < path.Length - 1 && d > Vector3.Distance(path[s - 1], path[s])) { d -= Vector3.Distance(path[s - 1], path[s]); s++; }
            var a0 = path[s - 1]; var a1 = path[s]; var pos = Vector3.Lerp(a0, a1, Mathf.Clamp01(d / Vector3.Distance(a0, a1)));
            var t = Child(route, "Strip_" + k.ToString("00"));
            t.position = pos + Vector3.up * .006f; t.rotation = Quaternion.LookRotation((a1 - a0).normalized, Vector3.up);
            strips.Add(Cube(t, new Vector3(.06f, .01f, .2f), mats["routeLight"]));
        }
        a.routeLights = strips.ToArray();
        // red alarm lights (containment, and near the window in the control room)
        var lights = new List<Light>();
        lights.Add(PointLight(sector.transform, "C3_AlarmLight_Containment", new Vector3(2.75f, 2.85f, 6.55f), 5f));
        var control = SpatialRiftBridgeCommands.C3Find("LabRoot/Sector3_CapsuleSector (cycle 3 layout)/ControlRoom_Cycle3");
        if (control) lights.Add(PointLight(control.transform, "C3_AlarmLight_ControlRoom", new Vector3(-0.55f, 2.75f, 7.9f), 3.5f));
        a.alarmLights = lights.ToArray();
        EditorUtility.SetDirty(a);
        log.AppendLine($"access: door {(a.door ? "ok" : "MISSING")}, lamps {a.doorLamps.Length}, route strips {strips.Count}, alarm lights {lights.Count}");
        return a;
    }

    // ---------------- red shard + portal 3/3 (stage 6) ----------------
    static PhaseShardSequence SetupShardAndPortal(GameObject logic, Transform inst, CapsuleStateView view, PhaseShardSequence purple, PortalProgressController portal, ContainmentAccess access, Dictionary<string, Material> mats)
    {
        var anchor = inst.Cast<Transform>().First(t => t.name.StartsWith("ShardAnchor"));
        // 1. marker: replace the sphere placeholder mesh with the crystal mesh (still a non-interactive visual).
        var purpleCrystal = purple.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault();
        if (view.shardMarker && purpleCrystal && purpleCrystal.sharedMesh)
        {
            var mf = view.shardMarker.GetComponent<MeshFilter>();
            if (mf && mf.sharedMesh != purpleCrystal.sharedMesh)
            {
                mf.sharedMesh = purpleCrystal.sharedMesh;
                float h = purpleCrystal.sharedMesh.bounds.size.y;
                view.shardMarker.transform.localScale = Vector3.one * (.235f / Mathf.Max(.01f, h));
                view.shardMarker.transform.localRotation = Quaternion.Euler(0, 0, 6f);
                view.shardMarker.transform.localPosition = -(view.shardMarker.transform.localRotation * Vector3.Scale(purpleCrystal.sharedMesh.bounds.center, view.shardMarker.transform.localScale));
                log.AppendLine("shard marker mesh → crystal (" + purpleCrystal.sharedMesh.name + "), height .235 m");
            }
        }
        // 2. physical red shard (copy of the purple physical shard), inactive until the release has finished
        const string shardName = "Shard_Red_Physical (C3 Stage 6)";
        var shardT = anchor.Find(shardName);
        if (!shardT)
        {
            var copy = (GameObject)UnityEngine.Object.Instantiate(purple.gameObject, anchor, false);
            copy.name = shardName; shardT = copy.transform;
            log.AppendLine("red shard created from " + Path(purple.transform));
        }
        shardT.gameObject.SetActive(false);
        shardT.localPosition = Vector3.up * .07f; shardT.localRotation = Quaternion.Euler(0, 270, 0); shardT.localScale = Vector3.one * .085f;
        foreach (var r in shardT.GetComponentsInChildren<MeshRenderer>(true)) r.sharedMaterial = mats["crystal"];
        // 3. top socket points, route, reaction, crack
        var authored = portal.transform.Find("FirstCycle_Authored");
        var top = authored.Find("Socket_Future_Top"); var seat = top.Find("Seat"); var topAnchor = top.Find("VFXAnchor");
        var snapSrc = SerializedRef<Transform>(purple, "snapPoint"); var apprSrc = SerializedRef<Transform>(purple, "approachPoint");
        var snap = Child(seat, "ShardSnapPoint_Top"); snap.localPosition = new Vector3(0, snapSrc.localPosition.y, snapSrc.localPosition.z); snap.localRotation = snapSrc.localRotation;
        var appr = Child(seat, "ShardApproachPoint_Top"); appr.localPosition = new Vector3(0, apprSrc.localPosition.y, apprSrc.localPosition.z); appr.localRotation = apprSrc.localRotation;
        var routeRoot = Child(authored, "RedFlightRoute");
        var pts = new[] { new Vector3(2.05f, 1.55f, 6.45f), new Vector3(1.45f, 1.7f, 4.45f), new Vector3(.35f, 1.72f, 3.33f), new Vector3(-1.6f, 1.72f, 3.33f), new Vector3(-3.4f, 1.75f, 3.3f), new Vector3(-4.3f, 1.85f, 2.5f), new Vector3(-5.05f, 2.05f, .65f) };
        var waypoints = new Transform[pts.Length];
        for (int i = 0; i < pts.Length; i++) { waypoints[i] = Child(routeRoot, "Waypoint_" + i); waypoints[i].position = pts[i]; waypoints[i].rotation = Quaternion.identity; }

        var seq = shardT.GetComponent<PhaseShardSequence>();
        var so = new SerializedObject(seq);
        so.FindProperty("shardId").enumValueIndex = (int)PortalProgressController.ShardId.Red;
        so.FindProperty("color").colorValue = Red;
        so.FindProperty("emissionColor").colorValue = new Color(1f, .2f, .1f, 1f);
        so.FindProperty("snapPoint").objectReferenceValue = snap;
        so.FindProperty("approachPoint").objectReferenceValue = appr;
        SetArray(so.FindProperty("flightWaypoints"), waypoints);
        SetArray(so.FindProperty("transitDoors"), access && access.door ? new UnityEngine.Object[] { access.door } : new UnityEngine.Object[0]);
        so.ApplyModifiedPropertiesWithoutUndo();
        var vfx = shardT.GetComponent<PhaseShardFlightVFX>();
        if (vfx) { vfx.color = Red; vfx.coreColor = new Color(1f, .86f, .8f); vfx.energyMaterial = mats["beam"]; vfx.effectsParent = logic.transform; EditorUtility.SetDirty(vfx); }

        // reaction on the top socket
        var purpleReaction = portal.PurpleReaction;
        var reaction = Get<PortalShardReaction>(top.gameObject);
        if (purpleReaction && !reactionInitialised(reaction)) EditorUtility.CopySerialized(purpleReaction, reaction);
        var cracks = portal.transform.Find("PortalCracks");
        var crackPurple = cracks.Find("Crack_Purple");
        var crackRed = cracks.Find("Crack_Red");
        if (!crackRed && crackPurple)
        {
            var c = (GameObject)UnityEngine.Object.Instantiate(crackPurple.gameObject, cracks, false); c.name = "Crack_Red"; crackRed = c.transform;
        }
        if (crackRed)
        {
            crackRed.gameObject.SetActive(false);
            crackRed.localPosition = new Vector3(-.175f, .2f, .033f); crackRed.localRotation = Quaternion.Euler(0, 0, 180f);
            var sr = crackRed.GetComponent<SpriteRenderer>(); if (sr) sr.sharedMaterial = mats["crack"];
        }
        var rim = top.Find("Visuals") ? top.Find("Visuals").Find("EnergyRim") : null;
        if (rim && rim.GetComponent<Renderer>()) rim.GetComponent<Renderer>().sharedMaterial = mats["socket"];
        ParticleSystem burst = null; LineRenderer ring = null;
        var srcBurst = SerializedRef<ParticleSystem>(purpleReaction, "impactBurst"); var srcRing = SerializedRef<LineRenderer>(purpleReaction, "impactRing");
        if (topAnchor)
        {
            var bt = topAnchor.Find("ImpactBurst"); if (!bt && srcBurst) { bt = ((GameObject)UnityEngine.Object.Instantiate(srcBurst.gameObject, topAnchor, false)).transform; bt.name = "ImpactBurst"; }
            if (bt) { bt.localPosition = Vector3.zero; bt.localRotation = Quaternion.identity; burst = bt.GetComponent<ParticleSystem>(); var pr = bt.GetComponent<ParticleSystemRenderer>(); if (pr) pr.sharedMaterial = mats["particle"]; }
            var rt = topAnchor.Find("ImpactRing"); if (!rt && srcRing) { rt = ((GameObject)UnityEngine.Object.Instantiate(srcRing.gameObject, topAnchor, false)).transform; rt.name = "ImpactRing"; }
            if (rt) { rt.localPosition = Vector3.zero; rt.localRotation = Quaternion.identity; ring = rt.GetComponent<LineRenderer>(); if (ring) ring.sharedMaterial = mats["beam"]; }
        }
        var rso = new SerializedObject(reaction);
        rso.FindProperty("crackObject").objectReferenceValue = crackRed ? crackRed.gameObject : null;
        rso.FindProperty("crackRenderer").objectReferenceValue = crackRed ? crackRed.GetComponent<SpriteRenderer>() : null;
        rso.FindProperty("socketRenderer").objectReferenceValue = rim ? rim.GetComponent<Renderer>() : null;
        rso.FindProperty("vfxAnchor").objectReferenceValue = topAnchor;
        rso.FindProperty("impactBurst").objectReferenceValue = burst;
        rso.FindProperty("impactRing").objectReferenceValue = ring;
        rso.FindProperty("socketColor").colorValue = Red;
        rso.ApplyModifiedPropertiesWithoutUndo();
        var pso = new SerializedObject(portal);
        pso.FindProperty("supportedShardMask").intValue = 7;
        pso.FindProperty("redReaction").objectReferenceValue = reaction;
        pso.ApplyModifiedPropertiesWithoutUndo();
        log.AppendLine($"portal: mask 7, red reaction on {Path(top)}, crack {(crackRed ? crackRed.name : "MISSING")}, route {pts.Length} waypoints, snap {Path(snap)}");
        // route clearance (edit-mode physics; door leaves are opened by transit requests)
        Physics.SyncTransforms();
        var all = new List<Vector3> { anchor.position + Vector3.up * .07f }; all.AddRange(pts); all.Add(appr.position + (appr.position - snap.position).normalized * .3f); all.Add(appr.position);
        for (int i = 1; i < all.Count; i++)
        {
            var d = all[i] - all[i - 1]; var hits = Physics.SphereCastAll(all[i - 1], .06f, d.normalized, d.magnitude, ~0, QueryTriggerInteraction.Ignore);
            var blocking = hits.Where(h => h.collider && !(access && access.door && h.collider.transform.IsChildOf(access.door.transform)) && !h.collider.transform.IsChildOf(inst) && !h.collider.transform.IsChildOf(portal.transform)).Select(h => Path(h.collider.transform)).Distinct().ToArray();
            log.AppendLine($"  route segment {i - 1}→{i}: {(blocking.Length == 0 ? "clear" : "BLOCKED by " + string.Join(", ", blocking))}");
        }
        EditorUtility.SetDirty(seq); EditorUtility.SetDirty(reaction); EditorUtility.SetDirty(portal);
        return seq;
    }

    static bool reactionInitialised(PortalShardReaction r) => new SerializedObject(r).FindProperty("crackObject").objectReferenceValue;

    // ---------------- colliders (stage 5) ----------------
    static void RestructureColliders(Transform inst, CapsuleStateView view)
    {
        var fixedT = inst.Cast<Transform>().First(t => t.name.StartsWith("Fixed_BaseAndFrame"));
        var anchor = inst.Cast<Transform>().First(t => t.name.StartsWith("ShardAnchor"));
        Physics.SyncTransforms();
        foreach (var bc in fixedT.GetComponents<BoxCollider>())
        {
            if (!bc.enabled || !bc.bounds.Contains(anchor.position)) continue;
            bc.enabled = false;
            log.AppendLine($"frame volume collider disabled (kept, not deleted): center {bc.center} size {bc.size} — it enclosed the shard");
        }
        var group = Child(fixedT, "Colliders_Detail (Stage 5, replaces the frame volume)");
        int n = 0;
        foreach (var name in new[] { "Post_Front_South", "Post_Front_North", "Post_Back_South", "Post_Back_North", "Header_Front", "Header_Back", "Header_Cross_South", "Header_Cross_North", "Frame_TopCover", "LockColumn_South", "SealSpine_Plate (covers the trailing opening)", "Cowl_Dome (fixed)", "Pedestal_Column", "Pedestal_Collar", "Pedestal_Cradle" })
        {
            var t = Deep(fixedT, name); var r = t ? t.GetComponent<Renderer>() : null; if (!r) continue;
            var c = Child(group, "Col_" + name.Split(' ')[0]);
            c.position = r.bounds.center; c.rotation = Quaternion.identity; c.localScale = Vector3.one;
            var bc = Get<BoxCollider>(c.gameObject);
            bc.center = Vector3.zero; bc.size = r.bounds.size; n++;
        }
        log.AppendLine("detail colliders: " + n + " (shard pedestal area free above the cradle)");
    }

    // ---------------- visual finish (stage 5) ----------------
    static void FinishMaterials(Transform inst)
    {
        foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            foreach (var m in r.sharedMaterials)
            {
                if (!m || !AssetDatabase.GetAssetPath(m).Contains("Cycle3")) continue;
                if (m.name == "M_C3_Blockout_Steel") { Lit(m, new Color(.56f, .58f, .61f), .85f, .62f); }
                else if (m.name == "M_C3_Blockout_Carriage") { Lit(m, new Color(.16f, .17f, .19f), .75f, .55f); }
                else if (m.name == "M_C3_Capsule_Glass")
                {
                    if (m.HasProperty("_BaseColor")) { var c = m.GetColor("_BaseColor"); m.SetColor("_BaseColor", new Color(.72f, .86f, .95f, Mathf.Clamp(c.a, .16f, .3f))); }
                    if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", .95f);
                    m.EnableKeyword("_EMISSION"); if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                }
                else continue;
                EditorUtility.SetDirty(m);
            }
        log.AppendLine("capsule materials finished (steel / carriage / glass tuned; glass emission enabled for frost tint)");
    }

    // ---------------- materials ----------------
    static Dictionary<string, Material> Materials()
    {
        if (!AssetDatabase.IsValidFolder("Assets/_Project/Cycle3")) AssetDatabase.CreateFolder("Assets/_Project", "Cycle3");
        if (!AssetDatabase.IsValidFolder("Assets/_Project/Cycle3/Materials")) AssetDatabase.CreateFolder("Assets/_Project/Cycle3", "Materials");
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/_Project/Cycle3/Materials", "Stage3");
        var d = new Dictionary<string, Material>();
        d["metal"] = LitAsset("M_C3R_Metal", new Color(.62f, .64f, .67f), .85f, .55f);
        d["darkMetal"] = LitAsset("M_C3R_DarkMetal", new Color(.12f, .13f, .15f), .7f, .45f);
        d["redPaint"] = LitAsset("M_C3R_RedEnamel", new Color(.6f, .07f, .05f), .2f, .6f);
        d["rubber"] = LitAsset("M_C3R_Rubber", new Color(.05f, .05f, .055f), 0f, .2f);
        d["charred"] = LitAsset("M_C3R_Charred", new Color(.08f, .06f, .05f), .1f, .08f);
        d["routeLight"] = LitAsset("M_C3R_RouteLight", new Color(.06f, .06f, .07f), .2f, .4f);
        d["lamp"] = LitAsset("M_C3R_Lamp", new Color(.2f, .05f, .04f), 0f, .7f);
        d["energy"] = CopyAsset("M_Purple_Energy", "M_C3R_Energy", m => Recolor(m, new Color(1f, .3f, .2f), true));
        d["whiteEnergy"] = CopyAsset("M_Purple_Energy", "M_C3R_WhiteEnergy", m => Recolor(m, Color.white, false));
        d["beam"] = CopyAsset("M_Purple_BeamEnergy", "M_C3R_BeamEnergy", m => Recolor(m, Red, true));
        d["particle"] = CopyAsset("M_Purple_Particles", "M_C3R_Particles", m => Recolor(m, Red, true));
        d["phaseParticles"] = CopyAsset("M_Purple_Particles", "M_C3R_PhaseParticles", m => Recolor(m, Red, true));
        d["smoke"] = SoftSmoke();
        d["glass"] = CopyAsset("PhaseGlass", "M_C3R_Glass", m => { });
        d["panelGlass"] = CopyAsset("PhaseGlass", "M_C3R_PanelGlass", m => Recolor(m, new Color(.05f, .06f, .08f, .86f), false));
        d["outline"] = CopyAsset("PhaseGlass", "M_C3R_Outline", m => Recolor(m, new Color(1f, 1f, 1f, .22f), false));
        d["crystal"] = CopyAsset("M_Shard_Crystal_Purple", "M_C3R_Shard_Crystal_Red", m => HueToRed(m));
        d["crack"] = CopyAsset("M_Crack_Purple", "M_C3R_Crack_Red", m => HueToRed(m));
        d["socket"] = CopyAsset("M_Socket_Purple", "M_C3R_Socket_Red", m => HueToRed(m));
        foreach (var kv in d) if (!kv.Value) log.AppendLine("WARN material missing: " + kv.Key);
        return d;
    }

    /// <summary>Soft alpha-blended puff for the cold vent (URP Particles/Unlit + a generated radial texture asset).</summary>
    static Material SoftSmoke()
    {
        const string texPath = MatDir + "/T_C3R_SoftPuff.png", matPath = MatDir + "/M_C3R_ColdSmokeSoft.mat";
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        if (!tex)
        {
            var t = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
            {
                float dx = (x - 31.5f) / 31.5f, dy = (y - 31.5f) / 31.5f, r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - r); a = a * a * (3f - 2f * a);
                a *= .75f + .25f * Mathf.PerlinNoise(x * .15f, y * .15f);
                t.SetPixel(x, y, new Color(1, 1, 1, a));
            }
            t.Apply();
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(Application.dataPath, "..", texPath), t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(texPath);
            var imp = (TextureImporter)AssetImporter.GetAtPath(texPath); imp.alphaIsTransparency = true; imp.mipmapEnabled = true; imp.wrapMode = TextureWrapMode.Clamp; imp.SaveAndReimport();
            tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        }
        var m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (!m)
        {
            var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (!sh) { log.AppendLine("WARN URP particle shader missing"); return null; }
            m = new Material(sh) { name = "M_C3R_ColdSmokeSoft" }; AssetDatabase.CreateAsset(m, matPath);
        }
        m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", new Color(.86f, .92f, 1f, .6f));
        m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0); m.SetFloat("_ZWrite", 0);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material LitAsset(string name, Color c, float metal, float smooth)
    {
        var path = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name }; AssetDatabase.CreateAsset(m, path); }
        Lit(m, c, metal, smooth); EditorUtility.SetDirty(m); return m;
    }

    static void Lit(Material m, Color c, float metal, float smooth)
    {
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        m.EnableKeyword("_EMISSION"); if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
    }

    static Material CopyAsset(string sourceName, string name, Action<Material> configure)
    {
        var path = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            var src = AssetByName<Material>(sourceName);
            if (!src) { log.AppendLine("WARN source material not found: " + sourceName); return null; }
            m = new Material(src) { name = name }; AssetDatabase.CreateAsset(m, path);
            configure(m); EditorUtility.SetDirty(m);
        }
        return m;
    }

    static void Recolor(Material m, Color c, bool emission)
    {
        foreach (var p in new[] { "_BaseColor", "_Color", "_TintColor", "_MainColor" }) if (m.HasProperty(p)) m.SetColor(p, c);
        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission ? c : m.GetColor("_EmissionColor"));
    }

    static void HueToRed(Material m)
    {
        var s = m.shader;
        for (int i = 0; i < s.GetPropertyCount(); i++)
        {
            if (s.GetPropertyType(i) != ShaderPropertyType.Color) continue;
            var n = s.GetPropertyName(i); var c = m.GetColor(n);
            Color.RGBToHSV(c, out float h, out float sat, out float v);
            if (sat < .08f) continue;
            float max = Mathf.Max(c.r, Mathf.Max(c.g, c.b)); bool hdr = max > 1f;
            var rc = Color.HSVToRGB(.005f, Mathf.Min(1f, sat * 1.05f), hdr ? 1f : v, false);
            if (hdr) rc *= max;
            rc.a = c.a; m.SetColor(n, rc);
        }
    }

    // ---------------- helpers ----------------
    static GameObject Root(string name) => EditorSceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == name);
    static T Find<T>() where T : UnityEngine.Object => UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
    static T Add<T>(GameObject go) where T : Component => Get<T>(go);
    static T Get<T>(GameObject go) where T : Component { var c = go.GetComponent<T>(); return c ? c : go.AddComponent<T>(); }
    static Transform Child(Transform parent, string name)
    {
        var t = parent.Find(name);
        if (!t) { t = new GameObject(name).transform; t.SetParent(parent, false); }
        return t;
    }
    public static Transform Deep(Transform root, string name)
    {
        if (!root) return null;
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }
    static string Path(Transform t) => t.parent ? Path(t.parent) + "/" + t.name : t.name;
    static T AssetByName<T>(string name) where T : UnityEngine.Object
    {
        foreach (var guid in AssetDatabase.FindAssets(name + " t:" + typeof(T).Name))
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));
            if (a && a.name == name) return a;
        }
        return null;
    }
    static T SerializedRef<T>(UnityEngine.Object o, string field) where T : UnityEngine.Object => o ? new SerializedObject(o).FindProperty(field)?.objectReferenceValue as T : null;
    static void SetArray(SerializedProperty p, UnityEngine.Object[] values)
    {
        p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }
    static Renderer Cube(Transform parent, Vector3 size, Material m)
    {
        var t = parent.Find("Mesh");
        if (!t)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = "Mesh";
            UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
            t = g.transform; t.SetParent(parent, false);
        }
        t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity; t.localScale = size;
        var r = t.GetComponent<Renderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; return r;
    }
    static Light PointLight(Transform parent, string name, Vector3 world, float range)
    {
        var t = Child(parent, name); t.position = world;
        var l = Get<Light>(t.gameObject);
        l.type = LightType.Point; l.range = range; l.intensity = 0; l.color = Red; l.shadows = LightShadows.None; return l;
    }
}
#endif
