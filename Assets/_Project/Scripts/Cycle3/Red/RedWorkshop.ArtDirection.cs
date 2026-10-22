using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Workshop presentation pass: a grounded, serviceable instrument bench. All added geometry is decorative;
/// the original puzzle pivots, colliders, sockets, item homes and measured-room placement remain authoritative.
/// Materials are owned runtime copies and never recolour the laboratory's shared RedKit assets.
/// </summary>
public sealed partial class RedWorkshop
{
    readonly List<Material> artMaterials = new List<Material>();
    Material artGraphite, artAlloy, artEdge, artRubber, artCrimson, artCeramic, artLamp, artDarkAlloy;
    Cubemap artReflectionCube;
    ReflectionProbe artReflectionProbe;
    bool artDirectionBuilt;

    void BuildArtDirection()
    {
        if (artDirectionBuilt || !root || !station || !kit) return;
        artDirectionBuilt = true;
        artGraphite = ArtMaterial("Graphite powder coat", kit.darkMetal, new Color(.027f, .036f, .043f), .13f, .25f);
        artAlloy = ArtMaterial("Satin machined alloy", kit.metal, new Color(.49f, .54f, .57f), .68f, .54f);
        artEdge = ArtMaterial("Machined edge", kit.metal, new Color(.70f, .74f, .76f), .86f, .71f);
        artDarkAlloy = ArtMaterial("Hard anodised alloy", kit.metal, new Color(.145f, .19f, .215f), .76f, .58f);
        artRubber = ArtMaterial("Moulded isolation rubber", kit.rubber, new Color(.008f, .012f, .015f), 0f, .11f);
        artCrimson = ArtMaterial("Crimson enamel", kit.redPaint, new Color(.43f, .008f, .026f), .16f, .40f);
        artCeramic = ArtMaterial("Instrument ceramic", kit.metal, new Color(.63f, .65f, .63f), .04f, .31f);
        artLamp = ArtMaterial("Task diffuser", kit.metal, new Color(.72f, .86f, .91f), 0, .38f);
        artLamp.EnableKeyword("_EMISSION");
        artLamp.SetColor("_EmissionColor", new Color(.85f, 1.00f, 1.08f));

        // Remap existing opaque manufacture only. Crystal, glass, active indicators, glyphs and TMP materials
        // retain their own shaders, state-driven property blocks and colours.
        var palette = new Dictionary<Material, Material>();
        AddArtMapping(palette, kit.metal, artAlloy);
        AddArtMapping(palette, kit.darkMetal, artGraphite);
        AddArtMapping(palette, kit.redPaint, artCrimson);
        AddArtMapping(palette, kit.rubber, artRubber);
        if (kit.charred)
            AddArtMapping(palette, kit.charred, ArtMaterial("Heat-damaged ceramic", kit.charred, new Color(.047f, .037f, .031f), .03f, .10f));
        foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            var materials = renderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] && palette.TryGetValue(materials[i], out var replacement))
                { materials[i] = replacement; changed = true; }
            }
            if (changed) renderer.sharedMaterials = materials;
        }

        // The parts rack occupies the rear work area below the display. Keep a clear vertical gap above
        // its upper tier instead of letting the panel hide the available components.
        statusPanel.localPosition = new Vector3(0, 1.97f, .54f);
        BuildArtBench();
        BuildArtTaskLight();
        BuildArtDiagnosticDevice();
        FinishArtParts();
        TuneArtLights();
        BuildArtEnvironment();
    }

    Material ArtMaterial(string title, Material source, Color color, float metallic, float smoothness)
    {
        var material = source ? new Material(source) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.name = "C3 workshop / " + title;
        material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        if (material.HasProperty("_EmissionColor")) material.SetColor("_EmissionColor", Color.black);
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        artMaterials.Add(material);
        return material;
    }

    static void AddArtMapping(Dictionary<Material, Material> palette, Material source, Material replacement)
    { if (source) palette[source] = replacement; }

    Transform ArtGroup(string title, Transform parent) => RedShapes.Node("Workshop finish / " + title, parent, Vector3.zero);

    void BuildArtBench()
    {
        var body = ArtGroup("Load-bearing chassis", station);
        // Four substantial corner extrusions stay inside the existing 1.12 x .56 m table footprint.
        foreach (float x in new[] { -.514f, .514f })
        {
            foreach (float z in new[] { -.223f, .223f })
            {
                Skin(body, "Corner extrusion", artGraphite, new Vector3(x, .446f, z), new Vector3(.084f, .718f, .074f), .011f);
                Skin(body, "Upper socket casting", artAlloy, new Vector3(x, .759f, z), new Vector3(.091f, .094f, .08f), .009f);
                Skin(body, "Foot isolator", artRubber, new Vector3(x, .027f, z), new Vector3(.090f, .046f, .084f), .006f);
                Skin(body, "Telescoping foot", artAlloy, new Vector3(x, .072f, z), new Vector3(.064f, .075f, .056f), .006f);
                // A single recessed longitudinal channel reads at normal eye distance without surface noise.
                Skin(body, "Extrusion channel", artRubber, new Vector3(x, .45f, z - .038f), new Vector3(.024f, .50f, .003f), .001f);
                Skin(body, "Adjustment collar", artGraphite, new Vector3(x, .146f, z), new Vector3(.088f, .025f, .078f), .004f);
            }
            Skin(body, "Side structural rail", artGraphite, new Vector3(x, .710f, 0), new Vector3(.07f, .10f, .49f), .008f);
            Skin(body, "Lower side stretcher", artAlloy, new Vector3(x, .204f, 0), new Vector3(.054f, .05f, .49f), .005f);
        }
        Skin(body, "Chassis front cross rail", artGraphite, new Vector3(0, .724f, -.226f), new Vector3(1.02f, .084f, .054f), .009f);
        Skin(body, "Chassis rear cross rail", artGraphite, new Vector3(0, .704f, .225f), new Vector3(1.02f, .068f, .054f), .006f);
        Skin(body, "Shelf front structural lip", artAlloy, new Vector3(0, .215f, -.241f), new Vector3(1.04f, .046f, .025f), .005f);
        ArtBrace(body, new Vector3(-.466f, .275f, .225f), new Vector3(.466f, .666f, .225f), .029f);
        ArtBrace(body, new Vector3(.466f, .275f, .225f), new Vector3(-.466f, .666f, .225f), .029f);
        Batch(body);

        var surface = ArtGroup("Working surface", station);
        // Edge layers and clean work zones make the table legible without covering either live socket.
        Skin(surface, "Front rolled edge", artGraphite, new Vector3(0, .831f, -.271f), new Vector3(1.11f, .057f, .018f), .005f);
        Skin(surface, "Front edge machining", artEdge, new Vector3(0, .855f, -.273f), new Vector3(1.06f, .009f, .008f), .002f);
        foreach (float x in new[] { -.542f, .542f })
        {
            Skin(surface, "Side rolled edge", artGraphite, new Vector3(x, .841f, 0), new Vector3(.024f, .038f, .53f), .005f);
            Skin(surface, "Side machining", artEdge, new Vector3(x, .857f, 0), new Vector3(.008f, .008f, .47f), .002f);
        }
        Skin(surface, "Rear edge", artGraphite, new Vector3(0, .84f, .267f), new Vector3(1.08f, .038f, .022f), .004f);
        Skin(surface, "Assembly isolation mat", artRubber, new Vector3(DockX, .866f, WorkZ-.005f), new Vector3(.39f, .007f, .44f), .024f);
        Skin(surface, "Device isolation mat", artRubber, new Vector3(DeviceX, .866f, WorkZ-.005f), new Vector3(.35f, .007f, .40f), .019f);
        // A physical seat remains visible before anything is held; the live socket glow still responds to Grip.
        Ring(surface, "Assembly dock registration rim", artAlloy, new Vector3(DockX, .872f, WorkZ), .173f, .0025f);
        // The perimeter grooves are modelled, so these remain reliable on meshes without UV coordinates.
        foreach (float x in new[] { DockX - .193f, DockX + .193f })
            Skin(surface, "Assembly mat edge", artGraphite, new Vector3(x, .870f, WorkZ-.005f), new Vector3(.003f, .0015f, .39f), .0005f);
        foreach (float z in new[] { WorkZ-.207f, WorkZ+.197f })
            Skin(surface, "Assembly mat seam", artGraphite, new Vector3(DockX, .870f, z), new Vector3(.38f, .0015f, .003f), .0005f);
        // White registration corners signal the assembly bay; red remains reserved for mechanisms and handles.
        foreach (float x in new[] { DockX - .208f, DockX + .208f })
        {
            Skin(surface, "Bay registration stroke", artCeramic, new Vector3(x, .870f, WorkZ-.212f), new Vector3(.005f, .001f, .028f), .0003f);
            Skin(surface, "Bay registration return", artCeramic, new Vector3(x + (x < DockX ? .011f : -.011f), .870f, WorkZ-.225f), new Vector3(.026f, .001f, .003f), .0003f);
        }
        // Two short corner accents replace an undifferentiated luminous strip across the whole desk.
        var originalEdge = station.Find("Front edge glow");
        if (originalEdge) originalEdge.GetComponent<Renderer>().enabled = false;
        foreach (float x in new[] { -.48f, .48f })
            Skin(surface, "Corner enamel inlay", artCrimson, new Vector3(x, .834f, -.282f), new Vector3(.068f, .013f, .003f), .002f);
        Batch(surface);

        var storage = ArtGroup("Lower service cassettes", station);
        BuildArtCassette(storage, -.267f, .29f, "Tool cassette");
        BuildArtCassette(storage, .226f, .36f, "Service cassette");
        Batch(storage);
    }

    void BuildArtCassette(Transform parent, float x, float width, string title)
    {
        const float baseY = .24f, height = .185f, centerZ = .028f, depth = .295f;
        float front = centerZ - depth * .5f;
        Skin(parent, title, artGraphite, new Vector3(x, baseY + height * .5f, centerZ), new Vector3(width, height, depth), .023f);
        Skin(parent, "Cassette lid", artGraphite, new Vector3(x, baseY + height + .009f, centerZ), new Vector3(width + .006f, .027f, depth + .004f), .012f);
        Skin(parent, "Cassette lid seal", artRubber, new Vector3(x, baseY + height - .008f, centerZ), new Vector3(width + .006f, .005f, depth + .004f), .002f);
        foreach (float dx in new[] { -width * .36f, width * .36f })
        {
            Skin(parent, "Cassette protector", artRubber, new Vector3(x + dx, baseY + .096f, front - .002f), new Vector3(.023f, .14f, .009f), .003f);
            Skin(parent, "Service latch", artAlloy, new Vector3(x + dx, baseY + .156f, front - .009f), new Vector3(.028f, .041f, .012f), .004f);
        }
        Skin(parent, "Recessed carrying grip", artRubber, new Vector3(x, baseY + .09f, front - .005f), new Vector3(.098f, .055f, .005f), .007f);
        Skin(parent, "Carrying handle", artAlloy, new Vector3(x, baseY + .086f, front - .015f), new Vector3(.083f, .013f, .011f), .004f);
        foreach (float dx in new[] { -.035f, .035f })
            Skin(parent, "Handle pivot", artAlloy, new Vector3(x + dx, baseY + .103f, front - .012f), new Vector3(.014f, .035f, .012f), .004f);
        Skin(parent, "Service identity strip", artCrimson, new Vector3(x, baseY + .155f, front - .006f), new Vector3(.055f, .008f, .004f), .001f);
    }

    void ArtBrace(Transform parent, Vector3 a, Vector3 b, float width)
    {
        var direction = b - a;
        Skin(parent, "Rear chassis brace", artGraphite, (a + b) * .5f,
            new Vector3(width, direction.magnitude, .024f), .003f, Quaternion.FromToRotation(Vector3.up, direction));
    }

    void BuildArtTaskLight()
    {
        var rack = ArtGroup("Display and task light support", station);
        var oldStand = station.Find("Stand");
        if (oldStand) oldStand.GetComponent<Renderer>().enabled = false;
        foreach (float x in new[] { -.479f, .479f })
        {
            // Rear posts keep the panel and parts visible from the player's oblique approach.
            Skin(rack, "Instrument rack upright", artGraphite, new Vector3(x, 1.54f, .750f), new Vector3(.044f, 1.38f, .043f), .006f);
            Skin(rack, "Upright recess", artRubber, new Vector3(x, 1.15f, .727f), new Vector3(.018f, .45f, .003f), .001f);
            Skin(rack, "Rack mounting shoe", artAlloy, new Vector3(x, .891f, .743f), new Vector3(.073f, .065f, .065f), .006f);
            Skin(rack, "Display rear standoff", artAlloy, new Vector3(x, 1.95f, .646f), new Vector3(.034f, .06f, .210f), .005f);
            Skin(rack, "Task light overhead arm", artGraphite, new Vector3(x, 2.24f, .504f), new Vector3(.044f, .044f, .538f), .006f);
        }
        Skin(rack, "Light bridge", artGraphite, new Vector3(0, 2.24f, .253f), new Vector3(1.055f, .061f, .09f), .014f);
        Skin(rack, "Bridge machined leading edge", artAlloy, new Vector3(0, 2.248f, .207f), new Vector3(.993f, .014f, .004f), .002f);
        Skin(rack, "Diffuser recess", artRubber, new Vector3(0, 2.207f, .241f), new Vector3(.861f, .008f, .056f), .007f);
        Skin(rack, "Diffused worklight", artLamp, new Vector3(0, 2.201f, .23f), new Vector3(.803f, .008f, .032f), .004f);
        foreach (float x in new[] { -.447f, .447f })
            Skin(rack, "Light bridge end cap", artAlloy, new Vector3(x, 2.210f, .247f), new Vector3(.048f, .027f, .060f), .006f);
        Batch(rack);

        // Housing follows the existing world-locked panel and disappears with it after sealing.
        var bezel = ArtGroup("Display bezel", statusPanel);
        foreach (float y in new[] { -.191f, .191f })
            Skin(bezel, "Machined display edge", artAlloy, new Vector3(0, y, -.003f), new Vector3(.89f, .009f, .007f), .002f);
        foreach (float x in new[] { -.45f, .45f })
        {
            Skin(bezel, "Graphite display corner", artGraphite, new Vector3(x, 0, -.001f), new Vector3(.018f, .382f, .012f), .004f);
            foreach (float y in new[] { -.174f, .174f })
                Turned(bezel, "Display captive fastener", artEdge, new Vector3(x, y, -.008f), .009f, .0025f, Quaternion.Euler(90, 0, 0));
        }
        Batch(bezel);
    }

    void BuildArtDiagnosticDevice()
    {
        if (!device) return;
        var casing = ArtGroup("Diagnostic instrument casing", device);
        foreach (float x in new[] { -.139f, .139f })
        {
            Skin(casing, "Reinforced casing corner", artGraphite, new Vector3(x, .070f, -.097f), new Vector3(.036f, .132f, .037f), .007f);
            Skin(casing, "Lid seat rail", artEdge, new Vector3(x, .144f, -.003f), new Vector3(.012f, .007f, .185f), .002f);
        }
        Skin(casing, "Front instrument lip", artGraphite, new Vector3(0, .015f, -.127f), new Vector3(.305f, .026f, .025f), .005f);
        Skin(casing, "Instrument face rim", artEdge, new Vector3(0, .128f, -.122f), new Vector3(.251f, .004f, .004f), .001f);
        Batch(casing);

        var hinge = device.Find("Device lid hinge");
        if (!hinge) return;
        var top = ArtGroup("Hinged diagnostic lid", hinge);
        // All lid details inherit the existing hinge, leaving its handle and full swing unobstructed.
        foreach (float x in new[] { -.129f, .129f })
            Skin(top, "Lid protective spine", artGraphite, new Vector3(x, .019f, -.109f), new Vector3(.018f, .016f, .197f), .004f);
        foreach (float z in new[] { -.209f, -.013f })
            Skin(top, "Lid rolled end", artAlloy, new Vector3(0, .02f, z), new Vector3(.254f, .012f, .011f), .003f);
        // Sparse gasket bands suggest a sealed test instrument while the central inspection window stays clear.
        foreach (float x in new[] { -.096f, .096f })
            Skin(top, "Window gasket band", artRubber, new Vector3(x, .023f, -.11f), new Vector3(.004f, .004f, .134f), .001f);
        Batch(top);
    }

    void FinishArtParts()
    {
        // Finish broad surfaces according to their mechanical role. These are deliberate material breaks,
        // not decoration sprayed uniformly over every object. No indicators or damage renderers are replaced.
        ArtSurface(device.Find("Body"), artGraphite);
        ArtSurface(device.Find("Device lid hinge/Device lid"), artDarkAlloy);
        ArtSurface(device.Find("Crank axle/Crank"), artEdge);

        var frame = Item(RedPart.Frame).transform;
        ArtSurface(frame.Find("Folded body"), artGraphite);
        ArtSurface(frame.Find("Edge"), artDarkAlloy);
        ArtSurface(frame.Find("Handle"), artRubber);
        var frameDetail = ArtGroup("Frame machining", frame);
        foreach (float x in new[] { -.119f, .119f })
            Skin(frameDetail, "Frame machined shoulder", artEdge, new Vector3(x, .0368f, .008f), new Vector3(.007f, .003f, .207f), .0008f);
        Batch(frameDetail);

        // Flat machined faces and narrow bevels catch a coherent highlight; the original circular silhouette,
        // ring knobs, engraved alignment marks and rotating pivots are kept exactly where they were.
        var gyro = Item(RedPart.Gyro).transform;
        ArtSurface(gyro.Find("Base"), artGraphite);
        ArtSurface(gyro.Find("Hub"), artDarkAlloy);
        ArtSurface(gyro.Find("Twist key/Key"), artCrimson);
        for (int i = 0; i < gyroRingVisual.Length; i++)
        {
            float radius = .085f - i * .017f;
            ArtReplaceMesh(gyroRingVisual[i].Find("Torus"), ArtAnnulus(radius - .006f, radius + .006f, .009f, .0014f, 48),
                i == 0 ? artEdge : i == 1 ? artAlloy : artDarkAlloy);
        }

        var power = Item(RedPart.Power).transform;
        ArtSurface(power.Find("Body"), artCrimson);
        ArtSurface(power.Find("Cap"), artCeramic);
        ArtSurface(power.Find("Side lock/Side lock button"), artCrimson);
        var collarEdge = ArtAnnulus(.0369f, .0402f, .0026f, .0005f, 40);
        for (int i = 1; i <= 3; i++)
        {
            var pivot = power.Find("Collar " + i);
            ArtSurface(pivot.Find("Collar"), artGraphite);
            ArtRemapRigidDetails(pivot, artAlloy, artDarkAlloy);
            var collar = ArtGroup("Conductive collar shoulders", pivot);
            foreach (float y in new[] { -.018f, .018f })
                RedShapes.Mesh("Conductive shoulder", collar, collarEdge, artEdge, new Vector3(0, y, 0));
            Batch(collar);
        }

        FinishArtCooling();

        var pressure = Item(RedPart.Pressure).transform;
        ArtSurface(pressure.Find("Body"), artDarkAlloy);
        ArtSurface(pressure.Find("Top plate"), artEdge);
        // The pressure vessel is coated metal; the three actual moving piston caps remain crimson.
        ArtRemapRigidDetails(pressure, artCrimson, artGraphite);
        for (int i = 1; i <= 3; i++)
        {
            ArtSurface(pressure.Find("Piston sleeve " + i + "/Piston/Rod"), artEdge);
            ArtSurface(pressure.Find("Piston sleeve " + i + "/Piston/Cap"), artCrimson);
        }

        // A locking collar should read as a machined compression ring, not a rubber torus. The replacement
        // occupies the same inner/outer radius and height, preserving every pin socket and two-handed grip.
        ArtReplaceMesh(ringSpin.Find("Torus"), ArtAnnulus(.162f, .198f, .036f, .0035f, 64), artDarkAlloy);
        var ringFace = ArtGroup("Compression ring face", ringSpin);
        RedShapes.Mesh("Satin clamping face", ringFace, ArtAnnulus(.170f, .189f, .0017f, .0005f, 64), artAlloy,
            new Vector3(0, .0181f, 0));
        Batch(ringFace);
        ArtRemapRigidDetails(ringSpin, artAlloy, artEdge);

        var lens = Item(RedPart.Lens).transform;
        ArtSurface(lens.Find("Rim"), artDarkAlloy);
        var cassette = Item(RedPart.Cassette).transform;
        ArtSurface(cassette.Find("Cassette"), artGraphite);
        ArtRemapRigidDetails(cassette, artAlloy, artDarkAlloy);
        // The split containment shell receives ceramic armour, graphite seams and red operating handles.
        // Its two original shield meshes and the core's translucent material are unchanged.
        foreach (var half in shellHalves)
        {
            ArtSurface(half.Find("Crystal half"), artCeramic);
            ArtSurface(half.Find("Latch slide/Latch handle"), artCrimson);
        }
        // Keep the actual assembly container consistent with the folded frame once deployed.
        ArtSurface(container.Find("Frame base/Base plate"), artDarkAlloy);
        ArtSurface(lid.Find("Lid plate"), artGraphite);
        ArtSurface(lid.Find("Lid handle"), artCrimson);
    }

    void FinishArtCooling()
    {
        var cooling = Item(RedPart.Cooling).transform;
        // Revision D's seven round wire rings made this part look like a spring. Replace only that rigid
        // decorative group with broad, thin radiator fins. Body remains the same renderer, so cold/frost Tint
        // and its diagnostic feedback continue to work. Valve/pump pivots and colliders are untouched.
        foreach (Transform child in cooling)
            if (child.name == "Revision D / manufactured details")
                foreach (var renderer in child.GetComponentsInChildren<MeshRenderer>(true)) renderer.enabled = false;
        var finGroup = ArtGroup("Machined heat exchanger", cooling);
        Turned(finGroup, "Lower isolation coupling", artGraphite, new Vector3(0, -.078f, 0), .074f, .016f);
        Turned(finGroup, "Valve coupling", artDarkAlloy, new Vector3(0, .077f, 0), .074f, .016f);
        var fin = ArtAnnulus(.0336f, .039f, .0038f, .0007f, 48);
        for (int i = 0; i < 7; i++)
            RedShapes.Mesh("Heat exchanger disc", finGroup, fin, i == 0 || i == 6 ? artEdge : artAlloy,
                new Vector3(0, -.012f + i * .011f, 0));
        Skin(finGroup, "Rear manifold spine", artDarkAlloy, new Vector3(0, 0, .034f), new Vector3(.027f, .129f, .005f), .002f);
        Skin(finGroup, "Insulated pump cylinder", artGraphite, new Vector3(.047f, -.061f, 0), new Vector3(.022f, .036f, .025f), .004f);
        Ring(finGroup, "Coupling seal", artRubber, new Vector3(0, -.067f, 0), .035f, .002f);
        Batch(finGroup);
        ArtSurface(cooling.Find("Valve/Valve pointer"), artCeramic);
        ArtSurface(cooling.Find("Pump/Pump rod"), artEdge);
    }

    static void ArtSurface(Transform target, Material material)
    {
        if (!target) return;
        var renderer = target.GetComponent<MeshRenderer>();
        if (renderer) renderer.sharedMaterial = material;
    }

    static void ArtRemapRigidDetails(Transform parent, Material from, Material to)
    {
        if (!parent) return;
        foreach (Transform child in parent)
        {
            if (child.name != "Revision D / manufactured details") continue;
            foreach (var renderer in child.GetComponentsInChildren<MeshRenderer>(true))
                if (renderer.sharedMaterial == from) renderer.sharedMaterial = to;
        }
    }

    static void ArtReplaceMesh(Transform target, Mesh mesh, Material material)
    {
        if (!target) return;
        var filter = target.GetComponent<MeshFilter>();
        if (filter) filter.sharedMesh = mesh;
        ArtSurface(target, material);
    }

    Mesh ArtAnnulus(float inner, float outer, float height, float bevel, int segments)
    {
        float half = height * .5f;
        float b = Mathf.Min(bevel, Mathf.Min(half * .70f, (outer - inner) * .35f));
        var section = new[]
        {
            new Vector2(outer - b, half), new Vector2(outer, half - b),
            new Vector2(outer, -half + b), new Vector2(outer - b, -half),
            new Vector2(inner + b, -half), new Vector2(inner, -half + b),
            new Vector2(inner, half - b), new Vector2(inner + b, half)
        };
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var indices = new List<int>();
        // Normals are continuous around each circular band, but intentionally break across each machined
        // shoulder. RecalculateNormals on the old triangle soup would create a faceted chrome appearance.
        for (int band = 0; band < section.Length; band++)
        {
            var a = section[band];
            var z = section[(band + 1) % section.Length];
            var delta = z - a;
            var normal = new Vector2(-delta.y, delta.x).normalized;
            int first = vertices.Count;
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments, c = Mathf.Cos(angle), s = Mathf.Sin(angle);
                vertices.Add(new Vector3(a.x * c, a.y, a.x * s));
                vertices.Add(new Vector3(z.x * c, z.y, z.x * s));
                normals.Add(new Vector3(normal.x * c, normal.y, normal.x * s));
                normals.Add(new Vector3(normal.x * c, normal.y, normal.x * s));
                if (i >= segments) continue;
                int n = first + i * 2;
                indices.Add(n); indices.Add(n + 2); indices.Add(n + 3);
                indices.Add(n); indices.Add(n + 3); indices.Add(n + 1);
            }
        }
        var mesh = Own(new Mesh { name = "C3 workshop / smooth machined annulus" });
        mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetTriangles(indices, 0); mesh.RecalculateBounds();
        return mesh;
    }

    void TuneArtLights()
    {
        var key = root.Find("Key light");
        if (key)
        {
            key.localPosition = new Vector3(-.06f, 1.89f, .17f);
            var light = key.GetComponent<Light>();
            if (light) { light.range = 2.7f; light.intensity = 3.0f; light.color = new Color(.93f, .97f, 1f); light.shadows = LightShadows.None; }
        }
        if (wingLight)
        {
            var light = wingLight.GetComponent<Light>();
            if (light) { light.range = 2.8f; light.intensity = 2.1f; light.color = new Color(.89f, .94f, 1f); light.shadows = LightShadows.None; }
        }
    }

    void BuildArtEnvironment()
    {
        // LabPhaseDissolve hides laboratory lights/meshes, not its baked reflection probes. A workshop-owned
        // custom probe keeps those warm laboratory reflections off the MR tools without changing global GI.
        // The texture is authored once in memory; there are no six-camera realtime probe captures.
        const int resolution = 32;
        artReflectionCube = new Cubemap(resolution, TextureFormat.RGBAHalf, true)
        {
            name = "C3 workshop / neutral instrument reflections",
            filterMode = FilterMode.Trilinear,
            wrapMode = TextureWrapMode.Clamp,
            anisoLevel = 0
        };
        for (int mip = 0, size = resolution; size >= 1; mip++, size >>= 1)
        {
            float roughness = mip / 5f;
            for (int face = 0; face < 6; face++)
            {
                var pixels = new Color[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        var direction = ArtCubeDirection((CubemapFace)face,
                            2f * (x + .5f) / size - 1f, 2f * (y + .5f) / size - 1f);
                        pixels[y * size + x] = mip == 0 ? ArtEnvironment(direction) : ArtPrefilterEnvironment(direction, roughness);
                    }
                artReflectionCube.SetPixels(pixels, (CubemapFace)face, mip);
            }
        }
        // Explicit GGX-prefiltered mips must not be replaced with ordinary box-filter mip generation.
        artReflectionCube.Apply(false, true);

        var probeRoot = RedShapes.Node("Workshop neutral reflection probe", root, new Vector3(0, 1.08f, .1f));
        artReflectionProbe = probeRoot.gameObject.AddComponent<ReflectionProbe>();
        artReflectionProbe.mode = ReflectionProbeMode.Custom;
        artReflectionProbe.customBakedTexture = artReflectionCube;
        artReflectionProbe.resolution = resolution;
        artReflectionProbe.hdr = true;
        artReflectionProbe.intensity = .88f;
        artReflectionProbe.importance = 100;
        artReflectionProbe.size = new Vector3(7f, 4f, 7f);
        artReflectionProbe.center = Vector3.zero;
        artReflectionProbe.blendDistance = 0;
        artReflectionProbe.boxProjection = false;
        artReflectionProbe.cullingMask = 0;
        artReflectionProbe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;

        // A small neutral diffuse fill prevents unlit faces becoming solid black in the scene's black ambient.
        // Use per-renderer SH so laboratory and other cycles retain their own lighting. RedShapes.Emit/Tint
        // preserve the property block, including these coefficients, when puzzle indicators change.
        var fill = new SphericalHarmonicsL2();
        fill.AddAmbientLight(new Color(.023f, .029f, .034f));
        fill.AddDirectionalLight(new Vector3(-.25f, 1f, -.3f).normalized, new Color(.78f, .87f, .94f), .14f);
        var coefficients = new[] { fill };
        var opaque = new HashSet<Material>(artMaterials);
        var properties = new MaterialPropertyBlock();
        foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!renderer.enabled) continue;
            bool usesOpaqueWorkshopMaterial = false;
            foreach (var material in renderer.sharedMaterials)
                if (material && opaque.Contains(material)) { usesOpaqueWorkshopMaterial = true; break; }
            if (!usesOpaqueWorkshopMaterial) continue;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Simple;
            renderer.probeAnchor = probeRoot;
            renderer.lightProbeUsage = LightProbeUsage.CustomProvided;
            renderer.GetPropertyBlock(properties);
            properties.CopySHCoefficientArraysFrom(coefficients);
            renderer.SetPropertyBlock(properties);
            properties.Clear();
        }
    }

    static Vector3 ArtCubeDirection(CubemapFace face, float u, float v)
    {
        Vector3 direction;
        switch (face)
        {
            case CubemapFace.PositiveX: direction = new Vector3(1, -v, -u); break;
            case CubemapFace.NegativeX: direction = new Vector3(-1, -v, u); break;
            case CubemapFace.PositiveY: direction = new Vector3(u, 1, v); break;
            case CubemapFace.NegativeY: direction = new Vector3(u, -1, -v); break;
            case CubemapFace.PositiveZ: direction = new Vector3(u, -v, 1); break;
            default: direction = new Vector3(-u, -v, -1); break;
        }
        return direction.normalized;
    }

    static Color ArtEnvironment(Vector3 direction)
    {
        // Restrained neutral broad sources, compatible with the real task light. No photographed room,
        // coloured lab walls, dramatic capture-only lighting, or view-dependent emission is introduced.
        float upper = Mathf.SmoothStep(0, 1, direction.y * .5f + .5f);
        var color = Color.Lerp(new Color(.025f, .031f, .037f), new Color(.14f, .17f, .195f), upper);
        float task = Mathf.Pow(Mathf.Max(0, Vector3.Dot(direction, new Vector3(-.18f, .94f, -.29f).normalized)), 25f);
        float softSide = Mathf.Pow(Mathf.Max(0, Vector3.Dot(direction, new Vector3(.84f, .35f, .40f).normalized)), 9f);
        color += new Color(.62f, .65f, .67f) * task + new Color(.14f, .16f, .18f) * softSide;
        color.a = 1;
        return color;
    }

    static Color ArtPrefilterEnvironment(Vector3 normal, float roughness)
    {
        const uint sampleCount = 32;
        var up = Mathf.Abs(normal.y) < .98f ? Vector3.up : Vector3.right;
        var tangent = Vector3.Cross(up, normal).normalized;
        var bitangent = Vector3.Cross(normal, tangent);
        float alpha = Mathf.Max(.001f, roughness * roughness), alpha2 = alpha * alpha;
        Color sum = Color.black;
        float weight = 0;
        for (uint i = 0; i < sampleCount; i++)
        {
            float xi = ArtRadicalInverse(i), phi = 2f * Mathf.PI * i / sampleCount;
            float cosTheta = Mathf.Sqrt((1f - xi) / (1f + (alpha2 - 1f) * xi));
            float sinTheta = Mathf.Sqrt(Mathf.Max(0, 1f - cosTheta * cosTheta));
            var half = tangent * (Mathf.Cos(phi) * sinTheta) + bitangent * (Mathf.Sin(phi) * sinTheta) + normal * cosTheta;
            var light = 2f * Vector3.Dot(normal, half) * half - normal;
            float contribution = Mathf.Max(0, Vector3.Dot(normal, light));
            if (contribution <= 0) continue;
            sum += ArtEnvironment(light) * contribution;
            weight += contribution;
        }
        var result = weight > .00001f ? sum / weight : ArtEnvironment(normal);
        result.a = 1;
        return result;
    }

    static float ArtRadicalInverse(uint bits)
    {
        bits = (bits << 16) | (bits >> 16);
        bits = ((bits & 0x55555555u) << 1) | ((bits & 0xAAAAAAAAu) >> 1);
        bits = ((bits & 0x33333333u) << 2) | ((bits & 0xCCCCCCCCu) >> 2);
        bits = ((bits & 0x0F0F0F0Fu) << 4) | ((bits & 0xF0F0F0F0u) >> 4);
        bits = ((bits & 0x00FF00FFu) << 8) | ((bits & 0xFF00FF00u) >> 8);
        return bits * 2.3283064365386963e-10f;
    }

    void ReleaseArtDirection()
    {
        if (artReflectionProbe) artReflectionProbe.customBakedTexture = null;
        if (artReflectionCube) Destroy(artReflectionCube);
        artReflectionCube = null;
        foreach (var material in artMaterials) if (material) Destroy(material);
        artMaterials.Clear();
        artDirectionBuilt = false;
        // Skin/Turned/Batch meshes use the existing finishMeshes ownership and are released by OnDestroy.
    }
}
