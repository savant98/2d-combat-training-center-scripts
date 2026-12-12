using UnityEngine;

// 어둠 속 광원(원형·원뿔, 2026-12-08). 켜져 있는 동안 DarknessRenderer 목록에 등록되고, DarknessPass가 화면에 걸친 광원 중
// 점수 상위 15개를 1~15번 칸에 넣는다(0번은 Player 헬멧등).
// - 빛: L = 세기 × (1 − u²)² / (1 + 꼬리·u²), u = (거리 − 안쪽 반경) / (반경 − 안쪽 반경), 안쪽 반경 = 반경 × (1 − 부드러움)
//   (꼬리 0·부드러움 1이면 L = 세기·(1 − (d/r)²)², 거리 ≥ 반경이면 0). 원뿔은 smoothstep(cos 바깥 반각, cos 안쪽 반각, cos θ)를 곱한다.
// - 2026-12-11 어둠 개편(폐광 3차 누락 보완): 빛에 색이 있다(가장자리 색 → 가운데 색, 화면에서 더해짐). 세기는 0~2 — 1을 넘으면
//   웅덩이가 원래보다 밝고 따뜻하다. 색을 비워 두면(흰색·꼬리 0) 흰빛이다.
// - 위치·방향은 고정 틱 이동체(FixedMotionBody)의 화면용 포즈를 따른다(광차 전조등이 차체와 어긋나지 않게).
// - 켜기·끄기는 SetOn(켜짐, 전환 초)로 부드럽게 바꾼다(게임 시간 — 일시정지 중에는 멈춘다). 깜박임은 선택(flickerAmount).
// 다른 코드가 쓰는 API: SetOn, IsOn, Radius, Intensity, Direction(월드 방향 지정), SetAngles.
[DisallowMultipleComponent]
public sealed class DarknessLight : MonoBehaviour
{
    public enum LightShape
    {
        Circle,
        Cone,
    }

    [SerializeField] private LightShape shape = LightShape.Circle;
    [Tooltip("빛이 닿는 반경(칸)")]
    [SerializeField, Min(0.01f)] private float radius = 6f;
    [Tooltip("세기(0~2). 1이면 빛의 중심이 원래 밝기, 1을 넘으면 원래보다 밝다")]
    [SerializeField, Range(0f, MaxIntensity)] private float intensity = 1f;
    [Tooltip("가장자리 부드러움. 1 = 중심부터 감쇠 곡선, 0 = 반경에서 딱 끊김(1 − 부드러움 = 가운데 평탄 비율)")]
    [SerializeField, Range(0f, 1f)] private float softness = 0.6f;
    [Tooltip("꼬리 F. L = 세기 × (1 − u²)² / (1 + F·u²) — 0이면 옛 감쇠, 클수록 가장자리로 빨리 어두워진다")]
    [SerializeField, Min(0f)] private float tail;

    [Header("빛 색")]
    [Tooltip("빛 가운데 색. 빛이 약한 가장자리일수록 가장자리 색에 가깝다")]
    [SerializeField] private Color color = Color.white;
    [Tooltip("빛 가장자리 색")]
    [SerializeField] private Color edgeColor = Color.white;

    [Header("원뿔")]
    [Tooltip("끄면 direction을 로컬 방향으로 읽는다(회전·좌우 반전 반영, 기본 로컬 right). 켜면 월드 방향")]
    [SerializeField] private bool worldDirection;
    [SerializeField] private Vector2 direction = Vector2.right;
    [Tooltip("안쪽 전체 각(도). 이 안은 세기 그대로")]
    [SerializeField, Range(0f, 360f)] private float innerAngle = 30f;
    [Tooltip("바깥 전체 각(도). 안쪽 각에서 여기까지 부드럽게 줄어든다")]
    [SerializeField, Range(0f, 360f)] private float outerAngle = 55f;

    [Header("깜박임(선택)")]
    [Tooltip("깜박임 깊이(0 = 없음, 1 = 순간적으로 꺼질 만큼)")]
    [SerializeField, Range(0f, 1f)] private float flickerAmount;
    [Tooltip("깜박임 빠르기")]
    [SerializeField, Min(0f)] private float flickerSpeed = 7f;

    [Header("켜기·끄기")]
    [SerializeField] private bool startOn = true;
    [Tooltip("SetOn(bool)의 전환 시간(초)")]
    [SerializeField, Min(0f)] private float fadeTime = 0.25f;

    public const float MaxIntensity = 2f;

    private bool initialized;
    private float fromLevel, toLevel, fadeStart, fadeDuration;
    private float flickerSeed;

    public LightShape Shape
    {
        get => shape;
        set => shape = value;
    }

    /// <summary>빛이 닿는 반경(칸).</summary>
    public float Radius
    {
        get => radius;
        set => radius = Mathf.Max(0.01f, value);
    }

    /// <summary>세기(0~2). 켜기·끄기 전환과 깜박임은 따로 곱한다.</summary>
    public float Intensity
    {
        get => intensity;
        set => intensity = Mathf.Clamp(value, 0f, MaxIntensity);
    }

    /// <summary>꼬리 F(0 = 옛 감쇠).</summary>
    public float Tail
    {
        get => tail;
        set => tail = Mathf.Max(0f, value);
    }

    /// <summary>빛 가운데 색(sRGB — 화면에는 선형으로 바꿔 넘긴다).</summary>
    public Color Color
    {
        get => color;
        set => color = value;
    }

    /// <summary>빛 가장자리 색(sRGB).</summary>
    public Color EdgeColor
    {
        get => edgeColor;
        set => edgeColor = value;
    }

    public float Softness
    {
        get => softness;
        set => softness = Mathf.Clamp01(value);
    }

    public float FadeTime
    {
        get => fadeTime;
        set => fadeTime = Mathf.Max(0f, value);
    }

    /// <summary>원뿔 방향. 값을 넣으면 월드 방향으로 쓴다(그 뒤 로컬 회전·좌우 반전은 무시).</summary>
    public Vector2 Direction
    {
        get => direction;
        set
        {
            direction = value;
            worldDirection = true;
        }
    }

    public float InnerAngle => Mathf.Min(innerAngle, outerAngle);
    public float OuterAngle => Mathf.Max(innerAngle, outerAngle);

    /// <summary>목표 상태가 켜짐인지(전환 중이어도 목표 기준).</summary>
    public bool IsOn
    {
        get
        {
            EnsureInitialized();
            return toLevel > 0.5f;
        }
    }

    /// <summary>켜기·끄기 전환 단계(0 = 꺼짐, 1 = 켜짐).</summary>
    public float Level
    {
        get
        {
            EnsureInitialized();
            if (fadeDuration <= 0f)
                return toLevel;

            float t = (Time.time - fadeStart) / fadeDuration;
            if (t >= 1f)
                return toLevel;

            t = Mathf.Clamp01(t);
            return Mathf.Lerp(fromLevel, toLevel, t * t * (3f - 2f * t));
        }
    }

    /// <summary>지금 깜박임 배율(깜박임이 없으면 1).</summary>
    public float Flicker
    {
        get
        {
            if (flickerAmount <= 0f || flickerSpeed <= 0f)
                return 1f;

            EnsureInitialized();
            // 잡음의 위쪽 구간만 세게 써서 평소엔 거의 켜져 있다가 가끔 깊게 어두워지는 낡은 전등처럼 보이게 한다.
            float noise = Mathf.PerlinNoise(flickerSeed, Time.time * flickerSpeed);
            float dip = Mathf.Clamp01((noise - 0.35f) / 0.65f);
            return 1f - flickerAmount * dip * dip;
        }
    }

    /// <summary>화면에 쓰는 세기 = 세기 × 전환 단계 × 깜박임.</summary>
    public float EffectiveIntensity
    {
        get
        {
            float level = Level;
            return level <= 0f || intensity <= 0f ? 0f : intensity * level * Flicker;
        }
    }

    internal float CosInner => Mathf.Cos(0.5f * InnerAngle * Mathf.Deg2Rad);
    // smoothstep(바깥, 안쪽)이 0으로 나뉘지 않게 바깥을 조금 더 넓힌다.
    internal float CosOuter => Mathf.Min(Mathf.Cos(0.5f * OuterAngle * Mathf.Deg2Rad), CosInner - 0.001f);

    /// <summary>fadeTime 동안 켜거나 끈다.</summary>
    public void SetOn(bool on) => SetOn(on, fadeTime);

    /// <summary>fade초 동안 켜거나 끈다(0이면 바로). 전환 중에 다시 부르면 지금 단계에서 이어 간다.</summary>
    public void SetOn(bool on, float fade)
    {
        float now = Level;
        fromLevel = now;
        toLevel = on ? 1f : 0f;
        fadeStart = Time.time;
        fadeDuration = Mathf.Max(0f, fade);
    }

    /// <summary>원뿔의 안쪽·바깥 전체 각(도).</summary>
    public void SetAngles(float inner, float outer)
    {
        innerAngle = Mathf.Clamp(inner, 0f, 360f);
        outerAngle = Mathf.Clamp(Mathf.Max(inner, outer), 0f, 360f);
    }

    // 화면용 위치와 월드 원뿔 방향(원형이면 0).
    internal void GetPose(out Vector3 position, out Vector2 worldDir)
    {
        FixedMotionBody.GetPresentationPose(transform, out position, out Quaternion rotation);
        if (shape != LightShape.Cone)
        {
            worldDir = Vector2.zero;
            return;
        }

        Vector2 d = direction.sqrMagnitude > 1e-8f ? direction : Vector2.right;
        if (!worldDirection)
        {
            Vector3 scale = transform.lossyScale;
            d = rotation * new Vector3(d.x * Mathf.Sign(scale.x), d.y * Mathf.Sign(scale.y), 0f);
        }

        worldDir = d.sqrMagnitude > 1e-8f ? d.normalized : Vector2.right;
    }

    private void Awake() => EnsureInitialized();

    private void OnEnable()
    {
        EnsureInitialized();
        DarknessRenderer.Register(this);
    }

    private void OnDisable() => DarknessRenderer.Unregister(this);

    private void OnValidate()
    {
        if (outerAngle < innerAngle)
            outerAngle = innerAngle;
    }

    private void EnsureInitialized()
    {
        if (initialized)
            return;

        initialized = true;
        fromLevel = toLevel = startOn ? 1f : 0f;
        fadeDuration = 0f;
        flickerSeed = Random.Range(0f, 100f);
    }
}
