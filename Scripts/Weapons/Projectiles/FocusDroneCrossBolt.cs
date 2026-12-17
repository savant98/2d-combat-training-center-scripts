using System.Collections.Generic;
using UnityEngine;

// 집광 드론(FocusDrone) X자 교차탄(2026-12-18 사용자 변경 "범위 안의 Player에게 X자로 에너지탄 — X가 교차하는 지점이 Player 위치").
// 드론의 두 렌즈에서 한 발씩 나가 바깥으로 휘었다가 쏜 순간의 Player 자리에서 서로 엇갈린다(2차 베지어 곡선).
// 곡선은 일정한 속도로 따라가며 이동은 velocity → MovingEntityBase.FixedUpdate(모터 Move)로만 한다. 최대 거리는 Drone 탄과 같다.
// 2026-12-18 검수 지시 2차: 겉모습은 작은 레이저 탄(길쭉한 빛 — 날아가는 방향으로 돌린다)이고, Trail은 탄 굵기에서 시작해 가늘어진다.
// 2026-12-18 검수 지시 3차: 탄 자체에는 피격 판정이 없다. 쏠 때 교차점에 폭발 반경 예고(Volley)가 뜨고, 두 탄이 교차점에 닿으면
// 그 자리에서 작은 레이저 폭발이 일어나 반경 안의 대상만 맞는다(피해 = 탄 피해). 탄은 교차점에서 사라진다.
// 벽·적 공격 막에 막힌 탄은 그 자리에서 사라지고, 두 탄이 모두 막히면 폭발은 취소된다.
// 2026-12-18 검수 지시 4차: 폭발 크기 2배(반경 0.9 — 데이터 blastRadius), 예고 원 위에 십자 조준선(FocusDroneBlastReticle)을 함께 띄운다.
public class FocusDroneCrossBolt : DroneEnemyBullet
{
    [Tooltip("레이저 탄 그림(오른쪽 = 앞)입니다. 날아가는 방향으로 돌립니다.")]
    [SerializeField] private Transform laserVisual;

    private Vector2 pathStart, pathControl, pathEnd, pathPoint;
    private float pathParam;
    private bool curving;
    private Volley volley;
    private bool arrived;
    private readonly List<Collider2D> blastHits = new(8);
    private readonly HashSet<HealthBase> blastTargets = new();
    private static int targetLayers;

    /// <summary>검증용: 곡선을 따라가는 중인지와 곡선 진행 비율(0~1), 교차점.</summary>
    public bool Curving => curving;
    public float PathProgress => pathParam;
    public Vector2 CrossPoint => pathEnd;
    /// <summary>검증용: 레이저 그림이 향하는 방향(월드).</summary>
    public Vector2 LaserDirection => laserVisual != null ? (Vector2)laserVisual.right : Vector2.zero;
    /// <summary>검증용: 이 탄이 속한 교차 사격(폭발 예고·폭발)과 곡선 위의 점(0~1).</summary>
    public Volley CrossVolley => volley;
    public Vector2 PointOnPath(float t) => Point(Mathf.Clamp01(t));

    // 탄은 보이는 빛일 뿐 맞히지 않는다(폭발이 맞힌다). 맞히지 않는 탄이라 반격으로 되돌릴 대상도 아니다.
    protected override bool UsesPathHitDetection => false;
    public override bool CanBeCounterReflected => false;

    public override void OnSpawnedFromPool()
    {
        base.OnSpawnedFromPool();
        curving = false;
        pathParam = 0f;
        volley = null;
        arrived = false;
    }

    /// <summary>쏘기 전에 곡선(시작 = 생성 자리, 조절점, 교차점)을 정한다. Initialize보다 먼저 부른다.</summary>
    public void SetPath(Vector2 start, Vector2 control, Vector2 end)
    {
        pathStart = start;
        pathControl = control;
        pathEnd = end;
        pathPoint = start;
        pathParam = 0f;
        curving = true;
    }

    /// <summary>곡선 길이(칸) 근사 — 두 탄이 교차점에 함께 닿도록 쏘는 쪽이 탄마다 속도를 나눈다.</summary>
    public static float PathLength(Vector2 start, Vector2 control, Vector2 end, int segments = 24)
    {
        float length = 0f;
        Vector2 previous = start;
        for (int i = 1; i <= segments; i++)
        {
            float t = i / (float)segments, u = 1f - t;
            Vector2 point = u * u * start + 2f * u * t * control + t * t * end;
            length += Vector2.Distance(previous, point);
            previous = point;
        }
        return length;
    }

    /// <summary>교차점 폭발을 함께 쓰는 사격에 넣는다(Initialize 뒤, 첫 이동 전).</summary>
    public void JoinVolley(Volley shared)
    {
        volley = shared;
        arrived = false;
    }

    public override void Initialize(CharacterController2D owner, WeaponBaseSO.DamageInfo damageInfo, float speed, int count, LayerMask collideLayer)
    {
        FireConeAngle = 180f;
        base.Initialize(owner, damageInfo, speed, count, collideLayer);
        if (curving)
        {
            Vector2 tangent = Tangent(0f);
            if (tangent.sqrMagnitude > .0001f) velocity = tangent.normalized * speed;
        }
        OrientLaser();
    }

    protected override void FixedUpdate()
    {
        if (curving && !isReturning) FollowPath(Time.fixedDeltaTime);
        if (isReturning) return;
        base.FixedUpdate();
        OrientLaser();
    }

    protected override void ReturnToPool()
    {
        if (isReturning) return;
        // 교차점에 닿기 전에 사라지면(벽·막·최대 거리·풀 정리) 사격에서 빠진다 — 모두 빠지면 폭발이 취소된다.
        if (volley != null && !arrived) volley.BoltLost();
        volley = null;
        base.ReturnToPool();
    }

    private void OrientLaser()
    {
        if (laserVisual == null || isReturning || velocity.sqrMagnitude < .0001f) return;
        laserVisual.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg);
    }

    // 지난 목표점에 닿았으면 곡선을 한 걸음(speed × dt) 더 나아간 점을 다음 목표로 삼는다.
    // 생성 직후 이동을 한 번 건너뛰는 프레임에는 목표를 그대로 둔다(건너뛴 만큼 앞당겨 튀지 않게).
    // 교차점에 닿으면 사격(Volley)이 있으면 폭발하고 사라지며, 없으면(단독 탄) 예전처럼 곧게 날아간다.
    private void FollowPath(float dt)
    {
        if (dt <= 0f) return;
        Vector2 position = transform.position;
        if ((position - pathPoint).sqrMagnitude < .0004f)
        {
            if (pathParam >= 1f)
            {
                curving = false;
                if (volley != null)
                {
                    Arrive();
                    return;
                }
                Vector2 exit = Tangent(1f);
                velocity = (exit.sqrMagnitude > .0001f ? exit.normalized : velocity.normalized) * speed;
                return;
            }
            float rate = Tangent(pathParam).magnitude;
            pathParam = rate > .0001f ? Mathf.Min(1f, pathParam + speed * dt / rate) : 1f;
            pathPoint = Point(pathParam);
        }
        velocity = (pathPoint - position) / dt;
    }

    // 교차점에 닿음: 먼저 닿은 탄이 폭발시키고, 두 탄 모두 그 자리에서 사라진다.
    private void Arrive()
    {
        arrived = true;
        var shot = volley;
        if (shot.TryDetonate()) Detonate(shot);
        ReturnToPool();
    }

    // 교차점 레이저 폭발: 예고를 실제 반경 표시로 바꾸고, 반경 안의 적 공격 대상(Player·서버)을 한 번씩 맞힌다(모터 공격 질의).
    private void Detonate(Volley shot)
    {
        Vector2 center = shot.Center;
        shot.EndWarning(true);
        if (shot.Radius > 0f && damageInfo.damage > 0f && motor != null)
        {
            if (targetLayers == 0) targetLayers = 1 << LayerMask.NameToLayer("Player");
            var filter = new ContactFilter2D { useTriggers = true };
            filter.SetLayerMask(targetLayers);
            RaycastMotor2D.InvalidateAttackQuerySync();
            motor.OverlapAttackCircle(center, shot.Radius, filter, blastHits);
            blastTargets.Clear();
            foreach (var hit in blastHits)
            {
                var health = EnemyAttackTargets.Of(hit);
                if (health == null || health.IsInvincible || !blastTargets.Add(health)) continue;
                Vector2 point = hit.ClosestPoint(center);
                if (health is PlayerHealth player) player.TakeDamage(damageInfo, point);
                else if (health is ServerHealth server) server.TakeDamage(damageInfo, point);
                shot.CountDamaged();
            }
        }
        if (shot.Feedback != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(shot.Feedback, center);
    }

    private Vector2 Point(float t)
    {
        float u = 1f - t;
        return u * u * pathStart + 2f * u * t * pathControl + t * t * pathEnd;
    }

    private Vector2 Tangent(float t) => 2f * (1f - t) * (pathControl - pathStart) + 2f * t * (pathEnd - pathControl);

    /// <summary>
    /// 한 번의 X자 교차 사격(탄 두 발이 같이 쓰는 교차점 폭발). 쏠 때 교차점에 폭발 반경 예고와 십자 조준선을 띄우고,
    /// 먼저 닿은 탄이 폭발시킨다. 닿기 전에 탄이 모두 사라지면 예고·조준선을 거두고 취소한다.
    /// </summary>
    public sealed class Volley
    {
        public Vector2 Center { get; }
        public float Radius { get; }
        public FeedbackDataSO Feedback { get; }
        public bool Detonated { get; private set; }
        public bool Cancelled { get; private set; }
        public bool Resolved => Detonated || Cancelled;
        /// <summary>검증용: 폭발에 맞은 대상 수, 예고가 지금 떠 있는지와 그 표시.</summary>
        public int DamagedCount { get; private set; }
        public bool WarningShown => OwnsWarning() && warning.IsDisplaying && warning.IsWarning;
        public ConstructorExplosionRange WarningRange => OwnsWarning() ? warning : null;
        public bool ReticleShown => OwnsReticle() && reticle.IsDisplaying;
        public FocusDroneBlastReticle Reticle => OwnsReticle() ? reticle : null;

        private ConstructorExplosionRange warning;
        private readonly int warningLease;
        private FocusDroneBlastReticle reticle;
        private readonly int reticleLease;
        private readonly CharacterController2D owner;
        private int liveBolts;

        public Volley(Vector2 center, float radius, FeedbackDataSO feedback, ConstructorExplosionRange warningPrefab,
            FocusDroneBlastReticle reticlePrefab, float warningTime, CharacterController2D owner, int bolts)
        {
            Center = center;
            Radius = Mathf.Max(0f, radius);
            Feedback = feedback;
            this.owner = owner;
            liveBolts = Mathf.Max(0, bolts);
            if (warningPrefab != null && Radius > 0f && WorldEntityPool.Instance != null)
            {
                warning = WorldEntityPool.Instance.Spawn(warningPrefab, center, Quaternion.identity);
                warningLease = warning.LeaseId;
                warning.InitializeWarning(Radius, Mathf.Max(.05f, warningTime), owner);
            }
            if (reticlePrefab != null && Radius > 0f && WorldEntityPool.Instance != null)
            {
                reticle = WorldEntityPool.Instance.Spawn(reticlePrefab, center, Quaternion.identity);
                reticleLease = reticle.LeaseId;
                reticle.Show(Radius, Mathf.Max(.05f, warningTime), owner);
            }
            if (liveBolts == 0) Cancel();
        }

        internal bool TryDetonate()
        {
            if (Resolved) return false;
            Detonated = true;
            return true;
        }

        internal void BoltLost()
        {
            if (Resolved) return;
            if (--liveBolts <= 0) Cancel();
        }

        internal void CountDamaged() => DamagedCount++;

        // 폭발하면 실제 반경을 잠깐 보여 주고(Constructor 폭발과 같은 표시), 취소되면 바로 거둔다.
        // 십자 조준선은 둘 다 바로 거둔다(폭발 효과가 그 자리를 덮는다).
        internal void EndWarning(bool showBlast)
        {
            if (OwnsWarning())
            {
                if (showBlast) warning.InitializeRange(Radius, .25f, owner);
                else warning.ForceReturnToPool();
            }
            warning = null;
            if (OwnsReticle()) reticle.ForceReturnToPool();
            reticle = null;
        }

        private void Cancel()
        {
            Cancelled = true;
            EndWarning(false);
        }

        private bool OwnsWarning() => warning != null && warning.LeaseId == warningLease && !warning.IsReturning;
        private bool OwnsReticle() => reticle != null && reticle.LeaseId == reticleLease && !reticle.IsReturning;
    }
}
