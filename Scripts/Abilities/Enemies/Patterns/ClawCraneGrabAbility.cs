using System.Collections.Generic;
using UnityEngine;

// 집게 크레인 잡아 돌려 패대기치기(2026-12-19 광산 새 적 — 1차 검수 '집게 낙하로 Player를 집어 한 바퀴 돌려 땅에 내려찍기',
// 3차 검수 '회전 반경을 크게, 점점 빨라지다가 던지듯, 화살표 없이, 본체가 지면 가까이 내려오며 옆면으로 내려찍기',
// 4차 검수 '늘어난 케이블을 줄이지 말고 그대로 2바퀴, Ease 그래프로 점점 빨라지게, 너무 가까이에서 잡으면 적정 길이까지 늘려 공중에서 돌리기,
// 내려찍는 순간 진동, 이펙트는 폭발').
// - 준비: Player 머리 위(hoverHeight)로 날아가 집게를 활짝 벌리고 바닥에 조준 표시를 띄운다. 잡은 케이블 그대로 돌리므로, 천장이 가까우면
//   돌리는 원(반지름 = 흔들림 축 − Player 가운데)이 줄이지 않고 바닥·천장 사이에 들어가는 높이로 낮춘다(minHoverHeight 아래로는 낮추지 않음).
//   매달린 집게는 순찰에서 이어진 진자로 흔들리다가, 마지막(settleTime)과 자리에 닿은 뒤에는 바로 아래로 가라앉는다(가라앉아야 떨어뜨린다).
// - 실행: 케이블을 풀어 집게를 쏜 순간의 Player 자리까지 떨어뜨린다. 집게 안(catchRadius)에 Player가 들면 공용 잡기
//   (PlayerGrabController — 소유자·세션 검증, 잡힌 동안 다른 피해 막음·반격 창이면 실패)로 잡는다.
//   잡으면: 잡힌 Player를 그 자리에 두고 집게를 닫으며 Player 가운데까지 내려가 감싼다(clampTime) →
//   들어 올림(liftTime): 케이블은 감지 않고 잡은 길이 그대로, 너무 가까이에서 잡아 적정 길이(spinCable)보다 짧으면 그 길이까지 늘린다(아주 길면 maxSpinCable까지만).
//   돌리는 원(반지름 = 케이블 + 1.40) 아래 끝에서 Player 발이 바닥 위 liftClearance에 뜨도록 몸을 올리고(천장 아래로), 돌릴 쪽으로 살짝 젖힌다.
//   바닥과 천장 사이가 원보다 좁을 때만 케이블을 줄인다(minSpinCable까지).
//   → 흔들림 축 둘레로 spinTurns 바퀴 휩쓴다(기본 2바퀴: 바로 아래 → 뒤 → 위 → 앞 → … 휩쓰는 각 = 360·바퀴 − slamAngle).
//   휩쓴 비율은 Ease 그래프(spinEase, 시간 0~1 → 0~1)를 따라 천천히 시작해 끝에서 몰아친다. 첫 바퀴는 들어 올린 높이를 지켜 원 아래 끝이 바닥에서 뜨고,
//   마지막 바닥 통과 뒤부터 몸이 충격 높이(끝 각에서 잡힌 Player 발이 바닥에 닿는 높이)까지 내려와 수직에서 slamAngle만큼 기운 옆면으로 패대기친다.
//   케이블이 길수록 충격 높이가 높아 몸이 덜 내려온다.
//   높은 곳(턱·기둥 위)에서 잡혔으면 몸이 턱 밖(충격 쪽)으로 비키며 아래 바닥까지 내려간다. 몸이 막혀 덜 내려오면 끝 각을 유지한 채 케이블을 풀어 메운다.
//   충격 쪽 앞이 벽이거나 바닥이 없으면 반대로 돌려 뒤쪽에 패대기친다. 못 잡으면 집게를 닫은 채 잠깐 멈췄다가 감아올린다.
// - 내려찍는 순간: 피해, 충격 Feedback(폭발 효과·짧은 화면 떨림·히트스톱), 그 위에 잦아드는 화면 떨림(EnemyHeldRumble, impactRumble → 0).
// - Player 이동은 잡기 컨트롤러에 속도를 넘기는 것뿐이고(Player 모터가 충돌 처리), 막혀 잡은 자리에서 오래 떨어지면 그 각에서 바로 내려찍는다.
//   돌리는 동안 옮기는 속도 한도는 Ease 그래프에서 가장 빠른 잡은 자리 속도의 1.2배까지 올려 늦지 않게 한다.
// - 돌리기·내려찍기 각은 판정·운반이 정해지도록 Rig에 강제로 두고, 끝나면 그 각속도에서 진자로 이어 무겁게 흔들리며 돌아온다.
// - 중단(브레이크·사망·풀 반환): 잡은 Player를 놓고 자세·표시·화면 떨림을 돌린다. 시작 조건·자리는 모터 질의(RaycastEnvironment·RaycastFloorBelow·CastBody)로만 잰다.
public sealed class ClawCraneGrabAbility : FlyingAbility
{
    public enum GrabPhase { None, Drop, Clamp, Lift, Spin, Slam, Impact, Miss, Finished }

    const float SettleFrequency = 8f;      // 준비 마지막·낙하 동안 집게를 바로 아래로 모으는 끄는 힘(라디안/초)
    const float SettleAngle = 4f;           // 떨어뜨려도 되는 흔들림(도)·각속도(도/초)
    const float SettleRate = 40f;
    const float LiftLeanFrequency = 7f;     // 들어 올리며 젖히는 끄는 힘(라디안/초)
    const float LiftMaxSpeed = 16f;         // 들어 올리며 몸을 옮기는 가장 빠른 세로 속도(칸/초)
    const float DescendStall = .15f;        // 내려가려는데 이 시간 동안 0.05칸도 못 내려가면 막힌 것(초)
    const float LandWindow = 40f;           // 끝 각 이 각도 안에서 잡힌 Player가 바닥에 닿으면 충격(도)
    const float DescendAfterBottom = 20f;   // 마지막 바닥 통과 뒤 이 각(도)부터 몸을 내린다
    const int EaseSamples = 64;

    [SerializeField] private ClawCraneRig rig;
    [SerializeField] private AiAbility nextAbility;

    private ClawCraneGrabDataSO settings;
    private PlayerController player;
    private PlayerGrabController grab;
    private Collider2D playerBody;
    private uint session;
    private Vector2 playerCenterOffset;
    private Vector2 hoverPoint, dropTarget;
    private readonly ClawCraneApproach approach = new();
    private float dropCable, cable, swing, jaw, phaseAt, lagTime, liftFrom, riseToY, clampCable, liftToY;
    // 돌리기: 방향(−1 = 바로 아래에서 뒤로 먼저 = 앞에 패대기), 시작 각·휩쓸 각·시간, 끝 각, 돌린 시간
    private float spinCable, spinDir = -1f, spinFrom, spinSweep, spinDuration, spinEnd, spinTime, endAt, slamFrom, carrySpeed;
    private bool endReached;
    // 몸 하강: 시작 시간(마지막 바닥 통과 뒤), 목표 몸 높이, 충격 쪽(월드 x 부호), 막힘
    private float descendStartTime, descendToY, impactSide, descendBestY, descendStallTime, slamCableLimit;
    private bool descending, descendBlocked;
    // 내려찍기 화면 떨림(잦아듦)
    private readonly EnemyHeldRumble rumble = new();
    private float impactClock = -1f;
    private readonly List<Collider2D> hits = new();
    private Transform halfOf;
    private float targetHalf = .55f;

    public GrabPhase Phase { get; private set; }
    public bool Captured { get; private set; }
    public int ImpactCount { get; private set; }
    public bool AppliedDamage { get; private set; }
    /// <summary>이번 돌리기에서 휩쓴 각(절댓값 누적, 도).</summary>
    public float SpinDegrees { get; private set; }
    /// <summary>이번 돌리기의 끝 각(바라보는 쪽 기준 화면 각)·반경(칸)·시간(초)·방향(−1 = 앞에 패대기).</summary>
    public float SpinEndAngle => spinEnd;
    public float SpinRadius => spinCable + ClawCraneRig.GripDepth;
    public float SpinCable => spinCable;
    public float SpinDuration => spinDuration;
    public float SpinDirection => spinDir;
    /// <summary>이번 돌리기에서 휩쓰는 각(시작 각 → 끝 각, 도).</summary>
    public float SpinSweep => spinSweep;
    /// <summary>지금 돌리기 각(바라보는 쪽 기준 화면 각).</summary>
    public float SpinAngle => swing;
    /// <summary>집게를 닫으며 잡힌 Player를 감싼 뒤의 케이블(돌리기는 이보다 줄이지 않는다).</summary>
    public float CatchCable { get; private set; }
    /// <summary>돌리는 동안 잡힌 Player를 옮기는 속도 한도(칸/초).</summary>
    public float CarrySpeed => carrySpeed;
    /// <summary>몸이 충격 높이로 내려가기 시작하는 돌리기 시간(초).</summary>
    public float DescendStartTime => descendStartTime;
    public Vector2 HoverPoint => hoverPoint;
    public Vector2 ImpactPoint { get; private set; }
    /// <summary>충격 순간 흔들림 축 높이(월드).</summary>
    public float ImpactPivotY { get; private set; }
    /// <summary>지금 걸린 내려찍기 화면 떨림 세기·이번 잡기에서 가장 컸던 값.</summary>
    public float RumbleLevel => rumble.Level;
    public float PeakImpactRumble { get; private set; }
    public override bool IsBodyAttackActive => false;

    protected override void Awake()
    {
        base.Awake();
        settings = (ClawCraneGrabDataSO)data;
        if (rig == null) rig = GetComponent<ClawCraneRig>();
    }

    public override bool CanBegin()
    {
        AcquireTarget();
        if (!HasTarget || rig == null || controller.Motor == null || settings.playerGrab == null) return false;
        // 잡기는 Player만 — 폐광 광차·서버 조준점을 노릴 때(EnemyController.TargetOverride)는 고르지 않는다(휘두르기·스크랩 투하로 친다).
        if (EnemyTargeting.HasOverride(controller)) return false;
        if (Mathf.Abs(target.position.x - transform.position.x) > settings.maxStartDistance) return false;
        // 패대기칠 바닥이 아래에 있어야 한다(낭떠러지 위에서 잡아 던지면 길게 떨어진다).
        if (controller.Motor.RaycastFloorBelow(target.position, .3f, settings.slamFloorSearch).collider == null) return false;
        return TryHoverPoint(target.position, out _);
    }

    // Player 위 떠 있을 자리: 바라는 높이에서, 천장이 가까우면 잡은 케이블 그대로 돌릴 원이 들어가는 높이로 낮춘다.
    // 잡으면 잡은 자리(Player 가운데) = 흔들림 축 − 반지름이므로 반지름 = 떠 있는 높이 + 축(−0.96). 들어 올리면 원 아래 끝에서 Player 발이
    // 바닥 위 liftClearance, 위 끝에서 머리가 천장 아래 ceilingMargin이어야 한다(서 있는 Player 기준: 2·반지름 + 반 키 + 두 여유 ≤ 천장 거리).
    // 그래도 minHoverHeight보다 낮아지면 그 높이를 쓰고(돌릴 때 케이블을 줄인다), 가장 짧은 돌리기 케이블도 못 들어가면 고르지 않는다.
    private bool TryHoverPoint(Vector2 targetCenter, out Vector2 point)
    {
        float height = settings.hoverHeight;
        var ceiling = controller.Motor.RaycastEnvironment(targetCenter, Vector2.up, height + 8f);
        if (ceiling.collider != null)
        {
            float fitRadius = (ceiling.distance - TargetHalfHeight() - settings.ceilingMargin - settings.liftClearance) * .5f;
            height = Mathf.Min(height, Mathf.Max(fitRadius - ClawCraneRig.SwingPivot.y, settings.minHoverHeight));
            float room = ClawCraneRig.SwingPivot.y + settings.minSpinCable + ClawCraneRig.GripDepth + .9f + settings.ceilingMargin;
            height = Mathf.Min(height, ceiling.distance - room);
        }
        point = targetCenter + Vector2.up * height;
        return height >= settings.minHoverHeight;
    }

    // 대상 반 키(대상 콜라이더, 없으면 Player 기본 0.55). 대상이 바뀔 때만 다시 찾는다.
    private float TargetHalfHeight()
    {
        if (target != halfOf)
        {
            halfOf = target;
            var body = target != null ? target.GetComponent<Collider2D>() : null;
            targetHalf = body != null ? body.bounds.extents.y : .55f;
        }
        return targetHalf;
    }

    protected override void OnWindupStart()
    {
        AcquireTarget();
        BeginFlight();
        FaceTarget();
        player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        grab = null; session = 0; Captured = false; AppliedDamage = false; ImpactCount = 0; SpinDegrees = 0f;
        CatchCable = 0f; PeakImpactRumble = 0f; impactClock = -1f;
        rumble.Stop();
        Phase = GrabPhase.None;
        // 흔들림은 순찰 진자에서 그대로 이어 받는다(각을 강제로 두지 않아 시작·방향 전환 순간에도 끊기지 않는다).
        cable = rig.Cable; swing = rig.SwingAngle; jaw = rig.JawAngle;
        if (HasTarget) TryHoverPoint(target.position, out hoverPoint);
        else hoverPoint = transform.position;
        approach.Begin();
    }

    protected override void OnWindup(float t)
    {
        if (HasTarget && TryHoverPoint(target.position, out var p)) hoverPoint = p;
        SteerTowards(hoverPoint, MaxSpeed * 1.35f);
        FaceTarget();
        float k = Mathf.Clamp01(t / Mathf.Max(.01f, data.windupTime));
        cable = Mathf.MoveTowards(cable, settings.windupCable, 4f * Time.deltaTime);
        jaw = Mathf.Lerp(jaw, settings.jawOpen, 1f - Mathf.Exp(-8f * Time.deltaTime));
        approach.Update(transform.position, hoverPoint, settings.arriveDistance, Time.deltaTime);
        // 날아가는 동안은 진자 그대로, 마지막(settleTime)이나 자리에 닿은 뒤에는 바로 아래로 가라앉힌다.
        if (t >= data.windupTime - settings.settleTime || approach.Arrived) rig.PoseServo(cable, 0f, jaw, SettleFrequency);
        else rig.PoseFree(cable, jaw);
        swing = rig.SwingAngle;
        if (HasTarget) rig.ShowAim(FloorBelow(target.position), Mathf.Lerp(.5f, 1f, k));
        if (t >= data.windupTime + settings.maxApproachTime && !ReadyToDrop()) StopAbility();
    }

    private bool ReadyToDrop() => approach.Arrived && rig.Settled(SettleAngle, SettleRate);

    // 준비는 떠 있을 자리에 닿고(Aegis 내려찍기와 같은 방식, 판정은 ClawCraneApproach) 흔들림이 가라앉아야 끝난다. 너무 오래 못 닿으면 OnWindup에서 그만둔다.
    protected override bool CanFinishWindup(float elapsed) => elapsed >= data.windupTime && ReadyToDrop();

    protected override void OnExecuteStart()
    {
        Hover();
        riseToY = transform.position.y;
        dropTarget = HasTarget ? (Vector2)target.position : rig.GripPosition + Vector2.down * 3f;
        // 집게 안 잡은 자리가 Player 가운데(+여유)에 닿는 케이블 길이, 아래 지형보다 깊지는 않게.
        float wanted = rig.PivotPosition.y - dropTarget.y - ClawCraneRig.GripDepth + settings.dropOvershoot;
        float floorLimit = FloorDistance(rig.PivotPosition) - ClawCraneRig.JawDepth - .05f;
        dropCable = Mathf.Max(cable, Mathf.Min(wanted, floorLimit));
        if (settings.dropFeedback != null) feedbackPlayer.Play(settings.dropFeedback, transform);
        Enter(GrabPhase.Drop);
    }

    protected override void OnExecute(float elapsed)
    {
        if (Captured && (grab == null || !grab.IsOwnedBy(this, session))) { Release(); Enter(GrabPhase.Finished); }
        float t = Time.time - phaseAt;
        float dt = Time.deltaTime;
        if (Phase != GrabPhase.Spin && Phase != GrabPhase.Slam && Phase != GrabPhase.Lift) Hover();
        switch (Phase)
        {
            case GrabPhase.Drop:
                cable = Mathf.MoveTowards(cable, dropCable, settings.dropSpeed * dt);
                rig.ShowDropLines(1f);
                rig.PoseServo(cable, 0f, settings.jawOpen, SettleFrequency);
                if (TryCatch()) { rig.ShowDropLines(0f); rig.HideAim(); Enter(GrabPhase.Clamp); break; }
                if (Phase == GrabPhase.Miss) { rig.ShowDropLines(0f); rig.HideAim(); break; }
                if (cable >= dropCable - .001f)
                {
                    rig.ShowDropLines(0f); rig.HideAim();
                    if (settings.missFeedback != null) feedbackPlayer.Play(settings.missFeedback, rig.JawTipPosition);
                    Enter(GrabPhase.Miss);
                }
                break;
            case GrabPhase.Miss:
                jaw = Mathf.MoveTowards(jaw, settings.jawClosed, 400f * dt);
                rig.PoseServo(cable, 0f, jaw, SettleFrequency);
                if (t >= settings.missHold) Enter(GrabPhase.Finished);
                break;
            case GrabPhase.Clamp:
                // 잡힌 Player는 그 자리에 두고(FixedUpdate), 집게를 닫으며 Player 가운데까지 내려가 감싼다(케이블은 늘기만 한다).
                jaw = Mathf.Lerp(settings.jawOpen, settings.jawClosed, Mathf.Clamp01(t / settings.clampTime));
                cable = Mathf.MoveTowards(cable, clampCable, settings.dropSpeed * dt);
                rig.PoseServo(cable, 0f, jaw, SettleFrequency);
                if (t >= settings.clampTime) BeginLift();
                break;
            case GrabPhase.Lift:
                // 들어 올림: 케이블을 돌릴 길이로(늘리기만), 몸을 원 아래 끝이 바닥에서 뜨는 높이로 옮기며 돌릴 쪽으로 살짝 젖힌다(예비 동작).
                // 돌리기는 그때의 실제 각에서 이어 시작한다.
                cable = Mathf.Lerp(liftFrom, spinCable, Smooth(t / settings.liftTime));
                rig.PoseServo(cable, spinDir * settings.liftBackAngle, settings.jawClosed, LiftLeanFrequency);
                float left = Mathf.Max(settings.liftTime - t, .05f);
                controller.Velocity = new Vector2(0f, Mathf.Clamp((liftToY - transform.position.y) / left, -LiftMaxSpeed, LiftMaxSpeed));
                if (t >= settings.liftTime) BeginSpin();
                break;
            case GrabPhase.Spin:
            case GrabPhase.Slam:
                UpdateSpin(dt);
                break;
            case GrabPhase.Impact:
                rig.Pose(cable, swing, settings.jawClosed);
                if (t >= settings.impactHold) { Release(); Enter(GrabPhase.Finished); }
                break;
            case GrabPhase.Finished:
                // 내려찍은 각에서 놓아 진자가 무겁게 흔들리며 돌아온다.
                rig.PoseFree(cable, jaw);
                break;
        }
        UpdateImpactRumble();
    }

    private void BeginLift()
    {
        liftFrom = CatchCable = cable;
        Vector2 pivot = rig.PivotPosition;
        float half = PlayerHalfHeight();
        // 돌릴 케이블: 잡은 길이 그대로(감지 않는다). 너무 가까이에서 잡아 짧으면 적정 길이까지 늘린다(아주 길면 maxSpinCable까지만).
        float wanted = Mathf.Clamp(Mathf.Max(cable, settings.spinCable), settings.minSpinCable, Mathf.Max(settings.minSpinCable, settings.maxSpinCable));
        // 위·아래 공간: 원 아래 끝에서 잡힌 Player 발이 바닥 위 liftClearance, 위 끝에서 머리가 천장 아래 ceilingMargin에 들어가야 한다.
        var floor = controller.Motor.RaycastFloorBelow(pivot, .3f, settings.slamFloorSearch);
        float lowest = floor.collider != null ? floor.point.y + half + settings.liftClearance : float.NegativeInfinity;   // 잡은 자리가 내려갈 수 있는 가장 낮은 높이
        var up = controller.Motor.RaycastEnvironment(pivot, Vector2.up, wanted + ClawCraneRig.GripDepth + half + settings.ceilingMargin + 8f);
        float highest = up.collider != null ? up.point.y - half - settings.ceilingMargin : float.PositiveInfinity;          // 가장 높은 높이
        // 바닥과 천장 사이가 원보다 좁을 때만 줄인다.
        if (!float.IsInfinity(lowest) && !float.IsInfinity(highest))
            wanted = Mathf.Min(wanted, Mathf.Max(settings.minSpinCable, (highest - lowest) * .5f - ClawCraneRig.GripDepth));
        spinCable = wanted;
        float radius = spinCable + ClawCraneRig.GripDepth;
        // 몸 높이: 원 아래 끝이 바닥에서 뜨는 높이까지 올라가고, 위 끝이 천장에 닿으면 그만큼 내려간다.
        float pivotGoal = Mathf.Max(pivot.y, lowest + radius);
        if (pivotGoal + radius > highest) pivotGoal = Mathf.Max(highest - radius, lowest + radius);
        liftToY = transform.position.y + (pivotGoal - pivot.y);
        // 패대기칠 쪽: 앞(바라보는 쪽)이 열려 있고 그 아래 바닥이 있으면 앞(뒤 → 위 → 앞으로 돌림), 아니면 뒤, 둘 다 막히면 앞.
        spinDir = SideOpen(pivot, 1f) ? -1f : SideOpen(pivot, -1f) ? 1f : -1f;
        Enter(GrabPhase.Lift);
    }

    // side +1 = 앞, −1 = 뒤. 그쪽 옆(반경 + 여유)에 벽이 없고 충격 자리 아래 바닥이 있는지.
    private bool SideOpen(Vector2 pivot, float side)
    {
        float radius = spinCable + ClawCraneRig.GripDepth;
        float world = (controller.Facing < 0f ? -1f : 1f) * side;
        if (controller.Motor.RaycastEnvironment(pivot, new Vector2(world, 0f), radius + .6f).collider != null) return false;
        float reach = radius * Mathf.Sin(settings.slamAngle * Mathf.Deg2Rad);
        return controller.Motor.RaycastFloorBelow(new Vector2(pivot.x + world * reach, pivot.y), .3f, settings.slamFloorSearch).collider != null;
    }

    private void BeginSpin()
    {
        lagTime = 0f;
        spinTime = 0f;
        endReached = false;
        swing = rig.SwingAngle;
        spinFrom = swing;
        int turns = Mathf.Max(1, settings.spinTurns);
        float total = 360f * turns - settings.slamAngle;
        spinEnd = spinDir * total;
        spinSweep = Mathf.Max(30f, spinDir * (spinEnd - spinFrom));
        spinDuration = Mathf.Max(.1f, settings.spinDuration * spinSweep / Mathf.Max(30f, total));
        float radius = spinCable + ClawCraneRig.GripDepth;
        // 옮기는 속도 한도: Ease 그래프에서 가장 가파른 곳의 잡은 자리 속도보다 크게(늦지 않게).
        float peakOmega = spinSweep * MaxEaseSlope() / spinDuration;
        carrySpeed = Mathf.Max(settings.maxCarrySpeed, peakOmega * Mathf.Deg2Rad * radius * 1.2f);
        // 내려찍기 단계: 마지막 바퀴 꼭대기(끝 각에서 180 − slamAngle 앞)부터.
        slamFrom = Mathf.Max(0f, spinSweep - (180f - settings.slamAngle));
        // 몸 하강 시작: 마지막 바닥 통과(±360·(바퀴 − 1)) 뒤 DescendAfterBottom도 — 그 전에는 들어 올린 높이를 지켜 원 아래 끝이 바닥에서 뜬다.
        float lastBottom = 360f * (turns - 1) - spinDir * spinFrom;
        descendStartTime = spinDuration * EaseTimeAt(Mathf.Clamp01((lastBottom + DescendAfterBottom) / spinSweep));

        // 몸 하강 목표: 끝 각에서 잡힌 Player 발이 충격 자리 바닥에 닿는 흔들림 축 높이.
        float facing = controller.Facing < 0f ? -1f : 1f;
        float endRad = facing * spinEnd * Mathf.Deg2Rad;   // 화면 각(라디안) — 월드 x = 축 + 반경·sin
        Vector2 pivot = rig.PivotPosition;
        impactSide = Mathf.Sign(Mathf.Sin(endRad));
        if (Mathf.Approximately(impactSide, 0f)) impactSide = facing;
        float impactX = pivot.x + radius * Mathf.Sin(endRad);
        var floor = controller.Motor.RaycastFloorBelow(new Vector2(impactX, pivot.y), .3f, settings.slamFloorSearch);
        if (floor.collider == null) floor = controller.Motor.RaycastFloorBelow(dropTarget, .3f, settings.slamFloorSearch);
        float floorY = floor.collider != null ? floor.point.y : pivot.y - radius - 3f;
        float pivotY = floorY + radius * Mathf.Cos(settings.slamAngle * Mathf.Deg2Rad) + PlayerHalfHeight() - settings.slamPress;
        float pivotOffset = pivot.y - transform.position.y;
        descendToY = Mathf.Min(Mathf.Max(transform.position.y, liftToY), pivotY - pivotOffset);   // 들어 올린 높이보다 위로 가지는 않는다
        descending = false; descendBlocked = false; descendStallTime = 0f;

        if (settings.spinFeedback != null) feedbackPlayer.Play(settings.spinFeedback, transform);
        Enter(GrabPhase.Spin);
    }

    // 돌리기·패대기: Ease 그래프를 따라 휩쓸며(끝에서 몰아침) 마지막 바퀴에 몸을 충격 높이까지 내린다. 끝 각에서 Player가 공중이면 케이블을 풀어 메운다.
    private void UpdateSpin(float dt)
    {
        spinTime += dt;
        float previous = swing;
        if (!endReached)
        {
            float u = Mathf.Clamp01(spinTime / spinDuration);
            swing = spinFrom + spinDir * spinSweep * Ease(u);
            if (u >= 1f) ReachEnd();
        }
        SpinDegrees += Mathf.Abs(swing - previous);
        if (Phase == GrabPhase.Spin && SpinDegrees >= slamFrom) Enter(GrabPhase.Slam);
        if (endReached)
            cable = Mathf.MoveTowards(cable, Mathf.Max(cable, slamCableLimit), settings.slamSpeed * dt);
        rig.Pose(cable, swing, settings.jawClosed);
        if (grab != null) grab.SetVisualRotation(this, session, swing * (controller.Facing < 0f ? -1f : 1f));
        Descend(dt);

        if (Lagging(dt) && !endReached) ReachEnd();   // 막혀 늦으면 그 각에서 바로 내려찍는다
        bool nearEnd = spinDir * (spinEnd - swing) <= LandWindow;
        bool grounded = player != null && player.IsGrounded;
        if ((grounded && (endReached || nearEnd) && Phase == GrabPhase.Slam)
            || (endReached && (cable >= slamCableLimit - .001f || Time.time - endAt >= settings.slamMaxTime)))
            Land();
    }

    // 끝 각에 닿음(또는 막혀 멈춤): 그 각을 유지하고, Player가 공중이면 그 방향으로 케이블을 풀 한도를 잰다.
    private void ReachEnd()
    {
        endReached = true;
        endAt = Time.time;
        float facing = controller.Facing < 0f ? -1f : 1f;
        float rad = facing * swing * Mathf.Deg2Rad;
        Vector2 direction = new(Mathf.Sin(rad), -Mathf.Cos(rad));
        var hit = controller.Motor.RaycastEnvironment(rig.PivotPosition, direction, 30f);
        float down = Mathf.Max(.2f, -direction.y);
        // 케이블을 풀면 잡은 자리가 이 방향으로 나간다 → Player 발이 지형에 닿는 거리까지.
        slamCableLimit = hit.collider != null ? hit.distance - PlayerHalfHeight() / down - ClawCraneRig.GripDepth : cable;
        slamCableLimit = Mathf.Max(cable, slamCableLimit);
    }

    // 몸 높이: 첫 바퀴(마지막 바닥 통과 전)는 들어 올린 높이를 지키고(덜 올라갔으면 마저 올라감), 그 뒤 남은 돌리기 시간 안에 충격 높이에 닿는 속도
    // (최대 slamDescendSpeed)로 내려간다. 몸 아래가 막히면 충격 쪽으로 비키며 내려가고, 그래도 DescendStall 동안 못 내려가면 하강을 멈춘다
    // (끝 각에서 케이블로 메운다). 속도만 넘긴다(Velocity → 모터).
    private void Descend(float dt)
    {
        float y = transform.position.y;
        float vy = 0f, vx = 0f;
        if (spinTime < descendStartTime)
        {
            if (y < liftToY - .02f) vy = Mathf.Min((liftToY - y) / Mathf.Max(descendStartTime - spinTime, .08f), LiftMaxSpeed);
        }
        else if (!descendBlocked && y > descendToY + .02f)
        {
            if (!descending) { descending = true; descendBestY = y; descendStallTime = 0f; }
            float remaining = Mathf.Max(spinDuration - spinTime, .08f);
            vy = Mathf.Clamp((descendToY - y) / remaining, -settings.slamDescendSpeed, 0f);
            float step = -vy * dt + .05f;
            if (controller.Motor.CastBody(transform.position, Vector2.down, step).collider != null)
                vx = impactSide * MaxSpeed;   // 턱 위: 충격 쪽 바깥으로 비킨다
            if (y < descendBestY - .05f) { descendBestY = y; descendStallTime = 0f; }
            else if ((descendStallTime += dt) >= DescendStall) descendBlocked = true;
        }
        controller.Velocity = new Vector2(vx, vy);
    }

    // 잡힌 Player를 잡은 자리로 옮긴다(속도만 넘긴다 — 실제 이동·충돌은 Player 모터). 집게를 닫는 동안은 그 자리에 둔다.
    private void FixedUpdate()
    {
        if (State != AbilityState.Execute || brain.IsPaused || !Captured || grab == null || !grab.IsOwnedBy(this, session) || player == null) return;
        if (Phase == GrabPhase.Impact || Phase == GrabPhase.Finished || Phase == GrabPhase.Clamp) { grab.SetVelocity(this, session, Vector2.zero); return; }
        Vector2 want = rig.GripPosition - playerCenterOffset;
        float limit = settings.maxCarrySpeed;
        if (Phase == GrabPhase.Spin || Phase == GrabPhase.Slam) { want = rig.GripAt(cable, swing) - playerCenterOffset; limit = carrySpeed; }
        Vector2 step = Vector2.ClampMagnitude(want - (Vector2)player.transform.position, limit * Time.fixedDeltaTime);
        grab.SetVelocity(this, session, step / Time.fixedDeltaTime);
    }

    private bool TryCatch()
    {
        if (player == null || player.AbilityManager == null || player.AbilityManager.Grab == null) return false;
        var filter = new ContactFilter2D { useTriggers = true };
        filter.SetLayerMask(1 << LayerMask.NameToLayer("Player"));
        RaycastMotor2D.InvalidateAttackQuerySync();
        controller.Motor.OverlapAttackCircle(rig.GripPosition, settings.catchRadius, filter, hits);
        bool inside = false;
        foreach (var hit in hits) if (hit != null && hit.GetComponentInParent<PlayerController>() == player) { inside = true; break; }
        if (!inside) return false;
        var candidate = player.AbilityManager.Grab;
        if (!candidate.TryBegin(this, settings.playerGrab, out session))
        {
            // 반격 창 등으로 못 잡으면 빗나감과 같다.
            Enter(GrabPhase.Miss);
            return false;
        }
        grab = candidate;
        // 집게에 잡힌 동안은 일반 화면 그대로(레터박스 없이) 둔다.
        grab.HideLetterbox(this, session, .001f);
        Captured = true;
        playerBody = player.GetComponent<Collider2D>();
        playerCenterOffset = playerBody != null ? (Vector2)(playerBody.bounds.center - player.transform.position) : Vector2.zero;
        // 집게를 닫는 동안 잡은 자리가 Player 가운데까지 내려가는 케이블(아래 지형보다 깊지는 않게, 줄이지는 않는다).
        Vector2 center = (Vector2)player.transform.position + playerCenterOffset;
        Vector2 pivot = rig.PivotPosition;
        float floorLimit = FloorDistance(pivot) - ClawCraneRig.JawDepth - .05f;
        clampCable = Mathf.Max(cable, Mathf.Min(pivot.y - center.y - ClawCraneRig.GripDepth, floorLimit));
        if (settings.gripFeedback != null) feedbackPlayer.Play(settings.gripFeedback, rig.GripPosition);
        return true;
    }

    private bool Lagging(float dt)
    {
        if (player == null) return false;
        Vector2 center = (Vector2)player.transform.position + playerCenterOffset;
        if (Vector2.Distance(center, rig.GripAt(cable, swing)) > settings.lagLimit.x) lagTime += dt;
        else lagTime = 0f;
        return lagTime >= settings.lagLimit.y;
    }

    private void Land()
    {
        if (ImpactCount > 0) return;
        ImpactCount = 1;
        ImpactPivotY = rig.PivotPosition.y;
        Vector2 feet = player != null && playerBody != null ? new Vector2(playerBody.bounds.center.x, playerBody.bounds.min.y) : rig.JawTipPosition;
        ImpactPoint = FloorBelow(feet + Vector2.up * .3f);
        if (grab != null)
        {
            grab.SetVelocity(this, session, Vector2.zero);
            grab.SetVisualRotation(this, session, 0f);
            AppliedDamage = grab.ApplyDamage(this, session, EnemyEliteAffix.Scaled(controller, settings.damage), ImpactPoint);
        }
        // 폭발 효과·짧은 화면 떨림·히트스톱은 충격 Feedback, 그 위에 잦아드는 화면 떨림을 건다.
        if (settings.impactFeedback != null) feedbackPlayer.Play(settings.impactFeedback, ImpactPoint);
        impactClock = Time.time;
        rumble.Set(settings.impactRumble, ImpactPoint);
        PeakImpactRumble = Mathf.Max(PeakImpactRumble, rumble.Level);
        // 직접 넘긴 하강 속도에서 조향을 이어 받는다(옛 조향 속도에서 한 프레임에 튀지 않게).
        BeginFlight();
        Enter(GrabPhase.Impact);
    }

    // 내려찍은 뒤 화면 떨림이 잦아든다(제곱으로 줄어듦, HeavyFencer 내려찍기와 같은 방식).
    private void UpdateImpactRumble()
    {
        if (impactClock < 0f) return;
        float k = Mathf.Clamp01((Time.time - impactClock) / settings.rumbleDecayTime);
        rumble.Set(settings.impactRumble * (1f - k) * (1f - k), ImpactPoint);
        if (k >= 1f) { impactClock = -1f; rumble.Stop(); }
    }

    protected override bool CanFinishExecute(float elapsed) => Phase == GrabPhase.Finished;

    protected override void OnRecoverStart()
    {
        Release();
        rig.HideAim(); rig.ShowDropLines(0f);
        BeginFlight();
    }

    protected override void OnRecover(float t)
    {
        // 패대기친 높이에서 잡기 시작 높이로 천천히 올라가며 케이블을 감는다. 집게는 진자로 흔들리며 돌아온다.
        SteerTowards(new Vector2(transform.position.x, Mathf.Max(transform.position.y, riseToY)), MaxSpeed * .6f);
        float k = Smooth(t / Mathf.Max(.01f, data.recoverTime));
        rig.PoseFree(Mathf.Lerp(cable, rig.RestCable, k), Mathf.Lerp(jaw, rig.RestJaw, k));
        UpdateImpactRumble();
    }

    protected override void OnStop()
    {
        Cleanup();
        ReserveNext(nextAbility);
    }

    private void OnDisable() => Cleanup();

    private void Cleanup()
    {
        Release();
        rumble.Stop();
        impactClock = -1f;
        if (rig != null) { rig.HideAim(); rig.ShowDropLines(0f); }
        Phase = GrabPhase.None;
    }

    private void Release()
    {
        if (grab != null)
        {
            grab.SetVisualRotation(this, session, 0f);
            grab.Release(this, session);
        }
        grab = null;
        Captured = false;
    }

    private void Enter(GrabPhase phase) { Phase = phase; phaseAt = Time.time; }

    private float PlayerHalfHeight() => playerBody != null ? playerBody.bounds.extents.y : .9f;

    private float FloorDistance(Vector2 from)
    {
        var hit = controller.Motor.RaycastEnvironment(from, Vector2.down, 30f);
        return hit.collider != null ? hit.distance : 30f;
    }

    private Vector2 FloorBelow(Vector2 from)
    {
        var hit = controller.Motor.RaycastFloorBelow(from, .3f, 30f);
        return hit.collider != null ? hit.point : from + Vector2.down * 1f;
    }

    // 돌리기 Ease: 그래프 양 끝을 0·1로 맞춘 휩쓴 비율(그래프가 없으면 u³).
    private float Ease(float u)
    {
        var curve = settings.spinEase;
        if (curve == null || curve.length < 2) return u * u * u;
        float a = curve.Evaluate(0f), b = curve.Evaluate(1f);
        if (Mathf.Abs(b - a) < 1e-4f) return u;
        return Mathf.Clamp01((curve.Evaluate(u) - a) / (b - a));
    }

    // Ease 그래프의 가장 가파른 기울기(휩쓴 비율 / 시간 비율).
    private float MaxEaseSlope()
    {
        float best = 1f, previous = Ease(0f);
        for (int i = 1; i <= EaseSamples; i++)
        {
            float value = Ease(i / (float)EaseSamples);
            best = Mathf.Max(best, (value - previous) * EaseSamples);
            previous = value;
        }
        return best;
    }

    // 휩쓴 비율이 fraction에 닿는 시간 비율(이분 탐색 — 그래프가 늘기만 한다고 본다).
    private float EaseTimeAt(float fraction)
    {
        float lo = 0f, hi = 1f;
        for (int i = 0; i < 20; i++)
        {
            float mid = (lo + hi) * .5f;
            if (Ease(mid) < fraction) lo = mid; else hi = mid;
        }
        return hi;
    }

    private static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
}
