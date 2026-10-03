using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[DisallowMultipleComponent]
[RequireComponent(typeof(XRGrabInteractable))]
[RequireComponent(typeof(Rigidbody))]
public sealed class BlueShardGrabSequence : MonoBehaviour
{
    public enum ShardState { Materializing, Available, Held, Returning, Slipping, Flying, Inserting, Inserted, Preparing, Signaling, Approaching }
    public ShardState State { get; private set; } = ShardState.Materializing;
    public float HoldProgress => Mathf.Clamp01(heldTime / holdDuration);
    public Transform SnapPoint => snapPoint;
    public XRGrabInteractable Grab => grabInteractable;
    public float FlightSeconds => flightDuration;
    public int InsertionCount { get; private set; }
    public int ReturnCount { get; private set; }
    public float LastTravelSeconds { get; private set; }
    public float LastMainFlightSeconds { get; private set; }
    public float SequenceSeconds => preparationDuration + slipDuration + signalDuration + flightDuration + approachDuration + insertionDuration;
    public BlueShardFlightVFX FlightVFX => flightVFX;
    public float SnapPositionError => snapPoint ? Vector3.Distance(transform.position, snapPoint.position) : float.PositiveInfinity;
    public float SnapAngleError => snapPoint ? Quaternion.Angle(transform.rotation, snapPoint.rotation) : float.PositiveInfinity;
    [Header("Scene references")]
    [SerializeField] private Transform approachPoint;
    [SerializeField] private Transform snapPoint;
    [SerializeField] private BlueShardIdleEffect idleEffect;
    [SerializeField] private XRGrabInteractable grabInteractable;
    [SerializeField] private Rigidbody shardBody;
    [SerializeField] private Collider[] shardColliders;
    [SerializeField] private BlueShardFlightVFX flightVFX;
    [SerializeField] private PortalProgressController portal;

    [Header("Hold")]
    [SerializeField, Min(0.1f)] private float holdDuration = 2f;
    [SerializeField, Min(0.05f)] private float returnDuration = 0.35f;

    [Header("Flight")]
    [SerializeField, Min(0f)] private float preparationDuration = .5f;
    [SerializeField, Min(0f)] private float signalDuration = .4f;
    [SerializeField, Min(.05f)] private float approachDuration = .6f;
    [SerializeField, Min(0.05f)] private float slipDuration = 0.18f;
    [SerializeField, Min(0f)] private float slipLift = 0.05f;
    [SerializeField, Min(0f)] private float slipTowardSocket = 0.04f;
    [SerializeField, Min(0.1f)] private float flightDuration = 0.75f;
    [SerializeField, Min(0.05f)] private float insertionDuration = 0.28f;
    [SerializeField, Min(0f)] private float arcHeight = 0.18f;
    [SerializeField, Min(0.01f)] private float fallbackApproachDistance = 0.12f;
    [SerializeField] private Transform[] flightWaypoints = new Transform[0];
    [SerializeField] private Vector3 flightMeshEuler = new Vector3(90f, 0f, 0f);
    [SerializeField] private ARAutoDoor[] transitDoors = new ARAutoDoor[0];

    [Header("Result")]
    [SerializeField] private UnityEvent onShardInserted;

    private Transform homeParent;
    private Vector3 homeLocalPosition;
    private Quaternion homeLocalRotation;

    private bool isHeld;
    private bool sequenceStarted;
    private float heldTime;
    private Coroutine activeRoutine;
    private XRBaseInputInteractor holdingInput;
    private Vector3[] routeSamples;
    private float[] routeCosts;
    private float routeTotalCost;

    public bool IsInserted { get; private set; }
#if UNITY_EDITOR
    public event System.Action EditorBeforeScriptedRelease;
#endif

    private void Reset()
    {
        FindReferences();
    }

    private void Awake()
    {
        FindReferences();

        homeParent = transform.parent;
        homeLocalPosition = transform.localPosition;
        homeLocalRotation = transform.localRotation;
    }

    private void OnEnable()
    {
        if (grabInteractable == null)
            return;

        grabInteractable.selectEntered.AddListener(HandleSelectEntered);
        grabInteractable.selectExited.AddListener(HandleSelectExited);
    }

    private void OnDisable()
    {
        if (grabInteractable == null)
            return;

        grabInteractable.selectEntered.RemoveListener(HandleSelectEntered);
        grabInteractable.selectExited.RemoveListener(HandleSelectExited);
        if (activeRoutine != null) StopCoroutine(activeRoutine);
        activeRoutine = null;
        isHeld = false;
        heldTime = 0f;
        flightVFX?.ResetEffects();
        if(portal)portal.SetBlueArrivalCue(0);
        SetTransitDoors(false);
        if (!IsInserted && (sequenceStarted || State == ShardState.Held || State == ShardState.Returning))
        {
            sequenceStarted = false;
            transform.SetParent(homeParent, true);
            transform.localPosition = homeLocalPosition;
            transform.localRotation = homeLocalRotation;
            State = ShardState.Available;
            SetCollidersEnabled(true);
            grabInteractable.enabled = true;
            idleEffect?.SetActivation(0);
            idleEffect?.ResumeMovementFromCurrentPosition();
        }
    }

    public void SetAvailable(bool value)
    {
        FindReferences();
        if (sequenceStarted || IsInserted) return;
        State = value ? ShardState.Available : ShardState.Materializing;
        grabInteractable.enabled = value;
        SetCollidersEnabled(value);
        if (value)
        {
            homeParent = transform.parent;
            homeLocalPosition = transform.localPosition;
            homeLocalRotation = transform.localRotation;
        }
    }

    private void Update()
    {
        if (!isHeld || sequenceStarted)
            return;

        heldTime += Time.deltaTime;
        idleEffect?.SetActivation(HoldProgress);

        if (heldTime < holdDuration)
            return;

        sequenceStarted = true;
        isHeld = false;
        activeRoutine = StartCoroutine(PlayInsertionSequence());
    }

    private void HandleSelectEntered(SelectEnterEventArgs eventArgs)
    {
        if (sequenceStarted || IsInserted || State != ShardState.Available)
            return;

        if (activeRoutine != null)
        {
            StopCoroutine(activeRoutine);
            activeRoutine = null;
        }

        isHeld = true;
        holdingInput=eventArgs.interactorObject as XRBaseInputInteractor;
        State = ShardState.Held;
        SetTransitDoors(true);
        heldTime = 0f;
        idleEffect?.PauseMovement();
    }

    private void HandleSelectExited(SelectExitEventArgs eventArgs)
    {
        isHeld = false;

        if (sequenceStarted || IsInserted)
            return;

        if (State != ShardState.Held) return;

        heldTime = 0f;

        if (gameObject.activeInHierarchy)
            activeRoutine = StartCoroutine(ReturnHome());
    }

    private IEnumerator ReturnHome()
    {
        State = ShardState.Returning;
        SetTransitDoors(false);
        idleEffect?.SetActivation(0f);
        flightVFX?.ResetEffects();
        if(portal)portal.SetBlueArrivalCue(0);
        grabInteractable.enabled = false;
        PrepareBodyForScriptedMovement();

        Vector3 startPosition = transform.position;
        Quaternion startRotation = transform.rotation;
        Vector3 targetPosition = GetHomeWorldPosition();
        Quaternion targetRotation = GetHomeWorldRotation();

        float elapsed = 0f;

        while (elapsed < returnDuration)
        {
            elapsed += Time.deltaTime;
            float t = Smooth01(elapsed / returnDuration);

            transform.position = Vector3.LerpUnclamped(
                startPosition,
                targetPosition,
                t
            );

            transform.rotation = Quaternion.SlerpUnclamped(
                startRotation,
                targetRotation,
                t
            );

            yield return null;
        }

        transform.SetParent(homeParent, true);
        transform.localPosition = homeLocalPosition;
        transform.localRotation = homeLocalRotation;

        idleEffect?.ResumeMovementFromCurrentPosition();
        grabInteractable.enabled = true;
        SetCollidersEnabled(true);
        State = ShardState.Available;
        ReturnCount++;
        activeRoutine = null;
    }

    private IEnumerator PlayInsertionSequence()
    {
        if (snapPoint == null)
        {
            Debug.LogError(
                "BlueShardGrabSequence: Snap Point is not assigned.",
                this
            );

            sequenceStarted = false;
            yield return ReturnHome();
            yield break;
        }

        idleEffect?.PauseMovement();
        float travelStarted = Time.time;
        State = ShardState.Preparing;
        flightVFX?.Begin(holdingInput);
        // Keep XRI tracking the palm while the energy builds; no forced camera motion.
        for(float elapsed=0;elapsed<preparationDuration;elapsed+=Time.deltaTime)
        {
            float t=Mathf.Clamp01(elapsed/Mathf.Max(.001f,preparationDuration));
            idleEffect?.SetActivation(.65f+.35f*Mathf.Sin(t*Mathf.PI));
            flightVFX?.Charge(t);
            yield return null;
        }
#if UNITY_EDITOR
        EditorBeforeScriptedRelease?.Invoke();
#endif
        grabInteractable.enabled = false;
        State = ShardState.Slipping;
        SetCollidersEnabled(false);
        PrepareBodyForScriptedMovement();

        transform.SetParent(null, true);

        Vector3 startPosition = transform.position;
        Quaternion startRotation = transform.rotation;

        Vector3 snapPosition = snapPoint.position;
        Quaternion snapRotation = snapPoint.rotation;

        Vector3 approachPosition;
        Quaternion approachRotation;

        if (approachPoint != null)
        {
            approachPosition = approachPoint.position;
            approachRotation = approachPoint.rotation;
        }
        else
        {
            Vector3 awayFromSocket = startPosition - snapPosition;

            if (awayFromSocket.sqrMagnitude < 0.0001f)
                awayFromSocket = -snapPoint.forward;

            approachPosition =
                snapPosition +
                awayFromSocket.normalized * fallbackApproachDistance;

            approachRotation = snapRotation;
        }

        Vector3 directionToSocket = approachPosition - startPosition;
        Vector3 slipPosition = startPosition + Vector3.up * slipLift;

        if (directionToSocket.sqrMagnitude > 0.0001f)
        {
            slipPosition +=
                directionToSocket.normalized * slipTowardSocket;
        }

        // Limit the short palm departure against nearby geometry. The authored
        // doorway route remains independent of the head's current orientation.
        var visual=GetComponentInChildren<MeshRenderer>();
        Vector3 center=visual?visual.bounds.center:startPosition;
        Vector3 departure=slipPosition-startPosition;
        float clearance=departure.magnitude;
        if(clearance>.001f)
            foreach(var hit in Physics.SphereCastAll(center,.10f,departure/clearance,clearance,~0,QueryTriggerInteraction.Ignore))
                if(!hit.collider.transform.IsChildOf(transform)&&!(holdingInput&&hit.collider.transform.root==holdingInput.transform.root))
                    clearance=Mathf.Min(clearance,Mathf.Max(0,hit.distance-.015f));
        slipPosition=startPosition+departure.normalized*clearance;
        Vector3 routeDirection=flightWaypoints!=null&&flightWaypoints.Length>0&&flightWaypoints[0]?flightWaypoints[0].position-slipPosition:directionToSocket;
        Quaternion slipRotation = FlightFacing(routeDirection,startRotation);

        yield return MoveLinear(
            startPosition,
            startRotation,
            slipPosition,
            slipRotation,
            slipDuration
        );

        Vector3 preApproach=approachPosition+(approachPosition-snapPosition).normalized*.3f;
        BuildRoute(slipPosition,preApproach);
        State = ShardState.Signaling;
        for(float elapsed=0;elapsed<signalDuration;elapsed+=Time.deltaTime)
        {
            float t=Mathf.Clamp01(elapsed/Mathf.Max(.001f,signalDuration));
            flightVFX?.Signal(routeSamples,t);
            if(portal)portal.SetBlueArrivalCue(Mathf.Sin(t*Mathf.PI));
            yield return null;
        }
        flightVFX?.StartFlight();
        if(portal)portal.SetBlueArrivalCue(0);
        State = ShardState.Flying;
        float mainFlightStarted=Time.time;
        yield return MoveAlongRoute(slipPosition,preApproach,slipRotation,approachRotation);
        LastMainFlightSeconds=Time.time-mainFlightStarted;

        State=ShardState.Approaching;
        flightVFX?.Approach();
        if(portal)portal.SetBlueArrivalCue(.65f);
        yield return MoveLinear(preApproach,approachRotation,approachPosition,approachRotation,approachDuration);

        State = ShardState.Inserting;
        yield return MoveLinear(
            approachPosition,
            approachRotation,
            snapPosition,
            snapRotation,
            insertionDuration
        );

        transform.position = snapPosition;
        transform.rotation = snapRotation;
        transform.SetParent(snapPoint, true);
        transform.position = snapPoint.position;
        transform.rotation = snapPoint.rotation;

        IsInserted = true;
        SetTransitDoors(false);
        idleEffect?.SetActivation(0f);
        State = ShardState.Inserted;
        InsertionCount++;
        LastTravelSeconds = Time.time - travelStarted;
        activeRoutine = null;
        flightVFX?.Land();
        onShardInserted?.Invoke();
    }

    private IEnumerator MoveLinear(
        Vector3 fromPosition,
        Quaternion fromRotation,
        Vector3 toPosition,
        Quaternion toRotation,
        float duration
    )
    {
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Smooth01(elapsed / duration);

            transform.position = Vector3.LerpUnclamped(
                fromPosition,
                toPosition,
                t
            );

            transform.rotation = Quaternion.SlerpUnclamped(
                fromRotation,
                toRotation,
                t
            );

            yield return null;
        }

        transform.position = toPosition;
        transform.rotation = toRotation;
    }

    private IEnumerator MoveAlongCurve(
        Vector3 start,
        Vector3 control,
        Vector3 end,
        Quaternion startRotation,
        Quaternion endRotation,
        float duration
    )
    {
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Smooth01(elapsed / duration);

            transform.position = QuadraticBezier(
                start,
                control,
                end,
                t
            );

            Vector3 tangent = 2f * ((1f - t) * (control - start) + t * (end - control));
            Quaternion facing = FlightFacing(tangent, startRotation);
            float alignStart = Mathf.SmoothStep(0f, 1f, t / 0.18f);
            float alignEnd = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.72f, 1f, t));
            transform.rotation = Quaternion.Slerp(Quaternion.Slerp(startRotation, facing, alignStart), endRotation, alignEnd);

            yield return null;
        }

        transform.position = end;
        transform.rotation = endRotation;
    }

    private void PrepareBodyForScriptedMovement()
    {
        if (shardBody == null)
            return;

        shardBody.useGravity = false;
        // Unity rejects velocity writes on a kinematic body.
        if (!shardBody.isKinematic)
        {
            shardBody.linearVelocity = Vector3.zero;
            shardBody.angularVelocity = Vector3.zero;
        }
        shardBody.isKinematic = true;
    }

    Quaternion FlightFacing(Vector3 tangent, Quaternion fallback)
    {
        if (tangent.sqrMagnitude < 0.000001f) return fallback;
        var up = Mathf.Abs(Vector3.Dot(tangent.normalized, Vector3.up)) > 0.97f ? Vector3.forward : Vector3.up;
        return Quaternion.LookRotation(tangent, up) * Quaternion.Euler(flightMeshEuler);
    }

    void SetTransitDoors(bool open)
    {
        if (transitDoors == null) return;
        foreach (var door in transitDoors) if (door) door.SetTransitRequest(this, open);
    }

    void BuildRoute(Vector3 start,Vector3 end)
    {
        var points = new System.Collections.Generic.List<Vector3> { start };
        if(flightWaypoints!=null)foreach (var waypoint in flightWaypoints) if (waypoint) points.Add(waypoint.position);
        points.Add(end);
        const int resolution=32;
        routeSamples=new Vector3[(points.Count-1)*resolution+1];
        routeCosts=new float[routeSamples.Length];
        routeSamples[0]=start;routeTotalCost=0;
        for(int segment=0;segment<points.Count-1;segment++)
        {
            Vector3 a=points[segment],b=points[segment+1];
            float length=Vector3.Distance(a,b);
            Vector3 m0=(b-points[Mathf.Max(0,segment-1)]).normalized*length*.35f;
            Vector3 m1=(points[Mathf.Min(points.Count-1,segment+2)]-a).normalized*length*.35f;
            for(int j=1;j<=resolution;j++)
            {
                float t=j/(float)resolution;int index=segment*resolution+j;
                routeSamples[index]=(2*t*t*t-3*t*t+1)*a+(t*t*t-2*t*t+t)*m0+(-2*t*t*t+3*t*t)*b+(t*t*t-t*t)*m1;
                if(points.Count==2)routeSamples[index]=QuadraticBezier(start,(start+end)*.5f+Vector3.up*arcHeight,end,t);
                float weight=1;
                if(transitDoors!=null)foreach(var door in transitDoors)if(door)
                {
                    Vector3 delta=routeSamples[index]-door.transform.position;delta.y=0;
                    weight+=.65f*Mathf.Exp(-delta.sqrMagnitude/(.7f*.7f));
                }
                routeTotalCost+=Vector3.Distance(routeSamples[index-1],routeSamples[index])*weight;
                routeCosts[index]=routeTotalCost;
            }
        }
    }

    IEnumerator MoveAlongRoute(Vector3 start, Vector3 end, Quaternion from, Quaternion to)
    {
        int index=1;
        for (float elapsed = 0; elapsed < flightDuration; elapsed += Time.deltaTime)
        {
            float phase = Smooth01(elapsed / flightDuration);
            float distance=phase*routeTotalCost;
            while(index<routeCosts.Length-1&&routeCosts[index]<distance)index++;
            float t=Mathf.InverseLerp(routeCosts[index-1],routeCosts[index],distance);
            transform.position=Vector3.Lerp(routeSamples[index-1],routeSamples[index],t);
            Vector3 tangent=routeSamples[Mathf.Min(routeSamples.Length-1,index+1)]-routeSamples[Mathf.Max(0,index-2)];
            Quaternion facing = FlightFacing(tangent, from)*Quaternion.AngleAxis(Mathf.Sin(phase*Mathf.PI*2)*12f,Vector3.up);
            transform.rotation = Quaternion.Slerp(Quaternion.Slerp(from, facing, Mathf.SmoothStep(0,1,phase/0.15f)), to, Mathf.SmoothStep(0,1,Mathf.InverseLerp(0.78f,1f,phase)));
            flightVFX?.Flight(phase);
            yield return null;
        }
        transform.SetPositionAndRotation(end, to);
    }

    private void SetCollidersEnabled(bool value)
    {
        if (shardColliders == null)
            return;

        foreach (Collider shardCollider in shardColliders)
        {
            if (shardCollider != null)
                shardCollider.enabled = value;
        }
    }

    private Vector3 GetHomeWorldPosition()
    {
        return homeParent != null
            ? homeParent.TransformPoint(homeLocalPosition)
            : homeLocalPosition;
    }

    private Quaternion GetHomeWorldRotation()
    {
        return homeParent != null
            ? homeParent.rotation * homeLocalRotation
            : homeLocalRotation;
    }

    private void FindReferences()
    {
        if (grabInteractable == null)
            grabInteractable = GetComponent<XRGrabInteractable>();

        if (shardBody == null)
            shardBody = GetComponent<Rigidbody>();

        if (idleEffect == null)
            idleEffect = GetComponent<BlueShardIdleEffect>();
        if(flightVFX==null)flightVFX=GetComponent<BlueShardFlightVFX>();

        if (shardColliders == null || shardColliders.Length == 0)
        {
            shardColliders = GetComponentsInChildren<Collider>(true);
        }
    }

    private static float Smooth01(float value)
    {
        value = Mathf.Clamp01(value);
        return value * value * (3f - 2f * value);
    }

    private static Vector3 QuadraticBezier(
        Vector3 start,
        Vector3 control,
        Vector3 end,
        float t
    )
    {
        float oneMinusT = 1f - t;

        return
            oneMinusT * oneMinusT * start +
            2f * oneMinusT * t * control +
            t * t * end;
    }
}
