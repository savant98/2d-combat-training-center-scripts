using UnityEngine;
using UnityEngine.Rendering;

// 파이오니어 드릴 분출의 가시 하나(2026-11-29). 보스 드릴과 같은 그림(드릴 몸통 빨강·나선 날 주황 8장·끝 노랑)을 세워 줄인 모양이다.
// - 예고: 바닥 균열이 달아오르고 세로 예고선(얇은 빛기둥)이 켜진다.
// - 분출: 드릴이 땅을 뚫고 아주 빠르게 솟는다(ease-out). 솟는 동안·서 있는 동안 날 그림을 넘겨 돈다. 위로 터지는 폭발은 패턴이 Feedback으로 재생한다.
// - 가라앉음: 드릴이 다시 땅속으로 들어가고 균열이 식는다.
// 바닥 아래는 가시마다 SortingGroup으로 묶은 SpriteMask로 자른다(다른 적·보스의 굴착 Mask와 섞이지 않는다).
// 위치·판정은 패턴(PioneerRockEruptionAbility)이 정하고 이 컴포넌트는 표시만 한다. 본체 Scale 규칙은 보스 부품에만 해당한다(효과는 축소해 쓴다).
public sealed class PioneerDrillSpike : MonoBehaviour
{
    [SerializeField] private Transform drill;
    [SerializeField] private SpriteRenderer cone;
    [SerializeField] private SpriteRenderer flutes;
    [SerializeField] private SpriteRenderer tip;
    [SerializeField] private Sprite[] coneFrames;
    [SerializeField] private Sprite[] fluteFrames;
    [SerializeField] private SpriteRenderer crack;
    [SerializeField] private SpriteRenderer warningLine;
    [SerializeField] private SpriteMask mask;
    [SerializeField] private SortingGroup group;
    [Tooltip("세운 드릴 길이(칸) = 그림 길이 × 축소 배율.")]
    [SerializeField, Min(.1f)] private float drillLength = 2.62f;
    [SerializeField, Min(0f)] private float spinFramesPerSecond = 64f;
    [SerializeField, Min(.1f)] private float warningLineHeight = 3.8f;
    [SerializeField, Min(0f)] private float crackIntensity = 3f;
    [SerializeField, Min(0f)] private float lineIntensity = 2.4f;

    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private MaterialPropertyBlock block;
    private float floorY;
    private float baseY;
    private int frameOffset;

    public bool IsRisen { get; private set; }
    public float CurrentHeight => Mathf.Max(0f, baseY + drillLength);
    public float DrillLength => drillLength;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        if (group == null) group = GetComponent<SortingGroup>();
    }

    /// <summary>바닥 점(월드)에서 예고를 시작한다. variant는 날 그림 위상을 다르게 해 이웃 가시가 똑같이 돌지 않게 한다.</summary>
    public void Begin(Vector2 floorPoint, int variant)
    {
        transform.position = new Vector3(floorPoint.x, floorPoint.y, transform.position.z);
        floorY = floorPoint.y;
        frameOffset = Mathf.Abs(variant * 3) % Mathf.Max(1, coneFrames != null ? coneFrames.Length : 1);
        baseY = -drillLength;
        IsRisen = false;
        gameObject.SetActive(true);
        if (mask != null)
        {
            // 마스크 아래 변 = 바닥선(이 개체의 원점). 위로 넉넉히 덮는다.
            mask.transform.localPosition = new Vector3(0f, mask.transform.lossyScale.y * .5f, 0f);
            mask.enabled = true;
        }
        SetDrill(0f);
        SetIntensity(crack, 0f);
        SetIntensity(warningLine, 0f);
        if (warningLine != null) warningLine.transform.localScale = new Vector3(warningLine.transform.localScale.x, warningLineHeight, 1f);
    }

    /// <summary>패턴이 매 프레임 지금 시각(local = 이 가시가 시작한 뒤 초)으로 모양을 정한다.</summary>
    public void Evaluate(float local, float warning, float rise, float hold, float sink, float height)
    {
        float top = Mathf.Min(height, drillLength);
        if (local < warning)
        {
            // 예고: 균열이 달아오르고 예고선이 깜빡이며 밝아진다.
            float k = Mathf.Clamp01(local / Mathf.Max(.01f, warning));
            float flicker = .75f + .25f * Mathf.Sin(local * 70f);
            SetIntensity(crack, crackIntensity * k);
            SetIntensity(warningLine, lineIntensity * Mathf.SmoothStep(0f, 1f, k) * flicker);
            baseY = -drillLength;
            IsRisen = false;
        }
        else if (local < warning + rise + hold)
        {
            float k = Mathf.Clamp01((local - warning) / Mathf.Max(.01f, rise));
            k = 1f - (1f - k) * (1f - k) * (1f - k);
            baseY = Mathf.Lerp(-drillLength, top - drillLength, k);
            IsRisen = true;
            SetIntensity(crack, crackIntensity * 1.3f);
            // 솟은 뒤 예고선은 빠르게 꺼진다.
            float fade = 1f - Mathf.Clamp01((local - warning) / .08f);
            SetIntensity(warningLine, lineIntensity * 1.6f * fade);
        }
        else
        {
            float k = Mathf.Clamp01((local - warning - rise - hold) / Mathf.Max(.01f, sink));
            k = k * k;
            baseY = Mathf.Lerp(top - drillLength, -drillLength, k);
            IsRisen = k < .98f;
            SetIntensity(crack, crackIntensity * 1.3f * (1f - k));
            SetIntensity(warningLine, 0f);
        }
        SetDrill(local);
    }

    private void SetDrill(float local)
    {
        if (drill != null) drill.localPosition = new Vector3(0f, baseY, 0f);
        bool visible = baseY > -drillLength + .01f;
        if (cone != null) cone.enabled = visible;
        if (flutes != null) flutes.enabled = visible;
        if (tip != null) tip.enabled = visible;
        if (!visible || coneFrames == null || coneFrames.Length == 0) return;
        int count = coneFrames.Length;
        int index = (Mathf.FloorToInt(local * spinFramesPerSecond) + frameOffset) % count;
        if (cone != null && cone.sprite != coneFrames[index]) cone.sprite = coneFrames[index];
        if (flutes != null && fluteFrames != null && index < fluteFrames.Length && flutes.sprite != fluteFrames[index]) flutes.sprite = fluteFrames[index];
    }

    public void Hide()
    {
        IsRisen = false;
        baseY = -drillLength;
        if (mask != null) mask.enabled = false;
        gameObject.SetActive(false);
    }

    private void SetIntensity(SpriteRenderer renderer, float value)
    {
        if (renderer == null) return;
        if (block == null) block = new MaterialPropertyBlock();
        bool on = value > .001f;
        if (renderer.enabled != on) renderer.enabled = on;
        if (!on) return;
        renderer.GetPropertyBlock(block);
        block.SetFloat(IntensityId, value);
        renderer.SetPropertyBlock(block);
    }

    public float FloorY => floorY;
}
