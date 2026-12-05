using UnityEngine;

// Fencer 빠르게 근접(조합의 연결 동작).
// 준비: 플레이어를 보고 큰 검 칼끝을 앞-위로 겨누며 작은 검을 빠르게 돌린다. 이동 거리를 정한다
//       (플레이어까지 − stopDistance, 최대 maxDistance, 벽·발판 끝 앞까지 — FencerMotion.ClearDistance).
// 실행: 뒤로 추진을 뿜으며 처음 빠르고 끝에서 느려지게(ease-out) 다가간다. 정한 거리는 FencerRig.LimitTravel이 고정 틱마다 지킨다.
//       발판 끝·벽(모터 OnWallHit)에 닿으면 멈춘다. 공격 판정은 없다(다음 단계 — 보통 2연타 — 가 공격한다).
// 회수: 짧게 감속한다. 준비부터 회수까지 넉백을 무시한다.
// 생략(헤비 펜서 5차, 2026-12-05 사용자 요청 — 이미 가까우면 돌진할 필요 없음, 기준은 검 궤적 사거리): 플레이어가 skipWithinDistance 안이면
// 준비 첫 프레임에 바로 끝내 조합의 다음 단계(2연타)가 곧바로 시작된다. 0이면 끈다(펜서·스카이 펜서).
public sealed class FencerDashInAbility : AiAbility, IFencerApproach
{
    [SerializeField] private FencerRig rig;

    private FencerDashInDataSO settings;
    private FencerComboRunner combo;
    private int face;
    private float startX, duration;
    private bool stopped, wallSubscribed;

    public float PlannedDistance { get; private set; }
    public float Traveled { get; private set; }
    public bool Stopped => stopped;
    /// <summary>이번 실행을 생략했는지(플레이어가 이미 skipWithinDistance 안).</summary>
    public bool Skipped { get; private set; }
    public override bool IsBodyAttackActive => false;

    private void Awake()
    {
        settings = (FencerDashInDataSO)data;
        if (rig == null) rig = GetComponent<FencerRig>();
        combo = GetComponent<FencerComboRunner>();
    }

    private void OnDisable() => Cleanup();
    private void OnDestroy() => SetWallSubscription(false);

    // 근접 차례(2026-12-03 10차): 수평 거리 − stopDistance가 최대 거리 안이면 한 번에 플레이어 앞까지 닿는다(기본 2.4 + 5.1 = 7.5칸).
    public bool CanReachFrom(Vector2 delta)
    {
        var s = settings != null ? settings : data as FencerDashInDataSO;
        return s == null || Mathf.Abs(delta.x) - s.stopDistance <= s.maxDistance + .01f;
    }

    protected override void OnWindupStart()
    {
        if (rig == null)
        {
            StopAbility();
            return;
        }
        face = FencerMotion.FacePlayer(controller);
        stopped = false;
        Traveled = 0f;
        float along = FencerMotion.PlayerOffsetX(controller) * face;
        // 이미 가까우면 다가가지 않는다: 바로 끝내 조합의 다음 단계가 곧바로 시작된다(OnStop → 조합 진행기).
        Skipped = settings.skipWithinDistance > 0f && !float.IsNaN(along) && along <= settings.skipWithinDistance;
        if (Skipped)
        {
            PlannedDistance = 0f;
            StopAbility();
            return;
        }
        controller.IgnoreExternalForces = true;
        rig.ResetPose();
        rig.BladeTarget = settings.bladeAngle;
        rig.OrbitSpeed = settings.orbitSpeed;
        float wanted = float.IsNaN(along) ? 0f : Mathf.Clamp(along - settings.stopDistance, 0f, settings.maxDistance);
        var box = GetComponent<BoxCollider2D>();
        float halfWidth = box != null ? box.size.x * .5f : .5f;
        PlannedDistance = wanted < settings.minDistance ? 0f
            : FencerMotion.ClearDistance(controller, face, wanted, transform.position, halfWidth, settings.wallMargin,
                settings.floorProbeStep, settings.ledgeCheckDepth, out _, out _);
        duration = Mathf.Max(settings.minTime, PlannedDistance / Mathf.Max(1f, settings.averageSpeed));
        SetWallSubscription(true);
    }

    protected override void OnWindup(float t)
    {
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 60f * Time.deltaTime);
    }

    protected override void OnExecuteStart()
    {
        startX = transform.position.x;
        Traveled = 0f;
        stopped = PlannedDistance <= .05f;
        rig.LimitTravel(startX, face, PlannedDistance);
        rig.JetBoost = stopped ? 0f : 4f;
        rig.ExtraLean = settings.leanDegrees;
        if (!stopped)
        {
            // 실행 첫 프레임부터 나아간다(속도는 다음 고정 틱부터 적용된다).
            controller.Velocity.x = face * 2f * PlannedDistance / duration;
            FencerMotion.Play(feedbackPlayer, settings.burstFeedback, rig.CoreWorld, face, controller);
        }
    }

    protected override void OnExecute(float t)
    {
        Traveled = Mathf.Abs(transform.position.x - startX);
        if (!stopped)
        {
            float remaining = PlannedDistance - Traveled;
            if (remaining <= .02f || !FencerMotion.CanContinue(controller, face, settings.ledgeLookAhead, settings.ledgeCheckDepth)) stopped = true;
            else
            {
                // 처음 빠르고 끝에서 느려지되(ease-out), 끝 속도가 0이 되어 거리를 못 채우는 일이 없게 하한을 둔다.
                float k = Mathf.Clamp01(t / duration);
                float peak = 2f * PlannedDistance / duration;
                controller.Velocity.x = face * Mathf.Max(peak * (1f - k), peak * .25f);
            }
        }
        if (stopped) controller.Velocity.x = 0f;
    }

    // 정한 거리에 닿으면 끝난다. 속도는 다음 고정 틱부터 적용되므로 실행 시간보다 조금 더 기다려 준다.
    protected override bool CanFinishExecute(float elapsed) => stopped || elapsed >= duration + .15f;

    private void HandleWallHit()
    {
        if (State != AbilityState.Execute || stopped) return;
        float push = controller.Velocity.x;
        if (Mathf.Abs(push) < .001f || (push > 0f ? 1 : -1) != face) return;
        stopped = true;
        controller.Velocity.x = 0f;
    }

    protected override void OnRecoverStart()
    {
        rig.JetBoost = 0f;
        rig.ClearTravelLimit();
    }

    protected override void OnRecover(float t)
    {
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 60f * Time.deltaTime);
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
