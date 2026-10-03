#if UNITY_EDITOR
// cycle 2 builder (rev 2)
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.Rendering;

/// <summary>
/// Editor-only, idempotent assembly of cycle 2 (purple generator) in Maingame_MR.
/// Touches only its own roots/assets plus: PortalProgressController (mask + purple reaction),
/// Socket_Future_Right (new child points, purple rim material, reaction), PortalCracks/Crack_Purple.
/// Never runs the old Setup/Apply tools. Does not save the scene (the caller saves outside Play Mode).
/// </summary>
public static class Puzzle2SceneBuilder
{
    const string Root = "Assets/_Project/Puzzle2";
    const string Lab2 = "LabRoot/Room_Laboratory_2 ( головоломка2)";
    const string GeneratorRootName = "Puzzle2_PhaseGenerator";
    const string SystemRootName = "Puzzle2_Purple_System";
    static readonly Color Purple = new Color(.62f, .24f, 1f);
    const float BeamY = 1.30f;
    static readonly Vector3 G = new Vector3(-15.15f, 0, 7.05f);
    static readonly Vector3 R1 = new Vector3(-12.25f, 0, 7.05f);
    static readonly Vector3 R2 = new Vector3(-12.25f, 0, 5.40f);
    static readonly Vector3 R3 = new Vector3(-14.20f, 0, 5.40f);
    static readonly Vector3 Rx = new Vector3(-14.20f, 0, 3.85f);
    static readonly Vector3 Term = new Vector3(-15.25f, 0, 6.00f);
    static readonly Vector3 RoomFocus = new Vector3(-13.6f, 1.55f, 5.6f);
    static readonly Vector3[] Route =
    {
        new Vector3(-12.05f, 1.75f, 3.82f), new Vector3(-11.03f, 1.75f, 3.82f), new Vector3(-10.10f, 1.72f, 3.70f),
        new Vector3(-8.95f, 1.68f, 3.40f), new Vector3(-8.22f, 1.68f, 3.33f), new Vector3(-7.45f, 1.70f, 2.55f), new Vector3(-6.65f, 1.72f, 0.60f)
    };
    static StringBuilder log;

    static Transform Find(string path)
    {
        var parts = path.Split('/');
        foreach (var go in EditorSceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (go.name != parts[0]) continue;
            var t = go.transform; bool ok = true;
            for (int i = 1; i < parts.Length && ok; i++) { var c = t.Find(parts[i]); if (!c) ok = false; else t = c; }
            if (ok) return t;
        }
        return null;
    }
    static T Need<T>(T o, string what) where T : Object { if (!o) throw new System.Exception("Missing: " + what); return o; }

    public static string Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return "REFUSED: Play Mode";
        log = new StringBuilder();
        EnsureFolders();
        var labRoom = Need(Find(Lab2), Lab2);
        var portal = Need(Object.FindFirstObjectByType<PortalProgressController>(), "PortalProgressController");
        var reality = Need(Object.FindFirstObjectByType<RealityShiftController>(), "RealityShiftController");
        var network = reality.network; var guidance = Need(Object.FindFirstObjectByType<MRGuidancePanel>(), "MRGuidancePanel");
        var origin = Need(reality.origin, "XR Origin");
        var blueShard = Need(reality.shard, "blue shard");
        var blueFlight = blueShard.GetComponent<BlueShardFlightVFX>();
        var authored = Need(Find("LabRoot/Room_Hall/PortalSystem/FirstCycle_Authored"), "FirstCycle_Authored");
        var blueSocket = Need(authored.Find("Socket_Blue"), "Socket_Blue");
        var rightSocket = Need(authored.Find("Socket_Future_Right"), "Socket_Future_Right");
        var cracks = Need(Find("LabRoot/Room_Hall/PortalSystem/PortalCracks"), "PortalCracks");
        var blueCrack = Need(cracks.Cast<Transform>().FirstOrDefault(t => t.name.EndsWith("ack_01_blue")), "blue crack");
        var surface = authored.Find("PortalSurface_Inactive");
        var font = guidance.font;

        // ---------- Materials ----------
        var energy = Mat("M_Purple_Energy", network.energyMaterial, m => { m.SetColor("_BaseColor", new Color(.008f, .004f, .016f)); m.SetColor("_EmissionColor", Purple * .1f); });
        var beamMat = Mat("M_Purple_BeamEnergy", Need(blueFlight ? blueFlight.energyMaterial : null, "ShardFlightEnergy"), m => m.SetFloat("_Intensity", 1.25f));
        var particles = Mat("M_Purple_Particles", network.particleMaterial, m => { var c = new Color(.72f, .42f, 1f, 1f); if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c); if (m.HasProperty("_Color")) m.SetColor("_Color", c); });
        var crystalSource = blueShard.GetComponentsInChildren<MeshRenderer>(true).First(r => r.gameObject.activeSelf).sharedMaterial;
        var crystal = Mat("M_Shard_Crystal_Purple", crystalSource, m =>
        {
            if (m.HasProperty("_ColorTint")) m.SetColor("_ColorTint", new Color(.78f, .32f, 1f, 1f));
            if (m.HasProperty("_ColorTint1")) m.SetColor("_ColorTint1", new Color(.14f, .03f, .26f, 1f));
            if (m.HasProperty("_ColorTint2")) m.SetColor("_ColorTint2", new Color(.66f, .36f, 1f, 1f));
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", new Color(.52f, .16f, 1f, 1f));
        });
        var blueHologram = Need(Find("LabRoot/Room_Tomograph (головоломка1)/Pf_Tomograph/Desk_Lifter/Desk/Slider/RingPuzzleRoot/Shard_Hologram"), "blue hologram");
        var hologramSource = blueHologram.GetComponentsInChildren<MeshRenderer>(true).First().sharedMaterial;
        var hologramMat = Mat("M_Shard_Hologram_Purple", hologramSource, m =>
        {
            if (m.HasProperty("_Hologram_Color")) m.SetColor("_Hologram_Color", new Color(.62f, .26f, 1f, .31f));
            if (m.HasProperty("_Texture_Tint_Color")) m.SetColor("_Texture_Tint_Color", new Color(.45f, .18f, .62f, .3f));
        });
        var blueCrackRenderer = blueCrack.GetComponent<SpriteRenderer>();
        var crackMat = Mat("M_Crack_Purple", blueCrackRenderer.sharedMaterial, m => { m.SetColor("_Color", new Color(.9f, .5f, 1.35f, 1f)); m.SetColor("_EdgeColor", new Color(.8f, .35f, 1f, 1f)); });
        var blueRim = Need(blueSocket.Find("Visuals/EnergyRim"), "blue EnergyRim").GetComponent<MeshRenderer>();
        var socketMat = Mat("M_Socket_Purple", blueRim.sharedMaterial, m => { m.SetColor("_BaseColor", new Color(.012f, .008f, .022f)); m.SetColor("_EmissionColor", new Color(.02f, .01f, .035f)); });
        var metal = blueSocket.Find("Visuals/Collar").GetComponent<MeshRenderer>().sharedMaterial;
        var mirror = LitMat("M_Reflector_Mirror", new Color(.82f, .76f, .95f), .25f, .88f, new Color(.16f, .08f, .28f));
        var dark = LitMat("M_Puzzle2_DarkMetal", new Color(.26f, .26f, .3f), .45f, .5f, Color.black);
        var crackSprite = GreyscaleCrack(blueCrackRenderer.sprite);
        var torus = MeshAsset("P2_Torus", BuildTorus(1f, .12f, 48, 10));
        var torusThin = MeshAsset("P2_TorusThin", BuildTorus(1f, .06f, 48, 8));
        var cone = MeshAsset("P2_ProjectorCone", BuildCone(.04f, .17f, .5f, 32, new Color(.7f, .35f, 1f, .55f)));

        // ---------- Clean previous build (own objects only) ----------
        Remove(labRoom.Find(GeneratorRootName));
        foreach (var go in EditorSceneManager.GetActiveScene().GetRootGameObjects().Where(g => g.name == SystemRootName).ToArray()) Object.DestroyImmediate(go);
        Remove(authored.Find("PurpleFlightRoute"));
        Remove(cracks.Find("Crack_Purple"));
        var seat = rightSocket.Find("Seat"); var vfxAnchor = rightSocket.Find("VFXAnchor");
        Remove(seat.Find("ShardSnapPoint_Right")); Remove(seat.Find("ShardApproachPoint_Right"));
        Remove(vfxAnchor.Find("ImpactBurst")); Remove(vfxAnchor.Find("ImpactRing"));
        foreach (var r in rightSocket.GetComponents<PortalShardReaction>()) Object.DestroyImmediate(r);

        // ---------- System root (outside LabRoot) ----------
        var system = new GameObject(SystemRootName).transform;
        var audio = system.gameObject.AddComponent<PhaseAudio>();
        ConfigureAudio(audio);
        var progress = system.gameObject.AddComponent<GameProgress>();
        Set(progress, "portal", portal);
        var traces = system.gameObject.AddComponent<PhaseTraceNetwork>();
        traces.energyMaterial = energy; traces.particleMaterial = particles; traces.glassMaterial = guidance.glassMaterial; traces.font = font; traces.audioSet = audio; traces.color = Purple;
        var controller = system.gameObject.AddComponent<GeneratorPuzzleController>();
        var notice = system.gameObject.AddComponent<PhaseNoticePresenter>();

        // ---------- Room composition (inside LabRoot) ----------
        var gen = new GameObject(GeneratorRootName).transform; gen.SetParent(labRoom, false); gen.position = Vector3.zero;
        var presentation = gen.gameObject.AddComponent<GeneratorPresentation>(); presentation.color = Purple;
        var core = new List<Renderer>(); var coilR = new List<Renderer>(); var cables = new List<Renderer>(); var coils = new List<Transform>();

        // Generator
        var g = Empty("Generator", gen, G);
        Prim(PrimitiveType.Cylinder, "Floor plate", g, new Vector3(0, .015f, 0), new Vector3(1.5f, .015f, 1.5f), dark);
        cables.Add(Mesh("Floor ring", g, torusThin, new Vector3(0, .035f, 0), Quaternion.identity, Vector3.one * .72f, energy));
        Prim(PrimitiveType.Cylinder, "Base", g, new Vector3(0, .14f, 0), new Vector3(1f, .12f, 1f), metal);
        for (int i = 0; i < 4; i++)
        {
            float a = i * 90f + 45f; var dir = Quaternion.Euler(0, a, 0) * Vector3.forward;
            var strut = Prim(PrimitiveType.Cube, "Strut " + (i + 1), g, dir * .40f + Vector3.up * 1.0f, new Vector3(.055f, 1.55f, .055f), metal);
            strut.transform.localRotation = Quaternion.AngleAxis(-4f, Vector3.Cross(Vector3.up, dir));
        }
        core.Add(Prim(PrimitiveType.Cylinder, "Core column", g, new Vector3(0, .95f, 0), new Vector3(.2f, .62f, .2f), energy).GetComponent<Renderer>());
        core.Add(Prim(PrimitiveType.Sphere, "Core heart", g, new Vector3(0, BeamY, 0), Vector3.one * .3f, energy).GetComponent<Renderer>());
        float[] coilHeights = { .62f, 1.0f, 1.42f };
        for (int i = 0; i < 3; i++)
        {
            var coil = Empty("Coil " + (i + 1), g, new Vector3(0, coilHeights[i], 0)); coil.localPosition = new Vector3(0, coilHeights[i], 0);
            coils.Add(coil);
            coilR.Add(Mesh("Coil ring", coil, torus, Vector3.zero, Quaternion.identity, Vector3.one * (.27f - i * .02f), energy));
            for (int k = 0; k < 3; k++)
            {
                var n = Prim(PrimitiveType.Cube, "Node " + (k + 1), coil, Quaternion.Euler(0, k * 120f + i * 40f, 0) * Vector3.forward * (.27f - i * .02f), new Vector3(.05f, .045f, .05f), metal);
                n.transform.localRotation = Quaternion.Euler(0, k * 120f + i * 40f, 0);
            }
        }
        Prim(PrimitiveType.Cylinder, "Top cap", g, new Vector3(0, 1.80f, 0), new Vector3(.72f, .04f, .72f), metal);
        coilR.Add(Mesh("Top ring", g, torusThin, new Vector3(0, 1.85f, 0), Quaternion.identity, Vector3.one * .3f, energy));
        Prim(PrimitiveType.Cube, "Emitter arm", g, new Vector3(.36f, BeamY, 0), new Vector3(.46f, .1f, .1f), metal);
        Prim(PrimitiveType.Cylinder, "Nozzle", g, new Vector3(.6f, BeamY, 0), new Vector3(.12f, .05f, .12f), dark).transform.localRotation = Quaternion.Euler(0, 0, 90);
        core.Add(Mesh("Nozzle ring", g, torusThin, new Vector3(.655f, BeamY, 0), Quaternion.Euler(0, 0, 90), Vector3.one * .065f, energy));
        var nozzle = Empty("BeamNozzle", g, Vector3.zero); nozzle.localPosition = new Vector3(.66f, BeamY, 0); nozzle.rotation = Quaternion.LookRotation(Vector3.right);
        var center = Empty("GeneratorCenter", g, Vector3.zero); center.localPosition = new Vector3(0, BeamY, 0);
        var lightGO = new GameObject("Accent light"); lightGO.transform.SetParent(g, false); lightGO.transform.localPosition = new Vector3(0, 1.65f, 0);
        var accent = lightGO.AddComponent<Light>(); accent.type = LightType.Point; accent.color = Purple; accent.range = 4.5f; accent.intensity = 0; accent.shadows = LightShadows.None; accent.enabled = false;
        var gc = g.gameObject.AddComponent<CapsuleCollider>(); gc.radius = .55f; gc.height = 1.9f; gc.center = new Vector3(0, .95f, 0);

        // Reflectors (beam order) and their symbols: R1 ◇, R2 ϟ, R3 △
        var reflectors = new[]
        {
            Reflector("Reflector_1_Romb", gen, R1, 1, 5, 1, metal, dark, mirror, energy, cables),
            Reflector("Reflector_2_Razryad", gen, R2, 3, 7, 2, metal, dark, mirror, energy, cables),
            Reflector("Reflector_3_Treugolnik", gen, R3, 7, 3, 0, metal, dark, mirror, energy, cables)
        };
        foreach (var r in reflectors) { r.audioSet = audio; r.color = Purple; }

        // Receiver + projector + hologram + physical shard
        var rx = Empty("Receiver", gen, Rx);
        Prim(PrimitiveType.Cylinder, "Base plate", rx, new Vector3(0, .02f, 0), new Vector3(.44f, .02f, .44f), dark);
        Prim(PrimitiveType.Cylinder, "Column", rx, new Vector3(0, .62f, 0), new Vector3(.14f, .6f, .14f), metal);
        var aperture = Empty("Aperture", rx, Vector3.zero); aperture.localPosition = new Vector3(0, BeamY, 0);
        var recvEnergy = new List<Renderer>();
        Prim(PrimitiveType.Cube, "Housing", aperture, new Vector3(0, 0, -.05f), new Vector3(.34f, .34f, .1f), metal);
        recvEnergy.Add(Mesh("Aperture ring", aperture, torus, new Vector3(0, 0, .005f), Quaternion.Euler(90, 0, 0), Vector3.one * .13f, energy));
        recvEnergy.Add(Prim(PrimitiveType.Cylinder, "Energy disc", aperture, new Vector3(0, 0, .002f), new Vector3(.2f, .005f, .2f), energy).GetComponent<Renderer>());
        recvEnergy[1].transform.localRotation = Quaternion.Euler(90, 0, 0);
        var fill = PhaseVisuals.Line("Fill arc", aperture, energy, .012f); fill.transform.localPosition = new Vector3(0, 0, .03f); fill.transform.localRotation = Quaternion.Euler(0, 180, 0); PhaseVisuals.Arc(fill, .13f, 0);
        Prim(PrimitiveType.Cylinder, "Projector platform", rx, new Vector3(0, 1.47f, 0), new Vector3(.3f, .025f, .3f), metal);
        var projector = Empty("Projector", rx, Vector3.zero); projector.localPosition = new Vector3(0, 1.5f, 0);
        var projectorRings = new List<Transform>();
        for (int i = 0; i < 2; i++)
        {
            var pring = Empty("Projector ring " + (i + 1), projector, Vector3.zero); pring.localPosition = new Vector3(0, .01f + i * .02f, 0);
            Mesh("Ring", pring, torusThin, Vector3.zero, Quaternion.identity, Vector3.one * (.12f - i * .03f), energy);
            Prim(PrimitiveType.Cube, "Emitter tab", pring, new Vector3(.12f - i * .03f, 0, 0), Vector3.one * .02f, metal);
            projectorRings.Add(pring);
        }
        var coneR = Mesh("Projection cone", projector, cone, new Vector3(0, .02f, 0), Quaternion.identity, Vector3.one, beamMat);
        projector.gameObject.SetActive(false);
        var rc = rx.gameObject.AddComponent<CapsuleCollider>(); rc.radius = .2f; rc.height = 1.5f; rc.center = new Vector3(0, .75f, 0);
        var receiverCenter = Empty("ReceiverCenter", rx, Vector3.zero); receiverCenter.localPosition = new Vector3(0, BeamY, 0);

        var shardTarget = new Vector3(Rx.x, 1.80f, Rx.z);
        var physical = PurpleShard(blueShard.gameObject, rx, shardTarget, crystal);
        var hologram = HologramFrom(physical, rx, hologramMat);

        // Terminal
        var term = Empty("Terminal", gen, Term);
        var toViewer = RoomFocus - term.position; toViewer.y = 0; term.rotation = Quaternion.LookRotation(toViewer.normalized);
        Prim(PrimitiveType.Cube, "Foot", term, new Vector3(0, .015f, 0), new Vector3(.34f, .03f, .28f), dark);
        Prim(PrimitiveType.Cube, "Stand", term, new Vector3(0, .58f, -.04f), new Vector3(.07f, 1.1f, .07f), metal);
        var screen = Empty("Screen", term, Vector3.zero); screen.localPosition = new Vector3(0, 1.22f, 0);
        screen.localRotation = Quaternion.Euler(0, 180, 0) * Quaternion.Euler(18, 0, 0);
        Prim(PrimitiveType.Cube, "Housing", screen, new Vector3(0, 0, .022f), new Vector3(.54f, .36f, .035f), metal);
        var glass = PhaseVisuals.Plate("Glass", screen, guidance.glassMaterial, .5f, .32f, .014f); glass.transform.localPosition = new Vector3(0, 0, -.001f);
        var frameLine = PhaseVisuals.Line("Frame", screen, energy, .0018f, new Vector3(-.236f, .16f, -.003f), new Vector3(.236f, .16f, -.003f), new Vector3(.25f, .146f, -.003f), new Vector3(.25f, -.146f, -.003f), new Vector3(.236f, -.16f, -.003f), new Vector3(-.236f, -.16f, -.003f), new Vector3(-.25f, -.146f, -.003f), new Vector3(-.25f, .146f, -.003f), new Vector3(-.236f, .16f, -.003f));
        var terminal = term.gameObject.AddComponent<GeneratorTerminal>();
        terminal.title = PhaseVisuals.Text("Title", screen, font, "ФАЗОВЫЙ ГЕНЕРАТОР · СЕКТОР 2", .2f, new Vector2(.46f, .04f)); terminal.title.transform.localPosition = new Vector3(0, .125f, -.005f); terminal.title.color = new Color(.85f, .72f, 1f);
        terminal.body = PhaseVisuals.Text("Body", screen, font, "", .17f, new Vector2(.45f, .15f)); terminal.body.transform.localPosition = new Vector3(0, .025f, -.005f);
        terminal.status = PhaseVisuals.Text("Status", screen, font, "", .14f, new Vector2(.45f, .035f)); terminal.status.transform.localPosition = new Vector3(0, -.132f, -.005f); terminal.status.color = new Color(.7f, .6f, .9f);
        var glyphRow = Empty("Sequence", screen, Vector3.zero); glyphRow.localPosition = new Vector3(0, -.083f, -.005f); glyphRow.localRotation = Quaternion.identity;
        terminal.glyphRow = glyphRow; terminal.screenFrame = frameLine; terminal.energyMaterial = energy; terminal.color = Purple;
        var tc = term.gameObject.AddComponent<BoxCollider>(); tc.center = new Vector3(0, .72f, 0); tc.size = new Vector3(.5f, 1.44f, .38f);
        glyphRow.gameObject.SetActive(false);

        // Floor cables along the route (flat ribbons)
        cables.Add(Cable("Cable G-R1", gen, energy, new Vector3(G.x + .78f, 0, G.z), new Vector3(R1.x - .24f, 0, R1.z)));
        cables.Add(Cable("Cable R1-R2", gen, energy, new Vector3(R1.x, 0, R1.z - .24f), new Vector3(R2.x, 0, R2.z + .24f)));
        cables.Add(Cable("Cable R2-R3", gen, energy, new Vector3(R2.x - .24f, 0, R2.z), new Vector3(R3.x + .24f, 0, R3.z)));
        cables.Add(Cable("Cable R3-Receiver", gen, energy, new Vector3(R3.x, 0, R3.z - .24f), new Vector3(Rx.x, 0, Rx.z + .24f)));
        cables.Add(Cable("Cable G-Terminal", gen, energy, new Vector3(G.x - .2f, 0, G.z - .74f), new Vector3(Term.x + .05f, 0, Term.z + .2f)));

        // Beam renderers + impact sparks
        var beamGO = Empty("Beam", gen, Vector3.zero);
        var beam = beamGO.gameObject.AddComponent<BeamRouter>();
        for (int i = 0; i < BeamRouter.MaxSegments; i++)
        {
            beam.glows[i] = BeamLine("Glow " + (i + 1), beamGO, beamMat, .065f);
            beam.cores[i] = BeamLine("Core " + (i + 1), beamGO, beamMat, .013f);
        }
        beam.impactSparks = PhaseVisuals.Particles(beamGO, particles, 24);
        beam.nozzle = nozzle; beam.route = reflectors; beam.receiver = receiverCenter; beam.receiverAperture = Vector3.forward; beam.receiverRadius = .2f;
        beam.generatorCenter = center; beam.generatorRadius = .62f; beam.ignoreRoot = gen; beam.ignoreRig = origin.transform;
        beam.coreColor = new Color(1f, .88f, 1f); beam.glowColor = Purple;

        presentation.coreRenderers = core.ToArray(); presentation.coils = coils.ToArray(); presentation.coilRenderers = coilR.ToArray();
        presentation.cableRenderers = cables.ToArray(); presentation.receiverEnergy = recvEnergy.ToArray(); presentation.receiverFill = fill;
        presentation.accentLight = accent; presentation.pulseOrigin = center;

        // Materializer
        var materializer = rx.gameObject.AddComponent<ShardMaterializer>();
        materializer.projector = projector.gameObject; materializer.projectorBeams = new Renderer[] { coneR }; materializer.projectorRings = projectorRings.ToArray();
        materializer.hologram = hologram; materializer.physical = physical.gameObject; materializer.audioSet = audio; materializer.color = Purple;

        // ---------- Portal: right socket, flight route, purple crack ----------
        var blueSeat = blueSocket.Find("Seat");
        var snap = MirrorPoint("ShardSnapPoint_Right", blueSeat.Find("ShardSnapPoint_Left"), seat);
        var approach = MirrorPoint("ShardApproachPoint_Right", blueSeat.Find("ShardApproachPoint_Left"), seat);
        var routeRoot = new GameObject("PurpleFlightRoute").transform; routeRoot.SetParent(authored, false);
        var waypoints = new Transform[Route.Length];
        for (int i = 0; i < Route.Length; i++) { waypoints[i] = new GameObject("Waypoint_" + i).transform; waypoints[i].SetParent(routeRoot, false); waypoints[i].position = Route[i]; }
        var doors = Object.FindObjectsByType<ARAutoDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(d => Route.Any(p => Flat(d.transform.position - p) < 1.3f)).OrderBy(d => d.name).ToArray();
        log.AppendLine("Transit doors: " + string.Join(", ", doors.Select(d => PathOf(d.transform))));

        var rightRim = rightSocket.Find("Visuals/EnergyRim").GetComponent<MeshRenderer>();
        log.AppendLine("Right EnergyRim material before: " + (rightRim.sharedMaterial ? AssetDatabase.GetAssetPath(rightRim.sharedMaterial) : "none"));
        rightRim.sharedMaterial = socketMat;
        var burst = ImpactBurst(vfxAnchor, particles);
        var ring = PhaseVisuals.Line("ImpactRing", vfxAnchor, beamMat, .009f); ring.enabled = false;
        ring.transform.localRotation = Quaternion.identity;

        var crackGO = Object.Instantiate(blueCrack.gameObject, cracks); crackGO.name = "Crack_Purple";
        var crackR = crackGO.GetComponent<SpriteRenderer>();
        crackR.sprite = crackSprite; crackR.sharedMaterial = crackMat; crackR.flipX = !blueCrackRenderer.flipX; crackR.sortingOrder = blueCrackRenderer.sortingOrder + 1;
        float cx = surface ? surface.position.x : authored.position.x;
        var p0 = blueCrack.position; crackGO.transform.position = new Vector3(2 * cx - p0.x, p0.y, p0.z - .001f);
        crackGO.SetActive(false);

        var reaction = rightSocket.gameObject.AddComponent<PortalShardReaction>();
        Set(reaction, "crackObject", crackGO); Set(reaction, "crackRenderer", crackR); Set(reaction, "socketRenderer", rightRim);
        Set(reaction, "vfxAnchor", vfxAnchor); Set(reaction, "impactBurst", burst); Set(reaction, "impactRing", ring); Set(reaction, "audioSet", audio);
        SetColor(reaction, "socketColor", Purple);
        var so = new SerializedObject(portal);
        so.FindProperty("supportedShardMask").intValue = 3;
        so.FindProperty("purpleReaction").objectReferenceValue = reaction;
        so.ApplyModifiedPropertiesWithoutUndo();

        // ---------- Shard sequence wiring ----------
        var seq = physical.gameObject.AddComponent<PhaseShardSequence>();
        var vfx = physical.gameObject.AddComponent<PhaseShardFlightVFX>(); vfx.energyMaterial = beamMat; vfx.effectsParent = system; vfx.color = Purple;
        var crystalRenderer = physical.GetComponentInChildren<MeshRenderer>(true);
        var crystalCollider = physical.GetComponentInChildren<MeshCollider>(true);
        Set(seq, "approachPoint", approach); Set(seq, "snapPoint", snap); Set(seq, "portal", portal); Set(seq, "flightVFX", vfx); Set(seq, "audioSet", audio);
        SetArray(seq, "shardRenderers", new Object[] { crystalRenderer }); SetArray(seq, "shardColliders", new Object[] { crystalCollider });
        SetArray(seq, "flightWaypoints", waypoints); SetArray(seq, "transitDoors", doors);
        SetColor(seq, "color", Purple);
        materializer.sequence = seq;

        // ---------- Controller wiring ----------
        controller.progress = progress; controller.portal = portal; controller.reality = reality; controller.origin = origin; controller.audioSet = audio;
        controller.reflectors = reflectors; controller.beam = beam; controller.presentation = presentation; controller.terminal = terminal;
        controller.traces = traces; controller.materializer = materializer; controller.shard = seq; controller.generatorCenter = center;
        controller.phaseColor = Purple; controller.phaseParticleMaterial = particles;
        traces.sequence = reflectors.Select(r => r.glyph).ToArray();

        var left = Object.FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(n => PathOf(n.transform).Contains("Left Controller"));
        notice.reality = reality; notice.origin = origin; notice.font = font; notice.glassMaterial = guidance.glassMaterial; notice.energyMaterial = energy; notice.audioSet = audio; notice.color = Purple;
        notice.leftInteractor = left; notice.leftController = left ? left.transform : null;

        foreach (var c in new Component[] { controller, traces, notice, audio, progress, presentation, terminal, beam, materializer, seq, vfx, reaction, portal }) EditorUtility.SetDirty(c);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        log.AppendLine("Built " + GeneratorRootName + " under " + Lab2 + "; " + SystemRootName + " at scene root.");
        log.AppendLine("Shard visual centre " + V(ShardVisualGeometry.VisibleBounds(physical.gameObject).center) + " target " + V(shardTarget));
        log.AppendLine("Right snap " + V(snap.position) + " approach " + V(approach.position));
        log.AppendLine("Crack_Purple " + V(crackGO.transform.position) + " (blue " + V(p0) + ")");
        return log.ToString();
    }

    // ---------- Pieces ----------
    static ReflectorUnit Reflector(string name, Transform parent, Vector3 at, int initial, int correct, int glyph, Material metal, Material dark, Material mirror, Material energy, List<Renderer> cables)
    {
        var root = Empty(name, parent, at); root.rotation = Quaternion.identity;
        Prim(PrimitiveType.Cylinder, "Base plate", root, new Vector3(0, .02f, 0), new Vector3(.44f, .02f, .44f), dark);
        Prim(PrimitiveType.Cylinder, "Column", root, new Vector3(0, .58f, 0), new Vector3(.11f, .56f, .11f), metal);
        var trims = new List<Renderer>();
        trims.Add(Mesh("Collar trim", root, AssetDatabase.LoadAssetAtPath<Mesh>(Root + "/Meshes/P2_TorusThin.asset"), new Vector3(0, 1.1f, 0), Quaternion.identity, Vector3.one * .085f, energy));
        Prim(PrimitiveType.Cube, "Fork", root, new Vector3(0, 1.14f, 0), new Vector3(.16f, .05f, .07f), metal);
        var head = Empty("Head", root, Vector3.zero); head.localPosition = new Vector3(0, BeamY, 0);
        Prim(PrimitiveType.Cube, "Back frame", head, new Vector3(0, 0, -.028f), new Vector3(.40f, .32f, .04f), dark);
        var m = Prim(PrimitiveType.Cube, "Mirror", head, new Vector3(0, 0, .002f), new Vector3(.36f, .28f, .012f), mirror).GetComponent<Renderer>();
        var edge = PhaseVisuals.Line("Edge trim", head, energy, .007f, new Vector3(-.19f, .15f, .01f), new Vector3(.19f, .15f, .01f), new Vector3(.19f, -.15f, .01f), new Vector3(-.19f, -.15f, .01f), new Vector3(-.19f, .15f, .01f));
        trims.Add(edge);
        var hit = head.gameObject.AddComponent<BoxCollider>(); hit.size = new Vector3(.44f, .36f, .12f); hit.center = new Vector3(0, 0, -.01f);
        // Static symbol plaque above the head, readable from the room centre.
        var plaque = Empty("Symbol plaque", root, Vector3.zero); plaque.localPosition = new Vector3(0, 1.66f, 0);
        var away = plaque.position - RoomFocus; away.y = 0; plaque.rotation = Quaternion.LookRotation(away.normalized);
        var disc = PhaseVisuals.Line("Plaque ring", plaque, energy, .004f); PhaseVisuals.Arc(disc, .075f, 1, 40);
        var glyphLines = PhaseGlyphs.Build(glyph, plaque, energy, .045f, .005f);
        Prim(PrimitiveType.Cube, "Plaque stem", root, new Vector3(0, 1.53f, 0), new Vector3(.02f, .12f, .02f), metal);
        var cap = root.gameObject.AddComponent<CapsuleCollider>(); cap.radius = .2f; cap.height = 1.2f; cap.center = new Vector3(0, .6f, 0);
        root.gameObject.AddComponent<XRSimpleInteractable>();
        var unit = root.gameObject.AddComponent<ReflectorUnit>();
        unit.head = head; unit.initialStep = initial; unit.correctStep = correct; unit.glyph = glyph;
        unit.highlightRenderers = trims.ToArray(); unit.mirrorRenderer = m; unit.glyphLines = glyphLines; unit.glyphFrame = disc;
        head.localRotation = Quaternion.Euler(0, initial * 45f, 0);
        return unit;
    }

    static Transform PurpleShard(GameObject blue, Transform parent, Vector3 target, Material crystal)
    {
        var go = Object.Instantiate(blue); go.name = "Shard_Purple_Physical"; go.SetActive(true);
        go.transform.SetParent(parent, true);
        foreach (var c in go.GetComponents<BlueShardGrabSequence>()) Object.DestroyImmediate(c);
        foreach (var c in go.GetComponents<BlueShardFlightVFX>()) Object.DestroyImmediate(c);
        foreach (var c in go.GetComponents<BlueShardIdleEffect>()) Object.DestroyImmediate(c);
        foreach (var c in go.GetComponents<BoxCollider>()) Object.DestroyImmediate(c);
        // Only the clean central crystal: remove inactive debris, the blue spawn burst and light.
        foreach (Transform child in go.transform.Cast<Transform>().ToArray())
        {
            bool keep = child.name == "ShardHandAttach" || (child.name == "BetterCrystal01" && child.GetComponent<MeshFilter>());
            if (!keep) Object.DestroyImmediate(child.gameObject);
        }
        var mesh = go.transform.Find("BetterCrystal01");
        mesh.GetComponent<MeshRenderer>().sharedMaterial = crystal;
        var mc = mesh.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mesh.GetComponent<MeshFilter>().sharedMesh; mc.convex = true;
        // Same world scale/orientation as blue; centre the crystal above the receiver.
        go.transform.rotation = blue.transform.rotation;
        var parentScale = parent.lossyScale.x; go.transform.localScale = Vector3.one * (blue.transform.lossyScale.x / parentScale);
        go.transform.position = target;
        var b = ShardVisualGeometry.VisibleBounds(go);
        go.transform.position += target - b.center;
        var body = go.GetComponent<Rigidbody>(); body.isKinematic = true; body.useGravity = false;
        go.SetActive(false);
        return go.transform;
    }

    static GameObject HologramFrom(Transform physical, Transform parent, Material hologram)
    {
        var root = new GameObject("Shard_Purple_Hologram"); root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(physical.position, physical.rotation); root.transform.localScale = physical.localScale;
        var src = physical.Find("BetterCrystal01");
        var child = new GameObject("BetterCrystal01"); child.transform.SetParent(root.transform, false);
        child.transform.localPosition = src.localPosition; child.transform.localRotation = src.localRotation; child.transform.localScale = src.localScale;
        child.AddComponent<MeshFilter>().sharedMesh = src.GetComponent<MeshFilter>().sharedMesh;
        var r = child.AddComponent<MeshRenderer>(); r.sharedMaterial = hologram; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        root.SetActive(false);
        return root;
    }

    static Transform MirrorPoint(string name, Transform blue, Transform seat)
    {
        var t = new GameObject(name).transform; t.SetParent(seat, false);
        var p = blue.localPosition; var q = blue.localRotation;
        t.localPosition = new Vector3(-p.x, p.y, p.z);
        t.localRotation = new Quaternion(q.x, -q.y, -q.z, q.w);
        t.localScale = blue.localScale;
        return t;
    }

    static ParticleSystem ImpactBurst(Transform parent, Material material)
    {
        var go = new GameObject("ImpactBurst"); go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main; main.loop = false; main.playOnAwake = false; main.duration = .5f; main.startLifetime = .55f; main.startSpeed = .55f;
        main.startSize = .018f; main.maxParticles = 30; main.simulationSpace = ParticleSystemSimulationSpace.World; main.startColor = new Color(.8f, .5f, 1f, .9f);
        var em = ps.emission; em.rateOverTime = 0; em.SetBursts(new[] { new ParticleSystem.Burst(0, 24) });
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = .05f;
        var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, 0));
        var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = material; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        return ps;
    }

    static LineRenderer BeamLine(string name, Transform parent, Material m, float width)
    {
        var l = PhaseVisuals.Line(name, parent, m, width, Vector3.zero, Vector3.forward);
        l.useWorldSpace = true; l.numCapVertices = 2; l.enabled = false; return l;
    }

    static Renderer Cable(string name, Transform parent, Material m, Vector3 a, Vector3 b)
    {
        a.y = b.y = .018f;
        var l = PhaseVisuals.Line(name, parent, m, .035f, a, b);
        l.useWorldSpace = true; l.alignment = LineAlignment.TransformZ; l.transform.rotation = Quaternion.Euler(90, 0, 0); l.numCapVertices = 1;
        return l;
    }

    static Transform Empty(string name, Transform parent, Vector3 world)
    {
        var t = new GameObject(name).transform; t.SetParent(parent, false); t.position = world; return t;
    }

    static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 local, Vector3 scale, Material m)
    {
        var go = GameObject.CreatePrimitive(type); go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false); go.transform.localPosition = local; go.transform.localScale = scale;
        var r = go.GetComponent<Renderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off;
        return go;
    }

    static Renderer Mesh(string name, Transform parent, Mesh mesh, Vector3 local, Quaternion rotation, Vector3 scale, Material m)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        go.transform.localPosition = local; go.transform.localRotation = rotation; go.transform.localScale = scale;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        return r;
    }

    static string PathOf(Transform t) => t.parent ? PathOf(t.parent) + "/" + t.name : t.name;
    static void Remove(Transform t) { if (t) Object.DestroyImmediate(t.gameObject); }
    static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }
    static string V(Vector3 v) => v.ToString("F3");

    static void Set(Object target, string field, Object value)
    {
        var so = new SerializedObject(target); var p = so.FindProperty(field);
        if (p == null) throw new System.Exception("No field " + field + " on " + target.GetType().Name);
        p.objectReferenceValue = value; so.ApplyModifiedPropertiesWithoutUndo();
    }
    static void SetColor(Object target, string field, Color value)
    {
        var so = new SerializedObject(target); var p = so.FindProperty(field);
        if (p == null) throw new System.Exception("No field " + field); p.colorValue = value; so.ApplyModifiedPropertiesWithoutUndo();
    }
    static void SetArray(Object target, string field, Object[] values)
    {
        var so = new SerializedObject(target); var p = so.FindProperty(field);
        if (p == null) throw new System.Exception("No field " + field);
        p.arraySize = values.Length; for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void ConfigureAudio(PhaseAudio audio)
    {
        var cues = (PhaseAudio.Cue[])System.Enum.GetValues(typeof(PhaseAudio.Cue));
        var so = new SerializedObject(audio); var p = so.FindProperty("cues"); p.arraySize = cues.Length;
        for (int i = 0; i < cues.Length; i++)
        {
            var e = p.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("cue").enumValueIndex = i;
            e.FindPropertyRelative("clip").objectReferenceValue = null;
            float vol = .35f, dist = 8f;
            switch (cues[i])
            {
                case PhaseAudio.Cue.GeneratorHum: vol = .22f; dist = 7f; break;
                case PhaseAudio.Cue.Flyby: vol = .3f; dist = 14f; break;
                case PhaseAudio.Cue.SocketResonance: case PhaseAudio.Cue.LandingImpact: case PhaseAudio.Cue.PortalApproach: vol = .4f; dist = 14f; break;
                case PhaseAudio.Cue.Denied: case PhaseAudio.Cue.Locked: vol = .25f; dist = 4f; break;
                case PhaseAudio.Cue.TraceScan: case PhaseAudio.Cue.ScanComplete: case PhaseAudio.Cue.TraceLine: vol = .32f; dist = 6f; break;
            }
            e.FindPropertyRelative("volume").floatValue = vol; e.FindPropertyRelative("pitch").floatValue = 1f; e.FindPropertyRelative("maxDistance").floatValue = dist;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // ---------- Assets ----------
    static void EnsureFolders()
    {
        if (!AssetDatabase.IsValidFolder(Root)) AssetDatabase.CreateFolder("Assets/_Project", "Puzzle2");
        foreach (var f in new[] { "Materials", "Meshes", "Textures" }) if (!AssetDatabase.IsValidFolder(Root + "/" + f)) AssetDatabase.CreateFolder(Root, f);
    }

    static Material Mat(string name, Material source, System.Action<Material> configure)
    {
        if (!source) throw new System.Exception("Missing source material for " + name);
        var path = Root + "/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(source) { name = name }; AssetDatabase.CreateAsset(m, path); }
        else { m.shader = source.shader; m.CopyPropertiesFromMaterial(source); }
        configure(m); EditorUtility.SetDirty(m); log?.AppendLine("Material " + path + " ← " + AssetDatabase.GetAssetPath(source));
        return m;
    }

    static Material LitMat(string name, Color baseColor, float metallic, float smoothness, Color emission)
    {
        var path = Root + "/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (!m) { m = new Material(shader) { name = name }; AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", baseColor); m.SetFloat("_Metallic", metallic); m.SetFloat("_Smoothness", smoothness);
        m.SetColor("_EmissionColor", emission); m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(m); return m;
    }

    static Mesh MeshAsset(string name, Mesh built)
    {
        var path = Root + "/Meshes/" + name + ".asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (!existing) { built.name = name; AssetDatabase.CreateAsset(built, path); return built; }
        existing.Clear(); existing.vertices = built.vertices; existing.normals = built.normals; existing.uv = built.uv; existing.colors = built.colors;
        existing.triangles = built.triangles; existing.RecalculateBounds(); EditorUtility.SetDirty(existing); Object.DestroyImmediate(built);
        return existing;
    }

    static Mesh BuildTorus(float major, float minor, int segU, int segV)
    {
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
        for (int i = 0; i <= segU; i++)
        {
            float a = i / (float)segU * Mathf.PI * 2; var c = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            for (int j = 0; j <= segV; j++)
            {
                float b = j / (float)segV * Mathf.PI * 2; var dir = c * Mathf.Cos(b) + Vector3.up * Mathf.Sin(b);
                v.Add(c * major + dir * minor); n.Add(dir); uv.Add(new Vector2(i / (float)segU, j / (float)segV));
            }
        }
        for (int i = 0; i < segU; i++) for (int j = 0; j < segV; j++)
            {
                int a = i * (segV + 1) + j, b = a + segV + 1;
                t.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
            }
        var m = new Mesh(); m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateBounds(); return m;
    }

    static Mesh BuildCone(float r0, float r1, float h, int seg, Color color)
    {
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color>(); var t = new List<int>();
        for (int i = 0; i <= seg; i++)
        {
            float a = i / (float)seg * Mathf.PI * 2; var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            v.Add(d * r0); uv.Add(new Vector2(i / (float)seg, .02f)); col.Add(color);
            v.Add(d * r1 + Vector3.up * h); uv.Add(new Vector2(i / (float)seg, .98f)); var top = color; top.a *= .25f; col.Add(top);
        }
        for (int i = 0; i < seg; i++) { int a = i * 2; t.AddRange(new[] { a, a + 1, a + 2, a + 2, a + 1, a + 3 }); }
        // uv.y across the height: the additive flight shader is softest at both ends.
        for (int i = 0; i < uv.Count; i++) uv[i] = new Vector2(uv[i].x, (i % 2 == 0) ? .25f : .75f);
        var m = new Mesh(); m.SetVertices(v); m.SetUVs(0, uv); m.SetColors(col); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds(); return m;
    }

    static Sprite GreyscaleCrack(Sprite blue)
    {
        var srcPath = AssetDatabase.GetAssetPath(blue.texture);
        var dstPath = Root + "/Textures/Portal_Crack_Greyscale.png";
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.LoadImage(File.ReadAllBytes(srcPath));
        var px = tex.GetPixels32();
        for (int i = 0; i < px.Length; i++)
        {
            byte l = (byte)Mathf.Max(px[i].r, Mathf.Max(px[i].g, px[i].b)); // the CrackReveal shader uses max(rgb) as brightness
            px[i] = new Color32(l, l, l, px[i].a);
        }
        tex.SetPixels32(px); tex.Apply();
        File.WriteAllBytes(Path.GetFullPath(dstPath), tex.EncodeToPNG()); Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(dstPath, ImportAssetOptions.ForceUpdate);
        var src = (TextureImporter)AssetImporter.GetAtPath(srcPath); var dst = (TextureImporter)AssetImporter.GetAtPath(dstPath);
        var settings = new TextureImporterSettings(); src.ReadTextureSettings(settings); dst.SetTextureSettings(settings);
        dst.textureType = src.textureType; dst.spriteImportMode = src.spriteImportMode; dst.spritePixelsPerUnit = src.spritePixelsPerUnit; dst.spritePivot = src.spritePivot;
        dst.maxTextureSize = src.maxTextureSize; dst.textureCompression = src.textureCompression; dst.mipmapEnabled = src.mipmapEnabled;
        var android = src.GetPlatformTextureSettings("Android"); android.name = "Android"; dst.SetPlatformTextureSettings(android);
        dst.SaveAndReimport();
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(dstPath);
        log?.AppendLine("Greyscale crack sprite " + dstPath + " from " + srcPath);
        return Need(sprite, "greyscale sprite");
    }
}
#endif
