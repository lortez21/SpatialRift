using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class MainMenuController
{
    [Header("Optional final-home presentation (empty in the original main menu)")]
    public FinalResultsPresenter results;

    IEnumerator ShowFinalResults()
    {
        // Already in passthrough. Keep the existing camera, tracking origin, hand inputs and room pose.
        foreach (var c in menuAnchor.GetComponentsInChildren<Canvas>(true)) if (c.renderMode == RenderMode.WorldSpace) c.worldCamera = eye;
        results.PresentData();
        results.replayButton.onClick.AddListener(OnReplay);
        results.menuButton.onClick.AddListener(OnResultsMenu);
        SetGroup(mainPanel, 1, true); SetGroup(settingsPanel, 0, false); settingsPanel.gameObject.SetActive(false);
        results.menuGroup.gameObject.SetActive(false);
        results.resultGroup.gameObject.SetActive(true);
        SetGroup(results.resultGroup, 0, false); SetGroup(canvasGroup, 1, false);
        if (results.transitionGroup) SetGroup(results.transitionGroup, 0, false);
        while (bootstrap && !bootstrap.CanInteract) yield return null;
        PlaceOnce();
        UnityEngine.RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        UnityEngine.RenderSettings.ambientLight = results.propAmbient;
        menuAnchor.gameObject.SetActive(true); State = MenuState.Appearing;
        Vector3 panelRest = results.resultGroup.transform.localPosition;
        Vector3 workspaceRest = workspace.transform.localScale;
        // Scale/fade the noninteractive virtual decoration only; the real room remains untouched.
        for (float t = 0; t < results.revealSeconds; t += Time.unscaledDeltaTime)
        {
            float k = Mathf.SmoothStep(0, 1, t / results.revealSeconds);
            results.resultGroup.alpha = k;
            results.resultGroup.transform.localPosition = panelRest + Vector3.down * ((1 - k) * results.revealOffset);
            workspace.transform.localScale = workspaceRest * Mathf.Lerp(.01f, 1, k);
            yield return null;
        }
        workspace.transform.localScale = workspaceRest;
        results.resultGroup.transform.localPosition = panelRest;
        SetGroup(results.resultGroup, 1, true); SetGroup(canvasGroup, 1, true);
        State = MenuState.Results;
        Debug.Log("[FinalResults] Editable result UI and original menu props ready on the existing XR rig.");
    }

    void OnReplay()
    {
        if (Busy || State != MenuState.Results) return;
        // Reuse the exact same voice, assets and timeline as START. No second click or hidden menu transition.
        intro.startButton = results.replayButton.transform as RectTransform;
        intro.startButtonGlow = results.replayButton.transform.Find("Glow")?.GetComponent<Image>();
        BeginRun();
    }

    void OnResultsMenu()
    {
        if (Busy || State != MenuState.Results) return;
        PlayClick(); StartCoroutine(RevealMainMenu());
    }

    IEnumerator RevealMainMenu()
    {
        State = MenuState.Transition;
        SetGroup(canvasGroup, 1, false); SetGroup(results.resultGroup, 1, false);
        results.menuGroup.gameObject.SetActive(true); SetGroup(results.menuGroup, 0, false);
        if (music) music.Play();
        for (float t = 0; t < results.menuTransitionSeconds; t += Time.unscaledDeltaTime)
        {
            float k = t / results.menuTransitionSeconds;
            results.resultGroup.alpha = 1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01(k * 1.8f));
            results.menuGroup.alpha = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.3f, 1, k));
            if (results.transitionGroup) results.transitionGroup.alpha = Mathf.Sin(Mathf.PI * k) * .65f;
            if (results.transitionLine) results.transitionLine.anchoredPosition = new Vector2(0, Mathf.Lerp(320, -320, k));
            yield return null;
        }
        if (results.transitionGroup) SetGroup(results.transitionGroup, 0, false);
        results.resultGroup.gameObject.SetActive(false);
        SetGroup(results.menuGroup, 1, true); SetGroup(canvasGroup, 1, true);
        State = MenuState.Main;
        Debug.Log("[FinalResults] Main menu revealed; props, room and XR tracking pose preserved.");
    }
}
