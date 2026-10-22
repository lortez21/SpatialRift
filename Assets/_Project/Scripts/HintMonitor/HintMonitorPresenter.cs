using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>Authored, editable Canvas; only text/state/color change at runtime. Does not mutate puzzles.</summary>
[DisallowMultipleComponent]
public sealed class HintMonitorPresenter : MonoBehaviour
{
    [Header("Content / original user assets")]
    public HintCatalog catalog;
    public TMP_FontAsset font;
    [Header("Read-only game sources")]
    public RealityShiftController reality;
    public RingPuzzleController blue;
    public GeneratorPuzzleController purple;
    public RedCycleDirector red;
    public PortalProgressController portal;
    public QuestTrackingBootstrap tracking;
    [Header("Editable scene hierarchy")]
    public Canvas canvas;
    public CanvasGroup screenGroup;
    public TrackedDeviceGraphicRaycaster raycaster;
    public TMP_Text sectorText, progressText, taskTitle, taskBody, detailTitle, detailBody, detailStatus, footerText, countText, confirmStage;
    public Image taskIcon, detailIcon, questionIcon, accentLine, taskStripe, detailStripe;
    public Image[] progressMarks;
    public Button openButton, yesButton, noButton;
    public GameObject confirmationPanel;
    [Header("Presentation")]
    public Color ink = new Color(.91f, .91f, .91f);
    public Color muted = new Color(.63f, .63f, .63f);
    public Color pendingMark = new Color(.25f, .25f, .25f);
    [Min(.05f)] public float refreshSeconds = .12f;
    [Min(.1f)] public float fadeSeconds = .18f;

    readonly HintConfirmation confirmation = new HintConfirmation();
    HintEntry current;
    float nextRefresh;
    bool purpleVisited;
    HintStage shownStage = (HintStage)(-1);
    int shownCount = -1, shownShards = -1;
    bool shownOpen, shownPending;
    public HintStage CurrentStage => current != null ? current.stage : HintStage.FindTomograph;
    public bool ConfirmationOpen => confirmation.Pending;
    public bool DetailRevealed => current != null && RunResults.Clock.HasDetailedHint(current.Id);
    public string CurrentHintId => current?.Id;
    public bool CanUse => isActiveAndEnabled && RunResults.Clock.Running && SpatialRiftFlow.GameplayActive
        && !SpatialRiftFlow.IsGameCompleted && Time.timeScale > 0 && (!tracking || tracking.CanInteract)
        && (!reality || reality.Layer == RealityShiftController.RealityLayer.Laboratory && !reality.IsTransitioning && (!reality.dissolve || !reality.dissolve.Hidden));

    void OnEnable()
    {
        if (openButton) openButton.onClick.AddListener(RequestDetail);
        if (yesButton) yesButton.onClick.AddListener(ConfirmDetail);
        if (noButton) noButton.onClick.AddListener(CancelDetail);
        SpatialRiftFlow.GameplayStarted += NewRun;
        nextRefresh = 0; shownStage = (HintStage)(-1);
    }
    void OnDisable()
    {
        if (openButton) openButton.onClick.RemoveListener(RequestDetail);
        if (yesButton) yesButton.onClick.RemoveListener(ConfirmDetail);
        if (noButton) noButton.onClick.RemoveListener(CancelDetail);
        SpatialRiftFlow.GameplayStarted -= NewRun;
        confirmation.Cancel(); ClearSelection();
        if (confirmationPanel) confirmationPanel.SetActive(false);
        if (raycaster) raycaster.enabled = false;
    }
    void NewRun() { purpleVisited = false; confirmation.Cancel(); shownStage = (HintStage)(-1); nextRefresh = 0; }
    void Update()
    {
        bool visible = !SpatialRiftFlow.IntroRunning && !SpatialRiftFlow.IsGameCompleted
            && (!reality || reality.Layer == RealityShiftController.RealityLayer.Laboratory && (!reality.dissolve || !reality.dissolve.Hidden));
        bool canUse = CanUse;
        if (screenGroup)
        {
            screenGroup.alpha = Mathf.MoveTowards(screenGroup.alpha, visible ? 1 : 0, Time.unscaledDeltaTime / fadeSeconds);
            screenGroup.interactable = screenGroup.blocksRaycasts = canUse;
        }
        if (raycaster) raycaster.enabled = canUse;
        if (canvas && !canvas.worldCamera) canvas.worldCamera = Camera.main;
        if (confirmation.Pending && !canUse) { confirmation.Cancel(); ClearSelection(); RefreshNow(); }
        if (Time.unscaledTime >= nextRefresh) { nextRefresh = Time.unscaledTime + refreshSeconds; RefreshNow(); }
    }

    public HintProgressSnapshot ReadProgress()
    {
        var w = RedCycleSession.Workshop;
        var eye = reality && reality.origin ? reality.origin.Camera : Camera.main;
        if (purple && eye && purple.roomBounds.Contains(eye.transform.position)) purpleVisited = true;
        var bs = reality ? reality.shard : null;
        bool transit = bs && bs.State != BlueShardGrabSequence.ShardState.Materializing
            && bs.State != BlueShardGrabSequence.ShardState.Available && bs.State != BlueShardGrabSequence.ShardState.Held
            && bs.State != BlueShardGrabSequence.ShardState.Returning;
        return new HintProgressSnapshot
        {
            shards = portal ? portal.Count : 0,
            completed = SpatialRiftFlow.IsGameCompleted || reality && reality.RunCompleted,
            blueStage = reality ? reality.Stage : RealityShiftController.CalibrationStage.NotRequested,
            blueSolved = blue && blue.IsSolved, blueShardReady = blue && blue.State == RingPuzzleController.CycleState.ShardAvailable,
            blueTransit = transit,
            purpleStage = purple ? purple.Current : GeneratorPuzzleController.Stage.Dormant,
            purpleNearby = purpleVisited, purpleRouteDone = purple && purple.traces && purple.traces.Complete,
            purpleTransit = purple && InTransit(purple.shard),
            redStage = red ? red.Stage : RedCycleStage.Locked, redTransit = red && InTransit(red.redShard),
            redFrameLocked = w.frameLocked, redComponentsReady = w.gyroRepaired && w.powerRepaired && w.coolingRepaired && w.pressureRepaired,
            redContainerAssembled = w.ContainerAssembled, redCoreInstalled = w.coreInstalled, redSealed = w.containerSealed,
            finale = portal && portal.Finale ? portal.Finale.Current : PortalFinaleController.State.Dormant
        };
    }
    static bool InTransit(PhaseShardSequence shard) => shard && (shard.IsInserted || shard.CriticalActive
        && shard.State != PhaseShardSequence.ShardState.Held && shard.State != PhaseShardSequence.ShardState.Returning);

    public void RefreshNow()
    {
        if (!catalog) return;
        var snapshot = ReadProgress();
        current = catalog.Find(HintStageResolver.Resolve(snapshot));
        if (current == null) { confirmation.Cancel(); return; }
        if (confirmation.Pending && !confirmation.IsValid(current.Id, CanUse && current.HasDetail, RunResults.Clock)) confirmation.Cancel();
        bool revealed = DetailRevealed;
        int count = RunResults.Clock.DetailedHints;
        if (shownStage != current.stage || shownCount != count || shownShards != snapshot.shards || shownOpen != revealed || shownPending != confirmation.Pending)
        {
            ClearSelection(); Render(current, revealed, confirmation.Pending, count, snapshot.shards);
            shownStage = current.stage; shownCount = count; shownShards = snapshot.shards; shownOpen = revealed; shownPending = confirmation.Pending;
        }
    }
    public void RequestDetail()
    {
        RefreshNow();
        if (current != null && confirmation.Ask(current.Id, CanUse && current.HasDetail, RunResults.Clock)) RefreshNow();
    }
    public void ConfirmDetail()
    {
        RefreshNow(); // A click queued before a puzzle transition may never open/charge the next stage.
        if (current != null) confirmation.Confirm(current.Id, CanUse && current.HasDetail, RunResults.Clock);
        RefreshNow();
    }
    public void CancelDetail() { confirmation.Cancel(); RefreshNow(); }
    void ClearSelection()
    {
        var es = EventSystem.current;
        if (es && es.currentSelectedGameObject && es.currentSelectedGameObject.transform.IsChildOf(transform)) es.SetSelectedGameObject(null);
    }

    void Render(HintEntry entry, bool revealed, bool pending, int count, int shards)
    {
        int theme = Mathf.Clamp(entry.theme, 0, 2);
        if (entry.stage == HintStage.ShardTransit) theme = Mathf.Clamp(shards, 0, 2);
        var icon = catalog.Icon(theme);
        sectorText.text = "SPATIAL RIFT  /  " + (entry.stage >= HintStage.PortalActivate ? "ВОЗВРАЩЕНИЕ" : "СЕКТОР " + (theme + 1).ToString("00"));
        progressText.text = "ОСКОЛКИ  " + Mathf.Clamp(shards, 0, 3) + " / 3";
        taskTitle.text = entry.title; taskBody.text = entry.objective;
        taskIcon.sprite = detailIcon.sprite = icon;
        taskIcon.color = Color.white; detailIcon.color = revealed ? Color.white : Color.black;
        questionIcon.sprite = catalog.questionMark; questionIcon.gameObject.SetActive(entry.HasDetail && !revealed);
        detailTitle.text = !entry.HasDetail ? "Всё идёт по плану" : revealed ? "Подробная подсказка" : "Нужна помощь?";
        detailBody.text = !entry.HasDetail ? "Дождитесь завершения процесса.\nСледующая задача появится автоматически."
            : revealed ? entry.detailed : "Откройте подробную подсказку\nдля текущего этапа.";
        if (entry.stage == HintStage.Completed) detailBody.text = "Результат прохождения появится перед вами.";
        detailBody.color = revealed ? ink : muted;
        detailStatus.text = !entry.HasDetail ? "ПОДСКАЗКА НЕ ТРЕБУЕТСЯ" : revealed ? "ОТКРЫТО ДЛЯ ЭТОГО ЭТАПА" : "СКРЫТО ДО ПОДТВЕРЖДЕНИЯ";
        detailStatus.color = revealed ? ink : muted;
        detailIcon.gameObject.SetActive(entry.HasDetail);
        openButton.gameObject.SetActive(entry.HasDetail && !revealed);
        openButton.interactable = !pending;
        // Panel decoration stays authored in the scene. Sector color belongs only to icons/progress marks.
        footerText.text = "Задача обновляется по вашему прогрессу";
        countText.text = "Подробных подсказок: " + count;
        for (int i = 0; i < progressMarks.Length; i++) if (progressMarks[i]) progressMarks[i].color = i < shards ? catalog.Accent(i) : pendingMark;
        confirmStage.text = entry.title;
        confirmationPanel.SetActive(pending);
        yesButton.interactable = noButton.interactable = pending;
    }

#if UNITY_EDITOR
    // Preview changes only the presentation, never puzzle state or the run ledger. Excluded from player builds.
    public void EditorPreview(HintStage stage, int state, int count = 0)
    {
        var entry = catalog.Find(stage); if (entry == null) return;
        Render(entry, state == 2, state == 1, count, entry.theme);
        screenGroup.alpha = 1; screenGroup.blocksRaycasts = screenGroup.interactable = true;
        shownStage = (HintStage)(-1);
    }
#endif
}
