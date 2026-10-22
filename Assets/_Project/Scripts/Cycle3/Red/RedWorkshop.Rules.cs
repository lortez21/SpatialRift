using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>Mechanism rules: diagnosis, repairs, assembly, core transfer with checkpoints, sealing.</summary>
public sealed partial class RedWorkshop
{
    enum CoreState { InShell, Carried, OnStand, Installed, Returning }
    CoreState coreState = CoreState.InShell;
    float instability, nextHaptic, speedSmoothed, pumpTop, interferenceUntil;
    bool pumpUp, sealing, captureArmed = true;
    Vector3 lastCradle;
    readonly float[] gripDelta = new float[2];
    readonly IXRSelectInteractor[] carrierHolders = new IXRSelectInteractor[2];
    Pose carrierOneHandOffset; int carrierOneHandIndex = -1;
    AudioSource coreVoice;
    RedGrabItem diagnosing; float diagResultUntil; RedDiag diagResult;

    // ---------------------------------------------------------------- generic feedback
    void Locked(Component at, string reason)
    {
        P.lockedTouches++;
        sfx?.Play(RedAudio.Cue.Locked, at.transform.position);
        Hint(at, reason, 3.5f);
    }
    void Good(Component at, string msg, IXRInteractor by = null, RedAudio.Cue cue = RedAudio.Cue.Positive)
    {
        sfx?.Play(cue, at.transform.position); if (by != null) RedInput.Pulse(by, .1f, .05f);
        Log(msg);
    }
    void Click(Component at, IXRInteractor by = null) { sfx?.Play(RedAudio.Cue.Latch, at.transform.position); if (by != null) RedInput.Pulse(by, .08f, .03f); }

    // ---------------------------------------------------------------- A: frame
    void OnFrameDocked(RedGrabItem frame)
    {
        P.frameDocked = true;
        frame.gameObject.SetActive(false);
        Good(dock, "frame docked on the station", null, RedAudio.Cue.Place);
        RefreshAll();
    }
    void OnLegReleased(int i)
    {
        var leg = legs[i];
        if (leg.value <= -80) { leg.AnimateTo(-90, .1f); if (!P.legs[i]) { P.legs[i] = true; Click(leg); Log("leg " + (i + 1) + " locked"); } }
        else leg.AnimateTo(0, .25f);
        TryLockFrame();
    }
    void OnLevelReleased()
    {
        if (Mathf.Abs(levelKnob.value) <= 10) { levelKnob.AnimateTo(0, .1f); if (!P.levelled) { P.levelled = true; Click(levelKnob); Log("frame levelled"); } }
        else if (P.legs.Any(l => !l)) Hint(levelKnob, "Сначала раскройте и зафиксируйте три опоры.");
        TryLockFrame();
    }
    void TryLockFrame()
    {
        if (P.frameLocked || !P.legs.All(l => l) || !P.levelled) { RefreshAll(); return; }
        P.frameLocked = true;
        Good(dock, "frame locked: container cage unfolds", null, RedAudio.Cue.Seal);
        StartCoroutine(Unfold());
        RefreshAll();
    }
    IEnumerator Unfold()
    {
        containerCage.gameObject.SetActive(true);
        for (float t = 0; t < .5f; t += Time.deltaTime) { containerCage.localScale = new Vector3(1, Mathf.SmoothStep(.05f, 1, t / .5f), 1); yield return null; }
        containerCage.localScale = Vector3.one;
    }

    // ---------------------------------------------------------------- C: diagnosis
    void OnDeviceLoaded(RedGrabItem it)
    {
        guideDeviceCompleted = false;
        deviceCrank.ResetTotal(); // A newly loaded component always needs its own two complete turns.
        sfx?.Play(RedAudio.Cue.Place, deviceSocket.anchor.position, .8f);
        // The board and instrument readout carry this instruction; no duplicate floating sentence over the lid.
        RefreshAll();
    }
    void OnDeviceLidMoved()
    {
        deviceLid.transform.localPosition = new Vector3(.14f,.065f + deviceLid.value*.0007f,-.245f);
        var it = deviceSocket.occupant;
        if (it) it.SetGrabbable(deviceLid.value >= 70);
        bool closed = deviceLid.value <= 8;
        deviceCrank.locked = !(closed && it && diagnosing == null && (P.diag[it.part] == RedDiag.Unknown || P.Repaired((RedPart)it.part)));
    }
    void OnDeviceLid()
    {
        if (deviceLid.value <= 12) deviceLid.AnimateTo(0, .1f);
        else if (deviceLid.value >= 60) deviceLid.AnimateTo(100, .15f);
        OnDeviceLidMoved();
        var it = deviceSocket.occupant;
        if (it && deviceLid.value >= 60 && P.diag[it.part] == RedDiag.Rejected)
        {
            // a rejected part is softly pushed out to the reject tray
            deviceSocket.occupant = null; it.Seat = null; it.SetGrabbable(true);
            it.MoveTo(ejectTray, Vector3.up * ItemHalfHeight((RedPart)it.part), Quaternion.identity, .35f, true);
            sfx?.Play(RedAudio.Cue.Negative, ejectTray.position, .8f);
        }
    }
    void OnCrank(RedDrag d, float delta)
    {
        var it = deviceSocket.occupant; if (!it || diagnosing) return;
        if (Mathf.FloorToInt((d.TotalPositive - Mathf.Max(0, delta)) / 90f) != Mathf.FloorToInt(d.TotalPositive / 90f)) sfx?.Play(RedAudio.Cue.DiagnosticCrank, d.transform.position);
        if (delta > 0) deviceSpin.Rotate(Vector3.up, delta * .5f, Space.Self);
        if (d.TotalPositive >= 720f) StartCoroutine(Diagnose(it));
    }
    IEnumerator Diagnose(RedGrabItem it)
    {
        diagnosing = it; deviceCrank.locked = true; deviceCrank.ResetTotal();
        var part = (RedPart)it.part;
        bool alreadyRepaired = P.Repaired(part);
        var result = alreadyRepaired ? RedDiag.Healthy : part == RedPart.Lens || part == RedPart.Burnt ? RedDiag.Rejected : RedDiag.Repairable;
        sfx?.Play(RedAudio.Cue.DiagnosticSpin, deviceSpin.position);
        for (float t = 0; t < 1.4f; t += Time.deltaTime)
        {
            float shake = result == RedDiag.Repairable && t > .6f ? Mathf.Sin(t * 70) * 4f : 0;
            deviceSpin.Rotate(Vector3.up, (result == RedDiag.Rejected ? 420f * (1 - t / 1.4f) : 240f) * Time.deltaTime + shake, Space.Self);
            Glow(deviceLamp, result == RedDiag.Rejected ? RedKit.Red : result == RedDiag.Repairable ? RedKit.Warn : RedKit.Ok, .5f + Mathf.PingPong(t * 4, 1));
            yield return null;
        }
        if (!alreadyRepaired) P.diag[it.part] = result;
        P.diagRuns++;
        diagResult = result; diagResultUntil = Time.time + 3;
        if (result == RedDiag.Rejected)
        {
            sfx?.Play(RedAudio.Cue.Spark, deviceSpin.position); sfx?.Play(RedAudio.Cue.Negative, deviceSpin.position);
            if (sparks) PhaseVisuals.Burst(sparks, deviceSpin.position, RedKit.Red, 14);
        }
        else if (result == RedDiag.Repairable)
        {
            sfx?.Play(RedAudio.Cue.Positive, deviceSpin.position, .85f);
        }
        else sfx?.Play(RedAudio.Cue.Positive, deviceSpin.position, 1.1f);
        Log($"diagnosed {it.label}: {result}");
        guideDeviceCompleted = true;
        diagnosing = null;
        RefreshAll(); OnDeviceLidMoved();
    }

    // ---------------------------------------------------------------- D: repairs
    string GyroLockReason() => P.diag[(int)RedPart.Gyro] == RedDiag.Unknown ? "Сначала проверьте гироскоп в диагностическом приборе." : "Кольцо уже зафиксировано.";
    static float Wrap180(float a) { a %= 360f; if (a > 180) a -= 360; if (a < -180) a += 360; return a; }
    void OnGyroRing(int i)
    {
        P.gyroRings[i] = gyroRings[i].value;
        if (!P.gyroRingLocked[i] && Mathf.Abs(Wrap180(gyroRings[i].value)) < 5f) LockGyroRing(i);
    }
    void OnGyroRingReleased(int i) { if (!P.gyroRingLocked[i] && Mathf.Abs(Wrap180(gyroRings[i].value)) < 12f) LockGyroRing(i); }
    void LockGyroRing(int i)
    {
        float v = gyroRings[i].value; gyroRings[i].SetValue(v - Wrap180(v)); P.gyroRings[i] = gyroRings[i].value;
        P.gyroRingLocked[i] = true; gyroRings[i].locked = true;
        sfx?.Play(RedAudio.Cue.GyroClick, gyroRings[i].transform.position, 1f + i * .1f); RedInput.Pulse(gyroRings[i].Holder, .1f, .04f);
        Log("gyro ring " + (i + 1) + " aligned");
        if (P.gyroRingLocked.All(x => x) && !P.gyroRepaired) { P.gyroRepaired = true; Good(Item(RedPart.Gyro), "gyroscope repaired"); }
        RefreshAll();
    }
    void OnGyroInstalled(RedGrabItem it)
    {
        P.gyroInstalled = true; gyroTwist.locked = false;
        Hint(it, "Поверните гироскоп ключом на 45–90° до щелчка.", 3.5f);
        RefreshAll();
    }
    void OnGyroTwistReleased()
    {
        if (P.gyroTwisted) return;
        if (gyroTwist.value >= 45f) { gyroTwist.AnimateTo(60, .1f); gyroTwist.locked = true; P.gyroTwisted = true; Click(gyroTwist); Good(gyroTwist, "gyroscope locked in the base"); }
        else { gyroTwist.AnimateTo(0, .25f); Hint(gyroTwist, "Не до конца: поверните на 45–90°."); }
        RefreshAll();
    }

    void OnPowerCollar(int i)
    {
        P.powerSegments[i] = Mathf.Round(powerSegs[i].value / 90f) * 90f;
        sfx?.Play(RedAudio.Cue.Latch, powerSegs[i].transform.position, 1.4f, .5f);
    }
    void OnPowerLatch()
    {
        if (P.diag[(int)RedPart.Power] == RedDiag.Unknown) { Locked(powerLatch, "Сначала проверьте картридж в диагностическом приборе."); return; }
        if (P.powerRepaired) return;
        bool aligned = P.powerSegments.All(v => Mathf.Abs(Wrap180(v)) < 1f);
        if (aligned) { P.powerRepaired = true; Click(powerLatch, powerLatch.LastInteractor); Good(powerLatch, "power cartridge repaired", powerLatch.LastInteractor); }
        else { sfx?.Play(RedAudio.Cue.Latch, powerLatch.transform.position, .7f, .6f); Hint(powerLatch, "Фиксатор не встаёт: рисунок молнии прерывается.", 3f); P.wrongSockets++; }
        RefreshAll();
    }

    void OnCoolValve()
    {
        P.coolingValve = new[] { 0f, 90f, 180f }.OrderBy(v => Mathf.Abs(v - coolValve.value)).First();
        sfx?.Play(RedAudio.Cue.Latch, coolValve.transform.position, 1.2f, .6f);
    }
    void OnPump()
    {
        float v = coolPump.value;
        if (!pumpUp && v >= .85f) pumpUp = true;
        if (pumpUp && v <= .15f)
        {
            pumpUp = false;
            if (Mathf.Abs(P.coolingValve - 180f) > 1f) { sfx?.Play(RedAudio.Cue.Hiss, coolPump.transform.position, 1.2f, .6f); Hint(coolPump, "Хладагент уходит мимо: клапан не в положении снежинки.", 3f); return; }
            P.coolingStrokes++;
            sfx?.Play(RedAudio.Cue.Pump, coolPump.transform.position, 1f + P.coolingStrokes * .05f);
            if (!P.coolingRepaired && P.coolingStrokes >= 4) { P.coolingRepaired = true; Good(Item(RedPart.Cooling), "cooling cartridge repaired (frost)"); }
            else if (P.coolingRepaired && P.coolingStrokes > 6) { sfx?.Play(RedAudio.Cue.Hiss, coolPump.transform.position); Hint(coolPump, "Избыточное давление сброшено клапаном. Картридж исправен.", 3f); }
            RefreshAll();
        }
    }

    void OnPiston(int i)
    {
        P.pistons[i] = pistons[i].value;
        if (pistonSlip || P.pressureRepaired) return;
        float max = P.pistons.Max(), min = P.pistons.Min();
        if (max - min > .65f)
        {
            StartCoroutine(SlipPistons());
            foreach (var p in pistons) p.AnimateTo(.3f, .4f);
            for (int k = 0; k < 3; k++) P.pistons[k] = .3f;
            sfx?.Play(RedAudio.Cue.Hiss, pistons[i].transform.position, 1.3f, .5f);
            Hint(Item(RedPart.Pressure), "Перекос. Отпустите рукоятки и поднимайте поршни по очереди.", 3f);
        }
    }
    /// <summary>The over-skewed pistons slip: they stop following the hand (locked) while they ease back to the safe
    /// position, then accept input again. No selection is cancelled, so the hand simply holds a slack piston.</summary>
    IEnumerator SlipPistons()
    {
        if (pistonSlip) yield break;
        pistonSlip = true;
        foreach (var p in pistons) if (p) { if (p.Held) RedInput.Pulse(p.Holder, .2f, .06f); p.locked = true; }
        yield return new WaitForSeconds(.45f);
        while (pistons.Any(p => p && p.Held)) yield return null;   // slack until the hand lets go and grips again
        pistonSlip = false;
        bool open = P.diag[(int)RedPart.Pressure] == RedDiag.Repairable && !P.pressureRepaired;
        foreach (var p in pistons) if (p) p.locked = !open;
    }
    bool pistonSlip;
    void OnPistonReleased()
    {
        sfx?.Play(RedAudio.Cue.Piston, Item(RedPart.Pressure).transform.position);
        if (pistonSlip || P.pressureRepaired) return;
        // A visible target mark acts as a forgiving detent, not a sub-centimetre dexterity test.
        foreach(var piston in pistons)
            if(!piston.Held && piston.value>=.46f && piston.value<=.80f) piston.SetValue(.63f);
        if(pistons.Any(p=>p.Held))return;
        for (int k = 0; k < 3; k++) P.pistons[k] = pistons[k].value;
        if (P.pistons.All(v => v >= .55f && v <= .72f)) { P.pressureRepaired = true; Click(pistons[0]); Good(Item(RedPart.Pressure), "pressure cartridge repaired (common latch)"); }
        RefreshAll();
    }

    void OnPinSeated(RedGrabItem pin)
    {
        int idx = pin.part == (int)RedPart.PinTriangle ? 0 : pin.part == (int)RedPart.PinCircle ? 1 : 2;
        P.ringPins[idx] = true; Click(pin);
        if (P.ringPins.All(x => x) && !P.ringRepaired) { P.ringRepaired = true; Good(Item(RedPart.Ring), "locking ring restored"); }
        RefreshAll();
    }

    // ---------------------------------------------------------------- E: assembly
    string RejectCartridge(RedGrabItem it, RedPart slot)
    {
        if (it.part == (int)RedPart.Burnt) return "Картридж не входит: контакты оплавлены. Проверьте его.";
        if (it.part == (int)slot) return "Картридж ещё не отремонтирован.";
        if (it.part == (int)RedPart.Power || it.part == (int)RedPart.Cooling || it.part == (int)RedPart.Pressure) return "Символ разъёма не совпадает с картриджем.";
        return "Деталь не подходит к этому пазу.";
    }
    void OnCartridgeInstalled(RedPart part)
    {
        if (part == RedPart.Power) P.powerInstalled = true; else if (part == RedPart.Cooling) P.coolingInstalled = true; else P.pressureInstalled = true;
        Log(part + " cartridge installed");
        RefreshAll();
    }
    void OnLidReleased()
    {
        if (P.lidClosed) return;
        if (lidDrag.value <= 10) { lidDrag.AnimateTo(0, .1f); P.lidClosed = true; lidDrag.locked = true; Click(lidDrag); Log("lid closed"); }
        else lidDrag.AnimateTo(110, .3f);
        RefreshAll();
    }
    void OnLatch(int i)
    {
        var by = latches[i].LastInteractor;
        if (!P.lidClosed) { Locked(latches[i], "Сначала закройте верхнюю оболочку."); return; }
        if (!P.coreInstalled)
        {
            if (!P.preLatch[i]) { P.preLatch[i] = true; Click(latches[i], by); Log("latch " + (i + 1) + " pre-locked"); RefreshAll(); }
            return;
        }
        if (!TransferModuleStowed) { Locked(latches[i], "Сначала уберите модуль ядра кнопкой УБРАТЬ."); return; }
        if (!P.lidPressed) { Locked(latches[i], "Сначала прижмите верхнюю оболочку."); return; }
        if (P.finalLatches >= 3) return;
        if (i == P.finalLatches) { P.finalLatches++; Click(latches[i], by); Log("final latch " + (i + 1)); if (P.finalLatches == 3) Good(container, "latches closed in order"); }
        else
        {
            P.latchOrderErrors++; P.finalLatches = 0;
            sfx?.Play(RedAudio.Cue.Negative, latches[i].transform.position); RedInput.Pulse(by, .25f, .08f);
            Hint(latches[i], P.latchOrderErrors >= 2 ? "Порядок нарушен. Защёлки открыты: I → II → III по символам на корпусе." : "Порядок нарушен: защёлки открыты.", 4f);
        }
        RefreshAll();
    }
    void OnRingMounted(RedGrabItem ring)
    {
        P.ringMounted = true; Log("ring mounted (loose)");
        Hint(ring, "Кольцо надето. Затянете его после установки ядра.", 3f);
        RefreshAll();
    }

    // ---------------------------------------------------------------- F: shell / core
    void OnShellDocked(RedGrabItem shell) { P.shellDocked = true; RefreshAll(); }
    void OnClamp(int i)
    {
        if (!P.shellDocked) { Locked(clamps[i], "Сначала установите оболочку в подставку."); return; }
        if (P.clamps[i]) return;
        P.clamps[i] = true; Click(clamps[i], clamps[i].LastInteractor);
        if (P.clamps.All(c => c))
        {
            // The prerequisite has now been met; don't leave the former locked-grip warning in the player's view.
            foreach(var latch in shellLatches)ExpireHint(latch);
            ExpireHint(holderCradle);
        }
        RefreshAll();
    }
    void OpenShell()
    {
        P.shellOpen = true; foreach (var l in shellLatches) l.locked = true;
        sfx?.Play(RedAudio.Cue.Hiss, core.position, .8f); sfx?.Play(RedAudio.Cue.CoreUnstable, core.position);
        StartCoroutine(OpenHalves(.5f)); Log("crystal shell opened: core exposed");
        RefreshAll();
    }
    IEnumerator OpenHalves(float seconds)
    {
        for (float t = 0; t < seconds; t += Time.deltaTime) { SetHalves(Mathf.SmoothStep(0, 1, t / seconds)); yield return null; }
        SetHalves(1);
    }
    void SetHalves(float k) { for (int i = 0; i < 2; i++) shellHalves[i].localRotation = Quaternion.Euler(0, 0, (i == 0 ? 1 : -1) * 42f * k); }

    void OnCoreTouched(IXRSelectInteractor by)
    {
        if (coreState == CoreState.Carried || Time.time < interferenceUntil) return;
        InterferenceCount++; P.directTouches++; interferenceUntil = Time.time + .7f;
        sfx?.Play(RedAudio.Cue.Spark, core.position); RedInput.Pulse(by, .35f, .12f);
        if (sparks) PhaseVisuals.Burst(sparks, core.position, RedKit.Red, 10);
        StartCoroutine(Interference());
        Hint(core, P.directTouches >= 2 ? "Голой рукой ядро не взять: возьмите изолированный переносчик за обе рукояти." : "Помеха! Ядро отталкивает руку.", 3.5f);
        Log("direct touch of the core: interference");
    }
    IEnumerator Interference()
    {
        coreTouch.enabled = false;   // cancels the selection; the core snaps back to its seat
        var rest = core.localPosition;
        for (float t = 0; t < .5f; t += Time.deltaTime) { core.localPosition = rest + Random.insideUnitSphere * .012f * (1 - t / .5f); yield return null; }
        core.localPosition = rest;
        yield return new WaitForSeconds(.2f);
        coreTouch.enabled = coreState != CoreState.Carried && CoreExposed;
    }
    bool CoreExposed => P.shellOpen || P.coreCheckpoint >= 0;

    // ---------------------------------------------------------------- G: two-handed carrier
    void OnCarrierHandle(int i, bool held, IXRSelectInteractor by)
    {
        carrierHolders[i] = held ? by : null;
        if (held) { sfx?.Play(RedAudio.Cue.Grab, carrierHandles[i].transform.position, 1.1f); RedInput.Pulse(by, .06f, .03f); }
        int count = (carrierHolders[0] != null ? 1 : 0) + (carrierHolders[1] != null ? 1 : 0);
        if (count == 1)
        {
            carrierOneHandIndex = carrierHolders[0] != null ? 0 : 1;
            var t = carrierHolders[carrierOneHandIndex].transform;
            carrierOneHandOffset = new Pose(Quaternion.Inverse(t.rotation) * (carrier.position - t.position), Quaternion.Inverse(t.rotation) * carrier.rotation);
            if (coreState == CoreState.Carried) DropCore("Ядро удерживается только двумя руками — оно вернулось на подставку.");
        }
        else carrierOneHandIndex = -1;
        if (count == 0 && carrier) // released: stays where left unless far from the workshop
        {
            var l = root.InverseTransformPoint(carrier.position);
            if (l.y < .3f || l.magnitude > 4f) StartCoroutine(CarrierHome());
        }
    }
    IEnumerator CarrierHome()
    {
        Vector3 a = carrier.localPosition; Quaternion ar = carrier.localRotation;
        for (float t = 0; t < .45f; t += Time.deltaTime) { float k = Mathf.SmoothStep(0, 1, t / .45f); carrier.localPosition = Vector3.Lerp(a, carrierHome, k); carrier.localRotation = Quaternion.Slerp(ar, Quaternion.identity, k); yield return null; }
        carrier.localPosition = carrierHome; carrier.localRotation = Quaternion.identity;
    }

    Transform Checkpoint(int c) => c < 0 ? Item(RedPart.Shell).transform : c < 2 ? stands[c] : gyroSocket.anchor;
    Vector3 CheckpointLocal(int c) => c < 0 ? new Vector3(0, .005f, 0) : c < 2 ? new Vector3(0, .035f, 0) : new Vector3(0, .045f, 0);
    Transform NextTarget => P.coreCheckpoint < 0 ? stands[0] : P.coreCheckpoint == 0 ? stands[1] : port;

    void UpdateCore(float dt)
    {
        if (!carrier || !TransferModuleReady) return;
        var a = carrierHolders[0]; var b = carrierHolders[1];
        if (a != null && b != null)
        {
            Vector3 pa = a.transform.position, pb = b.transform.position;
            var right = pb - pa; if (right.sqrMagnitude < 1e-4f) right = carrier.right; right.Normalize();
            var up = Vector3.ProjectOnPlane((a.transform.up + b.transform.up) * .5f, right); if (up.sqrMagnitude < 1e-4f) up = Vector3.up; up.Normalize();
            carrier.SetPositionAndRotation((pa + pb) * .5f, Quaternion.LookRotation(Vector3.Cross(right, up), up));
        }
        else if (carrierOneHandIndex >= 0 && carrierHolders[carrierOneHandIndex] != null)
        {
            var t = carrierHolders[carrierOneHandIndex].transform;
            carrier.SetPositionAndRotation(t.position + t.rotation * carrierOneHandOffset.position, t.rotation * carrierOneHandOffset.rotation);
        }
        var cpos = cradle.position;
        float speed = dt > 0 ? (cpos - lastCradle).magnitude / dt : 0; lastCradle = cpos;
        speedSmoothed = Mathf.Lerp(speedSmoothed, speed, 1 - Mathf.Exp(-dt * 8));
        bool both = a != null && b != null;

        if (coreState == CoreState.Carried)
        {
            float tilt = Vector3.Angle(carrier.up, Vector3.up);
            float stress = Mathf.Max(0, tilt - 32f) / 18f + Mathf.Max(0, speedSmoothed - .8f) / .5f;
            instability = Mathf.Clamp01(instability + (stress > 0 ? stress * .9f : -.3f) * dt);
            core.localPosition = Vector3.zero + Random.insideUnitSphere * .008f * instability;
            DrawCracks(instability);
            if (coreVoice) { coreVoice.volume = Mathf.Lerp(.05f, .45f, instability) * (sfx ? sfx.Volume(RedAudio.Cue.CoreUnstable) * 2 : .3f); coreVoice.pitch = 1 + instability * .5f; }
            if (Time.time >= nextHaptic) { nextHaptic = Time.time + .12f; float amp = .03f + .3f * instability; RedInput.Pulse(a, amp, .05f); RedInput.Pulse(b, amp, .05f); }
            if (instability >= 1f) { DropCore("Ядро сорвалось и вернулось на последнюю подставку. Переносите плавнее, без наклона."); return; }
            var target = NextTarget;
            bool ready = P.coreCheckpoint < 1 || P.ContainerAssembled;
            if (Vector3.Distance(cpos, target.position) < .13f)
            {
                if (ready) SeatCore(P.coreCheckpoint + 1, a, b);
                else Hint(port, "Сначала соберите контейнер: картриджи, оболочка, защёлки, кольцо.", 2f);
            }
            else
            {
                for (int s = 0; s < 2; s++)
                    if (s != P.coreCheckpoint + 1 && Vector3.Distance(cpos, stands[s].position) < .13f && Time.frameCount % 45 == 0)
                        Hint(stands[s], P.coreCheckpoint >= s ? "Эта подставка уже пройдена." : "Сначала подставка I.", 2f);
            }
        }
        else
        {
            instability = Mathf.Max(0, instability - dt * .6f);
            // after a seat/drop the carrier must first move away (≥0.2 m) before it can pick the core up again
            if (!captureArmed && Vector3.Distance(cpos, core.position) > .2f) captureArmed = true;
            if (captureArmed && coreState != CoreState.Returning && coreState != CoreState.Installed && both && CoreExposed && Vector3.Distance(cpos, core.position) < .14f) CaptureCore(a, b);
            if (coreState == CoreState.InShell || coreState == CoreState.OnStand) core.localPosition = CheckpointLocal(P.coreCheckpoint) + Vector3.up * Mathf.Sin(Time.time * 2.2f) * .004f;
            DrawCracks(0);
        }
        for (int s = 0; s < 2; s++) Glow(standGlow[s], s == P.coreCheckpoint + 1 && CoreExposed && !P.coreInstalled ? RedKit.White : s <= P.coreCheckpoint ? RedKit.Ok * .6f : RedKit.Red * .3f,
            s == P.coreCheckpoint + 1 ? 1f + Mathf.PingPong(Time.time, .8f) : .4f);
    }

    void CaptureCore(IXRSelectInteractor a, IXRSelectInteractor b)
    {
        coreState = CoreState.Carried; instability = 0; coreTouch.enabled = false;
        core.SetParent(cradle, true); core.localPosition = Vector3.zero; core.localRotation = Quaternion.identity;
        sfx?.Play(RedAudio.Cue.Latch, core.position, 1.3f); RedInput.Pulse(a, .1f, .05f); RedInput.Pulse(b, .1f, .05f);
        if (sfx && !coreVoice) coreVoice = sfx.Loop(RedAudio.Cue.CoreUnstable, core, "Core instability voice");
        if (coreVoice) { coreVoice.transform.SetParent(core, false); coreVoice.Play(); }
        Log("core captured by the insulated carrier");
        RefreshAll();
    }

    void SeatCore(int checkpoint, IXRSelectInteractor a, IXRSelectInteractor b)
    {
        P.coreCheckpoint = checkpoint; instability = 0; DrawCracks(0); StopCoreLoop(); captureArmed = false;
        var anchor = Checkpoint(checkpoint);
        core.SetParent(anchor, true);
        StartCoroutine(MoveCore(CheckpointLocal(checkpoint), .25f, checkpoint == 2 ? CoreState.Installed : CoreState.OnStand));
        sfx?.Play(RedAudio.Cue.CoreSeat, anchor.position); RedInput.Pulse(a, .15f, .06f); RedInput.Pulse(b, .15f, .06f);
        if (checkpoint == 2) { P.coreInstalled = true; Good(container, "core lowered into the container gyroscope"); Hint(container, "Верните переносчик на упоры, затем нажмите УБРАТЬ на модуле.", 4f); }
        else Log("core checkpoint: stand " + (checkpoint + 1));
        RefreshAll();
    }

    void DropCore(string reason)
    {
        P.coreDrops++; StopCoreLoop(); captureArmed = false;
        sfx?.Play(RedAudio.Cue.Negative, core.position); sfx?.Play(RedAudio.Cue.Spark, core.position);
        foreach (var h in carrierHolders) RedInput.Pulse(h, .4f, .15f);
        if (sparks) PhaseVisuals.Burst(sparks, core.position, RedKit.Red, 12);
        var anchor = Checkpoint(P.coreCheckpoint);
        core.SetParent(anchor, true);
        StartCoroutine(MoveCore(CheckpointLocal(P.coreCheckpoint), .5f, P.coreCheckpoint < 0 ? CoreState.InShell : CoreState.OnStand));
        Hint(anchor, reason, 4f); Log("core returned to checkpoint " + P.coreCheckpoint + ": " + reason);
        instability = 0; DrawCracks(0);
    }

    IEnumerator MoveCore(Vector3 local, float seconds, CoreState end)
    {
        coreState = CoreState.Returning;
        Vector3 from = core.localPosition;
        for (float t = 0; t < seconds; t += Time.deltaTime) { core.localPosition = Vector3.Lerp(from, local, Mathf.SmoothStep(0, 1, t / seconds)); yield return null; }
        core.localPosition = local; core.localRotation = Quaternion.identity; coreState = end;
        coreTouch.enabled = end != CoreState.Installed && CoreExposed;
        RefreshAll();
    }

    void DrawCracks(float k)
    {
        if (!coreCracks) return;
        if (k < .05f) { coreCracks.positionCount = 0; return; }
        int n = 18; coreCracks.positionCount = n + 1;
        for (int i = 0; i <= n; i++)
        {
            float ang = i / (float)n * Mathf.PI * 2; float r = .04f + (Mathf.PerlinNoise(i * .7f, Time.time * 6) - .5f) * .03f * k;
            coreCracks.SetPosition(i, new Vector3(Mathf.Cos(ang) * r, Mathf.Sin(ang * 3) * .01f * k, Mathf.Sin(ang) * r));
        }
        var c = Color.Lerp(RedKit.Warn, RedKit.Red, k); c.a = k; coreCracks.startColor = coreCracks.endColor = c;
    }

    void StopCoreLoop() { if (coreVoice) coreVoice.Stop(); }

    // ---------------------------------------------------------------- H: sealing
    void OnPressPlate()
    {
        if (!P.coreInstalled) { Locked(pressPlate, "Сначала установите ядро в контейнер."); return; }
        if (!TransferModuleStowed) { Locked(pressPlate, "Сначала верните переносчик и уберите модуль ядра."); return; }
        if (P.lidPressed) return;
        P.lidPressed = true; Click(pressPlate, pressPlate.LastInteractor); Log("lid pressed down");
        Hint(container, "Закройте защёлки в порядке символов: I → II → III.", 4f);
        RefreshAll();
    }
    void OnLeverReleased()
    {
        if (P.leverLocked) return;
        if (!P.ringTight) { lever.AnimateTo(0, .25f); return; }
        if (lever.value <= -80f) { lever.AnimateTo(-90, .1f); lever.locked = true; P.leverLocked = true; StartCoroutine(Seal()); }
        else lever.AnimateTo(0, .3f);
    }
    IEnumerator Seal()
    {
        if (sealing) yield break;
        sealing = true; P.containerSealed = true;
        sfx?.Play(RedAudio.Cue.Seal, container.position); Log("container sealed");
        foreach (var h in new IXRInteractor[] { lever.Holder }) RedInput.Pulse(h, .35f, .15f);
        yield return new WaitForSeconds(.5f);
        sfx?.Play(RedAudio.Cue.Dissolve, root.position + Vector3.up);
        foreach (var go in dissolveOnSeal)
        {
            if (!go || !go.activeSelf) continue;
            var b = ShardVisualGeometry.VisibleBounds(go);
            if (sparks) PhaseVisuals.Burst(sparks, b.center, RedKit.Red, 10);
            go.SetActive(false);
            yield return new WaitForSeconds(.08f);
        }
        yield return new WaitForSeconds(.4f);
        completionPanel.gameObject.SetActive(true);
        SealPresentationDone = true; sealing = false;
        RefreshAll();
    }

    // ---------------------------------------------------------------- per-frame mechanisms
    void UpdateMechanisms(float dt)
    {
        if (bubble) bubble.localPosition = new Vector3(Mathf.Sin(levelKnob.value * Mathf.Deg2Rad) * .025f, .008f, Mathf.Sin(levelKnob.value * .7f * Mathf.Deg2Rad) * .012f);
        if (P.gyroRepaired) for (int i = 0; i < 3; i++) gyroRingVisual[i].Rotate(Vector3.up, (60f + i * 25f) * dt * (i == 1 ? -1 : 1), Space.Self);
        // shell latches: both hands at the same time
        if (TransferModuleReady && P.shellDocked && P.clamps[0] && P.clamps[1] && !P.shellOpen)
        {
            bool l0 = shellLatches[0].value >= .85f, l1 = shellLatches[1].value >= .85f;
            if (l0 && l1) OpenShell();
            // The persistent 0/2 → 1/2 → 2/2 guide explains the second hand without repeated floating text.
        }
        // ring: two-handed tightening (≈90°)
        if (P.ringMounted && P.lidPressed && P.finalLatches >= 3 && !P.ringTight)
        {
            bool both = ringGrips[0].Held && ringGrips[1].Held;
            if (both)
            {
                float d = (gripDelta[0] + gripDelta[1]) * .5f;
                P.ringTurn = Mathf.Clamp(P.ringTurn + d, 0, 100);
                ringSpin.localRotation = Quaternion.Euler(0, P.ringTurn, 0);
                if (P.ringTurn >= 88f) { P.ringTight = true; Good(ringSeat, "locking ring tightened", ringGrips[0].Holder, RedAudio.Cue.Seal); RedInput.Pulse(ringGrips[1].Holder, .2f, .08f); RefreshAll(); }
            }
        }
        gripDelta[0] = gripDelta[1] = 0;
        // container trembles while the core is in and the container not sealed
        if (container && P.coreInstalled && !P.containerSealed) container.localPosition = Random.insideUnitSphere * .0015f;
        else if (container) container.localPosition = Vector3.zero;
        // diagnostic lamp idle
        if (deviceLamp && diagnosing == null && Time.time > diagResultUntil) Glow(deviceLamp, deviceSocket.occupant ? RedKit.White : RedKit.Red * .4f, .3f);
        // cooling frost
        if (coolBody) RedShapes.Tint(coolBody, block, P.coolingRepaired ? new Color(.85f, .93f, 1f) : new Color(.55f, .57f, .6f), P.coolingRepaired ? RedKit.Cold * .25f : Color.black);
        // damage spots pulse
        foreach (var kv in damageSpots) if (kv.Value && kv.Value.gameObject.activeSelf) Glow(kv.Value, RedKit.Red, .6f + Mathf.PingPong(Time.time * 2, 1.4f));
    }

    void RefreshMechanisms()
    {
        var p = P;
        bool docked = p.frameDocked;
        container.gameObject.SetActive(docked);
        containerCage.gameObject.SetActive(p.frameLocked);
        for (int i = 0; i < 3; i++) legs[i].locked = !docked || p.legs[i] || p.frameLocked;
        levelKnob.locked = !docked || p.levelled || p.frameLocked;
        Glow(frameGlow, p.frameLocked ? RedKit.Ok : RedKit.Red, p.frameLocked ? .8f : .3f);
        bool gyroOpen = p.diag[(int)RedPart.Gyro] == RedDiag.Repairable && !p.gyroRepaired;
        for (int i = 0; i < 3; i++) gyroRings[i].locked = !gyroOpen || p.gyroRingLocked[i];
        gyroTwist.locked = !p.gyroInstalled || p.gyroTwisted;
        bool powerOpen = p.diag[(int)RedPart.Power] == RedDiag.Repairable && !p.powerRepaired;
        foreach (var s in powerSegs) if (s) s.locked = !powerOpen;
        bool coolOpen = p.diag[(int)RedPart.Cooling] == RedDiag.Repairable;
        coolValve.locked = !coolOpen || p.coolingRepaired; coolPump.locked = !coolOpen;
        bool pressOpen = p.diag[(int)RedPart.Pressure] == RedDiag.Repairable && !p.pressureRepaired;
        foreach (var s in pistons) s.locked = !pressOpen || pistonSlip;
        lidDrag.locked = p.lidClosed || !(p.gyroTwisted && p.powerInstalled && p.coolingInstalled && p.pressureInstalled);
        for (int i = 0; i < 3; i++)
        {
            Color c = p.coreInstalled && i < p.finalLatches ? RedKit.Ok : p.preLatch[i] ? RedKit.Warn : RedKit.Red;
            Glow(latchLamps[i], c, 1.1f);
        }
        bool tightStage = p.ringMounted && p.lidPressed && p.finalLatches >= 3 && !p.ringTight;
        foreach (var g in ringGrips) { g.locked = !tightStage; }
        leverRoot.gameObject.SetActive(p.ringTight);
        lever.locked = !p.ringTight || p.leverLocked;
        foreach (var l in shellLatches) l.locked = !(p.shellDocked && p.clamps[0] && p.clamps[1]) || p.shellOpen;
        for (int i = 0; i < 2; i++) clampArms[i].localPosition = new Vector3((i == 0 ? 1 : -1) * (p.clamps[i] ? .03f : 0), 0, 0);
        foreach (var kv in damageSpots) kv.Value.gameObject.SetActive(p.diag[(int)kv.Key] == RedDiag.Repairable && !p.Repaired(kv.Key));
        foreach (var kv in rejectMarks) if (kv.Value.Length > 0 && kv.Value[0]) kv.Value[0].transform.parent.gameObject.SetActive(p.diag[(int)kv.Key] == RedDiag.Rejected);
        if (coreTouch) coreTouch.enabled = coreState != CoreState.Carried && coreState != CoreState.Installed && CoreExposed && Time.time >= interferenceUntil;
        // Preserve the side-hinge offset; only the small final press displacement is state-dependent.
        if (lid) lid.localPosition = new Vector3(.18f, p.lidPressed ? -.004f : 0, .15f);
        OnDeviceLidMoved();
    }

    // ---------------------------------------------------------------- persistence → scene
    void ApplyProgress()
    {
        var p = P;
        foreach (var d in drags) d.SetValue(d.value);
        for (int i = 0; i < 3; i++) legs[i].SetValue(p.legs[i] ? -90 : 0);
        levelKnob.SetValue(p.levelled ? 0 : 70);
        if (p.frameDocked) Seat(sockets.First(s => s.name == "Frame dock"), Item(RedPart.Frame), false);
        for (int i = 0; i < 3; i++) gyroRings[i].SetValue(p.gyroRings[i]);
        for (int i = 0; i < 3; i++) powerSegs[i].SetValue(p.powerSegments[i]);
        coolValve.SetValue(p.coolingValve);
        for (int i = 0; i < 3; i++) pistons[i].SetValue(p.pistons[i]);
        var pinParts = new[] { RedPart.PinTriangle, RedPart.PinCircle, RedPart.PinDiamond };
        for (int i = 0; i < 3; i++) if (p.ringPins[i]) Seat(pinSockets[i], Item(pinParts[i]), false);
        if (p.gyroInstalled) Seat(gyroSocket, Item(RedPart.Gyro), false);
        if (p.gyroTwisted) gyroTwist.SetValue(60);
        var cartParts = new[] { RedPart.Power, RedPart.Cooling, RedPart.Pressure };
        for (int i = 0; i < 3; i++) if (Installed(cartParts[i])) Seat(cartSockets[i], Item(cartParts[i]), false);
        lidDrag.SetValue(p.lidClosed ? 0 : 110);
        if (p.ringMounted) Seat(ringSocket, Item(RedPart.Ring), false);
        ringSpin.localRotation = Quaternion.Euler(0, p.ringTurn, 0);
        if (p.ringTight) leverRoot.gameObject.SetActive(true);
        lever.SetValue(p.leverLocked ? -90 : 0);
        if (p.shellDocked) Seat(holderSocket, Item(RedPart.Shell), false);
        SetHalves(p.shellOpen ? 1 : 0);
        foreach (var r in new[] { RedPart.Lens, RedPart.Burnt }) if (p.diag[(int)r] == RedDiag.Rejected) Item(r).Place(ejectTray, Vector3.up * ItemHalfHeight(r), Quaternion.identity, true);
        // core
        if (p.coreInstalled) p.coreCheckpoint = 2;
        core.SetParent(Checkpoint(p.coreCheckpoint), false); core.localPosition = CheckpointLocal(p.coreCheckpoint); core.localRotation = Quaternion.identity;
        coreState = p.coreInstalled ? CoreState.Installed : p.coreCheckpoint >= 0 ? CoreState.OnStand : CoreState.InShell;
        RestoreTransferModule();
        if (p.containerSealed)
        {
            foreach (var go in dissolveOnSeal) if (go) go.SetActive(false);
            completionPanel.gameObject.SetActive(true); SealPresentationDone = true;
        }
        foreach (var g in ringGrips) g.Changed += (d, delta) => gripDelta[d == ringGrips[0] ? 0 : 1] += delta;
        RefreshMechanisms();
    }
}
