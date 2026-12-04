using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

public sealed class CombatSecretKeypad : MonoBehaviour, IUIInputReceiver
{
    private const int SlotCount = CombatSecretEventSO.ColorCount;
    private const int FirstKey = SlotCount;
    private const int ClearKey = FirstKey + 9;
    private const int ZeroKey = FirstKey + 10;
    private const int SubmitKey = FirstKey + 11;

    [SerializeField] private TMP_Text[] slotValues;
    [SerializeField] private RectTransform[] keys;
    [SerializeField] private RectTransform selection;
    [SerializeField] private RectTransform carriedChip;
    [SerializeField] private TMP_Text carriedText;
    [SerializeField] private TMP_Text status;

    private readonly int[] entries = new int[SlotCount];
    private Func<int[], bool> submit;
    private UIManager ui;
    private int focus = FirstKey;
    private int previousSlot;
    private int heldDigit = -1;
    private bool dragging;
    private bool active;

    public bool IsActive => active;

    public void Open(Func<int[], bool> accept)
    {
        submit = accept;
        Array.Fill(entries, -1);
        active = true;
        ui = UIManager.Instance;
        ui?.PushInputTarget(this, UIInputLayer.Gameplay);
        RefreshSlots();
        Highlight();
    }

    private bool AcceptsInput => active && (ui == null || ui.IsCurrentInputTarget(this));

    public void OnMove(Vector2 move)
    {
        if (!AcceptsInput) return;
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
        Highlight();
    }

    public void OnConfirm() => Press(focus);
    public void OnCancel() => Close();

    internal void Hover(int index)
    {
        if (!AcceptsInput) return;
        focus = index;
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
        status.text = "같은 색의 칸을 선택하세요";
        Highlight();
    }

    private void Place(int slot)
    {
        previousSlot = slot;
        if (heldDigit < 0) return;
        entries[slot] = heldDigit;
        heldDigit = -1;
        status.text = "";
        RefreshSlots();
    }

    private void Clear()
    {
        heldDigit = -1;
        entries[focus < SlotCount ? focus : previousSlot] = -1;
        status.text = "";
        RefreshSlots();
        Highlight();
    }

    private void Submit()
    {
        if (submit != null && submit(entries)) { Close(); return; }
        status.text = "암구호가 일치하지 않습니다";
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
        if (dragging && RectTransformUtility.ScreenPointToLocalPointInRectangle(
            (RectTransform)carriedChip.parent, point.position, point.pressEventCamera, out var local))
            carriedChip.anchoredPosition = local;
    }

    internal void EndDrag(PointerEventData point)
    {
        if (!dragging) return;
        dragging = false;
        for (int slot = 0; slot < SlotCount; slot++)
        {
            if (!RectTransformUtility.RectangleContainsScreenPoint(keys[slot], point.position, point.pressEventCamera)) continue;
            focus = slot;
            Place(slot);
            break;
        }
        Highlight();
    }

    private void Highlight()
    {
        if (focus < SlotCount) previousSlot = focus;
        selection.anchoredPosition = keys[focus].anchoredPosition;
        selection.sizeDelta = keys[focus].sizeDelta + new Vector2(6f, 6f);
        if (!dragging) carriedChip.anchoredPosition = keys[focus].anchoredPosition + new Vector2(29f, 36f);
        carriedChip.gameObject.SetActive(heldDigit >= 0);
        if (heldDigit >= 0) carriedText.text = heldDigit.ToString();
    }

    private void RefreshSlots()
    {
        for (int slot = 0; slot < entries.Length; slot++)
            slotValues[slot].text = entries[slot] < 0 ? "–" : entries[slot].ToString();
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
