using TMPro;
using UnityEngine;

/// <summary>
/// 컷씬 건너뛰기 안내(2026-12-11 폐광 3차 G6b — 사용자 10차 결정 D49 '건너뛰기 [Esc]').
/// 검은 띠 변형 Prefab(CinematicLetterboxSkip — 원본 CinematicLetterbox의 Variant)의 아래 띠 오른쪽에 둔다.
/// 게임플레이가 내주는 읽기 전용 등록소 CinematicSkip.Current만 읽고(UI → 게임플레이 호출 없음),
/// 지금 연출이 건너뛰기를 받으면(SkipAvailable) fadeTime초에 걸쳐 나타나고, 아니면 같은 속도로 사라진다(일시정지와 무관한 실제 시간).
/// 글 = 연출의 안내 낱말 + " [Esc]"(건너뛰기 키는 키 설정과 무관한 고정 Esc라 상수로 붙인다).
/// </summary>
[DisallowMultipleComponent]
public sealed class CinematicSkipHint : MonoBehaviour
{
    /// <summary>키 표기(고정 Esc).</summary>
    public const string KeyText = "[Esc]";

    [SerializeField, Tooltip("안내 글(비우면 자식에서 찾는다)")] private TMP_Text label;
    [SerializeField, Tooltip("투명도를 맡는 묶음(비우면 글의 투명도를 직접 바꾼다)")] private CanvasGroup group;
    [SerializeField, Min(.01f), Tooltip("나타나고 사라지는 시간(초)")] private float fadeTime = .2f;

    private float level, labelAlpha = 1f;
    private string shownText;

    /// <summary>지금 보이는 정도(0~1).</summary>
    public float Level => level;
    /// <summary>지금 안내 글.</summary>
    public string Text => label != null ? label.text : "";

    /// <summary>안내 낱말에 키 표기를 붙인 글.</summary>
    public static string Compose(string skipLabel) => string.IsNullOrEmpty(skipLabel) ? KeyText : skipLabel + " " + KeyText;

    private void Awake()
    {
        if (label == null) label = GetComponentInChildren<TMP_Text>(true);
        if (group == null) TryGetComponent(out group);
        if (label != null) labelAlpha = label.color.a;
    }

    private void OnEnable()
    {
        level = 0f;
        Apply();
    }

    private void LateUpdate()
    {
        var current = CinematicSkip.Current;
        bool show = current != null && current.SkipAvailable;
        if (show && label != null)
        {
            string text = Compose(current.SkipLabel);
            if (text != shownText)
            {
                shownText = text;
                label.text = text;
            }
        }
        level = Mathf.MoveTowards(level, show ? 1f : 0f, Time.unscaledDeltaTime / Mathf.Max(.01f, fadeTime));
        Apply();
    }

    private void Apply()
    {
        if (group != null) group.alpha = level;
        else if (label != null)
        {
            var color = label.color;
            color.a = labelAlpha * level;
            label.color = color;
        }
    }
}
