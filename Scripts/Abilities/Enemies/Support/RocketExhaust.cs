using UnityEngine;

// 로켓 분사구 하나(표시 전용, 2026-12-21 Supervisor 적 검수 1차 — 로켓 Thorn 꼬리 노즐과 지그재그 날개 추진기가 같은 장치를 쓴다).
// RocketFlame 입자 묶음(이 장치의 아래 -y로 내뿜는다)을 세기(Throttle)에 맞춰 켜고 크기를 바꾼다.
// - 세기는 목표를 부드럽게 따라가고(response), 점화(Ignite)는 잠깐 치솟았다 가라앉는다. cutoff 아래면 분사를 멈추고 남은 불꽃은 수명대로 사라진다.
// - 방향: 기본은 이 장치의 -y. SetDirection으로 월드 방향을 주면 swivel 노드(비우면 이 Transform)를 그쪽으로 돌린다(최대 각속도 turnSpeed).
//   swivel의 -y가 분사 방향이어야 한다. 부모가 좌우 반전(Facing)돼 있으면 swivel의 x 배율을 뒤집어 화면에서 반전되지 않게 한다.
// - 불꽃 입자는 화면을 보고 그려져(Billboard) Transform을 돌려도 그림이 돌지 않는다(LeapSlamThrusters와 같은 성질).
//   그래서 분사 방향의 월드 각도만큼 입자 시작 회전을 돌린다(입자 회전은 시계 방향이 양수).
// - 판정·이동과 무관하다.
[DisallowMultipleComponent]
public sealed class RocketExhaust : MonoBehaviour
{
    [Tooltip("불꽃 입자 묶음 뿌리(RocketFlame). 세기에 맞춰 크기를 바꾼다. 비우면 이 Transform")]
    [SerializeField] private Transform flameRoot;
    [Tooltip("SetDirection이 돌리는 노드(-y = 분사 방향). 비우면 이 Transform")]
    [SerializeField] private Transform swivel;
    [Tooltip("세기 1일 때 불꽃 배율")]
    [SerializeField, Min(0f)] private float fullScale = 1f;
    [Tooltip("세기가 목표를 따라가는 빠르기(1/초). 0이면 바로")]
    [SerializeField, Min(0f)] private float response = 16f;
    [Tooltip("SetDirection 방향을 따라가는 최대 각속도(도/초). 0이면 바로")]
    [SerializeField, Min(0f)] private float turnSpeed = 900f;
    [Tooltip("이 세기 아래면 분사를 멈춘다")]
    [SerializeField, Min(0f)] private float cutoff = .04f;
    [Tooltip("불꽃 크기 깜빡임(세기 비율)")]
    [SerializeField, Range(0f, .5f)] private float flicker = .08f;

    private ParticleSystem[] flames = System.Array.Empty<ParticleSystem>();
    private ParticleSystem.MinMaxCurve[] baseRotations = System.Array.Empty<ParticleSystem.MinMaxCurve>();
    private float throttle, target;
    private bool aimed, hasAngle;
    private float aimAngle, currentAngle;
    private float appliedAngle = float.NaN;
    private bool firing;
    private float seed;

    public float Throttle => throttle;
    public float TargetThrottle => target;
    public bool IsFiring => firing;
    public float FullScale => fullScale;

    /// <summary>지금 분사 방향(월드, 불꽃 뿌리의 -y)</summary>
    public Vector2 ExhaustDirection => -((Vector2)FlameRoot.localToWorldMatrix.GetColumn(1)).normalized;

    private Transform FlameRoot => flameRoot != null ? flameRoot : transform;
    private Transform Swivel => swivel != null ? swivel : transform;

    private void Awake()
    {
        Cache();
        seed = Random.value * 17f;
    }

    private void Cache()
    {
        flames = FlameRoot.GetComponentsInChildren<ParticleSystem>(true);
        baseRotations = new ParticleSystem.MinMaxCurve[flames.Length];
        for (int i = 0; i < flames.Length; i++) baseRotations[i] = flames[i].main.startRotation;
    }

    private void OnDisable()
    {
        // 풀 반환·꺼짐: 다음에 켤 때 처음부터(점화 상태가 남지 않게)
        throttle = target = 0f;
        firing = false;
        hasAngle = false;
        appliedAngle = float.NaN;
    }

    /// <summary>목표 세기(0 = 끔, 1 = 보통, 1보다 크면 더 세게)</summary>
    public void SetThrottle(float value) => target = Mathf.Max(0f, value);

    /// <summary>점화: 세기를 kick까지 바로 올렸다가 hold로 가라앉힌다.</summary>
    public void Ignite(float kick, float hold)
    {
        throttle = Mathf.Max(throttle, kick);
        target = Mathf.Max(0f, hold);
        Apply();
    }

    /// <summary>분사를 끊는다. clear면 떠 있는 불꽃까지 바로 지운다(풀 재사용).</summary>
    public void Cut(bool clear)
    {
        throttle = target = 0f;
        firing = false;
        foreach (var flame in flames)
            if (flame != null) flame.Stop(true, clear ? ParticleSystemStopBehavior.StopEmittingAndClear : ParticleSystemStopBehavior.StopEmitting);
    }

    /// <summary>분사 방향(월드)을 정한다. swivel이 turnSpeed로 따라 돈다.</summary>
    public void SetDirection(Vector2 worldDirection)
    {
        if (worldDirection.sqrMagnitude < 1e-6f) return;
        aimed = true;
        aimAngle = Mathf.Atan2(worldDirection.x, -worldDirection.y) * Mathf.Rad2Deg;
    }

    /// <summary>방향을 바로 맞춘다(따라 돌지 않음).</summary>
    public void SnapDirection(Vector2 worldDirection)
    {
        SetDirection(worldDirection);
        if (!aimed) return;
        currentAngle = aimAngle;
        hasAngle = true;
        Orient(currentAngle);
        Apply();
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        throttle = response > 0f ? Mathf.Lerp(throttle, target, 1f - Mathf.Exp(-response * dt)) : target;
        if (aimed)
        {
            if (!hasAngle) { currentAngle = aimAngle; hasAngle = true; }
            currentAngle = turnSpeed > 0f ? Mathf.MoveTowardsAngle(currentAngle, aimAngle, turnSpeed * dt) : aimAngle;
            Orient(currentAngle);
        }
        Apply();
    }

    // swivel의 -y가 월드 각도(아래 = 0, 반시계 +)를 향하게. 부모 반전(행렬식 < 0)은 swivel x 배율로 되돌린다.
    private void Orient(float worldAngle)
    {
        var pivot = Swivel;
        float r = worldAngle * Mathf.Deg2Rad;
        var worldUp = new Vector2(-Mathf.Sin(r), Mathf.Cos(r));
        var parent = pivot.parent;
        if (parent == null)
        {
            pivot.rotation = Quaternion.Euler(0f, 0f, worldAngle);
            return;
        }
        Matrix4x4 m = parent.localToWorldMatrix;
        float det = m.m00 * m.m11 - m.m01 * m.m10;
        Vector2 localUp = parent.InverseTransformVector(worldUp);
        if (localUp.sqrMagnitude < 1e-8f) return;
        pivot.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-localUp.x, localUp.y) * Mathf.Rad2Deg);
        Vector3 s = pivot.localScale;
        float sx = Mathf.Abs(s.x) * (det < 0f ? -1f : 1f);
        if (s.x != sx) pivot.localScale = new Vector3(sx, s.y, s.z);
    }

    private void Apply()
    {
        bool on = throttle > cutoff;
        var root = FlameRoot;
        if (on)
        {
            float wobble = flicker > 0f ? 1f + flicker * (Mathf.PerlinNoise(seed, Time.time * 23f) - .5f) * 2f : 1f;
            root.localScale = Vector3.one * (fullScale * throttle * wobble);
        }
        // 입자 그림 회전 = 불꽃 뿌리의 월드 각도(Billboard는 Transform 회전을 따르지 않는다)
        Vector2 up = root.localToWorldMatrix.GetColumn(1);
        float angle = Mathf.Atan2(-up.x, up.y) * Mathf.Rad2Deg;
        if (float.IsNaN(appliedAngle) || Mathf.Abs(Mathf.DeltaAngle(appliedAngle, angle)) > .5f)
        {
            appliedAngle = angle;
            float offset = -angle * Mathf.Deg2Rad;
            for (int i = 0; i < flames.Length; i++)
            {
                if (flames[i] == null) continue;
                var main = flames[i].main;
                main.startRotation = Offset(baseRotations[i], offset);
            }
        }
        if (on == firing) return;
        firing = on;
        foreach (var flame in flames)
        {
            if (flame == null) continue;
            if (on) { if (!flame.isEmitting) flame.Play(false); }
            else flame.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    private static ParticleSystem.MinMaxCurve Offset(ParticleSystem.MinMaxCurve rotation, float offset)
    {
        switch (rotation.mode)
        {
            case ParticleSystemCurveMode.Constant: return new ParticleSystem.MinMaxCurve(rotation.constant + offset);
            case ParticleSystemCurveMode.TwoConstants: return new ParticleSystem.MinMaxCurve(rotation.constantMin + offset, rotation.constantMax + offset);
            default: return rotation;
        }
    }
}
