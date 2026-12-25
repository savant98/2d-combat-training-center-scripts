using TMPro;
using UnityEngine;
using DG.Tweening;
using System;

public class FloatingText : MonoBehaviour
{
    [Header("Settings")]
    [SerializeField] private float lifeTime = 1f;
    [SerializeField] private float moveUpDistance = 1f;
    [SerializeField] private float punchScale = 1.25f;
    [SerializeField] private float punchDuration = 0.2f;
    [SerializeField] private int normalSize = 40;
    [SerializeField] private int skillSize = 80;
    [SerializeField] private FloatingTextColor normalColor;
    [SerializeField] private FloatingTextColor skillColor;

    [HideInInspector] public RectTransform rect;
    [HideInInspector] public TextMeshProUGUI txt;
    [HideInInspector] public CanvasGroup group;

    [Serializable]
    private struct FloatingTextColor
    {
        public Color topColor;
        public Color bottomColor;
    }
    private Vector2 textOrigin;
    private float inkCenterX, inkTop, inkBottom;
    private Sequence seq;
    // 표시가 끝나면 풀로 돌려보내는 콜백. 피격마다 람다를 새로 만들지 않도록 Awake에서 한 번만 만든다.
    private TweenCallback returnToPool;
   
    private void Awake()
    {
        rect = GetComponent<RectTransform>();
        txt = GetComponentInChildren<TextMeshProUGUI>();
        group = GetComponent<CanvasGroup>();
        textOrigin = txt.rectTransform.anchoredPosition;
        returnToPool = ReturnToPool;
    }

    public void Show(WeaponBaseSO.DamageInfo damageInfo, Color? overrideColor = null)
    {
        bool skill = damageInfo.damageType == DamageType.Skill;
        float punch = damageInfo.damageType == DamageType.Normal ? punchScale : 2f * punchScale;
        if (damageInfo.popupGroup != 0 && !damageInfo.popupAnchorOnly)
            punch = Mathf.Min(punch, .15f);
        ShowText(Mathf.RoundToInt(damageInfo.damage).ToString(),
            damageInfo.damageType == DamageType.Normal ? normalSize : skillSize,
            skill ? skillColor.topColor : overrideColor ?? normalColor.topColor,
            skill ? skillColor.bottomColor : overrideColor ?? normalColor.bottomColor,
            punch);
    }

    internal void ShowStatus(string message, Color tint)
    {
        ShowText(message, normalSize, Color.Lerp(tint, Color.white, .25f), tint, punchScale * .45f);
    }

    private void ShowText(string message, int size, Color topColor, Color bottomColor, float punch)
    {
        txt.fontSize = size;
        txt.text = message;
        txt.alpha = 1f;
        group.alpha = 1f;
        txt.rectTransform.anchoredPosition = textOrigin;
        transform.localScale = Vector3.one;

        txt.enableVertexGradient = true;
        var gradient = txt.colorGradient;
        gradient.topLeft = gradient.topRight = topColor;
        gradient.bottomLeft = gradient.bottomRight = bottomColor;
        txt.colorGradient = gradient;

        seq?.Kill();
        seq = DOTween.Sequence();
        seq.Append(transform.DOPunchScale(punch * Vector3.one, punchDuration).SetEase(Ease.OutQuad));
        seq.Append(transform.DOMoveY(transform.position.y + moveUpDistance, lifeTime).SetEase(Ease.OutQuad));
        // 글자색 대신 묶음의 투명도를 낮춘다. 글자색을 바꾸면 사라지는 동안 매 프레임 글자를 새로 만든다.
        seq.Join(group.DOFade(0f, lifeTime));
        seq.OnComplete(returnToPool);
    }

    internal void MeasureStackInk()
    {
        txt.ForceMeshUpdate();
        inkCenterX = txt.textBounds.center.x;
        inkBottom = float.PositiveInfinity;
        inkTop = float.NegativeInfinity;
        for (int i = 0; i < txt.textInfo.characterCount; i++)
        {
            var character = txt.textInfo.characterInfo[i];
            if (!character.isVisible) continue;

            var metrics = character.textElement.glyph.metrics;
            float top = character.baseLine + metrics.horizontalBearingY * character.scale;
            inkTop = Mathf.Max(inkTop, top);
            inkBottom = Mathf.Min(inkBottom, top - metrics.height * character.scale);
        }
        if (inkBottom > inkTop) inkBottom = inkTop = 0f;
    }

    internal float StackRise => rect.TransformVector(txt.rectTransform.anchoredPosition - textOrigin).y;

    internal void PlaceAbove(FloatingText previous)
    {
        var previousRect = previous.txt.rectTransform;
        var currentRect = txt.rectTransform;
        var previousTop = previousRect.TransformPoint(previous.inkCenterX, previous.inkTop, 0f);
        var currentBottom = currentRect.TransformPoint(inkCenterX, inkBottom, 0f);

        // 실제 두 숫자 중 작은 쪽 높이의 10%만 겹쳐 촘촘하게 쌓는다.
        float previousHeight = previousRect.TransformVector(0f, previous.inkTop - previous.inkBottom, 0f).y;
        float currentHeight = currentRect.TransformVector(0f, inkTop - inkBottom, 0f).y;
        float overlap = .1f * Mathf.Min(previousHeight, currentHeight);
        currentRect.position += previousTop - currentBottom - Vector3.up * overlap;
    }

    // 기존에는 끝나면 비활성화만 하고 풀에 돌려보내지 않아(Return 호출처 0곳) 풀 20개를 다 쓴 뒤
    // 피격마다 새로 Instantiate했다. 이제 FloatingTextManager.Return이 비활성화와 풀 반환을 함께 한다.
    // 다시 꺼낼 때는 Show가 글자·크기·색·투명도·배율을, 매니저가 위치를 다시 정하므로 표시와 수명은 같다.
    private void ReturnToPool()
    {
        seq = null;
        var manager = FloatingTextManager.Instance;
        if (manager != null)
            manager.Return(this);
        else
            gameObject.SetActive(false);
    }
}
