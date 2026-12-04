using System;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 훈련전 점검표 홀로그램 시트 위의 개별 점검 항목 한 줄.
/// - 선택 시 어두운 배경 + 밝은 글씨로 색반전 하이라이트를 적용해 현재 선택 항목이 즉시 구분된다.
/// - 체크박스 바로 왼쪽에 메달 아이콘과 필요(또는 투입) 메달 개수를 직관적으로 표시한다.
/// - 잠김(봉인 + 자물쇠) · 해금/미체크(빈 체크박스) · 체크됨(발광 체크마크) 세 상태와 등장·해금·체크·실패 연출을 처리한다.
/// </summary>
[DisallowMultipleComponent]
public sealed class ChecklistRowView : MonoBehaviour
{
    [Header("Interactive Targets")]
    [SerializeField] private RectTransform rowRect;
    [SerializeField] private RectTransform checkboxHitRect;
    [SerializeField] private CanvasGroup rowCanvasGroup;

    [Header("Row Visuals")]
    [SerializeField] private Image rowBackground;
    [SerializeField] private Image rowStripeAccent;
    [SerializeField] private Image rowFlashOverlay;
    [SerializeField] private TrainingHologramGraphic focusFrame;
    [SerializeField] private ChecklistGlyphGraphic bulletGlyph;
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private TextMeshProUGUI statusText;
    [SerializeField] private Image lockedVeil;

    [Header("Cost Badge (Left of Checkbox)")]
    [SerializeField] private Image costBadgeBg;
    [SerializeField] private TrainingHologramGraphic costBadgeFrame;
    [SerializeField] private Image costMedalIcon;
    [SerializeField] private TextMeshProUGUI costValueText;

    [Header("Checkbox Visuals")]
    [SerializeField] private RectTransform checkboxVisualRoot;
    [SerializeField] private Image checkboxSurface;
    [SerializeField] private TrainingHologramGraphic checkboxBorder;
    [SerializeField] private ChecklistGlyphGraphic checkmarkGlyph;

    [Header("Lock Overlay")]
    [SerializeField] private GameObject lockOverlayRoot;
    [SerializeField] private CanvasGroup lockCanvasGroup;
    [SerializeField] private RectTransform lockGear;
    [SerializeField] private RectTransform lockJawLeft;
    [SerializeField] private RectTransform lockJawRight;
    [SerializeField] private ChecklistGlyphGraphic padlockGlyph;

    [Header("Effect")]
    [SerializeField] private ChecklistGlyphGraphic pulseRing;

    // 비선택 상태(밝은 홀로그램 시트 위 어두운 잉크)
    private static readonly Color InkPrimary = new Color32(0x10, 0x26, 0x30, 0xFF);
    private static readonly Color InkMuted = new Color32(0x3B, 0x59, 0x66, 0xFF);
    private static readonly Color InkLocked = new Color32(0x3F, 0x57, 0x62, 0xE6);
    private static readonly Color InkActive = new Color32(0x07, 0x3B, 0x4C, 0xFF);
    private static readonly Color InkCostGold = new Color32(0x74, 0x47, 0x04, 0xFF);
    private static readonly Color InkWarn = new Color32(0xA8, 0x28, 0x1E, 0xFF);

    private static readonly Color RowEven = new Color(0.08f, 0.22f, 0.28f, 0.045f);
    private static readonly Color RowOdd = new Color(0.08f, 0.22f, 0.28f, 0.10f);
    private static readonly Color RowCheckedBg = new Color(0.08f, 0.56f, 0.72f, 0.20f);
    private static readonly Color RowLockedBg = new Color(0.07f, 0.14f, 0.19f, 0.14f);

    // 선택 상태(강한 색반전: 어두운 전술 네이비 바탕 + 밝은 흰색/시안/골드 글씨)
    private static readonly Color RowSelectedBg = new Color32(0x08, 0x23, 0x31, 0xF5);
    private static readonly Color RowSelectedLockedBg = new Color32(0x19, 0x1E, 0x28, 0xF5);
    private static readonly Color SelectedNameColor = new Color32(0xF6, 0xFD, 0xFF, 0xFF);
    private static readonly Color SelectedMutedColor = new Color32(0xB4, 0xE4, 0xF2, 0xFF);
    private static readonly Color SelectedActiveColor = new Color32(0x7C, 0xF7, 0xFF, 0xFF);
    private static readonly Color SelectedGoldColor = new Color32(0xFF, 0xDA, 0x7A, 0xFF);
    private static readonly Color SelectedWarnColor = new Color32(0xFF, 0x8A, 0x80, 0xFF);

    private static readonly Color BoxUnlockedFill = new Color(0.92f, 0.98f, 1.0f, 0.82f);
    private static readonly Color BoxSelectedUnlockedFill = new Color(0.11f, 0.30f, 0.39f, 0.95f);
    private static readonly Color BoxCheckedFill = new Color(0.07f, 0.36f, 0.46f, 0.96f);
    private static readonly Color BoxLockedFill = new Color(0.11f, 0.18f, 0.24f, 0.90f);
    private static readonly Color CheckmarkColor = new Color32(0x7C, 0xF7, 0xFF, 0xFF);
    private static readonly Color UnlockGold = new Color32(0xFF, 0xD1, 0x66, 0xFF);
    private static readonly Color RefundGreen = new Color32(0x4D, 0xE8, 0x92, 0xFF);
    private static readonly Color FailRed = new Color32(0xFF, 0x4D, 0x3D, 0xFF);

    private int rowIndex;
    private PreTrainingChecklistCatalogSO.Entry entry;
    private Action<int> hoverCallback;
    private Action<int> rowClickCallback;
    private Action<int> checkboxClickCallback;
    private bool pointerBound;
    private bool isSelected;
    private bool isAlternate;
    private bool lastUnlocked;
    private bool lastChecked;
    private bool lastCanAfford = true;

    private Vector2 gearHome;
    private Vector2 jawLeftHome;
    private Vector2 jawRightHome;
    private Vector2 padlockHome;
    private bool homesCached;

    private Sequence actionSequence;
    private Sequence pulseSequence;
    private Sequence revealSequence;
    private Tween checkTween;

    public RectTransform RowRect => rowRect != null ? rowRect : (RectTransform)transform;
    public PreTrainingChecklistCatalogSO.Entry Entry => entry;
    public int RowIndex => rowIndex;

    public void Bind(int index, PreTrainingChecklistCatalogSO.Entry data, bool alternateStripe, Sprite medalSprite,
        Action<int> onHover, Action<int> onRowClick, Action<int> onCheckboxClick)
    {
        rowIndex = index;
        entry = data;
        isAlternate = alternateStripe;
        hoverCallback = onHover;
        rowClickCallback = onRowClick;
        checkboxClickCallback = onCheckboxClick;

        CacheHomes();
        BindPointerEvents();

        if (nameText != null) nameText.text = data != null ? data.displayName : string.Empty;
        if (costMedalIcon != null && medalSprite != null) costMedalIcon.sprite = medalSprite;
    }

    public void RefreshVisual(bool unlocked, bool isChecked, bool selected, bool canAfford, bool instant)
    {
        CacheHomes();
        lastUnlocked = unlocked;
        lastChecked = isChecked;
        lastCanAfford = canAfford;
        isSelected = selected;

        ApplyPalette(instant);

        if (checkmarkGlyph != null && (instant || checkTween == null || !checkTween.IsActive()))
        {
            checkmarkGlyph.gameObject.SetActive(unlocked && isChecked);
            checkmarkGlyph.Progress = unlocked && isChecked ? 1f : 0f;
            checkmarkGlyph.color = CheckmarkColor;
        }

        if (lockOverlayRoot != null && (instant || actionSequence == null || !actionSequence.IsActive()))
        {
            lockOverlayRoot.SetActive(!unlocked);
            ResetLockParts();
        }
    }

    public void SetSelected(bool selected, bool instant = false)
    {
        if (isSelected == selected && !instant) return;
        isSelected = selected;
        ApplyPalette(instant);
    }

    private void ApplyPalette(bool instant)
    {
        bool unlocked = lastUnlocked;
        bool isChecked = lastChecked;
        bool canAfford = lastCanAfford;
        bool selected = isSelected;

        // 1. 행 배경(선택 시 강한 어두운 색반전)
        if (rowBackground != null)
        {
            Color targetBg = selected
                ? (!unlocked ? RowSelectedLockedBg : RowSelectedBg)
                : (!unlocked ? RowLockedBg : isChecked ? RowCheckedBg : (isAlternate ? RowOdd : RowEven));
            TintGraphic(rowBackground, targetBg, instant, 0.10f);
        }

        // 2. 좌측 강조 띠
        if (rowStripeAccent != null)
        {
            Color stripe = selected
                ? (!unlocked ? UnlockGold : TrainingBoardStyle.LineBright)
                : (!unlocked ? new Color(0.24f, 0.34f, 0.40f, 0.45f)
                    : isChecked ? TrainingBoardStyle.Line : new Color(0.20f, 0.44f, 0.54f, 0.38f));
            TintGraphic(rowStripeAccent, stripe, instant, 0.10f);
        }

        // 3. 잠금 베일(선택 시 반전 배경을 흐리지 않도록 숨김)
        if (lockedVeil != null)
            lockedVeil.gameObject.SetActive(!unlocked && !selected);

        // 4. 항목 이름 & 상태 문구(선택 시 밝은 색반전)
        if (nameText != null)
        {
            Color targetName = selected
                ? SelectedNameColor
                : (!unlocked ? InkLocked : isChecked ? InkActive : InkPrimary);
            TintGraphic(nameText, targetName, instant, 0.10f);
        }

        if (statusText != null && entry != null)
        {
            if (!unlocked)
            {
                statusText.text = canAfford ? "잠금 상태  ·  잠금 해제 필요" : "잠금 상태  ·  훈련 메달 부족";
                Color col = selected ? (canAfford ? SelectedGoldColor : SelectedWarnColor) : (canAfford ? InkCostGold : InkWarn);
                TintGraphic(statusText, col, instant, 0.10f);
            }
            else if (isChecked)
            {
                statusText.text = "적용 중  ·  해제 시 전액 환불";
                Color col = selected ? SelectedActiveColor : new Color(0.05f, 0.43f, 0.52f, 1f);
                TintGraphic(statusText, col, instant, 0.10f);
            }
            else
            {
                statusText.text = canAfford ? "해금됨  ·  체크하여 활성화" : "해금됨  ·  훈련 메달 부족";
                Color col = selected ? (canAfford ? SelectedMutedColor : SelectedWarnColor) : (canAfford ? InkMuted : InkWarn);
                TintGraphic(statusText, col, instant, 0.10f);
            }
        }

        // 5. 좌측 원형 글머리
        if (bulletGlyph != null)
        {
            bulletGlyph.Filled = isChecked || selected;
            bulletGlyph.Progress = isChecked ? 1f : (selected ? 0.55f : 0f);
            Color bCol = selected
                ? (!unlocked ? UnlockGold : TrainingBoardStyle.LineBright)
                : (!unlocked ? new Color(0.32f, 0.44f, 0.50f, 0.68f)
                    : isChecked ? new Color(0.06f, 0.54f, 0.68f, 1f)
                    : new Color(0.14f, 0.32f, 0.40f, 0.88f));
            bulletGlyph.color = bCol;
        }

        // 6. 체크박스 바로 왼쪽의 메달 비용 배지
        if (entry != null)
        {
            int cost = unlocked ? entry.equipCost : entry.unlockCost;
            if (costValueText != null)
            {
                costValueText.text = cost.ToString("N0");
                Color numCol = selected
                    ? (!canAfford && !isChecked ? SelectedWarnColor : isChecked ? RefundGreen : SelectedGoldColor)
                    : (!canAfford && !isChecked ? InkWarn : isChecked ? new Color(0.04f, 0.42f, 0.36f, 1f) : InkCostGold);
                TintGraphic(costValueText, numCol, instant, 0.10f);
            }
            if (costMedalIcon != null)
            {
                Color iconCol = !canAfford && !isChecked
                    ? (selected ? SelectedWarnColor : InkWarn)
                    : isChecked ? (selected ? RefundGreen : new Color(0.07f, 0.54f, 0.44f, 1f))
                    : (selected ? UnlockGold : new Color32(0xA4, 0x6A, 0x08, 0xFF));
                TintGraphic(costMedalIcon, iconCol, instant, 0.10f);
            }
            if (costBadgeBg != null)
            {
                Color pillBg = selected
                    ? new Color(0.10f, 0.28f, 0.38f, 0.94f)
                    : (isChecked ? new Color(0.07f, 0.44f, 0.48f, 0.18f) : new Color(0.07f, 0.18f, 0.24f, 0.13f));
                TintGraphic(costBadgeBg, pillBg, instant, 0.10f);
            }
            if (costBadgeFrame != null)
            {
                Color pillFrame = selected
                    ? (!canAfford && !isChecked ? FailRed : isChecked ? RefundGreen : UnlockGold)
                    : (!canAfford && !isChecked ? new Color(0.75f, 0.24f, 0.20f, 0.75f)
                        : isChecked ? new Color(0.08f, 0.54f, 0.58f, 0.80f) : new Color(0.14f, 0.34f, 0.42f, 0.55f));
                TintGraphic(costBadgeFrame, pillFrame, instant, 0.10f);
            }
        }

        // 7. 체크박스 바탕 & 테두리
        if (checkboxSurface != null)
        {
            Color cbFill = !unlocked ? BoxLockedFill
                : isChecked ? BoxCheckedFill
                : (selected ? BoxSelectedUnlockedFill : BoxUnlockedFill);
            TintGraphic(checkboxSurface, cbFill, instant, 0.10f);
        }
        if (checkboxBorder != null)
        {
            Color cbFrame = selected
                ? (!unlocked ? UnlockGold : TrainingBoardStyle.LineBright)
                : (!unlocked ? new Color(0.32f, 0.44f, 0.52f, 0.90f)
                    : isChecked ? TrainingBoardStyle.LineBright
                    : new Color(0.11f, 0.30f, 0.38f, 0.95f));
            TintGraphic(checkboxBorder, cbFrame, instant, 0.10f);
        }

        // 8. 선택 포커스 프레임 & 미세 스케일
        if (focusFrame != null)
        {
            Color targetFrame = selected
                ? (!unlocked ? UnlockGold : TrainingBoardStyle.LineBright)
                : new Color(0.17f, 0.78f, 0.89f, 0f);
            TintGraphic(focusFrame, targetFrame, instant, 0.10f);
        }

        var targetRect = RowRect;
        if (targetRect != null)
        {
            targetRect.DOKill();
            float scale = selected ? 1.012f : 1f;
            if (instant) targetRect.localScale = Vector3.one * scale;
            else targetRect.DOScale(scale, 0.13f).SetEase(Ease.OutCubic).SetUpdate(true);
        }
    }

    /// <summary>상위 항목 잠금 해제로 하위 항목이 새로 표시될 때 부드러운 등장 연출을 재생한다.</summary>
    public void PlayRevealAnimation()
    {
        CacheHomes();
        revealSequence?.Kill();
        if (rowCanvasGroup != null) rowCanvasGroup.alpha = 0f;
        var rect = RowRect;
        rect.localScale = new Vector3(0.96f, 0.92f, 1f);

        revealSequence = DOTween.Sequence().SetUpdate(true);
        if (rowCanvasGroup != null)
            revealSequence.Join(rowCanvasGroup.DOFade(1f, 0.28f).SetEase(Ease.OutQuad));
        revealSequence.Join(rect.DOScale(isSelected ? 1.012f : 1f, 0.28f).SetEase(Ease.OutBack));
        PlayRowSweepFlash(TrainingBoardStyle.LineBright, 0.34f);
    }

    public void PlayUnlockAnimation(Action onComplete = null)
    {
        CacheHomes();
        KillActiveTweens();

        if (lockOverlayRoot != null) lockOverlayRoot.SetActive(true);
        ResetLockParts();
        if (checkmarkGlyph != null)
        {
            checkmarkGlyph.gameObject.SetActive(false);
            checkmarkGlyph.Progress = 0f;
        }

        actionSequence = DOTween.Sequence().SetUpdate(true);

        if (lockGear != null)
        {
            actionSequence.Append(lockGear.DOLocalRotate(new Vector3(0f, 0f, -15f), 0.08f).SetEase(Ease.OutQuad));
            actionSequence.Append(lockGear.DOLocalRotate(new Vector3(0f, 0f, 165f), 0.22f, RotateMode.FastBeyond360).SetEase(Ease.InOutCubic));
        }

        if (padlockGlyph != null)
        {
            actionSequence.Insert(0f, padlockGlyph.rectTransform.DOShakeAnchorPos(0.14f, new Vector2(3.5f, 1.2f), 26, 90f, false, true));
            actionSequence.Insert(0f, DOTween.To(() => padlockGlyph.Progress, v => padlockGlyph.Progress = v, 1f, 0.16f).SetEase(Ease.OutCubic));
        }

        float splitStart = 0.14f;
        if (lockJawLeft != null)
        {
            actionSequence.Insert(splitStart, lockJawLeft.DOAnchorPos(jawLeftHome + new Vector2(-18f, 0f), 0.22f).SetEase(Ease.OutBack));
            actionSequence.Insert(splitStart, lockJawLeft.DOLocalRotate(new Vector3(0f, 0f, 15f), 0.22f).SetEase(Ease.OutCubic));
        }
        if (lockJawRight != null)
        {
            actionSequence.Insert(splitStart, lockJawRight.DOAnchorPos(jawRightHome + new Vector2(18f, 0f), 0.22f).SetEase(Ease.OutBack));
            actionSequence.Insert(splitStart, lockJawRight.DOLocalRotate(new Vector3(0f, 0f, -15f), 0.22f).SetEase(Ease.OutCubic));
        }
        if (lockGear != null)
            actionSequence.Insert(splitStart + 0.08f, lockGear.DOAnchorPos(gearHome + Vector2.down * 14f, 0.20f).SetEase(Ease.InQuad));
        if (padlockGlyph != null)
            actionSequence.Insert(splitStart, padlockGlyph.rectTransform.DOAnchorPos(padlockHome + Vector2.down * 14f, 0.22f).SetEase(Ease.InQuad));
        if (lockCanvasGroup != null)
            actionSequence.Insert(splitStart + 0.06f, lockCanvasGroup.DOFade(0f, 0.20f).SetEase(Ease.InQuad));

        if (checkboxVisualRoot != null)
        {
            actionSequence.InsertCallback(splitStart + 0.08f, () =>
            {
                PlayPulseRing(UnlockGold, 0.36f, true);
                PlayRowSweepFlash(UnlockGold, 0.34f);
            });
            actionSequence.Insert(splitStart + 0.08f, checkboxVisualRoot.DOPunchScale(Vector3.one * 0.22f, 0.28f, 6, 0.6f));
        }

        actionSequence.OnComplete(() =>
        {
            if (lockOverlayRoot != null) lockOverlayRoot.SetActive(false);
            ResetLockParts();
            onComplete?.Invoke();
        });
    }

    public void PlayCheckAnimation(bool nowChecked)
    {
        CacheHomes();
        checkTween?.Kill();

        if (checkboxVisualRoot != null)
        {
            checkboxVisualRoot.DOKill();
            checkboxVisualRoot.localScale = Vector3.one;
            checkboxVisualRoot.DOPunchScale(Vector3.one * (nowChecked ? 0.20f : -0.10f), 0.24f, 6, 0.6f).SetUpdate(true);
        }

        if (checkmarkGlyph != null)
        {
            checkmarkGlyph.gameObject.SetActive(true);
            checkmarkGlyph.color = CheckmarkColor;
            if (nowChecked)
            {
                checkmarkGlyph.Progress = 0f;
                checkTween = DOTween.To(() => checkmarkGlyph.Progress, v => checkmarkGlyph.Progress = v, 1f, 0.22f)
                    .SetEase(Ease.OutCubic)
                    .SetUpdate(true);
            }
            else
            {
                checkmarkGlyph.Progress = 1f;
                checkTween = DOTween.To(() => checkmarkGlyph.Progress, v => checkmarkGlyph.Progress = v, 0f, 0.16f)
                    .SetEase(Ease.InQuad)
                    .SetUpdate(true)
                    .OnComplete(() =>
                    {
                        if (checkmarkGlyph != null) checkmarkGlyph.gameObject.SetActive(false);
                    });
            }
        }

        PlayPulseRing(nowChecked ? TrainingBoardStyle.LineBright : RefundGreen, 0.30f, nowChecked);
        PlayRowSweepFlash(nowChecked ? TrainingBoardStyle.LineBright : RefundGreen, 0.26f);
    }

    public void PlayFailShake()
    {
        CacheHomes();
        if (checkboxVisualRoot != null)
        {
            checkboxVisualRoot.DOKill();
            checkboxVisualRoot.localScale = Vector3.one;
            checkboxVisualRoot.DOShakeAnchorPos(0.28f, new Vector2(8f, 0f), 28, 0f, false, true).SetUpdate(true);
        }
        PlayRowSweepFlash(FailRed, 0.28f);
    }

    private void PlayPulseRing(Color ringColor, float duration, bool expand)
    {
        if (pulseRing == null) return;
        pulseSequence?.Kill();
        pulseRing.gameObject.SetActive(true);
        pulseRing.Progress = expand ? 0.05f : 0.95f;
        Color start = ringColor;
        start.a = 0.95f;
        pulseRing.color = start;

        pulseSequence = DOTween.Sequence().SetUpdate(true);
        pulseSequence.Join(DOTween.To(() => pulseRing.Progress, v => pulseRing.Progress = v, expand ? 1f : 0.05f, duration).SetEase(Ease.OutCubic));
        pulseSequence.Join(pulseRing.DOFade(0f, duration).SetEase(Ease.InQuad));
        pulseSequence.OnComplete(() =>
        {
            if (pulseRing != null) pulseRing.gameObject.SetActive(false);
        });
    }

    private void PlayRowSweepFlash(Color flashColor, float duration)
    {
        if (rowFlashOverlay == null) return;
        rowFlashOverlay.DOKill();
        rowFlashOverlay.gameObject.SetActive(true);
        Color start = flashColor;
        start.a = 0.36f;
        rowFlashOverlay.color = start;
        var rect = rowFlashOverlay.rectTransform;
        rect.localScale = new Vector3(0.05f, 1f, 1f);
        var seq = DOTween.Sequence().SetUpdate(true);
        seq.Join(rect.DOScaleX(1f, duration * 0.55f).SetEase(Ease.OutCubic));
        seq.Join(rowFlashOverlay.DOFade(0f, duration).SetEase(Ease.OutQuad));
        seq.OnComplete(() =>
        {
            if (rowFlashOverlay != null) rowFlashOverlay.gameObject.SetActive(false);
        });
    }

    private static void TintGraphic(Graphic g, Color target, bool instant, float duration)
    {
        if (g == null) return;
        g.DOKill();
        if (instant) g.color = target;
        else g.DOColor(target, duration).SetUpdate(true);
    }

    private void CacheHomes()
    {
        if (homesCached) return;
        homesCached = true;
        if (lockGear != null) gearHome = lockGear.anchoredPosition;
        if (lockJawLeft != null) jawLeftHome = lockJawLeft.anchoredPosition;
        if (lockJawRight != null) jawRightHome = lockJawRight.anchoredPosition;
        if (padlockGlyph != null) padlockHome = padlockGlyph.rectTransform.anchoredPosition;
    }

    private void ResetLockParts()
    {
        if (lockCanvasGroup != null) lockCanvasGroup.alpha = 1f;
        if (lockGear != null) { lockGear.anchoredPosition = gearHome; lockGear.localRotation = Quaternion.identity; }
        if (lockJawLeft != null) { lockJawLeft.anchoredPosition = jawLeftHome; lockJawLeft.localRotation = Quaternion.identity; }
        if (lockJawRight != null) { lockJawRight.anchoredPosition = jawRightHome; lockJawRight.localRotation = Quaternion.identity; }
        if (padlockGlyph != null)
        {
            padlockGlyph.rectTransform.anchoredPosition = padlockHome;
            padlockGlyph.Progress = 0f;
        }
    }

    private void BindPointerEvents()
    {
        if (pointerBound) return;
        pointerBound = true;

        AttachPointer(RowRect.gameObject, () => hoverCallback?.Invoke(rowIndex), () => rowClickCallback?.Invoke(rowIndex));
        if (checkboxHitRect != null && checkboxHitRect != RowRect)
            AttachPointer(checkboxHitRect.gameObject, () => hoverCallback?.Invoke(rowIndex), () => checkboxClickCallback?.Invoke(rowIndex));
    }

    private static void AttachPointer(GameObject target, Action onEnter, Action onClick)
    {
        if (target == null) return;
        if (target.GetComponent<MenuScrollRelay>() == null)
            target.AddComponent<MenuScrollRelay>();

        var trigger = target.GetComponent<EventTrigger>();
        if (trigger == null) trigger = target.AddComponent<EventTrigger>();

        var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        enter.callback.AddListener(_ => onEnter?.Invoke());
        trigger.triggers.Add(enter);

        var click = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
        click.callback.AddListener(data =>
        {
            if (data is PointerEventData p && p.button != PointerEventData.InputButton.Left) return;
            onClick?.Invoke();
        });
        trigger.triggers.Add(click);
    }

    private void KillActiveTweens()
    {
        actionSequence?.Kill();
        actionSequence = null;
        pulseSequence?.Kill();
        pulseSequence = null;
        revealSequence?.Kill();
        revealSequence = null;
        checkTween?.Kill();
        checkTween = null;
    }

    private void OnDisable()
    {
        KillActiveTweens();
        if (rowCanvasGroup != null) rowCanvasGroup.alpha = 1f;
        if (rowFlashOverlay != null)
        {
            rowFlashOverlay.DOKill();
            rowFlashOverlay.gameObject.SetActive(false);
        }
        if (pulseRing != null) pulseRing.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        KillActiveTweens();
    }
}
