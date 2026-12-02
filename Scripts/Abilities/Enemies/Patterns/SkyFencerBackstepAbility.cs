using UnityEngine;

// SkyFencer 공중 백스텝.
// 준비: 플레이어를 바라본 채 칼끝을 앞으로 겨눈다. 물러날 경로를 정한다 — 뒤 위(riseAngle) 대각선을 몸 쓸기로 지형 앞까지 줄이고,
//       천장에 막혀 flatFallbackRatio보다 짧아지면 수평 경로와 비교해 더 긴 쪽을 쓴다.
// 실행: 앞쪽(플레이어 쪽)으로 역추진을 내뿜고 로터를 세게 돌리며 기수를 들어(뒤로 젖힘) 빠르게 물러난다. 처음 빠르고 끝에서 느려진다(ease-out).
//       정한 거리는 FencerRig.LimitTravel2D가 지키고, 벽(모터 OnWallHit)·바닥·천장에 막혀 나아가지 못하면 멈춘다.
// 회수: 기울기와 자세를 푼다. 공격 판정은 없다. 준비부터 회수까지 넉백을 무시한다.
public sealed class SkyFencerBackstepAbility : AiAbility
{
    [SerializeField] private FencerRig rig;

    private SkyFencerBackstepDataSO settings;
    private FencerComboRunner combo;
    private int face;
    private float stall;
    private Vector2 startPosition, direction = Vector2.left;
    private bool stopped, wallSubscribed;

    public float PlannedDistance { get; private set; }
    public float Traveled { get; private set; }
    public Vector2 Direction => direction;
    public bool Stopped => stopped;
    public override bool IsBodyAttackActive => false;

    private void Awake()
    {
        settings = (SkyFencerBackstepDataSO)data;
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
        stall = 0f;
        direction = SkyFencerFlight.FromElevation(-face, settings.riseAngle);
        PlannedDistance = SkyFencerFlight.ClearBody(controller, transform.position, direction, settings.distance, settings.wallMargin, out _);
        if (PlannedDistance < settings.distance * settings.flatFallbackRatio)
        {
            var flat = new Vector2(-face, 0f);
            float flatDistance = SkyFencerFlight.ClearBody(controller, transform.position, flat, settings.distance, settings.wallMargin, out _);
            if (flatDistance > PlannedDistance + .3f)
            {
                direction = flat;
                PlannedDistance = flatDistance;
            }
        }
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
        rig.JetBoost = 3f;
        rig.ExtraLean = settings.leanDegrees;
        // 역추진은 앞(플레이어 쪽)으로 내뿜는다. 효과는 오른쪽 기준이라 바라보는 방향 그대로 재생한다.
        FencerMotion.Play(feedbackPlayer, settings.burstFeedback, rig.CoreWorld, face, controller);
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
                float duration = Mathf.Max(.05f, data.executeTime);
                float k = Mathf.Clamp01(t / duration);
                float peak = 2f * PlannedDistance / duration;
                float speed = Mathf.Max(peak * (1f - k), peak * .25f);
                // 지금 정한 속도는 다음 프레임까지 유지되므로 그 사이 계획한 거리를 넘지 않게 줄인다.
                speed = Mathf.Min(speed, remaining / Mathf.Max(Time.deltaTime, Time.fixedDeltaTime));
                controller.Velocity = direction * speed;
            }
        }
        if (stopped) controller.Velocity = Vector2.zero;
    }

    // 계획한 거리에 닿으면 끝난다. 속도는 다음 고정 틱부터 적용되므로 실행 시간보다 조금 더 기다려 준다.
    protected override bool CanFinishExecute(float elapsed) => stopped || elapsed >= data.executeTime + .15f;

    private void HandleWallHit()
    {
        if (State != AbilityState.Execute || stopped) return;
        float push = controller.Velocity.x;
        if (Mathf.Abs(push) < .001f || (push > 0f ? 1 : -1) != -face) return;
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
        float k = Mathf.Clamp01(t / Mathf.Max(.01f, data.recoverTime));
        controller.Velocity = Vector2.MoveTowards(controller.Velocity, Vector2.zero, 40f * Time.deltaTime);
        rig.ExtraLean = settings.leanDegrees * (1f - k);
        if (k >= .4f) rig.BladeTarget = rig.RestBladeAngle;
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
