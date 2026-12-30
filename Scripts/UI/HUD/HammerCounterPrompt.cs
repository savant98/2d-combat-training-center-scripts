using TMPro;
using UnityEngine;

/// <summary>성공한 반격의 방패를 따라가며 아직 받지 않은 후속 공격 키만 표시한다.</summary>
[DefaultExecutionOrder(210)]
public sealed class HammerCounterPrompt : MonoBehaviour
{
    [SerializeField] private RectTransform keycap;
    [SerializeField] private TextMeshProUGUI label;
    [SerializeField] private KeycapArrowGraphic arrow;
    private CounterShield shield;

    private void Awake() => shield = GetComponentInParent<CounterShield>();

    private void LateUpdate()
    {
        bool show = shield != null && shield.Owner != null
            && shield.Owner.TryGetComponent<HammerCounterCombo>(out var combo) && combo.CanPrompt(shield);
        if (show == keycap.gameObject.activeSelf) return;
        keycap.gameObject.SetActive(show);
        if (show)
        {
            Refresh();
            InputManager.BindingsChanged += Refresh;
        }
        else InputManager.BindingsChanged -= Refresh;
    }

    private void OnDisable()
    {
        InputManager.BindingsChanged -= Refresh;
        keycap.gameObject.SetActive(false);
    }

    private void Refresh()
    {
        string key = InputBindingDisplay.Get("Attack");
        Vector2 direction = key switch
        {
            "↑" => Vector2.up, "↓" => Vector2.down,
            "←" => Vector2.left, "→" => Vector2.right,
            _ => Vector2.zero
        };
        bool isArrow = direction != Vector2.zero;
        arrow.gameObject.SetActive(isArrow);
        label.gameObject.SetActive(!isArrow);
        if (isArrow) arrow.SetDirection(direction);
        else label.text = key;
        float width = isArrow ? 84f : Mathf.Clamp(label.GetPreferredValues(key).x + 32f, 84f, 220f);
        keycap.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
    }
}
