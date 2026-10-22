using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

/// <summary>Input helpers shared by the cycle-3 controls (XRI hover/select + Trigger, controller ray).</summary>
public static class RedInput
{
#if UNITY_EDITOR
    /// <summary>Editor-only QA: interactables whose Trigger is treated as held while hovered or selected.</summary>
    public static readonly HashSet<XRBaseInteractable> EditorTrigger = new HashSet<XRBaseInteractable>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void Reset() { EditorTrigger.Clear(); EditorRayOverride = null; }
#endif
    /// <summary>The first hovering (or selecting) input interactor that currently holds Trigger (XRI Activate).</summary>
    public static XRBaseInputInteractor TriggerHolder(XRBaseInteractable target)
    {
        if (!target || !target.isActiveAndEnabled) return null;
        foreach (var h in target.interactorsHovering)
        {
            if (!(h is XRBaseInputInteractor input)) continue;
            if (input.activateInput.ReadIsPerformed()) return input;
#if UNITY_EDITOR
            if (EditorTrigger.Contains(target)) return input;
#endif
        }
#if UNITY_EDITOR
        if (EditorTrigger.Contains(target))
            foreach (var s in target.interactorsSelecting) if (s is XRBaseInputInteractor input) return input;
#endif
        return null;
    }

    /// <summary>Ray of a hovering interactor: the Near/Far curve origin when available, otherwise its transform.</summary>
#if UNITY_EDITOR
    /// <summary>Editor-only QA hook: supplies the controller ray when the synthetic driver cannot pose the aim transform.</summary>
    public static Func<IXRInteractor, Ray?> EditorRayOverride;
#endif
    public static Ray RayOf(IXRInteractor interactor)
    {
#if UNITY_EDITOR
        if (EditorRayOverride != null) { var r = EditorRayOverride(interactor); if (r.HasValue) return r.Value; }
#endif
        if (interactor is ICurveInteractionDataProvider curve && curve.curveOrigin) return new Ray(curve.curveOrigin.position, curve.curveOrigin.forward);
        var t = interactor.transform; return new Ray(t.position, t.forward);
    }

    public static void Pulse(IXRInteractor interactor, float amplitude, float seconds) => PhaseHaptics.Pulse(interactor as XRBaseInputInteractor, amplitude, seconds);
}

/// <summary>
/// A grabbable workshop object (Grip, near or far; far grab pulls it into the hand). Kinematic: never falls, never
/// tumbles out of the room. On release the owner decides: socket, station tray, or a smooth return to the last safe pose.
/// </summary>
[DisallowMultipleComponent]
public sealed class RedGrabItem : MonoBehaviour
{
    public int part;
    public string label;
    public IRedItemOwner owner;
    public XRGrabInteractable Grab { get; private set; }
    public bool Held => Grab && Grab.isSelected;
    public IXRSelectInteractor Holder => Held ? Grab.interactorsSelecting[0] : null;
    public Transform RestParent { get; private set; }
    public Vector3 RestLocalPosition { get; private set; }
    public Quaternion RestLocalRotation { get; private set; }
    public bool Moving => move != null;
    public int GrabCount { get; private set; }
    public object Seat;              // owner bookkeeping: socket currently occupied
    Coroutine move;
    Rigidbody body;
    readonly List<Collider> pickupBodyColliders = new List<Collider>();
    public IReadOnlyList<Collider> PickupBodyColliders => pickupBodyColliders;

    /// <summary>Creates the XRI components on an inactive object with an explicit collider list, then activates it.</summary>
    public static RedGrabItem Make(GameObject go, int part, string label, IRedItemOwner owner, params Collider[] colliders)
    {
        bool was = go.activeSelf; go.SetActive(false);
        var body = go.AddComponent<Rigidbody>(); body.isKinematic = true; body.useGravity = false; body.interpolation = RigidbodyInterpolation.None;
        var grab = go.AddComponent<XRGrabInteractable>();
        grab.colliders.Clear(); foreach (var c in colliders) if (c) grab.colliders.Add(c);
        grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
        grab.throwOnDetach = false; grab.trackScale = false; grab.useDynamicAttach = true; grab.attachEaseInTime = .12f;
        grab.farAttachMode = InteractableFarAttachMode.Near;
        var item = go.AddComponent<RedGrabItem>(); item.part = part; item.label = label; item.owner = owner;
        go.SetActive(was || true);
        return item;
    }

    void Awake()
    {
        Grab = GetComponent<XRGrabInteractable>(); body = GetComponent<Rigidbody>();
        pickupBodyColliders.AddRange(Grab.colliders);
        SetRest(transform.parent, transform.localPosition, transform.localRotation);
    }
    void OnEnable() { Grab.selectEntered.AddListener(OnGrab); Grab.selectExited.AddListener(OnRelease); }
    void OnDisable()
    {
        Grab.selectEntered.RemoveListener(OnGrab); Grab.selectExited.RemoveListener(OnRelease);
        if (move != null) { StopCoroutine(move); move = null; }
    }

    public void SetRest(Transform parent, Vector3 localPos, Quaternion localRot) { RestParent = parent; RestLocalPosition = localPos; RestLocalRotation = localRot; }
    public void SetRestHere() => SetRest(transform.parent, transform.localPosition, transform.localRotation);
    public void SetGrabbable(bool value)
    {
        if (Grab) Grab.enabled = value;
        RefreshPickupColliders();
    }

    /// <summary>A disabled pickup must not leave an unregistered solid ray blocker over an installed mechanism.</summary>
    public void RefreshPickupColliders()
    {
        bool available = Grab && (Grab.isActiveAndEnabled || Grab.isSelected);
        foreach (var collider in pickupBodyColliders) if (collider) collider.enabled = available;
    }

    /// <summary>Construction-only registration of distinct pickup surfaces. Never swaps collider ownership live.</summary>
    public void RegisterPickupSurfaces(IEnumerable<Collider> surfaces)
    {
        if (Held) throw new InvalidOperationException("Pickup surfaces must be registered before the item is selected.");
        bool enabled = Grab.enabled;
        // XRI builds its collider lookup on registration. Updating only Grab.colliders would leave the new
        // surfaces absent from TryGetInteractableForCollider. Re-register once, before player interaction.
        Grab.enabled = false;
        foreach (var surface in surfaces) if (surface && !Grab.colliders.Contains(surface)) Grab.colliders.Add(surface);
        Grab.enabled = enabled;
        RefreshPickupColliders();
    }

    void OnGrab(SelectEnterEventArgs a)
    {
        if (move != null) { StopCoroutine(move); move = null; }
        GrabCount++; owner?.OnItemGrabbed(this, a.interactorObject);
    }
    void OnRelease(SelectExitEventArgs a)
    {
        if (a.isCanceled && !gameObject.activeInHierarchy) return;
        owner?.OnItemReleased(this, a.interactorObject);
    }

    /// <summary>Smooth move to a local pose under parent (world-space interpolation, then reparent).</summary>
    public void MoveTo(Transform parent, Vector3 localPos, Quaternion localRot, float seconds, bool makeRest, Action done = null)
    {
        if (move != null) StopCoroutine(move);
        if (!gameObject.activeInHierarchy) { Place(parent, localPos, localRot, makeRest); done?.Invoke(); return; }
        move = StartCoroutine(Move(parent, localPos, localRot, seconds, makeRest, done));
    }
    public void ReturnToRest(float seconds = .45f) => MoveTo(RestParent, RestLocalPosition, RestLocalRotation, seconds, false);

    public void Place(Transform parent, Vector3 localPos, Quaternion localRot, bool makeRest)
    {
        transform.SetParent(parent, false); transform.localPosition = localPos; transform.localRotation = localRot;
        if (makeRest) SetRest(parent, localPos, localRot);
    }

    IEnumerator Move(Transform parent, Vector3 lp, Quaternion lr, float seconds, bool makeRest, Action done)
    {
        Vector3 a = transform.position; Quaternion ar = transform.rotation;
        for (float t = 0; t < seconds; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0, 1, t / seconds);
            Vector3 b = parent ? parent.TransformPoint(lp) : lp; Quaternion br = parent ? parent.rotation * lr : lr;
            transform.SetPositionAndRotation(Vector3.Lerp(a, b, k), Quaternion.Slerp(ar, br, k));
            yield return null;
        }
        move = null; Place(parent, lp, lr, makeRest); done?.Invoke();
    }
}

public interface IRedItemOwner
{
    void OnItemGrabbed(RedGrabItem item, IXRSelectInteractor by);
    void OnItemReleased(RedGrabItem item, IXRSelectInteractor by);
}

/// <summary>
/// Two permanently registered surfaces occupy the same handle: one belongs to the complete part, the other to
/// its mechanism. Only the appropriate surface participates in physics. A locked loose handle therefore picks
/// up the item, while a repair handle remains an independent control. No XRI ownership is changed mid-selection.
/// </summary>
public sealed class RedMechanismTarget
{
    public enum Route { Hidden, Pickup, Control }
    public readonly RedGrabItem item;
    public readonly XRBaseInteractable control;
    public readonly Collider[] mechanismColliders;
    public readonly Collider[] pickupColliders;
    public Route Current { get; private set; }

    public RedMechanismTarget(RedGrabItem item, XRBaseInteractable control)
    {
        this.item = item;
        this.control = control;
        mechanismColliders = control.colliders.ToArray();
        pickupColliders = new Collider[mechanismColliders.Length];
        for (int i = 0; i < mechanismColliders.Length; i++)
        {
            var source = mechanismColliders[i];
            if (!source) continue;
            var go = new GameObject("Whole-part pickup surface / " + source.name);
            go.transform.SetParent(source.transform, false);
            go.layer = source.gameObject.layer;
            Collider copy;
            if (source is BoxCollider box)
            {
                var c = go.AddComponent<BoxCollider>(); c.center = box.center; c.size = box.size; copy = c;
            }
            else if (source is SphereCollider sphere)
            {
                var c = go.AddComponent<SphereCollider>(); c.center = sphere.center; c.radius = sphere.radius; copy = c;
            }
            else if (source is CapsuleCollider capsule)
            {
                var c = go.AddComponent<CapsuleCollider>(); c.center = capsule.center; c.radius = capsule.radius;
                c.height = capsule.height; c.direction = capsule.direction; copy = c;
            }
            else throw new InvalidOperationException("Unsupported mechanism pickup surface: " + source.GetType().Name);
            copy.isTrigger = source.isTrigger;
            copy.enabled = false;
            pickupColliders[i] = copy;
        }
    }

    public void Refresh(Route desired)
    {
        // A rule can lock a mechanism from its Changed callback while one or both hands still select it.
        // Keep the original surface until normal release, so Released and final two-hand completion survive.
        if (control && control.isSelected) desired = Route.Control;
        else if (item && item.Held && Current == Route.Pickup) desired = Route.Pickup;
        else if (!control || !control.isActiveAndEnabled) desired = Route.Hidden;
        else if (desired == Route.Pickup && (!item || !item.Grab || !item.Grab.isActiveAndEnabled)) desired = Route.Hidden;
        Current = desired;
        for (int i = 0; i < mechanismColliders.Length; i++)
        {
            if (mechanismColliders[i]) mechanismColliders[i].enabled = desired == Route.Control;
            if (pickupColliders[i]) pickupColliders[i].enabled = desired == Route.Pickup;
        }
    }
}

/// <summary>
/// A hand-driven mechanism: rotary (knob, ring, crank, hinge, lever) or linear (piston, pump, latch handle).
/// Grip (select) on the handle, near or by ray. Rotary input = controller twist about the axis, or — when the hand is
/// near — the hand's circular motion around the pivot (whichever is larger). Linear input = hand motion along the axis.
/// </summary>
[DisallowMultipleComponent]
public sealed class RedDrag : MonoBehaviour
{
    public enum Mode { Rotary, Linear }
    public Mode mode;
    public Transform pivot;
    public Vector3 localAxis = Vector3.up;
    public float min, max = 90f, value;
    public bool wrap;                    // unbounded rotation (crank); value keeps accumulating
    public float linearLength = .1f;     // metres for value 0→1
    public float[] detents;
    public bool springBack;              // returns to min on release (latch handles)
    public bool locked;
    public float sensitivity = 1f;
    // Logical state angles stay unchanged; an open lid can park flat behind its hinge.
    public float visualAngleScale = 1f;
    // Remote hinges use a short vertical hand stroke, other remote rotaries use wrist roll about the aim ray.
    public float remoteLiftDegreesPerMetre;
    public bool liftAtAnyDistance;
    public Transform rotationCenter;
    // Separate controller stroke from the small visual travel of precision controls.
    public float inputLinearLength;
    public bool RemoteHeld { get; private set; }
    public string label;

    public XRSimpleInteractable Simple { get; private set; }
    public IXRSelectInteractor Holder => Simple && Simple.isSelected ? Simple.interactorsSelecting[0] : null;
    public bool Held => Holder != null;
    public float TotalPositive { get; private set; }
    public float LastDelta { get; private set; }
    public event Action<RedDrag, float> Changed;
    public event Action<RedDrag> Grabbed, Released, LockedTouch;

    Quaternion baseRot; Vector3 basePos;
    Quaternion lastRot; Vector3 lastPos;
    Vector3 remoteTwistAxis;
    Coroutine snap;

    public static RedDrag Make(GameObject handle, Mode mode, Transform pivot, Vector3 axis, float min, float max, float value, params Collider[] colliders)
    {
        bool was = handle.activeSelf; handle.SetActive(false);
        var s = handle.AddComponent<XRSimpleInteractable>(); s.colliders.Clear(); foreach (var c in colliders) if (c) s.colliders.Add(c);
        var d = handle.AddComponent<RedDrag>(); d.mode = mode; d.pivot = pivot; d.localAxis = axis.normalized; d.min = min; d.max = max; d.value = value;
        handle.SetActive(true);
        return d;
    }

    void Awake()
    {
        Simple = GetComponent<XRSimpleInteractable>();
        if (!pivot) pivot = transform;
        baseRot = pivot.localRotation; basePos = pivot.localPosition;
    }
    void Start() => Apply();
    void OnEnable() { Simple.selectEntered.AddListener(OnSelect); Simple.selectExited.AddListener(OnDeselect); }
    void OnDisable() { Simple.selectEntered.RemoveListener(OnSelect); Simple.selectExited.RemoveListener(OnDeselect); }

    public Vector3 AxisWorld => pivot.parent ? pivot.parent.TransformDirection(localAxis).normalized : localAxis;

    void OnSelect(SelectEnterEventArgs a)
    {
        if (snap != null) { StopCoroutine(snap); snap = null; }
        var t = a.interactorObject.transform; lastRot = t.rotation; lastPos = t.position;
        float gripDistance=float.PositiveInfinity;
        foreach(var collider in Simple.colliders)
            if(collider && collider.enabled) gripDistance=Mathf.Min(gripDistance,Vector3.Distance(t.position,collider.ClosestPoint(t.position)));
        // Measure the actual grip, not the hinge pivot (which can be far away even during direct touch).
        RemoteHeld = (a.interactorObject is NearFarInteractor nearFar && nearFar.interactionAttachController != null
            && nearFar.interactionAttachController.hasOffset) || gripDistance > .15f;
        remoteTwistAxis = RedInput.RayOf(a.interactorObject).direction.normalized;
        if (locked) { LockedTouch?.Invoke(this); return; }
        Grabbed?.Invoke(this);
    }
    void OnDeselect(SelectExitEventArgs a)
    {
        RemoteHeld = false;
        if (!locked)
        {
            if (springBack) snap = StartCoroutine(SnapTo(min, .25f));
            else if (detents != null && detents.Length > 0) snap = StartCoroutine(SnapTo(Nearest(value), .15f));
        }
        Released?.Invoke(this);
    }

    float Nearest(float v) { float best = detents[0]; foreach (var d in detents) if (Mathf.Abs(d - v) < Mathf.Abs(best - v)) best = d; return best; }

    void Update()
    {
        var h = Holder; if (h == null) return;
        var t = h.transform; var rot = t.rotation; var pos = t.position;
        float delta = 0;
        if (!locked)
        {
            var axis = AxisWorld;
            if (mode == Mode.Rotary)
            {
                (rot * Quaternion.Inverse(lastRot)).ToAngleAxis(out float ang, out Vector3 ax);
                if (ang > 180) ang -= 360;
                float twist = float.IsNaN(ax.x) ? 0 : ang * Vector3.Dot(ax, RemoteHeld ? remoteTwistAxis : axis);
                float orbit = 0;
                var c = rotationCenter ? rotationCenter.position : pivot.position;
                if (!RemoteHeld && Vector3.Distance(pos, c) < .5f)
                {
                    var a0 = Vector3.ProjectOnPlane(lastPos - c, axis); var a1 = Vector3.ProjectOnPlane(pos - c, axis);
                    if (a0.sqrMagnitude > .0004f && a1.sqrMagnitude > .0004f) orbit = Vector3.SignedAngle(a0, a1, axis);
                }
                delta = (RemoteHeld || liftAtAnyDistance) && remoteLiftDegreesPerMetre != 0
                    ? Vector3.Dot(pos-lastPos, Vector3.up) * remoteLiftDegreesPerMetre
                    : (Mathf.Abs(orbit) > Mathf.Abs(twist) ? orbit : twist) * sensitivity;
            }
            else delta = Vector3.Dot(pos - lastPos, axis) / Mathf.Max(.01f, inputLinearLength>0 ? inputLinearLength : linearLength) * sensitivity;
            if (Mathf.Abs(delta) > 1e-5f) Nudge(delta);
        }
        lastRot = rot; lastPos = pos;
    }

    /// <summary>Applies a signed change (degrees / normalized). Returns the change actually applied.</summary>
    public float Nudge(float delta)
    {
        float before = value;
        value = wrap ? value + delta : Mathf.Clamp(value + delta, min, max);
        float applied = value - before; LastDelta = applied;
        if (applied > 0) TotalPositive += applied;
        Apply();
        if (Mathf.Abs(applied) > 1e-6f) Changed?.Invoke(this, applied);
        return applied;
    }
    public void SetValue(float v, bool notify = false) { float d = v - value; value = v; Apply(); if (notify && Mathf.Abs(d) > 1e-6f) Changed?.Invoke(this, d); }
    public void ResetTotal() => TotalPositive = 0;

    public void Apply()
    {
        if (!pivot) return;
        if (mode == Mode.Rotary) pivot.localRotation = Quaternion.AngleAxis(value * visualAngleScale, localAxis) * baseRot;
        else pivot.localPosition = basePos + localAxis * value * linearLength;
    }

    IEnumerator SnapTo(float target, float seconds)
    {
        float from = value;
        for (float e = 0; e < seconds; e += Time.deltaTime) { SetValue(Mathf.Lerp(from, target, Mathf.SmoothStep(0, 1, e / seconds)), true); yield return null; }
        SetValue(target, true); snap = null;
    }
    public void AnimateTo(float target, float seconds) { if (snap != null) StopCoroutine(snap); if (isActiveAndEnabled) snap = StartCoroutine(SnapTo(target, seconds)); else SetValue(target); }
}

/// <summary>A press control (latch, clamp, button): Grip select or Trigger on hover. Debounced.</summary>
[DisallowMultipleComponent]
public sealed class RedPress : MonoBehaviour
{
    public string label;
    public Transform cap;
    public Vector3 pressOffset = new Vector3(0, -.008f, 0);
    public XRSimpleInteractable Simple { get; private set; }
    public IXRInteractor LastInteractor { get; private set; }
    public int PressCount { get; private set; }
    public event Action<RedPress> Pressed;
    float nextAllowed; bool triggerWas; Vector3 capRest; float bump;

    public static RedPress Make(GameObject go, Transform cap, params Collider[] colliders)
    {
        bool was = go.activeSelf; go.SetActive(false);
        var s = go.AddComponent<XRSimpleInteractable>(); s.colliders.Clear(); foreach (var c in colliders) if (c) s.colliders.Add(c);
        var p = go.AddComponent<RedPress>(); p.cap = cap; go.SetActive(true); return p;
    }
    void Awake() { Simple = GetComponent<XRSimpleInteractable>(); if (cap) capRest = cap.localPosition; }
    void OnEnable() => Simple.selectEntered.AddListener(OnSelect);
    void OnDisable() => Simple.selectEntered.RemoveListener(OnSelect);
    void OnSelect(SelectEnterEventArgs a) => Fire(a.interactorObject);
    void Update()
    {
        var holder = RedInput.TriggerHolder(Simple);
        bool down = holder != null;
        if (down && !triggerWas) Fire(holder);
        triggerWas = down;
        if (cap && bump > 0) { bump = Mathf.Max(0, bump - Time.deltaTime * 6); cap.localPosition = capRest + pressOffset * Mathf.Sin(bump * Mathf.PI); }
    }
    public void Fire(IXRInteractor by)
    {
        if (Time.time < nextAllowed) return;
        nextAllowed = Time.time + .25f; LastInteractor = by; PressCount++; bump = 1;
        Pressed?.Invoke(this);
    }
}
