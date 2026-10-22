using TMPro;
using UnityEngine;

/// <summary>Local instrument readout. Observes the existing test; never operates or completes it.</summary>
public sealed partial class RedWorkshop
{
    Transform diagnosticReadout, diagnosticTurnFill;
    readonly Transform[] diagnosticSymbols = new Transform[5];
    TextMeshPro diagnosticPartText, diagnosticResultText, diagnosticTurnText;
    RedGrabItem diagnosticPresentedItem;
    RedDiag diagnosticPresentedResult = RedDiag.Unknown;
    int diagnosticObservedRuns, diagnosticView = -1, diagnosticDisplayedTurns = -1;
    bool diagnosticObservedCompleted;
    float diagnosticReadoutAt;
    string[] diagnosticTurnLabels;

    // A result belongs to a completed run with this loaded item, not to the repaired flag.
    // In particular, repairing a component must not manufacture an "ИСПРАВНА" test result.
    void BuildDiagnosticPresentation()
    {
        if (diagnosticReadout || !device) return;
        var label = device.Find("Label");
        var serial = device.Find("Instrument ID");
        if (label) label.gameObject.SetActive(false);
        if (serial) serial.gameObject.SetActive(false);

        diagnosticReadout = RedShapes.Node("Diagnostic readout", device, Vector3.zero);
        // Fits the existing instrument face and leaves the original lamp and bezel exposed.
        // All additions are collider-free, flat to the casing and below the lid's sweep.
        RedShapes.Box("Readout recess", diagnosticReadout, guideMuted,
            new Vector3(-.027f, .075f, -.131f), new Vector3(.218f, .087f, .005f));
        RedShapes.Box("Readout glass", diagnosticReadout, guideDark,
            new Vector3(-.027f, .075f, -.134f), new Vector3(.214f, .083f, .002f));
        RedShapes.Box("Readout separator", diagnosticReadout, guideMuted,
            new Vector3(-.027f, .096f, -.136f), new Vector3(.196f, .0007f, .0005f));

        diagnosticPartText = DiagnosticText("Loaded component", "ДИАГНОСТИКА", .113f,
            new Vector2(.195f, .017f), new Vector3(-.027f, .106f, -.137f), GuideSecondary);
        diagnosticResultText = DiagnosticText("Measured status", "ВСТАВЬТЕ ДЕТАЛЬ", .145f,
            new Vector2(.174f, .023f), new Vector3(-.016f, .080f, -.137f), GuideInk);
        diagnosticTurnText = DiagnosticText("Crank turns", "ПРИБОР ГОТОВ", .103f,
            new Vector2(.195f, .016f), new Vector3(-.027f, .054f, -.137f), GuideSecondary);

        RedShapes.Box("Turn track", diagnosticReadout, guideMuted,
            new Vector3(-.027f, .041f, -.136f), new Vector3(.195f, .002f, .0005f));
        diagnosticTurnFill = RedShapes.Box("Measured turns", diagnosticReadout, guideWhite,
            new Vector3(-.1245f, .041f, -.137f), new Vector3(.001f, .002f, .0005f)).transform;

        var warning = GuideMaterial("diagnostic warning", new Color(.92f, .65f, .28f));
        var healthy = GuideMaterial("diagnostic passed", new Color(.51f, .88f, .70f));
        DiagnosticSymbol(0, RedGlyphs.Glyph.Circle, guideWhite);
        DiagnosticSymbol(1, RedGlyphs.Glyph.Dial, guideWhite);
        DiagnosticSymbol(2, RedGlyphs.Glyph.Triangle, warning);
        DiagnosticSymbol(3, RedGlyphs.Glyph.Cross, guideRed);
        DiagnosticSymbol(4, RedGlyphs.Glyph.Check, healthy);

        diagnosticTurnLabels = new string[21];
        for (int i = 0; i < diagnosticTurnLabels.Length; i++)
            diagnosticTurnLabels[i] = (i / 10) + "," + (i % 10) + " / 2 ОБОРОТА";
        diagnosticObservedRuns = P.diagRuns;
        diagnosticObservedCompleted = guideDeviceCompleted;
        diagnosticReadoutAt = 0;
        UpdateDiagnosticPresentation();
    }

    TextMeshPro DiagnosticText(string name, string value, float size, Vector2 box, Vector3 position, Color color)
    {
        var text = RedShapes.Text(name, diagnosticReadout, kit.font, value, size, box, position, color);
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.fontStyle = FontStyles.Normal;
        return text;
    }

    void DiagnosticSymbol(int index, RedGlyphs.Glyph shape, Material material)
    {
        var at = RedShapes.Node("Test symbol " + shape, diagnosticReadout, new Vector3(-.117f, .080f, -.138f));
        RedGlyphs.Draw(shape, at, material, .014f, .0013f, Color.white);
        diagnosticSymbols[index] = at;
        at.gameObject.SetActive(false);
    }

    void UpdateDiagnosticPresentation()
    {
        if (!diagnosticReadout || Time.unscaledTime < diagnosticReadoutAt) return;
        diagnosticReadoutAt = Time.unscaledTime + .1f;

        var loaded = deviceSocket.occupant;
        int runs = P.diagRuns;
        bool checking = loaded && diagnosing == loaded;
        bool loadChanged = loaded != diagnosticPresentedItem;
        bool loadReset = diagnosticObservedCompleted && !guideDeviceCompleted;
        if (loadChanged || loadReset || runs < diagnosticObservedRuns)
        {
            diagnosticPresentedItem = loaded;
            diagnosticPresentedResult = RedDiag.Unknown;
            diagnosticObservedRuns = runs;
            diagnosticView = -1;
        }

        if (checking)
            diagnosticPresentedResult = RedDiag.Unknown;
        else if (loaded && guideDeviceCompleted && runs > diagnosticObservedRuns)
            diagnosticPresentedResult = diagResult;
        if (!loaded) diagnosticPresentedResult = RedDiag.Unknown;
        diagnosticObservedRuns = runs;
        diagnosticObservedCompleted = guideDeviceCompleted;

        // Quantisation is only for the display, not the actual crank or puzzle state.
        int turns = loaded ? Mathf.Clamp(Mathf.FloorToInt(deviceCrank.TotalPositive / 36f), 0, 20) : 0;
        int view = !loaded ? 0 : checking ? 3 : diagnosticPresentedResult == RedDiag.Repairable ? 4
            : diagnosticPresentedResult == RedDiag.Rejected ? 5 : diagnosticPresentedResult == RedDiag.Healthy ? 6
            : deviceLid.value > 8 ? 1 : 2;
        if (checking || diagnosticPresentedResult != RedDiag.Unknown) turns = 20;

        if (view != diagnosticView)
        {
            diagnosticView = view;
            diagnosticPartText.text = loaded ? DiagnosticPartName((RedPart)loaded.part) : "ДИАГНОСТИКА";
            diagnosticResultText.text = view == 0 ? "ВСТАВЬТЕ ДЕТАЛЬ" : view == 3 ? "ПРОВЕРКА…"
                : view == 4 ? "НУЖЕН РЕМОНТ" : view == 5 ? "НЕПРИГОДНА" : view == 6 ? "ИСПРАВНА" : "НЕ ПРОВЕРЕНА";
            diagnosticResultText.color = view == 4 ? new Color(.97f, .74f, .41f)
                : view == 5 ? new Color(1f, .28f, .32f) : view == 6 ? new Color(.61f, .95f, .77f) : GuideInk;
            // Shape plus an explicit word carries the result; colour is only reinforcement.
            int symbol = view == 0 ? -1 : view == 3 ? 1 : view == 4 ? 2 : view == 5 ? 3 : view == 6 ? 4 : 0;
            for (int i = 0; i < diagnosticSymbols.Length; i++)
                diagnosticSymbols[i].gameObject.SetActive(i == symbol);
            diagnosticDisplayedTurns = -1;
        }

        if (turns != diagnosticDisplayedTurns)
        {
            diagnosticDisplayedTurns = turns;
            diagnosticTurnText.text = view == 0 ? "ПРИБОР ГОТОВ" : view == 1 ? "ЗАКРОЙТЕ КРЫШКУ"
                : view >= 4 ? "РЕЗУЛЬТАТ ТЕСТА" : diagnosticTurnLabels[turns];
            float length = .195f * turns / 20f;
            diagnosticTurnFill.gameObject.SetActive(turns > 0 && loaded);
            diagnosticTurnFill.localScale = new Vector3(Mathf.Max(.0001f, length), .002f, .0005f);
            diagnosticTurnFill.localPosition = new Vector3(-.1245f + length * .5f, .041f, -.137f);
        }
    }

    static string DiagnosticPartName(RedPart part)
    {
        switch (part)
        {
            case RedPart.Gyro: return "ГИРОСКОП";
            case RedPart.Power: return "МОДУЛЬ ПИТАНИЯ";
            case RedPart.Cooling: return "МОДУЛЬ ОХЛАЖДЕНИЯ";
            case RedPart.Pressure: return "МОДУЛЬ ДАВЛЕНИЯ";
            case RedPart.Ring: return "ЗАПИРАЮЩЕЕ КОЛЬЦО";
            case RedPart.Lens: return "ЛИНЗА";
            case RedPart.Burnt: return "КАРТРИДЖ";
            default: return "КОМПОНЕНТ";
        }
    }
}
