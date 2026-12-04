using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Lobby '훈련전 점검표' 홀로그램 메뉴 컨트롤러(2026-12-05).
/// - TrainingMenu / UpgradeMenu와 동일한 외곽 홀로그램 섀시·투사 빔·TitlePanelMotion·가상 카메라 줌을 사용한다.
/// - 중앙 점검표 영역은 훈련용 단말기 메일함의 고지서처럼 밝은 문서 바탕 위에 어두운 글씨를 쓰되,
///   UI/ChecklistHologramSheet 셰이더 머티리얼로 반투명 홀로그램 주사선·광선 훑기·외곽 발광을 입힌다.
/// - 각 기능 분류별 순차 잠금 해제: 최상단 항목부터 잠금을 해제해야 바로 아래 항목이 목록에 나타나며 해금할 수 있다.
/// - Hades의 밤의 거울 방식: 훈련 메달로 항목을 영구 잠금 해제 → 훈련 메달 투입으로 체크박스 활성화 → 체크 해제 시 투입 메달 전액 환불.
/// - LobbyStation과 IUIInputReceiver · ILobbyStationActivity · ILobbyStationUnlockActivity로 연동한다.
/// </summary>
[DisallowMultipleComponent]
public sealed class PreTrainingChecklistMenu : MonoBehaviour, IUIInputReceiver, ILobbyStationActivity, ILobbyStationUnlockActivity
{
    private static readonly int ClockId = Shader.PropertyToID("_Clock");
    private static readonly int PulseId = Shader.PropertyToID("_Pulse");

    [Header("Catalog")]
    [SerializeField, Tooltip("비워 두면 Resources/Training/PreTrainingChecklistCatalog를 불러온다")]
    private PreTrainingChecklistCatalogSO catalog;

    [Header("Board & Camera")]
    [SerializeField] private CinemachineCamera virtualCamera;
    [SerializeField] private TitlePanelMotion boardMotion;
    [SerializeField] private Transform boardRoot;
    [SerializeField] private RectTransform boardSurface;

    [Header("Unlock Ceremony")]
    [SerializeField] private ChecklistUnlockOverlay unlockOverlay;

    [Header("Hologram Sheet")]
    [SerializeField] private Image hologramSheetImage;
    [SerializeField] private ScrollRect listScroll;
    [SerializeField] private ChecklistRowView[] rows = Array.Empty<ChecklistRowView>();
    [SerializeField] private RectTransform[] categoryDividers = Array.Empty<RectTransform>();
    [SerializeField] private TextMeshProUGUI[] categoryCountTexts = Array.Empty<TextMeshProUGUI>();
    [SerializeField] private RectTransform scrollDownIndicator;
    [SerializeField] private RectTransform scrollUpIndicator;
    [SerializeField] private UnityEngine.UI.Button scrollDownButton;
    [SerializeField] private UnityEngine.UI.Button scrollUpButton;

    [Header("Header Wallet")]
    [SerializeField] private Image medalIconImage;
    [SerializeField] private TextMeshProUGUI medalNameText;
    [SerializeField] private TextMeshProUGUI medalCountText;
    [SerializeField] private TextMeshProUGUI medalDeltaText;
    [SerializeField] private TextMeshProUGUI activeSummaryText;

    [Header("Detail Panel")]
    [SerializeField] private CanvasGroup detailContentGroup;
    [SerializeField] private RectTransform detailContentRect;
    [SerializeField] private TextMeshProUGUI detailCategoryText;
    [SerializeField] private TextMeshProUGUI detailStateBadgeText;
    [SerializeField] private Image detailStateBadgeBg;
    [SerializeField] private TextMeshProUGUI detailTitleText;
    [SerializeField] private TextMeshProUGUI detailDescriptionText;
    [SerializeField] private Image detailCostMedalIcon;
    [SerializeField] private TextMeshProUGUI metricPrimaryText;
    [SerializeField] private TextMeshProUGUI metricSecondaryText;
    [SerializeField] private TextMeshProUGUI metricResultText;
    [SerializeField] private UnityEngine.UI.Button primaryActionButton;
    [SerializeField] private Image primaryActionBg;
    [SerializeField] private TrainingHologramGraphic primaryActionFrame;
    [SerializeField] private TextMeshProUGUI primaryActionLabel;
    [SerializeField] private UnityEngine.UI.Button uncheckAllButton;
    [SerializeField] private TextMeshProUGUI uncheckAllLabel;
    [SerializeField] private UnityEngine.UI.Button closeButton;
    [SerializeField] private CanvasGroup toastGroup;
    [SerializeField] private TextMeshProUGUI toastText;
    [SerializeField] private TextMeshProUGUI footerHintText;

    [Header("Feedbacks")]
    [SerializeField] private FeedbackDataSO openFeedback;
    [SerializeField] private FeedbackDataSO moveFeedback;
    [SerializeField] private FeedbackDataSO confirmFeedback;
    [SerializeField] private FeedbackDataSO cancelFeedback;
    [SerializeField] private FeedbackDataSO unlockLatchFeedback;
    [SerializeField] private FeedbackDataSO unlockCompleteFeedback;
    [SerializeField] private FeedbackDataSO checkOnFeedback;
    [SerializeField] private FeedbackDataSO checkOffFeedback;
    [SerializeField] private FeedbackDataSO failFeedback;

    /// <summary>체크박스 ON/OFF 등 작업이 일어날 때 LobbyStation이 구독한다.</summary>
    public event Action Performed;

    /// <summary>잠금 해제가 일어날 때 LobbyStation이 구독한다.</summary>
    public event Action UnlockPerformed;

    public bool IsActive { get; private set; }
    public bool IsReady => IsActive && !closing && (boardMotion == null || boardMotion.IsReady);
    public bool IsUnlocking => unlockRoutine != null;
    public ChecklistUnlockOverlay UnlockOverlay => unlockOverlay;
    public int SelectedIndex => selectedIndex;
    public int RowCount => rows != null ? rows.Length : 0;

    private PreTrainingChecklistCatalogSO Catalog => catalog != null ? catalog : PreTrainingChecklistCatalogSO.Load();

    private bool closing;
    private bool bound;
    private int selectedIndex;
    private int displayedMedals;
    private float sheetPulse;
    private float fittedAspect;

    private Vector3 authoredBoardScale = Vector3.one;
    private Vector3 authoredBoardPosition;
    private bool boardCached;
    private Vector2 detailContentHome;
    private bool detailHomeCached;
    private Vector2 scrollDownHome;
    private Vector2 scrollUpHome;
    private bool scrollHomesCached;

    private bool[] revealedState = Array.Empty<bool>();
    private readonly List<int> visibleIndices = new List<int>(16);

    private Material sheetMaterialInstance;
    private Material sheetOriginalMaterial;
    private Coroutine waitingForCamera;
    private Coroutine unlockRoutine;
    private bool ownsUnlockInputBlock;
    private int unlockingIndex = -1;
    private Action engagedHandler;
    private Tween medalCountTween;
    private Sequence medalDeltaSequence;
    private Sequence detailSlideSequence;
    private Sequence toastSequence;

    private bool CanReceiveInput => IsActive && !closing && !IsUnlocking && isActiveAndEnabled
        && (boardMotion == null || boardMotion.IsReady)
        && UIManager.Instance != null && !UIManager.Instance.IsUIInputBlocked
        && UIManager.Instance.IsCurrentInputTarget(this);

    private void Awake()
    {
        boardMotion?.UseFacilityTiming();
        CacheLayout();
        BindButtons();
        InputBindingHint.Bind(footerHintText, "{MenuDirections} 항목 이동   ·   {Confirm} 잠금해제 / 체크   ·   {Cancel} 닫기   ·   휠 스크롤");
        if (toastGroup != null) toastGroup.alpha = 0f;
        if (medalDeltaText != null) medalDeltaText.alpha = 0f;
        if (unlockOverlay != null) unlockOverlay.CompleteImmediately();
    }

    private void CacheLayout()
    {
        if (!boardCached && boardRoot != null)
        {
            authoredBoardScale = boardRoot.localScale;
            authoredBoardPosition = boardRoot.localPosition;
            boardCached = true;
        }
        if (!detailHomeCached && detailContentRect != null)
        {
            detailContentHome = detailContentRect.anchoredPosition;
            detailHomeCached = true;
        }
        if (!scrollHomesCached)
        {
            if (scrollDownIndicator != null) scrollDownHome = scrollDownIndicator.anchoredPosition;
            if (scrollUpIndicator != null) scrollUpHome = scrollUpIndicator.anchoredPosition;
            scrollHomesCached = true;
        }
    }

    private void BindButtons()
    {
        if (bound) return;
        bound = true;

        if (primaryActionButton != null)
            primaryActionButton.onClick.AddListener(HandlePrimaryActionClick);
        if (uncheckAllButton != null)
            uncheckAllButton.onClick.AddListener(HandleUncheckAllClick);
        if (closeButton != null)
            closeButton.onClick.AddListener(HandleCloseButtonClick);
        if (scrollDownButton != null)
            scrollDownButton.onClick.AddListener(() => ScrollBy(-0.30f));
        if (scrollUpButton != null)
            scrollUpButton.onClick.AddListener(() => ScrollBy(0.30f));
    }

    private void EnsureSheetMaterialInstance()
    {
        if (hologramSheetImage == null || sheetMaterialInstance != null) return;
        sheetOriginalMaterial = hologramSheetImage.material;
        if (sheetOriginalMaterial != null && sheetOriginalMaterial.HasProperty(ClockId))
        {
            sheetMaterialInstance = new Material(sheetOriginalMaterial)
            {
                name = sheetOriginalMaterial.name + " (Runtime)",
                hideFlags = HideFlags.DontSave
            };
            hologramSheetImage.material = sheetMaterialInstance;
        }
    }

    private void ReleaseSheetMaterialInstance()
    {
        if (sheetMaterialInstance == null) return;
        if (hologramSheetImage != null && hologramSheetImage.material == sheetMaterialInstance)
            hologramSheetImage.material = sheetOriginalMaterial;
        var copy = sheetMaterialInstance;
        sheetMaterialInstance = null;
        if (Application.isPlaying) Destroy(copy);
        else DestroyImmediate(copy);
    }

    public void OpenMenu()
    {
        if (IsActive || closing) return;

        CacheLayout();
        EnsureSheetMaterialInstance();
        BindRowsFromCatalog();
        if (unlockOverlay != null) unlockOverlay.CompleteImmediately();

        IsActive = true;
        closing = false;

        SizeBoardToViewport();
        CinemachineCore.GetBlendOverride += BlendToMenu;
        if (virtualCamera != null) virtualCamera.Priority = 999;
        if (UIManager.Instance != null)
        {
            UIManager.Instance.HUDVisible(false);
            UIManager.Instance.SetInputTarget(this, UIInputLayer.Gameplay);
        }

        ApplyMedalVisuals();
        displayedMedals = DataManager.Instance.TrainingMedals;
        UpdateWalletTextImmediate();

        // 초기 노출 상태를 계산하고 첫 표시 항목을 선택한다.
        RefreshAllRows(instant: true);
        selectedIndex = FirstVisibleIndex();
        RefreshAllRows(instant: true);
        RefreshDetailPanel(animate: false);

        if (listScroll != null && listScroll.content != null)
        {
            listScroll.StopMovement();
            LayoutRebuilder.ForceRebuildLayoutImmediate(listScroll.content);
            var pos = listScroll.content.anchoredPosition;
            pos.y = 0f;
            listScroll.content.anchoredPosition = pos;
            listScroll.verticalNormalizedPosition = 1f;
        }

        if (boardMotion != null)
        {
            boardMotion.Open();
            waitingForCamera = StartCoroutine(FitAfterCameraBlend());
        }

        TriggerSheetPulse(0.95f);
        PlayFeedback(openFeedback);
    }

    public void CloseMenu()
    {
        if (!IsActive || closing) return;
        closing = true;
        StopWaitingForCamera();
        CancelUnlockSequence();

        PlayFeedback(cancelFeedback);
        if (GameManager.Instance != null && GameManager.Instance.Player != null)
            GameManager.Instance.Player.AbilityManager.InterruptAllAbilities();

        if (boardMotion != null) boardMotion.Close(FinishClose);
        else FinishClose();
    }

    private void FinishClose()
    {
        closing = false;
        CinemachineCore.GetBlendOverride -= BlendToMenu;

        if (virtualCamera != null) virtualCamera.Priority = -1;
        if (boardRoot != null && boardCached) boardRoot.localPosition = authoredBoardPosition;
        if (IsActive)
        {
            IsActive = false;
            if (UIManager.Instance != null)
            {
                UIManager.Instance.ClearInputTarget(this);
                UIManager.Instance.HUDVisible(true);
            }
        }
    }

    private void BindRowsFromCatalog()
    {
        var source = Catalog;
        if (source == null || rows == null) return;
        Sprite icon = PreTrainingChecklistCatalogSO.MedalIcon;
        if (revealedState.Length != rows.Length)
            revealedState = new bool[rows.Length];

        for (int i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            if (row == null) continue;
            var entry = source.GetEntry(i);
            if (entry == null)
            {
                row.gameObject.SetActive(false);
                continue;
            }
            row.Bind(i, entry, (i & 1) == 1, icon, HandleRowHover, HandleRowBodyClick, HandleRowCheckboxClick);
        }
    }

    private void Update()
    {
        if (!IsActive && !closing) return;

        if (sheetMaterialInstance != null)
        {
            sheetMaterialInstance.SetFloat(ClockId, Time.unscaledTime);
            if (sheetPulse > 0f)
            {
                sheetPulse = Mathf.MoveTowards(sheetPulse, 0f, Time.unscaledDeltaTime * 2.2f);
                sheetMaterialInstance.SetFloat(PulseId, sheetPulse);
            }
        }

        UpdateScrollIndicators();
    }

    private void LateUpdate()
    {
        if (!IsReady) return;
        var cam = Camera.main;
        if (cam != null && !Mathf.Approximately(fittedAspect, cam.aspect))
            SizeBoardToViewport(true);
    }

    // ---- IUIInputReceiver ----

    public void OnMove(Vector2 direction)
    {
        if (!CanReceiveInput) return;
        CollectVisibleIndices();
        if (visibleIndices.Count <= 0) return;

        int step = 0;
        if (direction.y > 0.5f || direction.x < -0.5f) step = -1;
        else if (direction.y < -0.5f || direction.x > 0.5f) step = 1;
        if (step == 0) return;

        int pos = visibleIndices.IndexOf(selectedIndex);
        if (pos < 0) pos = 0;
        int nextPos = Mathf.Clamp(pos + step, 0, visibleIndices.Count - 1);
        int nextRow = visibleIndices[nextPos];
        if (nextRow != selectedIndex)
            SelectIndex(nextRow, playSound: true, ensureVisible: true);
    }

    public void OnConfirm()
    {
        if (!CanReceiveInput) return;
        ExecutePrimaryAction(selectedIndex);
    }

    public void OnCancel()
    {
        if (!CanReceiveInput) return;
        CloseMenu();
    }

    // ---- Pointer & Button Handlers ----

    private void HandleRowHover(int index)
    {
        if (!CanReceiveInput || !IsRowVisible(index)) return;
        if (index != selectedIndex)
            SelectIndex(index, playSound: true, ensureVisible: false);
    }

    private void HandleRowBodyClick(int index)
    {
        if (!CanReceiveInput || !IsRowVisible(index)) return;
        if (index != selectedIndex)
        {
            SelectIndex(index, playSound: true, ensureVisible: false);
            return;
        }
        ExecutePrimaryAction(index);
    }

    private void HandleRowCheckboxClick(int index)
    {
        if (!CanReceiveInput || !IsRowVisible(index)) return;
        if (index != selectedIndex)
            SelectIndex(index, playSound: false, ensureVisible: false);
        ExecutePrimaryAction(index);
    }

    private void HandlePrimaryActionClick()
    {
        if (!CanReceiveInput) return;
        ExecutePrimaryAction(selectedIndex);
    }

    private void HandleUncheckAllClick()
    {
        if (!CanReceiveInput) return;
        var source = Catalog;
        if (source == null) return;

        var data = DataManager.Instance;
        var previouslyChecked = new List<int>();
        for (int i = 0; i < source.Count && i < rows.Length; i++)
        {
            var entry = source.GetEntry(i);
            if (entry != null && data.IsChecklistChecked(entry.id))
                previouslyChecked.Add(i);
        }

        int refund = data.UncheckAllChecklistItems(source);
        if (refund <= 0)
        {
            PlayFeedback(failFeedback);
            ShowToast("해제할 체크 항목이 없습니다.", isWarning: true);
            return;
        }

        PlayFeedback(checkOffFeedback != null ? checkOffFeedback : cancelFeedback);
        Performed?.Invoke();
        TriggerSheetPulse(0.75f);

        foreach (int idx in previouslyChecked)
            if (idx >= 0 && idx < rows.Length && rows[idx] != null)
                rows[idx].PlayCheckAnimation(false);

        AnimateMedalChange(data.TrainingMedals, +refund);
        RefreshAllRows(instant: false);
        RefreshDetailPanel(animate: false);
        ShowToast($"전체 체크 해제  ·  {PreTrainingChecklistCatalogSO.MedalName} +{refund:N0}개 환불", isWarning: false);
    }

    private void HandleCloseButtonClick()
    {
        if (!CanReceiveInput) return;
        CloseMenu();
    }

    // ---- Core Checklist Actions (Sequential Unlock / Check / Uncheck-Refund) ----

    public bool ExecutePrimaryAction(int index)
    {
        if (IsUnlocking) return false;
        var source = Catalog;
        var entry = source != null ? source.GetEntry(index) : null;
        if (entry == null) return false;

        var data = DataManager.Instance;
        if (!source.IsItemRevealed(entry.id, data))
            return false;

        var row = index >= 0 && index < rows.Length ? rows[index] : null;
        bool unlocked = data.IsChecklistUnlocked(entry.id);

        if (!unlocked)
        {
            if (!data.TryUnlockChecklistItem(entry.id, entry.unlockCost))
            {
                PlayFeedback(failFeedback);
                row?.PlayFailShake();
                PunchActionButtonFail();
                ShowToast($"{PreTrainingChecklistCatalogSO.MedalName}이 부족합니다 (필요 {entry.unlockCost:N0}개 / 보유 {data.TrainingMedals:N0}개)", isWarning: true);
                return false;
            }

            AnimateMedalChange(data.TrainingMedals, -entry.unlockCost);
            if (unlockOverlay != null && gameObject.activeInHierarchy)
            {
                unlockRoutine = StartCoroutine(UnlockSequence(index, entry));
            }
            else
            {
                PlayFeedback(unlockLatchFeedback != null ? unlockLatchFeedback : confirmFeedback);
                PlayFeedback(unlockCompleteFeedback);
                RaiseUnlockPerformed();
                TriggerSheetPulse(0.95f);
                row?.PlayUnlockAnimation();
                RefreshAllRows(instant: false);
                RefreshDetailPanel(animate: true);
                EnsureSelectedVisible();
                ShowToast($"[{entry.displayName}] 잠금 해제 완료  ·  이제 체크하여 활성화할 수 있습니다.", isWarning: false);
            }
            return true;
        }

        if (!data.TryToggleChecklistItem(entry.id, entry.equipCost, out bool isNowChecked))
        {
            PlayFeedback(failFeedback);
            row?.PlayFailShake();
            PunchActionButtonFail();
            ShowToast($"{PreTrainingChecklistCatalogSO.MedalName}이 부족합니다 (필요 {entry.equipCost:N0}개 / 보유 {data.TrainingMedals:N0}개)", isWarning: true);
            return false;
        }

        if (isNowChecked)
        {
            PlayFeedback(checkOnFeedback != null ? checkOnFeedback : confirmFeedback);
            ShowToast($"[{entry.displayName}] 점검 체크 완료  ·  {PreTrainingChecklistCatalogSO.MedalName} -{entry.equipCost:N0}개 투입", isWarning: false);
        }
        else
        {
            PlayFeedback(checkOffFeedback != null ? checkOffFeedback : cancelFeedback);
            ShowToast($"[{entry.displayName}] 체크 해제  ·  {PreTrainingChecklistCatalogSO.MedalName} +{entry.equipCost:N0}개 환불", isWarning: false);
        }

        Performed?.Invoke();
        TriggerSheetPulse(0.60f);
        row?.PlayCheckAnimation(isNowChecked);
        AnimateMedalChange(data.TrainingMedals, isNowChecked ? -entry.equipCost : +entry.equipCost);
        RefreshAllRows(instant: false);
        RefreshDetailPanel(animate: false);
        return true;
    }

    public void SelectIndex(int index, bool playSound, bool ensureVisible)
    {
        if (!IsRowVisible(index)) return;
        int prev = selectedIndex;
        selectedIndex = index;

        if (prev >= 0 && prev < rows.Length && rows[prev] != null && prev != selectedIndex)
            rows[prev].SetSelected(false);
        if (selectedIndex >= 0 && selectedIndex < rows.Length && rows[selectedIndex] != null)
            rows[selectedIndex].SetSelected(true);

        if (playSound && prev != selectedIndex)
            PlayFeedback(moveFeedback);

        RefreshDetailPanel(animate: prev != selectedIndex);
        if (ensureVisible) EnsureSelectedVisible();
    }

    /// <summary>현재 화면에 노출된(상위 항목이 해금되어 표시된) 점검 항목 수.</summary>
    public int VisibleRowCount()
    {
        CollectVisibleIndices();
        return visibleIndices.Count;
    }

    // ---- Visual Refresh ----

    private void RefreshAllRows(bool instant)
    {
        var source = Catalog;
        if (source == null || rows == null) return;
        var data = DataManager.Instance;
        int medals = data.TrainingMedals;

        if (revealedState.Length != rows.Length)
            revealedState = new bool[rows.Length];

        int[] catChecked = new int[3];
        int[] catTotal = new int[3];
        int totalChecked = 0;
        var newlyRevealed = new List<int>();
        bool visibilityChanged = false;

        for (int i = 0; i < rows.Length; i++)
        {
            var entry = source.GetEntry(i);
            if (entry == null)
            {
                if (rows[i] != null && rows[i].gameObject.activeSelf) rows[i].gameObject.SetActive(false);
                continue;
            }

            bool revealed = source.IsItemRevealed(entry.id, data);
            bool wasRevealed = revealedState[i];
            revealedState[i] = revealed;

            bool unlocked = data.IsChecklistUnlocked(entry.id);
            bool isChecked = data.IsChecklistChecked(entry.id);
            bool canAfford = unlocked ? (isChecked || medals >= entry.equipCost) : medals >= entry.unlockCost;

            int catIdx = (int)entry.category;
            if (catIdx >= 0 && catIdx < 3)
            {
                catTotal[catIdx]++;
                if (isChecked) catChecked[catIdx]++;
            }
            if (isChecked) totalChecked++;

            if (rows[i] != null)
            {
                if (rows[i].gameObject.activeSelf != revealed)
                {
                    rows[i].gameObject.SetActive(revealed);
                    visibilityChanged = true;
                }
                if (revealed)
                {
                    rows[i].RefreshVisual(unlocked, isChecked, i == selectedIndex, canAfford, instant);
                    if (!instant && !wasRevealed)
                        newlyRevealed.Add(i);
                }
            }
        }

        if (visibilityChanged && listScroll != null && listScroll.content != null)
        {
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(listScroll.content);
        }

        for (int n = 0; n < newlyRevealed.Count; n++)
            rows[newlyRevealed[n]]?.PlayRevealAnimation();

        if (categoryCountTexts != null)
        {
            for (int c = 0; c < categoryCountTexts.Length && c < 3; c++)
                if (categoryCountTexts[c] != null)
                    categoryCountTexts[c].text = $"적용 {catChecked[c]} / {catTotal[c]}";
        }

        int invested = data.GetInvestedChecklistMedals(source);
        if (activeSummaryText != null)
            activeSummaryText.text = $"적용 {totalChecked} / {source.Count}   ·   투입 메달 {invested:N0}개";

        if (uncheckAllButton != null)
            uncheckAllButton.interactable = totalChecked > 0;
        if (uncheckAllLabel != null)
            uncheckAllLabel.text = totalChecked > 0 ? $"전체 체크 해제  (+{invested:N0} 환불)" : "전체 체크 해제";
    }

    private void RefreshDetailPanel(bool animate)
    {
        var source = Catalog;
        var entry = source != null ? source.GetEntry(selectedIndex) : null;
        if (entry == null) return;

        var data = DataManager.Instance;
        int medals = data.TrainingMedals;
        bool unlocked = data.IsChecklistUnlocked(entry.id);
        bool isChecked = data.IsChecklistChecked(entry.id);

        if (detailCategoryText != null)
            detailCategoryText.text = PreTrainingChecklistCatalogSO.CategoryLabel(entry.category);
        if (detailTitleText != null)
            detailTitleText.text = entry.displayName;
        if (detailDescriptionText != null)
            detailDescriptionText.text = entry.description;

        if (detailStateBadgeText != null)
        {
            detailStateBadgeText.text = !unlocked ? "잠김" : isChecked ? "적용 중" : "해금됨 · 대기";
            detailStateBadgeText.color = !unlocked
                ? TrainingBoardStyle.Gold
                : isChecked ? TrainingBoardStyle.LineBright : TrainingBoardStyle.Body;
        }
        if (detailStateBadgeBg != null)
        {
            detailStateBadgeBg.color = !unlocked
                ? new Color(0.28f, 0.21f, 0.08f, 0.85f)
                : isChecked ? new Color(0.06f, 0.28f, 0.36f, 0.92f) : new Color(0.08f, 0.16f, 0.22f, 0.85f);
        }

        if (!unlocked)
        {
            int after = medals - entry.unlockCost;
            bool enough = medals >= entry.unlockCost;
            SetMetric(metricPrimaryText, "잠금 해제 비용", $"{entry.unlockCost:N0}개", TrainingBoardStyle.Gold);
            SetMetric(metricSecondaryText, "체크 투입 비용", $"{entry.equipCost:N0}개", TrainingBoardStyle.SecondaryText);
            SetMetric(metricResultText, "해금 후 잔액", enough ? $"{after:N0}개" : "메달 부족", enough ? TrainingBoardStyle.LineBright : TrainingBoardStyle.Warning);

            SetPrimaryActionButton($"잠금 해제   ·   메달 {entry.unlockCost:N0}개",
                enough ? new Color(0.25f, 0.19f, 0.06f, 0.92f) : new Color(0.22f, 0.08f, 0.08f, 0.85f),
                enough ? TrainingBoardStyle.Gold : TrainingBoardStyle.Warning,
                enough ? new Color32(0xFF, 0xF3, 0xD1, 0xFF) : new Color32(0xFF, 0xA8, 0xA0, 0xFF));
        }
        else if (!isChecked)
        {
            int after = medals - entry.equipCost;
            bool enough = medals >= entry.equipCost;
            SetMetric(metricPrimaryText, "체크 투입 비용", $"{entry.equipCost:N0}개", TrainingBoardStyle.Gold);
            SetMetric(metricSecondaryText, "해제 시 환불", $"+{entry.equipCost:N0}개", new Color32(0x4D, 0xE8, 0x92, 0xFF));
            SetMetric(metricResultText, "체크 후 잔액", enough ? $"{after:N0}개" : "메달 부족", enough ? TrainingBoardStyle.LineBright : TrainingBoardStyle.Warning);

            SetPrimaryActionButton($"점검표 체크   ·   메달 {entry.equipCost:N0}개",
                enough ? new Color(0.05f, 0.25f, 0.34f, 0.95f) : new Color(0.22f, 0.08f, 0.08f, 0.85f),
                enough ? TrainingBoardStyle.LineBright : TrainingBoardStyle.Warning,
                enough ? Color.white : new Color32(0xFF, 0xA8, 0xA0, 0xFF));
        }
        else
        {
            int after = medals + entry.equipCost;
            SetMetric(metricPrimaryText, "현재 투입 메달", $"{entry.equipCost:N0}개", TrainingBoardStyle.LineBright);
            SetMetric(metricSecondaryText, "해제 시 환불", $"+{entry.equipCost:N0}개", new Color32(0x4D, 0xE8, 0x92, 0xFF));
            SetMetric(metricResultText, "해제 후 잔액", $"{after:N0}개", new Color32(0x4D, 0xE8, 0x92, 0xFF));

            SetPrimaryActionButton($"체크 해제   ·   +{entry.equipCost:N0}개 환불",
                new Color(0.07f, 0.24f, 0.18f, 0.92f),
                new Color32(0x4D, 0xE8, 0x92, 0xFF),
                new Color32(0xDC, 0xFF, 0xEC, 0xFF));
        }

        if (animate) PlayDetailSlide();
    }

    private void SetPrimaryActionButton(string label, Color fill, Color frame, Color textColor)
    {
        if (primaryActionLabel != null) { primaryActionLabel.text = label; primaryActionLabel.color = textColor; }
        if (primaryActionBg != null) primaryActionBg.color = fill;
        if (primaryActionFrame != null) primaryActionFrame.color = frame;
    }

    private static void SetMetric(TextMeshProUGUI target, string label, string value, Color valueColor)
    {
        if (target == null) return;
        string hex = ColorUtility.ToHtmlStringRGB(valueColor);
        target.text = $"<size=15><color=#8EB5C4>{label}</color></size>\n<color=#{hex}>{value}</color>";
    }

    private void ApplyMedalVisuals()
    {
        Sprite icon = PreTrainingChecklistCatalogSO.MedalIcon;
        if (medalIconImage != null && icon != null) medalIconImage.sprite = icon;
        if (detailCostMedalIcon != null && icon != null) detailCostMedalIcon.sprite = icon;
        if (medalNameText != null) medalNameText.text = PreTrainingChecklistCatalogSO.MedalName;
    }

    private void UpdateWalletTextImmediate()
    {
        if (medalCountText != null)
            medalCountText.text = $"보유 {displayedMedals:N0}개";
    }

    private void AnimateMedalChange(int targetMedals, int delta)
    {
        medalCountTween?.Kill();
        int start = displayedMedals;
        medalCountTween = DOTween.To(() => start, v =>
        {
            start = v;
            displayedMedals = v;
            if (medalCountText != null) medalCountText.text = $"보유 {displayedMedals:N0}개";
        }, targetMedals, 0.28f).SetEase(Ease.OutCubic).SetUpdate(true);

        if (medalCountText != null)
        {
            medalCountText.rectTransform.DOKill();
            medalCountText.rectTransform.localScale = Vector3.one;
            medalCountText.rectTransform.DOPunchScale(Vector3.one * 0.14f, 0.26f, 5, 0.5f).SetUpdate(true);
        }

        if (medalIconImage != null)
        {
            medalIconImage.rectTransform.DOKill();
            medalIconImage.rectTransform.localScale = Vector3.one;
            medalIconImage.rectTransform.DOPunchScale(Vector3.one * 0.22f, 0.28f, 6, 0.5f).SetUpdate(true);
        }

        if (medalDeltaText != null && delta != 0)
        {
            medalDeltaSequence?.Kill();
            medalDeltaText.text = delta > 0 ? $"+{delta:N0} 환불" : $"{delta:N0}";
            medalDeltaText.color = delta > 0 ? new Color32(0x4D, 0xE8, 0x92, 0xFF) : TrainingBoardStyle.Gold;
            medalDeltaText.alpha = 1f;
            var rect = medalDeltaText.rectTransform;
            Vector2 home = new Vector2(rect.anchoredPosition.x, -38f);
            rect.anchoredPosition = home;
            medalDeltaSequence = DOTween.Sequence().SetUpdate(true);
            medalDeltaSequence.Join(rect.DOAnchorPosY(home.y + 18f, 0.75f).SetEase(Ease.OutCubic));
            medalDeltaSequence.Insert(0.30f, medalDeltaText.DOFade(0f, 0.45f).SetEase(Ease.InQuad));
        }
    }

    private void PlayDetailSlide()
    {
        if (detailContentGroup == null || detailContentRect == null) return;
        CacheLayout();
        detailSlideSequence?.Kill();
        detailContentGroup.alpha = 0.25f;
        detailContentRect.anchoredPosition = detailContentHome + new Vector2(14f, 0f);
        detailSlideSequence = DOTween.Sequence().SetUpdate(true);
        detailSlideSequence.Join(detailContentGroup.DOFade(1f, 0.14f).SetEase(Ease.OutQuad));
        detailSlideSequence.Join(detailContentRect.DOAnchorPos(detailContentHome, 0.16f).SetEase(Ease.OutCubic));
    }

    private void PunchActionButtonFail()
    {
        if (primaryActionButton == null) return;
        var rect = (RectTransform)primaryActionButton.transform;
        rect.DOKill();
        rect.DOShakeAnchorPos(0.26f, new Vector2(8f, 0f), 26, 0f, false, true).SetUpdate(true);
    }

    private void ShowToast(string message, bool isWarning)
    {
        if (toastGroup == null || toastText == null) return;
        toastSequence?.Kill();
        toastText.text = message;
        toastText.color = isWarning ? TrainingBoardStyle.Warning : TrainingBoardStyle.LineBright;
        toastGroup.alpha = 0f;
        toastSequence = DOTween.Sequence().SetUpdate(true);
        toastSequence.Append(toastGroup.DOFade(1f, 0.12f));
        toastSequence.AppendInterval(2.0f);
        toastSequence.Append(toastGroup.DOFade(0f, 0.35f));
    }

    private void TriggerSheetPulse(float amount)
    {
        sheetPulse = Mathf.Clamp01(Mathf.Max(sheetPulse, amount));
        if (sheetMaterialInstance != null)
            sheetMaterialInstance.SetFloat(PulseId, sheetPulse);
    }

    // ---- Visible Row & Scroll Helpers ----

    private bool IsRowVisible(int index)
    {
        if (rows == null || index < 0 || index >= rows.Length || rows[index] == null) return false;
        return rows[index].gameObject.activeSelf;
    }

    private void CollectVisibleIndices()
    {
        visibleIndices.Clear();
        if (rows == null) return;
        for (int i = 0; i < rows.Length; i++)
            if (rows[i] != null && rows[i].gameObject.activeSelf)
                visibleIndices.Add(i);
    }

    private int FirstVisibleIndex()
    {
        CollectVisibleIndices();
        return visibleIndices.Count > 0 ? visibleIndices[0] : 0;
    }

    private void ScrollBy(float normalizedDelta)
    {
        if (listScroll == null) return;
        listScroll.StopMovement();
        float target = Mathf.Clamp01(listScroll.verticalNormalizedPosition + normalizedDelta);
        DOTween.To(() => listScroll.verticalNormalizedPosition, v => listScroll.verticalNormalizedPosition = v, target, 0.20f)
            .SetEase(Ease.OutCubic)
            .SetUpdate(true);
    }

    public void EnsureSelectedVisible()
    {
        if (listScroll == null || listScroll.viewport == null || listScroll.content == null) return;
        if (!IsRowVisible(selectedIndex)) return;
        if (Mathf.Approximately(listScroll.viewport.lossyScale.x, 0f)) return;

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(listScroll.content);

        Rect viewport = listScroll.viewport.rect;
        float maxY = Mathf.Max(0f, listScroll.content.rect.height - viewport.height);
        if (maxY <= 0.5f)
        {
            listScroll.content.anchoredPosition = new Vector2(listScroll.content.anchoredPosition.x, 0f);
            listScroll.StopMovement();
            return;
        }

        // 맨 위 항목으로 돌아왔을 때는 최상단 여백과 첫 구분선까지 완전히 보이도록 0으로 맞춘다.
        if (selectedIndex == FirstVisibleIndex())
        {
            listScroll.content.anchoredPosition = new Vector2(listScroll.content.anchoredPosition.x, 0f);
            listScroll.StopMovement();
            return;
        }

        Bounds item = RectTransformUtility.CalculateRelativeRectTransformBounds(listScroll.viewport, rows[selectedIndex].RowRect);

        // 각 기능 분류의 첫 번째 항목이면 바로 위의 기능별 구분선도 함께 화면 안에 들어오게 포함한다.
        var source = Catalog;
        if (source != null && source.IsFirstInCategory(selectedIndex))
        {
            var entry = source.GetEntry(selectedIndex);
            int catIdx = entry != null ? (int)entry.category : -1;
            if (categoryDividers != null && catIdx >= 0 && catIdx < categoryDividers.Length && categoryDividers[catIdx] != null)
            {
                Bounds divBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(listScroll.viewport, categoryDividers[catIdx]);
                item.Encapsulate(divBounds);
            }
        }

        const float margin = 16f;
        float offset = item.max.y + margin > viewport.yMax ? viewport.yMax - (item.max.y + margin)
            : item.min.y - margin < viewport.yMin ? viewport.yMin - (item.min.y - margin) : 0f;
        if (Mathf.Approximately(offset, 0f)) return;

        Vector3 worldOffset = listScroll.viewport.TransformVector(Vector3.up * offset);
        float localOffset = listScroll.content.parent.InverseTransformVector(worldOffset).y;
        Vector2 pos = listScroll.content.anchoredPosition;
        pos.y = Mathf.Clamp(pos.y + localOffset, 0f, maxY);
        listScroll.content.anchoredPosition = pos;
        listScroll.StopMovement();
    }

    private void UpdateScrollIndicators()
    {
        if (listScroll == null || listScroll.viewport == null || listScroll.content == null) return;
        CacheLayout();
        bool scrollable = listScroll.content.rect.height > listScroll.viewport.rect.height + 8f;
        float norm = listScroll.verticalNormalizedPosition;
        float bob = Mathf.Sin(Time.unscaledTime * 4.5f) * 3.0f;

        if (scrollDownIndicator != null)
        {
            bool showDown = scrollable && norm > 0.03f;
            if (scrollDownIndicator.gameObject.activeSelf != showDown) scrollDownIndicator.gameObject.SetActive(showDown);
            if (showDown) scrollDownIndicator.anchoredPosition = scrollDownHome + new Vector2(0f, bob);
        }
        if (scrollUpIndicator != null)
        {
            bool showUp = scrollable && norm < 0.97f;
            if (scrollUpIndicator.gameObject.activeSelf != showUp) scrollUpIndicator.gameObject.SetActive(showUp);
            if (showUp) scrollUpIndicator.anchoredPosition = scrollUpHome + new Vector2(0f, -bob);
        }
    }

    private void SizeBoardToViewport(bool cameraSettled = false)
    {
        Camera cam = Camera.main;
        if (boardRoot == null || boardSurface == null || virtualCamera == null || cam == null) return;

        Transform parent = boardRoot.parent;
        float width = parent.TransformVector(Vector3.right * (authoredBoardScale.x * boardSurface.rect.width)).magnitude;
        float height = parent.TransformVector(Vector3.up * (authoredBoardScale.y * boardSurface.rect.height)).magnitude;
        float viewHeight = 2f * virtualCamera.Lens.OrthographicSize;
        float viewWidth = viewHeight * cam.aspect;
        if (width <= 0f || height <= 0f || viewWidth <= 0f || viewHeight <= 0f) return;

        boardRoot.localPosition = authoredBoardPosition;
        fittedAspect = cam.aspect;
        float scale = Mathf.Min(0.86f * viewWidth / width, 0.88f * viewHeight / height);
        boardRoot.localScale = new Vector3(authoredBoardScale.x * scale, authoredBoardScale.y * scale, authoredBoardScale.z);

        if (!cameraSettled) return;
        Vector3 center = cam.WorldToViewportPoint(boardRoot.position);
        float halfW = width * scale / (2f * viewWidth);
        center.x = Mathf.Clamp(center.x, 0.03f + halfW, 0.97f - halfW);
        boardRoot.position = cam.ViewportToWorldPoint(center);
    }

    private CinemachineBlendDefinition BlendToMenu(ICinemachineCamera from, ICinemachineCamera to,
        CinemachineBlendDefinition blend, UnityEngine.Object owner)
    {
        if (ReferenceEquals(to, virtualCamera))
            blend.Time = Mathf.Min(blend.Time, TitlePanelMotion.FacilityCameraBlend);
        return blend;
    }

    private IEnumerator FitAfterCameraBlend()
    {
        yield return TitlePanelMotion.WaitForCamera(virtualCamera, () => IsActive && !closing);
        waitingForCamera = null;
        if (IsActive && !closing)
        {
            SizeBoardToViewport(true);
            EnsureSelectedVisible();
        }
    }

    // UpgradeMenu(ArmamentSwapPage·WeaponDetailPage)와 동일한 안전 구조의 전용 잠금 해제 연출 시퀀스:
    // 거래·저장을 먼저 마친 뒤 입력을 차단하고, 장치 Unlocking + 전용 기계식 오버레이(1.8초)를 재생하며,
    // 1.05초 체결(Engaged) 순간에 완료 효과음·행 해금·다음 항목 노출을 동기화한다.
    private IEnumerator UnlockSequence(int index, PreTrainingChecklistCatalogSO.Entry entry)
    {
        bool appliedEngaged = false;
        void ApplyEngagedVisuals()
        {
            if (appliedEngaged) return;
            appliedEngaged = true;
            PlayFeedback(unlockCompleteFeedback);
            TriggerSheetPulse(0.95f);
            var targetRow = index >= 0 && index < rows.Length ? rows[index] : null;
            targetRow?.PlayUnlockAnimation();
            RefreshAllRows(instant: false);
            RefreshDetailPanel(animate: true);
            EnsureSelectedVisible();
            ShowToast($"[{entry.displayName}] 잠금 해제 완료  ·  이제 체크하여 활성화할 수 있습니다.", isWarning: false);
        }

        try
        {
            unlockingIndex = index;
            if (UIManager.Instance != null)
            {
                ownsUnlockInputBlock = true;
                UIManager.Instance.SetUIInputBlock(true);
            }

            RaiseUnlockPerformed();
            PlayFeedback(unlockLatchFeedback != null ? unlockLatchFeedback : confirmFeedback);
            TriggerSheetPulse(0.55f);

            DetachEngaged();
            engagedHandler = ApplyEngagedVisuals;
            unlockOverlay.Engaged += engagedHandler;

            var routine = unlockOverlay.PlayUnlock(entry.displayName);
            while (routine.MoveNext()) yield return routine.Current;
        }
        finally
        {
            DetachEngaged();
            unlockingIndex = -1;
            unlockRoutine = null;
            ReleaseUnlockInputBlock();
            if (!appliedEngaged && IsActive && !closing)
            {
                RefreshAllRows(instant: true);
                RefreshDetailPanel(animate: false);
                EnsureSelectedVisible();
            }
        }
    }

    private void CancelUnlockSequence()
    {
        var routine = unlockRoutine;
        unlockRoutine = null;
        if (routine != null) StopCoroutine(routine);
        DetachEngaged();
        if (unlockOverlay != null) unlockOverlay.CompleteImmediately();
        unlockingIndex = -1;
        ReleaseUnlockInputBlock();
    }

    private void DetachEngaged()
    {
        if (unlockOverlay != null && engagedHandler != null)
            unlockOverlay.Engaged -= engagedHandler;
        engagedHandler = null;
    }

    private void ReleaseUnlockInputBlock()
    {
        if (!ownsUnlockInputBlock) return;
        ownsUnlockInputBlock = false;
        if (UIManager.Instance != null) UIManager.Instance.SetUIInputBlock(false);
    }

    private void RaiseUnlockPerformed()
    {
        try { UnlockPerformed?.Invoke(); }
        catch (Exception ex) { Debug.LogException(ex, this); }
    }

    private void PlayFeedback(FeedbackDataSO feedback)
    {
        if (feedback == null || FeedbackPlayer.Instance == null) return;
        FeedbackPlayer.Instance.PlayExact(feedback, Vector3.zero, Quaternion.identity);
    }

    private void StopWaitingForCamera()
    {
        if (waitingForCamera == null) return;
        StopCoroutine(waitingForCamera);
        waitingForCamera = null;
    }

    private void OnDisable()
    {
        StopWaitingForCamera();
        CancelUnlockSequence();
        medalCountTween?.Kill();
        medalDeltaSequence?.Kill();
        detailSlideSequence?.Kill();
        toastSequence?.Kill();
        if (boardMotion != null) boardMotion.SnapHidden();
        FinishClose();
        ReleaseSheetMaterialInstance();
    }

    private void OnDestroy()
    {
        ReleaseSheetMaterialInstance();
    }
}
