using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// 지면 평탄화 공용 해머 리그. 3단은 히트스톱 뒤 폭발하고 4단은 착탄 뒤 기둥 소진까지 접지를 유지한다.
/// 중단·비활성화·풀 반환 경로에서 조작 중이던 모델, 감속, 음향, 잔해를 복구한다.
/// </summary>
[DefaultExecutionOrder(112)]
public sealed class HammerGroundFlatteningEffect : WorldEntityBase
{
    public enum Phase
    {
        None,
        Windup,
        Spin,
        Leap,
        Apex,
        Slam,
        HitStop,
        Impact,
        Recover,
        ExplosionTail
    }

    private struct SpinOrbitSample
    {
        public float Phi;
        public float Omega;
        public float Accel;
        public Vector3 GripPos;
        public Quaternion Rotation;
        public float EffectiveScale;
        public Vector3 TipLocal;
        public bool BehindBody;
    }

    // 셰이더 속성 ID
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private static readonly int BodyId = Shader.PropertyToID("_Body");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    private static readonly int OrbOuterColorId = Shader.PropertyToID("_OuterColor");
    private static readonly int OrbMidColorId = Shader.PropertyToID("_MidColor");
    private static readonly int OrbInnerColorId = Shader.PropertyToID("_InnerColor");
    private static readonly int OrbCoreColorId = Shader.PropertyToID("_CoreColor");
    private static readonly int OrbDarkColorId = Shader.PropertyToID("_DarkColor");
    private static readonly int OrbStageId = Shader.PropertyToID("_Stage");
    private static readonly int OrbProgressId = Shader.PropertyToID("_Progress");
    private static readonly int OrbAlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int OrbFlashId = Shader.PropertyToID("_Flash");
    private static readonly int OrbRadiusId = Shader.PropertyToID("_OrbRadius");
    private static readonly int OrbClockId = Shader.PropertyToID("_Clock");

    private static readonly int ArcHeadId = Shader.PropertyToID("_Head");
    private static readonly int ArcTailId = Shader.PropertyToID("_Tail");
    private static readonly int ArcAlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int ArcFlareId = Shader.PropertyToID("_Flare");
    private static readonly int ArcHalfMaskId = Shader.PropertyToID("_HalfMask");
    private static readonly int ArcTailColorId = Shader.PropertyToID("_TailColor");
    private static readonly int ArcHeadColorId = Shader.PropertyToID("_HeadColor");

    private static readonly int BlastAgeId = Shader.PropertyToID("_Age");
    private static readonly int BlastHitStopUId = Shader.PropertyToID("_HitStopU");
    private static readonly int BlastAlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int BlastRadiusId = Shader.PropertyToID("_MaxRadius");
    private static readonly int BlastHalfSizeId = Shader.PropertyToID("_HalfSize");

    // PlayerGearVisual Stage 3 완벽 계승 상수 (시안 A 확정 수치)
    private const float IdleAngle = 201.44f;
    private const float IdleScale = 1.30f;
    private const float Gear3BodyX = -0.27f;
    private const float Gear3BodyY = -0.11f;
    private const float Gear3BodyTilt = 19f;      // Unity +Z = 뒤로 젖힘
    private const float Gear3CircleSx = 1.68f;
    private const float Gear3CircleSy = 1.30f;
    private const float Gear3Angle = 128f;
    private const float Gear3Scale = 1.80f;
    private const float HammerTipAlong = 0.98f;
    private const float PerspectiveCamDist = 9.2f;
    private const float BlastTotalDuration = 0.82f;
    private const float ChargeLoopFadeDuration = 0.055f;
    private const float ChargeLoopStartOffset = 0.56f;
    private const float ChargeLoopSustainStart = 0.48f;
    private const float ChargeLoopCrossfadeTrigger = 0.72f;
    private const float ChargeLoopCrossfadeDuration = 0.14f;

    // 360° 3D 원심 회전 궤도 (시안 A: 피오나 정통 원심 분쇄)
    private const float OrbitRx = 2.38f;
    private const float OrbitRz = 1.72f;
    private const float OrbitTiltY = 0.42f;
    private const float DragPower = 2.15f;
    private const float SpinScaleStart = 1.80f;
    private const float SpinScaleEnd = 2.25f;
    private const float ApexScale = 2.60f;
    private const float SlamScale = 2.75f;
    private const float ImpactHammerAngle = -10f;

    // PlayerGearVisual Stage 3 4톤 스펙트럼 팔레트 (#7d34ff → #ff24a8 → #ff8be6 → #fff0fb)
    private static readonly Color Stage3Outer = new Color(0.490f, 0.204f, 1.000f, 1f);
    private static readonly Color Stage3Mid = new Color(1.000f, 0.141f, 0.659f, 1f);
    private static readonly Color Stage3Inner = new Color(1.000f, 0.545f, 0.902f, 1f);
    private static readonly Color Stage3Core = new Color(1.000f, 0.941f, 0.984f, 1f);
    private static readonly Color Stage3Dark = new Color(0.118f, 0.031f, 0.118f, 1f);

    private static readonly Color HammerEmissionStage3 = new Color(3.65f, 0.45f, 2.45f, 1f);
    private static readonly Color HammerEmissionSpin = new Color(3.95f, 0.65f, 2.85f, 1f);
    private static readonly Color HammerEmissionPeak = new Color(4.35f, 2.10f, 3.85f, 1f);
    private static readonly Color HammerEmissionIdle = new Color(3.56f, 0.42f, 2.30f, 1f);
    private static readonly Color GhostViolet = new Color(2.05f, 0.70f, 3.45f, 1f);
    private static readonly Color GhostMagenta = new Color(3.55f, 0.45f, 2.25f, 1f);

    [Header("3D Hammer & Wireframe Ghosts")]
    [SerializeField] private Transform hammerRigRoot;
    [SerializeField] private Transform hammerPivot;
    [SerializeField] private MeshRenderer hammerMeshRenderer;
    [SerializeField] private Transform[] ghostPivots;
    [SerializeField] private MeshRenderer[] ghostRenderers;

    [Header("VFX Renderers")]
    [SerializeField] private SpriteRenderer chargeOrbRenderer;
    [SerializeField] private SpriteRenderer spinArcBackRenderer;
    [SerializeField] private SpriteRenderer spinArcFrontRenderer;
    [SerializeField] private SpriteRenderer slamArcRenderer;
    [SerializeField] private SpriteRenderer blastRenderer;

    [Header("Motion Accent Particles")]
    [SerializeField] private ParticleSystem spinGroundSparks;
    [SerializeField] private ParticleSystem leapBurstParticles;

    [Header("Sound Layers (기존 검증 프로젝트 음원 + 시안 A 폭발 보강 레이어)")]
    [SerializeField] private SoundOptions chargeLoopSound;
    [SerializeField] private SoundOptions spinWhooshSound;
    [SerializeField] private SoundOptions spinSwingSound;
    [SerializeField] private SoundOptions leapSwingSound;
    [SerializeField] private SoundOptions slamTorchSound;
    [SerializeField] private SoundOptions impactCrunchSound;
    [SerializeField] private SoundOptions blastAddSound;
    [SerializeField] private SoundOptions blastCoreSound;
    [SerializeField] private SoundOptions blastHeavySound;
    [SerializeField] private SoundOptions blastGrenadeSound;

    private MaterialPropertyBlock block;
    private readonly SwordSkillInvulnerability invulnerability = new SwordSkillInvulnerability();
    private HammerGroundFlatteningWeaponSO sourceWeapon;
    private PlayerController ownerPlayer;
    private PlayerWeaponAbility attackAbility;
    private Transform modelTransform;
    private Transform circleTransform;
    private Transform hubTransform;
    private Vector3 circleBaseScale = new Vector3(1.5f, 1.5f, 1f);
    private Vector3 hubBaseScale = new Vector3(1.5f, 1.5f, 1f);
    private Vector3 hubBasePos = Vector3.zero;
    private SpriteRenderer[] idleHammerRenderers;
    private bool idleHammerHidden;
    private bool bodyPoseApplied;

    private Phase phase = Phase.None;
    private int lockedFacing = 1;
    private int activeGearStage = 3;
    private HammerGroundFlatteningColumn column;
    internal HammerGroundFlatteningColumn Column => activeGearStage == 4 ? column : null;
    private bool UsesChargeMix => Column != null && Column.HasChargeMix;
    private bool castFromGearCharge = true;
    private float skillElapsed;
    private float phaseElapsed;
    private float phaseDuration = 0.25f;
    private float bodyGearSpin;
    private float hitStopElapsed;
    private float hitStopDuration = 0.105f;
    private float blastAge = -1f;
    private float blastRadius = 5.5f;
    private Vector3 blastWorldPos;
    private bool blastAnchored;
    private bool slamSwingAudioPlayed;
    private bool impactCrunchPlayed;
    private bool detonationAudioPlayed;

    private readonly SeamlessChargeLoopPlayer chargeLoop = new SeamlessChargeLoopPlayer();
    private float chargePitchCurrent = 1.04f;
    private Coroutine delayedSpinSwingRoutine;
    private CinemachineImpulseManager.ImpulseEvent activeSpinRumble;

    // 검증·진단용 읽기 전용 상태
    public Phase CurrentPhase => phase;
    public int ActiveGearStage => activeGearStage;
    public bool CastFromGearCharge => castFromGearCharge;
    public bool IsRunning => phase != Phase.None && !isReturning;
    public bool IsHammerRigActive => hammerRigRoot != null && hammerRigRoot.gameObject.activeInHierarchy;
    public bool IsChargeOrbVisible => chargeOrbRenderer != null && chargeOrbRenderer.enabled && chargeOrbRenderer.gameObject.activeInHierarchy;
    public bool IsChargeLoopPlaying => chargeLoop.IsPlaying;
    public float CurrentChargeLoopVolume => chargeLoop.EffectiveVolume;
    public float CurrentChargeLoopPitch => chargeLoop.CurrentPitch;
    public int ChargeLoopCrossfadeCount => chargeLoop.CrossfadeCount;
    public bool ChargeLoopHitTailOrWrapped => chargeLoop.HitTailOrWrapped;
    public bool IsHammerBehindBody { get; private set; }
    public bool ObservedBehindBodyDuringSpin { get; private set; }
    public bool ObservedInFrontDuringSpin { get; private set; }
    public bool ObservedChargeOrbAcrossMotion { get; private set; }
    public bool HitStopPresented { get; private set; }
    public bool DetonationPresented { get; private set; }
    public bool SlamLandedOnGround { get; private set; }
    public bool ChargeLoopFadeStartedAtImpact { get; private set; }
    public bool IsExplosionVisible => (blastRenderer != null && blastRenderer.enabled) ||
        (Column != null && phase == Phase.Impact && DetonationPresented);
    public Vector3 BlastWorldPosition => blastWorldPos;
    public int HammerSortingOrder => hammerMeshRenderer != null ? hammerMeshRenderer.sortingOrder : 0;

    protected override void Awake()
    {
        base.Awake();
        block = new MaterialPropertyBlock();
        ResetAllVisuals();
    }

    public override void OnSpawnedFromPool()
    {
        base.OnSpawnedFromPool();
        invulnerability.End();
        StopSpinRumble();
        StopChargeLoopImmediate();
        RestoreIdleHammer();
        RestoreBodyPose();
        sourceWeapon = null;
        ownerPlayer = null;
        attackAbility = null;
        modelTransform = null;
        circleTransform = null;
        hubTransform = null;
        idleHammerRenderers = null;
        phase = Phase.None;
        skillElapsed = 0f;
        phaseElapsed = 0f;
        bodyGearSpin = 0f;
        hitStopElapsed = 0f;
        blastAge = -1f;
        blastAnchored = false;
        slamSwingAudioPlayed = false;
        impactCrunchPlayed = false;
        detonationAudioPlayed = false;
        IsHammerBehindBody = false;
        ObservedBehindBodyDuringSpin = false;
        ObservedInFrontDuringSpin = false;
        ObservedChargeOrbAcrossMotion = false;
        HitStopPresented = false;
        DetonationPresented = false;
        SlamLandedOnGround = false;
        ChargeLoopFadeStartedAtImpact = false;
        ResetAllVisuals();
    }

    private void OnDisable()
    {
        invulnerability.End();
        StopSpinRumble();
        StopChargeLoopImmediate();
        RestoreIdleHammer();
        RestoreBodyPose();
        ResetAllVisuals();
    }

    private void OnDestroy()
    {
        StopSpinRumble();
        StopChargeLoopImmediate();
        RestoreIdleHammer();
        RestoreBodyPose();
    }

    public void BeginSkill(CharacterController2D actor, HammerGroundFlatteningWeaponSO weapon, int facing, int gearStage, bool fromGearCharge, float explosionRadius)
    {
        owner = actor;
        ownerPlayer = actor as PlayerController;
        // 기어 차지·저장 중은 제외하고, 실제 발동한 3·4단계만 회수까지 보호한다.
        invulnerability.Begin(ownerPlayer);
        attackAbility = ownerPlayer != null && ownerPlayer.AbilityManager != null ? ownerPlayer.AbilityManager.AttackAbility : null;
        sourceWeapon = weapon;
        lockedFacing = facing >= 0 ? 1 : -1;
        activeGearStage = Mathf.Clamp(gearStage, 3, 4);
        if (activeGearStage == 4 && weapon.ColumnPrefab != null)
        {
            if (column == null) column = Instantiate(weapon.ColumnPrefab, transform);
            column.Begin(ownerPlayer, explosionRadius);
        }
        castFromGearCharge = fromGearCharge;
        blastRadius = Mathf.Max(1.5f, explosionRadius);

        skillElapsed = 0f;
        phaseElapsed = 0f;
        bodyGearSpin = 0f;
        hitStopElapsed = 0f;
        blastAge = -1f;
        blastAnchored = false;
        slamSwingAudioPlayed = false;
        impactCrunchPlayed = false;
        detonationAudioPlayed = false;
        IsHammerBehindBody = false;
        ObservedBehindBodyDuringSpin = false;
        ObservedInFrontDuringSpin = false;
        ObservedChargeOrbAcrossMotion = false;
        HitStopPresented = false;
        DetonationPresented = false;
        SlamLandedOnGround = false;
        ChargeLoopFadeStartedAtImpact = false;

        if (owner != null) transform.position = owner.transform.position;
        BindOwnerModel();
        HideIdleHammer();
        SetHammerRigVisible(true);
        if (!UsesChargeMix) StartChargeLoop();

        float wDur = Mathf.Max(0.01f, weapon != null ? weapon.windupTime : 0.02f);
        EnterPhase(Phase.Windup, wDur);
        EvaluateVisuals(0f);
    }

    public void EnterSpin(float duration)
    {
        EnterPhase(Phase.Spin, Mathf.Max(0.10f, duration));
        Vector3 pos = owner != null ? owner.transform.position : transform.position;
        // 4단계 시연 음원에는 회전·도약·휘두르기가 이미 들어 있다.
        if (!UsesChargeMix)
        {
            PlayOneShot(spinWhooshSound, pos);
            if (delayedSpinSwingRoutine != null) StopCoroutine(delayedSpinSwingRoutine);
            delayedSpinSwingRoutine = StartCoroutine(PlayDelayedClip(spinSwingSound, 0.12f));
        }

        // 초중량 해머 회전 시 묵직한 지속 진동(종료·중단 시 반드시 해제)
        StopSpinRumble();
        if (FeedbackPlayer.Instance != null)
            activeSpinRumble = FeedbackPlayer.Instance.BeginHeldShake(0.14f, pos);
    }

    public void EnterLeap(float duration)
    {
        StopSpinRumble();
        StopSpinGroundSparks();
        EnterPhase(Phase.Leap, Mathf.Max(0.08f, duration));
        Vector3 pos = owner != null ? owner.transform.position : transform.position;
        if (!UsesChargeMix) PlayOneShot(leapSwingSound, pos);

        if (leapBurstParticles != null)
        {
            Vector3 feet = pos + new Vector3(0f, -0.72f, 0f);
            leapBurstParticles.transform.position = feet;
            leapBurstParticles.Clear(true);
            leapBurstParticles.Play(true);
        }
    }

    public void EnterApex(float duration)
    {
        EnterPhase(Phase.Apex, Mathf.Max(activeGearStage == 4 ? .01f : .02f, duration));
    }

    public void EnterSlam(float expectedDuration)
    {
        EnterPhase(Phase.Slam, Mathf.Max(0.06f, expectedDuration));
        slamSwingAudioPlayed = false;
    }

    public void TriggerSlamSwingSound()
    {
        if (slamSwingAudioPlayed || UsesChargeMix) return;
        slamSwingAudioPlayed = true;
        PlayOneShot(slamTorchSound, owner != null ? owner.transform.position : transform.position);
    }

    internal void EnterColumnImpact(Vector3 point, float duration)
    {
        StopSpinRumble();
        StopSpinGroundSparks();
        SlamLandedOnGround = true;
        ChargeLoopFadeStartedAtImpact = true;
        FadeOutChargeLoop(ChargeLoopFadeDuration);
        blastWorldPos = point;
        blastAnchored = true;
        blastAge = .008f;
        EnterPhase(Phase.Impact, HammerGroundFlatteningColumn.Delay + duration);
        if (Column != null) column.Contact(point);
        EvaluateVisuals(0f);
    }

    internal void UpdateColumn(float age)
    {
        phaseElapsed = age;
        blastAge = .008f + age;
        if (Column != null) column.Advance(age);
    }

    internal void PulseColumn(int index)
    {
        DetonationPresented = true;
        if (Column != null) column.Pulse(index);
    }

    public void EnterHitStop(Vector3 impactWorldPos, float stopDuration, bool landedOnGround)
    {
        StopSpinRumble();
        StopSpinGroundSparks();
        TriggerSlamSwingSound();
        SlamLandedOnGround = landedOnGround;
        blastWorldPos = impactWorldPos;
        blastAnchored = true;
        hitStopDuration = Mathf.Max(0.02f, stopDuration);
        hitStopElapsed = 0f;
        blastAge = -1f;
        HitStopPresented = true;
        EnterPhase(Phase.HitStop, hitStopDuration);

        // 히트스톱 내파 수축 동안 기어 3단 차지음을 끊지 않고 최고압까지 유지한 뒤, 폭발 순간(EnterDetonation)에 자연 소멸한다.
        if (!impactCrunchPlayed)
        {
            impactCrunchPlayed = true;
            PlayOneShot(impactCrunchSound, impactWorldPos);
        }
        EvaluateVisuals(0f);
    }

    public void EnterDetonation(float holdDuration)
    {
        DetonationPresented = true;
        blastAge = 0.015f;
        EnterPhase(Phase.Impact, Mathf.Max(0.05f, holdDuration));

        // ★ 폭발 해방 순간까지 끊김 없이 이어지던 기어 3단 차지음을 폭발음과 함께 0.055s 자연 소멸!
        ChargeLoopFadeStartedAtImpact = true;
        FadeOutChargeLoop(ChargeLoopFadeDuration);

        if (!detonationAudioPlayed)
        {
            detonationAudioPlayed = true;
            PlayOneShot(blastGrenadeSound, blastWorldPos);
            PlayOneShot(blastAddSound, blastWorldPos);
            PlayOneShot(blastHeavySound, blastWorldPos);
            PlayOneShot(blastCoreSound, blastWorldPos);
        }
        EvaluateVisuals(0f);
    }

    public void EnterRecover(float duration)
    {
        if (activeGearStage == 4 && !blastAnchored) FadeOutChargeLoop(ChargeLoopFadeDuration);
        EnterPhase(Phase.Recover, Mathf.Max(0.08f, duration));
    }

    public void AbortFromOwner()
    {
        invulnerability.End();
        StopSpinRumble();
        StopChargeLoopImmediate();
        StopSpinGroundSparks();
        RestoreIdleHammer();
        RestoreBodyPose();
        ResetAllVisuals();
        phase = Phase.None;
        ReturnToPool();
    }

    internal void EndAttack()
    {
        if (phase == Phase.ExplosionTail) return;
        if (activeGearStage == 3 && (phase == Phase.Recover || phase == Phase.Impact)
            && blastAnchored && blastAge >= 0f && blastAge < BlastTotalDuration)
        {
            // 플레이어가 자유로워지는 순간 무적을 풀고, 지면 폭발 잔상만 유지한다.
            invulnerability.End();
            StopSpinRumble();
            StopChargeLoopImmediate();
            StopSpinGroundSparks();
            RestoreIdleHammer();
            RestoreBodyPose();
            HideMotionVisualsOnly();
            phase = Phase.ExplosionTail;
        }
        else AbortFromOwner();
    }

    private void FixedUpdate() => invulnerability.Hold();

    private void EnterPhase(Phase next, float duration)
    {
        phase = next;
        phaseElapsed = 0f;
        phaseDuration = Mathf.Max(0.01f, duration);
    }

    private void LateUpdate()
    {
        if (phase == Phase.None || isReturning) return;

        if (owner == null || !owner.gameObject.activeInHierarchy)
        {
            AbortFromOwner();
            return;
        }

        bool skillStillOwned = attackAbility != null
            && attackAbility.IsActive
            && attackAbility.SelectedWeaponView == sourceWeapon;

        if (!skillStillOwned && phase != Phase.ExplosionTail)
        {
            EndAttack();
            if (phase != Phase.ExplosionTail) return;
        }
        invulnerability.Hold();

        bool paused = GameTimeController.Instance != null && GameTimeController.Instance.IsPaused;
        float dt = Time.deltaTime;
        float unscaledDt = paused ? 0f : Time.unscaledDeltaTime;

        if (activeGearStage == 4 && phase == Phase.Impact)
        {
            // 4단계는 피해와 같은 시계로 UpdateColumn에서 자세와 폭발을 구동한다.
            dt = unscaledDt;
            skillElapsed += dt;
        }
        else if (phase == Phase.HitStop)
        {
            hitStopElapsed += unscaledDt;
            phaseElapsed = hitStopElapsed;
        }
        else
        {
            skillElapsed += dt;
            phaseElapsed += dt;
            if (blastAge >= 0f) blastAge += dt;
        }

        UpdateChargeLoopModulation(unscaledDt);

        if (phase != Phase.ExplosionTail)
            transform.position = owner.transform.position;

        EvaluateVisuals(dt);

        if (phase == Phase.ExplosionTail && (blastAge < 0f || blastAge >= BlastTotalDuration))
        {
            ResetAllVisuals();
            phase = Phase.None;
            ReturnToPool();
        }
    }

    private void EvaluateVisuals(float dt)
    {
        if (phase == Phase.ExplosionTail)
        {
            UpdateBlastRenderer();
            return;
        }

        Vector3 ownerPos = owner != null ? owner.transform.position : transform.position;
        int f = lockedFacing;
        float u = Mathf.Clamp01(phaseElapsed / phaseDuration);
        float clockNow = phase == Phase.HitStop ? Time.unscaledTime : skillElapsed;

        // 본체 & 3D 해머 기본값
        float bx = 0f, by = 0f, tilt = 0f, sx = circleBaseScale.x, sy = circleBaseScale.y;
        float bodyYaw = 0f;
        Vector3 hLocalPos = Vector3.zero;
        Quaternion hRot = Quaternion.Euler(0f, 0f, Gear3Angle - 90f);
        float hScale = Gear3Scale;
        float perspMul = 1f;
        Color hEmissive = HammerEmissionStage3;
        bool behindBody = false;

        int ghostCount = 0;
        Vector3[] ghostPositions = null;
        Quaternion[] ghostRotations = null;
        float[] ghostScales = null;
        bool[] ghostBehind = null;

        bool orbVisible = false;
        float orbStage = 3f, orbAlpha = 0f, orbProgress = 0.85f, orbRadius = 0.46f, orbScale = 1.0f, orbFlash = 0.15f;

        bool spinArcVisible = false;
        float spinArcHead = 180f, spinArcTail = 180f, spinArcAlpha = 0f;

        bool slamArcVisible = false;
        float slamHead = 152f, slamTail = 152f, slamAlpha = 0f;

        bool emitGroundSparks = false;

        switch (phase)
        {
            case Phase.Windup:
            {
                // 기어 3단계 자세 0ms 완벽 승계 (저장 스킬이면 0.02s 빠른 진입)
                float e = castFromGearCharge ? 1f : EaseOut(u, 2.2f);
                float vibX = (Mathf.Sin(clockNow * 74f) + Mathf.Cos(clockNow * 123f) * 0.45f) * 0.062f * e;
                float vibY = (Mathf.Cos(clockNow * 95f) + Mathf.Sin(clockNow * 155f) * 0.35f) * 0.062f * e;
                bx = Mathf.Lerp(0f, Gear3BodyX, e) + vibX * 0.55f;
                by = Mathf.Lerp(0f, Gear3BodyY, e) + vibY * 0.55f;
                tilt = Mathf.Lerp(0f, Gear3BodyTilt, e);
                sx = Mathf.Lerp(circleBaseScale.x, Gear3CircleSx, e);
                sy = Mathf.Lerp(circleBaseScale.y, Gear3CircleSy, e);
                bodyGearSpin += 195f * dt;

                float ang = Mathf.Lerp(160f, Gear3Angle, e);
                float rad = ang * Mathf.Deg2Rad;
                hLocalPos = new Vector3(Mathf.Cos(rad) * 0.135f + vibX, Mathf.Sin(rad) * 0.135f + vibY, 0f);
                hRot = Quaternion.Euler(0f, 0f, ang - 90f);
                hScale = Mathf.Lerp(1.52f, Gear3Scale, e);
                hEmissive = HammerEmissionStage3;

                orbVisible = true; orbStage = 3.0f; orbAlpha = e; orbProgress = 0.92f;
                orbRadius = 0.50f; orbScale = 1.06f; orbFlash = 0.25f;
                break;
            }
            case Phase.Spin:
            {
                // 콘티 1: 피오나식 360° 몸 회전 + 초중량 3D 해머 원심 회전 (앞: 원근 확대, 뒤: 몸 뒤 정렬!)
                SpinOrbitSample sp = SampleSpinOrbit(u);
                float bodyLeadU = Mathf.Clamp01(Mathf.Pow(u, 0.78f) * 1.04f);
                bodyYaw = bodyLeadU * Mathf.PI * 2f;

                float counterX = -Mathf.Cos(sp.Phi) * 0.24f * Mathf.Sin(u * Mathf.PI);
                float frontPull = Mathf.Max(0f, Mathf.Sin(sp.Phi));
                float coilLate = Smooth(Mathf.Clamp01((u - 0.74f) / 0.26f));

                bx = Mathf.Lerp(Gear3BodyX, 0f, Smooth(u * 2.0f)) + counterX;
                by = Mathf.Lerp(Gear3BodyY, -0.15f, Mathf.Sin(u * Mathf.PI * 0.82f));
                // Unity +Z = 뒤로 젖힘 → 해머가 우측(+cos)에 있을 때 몸은 뒤로(+tilt) 버팀!
                tilt = Mathf.Lerp(Gear3BodyTilt, 0f, Smooth(u * 2.2f)) + Mathf.Cos(sp.Phi) * 20f * Mathf.Sin(u * Mathf.PI);
                sx = Mathf.Lerp(1.66f, 1.78f, frontPull * 0.6f + coilLate * 0.5f);
                sy = Mathf.Lerp(1.32f, 1.20f, frontPull * 0.6f + coilLate * 0.5f);
                bodyGearSpin += (260f + sp.Omega * 420f) * dt;

                float vibAmp = (0.042f + sp.Omega * 0.014f) * (1f - u * 0.25f);
                Vector3 vib = new Vector3(Mathf.Sin(clockNow * 95f) * vibAmp, Mathf.Cos(clockNow * 112f) * vibAmp, 0f);
                hLocalPos = sp.GripPos + vib;
                hRot = sp.Rotation;
                hScale = sp.EffectiveScale;
                perspMul = PerspectiveCamDist / Mathf.Max(3.0f, PerspectiveCamDist + sp.TipLocal.z);
                behindBody = sp.BehindBody;
                hEmissive = Color.Lerp(HammerEmissionStage3, HammerEmissionSpin, u);

                if (behindBody) ObservedBehindBodyDuringSpin = true;
                else ObservedInFrontDuringSpin = true;

                // 3D 해머 회전 잔상 3겹
                ghostCount = 3;
                ghostPositions = new Vector3[3];
                ghostRotations = new Quaternion[3];
                ghostScales = new float[3];
                ghostBehind = new bool[3];
                float gStep = 0.048f / Mathf.Max(0.7f, Mathf.Sqrt(sp.Omega));
                for (int g = 0; g < 3; g++)
                {
                    float gu = Mathf.Max(0f, u - (g + 1) * gStep);
                    SpinOrbitSample gsp = SampleSpinOrbit(gu);
                    float gPersp = PerspectiveCamDist / Mathf.Max(3.0f, PerspectiveCamDist + gsp.TipLocal.z);
                    ghostPositions[g] = gsp.GripPos;
                    ghostRotations[g] = gsp.Rotation;
                    ghostScales[g] = gsp.EffectiveScale * gPersp * (1f - (g + 1) * 0.03f);
                    ghostBehind[g] = gsp.BehindBody;
                }

                // 360° 틸트 타원 궤도 리본(앞/뒤 분리) — phi: +180° → -180° (시계 방향 감김)
                float headDeg = sp.Phi * Mathf.Rad2Deg;
                float tailU = Mathf.Max(0f, u - 0.45f);
                float tailDeg = SampleSpinOrbit(tailU).Phi * Mathf.Rad2Deg;
                spinArcVisible = u > 0.04f;
                spinArcHead = headDeg;
                spinArcTail = tailDeg;
                spinArcAlpha = Mathf.Clamp01(u * 5.0f) * 0.92f;

                // 앞쪽 저공 통과 시 바닥 마찰 스파크
                emitGroundSparks = owner != null && owner.IsGrounded && frontPull > 0.35f;

                // 기어 3단 차지 상태 그대로 유지 + 강화!
                orbVisible = true;
                orbStage = Mathf.Lerp(3.0f, 3.55f, u);
                orbAlpha = 1f; orbProgress = 0.94f;
                orbRadius = Mathf.Lerp(0.50f, 0.68f, u);
                orbScale = Mathf.Lerp(1.08f, 1.34f, u) * perspMul;
                orbFlash = 0.25f + u * 0.25f;
                ObservedChargeOrbAcrossMotion = true;
                break;
            }
            case Phase.Leap:
            {
                // 콘티 2: 원심력 전환 수직 도약 + 거대 차지 해머 머리 뒤로 거치!
                float stretch = Mathf.Sin(u * Mathf.PI * 0.85f);
                bx = Mathf.Lerp(0f, -0.16f, EaseOut(u, 2.0f));
                by = Mathf.Lerp(-0.13f, 0f, EaseOut(u, 2.0f));
                tilt = Mathf.Lerp(0f, 26f, EaseOut(u, 1.8f)); // Unity +Z = 뒤로 젖힘
                sx = Mathf.Lerp(1.68f, 1.28f, stretch);
                sy = Mathf.Lerp(1.28f, 1.78f, stretch);
                bodyGearSpin += 520f * dt;

                SpinOrbitSample endSp = SampleSpinOrbit(1f);
                float endAng = Mathf.Atan2(endSp.TipLocal.y, endSp.TipLocal.x) * Mathf.Rad2Deg;
                float sm = Smooth(u);
                float curAng = Mathf.Lerp(endAng, 144f, sm);
                float rad = curAng * Mathf.Deg2Rad;
                float grip = Mathf.Lerp(new Vector2(endSp.GripPos.x, endSp.GripPos.y).magnitude, 0.44f, sm);
                float vib = Mathf.Sin(clockNow * 115f) * 0.035f * u;

                hLocalPos = new Vector3(
                    Mathf.Lerp(endSp.GripPos.x, Mathf.Cos(rad) * grip, sm) + vib,
                    Mathf.Lerp(endSp.GripPos.y, Mathf.Sin(rad) * grip, sm) - vib * 0.5f,
                    Mathf.Lerp(endSp.GripPos.z, -0.10f, sm));
                hRot = Quaternion.Euler(0f, 0f, curAng - 90f) * Quaternion.Euler(Mathf.Lerp(10f, -8f, sm), Mathf.Lerp(-14f, 12f, sm), 0f);
                hScale = Mathf.Lerp(endSp.EffectiveScale, ApexScale, sm);
                hEmissive = Color.Lerp(HammerEmissionSpin, HammerEmissionPeak, u * 0.75f);

                // 회전 잔여 꼬리 페이드 아웃
                if (u < 0.30f)
                {
                    spinArcVisible = true;
                    spinArcHead = -180f;
                    spinArcTail = Mathf.Lerp(-45f, -165f, u / 0.30f);
                    spinArcAlpha = (1f - u / 0.30f) * 0.75f;
                }

                ghostCount = 3;
                ghostPositions = new Vector3[3];
                ghostRotations = new Quaternion[3];
                ghostScales = new float[3];
                ghostBehind = new bool[3];
                for (int g = 0; g < 3; g++)
                {
                    float gu = Mathf.Max(0f, u - (g + 1) * 0.06f);
                    float gsm = Smooth(gu);
                    float gang = Mathf.Lerp(endAng, 144f, gsm);
                    float grad = gang * Mathf.Deg2Rad;
                    ghostPositions[g] = new Vector3(Mathf.Cos(grad) * grip, Mathf.Sin(grad) * grip, 0.04f);
                    ghostRotations[g] = Quaternion.Euler(0f, 0f, gang - 90f);
                    ghostScales[g] = Mathf.Lerp(endSp.EffectiveScale, ApexScale, gsm) * (1f - (g + 1) * 0.03f);
                }

                orbVisible = true;
                orbStage = Mathf.Lerp(3.55f, 3.88f, u);
                orbAlpha = 1f; orbProgress = 1f;
                orbRadius = Mathf.Lerp(0.68f, 0.84f, u);
                orbScale = Mathf.Lerp(1.34f, 1.58f, u);
                orbFlash = 0.45f + u * 0.25f;
                break;
            }
            case Phase.Apex:
            {
                // 정점 임계 응축 체공 (Apex Hang — 무게감과 긴장감의 정점!)
                float hang = EaseOut(u, 1.8f);
                bx = -0.16f - 0.06f * hang;
                by = 0.04f * Mathf.Sin(u * Mathf.PI);
                tilt = Mathf.Lerp(26f, 32f, hang);
                sx = Mathf.Lerp(1.36f, 1.24f, hang);
                sy = Mathf.Lerp(1.66f, 1.82f, hang);
                bodyGearSpin += 240f * dt;

                float curAng = Mathf.Lerp(144f, 152f, hang);
                float rad = curAng * Mathf.Deg2Rad;
                float vibX = Mathf.Sin(clockNow * 155f) * (0.048f + hang * 0.035f);
                float vibY = Mathf.Cos(clockNow * 178f) * (0.048f + hang * 0.035f);
                hLocalPos = new Vector3(Mathf.Cos(rad) * 0.44f + vibX, Mathf.Sin(rad) * 0.44f + vibY, -0.14f);
                hRot = Quaternion.Euler(0f, 0f, curAng - 90f) * Quaternion.Euler(-10f, 14f * hang, 0f);
                hScale = Mathf.Lerp(ApexScale, SlamScale, hang);
                hEmissive = HammerEmissionPeak;

                ghostCount = 2;
                ghostPositions = new Vector3[2];
                ghostRotations = new Quaternion[2];
                ghostScales = new float[2];
                ghostBehind = new bool[2];
                for (int g = 0; g < 2; g++)
                {
                    ghostPositions[g] = hLocalPos + new Vector3(vibX * (g + 1) * 1.9f, vibY * (g + 1) * 1.9f, 0.03f);
                    ghostRotations[g] = hRot;
                    ghostScales[g] = hScale * (1f + (g + 1) * 0.03f);
                }

                orbVisible = true; orbStage = 4.0f; orbAlpha = 1f; orbProgress = 1f;
                orbRadius = Mathf.Lerp(0.84f, 0.96f, hang);
                orbScale = Mathf.Lerp(1.58f, 1.78f, hang);
                orbFlash = 0.85f;
                break;
            }
            case Phase.Slam:
            {
                // 콘티 3a: 초가속 수직 내려찍기 (착탄 직전까지 차지 상태 유지!)
                float slamU = Mathf.Clamp01(phaseElapsed / phaseDuration);
                float sw = Mathf.Pow(slamU, 2.05f);
                bx = Mathf.Lerp(-0.20f, 0.22f, sw);
                by = Mathf.Lerp(0.04f, -0.10f, sw);
                tilt = Mathf.Lerp(32f, -30f, Mathf.Pow(slamU, 1.7f)); // 앞으로 강하게 숙임!
                sx = Mathf.Lerp(1.26f, 1.76f, sw);
                sy = Mathf.Lerp(1.80f, 1.22f, sw);
                bodyGearSpin += 720f * dt;

                float curAng = Mathf.Lerp(152f, ImpactHammerAngle, sw);
                float rad = curAng * Mathf.Deg2Rad;
                float grip = Mathf.Lerp(0.44f, 0.56f, sw);
                hLocalPos = new Vector3(Mathf.Cos(rad) * grip, Mathf.Sin(rad) * grip, -0.22f);
                hRot = Quaternion.Euler(0f, 0f, curAng - 90f) * Quaternion.Euler(0f, 22f * Mathf.Sin(slamU * Mathf.PI), 0f);
                hScale = SlamScale;
                hEmissive = HammerEmissionPeak;

                ghostCount = 4;
                ghostPositions = new Vector3[4];
                ghostRotations = new Quaternion[4];
                ghostScales = new float[4];
                ghostBehind = new bool[4];
                for (int g = 0; g < 4; g++)
                {
                    float gu = Mathf.Max(0f, slamU - (g + 1) * (activeGearStage == 4 ? .16f : .055f));
                    float gsw = Mathf.Pow(gu, 2.05f);
                    float gang = Mathf.Lerp(152f, ImpactHammerAngle, gsw);
                    float grad = gang * Mathf.Deg2Rad;
                    float gg = Mathf.Lerp(0.44f, 0.56f, gsw);
                    ghostPositions[g] = new Vector3(Mathf.Cos(grad) * gg, Mathf.Sin(grad) * gg, 0.02f);
                    ghostRotations[g] = Quaternion.Euler(0f, 0f, gang - 90f);
                    ghostScales[g] = SlamScale * (1f - (g + 1) * 0.025f);
                }

                orbVisible = true; orbStage = 4.0f; orbAlpha = 1f; orbProgress = 1f;
                orbRadius = 0.92f; orbScale = 1.72f; orbFlash = 0.92f;

                slamArcVisible = true;
                slamHead = curAng;
                slamTail = Mathf.Lerp(152f, 96f, Mathf.Pow(Mathf.Clamp01((slamU - 0.42f) / 0.58f), 1.4f));
                slamAlpha = Mathf.Min(1f, slamU * 4.5f);
                break;
            }
            case Phase.HitStop:
            {
                // 콘티 3b: 착탄 히트스톱! 해머가 바닥에 박혀 격렬히 떨리며 내파 수축!
                float stopVibX = Mathf.Sin(clockNow * 210f) * 0.075f;
                float stopVibY = Mathf.Cos(clockNow * 240f) * 0.055f;
                bx = 0.26f + stopVibX;
                by = -0.16f + stopVibY;
                tilt = -30f;
                sx = 1.94f;
                sy = 1.16f;

                float hAng = ImpactHammerAngle + Mathf.Sin(clockNow * 220f) * 2.0f;
                float rad = hAng * Mathf.Deg2Rad;
                hLocalPos = new Vector3(Mathf.Cos(rad) * 0.52f + stopVibX, Mathf.Sin(rad) * 0.52f + stopVibY, -0.16f);
                hRot = Quaternion.Euler(0f, 0f, hAng - 90f);
                hScale = SlamScale;
                hEmissive = new Color(5.0f, 3.8f, 4.8f, 1f);

                // 착탄 순간 차징 구체 해방 -> BlastQuad의 내파 수축으로 인계!
                orbVisible = false;
                slamArcVisible = true;
                slamHead = ImpactHammerAngle;
                slamTail = 96f;
                slamAlpha = 0.95f;
                break;
            }
            case Phase.Impact:
            {
                // 콘티 3c: 고밀도 응축 대폭발 해방!
                float sq = Mathf.Exp(-phaseElapsed * 11f);
                bx = 0.26f * sq;
                by = -0.16f * sq;
                tilt = Mathf.Lerp(-30f, -16f, Mathf.Clamp01(phaseElapsed / 0.28f));
                sx = circleBaseScale.x + sq * 0.44f;
                sy = circleBaseScale.y - sq * 0.34f;

                float rad = ImpactHammerAngle * Mathf.Deg2Rad;
                hLocalPos = new Vector3(Mathf.Cos(rad) * 0.52f, Mathf.Sin(rad) * 0.52f, -0.16f);
                hRot = Quaternion.Euler(0f, 0f, ImpactHammerAngle - 90f);
                hScale = Mathf.Lerp(SlamScale, 2.05f, Mathf.Clamp01(phaseElapsed / 0.32f));
                hEmissive = Color.Lerp(HammerEmissionPeak, HammerEmissionSpin, Mathf.Clamp01(phaseElapsed / 0.18f));

                orbVisible = false;
                slamArcVisible = phaseElapsed < 0.16f;
                slamHead = ImpactHammerAngle;
                slamTail = Mathf.Lerp(96f, 0f, Mathf.Clamp01(phaseElapsed / 0.16f));
                slamAlpha = Mathf.Clamp01(1f - phaseElapsed / 0.16f);
                break;
            }
            case Phase.Recover:
            {
                // 바닥에 박힌 거대 해머를 묵직하게 뽑아 올리며 대기 자세로 복귀
                float heave = Smooth(Mathf.Pow(u, 1.25f));
                bx = Mathf.Lerp(0.08f, 0f, heave);
                by = Mathf.Lerp(-0.04f, 0f, heave);
                tilt = Mathf.Lerp(-16f, 0f, heave);
                sx = Mathf.Lerp(1.56f, circleBaseScale.x, heave);
                sy = Mathf.Lerp(1.44f, circleBaseScale.y, heave);

                float hAng = Mathf.Lerp(ImpactHammerAngle, -158.56f, heave);
                float sRad = ImpactHammerAngle * Mathf.Deg2Rad;
                hLocalPos = Vector3.Lerp(new Vector3(Mathf.Cos(sRad) * 0.52f, Mathf.Sin(sRad) * 0.52f, -0.16f), Vector3.zero, heave);
                hRot = Quaternion.Euler(0f, 0f, hAng - 90f);
                hScale = Mathf.Lerp(2.05f, IdleScale, heave);
                hEmissive = Color.Lerp(HammerEmissionSpin, HammerEmissionIdle, heave);
                break;
            }
        }

        bool full = activeGearStage == 4;
        if (full && orbVisible)
        {
            hEmissive = new Color(3.90f, 1.35f, 3.55f, 1f);
            orbStage = 4f;
            orbProgress = 1f;
            orbFlash = .09f;
            orbRadius = .46f;
        }

        IsHammerBehindBody = behindBody;

        // 1) 본체 + 360° 회전 자세 적용
        ApplyBodyPose(bx, by, tilt, sx, sy, bodyYaw);

        // 2) 3D 해머 리그 적용 (2.5D 원근 스케일 + 앞/뒤 동적 깊이 정렬!)
        if (hammerRigRoot != null)
        {
            hammerRigRoot.position = modelTransform != null ? modelTransform.position : ownerPos;
            hammerRigRoot.localScale = new Vector3(f, 1f, 1f);
        }

        if (hammerPivot != null)
        {
            if (full && blastAnchored && (phase == Phase.Impact || phase == Phase.Recover))
            {
                // 손잡이가 흔들려도 해머 머리는 실제 바닥과 벽을 탐색한 착탄점에 남긴다.
                float hold = phase == Phase.Impact ? 1f : 1f - Smooth(u);
                float recoil = Column != null ? column.HammerRecoil() : 0f;
                hScale = Mathf.Lerp(hScale, SlamScale, hold);
                hRot *= Quaternion.Euler(0f, 0f, (7f + recoil) * hold);
                Vector3 head = hammerRigRoot.InverseTransformPoint(blastWorldPos + Vector3.up * .50f);
                Vector3 anchored = head - hRot * (Vector3.up * (SlamScale * HammerTipAlong));
                anchored.z = hLocalPos.z;
                hLocalPos = Vector3.Lerp(hLocalPos, anchored, hold);
            }
            hammerPivot.localPosition = hLocalPos;
            hammerPivot.localRotation = hRot;
            hammerPivot.localScale = Vector3.one * (hScale * perspMul);
        }

        if (hammerMeshRenderer != null)
        {
            hammerMeshRenderer.enabled = true;
            hammerMeshRenderer.sortingOrder = behindBody ? -1 : 4;
            hammerMeshRenderer.GetPropertyBlock(block);
            block.SetColor(EmissionColorId, hEmissive);
            block.SetFloat(BodyId, 1f);
            block.SetFloat(IntensityId, behindBody ? 1.10f : 1.48f);
            hammerMeshRenderer.SetPropertyBlock(block);
        }

        // 3) 3D 해머 다색 와이어프레임 잔상(최대 4겹)
        if (ghostPivots != null && ghostRenderers != null)
        {
            int maxG = Mathf.Min(ghostPivots.Length, ghostRenderers.Length);
            for (int i = 0; i < maxG; i++)
            {
                bool show = i < ghostCount && ghostPositions != null && i < ghostPositions.Length;
                if (ghostRenderers[i] != null) ghostRenderers[i].enabled = show;
                if (!show || ghostPivots[i] == null || ghostRenderers[i] == null) continue;

                bool gBehind = ghostBehind != null && i < ghostBehind.Length && ghostBehind[i];
                ghostPivots[i].localPosition = ghostPositions[i];
                ghostPivots[i].localRotation = ghostRotations[i];
                ghostPivots[i].localScale = Vector3.one * ghostScales[i];
                ghostRenderers[i].sortingOrder = gBehind ? -2 : 2;
                ghostRenderers[i].GetPropertyBlock(block);
                block.SetColor(EmissionColorId, (i & 1) == 0 ? GhostMagenta : GhostViolet);
                block.SetFloat(BodyId, 0f);
                block.SetFloat(IntensityId, (gBehind ? 0.65f : 0.95f) / (i + 1));
                ghostRenderers[i].SetPropertyBlock(block);
            }
        }

        // 4) 기어 3단 해머 헤드 추적 유체 차지 구체 (회전·도약·정점·강하 내내 유지·강화!)
        if (chargeOrbRenderer != null)
        {
            chargeOrbRenderer.enabled = orbVisible && orbAlpha > 0.01f;
            if (chargeOrbRenderer.enabled && hammerPivot != null)
            {
                Vector3 headWorld = hammerPivot.TransformPoint(new Vector3(0f, HammerTipAlong, 0f));
                chargeOrbRenderer.transform.position = headWorld;
                chargeOrbRenderer.transform.rotation = Quaternion.identity;
                chargeOrbRenderer.transform.localScale = Vector3.one * (full ? 9.2f / 6.2f : 1.48f * orbScale);
                if (Column != null) column.Charge(headWorld, clockNow);
                chargeOrbRenderer.sortingLayerName = behindBody ? "Player" : "Particle";
                chargeOrbRenderer.sortingOrder = behindBody ? -2 : 4;

                chargeOrbRenderer.GetPropertyBlock(block);
                block.SetColor(OrbOuterColorId, full ? new Color(.776f, .094f, .596f) : Stage3Outer);
                block.SetColor(OrbMidColorId, full ? new Color(1f, .235f, .784f) : Stage3Mid);
                block.SetColor(OrbInnerColorId, full ? new Color(.369f, .949f, 1f) : Stage3Inner);
                block.SetColor(OrbCoreColorId, full ? new Color(1f, 1f, 1f) : Stage3Core);
                block.SetColor(OrbDarkColorId, full ? new Color(.110f, .024f, .133f) : Stage3Dark);
                if (full) block.SetFloat(IntensityId, 1.2f);
                block.SetFloat(OrbStageId, orbStage);
                block.SetFloat(OrbProgressId, orbProgress);
                block.SetFloat(OrbAlphaId, behindBody ? orbAlpha * 0.72f : orbAlpha);
                block.SetFloat(OrbFlashId, orbFlash);
                block.SetFloat(OrbRadiusId, orbRadius);
                block.SetFloat(OrbClockId, clockNow);
                chargeOrbRenderer.SetPropertyBlock(block);
            }
        }

        // 5) 콘티 1 앞/뒤 분리 3D 원심 회전 리본 + 콘티 3 수직 내려찍기 리본
        UpdateSpinArcRenderers(ownerPos, f, spinArcVisible, spinArcHead, spinArcTail, spinArcAlpha);
        UpdateSlamArcRenderer(ownerPos, f, slamArcVisible, slamHead, slamTail, slamAlpha);

        // 6) 앞쪽 저공 회전 지면 마찰 스파크
        UpdateSpinGroundSparks(emitGroundSparks, ownerPos);

        // 7) 히트스톱 내파 수축 & 고밀도 응축 대폭발 쿼드
        UpdateBlastRenderer();
    }

    private SpinOrbitSample SampleSpinOrbit(float u)
    {
        float accel = 0.24f * u + 0.76f * Mathf.Pow(u, DragPower);
        float phi = Mathf.PI - accel * Mathf.PI * 2.0f; // +PI -> -PI
        float omega = 0.24f + 0.76f * DragPower * Mathf.Pow(Mathf.Max(0.02f, u), DragPower - 1f);

        float enterBlend = Smooth(Mathf.Clamp01(u / 0.16f));
        float exitLift = Smooth(Mathf.Clamp01((u - 0.78f) / 0.22f));

        float rScale = Mathf.Lerp(SpinScaleStart, SpinScaleEnd, Mathf.Pow(u, 0.85f));
        float rx = OrbitRx * Mathf.Lerp(0.86f, 1.06f, u);
        float rz = OrbitRz * enterBlend * (1f - exitLift * 0.55f);

        float g3Rad = Gear3Angle * Mathf.Deg2Rad;
        float g3Dist = 0.135f + HammerTipAlong * Gear3Scale;
        Vector3 g3Tip = new Vector3(Mathf.Cos(g3Rad) * g3Dist, Mathf.Sin(g3Rad) * g3Dist, 0f);

        Vector3 orbTip = new Vector3(
            Mathf.Cos(phi) * rx,
            -Mathf.Sin(phi) * 0.34f + Mathf.Cos(phi) * (-OrbitTiltY * 0.55f) + 0.18f + exitLift * 1.15f,
            -Mathf.Sin(phi) * rz); // sin(phi) > 0 -> z < 0 (카메라 앞!)

        Vector3 tip = Vector3.Lerp(g3Tip, orbTip, enterBlend);

        float g3StrikeRad = (Gear3Angle - 90f) * Mathf.Deg2Rad;
        Vector3 g3Strike = new Vector3(Mathf.Cos(g3StrikeRad), Mathf.Sin(g3StrikeRad), 0f);
        Vector3 orbTangent = new Vector3(
            Mathf.Sin(phi) * rx,
            Mathf.Cos(phi) * 0.34f + Mathf.Sin(phi) * (OrbitTiltY * 0.55f),
            Mathf.Cos(phi) * rz);
        Vector3 strikeHint = Vector3.Lerp(g3Strike, orbTangent, enterBlend);

        Vector3 dir = tip.sqrMagnitude > 1e-5f ? tip.normalized : Vector3.up;
        float gripDist = Mathf.Lerp(0.135f, 0.36f, enterBlend);
        Vector3 gripPos = new Vector3(dir.x * gripDist, dir.y * gripDist, dir.z * gripDist * 0.75f);
        Vector3 shaftVec = tip - gripPos;

        float desiredLen = shaftVec.magnitude;
        float effScale = Mathf.Max(rScale, desiredLen / HammerTipAlong);

        return new SpinOrbitSample
        {
            Phi = phi,
            Omega = omega,
            Accel = accel,
            GripPos = gripPos,
            Rotation = BuildRotationFromShaftAndStrike(shaftVec, strikeHint),
            EffectiveScale = effScale,
            TipLocal = tip,
            BehindBody = tip.z > 0.10f
        };
    }

    private static Quaternion BuildRotationFromShaftAndStrike(Vector3 shaftDir, Vector3 strikeHint)
    {
        Vector3 yAxis = shaftDir.sqrMagnitude > 1e-6f ? shaftDir.normalized : Vector3.up;
        Vector3 xOrtho = strikeHint - Vector3.Dot(strikeHint, yAxis) * yAxis;
        if (xOrtho.sqrMagnitude < 1e-5f)
            xOrtho = Mathf.Abs(yAxis.z) < 0.9f ? Vector3.Cross(Vector3.forward, yAxis) : Vector3.Cross(Vector3.right, yAxis);
        Vector3 xAxis = xOrtho.normalized;
        Vector3 zAxis = Vector3.Cross(xAxis, yAxis).normalized;
        if (zAxis.sqrMagnitude < 1e-5f) zAxis = Vector3.forward;
        return Quaternion.LookRotation(zAxis, yAxis);
    }

    private void UpdateSpinArcRenderers(Vector3 ownerPos, int f, bool visible, float headDeg, float tailDeg, float alpha)
    {
        UpdateSingleSpinArc(spinArcBackRenderer, ownerPos + new Vector3(0f, 0.10f, 0f), f, visible, headDeg, tailDeg, alpha * 0.65f, -1f);
        UpdateSingleSpinArc(spinArcFrontRenderer, ownerPos + new Vector3(0f, -0.04f, 0f), f, visible, headDeg, tailDeg, alpha, 1f);
    }

    private void UpdateSingleSpinArc(SpriteRenderer sr, Vector3 worldPos, int f, bool visible, float headDeg, float tailDeg, float alpha, float halfMask)
    {
        if (sr == null) return;
        sr.enabled = visible && alpha > 0.01f;
        if (!sr.enabled) return;

        sr.transform.position = worldPos;
        sr.transform.rotation = Quaternion.Euler(0f, 0f, f * -8f);
        // 2.5D 타원 원근(가로 넓고 세로 압축 · Y 반전으로 phi=+90° 앞쪽 스윕이 하단 전면(SpinArcFront), phi=-90° 뒤쪽 스윕이 상단 후면(SpinArcBack)에 정확히 정렬!)
        sr.transform.localScale = new Vector3(f * (7.8f / 6.2f), -(3.1f / 6.2f), 1f);

        sr.GetPropertyBlock(block);
        block.SetFloat(ArcHeadId, headDeg);
        block.SetFloat(ArcTailId, tailDeg);
        block.SetFloat(ArcAlphaId, alpha);
        block.SetFloat(ArcFlareId, 0.92f);
        block.SetFloat(ArcHalfMaskId, halfMask);
        block.SetColor(ArcTailColorId, Stage3Outer);
        block.SetColor(ArcHeadColorId, Stage3Inner);
        sr.SetPropertyBlock(block);
    }

    private void UpdateSlamArcRenderer(Vector3 ownerPos, int f, bool visible, float headDeg, float tailDeg, float alpha)
    {
        if (slamArcRenderer == null) return;
        slamArcRenderer.enabled = visible && alpha > 0.01f;
        if (!slamArcRenderer.enabled) return;

        slamArcRenderer.transform.position = ownerPos;
        slamArcRenderer.transform.rotation = Quaternion.identity;
        const float quadSpan = 9.6f;
        slamArcRenderer.transform.localScale = new Vector3(f * (quadSpan / 6.2f), quadSpan / 6.2f, 1f);

        slamArcRenderer.GetPropertyBlock(block);
        block.SetFloat(ArcHeadId, headDeg);
        block.SetFloat(ArcTailId, tailDeg);
        block.SetFloat(ArcAlphaId, alpha * 0.96f);
        block.SetFloat(ArcFlareId, 0.95f);
        block.SetFloat(ArcHalfMaskId, 0f);
        block.SetColor(ArcTailColorId, Stage3Mid);
        block.SetColor(ArcHeadColorId, Color.white);
        slamArcRenderer.SetPropertyBlock(block);
    }

    private void UpdateSpinGroundSparks(bool emit, Vector3 ownerPos)
    {
        if (spinGroundSparks == null) return;
        if (emit && hammerPivot != null)
        {
            Vector3 headWorld = hammerPivot.TransformPoint(new Vector3(0f, HammerTipAlong, 0f));
            spinGroundSparks.transform.position = new Vector3(headWorld.x, ownerPos.y - 0.72f, 0f);
            if (!spinGroundSparks.isEmitting) spinGroundSparks.Play(true);
        }
        else if (spinGroundSparks.isEmitting)
        {
            spinGroundSparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    private void StopSpinGroundSparks()
    {
        if (spinGroundSparks != null)
            spinGroundSparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private void UpdateBlastRenderer()
    {
        if (blastRenderer == null) return;
        bool inStop = phase == Phase.HitStop && blastAnchored;
        bool full = activeGearStage == 4;
        bool inBlast = blastAnchored && blastAge >= 0f && blastAge <= (full ? .62f : BlastTotalDuration);
        bool show = inStop || inBlast;
        blastRenderer.enabled = show;
        if (!show) return;

        float halfSize = full ? 7.4f * blastRadius / 5.5f : Mathf.Max(7.4f, blastRadius + 1.9f);
        float fullSpan = halfSize * 2f;
        // UV.y = 0.18이 바닥(world y=0) -> 쿼드 중심은 +0.32 * fullSpan 위
        blastRenderer.transform.position = blastWorldPos + new Vector3(0f, 0.32f * fullSpan, 0f);
        blastRenderer.transform.rotation = Quaternion.identity;
        float quadScale = fullSpan / 6.2f;
        blastRenderer.transform.localScale = new Vector3(quadScale, quadScale, 1f);

        blastRenderer.GetPropertyBlock(block);
        block.SetFloat(BlastHitStopUId, inStop ? Mathf.Clamp01(hitStopElapsed / Mathf.Max(0.01f, hitStopDuration)) : -1f);
        block.SetFloat(BlastAgeId, inStop ? -1f : blastAge);
        float opacity = full ? .67f * (1f - .62f * Smooth((blastAge - .095f) / .175f))
            * (1f - Smooth((blastAge - .30f) / .32f)) : 1f;
        block.SetFloat(BlastAlphaId, opacity);
        block.SetFloat(BlastRadiusId, blastRadius);
        block.SetFloat(BlastHalfSizeId, halfSize);
        blastRenderer.SetPropertyBlock(block);
    }

    // =========================================================================
    // 사운드 제어 (기어 3단 차지 듀얼 보이스 무중단 루프 → 폭발 순간 0.055s 자연 소멸 + 중량 폭발 레이어)
    // =========================================================================
    private void StartChargeLoop()
    {
        StopChargeLoopOnly();
        if (SoundManager.Instance == null || chargeLoopSound == null || chargeLoopSound.clip == null) return;
        Vector3 pos = owner != null ? owner.transform.position : transform.position;
        Transform follow = owner != null ? owner.transform : transform;
        chargePitchCurrent = 1.04f;
        chargeLoop.Start(
            chargeLoopSound,
            pos,
            follow,
            ChargeLoopStartOffset,
            ChargeLoopSustainStart,
            ChargeLoopCrossfadeTrigger,
            ChargeLoopCrossfadeDuration,
            1.02f,
            chargePitchCurrent);
    }

    private void UpdateChargeLoopModulation(float unscaledDt)
    {
        if (!chargeLoop.IsPlaying) return;
        if (chargeLoop.IsFadingOut)
        {
            chargeLoop.Update(unscaledDt, 0f, chargePitchCurrent);
            return;
        }

        float targetPitch = phase switch
        {
            Phase.Spin => 1.12f,
            Phase.Leap => 1.22f,
            Phase.Apex => 1.30f,
            Phase.Slam => 1.36f,
            Phase.HitStop => 1.42f,
            _ => 1.04f
        };
        float targetVolMul = phase switch
        {
            Phase.Spin => 1.10f,
            Phase.Leap => 1.20f,
            Phase.Apex => 1.28f,
            Phase.Slam => 1.35f,
            Phase.HitStop => 1.42f,
            _ => 1.02f
        };
        chargePitchCurrent = Mathf.MoveTowards(chargePitchCurrent, targetPitch, unscaledDt * 2.4f);
        chargeLoop.Update(unscaledDt, targetVolMul, chargePitchCurrent);
    }

    private void FadeOutChargeLoop(float fadeSec)
    {
        chargeLoop.BeginFadeOut(fadeSec);
    }

    private void StopChargeLoopOnly()
    {
        chargeLoop.StopImmediate();
    }

    private void StopChargeLoopImmediate()
    {
        StopChargeLoopOnly();
        if (delayedSpinSwingRoutine != null) { StopCoroutine(delayedSpinSwingRoutine); delayedSpinSwingRoutine = null; }
    }

    private IEnumerator PlayDelayedClip(SoundOptions opt, float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        delayedSpinSwingRoutine = null;
        if (phase != Phase.None && !isReturning)
            PlayOneShot(opt, owner != null ? owner.transform.position : transform.position);
    }

    private static void PlayOneShot(SoundOptions opt, Vector3 pos)
    {
        if (SoundManager.Instance != null && opt != null && opt.clip != null && opt.volume > 0.0001f)
            SoundManager.Instance.PlaySound(opt, pos);
    }

    private void StopSpinRumble()
    {
        if (activeSpinRumble == null) return;
        if (FeedbackPlayer.Instance != null)
            FeedbackPlayer.Instance.EndHeldShake(activeSpinRumble);
        activeSpinRumble = null;
    }

    // =========================================================================
    // 본체·대기 해머 모델 안전한 숨김/복구 (Animator Rebind 오염 0%)
    // =========================================================================
    private void BindOwnerModel()
    {
        RestoreIdleHammer();
        RestoreBodyPose();
        modelTransform = null;
        circleTransform = null;
        hubTransform = null;
        idleHammerRenderers = null;

        if (owner == null || owner.model == null) return;
        modelTransform = owner.model.transform;
        circleTransform = modelTransform.Find("Circle");
        if (circleTransform != null) circleBaseScale = circleTransform.localScale;
        hubTransform = modelTransform.Find("Hub");
        if (hubTransform != null)
        {
            hubBaseScale = hubTransform.localScale;
            hubBasePos = hubTransform.localPosition;
        }
        Transform idleModel = modelTransform.Find("WeaponModel/HammerModel");
        if (idleModel != null) idleHammerRenderers = idleModel.GetComponentsInChildren<SpriteRenderer>(true);
    }

    private void HideIdleHammer()
    {
        if (idleHammerHidden || idleHammerRenderers == null) return;
        for (int i = 0; i < idleHammerRenderers.Length; i++)
            if (idleHammerRenderers[i] != null) idleHammerRenderers[i].enabled = false;
        idleHammerHidden = true;
    }

    private void RestoreIdleHammer()
    {
        if (!idleHammerHidden) return;
        idleHammerHidden = false;
        if (idleHammerRenderers == null) return;
        for (int i = 0; i < idleHammerRenderers.Length; i++)
            if (idleHammerRenderers[i] != null) idleHammerRenderers[i].enabled = true;
    }

    private void ApplyBodyPose(float bx, float by, float tiltDeg, float sx, float sy, float bodyYaw)
    {
        if (modelTransform == null) return;
        float yawSquash = 1f - 0.14f * Mathf.Abs(Mathf.Sin(bodyYaw));
        modelTransform.localPosition = new Vector3(bx, by, 0f);
        modelTransform.localRotation = Quaternion.Euler(0f, 0f, tiltDeg);

        if (circleTransform != null)
        {
            circleTransform.localScale = new Vector3(sx * yawSquash, sy, circleBaseScale.z);
            circleTransform.localRotation = Quaternion.Euler(0f, 0f, -bodyGearSpin);
        }
        if (hubTransform != null)
        {
            float cosY = Mathf.Cos(bodyYaw);
            float hubScaleX = hubBaseScale.x * (0.48f + 0.52f * Mathf.Abs(cosY));
            hubTransform.localScale = new Vector3(hubScaleX, hubBaseScale.y * (sy / Mathf.Max(0.5f, circleBaseScale.y)), hubBaseScale.z);
            hubTransform.localPosition = hubBasePos + new Vector3(Mathf.Sin(bodyYaw) * 0.08f, 0f, 0f);
        }
        bodyPoseApplied = true;
    }

    private void RestoreBodyPose()
    {
        if (!bodyPoseApplied) return;
        bodyPoseApplied = false;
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
        if (hubTransform != null)
        {
            hubTransform.localScale = hubBaseScale;
            hubTransform.localPosition = hubBasePos;
        }
    }

    private void SetHammerRigVisible(bool visible)
    {
        if (hammerRigRoot != null && hammerRigRoot.gameObject.activeSelf != visible)
            hammerRigRoot.gameObject.SetActive(visible);
    }

    private void HideMotionVisualsOnly()
    {
        SetHammerRigVisible(false);
        if (hammerMeshRenderer != null) hammerMeshRenderer.enabled = false;
        if (ghostRenderers != null)
            for (int i = 0; i < ghostRenderers.Length; i++)
                if (ghostRenderers[i] != null) ghostRenderers[i].enabled = false;
        if (chargeOrbRenderer != null) chargeOrbRenderer.enabled = false;
        if (spinArcBackRenderer != null) spinArcBackRenderer.enabled = false;
        if (spinArcFrontRenderer != null) spinArcFrontRenderer.enabled = false;
        if (slamArcRenderer != null) slamArcRenderer.enabled = false;
        StopSpinGroundSparks();
    }

    private void ResetAllVisuals()
    {
        HideMotionVisualsOnly();
        if (column != null) column.gameObject.SetActive(false);
        if (activeGearStage == 4 && chargeOrbRenderer != null) chargeOrbRenderer.SetPropertyBlock(null);
        if (blastRenderer != null) blastRenderer.enabled = false;
        if (leapBurstParticles != null) leapBurstParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private static float Smooth(float u)
    {
        u = Mathf.Clamp01(u);
        return u * u * (3f - 2f * u);
    }

    private static float EaseOut(float u, float p) => 1f - Mathf.Pow(1f - Mathf.Clamp01(u), p);
}
