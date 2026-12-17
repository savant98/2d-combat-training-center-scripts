using System;
using System.Collections;
using UnityEngine;

// 검 기어 2단계. 필살은 다른 기술과 같이 준비 시작 시 지불한다.
// 투사체가 도약 무적과 발도 연출을 관리하므로 도중에 중단돼도 풀 반환 시 함께 정리된다.
public sealed class SwordWaveWeaponSO : WeaponBaseSO
{
    [Header("Wave")]
    [Tooltip("도약부터 발사 후 다단 타격까지 사용하는 풀 개체.")]
    [SerializeField] private SwordWave wavePrefab;
    [SerializeField] private LayerMask damageMask;

    [Header("도약과 공중 회전")]
    [Tooltip("도약 높이(칸). 일반 점프 최고 높이(약 3.3칸)보다 높다.")]
    [SerializeField, Min(0.5f)] private float leapHeight = 4f;
    [Tooltip("순간이동형 고속 도약 시간(초) — 이 동안 무적.")]
    [SerializeField, Min(0.04f)] private float leapTime = 0.06f;
    [Tooltip("도약 정점부터 검을 뽑기 시작하기까지의 시간(초).")]
    [SerializeField, Min(0f)] private float apexHang = .336f;
    [Tooltip("발도 시작부터 방출까지의 시간(초).")]
    [SerializeField, Min(0f)] private float slashLead = .124f;
    [Tooltip("방출 뒤 낙하하기까지의 시간(초). 낙하 중에도 회전이 이어진다.")]
    [SerializeField, Min(0f)] private float afterLaunchHold = .11f;

    [Header("발도와 방출")]
    [SerializeField] private SoundOptions spinSound;
    [SerializeField] private FeedbackDataSO drawFeedback;
    [SerializeField] private FeedbackDataSO launchImpactFeedback;
    [SerializeField] private float launchForward = 1.05f;
    [SerializeField] private float launchUp = .1f;
    [SerializeField, Range(0f, 80f)] private float launchAngle = 22f;

    public override int ResolveCost => 2;
    public SoundOptions SpinSound => spinSound;

    public SwordWave WavePrefab => wavePrefab;
    public FeedbackDataSO DrawFeedback => drawFeedback;
    public FeedbackDataSO LaunchImpactFeedback => launchImpactFeedback;
    public float LeapHeight => leapHeight;
    public float LeapTime => leapTime;
    public float ApexHang => apexHang;
    public float SlashLead => slashLead;
    public float AfterLaunchHold => afterLaunchHold;
    public float LaunchAngle => launchAngle;
    /// <summary>실행 단계 시작부터 마지막 회전 발도 순간까지(초).</summary>
    public float DrawTime => leapTime + apexHang;
    /// <summary>실행 단계 시작부터 검기가 나가는 순간까지(초).</summary>
    public float LaunchTime => leapTime + apexHang + slashLead;

    public override string PresentationWeaponName => "Sword";
    public override bool RecoverEndsAtIdle => true;

    // 준비 시작 프레임에 검기 풀을 채우고 Animator를 지연 없이 WeaponWindup 첫 프레임으로 동기화한다.
    public override void OnWindupStarted(CharacterController2D controller)
    {
        if (wavePrefab != null && WorldEntityPool.Instance != null) WorldEntityPool.Instance.Prewarm(wavePrefab);
        if (controller != null && controller.animator != null && controller.animator.isActiveAndEnabled)
        {
            controller.animator.SetInteger(weaponAnim, 1);
            controller.animator.Play("WeaponWindup", 0, 0f);
            controller.animator.Update(0f);
        }
    }

    public override IEnumerator WeaponUseSequence(CharacterController2D controller, Action forceRecover = null)
    {
        if (controller is not PlayerController player || player.Motor == null) yield break;
        var attack = player.AbilityManager.AttackAbility;
        int facing = player.Facing >= 0 ? 1 : -1;
        float start = Time.time;

        // ---- 도약(무적)
        // 검기 개체가 무적과 타격 판정, 회전 중 발도 섬광을 관리한다. 개체를 만들 수 없으면 기술을 바로 끝낸다.
        SwordWave wave = wavePrefab != null && WorldEntityPool.Instance != null
            ? WorldEntityPool.Instance.Spawn(wavePrefab, player.transform.position, Quaternion.identity)
            : null;
        if (wave == null)
        {
            Debug.LogWarning($"[SwordWave] 검기 개체를 만들 수 없어 기술을 건너뜁니다(wavePrefab {(wavePrefab != null ? wavePrefab.name : "없음")}).");
            // StartExecute가 이 코루틴을 시작하는 도중에 회수를 부르면 그 뒤 실행 상태 값이 회수를 덮어쓴다 — 한 프레임 뒤에 부른다.
            yield return null;
            forceRecover?.Invoke();
            yield break;
        }
        // 도약과 동시에 Execute 클립의 첫 프레임을 재생한다.
        if (player.animator != null && player.animator.isActiveAndEnabled)
        {
            player.animator.SetInteger(weaponAnim, 2);
            player.animator.Play("WeaponExecute", 0, 0f);
            player.animator.Update(0f);
        }

        wave.Initialize(player, WithSource(damageInfo, player));
        wave.BeginLeap(player);
        WeaponTraitFeedbackSO.Play(WeaponTraitCue.SwordWaveLeap, Feet(player));
        player.GravityOn = false;
        player.IgnoreExternalForces = true;
        var leap = new LeapRun(player, leapHeight, leapTime);
        Coroutine steps = attack.StartCoroutine(leap.FixedSteps());
        while (!leap.Done && Time.time - start < leapTime + 0.1f)
        {
            if (wave != null) wave.Hold();
            yield return null;
        }
        attack.StopCoroutine(steps);
        player.Velocity = Vector2.zero;
        wave.EndLeap(spinSound);
        float launchAt = LaunchTime;
        while (Time.time - start < launchAt)
        {
            player.Velocity = Vector2.zero;
            wave.HoldSpin(Time.time - start - leapTime, launchAt - leapTime);
            yield return null;
        }

        Vector2 center = player.transform.position;
        Vector2 front = center + new Vector2(facing * launchForward, launchUp);
        float radians = launchAngle * Mathf.Deg2Rad;
        Vector2 direction = new Vector2(facing * Mathf.Cos(radians), -Mathf.Sin(radians));
        var info = WithSource(damageInfo, player);
        info.popupGroup = NewPopupGroup();
        info.knockbackOrigin = center;
        info.knockbackFacing = facing;
        wave.Launch(front, facing, launchAngle, info, damageMask,
            (owner, point) => OnHitEnemy?.Invoke(owner, point));

        // 칼집 섬광은 검을 따라다니는 투사체가 그린다. 발도음과 사출음은 비행 시작과 같은 프레임에 낸다.
        if (drawFeedback != null) SoundManager.Instance?.PlaySound(drawFeedback.sound, center);
        if (launchImpactFeedback != null)
        {
            SoundManager.Instance?.PlaySound(launchImpactFeedback.sound, front);
            wave.BeginLaunchRecoil(launchImpactFeedback);
        }
        WeaponTraitFeedbackSO.Play(WeaponTraitCue.SwordWave, front, direction);

        while (Time.time - start < launchAt + afterLaunchHold)
        {
            player.Velocity = Vector2.zero;
            yield return null;
        }
        player.IgnoreExternalForces = false;
        forceRecover?.Invoke();
    }

    private static Vector2 Feet(PlayerController player)
    {
        var body = player.GetComponent<Collider2D>();
        return body != null && body.enabled ? new Vector2(body.bounds.center.x, body.bounds.min.y) : (Vector2)player.transform.position;
    }

    // 도약 한 번의 속도 제어. 목표 높이 = leapHeight × (1 - (1 - t/T)²)(처음 2h/T칸/초로 솟아 정점에서 멈춤).
    // 물리 틱마다(FixedUpdate 뒤) 다음 틱의 목표 높이까지 남은 거리로 Velocity.y를 정한다 — 한 프레임에 틱이 여러 번 돌아도 시간대로 오른다.
    // 실제 이동은 CharacterController2D.FixedUpdate → RaycastMotor2D.Move가 한다. 천장에 막혀 틱 두 번 동안 못 오르면 그 자리에서 끝낸다.
    private sealed class LeapRun
    {
        private const float StuckMove = 0.001f;
        private const int StuckTicks = 2;
        private readonly PlayerController player;
        private readonly float height, duration, startY;
        private float elapsed;

        public bool Done { get; private set; }

        public LeapRun(PlayerController player, float height, float duration)
        {
            this.player = player;
            this.height = height;
            this.duration = Mathf.Max(0.02f, duration);
            startY = player.transform.position.y;
            Apply();
        }

        private void Apply()
        {
            float dt = Mathf.Max(Time.fixedDeltaTime, 1e-4f);
            float next = Mathf.Min(elapsed + dt, duration);
            float u = next / duration;
            float target = startY + height * (1f - (1f - u) * (1f - u));
            player.Velocity = new Vector2(0f, Mathf.Max(0f, (target - player.transform.position.y) / dt));
        }

        public IEnumerator FixedSteps()
        {
            var wait = new WaitForFixedUpdate();
            int stuck = 0;
            while (!Done)
            {
                float before = player.transform.position.y;
                yield return wait;
                elapsed += Time.fixedDeltaTime;
                // 천장에 막히면 모터가 Velocity.y를 0으로 지우므로 속도가 아니라 실제로 오른 거리로 본다(틱마다 0.04칸 이상 오르는 곡선이다).
                bool rose = player.transform.position.y > before + StuckMove;
                stuck = rose ? 0 : stuck + 1;
                if (elapsed >= duration - 1e-4f || stuck >= StuckTicks)
                {
                    Done = true;
                    player.Velocity = Vector2.zero;
                    yield break;
                }
                Apply();
            }
        }
    }
}
