using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 해머 기어 2단계 [기동타격] 3D 해머·플레이어 코어 중심 차지 크래시 바람 원뿔·기어 2단 동심 유체 충전 파동·
/// 2.5D 상향/내려찍기 궤적·응축 유체 파동 대폭발·끊김 없는 차징 지속 루프 사운드를 통합 제어하는 풀링 연출 개체.
/// - CounterShield.cs와 동일하게 Player.prefab 계층을 건드리지 않고, 대기 HammerModel은 SpriteRenderer.enabled로만 숨긴다.
/// - 종료·인터럽트·대시/점프 캔슬·비활성화·풀 반환 시 모든 적 강제 이동·차징 루프 사운드·본체 자세·대기 해머를 즉시 원복한다.
/// </summary>
[DefaultExecutionOrder(112)]
public sealed class HammerMobileStrikeEffect : WorldEntityBase
{
    public enum Phase
    {
        None,
        Windup,
        Tackle,
        TackleBrake,
        Uppercut,
        Apex,
        Slam,
        Impact,
        Recover,
        ExplosionTail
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

    private static readonly int WindAlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int WindGrowId = Shader.PropertyToID("_Grow");
    private static readonly int WindFlowClockId = Shader.PropertyToID("_FlowClock");
    private static readonly int WindFloorLocalYId = Shader.PropertyToID("_FloorLocalY");
    private static readonly int WindFloorProxId = Shader.PropertyToID("_FloorProximity");

    private static readonly int ArcHeadId = Shader.PropertyToID("_Head");
    private static readonly int ArcTailId = Shader.PropertyToID("_Tail");
    private static readonly int ArcAlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int ArcFlareId = Shader.PropertyToID("_Flare");
    private static readonly int ArcTailColorId = Shader.PropertyToID("_TailColor");
    private static readonly int ArcHeadColorId = Shader.PropertyToID("_HeadColor");

    private static readonly int BlastAgeId = Shader.PropertyToID("_Age");
    private static readonly int BlastAlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int BlastRadiusId = Shader.PropertyToID("_MaxRadius");
    private static readonly int BlastHalfSizeId = Shader.PropertyToID("_HalfSize");

    // v4 확정 기하·스펙트럼 팔레트 상수(PlayerGearVisual Stage 2 계승)
    private const float IdleAngle = 201.44f;
    private const float IdleScale = 1.30f;
    private const float Gear2Angle = 136f;
    private const float Gear2Scale = 1.64f;
    private const float HammerTipAlong = 0.98f;
    private const float BlastTotalDuration = 0.58f;
    private const float ChargeLoopFadeDuration = 0.05f;
    private const float ChargeRiseStartOffset = 0.08f;
    private const float ChargeRiseLoopStart = 0.45f;
    private const float ChargeRiseLoopEnd = 0.95f;
    private const float ChargeRiseStartVolRatio = 0.1875f; // 0.18 / 0.96
    private const float ChargeRiseStartPitch = 0.96f;
    private const float ChargeRiseEndPitch = 1.26f;

    private static readonly Color Gear2Outer = new Color(0.149f, 0.776f, 1.000f, 1f); // #26c6ff
    private static readonly Color Gear2Mid = new Color(0.612f, 0.302f, 1.000f, 1f);   // #9c4dff
    private static readonly Color Gear2Inner = new Color(1.000f, 0.310f, 0.824f, 1f); // #ff4fd2
    private static readonly Color Gear2Core = new Color(0.957f, 0.902f, 1.000f, 1f);  // #f4e6ff
    private static readonly Color Gear2Dark = new Color(0.071f, 0.039f, 0.149f, 1f);  // #120a26

    private static readonly Color HammerEmissionCharge = new Color(2.35f, 0.95f, 3.55f, 1f);
    private static readonly Color HammerEmissionUpper = new Color(3.45f, 0.75f, 3.25f, 1f);
    private static readonly Color HammerEmissionPeak = new Color(4.05f, 2.40f, 4.10f, 1f);
    private static readonly Color GhostCyan = new Color(0.55f, 2.65f, 3.65f, 1f);
    private static readonly Color GhostOrchid = new Color(3.45f, 0.80f, 2.85f, 1f);

    [Header("3D Hammer & Ghosts")]
    [SerializeField] private Transform hammerRigRoot;
    [SerializeField] private Transform hammerPivot;
    [SerializeField] private MeshRenderer hammerMeshRenderer;
    [SerializeField] private Transform[] ghostPivots;
    [SerializeField] private MeshRenderer[] ghostRenderers;

    [Header("VFX Renderers")]
    [SerializeField] private SpriteRenderer chargeOrbRenderer;
    [SerializeField] private SpriteRenderer windProwRenderer;
    [SerializeField] private SpriteRenderer upperArcRenderer;
    [SerializeField] private SpriteRenderer slamArcRenderer;
    [SerializeField] private SpriteRenderer blastRenderer;

    [Header("Sound Layers (D1 Clean Tackle + Suite C Brake/Uppercut/Slam/Blast + Rising Gear Charge)")]
    [SerializeField] private SoundOptions chargeLoopSound;
    [SerializeField] private SoundOptions tackleSound;
    [SerializeField] private SoundOptions brakeSound;
    [SerializeField] private SoundOptions gatherHitSound;
    [SerializeField] private SoundOptions uppercutTorchSound;
    [SerializeField] private SoundOptions uppercutCoreSound;
    [SerializeField] private SoundOptions slamCoreSound;
    [SerializeField] private SoundOptions slamTorchSound;
    [SerializeField] private SoundOptions blastGrenadeSound;
    [SerializeField] private SoundOptions blastCoreSound;

    private MaterialPropertyBlock block;
    private HammerMobileStrikeWeaponSO sourceWeapon;
    private PlayerController ownerPlayer;
    private PlayerWeaponAbility attackAbility;
    private Transform modelTransform;
    private Transform circleTransform;
    private Vector3 circleBaseScale = new Vector3(1.5f, 1.5f, 1f);
    private SpriteRenderer[] idleHammerRenderers;
    private bool idleHammerHidden;
    private bool bodyPoseApplied;

    private readonly List<EnemyController> carriedEnemies = new List<EnemyController>(8);
    private readonly SwordSkillInvulnerability invulnerability = new SwordSkillInvulnerability();

    private Phase phase = Phase.None;
    private int lockedFacing = 1;
    private float skillElapsed;
    private float phaseElapsed;
    private float phaseDuration = 0.25f;
    private float dashDistanceMoved;
    private float blastAge = -1f;
    private float blastRadius = 4.2f;
    private Vector3 blastWorldPos;
    private bool blastAnchored;
    private bool slamSwingAudioPlayed;
    private bool impactAudioPlayed;

    private SoundHandle activeChargeLoop;
    private float chargeLoopBaseVolume = 0.96f;
    private float chargeRiseElapsed;
    private float chargeRiseSpan = 0.53f;
    private Coroutine chargeFadeRoutine;
    private Coroutine delayedUppercutRoutine;
    private Coroutine delayedSlamTorchRoutine;

    // 검증·진단용 읽기 전용 상태
    public Phase CurrentPhase => phase;
    public bool IsRunning => phase != Phase.None && !isReturning;
    public bool IsHammerRigActive => hammerRigRoot != null && hammerRigRoot.gameObject.activeInHierarchy;
    public bool IsChargeOrbVisible => chargeOrbRenderer != null && chargeOrbRenderer.enabled && chargeOrbRenderer.gameObject.activeInHierarchy;
    public bool IsWindProwVisible => windProwRenderer != null && windProwRenderer.enabled && windProwRenderer.gameObject.activeInHierarchy;
    public bool IsExplosionVisible => blastRenderer != null && blastRenderer.enabled && blastAge >= 0f && blastAge <= BlastTotalDuration;
    public bool IsChargeLoopPlaying => activeChargeLoop != null && activeChargeLoop.IsValid;
    public float CurrentChargeLoopVolume => (activeChargeLoop != null && activeChargeLoop.IsValid && activeChargeLoop.GetSource() != null) ? activeChargeLoop.GetSource().volume : 0f;
    public float CurrentChargeLoopPitch => (activeChargeLoop != null && activeChargeLoop.IsValid && activeChargeLoop.GetSource() != null) ? activeChargeLoop.GetSource().pitch : 0f;
    public bool ChargeLoopFadeStartedAtImpact { get; private set; }
    public bool SlamLandedOnGround { get; private set; }
    public Vector3 WindProwWorldPosition => windProwRenderer != null ? windProwRenderer.transform.position : transform.position;
    public Vector3 BlastWorldPosition => blastWorldPos;
    public int CarriedEnemyCount => carriedEnemies.Count;
    /// <summary>기동타격 실행 중 플레이어 무적을 쥐고 있는지.</summary>
    public bool IsInvulnerable => invulnerability.Active;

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
        ReleaseAllCarriedEnemies(false);
        StopChargeLoopImmediate();
        RestoreIdleHammer();
        RestoreBodyPose();
        sourceWeapon = null;
        ownerPlayer = null;
        attackAbility = null;
        modelTransform = null;
        circleTransform = null;
        idleHammerRenderers = null;
        phase = Phase.None;
        skillElapsed = 0f;
        phaseElapsed = 0f;
        dashDistanceMoved = 0f;
        blastAge = -1f;
        blastAnchored = false;
        slamSwingAudioPlayed = false;
        impactAudioPlayed = false;
        ChargeLoopFadeStartedAtImpact = false;
        SlamLandedOnGround = false;
        ResetAllVisuals();
    }

    private void OnDisable()
    {
        invulnerability.End();
        ReleaseAllCarriedEnemies(false);
        StopChargeLoopImmediate();
        RestoreIdleHammer();
        RestoreBodyPose();
        ResetAllVisuals();
    }

    public void BeginSkill(CharacterController2D actor, HammerMobileStrikeWeaponSO weapon, int facing, float explosionRadius)
    {
        owner = actor;
        ownerPlayer = actor as PlayerController;
        attackAbility = ownerPlayer != null && ownerPlayer.AbilityManager != null ? ownerPlayer.AbilityManager.AttackAbility : null;
        sourceWeapon = weapon;
        lockedFacing = facing >= 0 ? 1 : -1;
        blastRadius = Mathf.Max(1.0f, explosionRadius);
        skillElapsed = 0f;
        phaseElapsed = 0f;
        dashDistanceMoved = 0f;
        blastAge = -1f;
        blastAnchored = false;
        slamSwingAudioPlayed = false;
        impactAudioPlayed = false;
        ChargeLoopFadeStartedAtImpact = false;
        SlamLandedOnGround = false;

        if (owner != null) transform.position = owner.transform.position;
        if (ownerPlayer != null) invulnerability.Begin(ownerPlayer);
        BindOwnerModel();
        HideIdleHammer();
        SetHammerRigVisible(true);
        // 돌진 중에는 차징 루프를 재생하지 않고, 상향 쳐올리기 개시 시점부터 상승 차징을 시작한다.
        StopChargeLoopImmediate();
        EnterPhase(Phase.Windup, Mathf.Max(0.01f, weapon != null ? weapon.windupTime : 0.025f));
        EvaluateVisuals(0f);
    }

    public void EnterTackle(float duration)
    {
        EnterPhase(Phase.Tackle, Mathf.Max(0.05f, duration));
        dashDistanceMoved = 0f;
        PlayOneShot(tackleSound, owner != null ? owner.transform.position : transform.position);
    }

    public void EnterTackleBrake(float duration)
    {
        EnterPhase(Phase.TackleBrake, Mathf.Max(0.02f, duration));
        PlayOneShot(brakeSound, owner != null ? owner.transform.position : transform.position);
    }

    public void ReportDashProgress(float movedDistance)
    {
        dashDistanceMoved = Mathf.Max(0f, movedDistance);
    }

    public void NotifyTackleGatherHit(Vector3 worldPos)
    {
        PlayOneShot(gatherHitSound, worldPos);
    }

    public void EnterUppercut(float duration)
    {
        EnterPhase(Phase.Uppercut, Mathf.Max(0.05f, duration));
        Vector3 pos = owner != null ? owner.transform.position : transform.position;
        // 상향 쳐올리기 → 정점 체공 → 하강 구간 동안 기존 기어 차지음(GearOverhaulCharge23)이 점점 커지며 폭발로 이어짐
        float expectedApex = sourceWeapon != null ? sourceWeapon.ApexDuration : 0.15f;
        StartRisingChargeLoop(Mathf.Max(0.05f, duration) + Mathf.Max(0.01f, expectedApex) + 0.15f);

        // 상향 쳐올리기 순수 휘두름(비휘두름 잡음 0%): Torch Swing 12 (1.60x) + HammerMobileStrikeUppercut (+6ms)
        PlayOneShot(uppercutTorchSound, pos);
        if (delayedUppercutRoutine != null) StopCoroutine(delayedUppercutRoutine);
        delayedUppercutRoutine = StartCoroutine(PlayDelayedUppercutClip(uppercutCoreSound, 0.006f));
    }

    public void EnterApex(float duration)
    {
        EnterPhase(Phase.Apex, Mathf.Max(0.01f, duration));
    }

    public void EnterSlam(float expectedDuration)
    {
        EnterPhase(Phase.Slam, Mathf.Max(0.06f, expectedDuration));
        slamSwingAudioPlayed = false;
    }

    public void TriggerSlamSwingSound()
    {
        if (slamSwingAudioPlayed) return;
        slamSwingAudioPlayed = true;
        Vector3 pos = owner != null ? owner.transform.position : transform.position;
        PlayOneShot(slamCoreSound, pos);
        if (delayedSlamTorchRoutine != null) StopCoroutine(delayedSlamTorchRoutine);
        delayedSlamTorchRoutine = StartCoroutine(PlayDelayedSlamTorchClip(slamTorchSound, 0.025f));
    }

    public void EnterImpact(Vector3 impactWorldPos, bool landedOnGround)
    {
        SlamLandedOnGround = landedOnGround;
        blastWorldPos = impactWorldPos;
        blastAnchored = true;
        blastAge = 0.012f;
        EnterPhase(Phase.Impact, 0.14f);

        // ★ 착탄 순간 상향→하강 동안 점점 커지던 기어 차지음이 폭발음과 함께 0.05s 자연 소멸!
        ChargeLoopFadeStartedAtImpact = true;
        FadeOutChargeLoop(ChargeLoopFadeDuration);

        if (!impactAudioPlayed)
        {
            impactAudioPlayed = true;
            PlayOneShot(blastGrenadeSound, impactWorldPos);
            PlayOneShot(blastCoreSound, impactWorldPos);
        }
    }

    public void EnterRecover(float duration)
    {
        EnterPhase(Phase.Recover, Mathf.Max(0.08f, duration));
    }

    public void RegisterCarriedEnemy(EnemyController enemy)
    {
        if (enemy != null && !carriedEnemies.Contains(enemy))
            carriedEnemies.Add(enemy);
    }

    public void ReleaseAllCarriedEnemies(bool applyStagger)
    {
        for (int i = 0; i < carriedEnemies.Count; i++)
        {
            EnemyController enemy = carriedEnemies[i];
            if (enemy != null)
                enemy.EndMobileStrikeCarry(applyStagger);
        }
        carriedEnemies.Clear();
    }

    public void AbortFromOwner()
    {
        invulnerability.End();
        ReleaseAllCarriedEnemies(false);
        StopChargeLoopImmediate();
        RestoreIdleHammer();
        RestoreBodyPose();
        ResetAllVisuals();
        phase = Phase.None;
        ReturnToPool();
    }

    private void FixedUpdate()
    {
        if (phase != Phase.None && phase != Phase.ExplosionTail && !isReturning)
            invulnerability.Hold();
    }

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

        // 공격이 중간에 피격·잡기·초기화·대시 캔슬 등으로 끊겼는지 감지
        bool skillStillOwned = attackAbility != null
            && attackAbility.IsActive
            && attackAbility.SelectedWeaponView == sourceWeapon;

        if (!skillStillOwned && phase != Phase.ExplosionTail)
        {
            if (phase == Phase.Recover && blastAnchored && blastAge >= 0f && blastAge < BlastTotalDuration)
            {
                // Recover 중 대시/점프 캔슬: 무적·해머·본체는 즉시 복구하고 바닥 폭발 잔상만 깔끔하게 마무리
                invulnerability.End();
                ReleaseAllCarriedEnemies(false);
                StopChargeLoopImmediate();
                RestoreIdleHammer();
                RestoreBodyPose();
                HideHammerAndWindOnly();
                phase = Phase.ExplosionTail;
            }
            else if (phase != Phase.Impact && phase != Phase.Recover)
            {
                AbortFromOwner();
                return;
            }
            else
            {
                invulnerability.End();
                ReleaseAllCarriedEnemies(false);
                StopChargeLoopImmediate();
                RestoreIdleHammer();
                RestoreBodyPose();
                HideHammerAndWindOnly();
                if (blastAnchored && blastAge >= 0f && blastAge < BlastTotalDuration)
                    phase = Phase.ExplosionTail;
                else
                {
                    ResetAllVisuals();
                    phase = Phase.None;
                    ReturnToPool();
                    return;
                }
            }
        }

        if (phase != Phase.ExplosionTail)
            invulnerability.Hold();

        float dt = Time.deltaTime;
        skillElapsed += dt;
        phaseElapsed += dt;
        if (blastAge >= 0f) blastAge += dt;

        // 상향 쳐올리기 → 정점 → 하강 동안 기어 차지음(GearOverhaulCharge23) 실시간 가압(볼륨 0.18→0.96, 피치 0.96→1.26)
        UpdateChargeLoopModulation(dt);

        if (phase != Phase.ExplosionTail)
            transform.position = owner.transform.position;

        EvaluateVisuals(dt);

        if (phase == Phase.Recover && phaseElapsed >= phaseDuration)
        {
            invulnerability.End();
            RestoreIdleHammer();
            RestoreBodyPose();
            HideHammerAndWindOnly();
            if (blastAnchored && blastAge >= 0f && blastAge < BlastTotalDuration)
            {
                phase = Phase.ExplosionTail;
            }
            else
            {
                ResetAllVisuals();
                phase = Phase.None;
                ReturnToPool();
            }
        }
        else if (phase == Phase.ExplosionTail && (blastAge < 0f || blastAge >= BlastTotalDuration))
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

        // 기본 상태
        float bx = 0f, by = 0f, tilt = 0f, sx = circleBaseScale.x, sy = circleBaseScale.y;
        float hAng = Gear2Angle, hScale = Gear2Scale;
        Vector3 hLocalPos = Vector3.zero;
        Quaternion hExtraRot = Quaternion.identity;
        Color hEmissive = HammerEmissionCharge;
        int ghostCount = 0;
        float ghostSpread = 0f;
        bool ghostLinear = true;

        bool orbVisible = false;
        float orbStage = 2f, orbAlpha = 0f, orbProgress = 0.5f, orbRadius = 0.48f, orbScale = 1.0f;

        bool windVisible = false;
        float windAlpha = 0f, windGrow = 0f;

        bool upperVisible = false;
        float upperHead = 148f, upperTail = 148f, upperAlpha = 0f;

        bool slamVisible = false;
        float slamHead = 134f, slamTail = 134f, slamAlpha = 0f;

        switch (phase)
        {
            case Phase.Windup:
            {
                bx = -0.19f; by = -0.06f; tilt = 13f;
                sx = 1.66f; sy = 1.32f;
                float rad = Gear2Angle * Mathf.Deg2Rad;
                hLocalPos = new Vector3(Mathf.Cos(rad) * 0.12f, Mathf.Sin(rad) * 0.12f, 0f);
                hAng = Gear2Angle; hScale = Gear2Scale;
                orbVisible = true; orbStage = 2f; orbAlpha = 1f; orbProgress = 0.72f; orbRadius = 0.48f; orbScale = 1.0f;
                windVisible = true; windAlpha = Mathf.Clamp01(u * 1.4f) * 0.75f; windGrow = 0.15f;
                break;
            }
            case Phase.Tackle:
            {
                float speedPulse = Mathf.Sin(u * Mathf.PI * 0.88f + 0.12f);
                bx = 0.16f; by = -0.04f; tilt = Mathf.Lerp(-10f, -22f, EaseOut(Mathf.Clamp01(u / 0.22f), 2.2f));
                sx = 1.66f + speedPulse * 0.20f;
                sy = 1.30f - speedPulse * 0.14f;
                float vibX = Mathf.Sin(skillElapsed * 68f) * (0.036f + u * 0.022f);
                float vibY = Mathf.Cos(skillElapsed * 82f) * (0.036f + u * 0.022f);
                hAng = Mathf.Lerp(Gear2Angle, 148f, EaseOut(u, 1.8f));
                float rad = hAng * Mathf.Deg2Rad;
                hScale = Mathf.Lerp(Gear2Scale, 1.78f, u);
                hLocalPos = new Vector3(Mathf.Cos(rad) * 0.14f + vibX, Mathf.Sin(rad) * 0.14f + vibY, 0f);
                hExtraRot = Quaternion.Euler(0f, -12f * speedPulse, 0f);
                ghostCount = 2; ghostSpread = 0.38f * (0.45f + 0.55f * speedPulse); ghostLinear = true;

                orbVisible = true;
                orbStage = Mathf.Lerp(2.15f, 2.85f, u);
                orbAlpha = 1f; orbProgress = 0.78f + u * 0.18f;
                orbRadius = Mathf.Lerp(0.50f, 0.62f, u);
                orbScale = Mathf.Lerp(1.05f, 1.24f, u);

                windVisible = true;
                windAlpha = EaseOut(Mathf.Clamp01(phaseElapsed / 0.03f), 2f);
                windGrow = u;
                break;
            }
            case Phase.TackleBrake:
            {
                // 급제동 + 하단 기모음(올려치기 직전 임팩트 있는 정지·압축 호흡!)
                float coil = EaseOut(u, 2.0f);
                bx = Mathf.Lerp(0.16f, -0.22f, coil);
                by = Mathf.Lerp(-0.04f, -0.09f, coil);
                tilt = Mathf.Lerp(-18f, 16f, coil);
                sx = Mathf.Lerp(1.66f, 1.74f, coil);
                sy = Mathf.Lerp(1.30f, 1.22f, coil);

                float vibX = Mathf.Sin(skillElapsed * 95f) * 0.045f * coil;
                float vibY = Mathf.Cos(skillElapsed * 110f) * 0.045f * coil;
                hAng = Mathf.Lerp(148f, 126f, coil);
                float rad = hAng * Mathf.Deg2Rad;
                hScale = Mathf.Lerp(1.78f, 1.98f, coil);
                hLocalPos = new Vector3(Mathf.Cos(rad) * 0.16f + vibX, Mathf.Sin(rad) * 0.16f + vibY, 0f);
                hEmissive = Color.Lerp(HammerEmissionCharge, HammerEmissionUpper, coil * 0.75f);

                orbVisible = true;
                orbStage = Mathf.Lerp(2.85f, 3.25f, coil);
                orbAlpha = 1f; orbProgress = 0.94f;
                orbRadius = Mathf.Lerp(0.62f, 0.52f, Mathf.Sin(u * Mathf.PI));
                orbScale = Mathf.Lerp(1.24f, 1.38f, coil);

                if (u < 0.55f)
                {
                    windVisible = true;
                    windAlpha = Mathf.Clamp01(1f - u / 0.55f);
                    windGrow = 1f;
                }
                break;
            }
            case Phase.Uppercut:
            {
                float stretch = Mathf.Sin(u * Mathf.PI);
                bx = 0.10f * (1f - u); by = 0f;
                tilt = Mathf.Lerp(-20f, 11f, EaseOut(u, 1.6f));
                sx = Mathf.Lerp(1.62f, 1.34f, stretch);
                sy = Mathf.Lerp(1.32f, 1.72f, stretch);

                float sw = 1f - Mathf.Pow(1f - u, 2.4f);
                hAng = Mathf.Lerp(148f, 468f, sw);
                float rad = hAng * Mathf.Deg2Rad;
                float grip = Mathf.Lerp(0.22f, 0.68f, Mathf.Sin(u * Mathf.PI * 0.85f + 0.10f));
                hLocalPos = new Vector3(Mathf.Cos(rad) * grip + 0.42f * Mathf.Sin(u * Mathf.PI), Mathf.Sin(rad) * grip, -0.18f * Mathf.Sin(u * Mathf.PI));
                hExtraRot = Quaternion.Euler(Mathf.Sin(u * Mathf.PI) * 20f, 0f, 0f);
                hScale = Mathf.Lerp(1.78f, 2.12f, Mathf.Sin(u * Mathf.PI * 0.75f));
                hEmissive = HammerEmissionUpper;
                ghostCount = 3; ghostSpread = 22f; ghostLinear = false;

                // 기어 2단 유체 동심 파동 3단 강화(가시 0%!)
                orbVisible = true;
                orbStage = Mathf.Lerp(3.0f, 3.8f, u);
                orbAlpha = 1f; orbProgress = 0.88f + u * 0.12f;
                orbRadius = Mathf.Lerp(0.64f, 0.78f, u);
                orbScale = Mathf.Lerp(1.26f, 1.52f, u);

                if (u < 0.25f)
                {
                    windVisible = true;
                    windAlpha = Mathf.Clamp01(1f - u * 4.2f);
                    windGrow = 1f;
                }

                upperVisible = true;
                upperHead = hAng;
                upperTail = Mathf.Lerp(148f, 270f, Mathf.Pow(Mathf.Clamp01((u - 0.32f) / 0.68f), 1.5f));
                upperAlpha = u < 0.05f ? u / 0.05f : 1f;
                break;
            }
            case Phase.Apex:
            {
                // 정점 공중 체공 · 임계 압축(내려찍기 직전 묵직한 0.15s 시간차!)
                float hang = EaseOut(u, 1.8f);
                float vib = Mathf.Sin(skillElapsed * 120f) * 0.04f * hang;
                bx = -0.06f * hang; by = 0.04f * Mathf.Sin(u * Mathf.PI);
                tilt = Mathf.Lerp(11f, 24f, hang);
                sx = Mathf.Lerp(1.42f, 1.34f, hang);
                sy = Mathf.Lerp(1.58f, 1.66f, hang);
                hAng = Mathf.Lerp(108f, 146f, hang);
                float rad = hAng * Mathf.Deg2Rad;
                hLocalPos = new Vector3(Mathf.Cos(rad) * 0.28f + vib, Mathf.Sin(rad) * 0.28f - vib * 0.6f, 0f);
                hScale = Mathf.Lerp(2.12f, 2.40f, hang);
                hEmissive = HammerEmissionPeak;

                orbVisible = true; orbStage = 4f; orbAlpha = 1f; orbProgress = 1f;
                orbRadius = Mathf.Lerp(0.80f, 0.94f, hang); orbScale = Mathf.Lerp(1.54f, 1.76f, hang);

                upperVisible = u < 0.32f;
                upperHead = 468f; upperTail = 385f; upperAlpha = Mathf.Clamp01(1f - u * 3.2f);
                break;
            }
            case Phase.Slam:
            {
                float slamU = Mathf.Clamp01(phaseElapsed / phaseDuration);
                float slamSw = Mathf.Pow(slamU, 1.85f);
                bx = 0f; by = 0f;
                tilt = Mathf.Lerp(18f, -24f, Mathf.Pow(slamU, 1.5f));
                sx = Mathf.Lerp(1.36f, 1.68f, slamSw);
                sy = Mathf.Lerp(1.66f, 1.28f, slamSw);

                hAng = Mathf.Lerp(134f, -11f, slamSw);
                float rad = hAng * Mathf.Deg2Rad;
                float grip = Mathf.Lerp(0.24f, 0.55f, slamSw);
                hLocalPos = new Vector3(Mathf.Cos(rad) * grip, Mathf.Sin(rad) * grip, -0.15f);
                hExtraRot = Quaternion.Euler(0f, 18f * Mathf.Sin(slamU * Mathf.PI), 0f);
                hScale = 2.28f;
                hEmissive = HammerEmissionPeak;
                ghostCount = 3; ghostSpread = 18f; ghostLinear = false;

                // 바닥 착탄 직전까지 기어 2단 동심 파동 최대치 유지!
                orbVisible = true; orbStage = 4f; orbAlpha = 1f; orbProgress = 1f;
                orbRadius = 0.88f; orbScale = 1.66f;

                slamVisible = true;
                slamHead = hAng;
                slamTail = Mathf.Lerp(134f, 88f, Mathf.Pow(Mathf.Clamp01((slamU - 0.45f) / 0.55f), 1.4f));
                slamAlpha = Mathf.Min(1f, slamU * 4.0f);
                break;
            }
            case Phase.Impact:
            {
                float sq = Mathf.Exp(-phaseElapsed * 14f);
                bx = 0.22f * sq; by = -0.12f * sq;
                tilt = Mathf.Lerp(-24f, -14f, Mathf.Clamp01(phaseElapsed / 0.20f));
                sx = 1.50f + sq * 0.34f;
                sy = 1.50f - sq * 0.26f;

                hAng = -11f;
                float rad = hAng * Mathf.Deg2Rad;
                hLocalPos = new Vector3(Mathf.Cos(rad) * 0.55f, Mathf.Sin(rad) * 0.55f, -0.10f);
                hScale = Mathf.Lerp(2.28f, 1.82f, Mathf.Clamp01(phaseElapsed / 0.22f));
                hEmissive = Color.Lerp(HammerEmissionPeak, HammerEmissionUpper, Mathf.Clamp01(phaseElapsed / 0.16f));

                // 폭발 해방! 차징 구체는 0으로 해제
                orbVisible = false;
                slamVisible = phaseElapsed < 0.14f;
                slamHead = -11f; slamTail = Mathf.Lerp(88f, 2f, Mathf.Clamp01(phaseElapsed / 0.14f));
                slamAlpha = Mathf.Clamp01(1f - phaseElapsed / 0.14f);
                break;
            }
            case Phase.Recover:
            {
                float sm = u * u * (3f - 2f * u);
                bx = 0f; by = 0f;
                tilt = Mathf.Lerp(-14f, 0f, sm);
                sx = Mathf.Lerp(1.54f, circleBaseScale.x, sm);
                sy = Mathf.Lerp(1.46f, circleBaseScale.y, sm);

                hAng = Mathf.Lerp(-11f, -158.56f, sm);
                float startRad = -11f * Mathf.Deg2Rad;
                hLocalPos = Vector3.Lerp(new Vector3(Mathf.Cos(startRad) * 0.55f, Mathf.Sin(startRad) * 0.55f, 0f), Vector3.zero, sm);
                hScale = Mathf.Lerp(1.82f, IdleScale, sm);
                hEmissive = Color.Lerp(HammerEmissionUpper, new Color(3.56f, 0.42f, 2.30f, 1f), sm);
                break;
            }
        }

        // 본체 자세 적용 (좌우 반전은 owner.model의 부모 FacingModel이 이미 처리)
        ApplyBodyPose(bx, by, tilt, sx, sy);

        // 3D 해머 리그 적용
        if (hammerRigRoot != null)
        {
            hammerRigRoot.position = modelTransform != null ? modelTransform.position : ownerPos;
            hammerRigRoot.localScale = new Vector3(f, 1f, 1f);
        }

        Quaternion mainQuat = Quaternion.Euler(0f, 0f, hAng - 90f) * hExtraRot;
        if (hammerPivot != null)
        {
            hammerPivot.localPosition = hLocalPos;
            hammerPivot.localRotation = mainQuat;
            hammerPivot.localScale = Vector3.one * hScale;
        }
        if (hammerMeshRenderer != null)
        {
            hammerMeshRenderer.enabled = true;
            hammerMeshRenderer.GetPropertyBlock(block);
            block.SetColor(EmissionColorId, hEmissive);
            block.SetFloat(BodyId, 1f);
            block.SetFloat(IntensityId, 1.35f);
            hammerMeshRenderer.SetPropertyBlock(block);
        }

        // 3D 해머 잔상 갱신
        if (ghostPivots != null && ghostRenderers != null)
        {
            int maxG = Mathf.Min(ghostPivots.Length, ghostRenderers.Length);
            for (int i = 0; i < maxG; i++)
            {
                bool show = i < ghostCount;
                if (ghostRenderers[i] != null) ghostRenderers[i].enabled = show;
                if (!show || ghostPivots[i] == null || ghostRenderers[i] == null) continue;

                int idx = i + 1;
                if (ghostLinear)
                {
                    ghostPivots[i].localPosition = hLocalPos + new Vector3(-idx * ghostSpread, idx * 0.02f, 0.05f);
                    ghostPivots[i].localRotation = mainQuat;
                }
                else
                {
                    float gAng = phase == Phase.Slam ? (hAng + idx * ghostSpread) : (hAng - idx * ghostSpread);
                    float gRad = gAng * Mathf.Deg2Rad;
                    float gGrip = hLocalPos.magnitude * (1f - idx * 0.08f);
                    ghostPivots[i].localPosition = new Vector3(Mathf.Cos(gRad) * gGrip, Mathf.Sin(gRad) * gGrip, 0.04f);
                    ghostPivots[i].localRotation = Quaternion.Euler(0f, 0f, gAng - 90f);
                }
                ghostPivots[i].localScale = Vector3.one * (hScale * (1f - idx * 0.03f));
                ghostRenderers[i].GetPropertyBlock(block);
                block.SetColor(EmissionColorId, idx % 2 == 1 ? GhostCyan : GhostOrchid);
                block.SetFloat(BodyId, 0f);
                block.SetFloat(IntensityId, 0.85f / idx);
                ghostRenderers[i].SetPropertyBlock(block);
            }
        }

        // 해머 헤드 추적 기어 2단 동심 유체 충전 구체
        if (chargeOrbRenderer != null)
        {
            chargeOrbRenderer.enabled = orbVisible && orbAlpha > 0.01f;
            if (chargeOrbRenderer.enabled && hammerPivot != null)
            {
                Vector3 headWorld = hammerPivot.TransformPoint(new Vector3(0f, HammerTipAlong, 0f));
                chargeOrbRenderer.transform.position = headWorld;
                chargeOrbRenderer.transform.rotation = Quaternion.identity;
                chargeOrbRenderer.transform.localScale = Vector3.one * (1.48f * orbScale);
                chargeOrbRenderer.GetPropertyBlock(block);
                block.SetColor(OrbOuterColorId, Gear2Outer);
                block.SetColor(OrbMidColorId, Gear2Mid);
                block.SetColor(OrbInnerColorId, Gear2Inner);
                block.SetColor(OrbCoreColorId, Gear2Core);
                block.SetColor(OrbDarkColorId, Gear2Dark);
                block.SetFloat(OrbStageId, orbStage);
                block.SetFloat(OrbProgressId, orbProgress);
                block.SetFloat(OrbAlphaId, orbAlpha);
                block.SetFloat(OrbFlashId, phase == Phase.Apex ? 0.72f : (phase == Phase.TackleBrake ? 0.42f : 0.15f));
                block.SetFloat(OrbRadiusId, orbRadius);
                block.SetFloat(OrbClockId, skillElapsed);
                chargeOrbRenderer.SetPropertyBlock(block);
            }
        }

        // ★ 플레이어 코어 중심 차지 크래시 대형 바람 원뿔 (지상에서는 플랫폼 아래만 클리핑, 공중에서는 상하 대칭!)
        if (windProwRenderer != null)
        {
            windProwRenderer.enabled = windVisible && windAlpha > 0.01f;
            if (windProwRenderer.enabled)
            {
                Vector3 coreWorld = ownerPos; // Player root == Player Core (CapsuleCollider2D center!)
                windProwRenderer.transform.position = coreWorld;
                windProwRenderer.transform.rotation = Quaternion.identity;
                windProwRenderer.transform.localScale = new Vector3(f * (9.2f / 6.2f), 6.4f / 6.2f, 1f);

                float floorLocalY = -20f;
                float floorProx = 0f;
                if (owner != null && owner.Motor != null)
                {
                    RaycastHit2D hit = owner.Motor.RaycastFloorBelow(coreWorld, 0.25f, 3.6f);
                    if (hit.collider != null)
                    {
                        floorLocalY = hit.point.y - coreWorld.y;
                        float halfH = Mathf.Lerp(1.62f, 2.08f, windGrow);
                        float dyFloor = coreWorld.y - hit.point.y;
                        floorProx = Mathf.Clamp01(1f - (dyFloor - halfH * 0.82f) / 0.72f);
                    }
                }

                windProwRenderer.GetPropertyBlock(block);
                block.SetFloat(WindAlphaId, windAlpha);
                block.SetFloat(WindGrowId, windGrow);
                block.SetFloat(WindFlowClockId, dashDistanceMoved * 0.56f + skillElapsed * 2.6f);
                block.SetFloat(WindFloorLocalYId, floorLocalY);
                block.SetFloat(WindFloorProxId, floorProx);
                windProwRenderer.SetPropertyBlock(block);
            }
        }

        // 2.5D 상향 쳐올리기 & 하강 내려찍기 궤적 리본 (Player/HammerOrbitArc)
        UpdateArcRenderer(upperArcRenderer, upperVisible, ownerPos + new Vector3(f * 0.42f, 0f, 0f), f, upperHead, upperTail, upperAlpha, false);
        UpdateArcRenderer(slamArcRenderer, slamVisible, ownerPos, f, slamHead, slamTail, slamAlpha, true);

        // 바닥 착탄 응축 유체 파동 대폭발
        UpdateBlastRenderer();
    }

    private void UpdateArcRenderer(SpriteRenderer sr, bool visible, Vector3 worldPos, int f, float headDeg, float tailDeg, float alpha, bool isSlam)
    {
        if (sr == null) return;
        sr.enabled = visible && alpha > 0.01f;
        if (!sr.enabled) return;

        sr.transform.position = worldPos;
        sr.transform.rotation = Quaternion.identity;
        float quadSpan = isSlam ? 8.2f : 8.8f;
        sr.transform.localScale = new Vector3(f * (quadSpan / 6.2f), quadSpan / 6.2f, 1f);

        sr.GetPropertyBlock(block);
        block.SetFloat(ArcHeadId, headDeg);
        block.SetFloat(ArcTailId, tailDeg);
        block.SetFloat(ArcAlphaId, alpha * 0.92f);
        block.SetFloat(ArcFlareId, 0.85f);
        block.SetColor(ArcTailColorId, isSlam ? Gear2Mid : Gear2Outer);
        block.SetColor(ArcHeadColorId, isSlam ? Color.white : Gear2Inner);
        sr.SetPropertyBlock(block);
    }

    private void UpdateBlastRenderer()
    {
        if (blastRenderer == null) return;
        bool show = blastAnchored && blastAge >= 0f && blastAge <= BlastTotalDuration;
        blastRenderer.enabled = show;
        if (!show) return;

        float halfSize = Mathf.Max(5.6f, blastRadius + 1.4f);
        float fullSpan = halfSize * 2f;
        blastRenderer.transform.position = blastWorldPos + new Vector3(0f, 0.30f * fullSpan, 0f); // UV y=0.20 -> world y=0
        blastRenderer.transform.rotation = Quaternion.identity;
        float quadScale = fullSpan / 6.2f;
        blastRenderer.transform.localScale = new Vector3(quadScale, quadScale, 1f);

        blastRenderer.GetPropertyBlock(block);
        block.SetFloat(BlastAgeId, blastAge);
        block.SetFloat(BlastAlphaId, 1f);
        block.SetFloat(BlastRadiusId, blastRadius);
        block.SetFloat(BlastHalfSizeId, halfSize);
        blastRenderer.SetPropertyBlock(block);
    }

    // =========================================================================
    // 사운드 제어 (상향 쳐올리기 → 정점 → 하강 구간 기어 차지 상승 + 착탄 폭발 동시 0.05s 소멸)
    // =========================================================================
    private void StartRisingChargeLoop(float expectedSpan)
    {
        StopChargeLoopOnly();
        if (SoundManager.Instance == null || chargeLoopSound == null || chargeLoopSound.clip == null) return;
        Vector3 pos = owner != null ? owner.transform.position : transform.position;
        activeChargeLoop = SoundManager.Instance.PlayLoop(chargeLoopSound, pos, owner != null ? owner.transform : transform);
        chargeRiseElapsed = 0f;
        chargeRiseSpan = Mathf.Max(0.25f, expectedSpan);
        if (activeChargeLoop != null && activeChargeLoop.IsValid)
        {
            AudioSource src = activeChargeLoop.GetSource();
            if (src != null)
            {
                chargeLoopBaseVolume = Mathf.Max(0.01f, src.volume);
                if (src.clip != null && src.clip.length > ChargeRiseStartOffset + 0.05f)
                    src.time = ChargeRiseStartOffset;
                src.pitch = ChargeRiseStartPitch;
                src.volume = chargeLoopBaseVolume * ChargeRiseStartVolRatio;
            }
        }
    }

    private void UpdateChargeLoopModulation(float dt)
    {
        if (activeChargeLoop == null || !activeChargeLoop.IsValid || chargeFadeRoutine != null) return;
        AudioSource src = activeChargeLoop.GetSource();
        if (src == null) return;

        chargeRiseElapsed += Mathf.Max(0f, dt);
        float u = Mathf.Clamp01(chargeRiseElapsed / Mathf.Max(0.25f, chargeRiseSpan));
        // 지수형 볼륨 상승(0.18 → 0.96) + 선형 피치 상승(0.96× → 1.26×)
        float volRatio = ChargeRiseStartVolRatio * Mathf.Pow(1f / ChargeRiseStartVolRatio, u);
        src.volume = Mathf.Clamp01(chargeLoopBaseVolume * volRatio);
        src.pitch = Mathf.Lerp(ChargeRiseStartPitch, ChargeRiseEndPitch, u);

        // 공중 고고도 시전으로 하강이 길어질 때 앞부분 무음/초기 구간으로 되돌아가지 않도록 상단 차지 구간(0.45~0.95s)을 유지 루프
        if (src.clip != null && src.clip.length >= ChargeRiseLoopEnd && src.time >= ChargeRiseLoopEnd)
            src.time = ChargeRiseLoopStart;
    }

    private void FadeOutChargeLoop(float fadeSec)
    {
        if (activeChargeLoop == null || !activeChargeLoop.IsValid) return;
        if (chargeFadeRoutine != null) StopCoroutine(chargeFadeRoutine);
        chargeFadeRoutine = StartCoroutine(FadeOutChargeLoopRoutine(Mathf.Max(0.02f, fadeSec)));
    }

    private IEnumerator FadeOutChargeLoopRoutine(float fadeSec)
    {
        SoundHandle handle = activeChargeLoop;
        AudioSource src = handle != null && handle.IsValid ? handle.GetSource() : null;
        float startVol = src != null ? src.volume : 0f;
        float elapsed = 0f;
        while (elapsed < fadeSec && handle != null && handle.IsValid && src != null)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / fadeSec);
            src.volume = Mathf.Lerp(startVol, 0f, t);
            yield return null;
        }
        if (handle != null && handle.IsValid) handle.Stop();
        if (activeChargeLoop == handle) activeChargeLoop = null;
        chargeFadeRoutine = null;
    }

    private void StopChargeLoopOnly()
    {
        if (chargeFadeRoutine != null) { StopCoroutine(chargeFadeRoutine); chargeFadeRoutine = null; }
        if (activeChargeLoop != null)
        {
            if (activeChargeLoop.IsValid) activeChargeLoop.Stop();
            activeChargeLoop = null;
        }
        chargeRiseElapsed = 0f;
    }

    private void StopChargeLoopImmediate()
    {
        StopChargeLoopOnly();
        if (delayedUppercutRoutine != null) { StopCoroutine(delayedUppercutRoutine); delayedUppercutRoutine = null; }
        if (delayedSlamTorchRoutine != null) { StopCoroutine(delayedSlamTorchRoutine); delayedSlamTorchRoutine = null; }
    }

    private IEnumerator PlayDelayedUppercutClip(SoundOptions opt, float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        delayedUppercutRoutine = null;
        if (phase != Phase.None && !isReturning)
            PlayOneShot(opt, owner != null ? owner.transform.position : transform.position);
    }

    private IEnumerator PlayDelayedSlamTorchClip(SoundOptions opt, float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        delayedSlamTorchRoutine = null;
        if (phase != Phase.None && !isReturning)
            PlayOneShot(opt, owner != null ? owner.transform.position : transform.position);
    }

    private static void PlayOneShot(SoundOptions opt, Vector3 pos)
    {
        if (SoundManager.Instance != null && opt != null && opt.clip != null)
            SoundManager.Instance.PlaySound(opt, pos);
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
        idleHammerRenderers = null;

        if (owner == null || owner.model == null) return;
        modelTransform = owner.model.transform;
        circleTransform = modelTransform.Find("Circle");
        if (circleTransform != null) circleBaseScale = circleTransform.localScale;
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

    private void ApplyBodyPose(float bx, float by, float tiltDeg, float sx, float sy)
    {
        if (modelTransform == null) return;
        modelTransform.localPosition = new Vector3(bx, by, 0f);
        modelTransform.localRotation = Quaternion.Euler(0f, 0f, tiltDeg);
        if (circleTransform != null) circleTransform.localScale = new Vector3(sx, sy, circleBaseScale.z);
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
            circleTransform.localScale = circleBaseScale;
    }

    private void SetHammerRigVisible(bool visible)
    {
        if (hammerRigRoot != null && hammerRigRoot.gameObject.activeSelf != visible)
            hammerRigRoot.gameObject.SetActive(visible);
    }

    private void HideHammerAndWindOnly()
    {
        SetHammerRigVisible(false);
        if (hammerMeshRenderer != null) hammerMeshRenderer.enabled = false;
        if (ghostRenderers != null)
            for (int i = 0; i < ghostRenderers.Length; i++)
                if (ghostRenderers[i] != null) ghostRenderers[i].enabled = false;
        if (chargeOrbRenderer != null) chargeOrbRenderer.enabled = false;
        if (windProwRenderer != null) windProwRenderer.enabled = false;
        if (upperArcRenderer != null) upperArcRenderer.enabled = false;
        if (slamArcRenderer != null) slamArcRenderer.enabled = false;
    }

    private void ResetAllVisuals()
    {
        HideHammerAndWindOnly();
        if (blastRenderer != null) blastRenderer.enabled = false;
    }

    private static float EaseOut(float u, float p) => 1f - Mathf.Pow(1f - Mathf.Clamp01(u), p);
}
