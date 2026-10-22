using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Serialized references only: artwork, typography and layout remain editable in FinalResults_MR.</summary>
public sealed class FinalResultsPresenter : MonoBehaviour
{
    public CanvasGroup resultGroup, menuGroup;
    public Canvas resultsCanvas;
    public Button replayButton, menuButton;
    public TMP_Text elapsedText, bestText, hintText, recordText;
    public RectTransform transitionLine;
    public CanvasGroup transitionGroup;
    [Header("Virtual props only (passthrough is not tinted)")]
    public Color propAmbient = new Color(.55f, .6f, .7f);
    [Min(.1f)] public float revealSeconds = 1.15f, menuTransitionSeconds = .75f;
    [Tooltip("Modest temporary appearance offset; never changes the tracked player pose.")]
    public float revealOffset = .06f;

    public void PresentData()
    {
        if (elapsedText) elapsedText.text = RunResults.HasResult ? RunTimingLedger.Format(RunResults.LastSeconds) : "—";
        if (bestText) bestText.text = RunTimingLedger.Format(RunResults.BestSeconds);
        if (hintText) hintText.text = RunResults.HasResult ? RunResults.LastDetailedHints.ToString() : "—";
        if (recordText) recordText.text = RunResults.NewBest ? "НОВЫЙ РЕКОРД" : "ПРОХОЖДЕНИЕ ЗАВЕРШЕНО";
    }
}
