using UnityEngine;

/// <summary>
/// 격리 해치(연구소 서버 홀 — 습격대가 나오는 자리, 2026-11-30). 습격 예고 동안 경고등이 깜박이고, 적이 나올 때 문짝 두 장이 옆으로 열렸다 닫힌다(이동만).
/// 배치 설정 hatchKind: 0 = 지상 적, 1 = 공중 적(DungeonServerSiege가 종류에 맞는 해치를 고른다).
/// 2차(2026-12-01 사용자 지적 7·13): 습격 적은 기본 등장 연출 없이 즉시 생성되므로 이 해치가 등장 연출을 맡는다 — 문 열림 + 증기(Effects/Steam) +
/// 열림 Feedback(LabHatchOpen), 예고 동안 경고 반복음(LabHatchWarningLoop). 소리·진동은 Player가 홀 가까이 있을 때만.
/// 자식(설계 §4): Visual/Frame, Visual/DoorL, Visual/DoorR, Visual/Lights, SpawnPoint, Effects/Steam(있으면).
/// </summary>
[DisallowMultipleComponent]
public sealed class PropSiegeHatch : MonoBehaviour, IDungeonPropSettings, IDungeonPropPart
{
    public static readonly string[] KindOptions = { "지상", "공중" };
    private static WaveDeviceParameter KindParameter => new WaveDeviceParameter("hatchKind", "해치 종류", "습격대 중 어떤 적이 이 해치로 나오는지.", KindOptions, 0f);

    [SerializeField, Tooltip("열리는 소리(openFeedback이 없을 때)")] private SoundOptions openSound;
    [SerializeField, Tooltip("문 열림(LabHatchOpen)")] private FeedbackDataSO openFeedback;
    [SerializeField, Tooltip("예고 경고 반복음(LabHatchWarningLoop)")] private SoundOptions warningLoop;
    [SerializeField, Min(.1f), Tooltip("문짝이 옆으로 밀리는 거리(칸)")] private float doorTravel = .9f;
    [SerializeField, Min(.05f), Tooltip("열리거나 닫히는 시간(초)")] private float doorTime = .22f;
    [SerializeField, Min(0f), Tooltip("열린 채 머무는 시간(초)")] private float holdTime = .9f;

    private int activeKind;
    private Transform doorL, doorR, spawnPoint;
    private Vector3 homeL, homeR;
    private Renderer[] lights;
    private ParticleSystem steam;
    private readonly LabLoopSound alarm = new LabLoopSound();
    private bool warning;
    private float openUntil = -1f, openStarted = -1f, clock;
    private bool cached;

    public int HatchKind => activeKind;
    /// <summary>적이 나오는 자리(월드).</summary>
    public Vector3 SpawnWorld { get { Cache(); return spawnPoint != null ? spawnPoint.position : transform.position; } }

    public WaveDeviceParameter[] PropParameters => new[] { KindParameter };
    public void ApplyPropSettings(WaveDeviceSetting[] overrides) => activeKind = Mathf.RoundToInt(LabPropSettings.Read(overrides, KindParameter));
    public bool TryGetPropRange(WaveDeviceSetting[] overrides, out WaveDeviceRange range) { range = default; return false; }

    private void Awake() => Cache();

    private void Cache()
    {
        if (cached) return;
        cached = true;
        doorL = LabPropSettings.Find(transform, "Visual/DoorL");
        doorR = LabPropSettings.Find(transform, "Visual/DoorR");
        spawnPoint = LabPropSettings.Find(transform, "SpawnPoint");
        if (doorL != null) homeL = doorL.localPosition;
        if (doorR != null) homeR = doorR.localPosition;
        lights = LabPropSettings.Renderers(transform, "Visual/Lights");
        var st = LabPropSettings.Find(transform, "Effects/Steam");
        steam = st != null ? st.GetComponent<ParticleSystem>() : null;
    }

    public void OnPropSpawned(DungeonProp prop)
    {
        Cache();
        warning = false;
        openUntil = openStarted = -1f;
        Pose(0f);
        LabPropSettings.Tint(lights, LabColors.Off, 0f);
    }

    public void OnPropReturning(DungeonProp prop)
    {
        warning = false;
        alarm.Stop();
    }

    private void OnDisable() => alarm.Stop();

    /// <summary>습격 예고 경고등.</summary>
    public void SetWarning(bool on) => warning = on;

    /// <summary>적 하나가 이 해치로 나온다(문을 연다).</summary>
    public void PlaySpawn(EnemyController enemy)
    {
        Cache();
        bool fresh = clock > openUntil;
        if (fresh) openStarted = clock;
        openUntil = clock + doorTime + holdTime;
        // 묶음으로 여러 적이 나와도 문이 새로 열릴 때만 소리·증기.
        if (!fresh) return;
        if (openFeedback != null) LabFeedback.Play(openFeedback, SpawnWorld);
        else LabFeedback.Sound(openSound, SpawnWorld);
        if (steam != null && LabFeedback.Near(SpawnWorld)) steam.Emit(14);
    }

    private void Update()
    {
        clock += Time.deltaTime;
        float open;
        if (clock <= openUntil) open = Mathf.Clamp01((clock - openStarted) / doorTime);
        else open = 1f - Mathf.Clamp01((clock - openUntil) / doorTime);
        Pose(open);
        bool blinking = warning || clock <= openUntil + doorTime;
        bool lit = blinking && Mathf.Repeat(clock * 2.5f, 1f) < .5f;
        LabPropSettings.Tint(lights, lit ? LabColors.Hazard : LabColors.Off, lit ? 2.2f : 0f);
        alarm.Tick(warningLoop, warning, SpawnWorld, 26f, .8f);
    }

    private void Pose(float open)
    {
        float t = open * open * (3f - 2f * open);
        if (doorL != null) doorL.localPosition = homeL + Vector3.left * doorTravel * t;
        if (doorR != null) doorR.localPosition = homeR + Vector3.right * doorTravel * t;
    }
}
