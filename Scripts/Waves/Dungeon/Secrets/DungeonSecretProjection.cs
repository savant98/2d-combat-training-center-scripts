using TMPro;
using UnityEngine;

/// <summary>같은 숫자 한 자리를 표시하고 투사광만 천천히 흔든다.</summary>
public sealed class DungeonSecretProjection : MonoBehaviour
{
    [SerializeField] private TMP_Text digit;
    [SerializeField] private CanvasGroup glow;
    [SerializeField] private UnityEngine.UI.Image digitBacking;
    [SerializeField] private RectTransform scanLine;
    [SerializeField] private float scanHeight = 124f;

    public void Display(int color, int value)
    {
        digit.text = value.ToString();
        digit.color = CombatSecretEventSO.Color(color);
        digitBacking.color = color == 3 ? new Color(.79f, .92f, .94f, .76f) : new Color(.05f, .13f, .17f, .72f);
    }

    private void Update()
    {
        float time = Time.time;
        if (glow != null) glow.alpha = .7f + Mathf.Sin(time * 4f) * .12f + Mathf.Sin(time * 17f) * .045f;
        if (scanLine != null)
            scanLine.anchoredPosition = new Vector2(0f, Mathf.Repeat(time * 47f, scanHeight) - scanHeight * .5f);
    }
}
