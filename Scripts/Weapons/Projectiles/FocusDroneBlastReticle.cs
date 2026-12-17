using UnityEngine;

// 집광 드론 교차점 폭발의 십자 조준선(2026-12-18 검수 지시 4차 "십자 조준선을 만들어줘").
// 피해 판정과 별개인 표시다. 쏠 때 교차점에 폭발 반경 예고(ConstructorExplosionRange)와 함께 뜬다.
// 처음에는 기울고 크게 벌어진 채로 나타나 잠금 시간 동안 조여 들며 바로 선다(조준 고정).
// 그 뒤에는 예고 원과 같은 박자로 깜빡이고, 폭발·취소 때 FocusDroneCrossBolt.Volley가 함께 거둔다.
// 팔 4개는 범위 원과 같은 재질의 선이다. 반경에 맞춰 좌표만 바꾸므로 선 두께는 폭발 크기와 관계없이 그대로다.
public sealed class FocusDroneBlastReticle : WorldEntityBase
{
    [SerializeField] private Transform visualRoot;
    [Tooltip("위·오른쪽·아래·왼쪽 팔(점 두 개짜리 선)입니다.")]
    [SerializeField] private LineRenderer[] arms = new LineRenderer[4];
    [SerializeField, Min(.01f)] private float lineWidth = .06f;
    [Tooltip("팔이 시작하는 거리(반경 대비)입니다. 가운데를 비워 교차점이 보이게 합니다.")]
    [SerializeField, Range(0f, 1f)] private float innerRatio = .3f;
    [Tooltip("팔이 끝나는 거리(반경 대비)입니다. 1보다 크면 폭발 원 밖으로 조금 나옵니다.")]
    [SerializeField, Range(.5f, 2f)] private float outerRatio = 1.3f;
    [Tooltip("나타날 때 벌어진 배율입니다. 잠금 시간 동안 1배로 조여 듭니다.")]
    [SerializeField, Min(1f)] private float lockSpread = 1.7f;
    [Tooltip("나타날 때 기운 각도(도)입니다. 잠금 시간 동안 0도로 바로 섭니다.")]
    [SerializeField] private float lockTilt = 45f;
    [Tooltip("잠금(조여 듦) 시간 = 표시 시간 × 이 비율이고, 최대 maxLockTime초입니다.")]
    [SerializeField, Range(.05f, 1f)] private float lockPortion = .4f;
    [SerializeField, Min(.02f)] private float maxLockTime = .25f;

    public float Radius { get; private set; }
    public bool IsDisplaying => initialized && !isReturning;
    public int LeaseId { get; private set; }
    /// <summary>검증용: 잠금 진행(0 = 막 나타남, 1 = 조여 들어 바로 섬), 팔 바깥 끝까지 거리, 기운 각도, 켜진 팔 수.</summary>
    public float LockProgress => lockTime > 0f ? Mathf.Clamp01(age / lockTime) : 1f;
    public float ArmReach { get; private set; }
    public float Tilt { get; private set; }
    public int VisibleArms
    {
        get
        {
            int count = 0;
            if (arms != null)
                foreach (var arm in arms)
                    if (arm != null && arm.enabled) count++;
            return count;
        }
    }

    private static readonly Vector2[] Directions = { Vector2.up, Vector2.right, Vector2.down, Vector2.left };
    private Color[] restStart;
    private Color[] restEnd;
    private float age;
    private float lifeTime;
    private float lockTime;
    private bool initialized;

    protected override void Awake()
    {
        base.Awake();
        if (visualRoot == null) visualRoot = transform.Find("Visual");
        if (arms == null || arms.Length == 0) arms = GetComponentsInChildren<LineRenderer>(true);
        restStart = new Color[arms.Length];
        restEnd = new Color[arms.Length];
        for (int i = 0; i < arms.Length; i++)
        {
            if (arms[i] == null) continue;
            restStart[i] = arms[i].startColor;
            restEnd[i] = arms[i].endColor;
        }
        if (col != null) col.enabled = false;
        HideVisual();
    }

    public override void OnSpawnedFromPool()
    {
        base.OnSpawnedFromPool();
        initialized = false;
        unchecked { LeaseId++; }
        age = Radius = ArmReach = Tilt = 0f;
        HideVisual();
    }

    /// <summary>교차점에 조준선을 띄운다. duration이 지나면 스스로 사라진다(보통은 그 전에 폭발·취소로 거둔다).</summary>
    public void Show(float radius, float duration, CharacterController2D source = null)
    {
        Radius = Mathf.Max(0f, radius);
        lifeTime = Mathf.Max(.05f, duration);
        lockTime = Mathf.Min(maxLockTime, lifeTime * lockPortion);
        age = 0f;
        owner = source;
        if (Radius <= 0f || arms == null || arms.Length == 0 || WorldEntityPool.Instance == null)
        {
            ReturnToPool();
            return;
        }
        initialized = true;
        foreach (var arm in arms)
        {
            if (arm == null) continue;
            arm.useWorldSpace = false;
            arm.loop = false;
            arm.positionCount = 2;
            arm.widthCurve = AnimationCurve.Constant(0f, 1f, 1f);
            arm.widthMultiplier = lineWidth;
            arm.enabled = true;
        }
        Animate();
    }

    private void Update()
    {
        if (!initialized || isReturning) return;
        age += Time.deltaTime;
        if (age >= lifeTime) { ReturnToPool(); return; }
        Animate();
    }

    private void Animate()
    {
        float lockT = LockProgress;
        float eased = 1f - (1f - lockT) * (1f - lockT) * (1f - lockT);
        float spread = Mathf.Lerp(lockSpread, 1f, eased);
        Tilt = Mathf.Lerp(lockTilt, 0f, eased);
        if (visualRoot != null) visualRoot.localRotation = Quaternion.Euler(0f, 0f, Tilt);
        float inner = Radius * innerRatio * spread;
        ArmReach = Radius * outerRatio * spread;

        // 조여 드는 동안 서서히 밝아지고, 잠근 뒤에는 예고 원과 같은 식(폭발이 가까울수록 빨라짐)으로 깜빡인다.
        float alpha;
        if (lockT < 1f) alpha = Mathf.Lerp(.35f, 1f, eased);
        else
        {
            float phase = (age * 3f + age * age * 4f / lifeTime) * Mathf.PI * 2f;
            alpha = .78f + Mathf.Sin(phase) * .22f;
        }
        for (int i = 0; i < arms.Length; i++)
        {
            var arm = arms[i];
            if (arm == null) continue;
            Vector2 direction = Directions[i % Directions.Length];
            arm.SetPosition(0, direction * inner);
            arm.SetPosition(1, direction * ArmReach);
            var start = restStart[i]; start.a *= alpha;
            var end = restEnd[i]; end.a *= alpha;
            arm.startColor = start;
            arm.endColor = end;
        }
    }

    private void HideVisual()
    {
        if (arms != null)
        {
            for (int i = 0; i < arms.Length; i++)
            {
                if (arms[i] == null) continue;
                arms[i].enabled = false;
                if (restStart != null && i < restStart.Length)
                {
                    arms[i].startColor = restStart[i];
                    arms[i].endColor = restEnd[i];
                }
            }
        }
        if (visualRoot != null) visualRoot.localRotation = Quaternion.identity;
    }

    protected override void ReturnToPool()
    {
        if (isReturning) return;
        initialized = false;
        HideVisual();
        base.ReturnToPool();
    }

    public override void ForceReturnToPool()
    {
        if (isReturning) return;
        base.ForceReturnToPool();
    }

    private void OnDisable()
    {
        initialized = false;
        HideVisual();
    }
}
