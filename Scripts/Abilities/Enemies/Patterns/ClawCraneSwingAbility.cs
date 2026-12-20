using System.Collections.Generic;
using UnityEngine;

// 집게 크레인 진자 휘두르기(2026-12-19 광산 새 적, 3차 검수 '줄 길이 2배·집게 끝이 맞게·본체가 다이나믹하게·피격은 집게 크기만·느린 속도에 맞는 궤적',
// 4차 검수 '진자운동 직전에 멈춰 있는 게 어색 — 더 높은 각도로 치켜들었다가 내려가며 자연스럽게 공격').
// - 준비: 대상 앞쪽(지금 있는 쪽) 위로 날아가며 케이블을 swingCable까지 푼다. 날아가는 동안 닫은 집게는 진자 그대로 매달려 흔들린다(뒤로 젖혀 붙잡아 두지 않는다).
//   떠 있는 높이는 계산한다: 집게가 바로 아래를 지날 때 집게 끝이 바닥 위 tipClearance(공중 대상이면 대상 가운데 아래 tipBelowCenter)를 지나도록
//   케이블 + 집게 깊이 + 휘두르는 동안 몸이 출렁여 내려가는 만큼. 천장이 낮으면 케이블을 swingCableMin까지 줄이고, 그래도 안 되면 고르지 않는다.
//   자리에 닿고 케이블을 다 풀면 마지막(windupPullTime)에 몸을 실행 시작 자리로 뒤로 당기며 집게를 뒤로 높이(backAngle, 기본 −105도 —
//   흔들림 축보다 높이, 천장이 가까우면 집게 끝이 닿지 않는 각까지) 치켜든다. 치켜드는 각은 그때의 흔들림 각·각속도에서 이어 꼭대기에서 속도 0으로 닿는
//   곡선(Hermite)이고, 꼭대기에 닿는 순간 실행이 시작되어 멈춰 기다리는 순간이 없다.
// - 실행: 몸이 앞으로 돌진했다가(lungeSpeed) 급제동하며(lungeRecoil) 아래로 출렁이고(bodyDip), 집게는 치켜든 꼭대기에서 떨어지듯
//   뒤 → 바로 아래(가장 빠름) → 앞으로 휩쓴다. 집게가 바로 아래를 지나는 순간 대상 위에 오도록 돌진 거리를 실제 자리에 맞춘다(0.6~1.6배).
//   판정은 집게 그림 상자(ClawCraneRig.ClawBoxAt — 케이블·몸에는 판정이 없다)를 프레임 사이 휩쓴 각으로 나눠 모터 공격 질의로 덮는다(대상마다 한 번).
//   궤적은 집게 끝이 실제로 지난 길(FencerSlashRibbon — 몸이 움직여도 맞고 띠 길이가 속도에 비례)이고, 집게 끝이 ribbonMinSpeed보다 빠를 때만 그린다.
// - 회수: 내던진 각에서 진자로 놓아 스스로 흔들리며 돌아오고, 잠깐 뒤(reelDelay) 케이블을 감는다.
// 이동은 속도만 넘긴다(Velocity → 모터). 집게 각은 판정이 정해지도록 실행 동안 Rig에 강제로 둔다.
public sealed class ClawCraneSwingAbility : FlyingAbility
{
    const float BodyTop = .6f;          // 몸 원점 → 몸 위 끝(칸)
    const float CeilingMargin = .4f;    // 천장과 몸 위 사이 여유(칸)
    const float CableRate = 12f;        // 실행 중 케이블을 맞추는 속도(칸/초)
    const float RaiseCeilingGap = .3f;  // 치켜든 집게 끝과 천장 사이 여유(칸)
    const float MaxRaiseRate = 360f;    // 치켜들기를 이어 받는 흔들림 각속도 한도(도/초)
    const int ProfileSteps = 64;

    [SerializeField] private ClawCraneRig rig;
    [SerializeField] private FencerSlashRibbon ribbon;
    [SerializeField] private AiAbility nextAbility;

    private ClawCraneSwingDataSO settings;
    private Vector2 stand, start, previousTip;
    private readonly ClawCraneApproach approach = new();
    private float cable, cableGoal, swing, swingFrom, aimTipY, lungeScale = 1f, pullAt = -1f, recoverCable, facing = 1f;
    // 치켜들기: 시작 각·각속도(바라보는 쪽 기준), 꼭대기 각
    private float raiseFrom, raiseRate, raiseTo;
    private bool ribbonOn, ribbonDone;
    private readonly Collider2D[] hitBuffer = new Collider2D[8];
    private readonly HashSet<HealthBase> struck = new();

    public int HitCount { get; private set; }
    public float Swing => swing;
    /// <summary>준비 때 떠 있을 자리(당기기 전).</summary>
    public Vector2 StandPoint => stand;
    /// <summary>준비 마지막에 뒤로 당겨 실행을 시작할 자리.</summary>
    public Vector2 StartPoint => start;
    public float CableLength => cable;
    /// <summary>집게가 바로 아래를 지날 때 집게 끝이 지날 높이(월드).</summary>
    public float AimTipY => aimTipY;
    public float LungeScale => lungeScale;
    public bool RibbonOn => ribbonOn;
    /// <summary>준비 마지막에 치켜들기 시작했는지·치켜드는 꼭대기 각(바라보는 쪽 기준, 음수 = 뒤)·실행 시작 각.</summary>
    public bool Raising => pullAt >= 0f;
    public float RaiseApexAngle => raiseTo;
    public float SwingFrom => swingFrom;
    public override bool IsBodyAttackActive => false;

    protected override void Awake()
    {
        base.Awake();
        settings = (ClawCraneSwingDataSO)data;
        if (rig == null) rig = GetComponent<ClawCraneRig>();
    }

    public override bool CanBegin()
    {
        AcquireTarget();
        if (!HasTarget || rig == null || controller.Motor == null) return false;
        Vector2 to = target.position - transform.position;
        if (Mathf.Abs(to.x) > settings.maxStartDistance || to.y > 1f || to.y < -9f) return false;
        return TryStand(target.position, out _, out _, out _, out _);
    }

    // 떠 있을 자리(stand)·당긴 뒤 실행을 시작할 자리(start)·케이블·조준 끝 높이.
    // 대상 아래 바닥이 없거나, 천장이 낮아 가장 짧은 케이블로도 못 휘두르거나, 돌진 길이 막히면 false.
    private bool TryStand(Vector2 targetCenter, out Vector2 standPoint, out Vector2 startPoint, out float cableLength, out float tipY)
    {
        standPoint = startPoint = transform.position; cableLength = settings.swingCable; tipY = targetCenter.y;
        var floor = controller.Motor.RaycastFloorBelow(targetCenter, .3f, 12f);
        if (floor.collider == null) return false;
        float side = transform.position.x <= targetCenter.x ? 1f : -1f;   // 지금 있는 쪽에서 대상 쪽으로 휘두른다
        tipY = Mathf.Max(floor.point.y + settings.tipClearance, targetCenter.y - settings.tipBelowCenter);
        float u0 = BottomPass(settings.backAngle);
        float dip = Dip(u0);
        // 실행 시작 자리: 집게가 바로 아래를 지날 때(돌진 거리 lead 뒤) 대상 위에 온다. 떠 있을 자리는 그보다 당기기 거리만큼 앞이다.
        float lead = Mathf.Max(.3f, LungeDistance(u0) - settings.standLead);
        float startX = targetCenter.x - side * lead;
        // 천장: 실행 시작 자리와 대상 위(돌진하며 지나감)에 몸 위 + 여유가 들어가야 한다.
        float pivotTop = BodyTop + CeilingMargin - ClawCraneRig.SwingPivot.y;      // 흔들림 축 → 몸 위 끝 + 여유
        float want = tipY + settings.swingCable + ClawCraneRig.JawDepth - dip;      // 바라는 흔들림 축 높이
        float ceilingY = Mathf.Min(CeilingAt(startX, tipY, want + pivotTop), CeilingAt(targetCenter.x, tipY, want + pivotTop));
        float pivotY = Mathf.Min(want, ceilingY - pivotTop);
        cableLength = pivotY - tipY - ClawCraneRig.JawDepth + dip;
        if (cableLength < settings.swingCableMin - .001f) return false;
        startPoint = new Vector2(startX, pivotY - ClawCraneRig.SwingPivot.y);
        // 돌진 길: 실행 시작 자리에서 대상 너머까지 몸이 지나갈 길이 열려 있어야 한다.
        if (controller.Motor.CastBody(startPoint, new Vector2(side, 0f), lead + 1f).collider != null) return false;
        standPoint = startPoint + new Vector2(side * Mathf.Min(settings.windupPullBack, lead * .5f), 0f);
        return true;
    }

    // x에서 fromY 위로 toY + 0.5까지 가장 낮은 천장 높이(없으면 무한대).
    private float CeilingAt(float x, float fromY, float toY)
    {
        var up = controller.Motor.RaycastEnvironment(new Vector2(x, fromY + .1f), Vector2.up, toY - fromY + .5f);
        return up.collider != null ? up.point.y : float.PositiveInfinity;
    }

    protected override void OnWindupStart()
    {
        AcquireTarget();
        BeginFlight();
        FaceTarget();
        HitCount = 0;
        struck.Clear();
        // 흔들림은 순찰 진자에서 그대로 이어 받는다(각을 강제로 두지 않아 시작 순간 끊기지 않는다).
        cable = rig.Cable; swing = rig.SwingAngle;
        cableGoal = settings.swingCable;
        pullAt = -1f; lungeScale = 1f;
        raiseFrom = raiseRate = 0f; raiseTo = settings.backAngle;
        ribbonOn = ribbonDone = false;
        stand = start = transform.position;
        if (HasTarget && TryStand(target.position, out var p, out var s, out var c, out var y)) { stand = p; start = s; cableGoal = c; aimTipY = y; }
        approach.Begin();
    }

    protected override void OnWindup(float t)
    {
        float dt = Time.deltaTime;
        if (pullAt < 0f && HasTarget && TryStand(target.position, out var p, out var s, out var c, out var y)) { stand = p; start = s; cableGoal = c; aimTipY = y; }
        if (pullAt < 0f) FaceTarget();
        // 마지막에는 몸을 실행 시작 자리로 뒤로 당긴다(예비 동작) — 돌진 거리는 실행 때 실제 자리에 맞춘다.
        Vector2 goal = pullAt >= 0f ? start : stand;
        SteerTowards(goal, MaxSpeed * 1.4f);
        float unreel = Mathf.Max(1f, (settings.swingCable - rig.RestCable) / Mathf.Max(.1f, data.windupTime) * 1.2f);
        cable = Mathf.MoveTowards(cable, cableGoal, unreel * dt);
        if (pullAt < 0f)
        {
            // 날아가는 동안: 집게는 진자 그대로 매달린다(붙잡아 두지 않음).
            rig.PoseFree(cable, settings.fistJaw);
            approach.Update(transform.position, stand, settings.arriveDistance, dt);
            if (approach.Arrived && t >= data.windupTime - settings.windupPullTime && Mathf.Abs(cable - cableGoal) < .05f) BeginRaise(t);
            else if (t >= data.windupTime + settings.maxApproachTime) StopAbility();
        }
        if (pullAt >= 0f)
        {
            // 치켜들기: 그때의 각·각속도에서 이어 꼭대기에서 속도 0으로 닿는다(Hermite) — 닿는 순간 실행이 시작된다.
            float span = Mathf.Max(.01f, settings.windupPullTime);
            float k = Mathf.Clamp01((t - pullAt) / span);
            float k2 = k * k, k3 = k2 * k;
            float angle = (2f * k3 - 3f * k2 + 1f) * raiseFrom + (k3 - 2f * k2 + k) * span * raiseRate + (3f * k2 - 2f * k3) * raiseTo;
            rig.Pose(cable, angle, settings.fistJaw);
        }
        swing = rig.SwingAngle;
    }

    // 치켜들기 시작: 지금 흔들림 각·각속도(바라보는 쪽 기준)와 꼭대기 각(천장이 가까우면 집게 끝이 닿지 않는 각까지).
    private void BeginRaise(float t)
    {
        pullAt = t;
        float side = controller.Facing < 0f ? -1f : 1f;
        raiseFrom = rig.SwingAngle;
        raiseRate = Mathf.Clamp(side * rig.SwingRate, -MaxRaiseRate, MaxRaiseRate);
        raiseTo = settings.backAngle;
        float reach = cable + ClawCraneRig.JawDepth;
        if (raiseTo < -90f)
        {
            var up = controller.Motor.RaycastEnvironment(rig.PivotPosition, Vector2.up, reach + 1f);
            if (up.collider != null)
            {
                // 치켜든 집게 끝 높이(흔들림 축 위) = −reach·cos(각) ≤ 천장 거리 − 여유
                float limit = Mathf.Acos(Mathf.Clamp(-(up.distance - RaiseCeilingGap) / reach, -1f, 1f)) * Mathf.Rad2Deg;
                raiseTo = Mathf.Max(raiseTo, -limit);
            }
        }
    }

    // 준비는 떠 있을 자리에 닿고(ClawCraneApproach) 케이블을 다 푼 뒤 뒤로 당기며 치켜들기를 마쳐야 끝난다. 너무 오래 못 닿으면 OnWindup에서 그만둔다.
    protected override bool CanFinishWindup(float elapsed)
        => pullAt >= 0f && elapsed - pullAt >= settings.windupPullTime;

    protected override void OnExecuteStart()
    {
        BeginFlight();
        facing = controller.Facing < 0f ? -1f : 1f;
        swingFrom = swing = rig.SwingAngle;
        float u0 = BottomPass(swingFrom);
        float dip = Dip(u0);
        // 가로: 집게가 바로 아래를 지나는 순간 대상 위(standLead 앞)에 오게 돌진 거리를 맞춘다.
        float baseDistance = LungeDistance(u0);
        float want = HasTarget ? (target.position.x + facing * settings.standLead - transform.position.x) * facing : baseDistance;
        lungeScale = baseDistance > .05f ? Mathf.Clamp(want / baseDistance, .6f, 1.6f) : 1f;
        // 세로: 실제 흔들림 축 높이에서 집게 끝이 조준 높이를 지나게 케이블을 다시 정한다(자리에 세로로 덜 닿았어도).
        if (HasTarget) TryStand(target.position, out _, out _, out _, out aimTipY);
        cableGoal = Mathf.Clamp(rig.PivotPosition.y + dip - ClawCraneRig.JawDepth - aimTipY, settings.swingCableMin, settings.swingCable + 1.5f);
        previousTip = rig.TipAt(cable, swing);
    }

    protected override void OnExecute(float t)
    {
        float dt = Time.deltaTime;
        float u = Mathf.Clamp01(t / Mathf.Max(.01f, data.executeTime));
        // 진자: 가운데(바로 아래)에서 가장 빠르다.
        float e = .5f - .5f * Mathf.Cos(u * Mathf.PI);
        float previous = swing;
        swing = Mathf.Lerp(swingFrom, settings.forwardAngle, e);
        cable = Mathf.MoveTowards(cable, cableGoal, CableRate * dt);
        rig.Pose(cable, swing, settings.fistJaw);
        // 몸: 돌진 → 급제동(살짝 뒤로) → 멈춤, 아래로 한 번 출렁인다. EnemyFlightTilt가 속도에 따라 몸을 기울인다.
        float vx = facing * settings.lungeSpeed * lungeScale * LungeProfile(u);
        float vy = -settings.bodyDip * Mathf.Sin(2f * Mathf.PI * u);
        controller.Velocity = new Vector2(vx, vy);
        UpdateRibbon(dt);
        Strike(previous, swing);
    }

    // 집게 끝 속도(해석 값)가 문턱을 넘으면 궤적을 켜고, 떨어지면 끈다(한 번만 — 되흔들림에는 다시 켜지 않는다).
    private void UpdateRibbon(float dt)
    {
        Vector2 tip = rig.TipAt(cable, swing);
        float speed = dt > 0f ? (tip - previousTip).magnitude / dt : 0f;
        previousTip = tip;
        if (ribbon == null || ribbonDone) return;
        if (!ribbonOn && speed >= settings.ribbonMinSpeed) { ribbon.Begin(); ribbonOn = true; }
        else if (ribbonOn && speed < settings.ribbonMinSpeed * .8f) EndRibbon(settings.ribbonAfterglow);
    }

    private void EndRibbon(float afterglow)
    {
        if (!ribbonOn) return;
        ribbonOn = false;
        ribbonDone = true;
        if (ribbon != null) ribbon.End(afterglow);
    }

    // 집게 상자 안의 적 공격 대상(Player·서버)을 한 번씩 맞힌다. 빠르게 지날 때 빠뜨리지 않게 프레임 사이 각을 집게 가운데 0.5칸 간격으로 나눈다.
    private void Strike(float from, float to)
    {
        float radius = cable + ClawCraneRig.ClawCenterDepth;
        int steps = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(to - from) * Mathf.Deg2Rad * radius / .5f), 1, 12);
        Vector2 size = ClawCraneRig.ClawSize + Vector2.one * (settings.hitPadding * 2f);
        int mask = 1 << LayerMask.NameToLayer("Player");
        RaycastMotor2D.InvalidateAttackQuerySync();
        for (int i = 1; i <= steps; i++)
        {
            rig.ClawBoxAt(cable, Mathf.Lerp(from, to, i / (float)steps), out Vector2 center, out float angle);
            int count = controller.Motor.OverlapAttackBox(center, size, angle, hitBuffer, mask);
            for (int j = 0; j < count; j++)
            {
                var hit = hitBuffer[j];
                var health = EnemyAttackTargets.Of(hit);
                if (health == null || health.IsInvincible || !struck.Add(health)) continue;
                Vector2 point = hit.ClosestPoint(center);
                var damage = EnemyEliteAffix.Scaled(controller, settings.damage);
                if (health is PlayerHealth p) p.TakeDamage(damage, point);
                else if (health is ServerHealth server) server.TakeDamage(damage, point);
                HitCount++;
                if (settings.hitFeedback != null) feedbackPlayer.Play(settings.hitFeedback, point);
            }
        }
    }

    protected override void OnRecoverStart()
    {
        // 직접 넘긴 돌진 속도에서 조향을 이어 받는다(옛 조향 속도에서 한 프레임에 튀지 않게).
        BeginFlight();
        Hover();
        EndRibbon(settings.ribbonAfterglow);
        recoverCable = cable;
    }

    protected override void OnRecover(float t)
    {
        Hover();
        // 내던진 각에서 진자로 놓는다(스스로 되돌아 흔들리며 감쇠). 케이블은 잠깐 뒤에 감는다.
        float span = Mathf.Max(.01f, data.recoverTime - settings.reelDelay);
        float k = Smooth((t - settings.reelDelay) / span);
        rig.PoseFree(Mathf.Lerp(recoverCable, rig.RestCable, k), Mathf.Lerp(settings.fistJaw, rig.RestJaw, Mathf.Clamp01(t / Mathf.Max(.01f, data.recoverTime))));
    }

    protected override void OnStop()
    {
        EndRibbon(.02f);
        ReserveNext(nextAbility);
    }

    private void OnDisable() => EndRibbon(.02f);

    // 돌진 속도 곡선(최고 속도 대비): 0 → 1(u .35) → −lungeRecoil(u .7, 급제동) → 0(끝).
    private float LungeProfile(float u)
    {
        float r = settings.lungeRecoil;
        if (u < .35f) return Smooth(u / .35f);
        if (u < .7f) return Mathf.Lerp(1f, -r, Smooth((u - .35f) / .35f));
        return Mathf.Lerp(-r, 0f, Smooth((u - .7f) / .3f));
    }

    // 실행 시작부터 u까지 몸이 앞으로 가는 거리(배율 1, 칸).
    private float LungeDistance(float u)
    {
        if (u <= 0f) return 0f;
        float sum = 0f, h = u / ProfileSteps;
        for (int i = 0; i < ProfileSteps; i++) sum += LungeProfile((i + .5f) * h);
        return sum * h * data.executeTime * settings.lungeSpeed;
    }

    // 집게가 바로 아래(각 0)를 지나는 u(뒤에서 시작할 때). cos 일정: e = −θ0/(앞 − θ0), u = acos(1 − 2e)/π.
    private float BottomPass(float startAngle)
    {
        if (startAngle >= 0f || settings.forwardAngle <= startAngle) return 0f;
        float e = -startAngle / (settings.forwardAngle - startAngle);
        return Mathf.Acos(Mathf.Clamp(1f - 2f * e, -1f, 1f)) / Mathf.PI;
    }

    // 실행 시작부터 u까지 몸의 세로 출렁임(음수 = 아래, 칸).
    private float Dip(float u) => -settings.bodyDip * data.executeTime / (2f * Mathf.PI) * (1f - Mathf.Cos(2f * Mathf.PI * u));

    private static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
}
