using System;
using System.Globalization;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 타이틀의 세이브 파일 선택 화면. 세로 4칸에서 세이브를 고르거나 새로 만들고, 칸 오른쪽의 버튼으로 지울 수 있다.
/// 칸에는 게임 최초 시작 여부와 훈련 수료 기록을 표시한다. 빈 칸은 난이도를 먼저 고르고 세이브를 만든다.
/// 진행할 슬롯이 열리면 SlotChosen으로 타이틀 전환을 요청한다.
/// </summary>
[DisallowMultipleComponent]
public sealed class TitleSaveSelectUI : MonoBehaviour, IUIInputReceiver
{
    [Serializable]
    public sealed class BadgeView
    {
        public GameObject root;
        public Graphic bar;                 // 등급 색 띠
        public TextMeshProUGUI nameLabel;
        public TextMeshProUGUI gradeLabel;
    }

    [Serializable]
    public sealed class SlotView
    {
        public RectTransform root;
        public UnityEngine.UI.Button button;
        public TrainingHologramGraphic focus;    // 선택 윤곽
        public Graphic accent;                    // 왼쪽 세로 강조선(상태 색)
        public TextMeshProUGUI ordinal, tag, title, detail;
        public GameObject trainingGroup;
        public BadgeView[] badges = Array.Empty<BadgeView>();
        public GameObject emptyGroup;
        public TextMeshProUGUI emptyLabel;
        public UnityEngine.UI.Button deleteButton;
        public TrainingHologramGraphic deleteFocus;
        public TextMeshProUGUI deleteLabel;
    }

    private enum Mode { Closed, List, DeleteDialog, DifficultyDialog }

    [SerializeField] private UIInputLayer inputLayer = UIInputLayer.System;
    [SerializeField] private TitlePanelMotion motion;
    [SerializeField] private SlotView[] slots = Array.Empty<SlotView>();
    [SerializeField, Tooltip("칸에 표시할 훈련(왼쪽부터)")] private TrainingDefinitionSO[] trainings = Array.Empty<TrainingDefinitionSO>();
    [SerializeField, Tooltip("훈련의 짧은 표시 이름. 비우면 displayName을 쓴다")] private string[] trainingLabels = Array.Empty<string>();
    [SerializeField] private TextMeshProUGUI counter;
    [SerializeField] private TextMeshProUGUI hint;

    [Header("삭제 확인")]
    [SerializeField] private TitlePanelMotion dialogMotion;
    [SerializeField] private TextMeshProUGUI dialogMessage;
    [SerializeField] private UnityEngine.UI.Button dialogCancel, dialogDelete;
    [SerializeField] private TrainingHologramGraphic dialogCancelFocus, dialogDeleteFocus;
    [SerializeField] private TextMeshProUGUI dialogCancelLabel, dialogDeleteLabel;

    [Header("난이도 선택")]
    [SerializeField] private TitlePanelMotion difficultyMotion;
    [SerializeField] private UnityEngine.UI.Button reserveButton, activeDutyButton;
    [SerializeField] private TrainingHologramGraphic reserveFocus, activeDutyFocus;

    [Header("Feedback")]
    [SerializeField] private FeedbackDataSO openFeedback;
    [SerializeField] private FeedbackDataSO moveFeedback;
    [SerializeField] private FeedbackDataSO confirmFeedback;
    [SerializeField] private FeedbackDataSO cancelFeedback;
    [SerializeField] private FeedbackDataSO deniedFeedback;
    [SerializeField] private FeedbackDataSO deleteFeedback;

    private const string ListHint = "{MenuVertical} 선택   ·   {Confirm} 시작   ·   {MenuRight} 삭제   ·   {Cancel} 뒤로";
    private const string EmptyHint = "{MenuVertical} 선택   ·   {Confirm} 난이도 선택   ·   {Cancel} 뒤로";
    private const string DifficultyHint = "{MenuHorizontal} 난이도 선택   ·   {Confirm} 세이브 생성   ·   {Cancel} 뒤로";
    private const string DeleteHint = "{Confirm} 이 세이브 삭제   ·   {MenuLeft} 돌아가기   ·   {Cancel} 뒤로";
    private const string DialogHint = "{MenuHorizontal} 선택   ·   {Confirm} 확인   ·   {Cancel} 취소";

    private Mode mode = Mode.Closed;
    private SaveSlotSummary[] summaries = Array.Empty<SaveSlotSummary>();
    private int selected, dialogIndex;
    private bool onDelete;
    private float deniedUntil;
    private string deniedMessage;

    /// <summary>세이브를 열고 선택 화면을 닫은 뒤 알린다.</summary>
    public event Action SlotChosen;
    /// <summary>고르지 않고 뒤로 갔다. 화면은 이미 닫히기 시작했다.</summary>
    public event Action Canceled;

    public bool IsActive { get; private set; }
    public int SelectedSlot => selected;
    public bool IsDeleteFocused => onDelete;
    public bool IsDialogOpen => mode is Mode.DeleteDialog or Mode.DifficultyDialog;
    private TitlePanelMotion CurrentDialogMotion => mode == Mode.DifficultyDialog ? difficultyMotion : dialogMotion;
    private bool CanAct => IsActive && motion != null && motion.IsReady
        && (mode != Mode.List || difficultyMotion == null || !difficultyMotion.IsVisible)
        && UIManager.Instance != null && !UIManager.Instance.IsUIInputBlocked && UIManager.Instance.IsCurrentInputTarget(this);

    private void Awake()
    {
        for (int i = 0; i < slots.Length; i++)
        {
            int index = i;
            var view = slots[i];
            if (view.button != null)
            {
                view.button.onClick.AddListener(() => ClickSlot(index));
                Hover(view.button.gameObject, () => HoverSlot(index, false));
            }
            if (view.deleteButton != null)
            {
                view.deleteButton.onClick.AddListener(() => ClickDelete(index));
                Hover(view.deleteButton.gameObject, () => HoverSlot(index, true));
            }
        }
        BindDialogButton(dialogCancel, Mode.DeleteDialog, 0);
        BindDialogButton(dialogDelete, Mode.DeleteDialog, 1);
        BindDialogButton(reserveButton, Mode.DifficultyDialog, 0);
        BindDialogButton(activeDutyButton, Mode.DifficultyDialog, 1);
        if (difficultyMotion != null) InputBindingHint.Bind(difficultyMotion.transform, "Plate/Controls", DifficultyHint);
    }

    private void BindDialogButton(UnityEngine.UI.Button button, Mode dialog, int index)
    {
        if (button == null) return;
        button.onClick.AddListener(() =>
        {
            if (!CanAct || mode != dialog || !CurrentDialogMotion.IsReady) return;
            ConfirmDialog(index);
        });
        Hover(button.gameObject, () =>
        {
            if (CanAct && mode == dialog && CurrentDialogMotion.IsReady) SetDialogIndex(index);
        });
    }

    private static void Hover(GameObject target, Action action)
    {
        var trigger = target.GetComponent<EventTrigger>();
        if (trigger == null) trigger = target.AddComponent<EventTrigger>();
        var entry = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        entry.callback.AddListener(_ => action());
        trigger.triggers.Add(entry);
    }

    /// <summary>세이브 파일을 다시 읽어 화면을 펼친다. 가장 최근에 플레이한 칸을 먼저 고른다.</summary>
    public void Open()
    {
        if (IsActive) return;
        IsActive = true;
        mode = Mode.List;
        onDelete = false;
        dialogIndex = 0;
        deniedUntil = 0f;
        ReadSummaries();
        selected = MostRecentSlot();
        if (dialogMotion != null) dialogMotion.SnapHidden();
        if (difficultyMotion != null) difficultyMotion.SnapHidden();
        Refresh(true);
        motion.Open();
        UIManager.Instance.PushInputTarget(this, inputLayer);
        Play(openFeedback);
    }

    /// <summary>연출 없이 닫는다(Scene이 끝날 때 등).</summary>
    public void CloseImmediately()
    {
        if (!IsActive && (motion == null || !motion.IsVisible)) return;
        Release();
        if (motion != null) motion.SnapHidden();
    }

    private void Release()
    {
        IsActive = false;
        mode = Mode.Closed;
        if (UIManager.Instance != null) UIManager.Instance.RemoveInputTarget(this);
        if (dialogMotion != null) dialogMotion.SnapHidden();
        if (difficultyMotion != null) difficultyMotion.SnapHidden();
    }

    private void ReadSummaries()
    {
        var data = DataManager.Instance;
        if (summaries.Length != slots.Length) summaries = new SaveSlotSummary[slots.Length];
        for (int i = 0; i < summaries.Length; i++) summaries[i] = data.GetSlotSummary(i);
    }

    private int MostRecentSlot()
    {
        int best = 0;
        DateTime latest = DateTime.MinValue;
        bool found = false;
        for (int i = 0; i < summaries.Length; i++)
        {
            if (!summaries[i].exists || summaries[i].corrupted) continue;
            if (found && summaries[i].lastPlayedLocal <= latest) continue;
            found = true;
            latest = summaries[i].lastPlayedLocal;
            best = i;
        }
        return best;
    }

    #region 입력

    public void OnMove(Vector2 direction)
    {
        if (!CanAct) return;
        if (IsDialogOpen)
        {
            if (!CurrentDialogMotion.IsReady) return;
            if (Mathf.Abs(direction.x) > .5f) SetDialogIndex(direction.x > 0f ? 1 : 0);
            return;
        }
        if (Mathf.Abs(direction.y) > .5f)
        {
            int next = Mathf.Clamp(selected + (direction.y < 0f ? 1 : -1), 0, slots.Length - 1);
            if (next != selected) Select(next, false);
        }
        else if (direction.x > .5f)
        {
            // 지울 세이브가 있는 칸에서만 삭제 버튼으로 넘어간다.
            if (!onDelete && summaries[selected].exists) Select(selected, true);
        }
        else if (direction.x < -.5f)
        {
            if (onDelete) Select(selected, false);
        }
    }

    public void OnConfirm()
    {
        if (!CanAct) return;
        if (IsDialogOpen)
        {
            if (CurrentDialogMotion.IsReady) ConfirmDialog(dialogIndex);
        }
        else if (onDelete) OpenDeleteDialog();
        else Choose();
    }

    public void OnCancel()
    {
        if (!CanAct) return;
        if (IsDialogOpen)
        {
            CloseDialog(true);
            return;
        }
        Play(cancelFeedback);
        Release();
        motion.Close();
        Canceled?.Invoke();
    }

    private void ClickSlot(int index)
    {
        if (!CanAct || mode != Mode.List) return;
        if (index != selected || onDelete) Select(index, false);
        Choose();
    }

    private void ClickDelete(int index)
    {
        if (!CanAct || mode != Mode.List || !summaries[index].exists) return;
        if (index != selected || !onDelete) Select(index, true);
        OpenDeleteDialog();
    }

    private void HoverSlot(int index, bool delete)
    {
        if (!CanAct || mode != Mode.List) return;
        if (delete && !summaries[index].exists) return;
        if (index != selected || delete != onDelete) Select(index, delete);
    }

    #endregion

    private void Select(int index, bool delete)
    {
        selected = index;
        onDelete = delete;
        deniedUntil = 0f;
        Refresh(false);
        Play(moveFeedback);
    }

    private void Choose()
    {
        if (summaries[selected].corrupted)
        {
            // 읽지 못하는 파일로는 시작하지 않는다. 지운 뒤에 그 칸을 다시 쓸 수 있다.
            Deny("읽을 수 없는 세이브입니다.  {MenuRight}로 삭제 버튼을 골라 지운 뒤 사용하세요.");
            return;
        }
        if (!summaries[selected].exists)
        {
            if (difficultyMotion != null) OpenDialog(Mode.DifficultyDialog, 1);
            return;
        }
        if (DataManager.Instance.OpenSlot(selected)) FinishChoice();
        else ReportSlotError("세이브를 열지 못했습니다. 다시 시도해 주세요.");
    }

    private void FinishChoice()
    {
        Play(confirmFeedback);
        Release();
        motion.Close();
        SlotChosen?.Invoke();
    }

    private void OpenDeleteDialog()
    {
        if (dialogMotion == null) return;
        if (dialogMessage != null)
            dialogMessage.text = (selected + 1).ToString("00", CultureInfo.InvariantCulture) + "번 세이브를 삭제합니다.\n삭제한 기록은 되돌릴 수 없습니다.";
        OpenDialog(Mode.DeleteDialog, 0);
    }

    private void OpenDialog(Mode dialog, int defaultIndex)
    {
        mode = dialog;
        dialogIndex = defaultIndex;
        RefreshDialog(true);
        CurrentDialogMotion.Open();
        RefreshHint();
        Play(confirmFeedback);
    }

    private void CloseDialog(bool sound)
    {
        CurrentDialogMotion.Close();
        mode = Mode.List;
        RefreshHint();
        if (sound) Play(cancelFeedback);
    }

    private void ConfirmDialog(int index)
    {
        if (mode == Mode.DeleteDialog)
        {
            if (index == 1) ConfirmDelete(); else CloseDialog(true);
            return;
        }

        GameDifficulty difficulty = index == 0 ? GameDifficulty.Reserve : GameDifficulty.ActiveDuty;
        if (DataManager.Instance.CreateSlot(selected, difficulty)) FinishChoice();
        else
        {
            CloseDialog(false);
            ReportSlotError("세이브를 만들지 못했습니다. 다시 시도해 주세요.");
        }
    }

    private void ReportSlotError(string message)
    {
        ReadSummaries();
        Refresh(false);
        Deny(message);
    }

    private void Deny(string message)
    {
        deniedMessage = message;
        deniedUntil = Time.unscaledTime + 2.5f;
        Play(deniedFeedback != null ? deniedFeedback : cancelFeedback);
        RefreshHint();
    }

    private void ConfirmDelete()
    {
        bool deleted = DataManager.Instance.DeleteSlot(selected);
        Play(deleted ? (deleteFeedback != null ? deleteFeedback : confirmFeedback) : (deniedFeedback != null ? deniedFeedback : cancelFeedback));
        ReadSummaries();
        onDelete = false;
        CloseDialog(false);
        Refresh(false);
    }

    private void SetDialogIndex(int index)
    {
        if (dialogIndex == index) return;
        dialogIndex = index;
        RefreshDialog(false);
        Play(moveFeedback);
    }

    private void Update()
    {
        // 읽기 오류 안내는 잠시 뒤 평소 안내로 돌아간다.
        if (deniedUntil > 0f && Time.unscaledTime >= deniedUntil)
        {
            deniedUntil = 0f;
            RefreshHint();
        }
    }

    #region 표시

    private void Refresh(bool instant)
    {
        int used = 0;
        for (int i = 0; i < slots.Length; i++)
        {
            if (summaries[i].exists) used++;
            Fill(slots[i], summaries[i]);
            Highlight(slots[i], summaries[i], i == selected, i == selected && onDelete, instant);
        }
        if (counter != null)
            counter.text = "세이브  " + used.ToString(CultureInfo.InvariantCulture) + " / " + slots.Length.ToString(CultureInfo.InvariantCulture);
        RefreshHint();
    }

    private void Fill(SlotView view, SaveSlotSummary summary)
    {
        if (view.ordinal != null) view.ordinal.text = (summary.slot + 1).ToString("00", CultureInfo.InvariantCulture);
        bool readable = summary.exists && !summary.corrupted;
        string tag, title, detail;
        Color accent;
        if (!summary.exists)
        {
            tag = "EMPTY";
            title = "비어 있음";
            detail = "새 세이브를 만들어 처음부터 시작합니다";
            accent = TrainingBoardStyle.LineDim;
        }
        else if (summary.corrupted)
        {
            tag = "ERROR";
            title = "읽을 수 없는 세이브";
            detail = "파일이 손상되었습니다. 삭제하면 이 칸을 다시 쓸 수 있습니다";
            accent = TrainingBoardStyle.Warning;
        }
        else if (summary.isFirstStart)
        {
            tag = "FIRST START";
            title = "최초 시작 전";
            detail = "만든 날 " + Date(summary.lastPlayedLocal) + "   ·   아직 훈련소에 도착하지 않았습니다";
            accent = TrainingBoardStyle.Gold;
        }
        else
        {
            tag = "CONTINUE";
            title = "훈련 진행 중";
            detail = "마지막 접속 " + Date(summary.lastPlayedLocal) + "   ·   플레이 " + PlayTime(summary.playTimeSeconds)
                + "   ·   필증 " + summary.certificates.ToString("N0", CultureInfo.InvariantCulture);
            accent = TrainingBoardStyle.Line;
        }
        if (view.tag != null) { view.tag.text = tag; view.tag.color = accent; }
        if (view.title != null) view.title.text = title;
        if (view.detail != null) view.detail.text = detail;
        if (view.accent != null) view.accent.color = accent;

        if (view.trainingGroup != null) view.trainingGroup.SetActive(readable);
        if (view.emptyGroup != null) view.emptyGroup.SetActive(!readable);
        if (view.emptyLabel != null)
        {
            view.emptyLabel.text = summary.corrupted ? "삭제 필요" : "+  NEW SAVE";
            view.emptyLabel.color = summary.corrupted ? TrainingBoardStyle.Warning : TrainingBoardStyle.LineDim;
        }
        if (view.deleteButton != null) view.deleteButton.gameObject.SetActive(summary.exists);

        if (!readable) return;
        for (int i = 0; i < view.badges.Length; i++)
        {
            var badge = view.badges[i];
            bool used = i < trainings.Length && trainings[i] != null;
            if (badge.root != null) badge.root.SetActive(used);
            if (!used) continue;
            var record = summary.FindCleared(trainings[i].trainingId);
            if (badge.nameLabel != null)
                badge.nameLabel.text = i < trainingLabels.Length && !string.IsNullOrEmpty(trainingLabels[i]) ? trainingLabels[i] : trainings[i].displayName;
            Color color = record != null ? TrainingBoardStyle.GradeColor(record.bestGrade) : TrainingBoardStyle.LineDim;
            if (badge.gradeLabel != null)
            {
                badge.gradeLabel.text = record != null ? TrainingBoardStyle.GradeLabel(record.bestGrade) : "미수료";
                badge.gradeLabel.color = record != null ? color : TrainingBoardStyle.SecondaryText;
            }
            if (badge.bar != null) badge.bar.color = color;
        }
    }

    private void Highlight(SlotView view, SaveSlotSummary summary, bool isSelected, bool deleteFocused, bool instant)
    {
        bool body = isSelected && !deleteFocused;
        if (view.focus != null) view.focus.color = new Color(1f, 1f, 1f, body ? 1f : deleteFocused ? .35f : 0f);
        if (view.ordinal != null)
            view.ordinal.color = isSelected ? TrainingBoardStyle.LineBright : summary.exists ? TrainingBoardStyle.Line : TrainingBoardStyle.LineDim;
        if (view.title != null) view.title.color = isSelected ? Color.white : summary.exists ? TrainingBoardStyle.Body : TrainingBoardStyle.SecondaryText;
        if (view.detail != null) view.detail.color = TrainingBoardStyle.SecondaryText;
        if (view.deleteFocus != null) view.deleteFocus.color = new Color(1f, 1f, 1f, deleteFocused ? 1f : 0f);
        if (view.deleteLabel != null) view.deleteLabel.color = deleteFocused ? Color.white : TrainingBoardStyle.Warning;
        if (view.root != null)
        {
            // 긴 행의 간격을 유지하면서 선택한 칸만 살짝 키운다.
            float scale = isSelected ? TrainingBoardStyle.FocusScale : 1f;
            view.root.DOKill();
            if (instant) view.root.localScale = Vector3.one * scale;
            else view.root.DOScale(scale, .16f).SetEase(Ease.OutCubic).SetUpdate(true);
        }
    }

    private void RefreshDialog(bool instant)
    {
        if (mode == Mode.DifficultyDialog)
        {
            reserveFocus.color = new Color(1f, 1f, 1f, dialogIndex == 0 ? 1f : 0f);
            activeDutyFocus.color = new Color(1f, 1f, 1f, dialogIndex == 1 ? 1f : 0f);
            Scale(reserveButton, dialogIndex == 0, instant);
            Scale(activeDutyButton, dialogIndex == 1, instant);
            return;
        }
        if (dialogCancelFocus != null) dialogCancelFocus.color = new Color(1f, 1f, 1f, dialogIndex == 0 ? 1f : 0f);
        if (dialogDeleteFocus != null) dialogDeleteFocus.color = new Color(1f, 1f, 1f, dialogIndex == 1 ? 1f : 0f);
        if (dialogCancelLabel != null) dialogCancelLabel.color = dialogIndex == 0 ? Color.white : TrainingBoardStyle.Body;
        if (dialogDeleteLabel != null) dialogDeleteLabel.color = dialogIndex == 1 ? Color.white : TrainingBoardStyle.Warning;
        Scale(dialogCancel, dialogIndex == 0, instant);
        Scale(dialogDelete, dialogIndex == 1, instant);
    }

    private static void Scale(UnityEngine.UI.Button button, bool on, bool instant)
    {
        if (button == null) return;
        var rect = (RectTransform)button.transform;
        rect.DOKill();
        float scale = on ? 1.08f : 1f;
        if (instant) rect.localScale = Vector3.one * scale;
        else rect.DOScale(scale, .16f).SetEase(Ease.OutCubic).SetUpdate(true);
    }

    private void RefreshHint()
    {
        if (hint == null) return;
        hint.enabled = mode != Mode.DifficultyDialog;
        bool denied = deniedUntil > 0f;
        hint.color = denied ? TrainingBoardStyle.Warning : TrainingBoardStyle.SecondaryText;
        string template = denied ? deniedMessage
            : mode == Mode.DeleteDialog ? DialogHint
            : onDelete ? DeleteHint
            : summaries.Length > selected && summaries[selected].exists ? ListHint : EmptyHint;
        InputBindingHint.Bind(hint, template);
    }

    private static string Date(DateTime local) =>
        local == DateTime.MinValue ? "기록 없음" : local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static string PlayTime(float seconds)
    {
        int minutes = Mathf.Max(0, Mathf.FloorToInt(seconds / 60f));
        return minutes >= 60
            ? (minutes / 60).ToString(CultureInfo.InvariantCulture) + "시간 " + (minutes % 60).ToString(CultureInfo.InvariantCulture) + "분"
            : minutes.ToString(CultureInfo.InvariantCulture) + "분";
    }

    #endregion

    private static void Play(FeedbackDataSO feedback)
    {
        if (feedback != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.PlayExact(feedback, Vector3.zero, Quaternion.identity);
    }

    private void OnDisable()
    {
        foreach (var view in slots)
            if (view != null && view.root != null) { view.root.DOKill(); view.root.localScale = Vector3.one; }
        if (dialogCancel != null) { dialogCancel.transform.DOKill(); dialogCancel.transform.localScale = Vector3.one; }
        if (dialogDelete != null) { dialogDelete.transform.DOKill(); dialogDelete.transform.localScale = Vector3.one; }
        if (reserveButton != null) reserveButton.transform.DOKill();
        if (activeDutyButton != null) activeDutyButton.transform.DOKill();
        if (IsActive) Release();
    }
}
