#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Object = UnityEngine.Object;

public static partial class SpatialRiftBridgeCommands
{
    /// <summary>Read-only collider ownership and first-hit sampling; never selects or relocates a component.</summary>
    public static string C3PinReview(string args)
    {
        var report = new StringBuilder();
        int pass = 0, fail = 0;
        void Check(bool ok, string detail)
        {
            if (ok) pass++; else fail++;
            report.AppendLine((ok ? "PASS " : "FAIL ") + detail);
        }

        report.AppendLine("Read-only physics/XRI audit of the three cassette pins and the independent cassette pickup.");
        report.AppendLine("No progress, transforms, colliders, selection, cameras or layers are changed. Physics.SyncTransforms only.");
        report.AppendLine("Each ray passes ONLY when its first physics hit is registered to the intended item's XRGrabInteractable.");
        report.AppendLine("All layers and trigger colliders are included. A failed direction is reported explicitly, even if another direction works.");
        report.AppendLine("Limits: sampled straight rays, not headset usability, hand occlusion, Near/Far curve behaviour or comfort validation.");

        var candidates = Object.FindObjectsByType<RedWorkshop>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(w => w && w.Spawned && w.Visible && w.Root.gameObject.activeInHierarchy).ToArray();
        Check(candidates.Length == 1, "Exactly one visible, spawned workshop (found " + candidates.Length + ").");
        if (candidates.Length == 1)
        {
            var ws = candidates[0];
            var eye = ws.Root.TransformPoint(new Vector3(0, 1.62f, -1.25f));
            report.AppendLine("Workshop: " + PinReviewPath(ws.Root));
            report.AppendLine("Approved review eye, workshop-local (0,1.62,-1.25): " + eye.ToString("F4"));
            Physics.SyncTransforms();

            var cassette = ws.Item(RedPart.Cassette);
            var parts = new[] { RedPart.PinTriangle, RedPart.PinCircle, RedPart.PinDiamond, RedPart.Cassette };
            foreach (var part in parts)
            {
                report.AppendLine("\nITEM " + part);
                var item = ws.Item(part);
                bool available = item && item.gameObject.activeInHierarchy && item.Grab && item.Grab.isActiveAndEnabled;
                Check(available, "Item and its actual Grab are active.");
                if (!available) continue;
                Check(!item.Held && !item.Moving && item.Seat == null,
                    "Loose, settled, unselected component; run on fresh C3FPreview for the intended unseated case.");

                var grab = item.Grab;
                var manager = grab.interactionManager;
                Check(manager, "XRI interaction manager exists for " + PinReviewPath(grab.transform));
                var colliders = grab.colliders.Where(c => c).Distinct().ToArray();
                Check(colliders.Length > 0, "Grab exposes at least one real pickup collider.");
                if (part != RedPart.Cassette)
                {
                    Check(cassette && cassette.Grab && grab != cassette.Grab,
                        "Pin Grab is independent from the cassette Grab.");
                    Check(cassette && cassette.Grab && colliders.All(c => !cassette.Grab.colliders.Contains(c)),
                        "No pin collider is also listed as a cassette pickup collider.");
                }

                foreach (var collider in colliders)
                {
                    string path = PinReviewPath(collider.transform);
                    bool registered = manager && manager.TryGetInteractableForCollider(collider, out var owner)
                        && ReferenceEquals(owner, grab);
                    Check(registered, "Registered owner is this item's Grab: " + path);
                    bool enabled = collider.enabled && collider.gameObject.activeInHierarchy;
                    Check(enabled, "Pickup collider participates in physics: " + path);
                    if (!enabled || !manager) continue;

                    var center = collider.bounds.center;
                    report.AppendLine("  collider=" + collider.GetType().Name + " bounds centre=" + center.ToString("F4")
                        + " size=" + collider.bounds.size.ToString("F4") + " trigger=" + collider.isTrigger
                        + " layer=" + collider.gameObject.layer);
                    var origins = new[] {
                        eye,
                        center - ws.Root.forward * .35f,
                        center + ws.Root.up * .35f,
                        center - ws.Root.forward * .25f + ws.Root.up * .25f
                    };
                    var names = new[] { "approved eye", "front approach", "above approach", "front/above approach" };
                    for (int i = 0; i < origins.Length; i++)
                    {
                        bool clear = PinReviewFirstHit(collider, grab, manager, origins[i], center, out var detail);
                        Check(clear, names[i] + " -> " + part + ": " + detail);
                    }
                }
            }
        }

        string summary = "PIN REACHABILITY: " + pass + " pass / " + fail + " fail. "
            + (fail == 0 ? "Every sampled first hit has the intended independent owner." : "See failed ownership/approach samples and their blockers; no blanket reachability pass.");
        report.Insert(0, summary + "\n\n");
        string output = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "AuditBackups",
            "20261011-Cycle3-AssemblyReview", "QA", "pin_reachability.txt"));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(output));
        File.WriteAllText(output, report.ToString());
        return summary + "\n" + output + "\n\n" + report;
    }

    static bool PinReviewFirstHit(Collider intendedCollider, XRGrabInteractable intendedOwner, XRInteractionManager manager,
        Vector3 origin, Vector3 target, out string detail)
    {
        var offset = target - origin;
        float maxDistance = offset.magnitude + intendedCollider.bounds.extents.magnitude + .01f;
        var ray = new Ray(origin, offset.normalized);
        string start = "origin=" + origin.ToString("F4") + " aim=" + target.ToString("F4");
        if (offset.sqrMagnitude < .000001f || !intendedCollider.Raycast(ray, out var intendedHit, maxDistance))
        {
            detail = start + "; aim ray does not intersect the intended physical collider (not counted as clear).";
            return false;
        }
        if (!Physics.Raycast(ray, out var hit, intendedHit.distance + .002f, ~0, QueryTriggerInteraction.Collide))
        {
            detail = start + "; physics reports no first hit although intended collider intersection exists.";
            return false;
        }
        bool mapped = manager.TryGetInteractableForCollider(hit.collider, out var found);
        bool correct = mapped && ReferenceEquals(found, intendedOwner);
        detail = start + "; first hit=" + PinReviewPath(hit.collider.transform)
            + " distance=" + hit.distance.ToString("F4") + " owner=" + (mapped && found != null ? PinReviewPath(found.transform) : "(unregistered)")
            + (correct ? " (intended item)" : " (BLOCKER)");
        return correct;
    }

    static string PinReviewPath(Transform target)
    {
        if (!target) return "(none)";
        return target.parent ? PinReviewPath(target.parent) + "/" + target.name : target.name;
    }
}
#endif
