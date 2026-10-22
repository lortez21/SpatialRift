using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

/// <summary>
/// Maingame_MR side of the intro. Only acts when MainMenu_MR handed off (START → black → activation);
/// opening Maingame_MR directly keeps the original startup and raises GameplayStarted.
/// <para>Arrival point = the EXISTING game start at the entrance: QuestTrackingBootstrap performs its one
/// startup alignment (its own spawnFloor ≈ (-0.577, 0, -21.684), QuestStartupForward, Floor tracking, absolute
/// +0.18 m) under its own black view. The authored forward marker faces the closed entrance door; no second
/// alignment is added. In the Editor the
/// bootstrap is inactive by design and the rig simply stays at its authored entrance pose (no move at all).
/// Main Camera is never written.</para>
/// <para>Then a SEPARATE temporary Vefects Portal 01 (wrapper VFX_IntroPortal01, root object of this system,
/// never a child of PortalSystem, never touching PortalProgressController / sockets / Portal_Active_Purple)
/// stands at a fixed floor anchor in front of the closed entrance door, facing the spawn. Fade in from black, short unstable hold,
/// SFX_IntroPortal_Collapse with the Vefects Fade Out while it shrinks, then the temporary objects are disabled.
/// Locomotion/turn, the X phase shift and all interactors are blocked during the arrival and restored after.</para>
/// </summary>
[DefaultExecutionOrder(-20100)] // before QuestTrackingBootstrap (-20000): capture authored locomotion states
[DisallowMultipleComponent]
public sealed class IntroArrival : MonoBehaviour
{
    public XROrigin origin;
    public QuestTrackingBootstrap bootstrap;
    public RealityShiftController reality;
    [Tooltip("Temporary free-standing intro portal (Vefects Portal 01 wrapper). Root-level, inactive by default.")]
    public IntroPortalVFX portal;
    [Tooltip("Fixed floor position and orientation in front of the closed entrance door. +Z points toward the door, -Z toward the player. Never follows the head.")]
    public Transform portalFloorAnchor;
    [Tooltip("Preferred horizontal distance head → portal plane; shortened down to minDistance if geometry is in the way.")]
    public float portalDistance = 1.3f, minPortalDistance = .95f;
    [Tooltip("Arrival-only portal height. The menu portal prefab and permanent portal are unchanged.")]
    [Min(.5f)] public float arrivalPortalHeight = 2.4f;
    [Min(0)] public float portalFloorClearance = .08f;
    public AudioSource collapseAudio;         // 3D at the temporary portal, SFX group
    public AudioClip collapseClip;
    public Mesh overlaySphere;
    public Material overlayMaterial;
    [Header("Timing")]
    public float fadeInSeconds = .9f;
    public float holdSeconds = 1.4f;
    public float collapseSeconds = 1.8f;
    public float fadeOutTail = 1.4f;
    public float trackingTimeout = 15f;

    public enum Phase { Inactive, WaitingForAlignment, FadingIn, Holding, Collapsing, Done }
    public Phase Current { get; private set; } = Phase.Inactive;
    public bool HandoffConsumed { get; private set; }
    public bool LocksActive { get; private set; }
    public Vector3 ArrivalHead { get; private set; }
    public Vector3 ArrivalOrigin { get; private set; }
    public float ArrivalYaw { get; private set; }
    public bool ArrivalSpaceClear { get; private set; }
    public string ArrivalObstacle { get; private set; } = "";
    public int AlignmentMoves { get; private set; }
    public float BlackSince { get; private set; }
    public float CollapseSfxAt { get; private set; } = -1;
    public float PortalVisibleAt { get; private set; } = -1;
    public float CompletedAt { get; private set; } = -1;
    public Vector3 PortalPosition { get; private set; }
    public float PortalHeadDistance { get; private set; } = -1;
    public bool PortalSpaceClear { get; private set; }
    public string PortalObstacle { get; private set; } = "";
    public ComfortOverlay Overlay { get; private set; }
    /// <summary>Every locomotion/turn provider is back in its authored enabled state.</summary>
    public bool LocomotionMatchesAuthored
    {
        get
        {
            if (locomotion == null) return true;
            for (int i = 0; i < locomotion.Length; i++) if (locomotion[i] && locomotion[i].enabled != locomotionAuthored[i]) return false;
            return true;
        }
    }

    LocomotionProvider[] locomotion;
    bool[] locomotionAuthored;
    XRBodyTransformer body;
    bool bodyAuthored;
    XRBaseInteractor[] interactors;
    bool[] hoverWas, selectWas, activateWas;
    bool realityWas;

    void Awake()
    {
        if (portal) portal.gameObject.SetActive(false);
        if (!SpatialRiftFlow.ConsumeIntroHandoff())
        {
            // Maingame_MR opened directly (Editor QA, development): original startup, gameplay available at once.
            enabled = false; SpatialRiftFlow.RaiseGameplayStarted(); return;
        }
        HandoffConsumed = true;
        if (!origin) origin = FindFirstObjectByType<XROrigin>();
        if (!bootstrap && origin) bootstrap = origin.GetComponent<QuestTrackingBootstrap>();
        // Authored enabled states, captured before the bootstrap gates locomotion in its Awake.
        locomotion = origin.GetComponentsInChildren<LocomotionProvider>(true);
        locomotionAuthored = new bool[locomotion.Length];
        for (int i = 0; i < locomotion.Length; i++) locomotionAuthored[i] = locomotion[i] && locomotion[i].enabled;
        // Body (capsule) updates stay off under black until the head pose is valid — same as the bootstrap gate.
        body = origin.GetComponentInChildren<XRBodyTransformer>(true);
        bodyAuthored = body && body.enabled;
        if (body) body.enabled = false;
        Overlay = ComfortOverlay.Create(origin.Camera, overlaySphere, overlayMaterial, "Arrival comfort overlay (runtime)");
        Overlay.Set(0, 0, 1); BlackSince = Time.unscaledTime;
        Current = Phase.WaitingForAlignment;
        Debug.Log("[IntroArrival] Handoff from MainMenu_MR: arriving at the existing entrance start " + (bootstrap ? bootstrap.spawnFloor.ToString("F3") : "?") + " under black.");
    }

    void Start() { if (HandoffConsumed) StartCoroutine(Run()); }

    void Update()
    {
        // The bootstrap may release locomotion once tracking is ready; keep it locked until the intro ends.
        if (!LocksActive) return;
        for (int i = 0; i < locomotion.Length; i++) if (locomotion[i] && locomotion[i].enabled) locomotion[i].enabled = false;
        if (body && body.enabled) body.enabled = false;
    }

    void Lock()
    {
        LocksActive = true;
        if (reality) { realityWas = reality.enabled; reality.enabled = false; } // no X phase shift during the intro
        interactors = origin.GetComponentsInChildren<XRBaseInteractor>(true);
        hoverWas = new bool[interactors.Length]; selectWas = new bool[interactors.Length]; activateWas = new bool[interactors.Length];
        for (int i = 0; i < interactors.Length; i++)
        {
            var it = interactors[i]; if (!it) continue;
            hoverWas[i] = it.allowHover; selectWas[i] = it.allowSelect; it.allowHover = false; it.allowSelect = false;
            if (it is XRBaseInputInteractor input) { activateWas[i] = input.allowActivate; input.allowActivate = false; }
        }
        for (int i = 0; i < locomotion.Length; i++) if (locomotion[i]) locomotion[i].enabled = false;
    }

    void Unlock()
    {
        for (int i = 0; i < interactors.Length; i++)
        {
            var it = interactors[i]; if (!it) continue;
            it.allowHover = hoverWas[i]; it.allowSelect = selectWas[i];
            if (it is XRBaseInputInteractor input) input.allowActivate = activateWas[i];
        }
        for (int i = 0; i < locomotion.Length; i++) if (locomotion[i]) locomotion[i].enabled = locomotionAuthored[i];
        if (reality) reality.enabled = realityWas;
        if (body) body.enabled = bodyAuthored;
        LocksActive = false;
    }

    /// <summary>Floor-standing arrival portal; distance shortened if its full-sized volume would hit geometry.</summary>
    void PlacePortal(Transform eye, float floorY)
    {
        // Resize this independent instance, not ScaleRoot (which the VFX owns for its collapse animation).
        // Updating the measured dimensions also keeps clearance tests consistent with the larger effect.
        float ratio = arrivalPortalHeight / Mathf.Max(.01f, portal.visualHeight);
        portal.transform.localScale *= ratio;
        portal.visualHeight *= ratio; portal.visualWidth *= ratio;
        var half = new Vector3(portal.visualWidth * .5f, portal.visualHeight * .5f, .2f);
        if (portalFloorAnchor)
        {
            var direction = Vector3.ProjectOnPlane(portalFloorAnchor.forward, Vector3.up).normalized;
            var fixedRotation = Quaternion.LookRotation(direction, Vector3.up);
            PortalPosition = portalFloorAnchor.position + Vector3.up * (portalFloorClearance + portal.visualHeight * .5f);
            PortalObstacle = ObstacleAt(PortalPosition, half, fixedRotation);
            PortalSpaceClear = PortalObstacle.Length == 0;
            portal.transform.SetPositionAndRotation(PortalPosition, fixedRotation);
            PortalHeadDistance = Vector3.ProjectOnPlane(PortalPosition - eye.position, Vector3.up).magnitude;
            Debug.Log($"[IntroArrival] Door-anchored portal at {PortalPosition:F3}, height={portal.visualHeight:F2}, distance={PortalHeadDistance:F2}, clear={PortalSpaceClear} {PortalObstacle}.");
            return;
        }
        // Compatibility for scenes without the authored door anchor. The shipped scene has one.
        var fwd = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
        if (fwd.sqrMagnitude < .01f) fwd = Vector3.ProjectOnPlane(origin.transform.forward, Vector3.up);
        fwd.Normalize();
        var rot = Quaternion.LookRotation(fwd, Vector3.up); // +Z away from the player
        PortalSpaceClear = false;
        for (float d = portalDistance; d >= minPortalDistance - .001f; d -= .05f)
        {
            var c = eye.position + fwd * d; c.y = floorY + portalFloorClearance + portal.visualHeight * .5f;
            string blocker = ObstacleAt(c, half, rot);
            PortalPosition = c; PortalObstacle = blocker;
            if (blocker.Length == 0) { PortalSpaceClear = true; break; }
        }
        portal.transform.SetPositionAndRotation(PortalPosition, rot);
        PortalHeadDistance = Vector3.ProjectOnPlane(PortalPosition - eye.position, Vector3.up).magnitude;
        Debug.Log($"[IntroArrival] Temporary portal at {PortalPosition:F3} ({PortalHeadDistance:F2} m ahead), clear={PortalSpaceClear}{(PortalSpaceClear ? "" : " near " + PortalObstacle)}.");
    }

    string ObstacleAt(Vector3 center, Vector3 half, Quaternion rotation)
    {
        foreach (var hit in Physics.OverlapBox(center + Vector3.up * .05f, half - new Vector3(0, .05f, 0), rotation, ~0, QueryTriggerInteraction.Ignore))
            if (!hit.transform.IsChildOf(origin.transform)) return hit.name;
        return "";
    }

    IEnumerator Run()
    {
        var eye = origin.Camera;
        // One frame later every component has run Awake/Start with its authored state; then lock.
        yield return null;
        Lock();
#if UNITY_ANDROID && !UNITY_EDITOR
        // Quest: the existing bootstrap aligns once (yaw + head XZ to its own spawnFloor/startupForward) under its hidden view.
        float until = Time.realtimeSinceStartup + trackingTimeout;
        while ((!bootstrap || !bootstrap.Ready || bootstrap.StartupViewHidden) && Time.realtimeSinceStartup < until) yield return null;
        if (!bootstrap || !bootstrap.Ready) Debug.LogWarning("[IntroArrival] Tracking was not ready in time; revealing without waiting for the startup alignment.");
        else AlignmentMoves = bootstrap.StartupAlignmentCount;
#else
        // Editor: the bootstrap is inactive by design; the rig stays at its authored entrance pose (no move).
        yield return null; yield return null; yield return null;
        AlignmentMoves = 0;
#endif
        ArrivalHead = eye.transform.position; ArrivalOrigin = origin.transform.position; ArrivalYaw = origin.transform.eulerAngles.y;
        if (bootstrap)
        {
            float height = Mathf.Max(1.2f, ArrivalHead.y - ArrivalOrigin.y);
            ArrivalSpaceClear = bootstrap.StartupSpaceClear(new Vector3(ArrivalHead.x, ArrivalOrigin.y, ArrivalHead.z), height, out var obstacle);
            ArrivalObstacle = obstacle;
        }
        Debug.Log($"[IntroArrival] ARRIVED head={ArrivalHead:F3} origin={ArrivalOrigin:F3} yaw={ArrivalYaw:F1} capsuleClear={ArrivalSpaceClear}{(ArrivalSpaceClear ? "" : " blocked by " + ArrivalObstacle)}");

        // Separate full-height temporary portal straight ahead, facing the player — placed and
        // already open (Vefects Loop) while still black, so it is the first thing seen.
        PlacePortal(eye.transform, ArrivalOrigin.y);
        portal.gameObject.SetActive(true);
        portal.instability = .6f; portal.growth = 1;
        portal.ShowOpen();
        Current = Phase.FadingIn;
        for (float t = 0; t < fadeInSeconds; t += Time.unscaledDeltaTime)
        {
            float k = Mathf.SmoothStep(0, 1, t / fadeInSeconds);
            Overlay.Set(.25f * (1 - k), .6f * (1 - k), 1 - k);
            yield return null;
        }
        Overlay.Set(0, 0, 0);
        PortalVisibleAt = Time.unscaledTime;
        Current = Phase.Holding;
        for (float t = 0; t < holdSeconds; t += Time.unscaledDeltaTime)
        {
            portal.instability = Mathf.Lerp(.6f, 1f, t / holdSeconds); // becomes unstable before it collapses
            yield return null;
        }
        Current = Phase.Collapsing;
        if (collapseAudio && collapseClip) { collapseAudio.clip = collapseClip; collapseAudio.loop = false; collapseAudio.Play(); }
        CollapseSfxAt = Time.unscaledTime;
        portal.Close(); // standard Vefects Portal 01 Fade Out
        for (float t = 0; t < collapseSeconds; t += Time.unscaledDeltaTime)
        {
            float k = t / collapseSeconds;
            portal.growth = Mathf.Lerp(1f, .08f, k * k); // accelerating shrink around the visual centre
            yield return null;
        }
        for (float t = 0; t < fadeOutTail; t += Time.unscaledDeltaTime) yield return null; // let the last particles die
        portal.Shutdown();
        if (Overlay) Destroy(Overlay.gameObject);

        // Controls return only after the bootstrap itself is interactive (never fight its own gate).
        while (bootstrap && !bootstrap.CanInteract) yield return null;
        Unlock();
        Current = Phase.Done; CompletedAt = Time.unscaledTime;
        SpatialRiftFlow.RaiseIntroCompleted();
        enabled = false;
    }
}
