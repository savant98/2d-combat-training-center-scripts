using DG.Tweening;
using System;
using System.Collections.Generic;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.UI;

public class TrainingMenuController : MonoBehaviour
{
    [Header("TrainingMenu Settings")]
    [SerializeField] private SelectableMenuUI menu;
    [SerializeField] private Animator animator;
    [SerializeField] private CinemachineCamera virtualCamera;

    [Header("TrainingMenu Data")]
    [SerializeField] private TrainingDefinitionSO currentTraining;
    [SerializeField] private TextMeshProUGUI hitCountText;
    [SerializeField] private TextMeshProUGUI timeTakenText;
    [SerializeField] private TextMeshProUGUI gradeText;
    [SerializeField, Tooltip("현재 훈련의 성적 조건입니다. 미흡을 제외하고 훈련 데이터에서 읽습니다.")] private TextMeshProUGUI gradeConditionsText;

    [SerializeField] private TrainingGradeConditionsView gradeConditionsView;

    [Header("Training List (Optional)")]
    [SerializeField] private TrainingMenu listMenu;
    [SerializeField] private GameObject listPanel;
    [SerializeField] private GameObject detailPanel;
    [SerializeField] private TextMeshProUGUI listTitleText;
    [SerializeField] private TextMeshProUGUI listSummaryText;
    [SerializeField] private TextMeshProUGUI listCompletionText;
    [SerializeField] private TextMeshProUGUI listRecordText;
    [SerializeField] private TextMeshProUGUI programCounter;
    [SerializeField] private TextMeshProUGUI[] rowCodes = Array.Empty<TextMeshProUGUI>();
    [SerializeField, Tooltip("훈련 목록의 원본입니다. 비우면 Resources/Training/TrainingCatalog를 씁니다.")]
    private TrainingCatalogSO catalog;
    [SerializeField, Tooltip("이 메뉴가 띄우는 시설의 훈련만 목록에 냅니다(Lobby / 구 로비). 시설마다 진행 사슬도 따로입니다.")]
    private TrainingFacility facility = TrainingFacility.Lobby;
    public TrainingFacility Facility => facility;
    /// <summary>메뉴가 열려 있는가(구 로비 훈련 장치가 키 안내를 숨길 때 읽는다).</summary>
    public bool IsOpen => isOpen;

    // 테스트 훈련(진행 순서에 들지 않는 항목)의 줄 앞에 번호 대신 붙이는 표시.
    private const string TestRowMark = "TEST";
    private const float PageSlideTime = .24f;
    private const float StationAnimationSpeed = 2.25f * TitlePanelMotion.OpenDuration / TitlePanelMotion.FacilityDuration;

    // 지금 목록 줄에 올라 있는 훈련. 줄의 순서가 이 목록의 순서다. 메뉴를 열 때마다 훈련 목록에서 다시 채운다.
    private readonly List<TrainingCatalogSO.Entry> shownEntries = new List<TrainingCatalogSO.Entry>();
    private readonly List<string> rowLabels = new List<string>();
    private TrainingCatalogSO Catalog => catalog != null ? catalog : TrainingCatalogSO.Load();

    [Header("Training Menu Animation")]
    [SerializeField] private TitlePanelMotion projectionMotion;
    [SerializeField] private RectTransform listScroll;
    [SerializeField] private CanvasGroup listPanelGroup;
    [SerializeField] private CanvasGroup detailPanelGroup;
    [SerializeField] private Image projectorRayLeft;
    [SerializeField] private Image projectorRayRight;

    [SerializeField] private TextMeshProUGUI detailTitleText;
    [SerializeField] private TextMeshProUGUI detailDescriptionText;
    // 목록에서 고른 훈련의 WaveData. 방과 도착 지점은 입구(RoomTrigger)가 정한다. 목록이 없는 패널에서는 null(방의 기본 데이터)이다.
    public WaveDataSO SelectedWaveData { get; private set; }
    // 목록에서 고른 항목. 같은 WaveData를 쓰는 항목이 둘 이상일 때 입장 방식을 가린다. 목록이 없는 패널에서는 null이다.
    public TrainingCatalogSO.Entry SelectedEntry { get; private set; }
    public event Action OnConfirmEnterRoom;

    private bool isOpen;
    private bool isTransitioning;
    private DG.Tweening.Sequence presentation;
    private float animatorHomeSpeed;
    private float leftRayAlpha;
    private float rightRayAlpha;
    private Vector3 leftRayScale;
    private Vector3 rightRayScale;
    private bool leftRayCached;
    private bool rightRayCached;
    private RectTransform listScreen;
    private RectTransform detailScreen;
    private Vector2 listHome;
    private Vector2 detailHome;
    private Vector3 listScreenScale;
    private Vector3 detailScreenScale;
    private bool screenLayoutCached;

    private bool HasPresentation => HasList && listScroll != null && listPanelGroup != null && detailPanelGroup != null && screenLayoutCached;

    private void Awake()
    {
        projectionMotion?.UseFacilityTiming();
        CacheProjectorRays();
        CacheScreenLayout();
        InputBindingHint.Bind(listPanel != null ? listPanel.transform : null, "NavigationHint",
            "{MenuDirections} 선택   ·   {Confirm} 상세 확인   ·   {Cancel} 닫기");
        InputBindingHint.Bind(detailPanel != null ? detailPanel.transform : null, "NavigationHint",
            "{MenuDirections} 선택   ·   {Confirm} 확인   ·   {Cancel} 목록으로");
    }

    private void CacheScreenLayout()
    {
        if (screenLayoutCached || !HasList) return;
        listScreen = listPanel.transform as RectTransform;
        detailScreen = detailPanel.transform as RectTransform;
        if (listScreen == null || detailScreen == null) return;

        listHome = listScreen.anchoredPosition;
        detailHome = detailScreen.anchoredPosition;
        listScreenScale = listScreen.localScale;
        detailScreenScale = detailScreen.localScale;
        screenLayoutCached = true;
    }

    private float SlideDistance()
    {
        var viewport = listScreen.parent as RectTransform;
        float width = viewport == null ? 0f : viewport.rect.width;
        return Mathf.Max(width, listScreen.rect.width, detailScreen.rect.width) + 24f;
    }

    private void RestoreScreenLayout()
    {
        if (!screenLayoutCached) return;
        listScreen.anchoredPosition = listHome;
        detailScreen.anchoredPosition = detailHome;
        listScreen.localScale = listScreenScale;
        detailScreen.localScale = detailScreenScale;
        if (listScroll != null) listScroll.localScale = Vector3.one;
    }

    private void CacheProjectorRays()
    {
        if (!leftRayCached && projectorRayLeft != null)
        {
            leftRayAlpha = projectorRayLeft.color.a;
            leftRayScale = projectorRayLeft.rectTransform.localScale;
            leftRayCached = true;
        }
        if (!rightRayCached && projectorRayRight != null)
        {
            rightRayAlpha = projectorRayRight.color.a;
            rightRayScale = projectorRayRight.rectTransform.localScale;
            rightRayCached = true;
        }
    }

    private void OnDisable()
    {
        if (!isOpen) return;
        presentation?.Kill();
        FinishCleanup();
    }
    public void Show()
    {
        if (isOpen)
            return;

        CacheProjectorRays();
        CacheScreenLayout();
        isOpen = true;
        if (gradeConditionsView == null) DataManager.DifficultyChanged += RefreshLegacyConditions;

        menu.OnSelected += HandleSelect;
        menu.OnCanceled += HandleCancel;

        if (HasList)
        {
            listMenu.OnSelected += HandleListSelect;
            listMenu.OnCanceled += HandleListCancel;
            listMenu.OnSelectionChanged += RefreshList;
        }

        animatorHomeSpeed = animator.speed;
        if (HasPresentation) animator.speed = animatorHomeSpeed * StationAnimationSpeed;
        animator.SetBool("Open", true);
        CinemachineCore.GetBlendOverride += BlendToMenu;
        virtualCamera.Priority = 999;
        UIManager.Instance.HUDVisible(false);
        if (HasList)
        {
            BuildList();
            ShowList();
        }
        else
        {
            if (projectionMotion != null)
            {
                if (detailTitleText != null && currentTraining != null) detailTitleText.text = currentTraining.displayName;
                if (programCounter != null) programCounter.text = string.Empty;
                projectionMotion.Open();
            }
            menu.Open();
            RefreshUI();
        }
    }

    private CinemachineBlendDefinition BlendToMenu(ICinemachineCamera from, ICinemachineCamera to,
        CinemachineBlendDefinition blend, UnityEngine.Object owner)
    {
        if (ReferenceEquals(to, virtualCamera)) blend.Time = Mathf.Min(blend.Time, TitlePanelMotion.FacilityCameraBlend);
        return blend;
    }

    private void RefreshUI()
    {
        if (currentTraining == null) return;
        if (gradeConditionsView != null) gradeConditionsView.SetTraining(currentTraining);
        else RefreshLegacyConditions();
        TrainingRoomSaveData best = DataManager.Instance.GetTrainingRoomRecord(currentTraining.trainingId);
        if (HasList)
        {
            hitCountText.color = TrainingBoardStyle.Body;
            timeTakenText.color = TrainingBoardStyle.Body;
        }
        if (DataManager.IsCleared(best))
        {
            hitCountText.text = HasList ? $"{best.bestHitCount}회" : best.bestHitCount.ToString();
            timeTakenText.text = TrainingScoreFormatHelper.FormatTime(best.bestTimeSeconds);

            if (HasList)
            {
                gradeText.text = TrainingBoardStyle.GradeLabel(best.bestGrade);
                gradeText.color = TrainingBoardStyle.GradeColor(best.bestGrade);
            }
            else TrainingScoreFormatHelper.GradeToText(best.bestGrade, gradeText);
        }
        else
        {
            hitCountText.text = "-";
            timeTakenText.text = "-";
            gradeText.text = "-";
            gradeText.color = Color.white;
        }
        
    }
    private void HandleSelect(int index)
    {
        if (isTransitioning) return;
        switch (index)
        {
            case 0:
                HandleCancel();
                break;
            case 1:

                OnConfirmEnterRoom?.Invoke();
                Cleanup();
                break;
        }
    }
    private void HandleCancel()
    {
        if (isTransitioning) return;
        if (HasList && menu.IsActive) ShowList();
        else Cleanup();
    }

    private bool HasList => listMenu != null && listPanel != null && detailPanel != null;

    private void ShowList()
    {
        if (projectionMotion != null && detailTitleText != null) detailTitleText.text = "훈련 프로그램";
        if (!HasPresentation)
        {
            if (projectionMotion != null) projectionMotion.Open();
            bool returning = menu.IsActive;
            if (returning) menu.Close();
            detailPanel.SetActive(false);
            listPanel.SetActive(true);
            if (returning) listMenu.ReopenSelection();
            else listMenu.Open();
            return;
        }

        if (menu.IsActive)
        {
            TransitionToList();
            return;
        }

        isTransitioning = true;
        RestoreScreenLayout();
        listPanel.SetActive(true);
        detailPanel.SetActive(false);
        listPanelGroup.alpha = 0f;
        listMenu.InputSuppressed = true;
        listMenu.Open();
        SetProjectorStart(projectorRayLeft, leftRayScale);
        SetProjectorStart(projectorRayRight, rightRayScale);
        presentation = DOTween.Sequence().SetUpdate(true);
        AddProjectorTween(presentation, projectorRayLeft, leftRayAlpha, leftRayScale, true);
        AddProjectorTween(presentation, projectorRayRight, rightRayAlpha, rightRayScale, true);
        // 카메라가 단말기에 다가가는 동안 투사판을 함께 펼친다.
        if (projectionMotion != null) projectionMotion.Open();
        const float fadeDelay = .03f;
        presentation.Insert(fadeDelay, listPanelGroup.DOFade(1f, TitlePanelMotion.FacilityDuration - fadeDelay).SetEase(Ease.OutQuad));
        presentation.OnComplete(() =>
        {
            isTransitioning = false;
            listMenu.InputSuppressed = false;
            listMenu.EnsureSelectionVisible();
        });
    }

    private void HandleListSelect(int index)
    {
        if (isTransitioning) return;
        // 줄에 올라 있는 훈련만 고를 수 있다(아직 열리지 않은 훈련은 줄이 없다).
        var entry = EntryAt(index);
        if (entry == null) return;
        currentTraining = entry.definition;
        SelectedWaveData = entry.waveData;
        SelectedEntry = entry;
        if (menu is TrainingMenu detailMenu)
            detailMenu.SetRowLabel(1, entry.facility == TrainingFacility.OldLobby ? "광차 호출" : entry.arrivalByElevator ? "엘리베이터 호출" : "훈련 시작");
        if (detailTitleText != null) detailTitleText.text = entry.Title;
        if (detailDescriptionText != null) SetSummary(detailDescriptionText, entry.summary);
        RefreshUI();
        if (!HasPresentation)
        {
            listMenu.Close(); listPanel.SetActive(false); detailPanel.SetActive(true); menu.Open();
            return;
        }

        isTransitioning = true;
        listMenu.InputSuppressed = true;
        RestoreScreenLayout();
        detailPanel.SetActive(true);
        listPanelGroup.alpha = 1f;
        detailPanelGroup.alpha = 1f;
        float distance = SlideDistance();
        detailScreen.anchoredPosition = detailHome + Vector2.right * distance;
        presentation = DOTween.Sequence().SetUpdate(true);
        // 제목·미리보기를 포함한 한 장의 투사 화면을 왼쪽으로 넘긴다.
        presentation.Join(listScreen.DOAnchorPos(listHome + Vector2.left * distance, PageSlideTime).SetEase(Ease.InOutCubic));
        presentation.Join(detailScreen.DOAnchorPos(detailHome, PageSlideTime).SetEase(Ease.InOutCubic));
        presentation.OnComplete(() =>
        {
            listMenu.Close(); listPanel.SetActive(false); listMenu.InputSuppressed = false;
            listScreen.anchoredPosition = listHome;
            menu.Open(); isTransitioning = false;
        });
    }

    private void TransitionToList()
    {
        isTransitioning = true;
        if (menu is TrainingMenu detailMenu) detailMenu.InputSuppressed = true;
        RestoreScreenLayout();
        listPanel.SetActive(true);
        listPanelGroup.alpha = 1f;
        detailPanelGroup.alpha = 1f;
        float distance = SlideDistance();
        listScreen.anchoredPosition = listHome + Vector2.left * distance;
        presentation = DOTween.Sequence().SetUpdate(true);
        presentation.Join(detailScreen.DOAnchorPos(detailHome + Vector2.right * distance, PageSlideTime).SetEase(Ease.InOutCubic));
        presentation.Join(listScreen.DOAnchorPos(listHome, PageSlideTime).SetEase(Ease.InOutCubic));
        presentation.OnComplete(() =>
        {
            menu.Close();
            if (menu is TrainingMenu detailMenu) detailMenu.InputSuppressed = false;
            detailPanel.SetActive(false); detailScreen.anchoredPosition = detailHome;
            listMenu.ReopenSelection(); isTransitioning = false;
        });
    }

    private static void SetProjectorStart(Image ray, Vector3 originalScale)
    {
        if (ray == null) return;
        var color = ray.color; color.a = 0f; ray.color = color;
        ray.rectTransform.localScale = new Vector3(originalScale.x, originalScale.y * .04f, originalScale.z);
    }

    private static void AddProjectorTween(DG.Tweening.Sequence sequence, Image ray, float alpha, Vector3 originalScale, bool opening, float delay = 0f)
    {
        if (ray == null) return;
        var target = opening ? originalScale : new Vector3(originalScale.x, originalScale.y * .04f, originalScale.z);
        float remaining = TitlePanelMotion.FacilityDuration - delay;
        sequence.Insert(delay, ray.DOFade(opening ? alpha : 0f, remaining * (opening ? .53f : .8f)));
        sequence.Insert(delay, ray.rectTransform.DOScale(target, remaining).SetEase(Ease.InOutSine));
    }

    private void HandleListCancel()
    {
        if (!isTransitioning) Cleanup();
    }

    // 훈련 목록에서 지금 보일 훈련을 줄에 채운다: 훈련 메뉴에 나오는 항목 가운데 열린 것만, 진행 순서대로.
    // 아직 열리지 않은 훈련은 자리 표시 없이 줄 자체를 끈다(앞 훈련을 수료하면 다음에 열 때 나타난다).
    private void BuildList()
    {
        TrainingCatalogSO source = Catalog;
        shownEntries.Clear();
        rowLabels.Clear();
        var data = DataManager.Instance;
        if (source != null) source.CollectListed(data, shownEntries, facility);
        if (shownEntries.Count > listMenu.RowCount)
        {
            Debug.LogWarning($"[{name}] 훈련 {shownEntries.Count}개 가운데 목록 줄 {listMenu.RowCount}개만 표시합니다. Prefab의 줄을 늘려야 합니다.", this);
            shownEntries.RemoveRange(listMenu.RowCount, shownEntries.Count - listMenu.RowCount);
        }
        for (int i = 0; i < shownEntries.Count; i++)
        {
            var entry = shownEntries[i];
            int number = source.ProgressionNumber(entry);
            string code = number > 0 ? number.ToString("00") : TestRowMark;
            string label = entry.Title;
            if (i < rowCodes.Length && rowCodes[i] != null) rowCodes[i].text = code;
            else label = code + "  " + label;

            var record = data.GetTrainingRoomRecord(entry.TrainingId);
            if (DataManager.IsCleared(record))
            {
                string gradeColor = ColorUtility.ToHtmlStringRGB(TrainingBoardStyle.GradeColor(record.bestGrade));
                label += $"  <size=76%><color=#{gradeColor}>수료 · {TrainingBoardStyle.GradeLabel(record.bestGrade)}</color></size>";
            }
            rowLabels.Add(label);
        }
        listMenu.SetRows(rowLabels);
    }

    private TrainingCatalogSO.Entry EntryAt(int index) => index >= 0 && index < shownEntries.Count ? shownEntries[index] : null;

    private void RefreshList(int index)
    {
        var entry = EntryAt(index);
        if (programCounter != null)
            programCounter.text = $"훈련  {(entry == null ? 0 : index + 1):00} / {shownEntries.Count:00}";
        if (entry == null)
        {
            // 훈련 목록 에셋이 없거나 비어 있을 때만 여기에 온다(첫 훈련은 처음부터 열려 있다).
            if (listTitleText != null) listTitleText.text = "TRAINING";
            if (listSummaryText != null) listSummaryText.text = "지금 받을 수 있는 훈련이 없습니다.";
            if (listCompletionText != null) listCompletionText.text = "";
            if (listRecordText != null) listRecordText.text = "기록 없음";
            return;
        }

        if (listTitleText != null) listTitleText.text = entry.Title;
        if (listSummaryText != null) SetSummary(listSummaryText, entry.summary);
        var record = DataManager.Instance.GetTrainingRoomRecord(entry.TrainingId);
        bool cleared = DataManager.IsCleared(record);
        if (listCompletionText != null)
        {
            listCompletionText.text = cleared ? "수료" : "미수료";
            listCompletionText.color = cleared ? TrainingBoardStyle.LineBright : TrainingBoardStyle.SecondaryText;
        }
        if (listRecordText != null)
            listRecordText.text = cleared
                ? $"{TrainingBoardStyle.GradeLabel(record.bestGrade)}   ·   {TrainingScoreFormatHelper.FormatTime(record.bestTimeSeconds)}"
                : "기록 없음";
    }

    private static void SetSummary(TextMeshProUGUI field, string summary)
    {
        field.text = string.IsNullOrEmpty(summary)
            ? string.Empty
            : summary.Replace('\r', ' ').Replace('\n', ' ').Trim();
        // 원래 크기를 상한으로 유지한다. 긴 설명을 읽은 뒤 짧은 설명으로 돌아와도 크기가 누적해서 줄지 않는다.
        if (!field.enableAutoSizing)
        {
            field.fontSizeMax = field.fontSize;
            field.fontSizeMin = field.fontSize * .8f;
            field.enableAutoSizing = true;
        }
        field.textWrappingMode = TextWrappingModes.Normal;
        field.overflowMode = TextOverflowModes.Ellipsis;
    }

    private void Cleanup()
    {
        if (!isOpen || isTransitioning) return;
        if (!HasPresentation)
        {
            animator.SetBool("Open", false);
            FinishCleanup();
            return;
        }

        isTransitioning = true;
        if (listMenu.IsActive) listMenu.InputSuppressed = true;
        if (menu is TrainingMenu detailMenu && menu.IsActive) detailMenu.InputSuppressed = true;
        animator.SetBool("Open", false);
        presentation = DOTween.Sequence().SetUpdate(true);
        var group = listPanel.activeSelf ? listPanelGroup : detailPanelGroup;
        if (projectionMotion != null) projectionMotion.Close();
        presentation.Insert(0f, group.DOFade(0f, TitlePanelMotion.FacilityDuration).SetEase(Ease.InQuad));
        // 투사판이 접히는 동안 빔도 같은 시점에 사라진다.
        AddProjectorTween(presentation, projectorRayLeft, leftRayAlpha, leftRayScale, false, .16f);
        AddProjectorTween(presentation, projectorRayRight, rightRayAlpha, rightRayScale, false, .16f);
        presentation.InsertCallback(TitlePanelMotion.FacilityDuration, FinishCleanup);
    }

    private void RefreshLegacyConditions()
    {
        if (gradeConditionsText != null) gradeConditionsText.text = TrainingRecordView.FormatConditions(currentTraining);
    }

    private void FinishCleanup()
    {
        DataManager.DifficultyChanged -= RefreshLegacyConditions;
        CinemachineCore.GetBlendOverride -= BlendToMenu;
        presentation?.Kill();
        presentation = null;
        if (projectionMotion != null) projectionMotion.SnapHidden();
        isOpen = false;
        isTransitioning = false;
        if (listMenu != null) listMenu.InputSuppressed = false;
        if (menu is TrainingMenu detailMenu) detailMenu.InputSuppressed = false;
        RestoreScreenLayout();

        menu.OnSelected -= HandleSelect;
        menu.OnCanceled -= HandleCancel;

        if (HasList)
        {
            listMenu.OnSelected -= HandleListSelect;
            listMenu.OnCanceled -= HandleListCancel;
            listMenu.OnSelectionChanged -= RefreshList;
            if (listMenu.IsActive && UIManager.Instance != null) listMenu.Close();
        }

        if (animator != null)
        {
            animator.speed = animatorHomeSpeed;
            animator.SetBool("Open", false);
        }
        if (virtualCamera != null) virtualCamera.Priority = -1;
        if (UIManager.Instance != null) UIManager.Instance.HUDVisible(true);
        if (menu.IsActive && UIManager.Instance != null) menu.Close();

        if (GameManager.Instance != null && GameManager.Instance.Player != null)
            GameManager.Instance.Player.AbilityManager.InterruptAllAbilities();
    }
}
