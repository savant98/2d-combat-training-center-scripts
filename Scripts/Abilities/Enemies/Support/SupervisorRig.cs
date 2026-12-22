using UnityEngine;

// 보스 Supervisor(감독관) 기계 외형 구동(2026-12-20, 시안 3차 승인 외형 → 인게임).
// - 칼날 체인톱: 둘레를 도는 체인 그림(이빨 한 칸 = 프레임 K장)을 넘기고, 노즈 스프로킷을 체인 속도에 맞춰 돌린다(이빨 한 칸 = 180도).
//   왼쪽 칼날은 체인 노드를 좌우 반전해 오른쪽과 거울로 돈다(노즈 회전 방향도 반대).
// - 연결 사슬(EnemyChainDrive)의 속도를 함께 정한다. 사용자 r2 검수: 체인 속도는 Animation(인게임)에서 정한다.
//   대기 → 준비(빨라짐) → 실행(가장 빠름) → 회수(느려짐), 브레이크 중에는 멈춘다(기계가 서 버린 느낌). 속도는 부드럽게 따라간다.
// - 패턴 Clip은 그룹(Core·LeftLeg·RightLeg) 위치·회전만 움직인다. 이 컴포넌트는 그림 노드의 Sprite·회전만 쓴다(Scale 변형 없음).
// - 날개 로켓 추진기(2026-12-21 적 검수 1차 — 지그재그 날개 파랑 Trail 대체): 지금 패턴이 IEnemyThrusterFlight면 그 세기로 분사하고,
//   노즐은 적의 속도 반대쪽(느리면 아래)으로 돈다. 브레이크 중·다른 패턴에서는 끄고 아래를 향한다.
//   2026-12-22 적 검수 2차("몸체에 종속돼 어색 — 기존 Trail처럼 궤도에 따라 보이게, 더 굵고 자연스러운 Trail"): 노즐 끝의 화염 Trail
//   (thrusterTrails — 월드에 남아 날아간 길을 따라 보인다)을 같은 세기로 남기고 굵기를 바꾼다. 몸에 붙은 입자 불꽃은 짧은 노즐 불꽃이다.
// - 전용 연출(등장 SupervisorSpawnIntro 등)은 SetPresentation으로 체인 속도·추진기를 잠시 정하고, 끝나면 ClearPresentation으로 돌려준다.
//   연출 중에는 패턴·브레이크 상태보다 연출 값을 따른다(속도는 똑같이 부드럽게 따라간다).
// - 파괴 연출(SupervisorDeathPose)이 죽는 순간의 자세를 찾도록 켜진 Rig를 모아 둔다(FindDying — 2026-12-21 적 검수 1차 SV-death).
// - 돌진 바람(2026-12-22 적 검수 2차 "돌진 방향으로 주황색 바람을 가르는 효과"): windAbilities(전방 돌진) 실행 단계에서 움직이는 동안
//   몸 앞 압축 공기 원뿔(발광 ∝ 세기)과 뒤로 흐르는 바람 줄기(방출량 ∝ 세기)를 켠다. 세기 = 수평 속도 / windSpeedForFull(Pioneer 드릴 바람과 같은 방식).
//   출발하는 순간 출발 바람(월드에 남는 입자)을 한 번 터뜨리고 원뿔을 잠깐 더 밝힌다. 바람 부품은 FacingObject 아래라 진행 방향을 따라 뒤집힌다.
// - 실행 순서 250: Animator 뒤, 연결 사슬(260)·대비 선(300) 앞.
[DefaultExecutionOrder(250)]
[DisallowMultipleComponent]
public sealed class SupervisorRig : MonoBehaviour
{
    [Header("Parts")]
    [SerializeField] private EnemyController controller;
    [SerializeField] private EnemyChainDrive chainDrive;
    [Tooltip("칼날마다 체인 발광 Renderer")]
    [SerializeField] private SpriteRenderer[] chains = System.Array.Empty<SpriteRenderer>();
    [Tooltip("칼날마다 체인 실루엣 Renderer(chains와 같은 순서)")]
    [SerializeField] private SpriteRenderer[] chainSilhouettes = System.Array.Empty<SpriteRenderer>();
    [Tooltip("체인 발광 프레임(이빨 한 칸을 나눈 순서)")]
    [SerializeField] private Sprite[] chainFrames = System.Array.Empty<Sprite>();
    [Tooltip("체인 실루엣 프레임(chainFrames와 같은 순서)")]
    [SerializeField] private Sprite[] chainSilhouetteFrames = System.Array.Empty<Sprite>();
    [Tooltip("노즈 스프로킷(칼날 끝 둘씩)")]
    [SerializeField] private Transform[] noses = System.Array.Empty<Transform>();
    [Tooltip("노즈마다 회전 방향(+1 반시계, -1 시계 — 체인이 도는 방향)")]
    [SerializeField] private float[] noseSigns = System.Array.Empty<float>();

    [Header("Speed (칼날 체인 이빨/초 · 연결 사슬 롤러/초)")]
    [SerializeField] private Vector2 idle = new(4f, 10f);
    [SerializeField] private Vector2 windup = new(10f, 20f);
    [SerializeField] private Vector2 execute = new(14f, 30f);
    [SerializeField] private Vector2 recover = new(6f, 14f);
    [Tooltip("브레이크 중(멈춤)")]
    [SerializeField] private Vector2 broken = Vector2.zero;
    [Tooltip("목표 속도를 따라가는 빠르기(1/초)")]
    [SerializeField, Min(.1f)] private float response = 5f;
    [Tooltip("노즈 스프로킷이 체인 이빨 한 칸에 도는 각도(도)")]
    [SerializeField] private float noseDegreesPerTooth = 180f;

    [Header("Thrusters")]
    [Tooltip("칼날 허브의 로켓 추진기(왼쪽·오른쪽)")]
    [SerializeField] private RocketExhaust[] thrusters = System.Array.Empty<RocketExhaust>();
    [Tooltip("이 속도(칸/초) 아래면 분사 방향 = 쉬는 방향")]
    [SerializeField, Min(0f)] private float thrustAimSpeed = 1.5f;
    [Tooltip("분사가 없거나 느릴 때 노즐이 향하는 방향(월드)")]
    [SerializeField] private Vector2 restDirection = Vector2.down;
    [Tooltip("노즐 끝 화염 Trail(월드에 남아 날아간 길을 따라 보인다). 추진기 세기에 맞춰 남기고 굵기를 바꾼다")]
    [SerializeField] private TrailRenderer[] thrusterTrails = System.Array.Empty<TrailRenderer>();
    [Tooltip("thrusterTrails마다 세기 1일 때 굵기(칸)")]
    [SerializeField] private float[] thrusterTrailWidths = System.Array.Empty<float>();
    [Tooltip("추진기 세기가 이 값보다 셀 때 Trail을 남긴다")]
    [SerializeField, Min(0f)] private float thrusterTrailCutoff = .08f;
    [Tooltip("굵기 배율 = 이 값 + (1 - 이 값) × 세기(약한 분사는 가늘게)")]
    [SerializeField, Range(0f, 1f)] private float thrusterTrailMinWidth = .55f;
    [Tooltip("세기 1보다 셀 때(급강하) 굵기 최대 배율")]
    [SerializeField, Min(1f)] private float thrusterTrailMaxBoost = 1.2f;
    [Tooltip("굵기가 세기를 따라가는 빠르기(1/초) — Trail 전체 굵기가 한꺼번에 바뀌므로 부드럽게")]
    [SerializeField, Min(.1f)] private float thrusterTrailResponse = 8f;

    [Header("Dash Wind (전방 돌진 바람 가르기)")]
    [Tooltip("이 패턴의 실행 단계에서 움직이는 동안 바람을 낸다(전방 돌진)")]
    [SerializeField] private AiAbility[] windAbilities = System.Array.Empty<AiAbility>();
    [Tooltip("몸 앞을 감싸는 압축 공기 원뿔(발광 세기 ∝ 바람 세기)")]
    [SerializeField] private SpriteRenderer[] windCones = System.Array.Empty<SpriteRenderer>();
    [Tooltip("앞에서 갈라져 몸을 따라 뒤로 흐르는 바람 줄기(방출량 ∝ 바람 세기)")]
    [SerializeField] private ParticleSystem[] windStreams = System.Array.Empty<ParticleSystem>();
    [Tooltip("출발하는 순간 한 번 터지는 바람(월드에 남는다)")]
    [SerializeField] private ParticleSystem[] windBursts = System.Array.Empty<ParticleSystem>();
    [SerializeField, Min(0f)] private float windStreamRate = 150f;
    [SerializeField, Min(0f)] private float windConeIntensity = 1.8f;
    [Tooltip("이 수평 속도(칸/초)에서 바람이 가장 세다")]
    [SerializeField, Min(.1f)] private float windSpeedForFull = 30f;
    [Tooltip("바람이 생기는 최소 수평 속도(칸/초)")]
    [SerializeField, Min(0f)] private float windMinSpeed = 2f;
    [Tooltip("바람 세기가 목표를 따라가는 빠르기(1/초)")]
    [SerializeField, Min(.1f)] private float windResponse = 14f;
    [Tooltip("출발 순간 원뿔이 잠깐 더 밝아지는 배율")]
    [SerializeField, Min(1f)] private float windKick = 1.6f;
    [Tooltip("출발 순간 밝기가 원래대로 돌아오는 시간(초)")]
    [SerializeField, Min(.01f)] private float windKickTime = .15f;

    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private ParticleSystem.EmissionModule[] windEmission;
    private MaterialPropertyBlock windBlock;
    private float windLevel;
    private bool windActive;
    private float windKickAge = float.MaxValue;
    private float trailLevel;

    private Vector2 current;
    private float phase;
    private int shownFrame = -1;
    private bool presenting;
    private Vector2 presentationSpeed;
    private float presentationThrust;
    private Vector2 presentationDirection = Vector2.down;

    public float ChainSpeed => current.x;
    public float BeltSpeed => current.y;
    public int Frame => shownFrame;
    public float ThrustLevel { get; private set; }
    public Vector2 ThrustDirection { get; private set; } = Vector2.down;
    public System.Collections.Generic.IReadOnlyList<RocketExhaust> Thrusters => thrusters;
    public bool IsPresenting => presenting;
    public Vector2 IdleSpeed => idle;
    /// <summary>돌진 바람 세기(0~1).</summary>
    public float WindLevel => windLevel;
    /// <summary>바람을 내는 패턴이 지금 실행 중이고 움직이는지.</summary>
    public bool IsWindActive => windActive;
    public System.Collections.Generic.IReadOnlyList<SpriteRenderer> WindCones => windCones;
    public System.Collections.Generic.IReadOnlyList<ParticleSystem> WindStreams => windStreams;
    public System.Collections.Generic.IReadOnlyList<ParticleSystem> WindBursts => windBursts;
    public System.Collections.Generic.IReadOnlyList<TrailRenderer> ThrusterTrails => thrusterTrails;
    /// <summary>화염 Trail 굵기가 따라가는 추진기 세기(부드럽게).</summary>
    public float ThrusterTrailLevel => trailLevel;

    // 켜진 Rig(파괴 효과가 죽는 순간의 자세를 찾는다).
    private static readonly System.Collections.Generic.List<SupervisorRig> alive = new();

    /// <summary>체력 HitBox가 point(파괴 효과가 켜진 자리)에 있고 체력이 0인 Rig. 없으면 null.</summary>
    public static SupervisorRig FindDying(Vector3 point)
    {
        foreach (var rig in alive)
        {
            var health = rig != null && rig.controller != null ? rig.controller.Health : null;
            if (health == null || health.currentHP > 0f) continue;
            if (((Vector2)(health.transform.position - point)).sqrMagnitude < .0004f) return rig;   // 0.02칸 안
        }
        return null;
    }

    private void Awake()
    {
        if (windStreams == null) windStreams = System.Array.Empty<ParticleSystem>();
        windEmission = new ParticleSystem.EmissionModule[windStreams.Length];
        for (int i = 0; i < windStreams.Length; i++)
            if (windStreams[i] != null) windEmission[i] = windStreams[i].emission;
        windBlock = new MaterialPropertyBlock();
    }

    private void OnEnable()
    {
        current = idle;
        shownFrame = -1;
        presenting = false;
        if (!alive.Contains(this)) alive.Add(this);
        ResetWind();
        ClearThrusterTrails();
    }

    private void OnDisable()
    {
        alive.Remove(this);
        ResetWind();
        ClearThrusterTrails();
    }

    // 화염 Trail을 끄고 남은 길을 지운다(풀에서 다시 꺼낼 때 지난 자리와 이어지지 않게).
    private void ClearThrusterTrails()
    {
        trailLevel = 0f;
        foreach (var trail in thrusterTrails)
        {
            if (trail == null) continue;
            trail.emitting = false;
            trail.Clear();
        }
    }

    // 바람을 끄고 남은 입자를 지운다(풀에서 다시 꺼낼 때 지난 돌진의 바람이 남지 않게).
    private void ResetWind()
    {
        windLevel = 0f;
        windActive = false;
        windKickAge = float.MaxValue;
        ApplyWind();
        foreach (var stream in windStreams)
            if (stream != null) stream.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        foreach (var burst in windBursts)
            if (burst != null) burst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    /// <summary>전용 연출이 체인 속도(칼날 체인 이빨/초 · 연결 사슬 롤러/초)와 추진기 세기·분사 방향(월드)을 정한다.</summary>
    public void SetPresentation(Vector2 speed, float thrust, Vector2 thrustDirection)
    {
        presenting = true;
        presentationSpeed = speed;
        presentationThrust = Mathf.Max(0f, thrust);
        if (thrustDirection.sqrMagnitude > 1e-6f) presentationDirection = thrustDirection.normalized;
    }

    /// <summary>연출 값을 놓는다. 이후 속도·추진기는 다시 패턴·브레이크 상태를 따른다.</summary>
    public void ClearPresentation() => presenting = false;

    /// <summary>추진기를 한 번 세게 점화했다가 hold로 가라앉힌다(착지 순간 등).</summary>
    public void KickThrusters(float kick, float hold)
    {
        foreach (var thruster in thrusters)
            if (thruster != null) thruster.Ignite(kick, hold);
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        Vector2 target = Target();
        current = Vector2.Lerp(current, target, 1f - Mathf.Exp(-response * dt));
        phase = Mathf.Repeat(phase + current.x * dt, 2f);

        int frames = chainFrames.Length;
        if (frames > 0)
        {
            int frame = Mathf.FloorToInt(phase * frames) % frames;
            if (frame != shownFrame)
            {
                shownFrame = frame;
                for (int i = 0; i < chains.Length; i++)
                    if (chains[i] != null) chains[i].sprite = chainFrames[frame];
                if (chainSilhouetteFrames.Length == frames)
                    for (int i = 0; i < chainSilhouettes.Length; i++)
                        if (chainSilhouettes[i] != null) chainSilhouettes[i].sprite = chainSilhouetteFrames[frame];
            }
        }
        for (int i = 0; i < noses.Length; i++)
            if (noses[i] != null)
                noses[i].localRotation = Quaternion.Euler(0f, 0f, (i < noseSigns.Length ? noseSigns[i] : -1f) * phase * noseDegreesPerTooth);
        if (chainDrive != null) chainDrive.Speed = current.y;
        UpdateThrusters();
        UpdateWind(dt);
    }

    // ===================== 돌진 바람
    private void UpdateWind(float dt)
    {
        float target = WindTarget(out bool active);
        if (active && !windActive)
        {
            // 출발 순간: 공기는 곧바로 갈린다(세기를 바로 목표로) + 원뿔을 잠깐 더 밝히고 출발 바람을 터뜨린다.
            windLevel = Mathf.Max(windLevel, target);
            windKickAge = 0f;
            foreach (var burst in windBursts)
            {
                if (burst == null) continue;
                burst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                burst.Play(true);
            }
        }
        windActive = active;
        windLevel = Mathf.Lerp(windLevel, target, 1f - Mathf.Exp(-windResponse * dt));
        if (windLevel < .005f && target <= 0f) windLevel = 0f;
        if (windKickAge < float.MaxValue) windKickAge += dt;
        ApplyWind();
    }

    private float WindTarget(out bool active)
    {
        active = false;
        if (presenting || windAbilities.Length == 0 || controller == null || controller.IsKnockedDown || controller.Brain == null) return 0f;
        var ability = controller.Brain.current;
        if (ability == null || !ability.IsRunning || ability.State != AbilityState.Execute || System.Array.IndexOf(windAbilities, ability) < 0) return 0f;
        float vx = Mathf.Abs(controller.Velocity.x);
        if (vx <= windMinSpeed) return 0f;
        active = true;
        return Mathf.Clamp01(vx / windSpeedForFull);
    }

    private void ApplyWind()
    {
        if (windEmission != null)
            for (int i = 0; i < windEmission.Length; i++)
            {
                if (windStreams[i] == null) continue;
                float rate = windLevel > .05f ? windStreamRate * windLevel : 0f;
                windEmission[i].rateOverTimeMultiplier = rate;
                if (rate > 0f && !windStreams[i].isPlaying) windStreams[i].Play(false);
            }
        float kick = windKickAge < windKickTime ? Mathf.Lerp(windKick, 1f, windKickAge / windKickTime) : 1f;
        float t = Time.time;
        for (int i = 0; i < windCones.Length; i++)
        {
            var cone = windCones[i];
            if (cone == null) continue;
            bool on = windLevel > .03f;
            if (cone.enabled != on) cone.enabled = on;
            if (!on || windBlock == null) continue;
            float flicker = .85f + .1f * Mathf.Sin(t * 43f + i * 2.1f) + .05f * Mathf.Sin(t * 79f + i);
            cone.GetPropertyBlock(windBlock);
            windBlock.SetFloat(IntensityId, windConeIntensity * windLevel * flicker * kick);
            cone.SetPropertyBlock(windBlock);
        }
    }

    private void UpdateThrusters()
    {
        if (thrusters.Length == 0) return;
        float level = 0f;
        Vector2 direction = restDirection;
        if (presenting)
        {
            level = presentationThrust;
            direction = presentationDirection;
        }
        else if (controller != null && !controller.IsKnockedDown && controller.Brain != null && controller.Brain.current is IEnemyThrusterFlight flight)
            level = Mathf.Max(0f, flight.ThrusterLevel);
        if (level > 0f && !presenting)
        {
            Vector2 velocity = controller.Velocity;
            float speed = velocity.magnitude;
            if (speed > thrustAimSpeed) direction = -velocity / speed;
        }
        ThrustLevel = level;
        ThrustDirection = direction;
        foreach (var thruster in thrusters)
        {
            if (thruster == null) continue;
            thruster.SetDirection(direction);
            thruster.SetThrottle(level);
        }
        UpdateThrusterTrails(level);
    }

    // 화염 Trail: 세기가 cutoff보다 세면 남기고(월드에 남아 지나간 길을 따라 사라진다), 굵기는 부드럽게 따라간 세기로.
    private void UpdateThrusterTrails(float level)
    {
        if (thrusterTrails.Length == 0) return;
        trailLevel = Mathf.Lerp(trailLevel, level, 1f - Mathf.Exp(-thrusterTrailResponse * Time.deltaTime));
        bool on = level > thrusterTrailCutoff;
        float k = Mathf.Min(thrusterTrailMaxBoost, thrusterTrailMinWidth + (1f - thrusterTrailMinWidth) * trailLevel);
        for (int i = 0; i < thrusterTrails.Length; i++)
        {
            var trail = thrusterTrails[i];
            if (trail == null) continue;
            if (trail.emitting != on) trail.emitting = on;
            if (i < thrusterTrailWidths.Length) trail.widthMultiplier = thrusterTrailWidths[i] * k;
        }
    }

    private Vector2 Target()
    {
        if (presenting) return presentationSpeed;
        if (controller == null) return idle;
        if (controller.IsKnockedDown) return broken;
        var ability = controller.Brain != null ? controller.Brain.current : null;
        if (ability == null) return idle;
        return ability.State switch
        {
            AbilityState.Windup => windup,
            AbilityState.Execute => execute,
            AbilityState.Recover => recover,
            _ => idle,
        };
    }
}
