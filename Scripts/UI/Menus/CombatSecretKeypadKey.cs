using UnityEngine;
using UnityEngine.EventSystems;

public sealed class CombatSecretKeypadKey : MonoBehaviour, IPointerEnterHandler, IPointerClickHandler,
    IBeginDragHandler, IDragHandler, IEndDragHandler
{
    [SerializeField] private CombatSecretKeypad keypad;
    [SerializeField] private int index;

    public void OnPointerEnter(PointerEventData eventData) => keypad.Hover(index);
    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left) keypad.Press(index);
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left) keypad.BeginDrag(index, eventData);
    }

    public void OnDrag(PointerEventData eventData) => keypad.MoveDrag(eventData);
    public void OnEndDrag(PointerEventData eventData) => keypad.EndDrag(eventData);
}
