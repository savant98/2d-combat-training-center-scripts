using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 잠긴 문 보안 키패드 UI(단말기 Sci-Fi 홀로그램 스타일).
/// 색상 이름 글자 없이 색깔 슬롯과 색깔 숫자만으로 암구호를 입력하며, 마우스 클릭·드래그·방향키·직접 숫자 키 입력을 모두 지원한다.
/// </summary>
public sealed class CombatSecretKeypad : MonoBehaviour, IUIInputReceiver
{
    private const int SlotCount = CombatSecretEventSO.ColorCount;
    private const int FirstKey = SlotCount;
    private const int ClearKey = FirstKey + 9;
    private const int ZeroKey = FirstKey + 10;
    private const int SubmitKey = FirstKey + 11;

    [Header("단말기 외형·연출")]
    [SerializeField] private TitlePanelMotion panelMotion;
    [SerializeField] private CanvasGroup backdropGroup;
    [SerializeField] private RectTransform slotBarRoot;
    [SerializeField] private RectTransform scanLine;
    [SerializeField] private float scanRange = 290f;

    [Header("슬롯·키패드")]
    [SerializeField] private TMP_Text[] slotValues;
    [SerializeField] private Image[] slotWells;
    [SerializeField] private RectTransform[] keys;
    [SerializeField] private RectTransform selection;
    [SerializeField] private RectTransform carriedChip;
    [SerializeField] private TMP_Text carriedText;
    [SerializeField] private TMP_Text status;

    [Header("UI 피드백")]
    [SerializeField] private FeedbackDataSO openFeedback;
    [SerializeField] private FeedbackDataSO moveFeedback;
    [SerializeField] private FeedbackDataSO confirmFeedback;
    [SerializeField] private FeedbackDataSO cancelFeedback;
    [SerializeField] private FeedbackDataSO errorFeedback;
    [SerializeField] private FeedbackDataSO unlockFeedback;

    private readonly int[] entries = new int[SlotCount];
    private Func<int[], bool> submit;
    private UIManager ui;
    private int focus = FirstKey;
    private int previousSlot;
    private int heldDigit = -1;
    private bool dragging;
    private bool active;
    private float errorShakeTimer;
    private Vector2 slotBarHome;
    private bool cachedHome;

    public bool IsActive => active;

    private void Awake()
    {
        if (slotBarRoot != null) { slotBarHome = slotBarRoot.anchoredPosition; cachedHome = true; }
    }

    public void Open(Func<int[], bool> accept)
    {
        if (!cachedHome && slotBarRoot != null) { slotBarHome = slotBarRoot.anchoredPosition; cachedHome = true; }
        submit = accept;
        Array.Fill(entries, -1);
        heldDigit = -1;
        dragging = false;
        focus = FirstKey;
        previousSlot = 0;
        errorShakeTimer = 0f;
        active = true;
        ui = UIManager.Instance;
        ui?.PushInputTarget(this, UIInputLayer.Gameplay);
        if (backdropGroup != null) backdropGroup.alpha = 1f;
        if (panelMotion != null) panelMotion.Open();
        SetStatus("암구호 입력 대기", TrainingBoardStyle.SecondaryText);
        RefreshSlots();
        Highlight();
        PlayFeedback(openFeedback);
    }

    private bool AcceptsInput => active && (ui == null || ui.IsCurrentInputTarget(this));

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        if (panelMotion != null) panelMotion.Advance(dt);

        if (scanLine != null)
        {
            float y = Mathf.Repeat(Time.unscaledTime * 86f, scanRange * 2f) - scanRange;
            scanLine.anchoredPosition = new Vector2(0f, -y);
        }

        if (errorShakeTimer > 0f && slotBarRoot != null)
        {
            errorShakeTimer = Mathf.Max(0f, errorShakeTimer - dt);
            float t = errorShakeTimer / 0.32f;
            float offset = Mathf.Sin(t * Mathf.PI * 6f) * 11f * t;
            slotBarRoot.anchoredPosition = slotBarHome + new Vector2(offset, 0f);
            if (errorShakeTimer <= 0f) slotBarRoot.anchoredPosition = slotBarHome;
        }

        if (AcceptsInput && !dragging) PollDirectNumberKeys();
    }

    private void PollDirectNumberKeys()
    {
        var kb = Keyboard.current;
        if (kb == null) return;

        int typed = ReadTypedDigit(kb);
        if (typed >= 0)
        {
            entries[previousSlot] = typed;
            heldDigit = -1;
            previousSlot = (previousSlot + 1) % SlotCount;
            focus = previousSlot;
            SetStatus("암구호 입력 중", TrainingBoardStyle.SecondaryText);
            RefreshSlots();
            Highlight();
            PlayFeedback(confirmFeedback);
            return;
        }

        if (kb.backspaceKey.wasPressedThisFrame || kb.deleteKey.wasPressedThisFrame)
        {
            Clear();
            PlayFeedback(cancelFeedback);
        }
    }

    private static int ReadTypedDigit(Keyboard kb)
    {
        if (kb.digit0Key.wasPressedThisFrame || kb.numpad0Key.wasPressedThisFrame) return 0;
        if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) return 1;
        if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) return 2;
        if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) return 3;
        if (kb.digit4Key.wasPressedThisFrame || kb.numpad4Key.wasPressedThisFrame) return 4;
        if (kb.digit5Key.wasPressedThisFrame || kb.numpad5Key.wasPressedThisFrame) return 5;
        if (kb.digit6Key.wasPressedThisFrame || kb.numpad6Key.wasPressedThisFrame) return 6;
        if (kb.digit7Key.wasPressedThisFrame || kb.numpad7Key.wasPressedThisFrame) return 7;
        if (kb.digit8Key.wasPressedThisFrame || kb.numpad8Key.wasPressedThisFrame) return 8;
        if (kb.digit9Key.wasPressedThisFrame || kb.numpad9Key.wasPressedThisFrame) return 9;
        return -1;
    }

    public void OnMove(Vector2 move)
    {
        if (!AcceptsInput) return;
        int before = focus;
        if (Mathf.Abs(move.x) >= Mathf.Abs(move.y))
        {
            int step = move.x > 0f ? 1 : -1;
            if (focus < SlotCount) focus = (focus + step + SlotCount) % SlotCount;
            else
            {
                int rowStart = FirstKey + (focus - FirstKey) / 3 * 3;
                focus = rowStart + (focus - rowStart + step + 3) % 3;
            }
        }
        else if (move.y > 0f)
            focus = focus < SlotCount ? SubmitKey : focus < FirstKey + 3 ? previousSlot : focus - 3;
        else
            focus = focus < SlotCount ? FirstKey + Mathf.Min(focus, 2) : focus > ClearKey - 1 ? previousSlot : focus + 3;
        if (focus != before) PlayFeedback(moveFeedback);
        Highlight();
    }

    public void OnConfirm() => Press(focus);

    public void OnCancel()
    {
        PlayFeedback(cancelFeedback);
        Close();
    }

    internal void Hover(int index)
    {
        if (!AcceptsInput) return;
        if (focus != index)
        {
            focus = index;
            PlayFeedback(moveFeedback);
        }
        Highlight();
    }

    internal void Press(int index)
    {
        if (!AcceptsInput || dragging) return;
        focus = index;
        if (index < SlotCount) Place(index);
        else if (index == ClearKey) Clear();
        else if (index == SubmitKey) Submit();
        else Pick(DigitFor(index));
        if (active) Highlight();
    }

    private static int DigitFor(int index) => index == ZeroKey ? 0
        : index >= FirstKey && index < ClearKey ? index - FirstKey + 1 : -1;

    private void Pick(int digit)
    {
        if (digit < 0) return;
        heldDigit = digit;
        focus = previousSlot;
        SetStatus("색상 슬롯에 배치하세요", TrainingBoardStyle.LineBright);
        PlayFeedback(confirmFeedback);
        Highlight();
    }

    private void Place(int slot)
    {
        previousSlot = slot;
        if (heldDigit < 0) return;
        entries[slot] = heldDigit;
        heldDigit = -1;
        SetStatus("배치 완료", TrainingBoardStyle.SecondaryText);
        PlayFeedback(confirmFeedback);
        RefreshSlots();
    }

    private void Clear()
    {
        heldDigit = -1;
        entries[focus < SlotCount ? focus : previousSlot] = -1;
        SetStatus("슬롯 초기화", TrainingBoardStyle.SecondaryText);
        RefreshSlots();
        Highlight();
    }

    private void Submit()
    {
        if (submit != null && submit(entries))
        {
            PlayFeedback(unlockFeedback != null ? unlockFeedback : confirmFeedback);
            Close();
            return;
        }
        errorShakeTimer = 0.32f;
        SetStatus("암구호가 일치하지 않습니다", new Color32(255, 98, 98, 255));
        PlayFeedback(errorFeedback != null ? errorFeedback : cancelFeedback);
    }

    internal void BeginDrag(int index, PointerEventData point)
    {
        if (!AcceptsInput || DigitFor(index) < 0) return;
        Pick(DigitFor(index));
        dragging = true;
        MoveDrag(point);
    }

    internal void MoveDrag(PointerEventData point)
    {
        if (dragging && carriedChip != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(
            (RectTransform)carriedChip.parent, point.position, point.pressEventCamera, out var local))
            carriedChip.anchoredPosition = local;
    }

    internal void EndDrag(PointerEventData point)
    {
        if (!dragging) return;
        dragging = false;
        for (int slot = 0; slot < SlotCount; slot++)
        {
            if (keys == null || slot >= keys.Length || keys[slot] == null) continue;
            if (!RectTransformUtility.RectangleContainsScreenPoint(keys[slot], point.position, point.pressEventCamera)) continue;
            focus = slot;
            Place(slot);
            break;
        }
        Highlight();
    }

    private void Highlight()
    {
        if (keys == null || focus < 0 || focus >= keys.Length || keys[focus] == null) return;
        if (focus < SlotCount) previousSlot = focus;
        if (selection != null)
        {
            var target = keys[focus];
            Vector3 worldCenter = target.TransformPoint(target.rect.center);
            var parent = selection.parent as RectTransform;
            if (parent != null)
                selection.anchoredPosition = (Vector2)parent.InverseTransformPoint(worldCenter);
            else
                selection.anchoredPosition = target.anchoredPosition;
            selection.sizeDelta = target.rect.size + new Vector2(8f, 8f);
        }
        if (carriedChip != null)
        {
            if (!dragging)
            {
                var target = keys[focus];
                var parent = carriedChip.parent as RectTransform;
                Vector2 pos = parent != null
                    ? (Vector2)parent.InverseTransformPoint(target.TransformPoint(target.rect.center))
                    : target.anchoredPosition;
                carriedChip.anchoredPosition = pos + new Vector2(30f, 36f);
            }
            carriedChip.gameObject.SetActive(heldDigit >= 0);
            if (heldDigit >= 0 && carriedText != null) carriedText.text = heldDigit.ToString();
        }
    }

    private void RefreshSlots()
    {
        if (slotValues == null) return;
        for (int slot = 0; slot < entries.Length && slot < slotValues.Length; slot++)
        {
            var label = slotValues[slot];
            if (label == null) continue;
            bool filled = entries[slot] >= 0;
            label.text = filled ? entries[slot].ToString() : "-";
            Color slotColor = CombatSecretEventSO.Color(slot);
            label.color = filled ? slotColor : (slot == 3 ? new Color(0.24f, 0.30f, 0.36f, 0.72f) : new Color(slotColor.r, slotColor.g, slotColor.b, 0.45f));
            if (slotWells != null && slot < slotWells.Length && slotWells[slot] != null)
                slotWells[slot].color = CombatSecretEventSO.SlotBackingColor(slot);
        }
    }

    private void SetStatus(string text, Color color)
    {
        if (status == null) return;
        status.color = color;
        status.text = DungeonUiText.Static(text);
    }

    private static void PlayFeedback(FeedbackDataSO feedback)
    {
        if (feedback == null || FeedbackPlayer.Instance == null) return;
        var cam = Camera.main;
        FeedbackPlayer.Instance.Play(feedback, cam != null ? cam.transform.position : Vector3.zero);
    }

    public void Close()
    {
        Release();
        Destroy(gameObject);
    }

    private void OnDisable() => Release();

    private void Release()
    {
        if (!active) return;
        active = false;
        submit = null;
        ui?.RemoveInputTarget(this);
        ui = null;
    }
}
