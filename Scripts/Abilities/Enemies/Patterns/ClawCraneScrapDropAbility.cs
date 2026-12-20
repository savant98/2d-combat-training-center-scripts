using System.Collections.Generic;
using UnityEngine;

// 집게 크레인 스크랩 투하(2026-12-19 광산 새 적 — 2차 검수 '광석 대신 Pioneer 보스전 스크랩', 3차 검수 'Bomber와 같은 조건·더 높은 곳에서도·담백하게').
// - 투하 조건은 Bomber 폭탄 투하(FlyingBombDropAbility)와 같은 값·기준이다: 쥔 스크랩(그림 아래 끝)과 대상의 가로 차 ≤ alignmentTolerance,
//   대상보다 minimumDropHeight ~ maximumDropHeight 위. 값은 이 패턴 SO의 독립 사본이다.
// - 고르기(CanBegin): 대상 아래 바닥이 있고, 그 높이 범위(천장 아래) 안에 몸이 실제로 들어가는 높이가 있으면 고른다. 가로는 준비 중에 맞춘다
//   (순찰은 Player 옆에 떠 있어서 고를 때부터 가로를 요구하면 거의 고르지 못한다).
// - 준비: 대상 바로 위로 날아간다. 지금 높이가 범위 안이면 그 높이를 그대로 쓰고(높은 곳에서도 투하), 밖이면 범위 끝(bandInset 안쪽)으로 오르내린다.
//   그 높이에 몸(가로 5.4칸)이 옆 배관·턱과 겹치면 범위 안에서 위아래로 몸이 들어가는 가장 가까운 높이를 쓴다(모터 CastBody 겹침 질의).
//   날아가는 동안 쥔 스크랩이 진자로 흔들리고, 마지막(settleTime)에 흔들림을 가라앉힌다. 집게는 시작할 때 한 번 닫고 놓을 때까지 고정한다.
//   투하 조건을 채우고 흔들림이 가라앉으면 준비를 끝낸다. 너무 오래 못 채우면(maxApproachTime) 그만둔다. 가로 도착은 ClawCraneApproach로 본다.
//   몸이 지형에 막혀 blockedGiveUpTime 동안 거의 못 움직이면 투하 조건을 못 채운 채 기다리지 않고 바로 그만둔다(12-19 광차 배관 방 CombatTwinPipeRun).
// - 실행: 집게를 바로 아래에 두고, 그 아래 바닥에 낙하 경고(Pioneer 2페이즈 낙하 스크랩 PioneerFallingRockHazard 그대로)가 뜬다.
//   경고가 끝나는 순간 집게를 한 번 연다 → 쥐고 있던 스크랩이 그 자리에서 떨어져 바닥에 부서진다(Player에 닿으면 피해).
//   스크랩 그림(HeldScrap)의 원점 = 낙하 스크랩의 그림 아래 끝이라, 놓는 순간 그림이 이어진다(좌우 반전은 되돌린다).
// - 중단(브레이크·사망·풀 반환): 아직 떨어지기 전(경고 중)인 스크랩은 거둔다. 이미 떨어지는 것은 그대로 둔다.
public sealed class ClawCraneScrapDropAbility : FlyingAbility
{
    const float BodyTop = .6f;        // 몸 원점 → 몸 위 끝(거더 위 0.56)
    const float FitStep = .4f;        // 몸이 들어가는 높이를 찾는 간격(칸)
    const int MaxFitSteps = 24;       // 위아래로 번갈아 찾는 최대 횟수(바라는 높이 ±4.8칸)
    const float StuckMove = .15f;     // 막힘 판정: blockedGiveUpTime 동안 몸이 이만큼도 못 움직이면 막힌 것(칸)

    [SerializeField] private ClawCraneRig rig;
    [SerializeField] private GameObject heldScrap;
    [SerializeField] private AiAbility nextAbility;

    private ClawCraneScrapDropDataSO settings;
    private Vector2 hoverPoint, dropPoint, stuckFrom;
    private readonly ClawCraneApproach approach = new();
    private float jaw, jawFrom, releaseAt, stuckAt;
    private bool released, settling;
    private readonly List<PioneerFallingRockHazard> spawned = new();
    private PioneerPhase2ScrapRainDataSO scrapRuntime;

    public IReadOnlyList<PioneerFallingRockHazard> Spawned => spawned;
    public bool Released => released;
    public bool Settling => settling;
    public int DropCount { get; private set; }
    /// <summary>몸이 막혀 준비를 그만둔 횟수(검증용).</summary>
    public int BlockedCount { get; private set; }
    /// <summary>준비 중 날아가는 자리(대상 바로 위, 높이 범위 안).</summary>
    public Vector2 HoverPoint => hoverPoint;
    /// <summary>마지막 투하 자리(쥔 스크랩 그림 아래 끝, 월드).</summary>
    public Vector2 DropPoint => dropPoint;
    public override bool IsBodyAttackActive => false;

    protected override void Awake()
    {
        base.Awake();
        settings = (ClawCraneScrapDropDataSO)data;
        if (rig == null) rig = GetComponent<ClawCraneRig>();
        ShowHeld(false);
    }

    public override bool CanBegin()
    {
        AcquireTarget();
        if (!HasTarget || rig == null || controller.Motor == null || settings.scrapData == null || settings.scrapData.rockPrefab == null) return false;
        if (Mathf.Abs(target.position.x - transform.position.x) > settings.maxStartDistance) return false;
        var floor = controller.Motor.RaycastFloorBelow(target.position, .3f, 12f);
        if (floor.collider == null) return false;
        return TryHoverPoint(target.position, out _);
    }

    // 몸(원점) 높이로 본 투하 범위: 쥔 스크랩이 대상보다 minimum ~ maximum 위, 몸 위 끝은 천장에서 ceilingMargin 아래.
    private bool DropBand(Vector2 targetPoint, out float low, out float high)
    {
        float held = HeldOffsetY();
        low = targetPoint.y + settings.minimumDropHeight - held;
        high = targetPoint.y + settings.maximumDropHeight - held;
        var ceiling = controller.Motor.RaycastEnvironment(targetPoint, Vector2.up, high - targetPoint.y + BodyTop + settings.ceilingMargin);
        if (ceiling.collider != null) high = Mathf.Min(high, ceiling.point.y - BodyTop - settings.ceilingMargin);
        return high >= low;
    }

    // 날아갈 자리: 대상 바로 위, 지금 높이가 범위 안이면 그대로(범위 밖이면 범위 끝 안쪽).
    // 그 높이에서 몸이 지형과 겹치면 범위 안에서 위아래로 번갈아 몸이 들어가는 가장 가까운 높이를 찾는다. 없으면 false.
    private bool TryHoverPoint(Vector2 targetPoint, out Vector2 point)
    {
        point = new Vector2(targetPoint.x, transform.position.y);
        if (!DropBand(targetPoint, out float low, out float high)) return false;
        float inset = Mathf.Min(settings.bandInset, (high - low) * .5f);
        float min = low + inset, max = high - inset;
        float preferred = Mathf.Clamp(transform.position.y, min, max);
        for (int i = 0; i <= MaxFitSteps; i++)
        {
            float offset = (i + 1) / 2 * FitStep * (i % 2 == 1 ? 1f : -1f);   // 0, +0.4, −0.4, +0.8, …
            float y = preferred + offset;
            if (y < min - .001f || y > max + .001f)
            {
                if (preferred - (i + 1) / 2 * FitStep < min - .001f && preferred + (i + 1) / 2 * FitStep > max + .001f) break;   // 양쪽 다 범위 밖
                continue;
            }
            var candidate = new Vector2(targetPoint.x, y);
            if (controller.Motor.CastBody(candidate, Vector2.up, 0f).collider != null) continue;   // 거리 0 = 그 자리 겹침만 본다
            point = candidate;
            return true;
        }
        return false;
    }

    // 쉬는 케이블일 때 쥔 스크랩 원점(그림 아래 끝)의 몸 기준 높이(음수).
    private float HeldOffsetY() => ClawCraneRig.SwingPivot.y - rig.RestCable - HeldDepth;

    // 훅 위 끝 → 쥔 스크랩 원점 깊이(칸).
    private float HeldDepth => heldScrap != null ? -heldScrap.transform.localPosition.y : ClawCraneRig.GripDepth;

    // 실행 동안 집게를 바로 아래(화면 각 0)에 두므로 스크랩은 이 자리에서 떨어진다.
    private Vector2 ReleasePoint => rig.PointAt(rig.RestCable, 0f, HeldDepth);

    // Bomber와 같은 투하 조건(투하 자리와 대상의 차).
    private bool InDropWindow()
    {
        if (!HasTarget) return false;
        Vector2 difference = ReleasePoint - (Vector2)target.position;
        return Mathf.Abs(difference.x) <= settings.alignmentTolerance
            && difference.y >= settings.minimumDropHeight && difference.y <= settings.maximumDropHeight;
    }

    protected override void OnWindupStart()
    {
        AcquireTarget();
        BeginFlight();
        FaceTarget();
        released = false;
        settling = false;
        spawned.Clear();
        jawFrom = jaw = rig.JawAngle;
        hoverPoint = transform.position;
        if (HasTarget && TryHoverPoint(target.position, out var p)) hoverPoint = p;
        approach.Begin();
        stuckFrom = transform.position; stuckAt = 0f;
        ShowHeld(true);
    }

    protected override void OnWindup(float t)
    {
        if (HasTarget && TryHoverPoint(target.position, out var p)) hoverPoint = p;
        SteerTowards(hoverPoint, MaxSpeed * 1.35f);
        FaceTarget();
        // 집게: 시작할 때 한 번 부드럽게 닫고 놓을 때까지 고정(떨거나 다시 벌리지 않는다).
        jaw = Mathf.Lerp(jawFrom, settings.holdJaw, Smooth(t / settings.closeTime));
        if (HasTarget) approach.Update(new Vector2(ReleasePoint.x, 0f), new Vector2(target.position.x, 0f), settings.alignmentTolerance, Time.deltaTime);
        // 날아가는 동안은 쥔 스크랩이 진자로 흔들리고, 마지막에 대상 위에 오면 흔들림을 가라앉힌다.
        if (!settling && HasTarget && t >= data.windupTime - settings.settleTime && Mathf.Abs(transform.position.x - target.position.x) <= settings.settleRange)
            settling = true;
        if (settling) rig.PoseServo(rig.RestCable, 0f, jaw, settings.settleFrequency);
        else rig.PoseFree(rig.RestCable, jaw);
        ShowHeld(true);
        if (t >= data.windupTime + settings.maxApproachTime && !ReadyToDrop()) { StopAbility(); return; }
        // 막힘: 떠 있을 자리가 멀고 투하 조건도 못 채운 채 몸이 blockedGiveUpTime 동안 거의 움직이지 못하면(배관·턱에 걸림) 바로 그만둔다.
        if (Vector2.Distance(transform.position, stuckFrom) > StuckMove || Vector2.Distance(transform.position, hoverPoint) <= settings.alignmentTolerance + .25f || InDropWindow())
        {
            stuckFrom = transform.position; stuckAt = t;
        }
        else if (t - stuckAt >= settings.blockedGiveUpTime)
        {
            BlockedCount++;
            StopAbility();
        }
    }

    private bool ReadyToDrop() => approach.Arrived && InDropWindow() && settling && rig.Settled(settings.settleAngle, settings.settleRate);

    // 준비는 투하 조건(Bomber와 같음)을 채우고 흔들림이 가라앉아야 끝난다. 너무 오래 못 채우면 OnWindup에서 그만둔다.
    protected override bool CanFinishWindup(float elapsed) => elapsed >= data.windupTime && ReadyToDrop();

    protected override void OnExecuteStart()
    {
        Hover();
        DropCount++;
        releaseAt = Time.time + settings.scrapData.rockWarningDuration;
        dropPoint = ReleasePoint;
        var floor = controller.Motor.RaycastFloorBelow(dropPoint, .2f, 30f);
        if (floor.collider == null) return;
        float landY = floor.point.y;
        var rock = Instantiate(settings.scrapData.rockPrefab, new Vector3(dropPoint.x, landY, 0f), Quaternion.identity);
        rock.name = "ClawCraneScrap";
        rock.Initialize(controller, ScrapSettings(), new Vector2(dropPoint.x, landY), dropPoint.y - landY, null, .5f);
        spawned.Add(rock);
    }

    protected override void OnExecute(float t)
    {
        Hover();
        if (!released && Time.time >= releaseAt)
        {
            released = true;
            ShowHeld(false);
            if (settings.releaseFeedback != null) feedbackPlayer.Play(settings.releaseFeedback, rig.GripPosition);
        }
        // 놓기 전까지 닫은 채 고정, 놓는 순간 한 번 연다.
        jaw = released ? Mathf.MoveTowards(jaw, settings.releaseJaw, 360f * Time.deltaTime) : settings.holdJaw;
        rig.Pose(rig.RestCable, 0f, jaw);
    }

    protected override bool CanFinishExecute(float elapsed) => released && elapsed >= data.executeTime;

    protected override void OnRecover(float t)
    {
        Hover();
        float k = Smooth(t / Mathf.Max(.01f, data.recoverTime));
        rig.PoseFree(rig.RestCable, Mathf.Lerp(jaw, rig.RestJaw, k));
    }

    protected override void OnStop()
    {
        Cleanup();
        ReserveNext(nextAbility);
    }

    private void OnDisable() => Cleanup();

    private void OnDestroy()
    {
        if (scrapRuntime != null) Destroy(scrapRuntime);
    }

    // 낙하 스크랩에 넘길 값: Pioneer 값(scrapData)의 이 적 전용 실행 사본에 패턴 피해(settings.damage)를 넣는다.
    // 피해만 패턴 SO에서 편집하고(Enemy Tool 패턴 피해 칸) 떨어지는 동안 스크랩이 이 사본을 읽는다.
    private PioneerPhase2ScrapRainDataSO ScrapSettings()
    {
        if (scrapRuntime == null)
        {
            scrapRuntime = Instantiate(settings.scrapData);
            scrapRuntime.name = settings.scrapData.name + " (ClawCrane)";
            scrapRuntime.hideFlags = HideFlags.DontSave;
        }
        scrapRuntime.rockDamageInfo = settings.damage;
        return scrapRuntime;
    }

    private void Cleanup()
    {
        // 떨어지기 전(경고 중) 스크랩은 거둔다. 이미 떨어지는 것은 스스로 부서진다.
        foreach (var rock in spawned)
            if (rock != null && rock.CurrentState == PioneerFallingRockHazard.State.Warning) rock.ForceCleanup();
        spawned.Clear();
        settling = false;
        ShowHeld(false);
    }

    private void ShowHeld(bool on)
    {
        if (heldScrap == null) return;
        if (heldScrap.activeSelf != on) heldScrap.SetActive(on);
        // 몸이 좌우 반전돼도 스크랩 그림은 떨어지는 스크랩과 같은 방향으로 둔다(기계 몸체가 아닌 쥔 물건).
        if (on) heldScrap.transform.localScale = new Vector3(controller.Facing < 0f ? -1f : 1f, 1f, 1f);
    }

    private static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
}
