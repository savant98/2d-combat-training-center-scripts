using UnityEngine;

// 파이오니어 드릴 찌르기의 소환물(2026-11-29 광석 구조물 → 2026-11-30 스크랩 덩어리로 교체). 보스와 같은 발광 선화(Blender 렌더)다.
// 사용자 설명: "소환하는 물체는 기어·플랫폼 잔해 등을 뭉쳐 놓은 스크랩 덩어리이고 데미지가 없다(빨간 테두리일 필요도 없다)."
// 2026-11-30 5차(영상 36.9초·68.4초): 덩어리는 높은 곳에 하얀 실루엣으로 번쩍 나타나 굳은 뒤, 가속하며 떨어져 바닥에 꽂힌다.
//   드릴이 박히면 갈리는 동안 덜덜 떨며 달아오른다(SetGrind) — 부서지는 순간과 파편은 패턴이 맡는다.
// - 나타남: 떨어질 높이(바닥 기준)에 덩어리와 같은 모양의 회백 실루엣이 밝게 번쩍이다 덩어리로 굳는다(TickAppear).
// - 낙하: 위에서 빠르게 떨어져(가속) 바닥에 꽂힌 뒤, 무거운 고철 덩어리처럼 짧게 튀어 오르며 덜컹이다 가라앉는다.
// 판정은 없다(피해 없음). 충돌체도 없다(지형이 아니다 — 보스 모터·Player 이동에 영향을 주지 않는다). 클래스 이름은 직렬화 참조를 지키려고 그대로 둔다.
public sealed class PioneerOreBlock : MonoBehaviour
{
    [SerializeField] private Transform body;
    [SerializeField] private Renderer[] bodyRenderers;
    [SerializeField] private Renderer ghost;
    [Tooltip("덩어리 몸통 크기(칸, 가로 x 세로). 바닥 가운데가 원점이다. 드릴 끝이 앞면에 닿으면 갈기 시작한다.")]
    [SerializeField] private Vector2 size = new(4.8f, 6.4f);
    [SerializeField, Min(0f)] private float ghostIntensity = 2.2f;
    [Tooltip("바닥에 꽂힌 뒤 튀어 오르는 높이(칸)·기우뚱하는 각도(도)·가라앉는 시간(초).")]
    [SerializeField, Min(0f)] private float landBounce = .16f;
    [SerializeField] private float landWobble = 3.5f;
    [SerializeField, Min(.05f)] private float landSettleTime = .45f;

    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private MaterialPropertyBlock block;
    private float[] baseIntensity;
    private Color[] baseColors;
    private bool[] hasIntensity;
    private bool ghostHasIntensity;
    private float ghostAge;
    private float landAge = -1f;
    private float grind;
    private float height;

    public Vector2 Size => size;
    public bool IsLanded { get; private set; }
    public bool IsVisible => gameObject.activeSelf && body != null && body.gameObject.activeSelf;
    public Vector2 FloorPoint => transform.position;
    public bool IsSettling => landAge >= 0f;
    public bool IsGrinding => grind > 0f;
    // 검증용: 덩어리 아래가 지금 바닥에서 떨어진 높이(칸)
    public float CurrentHeight => body != null ? body.localPosition.y : 0f;
    public float AppearHeight => height;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        int count = bodyRenderers != null ? bodyRenderers.Length : 0;
        baseIntensity = new float[count];
        baseColors = new Color[count];
        hasIntensity = new bool[count];
        for (int i = 0; i < count; i++)
        {
            var material = bodyRenderers[i] != null ? bodyRenderers[i].sharedMaterial : null;
            hasIntensity[i] = material != null && material.HasProperty(IntensityId);
            baseIntensity[i] = hasIntensity[i] ? material.GetFloat(IntensityId) : 1f;
            baseColors[i] = material != null && material.HasProperty(ColorId) ? material.GetColor(ColorId) : Color.white;
        }
        var ghostMat = ghost != null ? ghost.sharedMaterial : null;
        ghostHasIntensity = ghostMat != null && ghostMat.HasProperty(IntensityId);
    }

    /// <summary>떨어질 자리(바닥 가운데, 월드) 위 height칸 높이에 덩어리를 하얀 실루엣으로 번쩍 나타나게 한다.</summary>
    public void ShowHigh(Vector2 floorPoint, float dropHeight)
    {
        transform.position = new Vector3(floorPoint.x, floorPoint.y, transform.position.z);
        gameObject.SetActive(true);
        IsLanded = false;
        ghostAge = 0f;
        landAge = -1f;
        grind = 0f;
        height = Mathf.Max(0f, dropHeight);
        if (body != null)
        {
            body.gameObject.SetActive(true);
            body.localPosition = new Vector3(0f, height, 0f);
            body.localRotation = Quaternion.identity;
        }
        if (ghost != null)
        {
            ghost.enabled = true;
            ghost.transform.localPosition = new Vector3(0f, height, 0f);
        }
        SetBodyGlow(.15f);
        SetGhost(ghostIntensity * 1.6f);
    }

    /// <summary>나타난 뒤 실루엣이 덩어리로 굳는다(패턴이 매 프레임 부른다). appearTime 동안 실루엣은 사그라들고 덩어리 발광이 차오른다.</summary>
    public void TickAppear(float dt, float appearTime)
    {
        ghostAge += dt;
        float k = Mathf.Clamp01(ghostAge / Mathf.Max(.02f, appearTime));
        float flicker = .75f + .25f * Mathf.Sin(ghostAge * 40f);
        SetGhost(ghostIntensity * 1.6f * (1f - k) * flicker);
        SetBodyGlow(Mathf.Lerp(.15f, 1f, k * k * (3f - 2f * k)));
        // 매달린 듯 살짝 흔들린다.
        if (body != null) body.localRotation = Quaternion.Euler(0f, 0f, 1.2f * Mathf.Sin(ghostAge * 18f) * (1f - k));
    }

    /// <summary>낙하 진행(0 = 위, 1 = 바닥). 가속하며 떨어진다.</summary>
    public void SetFall(float k, float dropHeight)
    {
        k = Mathf.Clamp01(k);
        if (dropHeight > 0f) height = dropHeight;
        if (body != null)
        {
            if (!body.gameObject.activeSelf) body.gameObject.SetActive(true);
            body.localPosition = new Vector3(0f, height * (1f - k * k), 0f);
            // 떨어지는 동안 살짝 돌아간 채로 내려온다(꽂히며 바로 선다).
            body.localRotation = Quaternion.Euler(0f, 0f, -landWobble * .6f * (1f - k));
        }
        if (ghost != null) ghost.transform.localPosition = body != null ? body.localPosition : Vector3.zero;
        SetGhost(0f);
        SetBodyGlow(1f);
    }

    public void Land()
    {
        IsLanded = true;
        landAge = 0f;
        grind = 0f;
        if (body != null) { body.gameObject.SetActive(true); body.localPosition = Vector3.zero; body.localRotation = Quaternion.identity; }
        if (ghost != null) { ghost.enabled = false; ghost.transform.localPosition = Vector3.zero; }
        SetBodyGlow(1f);
    }

    /// <summary>드릴이 박혀 갈아 대는 정도(0~1)와 시각. 덩어리가 덜덜 떨며 갈리는 열로 달아오른다(표시 전용).</summary>
    public void SetGrind(float amount, float time)
    {
        grind = Mathf.Max(0f, amount);
        if (body == null) return;
        if (grind <= 0f)
        {
            body.localPosition = Vector3.zero;
            body.localRotation = Quaternion.identity;
            SetBodyGlow(1f);
            return;
        }
        landAge = -1f;
        float x = (.07f * Mathf.Sin(time * 97f) + .04f * Mathf.Sin(time * 151f)) * grind;
        float y = .035f * Mathf.Abs(Mathf.Sin(time * 131f)) * grind;
        body.localPosition = new Vector3(x, y, 0f);
        body.localRotation = Quaternion.Euler(0f, 0f, 2.5f * Mathf.Sin(time * 83f) * grind);
        SetBodyGlow(1f + .7f * grind * (.6f + .4f * Mathf.Sin(time * 60f)));
    }

    // 꽂힌 뒤: 감쇠하는 튐(높이)과 기우뚱(회전)으로 무거운 고철이 자리를 잡는다. 표시 전용(판정 없음).
    private void Update()
    {
        if (landAge < 0f || body == null || grind > 0f) return;
        landAge += Time.deltaTime;
        float k = landAge / landSettleTime;
        if (k >= 1f)
        {
            body.localPosition = Vector3.zero;
            body.localRotation = Quaternion.identity;
            landAge = -1f;
            return;
        }
        float decay = (1f - k) * (1f - k);
        body.localPosition = new Vector3(0f, landBounce * decay * Mathf.Abs(Mathf.Sin(k * Mathf.PI * 2.5f)), 0f);
        body.localRotation = Quaternion.Euler(0f, 0f, landWobble * decay * Mathf.Sin(k * Mathf.PI * 3f));
    }

    public void Hide()
    {
        IsLanded = false;
        landAge = -1f;
        grind = 0f;
        SetBodyGlow(1f);
        gameObject.SetActive(false);
    }

    private void SetGhost(float value)
    {
        if (ghost == null) return;
        if (block == null) block = new MaterialPropertyBlock();
        ghost.enabled = value > .001f;
        if (!ghost.enabled) return;
        ghost.GetPropertyBlock(block);
        if (ghostHasIntensity)
            block.SetFloat(IntensityId, value);
        else
            block.SetColor(ColorId, new Color(0.92f, 0.94f, 0.98f, Mathf.Clamp01(value / Mathf.Max(0.5f, ghostIntensity * 1.6f))));
        ghost.SetPropertyBlock(block);
    }

    // 덩어리 발광·가열 배율(1 = 재질 기본 세기). 나타날 때 차오르고, 갈릴 때 달아오른다.
    private void SetBodyGlow(float scale)
    {
        if (bodyRenderers == null) return;
        if (block == null) block = new MaterialPropertyBlock();
        for (int i = 0; i < bodyRenderers.Length; i++)
        {
            var renderer = bodyRenderers[i];
            if (renderer == null) continue;
            renderer.GetPropertyBlock(block);
            if (hasIntensity != null && i < hasIntensity.Length && hasIntensity[i])
            {
                block.SetFloat(IntensityId, baseIntensity[i] * scale);
            }
            else if (baseColors != null && i < baseColors.Length)
            {
                Color c = baseColors[i];
                if (scale > 1f)
                {
                    float heat = Mathf.Clamp01((scale - 1f) * 1.4f);
                    c = Color.Lerp(c, new Color(1f, 0.42f, 0.16f, 1f), heat * 0.55f);
                }
                else
                {
                    c = new Color(c.r * scale, c.g * scale, c.b * scale, c.a);
                }
                block.SetColor(ColorId, c);
            }
            renderer.SetPropertyBlock(block);
        }
    }
}
