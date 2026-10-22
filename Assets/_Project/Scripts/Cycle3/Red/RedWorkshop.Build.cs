using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>Procedural construction of the workshop (station, container, diagnostic device, parts, transfer wing).</summary>
public sealed partial class RedWorkshop
{
    const float DockX = -.04f, DeviceX = .36f, TableTop = .86f, WorkZ = -.08f;

    // container
    Transform container, containerCage, lid, lidPivot, port, ringSeat, leverRoot;
    readonly RedDrag[] legs = new RedDrag[3];
    RedDrag levelKnob, lidDrag, lever;
    Transform bubble; Renderer levelVial, frameGlow;
    Socket gyroSocket, ringSocket; readonly Socket[] cartSockets = new Socket[3];
    readonly RedPress[] latches = new RedPress[3]; readonly Renderer[] latchLamps = new Renderer[3];
    RedPress pressPlate;
    // device
    RedDrag deviceLid, deviceCrank; Socket deviceSocket; Renderer deviceLamp; Transform ejectTray, deviceSpin;
    // parts
    readonly RedDrag[] gyroRings = new RedDrag[3]; RedDrag gyroTwist; readonly Transform[] gyroRingVisual = new Transform[3];
    readonly RedDrag[] powerSegs = new RedDrag[3]; RedPress powerLatch;
    RedDrag coolValve, coolPump; Renderer coolBody;
    readonly RedDrag[] pistons = new RedDrag[3];
    readonly Socket[] pinSockets = new Socket[3]; readonly RedDrag[] ringGrips = new RedDrag[2]; Transform ringSpin;
    readonly Transform[] shellHalves = new Transform[2]; readonly RedDrag[] shellLatches = new RedDrag[2];
    Transform core; XRSimpleInteractable coreTouch; Renderer coreRenderer; LineRenderer coreCracks;
    Socket holderSocket; readonly RedPress[] clamps = new RedPress[2]; readonly Transform[] clampArms = new Transform[2];
    readonly Transform[] stands = new Transform[2]; readonly Renderer[] standGlow = new Renderer[2]; Transform holderCradle;
    Transform carrier, cradle; XRSimpleInteractable[] carrierHandles; Vector3 carrierHome;
    readonly Dictionary<RedPart, Renderer> damageSpots = new Dictionary<RedPart, Renderer>();
    readonly Dictionary<RedPart, LineRenderer[]> rejectMarks = new Dictionary<RedPart, LineRenderer[]>();
    readonly List<RedDrag> drags = new List<RedDrag>();
    readonly List<GameObject> dissolveOnSeal = new List<GameObject>();

    Material M(Material m) => m ? m : kit.metal;

    void Build()
    {
        sparks = PhaseVisuals.Particles(root, kit.particle, 96);
        BuildStation();
        BuildContainer();
        BuildDevice();
        BuildWing();
        BuildItems();
        BuildCompletion();
        BuildVisualFinish();
        BuildWorkshopGuidance();
        BuildDiagnosticPresentation();
        BuildLights();
        BuildStoragePresentation();
        BuildArtDirection();
        BuildWorkshopTargeting();
        BuildRepairSurface();
        BuildTransferModuleControl();
    }

    /// <summary>Reality has no laboratory lights (LabPhaseDissolve disables them): two soft local lights belong to the
    /// workshop itself, so the Lit parts read clearly over passthrough. They exist only while the workshop is visible.</summary>
    void BuildLights()
    {
        foreach (var (name, pos, range, intensity) in new[] { ("Key light", new Vector3(.1f, 2.1f, -.65f), 3.2f, 2.8f), ("Wing light", new Vector3(0, 1.9f, -.6f), 2.6f, 1.9f) })
        {
            var t = RedShapes.Node(name, root, pos);
            var l = t.gameObject.AddComponent<Light>(); l.type = LightType.Point; l.range = range; l.intensity = intensity;
            l.color = new Color(.94f, .97f, 1f); l.shadows = LightShadows.None;
            if (name == "Wing light") wingLight = t;
        }
    }
    Transform wingLight;

    // ---------------------------------------------------------------- station
    void BuildStation()
    {
        station = RedShapes.Node("Assembly station", root, Vector3.zero);
        RedShapes.Box("Top", station, kit.darkMetal, new Vector3(0, TableTop - .02f, 0), new Vector3(1.12f, .04f, .56f));
        RedShapes.Box("Front edge glow", station, kit.energy ? kit.redPaint : kit.metal, new Vector3(0, TableTop - .02f, -.283f), new Vector3(1.1f, .012f, .006f));
        foreach (var x in new[] { -.52f, .52f })
            foreach (var z in new[] { -.24f, .24f })
                RedShapes.Box("Leg", station, kit.metal, new Vector3(x, (TableTop - .04f) * .5f, z), new Vector3(.035f, TableTop - .04f, .035f));
        RedShapes.Box("Shelf", station, kit.darkMetal, new Vector3(0, .22f, 0), new Vector3(1.02f, .02f, .46f));
        var top = new GameObject("Table collider"); top.transform.SetParent(station, false);
        RedShapes.BoxCol(top, new Vector3(0, TableTop - .02f, 0), new Vector3(1.12f, .04f, .56f));
        // status plate on the back edge (readable from the player side)
        statusPanel = RedShapes.Node("Status plate", station, new Vector3(0, 1.49f, .37f));
        PhaseVisuals.Plate("Plate", statusPanel, kit.panelGlass, .88f, .36f).transform.localPosition = new Vector3(0, 0, .004f);
        RedShapes.Box("Stand", station, kit.metal, new Vector3(0, 1.08f, .39f), new Vector3(.025f, .44f, .025f));
        statusTitle = RedShapes.Text("Title", statusPanel, kit.font, "КОНТЕЙНЕР · ФАЗОВАЯ СБОРКА", .24f, new Vector2(.66f, .04f), new Vector3(0, .085f, 0), RedKit.RedSoft);
        statusHint = RedShapes.Text("Objective", statusPanel, kit.font, "", .22f, new Vector2(.64f, .10f), new Vector3(0, .01f, 0), RedKit.White);
        statusCount = RedShapes.Text("Counts", statusPanel, kit.font, "", .17f, new Vector2(.64f, .03f), new Vector3(0, -.085f, 0), new Color(.8f, .7f, .7f));
        stagePips = new LineRenderer[8];
        for (int i = 0; i < 8; i++)
        {
            float x = -.245f + i * .07f;
            stagePips[i] = RedShapes.Line("Stage pip " + (i + 1), statusPanel, kit.energy, .012f, RedKit.Red, new Vector3(x - .02f, -.058f, -.002f), new Vector3(x + .02f, -.058f, -.002f));
        }
    }

    // ---------------------------------------------------------------- container
    void BuildContainer()
    {
        dock = RedShapes.Node("Container dock", station, new Vector3(DockX, TableTop, WorkZ));
        var dockMarker = RedShapes.Mesh("Dock outline", dock, RedShapes.Torus(.16f, .005f), kit.outline, new Vector3(0, .015f, 0));
        var frameSocket = AddSocket("Frame dock", dock, .30f, it => it.part == (int)RedPart.Frame, null, OnFrameDocked, dockMarker);
        frameSocket.lockOnSeat = true;

        container = RedShapes.Node("Container (unfolds on the frame)", dock, Vector3.zero);
        var baseRoot = RedShapes.Node("Frame base", container, new Vector3(0, .07f, 0));
        RedShapes.Cyl("Base plate", baseRoot, kit.darkMetal, Vector3.zero, .30f, .03f);
        frameGlow = RedShapes.Mesh("Frame lock glow", baseRoot, RedShapes.Torus(.152f, .004f), kit.outline, new Vector3(0, .017f, 0));
        // three swing-out legs (folded under the base until deployed)
        for (int i = 0; i < 3; i++)
        {
            float a = i * 120f + 90f; var dir = Quaternion.Euler(0, a, 0) * Vector3.forward;
            var hinge = RedShapes.Node("Leg hinge " + (i + 1), baseRoot, dir * .13f - Vector3.up * .015f, Quaternion.LookRotation(dir));
            var pivot = RedShapes.Node("Leg pivot", hinge, Vector3.zero);
            RedShapes.Box("Leg bar", pivot, kit.metal, new Vector3(0, 0, -.06f), new Vector3(.018f, .018f, .12f));
            RedShapes.Box("Leg foot", pivot, kit.rubber, new Vector3(0, 0, -.12f), new Vector3(.03f, .012f, .03f));
            var grip = new GameObject("Leg grip " + (i + 1)); grip.transform.SetParent(pivot, false); grip.transform.localPosition = new Vector3(0, 0, -.1f);
            var col = RedShapes.BoxCol(grip, Vector3.zero, new Vector3(.06f, .06f, .09f));
            // folded = 0 (bar lies under the base, pointing inward); deployed = 90 (bar points down → supports)
            var leg = RedDrag.Make(grip, RedDrag.Mode.Rotary, pivot, Vector3.right, -95, 0, 0, col); leg.label = "leg " + (i + 1);
            int index = i; leg.Released += _ => OnLegReleased(index);
            legs[i] = leg; drags.Add(leg);
        }
        // level indicator: vial with a bubble + knob
        var vial = RedShapes.Node("Level indicator", baseRoot, new Vector3(0, .02f, -.1f));
        levelVial = RedShapes.Cyl("Vial", vial, kit.glass, Vector3.zero, .07f, .012f);
        RedShapes.Mesh("Vial ring", vial, RedShapes.Torus(.012f, .0015f), kit.outline, new Vector3(0, .007f, 0));
        bubble = RedShapes.Ball("Bubble", vial, kit.redPaint, new Vector3(0, .008f, 0), new Vector3(.012f, .006f, .012f)).transform;
        var knobPivot = RedShapes.Node("Level knob pivot", baseRoot, new Vector3(.1f, .025f, -.09f));
        RedShapes.Cyl("Knob", knobPivot, kit.metal, new Vector3(0, .012f, 0), .04f, .024f);
        RedShapes.Box("Knob pointer", knobPivot, kit.redPaint, new Vector3(0, .026f, .012f), new Vector3(.006f, .004f, .02f));
        var knobGrip = new GameObject("Level knob grip"); knobGrip.transform.SetParent(knobPivot, false);
        var kc = RedShapes.BoxCol(knobGrip, new Vector3(0, .015f, 0), new Vector3(.07f, .05f, .07f));
        levelKnob = RedDrag.Make(knobGrip, RedDrag.Mode.Rotary, knobPivot, Vector3.up, -120, 120, 70, kc); levelKnob.label = "level knob";
        levelKnob.Released += _ => OnLevelReleased(); drags.Add(levelKnob);

        // cage, sockets, lid — appear when the frame locks
        containerCage = RedShapes.Node("Container cage", container, new Vector3(0, .085f, 0));
        for (int i = 0; i < 4; i++)
        {
            float a = i * 90f + 45f; var d = Quaternion.Euler(0, a, 0) * Vector3.forward;
            RedShapes.Box("Cage post", containerCage, kit.metal, d * .15f + Vector3.up * .15f, new Vector3(.016f, .3f, .016f));
        }
        RedShapes.Mesh("Cage ring low", containerCage, RedShapes.Torus(.15f, .006f), kit.metal, new Vector3(0, .02f, 0));
        RedShapes.Mesh("Cage ring high", containerCage, RedShapes.Torus(.15f, .006f), kit.metal, new Vector3(0, .29f, 0));
        // gyroscope bay (bottom centre)
        var gyroAnchor = RedShapes.Node("Gyro bay", containerCage, new Vector3(0, .08f, 0));
        var gyroMarker = RedShapes.Mesh("Gyro bay outline", gyroAnchor, RedShapes.Torus(.095f, .004f), kit.outline, Vector3.zero);
        gyroSocket = AddSocket("Gyro bay", gyroAnchor, .16f, it => it.part == (int)RedPart.Gyro && P.gyroRepaired, () => P.frameLocked && !P.lidClosed, OnGyroInstalled, gyroMarker);
        gyroSocket.lockOnSeat = true;
        gyroSocket.rejectReason = it => it.part == (int)RedPart.Gyro ? "Гироскоп не отремонтирован: метки колец не совмещены." : "Это место для гироскопа.";
        // three cartridge sleeves with symbols (front half, facing the player)
        var cartParts = new[] { RedPart.Power, RedPart.Cooling, RedPart.Pressure };
        var cartGlyph = new[] { RedGlyphs.Glyph.Lightning, RedGlyphs.Glyph.Snowflake, RedGlyphs.Glyph.Dial };
        var cartPos = new[] { new Vector3(-.12f, .14f, -.11f), new Vector3(0, .14f, -.16f), new Vector3(.12f, .14f, -.11f) };
        for (int i = 0; i < 3; i++)
        {
            var sleeve = RedShapes.Node("Sleeve " + cartParts[i], containerCage, cartPos[i]);
            RedShapes.Mesh("Sleeve ring", sleeve, RedShapes.Torus(.044f, .006f), kit.metal, new Vector3(0, -.06f, 0));
            RedShapes.Mesh("Sleeve ring top", sleeve, RedShapes.Torus(.044f, .006f), kit.metal, new Vector3(0, .07f, 0));
            var plate = RedShapes.Node("Symbol plate", sleeve, new Vector3(0, -.105f, -.05f));
            RedShapes.Box("Plate", plate, kit.darkMetal, new Vector3(0, 0, .004f), new Vector3(.05f, .05f, .006f));
            RedGlyphs.Draw(cartGlyph[i], plate, kit.whiteEnergy, .036f, .0025f, RedKit.White);
            var marker = RedShapes.Mesh("Sleeve outline", sleeve, RedShapes.Torus(.05f, .003f), kit.outline, new Vector3(0, .085f, 0));
            var part = cartParts[i]; int idx = i;
            cartSockets[i] = AddSocket("Cartridge " + part, sleeve, .13f, it => it.part == (int)part && P.Repaired(part), () => P.gyroTwisted && !P.lidClosed, it => OnCartridgeInstalled(part), marker);
            cartSockets[i].lockOnSeat = true;
            cartSockets[i].rejectReason = it => RejectCartridge(it, part);
        }
        // hinged lid with a central port
        // Side hinge parks the open lid OUTSIDE the rack sightline, not above the lower shelf.
        // The closed world pose of every port/latch/press remains exactly the original pose.
        lidPivot = RedShapes.Node("Lid hinge", containerCage, new Vector3(-.18f, .305f, 0));
        lid = RedShapes.Node("Lid", lidPivot, new Vector3(.18f,0,.15f));
        RedShapes.Cyl("Side hinge pin", containerCage, kit.metal, new Vector3(-.18f,.305f,0), .026f, .14f, Quaternion.Euler(90,0,0));
        RedShapes.Cyl("Lid plate", lid, kit.redPaint, new Vector3(0, .012f, -.15f), .32f, .024f);
        RedShapes.Mesh("Port rim", lid, RedShapes.Torus(.045f, .007f), kit.metal, new Vector3(0, .026f, -.15f));
        port = RedShapes.Node("Core port", lid, new Vector3(0, .03f, -.15f));
        var lidGrip = new GameObject("Lid grip"); lidGrip.transform.SetParent(lid, false);
        RedShapes.Box("Lid handle", lid, kit.metal, new Vector3(0, .035f, -.29f), new Vector3(.08f, .02f, .02f));
        var lc = RedShapes.BoxCol(lidGrip, new Vector3(0, .03f, -.27f), new Vector3(.14f, .07f, .08f));
        lidDrag = RedDrag.Make(lidGrip, RedDrag.Mode.Rotary, lidPivot, Vector3.forward, 0, 110, 110, lc); lidDrag.label = "container lid";
        lidDrag.visualAngleScale = 270f / 110f; lidDrag.remoteLiftDegreesPerMetre = 500f; lidDrag.Apply();
        lidDrag.Released += _ => OnLidReleased(); lidDrag.LockedTouch += _ => Locked(lidDrag, "Сначала установите гироскоп и три картриджа."); drags.Add(lidDrag);
        // latches around the lid rim, ordered by roman numerals
        var latchGlyph = new[] { RedGlyphs.Glyph.One, RedGlyphs.Glyph.Two, RedGlyphs.Glyph.Three };
        var latchAngles = new[] { 230f, 180f, 130f };
        for (int i = 0; i < 3; i++)
        {
            var d = Quaternion.Euler(0, latchAngles[i], 0) * Vector3.forward;
            var lt = RedShapes.Node("Latch " + (i + 1), containerCage, d * .17f + Vector3.up * .29f, Quaternion.LookRotation(d));
            var capT = RedShapes.Box("Latch hook", lt, kit.metal, new Vector3(0, .01f, .01f), new Vector3(.04f, .03f, .025f)).transform;
            latchLamps[i] = RedShapes.Box("Latch lamp", lt, kit.outline, new Vector3(0, .032f, .012f), new Vector3(.03f, .006f, .02f));
            var plate = RedShapes.Node("Numeral", lt, new Vector3(0, -.03f, .025f));
            plate.localRotation = Quaternion.Euler(0, 180, 0);
            RedGlyphs.Draw(latchGlyph[i], plate, kit.whiteEnergy, .022f, .0022f, RedKit.White);
            var grip = new GameObject("Latch grip"); grip.transform.SetParent(lt, false);
            var col = RedShapes.BoxCol(grip, new Vector3(0, .01f, .01f), new Vector3(.07f, .07f, .07f));
            var press = RedPress.Make(grip, capT, col); press.label = "latch " + (i + 1); press.pressOffset = new Vector3(0, -.006f, 0);
            int idx = i; press.Pressed += _ => OnLatch(idx); latches[i] = press;
        }
        // ring seat on the closed lid, press plate and the final lever
        ringSeat = RedShapes.Node("Ring seat", containerCage, new Vector3(0, .345f, 0));
        var ringMarker = RedShapes.Mesh("Ring seat outline", ringSeat, RedShapes.Torus(.19f, .004f), kit.outline, Vector3.zero);
        ringSocket = AddSocket("Ring seat", ringSeat, .2f, it => it.part == (int)RedPart.Ring && P.ringRepaired, () => P.lidClosed && P.preLatch[0] && P.preLatch[1] && P.preLatch[2] && !P.ringMounted, OnRingMounted, ringMarker);
        ringSocket.lockOnSeat = true;
        ringSocket.rejectReason = it => it.part == (int)RedPart.Ring ? "Кольцо не готово: вставьте три штифта." : "Здесь устанавливается запирающее кольцо.";
        var pressT = RedShapes.Node("Press plate", lid, new Vector3(.08f, .03f, -.07f));
        var pressCap = RedShapes.Box("Press pad", pressT, kit.metal, new Vector3(0, .006f, 0), new Vector3(.05f, .012f, .05f)).transform;
        RedGlyphs.Draw(RedGlyphs.Glyph.Lock, RedShapes.Node("Press glyph", pressT, new Vector3(0, .013f, 0), Quaternion.Euler(90, 0, 0)), kit.whiteEnergy, .03f, .002f, RedKit.White);
        var pg = new GameObject("Press grip"); pg.transform.SetParent(pressT, false);
        pressPlate = RedPress.Make(pg, pressCap, RedShapes.BoxCol(pg, new Vector3(0, .01f, 0), new Vector3(.08f, .05f, .08f)));
        pressPlate.label = "press plate"; pressPlate.Pressed += _ => OnPressPlate();
        leverRoot = RedShapes.Node("Seal lever", station, new Vector3(DockX - .26f, TableTop, WorkZ-.14f));
        RedShapes.Box("Lever base", leverRoot, kit.darkMetal, new Vector3(0, .02f, 0), new Vector3(.08f, .04f, .1f));
        var leverPivot = RedShapes.Node("Lever pivot", leverRoot, new Vector3(0, .04f, 0));
        RedShapes.Box("Lever arm", leverPivot, kit.metal, new Vector3(0, .07f, 0), new Vector3(.018f, .14f, .018f));
        RedShapes.Ball("Lever knob", leverPivot, kit.redPaint, new Vector3(0, .15f, 0), Vector3.one * .04f);
        RedShapes.Text("LOCK", leverRoot, kit.font, "LOCK", .16f, new Vector2(.1f, .03f), new Vector3(0, .02f, -.08f), RedKit.White).transform.localRotation = Quaternion.Euler(60, 0, 0);
        var lg = new GameObject("Lever grip"); lg.transform.SetParent(leverPivot, false);
        lever = RedDrag.Make(lg, RedDrag.Mode.Rotary, leverPivot, Vector3.right, -90, 0, 0, RedShapes.BoxCol(lg, new Vector3(0, .12f, 0), new Vector3(.07f, .1f, .07f)));
        lever.label = "seal lever"; lever.Released += _ => OnLeverReleased(); lever.Changed += (_, __) => P.leverAngle = lever.value; drags.Add(lever);
    }

    // ---------------------------------------------------------------- diagnostic device
    void BuildDevice()
    {
        device = RedShapes.Node("Diagnostic device", station, new Vector3(DeviceX, TableTop, WorkZ), Quaternion.Euler(0,-12,0));
        RedShapes.Box("Body", device, kit.darkMetal, new Vector3(0, .07f, 0), new Vector3(.30f, .14f, .22f));
        RedShapes.Box("Face band", device, kit.redPaint, new Vector3(0, .1f, -.111f), new Vector3(.29f, .02f, .004f));
        RedShapes.Text("Label", device, kit.font, "ДИАГНОСТИКА", .15f, new Vector2(.26f, .03f), new Vector3(0, .05f, -.113f), RedKit.White);
        deviceLamp = RedShapes.Ball("Result lamp", device, kit.outline, new Vector3(.11f, .1f, -.112f), Vector3.one * .022f);
        var socketT = RedShapes.Node("Test socket", device, new Vector3(0, .15f, 0));
        var sm = RedShapes.Mesh("Socket ring", socketT, RedShapes.Torus(.075f, .005f), kit.outline, Vector3.zero);
        deviceSpin = socketT;
        deviceSocket = AddSocket("Diagnostic socket", socketT, .16f, it => Diagnosable((RedPart)it.part) && (P.diag[it.part] == RedDiag.Unknown || P.Repaired((RedPart)it.part)),
            () => deviceLid && deviceLid.value >= 70, OnDeviceLoaded, sm);
        deviceSocket.rejectReason = it => Diagnosable((RedPart)it.part) ? "Деталь уже проверена." : "Этот предмет не нужно проверять.";
        deviceSocket.unseated = _ => { deviceLamp.gameObject.SetActive(true); Glow(deviceLamp, RedKit.White, .2f); };
        var lidHinge = RedShapes.Node("Device lid hinge", device, new Vector3(0, .14f, .11f));
        RedShapes.Box("Device lid", lidHinge, kit.metal, new Vector3(0, .008f, -.11f), new Vector3(.30f, .016f, .22f));
        RedShapes.Box("Window", lidHinge, kit.glass, new Vector3(0, .017f, -.11f), new Vector3(.16f, .004f, .12f));
        // A front-mounted linked handle stays accessible even with the large ring in the socket.
        // The lid still parks flat behind the instrument; the player need not reach through its contents.
        var lg = new GameObject("Device lid grip"); lg.transform.SetParent(device, false);
        lg.transform.localPosition = new Vector3(.14f,.065f,-.245f);
        RedShapes.Box("Lid handle rail", device, kit.darkMetal, new Vector3(.14f,.10f,-.228f), new Vector3(.055f,.14f,.018f));
        RedShapes.Box("Lid front handle", lg.transform, kit.redPaint, Vector3.zero, new Vector3(.075f,.035f,.035f));
        RedShapes.Box("Lid tab", lidHinge, kit.redPaint, new Vector3(0, .012f, -.23f), new Vector3(.08f, .014f, .02f));
        deviceLid = RedDrag.Make(lg, RedDrag.Mode.Rotary, lidHinge, Vector3.right, 0, 100, 0, RedShapes.BoxCol(lg, Vector3.zero, new Vector3(.10f,.07f,.07f)));
        deviceLid.label = "device lid"; deviceLid.Released += _ => OnDeviceLid(); deviceLid.Changed += (_, __) => OnDeviceLidMoved(); drags.Add(deviceLid);
        deviceLid.visualAngleScale = 1.8f; deviceLid.remoteLiftDegreesPerMetre = 500f;
        deviceLid.liftAtAnyDistance = true;
        var crankMount = RedShapes.Node("Front crank mount", device, new Vector3(.09f, .09f, -.13f), Quaternion.Euler(0, 90, 0));
        var crankPivot = RedShapes.Node("Crank axle", crankMount, Vector3.zero);
        RedShapes.Cyl("Axle", crankPivot, kit.metal, new Vector3(.01f, 0, 0), .025f, .02f, Quaternion.Euler(0, 0, 90));
        RedShapes.Box("Crank arm", crankPivot, kit.metal, new Vector3(.025f, 0, .035f), new Vector3(.012f, .012f, .07f));
        RedShapes.Cyl("Crank knob", crankPivot, kit.redPaint, new Vector3(.045f, 0, .07f), .022f, .04f, Quaternion.Euler(0, 0, 90));
        var cg = new GameObject("Crank grip"); cg.transform.SetParent(crankPivot, false);
        deviceCrank = RedDrag.Make(cg, RedDrag.Mode.Rotary, crankPivot, Vector3.right, 0, 0, 0, RedShapes.BoxCol(cg, new Vector3(.045f, 0, .06f), new Vector3(.07f, .07f, .09f)));
        deviceCrank.wrap = true; deviceCrank.label = "diagnostic crank";
        deviceCrank.Changed += OnCrank; deviceCrank.LockedTouch += _ => Locked(deviceCrank, "Поместите деталь в гнездо и закройте крышку."); drags.Add(deviceCrank);
        ejectTray = RedShapes.Node("Reject tray", station, new Vector3(DeviceX + .02f, TableTop + .02f, -.2f));
        RedShapes.Box("Tray", ejectTray, kit.darkMetal, new Vector3(0, -.012f, 0), new Vector3(.18f, .012f, .1f));
        RedGlyphs.Draw(RedGlyphs.Glyph.Cross, RedShapes.Node("Tray glyph", ejectTray, new Vector3(.07f, -.004f, 0), Quaternion.Euler(90, 0, 0)), kit.energy, .03f, .002f, RedKit.Red);
    }

    // ---------------------------------------------------------------- transfer wing (cradle, two stands, carrier)
    void BuildWing()
    {
        wing = RedShapes.Node("Tabletop core transfer module", station, new Vector3(0,TableTop,RepairZ));
        var w = RedWorkshopPlacement.WingLocal;
        var holder = RedShapes.Node("Shell cradle", wing, w[0]);
        RedShapes.Cyl("Short column", holder, kit.metal, new Vector3(0,.065f,0), .057f,.09f);
        RedShapes.Cyl("Tabletop foot", holder, kit.darkMetal, new Vector3(0,.018f,0), .17f,.03f);
        holderCradle = RedShapes.Node("Cradle", holder, new Vector3(0,.17f,0));
        var hm = RedShapes.Mesh("Cradle ring", holderCradle, RedShapes.Torus(.08f, .008f), kit.metal, new Vector3(0, -.06f, 0));
        holderSocket = AddSocket("Shell cradle", holderCradle, .16f, it => it.part == (int)RedPart.Shell,
            () => TransferModuleReady && P.ContainerAssembled && !P.coreInstalled && !P.shellDocked, OnShellDocked, hm);
        holderSocket.lockOnSeat = true; holderSocket.rejectReason = _ => "Подставка предназначена для кристаллической оболочки.";
        for (int i = 0; i < 2; i++)
        {
            float sx = i == 0 ? -1 : 1;
            var arm = RedShapes.Node("Clamp " + (i + 1), holderCradle, new Vector3(sx * .12f, -.04f, 0));
            clampArms[i] = RedShapes.Node("Clamp arm", arm, Vector3.zero);
            RedShapes.Box("Jaw", clampArms[i], kit.redPaint, new Vector3(-sx * .02f, .03f, 0), new Vector3(.02f, .06f, .05f));
            var capT = RedShapes.Box("Clamp button", arm, kit.metal, new Vector3(sx * .025f, -.03f, 0), new Vector3(.03f, .03f, .03f)).transform;
            var g = new GameObject("Clamp grip"); g.transform.SetParent(arm, false);
            var press = RedPress.Make(g, capT, RedShapes.BoxCol(g, new Vector3(sx * .02f, -.01f, 0), new Vector3(.07f, .09f, .07f)));
            press.label = "clamp " + (i + 1); int idx = i; press.Pressed += _ => OnClamp(idx); clamps[i] = press;
        }
        for (int i = 0; i < 2; i++)
        {
            var st = RedShapes.Node("Temporary stand " + (i + 1), wing, w[i + 1]);
            RedShapes.Cyl("Short column", st, kit.metal, new Vector3(0,.065f,0), .04f,.09f);
            RedShapes.Cyl("Tabletop foot", st, kit.darkMetal, new Vector3(0,.018f,0), .13f,.03f);
            stands[i] = RedShapes.Node("Stand cradle", st, new Vector3(0,.16f,0));
            standGlow[i] = RedShapes.Mesh("Cradle ring", stands[i], RedShapes.Torus(.05f, .006f), kit.outline, new Vector3(0, -.03f, 0));
            RedShapes.Box("Prong", stands[i], kit.metal, new Vector3(.04f, -.015f, 0), new Vector3(.01f, .03f, .01f));
            RedShapes.Box("Prong", stands[i], kit.metal, new Vector3(-.04f, -.015f, 0), new Vector3(.01f, .03f, .01f));
            var tag = RedShapes.Node("Stand numeral", st, new Vector3(0,.04f,-.08f));
            RedGlyphs.Draw(i == 0 ? RedGlyphs.Glyph.One : RedGlyphs.Glyph.Two, tag, kit.whiteEnergy, .05f, .003f, RedKit.White);
            dissolveOnSeal.Add(st.gameObject);
        }
        dissolveOnSeal.Add(holder.gameObject);
        // two-handed insulated carrier
        carrierHome = new Vector3(0,.18f,-.17f);
        carrier = RedShapes.Node("Insulated core carrier", wing, carrierHome);
        RedShapes.Box("Bar", carrier, kit.darkMetal, Vector3.zero, new Vector3(.46f, .026f, .03f));
        RedShapes.Box("Insulation", carrier, kit.rubber, new Vector3(0, .02f, 0), new Vector3(.2f, .015f, .04f));
        cradle = RedShapes.Node("Carrier cradle", carrier, new Vector3(0, -.07f, 0));
        RedShapes.Mesh("Cradle ring", cradle, RedShapes.Torus(.045f, .005f), kit.metal, Vector3.zero);
        for (int i = 0; i < 3; i++) { var d = Quaternion.Euler(0, i * 120, 0) * Vector3.forward; RedShapes.Box("Prong", carrier, kit.metal, d * .04f + new Vector3(0, -.035f, 0), new Vector3(.006f, .07f, .006f)); }
        carrierHandles = new XRSimpleInteractable[2];
        for (int i = 0; i < 2; i++)
        {
            float sx = i == 0 ? -1 : 1;
            var h = new GameObject(i == 0 ? "Left handle" : "Right handle"); h.transform.SetParent(carrier, false); h.transform.localPosition = new Vector3(sx * .23f, 0, 0);
            RedShapes.Cyl("Grip", h.transform, kit.rubber, new Vector3(0, -.02f, 0), .035f, .11f);
            RedShapes.Mesh("Grip band", h.transform, RedShapes.Torus(.02f, .003f), kit.outline, new Vector3(0, .035f, 0));
            h.SetActive(false);
            var col = RedShapes.BoxCol(h, new Vector3(0, -.02f, 0), new Vector3(.08f, .15f, .08f));
            var s = h.AddComponent<XRSimpleInteractable>(); s.colliders.Clear(); s.colliders.Add(col);
            h.SetActive(true);
            int idx = i; s.selectEntered.AddListener(a => OnCarrierHandle(idx, true, a.interactorObject)); s.selectExited.AddListener(a => OnCarrierHandle(idx, false, a.interactorObject));
            carrierHandles[i] = s;
        }
        dissolveOnSeal.Add(carrier.gameObject);
    }

    void SetSide(int s)
    {
        // Compatibility with previously supplied Layout structs: tabletop checkpoints no longer mirror to a side wing.
        side = 1;
    }

    // ---------------------------------------------------------------- roaming parts
    void BuildItems()
    {
        items[(int)RedPart.Frame] = BuildFrame();
        items[(int)RedPart.Gyro] = BuildGyro();
        items[(int)RedPart.Power] = BuildPower(false);
        items[(int)RedPart.Burnt] = BuildPower(true);
        items[(int)RedPart.Cooling] = BuildCooling();
        items[(int)RedPart.Pressure] = BuildPressure();
        items[(int)RedPart.Ring] = BuildRing();
        items[(int)RedPart.Lens] = BuildLens();
        items[(int)RedPart.Shell] = BuildShell();
        items[(int)RedPart.Cassette] = BuildCassette();
        dissolveOnSeal.Add(items[(int)RedPart.Lens].gameObject); dissolveOnSeal.Add(items[(int)RedPart.Burnt].gameObject);
        dissolveOnSeal.Add(items[(int)RedPart.Cassette].gameObject); dissolveOnSeal.Add(items[(int)RedPart.Shell].gameObject);
        dissolveOnSeal.Add(device.gameObject);
    }

    static Quaternion HomeRotation(RedPart p) => Quaternion.identity;
    static float ItemHalfHeight(RedPart p) => p switch
    {
        RedPart.Frame => .04f, RedPart.Gyro => .05f, RedPart.Power or RedPart.Burnt or RedPart.Cooling or RedPart.Pressure => .09f,
        RedPart.Ring => .025f, RedPart.Lens => .015f, RedPart.Shell => .095f, RedPart.Cassette => .03f, _ => .03f
    };

    RedGrabItem Item(RedPart p, GameObject go, params Collider[] cols)
    {
        go.transform.SetParent(root, false);
        var it = RedGrabItem.Make(go, (int)p, Name(p), this, cols);
        BuildHomeMarker(go.transform);
        return it;
    }

    void BuildHomeMarker(Transform item)
    {
        // A faint phase bracket under every roaming part (visible only while the part rests at its home spot).
        var m = RedShapes.Mesh("Phase bracket", item, RedShapes.Torus(.057f, .0015f, 32, 6), kit.redPaint, new Vector3(0, -.12f, 0));
        m.gameObject.AddComponent<RedHomeMarker>().item = item;
    }

    Renderer Damage(RedPart p, Transform parent, Vector3 pos, float size)
    {
        var r = RedShapes.Ball("Damage spot", parent, kit.outline, pos, Vector3.one * size);
        r.gameObject.SetActive(false); damageSpots[p] = r; return r;
    }

    void RejectMark(RedPart p, Transform parent, Vector3 pos)
    {
        var t = RedShapes.Node("Reject mark", parent, pos);
        rejectMarks[p] = RedGlyphs.Draw(RedGlyphs.Glyph.Cross, t, kit.energy, .05f, .004f, RedKit.Red);
        t.gameObject.SetActive(false);
    }

    RedGrabItem BuildFrame()
    {
        var go = new GameObject("Folding container frame");
        RedShapes.Box("Folded body", go.transform, kit.darkMetal, Vector3.zero, new Vector3(.28f, .06f, .28f));
        RedShapes.Box("Edge", go.transform, kit.metal, new Vector3(0, .032f, 0), new Vector3(.26f, .006f, .26f));
        for (int i = 0; i < 3; i++) { var d = Quaternion.Euler(0, i * 120 + 90, 0) * Vector3.forward; RedShapes.Box("Folded leg", go.transform, kit.metal, d * .07f + Vector3.up * .036f, new Vector3(.018f, .012f, .12f), Quaternion.LookRotation(d)); }
        RedShapes.Box("Handle", go.transform, kit.rubber, new Vector3(0, .05f, -.1f), new Vector3(.1f, .02f, .02f));
        var plate = RedShapes.Node("Scheme fragment", go.transform, new Vector3(0, .037f, .05f), Quaternion.Euler(90, 0, 0));
        RedGlyphs.Draw(RedGlyphs.Glyph.Circle, plate, kit.whiteEnergy, .06f, .002f, RedKit.White);
        var col = RedShapes.BoxCol(go, Vector3.zero, new Vector3(.3f, .1f, .3f));
        return Item(RedPart.Frame, go, col);
    }

    RedGrabItem BuildGyro()
    {
        var go = new GameObject("Three-ring gyroscope");
        RedShapes.Cyl("Hub", go.transform, kit.darkMetal, Vector3.zero, .05f, .06f);
        RedShapes.Cyl("Base", go.transform, kit.metal, new Vector3(0, -.045f, 0), .2f, .015f);
        RedShapes.Box("Index arrow", go.transform, kit.whiteEnergy ? kit.redPaint : kit.metal, new Vector3(0, .034f, .035f), new Vector3(.01f, .006f, .03f));
        float[] radius = { .085f, .068f, .051f }; float[] y = { .02f, 0f, -.02f };
        for (int i = 0; i < 3; i++)
        {
            var pivot = RedShapes.Node("Ring " + (i + 1), go.transform, new Vector3(0, y[i], 0));
            RedShapes.Mesh("Torus", pivot, RedShapes.Torus(radius[i], .006f), kit.metal, Vector3.zero);
            RedShapes.Box("Engraved mark", pivot, kit.redPaint, new Vector3(0, .006f, radius[i]), new Vector3(.008f, .006f, .014f));
            var knob = new GameObject("Ring knob " + (i + 1)); knob.transform.SetParent(pivot, false); knob.transform.localPosition = new Vector3(0, 0, radius[i]);
            RedShapes.Ball("Knob", knob.transform, kit.redPaint, Vector3.zero, Vector3.one * .016f);
            var col = knob.AddComponent<SphereCollider>(); col.radius = .015f;
            var d = RedDrag.Make(knob, RedDrag.Mode.Rotary, pivot, Vector3.up, -720, 720, P.gyroRings[i], col);
            d.label = "gyro ring " + (i + 1); int idx = i;
            d.Changed += (_, __) => OnGyroRing(idx); d.Released += _ => OnGyroRingReleased(idx); d.LockedTouch += dr => Locked(dr, GyroLockReason());
            gyroRings[i] = d; gyroRingVisual[i] = pivot; drags.Add(d);
        }
        var key = new GameObject("Twist key"); key.transform.SetParent(go.transform, false); key.transform.localPosition = new Vector3(0, .045f, 0);
        RedShapes.Box("Key", key.transform, kit.metal, Vector3.zero, new Vector3(.05f, .02f, .012f));
        var kc = RedShapes.BoxCol(key, Vector3.zero, new Vector3(.08f, .05f, .05f));
        gyroTwist = RedDrag.Make(key, RedDrag.Mode.Rotary, go.transform, Vector3.up, 0, 90, 0, kc); gyroTwist.label = "gyro twist";
        gyroTwist.Released += _ => OnGyroTwistReleased(); gyroTwist.locked = true; drags.Add(gyroTwist);
        Damage(RedPart.Gyro, go.transform, new Vector3(.06f, .03f, .06f), .02f);
        var col2 = RedShapes.BoxCol(go, new Vector3(0, -.03f, 0), new Vector3(.2f, .05f, .2f));
        var hub = go.AddComponent<CapsuleCollider>(); hub.radius = .028f; hub.height = .07f;
        var it = Item(RedPart.Gyro, go, col2, hub);
        key.GetComponent<RedDrag>().enabled = true;
        return it;
    }

    RedGrabItem BuildPower(bool burnt)
    {
        var go = new GameObject(burnt ? "Power cartridge (scorched)" : "Power cartridge");
        var bodyMat = burnt ? kit.charred : kit.redPaint;
        RedShapes.Cyl("Body", go.transform, bodyMat, Vector3.zero, .068f, .17f);
        RedShapes.Cyl("Cap", go.transform, kit.metal, new Vector3(0, .09f, 0), .05f, .012f);
        var face = RedShapes.Node("Symbol", go.transform, new Vector3(0, -.06f, -.036f), Quaternion.Euler(0, 0, 0));
        RedGlyphs.Draw(RedGlyphs.Glyph.Lightning, face, burnt ? kit.energy : kit.whiteEnergy, .03f, .0025f, burnt ? new Color(.35f, .12f, .08f) : RedKit.White);
        float[] ys = { .045f, 0f, -.045f };
        // the three conductive collars, each carrying one third of the lightning stroke
        Vector2[][] strokes = { new[] { new Vector2(.6f, .5f), new Vector2(-.1f, -.5f) }, new[] { new Vector2(-.1f, .5f), new Vector2(.4f, -.5f) }, new[] { new Vector2(.4f, .5f), new Vector2(-.5f, -.5f) } };
        for (int i = 0; i < 3; i++)
        {
            var pivot = RedShapes.Node("Collar " + (i + 1), go.transform, new Vector3(0, ys[i], 0));
            RedShapes.Cyl("Collar", pivot, burnt ? kit.charred : kit.metal, Vector3.zero, .078f, .04f);
            var s = strokes[i];
            RedShapes.Line("Stroke", pivot, burnt ? kit.energy : kit.whiteEnergy, .004f, burnt ? new Color(.3f, .1f, .07f) : RedKit.White,
                new Vector3(s[0].x * .03f, s[0].y * .04f, -.04f), new Vector3(s[1].x * .03f, s[1].y * .04f, -.04f));
            if (burnt) continue;
            var grip = new GameObject("Collar grip " + (i + 1)); grip.transform.SetParent(pivot, false);
            var col = RedShapes.BoxCol(grip, Vector3.zero, new Vector3(.095f, .036f, .095f));
            var d = RedDrag.Make(grip, RedDrag.Mode.Rotary, pivot, Vector3.up, -720, 720, P.powerSegments[i], col);
            d.detents = Steps(-720, 720, 90); d.label = "power collar " + (i + 1); int idx = i;
            d.Released += _ => OnPowerCollar(idx); d.LockedTouch += dr => Locked(dr, "Сначала проверьте картридж в диагностическом приборе.");
            powerSegs[i] = d; drags.Add(d);
        }
        if (!burnt)
        {
            var latchT = RedShapes.Node("Side lock", go.transform, new Vector3(.045f, -.075f, 0));
            var capT = RedShapes.Box("Side lock button", latchT, kit.metal, Vector3.zero, new Vector3(.016f, .02f, .02f)).transform;
            var g = new GameObject("Side lock grip"); g.transform.SetParent(latchT, false);
            powerLatch = RedPress.Make(g, capT, RedShapes.BoxCol(g, Vector3.zero, new Vector3(.05f, .05f, .05f)));
            powerLatch.label = "power side lock"; powerLatch.pressOffset = new Vector3(-.006f, 0, 0); powerLatch.Pressed += _ => OnPowerLatch();
            Damage(RedPart.Power, go.transform, new Vector3(0, 0, -.05f), .018f);
        }
        else
        {
            for (int i = 0; i < 4; i++) RedShapes.Box("Scorch", go.transform, kit.rubber, new Vector3(Random.Range(-.02f, .02f), Random.Range(-.07f, .07f), -.035f), new Vector3(.02f, .01f, .004f), Quaternion.Euler(0, 0, Random.Range(0, 180)));
            RejectMark(RedPart.Burnt, go.transform, new Vector3(0, .02f, -.05f));
        }
        var c = go.AddComponent<CapsuleCollider>(); c.radius = .04f; c.height = .19f;
        return Item(burnt ? RedPart.Burnt : RedPart.Power, go, c);
    }

    static float[] Steps(float a, float b, float step) { var l = new List<float>(); for (float v = a; v <= b + .01f; v += step) l.Add(v); return l.ToArray(); }

    RedGrabItem BuildCooling()
    {
        var go = new GameObject("Cooling cartridge");
        coolBody = RedShapes.Cyl("Body", go.transform, kit.metal, Vector3.zero, .068f, .17f);
        RedShapes.Mesh("Cold band", go.transform, RedShapes.Torus(.035f, .004f), kit.outline, new Vector3(0, -.03f, 0));
        var face = RedShapes.Node("Symbol", go.transform, new Vector3(0, -.055f, -.036f));
        RedGlyphs.Draw(RedGlyphs.Glyph.Snowflake, face, kit.whiteEnergy, .035f, .0025f, RedKit.White);
        // valve on top: cross (off) — circle (bypass) — snowflake (cooling)
        var valvePivot = RedShapes.Node("Valve", go.transform, new Vector3(0, .095f, 0));
        RedShapes.Cyl("Valve knob", valvePivot, kit.redPaint, new Vector3(0, .01f, 0), .045f, .02f);
        RedShapes.Box("Valve pointer", valvePivot, kit.metal, new Vector3(0, .022f, -.016f), new Vector3(.006f, .006f, .025f));
        var g1 = new GameObject("Valve grip"); g1.transform.SetParent(valvePivot, false);
        coolValve = RedDrag.Make(g1, RedDrag.Mode.Rotary, valvePivot, Vector3.up, 0, 180, P.coolingValve, RedShapes.BoxCol(g1, new Vector3(0, .012f, 0), new Vector3(.07f, .05f, .07f)));
        coolValve.detents = new[] { 0f, 90f, 180f }; coolValve.label = "cooling valve";
        coolValve.Released += _ => OnCoolValve(); coolValve.LockedTouch += dr => Locked(dr, "Сначала проверьте картридж в диагностическом приборе."); drags.Add(coolValve);
        var marks = new[] { (RedGlyphs.Glyph.Cross, 0f), (RedGlyphs.Glyph.Circle, 90f), (RedGlyphs.Glyph.Snowflake, 180f) };
        foreach (var (glyph, ang) in marks)
        {
            var d = Quaternion.Euler(0, ang, 0) * Vector3.back;
            var t = RedShapes.Node("Valve mark", go.transform, d * .045f + Vector3.up * .088f, Quaternion.LookRotation(d) * Quaternion.Euler(0, 180, 0));
            RedGlyphs.Draw(glyph, t, kit.whiteEnergy, .014f, .0015f, RedKit.White);
        }
        // pump handle on the side (linear, up/down strokes)
        var pumpPivot = RedShapes.Node("Pump", go.transform, new Vector3(.05f, -.03f, 0));
        RedShapes.Cyl("Pump rod", pumpPivot, kit.metal, new Vector3(0, .02f, 0), .01f, .06f);
        RedShapes.Box("Pump T", pumpPivot, kit.rubber, new Vector3(0, .052f, 0), new Vector3(.04f, .012f, .012f));
        var g2 = new GameObject("Pump grip"); g2.transform.SetParent(pumpPivot, false);
        coolPump = RedDrag.Make(g2, RedDrag.Mode.Linear, pumpPivot, Vector3.up, 0, 1, 0, RedShapes.BoxCol(g2, new Vector3(0, .05f, 0), new Vector3(.06f, .04f, .05f)));
        coolPump.linearLength = .05f; coolPump.label = "cooling pump"; coolPump.Changed += (_, __) => OnPump();
        coolPump.LockedTouch += dr => Locked(dr, "Сначала проверьте картридж в диагностическом приборе."); drags.Add(coolPump);
        Damage(RedPart.Cooling, go.transform, new Vector3(0, .1f, .03f), .018f);
        var c = go.AddComponent<CapsuleCollider>(); c.radius = .04f; c.height = .19f;
        return Item(RedPart.Cooling, go, c);
    }

    RedGrabItem BuildPressure()
    {
        var go = new GameObject("Pressure cartridge");
        RedShapes.Cyl("Body", go.transform, kit.darkMetal, Vector3.zero, .068f, .15f);
        RedShapes.Cyl("Top plate", go.transform, kit.metal, new Vector3(0, .08f, 0), .074f, .01f);
        var face = RedShapes.Node("Symbol", go.transform, new Vector3(0, -.04f, -.036f));
        RedGlyphs.Draw(RedGlyphs.Glyph.Dial, face, kit.whiteEnergy, .035f, .0025f, RedKit.White);
        for (int i = 0; i < 3; i++)
        {
            var d = Quaternion.Euler(0, i * 120, 0) * Vector3.forward * .022f;
            var sleeve = RedShapes.Node("Piston sleeve " + (i + 1), go.transform, d + new Vector3(0, .085f, 0));
            RedShapes.Mesh("Target mark", sleeve, RedShapes.Torus(.013f, .0015f), kit.outline, new Vector3(0, .63f * .04f + .01f, 0));
            var pivot = RedShapes.Node("Piston", sleeve, Vector3.zero);
            RedShapes.Cyl("Rod", pivot, kit.metal, new Vector3(0, .012f, 0), .012f, .03f);
            RedShapes.Cyl("Cap", pivot, kit.redPaint, new Vector3(0, .03f, 0), .02f, .008f);
            var g = new GameObject("Piston grip " + (i + 1)); g.transform.SetParent(pivot, false);
            var dr = RedDrag.Make(g, RedDrag.Mode.Linear, pivot, Vector3.up, 0, 1, P.pistons[i], RedShapes.BoxCol(g, new Vector3(0, .03f, 0), new Vector3(.035f, .035f, .035f)));
            dr.linearLength = .04f; dr.inputLinearLength = .10f; dr.label = "piston " + (i + 1); int idx = i;
            dr.Changed += (_, __) => OnPiston(idx); dr.Released += _ => OnPistonReleased();
            dr.LockedTouch += x => Locked(x, pistonSlip ? "Отпустите рукоятки: давление выравнивается."
                : P.pressureRepaired ? "Давление уже выровнено. Установите картридж."
                : "Сначала проверьте картридж в диагностическом приборе.");
            pistons[i] = dr; drags.Add(dr);
        }
        Damage(RedPart.Pressure, go.transform, new Vector3(0, .09f, -.03f), .018f);
        var c = go.AddComponent<CapsuleCollider>(); c.radius = .04f; c.height = .17f;
        return Item(RedPart.Pressure, go, c);
    }

    RedGrabItem BuildRing()
    {
        var go = new GameObject("Locking ring");
        ringSpin = RedShapes.Node("Ring body", go.transform, Vector3.zero);
        RedShapes.Mesh("Torus", ringSpin, RedShapes.Torus(.18f, .018f, 48, 12), kit.metal, Vector3.zero);
        var glyphs = new[] { RedGlyphs.Glyph.Triangle, RedGlyphs.Glyph.Circle, RedGlyphs.Glyph.Diamond };
        var pinParts = new[] { RedPart.PinTriangle, RedPart.PinCircle, RedPart.PinDiamond };
        float[] ang = { 90f, 210f, 330f };
        for (int i = 0; i < 3; i++)
        {
            var d = Quaternion.Euler(0, ang[i], 0) * Vector3.forward;
            var hole = RedShapes.Node("Pin hole " + glyphs[i], ringSpin, d * .18f + Vector3.up * .022f);
            RedShapes.Mesh("Hole rim", hole, RedShapes.Torus(.014f, .003f), kit.darkMetal, Vector3.zero);
            // Keep the matching symbol on the annulus, beside the socket rather than over its empty centre.
            var glyphOffset = Quaternion.Euler(0, 18, 0) * d * .18f - d * .18f + Vector3.up * .003f;
            var g = RedShapes.Node("Hole glyph", hole, glyphOffset, Quaternion.Euler(90, 0, 0));
            RedGlyphs.Draw(glyphs[i], g, kit.whiteEnergy, .024f, .0018f, RedKit.White);
            var pin = pinParts[i];
            var marker = RedShapes.Mesh("Hole outline", hole, RedShapes.Torus(.02f, .002f), kit.outline, Vector3.zero);
            pinSockets[i] = AddSocket("Pin hole " + glyphs[i], hole, .07f, it => it.part == (int)pin, () => P.diag[(int)RedPart.Ring] == RedDiag.Repairable, it => OnPinSeated(it), marker);
            pinSockets[i].lockOnSeat = true;
            pinSockets[i].rejectReason = it => IsPin(it) ? "Штифт не той формы: отверстие " + PinName(pin) + "." : "Сюда вставляются штифты.";
        }
        for (int i = 0; i < 2; i++)
        {
            float sx = i == 0 ? -1 : 1;
            var grip = new GameObject(i == 0 ? "Left grip" : "Right grip"); grip.transform.SetParent(ringSpin, false); grip.transform.localPosition = new Vector3(sx * .215f, 0, 0);
            RedShapes.Box("Grip", grip.transform, kit.rubber, Vector3.zero, new Vector3(.04f, .03f, .06f));
            var dummy = RedShapes.Node("Grip pivot", grip.transform, Vector3.zero);
            var dr = RedDrag.Make(grip, RedDrag.Mode.Rotary, dummy, Vector3.up, -3600, 3600, 0, RedShapes.BoxCol(grip, Vector3.zero, new Vector3(.10f, .09f, .12f)));
            dr.rotationCenter = ringSpin;
            dr.label = "ring grip " + (i + 1); dr.locked = true; dr.LockedTouch += x => Locked(x, P.ringMounted ? "Затягивайте кольцо двумя руками одновременно." : "Сначала наденьте кольцо на корпус.");
            ringGrips[i] = dr; drags.Add(dr);
        }
        Damage(RedPart.Ring, go.transform, new Vector3(0, .03f, .18f), .02f);
        var c = RedShapes.BoxCol(go, Vector3.zero, new Vector3(.4f, .05f, .4f));
        return Item(RedPart.Ring, go, c);
    }

    static bool IsPin(RedGrabItem it) => it.part == (int)RedPart.PinTriangle || it.part == (int)RedPart.PinCircle || it.part == (int)RedPart.PinDiamond;
    static string PinName(RedPart p) => p == RedPart.PinTriangle ? "треугольное" : p == RedPart.PinCircle ? "круглое" : "ромбовидное";

    RedGrabItem BuildLens()
    {
        var go = new GameObject("Damaged lens");
        RedShapes.Cyl("Glass", go.transform, kit.glass, Vector3.zero, .1f, .012f);
        RedShapes.Mesh("Rim", go.transform, RedShapes.Torus(.05f, .006f), kit.metal, Vector3.zero);
        RedShapes.Line("Crack", go.transform, kit.whiteEnergy, .0015f, new Color(.9f, .9f, 1f, .8f), new Vector3(-.03f, .008f, .02f), new Vector3(0, .008f, -.005f), new Vector3(.02f, .008f, -.03f));
        RedShapes.Line("Crack", go.transform, kit.whiteEnergy, .0015f, new Color(.9f, .9f, 1f, .8f), new Vector3(0, .008f, -.005f), new Vector3(.035f, .008f, .01f));
        RejectMark(RedPart.Lens, go.transform, new Vector3(0, .03f, 0));
        var c = RedShapes.BoxCol(go, Vector3.zero, new Vector3(.12f, .04f, .12f));
        return Item(RedPart.Lens, go, c);
    }

    RedGrabItem BuildShell()
    {
        var go = new GameObject("Crystal shell with core");
        var hinge = RedShapes.Node("Hinge base", go.transform, new Vector3(0, -.09f, 0));
        RedShapes.Cyl("Hinge plate", hinge, kit.darkMetal, Vector3.zero, .09f, .012f);
        for (int i = 0; i < 2; i++)
        {
            float sx = i == 0 ? -1 : 1;
            var half = RedShapes.Node(i == 0 ? "Left half" : "Right half", hinge, Vector3.zero);
            var m = RedShapes.Mesh("Crystal half", half, RedShapes.Crystal(.075f, .19f, 7, .18f), kit.crystal, new Vector3(sx * .028f, .095f, 0), null, new Vector3(.55f, 1, 1));
            var latchPivot = RedShapes.Node("Latch slide", half, new Vector3(sx * .07f, .1f, 0));
            RedShapes.Box("Latch handle", latchPivot, kit.metal, new Vector3(sx * .015f, 0, 0), new Vector3(.03f, .04f, .025f));
            var g = new GameObject("Latch grip"); g.transform.SetParent(latchPivot, false);
            var dr = RedDrag.Make(g, RedDrag.Mode.Linear, latchPivot, new Vector3(sx, 0, 0), 0, 1, 0, RedShapes.BoxCol(g, new Vector3(sx * .015f, 0, 0), new Vector3(.06f, .07f, .06f)));
            dr.linearLength = .04f; dr.springBack = true; dr.locked = true; dr.label = "shell latch " + (i + 1);
            dr.LockedTouch += x => Locked(x, P.shellDocked ? "Сначала зафиксируйте два зажима подставки." : "Установите оболочку в подставку.");
            shellLatches[i] = dr; shellHalves[i] = half; drags.Add(dr);
        }
        core = RedShapes.Node("Unstable core", go.transform, new Vector3(0, .005f, 0));
        coreRenderer = RedShapes.Mesh("Core crystal", core, RedShapes.Crystal(.026f, .07f, 6, .1f), kit.crystal, Vector3.zero);
        coreCracks = RedShapes.Line("Instability cracks", core, kit.energy, .003f, RedKit.Red);
        coreCracks.positionCount = 0;
        core.gameObject.SetActive(false);
        var touch = new GameObject("Core touch"); touch.transform.SetParent(core, false);
        var sc = touch.AddComponent<SphereCollider>(); sc.radius = .045f; touch.SetActive(false);
        coreTouch = touch.AddComponent<XRSimpleInteractable>(); coreTouch.colliders.Clear(); coreTouch.colliders.Add(sc); touch.SetActive(true);
        coreTouch.selectEntered.AddListener(a => OnCoreTouched(a.interactorObject));
        var col = go.AddComponent<SphereCollider>(); col.radius = .085f; col.center = Vector3.zero;
        var it = Item(RedPart.Shell, go, col);
        core.gameObject.SetActive(true);
        return it;
    }

    RedGrabItem BuildCassette()
    {
        var go = new GameObject("Pin cassette");
        RedShapes.Box("Cassette", go.transform, kit.darkMetal, Vector3.zero, new Vector3(.17f, .04f, .07f));
        RedShapes.Box("Label strip", go.transform, kit.redPaint, new Vector3(0, .021f, -.026f), new Vector3(.16f, .004f, .012f));
        var col = RedShapes.BoxCol(go, Vector3.zero, new Vector3(.18f, .05f, .08f));
        var cassette = Item(RedPart.Cassette, go, col);
        var parts = new[] { RedPart.PinTriangle, RedPart.PinCircle, RedPart.PinDiamond };
        var glyphs = new[] { RedGlyphs.Glyph.Triangle, RedGlyphs.Glyph.Circle, RedGlyphs.Glyph.Diamond };
        for (int i = 0; i < 3; i++)
        {
            // Front-edge extraction leaves separate head targets clear of both neighbours and the body.
            float x = -.06f + i * .06f;
            var slot = RedShapes.Node("Slot " + (i + 1), go.transform, new Vector3(x, .045f, -.022f));
            items[(int)parts[i]] = BuildPin(parts[i], slot);
            var mark = RedShapes.Node("Slot symbol " + glyphs[i], go.transform, new Vector3(x, .001f, -.036f));
            RedGlyphs.Draw(glyphs[i], mark, kit.whiteEnergy, .022f, .0012f, RedKit.White);
        }
        return cassette;
    }

    RedGrabItem BuildPin(RedPart p, Transform slot)
    {
        var go = new GameObject("Pin " + p);
        RedShapes.Cyl("Shaft", go.transform, kit.metal, new Vector3(0, -.02f, 0), .014f, .04f);
        if (p == RedPart.PinCircle) RedShapes.Cyl("Head", go.transform, kit.redPaint, new Vector3(0, .008f, 0), .032f, .016f);
        else if (p == RedPart.PinDiamond) RedShapes.Box("Head", go.transform, kit.redPaint, new Vector3(0, .008f, 0), new Vector3(.024f, .016f, .024f), Quaternion.Euler(0, 45, 0));
        else RedShapes.Mesh("Head", go.transform, Prism(3, .02f, .016f), kit.redPaint, new Vector3(0, .008f, 0));
        var glyph = p == RedPart.PinTriangle ? RedGlyphs.Glyph.Triangle : p == RedPart.PinCircle ? RedGlyphs.Glyph.Circle : RedGlyphs.Glyph.Diamond;
        var symbol = RedShapes.Node("Head symbol", go.transform, new Vector3(0, .0168f, 0), Quaternion.Euler(0, 90, 0) * Quaternion.Euler(90, 0, 0));
        RedGlyphs.Draw(glyph, symbol, kit.whiteEnergy, .016f, .001f, RedKit.White);
        // Pick the exposed head, not the buried shaft; nested pins remain independent interactables.
        var c = RedShapes.BoxCol(go, new Vector3(0, .008f, 0), new Vector3(.042f, .032f, .036f));
        go.transform.SetParent(slot, false);
        var it = RedGrabItem.Make(go, (int)p, Name(p), this, c);
        it.SetRest(slot, Vector3.zero, Quaternion.identity);
        return it;
    }

    static Mesh Prism(int sides, float r, float h)
    {
        var m = new Mesh { name = "prism" + sides };
        var v = new List<Vector3>(); var t = new List<int>();
        for (int i = 0; i < sides; i++)
        {
            float a0 = i / (float)sides * Mathf.PI * 2, a1 = (i + 1) / (float)sides * Mathf.PI * 2;
            var p0 = new Vector3(Mathf.Cos(a0) * r, 0, Mathf.Sin(a0) * r); var p1 = new Vector3(Mathf.Cos(a1) * r, 0, Mathf.Sin(a1) * r);
            var up = Vector3.up * h * .5f;
            int k = v.Count; v.AddRange(new[] { p0 - up, p1 - up, p1 + up, p0 + up }); t.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
            k = v.Count; v.AddRange(new[] { up, p1 + up, p0 + up }); t.AddRange(new[] { k, k + 1, k + 2 });
            k = v.Count; v.AddRange(new[] { -up, p0 - up, p1 - up }); t.AddRange(new[] { k, k + 1, k + 2 });
        }
        m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds(); return m;
    }

    void BuildCompletion()
    {
        completionPanel = RedShapes.Node("Container restored panel", station, new Vector3(0, TableTop + .62f, .1f));
        PhaseVisuals.Plate("Plate", completionPanel, kit.panelGlass, .78f, .25f).transform.localPosition = new Vector3(0, 0, .004f);
        RedShapes.Line("Border", completionPanel, kit.energy, .003f, RedKit.Red, new Vector3(-.38f, .12f), new Vector3(.38f, .12f), new Vector3(.38f, -.12f), new Vector3(-.38f, -.12f), new Vector3(-.38f, .12f));
        RedShapes.Text("Title", completionPanel, kit.font, "КОНТЕЙНЕР ВОССТАНОВЛЕН", .34f, new Vector2(.72f, .06f), new Vector3(0, .05f, 0), RedKit.White).textWrappingMode = TextWrappingModes.NoWrap;
        RedShapes.Text("Return", completionPanel, kit.font, "Удерживайте X, чтобы вернуться\nв лабораторию", .28f, new Vector2(.72f, .1f), new Vector3(0, -.04f, 0), RedKit.RedSoft).textWrappingMode = TextWrappingModes.NoWrap;
        completionPanel.gameObject.SetActive(false);
    }

    Socket AddSocket(string name, Transform anchor, float radius, System.Func<RedGrabItem, bool> accepts, System.Func<bool> open, System.Action<RedGrabItem> seated, Renderer marker)
    {
        var s = new Socket { name = name, anchor = anchor, radius = radius, accepts = accepts, open = open, seated = seated, marker = marker };
        sockets.Add(s); return s;
    }

    static bool Diagnosable(RedPart p) => p == RedPart.Gyro || p == RedPart.Power || p == RedPart.Cooling || p == RedPart.Pressure || p == RedPart.Ring || p == RedPart.Lens || p == RedPart.Burnt;
}

/// <summary>Shows a part's phase bracket only while the part rests at its home spot (not held, not seated).</summary>
public sealed class RedHomeMarker : MonoBehaviour
{
    public Transform item;
    Vector3 lastPos; float still;
    void LateUpdate()
    {
        var r = GetComponent<Renderer>(); if (!r || !item) return;
        var gi = item.GetComponent<RedGrabItem>();
        bool home = gi && !gi.Held && gi.Seat == null && gi.RestParent && gi.RestParent.name.StartsWith("Red workshop");
        r.enabled = home;
        transform.rotation = Quaternion.identity; transform.position = item.position - Vector3.up * .12f;
    }
}
