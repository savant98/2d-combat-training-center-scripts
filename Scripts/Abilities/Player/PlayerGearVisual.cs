using Unity.Cinemachine;
using UnityEngine;

// 기어 스킬 개편(v5 P1 · 스펙트럼 플라즈마 4톤 복합 색 + 화살표 없는 유체 동심원 수렴 파동 + 실제 Cinemachine 카메라 진동 + 본체 Scale/Tilt 애니메이션).
// - 스킬 발동 시 공통 노란 기어 오오라는 사용자 지시에 따라 완전 제거(호환 메서드만 무동작 유지).
// - 차징(SetChargeState):
//   1) 해머 헤드 중심 화살표 없는 비대칭 원형 수렴 파동(1→2→3→4) + 유체 흡입 리본 + 다색 음파 진동 괄호 + 4점 십자 섬광.
//   2) 기본공격 콤보(Player_HammerCombo_Windup)와 같은 본체 언어로 FacingModel/Model 위치·기울기 + Circle Scale 스쿼시/스트레치 + 톱니 회전 연동.
//   3) 2~4단 해머 3D 와이어프레임 다색 진동 잔상(1~3겹) + 지상 압축 기류 & 부유 파편.
//   4) UI 흔들림 대신 FeedbackPlayer.BeginHeldShake/EndHeldShake로 단계별 실제 카메라 지속 진동과 체결 킥을 재생한다.
//   5) 대기 HammerModel은 Renderer.enabled로만 숨기고 본체 Transform은 종료 시 즉시 원복해 Animator Rebind 오염을 원천 방지한다.
[DefaultExecutionOrder(115)]
public sealed class PlayerGearVisual : MonoBehaviour
{
    public enum EndReason
    {
        Silent,         // 피격·잡힘·무기 변경·입력 차단·순간 탭 발동
        Disengaged,     // 점프·대쉬·상호작용 캔슬·발동 거부
        Fired,          // 기어 스킬 발동 또는 저장 시작
    }

    private enum Phase { Inactive, Charging, Waiting, Ending }

    private const int ClampCount = 4;
    private const float QuadSize = 6.2f;
    private const float OrbHalfSize = 4.6f;

    // 셰이더 속성 ID
    private static readonly int OuterColorId = Shader.PropertyToID("_OuterColor");
    private static readonly int MidColorId = Shader.PropertyToID("_MidColor");
    private static readonly int InnerColorId = Shader.PropertyToID("_InnerColor");
    private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
    private static readonly int DarkColorId = Shader.PropertyToID("_DarkColor");
    private static readonly int ProgressId = Shader.PropertyToID("_Progress");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int FlashId = Shader.PropertyToID("_Flash");
    private static readonly int StageId = Shader.PropertyToID("_Stage");
    private static readonly int OrbRadiusId = Shader.PropertyToID("_OrbRadius");
    private static readonly int ClockId = Shader.PropertyToID("_Clock");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private static readonly int BodyId = Shader.PropertyToID("_Body");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    // v5 P1 · 스펙트럼 플라즈마 4톤 복합 색 (모든 단계가 Outer → Mid → Inner → Core 4색으로 입체 전이)
    private static readonly Color[] P1Outer =
    {
        new Color(0.078f, 0.533f, 0.859f, 1f),
        new Color(0.078f, 0.533f, 0.859f, 1f), // 1단 #1488db 코발트
        new Color(0.149f, 0.776f, 1.000f, 1f), // 2단 #26c6ff 일렉트릭 시안
        new Color(0.490f, 0.204f, 1.000f, 1f), // 3단 #7d34ff 사이버 바이올렛
        new Color(0.776f, 0.094f, 0.596f, 1f), // 4단 #c61898 딥 마젠타
    };
    private static readonly Color[] P1Mid =
    {
        new Color(0.337f, 0.910f, 1.000f, 1f),
        new Color(0.337f, 0.910f, 1.000f, 1f), // 1단 #56e8ff 아이스 시안
        new Color(0.612f, 0.302f, 1.000f, 1f), // 2단 #9c4dff 로열 바이올렛
        new Color(1.000f, 0.141f, 0.659f, 1f), // 3단 #ff24a8 해머 고유 핫 마젠타
        new Color(1.000f, 0.235f, 0.784f, 1f), // 4단 #ff3cc8 네온 마젠타
    };
    private static readonly Color[] P1Inner =
    {
        new Color(0.769f, 0.420f, 1.000f, 1f),
        new Color(0.769f, 0.420f, 1.000f, 1f), // 1단 #c46bff 라벤더
        new Color(1.000f, 0.310f, 0.824f, 1f), // 2단 #ff4fd2 네온 오키드
        new Color(1.000f, 0.545f, 0.902f, 1f), // 3단 #ff8be6 로즈 핑크
        new Color(0.369f, 0.949f, 1.000f, 1f), // 4단 #5ef2ff 하이퍼 시안
    };
    private static readonly Color[] P1Core =
    {
        new Color(0.902f, 0.976f, 1.000f, 1f),
        new Color(0.902f, 0.976f, 1.000f, 1f), // 1단 #e6f9ff
        new Color(0.957f, 0.902f, 1.000f, 1f), // 2단 #f4e6ff
        new Color(1.000f, 0.941f, 0.984f, 1f), // 3단 #fff0fb
        new Color(1.000f, 1.000f, 1.000f, 1f), // 4단 #ffffff
    };
    private static readonly Color[] P1Dark =
    {
        new Color(0.039f, 0.063f, 0.133f, 1f),
        new Color(0.039f, 0.063f, 0.133f, 1f), // 1단 #0a1022
        new Color(0.071f, 0.039f, 0.149f, 1f), // 2단 #120a26
        new Color(0.118f, 0.031f, 0.118f, 1f), // 3단 #1e081e
        new Color(0.110f, 0.024f, 0.133f, 1f), // 4단 #1c0622
    };
    // 3D 해머(WeaponMeshGlow) 위상별 발광색
    private static readonly Color[] P1HammerEmission =
    {
        new Color(3.56f, 0.42f, 2.30f, 1f),
        new Color(0.85f, 2.55f, 3.25f, 1f), // 1단 시안×라벤더 기동
        new Color(2.35f, 0.95f, 3.55f, 1f), // 2단 시안×바이올렛 동기화
        new Color(3.65f, 0.45f, 2.45f, 1f), // 3단 바이올렛×핫 마젠타 각성
        new Color(3.90f, 1.35f, 3.55f, 1f), // 4단 마젠타×시안 백열 오버드라이브
    };
    // 2~4단 와이어프레임 잔상 교차 다색 발광(홀수/짝수 잔상 색 분리)
    private static readonly Color[] P1GhostA =
    {
        new Color(0.55f, 2.15f, 3.05f, 1f),
        new Color(0.55f, 2.15f, 3.05f, 1f),
        new Color(0.50f, 2.45f, 3.35f, 1f), // 2단 시안
        new Color(2.05f, 0.70f, 3.45f, 1f), // 3단 바이올렛
        new Color(3.45f, 0.55f, 2.55f, 1f), // 4단 마젠타
    };
    private static readonly Color[] P1GhostB =
    {
        new Color(2.25f, 1.15f, 3.20f, 1f),
        new Color(2.25f, 1.15f, 3.20f, 1f),
        new Color(3.25f, 0.85f, 2.75f, 1f), // 2단 네온 오키드
        new Color(3.55f, 0.45f, 2.25f, 1f), // 3단 핫 마젠타
        new Color(0.85f, 3.15f, 3.65f, 1f), // 4단 하이퍼 시안
    };
    // 실제 Cinemachine 카메라 지속 진동 강도(v5 '기본' 프리셋: 1~4단 점진 증폭)
    private static readonly float[] CameraRumbleByStage = { 0f, 0.035f, 0.08f, 0.14f, 0.22f };

    // 단계별 본체 + 해머 연동 애니메이션 사양(Player_HammerCombo_Windup의 Circle 1.50 기준 계승)
    private const float HammerIdleAngle = 201.44f;
    private const float HammerIdleScale = 1.30f;
    private static readonly float[] BodyOffsetX = { 0f, -0.10f, -0.19f, -0.27f, -0.33f };
    private static readonly float[] BodyOffsetY = { 0f, 0.02f, -0.06f, -0.11f, -0.14f };
    private static readonly float[] BodyTiltDeg = { 0f, 7f, 13f, 19f, 24f };
    private static readonly float[] CircleScaleX = { 1.50f, 1.44f, 1.60f, 1.68f, 1.74f };
    private static readonly float[] CircleScaleY = { 1.50f, 1.56f, 1.38f, 1.30f, 1.25f };
    private static readonly float[] CircleSpinSpeed = { 0f, 45f, 105f, 195f, 310f };

    private static readonly float[] HammerStageAngles = { 201.44f, 144f, 136f, 128f, 122f };
    private static readonly float[] HammerStageScales = { 1.30f, 1.48f, 1.64f, 1.80f, 1.94f };
    private static readonly float[] HammerVibAmps = { 0f, 0.018f, 0.038f, 0.062f, 0.086f };
    private static readonly float[] BodyVibAmps = { 0f, 0.008f, 0.020f, 0.036f, 0.052f };
    private static readonly float[] HammerVibFreqs = { 0f, 44f, 58f, 74f, 90f };
    private static readonly float[] HammerMoteRadii = { 1.0f, 1.35f, 2.25f, 3.20f, 3.95f };
    private static readonly float[] HammerMoteRates = { 0f, 26f, 44f, 68f, 92f };
    private static readonly float[] AirflowRates = { 0f, 0f, 22f, 38f, 56f };
    private static readonly float[] DebrisRates = { 0f, 0f, 0f, 12f, 22f };

    [Header("Sword Charge")]
    [SerializeField] private Shader swordChargeShader;
    private SwordGearChargeVisual sword;
    private RifleGearVisual rifle;
    public bool IsRifleStanceVisible => rifle != null && rifle.Charging;
    public bool IsRiflePosing => rifle != null && rifle.Posing;

    private RifleGearVisual Rifle(IncendiaryMountWeaponSO mount)
    {
        if (rifle == null && owner != null && owner.model != null && swordChargeShader != null
            && mount != null && mount.gearParts != null)
        {
            rifle = gameObject.AddComponent<RifleGearVisual>();
            rifle.Bind(owner, weaponAbility, swordChargeShader, mount.gearParts);
        }
        return rifle;
    }

    internal void BeginRifleReload(IncendiaryMountWeaponSO mount) => Rifle(mount)?.Reload(mount);

    // 레일건 기어 유지 연출(사격실 시안 '안 C 전류 수렴'). 실사풍 재질이 있는 레일건을 든 자리에서만 붙는다.
    private RailGearVisual rail;
    private FeedbackDataSO lockWithoutParticles;
    public bool IsRailStanceVisible => rail != null && rail.Charging;

    private RailGearVisual Rail(RailgunWeaponSO weapon)
    {
        if (rail == null && owner != null && owner.model != null && weapon != null && weapon.shotFxMaterial != null)
        {
            rail = gameObject.AddComponent<RailGearVisual>();
            rail.Bind(owner, weaponAbility);
        }
        return rail;
    }
    internal void SeatRifleMagazine(IncendiaryMountWeaponSO mount) => rifle?.SeatMagazine(mount);

    internal bool RifleMountPose(out Vector2 offset, out Vector2 axis)
    {
        offset = axis = default;
        return rifle != null && rifle.GetMountPose(out offset, out axis);
    }
    public bool IsSwordStanceVisible => sword != null && sword.Active && !sword.Linking;
    public bool IsSwordLinkVisible => sword != null && sword.Linking;

    [Header("Body Gear Ring")]
    [SerializeField] private SpriteRenderer ring;
    [SerializeField] private ParticleSystem motes;
    [SerializeField] private ParticleSystem tickSparks;

    [Header("Ground Compression VFX (Stage 2~4)")]
    [SerializeField] private ParticleSystem groundAirflow;
    [SerializeField] private ParticleSystem groundDebris;

    [Header("Hammer Charge Stance & Concentric Waves (H1)")]
    [SerializeField] private GameObject hammerChargeRoot;
    [SerializeField] private Transform hammerPivot;
    [SerializeField] private MeshRenderer hammerMeshRenderer;
    [SerializeField] private SpriteRenderer hammerOrb;
    [SerializeField] private ParticleSystem hammerConvergeMotes;
    [SerializeField] private Transform[] hammerGhostPivots;
    [SerializeField] private MeshRenderer[] hammerGhostRenderers;

    [Header("Timing")]
    [SerializeField, Min(0.01f)] private float appearTime = 0.05f;
    [SerializeField, Min(0.01f)] private float lockFlashTime = 0.26f;
    [SerializeField, Min(0.01f)] private float recoilTime = 0.19f;
    [SerializeField, Min(0.01f)] private float firedTime = 0.12f;
    [SerializeField, Min(0.01f)] private float disengagedTime = 0.18f;
    [SerializeField, Min(0.01f)] private float silentTime = 0.08f;

    [Header("Look")]
    [SerializeField] private float lockOpenKick = 0.14f;
    [SerializeField] private float chargeSpinStart = 2.6f, chargeSpinEnd = 13.5f;

    [Header("Particles")]
    [SerializeField] private float[] moteRatesByStage = { 30f, 48f, 68f, 88f };

    private PlayerWeaponDataSO data;
    private PlayerGearUI gearUI;
    private FeedbackPlayer feedbackPlayer;
    private PlayerController owner;
    private PlayerWeaponAbility weaponAbility;
    private MaterialPropertyBlock block;
    private SoundHandle chargeLoop, holdLoop;
    private CinemachineImpulseManager.ImpulseEvent activeHeldShake;

    // Player 본체 & 대기 해머 캐시
    private SpriteRenderer[] idleHammerRenderers;
    private bool idleHammerHidden;
    private Transform reparentedHammerRoot;
    private Transform modelTransform;
    private Transform circleTransform;
    private Vector3 circleBaseScale = new Vector3(1.5f, 1.5f, 1f);
    private bool bodyPoseApplied;

    private Phase phase = Phase.Inactive;
    private EndReason endReason;
    private int stage, lastTick;
    private bool atChargeCap;
    private float phaseAge, progress, flash, recoil;
    private Color stageColor = Color.cyan;

    // 본체 + 해머 연동 애니메이션 보간 상태
    private float hammerBlend;
    private float curBodyX, curBodyY, curBodyTilt, curCircleSx = 1.5f, curCircleSy = 1.5f, bodyGearSpin;
    private float currentHammerAngle = HammerIdleAngle;
    private float currentHammerScale = HammerIdleScale;

    public bool IsShowing => phase != Phase.Inactive;
    public bool IsCharging => phase == Phase.Charging;
    public bool IsWaiting => phase == Phase.Waiting;
    public int Stage => stage;
    public float Progress => progress;
    public int LastTick => lastTick;
    public bool IsChargeSoundPlaying => chargeLoop != null && chargeLoop.IsValid;
    public bool IsHoldSoundPlaying => holdLoop != null && holdLoop.IsValid;
    /// <summary>공통 노란 기어 오오라는 사용자 지시로 제거되어 항상 false.</summary>
    public bool IsAuraVisible => false;
    /// <summary>플레이어 주위 원형 톱니 링은 사용자 지시로 제거되어 항상 false.</summary>
    public bool IsBodyGearRingVisible => ring != null && ring.enabled && ring.gameObject.activeInHierarchy;
    public bool IsHammerStanceVisible => hammerChargeRoot != null && hammerChargeRoot.activeInHierarchy;
    public bool IsBodyPoseActive => bodyPoseApplied || IsSwordStanceVisible || IsRiflePosing;
    public Vector3 AppliedCircleScale => circleTransform != null ? circleTransform.localScale : circleBaseScale;
    public int ActiveGhostCount { get; private set; }
    public bool IsGroundAirflowPlaying => groundAirflow != null && groundAirflow.isEmitting;
    public bool IsHeldCameraShakeActive => activeHeldShake != null;

    public void Initialize(PlayerWeaponDataSO weaponData, PlayerGearUI ui, FeedbackPlayer feedback,
        PlayerController controller = null, PlayerWeaponAbility ability = null)
    {
        data = weaponData;
        gearUI = ui;
        feedbackPlayer = feedback;
        owner = controller;
        if (weaponAbility != null) weaponAbility.GearSkillStarted -= OnGearSkillStarted;
        weaponAbility = ability;
        if (weaponAbility != null) weaponAbility.GearSkillStarted += OnGearSkillStarted;
        block = new MaterialPropertyBlock();
        // 플레이어 주위 원형 톱니 링은 사용자 지시로 사용하지 않는다.
        if (ring != null) ring.enabled = false;
        transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

        BindHammerAndBody();
        Hide();
    }

    private void BindHammerAndBody()
    {
        if (owner == null || owner.model == null) return;

        modelTransform = owner.model.transform;
        circleTransform = modelTransform.Find("Circle");
        if (circleTransform != null)
            circleBaseScale = circleTransform.localScale;

        Transform idleModel = modelTransform.Find("WeaponModel/HammerModel");
        if (idleModel != null)
            idleHammerRenderers = idleModel.GetComponentsInChildren<SpriteRenderer>(true);

        if (hammerChargeRoot != null)
        {
            // FacingModel/Model 아래에 두어 좌우 반전과 본체 기울기·웅크림을 자동으로 따른다.
            reparentedHammerRoot = hammerChargeRoot.transform;
            reparentedHammerRoot.SetParent(modelTransform, false);
            reparentedHammerRoot.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            reparentedHammerRoot.localScale = Vector3.one;
            hammerChargeRoot.SetActive(false);

            var fixedBody = owner.GetComponent<FixedMotionBody>();
            if (fixedBody != null) fixedBody.RefreshGraphics();
        }
    }

    /// <summary>연속 홀드 차징 상태 갱신(0.09s 탭 유예 후 개시 · 보유 게이지 상한 도달 시 유지 루프 전환).</summary>
    public void SetChargeState(int preparedStage, float nextFill, bool stageJustReached, bool isAtCap = false)
    {
        int clampedStage = Mathf.Clamp(preparedStage, 1, ClampCount);
        bool freshStart = phase != Phase.Charging;
        if (freshStart)
        {
            sword?.Hide();
            rifle?.Cancel();
            rail?.Cancel();
            if (weaponAbility != null && weaponAbility.ActiveArmamentId == "Sword")
            {
                sword ??= SwordGearChargeVisual.Create(transform, owner, data, swordChargeShader);
                sword?.Begin();
                if (motes != null) motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            phase = Phase.Charging;
            phaseAge = 0f;
            hammerBlend = 0f;
            curBodyX = 0f;
            curBodyY = 0f;
            curBodyTilt = 0f;
            curCircleSx = circleBaseScale.x;
            curCircleSy = circleBaseScale.y;
            bodyGearSpin = 0f;
            currentHammerAngle = HammerIdleAngle;
            currentHammerScale = HammerIdleScale;
            atChargeCap = isAtCap;
        }

        if (weaponAbility != null && weaponAbility.ActiveArmamentId == "Rifle")
        {
            var mount = weaponAbility.GetWeaponSet(weaponAbility.CurrentSetIndex)?.gearStage2 as IncendiaryMountWeaponSO;
            Rifle(mount)?.Charge(clampedStage, isAtCap);
        }
        else if (weaponAbility != null && weaponAbility.ActiveArmamentId == RailChargeAura.RailgunArmamentId
            && weaponAbility.GetWeaponSet(weaponAbility.CurrentSetIndex)?.normal is RailgunWeaponSO railgun)
        {
            Rail(railgun)?.Charge(railgun, clampedStage);
        }

        if (freshStart || stageJustReached || stage != clampedStage)
        {
            EnterStagePresentation(clampedStage, isAtCap);
        }
        else if (atChargeCap != isAtCap)
        {
            atChargeCap = isAtCap;
            StartStageLoopSound(clampedStage, isAtCap);
        }

        progress = Mathf.Clamp01(nextFill);
        if (IsSwordStanceVisible) sword.Advance(stage, progress, atChargeCap);
    }

    public void SetCharging(int targetStage, float fill) => SetChargeState(targetStage, fill, false);
    public void SetWaiting(int lockedStage, float remaining) => SetChargeState(lockedStage, 1f, false);

    // 공통 노란 기어 오오라는 제거됨(외부 호출 호환용 무동작 유지)
    public void SetGearSkillAura(bool active) { }
    public void TriggerGearAuraPulse(float duration = 0.55f) { }

    internal void UsePursuitActor(SwordGearChargeRig actor, int facing)
    {
        if (IsSwordStanceVisible && phase == Phase.Charging && stage == 3)
            sword.UsePursuit(actor, facing);
    }

    // 발동 확정 이벤트가 있는 실제 차징에만 연결한다. 저장 동작도 종료 사유가 Fired이므로 구분한다.
    private void OnGearSkillStarted(WeaponBaseSO weapon, int firedStage, bool stored)
    {
        if (phase != Phase.Charging || stored || firedStage != stage) return;
        if (IsRifleStanceVisible) rifle.Release(weapon);
        if (IsRailStanceVisible) rail.Release();
        if (!IsSwordStanceVisible) return;
        if (weapon is SwordDashWeaponSO or SwordWaveWeaponSO or SwordFinisherWeaponSO
            || weapon is SwordPursuitWeaponSO { charged: true })
            sword.StartLink(weapon);
    }

    // 차징 표시를 생략하고 4단계를 직접 발동하는 경우에도 같은 자세와 가림 처리를 사용한다.
    internal void PrepareFinisher(SwordFinisherWeaponSO weapon, out Vector2 first, out Vector2 held)
    {
        first = held = transform.position;
        if (!IsSwordLinkVisible)
        {
            sword ??= SwordGearChargeVisual.Create(transform, owner, data, swordChargeShader);
            if (sword == null) return;
            stage = 4;
            sword.Begin();
            sword.Advance(stage, 1f, true);
            sword.StartLink(weapon);
            phase = Phase.Ending;
            phaseAge = 0f;
        }
        sword.FinisherGrips(out first, out held);
    }

    public void End(EndReason reason)
    {
        if (IsRifleStanceVisible) rifle.Cancel();
        // 레일건: 기술이 나갔으면 OnGearSkillStarted에서 이미 여운으로 넘어갔다. 아직 누르는 중이면 발동 없는 종료다(가득 찬 4단계를 떼면 여운, 그 밖에는 바로 지운다).
        if (IsRailStanceVisible)
        {
            if (reason == EndReason.Fired) rail.Release();
            else rail.Cancel();
        }
        if (reason != EndReason.Disengaged && !(reason == EndReason.Fired && IsSwordLinkVisible))
            sword?.Hide();
        if (!IsSwordStanceVisible) StopCameraShake();
        RestoreIdleHammer();
        RestoreBodyPose();
        HideHammerChargeObjects();
        StopGroundEffects(true);

        if (phase == Phase.Inactive || phase == Phase.Ending)
            return;

        StopLoops();
        if (motes != null)
            motes.Stop(true, reason == EndReason.Fired ? ParticleSystemStopBehavior.StopEmitting : ParticleSystemStopBehavior.StopEmittingAndClear);

        endReason = reason;
        phase = Phase.Ending;
        phaseAge = 0f;

        if (reason == EndReason.Disengaged && SoundManager.Instance != null && data != null)
            SoundManager.Instance.PlaySound(data.gearDisengageSound, transform.position);
    }

    private void OnDisable()
    {
        rail?.Cancel();
        if (IsSwordStanceVisible || IsSwordLinkVisible || IsRifleStanceVisible)
        {
            Hide();
            return;
        }
        StopCameraShake();
        StopLoops();
        RestoreIdleHammer();
        RestoreBodyPose();
        HideHammerChargeObjects();
        StopGroundEffects(true);
    }

    private void OnDestroy()
    {
        if (weaponAbility != null) weaponAbility.GearSkillStarted -= OnGearSkillStarted;
        sword?.Dispose();
        if (lockWithoutParticles != null) Destroy(lockWithoutParticles);
        StopCameraShake();
        StopLoops();
        RestoreIdleHammer();
        RestoreBodyPose();
        if (reparentedHammerRoot != null)
            Destroy(reparentedHammerRoot.gameObject);
    }

    private void EnterStagePresentation(int reachedStage, bool isAtCap)
    {
        StopLoops();
        StopCameraShake();
        stage = reachedStage;
        atChargeCap = isAtCap;
        int s = Mathf.Clamp(stage, 1, ClampCount);
        flash = 1f;
        recoil = 1f;
        ApplyStageColor();

        GearStagePresentation presentation = GetPresentation(stage);
        if (IsRailStanceVisible)
        {
            // 레일건: 체결 파티클·빛 알갱이·지면 파티클은 RailGearVisual이 대신 그린다. 체결음·차징 루프와 화면 킥·단계별 지속 진동은 공용 그대로 쓴다.
            PlayLockWithoutParticles(presentation?.lockFeedback);
            StartStageLoopSound(stage, isAtCap);
            FeedbackPlayer shaker = feedbackPlayer != null ? feedbackPlayer : FeedbackPlayer.Instance;
            if (shaker != null && CameraRumbleByStage[s] > 0f)
                activeHeldShake = shaker.BeginHeldShake(CameraRumbleByStage[s], transform.position);
            if (motes != null) motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return;
        }
        if (IsRifleStanceVisible || IsSwordStanceVisible)
        {
            // 체결음과 차징 루프는 같은 원본을 쓰고 공용 파티클·진동의 중복 재생은 막는다.
            if (presentation?.lockFeedback != null && SoundManager.Instance != null)
                SoundManager.Instance.PlaySound(presentation.lockFeedback.sound, transform.position);
            StartStageLoopSound(stage, isAtCap);
            if (IsRifleStanceVisible)
            {
                if (motes != null) motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                return;
            }
            var feedback = feedbackPlayer != null ? feedbackPlayer : FeedbackPlayer.Instance;
            if (feedback != null) activeHeldShake = feedback.BeginHeldShake(1f, transform.position);
            if (activeHeldShake != null)
            {
                activeHeldShake.PropagationSpeed = float.PositiveInfinity;
                activeHeldShake.Envelope.DecayTime = 0f;
                activeHeldShake.SignalSource = sword;
            }
            return;
        }
        if (presentation != null && feedbackPlayer != null && presentation.lockFeedback != null)
        {
            // 해머 차징 중에는 동심원 파동이 모이는 해머 헤드 위치에서 체결 버스트와 카메라 킥을 재생한다.
            Transform burstAnchor = (IsHammerActive && hammerOrb != null) ? hammerOrb.transform : transform;
            feedbackPlayer.Play(presentation.lockFeedback, burstAnchor);
        }

        StartStageLoopSound(stage, isAtCap);

        // 단계별 실제 Cinemachine 카메라 지속 진동 시작(종료·캔슬·비활성화 시 반드시 해제)
        FeedbackPlayer fp = feedbackPlayer != null ? feedbackPlayer : FeedbackPlayer.Instance;
        if (fp != null && CameraRumbleByStage[s] > 0f)
            activeHeldShake = fp.BeginHeldShake(CameraRumbleByStage[s], transform.position);

        if (motes != null)
        {
            var main = motes.main;
            main.startColor = new ParticleSystem.MinMaxGradient(P1Outer[s], P1Inner[s]);
            var emission = motes.emission;
            int idx = Mathf.Clamp(stage - 1, 0, moteRatesByStage.Length - 1);
            emission.rateOverTime = moteRatesByStage[idx];
            if (!motes.isPlaying) motes.Play(true);
        }
    }

    // 체결 Feedback에서 파티클만 뺀 재생(소리·화면 킥·히트스톱·화면 효과는 원본 값 그대로). 체결 그림을 따로 그리는 연출이 쓴다.
    private void PlayLockWithoutParticles(FeedbackDataSO source)
    {
        if (source == null || feedbackPlayer == null) return;
        if (lockWithoutParticles == null)
        {
            lockWithoutParticles = ScriptableObject.CreateInstance<FeedbackDataSO>();
            lockWithoutParticles.hideFlags = HideFlags.DontSave;
            lockWithoutParticles.particlePrefabs = System.Array.Empty<GameObject>();
        }
        lockWithoutParticles.sound = source.sound;
        lockWithoutParticles.shakeIntensity = source.shakeIntensity;
        lockWithoutParticles.shakeDuration = source.shakeDuration;
        lockWithoutParticles.offset = source.offset;
        lockWithoutParticles.useHitStop = source.useHitStop;
        lockWithoutParticles.hitStopScale = source.hitStopScale;
        lockWithoutParticles.hitStopDuration = source.hitStopDuration;
        lockWithoutParticles.postFX = source.postFX;
        feedbackPlayer.Play(lockWithoutParticles, transform);
    }

    private void StartStageLoopSound(int forStage, bool isAtCap)
    {
        StopLoops();
        if (SoundManager.Instance == null) return;

        // 보유 게이지 상한 도달 시 상승 차징음 대신 안정된 유지 루프(Hold)를 재생한다.
        if (isAtCap || forStage >= ClampCount)
        {
            GearStagePresentation holdPres = GetPresentation(ClampCount);
            if (holdPres != null && holdPres.chargeSound != null && holdPres.chargeSound.clip != null)
                holdLoop = SoundManager.Instance.PlayLoop(holdPres.chargeSound, transform.position);
            return;
        }

        GearStagePresentation pres = GetPresentation(forStage);
        if (pres != null && pres.chargeSound != null && pres.chargeSound.clip != null)
            chargeLoop = SoundManager.Instance.PlayLoop(pres.chargeSound, transform.position);
    }

    private bool IsHammerActive =>
        hammerChargeRoot != null
        && weaponAbility != null
        && weaponAbility.IsHammerEquipped
        && (owner == null || owner.Health == null || !owner.Health.IsDead);

    // 무기 고유의 색과 모양은 유지하고, 단계와 체결 순간의 발광 배율만 공유한다.
    private float ChargeIntensity => 1.55f + stage * .20f + flash * .65f;

    private void LateUpdate()
    {
        if (phase == Phase.Inactive)
            return;

        float dt = IsSwordLinkVisible ? SwordFinisherCinematic.DeltaFor(owner) : Time.deltaTime;
        flash = Mathf.MoveTowards(flash, 0f, dt / lockFlashTime);
        if (IsSwordLinkVisible)
        {
            if (weaponAbility.ActiveArmamentId != "Sword" || !sword.ContinueLink(weaponAbility, ref phaseAge, dt, ChargeIntensity))
                Hide();
            return;
        }

        phaseAge += dt;
        recoil = Mathf.MoveTowards(recoil, 0f, dt / recoilTime);

        if (IsRifleStanceVisible || IsRailStanceVisible) return;
        if (IsSwordStanceVisible)
        {
            bool ending = phase == Phase.Ending;
            if (weaponAbility.ActiveArmamentId != "Sword" || (ending && (!sword.CanRecover || phaseAge >= .44f)))
                Hide();
            else
                sword.Draw(ending ? phaseAge : 0f, activeHeldShake != null, ChargeIntensity);
            return;
        }

        switch (phase)
        {
            case Phase.Charging:
                UpdateHammerAndBodyAnimation(dt);
                UpdateGroundEffects();
                break;

            case Phase.Ending:
                if (phaseAge >= EndDuration())
                {
                    Hide();
                    return;
                }
                break;
        }
    }

    private void UpdateHammerAndBodyAnimation(float dt)
    {
        if (!IsHammerActive)
        {
            RestoreIdleHammer();
            RestoreBodyPose();
            HideHammerChargeObjects();
            return;
        }

        HideIdleHammer();
        if (!hammerChargeRoot.activeSelf)
        {
            hammerChargeRoot.SetActive(true);
            if (hammerConvergeMotes != null)
            {
                hammerConvergeMotes.Clear(true);
                hammerConvergeMotes.Play(true);
            }
        }

        hammerBlend = Mathf.MoveTowards(hammerBlend, 1f, dt / 0.075f);
        int s = Mathf.Clamp(stage, 1, ClampCount);
        float ease = 1f - Mathf.Exp(-16f * dt);
        float now = Time.time;

        // 1) 본체 + 해머 단계별 목표 보간 (기본공격 콤보의 Scale/Tilt/Position 언어 적용)
        float tgtBx = BodyOffsetX[s];
        float tgtBy = BodyOffsetY[s];
        float tgtTilt = BodyTiltDeg[s];
        float tgtSx = CircleScaleX[s];
        float tgtSy = CircleScaleY[s];
        float tgtAngle = s < ClampCount ? Mathf.Lerp(HammerStageAngles[s], HammerStageAngles[s + 1], progress * 0.35f) : HammerStageAngles[ClampCount];
        float tgtScale = s < ClampCount ? Mathf.Lerp(HammerStageScales[s], HammerStageScales[s + 1], progress * 0.35f) : HammerStageScales[ClampCount];

        curBodyX = Mathf.Lerp(curBodyX, tgtBx, ease);
        curBodyY = Mathf.Lerp(curBodyY, tgtBy, ease);
        curBodyTilt = Mathf.Lerp(curBodyTilt, tgtTilt, ease);
        curCircleSx = Mathf.Lerp(curCircleSx, tgtSx, ease);
        curCircleSy = Mathf.Lerp(curCircleSy, tgtSy, ease);
        currentHammerAngle = Mathf.Lerp(currentHammerAngle, tgtAngle, hammerBlend < 0.99f ? hammerBlend : ease);
        currentHammerScale = Mathf.Lerp(currentHammerScale, tgtScale, hammerBlend < 0.99f ? hammerBlend : ease);
        bodyGearSpin += CircleSpinSpeed[s] * dt;

        // 2) 본체 + 해머 연동 진동 & 체결 리코일 스쿼시 & 단계별 호흡 맥동
        float freq = HammerVibFreqs[s];
        float waveX = Mathf.Sin(now * freq) + Mathf.Cos(now * freq * 1.67f) * 0.45f;
        float waveY = Mathf.Cos(now * freq * 1.29f) + Mathf.Sin(now * freq * 2.09f) * 0.35f;
        float hVx = waveX * HammerVibAmps[s];
        float hVy = waveY * HammerVibAmps[s];
        float bVx = waveX * BodyVibAmps[s];
        float bVy = waveY * BodyVibAmps[s];

        float breath = s >= 2 ? Mathf.Sin(now * (5.5f + s * 2.5f)) * (0.03f + (s - 2) * 0.03f) : 0f;
        float recoilSq = recoil * 0.18f;

        if (modelTransform != null)
        {
            modelTransform.localPosition = new Vector3(curBodyX + bVx, curBodyY - recoilSq * 0.40f + bVy, 0f);
            modelTransform.localRotation = Quaternion.Euler(0f, 0f, curBodyTilt);
            bodyPoseApplied = true;
        }
        if (circleTransform != null)
        {
            float sx = curCircleSx + recoilSq + breath;
            float sy = curCircleSy - recoilSq - breath;
            circleTransform.localScale = new Vector3(sx, sy, circleBaseScale.z);
            circleTransform.localRotation = Quaternion.Euler(0f, 0f, bodyGearSpin);
            bodyPoseApplied = true;
        }

        // 3) 메인 해머 거치 자세 & 위상별 발광색
        float rad = currentHammerAngle * Mathf.Deg2Rad;
        float grip = (0.06f + s * 0.025f) * hammerBlend;
        Vector3 mainPos = new Vector3(Mathf.Cos(rad) * grip + hVx, Mathf.Sin(rad) * grip + hVy, 0f);
        Quaternion mainRot = Quaternion.Euler(0f, 0f, currentHammerAngle - 90f);
        Vector3 mainScale = Vector3.one * currentHammerScale;

        if (hammerPivot != null)
        {
            hammerPivot.localPosition = mainPos;
            hammerPivot.localRotation = mainRot;
            hammerPivot.localScale = mainScale;
        }
        if (hammerMeshRenderer != null)
        {
            hammerMeshRenderer.GetPropertyBlock(block);
            block.SetColor(EmissionColorId, P1HammerEmission[s]);
            block.SetFloat(IntensityId, ChargeIntensity);
            hammerMeshRenderer.SetPropertyBlock(block);
        }

        // 4) 2~4단 3D 해머 다색 진동 잔상(Ghost Afterimages: 0 / 1 / 2 / 3겹)
        int desiredGhosts = s >= 4 ? 3 : (s == 3 ? 2 : (s == 2 ? 1 : 0));
        ActiveGhostCount = 0;
        if (hammerGhostPivots != null && hammerGhostRenderers != null)
        {
            int count = Mathf.Min(hammerGhostPivots.Length, hammerGhostRenderers.Length);
            for (int g = 0; g < count; g++)
            {
                bool show = g < desiredGhosts;
                if (hammerGhostPivots[g] == null || hammerGhostRenderers[g] == null) continue;
                hammerGhostPivots[g].gameObject.SetActive(show);
                if (!show) continue;

                ActiveGhostCount++;
                float mult = 1.4f + (g + 1) * 1.1f;
                float gx = hVx * mult + Mathf.Sin(now * 72f + (g + 1) * 2.1f) * (0.018f * s);
                float gy = hVy * mult + Mathf.Cos(now * 65f + (g + 1) * 2.7f) * (0.018f * s);
                hammerGhostPivots[g].localPosition = new Vector3(Mathf.Cos(rad) * grip + gx, Mathf.Sin(rad) * grip + gy, 0f);
                hammerGhostPivots[g].localRotation = mainRot;
                hammerGhostPivots[g].localScale = mainScale;

                hammerGhostRenderers[g].GetPropertyBlock(block);
                block.SetColor(EmissionColorId, (g & 1) == 0 ? P1GhostA[s] : P1GhostB[s]);
                block.SetFloat(BodyId, 0f);
                block.SetFloat(AlphaId, 0.38f / (g + 1));
                block.SetFloat(IntensityId, 1.85f);
                hammerGhostRenderers[g].SetPropertyBlock(block);
            }
        }

        // 5) 해머 헤드 중심 v5 P1 4톤 다층 동심원 수렴 파동 셰이더(화살표 ZERO · 월드 스케일 보정으로 반경 일정 유지)
        if (hammerOrb != null)
        {
            hammerOrb.enabled = true;
            float invScale = 1f / Mathf.Max(0.5f, currentHammerScale);
            float quadScale = (OrbHalfSize * 2f / QuadSize) * invScale;
            hammerOrb.transform.localScale = new Vector3(quadScale, quadScale, 1f);
            if (hammerPivot != null)
                hammerOrb.transform.localRotation = Quaternion.Inverse(hammerPivot.localRotation);

            hammerOrb.GetPropertyBlock(block);
            block.SetColor(OuterColorId, P1Outer[s]);
            block.SetColor(MidColorId, P1Mid[s]);
            block.SetColor(InnerColorId, P1Inner[s]);
            block.SetColor(CoreColorId, P1Core[s]);
            block.SetColor(DarkColorId, P1Dark[s]);
            block.SetFloat(StageId, s);
            block.SetFloat(ProgressId, progress);
            block.SetFloat(OrbRadiusId, 0.46f);
            block.SetFloat(AlphaId, hammerBlend);
            block.SetFloat(FlashId, flash);
            block.SetFloat(ClockId, now);
            hammerOrb.SetPropertyBlock(block);
        }

        // 6) 사방 수렴 스트림 (단계별 동심원 반경에 맞춰 Outer → Inner 복합색으로 흡입)
        if (hammerConvergeMotes != null)
        {
            float invScale = 1f / Mathf.Max(0.5f, currentHammerScale);
            float spawnR = HammerMoteRadii[s] * invScale;
            const float life = 0.26f;
            var main = hammerConvergeMotes.main;
            main.startColor = new ParticleSystem.MinMaxGradient(P1Outer[s], P1Inner[s]);
            main.startLifetime = life;
            main.startSpeed = -spawnR / life;
            var shape = hammerConvergeMotes.shape;
            shape.radius = spawnR;
            var emission = hammerConvergeMotes.emission;
            emission.rateOverTime = HammerMoteRates[s];
            if (!hammerConvergeMotes.isPlaying) hammerConvergeMotes.Play(true);
        }
    }

    private void UpdateGroundEffects()
    {
        bool grounded = owner != null && owner.IsGrounded;
        int s = Mathf.Clamp(stage, 1, ClampCount);

        if (groundAirflow != null)
        {
            bool wantAirflow = grounded && s >= 2;
            if (wantAirflow)
            {
                var main = groundAirflow.main;
                main.startColor = new ParticleSystem.MinMaxGradient(P1Outer[s], P1Inner[s]);
                var em = groundAirflow.emission;
                em.rateOverTime = AirflowRates[s];
                if (!groundAirflow.isPlaying) groundAirflow.Play(true);
            }
            else if (groundAirflow.isEmitting)
            {
                groundAirflow.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        if (groundDebris != null)
        {
            bool wantDebris = grounded && s >= 3;
            if (wantDebris)
            {
                var main = groundDebris.main;
                main.startColor = new ParticleSystem.MinMaxGradient(P1Mid[s], P1Core[s]);
                var em = groundDebris.emission;
                em.rateOverTime = DebrisRates[s];
                if (!groundDebris.isPlaying) groundDebris.Play(true);
            }
            else if (groundDebris.isEmitting)
            {
                groundDebris.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }

    private void StopGroundEffects(bool clear)
    {
        var behavior = clear ? ParticleSystemStopBehavior.StopEmittingAndClear : ParticleSystemStopBehavior.StopEmitting;
        if (groundAirflow != null) groundAirflow.Stop(true, behavior);
        if (groundDebris != null) groundDebris.Stop(true, behavior);
    }

    private void HideHammerChargeObjects()
    {
        ActiveGhostCount = 0;
        if (hammerGhostPivots != null)
        {
            for (int i = 0; i < hammerGhostPivots.Length; i++)
                if (hammerGhostPivots[i] != null) hammerGhostPivots[i].gameObject.SetActive(false);
        }
        if (hammerChargeRoot != null && hammerChargeRoot.activeSelf)
            hammerChargeRoot.SetActive(false);
        if (hammerConvergeMotes != null)
            hammerConvergeMotes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private void HideIdleHammer()
    {
        if (idleHammerHidden || idleHammerRenderers == null) return;
        for (int i = 0; i < idleHammerRenderers.Length; i++)
        {
            if (idleHammerRenderers[i] != null && idleHammerRenderers[i].enabled)
                idleHammerRenderers[i].enabled = false;
        }
        idleHammerHidden = true;
    }

    private void RestoreIdleHammer()
    {
        if (!idleHammerHidden || idleHammerRenderers == null) return;
        for (int i = 0; i < idleHammerRenderers.Length; i++)
        {
            if (idleHammerRenderers[i] != null)
                idleHammerRenderers[i].enabled = true;
        }
        idleHammerHidden = false;
    }

    private void RestoreBodyPose()
    {
        if (!bodyPoseApplied) return;
        if (modelTransform != null)
        {
            modelTransform.localPosition = Vector3.zero;
            modelTransform.localRotation = Quaternion.identity;
        }
        if (circleTransform != null)
        {
            circleTransform.localScale = circleBaseScale;
            circleTransform.localRotation = Quaternion.identity;
        }
        bodyPoseApplied = false;
    }

    private float EndDuration()
    {
        return endReason switch
        {
            EndReason.Fired => firedTime,
            EndReason.Disengaged => disengagedTime,
            _ => silentTime,
        };
    }

    private void Hide()
    {
        sword?.Hide();
        phase = Phase.Inactive;
        phaseAge = 0f;
        progress = flash = recoil = 0f;
        stage = lastTick = 0;
        atChargeCap = false;
        StopCameraShake();
        StopLoops();
        RestoreIdleHammer();
        RestoreBodyPose();
        HideHammerChargeObjects();
        StopGroundEffects(true);
        if (ring != null) ring.enabled = false;
        if (motes != null) motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (tickSparks != null) tickSparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private void ApplyStageColor()
    {
        int s = Mathf.Clamp(stage, 1, ClampCount);
        stageColor = gearUI != null ? gearUI.GetStageColor(s) : P1Mid[s];
    }

    private GearStagePresentation GetPresentation(int forStage)
    {
        if (data == null || data.gearStagePresentations == null)
            return null;

        int index = forStage - 1;
        return index >= 0 && index < data.gearStagePresentations.Length ? data.gearStagePresentations[index] : null;
    }

    private void StopCameraShake()
    {
        if (activeHeldShake == null) return;
        FeedbackPlayer fp = feedbackPlayer != null ? feedbackPlayer : FeedbackPlayer.Instance;
        if (fp != null)
            fp.EndHeldShake(activeHeldShake);
        activeHeldShake = null;
    }

    private void StopLoops()
    {
        if (SoundManager.Instance != null)
        {
            if (chargeLoop != null) SoundManager.Instance.StopLoop(chargeLoop);
            if (holdLoop != null) SoundManager.Instance.StopLoop(holdLoop);
        }
        chargeLoop = null;
        holdLoop = null;
    }
}
