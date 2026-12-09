using UnityEngine;

// SkyFencer 간 보기(공중 대치).
// 준비: 플레이어를 바라보고 칼끝을 아래(플레이어 쪽)로 겨눈다. 순찰에서 막 전투로 들어왔으면 태세 소리를 한 번 낸다.
// 실행: 플레이어 옆 위의 유지 자리로 날아가 맴돈다. 지상 펜서의 펜싱 스텝 대신 공중 스텝 — stepPeriod마다 파고들기(가까이·낮게)와
//       물러나기(멀리·높게)를 바꾸고, FlyingAbility의 도착·흔들림으로 몸을 진행 방향으로 기울이며 오간다.
//       유지 자리 = 플레이어 위 hoverHeight(천장 아래로 줄임)에서 지금 쪽으로 수평 거리만큼 뻗은 자리를 회피기의 FitHoldPoint로 몸에 맞춘 곳.
//       지금 쪽이 minSideSpace보다 좁으면 반대쪽이 넓을 때 그쪽으로 옮긴다. 정해진 시간이 지나면 끝나고 다음 선택은 FencerEngagementRuleSO가 정한다.
// 실행 중에는 자리를 넘길 수 있다(CanYieldToPattern) — 같은 규칙이 너무 가까우면·멀면 조합으로 바꾼다.
public sealed class SkyFencerStalkAbility : FlyingAbility
{
    [SerializeField] private FencerRig rig;

    private SkyFencerStalkDataSO settings;
    private FencerComboRunner combo;
    private float duration, stepClock, wobblePhase, nextFitTime;
    private int stepSign = 1;
    private Vector2 holdPoint;

    public float Duration => duration;
    public bool EnteredCombat { get; private set; }
    public Vector2 HoldPoint => holdPoint;
    /// <summary>지금 파고드는 중인지(아니면 물러나는 중).</summary>
    public bool SteppingIn => stepSign > 0;
    public override bool IsBodyAttackActive => false;
    public override bool CanYieldToPattern => State == AbilityState.Execute;
    // 확인 간격(초). Prefab 원본에서도 읽히도록 연결된 SO를 직접 읽는다.
    public override float YieldCheckInterval => data is SkyFencerStalkDataSO stalk ? stalk.yieldCheckInterval : 0f;

    protected override void Awake()
    {
        base.Awake();
        settings = (SkyFencerStalkDataSO)data;
        if (rig == null) rig = GetComponent<FencerRig>();
        combo = GetComponent<FencerComboRunner>();
        wobblePhase = (GetInstanceID() & 1023) * .37f;
    }

    protected override void OnWindupStart()
    {
        if (rig == null)
        {
            StopAbility();
            return;
        }
        // 직전 프레임까지 순찰 중이었으면 전투에 막 들어온 것이다(Rig는 LateUpdate에서 현재 패턴으로 상태를 갱신한다).
        EnteredCombat = !rig.InCombat;
        // 간 보기는 조합의 단계가 아니다. 간 보기에 들어오면 진행 중인 조합은 없다(남은 기록을 지운다).
        if (combo != null) combo.Clear();
        AcquireTarget();
        BeginFlight();
        SetFlockRole(EnemyFlockRole.Chase);
        int face = FencerMotion.FacePlayer(controller);
        rig.ResetPose();
        rig.BladeTarget = settings.guardAngle;
        rig.OrbitSpeed = settings.combatOrbitSpeed;
        rig.ExtraLean = settings.guardLean;
        duration = Random.Range(settings.minDuration, Mathf.Max(settings.minDuration, settings.maxDuration));
        stepClock = 0f;
        stepSign = Random.value < .5f ? 1 : -1;
        nextFitTime = 0f;
        holdPoint = transform.position;
        if (EnteredCombat) FencerMotion.Play(feedbackPlayer, settings.stanceFeedback, rig.CoreWorld, face, controller);
    }

    protected override void OnWindup(float t)
    {
        FencerMotion.FacePlayer(controller);
        Hover();
        Guard();
    }

    protected override void OnExecute(float t)
    {
        Hold();
        Guard();
    }

    protected override bool CanFinishExecute(float elapsed) => elapsed >= duration;

    private void Hold()
    {
        if (!SkyFencerFlight.TryGetPlayer(controller, out Vector2 player))
        {
            Hover();
            return;
        }
        FencerMotion.FacePlayer(controller);
        stepClock += Time.deltaTime;
        if (stepClock >= settings.stepPeriod)
        {
            stepClock -= settings.stepPeriod;
            stepSign = -stepSign;
            nextFitTime = 0f;
        }
        if (Time.time >= nextFitTime)
        {
            holdPoint = FitHold(player);
            nextFitTime = Time.time + settings.refitInterval;
        }
        SteerTowards(holdPoint + UpdateWander(), MaxSpeed);
    }

    // 유지 자리: 플레이어 위(천장 아래)에서 지금 쪽으로 뻗은 자리를 몸에 맞춘다. 지금 쪽이 좁으면 반대쪽이 넓을 때 그쪽을 쓴다.
    private Vector2 FitHold(Vector2 player)
    {
        bool stepIn = stepSign > 0;
        float near = Mathf.Min(settings.holdMinDistance, settings.holdMaxDistance);
        float far = Mathf.Max(settings.holdMinDistance, settings.holdMaxDistance);
        float distance = stepIn ? near : far;
        float height = AvailableHeight(player, settings.hoverHeight - (stepIn ? settings.stepDip : 0f));
        Vector2 basePoint = player + Vector2.up * height;
        int side = transform.position.x >= player.x ? 1 : -1;
        Vector2 point = Fit(basePoint, basePoint + Vector2.right * (side * distance));
        float space = Mathf.Abs(point.x - player.x);
        if (space < settings.minSideSpace)
        {
            Vector2 other = Fit(basePoint, basePoint + Vector2.right * (-side * distance));
            if (Mathf.Abs(other.x - player.x) > space + .5f) point = other;
        }
        return point;
    }

    // 플레이어 위로 wanted칸까지 천장 아래 여유를 남기고 올라갈 수 있는 높이(모터 광선).
    private float AvailableHeight(Vector2 player, float wanted)
    {
        wanted = Mathf.Max(0f, wanted);
        var motor = controller.Motor;
        if (motor == null || wanted <= 0f) return wanted;
        var hit = motor.RaycastEnvironment(player, Vector2.up, wanted + settings.ceilingMargin);
        return hit.collider != null ? Mathf.Max(0f, hit.distance - settings.ceilingMargin) : wanted;
    }

    private Vector2 Fit(Vector2 basePoint, Vector2 point)
        => navigator != null ? navigator.FitHoldPoint(basePoint, point, flightData.avoidance) : point;

    // 겨눈 칼끝이 작게 원을 그리듯 흔들린다(빈틈을 엿보는 자세).
    private void Guard()
    {
        float wobble = settings.guardWobbleDegrees * Mathf.Sin((Time.time + wobblePhase) * Mathf.PI * 2f / settings.guardWobblePeriod);
        rig.BladeTarget = settings.guardAngle + wobble;
    }

    // 어떤 이유로 끝나든 겨눔·전투 공전을 풀어 둔다. 다음 패턴은 시작할 때 자세를 다시 정한다.
    protected override void OnStop()
    {
        if (rig != null) rig.ResetPose();
        if (brain != null && brain.IsPaused) controller.Velocity = Vector2.zero;
    }
}
