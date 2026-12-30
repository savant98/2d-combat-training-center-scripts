using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;

/// <summary>상호작용용 투사 화면과 전투 중 화면 좌상단에 표시하는 분석 결과를 분리한다.</summary>
public sealed class SelfTrainingAnalyzerUI : MonoBehaviour, IUIInputReceiver, IInteractable
{
    private static readonly int[] ShieldValues = { 10, 100, 300, 500 };
    [SerializeField] private SelfTrainingController controller;
    [SerializeField] private CanvasGroup boardGroup;
    [SerializeField] private RectTransform boardPresentation;
    [SerializeField] private TitlePanelMotion boardMotion;
    [SerializeField] private UnityEngine.UI.Graphic[] choiceFocus = Array.Empty<UnityEngine.UI.Graphic>();
    [SerializeField] private UnityEngine.UI.Graphic[] settingMarks = Array.Empty<UnityEngine.UI.Graphic>();
    [SerializeField] private TextMeshProUGUI shieldStateText, sourceCountText;
    [SerializeField] private TextMeshProUGUI stateText, totalText, currentDpsText, maximumText, summaryText;
    [SerializeField] private TextMeshProUGUI dpsCaption;
    [SerializeField] private TextMeshProUGUI startLabel, hintText, emptyText;
    [SerializeField] private UnityEngine.UI.Image timeFill;
    [SerializeField] private UnityEngine.UI.Selectable[] choices = Array.Empty<UnityEngine.UI.Selectable>();
    [SerializeField] private UnityEngine.UI.Toggle shieldToggle;
    [SerializeField] private UnityEngine.UI.Toggle attackToggle;
    [SerializeField] private TextMeshProUGUI attackStateText;
    [SerializeField] private UnityEngine.UI.Slider radiusSlider, warningSlider, periodSlider;
    [SerializeField] private TextMeshProUGUI radiusText, warningText, periodText;
    private const int AttackChoice = 11;
    private const int FirstAdjustment = AttackChoice + 1;
    [SerializeField] private RectTransform sourceContent;
    [SerializeField] private SelfTrainingDamageRowUI sourceTemplate;
    [SerializeField] private UnityEngine.UI.ScrollRect sourceScroll;
    [SerializeField] private CanvasGroup countdownGroup, timerGroup, completionGroup;
    [SerializeField] private TextMeshProUGUI countdownText, timerText;
    [SerializeField] private UnityEngine.UI.Image countdownFill, timerFill;
    [SerializeField] private TextMeshProUGUI hudTotalText, hudDpsText, hudMaximumText, hudSummaryText, hudEmptyText;
    [SerializeField] private RectTransform hudSourceContent;
    [SerializeField] private SelfTrainingDamageRowUI hudSourceTemplate;
    [SerializeField] private UnityEngine.UI.ScrollRect hudSourceScroll;
    [SerializeField] private CanvasGroup interactionPrompt;
    [SerializeField] private RectTransform interactionPromptRect;
    [SerializeField] private Transform interactionAnchor;
    [SerializeField] private TextMeshProUGUI hudScrollHint;
    [SerializeField] private CanvasGroup projectionGroup;
    [SerializeField] private FeedbackDataSO moveFeedback, confirmFeedback;
    [SerializeField] private FeedbackDataSO countdownFeedback;
    [SerializeField] private AudioClip completionClip;
    private const float CompletionNoticeSeconds = 1.6f;
    private readonly List<SelfTrainingDamageRowUI> rows = new List<SelfTrainingDamageRowUI>();
    private readonly List<SelfTrainingDamageRowUI> hudRows = new List<SelfTrainingDamageRowUI>();
    private readonly List<UnityEngine.Events.UnityAction> handlers = new List<UnityEngine.Events.UnityAction>();
    private static readonly Color Configured = Color.Lerp(TrainingBoardStyle.SlotFill, TrainingBoardStyle.LineDim, .7f);
    private int focusedChoice = -1;
    private bool controlsOpen, listenersReady;
    private int selection, previousCount = -1, previousHudCount = -1;
    private SelfTrainingPhase previousPhase;
    private float lastRefresh;
    private int lastCountdownNumber;
    private float completionNoticeUntil;
    private SelfTrainingPhase overlayPhase;
    private bool playerNearby;
    private Canvas promptCanvas;
    private RectTransform boardCanvas;
    private Vector3 boardOrigin, boardScale;
    private int scrollDirection;
    private float nextScrollAt;
    private PlayerController interactingPlayer;
    public bool IsActive => controlsOpen && isActiveAndEnabled && controller != null;
    public bool IsOpen => controlsOpen;
    public int SelectedChoiceIndex => selection;
    public SelfTrainingController Controller => controller;
    private bool CanNavigate => IsActive && UIManager.Instance != null && !UIManager.Instance.IsUIInputBlocked
        && UIManager.Instance.IsCurrentInputTarget(this);
    private bool HasOtherInput => UIManager.Instance != null && (UIManager.Instance.IsUIInputBlocked
        || (UIManager.Instance.BlocksGameplayInput && !UIManager.Instance.IsCurrentInputTarget(this)));

    public void Bind(SelfTrainingController value) { controller = value; Refresh(); }

    private void Awake()
    {
        if (controller == null) controller = GetComponentInParent<SelfTrainingController>();
        if (boardGroup != null)
        {
            boardCanvas = (RectTransform)boardGroup.transform;
            boardOrigin = boardCanvas.localPosition;
            boardScale = boardCanvas.localScale;
        }
        for (int i = 0; i < choices.Length; i++)
        {
            int index = i;
            UnityEngine.Events.UnityAction handler = () => ClickChoice(index);
            handlers.Add(handler);
            if (choices[i] is UnityEngine.UI.Button button) button.onClick.AddListener(handler);
        }
        if (shieldToggle != null) shieldToggle.onValueChanged.AddListener(ChangeShield);
        if (attackToggle != null)
        {
            attackToggle.onValueChanged.AddListener(ChangeAttack);
            radiusSlider.onValueChanged.AddListener(ChangeTiming);
            warningSlider.onValueChanged.AddListener(ChangeTiming);
            periodSlider.onValueChanged.AddListener(ChangeTiming);
        }
        listenersReady = true;
        if (sourceTemplate != null) sourceTemplate.gameObject.SetActive(false);
        if (hudSourceTemplate != null) hudSourceTemplate.gameObject.SetActive(false);
        if (interactionPrompt != null)
        {
            promptCanvas = interactionPrompt.GetComponent<Canvas>();
            InputBindingHint.Bind(interactionPrompt.transform, "Prompt", "{Interact}  전투 분석기");
            // 근접 키 안내도 다른 상호작용 표지와 같은 키캡으로 현재 키를 보여 준다(2026-12-04 — 옛 ↑ Sprite 대신, 방향키는 화살표 도형).
            WorldInteractionBindingHint.Bind(interactionPrompt);
        }
        InputBindingHint.Bind(hintText, "{MenuDirections} 선택 · {Confirm} 확인 · {Cancel} 닫기 · 마우스 휠로 피해 내역 탐색");
    }

    private void OnEnable()
    {
        controlsOpen = false;
        SetNearby(false);
        previousCount = previousHudCount = -1;
        scrollDirection = 0;
        Canvas.willRenderCanvases += UpdateInteractionPrompt;
        SetBoardVisibility(false, true);
        SetOverlay(countdownGroup, false);
        SetOverlay(timerGroup, false);
        ResetAnnouncement();
        Refresh();
    }

    private void Update()
    {
        if (controller == null) return;
        if (boardMotion != null) boardMotion.Advance(Time.unscaledDeltaTime);
        bool available = controlsOpen && !HasOtherInput && (boardMotion == null || boardMotion.IsReady);
        if (boardGroup != null)
        {
            boardGroup.interactable = available;
            boardGroup.blocksRaycasts = available;
        }
        if (projectionGroup != null) projectionGroup.alpha = boardGroup != null ? boardGroup.alpha : 0f;
        UpdateOverlays();
        ScrollHudWithKeyboard();
        if (Time.unscaledTime - lastRefresh < .05f && previousPhase == controller.Phase) return;
        Refresh();
    }

    public bool CanInteract(PlayerController player) => isActiveAndEnabled && controller != null && playerNearby && !HasOtherInput;
    public void Interact(PlayerController player) { interactingPlayer = player; OpenControls(); }
    public void CancelInteract(PlayerController player) { CloseControls(); }

    public void OpenControls()
    {
        if (!isActiveAndEnabled || controller == null || controlsOpen || HasOtherInput || UIManager.Instance == null) return;
        controlsOpen = true;
        selection = 0;
        UIManager.Instance.PushInputTarget(this, UIInputLayer.Gameplay);
        SetBoardVisibility(true);
        UpdateOverlays();
        Play(confirmFeedback);
        Refresh();
    }

    public void CloseControls()
    {
        bool wasOpen = controlsOpen;
        controlsOpen = false;
        SetBoardVisibility(false);
        if (controller != null) UpdateOverlays();
        if (UIManager.Instance != null) UIManager.Instance.RemoveInputTarget(this);
        var player = interactingPlayer;
        interactingPlayer = null;
        if (wasOpen && player != null && player.AbilityManager != null && player.AbilityManager.InteractAbility != null)
            player.AbilityManager.InteractAbility.Interrupt();
        Refresh();
    }

    public void OnMove(Vector2 direction)
    {
        if (!CanNavigate || (boardMotion != null && !boardMotion.IsReady)) return;
        int next = FindClosestChoice(selection, direction);
        if (next == selection) return;
        selection = next;
        Play(moveFeedback);
        Refresh();
    }

    public int FindClosestChoice(int fromIndex, Vector2 direction)
    {
        if (fromIndex < 0 || fromIndex >= choices.Length || choices[fromIndex] == null || direction.sqrMagnitude < .1f)
            return fromIndex;
        direction = Mathf.Abs(direction.x) > Mathf.Abs(direction.y) ? new Vector2(Mathf.Sign(direction.x), 0f) : new Vector2(0f, Mathf.Sign(direction.y));
        var reference = boardPresentation != null ? boardPresentation : transform;
        Rect originBounds = ChoiceBounds(choices[fromIndex], reference);
        Vector2 origin = originBounds.center;
        int next = fromIndex;
        float closest = float.PositiveInfinity;
        bool foundAligned = false;
        for (int i = 0; i < choices.Length; i++)
        {
            if (i == fromIndex || choices[i] == null || !choices[i].IsActive() || !choices[i].IsInteractable()) continue;
            Rect candidate = ChoiceBounds(choices[i], reference);
            Vector2 difference = candidate.center - origin;
            if (Vector2.Dot(difference, direction) <= .01f) continue;
            // 넓은 버튼의 옆으로 이동할 때 위쪽 대각선 항목에 먼저 끌려가지 않게 같은 행·열을 우선한다.
            bool aligned = Mathf.Abs(direction.x) > .5f
                ? Mathf.Min(originBounds.yMax, candidate.yMax) > Mathf.Max(originBounds.yMin, candidate.yMin)
                : Mathf.Min(originBounds.xMax, candidate.xMax) > Mathf.Max(originBounds.xMin, candidate.xMin);
            if (foundAligned && !aligned) continue;
            if (aligned && !foundAligned) { foundAligned = true; closest = float.PositiveInfinity; }
            if (difference.sqrMagnitude >= closest) continue;
            closest = difference.sqrMagnitude;
            next = i;
        }
        return next;
    }

    private static Rect ChoiceBounds(UnityEngine.UI.Selectable choice, Transform reference)
    {
        var rect = (RectTransform)choice.transform;
        var corners = new Vector3[4]; rect.GetWorldCorners(corners);
        Vector2 min = reference.InverseTransformPoint(corners[0]), max = min;
        for (int i = 1; i < corners.Length; i++)
        {
            Vector2 point = reference.InverseTransformPoint(corners[i]);
            min = Vector2.Min(min, point); max = Vector2.Max(max, point);
        }
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    public void HoverChoice(int index)
    {
        if (!CanNavigate || (boardMotion != null && !boardMotion.IsReady) || index == selection
            || index < 0 || index >= choices.Length || choices[index] == null || !choices[index].IsInteractable()) return;
        selection = index;
        Play(moveFeedback);
        RefreshChoiceFocus();
    }

    public void OnConfirm() { if (CanNavigate) ClickChoice(selection); }
    public void OnCancel() { if (CanNavigate) CloseControls(); }

    public void ClickChoice(int index)
    {
        if (!CanNavigate || (boardMotion != null && !boardMotion.IsReady) || index < 0 || index >= choices.Length) return;
        if (choices[index] == null || !choices[index].interactable) return;
        selection = index;
        Play(confirmFeedback);
        if (index == 0)
        {
            if (controller.Phase == SelfTrainingPhase.Countdown || controller.Phase == SelfTrainingPhase.Measuring)
                controller.CancelAnalysis();
            else if (controller.StartAnalysis()) CloseControls();
        }
        else if (index >= 1 && index <= 3) controller.Configure(index, controller.UseShield, controller.ShieldCapacity);
        else if (index == 4) controller.Configure(controller.DummyCount, !controller.UseShield, controller.ShieldCapacity);
        else if (index >= 5 && index <= 8)
            controller.Configure(controller.DummyCount, controller.UseShield, ShieldValues[index - 5]);
        else if (index == 9) controller.ResetPractice();
        else if (index == 10) CloseControls();
        else if (index == AttackChoice) SetAttack(!controller.DummyAttack);
        else if (index >= FirstAdjustment)
        {
            int step = index - FirstAdjustment;
            var slider = step < 2 ? radiusSlider : step < 4 ? warningSlider : periodSlider;
            slider.value += (step % 2 == 0 ? -1 : 1);
        }
        Refresh();
    }

    private void ChangeAttack(bool value)
    {
        if (!CanNavigate || controller.IsAnalysisRunning) { Refresh(); return; }
        selection = AttackChoice;
        SetAttack(value);
        Play(confirmFeedback);
        Refresh();
    }

    // 슬라이더는 정수 눈금으로 움직인다. 마우스와 방향키로 같은 값을 고를 수 있다.
    private void ChangeTiming(float value)
    {
        if (CanNavigate && !controller.IsAnalysisRunning) SetAttack(controller.DummyAttack);
        Refresh();
    }

    private void SetAttack(bool enabled)
        => controller.ConfigureShock(enabled, radiusSlider.value * .5f,
            warningSlider.value * .1f, periodSlider.value * .5f);

    private void RefreshAttack(bool busy)
    {
        if (attackToggle == null) return;
        bool active = controller.DummyAttack;
        attackToggle.SetIsOnWithoutNotify(active);
        attackStateText.text = active ? "켜짐" : "꺼짐";
        radiusSlider.SetValueWithoutNotify(controller.ShockRadius * 2f);
        warningSlider.SetValueWithoutNotify(controller.WarningSeconds * 10f);
        periodSlider.SetValueWithoutNotify(controller.AttackPeriod * 2f);
        radiusSlider.interactable = warningSlider.interactable = periodSlider.interactable = active && !busy;
        radiusText.SetText("반경 {0:1}칸", controller.ShockRadius);
        warningText.SetText("예고 {0:1}초", controller.WarningSeconds);
        periodText.SetText("주기 {0:1}초", controller.AttackPeriod);
    }

    private void ChangeShield(bool value)
    {
        if (controller == null) return;
        if (!controlsOpen || HasOtherInput) { shieldToggle.SetIsOnWithoutNotify(controller.UseShield); return; }
        selection = 4;
        controller.Configure(controller.DummyCount, value, controller.ShieldCapacity);
        Play(confirmFeedback);
        Refresh();
    }

    private void Refresh()
    {
        if (controller == null) return;
        lastRefresh = Time.unscaledTime;
        bool busy = controller.Phase == SelfTrainingPhase.Countdown || controller.Phase == SelfTrainingPhase.Measuring;
        previousPhase = controller.Phase;
        var stats = controller.Statistics;
        if (stateText != null) stateText.text = !busy && !controller.TargetsReady ? "표적 준비 중" : controller.Phase == SelfTrainingPhase.Countdown ? "측정 준비"
            : controller.Phase == SelfTrainingPhase.Measuring ? "전투 분석 중" : controller.Phase == SelfTrainingPhase.Results ? "분석 완료" : "자유 훈련";
        if (totalText != null) totalText.text = Number(stats.TotalDamage);
        if (currentDpsText != null) currentDpsText.text = Number(controller.Phase == SelfTrainingPhase.Results ? stats.Dps : stats.CurrentDps);
        if (dpsCaption != null) dpsCaption.text = controller.Phase == SelfTrainingPhase.Results ? "분석 평균 DPS" : "최근 1초 DPS";
        if (maximumText != null) maximumText.text = Number(stats.MaximumHit);
        if (summaryText != null) summaryText.text = "측정 시간  " + Number(stats.Duration) + "초     최고 DPS  " + Number(stats.PeakDps) + "     적중  " + stats.HitCount + "회";
        if (startLabel != null) startLabel.text = busy ? "측정 취소" : controller.Phase == SelfTrainingPhase.Results ? "다시 분석 시작" : "전투 분석 시작";
        if (timeFill != null) timeFill.fillAmount = controller.Phase == SelfTrainingPhase.Measuring ? Mathf.Clamp01(controller.Elapsed / SelfTrainingController.MeasurementSeconds)
            : controller.Phase == SelfTrainingPhase.Results ? 1f : 0f;
        if (shieldToggle != null)
        {
            shieldToggle.SetIsOnWithoutNotify(controller.UseShield);
            if (shieldStateText != null) shieldStateText.text = controller.UseShield ? "켜짐" : "꺼짐";
            shieldToggle.interactable = !busy;
        }
        RefreshAttack(busy);
        for (int i = 0; i < choices.Length; i++)
        {
            if (choices[i] == null) continue;
            choices[i].interactable = i == 0 ? busy || controller.TargetsReady
                : i == 10 || (!busy && (i < FirstAdjustment || controller.DummyAttack));
            bool configured = i >= 1 && i <= 3 && controller.DummyCount == i
                || i == 4 && controller.UseShield
                || i == AttackChoice && controller.DummyAttack
                || i >= 5 && i <= 8 && controller.ShieldCapacity == ShieldValues[i - 5];
            if (choices[i].targetGraphic != null)
            {
                Color face = configured ? Configured : TrainingBoardStyle.SlotFill;
                if (controlsOpen && selection == i && (i >= choiceFocus.Length || choiceFocus[i] == null))
                    face = TrainingBoardStyle.LineDim;
                choices[i].targetGraphic.color = face;
            }
            if (i < settingMarks.Length && settingMarks[i] != null) settingMarks[i].enabled = configured;
        }
        RefreshChoiceFocus();
        UpdateRows();
        UpdateHudRows();
    }

    private void RefreshChoiceFocus()
    {
        int next = controlsOpen && selection >= 0 && selection < choices.Length && choices[selection] != null
            && choices[selection].interactable ? selection : -1;
        if (next == focusedChoice) return;
        SetChoiceFocus(focusedChoice, false);
        focusedChoice = next;
        SetChoiceFocus(next, true);
    }

    private void SetChoiceFocus(int index, bool focused)
    {
        if (index < 0 || index >= choiceFocus.Length || choiceFocus[index] == null) return;
        choiceFocus[index].color = focused ? Color.white : Color.clear;
        var rect = (RectTransform)choices[index].transform;
        float scale = focused ? TrainingBoardStyle.FocusScale : 1f;
        rect.DOKill();
        if (controlsOpen && isActiveAndEnabled) rect.DOScale(scale, .16f).SetEase(Ease.OutCubic).SetUpdate(true);
        else rect.localScale = Vector3.one * scale;
    }

    private void UpdateRows()
    {
        if (sourceTemplate == null || sourceContent == null) return;
        var sources = controller.Statistics.Sources;
        while (rows.Count < sources.Count)
        {
            var row = Instantiate(sourceTemplate, sourceContent);
            row.gameObject.name = "DamageSource" + rows.Count;
            rows.Add(row);
        }
        for (int i = 0; i < rows.Count; i++)
        {
            bool active = i < sources.Count;
            rows[i].gameObject.SetActive(active);
            if (active) rows[i].Show(sources[i]);
        }
        if (emptyText != null) emptyText.gameObject.SetActive(sources.Count == 0);
        if (previousCount != sources.Count)
        {
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(sourceContent);
            if (sources.Count == 0 && sourceScroll != null) sourceScroll.verticalNormalizedPosition = 1f;
            previousCount = sources.Count;
            if (sourceCountText != null) sourceCountText.text = $"{sources.Count}개 항목";
        }
    }

    private void UpdateHudRows()
    {
        if (hudSourceTemplate == null || hudSourceContent == null) return;
        var sources = controller.Statistics.Sources;
        while (hudRows.Count < sources.Count)
        {
            var row = Instantiate(hudSourceTemplate, hudSourceContent);
            row.gameObject.name = "HudDamageSource" + hudRows.Count;
            hudRows.Add(row);
        }
        for (int i = 0; i < hudRows.Count; i++)
        {
            bool active = i < sources.Count;
            hudRows[i].gameObject.SetActive(active);
            if (active) hudRows[i].Show(sources[i]);
        }
        if (hudEmptyText != null) hudEmptyText.gameObject.SetActive(sources.Count == 0);
        if (previousHudCount == sources.Count) return;
        UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(hudSourceContent);
        if (sources.Count == 0 && hudSourceScroll != null) hudSourceScroll.verticalNormalizedPosition = 1f;
        previousHudCount = sources.Count;
    }

    private void UpdateOverlays()
    {
        var phase = controller.Phase;
        bool overlaysVisible = !controlsOpen && !HasOtherInput;
        bool counting = phase == SelfTrainingPhase.Countdown;
        int number = counting ? Mathf.Max(1, Mathf.CeilToInt(controller.CountdownRemaining)) : 0;
        if (number > 0 && number != lastCountdownNumber) Play(countdownFeedback);
        lastCountdownNumber = number;

        if (phase == SelfTrainingPhase.Results && overlayPhase == SelfTrainingPhase.Measuring)
        {
            completionNoticeUntil = Time.unscaledTime + CompletionNoticeSeconds;
            if (completionClip != null && SoundManager.Instance != null)
                SoundManager.Instance.PlaySound(new SoundOptions { clip = completionClip, volume = .6f, spatialBlend = 0f }, transform.position);
        }
        overlayPhase = phase;

        bool showTimer = overlaysVisible && phase != SelfTrainingPhase.Free;
        SetOverlay(countdownGroup, overlaysVisible && counting);
        SetOverlay(completionGroup, overlaysVisible && phase == SelfTrainingPhase.Results && Time.unscaledTime < completionNoticeUntil);
        SetOverlay(timerGroup, showTimer, true);
        if (countdownText != null && counting)
        {
            string label = number.ToString();
            if (countdownText.text != label) countdownText.text = label;
        }
        if (countdownFill != null && counting)
            countdownFill.fillAmount = Mathf.Clamp01(controller.CountdownRemaining / SelfTrainingController.CountdownSeconds);
        if (timerText != null && showTimer)
            timerText.text = phase == SelfTrainingPhase.Results ? "전투 분석 완료" : counting ? "전투 분석 준비  " + number : "전투 분석  " + controller.Remaining.ToString("0.0") + " s";
        if (timerFill != null && showTimer)
            timerFill.fillAmount = phase == SelfTrainingPhase.Results ? 1f : counting ? 0f : Mathf.Clamp01(controller.Elapsed / SelfTrainingController.MeasurementSeconds);
        var stats = controller.Statistics;
        if (hudTotalText != null) hudTotalText.text = Number(stats.TotalDamage);
        if (hudDpsText != null) hudDpsText.text = Number(controller.Phase == SelfTrainingPhase.Results ? stats.Dps : stats.CurrentDps);
        if (hudMaximumText != null) hudMaximumText.text = Number(stats.MaximumHit);
        if (hudSummaryText != null) hudSummaryText.text = "평균 DPS " + Number(stats.Dps) + "  ·  최고 DPS " + Number(stats.PeakDps) + "  ·  적중 " + stats.HitCount;
    }

    private void ScrollHudWithKeyboard()
    {
        // 단말기 범위에서는 상호작용을 우선한다. 멀리서는 안내와 같은 키로 목록을 움직인다.
        if (controlsOpen || playerNearby || HasOtherInput || Time.timeScale <= 0f || controller.Phase == SelfTrainingPhase.Free
            || hudSourceScroll == null || hudSourceScroll.content == null || hudSourceScroll.viewport == null || InputManager.Instance == null)
        {
            scrollDirection = 0;
            return;
        }
        int direction = InputBindingDisplay.KeyboardButton("UI/Navigate", "up")?.isPressed == true ? 1
            : InputBindingDisplay.KeyboardButton("UI/Navigate", "down")?.isPressed == true ? -1 : 0;
        if (direction == 0) { scrollDirection = 0; return; }
        if (direction == scrollDirection && Time.unscaledTime < nextScrollAt) return;
        float distance = hudSourceScroll.content.rect.height - hudSourceScroll.viewport.rect.height;
        if (distance <= 0f) return;
        bool firstStep = direction != scrollDirection;
        scrollDirection = direction;
        nextScrollAt = Time.unscaledTime + (firstStep ? .28f : .07f);
        hudSourceScroll.velocity = Vector2.zero;
        hudSourceScroll.verticalNormalizedPosition = Mathf.Clamp01(hudSourceScroll.verticalNormalizedPosition + direction * 64f / distance);
    }

    // 카메라의 실제 확대율에 맞춰 분석기 전체와 입력 영역을 함께 조정한다.
    private void LateUpdate()
    {
        if (boardCanvas == null) return;
        if (!controlsOpen && boardGroup.alpha <= 0f)
        {
            RestoreBoardTransform();
            return;
        }
        var camera = Camera.main;
        if (camera == null || !camera.orthographic) return;
        var parent = boardCanvas.parent;
        Vector2 size = Vector3.Scale(boardCanvas.rect.size, Vector3.Scale(parent.lossyScale, boardScale));
        Vector2 view = new Vector2(camera.aspect, 1f) * (2f * camera.orthographicSize);
        float factor = Mathf.Min(1f, Mathf.Min(view.x * .94f / size.x, view.y * .804f / size.y));
        boardCanvas.localScale = boardScale * factor;
        Vector2 limit = (view * .96f - size * factor) * .5f;
        Vector3 anchor = parent.TransformPoint(boardOrigin);
        Vector3 center = camera.transform.position;
        anchor.x = Mathf.Clamp(anchor.x, center.x - limit.x, center.x + limit.x);
        anchor.y = Mathf.Clamp(anchor.y, center.y - limit.y, center.y + limit.y);
        boardCanvas.position = anchor;
    }

    private void RestoreBoardTransform()
    {
        if (boardCanvas == null || (boardCanvas.localScale == boardScale && boardCanvas.localPosition == boardOrigin)) return;
        boardCanvas.localScale = boardScale;
        boardCanvas.localPosition = boardOrigin;
    }

    private void UpdateInteractionPrompt()
    {
        if (interactionPrompt == null) return;
        interactionPrompt.interactable = interactionPrompt.blocksRaycasts = false;
        bool visible = isActiveAndEnabled && playerNearby && !controlsOpen && !HasOtherInput;
        var camera = visible ? Camera.main : null;
        if (camera == null || promptCanvas == null || interactionPromptRect == null || interactionAnchor == null)
        {
            interactionPrompt.alpha = 0f;
            return;
        }
        Vector3 screen = camera.WorldToScreenPoint(interactionAnchor.position);
        Vector2 margin = interactionPromptRect.rect.size * promptCanvas.scaleFactor * .5f;
        visible = screen.z > 0f && screen.x >= margin.x && screen.x <= Screen.width-margin.x
            && screen.y >= margin.y && screen.y <= Screen.height-margin.y;
        if (visible && RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)promptCanvas.transform, screen, null, out var point))
            interactionPromptRect.anchoredPosition = point;
        interactionPrompt.alpha = visible ? 1f : 0f;
    }

    private static void SetOverlay(CanvasGroup group, bool visible, bool scrollable = false)
    {
        if (group == null) return;
        group.alpha = visible ? 1f : 0f;
        group.interactable = group.blocksRaycasts = visible && scrollable;
    }
    private void SetBoardVisibility(bool visible, bool immediate = false)
    {
        if (boardMotion != null)
        {
            if (immediate) boardMotion.SnapHidden();
            else if (visible) boardMotion.Open();
            else boardMotion.Close();
        }
        else if (boardGroup != null) boardGroup.alpha = visible ? 1f : 0f;
        if (boardGroup != null) boardGroup.interactable = boardGroup.blocksRaycasts = false;
        if (immediate && projectionGroup != null) projectionGroup.alpha = 0f;
    }
    private void SetNearby(bool nearby)
    {
        playerNearby = nearby;
        InputBindingHint.Bind(hudScrollHint, nearby
            ? "{Interact} 단말기 조작 · 범위 밖에서는 {MenuVertical} 내역 스크롤"
            : "{MenuVertical} · 마우스 휠 · 스크롤바로 내역 보기");
    }
    private void OnTriggerEnter2D(Collider2D other) { if (other.GetComponent<PlayerController>() != null) SetNearby(true); }
    private void OnTriggerExit2D(Collider2D other) { if (other.GetComponent<PlayerController>() != null) SetNearby(false); }
    private void Play(FeedbackDataSO data) { if (data != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(data, transform); }
    private static string Number(float value) => value.ToString(value >= 10000f ? "N0" : "N1");
    private void ResetAnnouncement()
    {
        lastCountdownNumber = 0;
        completionNoticeUntil = 0f;
        overlayPhase = SelfTrainingPhase.Free;
        SetOverlay(completionGroup, false);
    }

    private void OnDisable()
    {
        Canvas.willRenderCanvases -= UpdateInteractionPrompt;
        scrollDirection = 0;
        CloseControls();
        SetBoardVisibility(false, true);
        RestoreBoardTransform();
        SetOverlay(countdownGroup, false);
        SetOverlay(timerGroup, false);
        ResetAnnouncement();
        if (interactionPrompt != null) interactionPrompt.alpha = 0f;
    }
    private void OnDestroy()
    {
        if (!listenersReady) return;
        for (int i = 0; i < choices.Length && i < handlers.Count; i++) if (choices[i] is UnityEngine.UI.Button button) button.onClick.RemoveListener(handlers[i]);
        if (shieldToggle != null) shieldToggle.onValueChanged.RemoveListener(ChangeShield);
        if (attackToggle != null)
        {
            attackToggle.onValueChanged.RemoveListener(ChangeAttack);
            radiusSlider.onValueChanged.RemoveListener(ChangeTiming);
            warningSlider.onValueChanged.RemoveListener(ChangeTiming);
            periodSlider.onValueChanged.RemoveListener(ChangeTiming);
        }
    }
}
