using TMPro;
using UnityEngine;

/// <summary>
/// 훈련 입구의 상호작용 표지에 현재 키를 표시한다.
/// 2026-12-04 사용자 요청('상호작용 키가 화살표 위면 옛 아이콘이 나온다 — 다른 키처럼 가시성 좋은 아이콘으로'):
/// 방향키(↑↓←→)도 다른 키와 같은 키캡에 넣는다. 키캡 글꼴(정적 아틀라스)에 화살표 글리프가 없어 방향은 KeycapArrowGraphic 도형으로 그린다.
/// 옛 ↑ Sprite(ButtonImage의 Image)는 끈 채 키캡의 자리·크기 기준으로만 쓴다.
/// </summary>
[DisallowMultipleComponent]
public sealed class WorldInteractionBindingHint : MonoBehaviour
{
    // 테두리 두께와 글자 크기의 기준 표지 크기(기존 ButtonImage 100×100).
    private const float ReferenceSize = 100f;
    private const float ContentInset = .1f;

    private UnityEngine.UI.Image defaultArrow;
    private TextMeshProUGUI label;
    private KeycapArrowGraphic arrowMark;
    private RectTransform keycap;

    public static void Bind(CanvasGroup prompt)
    {
        if (prompt == null || prompt.GetComponent<WorldInteractionBindingHint>() != null) return;
        var arrow = prompt.transform.Find("ButtonImage")?.GetComponent<UnityEngine.UI.Image>();
        if (arrow == null) return;
        var hint = prompt.gameObject.AddComponent<WorldInteractionBindingHint>();
        hint.defaultArrow = arrow;
        hint.Refresh();
    }

    private void OnEnable()
    {
        InputManager.BindingsChanged += Refresh;
        Refresh();
    }

    private void OnDisable() => InputManager.BindingsChanged -= Refresh;

    private void Refresh()
    {
        if (defaultArrow == null) return;
        if (keycap == null) CreateKeycap();
        defaultArrow.enabled = false;
        string key = InputBindingDisplay.Get("Interact");
        bool isArrow = TryGetArrow(key, out Vector2 direction);
        label.gameObject.SetActive(!isArrow);
        arrowMark.gameObject.SetActive(isArrow);
        if (isArrow) arrowMark.SetDirection(direction);
        else label.text = key;
    }

    // InputBindingDisplay가 방향키를 화살표 글자로 돌려준다(<Keyboard>/upArrow → ↑).
    private static bool TryGetArrow(string key, out Vector2 direction)
    {
        switch (key)
        {
            case "↑": direction = Vector2.up; return true;
            case "↓": direction = Vector2.down; return true;
            case "←": direction = Vector2.left; return true;
            case "→": direction = Vector2.right; return true;
            default: direction = Vector2.zero; return false;
        }
    }

    private void CreateKeycap()
    {
        Vector2 size = defaultArrow.rectTransform.rect.size;
        float scale = Mathf.Min(size.x, size.y) / ReferenceSize;
        if (scale <= 0f) scale = 1f;
        // 비율 앵커를 써서 생성 뒤 표지가 작아져도 키캡과 내용의 여백이 같이 줄어든다.
        var plate = ChildRect(defaultArrow.rectTransform, "BoundInteractKey", .05f);
        keycap = plate;
        var background = plate.gameObject.AddComponent<UnityEngine.UI.Image>();
        background.color = new Color32(10, 33, 48, 242);
        background.raycastTarget = false;

        var frame = ChildRect(plate, "Frame", 0f).gameObject.AddComponent<TrainingHologramGraphic>();
        frame.Configure(TrainingHologramGraphic.Shape.Frame, new Color32(166, 234, 255, 255), 3f * scale, 6f * scale);
        frame.raycastTarget = false;

        var content = new Color32(232, 250, 255, 255);
        label = ChildRect(plate, "Label", ContentInset).gameObject.AddComponent<TextMeshProUGUI>();
        label.alignment = TextAlignmentOptions.Center;
        label.color = content;
        label.enableAutoSizing = true;
        label.fontSizeMin = 13f * scale;
        label.fontSizeMax = 44f * scale;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.raycastTarget = false;
        label.richText = false;

        // 방향키 표시: 글자 자리와 같은 영역의 가운데 정사각형에 채운 화살표를 그린다.
        arrowMark = ChildRect(plate, "Arrow", ContentInset).gameObject.AddComponent<KeycapArrowGraphic>();
        arrowMark.color = content;
        arrowMark.raycastTarget = false;
    }

    private static RectTransform ChildRect(RectTransform parent, string name, float inset)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.one * inset;
        rect.anchorMax = Vector2.one - rect.anchorMin;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return rect;
    }
}
