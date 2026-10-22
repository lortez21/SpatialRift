#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using Object = UnityEngine.Object;

public sealed class HintMonitorPlayChecks : MonoBehaviour
{
    readonly StringBuilder log = new StringBuilder();
    int pass, fail, errors; bool running;
    const string Report = "AuditBackups/20261020-HintUI/qa_play.txt";
    void Check(string name, bool ok) { if (ok) pass++; else fail++; log.AppendLine((ok ? "PASS " : "FAIL ") + name); Save(); }
    void Save() => File.WriteAllText(Report, $"running={running} pass={pass} fail={fail} errors={errors}\n" + log);
    void OnLog(string text, string trace, LogType type)
    { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) { errors++; log.AppendLine(text); Save(); } }
    public void Begin(HintMonitorPresenter p)
    { running = true; Application.logMessageReceived += OnLog; StartCoroutine(Run(p)); }
    static void Set(object target, string property, object value) => target.GetType().GetProperty(property).SetValue(target, value);
    bool Click(HintMonitorPresenter p, Button button)
    {
        Canvas.ForceUpdateCanvases(); Physics.SyncTransforms();
        var target = button.transform.TransformPoint(((RectTransform)button.transform).rect.center);
        var data = new TrackedDeviceEventData(EventSystem.current)
        {
            pointerId = -991, button = PointerEventData.InputButton.Left, layerMask = -1,
            rayPoints = new List<Vector3> { target - p.transform.forward * .7f, target + p.transform.forward * .1f }
        };
        var hits = new List<RaycastResult>(); p.raycaster.Raycast(data, hits);
        bool hit = hits.Count > 0 && ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) == button.gameObject;
        if (!hit) log.AppendLine("  hits=" + string.Join(",", hits.Select(h => h.gameObject.name + ":" + h.depth)) + "; active=" + button.gameObject.activeInHierarchy + "; enabled=" + p.raycaster.enabled);
        Check("tracked UI ray hits " + button.name, hit);
        if (hit) ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerClickHandler);
        return hit;
    }
    IEnumerator Run(HintMonitorPresenter p)
    {
        var reality = p.reality; var originalStage = reality.Stage; var originalLayer = reality.Layer;
        string recordBefore = PlayerPrefs.GetString(RunResults.BestKey, "");
        yield return null;
        Check("scene gameplay starts ledger naturally", SpatialRiftFlow.GameplayActive && RunResults.Clock.Running);
        Check("new run starts locked and zero", !p.DetailRevealed && RunResults.Clock.DetailedHints == 0);
        Click(p, p.openButton); yield return null;
        Check("modal opens without counting", p.ConfirmationOpen && p.confirmationPanel.activeSelf && RunResults.Clock.DetailedHints == 0);
        Click(p, p.noButton); yield return null;
        Check("No closes and preserves lock", !p.ConfirmationOpen && !p.DetailRevealed && RunResults.Clock.DetailedHints == 0);
        Click(p, p.openButton); yield return null; Click(p, p.yesButton); yield return null;
        Check("Yes reveals current hint once", p.DetailRevealed && RunResults.Clock.DetailedHints == 1 && !p.ConfirmationOpen && !p.questionIcon.gameObject.activeSelf);
        p.yesButton.onClick.Invoke(); p.openButton.onClick.Invoke();
        Check("repeated click does not charge", RunResults.Clock.DetailedHints == 1 && !p.ConfirmationOpen);

        Set(reality, "Stage", RealityShiftController.CalibrationStage.Anchors); p.RefreshNow();
        Check("progress changes task and locks next detail", p.CurrentStage == HintStage.BlueAnchors && !p.DetailRevealed && p.questionIcon.gameObject.activeSelf);
        Click(p, p.openButton);
        Set(reality, "Stage", RealityShiftController.CalibrationStage.BarrierOpen); p.ConfirmDetail();
        Check("stale Yes cannot charge next stage", p.CurrentStage == HintStage.BlueCore && !p.DetailRevealed && !p.ConfirmationOpen && RunResults.Clock.DetailedHints == 1);
        Click(p, p.openButton);
        Set(reality, "Layer", RealityShiftController.RealityLayer.Reality);
        yield return new WaitForSecondsRealtime(.35f);
        Check("Reality layer hides screen and disables XR hits", p.screenGroup.alpha < .01f && !p.raycaster.enabled && !p.screenGroup.blocksRaycasts && !p.ConfirmationOpen);
        p.ConfirmDetail(); Check("hidden UI cannot charge", RunResults.Clock.DetailedHints == 1);
        Set(reality, "Layer", originalLayer); Set(reality, "Stage", originalStage);
        yield return new WaitForSecondsRealtime(.35f);
        Check("return restores screen and previously opened detail", p.CanUse && p.screenGroup.alpha > .99f && p.DetailRevealed && p.raycaster.enabled);

        Set(reality, "Stage", RealityShiftController.CalibrationStage.Anchors); p.RefreshNow(); Click(p, p.openButton);
        Time.timeScale = 0; yield return null;
        Check("pause closes prompt and blocks interaction", !p.CanUse && !p.ConfirmationOpen && !p.raycaster.enabled);
        Time.timeScale = 1; yield return new WaitForSecondsRealtime(.2f);
        Click(p, p.openButton); yield return null; Click(p, p.yesButton); yield return null;
        Check("different stage adds one", RunResults.Clock.DetailedHints == 2 && p.DetailRevealed);
        RunResults.Finish(Time.unscaledTimeAsDouble); yield return null;
        Check("result receives confirmed hint count", RunResults.HasResult && RunResults.LastDetailedHints == 2 && !p.CanUse);
        Check("Editor test does not write player best", PlayerPrefs.GetString(RunResults.BestKey, "") == recordBefore);
        RunResults.Begin(Time.unscaledTimeAsDouble); Set(reality, "Stage", originalStage); p.RefreshNow(); yield return null;
        Check("restart clears opened detail and counter", RunResults.Clock.DetailedHints == 0 && !p.DetailRevealed && !p.ConfirmationOpen);
        Check("no new runtime errors during test", errors == 0);
        running = false; Save(); Application.logMessageReceived -= OnLog;
        Debug.Log($"[HintUIQA] pass={pass} fail={fail} errors={errors}"); Destroy(gameObject);
    }
    void OnDestroy() { Application.logMessageReceived -= OnLog; Time.timeScale = 1; }
}
#endif
