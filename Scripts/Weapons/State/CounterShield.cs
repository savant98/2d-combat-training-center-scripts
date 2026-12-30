using UnityEngine;

// 해머 기어 1단계 반격(PlayerCounter) 전면 개편 비주얼 컨트롤러 (E2-B 확정).
// 판정·피해·무적·방어막 충전·투사체 반사는 기존 PlayerCounterState / CounterWeaponSO가 100% 그대로 담당하고,
// 이 컴포넌트는 기존 쉴드(점선 가드 링·성공 무적 잔광)와 신규 3D 해머 반격 모션·이펙트(HammerCounterRig)를 함께 구동한다.
// - 1. 반격준비(Raise/Guard): 기어 1단(144°)에서 살짝 낮춘 156° 3D 해머 거치 자세 + 본체 미세 웅크림 + 코어 점선 가드 링.
// - 2. 패링 성공(Parry): Time.unscaledDeltaTime으로 TimeStop(0.16s) 중에도 해머 헤드 단일 초점 C3 에너지 완전 응축을 구동하고,
//      압축 후반에 본체를 고정 중심축(0, 0, 0)으로 잠그며 3D 해머를 +29° 하이 횡평면 출발각(172°)으로 정렬한다.
// - 3. 반격 방출(Release -> E2-B): 고정 중심축에서 0.16s 번개 단발 245°(172° → -73°) 3D 횡스윙 + 4겹 와이어프레임 잔상 +
//      매끄러운 극광폭 2.5D 횡궤적(ArcBack/ArcFront, 톱니 0%) + 2겹 3D 고속 에너지 파동 호를 재생한 뒤 0.24s 만에 대기 자세(201.44°)로 복귀.
// - Player.prefab 계층을 건드리지 않으며(CounterShield.prefab 내부 자식), 대기 HammerModel은 SpriteRenderer.enabled로만 숨기고
//   종료·취소·대시·점프·잡힘·풀 반환 시 즉시 원복해 Animator Rebind 오염을 원천 방지한다.
[DefaultExecutionOrder(110)]
public class CounterShield : WorldEntityBase
{
    private enum Phase { None, Raise, Guard, Expire, Parry, Afterglow, Fade }

    // 기존 CounterShield 셰이더 속성
    private static readonly int RadiusId = Shader.PropertyToID("_Radius");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int FlashId = Shader.PropertyToID("_Flash");
    private static readonly int GlassId = Shader.PropertyToID("_Glass");
    private static readonly int ThinId = Shader.PropertyToID("_Thin");
    private static readonly int SpinId = Shader.PropertyToID("_Spin");
    private static readonly int HitId = Shader.PropertyToID("_Hit");

    // 3D 해머(WeaponMeshGlow) · 응축(HammerCounterImplosion) · 궤적(HammerCounterArc) 속성
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private static readonly int BodyId = Shader.PropertyToID("_Body");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int ProgressId = Shader.PropertyToID("_Progress");
    private static readonly int ClockId = Shader.PropertyToID("_Clock");
    private static readonly int HeadId = Shader.PropertyToID("_Head");
    private static readonly int TailId = Shader.PropertyToID("_Tail");
    private static readonly int WaveAgeId = Shader.PropertyToID("_WaveAge");
    private static readonly int TipFlareId = Shader.PropertyToID("_TipFlare");

    // E2-B 확정 기하·타이밍 상수(v7 프리뷰와 1:1 일치)
    private const float IdleAngle = 201.44f;
    private const float IdleScale = 1.30f;
    private const float Gear1Angle = 144f;
    private const float Gear1Scale = 1.48f;
    private const float ReadyAngle = 156f;
    private const float ReadyScale = 1.54f;
    private const float ReadyBx = -0.12f;
    private const float ReadyBy = -0.02f;
    private const float ReadyTilt = 5f;
    private const float ParryAngle = 165f;
    private const float ParryScale = 1.82f;
    private const float ParryBx = -0.18f;
    private const float ParryBy = -0.04f;
    private const float ParryTilt = 9f;
    private const float ParryVisualTotal = 0.26f;   // 0.16s TimeStop + 0.10s Compress
    private const float StartDeg = 172f;
    private const float SwingSweepDeg = 245f;
    private const float SwingTiltX = 29f;
    private const float SwingRollZ = 6f;
    private const float SwingScalePeak = 3.00f;
    private const float SwingDur = 0.16f;
    private const float SnapPow = 4.1f;
    private const float HammerReturnDur = 0.24f;
    private const float ArcFadeDur = 0.19f;
    private const float WaveTotalDur = 0.38f;
    private const float HammerTipAlong = 0.98f;

    private static readonly Color EmissionReady = new Color(0.85f, 2.75f, 3.45f, 1f);
    private static readonly Color EmissionParry = new Color(3.95f, 3.95f, 4.10f, 1f);
    private static readonly Color EmissionRelease = new Color(3.85f, 0.55f, 2.45f, 1f);
    private static readonly Color GhostCyan = new Color(0.75f, 3.20f, 3.80f, 1f);
    private static readonly Color GhostMagenta = new Color(3.80f, 0.35f, 2.15f, 1f);

    [Header("Shape")]
    [SerializeField] private SpriteRenderer shell;
    [SerializeField, Min(0.1f)] private float radius = 1.45f;
    [SerializeField] private float spinSpeed = 1.2f;

    [Header("Timing")]
    [SerializeField, Min(0.01f)] private float raiseTime = 0.08f;
    [SerializeField, Min(0.01f)] private float expireTime = 0.18f;
    [SerializeField, Min(0.01f)] private float fadeTime = 0.12f;
    [SerializeField, Min(0f)] private float warnTime = 0.25f;

    [Header("Look")]
    [SerializeField, Range(0.3f, 1f)] private float parryOpen = 0.82f;
    [SerializeField, Range(0f, 1f)] private float afterglowAlpha = 0.65f;

    [Header("Hammer Counter 3D Rig (E2-B)")]
    [SerializeField] private Transform hammerRigRoot;
    [SerializeField] private Transform hammerPivot;
    [SerializeField] private MeshRenderer hammerMeshRenderer;
    [SerializeField] private Transform[] ghostPivots;
    [SerializeField] private MeshRenderer[] ghostRenderers;
    [SerializeField] private SpriteRenderer implosionRenderer;
    [SerializeField] private SpriteRenderer coreTetherRenderer;
    [SerializeField] private SpriteRenderer arcBackRenderer;
    [SerializeField] private SpriteRenderer arcFrontRenderer;
    [SerializeField] private SpriteRenderer tipFlareRenderer;

    [Header("Release Slam Layer (R1)")]
    [SerializeField] private SoundOptions releaseSlamSound;
    [SerializeField, Min(0f)] private float releaseSlamDelay = 0.095f;

    private MaterialPropertyBlock block;
    private PlayerCounterState counter;
    private PlayerController ownerPlayer;
    private Transform modelTransform;
    private SpriteRenderer[] idleHammerRenderers;
    private bool idleHammerHidden;
    private bool bodyPoseApplied;

    private Phase phase = Phase.None;
    private float phaseAge, spin, parryCompress = 0.1f;
    private float parryVisualAge;
    private float releaseAge = -1f;
    private float halfSize = 2.2f;
    private Vector2 hitDirection;
    private float hitAmount;
    private int lockedFacing = 1;
    private bool hammerVisualEnabled;
    private bool hammerReleasedToIdle;
    private bool releaseAnchorLocked;
    private Vector3 releaseAnchorWorldPos;
    private bool releaseSlamPending;
    private bool releaseSlamPlayed;
    private float expireStartAngle = ReadyAngle;
    private float expireStartScale = ReadyScale;
    private Quaternion qFlat;

    // 쉴드 셰이더 값
    private float open, alpha, flash, glass, thin;

    public bool IsRunning => phase != Phase.None && !isReturning;
    public bool IsGuarding => phase == Phase.Raise || phase == Phase.Guard;
    public bool IsParrying => phase == Phase.Parry;
    public bool IsAfterglow => phase == Phase.Afterglow;
    public float WorldRadius => radius * open;
    public float CurrentAlpha => alpha;
    internal Transform HammerRig => hammerRigRoot;
    internal SoundOptions ReleaseSound => releaseSlamSound;

    // 검증·진단용 읽기 전용 상태
    public bool IsHammerRigActive => hammerRigRoot != null && hammerRigRoot.gameObject.activeInHierarchy;
    public bool IsImplosionVisible => implosionRenderer != null && implosionRenderer.enabled && implosionRenderer.gameObject.activeInHierarchy;
    public bool IsArcVisible => (arcFrontRenderer != null && arcFrontRenderer.enabled) || (arcBackRenderer != null && arcBackRenderer.enabled);
    public int ActiveGhostCount { get; private set; }
    public float ReleaseAge => releaseAge;
    public float ParryVisualAge => parryVisualAge;
    public bool ReleaseSlamPlayed => releaseSlamPlayed;

    protected override void Awake()
    {
        base.Awake();
        block = new MaterialPropertyBlock();
        qFlat = HighFlatPlaneQuat(SwingTiltX, SwingRollZ);
        if (shell == null) shell = transform.Find("Shell")?.GetComponent<SpriteRenderer>();
        if (shell == null) shell = GetComponentInChildren<SpriteRenderer>(true);
        if (shell != null && shell.sprite != null)
            halfSize = shell.sprite.bounds.extents.x * shell.transform.localScale.x;
        ResetHammerRigVisuals();
    }

    public override void OnSpawnedFromPool()
    {
        base.OnSpawnedFromPool();
        RestoreIdleHammer();
        RestoreBodyPose();
        phase = Phase.None;
        phaseAge = spin = parryVisualAge = 0f;
        releaseAge = -1f;
        hitAmount = 0f;
        hitDirection = Vector2.zero;
        open = alpha = flash = glass = thin = 0f;
        counter = null;
        ownerPlayer = null;
        modelTransform = null;
        idleHammerRenderers = null;
        hammerVisualEnabled = false;
        hammerReleasedToIdle = false;
        releaseAnchorLocked = false;
        releaseSlamPending = false;
        releaseSlamPlayed = false;
        ResetHammerRigVisuals();
        Apply();
    }

    private void OnDisable()
    {
        RestoreIdleHammer();
        RestoreBodyPose();
        ResetHammerRigVisuals();
    }

    public void Begin(CharacterController2D owner, PlayerCounterState counter)
    {
        this.owner = owner;
        this.counter = counter;
        ownerPlayer = owner as PlayerController;
        lockedFacing = owner != null ? (owner.Facing < 0 ? -1 : 1) : 1;
        parryVisualAge = 0f;
        releaseAge = -1f;
        hammerReleasedToIdle = false;
        releaseSlamPending = false;
        releaseSlamPlayed = false;
        BindOwnerModel();
        Enter(Phase.Raise);
        Evaluate();
        Apply();
        EvaluateHammerRig(0f, 0f);
    }

    public void Parry(Vector3 hitPosition, float compressTime)
    {
        if (!IsGuarding) return;
        Vector2 toHit = hitPosition - transform.position;
        hitDirection = toHit.sqrMagnitude > 0.04f ? toHit.normalized : Vector2.zero;
        hitAmount = hitDirection == Vector2.zero ? 0f : 1f;
        parryCompress = Mathf.Max(0.001f, compressTime);
        parryVisualAge = 0f;
        if (owner != null) lockedFacing = owner.Facing < 0 ? -1 : 1;
        Enter(Phase.Parry);
        Evaluate();
        Apply();
        EvaluateHammerRig(0f, 0f);
    }

    public void Release()
    {
        if (phase != Phase.Parry) return;
        releaseAge = 0f;
        hammerReleasedToIdle = false;
        releaseAnchorLocked = false;
        releaseSlamPlayed = false;
        releaseSlamPending = releaseSlamSound != null && releaseSlamSound.clip != null;
        releaseAnchorWorldPos = modelTransform != null ? modelTransform.position : transform.position;
        RestoreBodyPose(); // 3컷 휘두르기 시작 시 중심축 100% 고정!
        Enter(Phase.Afterglow);
        if (releaseSlamPending && releaseSlamDelay <= 0f) TryPlayReleaseSlam();
        Evaluate();
        Apply();
        EvaluateHammerRig(0f, 0f);
    }

    public void Expire()
    {
        if (!IsGuarding) return;
        expireStartAngle = ReadyAngle;
        expireStartScale = ReadyScale;
        Enter(Phase.Expire);
    }

    private void Enter(Phase next)
    {
        phase = next;
        phaseAge = 0f;
    }

    private void BindOwnerModel()
    {
        RestoreIdleHammer();
        RestoreBodyPose();
        modelTransform = null;
        idleHammerRenderers = null;
        hammerVisualEnabled = false;

        if (hammerRigRoot == null || owner == null || owner.model == null)
            return;

        modelTransform = owner.model.transform;
        Transform idleModel = modelTransform.Find("WeaponModel/HammerModel");
        if (idleModel != null)
            idleHammerRenderers = idleModel.GetComponentsInChildren<SpriteRenderer>(true);

        // 해머 1단계 기술(반격)은 대기/스킬용 해머 모형이 있거나 해머 장착 시 3D 해머 연출을 활성화한다.
        hammerVisualEnabled = idleHammerRenderers != null && idleHammerRenderers.Length > 0;
    }

    private void LateUpdate()
    {
        if (phase == Phase.None || isReturning) return;
        if (owner == null || !owner.gameObject.activeInHierarchy)
        {
            CleanupAndReturnToPool();
            return;
        }

        transform.position = owner.transform.position;
        if (IsGuarding && counter != null && counter.CounterRange != null && counter.CounterRange.enabled)
            radius = Mathf.Max(counter.CounterRange.bounds.extents.x, counter.CounterRange.bounds.extents.y);

        float dt = Time.deltaTime;
        float udt = Time.unscaledDeltaTime;
        phaseAge += dt;
        spin += spinSpeed * dt;
        if (phase == Phase.Parry) parryVisualAge += udt;
        if (releaseAge >= 0f)
        {
            releaseAge += dt;
            if (releaseSlamPending && releaseAge >= releaseSlamDelay)
                TryPlayReleaseSlam();
        }

        // 잡기 등으로 반격 코루틴이 멈춰도 상태를 보고 정리한다.
        if (IsGuarding && (counter == null || !counter.IsWaiting)) Enter(Phase.Expire);
        else if ((phase == Phase.Parry || phase == Phase.Afterglow) && (counter == null || counter.ProtectionRemaining <= 0f)) Enter(Phase.Fade);

        if (phase == Phase.Raise && phaseAge >= raiseTime) Enter(Phase.Guard);

        bool arcStillPlaying = releaseAge >= 0f && releaseAge < WaveTotalDur;
        if ((phase == Phase.Expire && phaseAge >= expireTime) || (phase == Phase.Fade && phaseAge >= fadeTime && !arcStillPlaying))
        {
            CleanupAndReturnToPool();
            return;
        }

        Evaluate();
        Apply();
        EvaluateHammerRig(dt, udt);
    }

    private void CleanupAndReturnToPool()
    {
        RestoreIdleHammer();
        RestoreBodyPose();
        ResetHammerRigVisuals();
        phase = Phase.None;
        releaseAge = -1f;
        releaseSlamPending = false;
        ForceReturnToPool();
    }

    private void TryPlayReleaseSlam()
    {
        releaseSlamPending = false;
        releaseSlamPlayed = true;
        if (releaseSlamSound != null && releaseSlamSound.clip != null && SoundManager.Instance != null)
            SoundManager.Instance.PlaySFX(releaseSlamSound, transform.position);
    }

    private void Evaluate()
    {
        float t;
        switch (phase)
        {
            case Phase.Raise:
                t = Mathf.Clamp01(phaseAge / raiseTime);
                open = Mathf.LerpUnclamped(0.55f, 1f, EaseOutBack(t));
                alpha = Mathf.Clamp01(phaseAge / 0.03f);
                flash = 1f - t;
                glass = 0.55f;
                thin = 0f;
                break;
            case Phase.Guard:
                open = 1f + 0.012f * Mathf.Sin(phaseAge * Mathf.PI * 16f);
                alpha = 1f;
                flash = 0f;
                glass = 0.55f;
                thin = 0f;
                break;
            case Phase.Expire:
                t = Mathf.Clamp01(phaseAge / expireTime);
                open = Mathf.Lerp(1f, 0.9f, t);
                alpha = (1f - t) * (Mathf.Repeat(phaseAge, 0.07f) < 0.035f ? 1f : 0.45f);
                flash = 0f;
                glass = (1f - t) * 0.55f;
                thin = 0f;
                break;
            case Phase.Parry:
                // 패링 순간에는 해머 헤드 C3 응축이 주인공이므로 코어 쉴드 외곽은 빠르게 수축하며 정리된다.
                t = Mathf.Clamp01(parryVisualAge / ParryVisualTotal);
                open = Mathf.Lerp(1f, parryOpen, t * t);
                alpha = Mathf.Lerp(0.85f, 0.15f, t);
                flash = Mathf.Lerp(1f, 0.35f, t);
                glass = 0.25f * (1f - t);
                thin = 0f;
                hitAmount = hitDirection == Vector2.zero ? 0f : Mathf.Lerp(1f, 0.4f, t);
                break;
            case Phase.Afterglow:
                open = 1f + 0.02f * Mathf.Sin(phaseAge * Mathf.PI * 4f);
                alpha = Mathf.Clamp01(phaseAge / 0.1f) * afterglowAlpha;
                if (counter != null && counter.ProtectionRemaining < warnTime && Mathf.Repeat(phaseAge, 0.07f) >= 0.035f)
                    alpha *= 0.25f;
                flash = 0f;
                glass = 0f;
                thin = 1f;
                hitAmount = 0f;
                break;
            case Phase.Fade:
                t = Mathf.Clamp01(phaseAge / fadeTime);
                open = Mathf.Lerp(1f, 0.92f, t);
                alpha = (1f - t) * afterglowAlpha;
                flash = 0f;
                glass = 0f;
                thin = 1f;
                hitAmount = 0f;
                break;
        }
    }

    private void Apply()
    {
        if (shell == null) return;
        shell.GetPropertyBlock(block);
        block.SetFloat(RadiusId, radius * open / halfSize);
        block.SetFloat(AlphaId, alpha);
        block.SetFloat(FlashId, flash);
        block.SetFloat(GlassId, glass);
        block.SetFloat(ThinId, thin);
        block.SetFloat(SpinId, spin);
        block.SetVector(HitId, new Vector4(hitDirection.x, hitDirection.y, hitAmount, 0f));
        shell.SetPropertyBlock(block);
    }

    // ===== 신규 3D 해머 반격 모션·C3 응축·E2-B 횡궤적 평가 =====
    private void EvaluateHammerRig(float dt, float udt)
    {
        if (!hammerVisualEnabled || hammerRigRoot == null)
            return;

        bool stillAttackState = ownerPlayer == null
            || ownerPlayer.AbilityManager == null
            || ownerPlayer.AbilityManager.StateMachine.CurrentState == PlayerState.Attack;

        // 1) 반격준비 (144° 기어1단 자세에서 살짝 낮춘 156° 거치)
        if (phase == Phase.Raise || phase == Phase.Guard)
        {
            if (!stillAttackState)
            {
                ReleaseHammerToIdleNow();
                return;
            }
            if (owner != null) lockedFacing = owner.Facing < 0 ? -1 : 1;
            ActivateRigRoot();
            HideIdleHammer();
            HideArcAndImplosion();
            HideAllGhosts();

            float u = phase == Phase.Raise ? Mathf.Clamp01(phaseAge / raiseTime) : 1f;
            float e = EaseOut(u, 2.6f);
            float breath = phase == Phase.Guard ? Mathf.Sin(phaseAge * Mathf.PI * 4f) * 0.6f : 0f;
            float ang = Mathf.Lerp(Gear1Angle, ReadyAngle, e) + breath;
            float sc = Mathf.Lerp(Gear1Scale, ReadyScale, e);
            float rad = ang * Mathf.Deg2Rad;
            Vector3 hPos = new Vector3(Mathf.Cos(rad) * 0.10f, Mathf.Sin(rad) * 0.10f, 0f);
            Quaternion hRot = Quaternion.AngleAxis(ang - 90f, Vector3.forward);

            ApplyBodyOffset(Mathf.Lerp(-0.10f, ReadyBx, e), Mathf.Lerp(0.02f, ReadyBy, e), Mathf.Lerp(7f, ReadyTilt, e));
            SetMainHammer(true, hPos, hRot, sc, EmissionReady, 1.85f, 3);
            return;
        }

        // 2) 만료(실패) 회수: 156° -> 201.44° 대기 자세로 부드럽게 복귀
        if (phase == Phase.Expire)
        {
            if (!stillAttackState)
            {
                ReleaseHammerToIdleNow();
                return;
            }
            ActivateRigRoot();
            HideIdleHammer();
            HideArcAndImplosion();
            HideAllGhosts();

            float u = Mathf.Clamp01(phaseAge / expireTime);
            float e = SmoothStep(u);
            float ang = Mathf.Lerp(expireStartAngle, IdleAngle, e);
            float sc = Mathf.Lerp(expireStartScale, IdleScale, e);
            float rad = ang * Mathf.Deg2Rad;
            Vector3 hPos = new Vector3(Mathf.Cos(rad) * 0.10f * (1f - e), Mathf.Sin(rad) * 0.10f * (1f - e), 0f);
            Quaternion hRot = Quaternion.AngleAxis(ang - 90f, Vector3.forward);

            ApplyBodyOffset(Mathf.Lerp(ReadyBx, 0f, e), Mathf.Lerp(ReadyBy, 0f, e), Mathf.Lerp(ReadyTilt, 0f, e));
            SetMainHammer(true, hPos, hRot, sc, EmissionReady, Mathf.Lerp(1.6f, 1.0f, e), 3);
            return;
        }

        // 3) 패링 성공(TimeStop + Compress): 해머 헤드 단일 초점 C3 완전 응축!
        if (phase == Phase.Parry)
        {
            ActivateRigRoot();
            HideIdleHammer();
            HideAllGhosts();
            SetArcVisible(false);
            if (tipFlareRenderer != null) tipFlareRenderer.enabled = false;

            float u = Mathf.Clamp01(parryVisualAge / ParryVisualTotal);
            float recoilE = EaseOut(Mathf.Clamp01(u / 0.28f), 2.4f);
            float lockAxis = SmoothStep(Mathf.Clamp01((u - 0.58f) / 0.42f));

            float bx = Mathf.Lerp(Mathf.Lerp(ReadyBx, ParryBx, recoilE), 0f, lockAxis);
            float by = Mathf.Lerp(Mathf.Lerp(ReadyBy, ParryBy, recoilE), 0f, lockAxis);
            float tilt = Mathf.Lerp(Mathf.Lerp(ReadyTilt, ParryTilt, recoilE), 0f, lockAxis);
            ApplyBodyOffset(bx, by, tilt);

            Quaternion qReady = Quaternion.AngleAxis(ReadyAngle - 90f, Vector3.forward);
            Quaternion qParry = Quaternion.AngleAxis(ParryAngle - 90f, Vector3.forward);
            Quaternion qStartFlat = qFlat * Quaternion.AngleAxis(StartDeg - 90f, Vector3.forward);
            Quaternion hRot = Quaternion.Slerp(Quaternion.Slerp(qReady, qParry, recoilE), qStartFlat, lockAxis * 0.78f);

            float angRad = Mathf.Lerp(ReadyAngle, ParryAngle, recoilE) * Mathf.Deg2Rad;
            Vector3 hPos = new Vector3(Mathf.Cos(angRad) * 0.14f, Mathf.Sin(angRad) * 0.14f, 0f);
            float hSc = Mathf.Lerp(ReadyScale, ParryScale, recoilE) + Mathf.Pow(u, 2.2f) * 0.20f;

            Color em = Color.Lerp(EmissionReady, EmissionParry, Mathf.Clamp01(u * 1.4f));
            SetMainHammer(true, hPos, hRot, hSc, em, 2.2f + u * 1.6f, 3);

            // 해머 헤드 위치에 C3 응축 쿼드 & 코어->해머 헤드 공급선 배치
            Vector3 headLocal = hPos + hRot * (Vector3.up * (HammerTipAlong * hSc));
            if (implosionRenderer != null)
            {
                implosionRenderer.enabled = true;
                implosionRenderer.transform.localPosition = new Vector3(headLocal.x, headLocal.y, 0f);
                implosionRenderer.transform.localRotation = Quaternion.identity;
                implosionRenderer.GetPropertyBlock(block);
                block.SetFloat(ProgressId, u);
                block.SetFloat(AlphaId, 1f);
                block.SetFloat(ClockId, Time.unscaledTime);
                implosionRenderer.SetPropertyBlock(block);
            }
            UpdateCoreTether(true, headLocal, u);
            return;
        }

        // 4) E2-B 초고속 0.16s 245° 횡휘두르기 + 2겹 3D 고속 파동 + 0.24s 대기 복귀
        if (releaseAge >= 0f && (releaseAge < HammerReturnDur + SwingDur || releaseAge < WaveTotalDur))
        {
            if (stillAttackState && !hammerReleasedToIdle)
            {
                if (modelTransform != null) releaseAnchorWorldPos = modelTransform.position;
            }
            else
            {
                releaseAnchorLocked = true;
            }
            ActivateRigRoot(releaseAnchorLocked);
            RestoreBodyPose(); // 3컷 내내 중심축 100% 고정!
            if (implosionRenderer != null) implosionRenderer.enabled = false;
            UpdateCoreTether(false, Vector3.zero, 0f);

            bool inSwing = releaseAge < SwingDur;
            float swingU = Mathf.Clamp01(releaseAge / SwingDur);
            float headDeg, tailDeg, arcAlpha, tipAmt;

            if (inSwing)
            {
                ComputeSnapSwing(swingU, out float curDeg, out Vector3 pos, out Quaternion rot, out float sc);
                headDeg = curDeg;
                float tailRetract = Mathf.Pow(Mathf.Max(0f, (swingU - 0.55f) / 0.45f), 1.6f) * (SwingSweepDeg * 0.26f);
                tailDeg = StartDeg - tailRetract;
                arcAlpha = swingU < 0.05f ? (0.45f + 0.55f * (swingU / 0.05f)) : 1f;
                tipAmt = 1f - Mathf.Pow(swingU, 1.8f) * 0.65f;

                if (stillAttackState && !hammerReleasedToIdle)
                {
                    HideIdleHammer();
                    Quaternion qParry = Quaternion.AngleAxis(ParryAngle - 90f, Vector3.forward);
                    Quaternion blendedRot = Quaternion.Slerp(qParry, rot, EaseOut(Mathf.Clamp01(swingU / 0.06f), 2.0f));
                    Vector3 headLocal = pos + blendedRot * (Vector3.up * (HammerTipAlong * sc));
                    int order = headLocal.z > 0.05f ? -1 : 3;
                    SetMainHammer(true, pos, blendedRot, sc, EmissionRelease, 2.85f, order);
                    UpdateSwingGhosts(swingU, curDeg, arcAlpha);
                    UpdateTipFlare(true, headLocal, tipAmt, order + 2);
                }
                else
                {
                    ReleaseHammerOnly();
                }
            }
            else
            {
                float postT = releaseAge - SwingDur;
                ComputeSnapSwing(1f, out float endDeg, out Vector3 endPos, out Quaternion endRot, out float endSc);
                headDeg = endDeg;
                tailDeg = StartDeg - SwingSweepDeg * Mathf.Lerp(0.26f, 0.80f, Mathf.Pow(Mathf.Clamp01(postT / ArcFadeDur), 1.4f));
                arcAlpha = Mathf.Max(0f, 1f - postT / ArcFadeDur);
                tipAmt = Mathf.Max(0f, 0.35f * (1f - postT / 0.11f));

                HideAllGhosts();
                if (stillAttackState && !hammerReleasedToIdle && postT < HammerReturnDur)
                {
                    HideIdleHammer();
                    float retE = SmoothStep(Mathf.Clamp01(postT / HammerReturnDur));
                    Quaternion idleQ = Quaternion.AngleAxis(IdleAngle - 90f, Vector3.forward);
                    Quaternion curRot = Quaternion.Slerp(endRot, idleQ, retE);
                    Vector3 curPos = Vector3.Lerp(endPos, Vector3.zero, retE);
                    float curSc = Mathf.Lerp(endSc * 0.88f, IdleScale, retE);
                    Vector3 headLocal = curPos + curRot * (Vector3.up * (HammerTipAlong * curSc));
                    int order = headLocal.z > 0.05f ? -1 : 3;
                    SetMainHammer(true, curPos, curRot, curSc, Color.Lerp(EmissionRelease, EmissionReady, retE), Mathf.Lerp(2.4f, 1.3f, retE), order);
                    UpdateTipFlare(tipAmt > 0.02f, headLocal, tipAmt, order + 2);
                }
                else
                {
                    ReleaseHammerOnly();
                }
            }

            // 궤적 & 2겹 3D 고속 파동 갱신 (대시로 빠져나가도 궤적·파동 잔광은 깔끔하게 끝까지 퍼진다)
            bool showArc = arcAlpha > 0.01f || releaseAge < WaveTotalDur;
            UpdateArcRenderers(showArc, headDeg, tailDeg, arcAlpha, releaseAge, tipAmt);
            return;
        }

        // 모든 해머/궤적 연출 종료 -> 대기 해머 즉시 원복 및 리그 숨김
        ReleaseHammerToIdleNow();
    }

    private void ComputeSnapSwing(float u, out float curDeg, out Vector3 pos, out Quaternion rot, out float sc)
    {
        float cu = Mathf.Clamp01(u);
        float swCurve = 1f - Mathf.Pow(1f - cu, SnapPow);
        curDeg = StartDeg - SwingSweepDeg * swCurve;
        float rad = curDeg * Mathf.Deg2Rad;
        float grip = Mathf.Lerp(0.32f, 0.88f, Mathf.Sin(cu * Mathf.PI * 0.72f + 0.25f));
        pos = qFlat * new Vector3(Mathf.Cos(rad) * grip, Mathf.Sin(rad) * grip, 0f);
        float lean = 26f * Mathf.Sin(cu * Mathf.PI);
        rot = qFlat * Quaternion.AngleAxis(curDeg - 90f, Vector3.forward) * Quaternion.AngleAxis(lean, Vector3.up);
        sc = Mathf.Lerp(ParryScale, SwingScalePeak, Mathf.Pow(Mathf.Sin(cu * Mathf.PI * 0.75f + 0.22f), 0.7f));
    }

    private void ActivateRigRoot(bool useLockedReleaseAnchor = false)
    {
        if (hammerRigRoot == null) return;
        if (!hammerRigRoot.gameObject.activeSelf) hammerRigRoot.gameObject.SetActive(true);
        // 본체 위치·좌우 반전을 미러링(Player 계층에 재부모화하지 않아 Animator 오염 0%)
        if (useLockedReleaseAnchor)
            hammerRigRoot.position = releaseAnchorWorldPos;
        else if (modelTransform != null)
            hammerRigRoot.position = modelTransform.position;
        else
            hammerRigRoot.localPosition = Vector3.zero;
        hammerRigRoot.localScale = new Vector3(lockedFacing, 1f, 1f);
        hammerRigRoot.localRotation = Quaternion.identity;
    }

    private void SetMainHammer(bool visible, Vector3 pos, Quaternion rot, float scale, Color emission, float intensity, int sortingOrder)
    {
        if (hammerPivot == null || hammerMeshRenderer == null) return;
        if (hammerPivot.gameObject.activeSelf != visible) hammerPivot.gameObject.SetActive(visible);
        if (!visible) return;
        hammerPivot.localPosition = pos;
        hammerPivot.localRotation = rot;
        hammerPivot.localScale = Vector3.one * scale;
        hammerMeshRenderer.sortingOrder = sortingOrder;
        hammerMeshRenderer.GetPropertyBlock(block);
        block.SetColor(EmissionColorId, emission);
        block.SetFloat(BodyId, 0.056f);
        block.SetFloat(AlphaId, 1f);
        block.SetFloat(IntensityId, intensity);
        hammerMeshRenderer.SetPropertyBlock(block);
    }

    private void UpdateSwingGhosts(float swingU, float mainDeg, float swingAlpha)
    {
        ActiveGhostCount = 0;
        if (ghostPivots == null || ghostRenderers == null) return;
        int count = Mathf.Min(ghostPivots.Length, ghostRenderers.Length);
        for (int g = 0; g < count; g++)
        {
            if (ghostPivots[g] == null || ghostRenderers[g] == null) continue;
            float gu = Mathf.Max(0f, swingU - (g + 1) * 0.048f);
            ComputeSnapSwing(gu, out float gDeg, out Vector3 gPos, out Quaternion gRot, out float gSc);
            bool show = Mathf.Abs(gDeg - mainDeg) > 4f;
            ghostPivots[g].gameObject.SetActive(show);
            if (!show) continue;

            ActiveGhostCount++;
            float sc = gSc * (1f - (g + 1) * 0.025f);
            ghostPivots[g].localPosition = gPos;
            ghostPivots[g].localRotation = gRot;
            ghostPivots[g].localScale = Vector3.one * sc;

            Vector3 gHead = gPos + gRot * (Vector3.up * (HammerTipAlong * sc));
            ghostRenderers[g].sortingOrder = gHead.z > 0.05f ? -1 : 2;
            ghostRenderers[g].GetPropertyBlock(block);
            block.SetColor(EmissionColorId, (g & 1) == 0 ? GhostCyan : GhostMagenta);
            block.SetFloat(BodyId, 0f);
            block.SetFloat(AlphaId, (0.52f / Mathf.Pow(g + 1, 0.85f)) * swingAlpha);
            block.SetFloat(IntensityId, 2.0f);
            ghostRenderers[g].SetPropertyBlock(block);
        }
    }

    private void UpdateCoreTether(bool visible, Vector3 headLocal, float u)
    {
        if (coreTetherRenderer == null) return;
        float dist = new Vector2(headLocal.x, headLocal.y).magnitude;
        if (!visible || u <= 0.04f || dist < 0.15f)
        {
            coreTetherRenderer.enabled = false;
            return;
        }
        coreTetherRenderer.enabled = true;
        Transform tt = coreTetherRenderer.transform;
        tt.localPosition = new Vector3(headLocal.x * 0.5f, headLocal.y * 0.5f, 0f);
        tt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(headLocal.y, headLocal.x) * Mathf.Rad2Deg);
        float spriteUnit = coreTetherRenderer.sprite != null ? Mathf.Max(0.01f, coreTetherRenderer.sprite.bounds.size.x) : 6.2f;
        float thickness = Mathf.Lerp(0.10f, 0.24f, u);
        tt.localScale = new Vector3(dist / spriteUnit, thickness / spriteUnit, 1f);
        coreTetherRenderer.color = Color.Lerp(new Color(0.22f, 0.92f, 1f, 0.72f), new Color(1f, 1f, 1f, 1f), u);
    }

    private void UpdateArcRenderers(bool visible, float headDeg, float tailDeg, float arcAlpha, float waveAge, float tipAmt)
    {
        SetArcVisible(visible);
        if (!visible) return;
        ApplyArcBlock(arcBackRenderer, headDeg, tailDeg, arcAlpha, waveAge, tipAmt);
        ApplyArcBlock(arcFrontRenderer, headDeg, tailDeg, arcAlpha, waveAge, tipAmt);
    }

    private void ApplyArcBlock(SpriteRenderer sr, float headDeg, float tailDeg, float arcAlpha, float waveAge, float tipAmt)
    {
        if (sr == null) return;
        sr.transform.localPosition = Vector3.zero;
        sr.transform.localRotation = qFlat;
        sr.GetPropertyBlock(block);
        block.SetFloat(HeadId, headDeg);
        block.SetFloat(TailId, tailDeg);
        block.SetFloat(AlphaId, arcAlpha);
        block.SetFloat(WaveAgeId, waveAge);
        block.SetFloat(TipFlareId, tipAmt);
        sr.SetPropertyBlock(block);
    }

    private void UpdateTipFlare(bool visible, Vector3 headLocal, float amt, int order)
    {
        if (tipFlareRenderer == null) return;
        tipFlareRenderer.enabled = visible && amt > 0.02f;
        if (!tipFlareRenderer.enabled) return;
        tipFlareRenderer.sortingOrder = order;
        tipFlareRenderer.transform.localPosition = new Vector3(headLocal.x, headLocal.y, 0f);
        float s = (0.34f + amt * 0.26f);
        tipFlareRenderer.transform.localScale = new Vector3(s, s, 1f);
        tipFlareRenderer.color = new Color(1f, 1f, 1f, amt * 0.90f);
    }

    private void ReleaseHammerOnly()
    {
        hammerReleasedToIdle = true;
        if (hammerPivot != null && hammerPivot.gameObject.activeSelf) hammerPivot.gameObject.SetActive(false);
        HideAllGhosts();
        if (tipFlareRenderer != null) tipFlareRenderer.enabled = false;
        RestoreIdleHammer();
        RestoreBodyPose();
    }

    private void ReleaseHammerToIdleNow()
    {
        ReleaseHammerOnly();
        HideArcAndImplosion();
        if (hammerRigRoot != null && hammerRigRoot.gameObject.activeSelf) hammerRigRoot.gameObject.SetActive(false);
    }

    private void ResetHammerRigVisuals()
    {
        ActiveGhostCount = 0;
        if (hammerPivot != null) hammerPivot.gameObject.SetActive(false);
        HideAllGhosts();
        HideArcAndImplosion();
        if (tipFlareRenderer != null) tipFlareRenderer.enabled = false;
        if (hammerRigRoot != null) hammerRigRoot.gameObject.SetActive(false);
    }

    private void HideAllGhosts()
    {
        ActiveGhostCount = 0;
        if (ghostPivots == null) return;
        for (int i = 0; i < ghostPivots.Length; i++)
            if (ghostPivots[i] != null && ghostPivots[i].gameObject.activeSelf)
                ghostPivots[i].gameObject.SetActive(false);
    }

    private void HideArcAndImplosion()
    {
        SetArcVisible(false);
        if (implosionRenderer != null) implosionRenderer.enabled = false;
        if (coreTetherRenderer != null) coreTetherRenderer.enabled = false;
    }

    private void SetArcVisible(bool visible)
    {
        if (arcBackRenderer != null) arcBackRenderer.enabled = visible;
        if (arcFrontRenderer != null) arcFrontRenderer.enabled = visible;
    }

    private void ApplyBodyOffset(float x, float y, float tiltDeg)
    {
        if (modelTransform == null) return;
        modelTransform.localPosition = new Vector3(x, y, 0f);
        modelTransform.localRotation = Quaternion.Euler(0f, 0f, tiltDeg);
        bodyPoseApplied = true;
    }

    private void RestoreBodyPose()
    {
        if (!bodyPoseApplied) return;
        if (modelTransform != null)
        {
            modelTransform.localPosition = Vector3.zero;
            modelTransform.localRotation = Quaternion.identity;
        }
        bodyPoseApplied = false;
    }

    private void HideIdleHammer()
    {
        if (idleHammerHidden || idleHammerRenderers == null) return;
        for (int i = 0; i < idleHammerRenderers.Length; i++)
            if (idleHammerRenderers[i] != null && idleHammerRenderers[i].enabled)
                idleHammerRenderers[i].enabled = false;
        idleHammerHidden = true;
    }

    private void RestoreIdleHammer()
    {
        if (!idleHammerHidden || idleHammerRenderers == null) return;
        for (int i = 0; i < idleHammerRenderers.Length; i++)
            if (idleHammerRenderers[i] != null)
                idleHammerRenderers[i].enabled = true;
        idleHammerHidden = false;
    }

    private static Quaternion HighFlatPlaneQuat(float tiltX, float rollZ)
        => Quaternion.AngleAxis(rollZ, Vector3.forward) * Quaternion.AngleAxis(tiltX - 90f, Vector3.right);

    private static float SmoothStep(float u)
    {
        u = Mathf.Clamp01(u);
        return u * u * (3f - 2f * u);
    }

    private static float EaseOut(float u, float p) => 1f - Mathf.Pow(1f - Mathf.Clamp01(u), p);

    private static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }
}
