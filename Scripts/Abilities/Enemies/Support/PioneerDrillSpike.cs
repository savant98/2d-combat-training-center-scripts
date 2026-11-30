using System;
using UnityEngine;
using UnityEngine.Rendering;

// 파이오니어 드릴 분출의 가시 하나(2026-11-29). 보스 드릴과 같은 그림(드릴 몸통 빨강·나선 날 주황 8장·끝 노랑)을 세워 줄인 모양이다.
// 2026-11-30 사용자 요청 "바닥에서 소환하는 드릴이 맵의 크레인 위치까지 오도록": 드릴 머리 아래에 보스 유압 램 그림을 마디마다 겹쳐 쌓은
//   텔레스코픽 램 기둥(ramSections)을 달아, 패턴이 정한 높이(크레인 매달림 높이)까지 한 덩어리로 솟는다. 높이에 맞는 마디 수만 켠다.
// - 예고: 바닥 균열이 달아오르고 세로 예고선(얇은 빛기둥, 높이 = 솟을 높이)이 켜진다.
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
    [Tooltip("드릴 머리 아래로 이어지는 램 마디(Drill 아래, 그림 좌표 -X 쪽으로 ramStep마다). 위에서 아래 순서.")]
    [SerializeField] private SpriteRenderer[] ramSections = Array.Empty<SpriteRenderer>();
    [Tooltip("램 마디 간격(칸). 마디 그림 길이보다 조금 짧게 두어 겹친 이음매가 텔레스코픽 단처럼 보인다.")]
    [SerializeField, Min(.1f)] private float ramStep = .82f;
    [SerializeField] private SpriteRenderer crack;
    [SerializeField] private SpriteRenderer warningLine;
    [Tooltip("2026-11-30 5차: 가시 폭의 옅은 빛 기둥(예고 동안 깜빡인다 — 솟을 자리와 폭을 보여 준다). 높이 = 솟을 높이.")]
    [SerializeField] private SpriteRenderer warningColumn;
    [SerializeField, Min(0f)] private float columnIntensity = 1.3f;
    [Tooltip("2026-11-30 5차: 예고 동안 드릴 끝이 바닥 위로 나오는 높이(칸). 떨면서 돌아 솟을 자리를 알린다.")]
    [SerializeField, Min(0f)] private float peekHeight = .38f;
    [SerializeField] private SpriteMask mask;
    [SerializeField] private SortingGroup group;
    [Tooltip("세운 드릴 머리 길이(칸) = 그림 길이 × 축소 배율.")]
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
    private int activeSections;
    private float targetHeight;

    public bool IsRisen { get; private set; }
    // 바닥에서 드릴 끝까지의 지금 높이(칸)
    public float CurrentHeight => Mathf.Max(0f, baseY + drillLength);
    public float DrillLength => drillLength;
    public float TargetHeight => targetHeight;
    public int ActiveRamSections => activeSections;
    public int RamSectionCapacity => ramSections != null ? ramSections.Length : 0;
    // 드릴 머리 + 켜 둔 램 마디 전체 길이(칸). 숨을 때는 이만큼 바닥 아래로 내려간다.
    private float TotalLength => drillLength + activeSections * ramStep;
    /// <summary>마디를 모두 켰을 때 낼 수 있는 가장 높은 높이(칸).</summary>
    public float MaxHeight => drillLength + RamSectionCapacity * ramStep;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        if (group == null) group = GetComponent<SortingGroup>();
    }

    /// <summary>바닥 점(월드)에서 예고를 시작한다. variant는 날 그림 위상을 다르게 해 이웃 가시가 똑같이 돌지 않게 한다.
    /// height는 솟을 높이(칸) — 드릴 머리보다 높으면 그만큼 램 마디를 켠다.</summary>
    public void Begin(Vector2 floorPoint, int variant, float height)
    {
        transform.position = new Vector3(floorPoint.x, floorPoint.y, transform.position.z);
        floorY = floorPoint.y;
        frameOffset = Mathf.Abs(variant * 3) % Mathf.Max(1, coneFrames != null ? coneFrames.Length : 1);
        targetHeight = Mathf.Clamp(height, .2f, MaxHeight);
        activeSections = Mathf.Clamp(Mathf.CeilToInt((targetHeight - drillLength) / ramStep), 0, RamSectionCapacity);
        baseY = -TotalLength;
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
        SetIntensity(warningColumn, 0f);
        if (warningLine != null) warningLine.transform.localScale = new Vector3(warningLine.transform.localScale.x, Mathf.Max(warningLineHeight, targetHeight), 1f);
        if (warningColumn != null) warningColumn.transform.localScale = new Vector3(warningColumn.transform.localScale.x, Mathf.Max(warningLineHeight, targetHeight), 1f);
    }

    // 검증용: 예고 동안 드릴 끝이 바닥 위로 나온 높이(칸)·빛 기둥이 켜졌는지
    public float PeekHeight => peekHeight;
    public bool ColumnVisible => warningColumn != null && warningColumn.enabled;

    /// <summary>예전 호출(높이 없음): 드릴 머리 높이만큼 솟는다.</summary>
    public void Begin(Vector2 floorPoint, int variant) => Begin(floorPoint, variant, drillLength);

    /// <summary>패턴이 매 프레임 지금 시각(local = 이 가시가 시작한 뒤 초)으로 모양을 정한다.</summary>
    public void Evaluate(float local, float warning, float rise, float hold, float sink, float height)
    {
        float top = Mathf.Min(height, TotalLength);
        float hidden = -TotalLength;
        // 예고 동안 드릴 끝이 바닥 위로 나온 자리(드릴 머리 기준점)
        float peekBase = Mathf.Min(peekHeight, top) - drillLength;
        float jitter = 0f;
        if (local < warning)
        {
            // 예고: 균열이 달아오르고 예고선·가시 폭 빛 기둥이 깜빡이며 밝아지고, 드릴 끝이 바닥을 비집고 나와 떨며 돈다.
            float k = Mathf.Clamp01(local / Mathf.Max(.01f, warning));
            float flicker = .75f + .25f * Mathf.Sin(local * 70f);
            SetIntensity(crack, crackIntensity * Mathf.Lerp(.35f, 1.2f, k));
            SetIntensity(warningLine, lineIntensity * Mathf.SmoothStep(0f, 1f, k) * flicker);
            SetIntensity(warningColumn, columnIntensity * Mathf.SmoothStep(0f, 1f, k * 1.4f) * (.7f + .3f * Mathf.Sin(local * 38f)));
            float peek = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((k - .12f) / .3f));
            baseY = peek > .001f ? Mathf.Lerp(hidden, peekBase, peek) : hidden;
            jitter = .045f * k * Mathf.Sin(local * 95f);
            IsRisen = false;
        }
        else if (local < warning + rise + hold)
        {
            float k = Mathf.Clamp01((local - warning) / Mathf.Max(.01f, rise));
            k = 1f - (1f - k) * (1f - k) * (1f - k);
            baseY = Mathf.Lerp(Mathf.Max(hidden, peekBase), top - drillLength, k);
            IsRisen = true;
            SetIntensity(crack, crackIntensity * 1.3f);
            // 솟은 뒤 예고선·빛 기둥은 빠르게 꺼진다.
            float fade = 1f - Mathf.Clamp01((local - warning) / .08f);
            SetIntensity(warningLine, lineIntensity * 1.6f * fade);
            SetIntensity(warningColumn, columnIntensity * fade);
        }
        else
        {
            float k = Mathf.Clamp01((local - warning - rise - hold) / Mathf.Max(.01f, sink));
            k = k * k;
            baseY = Mathf.Lerp(top - drillLength, hidden, k);
            IsRisen = k < .98f;
            SetIntensity(crack, crackIntensity * 1.3f * (1f - k));
            SetIntensity(warningLine, 0f);
            SetIntensity(warningColumn, 0f);
        }
        drillJitter = jitter;
        SetDrill(local);
    }

    private float drillJitter;

    private void SetDrill(float local)
    {
        if (drill != null) drill.localPosition = new Vector3(drillJitter, baseY, 0f);
        bool visible = baseY > -TotalLength + .01f;
        if (cone != null) cone.enabled = visible;
        if (flutes != null) flutes.enabled = visible;
        if (tip != null) tip.enabled = visible;
        if (ramSections != null)
            for (int i = 0; i < ramSections.Length; i++)
                if (ramSections[i] != null) ramSections[i].enabled = visible && i < activeSections;
        if (!visible || coneFrames == null || coneFrames.Length == 0) return;
        int count = coneFrames.Length;
        int index = (Mathf.FloorToInt(local * spinFramesPerSecond) + frameOffset) % count;
        if (cone != null && cone.sprite != coneFrames[index]) cone.sprite = coneFrames[index];
        if (flutes != null && fluteFrames != null && index < fluteFrames.Length && flutes.sprite != fluteFrames[index]) flutes.sprite = fluteFrames[index];
    }

    public void Hide()
    {
        IsRisen = false;
        baseY = -TotalLength;
        drillJitter = 0f;
        SetIntensity(warningColumn, 0f);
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
