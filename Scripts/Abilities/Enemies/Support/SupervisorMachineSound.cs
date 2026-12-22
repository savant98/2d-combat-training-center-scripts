using UnityEngine;

// 보스 Supervisor(감독관) 기계 소리(2026-12-21 적 검수 1차 SV-zigzag·SV-approach).
// - 비행 반복음: 엔진(제트 엔진 굉음)과 기어 회전 소리를 SupervisorRig.ThrustLevel(지그재그 비행의 추진기 세기, 전용 등장 하강 연출 값)에 맞춰 배경에 깐다.
//   보이는 추진기 불꽃을 따르므로 세기가 0이면(브레이크·다른 패턴) 줄여서 끈다. 엔진 음높이는 세기·비행 속도로, 기어 음높이는 연결 사슬 속도로 조금 오른다.
// - 체인톱 반복음(2026-12-22 적 검수 2차 "체인톱 소리는 공격 판정이 있을 때만"): 칼날 공격 판정(sawJudgments — 다리 TouchDamage)이
//   하나라도 켜져 피해를 줄 수 있는 동안만 낸다(접근 베기·공중 내려찍기 뒤 칼날 휘두르기 모두 Clip이 판정을 켜는 구간).
//   켜지면 회전이 오르고(음높이 sawStartPitch → 1, sawRevUpTime초), 꺼지거나 끊기면(브레이크·순간이동 중 접촉 피해 끔·사망) sawStopFade초 만에
//   회전이 내려가며(sawEndPitch) 사라진다.
// - 돌진 반복음(2026-12-22 적 검수 2차 "돌진 소리 — 체인톱 소리를 피치 조절 재활용"): dashAbilities(전방 돌진) 실행 단계에서 움직이는 동안
//   체인톱 반복음을 높은 음높이로 낸다. 수평 속도가 빠를수록 크고 높다(dashSpeedForFull에서 가장 큼).
// - 일시정지(timeScale 0) 중에는 줄이고, 비활성화(Pool 반환)되면 반복음을 돌려준다. 카메라 중심에서 멀어지면 작아진다(EnemyFlightSound와 같은 식).
//   보스 한 마리라 같은 Clip 무리의 순위(EnemyFlightSound의 혼잡 규칙)는 매기지 않는다.
// 재생은 SoundManager.PlayLoop가 맡는다. 공용 AudioSource는 volume·pitch·위치만 바꾼다(SoundManager가 재생할 때마다 다시 정하는 값).
[DisallowMultipleComponent]
public sealed class SupervisorMachineSound : MonoBehaviour
{
    // SoundManager가 재생을 거절하면(동시 수 초과, 효과음 차단 등) 이 간격(초)으로 다시 시도한다.
    private const float RetryInterval = 0.1f;

    // 반복음 하나(음량 0으로 시작해 목표 음량까지 페이드, 0이 되면 반환).
    private sealed class LoopVoice
    {
        private SoundHandle handle;
        private SoundOptions silentStart;
        private float nextAcquireTime;

        public float Volume { get; private set; }
        public float Pitch { get; private set; } = 1f;
        public bool IsVoiced => handle != null && handle.IsValid;

        public void Update(SoundOptions sound, float target, float pitch, float fadeTime, Vector3 position)
        {
            Pitch = pitch;
            // 다른 곳에서 효과음을 모두 멈춰 이미 반환된 경우
            if (handle != null && !handle.IsValid)
                Release();
            if (handle == null && target > 0f && Time.unscaledTime >= nextAcquireTime)
                Acquire(sound, position);
            if (handle == null)
                return;

            float step = Mathf.Max(sound.volume, 0.0001f) / Mathf.Max(fadeTime, 0.01f) * Time.unscaledDeltaTime;
            Volume = Mathf.MoveTowards(Volume, target, step);
            if (target <= 0f && Volume <= 0f)
            {
                Release();
                return;
            }

            AudioSource source = handle.GetSource();
            source.volume = Volume;
            source.pitch = pitch;
            handle.SetPosition(position);
        }

        public void Release()
        {
            if (handle != null && handle.IsValid)
                handle.Stop();
            handle = null;
            Volume = 0f;
        }

        private void Acquire(SoundOptions sound, Vector3 position)
        {
            if (SoundManager.Instance == null || sound == null || sound.clip == null)
                return;
            silentStart ??= SilentCopy(sound);
            handle = SoundManager.Instance.PlayLoop(silentStart, position);
            if (handle == null)
            {
                nextAcquireTime = Time.unscaledTime + RetryInterval;
                return;
            }
            AudioSource source = handle.GetSource();
            source.timeSamples = Random.Range(0, sound.clip.samples);
            source.volume = Volume = 0f;
        }

        private static SoundOptions SilentCopy(SoundOptions source) => new SoundOptions
        {
            bus = source.bus,
            clip = source.clip,
            volume = 0f,
            pitch = 1f,
            spatialBlend = source.spatialBlend,
            randomizePitch = false,
            pitchRange = Vector2.one,
            minInterval = 0f,
            maxSimultaneous = Mathf.Max(1, source.maxSimultaneous),
            crowdedVolumeMultiplier = 1f
        };
    }

    [Tooltip("상태·속도를 읽을 적. 비워 두면 부모에서 찾는다.")]
    [SerializeField] private EnemyController controller;
    [Tooltip("추진기 세기·연결 사슬 속도를 읽는다. 비워 두면 부모에서 찾는다.")]
    [SerializeField] private SupervisorRig rig;

    [Header("Flight")]
    [Tooltip("비행 엔진 반복음(volume = 가장 셀 때 음량)")]
    [SerializeField] private SoundOptions engine = new();
    [Tooltip("비행 기어 회전 반복음(volume = 가장 셀 때 음량)")]
    [SerializeField] private SoundOptions gear = new();
    [Tooltip("이 추진기 세기에서 비행음이 가장 크다(등장 하강·착지 분사는 이보다 셀 수 있다 — 음량은 1배까지만)")]
    [SerializeField, Min(0.01f)] private float thrustForFullVolume = 1f;
    [Tooltip("비행음이 커지고 줄어드는 시간(초)")]
    [SerializeField, Min(0.01f)] private float flightFade = 0.25f;
    [Tooltip("가장 셀 때 엔진 음높이에 더하는 비율")]
    [SerializeField, Range(0f, 0.5f)] private float engineThrustPitchRise = 0.08f;
    [Tooltip("이 비행 속도(칸/초)에서 엔진 음높이 오름(engineSpeedPitchRise)이 가장 크다")]
    [SerializeField, Min(0.01f)] private float speedForMaxPitch = 12f;
    [Tooltip("가장 빠를 때 엔진 음높이에 더하는 비율")]
    [SerializeField, Range(0f, 0.5f)] private float engineSpeedPitchRise = 0.06f;
    [Tooltip("이 연결 사슬 속도(롤러/초)에서 기어 음높이 오름이 가장 크다")]
    [SerializeField, Min(0.01f)] private float beltSpeedForMaxPitch = 46f;
    [Tooltip("연결 사슬이 가장 빠를 때 기어 음높이에 더하는 비율")]
    [SerializeField, Range(0f, 0.5f)] private float gearPitchRise = 0.12f;
    [Tooltip("음높이가 목표를 따라가는 빠르기(1/초)")]
    [SerializeField, Min(0f)] private float pitchResponse = 6f;

    [Header("Saw")]
    [Tooltip("체인톱 전력 회전 반복음(volume = 칼날 판정 중 음량)")]
    [SerializeField] private SoundOptions saw = new();
    [Tooltip("칼날 공격 판정(다리 TouchDamage). 하나라도 피해를 줄 수 있는 동안만 체인톱 소리를 낸다")]
    [SerializeField] private TouchDamage[] sawJudgments = System.Array.Empty<TouchDamage>();
    [Tooltip("판정이 켜질 때 음높이(회전이 오르기 전)")]
    [SerializeField, Range(0.5f, 1f)] private float sawStartPitch = 0.85f;
    [Tooltip("판정이 켜진 뒤 전력 회전까지 걸리는 시간(초)")]
    [SerializeField, Min(0.01f)] private float sawRevUpTime = 0.12f;
    [Tooltip("판정이 꺼질 때 내려가는 음높이(회전이 내려감)")]
    [SerializeField, Range(0.5f, 1f)] private float sawEndPitch = 0.82f;
    [Tooltip("판정이 켜질 때 커지는 시간(초)")]
    [SerializeField, Min(0.01f)] private float sawFadeIn = 0.04f;
    [Tooltip("판정이 꺼지거나 끊길 때 줄어드는 시간(초)")]
    [SerializeField, Min(0.01f)] private float sawStopFade = 0.1f;

    [Header("Dash")]
    [Tooltip("돌진 반복음(체인톱 소리를 높은 음높이로 다시 쓴다). volume = 가장 빠를 때 음량, pitch = 가장 빠를 때 음높이")]
    [SerializeField] private SoundOptions dash = new();
    [Tooltip("돌진 소리를 내는 패턴(전방 돌진) — 실행 단계에서 움직이는 동안")]
    [SerializeField] private AiAbility[] dashAbilities = System.Array.Empty<AiAbility>();
    [Tooltip("이 수평 속도(칸/초)에서 돌진 소리가 가장 크고 높다")]
    [SerializeField, Min(0.1f)] private float dashSpeedForFull = 40f;
    [Tooltip("이 수평 속도(칸/초) 아래면 돌진 소리를 줄여 끈다")]
    [SerializeField, Min(0f)] private float dashMinSpeed = 1f;
    [Tooltip("느릴 때 음량 비율(가장 빠를 때 1)")]
    [SerializeField, Range(0f, 1f)] private float dashSlowVolume = 0.45f;
    [Tooltip("느릴 때 음높이 비율(가장 빠를 때 1)")]
    [SerializeField, Range(0.5f, 1f)] private float dashSlowPitch = 0.82f;
    [Tooltip("돌진 소리가 커지는 시간(초)")]
    [SerializeField, Min(0.01f)] private float dashFadeIn = 0.05f;
    [Tooltip("돌진이 끝나거나 끊길 때 줄어드는 시간(초)")]
    [SerializeField, Min(0.01f)] private float dashFadeOut = 0.18f;

    [Header("Distance")]
    [Tooltip("카메라 중심에서 이 거리(칸)까지는 원래 음량")]
    [SerializeField, Min(0f)] private float fullVolumeDistance = 10f;
    [Tooltip("카메라 중심에서 이 거리(칸)부터 들리지 않는다")]
    [SerializeField, Min(0f)] private float silentDistance = 26f;

    private readonly LoopVoice engineVoice = new();
    private readonly LoopVoice gearVoice = new();
    private readonly LoopVoice sawVoice = new();
    private readonly LoopVoice dashVoice = new();
    private float enginePitch = 1f;
    private float gearPitch = 1f;
    private bool sawCutting;
    private float sawCutStart;

    // 검증·확인용 읽기 전용 상태
    public bool IsEngineVoiced => engineVoice.IsVoiced;
    public bool IsGearVoiced => gearVoice.IsVoiced;
    public bool IsSawVoiced => sawVoice.IsVoiced;
    public bool IsDashVoiced => dashVoice.IsVoiced;
    public float EngineVolume => engineVoice.Volume;
    public float GearVolume => gearVoice.Volume;
    public float SawVolume => sawVoice.Volume;
    public float DashVolume => dashVoice.Volume;
    public float EnginePitch => engineVoice.Pitch;
    public float GearPitch => gearVoice.Pitch;
    public float SawPitch => sawVoice.Pitch;
    public float DashPitch => dashVoice.Pitch;
    /// <summary>지금 칼날 공격 판정이 켜져 있어 체인톱 소리를 내야 하는지</summary>
    public bool IsSawCutting => sawCutting;
    public SoundOptions Engine => engine;
    public SoundOptions Gear => gear;
    public SoundOptions Saw => saw;
    public SoundOptions Dash => dash;
    public System.Collections.Generic.IReadOnlyList<TouchDamage> SawJudgments => sawJudgments;
    public System.Collections.Generic.IReadOnlyList<AiAbility> DashAbilities => dashAbilities;

    private void Awake()
    {
        if (controller == null)
            controller = GetComponentInParent<EnemyController>();
        if (rig == null)
            rig = GetComponentInParent<SupervisorRig>();
    }

    private void OnEnable()
    {
        enginePitch = gearPitch = 1f;
        sawCutting = false;
    }

    private void OnDisable()
    {
        engineVoice.Release();
        gearVoice.Release();
        sawVoice.Release();
        dashVoice.Release();
    }

    private void Update()
    {
        Vector3 position = transform.position;
        float gain = Time.timeScale > 0f ? DistanceGain(position) : 0f;
        float smoothing = 1f - Mathf.Exp(-pitchResponse * Time.unscaledDeltaTime);

        // 비행: 보이는 추진기 세기를 따른다.
        float thrust = rig != null ? Mathf.Clamp01(rig.ThrustLevel / thrustForFullVolume) : 0f;
        float speed = controller != null ? Mathf.Clamp01(controller.Velocity.magnitude / speedForMaxPitch) : 0f;
        float belt = rig != null ? Mathf.Clamp01(Mathf.Abs(rig.BeltSpeed) / beltSpeedForMaxPitch) : 0f;
        enginePitch = Mathf.Lerp(enginePitch, 1f + engineThrustPitchRise * thrust + engineSpeedPitchRise * speed, smoothing);
        gearPitch = Mathf.Lerp(gearPitch, 1f + gearPitchRise * belt, smoothing);
        engineVoice.Update(engine, engine.volume * thrust * gain, engine.pitch * enginePitch, flightFade, position);
        gearVoice.Update(gear, gear.volume * thrust * gain, gear.pitch * gearPitch, flightFade, position);

        // 체인톱: 칼날 공격 판정이 켜진 동안만.
        bool knocked = controller != null && controller.IsKnockedDown;
        bool cutting = !knocked && AnyJudgmentActive();
        if (cutting && !sawCutting) sawCutStart = Time.time;
        sawCutting = cutting;
        float sawTarget = 0f, sawPitch, sawFade = sawStopFade;
        if (cutting)
        {
            float k = Mathf.Clamp01((Time.time - sawCutStart) / sawRevUpTime);
            k = k * k * (3f - 2f * k);
            sawTarget = 1f;
            sawPitch = Mathf.Lerp(sawStartPitch, 1f, k) * saw.pitch;
            sawFade = sawFadeIn;
        }
        else
        {
            // 꺼지는 동안 회전이 내려간다(소리는 sawStopFade초 만에 사라짐).
            float down = 1f - Mathf.Exp(-Time.unscaledDeltaTime / Mathf.Max(sawStopFade * .5f, 0.01f));
            sawPitch = Mathf.Lerp(sawVoice.Pitch, sawEndPitch * saw.pitch, down);
        }
        sawVoice.Update(saw, saw.volume * sawTarget * gain, sawPitch, sawFade, position);

        // 돌진: 전방 돌진 실행 단계에서 움직이는 동안, 빠를수록 크고 높게.
        float dashTarget = 0f, dashPitch = dashVoice.Pitch, dashFade = dashFadeOut;
        AiAbility current = controller != null && controller.Brain != null && !knocked ? controller.Brain.current : null;
        if (current != null && current.IsRunning && current.State == AbilityState.Execute && System.Array.IndexOf(dashAbilities, current) >= 0)
        {
            float vx = Mathf.Abs(controller.Velocity.x);
            if (vx > dashMinSpeed)
            {
                float k = Mathf.Clamp01(vx / dashSpeedForFull);
                dashTarget = Mathf.Lerp(dashSlowVolume, 1f, k);
                dashPitch = Mathf.Lerp(dashSlowPitch, 1f, k) * dash.pitch;
                dashFade = dashFadeIn;
            }
        }
        dashVoice.Update(dash, dash.volume * dashTarget * gain, dashPitch, dashFade, position);
    }

    private bool AnyJudgmentActive()
    {
        foreach (var judgment in sawJudgments)
            if (judgment != null && judgment.CurrentDamage > 0f)
                return true;
        return false;
    }

    // 카메라 중심에서 fullVolumeDistance까지는 1, silentDistance에서 0으로 부드럽게 줄어든다(EnemyFlightSound와 같은 식).
    private float DistanceGain(Vector3 position)
    {
        Camera view = Camera.main;
        if (view == null)
            return 1f;
        float distance = ((Vector2)(position - view.transform.position)).magnitude;
        if (silentDistance <= fullVolumeDistance)
            return distance <= fullVolumeDistance ? 1f : 0f;
        float t = Mathf.InverseLerp(fullVolumeDistance, silentDistance, distance);
        return 1f - t * t * (3f - 2f * t);
    }
}
