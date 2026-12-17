using UnityEngine;

// 집광 드론(FocusDrone) X자 교차 사격(2026-12-18 사용자 변경 — "Bomber와 지나치게 똑같으니 범위 안의 Player에게 X자로 에너지탄,
// X가 교차하는 지점이 Player 위치, Drone과 달리 공격 각도에 영향을 받지 않음").
// 시작 조건·준비·회수·거리 유지 예약은 Drone 사격(FlyingShootAbility)을 그대로 쓴다(사거리·사격선·사격 각도).
// 2026-12-18 검수 지시 2차: 사격 각도는 바로 아래 기준 40도(aimAxis = Down) — 벗어나면 거리 유지가 Player 위쪽 자리로 옮긴 뒤 다시 확인한다.
// - 준비: 멈춰 Player를 바라보고 두 렌즈가 달아오른다(Clip). 로터가 빨라지고 떠 있는 흔들림이 줄어든다(FocusDroneRig).
// - 실행: 쏜 순간의 Player 자리를 교차점으로 삼아, 두 렌즈에서 한 발씩 바깥으로 휘었다가 교차점에서 crossAngle로 엇갈리는 탄(FocusDroneCrossBolt)을 쏜다.
//   반동은 한 번(교차점 반대쪽 외부 힘)만 받는다.
// 2026-12-18 검수 지시 3차: 탄은 직접 맞지 않는다. 쏠 때 교차점에 폭발 반경 예고를 띄우고(FocusDroneCrossBolt.Volley),
//   두 탄이 교차점에 같은 때 닿도록 곡선 길이에 맞춰 탄마다 속도를 나눈다(긴 쪽이 탄 속도). 닿으면 작은 레이저 폭발(blastRadius).
// 2026-12-18 검수 지시 4차: 예고 원과 함께 교차점에 십자 조준선(blastReticlePrefab)을 띄운다.
// 이동은 controller.Velocity만 바꾸고 사격선은 모터(RaycastMotor2D) 질의를 쓴다.
public class FocusDroneCrossFireAbility : FlyingShootAbility
{
    [Tooltip("탄이 나가는 두 렌즈(몸 기울기·떠 있음을 따라간다)입니다.")]
    [SerializeField] private Transform[] emitters = new Transform[0];
    [SerializeField] private FocusDroneRig rig;

    private FocusDroneCrossFireDataSO crossData;

    /// <summary>검증용: 마지막 사격의 교차점·쏜 탄 수·실행 횟수.</summary>
    public Vector2 LastCrossPoint { get; private set; }
    public int LastBoltCount { get; private set; }
    public int VolleyCount { get; private set; }
    public FocusDroneCrossBolt[] LastBolts { get; } = new FocusDroneCrossBolt[2];
    /// <summary>검증용: 마지막 사격의 교차점 폭발(예고·폭발·취소)과 두 탄이 교차점에 닿기까지 걸리는 시간(초).</summary>
    public FocusDroneCrossBolt.Volley LastVolley { get; private set; }
    public float LastArrivalTime { get; private set; }
    public Transform[] Emitters => emitters;

    // 직접 생성한 적은 쓰러진 뒤에도 패턴이 끝까지 돌 수 있어, 준비 중 쓰러지면 쏘지 않는다.
    private bool Alive => controller == null || controller.Health == null || controller.Health.currentHP > 0f;

    protected override void Awake()
    {
        base.Awake();
        crossData = (FocusDroneCrossFireDataSO)data;
        if (rig == null) rig = GetComponent<FocusDroneRig>();
    }

    protected override void OnWindupStart()
    {
        base.OnWindupStart();
        // 쏘는 순간 폭발 예고 표시·조준선을 처음 만드느라 끊기지 않게 풀을 미리 채운다.
        if (WorldEntityPool.Instance != null)
        {
            if (crossData.blastWarningPrefab != null) WorldEntityPool.Instance.Prewarm(crossData.blastWarningPrefab);
            if (crossData.blastReticlePrefab != null) WorldEntityPool.Instance.Prewarm(crossData.blastReticlePrefab);
        }
        if (rig != null)
        {
            rig.SpinBoost = crossData.windupSpinBoost;
            rig.BobScale = crossData.windupBobScale;
        }
    }

    protected override void OnExecuteStart()
    {
        if (!Alive) return;
        FaceTarget();
        FireCross();
    }

    protected override void OnExecute(float t) => Hover();

    protected override bool CanFinishExecute(float elapsed) => elapsed >= data.executeTime;

    protected override void OnRecoverStart()
    {
        if (rig != null)
        {
            rig.SpinBoost = 1f;
            rig.BobScale = 1f;
        }
    }

    protected override void OnStop()
    {
        if (rig != null)
        {
            rig.SpinBoost = 1f;
            rig.BobScale = 1f;
        }
        base.OnStop();
    }

    private void FireCross()
    {
        VolleyCount++;
        LastBoltCount = 0;
        LastBolts[0] = LastBolts[1] = null;
        LastVolley = null;
        if (!HasTarget) AcquireTarget();
        if (!HasTarget || crossData.projectilePrefab == null || WorldEntityPool.Instance == null) return;

        Vector2 left = EmitterPosition(0), right = EmitterPosition(1);
        Vector2 center = (left + right) * .5f;
        Vector2 cross = target.position;
        Vector2 toCross = cross - center;
        Vector2 aim = toCross.sqrMagnitude > .0001f ? toCross.normalized : Vector2.down;
        float distance = Mathf.Max(crossData.minCrossDistance, toCross.magnitude);
        cross = center + aim * distance;
        LastCrossPoint = cross;

        // 조준선의 왼쪽(+n)에 있는 렌즈 탄은 오른쪽(−n)으로 넘어가며, 오른쪽 렌즈 탄은 그 반대로 교차점을 지난다.
        Vector2 normal = new(-aim.y, aim.x);
        bool leftIsPositive = Vector2.Dot(left - center, normal) >= Vector2.Dot(right - center, normal);
        float half = crossData.crossAngle * .5f * Mathf.Deg2Rad;
        float bend = distance * crossData.bendRatio;
        var starts = new Vector2[2];
        var controls = new Vector2[2];
        var lengths = new float[2];
        for (int i = 0; i < 2; i++)
        {
            starts[i] = i == 0 ? left : right;
            float side = (i == 0) == leftIsPositive ? 1f : -1f;
            Vector2 arrival = Mathf.Cos(half) * aim - side * Mathf.Sin(half) * normal;
            controls[i] = cross - arrival * bend;
            lengths[i] = FocusDroneCrossBolt.PathLength(starts[i], controls[i], cross);
        }
        // 두 탄이 교차점에 함께 닿게: 긴 곡선이 탄 속도로 걸리는 시간에 짧은 곡선도 맞춘다.
        float speed = Mathf.Max(.1f, crossData.projectileSpeed);
        LastArrivalTime = Mathf.Max(lengths[0], lengths[1]) / speed;
        for (int i = 0; i < 2; i++)
        {
            float boltSpeed = LastArrivalTime > .0001f ? lengths[i] / LastArrivalTime : speed;
            var projectile = WorldEntityPool.Instance.Spawn(crossData.projectilePrefab, starts[i], Quaternion.identity);
            if (projectile is FocusDroneCrossBolt bolt)
            {
                bolt.SetPath(starts[i], controls[i], cross);
                bolt.MaxTravelDistance = crossData.maxBulletDistance;
                LastBolts[i] = bolt;
            }
            projectile.Initialize(controller, crossData.damageInfo, boltSpeed, 1, crossData.collideLayer);
            LastBoltCount++;
        }

        // 교차점 폭발: 예고·조준선은 탄이 닿을 때까지(물리 두 틱 + 여유) 띄우고, 실제로는 먼저 닿은 탄이 폭발시키며 끝낸다.
        int bolts = (LastBolts[0] != null ? 1 : 0) + (LastBolts[1] != null ? 1 : 0);
        LastVolley = new FocusDroneCrossBolt.Volley(cross, crossData.blastRadius, crossData.blastFeedback, crossData.blastWarningPrefab,
            crossData.blastReticlePrefab, LastArrivalTime + Time.fixedDeltaTime * 2f + .15f, controller, bolts);
        foreach (var bolt in LastBolts)
            if (bolt != null) bolt.JoinVolley(LastVolley);

        if (crossData.recoilSpeed > 0f)
            controller.AddKnockback(-aim * crossData.recoilSpeed);
    }

    private Vector2 EmitterPosition(int index)
    {
        if (emitters != null && index < emitters.Length && emitters[index] != null) return emitters[index].position;
        return (Vector2)transform.position + new Vector2(index == 0 ? -.4f : .4f, -.2f);
    }
}
