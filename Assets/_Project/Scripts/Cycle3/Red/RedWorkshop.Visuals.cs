using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Revision D: a common manufactured instrument language for the red workshop. All of this is presentation:
/// chamfered skins, seals, fasteners, recessed identification plates and mechanical guards. Existing part roots,
/// grips, sockets, colliders and moving pivots remain the interaction/QA contract. Decorations have no colliders.
/// Each rigid decorative group is combined by shared material, rather than one draw call per screw or fin.
/// </summary>
public sealed partial class RedWorkshop
{
    readonly List<Mesh> finishMeshes = new List<Mesh>();
    static readonly Color Engraving = new Color(.83f, .88f, .91f);

    void BuildVisualFinish()
    {
        FinishStation();
        FinishDevice();
        FinishContainer();
        FinishFrame();
        FinishGyroscope();
        FinishPower(Item(RedPart.Power).transform, false);
        FinishPower(Item(RedPart.Burnt).transform, true);
        FinishCooling();
        FinishPressure();
        FinishRing();
        FinishLensAndCassette();
        FinishShell();
        FinishTransferWing();
        FinishInformationPanels();
    }

    void FinishStation()
    {
        ChamferExisting(station.Find("Top"), .009f, kit.metal);
        ChamferExisting(station.Find("Shelf"), .007f, kit.darkMetal);
        var a = DetailRoot(station);
        Skin(a, "Operator apron", kit.darkMetal, new Vector3(0, .782f, -.268f), new Vector3(1.02f, .102f, .038f), .009f);
        Skin(a, "Enamel cassette face", kit.redPaint, new Vector3(-.13f, .785f, -.29f), new Vector3(.67f, .068f, .008f), .003f);
        Skin(a, "Identification inset", kit.rubber, new Vector3(.355f, .785f, -.29f), new Vector3(.19f, .057f, .009f), .003f);
        Label(station, "Bench ID", "R-03 / СБОРКА", .16f, new Vector2(.35f, .027f), new Vector3(-.15f, .785f, -.296f));
        Label(station, "Bench serial", "SR • 0317", .115f, new Vector2(.17f, .022f), new Vector3(.355f, .785f, -.296f));
        // Separate work surfaces make the dock and diagnostic tool read as designed bays, not a plain black table.
        Skin(a, "Dock work mat", kit.rubber, new Vector3(DockX, TableTop + .001f, WorkZ), new Vector3(.39f, .006f, .43f), .025f);
        Skin(a, "Diagnostic work mat", kit.rubber, new Vector3(DeviceX, TableTop + .001f, WorkZ), new Vector3(.35f, .006f, .36f), .022f);
        foreach (float x in new[] { -.52f, .52f })
        {
            Skin(a, "Extruded side rail", kit.darkMetal, new Vector3(x, .39f, -.24f), new Vector3(.06f, .70f, .048f), .006f);
            Skin(a, "Foot rail", kit.darkMetal, new Vector3(x, .038f, 0), new Vector3(.086f, .046f, .51f), .009f);
            foreach (float z in new[] { -.225f, .225f })
                Skin(a, "Rubber foot", kit.rubber, new Vector3(x, .01f, z), new Vector3(.085f, .02f, .087f), .004f);
            Bolt(a, new Vector3(x, .812f, -.294f), .012f, true);
        }
        Skin(a, "Shelf front lip", kit.metal, new Vector3(0, .24f, -.224f), new Vector3(.99f, .032f, .01f), .003f);
        Batch(a);
    }

    void FinishDevice()
    {
        ChamferExisting(device.Find("Body"), .012f, kit.metal);
        var a = DetailRoot(device);
        Skin(a, "Recessed instrument face", kit.darkMetal, new Vector3(0, .074f, -.114f), new Vector3(.266f, .101f, .009f), .009f);
        Skin(a, "Serial recess", kit.rubber, new Vector3(-.028f, .032f, -.121f), new Vector3(.18f, .023f, .004f), .002f);
        Label(device, "Instrument ID", "SPECTRAL / D-03", .095f, new Vector2(.175f, .018f), new Vector3(-.028f, .032f, -.125f));
        var text = device.Find("Label").GetComponent<TextMeshPro>();
        text.transform.localPosition = new Vector3(-.026f, .071f, -.126f);
        text.fontSize = .13f; text.rectTransform.sizeDelta = new Vector2(.195f, .023f); text.color = Engraving;
        device.Find("Face band").localPosition = new Vector3(0, .109f, -.12f);
        device.Find("Face band").localScale = new Vector3(.266f, .012f, .004f);
        deviceLamp.transform.localPosition = new Vector3(.108f, .069f, -.125f);
        Turned(a, "Status bezel", kit.metal, new Vector3(.108f, .069f, -.12f), .03f, .009f, Quaternion.Euler(90, 0, 0));
        // Vent fins stay on the left side, clear of the hand crank and ejection tray.
        for (int i = 0; i < 6; i++)
            Skin(a, "Cooling slot", kit.rubber, new Vector3(-.151f, .079f, -.07f + i * .026f), new Vector3(.004f, .061f, .009f), .001f);
        foreach (float x in new[] { -.128f, .128f })
            foreach (float z in new[] { -.087f, .087f })
            {
                Turned(a, "Shock mount", kit.rubber, new Vector3(x, -.004f, z), .036f, .018f);
                Bolt(a, new Vector3(x, .136f, z), .009f);
            }
        Batch(a);

        var hinge = device.Find("Device lid hinge");
        ChamferExisting(hinge.Find("Device lid"), .005f, kit.darkMetal);
        // The existing window is now a restrained inset, bounded by a machined frame.
        var b = DetailRoot(hinge);
        Skin(b, "Lid enamel left", kit.redPaint, new Vector3(-.115f, .017f, -.11f), new Vector3(.039f, .006f, .176f), .003f);
        Skin(b, "Lid enamel right", kit.redPaint, new Vector3(.115f, .017f, -.11f), new Vector3(.039f, .006f, .176f), .003f);
        foreach (float z in new[] { -.177f, -.043f })
            Skin(b, "Window seal", kit.rubber, new Vector3(0, .021f, z), new Vector3(.175f, .007f, .007f), .002f);
        foreach (float x in new[] { -.087f, .087f })
            Skin(b, "Window rail", kit.metal, new Vector3(x, .021f, -.11f), new Vector3(.009f, .007f, .14f), .002f);
        foreach (float x in new[] { -.116f, .116f })
        {
            Bolt(b, new Vector3(x, .022f, -.19f), .008f);
            Turned(b, "Hinge barrel", kit.metal, new Vector3(x, 0, 0), .025f, .047f, Quaternion.Euler(0, 0, 90));
        }
        Batch(b);
        var crank = device.Find("Crank axle");
        var c = DetailRoot(crank);
        Turned(c, "Crank bearing", kit.darkMetal, Vector3.zero, .047f, .012f, Quaternion.Euler(0, 0, 90));
        for (int i = 0; i < 4; i++)
            Turned(c, "Crank grip groove", kit.rubber, new Vector3(.031f + i * .009f, 0, .07f), .024f, .0025f, Quaternion.Euler(0, 0, 90));
        Batch(c);
    }

    void FinishContainer()
    {
        var baseRoot = container.Find("Frame base");
        var a = DetailRoot(baseRoot);
        Turned(a, "Turned base skirt", kit.metal, new Vector3(0, -.009f, 0), .31f, .024f);
        Ring(a, "Compression gasket", kit.rubber, new Vector3(0, .008f, 0), .147f, .003f);
        for (int i = 0; i < 6; i++)
        {
            var d = Quaternion.Euler(0, i * 60, 0) * Vector3.forward;
            Bolt(a, d * .136f + Vector3.up * .012f, .01f);
        }
        Batch(a);
        var c = DetailRoot(containerCage);
        for (int i = 0; i < 4; i++)
        {
            var d = Quaternion.Euler(0, i * 90 + 45, 0) * Vector3.forward;
            Skin(c, "Post shoe", kit.darkMetal, d * .15f + Vector3.up * .024f, new Vector3(.028f, .05f, .028f), .004f);
            Skin(c, "Post crown", kit.redPaint, d * .15f + Vector3.up * .278f, new Vector3(.025f, .032f, .025f), .003f);
        }
        Batch(c);
        var top = DetailRoot(lid);
        Ring(top, "Lid gasket", kit.rubber, new Vector3(0, -.001f, -.15f), .15f, .003f);
        Ring(top, "Machined lid perimeter", kit.metal, new Vector3(0, .022f, -.15f), .153f, .003f);
        for (int i = 0; i < 6; i++)
        {
            var d = Quaternion.Euler(0, i * 60 + 30, 0) * Vector3.forward;
            Bolt(top, new Vector3(0, .026f, -.15f) + d * .123f, .008f);
        }
        Batch(top);
        // These details follow the original moving leg pivots and never sit between hand and grip colliders.
        foreach (var leg in legs)
        {
            var d = DetailRoot(leg.pivot);
            Turned(d, "Leg pin", kit.darkMetal, Vector3.zero, .024f, .027f, Quaternion.Euler(0, 0, 90));
            Skin(d, "Leg rib", kit.darkMetal, new Vector3(0, .010f, -.055f), new Vector3(.008f, .004f, .072f), .001f);
            Batch(d);
        }
    }

    void FinishFrame()
    {
        var t = Item(RedPart.Frame).transform;
        ChamferExisting(t.Find("Folded body"), .012f, kit.darkMetal);
        ChamferExisting(t.Find("Edge"), .002f, kit.metal);
        var a = DetailRoot(t);
        foreach (float x in new[] { -.117f, .117f })
            foreach (float z in new[] { -.117f, .117f }) Bolt(a, new Vector3(x, .037f, z), .01f);
        Skin(a, "Enamel identifier", kit.redPaint, new Vector3(0, .037f, .09f), new Vector3(.14f, .004f, .037f), .003f);
        Label(t, "Frame identifier", "R03 / FRAME", .105f, new Vector2(.13f, .024f), new Vector3(0, .04f, .09f), Quaternion.Euler(90, 0, 0));
        foreach (float x in new[] { -.052f, .052f })
            Skin(a, "Handle end", kit.metal, new Vector3(x, .048f, -.1f), new Vector3(.012f, .026f, .026f), .003f);
        Batch(a);
    }

    void FinishGyroscope()
    {
        var t = Item(RedPart.Gyro).transform;
        var a = DetailRoot(t);
        Turned(a, "Machined carrier rim", kit.darkMetal, new Vector3(0, -.042f, 0), .205f, .012f);
        Ring(a, "Silver base lip", kit.metal, new Vector3(0, -.034f, 0), .098f, .0025f);
        for (int i = 0; i < 6; i++)
        {
            var d = Quaternion.Euler(0, i * 60, 0) * Vector3.forward;
            Bolt(a, d * .089f - Vector3.up * .032f, .007f);
        }
        Batch(a);
        for (int i = 0; i < gyroRingVisual.Length; i++)
        {
            var d = DetailRoot(gyroRingVisual[i]); float r = .085f - i * .017f;
            for (int s = -1; s <= 1; s += 2)
                Skin(d, "Balancing weight", i == 1 ? kit.redPaint : kit.darkMetal, new Vector3(s * r, .004f, 0), new Vector3(.013f, .015f, .028f), .003f);
            Batch(d);
        }
    }

    void FinishPower(Transform t, bool burnt)
    {
        var a = DetailRoot(t); var alloy = burnt ? kit.charred : kit.metal;
        Turned(a, "Bottom terminal", alloy, new Vector3(0, -.084f, 0), .074f, .012f);
        Turned(a, "Cap shoulder", alloy, new Vector3(0, .084f, 0), .074f, .01f);
        Ring(a, "Cap seal", kit.rubber, new Vector3(0, .078f, 0), .035f, .0025f);
        Ring(a, "Bottom seal", kit.rubber, new Vector3(0, -.077f, 0), .035f, .0025f);
        Turned(a, "Contact terminal", alloy, new Vector3(0, .099f, 0), .024f, .008f);
        Batch(a);
        for (int i = 0; i < 3; i++)
        {
            var collar = t.Find("Collar " + (i + 1));
            var d = DetailRoot(collar);
            // A dark indexing collar with inset alloy knurling. The lightning strokes remain unobstructed.
            collar.Find("Collar").GetComponent<Renderer>().sharedMaterial = burnt ? kit.charred : kit.darkMetal;
            for (int k = 0; k < 8; k++)
            {
                float ang = 25 + k * 40; if (ang > 150 && ang < 210) continue;
                var q = Quaternion.Euler(0, ang, 0);
                Skin(d, "Knurled edge", alloy, q * new Vector3(0, 0, .038f), new Vector3(.006f, .027f, .0025f), .0008f, q);
            }
            if (!burnt) Skin(d, "Indexed enamel stripe", kit.redPaint, new Vector3(0, -.016f, .038f), new Vector3(.022f, .006f, .003f), .001f);
            Batch(d);
        }
    }

    void FinishCooling()
    {
        var t = Item(RedPart.Cooling).transform; var a = DetailRoot(t);
        Turned(a, "Lower coupling", kit.darkMetal, new Vector3(0, -.078f, 0), .074f, .016f);
        Turned(a, "Valve seat", kit.darkMetal, new Vector3(0, .077f, 0), .074f, .016f);
        // Cooling fins form the recognisable silhouette, within the existing 4 cm collider radius.
        for (int i = 0; i < 7; i++)
            Ring(a, "Radiator fin", kit.metal, new Vector3(0, -.012f + i * .011f, 0), .036f, .0025f);
        Skin(a, "Cooling enamel spine", kit.redPaint, new Vector3(0, 0, .034f), new Vector3(.027f, .129f, .005f), .002f);
        Skin(a, "Insulated pump cylinder", kit.darkMetal, new Vector3(.047f, -.061f, 0), new Vector3(.022f, .036f, .025f), .004f);
        Ring(a, "Coupling seal", kit.rubber, new Vector3(0, -.067f, 0), .035f, .002f);
        Batch(a);
        var v = DetailRoot(t.Find("Valve"));
        for (int i = 0; i < 6; i++)
        {
            var q = Quaternion.Euler(0, i * 60, 0);
            Skin(v, "Valve grip flute", kit.rubber, q * new Vector3(0, .01f, .021f), new Vector3(.006f, .015f, .004f), .001f, q);
        }
        Batch(v);
    }

    void FinishPressure()
    {
        var t = Item(RedPart.Pressure).transform; var a = DetailRoot(t);
        Turned(a, "Pressure lower flange", kit.metal, new Vector3(0, -.074f, 0), .075f, .009f);
        for (int i = 0; i < 6; i++)
        {
            var q = Quaternion.Euler(0, i * 60 + 30, 0);
            Skin(a, "Pressure vessel stave", i % 2 == 0 ? kit.redPaint : kit.metal, q * new Vector3(0, .005f, .033f), new Vector3(.022f, .106f, .005f), .002f, q);
        }
        Ring(a, "Pressure skirt", kit.darkMetal, new Vector3(0, -.055f, 0), .036f, .003f);
        Ring(a, "Upper compression band", kit.darkMetal, new Vector3(0, .064f, 0), .036f, .003f);
        Batch(a);
        for (int i = 0; i < 3; i++)
        {
            var sleeve = t.Find("Piston sleeve " + (i + 1));
            var d = DetailRoot(sleeve);
            Turned(d, "Piston guide", kit.darkMetal, new Vector3(0, -.002f, 0), .025f, .021f);
            Ring(d, "Piston oil seal", kit.rubber, new Vector3(0, .009f, 0), .009f, .002f);
            Batch(d);
        }
    }

    void FinishRing()
    {
        var a = DetailRoot(ringSpin);
        Ring(a, "Ring inner compression seal", kit.rubber, Vector3.zero, .166f, .0035f);
        Ring(a, "Machined ring shoulder", kit.darkMetal, new Vector3(0, -.008f, 0), .184f, .006f);
        for (int i = 0; i < 9; i++)
        {
            float angle = i * 40 + 10; var q = Quaternion.Euler(0, angle, 0);
            Skin(a, "Keyed ring segment", i % 3 == 0 ? kit.redPaint : kit.darkMetal, q * new Vector3(0, .004f, .185f), new Vector3(.038f, .025f, .021f), .005f, q);
        }
        Batch(a);
    }

    void FinishLensAndCassette()
    {
        var t = Item(RedPart.Lens).transform; var a = DetailRoot(t);
        Ring(a, "Lens rubber gasket", kit.rubber, new Vector3(0, .005f, 0), .047f, .002f);
        Ring(a, "Lens threaded rim", kit.darkMetal, new Vector3(0, -.004f, 0), .052f, .003f);
        for (int i = 0; i < 3; i++)
        {
            var q = Quaternion.Euler(0, i * 120, 0);
            Skin(a, "Lens mounting tab", kit.metal, q * new Vector3(0, 0, .049f), new Vector3(.015f, .012f, .018f), .003f, q);
        }
        Batch(a);
        t = Item(RedPart.Cassette).transform;
        ChamferExisting(t.Find("Cassette"), .005f, kit.metal);
        a = DetailRoot(t);
        for (int i = 0; i < 3; i++)
            Skin(a, "Recessed pin socket", kit.rubber, new Vector3(-.06f + i * .06f, .022f, -.022f), new Vector3(.036f, .006f, .024f), .006f);
        foreach (float x in new[] { -.077f, .077f })
            Bolt(a, new Vector3(x, .022f, .022f), .005f);
        Batch(a);
    }

    void FinishShell()
    {
        // Replace the two overbright diamond primitives with fitted, faceted shield halves. The original
        // half transforms still open by 42 degrees and the two latch colliders/handles remain unchanged.
        for (int i = 0; i < shellHalves.Length; i++)
        {
            var half = shellHalves[i]; var old = half.Find("Crystal half");
            old.localPosition = new Vector3(0, .095f, 0); old.localScale = Vector3.one;
            old.GetComponent<MeshFilter>().sharedMesh = ShieldHalf(i == 0 ? -1 : 1);
            old.GetComponent<Renderer>().sharedMaterial = kit.redPaint;
            var a = DetailRoot(half); float sx = i == 0 ? -1 : 1;
            foreach (float z in new[] { -.048f, .048f })
            {
                Skin(a, "Shell seam rail", kit.metal, new Vector3(sx * .012f, .095f, z), new Vector3(.01f, .14f, .012f), .003f);
                Bolt(a, new Vector3(sx * .012f, .159f, z), .007f);
            }
            Skin(a, "Shell flank inset", kit.darkMetal, new Vector3(sx * .070f, .101f, 0), new Vector3(.007f, .088f, .051f), .003f);
            foreach (float y in new[] { .033f, .16f })
                Skin(a, "Shell bumper", kit.rubber, new Vector3(sx * .048f, y, 0), new Vector3(.024f, .009f, .061f), .003f);
            Batch(a);
        }
    }

    void FinishTransferWing()
    {
        foreach (Transform support in wing)
        {
            if (support == carrier) continue;
            var a = DetailRoot(support);
            bool holder = support.name == "Shell cradle";
            Turned(a, "Low holder flange", kit.metal, new Vector3(0,.034f,0), holder?.16f:.12f,.009f);
            Turned(a, "Lock collar", kit.redPaint, new Vector3(0,.055f,0), holder?.061f:.044f,.013f);
            Skin(a,"Holder label plate",kit.rubber,new Vector3(0,.032f,-.082f),new Vector3(.15f,.055f,.006f),.003f);
            if(holder)Label(support,"Holder identity","ОБОЛОЧКА",.14f,new Vector2(.145f,.05f),new Vector3(0,.032f,-.087f));
            Batch(a);
        }
        var b = DetailRoot(carrier);
        Skin(b, "Insulated carrier backbone", kit.metal, new Vector3(0, -.016f, 0), new Vector3(.435f, .017f, .05f), .007f);
        Skin(b, "Carrier serial", kit.redPaint, new Vector3(0, .03f, 0), new Vector3(.12f, .005f, .035f), .003f);
        foreach (float x in new[] { -.193f, .193f })
            Skin(b, "Handle collar", kit.metal, new Vector3(x, -.016f, 0), new Vector3(.036f, .04f, .06f), .006f);
        Batch(b);
        Label(carrier, "Two hand label", "2H / ISOLATED", .09f, new Vector2(.14f, .023f), new Vector3(0, .034f, 0), Quaternion.Euler(90, 0, 0));
        foreach (var handle in carrierHandles)
        {
            var d = DetailRoot(handle.transform);
            for (int i = 0; i < 5; i++)
                Ring(d, "Grip traction ring", kit.darkMetal, new Vector3(0, -.06f + i * .018f, 0), .0175f, .0015f);
            Batch(d);
        }
    }

    void FinishInformationPanels()
    {
        // These stay in their original world-locked positions; only industrial bezels and text hierarchy change.
        var a = DetailRoot(statusPanel);
        Skin(a, "Display housing", kit.darkMetal, new Vector3(0, 0, .014f), new Vector3(.91f, .39f, .025f), .015f);
        foreach (float x in new[] { -.44f, .44f })
            Skin(a, "Display edge insert", kit.redPaint, new Vector3(x, 0, -.001f), new Vector3(.005f, .34f, .006f), .002f);
        Batch(a);
        statusTitle.text = "R-03   /   ФАЗОВАЯ СБОРКА"; statusTitle.color = RedKit.RedSoft;
        statusTitle.fontSize = .21f; statusHint.fontSize = .205f; statusCount.fontSize = .16f;
        var b = DetailRoot(completionPanel);
        Skin(b, "Completion housing", kit.darkMetal, new Vector3(0, 0, .015f), new Vector3(.8f, .272f, .026f), .016f);
        Batch(b);
    }

    // ---------------------------------------------------- collider-free manufacture helpers
    Transform DetailRoot(Transform parent) => RedShapes.Node("Revision D / manufactured details", parent, Vector3.zero);

    TextMeshPro Label(Transform parent, string name, string value, float size, Vector2 box, Vector3 pos, Quaternion? rotation = null)
    {
        var label = RedShapes.Text(name, parent, kit.font, value, size, box, pos, Engraving);
        label.textWrappingMode = TextWrappingModes.NoWrap;
        if (rotation.HasValue) label.transform.localRotation = rotation.Value;
        return label;
    }

    void ChamferExisting(Transform t, float bevel, Material material)
    {
        if (!t) return;
        var mf = t.GetComponent<MeshFilter>(); if (!mf) return;
        mf.sharedMesh = ChamferBox(t.localScale, bevel); t.localScale = Vector3.one;
        if (material) t.GetComponent<Renderer>().sharedMaterial = material;
    }

    MeshRenderer Skin(Transform parent, string name, Material material, Vector3 pos, Vector3 size, float bevel, Quaternion? rotation = null)
        => RedShapes.Mesh(name, parent, ChamferBox(size, bevel), material, pos, rotation);

    MeshRenderer Turned(Transform parent, string name, Material material, Vector3 pos, float diameter, float height, Quaternion? rotation = null)
        => RedShapes.Mesh(name, parent, TurnedMesh(diameter * .5f, height), material, pos, rotation);

    MeshRenderer Ring(Transform parent, string name, Material material, Vector3 pos, float radius, float thickness)
        => RedShapes.Mesh(name, parent, RedShapes.Torus(radius, thickness, 32, 6), material, pos);

    void Bolt(Transform parent, Vector3 pos, float diameter, bool front = false)
    {
        var rot = front ? Quaternion.Euler(90, 0, 0) : Quaternion.identity;
        Turned(parent, "Captive screw", kit.metal, pos, diameter, diameter * .24f, rot);
        var slotOffset = rot * new Vector3(0, diameter * .14f, 0);
        Skin(parent, "Screw slot", kit.rubber, pos + slotOffset, new Vector3(diameter * .58f, .0008f, diameter * .11f), .0002f, rot);
    }

    Mesh Own(Mesh mesh) { finishMeshes.Add(mesh); return mesh; }
    void OnDestroy() { foreach (var mesh in finishMeshes) if (mesh) Destroy(mesh); finishMeshes.Clear(); ReleaseGuideMaterials(); ReleaseArtDirection(); }

    Mesh ChamferBox(Vector3 size, float bevel)
    {
        float x = size.x * .5f, y = size.y * .5f, z = size.z * .5f;
        float b = Mathf.Min(bevel, Mathf.Min(x, Mathf.Min(y, z)) * .7f);
        var v = new List<Vector3>(); var tr = new List<int>();
        Vector3[] Loop(float yy, float inset)
        {
            float xx = x - inset, zz = z - inset, c = Mathf.Min(b, Mathf.Min(xx, zz) * .5f);
            return new[] { new Vector3(-xx + c, yy, -zz), new Vector3(xx - c, yy, -zz), new Vector3(xx, yy, -zz + c), new Vector3(xx, yy, zz - c), new Vector3(xx - c, yy, zz), new Vector3(-xx + c, yy, zz), new Vector3(-xx, yy, zz - c), new Vector3(-xx, yy, -zz + c) };
        }
        var rings = new[] { Loop(-y, b), Loop(-y + b, 0), Loop(y - b, 0), Loop(y, b) };
        for (int r = 0; r < 3; r++) for (int i = 0; i < 8; i++)
        {
            int next = (i + 1) % 8; Quad(v, tr, rings[r][i], rings[r + 1][i], rings[r + 1][next], rings[r][next]);
        }
        for (int i = 0; i < 8; i++)
        {
            int n = (i + 1) % 8;
            Triangle(v, tr, new Vector3(0, -y, 0), rings[0][i], rings[0][n]);
            Triangle(v, tr, new Vector3(0, y, 0), rings[3][n], rings[3][i]);
        }
        return MakeMesh("C3 machined chamfer", v, tr);
    }

    Mesh TurnedMesh(float radius, float height)
    {
        const int segments = 24; float h = height * .5f, b = Mathf.Min(height * .18f, radius * .12f);
        var v = new List<Vector3>(); var tr = new List<int>();
        var radii = new[] { radius - b, radius, radius, radius - b };
        var ys = new[] { -h, -h + b, h - b, h };
        for (int i = 0; i < segments; i++)
        {
            float a = i * Mathf.PI * 2 / segments, c = (i + 1) * Mathf.PI * 2 / segments;
            Vector3 At(int ring, float angle) => new Vector3(Mathf.Cos(angle) * radii[ring], ys[ring], Mathf.Sin(angle) * radii[ring]);
            for (int j = 0; j < 3; j++) Quad(v, tr, At(j, a), At(j + 1, a), At(j + 1, c), At(j, c));
            Triangle(v, tr, Vector3.down * h, At(0, a), At(0, c));
            Triangle(v, tr, Vector3.up * h, At(3, c), At(3, a));
        }
        return MakeMesh("C3 turned alloy", v, tr);
    }

    Mesh ShieldHalf(float side)
    {
        const int segments = 8;
        float[] ys = { -.09f, -.063f, .063f, .09f }, rs = { .049f, .069f, .069f, .049f };
        var v = new List<Vector3>(); var tr = new List<int>();
        Vector3 At(int ring, int i, bool inner)
        {
            float a = -Mathf.PI * .5f + Mathf.PI * i / segments;
            float r = rs[ring] - (inner ? .004f : 0);
            return new Vector3(side * Mathf.Cos(a) * r, ys[ring], Mathf.Sin(a) * r);
        }
        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool flip)
        { if (flip) Quad(v, tr, d, c, b, a); else Quad(v, tr, a, b, c, d); }
        for (int i = 0; i < segments; i++)
        {
            for (int j = 0; j < 3; j++)
            {
                Face(At(j, i, false), At(j + 1, i, false), At(j + 1, i + 1, false), At(j, i + 1, false), side < 0);
                Face(At(j, i, true), At(j + 1, i, true), At(j + 1, i + 1, true), At(j, i + 1, true), side > 0);
            }
            Face(At(0, i, true), At(0, i, false), At(0, i + 1, false), At(0, i + 1, true), side < 0);
            Face(At(3, i, false), At(3, i, true), At(3, i + 1, true), At(3, i + 1, false), side < 0);
        }
        for (int j = 0; j < 3; j++)
        {
            Face(At(j, 0, true), At(j + 1, 0, true), At(j + 1, 0, false), At(j, 0, false), side < 0);
            Face(At(j, segments, false), At(j + 1, segments, false), At(j + 1, segments, true), At(j, segments, true), side < 0);
        }
        return MakeMesh("C3 split protective shell", v, tr);
    }

    static void Triangle(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c)
    { int n = vertices.Count; vertices.Add(a); vertices.Add(b); vertices.Add(c); triangles.Add(n); triangles.Add(n + 1); triangles.Add(n + 2); }
    static void Quad(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    { Triangle(vertices, triangles, a, b, c); Triangle(vertices, triangles, a, c, d); }

    Mesh MakeMesh(string name, List<Vector3> vertices, List<int> triangles)
    {
        var mesh = Own(new Mesh { name = name }); mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
    }

    void Batch(Transform group)
    {
        var byMaterial = new Dictionary<Material, List<CombineInstance>>();
        var source = group.GetComponentsInChildren<MeshFilter>();
        foreach (var filter in source)
        {
            var renderer = filter.GetComponent<MeshRenderer>();
            if (!renderer || !renderer.sharedMaterial) continue;
            if (!byMaterial.TryGetValue(renderer.sharedMaterial, out var parts))
                byMaterial[renderer.sharedMaterial] = parts = new List<CombineInstance>();
            parts.Add(new CombineInstance { mesh = filter.sharedMesh, transform = group.worldToLocalMatrix * filter.transform.localToWorldMatrix });
            // Immediately hide the uncombined source, then release its object at the end of the frame.
            renderer.enabled = false; Destroy(filter.gameObject);
        }
        foreach (var pair in byMaterial)
        {
            var mesh = Own(new Mesh { name = "C3 rigid finish / " + pair.Key.name, indexFormat = IndexFormat.UInt32 });
            mesh.CombineMeshes(pair.Value.ToArray(), true, true); mesh.RecalculateBounds();
            RedShapes.Mesh("Manufactured " + pair.Key.name, group, mesh, pair.Key, Vector3.zero);
        }
    }
}
