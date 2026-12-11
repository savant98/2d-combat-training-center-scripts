using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 광차 들이받기(폐광 3차 G4 — 설계 A3 3.2.4, 사용자 결정 D3). 옛 범퍼(파괴 Prop을 체력과 관계없이 즉시 부숨)를 대신한다.
/// - 대상 수집: Running·Airborne 물리 틱마다 한 번, 앞장선 끝(이 단계는 핀 + 진행 방향 × 외형 반 길이) 0.3칸 앞을 가운데로 둔 상자
///   (차량 좌표 높이 1.3, 크기 1.2 × 2.3, 진행 방향 각도)를 모터의 공격 질의(RaycastMotor2D.OverlapAttackBox)로 찾는다(Physics2D 직접 질의 없음).
///   최고 34칸/초에서도 한 틱 이동량이 상자 폭 1.2보다 작아 건너뛰지 않는다.
/// - 분류(설계 3.11-7 순서): ① 파괴 Prop(DestructibleProp — 상자 등) → 피해(체력을 따른다 — 단단한 상자는 한 번에 안 부서질 수 있다)
///   ② 그 밖 Prop 표적(IDungeonPropTarget — 출입구 잔해 등)·출입구 부속(DungeonDoor) → 건너뜀(광차로는 깎이지 않는다)
///   ③ 적(EnemyController + EnemyHealth) → 분쇄 규칙(PropShredder.CanShred — 쓰러짐·보스·Prop 표적·등장 중 제외) 뒤 피해 + 밀침.
///   Player 층은 ramMask에 넣지 않는다(Player는 들이받히지 않는다).
/// - 피해 = ramDamagePerSpeed × (v − ramMinSpeed). v ≤ ramMinSpeed면 아무것도 하지 않는다(피해·밀침·감속·알림 없음).
///   출처 없음(sourceOwner·sourceWeapon null — 무기 게이지·Player 출처 기록에 잡히지 않는다). 쉴드가 있는 적은 근접 무기처럼 쉴드 시스템을 거친다.
/// - 밀침 = 진행 방향 × min(ramPushMax, v × ramPushPerSpeed) + 월드 위 × ramLift(CharacterController2D.AddKnockback —
///   무기 넉백은 무기 출처가 있어야 해서 쓰지 않는다). 쉴드가 남은 적은 × ramShieldPushScale, 외부 힘을 무시하는 적은 0. 살아 남은 적만 민다.
/// - 같은 대상은 ramCooldown초에 한 번(풀 재사용 때 비운다). 맞힐 때마다 광차 속도 × (1 − ramDrag)·불꽃, 그 뒤 Rammed를 알린다.
/// - 두 량 조합(폐광 3차 G8): 상자의 앞장선 끝 = 앞장선 차량의 앞 끝(기관차 frontReach·광석차 −rearReach). 충돌 탐침(CrashProbe)은 달리는 동안
///   차량마다 몸 상자(가로 CrashInset·위 CrashInset 안쪽, 아래는 .35 + CrashFloor — 꺾인 레일에서 차체 끝이 레일 아래로 내려가는 양 허용, J15)를
///   crashMask(고체 지형)와 겹쳐 보고, 출입구 잔해·파괴 Prop(IDungeonPropTarget)·출입구 부속·레일 정차 장치·광차가 아닌 고체에 닿으면 '벽 충돌'로 폭발한다.
///   줄 서서 멈춘 광차·막힌 출입구 앞에 선 광차는 보지 않는다. Editor 템플릿 검사(M3)는 같은 몸 상자(MineCartConsist.Footprint)를 쓴다.
/// </summary>
public sealed partial class MineCart
{
    // 상자: 앞장선 끝에서 진행 방향으로 RamReach칸 앞(가운데), 차량 좌표 높이 RamHeight, 크기 RamBox. 외형이 없으면 옛 몸통 반 길이 근처 값을 쓴다.
    private const float RamReach = .3f, RamHeight = 1.3f, FallbackHalfLength = 1.5f, FallbackTop = 1.94f;
    // 충돌 탐침(G8): 몸 상자 안쪽 여유(가로·위)와 아래 여유(몸 아래 .35에 더함 — J15).
    public const float CrashInset = .15f, CrashFloor = .15f;
    private static readonly Vector2 RamBox = new Vector2(1.2f, 2.3f);

    private readonly Collider2D[] ramHits = new Collider2D[16];
    // 대상 체력(인스턴스 번호) → 마지막으로 들이받은 시각(Time.time). 풀 재사용 때 비운다.
    private readonly Dictionary<int, float> ramClock = new Dictionary<int, float>();

    /// <summary>적·파괴 Prop을 들이받았다(대상 체력, 준 피해 — 쉴드·남은 체력으로 줄기 전 값). 광차 감속을 반영한 뒤 알린다.</summary>
    public event Action<MineCart, HealthBase, float> Rammed;
    /// <summary>들이받은 횟수(파괴 Prop 포함 — 검사용 누계).</summary>
    public int Rams { get; private set; }
    /// <summary>들이받기로 준 피해 합(검사용 누계 — Rammed의 피해 합).</summary>
    public float RamDamage { get; private set; }

    private void RamAhead(Vector2 position, Vector2 heading, float v)
    {
        if (motor == null || ramMask.value == 0 || heading.sqrMagnitude < 1e-6f) return;
        float min = rules != null ? rules.ramMinSpeed : MineCartRulesSO.DefaultRamMinSpeed;
        if (!(v > min)) return;
        heading.Normalize();
        Vector2 up = new Vector2(-heading.y, heading.x);
        if (up.y < 0f) up = -up;
        Vector2 tip = Consisted && posed ? LeadTip() : position + heading * (view != null ? view.HalfLength : FallbackHalfLength);
        Vector2 center = tip + heading * RamReach + up * RamHeight;
        float angle = Mathf.Atan2(heading.y, heading.x) * Mathf.Rad2Deg;
        int count = motor.OverlapAttackBox(center, RamBox, angle, ramHits, ramMask);
        if (count <= 0) return;

        float perSpeed = rules != null ? rules.ramDamagePerSpeed : MineCartRulesSO.DefaultRamDamagePerSpeed;
        float pushPerSpeed = rules != null ? rules.ramPushPerSpeed : MineCartRulesSO.DefaultRamPushPerSpeed;
        float pushMax = rules != null ? rules.ramPushMax : MineCartRulesSO.DefaultRamPushMax;
        float lift = rules != null ? rules.ramLift : MineCartRulesSO.DefaultRamLift;
        float shieldScale = rules != null ? rules.ramShieldPushScale : MineCartRulesSO.DefaultRamShieldPushScale;
        float cooldown = rules != null ? rules.ramCooldown : MineCartRulesSO.DefaultRamCooldown;
        float drag = rules != null ? rules.ramDrag : MineCartRulesSO.DefaultRamDrag;
        float damage = perSpeed * (v - min);
        float now = Time.time;
        int facingSign = SignOf(heading);

        for (int i = 0; i < count; i++)
        {
            var hit = ramHits[i];
            ramHits[i] = null;
            if (hit == null) continue;

            // 분류(설계 3.11-7): 파괴 Prop → 잔해·출입구 부속(건너뜀) → 적.
            HealthBase target;
            EnemyController enemy = null;
            var prop = hit.GetComponentInParent<DestructibleProp>();
            if (prop != null)
            {
                if (prop.IsBroken || !prop.isActiveAndEnabled) continue;
                target = prop;
            }
            else if (hit.GetComponentInParent<IDungeonPropTarget>() != null || hit.GetComponentInParent<DungeonDoor>() != null)
            {
                continue;   // 출입구 잔해(G5a MineDoorRubble 자리)·출입구 부속: 광차로는 깎이지 않는다
            }
            else
            {
                enemy = hit.GetComponentInParent<EnemyController>();
                if (enemy == null || !enemy.isActiveAndEnabled || enemy.Health == null || !PropShredder.CanShred(enemy)) continue;
                target = enemy.Health;
            }

            // 같은 대상(여러 Collider 포함)은 ramCooldown초에 한 번.
            int id = target.GetInstanceID();
            if (ramClock.TryGetValue(id, out float last) && (last >= now || now - last < cooldown)) continue;
            ramClock[id] = now;

            Vector3 point = hit.bounds.center;
            var info = new WeaponBaseSO.DamageInfo
            {
                damage = damage,
                damageType = DamageType.Normal,
                sourceWeapon = null,
                sourceOwner = null,
                knockbackOrigin = tip,
                knockbackFacing = facingSign,
            };
            if (enemy != null)
            {
                var health = enemy.Health;
                var shield = health.enemyShieldSystem;
                bool shielded = shield != null && shield.CurrentShield > 0f && !shield.IsBreaking;
                if (shield == null) health.TakeDamage(info, point);
                else shield.TakeDamage(info, point);
                if (!enemy.IgnoreExternalForces && enemy.isActiveAndEnabled && health.currentHP > 0f)
                {
                    Vector2 push = heading * Mathf.Min(pushMax, v * pushPerSpeed) + Vector2.up * lift;
                    if (shielded) push *= shieldScale;
                    enemy.AddKnockback(push);
                }
            }
            else
            {
                prop.TakeDamage(info, point);
                if (prop.IsBroken) PropsBroken++;
            }

            Rams++;
            RamDamage += damage;
            speed *= 1f - drag;
            sparkPulse = 1f;
            Play(breakFeedback, point);
            try { Rammed?.Invoke(this, target, damage); }
            catch (Exception e) { Debug.LogException(e, this); }
        }
    }
    // 앞장선 차량의 앞 끝(레일 선 높이 — 차량 좌표 y 0).
    private Vector2 LeadTip() => LocoLeads ? locoPose.Point(geometry.frontReach, 0f) : orePose.Point(-geometry.rearReach, 0f);

    /// <summary>검사용: 차량별 충돌 탐침 상자(지금 자세 — 기관차·광석차).</summary>
    public void CrashBoxes(out MineCartConsist.Box loco, out MineCartConsist.Box ore)
    {
        var g = geometry;
        loco = MineCartConsist.BodyBox(locoPose, g.locoRear + CrashInset, g.frontReach - CrashInset, g.bottom + CrashFloor, g.locoTop - CrashInset);
        ore = MineCartConsist.BodyBox(orePose, -g.rearReach + CrashInset, g.oreFront - CrashInset, g.bottom + CrashFloor, (HasCargo ? g.loadedTop : g.oreTop) - CrashInset);
    }

    /// <summary>탐침으로 '벽 충돌' 폭발한 횟수(검사용 누계).</summary>
    public int CrashProbeHits { get; private set; }

    // 충돌 탐침(G8): 레일을 달리는 동안(속도 있음·막힘 아님) 차량별 몸 상자가 고체 지형에 닿았으면 폭발하고 true.
    // 판단값: 공중(Airborne)에서는 탐침하지 않는다 — 기수를 숙인 채(최대 35°) 땅 위 레일에 내려앉을 때 앞끝이 레일 밑 지형에 먼저 닿아
    // 거짓 폭발한다(설계 A3 위험 3). 공중 충돌은 지금처럼 모터 몸통이 맡는다('공중 충돌'·'지형 착지').
    private bool CrashProbe()
    {
        if (!Consisted || !posed || motor == null || crashMask.value == 0) return false;
        if (Mode != State.Running || speed <= HoldSpeed || barred) return false;
        CrashBoxes(out var loco, out var ore);
        if (!Solid(loco) && !Solid(ore)) return false;
        CrashProbeHits++;
        Explode("벽 충돌");
        return true;
    }

    private bool Solid(in MineCartConsist.Box box)
    {
        int count = motor.OverlapAttackBox(box.center, box.size, box.degrees, ramHits, crashMask);
        bool solid = false;
        for (int i = 0; i < count; i++)
        {
            var hit = ramHits[i];
            ramHits[i] = null;
            if (solid || hit == null) continue;
            if (hit.GetComponentInParent<IDungeonPropTarget>() != null || hit.GetComponentInParent<DungeonDoor>() != null
                || hit.GetComponentInParent<IMineRailStop>() != null || hit.GetComponentInParent<MineCart>() != null) continue;
            solid = true;
        }
        return solid;
    }
}
