using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Laboratory-side presentation and the physical manual release of the vertical capsule (spec §12–§13, Revision C).
/// Lives outside LabRoot; everything it builds at Awake lives inside the installation (so LabPhaseDissolve hides it).
/// Damaged → reconstructed (phase flash) → unstable (fast gyroscope, shake, frost, flicker) → stable (calm, button
/// ready) → manual release: Trigger hold ~1 s on the local button inside the containment room → three locks open in
/// sequence (bolts retract) → limited cold vent → the whole outer shell slides +Z 1.10 m → the shard lifts, stabilises
/// and only then becomes available. The capsule never opens by itself; the release runs once (guarded).
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(30)]
public sealed partial class CapsuleLabPresenter : MonoBehaviour
{
    [Header("Systems")]
    public CapsuleStateController capsule;
    public CapsuleStateView view;
    public RealityShiftController reality;
    public RedKit kit;
    public RedAudio sfx;
    [Header("Installation (inside LabRoot)")]
    public Transform installation;
    public Transform shardAnchor;
    public Renderer[] glassRenderers = new Renderer[0];
    public Renderer[] lockLamps = new Renderer[0];          // Lock_1..3 status lamps, in opening order
    public Transform[] smokeVents = new Transform[0];       // valve tips (local +Y = jet direction)
    public Light interiorLight;                             // created by setup inside the installation
    public Renderer statusBeacon;
    [Header("Manual release button")]
    public Transform releaseButton;                         // the visible cap (depresses)
    public XRSimpleInteractable releaseHit;                 // separate hit area (Stage 2: the cap itself stays non-interactive)
    public Bounds containmentBounds = new Bounds(new Vector3(2.27f, 1.5f, 6.6f), new Vector3(5.38f, 3.4f, 10.8f));
    [Min(.2f)] public float holdSeconds = 1f;
    [Min(.5f)] public float maxButtonDistance = 2f;
    [Header("Timing (≈ 6–8 s total)")]
    public float calmSeconds = .9f, lockSeconds = .42f, ventSeconds = 1.3f, slideSeconds = 2.3f, liftSeconds = .7f;
    public float liftHeight = .07f;

    public event Action ReleaseFinished;
    public bool ReleaseRunning { get; private set; }
    public int ReleaseRuns { get; private set; }
    public int DeniedPresses { get; private set; }
    public float ButtonHold { get; private set; }
    public string LastDenial { get; private set; } = "";
    public string Phase { get; private set; } = "idle";
    public int SmokeParticlePeak { get; private set; }
    public float LastReleaseSeconds { get; private set; }
    public Transform InnerRings => ringsRoot;

    RedLabProgress Lab => RedCycleSession.Lab;
    bool LabHidden => reality && reality.Layer != RealityShiftController.RealityLayer.Laboratory;

    Transform ringsRoot; readonly Transform[] rings = new Transform[3];
    readonly float[] ringAngles = new float[3]; float ringSpeed = 0;
    ParticleSystem smoke, sparks; LineRenderer holdRing; Transform holdRingRoot;
    AudioSource humLoop, slideLoop;
    MaterialPropertyBlock block;
    Vector3 buttonRest; bool built;
    CapsuleState lastState = (CapsuleState)(-1); bool lastAvailable;
    float flash, nextHiss, holdStarted = -1;
    IXRInteractor holder;
    readonly List<int>[] boltGroups = { new List<int>(), new List<int>(), new List<int>() };

    void Awake() { block = new MaterialPropertyBlock(); Build(); }

    void Build()
    {
        if (built || !installation || !view || !view.carriage) return;
        built = true;
        // Inner gyroscope (unstable energy), carried by the moving shell above the shard.
        ringsRoot = RedShapes.Node("InnerGyroscope (runtime)", view.carriage, view.carriage.InverseTransformPoint(installation.TransformPoint(new Vector3(0, 1.86f, 0))));
        // Visible shaft ties the induction mechanism into the upper housing instead of floating in empty space.
        RedShapes.Cyl("Inductor drive shaft", ringsRoot, kit ? kit.metal : null, new Vector3(0,.135f,0), .026f,.21f);
        RedShapes.Cyl("Inductor bearing", ringsRoot, kit ? kit.darkMetal : null, new Vector3(0,.035f,0), .061f,.024f);
        float[] radii = { .23f, .19f, .15f };
        for (int i = 0; i < 3; i++)
        {
            var mesh = RedShapes.Torus(radii[i], .009f, 48, 8);
            var r = RedShapes.Mesh("Ring_" + (i + 1), ringsRoot, mesh, kit ? kit.darkMetal : null, Vector3.zero, Quaternion.Euler(i * 55f, i * 35f, 0));
            rings[i] = r.transform;
            // Small recessed emitters on machined rings, not three neon hoops.
            for (int j = 0; j < 3; j++)
            {
                float angle = j * Mathf.PI * 2f / 3f;
                RedShapes.Box("Inductor contact", rings[i], kit ? kit.energy : null,
                    new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radii[i],
                    new Vector3(.018f, .006f, .009f), Quaternion.Euler(0, -angle * Mathf.Rad2Deg, 0));
            }
        }
        // Limited cold vent smoke (world simulation, hard particle cap).
        if (kit)
        {
            BuildCapsuleAtmosphere();
            sparks = PhaseVisuals.Particles(installation, kit.particle, 64); sparks.name = "PhaseSparks (runtime)";
        }
        // Hold progress ring on the release panel.
        if (releaseButton)
        {
            buttonRest = releaseButton.localPosition;
            holdRingRoot = RedShapes.Node("HoldProgress (runtime)", releaseButton.parent, releaseButton.localPosition + releaseButton.localRotation * new Vector3(0, .012f, 0), releaseButton.localRotation * Quaternion.Euler(90, 0, 0));
            holdRing = PhaseVisuals.Line("Ring", holdRingRoot, kit ? kit.whiteEnergy : null, .006f, Vector3.zero, Vector3.zero);
            holdRing.startColor = holdRing.endColor = RedKit.Ok; PhaseVisuals.Arc(holdRing, .055f, 0);
        }
        // Group bolts by lock number from their names ("Lock_1_Bolt_F" …).
        for (int i = 0; i < view.lockBolts.Length; i++)
        {
            var b = view.lockBolts[i]; if (!b) continue;
            for (int k = 0; k < 3; k++) if (b.name.Contains("Lock_" + (k + 1) + "_")) boltGroups[k].Add(i);
        }
        var audioNode = RedShapes.Node("CapsuleAudio (outside LabRoot)", transform, Vector3.zero);
        audioNode.position = installation.position + Vector3.up * 1.4f;
        if (sfx) { humLoop = sfx.Loop(RedAudio.Cue.GyroHum, audioNode, "Gyro hum"); slideLoop = sfx.Loop(RedAudio.Cue.HeavySlide, audioNode, "Slide drive"); slideLoop.loop = false; }
        BuildCapsuleConstruction();
    }

    void OnEnable()
    {
        if (capsule) capsule.StateChanged += OnState;
        RedCycleSession.Hook();
        // A reload in the middle of a release: the checkpoint still says StableLocked, so the release may run again.
        if (Lab.releaseStarted && !Lab.releaseFinished && capsule && capsule.CheckpointState == CapsuleState.StableLocked && !ReleaseRunning)
            Lab.releaseStarted = false;
    }
    void OnDisable() { if (capsule) capsule.StateChanged -= OnState; if (view) view.MotionLocked = false; ReleaseRunning = false; }
    void OnDestroy() { DisposeCapsuleAtmosphere(); DisposeCapsuleConstruction(); }

    void OnState(CapsuleState s)
    {
        if (s == CapsuleState.ReconstructedUnstable) PlayReconstruct();
    }

    /// <summary>Phase flash when the container (sealed in Reality) restores the capsule shell.</summary>
    public void PlayReconstruct()
    {
        flash = .55f;
        if (sparks && shardAnchor) PhaseVisuals.Burst(sparks, shardAnchor.position, RedKit.Red, 8);
        sfx?.Play(RedAudio.Cue.Dissolve, shardAnchor ? shardAnchor.position : transform.position, .8f, .8f);
    }

    CapsuleState Presented => capsule ? capsule.CurrentState : CapsuleState.Damaged;

    void Update()
    {
        if (!built) Build();
        if (!built) return;
        if (LabHidden) { if (humLoop) humLoop.volume = 0; return; }
        float dt = Time.deltaTime;
        var state = Presented; bool available = capsule && capsule.SectorAvailable;
        if (state != lastState || available != lastAvailable) { lastState = state; lastAvailable = available; }
        UpdateRings(state, dt);
        UpdateGlow(state, dt);
        UpdateButton(state, dt);
        if (humLoop)
        {
            float target = state == CapsuleState.ReconstructedUnstable ? sfx.Volume(RedAudio.Cue.GyroHum) : state == CapsuleState.StableLocked ? sfx.Volume(RedAudio.Cue.GyroHum) * .35f : 0;
            if (ReleaseRunning) target *= Mathf.Clamp01(ringSpeed / 400f);
            humLoop.volume = Mathf.MoveTowards(humLoop.volume, target, dt * .5f);
            humLoop.pitch = .6f + Mathf.Clamp01(ringSpeed / 700f) * .8f;
            if (humLoop.volume > 0 && !humLoop.isPlaying) humLoop.Play(); else if (humLoop.volume <= 0 && humLoop.isPlaying) humLoop.Stop();
        }
        if (state == CapsuleState.ReconstructedUnstable && Time.time > nextHiss)
        {
            nextHiss = Time.time + UnityEngine.Random.Range(3.5f, 7f);
            if (smokeVents.Length > 0) { var v = smokeVents[UnityEngine.Random.Range(0, smokeVents.Length)]; if (v) { EmitSmoke(v, 3); sfx?.Play(RedAudio.Cue.Hiss, v.position, 1.2f, .35f); } }
        }
        if (smoke) SmokeParticlePeak = Mathf.Max(SmokeParticlePeak, smoke.particleCount);
    }

    void LateUpdate()
    {
        if (!built || LabHidden || ReleaseRunning || !view || !view.carriage) return;
        // Unstable micro-shake around the bound closed pose (Apply still owns the absolute pose on every state change).
        if (Presented == CapsuleState.ReconstructedUnstable && !view.MotionLocked)
        {
            float t = Time.time, burst = Mathf.Pow(Mathf.Clamp01(Mathf.Sin(t * .9f) * 1.4f - .4f), 2);
            var o = new Vector3(Mathf.Sin(t * 37f), Mathf.Sin(t * 29f + 1) * .4f, Mathf.Sin(t * 41f + 2)) * (.00025f + .0008f * burst);
            view.carriage.localPosition = view.closedCarriagePosition + o;
        }
    }

    void UpdateRings(CapsuleState state, float dt)
    {
        if (!ringsRoot) return;
        bool show = state >= CapsuleState.ReconstructedUnstable;
        if (ringsRoot.gameObject.activeSelf != show) ringsRoot.gameObject.SetActive(show);
        if (!show) return;
        float target = state == CapsuleState.ReconstructedUnstable ? 145f : state == CapsuleState.StableLocked ? 18f : 0f;
        if (!ReleaseRunning) ringSpeed = Mathf.MoveTowards(ringSpeed, target, dt * 260f);
        float wobble = state == CapsuleState.ReconstructedUnstable ? 2.3f : .25f;
        for (int i = 0; i < 3; i++)
        {
            if (!rings[i]) continue;
            ringAngles[i] += ringSpeed * dt * (i == 1 ? -1.3f : 1f + i * .25f);
            rings[i].localRotation = Quaternion.Euler(i * 55f + Mathf.Sin(Time.time * (2.1f + i)) * wobble, i * 35f + ringAngles[i] * .15f, ringAngles[i]);
        }
    }

    void UpdateGlow(CapsuleState state, float dt)
    {
        flash = Mathf.Max(0, flash - dt);
        float t = Time.time;
        Color c; float intensity;
        switch (state)
        {
            case CapsuleState.Damaged:
                bool on = Mathf.PerlinNoise(t * 3f, .3f) > .45f;
                c = RedKit.Red; intensity = capsule && capsule.SectorAvailable ? (on ? .9f : .15f) : 0f; break;
            case CapsuleState.ReconstructedUnstable:
                c = RedKit.Red; intensity = .35f + Mathf.PerlinNoise(t * 2.5f, 2.2f) * .35f; break;
            case CapsuleState.StableLocked:
                c = Color.Lerp(RedKit.Cold, RedKit.White, .8f); intensity = .6f + Mathf.Sin(t * 1.4f) * .025f; break;
            default:
                c = RedKit.White; intensity = .7f; break;
        }
        intensity += flash * .8f; if (flash > 0) c = Color.Lerp(c, RedKit.Red, Mathf.Clamp01(flash));
        if (interiorLight) { interiorLight.color = c; interiorLight.intensity = intensity; }
        // Frost / energy tint on the glass (property blocks only — shared materials stay untouched).
        float frost = state == CapsuleState.ReconstructedUnstable ? .007f : 0f;
        foreach (var g in glassRenderers)
        {
            if (!g) continue;
            g.GetPropertyBlock(block);
            block.SetColor("_EmissionColor", RedKit.Cold * frost + RedKit.Red * flash * .025f);
            g.SetPropertyBlock(block); block.Clear();
        }
        if (statusBeacon)
        {
            var bc = state == CapsuleState.Damaged || state == CapsuleState.ReconstructedUnstable ? RedKit.Red * (.32f + .65f * Mathf.Pow(.5f + .5f * Mathf.Sin(t * 3f), 4)) : state == CapsuleState.StableLocked ? RedKit.Ok * .7f : RedKit.Cold * .3f;
            if (!(capsule && capsule.SectorAvailable)) bc = Color.black;
            RedShapes.Emit(statusBeacon, block, bc);
        }
        if (!ReleaseRunning && lockLamps != null)
            for (int i = 0; i < lockLamps.Length; i++)
                if (lockLamps[i]) RedShapes.Tint(lockLamps[i], block, state == CapsuleState.Released ? RedKit.Ok : RedKit.Red, (state == CapsuleState.Released ? RedKit.Ok : RedKit.Red) * (capsule && capsule.SectorAvailable ? 1.6f : .1f));
    }

    // ---------------- manual release button ----------------
    void UpdateButton(CapsuleState state, float dt)
    {
        if (!releaseHit) return;
        var by = RedInput.TriggerHolder(releaseHit);
        bool pressing = by != null;
        if (pressing && holder == null)
        {
            holder = by;
            string deny = DenyReason(by);
            if (deny != null) { Deny(deny, by); holdStarted = -1; }
            else { holdStarted = Time.time; sfx?.Play(RedAudio.Cue.ButtonHold, releaseButton.position, 1f, .7f); }
        }
        if (!pressing) { holder = null; holdStarted = -1; }
        ButtonHold = holdStarted >= 0 && !ReleaseRunning ? Mathf.Clamp01((Time.time - holdStarted) / holdSeconds) : 0;
        if (holdStarted >= 0 && DenyReason(by) != null) { holdStarted = -1; ButtonHold = 0; }
        if (holdRing) { PhaseVisuals.Arc(holdRing, .055f, ButtonHold); }
        if (releaseButton) releaseButton.localPosition = buttonRest - releaseButton.localRotation * Vector3.up * (pressing || ReleaseRunning ? .006f : 0);
        if (ButtonHold > 0 && Time.frameCount % 6 == 0) RedInput.Pulse(by, .05f + ButtonHold * .12f, .03f);
        if (ButtonHold >= 1f) { holdStarted = -1; StartRelease(by); }
        // Button cap colour: ready (green pulse), locked (dark red), done (blue).
        if (view && view.releaseButton)
        {
            var col = state == CapsuleState.StableLocked && !ReleaseRunning ? RedKit.Ok * (1.2f + Mathf.Sin(Time.time * 4f) * .5f) : state == CapsuleState.Released ? new Color(.15f, .55f, 1f) * .4f : RedKit.Red * .25f;
            RedShapes.Emit(view.releaseButton, block, col);
        }
    }

    /// <summary>Why the release cannot start for this interactor right now, or null.</summary>
    public string DenyReason(IXRInteractor by)
    {
        if (ReleaseRunning || Lab.releaseStarted) return "Выпуск уже выполняется.";
        if (!capsule || capsule.CheckpointState == CapsuleState.Released) return "Капсула уже открыта.";
        if (!capsule.CanRelease) return "Капсула не стабилизирована. Ручной выпуск заблокирован.";
        var cam = Camera.main;
        if (cam && !containmentBounds.Contains(cam.transform.position)) return "Подойдите к капсуле: выпуск только изнутри камеры содержания.";
        if (by != null && releaseButton && Vector3.Distance(by.transform.position, releaseButton.position) > maxButtonDistance) return "Подойдите ближе к пульту выпуска.";
        return null;
    }

    void Deny(string reason, IXRInteractor by)
    {
        DeniedPresses++; LastDenial = reason;
        sfx?.Play(capsule && capsule.CheckpointState == CapsuleState.Released ? RedAudio.Cue.Locked : RedAudio.Cue.Negative, releaseButton ? releaseButton.position : transform.position);
        RedInput.Pulse(by, .2f, .06f);
        Debug.Log("[CapsulePresenter] release denied: " + reason);
    }

    void StartRelease(IXRInteractor by)
    {
        if (DenyReason(by) != null) { Deny(DenyReason(by), by); return; }
        StartCoroutine(Release(by));
    }

    IEnumerator Release(IXRInteractor by)
    {
        ReleaseRunning = true; ReleaseRuns++; Lab.releaseStarted = true; view.MotionLocked = true;
        float started = Time.time;
        Phase = "confirm"; sfx?.Play(RedAudio.Cue.ButtonConfirm, releaseButton.position); RedInput.Pulse(by, .35f, .1f);
        view.carriage.localPosition = view.closedCarriagePosition;
        // 1. calm: rings spin down, light settles
        Phase = "calm";
        float from = ringSpeed;
        for (float e = 0; e < calmSeconds; e += Time.deltaTime) { ringSpeed = Mathf.Lerp(from, 0, Smooth(e / calmSeconds)); yield return null; }
        ringSpeed = 0;
        // 2. three locks in sequence (bottom → top)
        for (int k = 0; k < 3; k++)
        {
            Phase = "lock " + (k + 1);
            if (k < lockLamps.Length && lockLamps[k]) RedShapes.Tint(lockLamps[k], block, RedKit.Warn, RedKit.Warn * 2f);
            var group = boltGroups[k]; Vector3 pos = Vector3.zero; int n = 0;
            for (float e = 0; e < lockSeconds; e += Time.deltaTime)
            {
                float t = Smooth(e / lockSeconds);
                foreach (int i in group) view.lockBolts[i].localPosition = Vector3.Lerp(view.engagedBoltPositions[i], view.retractedBoltPositions[i], t);
                yield return null;
            }
            foreach (int i in group) { view.lockBolts[i].localPosition = view.retractedBoltPositions[i]; pos += view.lockBolts[i].position; n++; }
            if (k < lockLamps.Length && lockLamps[k]) RedShapes.Tint(lockLamps[k], block, RedKit.Ok, RedKit.Ok * 2f);
            sfx?.Play(RedAudio.Cue.LockOpen, n > 0 ? pos / n : installation.position, 1f - k * .06f);
            RedInput.Pulse(by, .15f, .05f);
            yield return new WaitForSeconds(.08f);
        }
        // 3. limited cold vent (sideways + down from the valves)
        Phase = "vent";
        sfx?.Play(RedAudio.Cue.Vent, installation.position + Vector3.up * .5f);
        float ventBudget = 0f;
        int ventIndex = 0;
        for (float e = 0; e < ventSeconds; e += Time.deltaTime)
        {
            float k = 1f - e / ventSeconds;
            // Rate per second, independent of headset / Editor frame rate.
            ventBudget += Time.deltaTime * (18f + 30f * k);
            while (ventBudget >= 1 && smokeVents.Length > 0)
            {
                ventBudget -= 1;
                var v = smokeVents[ventIndex++ % smokeVents.Length];
                if (v) EmitSmoke(v, 1);
            }
            yield return null;
        }
        // 4. the whole outer shell slides +Z 1.10 m (left from the window) along the rails; nothing crosses the pedestal
        Phase = "slide";
        if (slideLoop) { slideLoop.volume = sfx.Volume(RedAudio.Cue.HeavySlide); slideLoop.transform.position = view.carriage.TransformPoint(new Vector3(0, 2.4f, 0)); slideLoop.Play(); }
        var a = view.closedCarriagePosition; var b = view.openCarriagePosition;
        for (float e = 0; e < slideSeconds; e += Time.deltaTime)
        {
            float t = Smooth(Smooth(e / slideSeconds));
            view.carriage.localPosition = Vector3.Lerp(a, b, t);
            if (slideLoop) slideLoop.transform.position = view.carriage.TransformPoint(new Vector3(0, 2.4f, 0));
            yield return null;
        }
        view.carriage.localPosition = b;
        sfx?.Play(RedAudio.Cue.Latch, view.carriage.TransformPoint(new Vector3(0, .9f, .45f)), .7f, 1f);
        if (slideLoop) slideLoop.Stop();
        RedInput.Pulse(by, .25f, .08f);
        // 5. the shard rises slightly and stabilises; only then the capsule state becomes Released
        Phase = "stabilise";
        sfx?.Play(RedAudio.Cue.ShardStabilize, shardAnchor ? shardAnchor.position : installation.position);
        Lifting?.Invoke(liftHeight, liftSeconds);
        yield return new WaitForSeconds(liftSeconds + .1f);
        bool released = capsule.TryRelease();
        view.MotionLocked = false;
        if (released) capsule.RefreshPresentation();
        Lab.releaseFinished = released;
        LastReleaseSeconds = Time.time - started;
        ReleaseRunning = false; Phase = released ? "released" : "release refused";
        Debug.Log($"[CapsulePresenter] manual release {(released ? "complete" : "REFUSED by state machine")} in {LastReleaseSeconds:F2} s; smoke peak {SmokeParticlePeak}");
        if (released) ReleaseFinished?.Invoke();
        else Lab.releaseStarted = false;
    }

    /// <summary>Raised during the release with (height, seconds): the director lifts the physical shard.</summary>
    public event Action<float, float> Lifting;

    void EmitSmoke(Transform v, int count)
    {
        EmitCapsuleVapor(v, count);
    }

    /// <summary>Applies the final pose without animation (scene reload / checkpoint restore).</summary>
    public void SnapToState()
    {
        if (!view) return;
        view.MotionLocked = false; capsule?.RefreshPresentation();
        ringSpeed = Presented == CapsuleState.ReconstructedUnstable ? 145f : Presented == CapsuleState.StableLocked ? 18f : 0f;
    }

    static float Smooth(float v) { v = Mathf.Clamp01(v); return v * v * (3f - 2f * v); }

#if UNITY_EDITOR
    public int EditorSmokeAlive => smoke ? smoke.particleCount : 0;
#endif
}
