using System;
using System.Collections;
using UnityEngine;

// 돌진 베기(칼 Gear 1단계, 2026-12-17 B2 즉발 리메이크).
// - 준비(0.1초)가 끝나면 보던 방향으로 9칸을 135칸/초(1/15초)로 직선 돌진한다(CharacterController2D.Velocity → FixedUpdate → RaycastMotor2D.Move 단일 경로).
// - 돌진 시작 순간 강한 수평 진동·화면 Flash(executeFeedback) + 방향성 소닉 충격파(launchVfxFeedback)를 재생하고,
//   돌진 통과와 동시에 지나치는 적에게 즉시 1타를 넣고 기존 1/15초 간격으로 4타를 완결한다(납도 지연 제거).
// - 도착 순간 이동 거리가 충분하면 브레이크 링(arriveVfxFeedback)을 재생하고 회수(납도 자세)로 넘어간다.
[CreateAssetMenu(menuName = "Weapon/SwordDash")]
public class SwordDashWeaponSO : WeaponBaseSO
{
    [Header("Dash")]
    [Tooltip("보던 방향으로 나아가는 거리(칸). 대시(4.5칸)의 2배다.")]
    [SerializeField, Min(0.1f)] private float dashDistance = 9f;
    [Tooltip("나아가는 속도(칸/초). 9칸을 1/15초에 지나간다.")]
    [SerializeField, Min(1f)] private float dashSpeed = 135f;

    [Header("Slash")]
    [Tooltip("지나간 길의 궤적·직선 레일·번개·정제 3선 검격과 실시간 즉발 판정(4타).")]
    [SerializeField] private SwordDashSlash slashPrefab;
    [Tooltip("돌진 시작 순간 보던 방향으로 재생하는 발진 충격파·소닉 콘·역분사 스파크 VFX.")]
    [SerializeField] private FeedbackDataSO launchVfxFeedback;
    [Tooltip("돌진 도착 순간 보던 방향으로 재생하는 도착 브레이크 링 VFX 및 잔여 충격.")]
    [SerializeField] private FeedbackDataSO arriveVfxFeedback;
    [Tooltip("지나온 길이 처음 베이는 순간 한 번 재생한다.")]
    [SerializeField] private FeedbackDataSO cutFeedback;
    [Tooltip("적이 맞을 때마다 그 자리에서 재생한다(1~3타).")]
    [SerializeField] private FeedbackDataSO hitFeedback;
    [Tooltip("마지막 타격(4타 마무리)에 재생한다. 비우면 hitFeedback.")]
    [SerializeField] private FeedbackDataSO finalHitFeedback;
    [Tooltip("납도 소리(cutDelay > 0일 때만 사용).")]
    [SerializeField] private FeedbackDataSO sheatheFeedback;

    public float DashDistance => dashDistance;
    public float DashSpeed => dashSpeed;
    public SwordDashSlash SlashPrefab => slashPrefab;
    public FeedbackDataSO LaunchVfxFeedback => launchVfxFeedback;
    public FeedbackDataSO ArriveVfxFeedback => arriveVfxFeedback;

    public override string PresentationWeaponName => "Sword";
    public override bool RecoverEndsAtIdle => true;

    public override IEnumerator WeaponUseSequence(CharacterController2D controller, Action forceRecover = null)
    {
        PlayerController player = controller as PlayerController;
        if (player == null || slashPrefab == null || WorldEntityPool.Instance == null)
            yield break;
        PlayerWeaponAbility attack = player.AbilityManager.AttackAbility;

        int facing = controller.Facing >= 0 ? 1 : -1;
        Quaternion dirRot = Quaternion.Euler(0f, 0f, facing < 0 ? 180f : 0f);
        Vector3 start = controller.transform.position;

        if (launchVfxFeedback != null && FeedbackPlayer.Instance != null)
            FeedbackPlayer.Instance.PlayExact(launchVfxFeedback, start, dirRot, controller);

        SwordDashSlash slash = WorldEntityPool.Instance.Spawn(slashPrefab, start, Quaternion.identity);
        slash.SetHit(hitFeedback, finalHitFeedback, sheatheFeedback, cutFeedback, (owner, point) => OnHitEnemy?.Invoke(owner, point));
        var info = WithSource(damageInfo, controller);
        info.popupGroup = NewPopupGroup();
        slash.Initialize(controller, info);
        slash.Begin(facing, dashDistance, dashSpeed);

        var run = new DashRun(controller, facing, start.x, dashDistance, dashSpeed, slash);
        controller.IgnoreExternalForces = true;
        Coroutine steps = attack.StartCoroutine(run.FixedSteps());
        while (!run.Done && attack.AttackPhase == AbilityState.Execute)
        {
            run.Apply();
            slash.Track(controller.transform.position);
            yield return null;
        }
        attack.StopCoroutine(steps);
        controller.Velocity = Vector2.zero;
        controller.IgnoreExternalForces = false;
        Vector3 endPos = controller.transform.position;
        slash.Finish(endPos);

        if (arriveVfxFeedback != null && FeedbackPlayer.Instance != null && Mathf.Abs(endPos.x - start.x) >= 1.5f)
            FeedbackPlayer.Instance.PlayExact(arriveVfxFeedback, endPos, dirRot, controller);

        forceRecover?.Invoke();
    }

    private sealed class DashRun
    {
        private const float Arrived = 0.0005f;
        private const float StuckMove = 0.001f;
        private const int StuckTicks = 3;

        private readonly CharacterController2D controller;
        private readonly int facing;
        private readonly float startX, distance, speed;
        private readonly SwordDashSlash slash;

        public bool Done { get; private set; }

        public DashRun(CharacterController2D controller, int facing, float startX, float distance, float speed, SwordDashSlash slash)
        {
            this.controller = controller;
            this.facing = facing;
            this.startX = startX;
            this.distance = distance;
            this.speed = speed;
            this.slash = slash;
        }

        public void Apply()
        {
            if (Done) return;
            float remaining = distance - (controller.transform.position.x - startX) * facing;
            if (remaining <= Arrived)
            {
                Done = true;
                controller.Velocity = Vector2.zero;
                return;
            }
            controller.Velocity = new Vector2(facing * Mathf.Min(speed, remaining / Time.fixedDeltaTime), 0f);
        }

        public IEnumerator FixedSteps()
        {
            var wait = new WaitForFixedUpdate();
            float lastX = controller.transform.position.x;
            int stuck = 0;
            while (!Done)
            {
                yield return wait;
                Vector3 pos = controller.transform.position;
                if (slash != null) slash.Track(pos);
                float x = pos.x;
                stuck = Mathf.Abs(x - lastX) < StuckMove ? stuck + 1 : 0;
                lastX = x;
                if (stuck >= StuckTicks)
                {
                    Done = true;
                    controller.Velocity = Vector2.zero;
                    yield break;
                }
                Apply();
            }
        }
    }
}
