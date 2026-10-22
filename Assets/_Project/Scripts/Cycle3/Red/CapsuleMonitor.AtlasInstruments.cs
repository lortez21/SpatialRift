using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public sealed partial class CapsuleMonitor
{
    // The atlas uses open instrument bays rather than three independent dashboard cards.
    // This is a presentation-only builder: Draw() and the original input/model remain authoritative.
    void BuildAtlasInstruments()
    {
        var ranges = new[]
        {
            (CapsuleStabilizationModel.PowerMin, CapsuleStabilizationModel.PowerMax),
            (CapsuleStabilizationModel.CoolingMin, CapsuleStabilizationModel.CoolingMax),
            (CapsuleStabilizationModel.PressureMin, CapsuleStabilizationModel.PressureMax)
        };

        // Shared fine rules make the three controls one instrument, with space between its bays.
        for (int i = 0; i < 2; i++)
            Panel("Instrument bay divider " + i, stabRoot,
                new Vector2(-.1145f + i * .229f, -.008f), new Vector2(.0007f, .229f), Edge, .003f);

        sliders = new Slider[3];
        for (int i = 0; i < 3; i++)
        {
            var s = new Slider();
            var col = RedShapes.Node(SystemNames[i], stabRoot, new Vector3(-.229f + i * .229f, 0, 0));
            Label("Instrument index", col, (i + 1).ToString("00"), .119f,
                new Vector2(.025f, .021f), new Vector2(-.092f, .096f), Muted);
            Label("Name", col, SystemNames[i], .184f,
                new Vector2(.158f, .024f), new Vector2(.005f, .096f), White);
            BuildAtlasSystemMark(col, i);

            // The large number is the actual coupled-system reading, not the control's raw setpoint.
            // Keep its name: the persistent style profile routes this to numberScale.
            s.number = Label("Actual number", col, "", .45f,
                new Vector2(.103f, .074f), new Vector2(-.053f, .053f), White);
            Label("Target caption", col, "НОРМА", .105f,
                new Vector2(.100f, .016f), new Vector2(.052f, .076f), Muted, TextAlignmentOptions.Right);
            Label("Target range", col, $"{ranges[i].Item1:0}–{ranges[i].Item2:0}", .195f,
                new Vector2(.101f, .026f), new Vector2(.052f, .058f), White, TextAlignmentOptions.Right);
            s.statusText = Label("Actual status", col, "", .119f,
                new Vector2(.108f, .019f), new Vector2(.048f, .037f), Muted, TextAlignmentOptions.Right);

            Panel("Instrument datum rule", col, new Vector2(0, .023f), new Vector2(.207f, .0007f), Edge);
            Label("Actual label", col, "ФАКТ", .102f,
                new Vector2(.077f, .020f), new Vector2(ReadoutX, .011f), Muted, TextAlignmentOptions.Center);
            Label("Control label", col, i == 2 ? "СБРОС" : "УСТАВКА", .102f,
                new Vector2(.087f, .020f), new Vector2(.056f, .011f), White, TextAlignmentOptions.Center);

            var readout = RedShapes.Node("Actual scale", col, new Vector3(ReadoutX, -.052f, 0));
            Panel("Readout channel", readout, Vector2.zero, new Vector2(.022f, TrackHalf * 2), Raised, .001f);
            s.fill = RedShapes.Node("Measured level", readout, new Vector3(0, -TrackHalf, -.0005f));
            s.value = Panel("Measured fill", s.fill, new Vector2(0, .5f), new Vector2(.010f, 1), Accent, -.0005f);
            s.fill.localScale = new Vector3(1, .01f, 1);

            float y0 = Mathf.Lerp(-TrackHalf, TrackHalf, ranges[i].Item1 / 100f);
            float y1 = Mathf.Lerp(-TrackHalf, TrackHalf, ranges[i].Item2 / 100f);
            // Exact measured range, with end brackets rather than an enlarged decorative green zone.
            // Deliberately absent from the input track: coupling makes a setpoint different from its reading.
            Panel("Target interval", readout, new Vector2(0, (y0 + y1) * .5f),
                new Vector2(.043f, y1 - y0), Edge, .0005f);
            Panel("Range upper edge", readout, new Vector2(0, y1), new Vector2(.044f, .001f), Green, -.0015f);
            Panel("Range lower edge", readout, new Vector2(0, y0), new Vector2(.044f, .001f), Green, -.0015f);
            foreach (float x in new[] { -.0215f, .0215f })
                Panel("Target bracket", readout, new Vector2(x, (y0 + y1) * .5f),
                    new Vector2(.001f, y1 - y0), Green, -.0015f);

            s.needle = RedShapes.Node("Actual value pointer", readout, Vector3.zero);
            Panel("Actual value tick", s.needle, Vector2.zero, new Vector2(.032f, .002f), White, -.003f);
            Stroke("Actual pointer head", s.needle, White, .0011f,
                new Vector2(.022f, -.0035f), new Vector2(.018f, 0), new Vector2(.022f, .0035f));
            for (int n = 0; n <= 10; n++)
            {
                bool major = n == 0 || n == 5 || n == 10;
                Panel("Actual scale graduation " + n, readout,
                    new Vector2(-.021f, Mathf.Lerp(-TrackHalf, TrackHalf, n / 10f)),
                    new Vector2(major ? .007f : .0035f, .0007f), major ? Muted : Edge);
            }
            Label("Scale maximum", col, "100", .099f,
                new Vector2(.026f, .015f), new Vector2(-.091f, -.002f), Muted, TextAlignmentOptions.Right);
            Label("Scale minimum", col, "0", .099f,
                new Vector2(.026f, .015f), new Vector2(-.091f, -.101f), Muted, TextAlignmentOptions.Right);
            Label("Measured scale notation", col, "ШКАЛА 0–100", .103f,
                new Vector2(.102f, .016f), new Vector2(-.051f, -.115f), Muted, TextAlignmentOptions.Center);

            // Live input geometry deliberately unchanged: vertical track, ray plane, hit box and setpoint scale.
            s.track = RedShapes.Node("Setpoint track", col, new Vector3(.056f, -.052f, -.001f));
            Panel("Slider well", s.track, Vector2.zero, new Vector2(.058f, TrackHalf * 2 + .012f), Card, .001f);
            Panel("Slider track", s.track, Vector2.zero, new Vector2(.003f, TrackHalf * 2), Muted, -.0003f);
            foreach (float y in new[] { -TrackHalf, TrackHalf })
                Panel("Control end stop", s.track, new Vector2(0, y), new Vector2(.014f, .001f), Muted, -.0005f);
            s.knob = RedShapes.Node("Knob", s.track, Vector3.zero);
            Panel("Slider thumb", s.knob, Vector2.zero, new Vector2(.051f, .019f), White, -.002f);
            Panel("Slider thumb inset", s.knob, Vector2.zero, new Vector2(.026f, .003f), Accent, -.0023f);
            s.setpoint = Label("Setpoint value", col, "", .131f,
                new Vector2(.098f, .020f), new Vector2(.055f, -.115f), White, TextAlignmentOptions.Center);

            var hit = new GameObject("Slider hit area"); hit.transform.SetParent(s.track, false); hit.SetActive(false);
            var bc = hit.AddComponent<BoxCollider>(); bc.size = new Vector3(.09f, TrackHalf * 2 + .035f, .03f); bc.center = new Vector3(0, 0, -.018f);
            s.simple = hit.AddComponent<XRSimpleInteractable>(); s.simple.colliders.Clear(); s.simple.colliders.Add(bc); hit.SetActive(true); sliders[i] = s;
        }

        // Draw() owns the hold count and fills exactly .216 m at four seconds; no second timer is introduced.
        Panel("Common stability rule", stabRoot, new Vector2(0, -.125f), new Vector2(.676f, .0007f), Edge);
        holdLabel = Label("Hold duration", stabRoot, "", .150f,
            new Vector2(.452f, .020f), new Vector2(-.112f, -.136f), White);
        Panel("Stability track", stabRoot, new Vector2(.228f, -.136f), new Vector2(.216f, .004f), Edge);
        stabilityFill = RedShapes.Node("Stability fill", stabRoot, new Vector3(.12f, -.136f, -.002f));
        stability = Panel("Stability progress", stabilityFill, new Vector2(.5f, 0), new Vector2(1, .004f), Green);
    }

    // Static circuit conventions identify systems without adding fictitious readings or moving machinery.
    void BuildAtlasSystemMark(Transform col, int system)
    {
        var mark = RedShapes.Node("System drafting symbol", col, new Vector3(.095f, .095f, 0));
        const float w = .00085f;
        if (system == 0)
        {
            Stroke("Power conductor", mark, Muted, w, new Vector2(-.008f, 0), new Vector2(-.003f, 0));
            Stroke("Power positive plate", mark, White, w, new Vector2(-.003f, -.006f), new Vector2(-.003f, .006f));
            Stroke("Power return plate", mark, White, w, new Vector2(.003f, -.0035f), new Vector2(.003f, .0035f));
            Stroke("Power return conductor", mark, Muted, w, new Vector2(.003f, 0), new Vector2(.008f, 0));
        }
        else if (system == 1)
        {
            Stroke("Heat exchanger header", mark, Muted, w,
                new Vector2(-.007f, -.006f), new Vector2(-.007f, .006f), new Vector2(.007f, .006f), new Vector2(.007f, -.006f));
            for (int i = 0; i < 3; i++)
                Stroke("Heat exchanger fin " + i, mark, White, w,
                    new Vector2(-.004f + i * .004f, -.005f), new Vector2(-.004f + i * .004f, .003f));
        }
        else
        {
            Stroke("Pressure valve", mark, White, w,
                new Vector2(-.007f, -.005f), new Vector2(.007f, .005f),
                new Vector2(.007f, -.005f), new Vector2(-.007f, .005f), new Vector2(-.007f, -.005f));
            Stroke("Valve stem", mark, Muted, w, new Vector2(0, 0), new Vector2(0, .008f));
        }
    }
}
