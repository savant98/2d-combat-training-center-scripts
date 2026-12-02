using UnityEngine;

// Fencer 백스텝.
// 준비: 플레이어를 바라본 채 칼끝을 앞으로 겨눈다(작은 검은 계속 돈다).
// 실행: 앞쪽(플레이어 쪽)으로 역추진을 내뿜으며 뒤로 빠르게 미끄러진다. 처음 빠르고 끝에서 느려진다(ease-out).
//       뒤쪽 벽·발판 끝은 시작할 때 재서 그 앞까지만 움직이고, 움직이는 중에도 발판 끝·벽(모터 OnWallHit)에 닿으면 멈춘다.
// 회수: 기울기와 자세를 푼다. 공격 판정은 없다. 준비부터 회수까지 넉백을 무시한다.
public sealed class FencerBackstepAbility : AiAbility
{
    [SerializeField] private FencerRig rig;

    private FencerBackstepDataSO settings;
    private FencerComboRunner combo;
    private int face;
    private float startX;
    private bool stopped, wallSubscribed;

    public float PlannedDistance { get; private set; }
    public float Traveled { get; private set; }
    public bool Stopped => stopped;
    public override bool IsBodyAttackActive => false;

    private void Awake()
    {
        settings = (FencerBackstepDataSO)data;
        if (rig == null) rig = GetComponent<FencerRig>();
        combo = GetComponent<FencerComboRunner>();
    }

    private void OnDisable() => Cleanup();
    private void OnDestroy() => SetWallSubscription(false);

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
        rig.BladeTarget = settings.guardAngle;
        stopped = false;
        Traveled = 0f;
        var box = GetComponent<BoxCollider2D>();
        float halfWidth = box != null ? box.size.x * .5f : .5f;
        PlannedDistance = FencerMotion.ClearDistance(controller, -face, settings.distance, transform.position, halfWidth,
            settings.wallMargin, settings.floorProbeStep, settings.ledgeCheckDepth, out _, out _);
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
        rig.LimitTravel(startX, -face, PlannedDistance);
        rig.JetBoost = 3f;
        rig.ExtraLean = settings.leanDegrees;
        // 역추진은 앞(플레이어 쪽)으로 내뿜는다. 효과는 오른쪽 기준이라 바라보는 방향 그대로 재생한다.
        FencerMotion.Play(feedbackPlayer, settings.burstFeedback, rig.CoreWorld, face, controller);
    }

    protected override void OnExecute(float t)
    {
        Traveled = Mathf.Abs(transform.position.x - startX);
        int back = -face;
        if (!stopped)
        {
            float remaining = PlannedDistance - Traveled;
            if (remaining <= .02f || !FencerMotion.CanContinue(controller, back, settings.ledgeLookAhead, settings.ledgeCheckDepth)) stopped = true;
            else
            {
                // 처음 빠르고 끝에서 느려지되(ease-out), 끝 속도가 0이 되어 거리를 못 채우는 일이 없게 하한을 둔다.
                float duration = Mathf.Max(.05f, data.executeTime);
                float k = Mathf.Clamp01(t / duration);
                float peak = 2f * PlannedDistance / duration;
                float speed = Mathf.Max(peak * (1f - k), peak * .25f);
                // 지금 정한 속도는 다음 프레임까지 유지되므로 그 사이 계획한 거리를 넘지 않게 줄인다.
                speed = Mathf.Min(speed, remaining / Mathf.Max(Time.deltaTime, Time.fixedDeltaTime));
                controller.Velocity.x = back * speed;
            }
        }
        if (stopped) controller.Velocity.x = 0f;
    }

    // 계획한 거리에 닿으면 끝난다. 속도는 다음 고정 틱부터 적용되므로 실행 시간보다 조금 더 기다려 준다.
    protected override bool CanFinishExecute(float elapsed) => stopped || elapsed >= data.executeTime + .15f;

    private void HandleWallHit()
    {
        if (State != AbilityState.Execute || stopped) return;
        float push = controller.Velocity.x;
        if (Mathf.Abs(push) < .001f || (push > 0f ? 1 : -1) != -face) return;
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
        float k = Mathf.Clamp01(t / Mathf.Max(.01f, data.recoverTime));
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 40f * Time.deltaTime);
        rig.ExtraLean = settings.leanDegrees * (1f - k);
        if (k >= .4f) rig.BladeTarget = 0f;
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
