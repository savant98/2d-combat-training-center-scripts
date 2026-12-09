using UnityEngine;

// SkyFencer 빠르게 근접(조합의 연결 동작).
// 준비: 플레이어를 보고 큰 검을 뒤 아래로 늘어뜨린 돌격 자세를 잡으며 작은 검을 빠르게 돌린다. 날아갈 경로를 정한다
//       (플레이어 앞 stopDistance·플레이어 높이 + approachHeight 자리까지의 직선, 최대 maxDistance, 몸 쓸기로 지형 앞까지 — SkyFencerFlight.ClearBody).
//       2026-12-03 사용자 요청: 근접 공격하러 붙을 때는 플레이어 높이(approachHeight 0)까지 내려온다 — 순찰의 거리 유지 자리(플레이어 대각선 위)에서
//       출발하면 내려오기 + 다가가기가 합쳐져 대각선으로 붙는다. 다음 2연타가 높이를 바꾸지 않으므로(2026-12-02) 이 높이가 베는 높이다.
//       도착 자리는 몸이 바닥에 닿지 않게 바닥 위 floorClearance까지만 띄운다(모터 광선). 바닥 가까이에서 아래를 가리키는 큰 검은 FencerRig의
//       바닥 보호가 바닥 위로 든다. 경로는 이때 정하고 고치지 않는다 — 그 뒤 플레이어가 고도를 바꾸면 2연타를 피한다.
// 실행: 몸을 숙이고(드론 기울기) 로터를 세게 돌리며 처음 빠르고 끝에서 느려지게(ease-out) 날아든다. 정한 거리는 FencerRig.LimitTravel2D가 지킨다.
//       벽(모터 OnWallHit)·바닥·천장에 막혀 나아가지 못하면 멈춘다. 공격 판정은 없다(다음 단계 — 보통 2연타 — 가 공격한다).
// 회수: 짧게 감속한다. 준비부터 회수까지 넉백을 무시한다.
public sealed class SkyFencerDashInAbility : AiAbility, IFencerApproach
{
    [SerializeField] private FencerRig rig;

    private SkyFencerDashInDataSO settings;
    private FencerComboRunner combo;
    private int face;
    private float duration, stall;
    private Vector2 startPosition, direction = Vector2.right;
    private bool stopped, wallSubscribed;

    public float PlannedDistance { get; private set; }
    public float Traveled { get; private set; }
    public Vector2 Direction => direction;
    public bool Stopped => stopped;
    public override bool IsBodyAttackActive => false;

    private void Awake()
    {
        settings = (SkyFencerDashInDataSO)data;
        if (rig == null) rig = GetComponent<FencerRig>();
        combo = GetComponent<FencerComboRunner>();
    }

    private void OnDisable() => Cleanup();
    private void OnDestroy() => SetWallSubscription(false);

    // 근접 차례(2026-12-03 10차 — 규칙에서 켰을 때): 준비 때 정할 목표 자리(플레이어 앞 stopDistance·플레이어 높이 + approachHeight)까지의
    // 직선이 최대 거리 안이면 한 번에 닿는다(바닥 여유로 띄우는 높이는 작아서 보지 않는다).
    public bool CanReachFrom(Vector2 delta)
    {
        var s = settings != null ? settings : data as SkyFencerDashInDataSO;
        if (s == null) return true;
        int side = delta.x >= 0f ? 1 : -1;
        var path = delta + new Vector2(-side * s.stopDistance, s.approachHeight);
        if (path.x * side < 0f) path.x = 0f;
        return path.magnitude <= s.maxDistance + .01f;
    }

    protected override void OnWindupStart()
    {
        if (rig == null)
        {
            StopAbility();
            return;
        }
        face = FencerMotion.FacePlayer(controller);
        controller.IgnoreExternalForces = true;
        rig.ResetPose();
        rig.BladeTarget = settings.bladeAngle;
        rig.OrbitSpeed = settings.orbitSpeed;
        stopped = false;
        Traveled = 0f;
        stall = 0f;
        Vector2 path = Vector2.zero;
        if (SkyFencerFlight.TryGetPlayer(controller, out Vector2 player))
        {
            path = player + new Vector2(-face * settings.stopDistance, settings.approachHeight) - (Vector2)transform.position;
            // 플레이어 쪽으로만 다가간다(이미 가까우면 높이만 맞춘다).
            if (path.x * face < 0f) path.x = 0f;
            // 도착 자리 아래 바닥에서 floorClearance 위까지 띄운다(몸이 바닥에 닿지 않게 — 다음 2연타가 그 높이에서 벤다).
            var motor = controller.Motor;
            if (motor != null && settings.floorClearance > 0f)
            {
                var floor = motor.RaycastEnvironment((Vector2)transform.position + path, Vector2.down, settings.floorClearance);
                if (floor.collider != null) path.y += settings.floorClearance - floor.distance;
            }
            if (path.magnitude > settings.maxDistance) path = path.normalized * settings.maxDistance;
        }
        float wanted = path.magnitude;
        direction = wanted > 1e-4f ? path / wanted : new Vector2(face, 0f);
        PlannedDistance = wanted < settings.minDistance ? 0f
            : SkyFencerFlight.ClearBody(controller, transform.position, direction, wanted, settings.wallMargin, out _);
        duration = Mathf.Max(settings.minTime, PlannedDistance / Mathf.Max(1f, settings.averageSpeed));
        SetWallSubscription(true);
    }

    protected override void OnWindup(float t)
    {
        controller.Velocity = Vector2.MoveTowards(controller.Velocity, Vector2.zero, 60f * Time.deltaTime);
    }

    protected override void OnExecuteStart()
    {
        startPosition = transform.position;
        Traveled = 0f;
        stopped = PlannedDistance <= .05f;
        rig.LimitTravel2D(startPosition, direction, PlannedDistance);
        rig.JetBoost = stopped ? 0f : 4f;
        rig.ExtraLean = settings.leanDegrees;
        if (!stopped)
        {
            // 실행 첫 프레임부터 나아간다(속도는 다음 고정 틱부터 적용된다).
            controller.Velocity = direction * (2f * PlannedDistance / duration);
            FencerMotion.Play(feedbackPlayer, settings.burstFeedback, rig.CoreWorld, face, controller);
        }
        else controller.Velocity = Vector2.zero;
    }

    protected override void OnExecute(float t)
    {
        float before = Traveled;
        Traveled = Mathf.Max(0f, Vector2.Dot((Vector2)transform.position - startPosition, direction));
        if (!stopped)
        {
            float remaining = PlannedDistance - Traveled;
            if (remaining <= .02f || SkyFencerFlight.IsStalled(ref stall, Traveled - before, controller.Velocity.magnitude)) stopped = true;
            else
            {
                // 처음 빠르고 끝에서 느려지되(ease-out), 끝 속도가 0이 되어 거리를 못 채우는 일이 없게 하한을 둔다.
                float k = Mathf.Clamp01(t / duration);
                float peak = 2f * PlannedDistance / duration;
                controller.Velocity = direction * Mathf.Max(peak * (1f - k), peak * .25f);
            }
        }
        if (stopped) controller.Velocity = Vector2.zero;
    }

    // 정한 거리에 닿으면 끝난다. 속도는 다음 고정 틱부터 적용되므로 실행 시간보다 조금 더 기다려 준다.
    protected override bool CanFinishExecute(float elapsed) => stopped || elapsed >= duration + .15f;

    private void HandleWallHit()
    {
        if (State != AbilityState.Execute || stopped) return;
        float push = controller.Velocity.x;
        if (Mathf.Abs(push) < .001f || (push > 0f ? 1 : -1) != face) return;
        stopped = true;
        controller.Velocity = Vector2.zero;
    }

    protected override void OnRecoverStart()
    {
        rig.JetBoost = 0f;
        rig.ClearTravelLimit();
    }

    protected override void OnRecover(float t)
    {
        controller.Velocity = Vector2.MoveTowards(controller.Velocity, Vector2.zero, 60f * Time.deltaTime);
        rig.ExtraLean = settings.leanDegrees * (1f - Mathf.Clamp01(t / Mathf.Max(.01f, data.recoverTime)));
    }

    protected override void OnStop()
    {
        bool paused = brain != null && brain.IsPaused;
        Cleanup();
        if (paused) controller.Velocity = Vector2.zero;
        if (combo != null) combo.StepFinished(this, paused);
    }

    private void Cleanup()
    {
        SetWallSubscription(false);
        if (rig != null) rig.ResetPose();
        if (controller != null) controller.IgnoreExternalForces = false;
    }

    private void SetWallSubscription(bool subscribe)
    {
        if (controller == null || wallSubscribed == subscribe) return;
        if (subscribe) controller.OnWallHit += HandleWallHit;
        else controller.OnWallHit -= HandleWallHit;
        wallSubscribed = subscribe;
    }
}
