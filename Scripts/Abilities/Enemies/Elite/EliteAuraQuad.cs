using UnityEngine;

/// <summary>EliteAffixAura 셰이더의 그리기 종류(셰이더 _Kind와 같은 번호).</summary>
internal enum EliteAuraKind
{
    /// <summary>오오라 뒤층(몸 뒤에 그림): 치유 빛 띠·폭발 열기 띠·과전하 보라 띠.</summary>
    AuraBack = 0,
    /// <summary>오오라 앞층(몸 위에 그림): 치유 점선 고리·쉴드 막·폭발 고리·불티·균열·과전하 번개.</summary>
    AuraFront = 1,
    OverchargeField = 4,
    HealZone = 5,
    Bolt = 6,
    PlayerCharge = 7,
}

/// <summary>
/// 엘리트 오오라 사각형 하나(2026-12-14). WeaponTraitEffects.MakeSprite의 공용 1칸 사각형에 EliteAffixAura 머티리얼을 쓰고,
/// 모양·상태는 MaterialPropertyBlock으로만 넘긴다(공유 머티리얼은 바꾸지 않는다). 크기·원점은 칸 단위다.
/// </summary>
internal sealed class EliteAuraQuad
{
    private static readonly int KindId = Shader.PropertyToID("_Kind");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int DeepColorId = Shader.PropertyToID("_DeepColor");
    private static readonly int SizeId = Shader.PropertyToID("_Size");
    private static readonly int OriginId = Shader.PropertyToID("_Origin");
    private static readonly int BodyId = Shader.PropertyToID("_Body");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int SeedId = Shader.PropertyToID("_Seed");
    private static readonly int HealColorId = Shader.PropertyToID("_HealColor");
    private static readonly int ShieldColorId = Shader.PropertyToID("_ShieldColor");
    private static readonly int ExplodeColorId = Shader.PropertyToID("_ExplodeColor");
    private static readonly int ExplodeDeepColorId = Shader.PropertyToID("_ExplodeDeepColor");
    private static readonly int OverchargeColorId = Shader.PropertyToID("_OverchargeColor");
    private static readonly int OverchargeDeepColorId = Shader.PropertyToID("_OverchargeDeepColor");
    internal static readonly int UrgencyId = Shader.PropertyToID("_Urgency");
    internal static readonly int ProgressId = Shader.PropertyToID("_Progress");
    internal static readonly int AgeId = Shader.PropertyToID("_Age");
    internal static readonly int DurationId = Shader.PropertyToID("_Duration");
    internal static readonly int ParamId = Shader.PropertyToID("_Param");
    internal static readonly int RadiusId = Shader.PropertyToID("_Radius");
    internal static readonly int AffixId = Shader.PropertyToID("_Affix");

    private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
    public readonly SpriteRenderer Renderer;
    public Transform Transform => Renderer.transform;

    public EliteAuraQuad(string name, Transform parent, Material material, int order, EliteAuraKind kind, float seed)
    {
        Renderer = WeaponTraitEffects.MakeSprite(name, parent, material, order);
        block.SetFloat(KindId, (float)kind);
        block.SetFloat(SeedId, seed);
        block.SetFloat(AlphaId, 1f);
        Renderer.SetPropertyBlock(block);
    }

    public bool Visible
    {
        get => Renderer != null && Renderer.enabled;
        set { if (Renderer != null && Renderer.enabled != value) Renderer.enabled = value; }
    }

    /// <summary>정렬 층을 바꾼다(오오라 뒤층은 적 Sprite와 같은 Player 층의 맨 뒤).</summary>
    public void Sort(string layer, int order)
    {
        if (Renderer == null) return;
        Renderer.sortingLayerName = layer;
        Renderer.sortingOrder = order;
    }

    /// <summary>사각형을 부모 기준 center에 size 크기로 놓는다. origin은 셰이더 원점(발밑·바닥 등)이 사각형 중심에서 떨어진 거리.</summary>
    public void Layout(Vector2 center, Vector2 size, Vector2 origin)
    {
        Transform.localPosition = new Vector3(center.x, center.y, 0f);
        Transform.localScale = new Vector3(size.x, size.y, 1f);
        block.SetVector(SizeId, new Vector4(size.x, size.y, 0f, 0f));
        block.SetVector(OriginId, new Vector4(origin.x, origin.y, 0f, 0f));
    }

    public void Style(Color color, Color deepColor, float intensity, Vector2 body)
    {
        block.SetColor(ColorId, color);
        block.SetColor(DeepColorId, deepColor);
        block.SetFloat(IntensityId, intensity);
        block.SetVector(BodyId, new Vector4(body.x, body.y, 0f, 0f));
    }

    /// <summary>오오라 앞·뒤층이 쓰는 속성 4종 색과 밝기.</summary>
    public void Palette(EliteAffixSettingsSO settings)
    {
        block.SetColor(HealColorId, settings.healColor);
        block.SetColor(ShieldColorId, settings.shieldColor);
        block.SetColor(ExplodeColorId, settings.explodeColor);
        block.SetColor(ExplodeDeepColorId, settings.explodeDeepColor);
        block.SetColor(OverchargeColorId, settings.overchargeColor);
        block.SetColor(OverchargeDeepColorId, settings.overchargeDeepColor);
        block.SetFloat(IntensityId, settings.auraIntensity);
    }

    public void Set(int id, float value) => block.SetFloat(id, value);
    public void Set(int id, Vector4 value) => block.SetVector(id, value);
    public void SetAlpha(float alpha) => block.SetFloat(AlphaId, alpha);
    public void Apply() { if (Renderer != null) Renderer.SetPropertyBlock(block); }
}
