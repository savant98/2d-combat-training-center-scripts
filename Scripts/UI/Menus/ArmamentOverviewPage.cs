using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 업그레이드 메뉴를 열면 처음 보이는 무장 개요 페이지(2026-11-18).
/// 사용자 지시: "무기 교체 기능과 Upgrade를 한눈에 볼 수 있도록 … 무기 버튼을 누르면 상세 업그레이드 페이지 혹은 교체 페이지가 나오는 거지."
/// - 왼쪽 열 = 근접 자리, 오른쪽 열 = 원거리 자리. 주무기와 보조 노드는 교체 페이지, Gear 노드는 각 기술의 상세 페이지로 연결한다.
/// - 2026-11-18 2차: 사용자 지시 "이제 이전 UpgradeMenu는 삭제해"로 옛 8칸 강화 격자와 '전체 업그레이드 목록' 버튼을 지웠다. 구매는 상세 페이지에서만 한다.
/// - 이 페이지에서 X를 누르면 UpgradeMenu의 기존 닫기 처리(능력 중단·Animator·카메라·HUD)로 메뉴를 닫는다.
/// UpgradeMenu와는 OpenFromMenu로 받은 콜백만 주고받는다(UpgradeMenu가 이 페이지를 알고, 이 페이지는 UpgradeMenu의 내부를 모른다).
/// </summary>
[DisallowMultipleComponent]
public sealed class ArmamentOverviewPage : UpgradeMenuPage
{
    [Header("Tree")]
    [Tooltip("왼쪽부터 무기 자리 열(근접, 원거리). 열마다 장착 무장 + Gear 1~4 원이 선택 대상이 된다")]
    [SerializeField] private ArmamentTreeColumn[] columns = Array.Empty<ArmamentTreeColumn>();

    [SerializeField] private ArmamentTreeNode[] secondaryNodes = Array.Empty<ArmamentTreeNode>();

    [SerializeField] private RectTransform closeButton;
    [SerializeField] private Image closeFocus;

    [Header("Node Preview")]
    [SerializeField] private TextMeshProUGUI previewTag, previewName, previewStatus, previewDescription;
    private int previewIndex = -1;

    [Header("Child Pages")]
    [SerializeField] private ArmamentSwapPage swapPage;
    [SerializeField] private WeaponDetailPage detailPage;

    [Header("Notice")]
    [Tooltip("비어 있는 Gear 단계를 골랐을 때 잠깐 보이는 안내")]
    [SerializeField] private TextMeshProUGUI noticeText;
    [SerializeField, Min(0f)] private float noticeDuration = 1.4f;
    [SerializeField] private FeedbackDataSO emptyStageFeedback;

    // 선택 대상 순서대로: 열과 단계(0 = 장착 무장, 1~4 = Gear, WeaponSet.SecondarySlot = 보조 무기).
    private readonly List<ArmamentTreeColumn> targetColumns = new List<ArmamentTreeColumn>();
    private readonly List<int> targetStages = new List<int>();
    private Action closeMenu;
    private Action refreshCurrency;
    private PlayerWeaponAbility observed;
    private Sequence noticeSequence;
    private bool initialized;

    protected override void Awake()
    {
        var rects = new List<RectTransform>();
        var marks = new List<Image>();
        foreach (var column in columns)
        {
            if (column == null) continue;
            for (int stage = 0; stage <= ArmamentTreeColumn.StageCount; stage++)
            {
                var node = column.GetNode(stage);
                if (node == null || node.Button == null || node.Highlight == null)
                {
                    Debug.LogError($"[{name}] {column.name}의 {stage}단계 원 연결이 비어 있습니다.", this);
                    continue;
                }
                rects.Add(node.Button);
                marks.Add(node.Highlight);
                targetColumns.Add(column);
                targetStages.Add(stage);
            }
        }
        for (int i = 0; i < secondaryNodes.Length && i < columns.Length; i++)
        {
            var node = secondaryNodes[i];
            if (node == null || node.Button == null || node.Highlight == null) continue;
            rects.Add(node.Button); marks.Add(node.Highlight); targetColumns.Add(columns[i]); targetStages.Add(WeaponSet.SecondarySlot);
        }
        if (closeButton != null && closeFocus != null)
        {
            rects.Add(closeButton);
            marks.Add(closeFocus);
        }
        buttons = rects.ToArray();
        images = marks.ToArray();
        base.Awake();
        OnSelected += HandleSelected;
        OnCanceled += HandleCanceled;
        if (noticeText != null) noticeText.alpha = 0f;
        initialized = buttons.Length > 0;
    }

    private void OnDestroy()
    {
        OnSelected -= HandleSelected;
        OnCanceled -= HandleCanceled;
        Observe(null);
        noticeSequence?.Kill();
    }

    private void OnDisable() => CloseAllPages();

    #region UpgradeMenu Entry
    /// <summary>
    /// UpgradeMenu.OpenMenu가 자기 Open 뒤에 부른다. 이 페이지를 입력 스택 맨 위에 올린다. 열 수 없으면 false(UpgradeMenu가 메뉴를 닫는다).
    /// closeMenu: 이 페이지에서 X로 메뉴를 닫을 때, refreshCurrency: 재화(훈련 필증) 표시 갱신.
    /// </summary>
    public bool OpenFromMenu(Action onCloseMenu, Action onRefreshCurrency)
    {
        if (!initialized || !isActiveAndEnabled || UIManager.Instance == null) return false;
        closeMenu = onCloseMenu;
        refreshCurrency = onRefreshCurrency;
        CloseChildren();
        HideNotice();
        var ability = FindWeaponAbility();
        Observe(ability);
        Refresh();
        ShowPage(true);
        Open();
        FocusSilently(DefaultIndex(ability));
        return true;
    }

    /// <summary>
    /// UpgradeMenu가 닫힐 때(Close·OnDisable) 부른다. 하위 페이지와 이 페이지를 입력 스택에서 내린다.
    /// 보이는 화면은 그대로 두어 보드가 접히는 닫기 연출과 함께 사라지게 하고, 다음에 열 때 다시 맞춘다.
    /// </summary>
    public void CloseAllPages()
    {
        CloseChildren();
        HideNotice();
        Observe(null);
        Close();
    }

    // 하위 페이지(교체·상세)가 닫히며 이 페이지로 돌아올 때 부른다.
    public void ReturnFromChild(int focusIndex)
    {
        if (!IsActive) return;
        Refresh();
        refreshCurrency?.Invoke();
        ShowPage();
        FocusSilently(focusIndex);
    }

    // 상세 페이지에서 구매한 뒤 보드 위의 재화 표시를 맞춘다.
    public void RefreshCurrency() => refreshCurrency?.Invoke();
    #endregion

    protected override int FindDirectionalIndex(int from, Vector2 direction)
    {
        // 연결선으로 이어진 노드를 먼저 고르고, 정한 이웃이 없으면 화면에서 가까운 노드와 반대 트리로 이동한다.
        // 아래쪽 두 노드(보조 무기, 4단계 기술)는 주무기 양옆에 마주 보고 놓인다. 4단계 기술은 3단계 바로 아래다.
        int next = -1;
        if (from >= 0 && from < targetColumns.Count && direction.sqrMagnitude > .01f)
        {
            int stage = targetStages[from];
            bool lower = stage == PlayerWeaponAbility.MaxGearStage || stage == WeaponSet.SecondarySlot;
            if (Mathf.Abs(direction.x) > Mathf.Abs(direction.y))
            {
                if (stage == 0) next = FindInColumn(from, direction.x < 0f ? 1 : 3);
                else if (lower) next = FindArmament(from, direction.x);
            }
            else if (direction.y > 0f)
            {
                if (stage == 0) next = FindInColumn(from, 2);
                else if (lower) next = FindInColumn(from, stage == WeaponSet.SecondarySlot ? 0 : 3);
            }
            else if (stage == 0) next = FindInColumn(from, WeaponSet.SecondarySlot);
            else if (lower) next = closeButton != null && IsNavigable(targetColumns.Count) ? targetColumns.Count : -1;
            else
            {
                if (stage == 3) next = FindInColumn(from, 4);
                if (next < 0) next = FindInColumn(from, 0);
            }
        }
        return next >= 0 ? next : base.FindDirectionalIndex(from, direction);
    }

    private int FindInColumn(int from, int stage)
    {
        for (int i = 0; i < targetColumns.Count; i++)
            if (targetColumns[i] == targetColumns[from] && targetStages[i] == stage && IsNavigable(i)) return i;
        return -1;
    }

    // 그 방향에서 가장 가까운 주무기.
    private int FindArmament(int from, float direction)
    {
        int closest = -1;
        float best = float.MaxValue;
        for (int i = 0; i < targetColumns.Count; i++)
        {
            if (targetStages[i] != 0 || !IsNavigable(i)) continue;
            float distance = transform.InverseTransformVector(buttons[i].position - buttons[from].position).x * Mathf.Sign(direction);
            if (distance > 1f && distance < best) { best = distance; closest = i; }
        }
        return closest;
    }

    protected override void LateUpdate()
    {
        base.LateUpdate();
        if (IsActive && IsVisible && currentIndex != previewIndex) RefreshPreview();
    }

    private void RefreshPreview()
    {
        previewIndex = currentIndex;
        bool hasNode = currentIndex >= 0 && currentIndex < targetColumns.Count;
        var column = hasNode ? targetColumns[currentIndex] : null;
        int stage = hasNode ? targetStages[currentIndex] : -1;
        foreach (var item in columns)
            if (item != null) item.HighlightBranch(item == column ? stage : -1);
        if (previewName == null || previewTag == null || previewStatus == null || previewDescription == null) return;
        if (column == null)
        {
            previewTag.text = "작업대"; previewName.text = "닫기"; previewStatus.text = string.Empty;
            previewDescription.text = "무장 구성을 마치고 로비로 돌아갑니다.";
            return;
        }

        bool secondary = stage == WeaponSet.SecondarySlot;
        var node = secondary ? secondaryNodes[Array.IndexOf(columns, column)] : column.GetNode(stage);
        previewTag.text = CategoryName(column.Category) + "  /  " + (secondary ? "보조 무기" : stage == 0 ? "주무기" : "GEAR " + stage);
        previewName.text = node.Label;
        previewStatus.text = node.Status;
        if (stage == 0) previewDescription.text = ArmamentMenuGuide.CardDescription(column.Armament);
        else if (secondary) previewDescription.text = "이 자리의 보조 무기를 선택하거나 해금합니다.";
        else
        {
            var weapon = column.GetGearWeapon(stage);
            string summary = ArmamentMenuGuide.Gear(weapon).summary;
            previewDescription.text = weapon == null ? "이 무장에는 해당 단계의 기술이 없습니다."
                : string.IsNullOrWhiteSpace(summary) ? "기술 상세에서 효과와 해금 상태를 확인합니다." : summary;
        }
    }

    private void HandleSelected(int index)
    {
        if (!CanReceiveInput || index < 0) return;
        if (closeButton != null && index < buttons.Length && buttons[index] == closeButton)
        {
            HandleCanceled();
            return;
        }
        if (index >= targetColumns.Count) return;
        var column = targetColumns[index];
        int stage = targetStages[index];
        if (column == null) return;

        var ability = FindWeaponAbility();
        if (stage == WeaponSet.SecondarySlot)
        {
            if (swapPage == null) return;
            HidePage();
            if (!swapPage.OpenSecondaryFor(this, ability, column.SetIndex, index)) { ShowPage(); FocusSilently(index); }
            return;
        }
        if (stage == 0)
        {
            if (swapPage == null) return;
            HidePage();
            if (!swapPage.OpenFor(this, ability, column.SetIndex, index))
            {
                ShowPage();
                FocusSilently(index);
                ShowNotice("바꿔 낄 수 있는 " + CategoryName(column.Category) + " 무장이 없습니다.", column.GetNode(0));
            }
            return;
        }

        WeaponBaseSO weapon = column.GetGearWeapon(stage);
        if (weapon == null)
        {
            ShowNotice("이 무장에는 Gear " + stage + "단계 기술이 없습니다.", column.GetNode(stage));
            return;
        }
        if (detailPage == null) return;
        HidePage();
        string armamentName = column.Armament != null ? column.Armament.DisplayName : CategoryName(column.Category);
        if (!detailPage.OpenFor(this, weapon, stage, armamentName, column.Category, index))
        {
            ShowPage();
            FocusSilently(index);
        }
    }

    private void HandleCanceled()
    {
        if (!CanReceiveInput) return;
        // UpgradeMenu의 기존 닫기 처리. 그 안에서 CloseAllPages가 다시 불려 이 페이지도 내려간다.
        if (closeMenu != null) closeMenu.Invoke();
        else CloseAllPages();
    }

    // 하위 페이지는 개요가 열리거나 메뉴가 닫힐 때 보이지 않는 상태이므로 바로 숨긴다(꺼지는 중인 오브젝트에 Tween을 남기지 않는다).
    private void CloseChildren()
    {
        if (swapPage != null) swapPage.ClosePage(true);
        if (detailPage != null) detailPage.ClosePage(true);
    }

    private void Refresh()
    {
        previewIndex = -1;
        var ability = FindWeaponAbility();
        foreach (var column in columns)
            if (column != null) column.Refresh(ability);
        var catalog = ArmamentUnlockCatalogSO.Load();
        for (int i = 0; i < secondaryNodes.Length && i < columns.Length; i++)
        {
            if (secondaryNodes[i] == null || columns[i] == null) continue;
            var weapon = ability != null ? ability.GetWeaponSet(columns[i].SetIndex)?.secondary : null;
            // 빈 보조 무기 칸(해금 전, 2026-11-20 훈련 개편)도 그 상태를 그린다. 고르면 교체 페이지에서 해금·장착한다.
            // HUD와 같은 모습(회색 잠금 링 + 작은 자물쇠)으로 그린다(독립 검토: 원래 노드 재질은 dim = lit = HudSlotNormal이라 밝은 링 그대로였다).
            if (weapon != null) secondaryNodes[i].Show(weapon.weaponSprite, weapon.DisplayName, "교체 가능", true);
            else secondaryNodes[i].ShowLockedEmpty("미장착", "보조 무기 선택",
                catalog != null ? catalog.lockedRingMaterial : null, catalog != null ? catalog.lockGlyph : null);
        }
    }

    private void Observe(PlayerWeaponAbility ability)
    {
        if (observed == ability) return;
        if (observed != null) observed.ArmamentChanged -= HandleArmamentChanged;
        observed = ability;
        if (observed != null) observed.ArmamentChanged += HandleArmamentChanged;
    }

    private void HandleArmamentChanged(int setIndex)
    {
        if (IsActive) Refresh();
    }

    // 처음 선택: 지금 들고 있는 자리의 장착 무장 원
    private int DefaultIndex(PlayerWeaponAbility ability)
    {
        int held = ability != null ? ability.CurrentSetIndex : 0;
        for (int i = 0; i < targetColumns.Count; i++)
            if (targetColumns[i] != null && targetColumns[i].SetIndex == held && targetStages[i] == 0) return i;
        return 0;
    }

    private void ShowNotice(string message, ArmamentTreeNode at)
    {
        if (at != null) PlayFeedbackAt(emptyStageFeedback, at.FeedbackPoint);
        if (noticeText == null) return;
        noticeSequence?.Kill();
        noticeText.text = message;
        noticeText.alpha = 1f;
        noticeSequence = DOTween.Sequence().SetUpdate(true)
            .AppendInterval(noticeDuration)
            .Append(noticeText.DOFade(0f, .3f));
    }

    private void HideNotice()
    {
        noticeSequence?.Kill();
        noticeSequence = null;
        if (noticeText != null) noticeText.alpha = 0f;
    }
}
