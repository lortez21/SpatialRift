using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>Phase-aware targeting for mechanisms nested inside pickup parts. Puzzle rules still own all locks.</summary>
public sealed partial class RedWorkshop
{
    sealed class PartTarget
    {
        public RedPart part;
        public RedDrag drag;
        public RedPress press;
        public RedMechanismTarget surface;
    }

    readonly List<PartTarget> partTargets = new List<PartTarget>();
    bool workshopTargetingBuilt;

    void BuildWorkshopTargeting()
    {
        if (workshopTargetingBuilt) return;
        workshopTargetingBuilt = true;
        foreach (var drag in gyroRings) AddPartTarget(RedPart.Gyro, drag);
        AddPartTarget(RedPart.Gyro, gyroTwist);
        foreach (var drag in powerSegs) AddPartTarget(RedPart.Power, drag);
        AddPartTarget(RedPart.Power, null, powerLatch);
        AddPartTarget(RedPart.Cooling, coolValve);
        AddPartTarget(RedPart.Cooling, coolPump);
        foreach (var drag in pistons) AddPartTarget(RedPart.Pressure, drag);
        foreach (var drag in ringGrips) AddPartTarget(RedPart.Ring, drag);
        foreach (var drag in shellLatches) AddPartTarget(RedPart.Shell, drag);

        foreach (var group in partTargets.GroupBy(t => t.surface.item))
            group.Key.RegisterPickupSurfaces(group.SelectMany(t => t.surface.pickupColliders));

        // Match the gyro pickup base to its visible base plate. The old 5 cm-high box swallowed the lower
        // repair ring's knob, even with its own collider enabled. The central hub stays a separate pickup.
        var gyro = Item(RedPart.Gyro);
        foreach (var collider in gyro.PickupBodyColliders)
            if (collider is BoxCollider box)
            {
                box.center = new Vector3(0, -.045f, 0);
                box.size = new Vector3(.20f, .018f, .20f);
            }
        // Cassette and its removable pins deliberately keep their independent existing pickup ownership.
        RefreshWorkshopTargeting();
    }

    void AddPartTarget(RedPart part, RedDrag drag, RedPress press = null)
    {
        var item = Item(part);
        var control = drag ? drag.Simple : press ? press.Simple : null;
        if (!item || !control) return;
        partTargets.Add(new PartTarget { part = part, drag = drag, press = press, surface = new RedMechanismTarget(item, control) });
    }

    void RefreshWorkshopTargeting()
    {
        if (!workshopTargetingBuilt) return;
        foreach (var item in items) if (item) item.RefreshPickupColliders();
        foreach (var target in partTargets) target.surface.Refresh(PartTargetRoute(target));
        // Core touch is explicitly disabled while enclosed, carried or in its interference cooldown. Leaving
        // its sphere enabled would still stop a physics ray before it reaches the shell's pickup/mechanism.
        if (coreTouch)
            foreach (var collider in coreTouch.colliders)
                if (collider) collider.enabled = coreTouch.isActiveAndEnabled || coreTouch.isSelected;
    }

    RedMechanismTarget.Route PartTargetRoute(PartTarget target)
    {
        var item = target.surface.item;
        if (!item || !item.gameObject.activeInHierarchy) return RedMechanismTarget.Route.Hidden;
        // Closed diagnostic instruments and permanently consumed repair mechanisms have no ray targets.
        if (deviceSocket != null && deviceSocket.occupant == item && deviceLid.value < 70f)
            return RedMechanismTarget.Route.Hidden;
        bool finished = target.part == RedPart.Gyro ? (target.drag == gyroTwist ? P.gyroTwisted : P.gyroInstalled)
            : target.part == RedPart.Power ? P.powerInstalled
            : target.part == RedPart.Cooling ? P.coolingInstalled
            : target.part == RedPart.Pressure ? P.pressureInstalled
            : target.part == RedPart.Ring ? P.ringTight
            : target.part == RedPart.Shell && P.shellOpen;
        if (finished) return RedMechanismTarget.Route.Hidden;
        // A loose part in storage/in the device is a pickup, not a cluster of tiny competing repair grips.
        // Once parked on the work surface the exact same handles become its individual controls.
        if (item.Seat == deviceSocket || item.Seat == null && (!OnTray(item) || item.Held || item.Moving))
            return RedMechanismTarget.Route.Pickup;
        if(target.part==RedPart.Pressure && pistonSlip) return RedMechanismTarget.Route.Control;
        bool canOperate = target.drag ? !target.drag.locked
            : P.diag[(int)target.part] == RedDiag.Repairable && !P.Repaired(target.part);
        if (canOperate) return RedMechanismTarget.Route.Control;
        if (item.Grab && item.Grab.isActiveAndEnabled) return RedMechanismTarget.Route.Pickup;
        // Installed but not-yet-ready ring handles and shell latches keep their existing locked-touch hints.
        return RedMechanismTarget.Route.Control;
    }

#if UNITY_EDITOR
    public string QATargetingSignature => string.Join("|", partTargets.Select(t =>
        t.part + ":" + t.surface.control.name + ":" + t.surface.Current + ":" + t.surface.control.isSelected))
        + "|pickups=" + string.Join(",", items.Where(i => i).Select(i => i.part + ":" + i.Grab.isActiveAndEnabled
            + ":" + (i.transform.parent ? i.transform.parent.GetInstanceID() : 0)))
        + "|core=" + (coreTouch && coreTouch.isActiveAndEnabled);

    /// <summary>Actual XRI collider ownership plus physics visibility; never drives progress or selects a target.</summary>
    public string QATargetingAudit(bool checkRays = true)
    {
        var output = new System.Text.StringBuilder();
        int pass = 0, fail = 0;
        void Check(bool ok, string text) { if (ok) pass++; else fail++; output.AppendLine((ok ? "PASS " : "FAIL ") + text); }
        if (!workshopTargetingBuilt) return "FAIL targeting has not been built";
        Physics.SyncTransforms();
        foreach (var target in partTargets)
        {
            var surface = target.surface;
            var control = surface.control;
            var manager = control ? control.interactionManager : null;
            var active = surface.Current == RedMechanismTarget.Route.Control ? surface.mechanismColliders
                : surface.Current == RedMechanismTarget.Route.Pickup ? surface.pickupColliders : null;
            UnityEngine.XR.Interaction.Toolkit.Interactables.IXRInteractable expected = surface.Current == RedMechanismTarget.Route.Control
                ? control : surface.item.Grab;
            string label = target.part + "/" + control.name + " " + surface.Current;
            for (int i = 0; i < surface.mechanismColliders.Length; i++)
            {
                var mechanism = surface.mechanismColliders[i]; var pickup = surface.pickupColliders[i];
                Check(mechanism.enabled == (surface.Current == RedMechanismTarget.Route.Control)
                    && pickup.enabled == (surface.Current == RedMechanismTarget.Route.Pickup), label + " one enabled owner surface");
                if (control.isActiveAndEnabled)
                    Check(manager && manager.TryGetInteractableForCollider(mechanism, out var mechanismOwner) && ReferenceEquals(mechanismOwner,control),
                        label + " mechanism registered to control");
                if (surface.item.Grab.isActiveAndEnabled)
                    Check(manager && manager.TryGetInteractableForCollider(pickup, out var pickupOwner) && ReferenceEquals(pickupOwner,surface.item.Grab),
                        label + " pickup registered to whole part");
            }
            if (checkRays && active != null && control.gameObject.activeInHierarchy && !surface.item.Held && !control.isSelected)
            {
                bool reachable = active.Any(c => TargetSurfaceHasRay(c, manager, expected));
                Check(reachable, label + " reachable by an unobstructed physics ray");
                if (!reachable)
                    foreach (var collider in active) output.AppendLine(TargetSurfaceBlockers(collider, manager));
            }
        }
        foreach (var item in items)
        {
            if (!item || !item.gameObject.activeInHierarchy || item.Grab.isActiveAndEnabled) continue;
            Check(item.PickupBodyColliders.All(c => !c || !c.enabled), item.name + " disabled pickup body does not block rays");
        }
        if (coreTouch && !coreTouch.isActiveAndEnabled)
            Check(coreTouch.colliders.All(c => !c || !c.enabled), "disabled core-touch does not block rays");
        output.Insert(0, "TARGETING " + pass + " pass / " + fail + " fail\n");
        return output.ToString();
    }

    static bool TargetSurfaceHasRay(Collider collider,
        UnityEngine.XR.Interaction.Toolkit.XRInteractionManager manager,
        UnityEngine.XR.Interaction.Toolkit.Interactables.IXRInteractable expected)
    {
        if (!collider || !collider.enabled || !collider.gameObject.activeInHierarchy || !manager) return false;
        var bounds = collider.bounds;
        // Probe approaches around the actual grip, including the top/front diagonals used by hands at a bench.
        var directions = new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back,
            new Vector3(0, 1, -1).normalized, new Vector3(1, 1, -1).normalized, new Vector3(-1, 1, -1).normalized };
        float distance = bounds.extents.magnitude + .08f;
        foreach (var localDirection in directions)
        {
            var direction = collider.transform.TransformDirection(localDirection).normalized;
            var ray = new Ray(bounds.center + direction * distance, -direction);
            // First ensure the sampled ray really intersects this collider (rather than only its AABB).
            if (!collider.Raycast(ray, out var targetHit, distance * 2f)) continue;
            if (Physics.Raycast(ray, out var hit, targetHit.distance + .002f, ~0, QueryTriggerInteraction.Collide)
                && manager.TryGetInteractableForCollider(hit.collider, out var found) && found == expected) return true;
        }
        return false;
    }

    static string TargetSurfaceBlockers(Collider collider, UnityEngine.XR.Interaction.Toolkit.XRInteractionManager manager)
    {
        if (!collider) return "  DIAG missing collider";
        string FullPath(Transform t) => t.parent ? FullPath(t.parent) + "/" + t.name : t.name;
        var log = new System.Text.StringBuilder("  DIAG " + FullPath(collider.transform) + " centre=" + collider.bounds.center.ToString("F3"));
        var bounds = collider.bounds;
        float distance = bounds.extents.magnitude + .08f;
        var directions = new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back,
            new Vector3(0,1,-1).normalized, new Vector3(1,1,-1).normalized, new Vector3(-1,1,-1).normalized };
        foreach (var local in directions)
        {
            var direction = collider.transform.TransformDirection(local).normalized;
            var ray = new Ray(bounds.center + direction * distance, -direction);
            if (!collider.Raycast(ray, out var targetHit, distance * 2f)) continue;
            log.Append("\n    ").Append(local.ToString("F2")).Append(" from ").Append(ray.origin.ToString("F3"));
            if (Physics.Raycast(ray, out var hit, targetHit.distance + .002f, ~0, QueryTriggerInteraction.Collide))
            {
                log.Append(" first=").Append(FullPath(hit.collider.transform));
                if (manager && manager.TryGetInteractableForCollider(hit.collider, out var owner)) log.Append(" owner=").Append(owner.transform.name);
                else log.Append(" owner=none");
            }
            else log.Append(" no physics hit");
        }
        return log.ToString();
    }
#endif
}
