using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Generic hold → flight → socket sequence for later shards (purple now, red later), configured by
/// serialized fields (id, colour, timings, route, doors, socket, VFX, sounds, haptics).
/// The blue BlueShardGrabSequence is intentionally untouched.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(XRGrabInteractable))]
[RequireComponent(typeof(Rigidbody))]
public sealed class PhaseShardSequence : MonoBehaviour
{
    public enum ShardState { Materializing, Available, Held, Returning, Preparing, Slipping, Signaling, Flying, Approaching, Inserting, Inserted }

    [Header("Identity")]
    [SerializeField] PortalProgressController.ShardId shardId = PortalProgressController.ShardId.Purple;
    [SerializeField, ColorUsage(false, true)] Color color = new Color(.62f, .24f, 1f);
    [Header("Scene references")]
    [SerializeField] Transform approachPoint;
    [SerializeField] Transform snapPoint;
    [SerializeField] PortalProgressController portal;
    [SerializeField] PhaseShardFlightVFX flightVFX;
    [SerializeField] PhaseAudio audioSet;
    [SerializeField] Renderer[] shardRenderers = new Renderer[0];
    [SerializeField] Collider[] shardColliders = new Collider[0];
    [SerializeField] Transform[] flightWaypoints = new Transform[0];
    [SerializeField] ARAutoDoor[] transitDoors = new ARAutoDoor[0];
    [Header("Idle")]
    [SerializeField] float hoverHeight = .008f;
    [SerializeField] float hoverSpeed = .8f;
    [SerializeField] float rotationSpeed = 22f;
    [SerializeField, ColorUsage(false, true)] Color emissionColor = new Color(.55f, .18f, 1f);
    [SerializeField] float minimumEmission = .5f, maximumEmission = 1.35f;
    [Header("Hold")]
    [SerializeField, Min(.1f)] float holdDuration = 2f;
    [SerializeField, Min(.05f)] float returnDuration = .35f;
    [Header("Flight")]
    [SerializeField, Min(0f)] float preparationDuration = .5f;
    [SerializeField, Min(.05f)] float slipDuration = .5f;
    [SerializeField, Min(0f)] float slipLift = .1f;
    [SerializeField, Min(0f)] float slipTowardRoute = .12f;
    [SerializeField, Min(0f)] float signalDuration = .45f;
    [SerializeField, Min(.1f)] float flightDuration = 3.8f;
    [SerializeField, Min(.05f)] float approachDuration = .6f;
    [SerializeField, Min(.05f)] float insertionDuration = .3f;
    [SerializeField] Vector3 flightMeshEuler = new Vector3(90f, 0f, 0f);

    public ShardState State { get; private set; } = ShardState.Materializing;
    public PortalProgressController.ShardId Id => shardId;
    public XRGrabInteractable Grab => grab;
    public float HoldProgress => Mathf.Clamp01(heldTime / holdDuration);
    public bool IsInserted { get; private set; }
    public int InsertionCount { get; private set; }
    public int ReturnCount { get; private set; }
    public int GrabCount { get; private set; }
    public float LastTravelSeconds { get; private set; }
    public float LastMainFlightSeconds { get; private set; }
    public float MaxGrabJump { get; private set; }
    public int RouteStartIndex { get; private set; }
    public PhaseShardFlightVFX FlightVFX => flightVFX;
    public Transform SnapPoint => snapPoint;
    public float SnapPositionError => snapPoint ? Vector3.Distance(transform.position, snapPoint.position) : float.PositiveInfinity;
    public float SnapAngleError => snapPoint ? Quaternion.Angle(transform.rotation, snapPoint.rotation) : float.PositiveInfinity;
    public Vector3[] RouteSamples => routeSamples;
    public int RouteSampleCount => routeCount;
    /// <summary>States during which a phase shift must be refused.</summary>
    public bool CriticalActive => State == ShardState.Held || State == ShardState.Preparing || State == ShardState.Slipping || State == ShardState.Signaling || State == ShardState.Flying || State == ShardState.Approaching || State == ShardState.Inserting || State == ShardState.Returning;
#if UNITY_EDITOR
    public event System.Action EditorBeforeScriptedRelease;
#endif

    XRGrabInteractable grab;
    Rigidbody body;
    Transform homeParent;
    Vector3 homeLocalPosition;
    Quaternion homeLocalRotation;
    bool isHeld, sequenceStarted;
    float heldTime, idleTime, nextHaptic;
    Coroutine activeRoutine;
    XRBaseInputInteractor holdingInput;
    AudioSource chargeVoice, flightVoice;
    MaterialPropertyBlock block;
    Vector3 grabCenterBefore;
    bool measureGrab;
    readonly Vector3[] routeSamples = new Vector3[16 * 24 + 1];
    readonly float[] routeCosts = new float[16 * 24 + 1];
    readonly Vector3[] routePoints = new Vector3[18];
    int routeCount;
    float routeTotal;

    void Awake()
    {
        grab = GetComponent<XRGrabInteractable>(); body = GetComponent<Rigidbody>(); block = new MaterialPropertyBlock();
        if (shardRenderers == null || shardRenderers.Length == 0) shardRenderers = GetComponentsInChildren<MeshRenderer>(true);
        if (shardColliders == null || shardColliders.Length == 0) shardColliders = GetComponentsInChildren<Collider>(true);
        homeParent = transform.parent; homeLocalPosition = transform.localPosition; homeLocalRotation = transform.localRotation;
        if (!flightVFX) flightVFX = GetComponent<PhaseShardFlightVFX>();
    }

    void OnEnable()
    {
        grab.selectEntered.AddListener(OnSelectEntered);
        grab.selectExited.AddListener(OnSelectExited);
    }

    void OnDisable()
    {
        grab.selectEntered.RemoveListener(OnSelectEntered);
        grab.selectExited.RemoveListener(OnSelectExited);
        if (activeRoutine != null) StopCoroutine(activeRoutine);
        activeRoutine = null; isHeld = false; heldTime = 0;
        flightVFX?.ResetEffects(); StopVoices();
        if (portal) portal.SetShardArrivalCue(shardId, 0);
        SetTransitDoors(false);
        if (!IsInserted && (sequenceStarted || State == ShardState.Held || State == ShardState.Returning))
        {
            sequenceStarted = false;
            transform.SetParent(homeParent, true);
            transform.localPosition = homeLocalPosition; transform.localRotation = homeLocalRotation;
            State = ShardState.Available; SetColliders(true); grab.enabled = true; idleTime = 0;
        }
    }

    /// <summary>Materializer gate. While unavailable the shard is visible but cannot be selected.</summary>
    public void SetAvailable(bool value)
    {
        if (!grab) Awake();
        if (sequenceStarted || IsInserted) return;
        State = value ? ShardState.Available : ShardState.Materializing;
        grab.enabled = value; SetColliders(value);
        if (value) { homeParent = transform.parent; homeLocalPosition = transform.localPosition; homeLocalRotation = transform.localRotation; idleTime = 0; }
    }

    void Update()
    {
        if (State == ShardState.Available) Idle(Time.deltaTime);
        float pulse = .5f + .5f * Mathf.Sin(Time.time * 1.4f * Mathf.PI);
        float emission = Mathf.Lerp(minimumEmission, maximumEmission, pulse) * (1f + HoldProgress * .9f + (State >= ShardState.Preparing && State <= ShardState.Inserting ? .6f : 0f));
        SetEmission(emissionColor * emission);
        if (!isHeld || sequenceStarted) return;
        heldTime += Time.deltaTime;
        if (Time.time >= nextHaptic) { nextHaptic = Time.time + .12f; PhaseHaptics.Pulse(holdingInput, Mathf.Lerp(.03f, .16f, HoldProgress), .04f); }
        if (heldTime < holdDuration) return;
        sequenceStarted = true; isHeld = false;
        activeRoutine = StartCoroutine(PlaySequence());
    }

    void LateUpdate()
    {
        if (!measureGrab) return;
        measureGrab = false;
        // Grab smoothness: the visual centre must not jump on the first held frame (attach ease-in).
        MaxGrabJump = Mathf.Max(MaxGrabJump, Vector3.Distance(grabCenterBefore, VisualCenter));
    }

    void Idle(float dt)
    {
        idleTime += dt;
        var basePos = homeParent ? homeParent.TransformPoint(homeLocalPosition) : homeLocalPosition;
        float y = Mathf.Sin(idleTime * hoverSpeed * Mathf.PI * 2f) * hoverHeight;
        // Rotate about the visual centre so the crystal does not orbit its pivot.
        var center = VisualCenter;
        transform.RotateAround(center, Vector3.up, rotationSpeed * dt);
        var p = transform.position; p.y = basePos.y + y; transform.position = p;
    }

    public Vector3 VisualCenter
    {
        get
        {
            Bounds b = default; bool first = true;
            foreach (var r in shardRenderers) if (r && r.enabled) { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); }
            return first ? transform.position : b.center;
        }
    }

    void SetEmission(Color c)
    {
        foreach (var r in shardRenderers) { if (!r) continue; r.GetPropertyBlock(block); block.SetColor("_EmissionColor", c); r.SetPropertyBlock(block); }
    }

    void OnSelectEntered(SelectEnterEventArgs args)
    {
        if (sequenceStarted || IsInserted || State != ShardState.Available) return;
        if (activeRoutine != null) { StopCoroutine(activeRoutine); activeRoutine = null; }
        grabCenterBefore = VisualCenter; measureGrab = true;
        isHeld = true; GrabCount++; holdingInput = args.interactorObject as XRBaseInputInteractor;
        State = ShardState.Held; heldTime = 0; nextHaptic = 0;
        SetTransitDoors(true);
        if (audioSet)
        {
            audioSet.Play(PhaseAudio.Cue.ShardGrab, VisualCenter);
            if (!chargeVoice) chargeVoice = audioSet.CreateLoop(PhaseAudio.Cue.HoldCharge, transform, "Shard hold charge voice");
            chargeVoice.loop = false; chargeVoice.volume = audioSet.CueVolume(PhaseAudio.Cue.HoldCharge); chargeVoice.time = 0; chargeVoice.Play();
        }
        PhaseHaptics.Pulse(holdingInput, .08f, .04f);
    }

    void OnSelectExited(SelectExitEventArgs args)
    {
        isHeld = false;
        if (sequenceStarted || IsInserted || State != ShardState.Held) return;
        heldTime = 0;
        if (chargeVoice) chargeVoice.Stop();
        if (gameObject.activeInHierarchy) activeRoutine = StartCoroutine(ReturnHome());
    }

    IEnumerator ReturnHome()
    {
        State = ShardState.Returning;
        SetTransitDoors(false); flightVFX?.ResetEffects();
        grab.enabled = false; PrepareBody();
        Vector3 from = transform.position; Quaternion fromRot = transform.rotation;
        Vector3 to = homeParent ? homeParent.TransformPoint(homeLocalPosition) : homeLocalPosition;
        Quaternion toRot = homeParent ? homeParent.rotation * homeLocalRotation : homeLocalRotation;
        for (float e = 0; e < returnDuration; e += Time.deltaTime)
        {
            float t = Smooth(e / returnDuration);
            transform.SetPositionAndRotation(Vector3.LerpUnclamped(from, to, t), Quaternion.SlerpUnclamped(fromRot, toRot, t));
            yield return null;
        }
        transform.SetParent(homeParent, true);
        transform.localPosition = homeLocalPosition; transform.localRotation = homeLocalRotation;
        grab.enabled = true; SetColliders(true); idleTime = 0;
        State = ShardState.Available; ReturnCount++; activeRoutine = null;
    }

    IEnumerator PlaySequence()
    {
        if (!snapPoint) { Debug.LogError("[PhaseShard] Snap point missing.", this); sequenceStarted = false; yield return ReturnHome(); yield break; }
        float started = Time.time;
        State = ShardState.Preparing;
        flightVFX?.Begin();
        for (float e = 0; e < preparationDuration; e += Time.deltaTime)
        {
            float t = Mathf.Clamp01(e / Mathf.Max(.001f, preparationDuration));
            flightVFX?.Charge(t);
            if (Time.time >= nextHaptic) { nextHaptic = Time.time + .1f; PhaseHaptics.Pulse(holdingInput, Mathf.Lerp(.14f, .2f, t), .045f); }
            yield return null;
        }
#if UNITY_EDITOR
        EditorBeforeScriptedRelease?.Invoke();
#endif
        grab.enabled = false; State = ShardState.Slipping; SetColliders(false); PrepareBody();
        transform.SetParent(null, true);
        if (audioSet) audioSet.Play(PhaseAudio.Cue.Slip, VisualCenter);
        Vector3 start = transform.position; Quaternion startRot = transform.rotation;
        Vector3 snap = snapPoint.position; Quaternion snapRot = snapPoint.rotation;
        Vector3 approach = approachPoint ? approachPoint.position : snap + (start - snap).normalized * .12f;
        Quaternion approachRot = approachPoint ? approachPoint.rotation : snapRot;
        // Route begins at the waypoint actually reachable from the hand (no wall crossing back).
        RouteStartIndex = FirstReachableWaypoint(VisualCenter);
        Vector3 firstTarget = RouteStartIndex < flightWaypoints.Length && flightWaypoints[RouteStartIndex] ? flightWaypoints[RouteStartIndex].position : approach;
        Vector3 departure = Vector3.up * slipLift + (firstTarget - start).normalized * slipTowardRoute;
        float clearance = departure.magnitude; var center = VisualCenter;
        if (clearance > .001f)
        {
            int n = Physics.SphereCastNonAlloc(center, .08f, departure / clearance, castHits, clearance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = castHits[i].collider; if (!c || c.transform.IsChildOf(transform)) continue;
                if (holdingInput && c.transform.root == holdingInput.transform.root) continue;
                clearance = Mathf.Min(clearance, Mathf.Max(0, castHits[i].distance - .015f));
            }
        }
        Vector3 slip = start + departure.normalized * clearance;
        Quaternion slipRot = Facing(firstTarget - slip, startRot);
        yield return MoveLinear(start, startRot, slip, slipRot, slipDuration);

        Vector3 preApproach = approach + (approach - snap).normalized * .3f;
        BuildRoute(slip, preApproach);
        State = ShardState.Signaling;
        for (float e = 0; e < signalDuration; e += Time.deltaTime)
        {
            float t = Mathf.Clamp01(e / Mathf.Max(.001f, signalDuration));
            flightVFX?.Signal(routeSamples, routeCount, t);
            if (portal) portal.SetShardArrivalCue(shardId, Mathf.Sin(t * Mathf.PI) * .7f);
            yield return null;
        }
        flightVFX?.StartFlight();
        if (portal) portal.SetShardArrivalCue(shardId, 0);
        PhaseHaptics.Pulse(holdingInput, .2f, .06f);
        if (audioSet)
        {
            if (!flightVoice) flightVoice = audioSet.CreateLoop(PhaseAudio.Cue.Flyby, transform, "Shard flyby voice");
            flightVoice.loop = false; flightVoice.volume = audioSet.CueVolume(PhaseAudio.Cue.Flyby); flightVoice.time = 0; flightVoice.Play();
        }
        State = ShardState.Flying;
        float mainStarted = Time.time;
        yield return MoveAlongRoute(slipRot, approachRot, preApproach);
        LastMainFlightSeconds = Time.time - mainStarted;

        State = ShardState.Approaching;
        flightVFX?.Approach();
        if (portal) portal.SetShardArrivalCue(shardId, .7f);
        if (audioSet) audioSet.Play(PhaseAudio.Cue.PortalApproach, approach);
        yield return MoveLinear(preApproach, approachRot, approach, approachRot, approachDuration);

        State = ShardState.Inserting;
        yield return MoveLinear(approach, approachRot, snap, snapRot, insertionDuration);
        transform.SetParent(snapPoint, true);
        transform.SetPositionAndRotation(snapPoint.position, snapPoint.rotation);

        IsInserted = true; SetTransitDoors(false); StopVoices();
        State = ShardState.Inserted; InsertionCount++;
        LastTravelSeconds = Time.time - started; activeRoutine = null;
        flightVFX?.Land(VisualCenter, snapPoint.position - approach);
        if (audioSet) audioSet.Play(PhaseAudio.Cue.LandingImpact, snap);
        PhaseHaptics.Pulse(holdingInput, .3f, .1f);
        if (portal) { portal.SetShardArrivalCue(shardId, 0); portal.ArmShardArrival(shardId); portal.TryRegisterShard(shardId); }
    }

    readonly RaycastHit[] castHits = new RaycastHit[12];

    int FirstReachableWaypoint(Vector3 from)
    {
        if (flightWaypoints == null) return 0;
        // Prefer the latest waypoint with a clear line from the hand (skips points behind the player).
        int best = 0;
        for (int i = 0; i < flightWaypoints.Length; i++)
        {
            var w = flightWaypoints[i]; if (!w) continue;
            if (Vector3.Distance(from, w.position) > 6f) continue;
            if (ClearLine(from, w.position)) best = i;
            else if (i > best) break;
        }
        return best;
    }

    bool ClearLine(Vector3 a, Vector3 b)
    {
        var d = b - a; float len = d.magnitude; if (len < .01f) return true;
        int n = Physics.SphereCastNonAlloc(a, .06f, d / len, castHits, len, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = castHits[i].collider; if (!c || c.transform.IsChildOf(transform)) continue;
            if (holdingInput && c.transform.root == holdingInput.transform.root) continue;
            if (IsDoorLeaf(c.transform)) continue; // doors are opened by transit requests
            return false;
        }
        return true;
    }

    bool IsDoorLeaf(Transform t)
    {
        if (transitDoors == null) return false;
        foreach (var d in transitDoors) if (d && t.IsChildOf(d.transform)) return true;
        return false;
    }

    void BuildRoute(Vector3 start, Vector3 end)
    {
        int pc = 0; routePoints[pc++] = start;
        for (int i = RouteStartIndex; i < flightWaypoints.Length && pc < routePoints.Length - 1; i++) if (flightWaypoints[i]) routePoints[pc++] = flightWaypoints[i].position;
        routePoints[pc++] = end;
        const int resolution = 24;
        routeCount = (pc - 1) * resolution + 1; routeSamples[0] = start; routeCosts[0] = 0; routeTotal = 0;
        for (int s = 0; s < pc - 1; s++)
        {
            Vector3 a = routePoints[s], b = routePoints[s + 1];
            float length = Vector3.Distance(a, b);
            Vector3 m0 = (b - routePoints[Mathf.Max(0, s - 1)]).normalized * length * .5f;
            Vector3 m1 = (routePoints[Mathf.Min(pc - 1, s + 2)] - a).normalized * length * .5f;
            for (int j = 1; j <= resolution; j++)
            {
                float t = j / (float)resolution; int index = s * resolution + j;
                routeSamples[index] = (2 * t * t * t - 3 * t * t + 1) * a + (t * t * t - 2 * t * t + t) * m0 + (-2 * t * t * t + 3 * t * t) * b + (t * t * t - t * t) * m1;
                routeTotal += Vector3.Distance(routeSamples[index - 1], routeSamples[index]);
                routeCosts[index] = routeTotal;
            }
        }
    }

    IEnumerator MoveAlongRoute(Quaternion from, Quaternion to, Vector3 end)
    {
        int index = 1;
        Vector3 socket = snapPoint.position;
        for (float e = 0; e < flightDuration; e += Time.deltaTime)
        {
            float phase = Smooth(e / flightDuration);
            float distance = phase * routeTotal;
            while (index < routeCount - 1 && routeCosts[index] < distance) index++;
            float t = Mathf.InverseLerp(routeCosts[index - 1], routeCosts[index], distance);
            transform.position = Vector3.Lerp(routeSamples[index - 1], routeSamples[index], t);
            Vector3 tangent = routeSamples[Mathf.Min(routeCount - 1, index + 1)] - routeSamples[Mathf.Max(0, index - 2)];
            Quaternion facing = Facing(tangent, from) * Quaternion.AngleAxis(Mathf.Sin(phase * Mathf.PI * 2) * 14f, Vector3.up);
            transform.rotation = Quaternion.Slerp(Quaternion.Slerp(from, facing, Mathf.SmoothStep(0, 1, phase / .15f)), to, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.8f, 1f, phase)));
            float near = Mathf.Clamp01(1f - Vector3.Distance(transform.position, socket) / 3f);
            flightVFX?.Flight(phase, near);
            if (flightVoice) flightVoice.transform.position = transform.position;
            yield return null;
        }
        transform.SetPositionAndRotation(end, to);
    }

    IEnumerator MoveLinear(Vector3 a, Quaternion ar, Vector3 b, Quaternion br, float duration)
    {
        for (float e = 0; e < duration; e += Time.deltaTime)
        {
            float t = Smooth(e / duration);
            transform.SetPositionAndRotation(Vector3.LerpUnclamped(a, b, t), Quaternion.SlerpUnclamped(ar, br, t));
            yield return null;
        }
        transform.SetPositionAndRotation(b, br);
    }

    Quaternion Facing(Vector3 tangent, Quaternion fallback)
    {
        if (tangent.sqrMagnitude < 1e-6f) return fallback;
        var up = Mathf.Abs(Vector3.Dot(tangent.normalized, Vector3.up)) > .97f ? Vector3.forward : Vector3.up;
        return Quaternion.LookRotation(tangent, up) * Quaternion.Euler(flightMeshEuler);
    }

    void PrepareBody()
    {
        if (!body) return;
        body.useGravity = false;
        if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
        body.isKinematic = true;
    }

    void SetColliders(bool value) { if (shardColliders != null) foreach (var c in shardColliders) if (c) c.enabled = value; }
    void SetTransitDoors(bool open) { if (transitDoors != null) foreach (var d in transitDoors) if (d) d.SetTransitRequest(this, open); }
    void StopVoices() { if (chargeVoice) chargeVoice.Stop(); if (flightVoice) flightVoice.Stop(); }
    static float Smooth(float v) { v = Mathf.Clamp01(v); return v * v * (3f - 2f * v); }
}
