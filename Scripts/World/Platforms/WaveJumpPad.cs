using System;
using UnityEngine;

/// <summary>
/// 공압 사출 점프대. 2026-12-16 상호작용 전환: 밟거나 지나가면 쏘던 방식이 전투 중 뜻하지 않게 작동해, 크레인처럼 상호작용 키(↑)로만 쓴다.
/// - 붙기(FacilityZip) 대상이다(IZipAnchor). 땅·공중 어디서든 반경 안에서 ↑를 누르면 크레인에 붙을 때와 같은 표시·이동(직선·표적 괄호·와이어·견인 띠)으로
///   발판 위에 온 뒤 바로 쏘아 올린다. 이미 발판 위에 있으면 짧은 붙기로 같은 경로를 탄다. ↑ 뒤 0.08초 안의 공격 입력은 위 공격으로 보고 붙지 않는다(FacilityZip 규칙).
/// - 붙기 이동이 끝나면 AcceptZip이 발사를 예약하고, 붙기 보호가 풀린 뒤의 첫 고정 틱에 기존 이동 경로의 Velocity에 발사 속도를 넣는다(위치 직접 변경 없음).
///   매달리는 시설이 아니라 HasRider는 늘 false다(도착 직후 FacilityZip이 구속을 바로 놓는다).
/// - 쏜 뒤 rearmTime(0.8초) 동안 다시 쓸 수 없다. 그동안 충전 막대가 한 칸씩 차고 압력계 바늘이 올라간다.
/// - 레일을 달리는 광차는 예전처럼 발판 위를 지나면 자동으로 쏜다(위로 쏘는 발판만).
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(100)] // 캐릭터가 이번 틱의 이동·착지를 마친 뒤에 발사·감지한다.
public sealed class WaveJumpPad : WaveEnvironmentDevice, IZipAnchor, IFacilityHighlightSource
{
    [Header("발사")]
    [Tooltip("일반 점프의 속도·중력. 여기서 일반 점프 높이와 발사 속도를 계산한다.")]
    [SerializeField] private PlayerJumpDataSO jumpData;
    [Tooltip("기본 높이 배율. 버튼을 끝까지 누른 일반 점프 높이의 몇 배까지 올릴지다. 배치마다 Wave 격자 편집기에서 바꿀 수 있다.")]
    [SerializeField, Min(1f)] private float heightMultiplier = 3.5f;
    [Tooltip("옆으로 설치했을 때 미는 외부 힘을 위로 쏠 때와 같은 거리가 되게 계산하는 데 쓰는 플레이어 값(외부 속도 상한·감쇠).")]
    [SerializeField, Min(.1f)] private float externalSpeedCap = 20f;
    [SerializeField, Min(.1f)] private float externalDamp = 30f;
    [Tooltip("옆으로 밀리는 동안 반대 방향을 누르면 밀림을 더 빨리 줄이는 정도(칸/초²). 밀려가는 중에도 조작할 수 있게 한다.")]
    [SerializeField, Min(0f)] private float steerBrake = 60f;
    [Tooltip("한 번 쏜 뒤 다시 쓸 수 있을 때까지의 시간(초). 이 동안 충전 막대가 차고 압력계 바늘이 올라간다.")]
    [SerializeField, Min(0f)] private float rearmTime = .8f;
    [Tooltip("붙기 이동이 끝난 뒤 발사를 기다리는 최대 시간(초). 다른 구속이 이보다 오래 남으면 쏘지 않는다.")]
    [SerializeField, Min(.05f)] private float launchWaitLimit = .3f;

    [Header("광차 자동 발사")]
    [Tooltip("장치 원점 기준의 광차 감지 영역. 차체 가운데가 이 폭 안을 지나면 쏜다(Player는 감지하지 않는다).")]
    [SerializeField] private Vector2 senseOffset = new Vector2(0f, -.325f);
    [SerializeField] private Vector2 senseSize = new Vector2(.9f, .35f);
    [SerializeField] private LayerMask targetMask;

    [Header("붙기(상호작용 키 ↑)")]
    [Tooltip("상호작용 키로 이 점프대에 붙을 수 있는 거리(칸, Player 몸 중심 ~ 발판 위 몸 중심). 배치마다 Wave 격자 편집기에서 바꿀 수 있다.")]
    [SerializeField, Min(1f)] private float zipRadius = 6f;
    [Tooltip("표적 괄호 중심(장치 로컬)과 반폭·반높이. 생성 도구가 같은 값으로 괄호 Mesh를 굽는다.")]
    [SerializeField] private Vector2 aimCenterOffset = new Vector2(0f, -.3f);
    [SerializeField] private Vector2 aimFrameHalf = new Vector2(.62f, .3f);
    [Tooltip("선택됐을 때 키 안내 자리(장치 로컬).")]
    [SerializeField] private Vector2 promptOffset = new Vector2(0f, .12f);
    [SerializeField, Min(0f)] private float candidateLevel = .3f;
    [SerializeField, Min(0f)] private float focusLevel = .9f;
    [SerializeField, Min(0f)] private float lockedLevel = 1.6f;

    [Header("붙기 표시(크레인과 같은 부품 — ZipAnchorFx가 그린다)")]
    [SerializeField] private MeshFilter aimLine;
    [SerializeField] private Renderer[] aimLineLights = Array.Empty<Renderer>();
    [SerializeField] private Transform aimBrackets;
    [SerializeField] private Renderer[] aimBracketLights = Array.Empty<Renderer>();
    [SerializeField] private MeshFilter zipWire;
    [SerializeField] private Renderer[] zipWireLights = Array.Empty<Renderer>();
    [SerializeField] private MeshFilter towBand, towCore, towHead;
    [SerializeField] private Renderer[] towBandLights = Array.Empty<Renderer>();
    [SerializeField] private Renderer[] towCoreLights = Array.Empty<Renderer>();
    [SerializeField] private Renderer[] towHeadLights = Array.Empty<Renderer>();
    [SerializeField] private Transform launchFlash;
    [SerializeField] private Renderer[] launchFlashLights = Array.Empty<Renderer>();
    [SerializeField] private ParticleSystem zipStreaks, zipFlare;
    [SerializeField] private CanvasGroup zipPrompt;
    [SerializeField] private SoundOptions zipLaunchSound = new SoundOptions();
    [SerializeField, Min(.005f)] private float wireWidth = .03f;
    [SerializeField, Min(.005f)] private float wireSpacing = .12f;
    [SerializeField, Min(0f)] private float wireTightSpacing = .04f;
    [SerializeField, Min(.01f)] private float wireExtendTime = .05f;
    [SerializeField, Min(.005f)] private float aimWidth = .05f;
    [SerializeField, Min(.02f)] private float aimDash = .32f;
    [SerializeField, Min(0f)] private float aimGap = .18f;
    [SerializeField] private float aimFlow = 3f;
    [SerializeField, Min(0f)] private float aimStartGap = .55f;

    [Header("연출 (등장·퇴장 Clip이 다루지 않는 시각 부품)")]
    [Tooltip("발사 순간 피스톤 막대와 함께 솟았다가 내려앉는 발판.")]
    [SerializeField] private Transform plate;
    [SerializeField, Min(0f)] private float plateRise = .26f;
    [SerializeField, Min(.01f)] private float plateRiseTime = .05f;
    [SerializeField, Min(.01f)] private float plateSettleTime = .45f;
    [Tooltip("압력계 바늘(회전만). 각도 = 빈 압력 → 가득 찬 압력(도, 장치 로컬).")]
    [SerializeField] private Transform gaugeNeedle;
    [SerializeField] private float needleFullAngle = 30f;
    [SerializeField] private float needleEmptyAngle = 180f;
    [Tooltip("충전 막대 발광 부품. 양쪽 3칸씩 [왼쪽 안→밖, 오른쪽 안→밖] 순서.")]
    [SerializeField] private Renderer[] chargeBarLights = Array.Empty<Renderer>();
    [Tooltip("실린더 표시등·발판 발광선.")]
    [SerializeField] private Renderer[] cylinderLights = Array.Empty<Renderer>();
    [SerializeField] private Renderer[] plateGlowLights = Array.Empty<Renderer>();
    [SerializeField] private FeedbackDataSO launchFeedback;
    [SerializeField] private Vector2 feedbackOffset = new Vector2(0f, -.2f);

    /// <summary>발사 수(Player·광차).</summary>
    public int LaunchCount { get; private set; }
    /// <summary>상호작용(붙기)으로 쏜 수(검사용).</summary>
    public int ZipLaunches { get; private set; }
    /// <summary>이 개체에 적용된 높이 배율.</summary>
    public float HeightMultiplier => currentMultiplier;
    /// <summary>붙기 이동을 마치고 발사를 기다리는 중인지(검사용).</summary>
    public bool LaunchPending => pendingRider != null;
    /// <summary>재장전을 마쳐 다시 쓸 수 있는지(사용 시점 조건은 보지 않는다).</summary>
    public bool Charged => Time.time >= nextReadyTime;
    /// <summary>지금 충전량 0~1(검사·표시용).</summary>
    public float Charge => rearmTime <= 0f || Charged ? 1f : Mathf.Clamp01(1f - (nextReadyTime - Time.time) / rearmTime);
    /// <summary>붙기 목록에 올라 있는지(검사용).</summary>
    public bool ZipRegistered => registered;
    /// <summary>붙기 대상으로 선택돼 있는지(검사용).</summary>
    public bool ZipFocused => focused;
    /// <summary>키 안내 투명도(검사용).</summary>
    public float PromptAlpha => fx != null ? fx.PromptAlpha : 0f;
    /// <summary>표시 검사용(크레인과 같은 이름).</summary>
    public bool AimShown => fx != null && fx.AimShown;
    public float BracketLevel => fx != null ? fx.BracketLevel : 0f;
    public bool WireShown => fx != null && fx.WireShown;
    public bool TowShown => fx != null && fx.TowShown;
    public int LaunchFlashes => fx != null ? fx.LaunchFlashes : 0;
    /// <summary>압력계 바늘 지금 각도(도, 검사용).</summary>
    public float NeedleAngle => needleAngle;
    /// <summary>켜진 충전 막대 수(검사용).</summary>
    public int LitBars { get; private set; }

    private float currentMultiplier = 3.5f;
    private float activeRadius = 6f;
    private WaveDeviceParameter HeightParameter => new WaveDeviceParameter("height", "점프 높이",
        "버튼을 끝까지 누른 일반 점프 높이의 몇 배까지 쏘아 올릴지입니다. 옆으로 설치하면 같은 거리만큼 밀어냅니다.", "배", 1f, 8f, .5f, heightMultiplier);
    private WaveDeviceParameter RadiusParameter => new WaveDeviceParameter(ZipCraneBase.ZipRadiusKey, "붙기 반경",
        "상호작용 키(↑)로 이 점프대에 붙어 발사할 수 있는 거리입니다(Player 몸 중심 ~ 발판 위 몸 중심). 공중에서도 됩니다.", "칸", 2f, 14f, .5f, zipRadius);
    public override WaveDeviceParameter[] Parameters => new[] { HeightParameter, RadiusParameter };

    public override void ApplySettings(WaveDeviceSetting[] overrides)
    {
        currentMultiplier = WaveDeviceSettings.Value(overrides, HeightParameter);
        activeRadius = WaveDeviceSettings.Value(overrides, RadiusParameter);
    }

    public override bool TryGetRange(WaveDeviceSetting[] overrides, out WaveDeviceRange range)
    {
        // 칸 바닥에서 재는 발이 오르는 높이. 장치와 함께 회전해 옆 설치에서는 밀려나는 거리를 가리킨다.
        float height = NormalHeight * WaveDeviceSettings.Value(overrides, HeightParameter);
        range = new WaveDeviceRange(WaveEnvironmentTool.RangeShape.Box, new Vector2(0f, -.5f + height * .5f), new Vector2(.6f, height), new Color(.25f, .55f, 1f, .85f));
        return true;
    }

    /// <summary>버튼을 끝까지 누른 일반 점프가 고정 틱 적분으로 실제 오르는 높이(칸).</summary>
    private float NormalHeight
    {
        get
        {
            float jump = jumpData != null ? jumpData.jumpForce : 10f;
            float low = Mathf.Max(.01f, Mathf.Abs(jumpData != null ? jumpData.lowGravity : -15f));
            return Mathf.Max(0f, jump * jump / (2f * low) - jump * Time.fixedDeltaTime * .5f);
        }
    }

    /// <summary>옆으로 설치했을 때 위로 쏠 때와 같은 거리를 밀어내는 외부 힘. 상한까지는 등속, 그 아래는 감쇠로 줄어든다.</summary>
    public float SideLaunchForce
    {
        get
        {
            float distance = NormalHeight * currentMultiplier;
            float capped = externalSpeedCap * externalSpeedCap / (2f * externalDamp);
            if (distance <= capped) return Mathf.Sqrt(2f * externalDamp * distance);
            return externalSpeedCap + (distance - capped) * externalDamp / externalSpeedCap;
        }
    }

    /// <summary>
    /// 발사 속도(칸/초). 고정 틱 적분은 속도를 먼저 줄인 뒤 이동하므로 연속식보다 v·dt/2만큼 낮게 오른다.
    /// 일반 점프 높이와 목표 높이에 같은 보정을 적용해 실제로 오르는 높이의 비율을 맞춘다.
    /// </summary>
    public float LaunchSpeed
    {
        get
        {
            float high = Mathf.Max(.01f, Mathf.Abs(jumpData != null ? jumpData.highGravity : -55f));
            float step = Time.fixedDeltaTime;
            float targetHeight = NormalHeight * currentMultiplier;
            // 발사한 뒤에는 점프 버튼과 무관하게 높은 중력만 적용되도록 만들어 둔다(Launch 참고).
            float half = high * step * .5f;
            return half + Mathf.Sqrt(half * half + 2f * high * targetHeight);
        }
    }

    private Collider2D[] hits = new Collider2D[8];
    private Vector3 plateRest;
    private float nextReadyTime;
    private float launchedAt = float.NegativeInfinity;
    private PlayerController sidePushed;
    private float sideDirection;
    private PlayerController pendingRider;
    private float pendingAt;
    private bool registered, focused;
    private float needleAngle;
    private FacilityHighlight highlight;
    private ZipAnchorFx fx;
    private FacilityLights chargeLamp, cylinderLamp, plateGlowLamp;

    protected override void Awake()
    {
        base.Awake();
        if (targetMask.value == 0) targetMask = LayerMask.GetMask("Player");
        if (plate != null) plateRest = plate.localPosition;
        needleAngle = needleFullAngle;
        highlight = GetComponent<FacilityHighlight>();
        chargeLamp = new FacilityLights(chargeBarLights);
        cylinderLamp = new FacilityLights(cylinderLights);
        plateGlowLamp = new FacilityLights(plateGlowLights);
        fx = new ZipAnchorFx(this, new ZipAnchorFx.Parts
        {
            AimLine = aimLine, Wire = zipWire, TowBand = towBand, TowCore = towCore, TowHead = towHead,
            AimLights = aimLineLights, BracketLights = aimBracketLights, WireLights = zipWireLights,
            TowBandLights = towBandLights, TowCoreLights = towCoreLights, TowHeadLights = towHeadLights, FlashLights = launchFlashLights,
            Brackets = aimBrackets, Flash = launchFlash, Streaks = zipStreaks, Flare = zipFlare, Prompt = zipPrompt,
        });
    }

    protected override void ResetDevice()
    {
        UnregisterZip();
        sidePushed = null;
        pendingRider = null;
        nextReadyTime = 0f;
        launchedAt = float.NegativeInfinity;
        LaunchCount = ZipLaunches = 0;
        LitBars = 0;
        needleAngle = needleFullAngle;
        fx?.Restore();
        fx?.ResetState();
        chargeLamp?.Restore();
        cylinderLamp?.Restore();
        plateGlowLamp?.Restore();
    }

    protected override void OnDeviceLeaving()
    {
        sidePushed = null;
        pendingRider = null;
        UnregisterZip();
    }

    // 등장을 마치는 프레임에 WaveEnvironmentLifecycle이 저장된 자세로 되돌린 것을 바로 덮어쓰고 붙기 목록에 올린다.
    protected override void OnDeviceReady()
    {
        ApplyPose(0f);
        SyncRegistration();
    }

    protected override void OnDestroy()
    {
        UnregisterZip();
        fx?.Release();
        base.OnDestroy();
    }

    // ── 붙기 대상(IZipAnchor) ─────────────────────────────

    public bool ZipAvailable => registered && isActiveAndEnabled && IsOperating && pendingRider == null && Charged
        && (fx == null || fx.Incoming == null) && FacilityAccess.CombatAllows;

    /// <summary>발판 위에 선 몸통 바닥 가운데(월드). 장치의 밟는 면(로컬 아래 −0.5) 바깥으로 몸 반높이만큼 띄운 몸 중심에서 잰다(옆·거꾸로 설치 대비).</summary>
    public Vector2 ZipFeet
    {
        get
        {
            Vector2 surface = transform.TransformPoint(new Vector2(0f, -.5f));
            Vector2 center = surface + (Vector2)transform.up * ZipCraneBase.BodyHalfHeight;
            return center - Vector2.up * ZipCraneBase.BodyHalfHeight;
        }
    }

    public float ZipRadius => activeRadius;

    /// <summary>와이어가 나가는 자리 = 발판 가운데.</summary>
    public Vector2 ZipHookPoint => plate != null ? (Vector2)plate.position : (Vector2)transform.TransformPoint(new Vector2(0f, -.17f));

    /// <summary>매달리는 시설이 아니다(도착 직후 붙기 보호가 바로 풀리고 발사한다).</summary>
    public bool HasRider(PlayerController player) => false;

    public bool FacilityReady => ZipAvailable;

    public void SetZipFocus(bool on)
    {
        if (focused == on) return;
        focused = on;
        if (highlight != null) highlight.SetFocus(on);
        fx?.SetPrompt(on);
    }

    public void BeginZipIn(PlayerController player) => fx?.BeginZipIn(player, ZipHookPoint, zipLaunchSound);

    public void EndZipIn(bool arrived) => fx?.EndZipIn(arrived);

    public bool AcceptZip(PlayerController player)
    {
        if (player == null || !registered || !IsOperating || pendingRider != null || !Charged) return false;
        pendingRider = player;
        pendingAt = Time.time;
        SetZipFocus(false);
        return true;
    }

    public void ReleaseForZip(PlayerController player) { }

    private Vector2 AimCenter => transform.TransformPoint(aimCenterOffset);
    // 괄호 상자는 장치와 함께 돌지 않으므로(위치만 옮긴다) 옆으로 설치하면 반폭·반높이를 바꿔 쓴다.
    private Vector2 AimHalf => Mathf.Abs(transform.up.y) >= .5f ? aimFrameHalf : new Vector2(aimFrameHalf.y, aimFrameHalf.x);
    private Vector2 PromptPoint => transform.TransformPoint(promptOffset);

    // 작동 중(등장 완료 ~ 퇴장 전)에만 붙기 목록에 둔다. 방 보류로 꺼졌다 켜져도 Update가 다시 맞춘다.
    private void SyncRegistration()
    {
        bool want = Application.isPlaying && isActiveAndEnabled && IsOperating;
        if (want == registered) return;
        if (want)
        {
            registered = true;
            FacilityZip.Register(this);
        }
        else UnregisterZip();
    }

    private void UnregisterZip()
    {
        if (registered)
        {
            registered = false;
            FacilityZip.Unregister(this);
        }
        SetZipFocus(false);
        fx?.ClearIncoming();
    }

    // ── 발사 ─────────────────────────────

    private void FixedUpdate()
    {
        SteerSidePush();
        if (pendingRider != null) { TryPendingLaunch(); return; }
        if (!IsOperating || !Charged || transform.up.y < .5f) return;
        SenseCart();
    }

    // 붙기 이동을 마친 Player: 붙기 보호(구속)가 풀린 첫 고정 틱에 쏜다. 다른 구속·입력 차단이 오래 남으면 쏘지 않고 잊는다.
    private void TryPendingLaunch()
    {
        var player = pendingRider;
        if (!IsOperating || player == null || !player.isActiveAndEnabled || (player.Health != null && player.Health.IsDead))
        {
            pendingRider = null;
            return;
        }
        bool confined = (player.Motor != null && player.Motor.IsConfined) || WavePlayerStart.IsHolding(player);
        if (!confined && player.CanReceiveInput)
        {
            pendingRider = null;
            Launch(player);
            ZipLaunches++;
            return;
        }
        if (Time.time - pendingAt > launchWaitLimit) pendingRider = null;
    }

    // 2026-12-08 광차: 레일을 달리는 광차(피격 상자가 Player 층)도 차체 가운데가 발판 위를 지날 때 같은 높이로 쏜다. 위로 쏘는 발판만. Player는 감지하지 않는다.
    private void SenseCart()
    {
        Vector2 center = transform.TransformPoint(senseOffset);
        var scale = transform.lossyScale;
        Vector2 size = new Vector2(Mathf.Abs(senseSize.x * scale.x), Mathf.Abs(senseSize.y * scale.y));
        int count;
        do
        {
            count = motor.OverlapAttackBox(center, size, transform.eulerAngles.z, hits, targetMask);
            if (count < hits.Length) break;
            Array.Resize(ref hits, hits.Length * 2);
        } while (true);

        for (int i = 0; i < count; i++)
        {
            if (hits[i] == null || hits[i].GetComponentInParent<PlayerController>() != null) continue;
            var cart = hits[i].GetComponentInParent<MineCart>();
            if (cart == null || !cart.CanLaunchFrom(center, Mathf.Max(.6f, size.x * .5f + .2f))) continue;
            cart.Launch(NormalHeight * currentMultiplier);
            LaunchEffects();
            return;
        }
    }

    private void Launch(PlayerController player)
    {
        var abilities = player.AbilityManager;
        if (abilities != null)
        {
            // 대시·공격은 속도를 덮어쓰거나 중력을 끄므로 끝낸다. 전부 끊으면 기어 충전·반격 준비까지 지워지므로 필요한 것만 끊는다.
            if (abilities.DashAbility != null) abilities.DashAbility.Interrupt();
            if (abilities.AttackAbility != null && abilities.AttackAbility.AttackPhase != AbilityState.None) abilities.AttackAbility.Interrupt();
            if (abilities.JumpAbility != null)
            {
                // 점프 버튼을 누른 채 쏘아도 낮은 중력이 적용되지 않게 해 높이를 일정하게 한다.
                abilities.JumpAbility.Interrupt();
                abilities.JumpAbility.ClearPendingInput();
            }
        }

        Vector2 up = transform.up;
        if (Mathf.Abs(up.y) > .01f) player.Velocity.y = up.y * LaunchSpeed;
        // 가로 속도는 이동 Ability가 매 프레임 덮어쓰므로, 옆으로 설치한 경우에는 외부 힘으로 민다. 이동 입력은 그 위에 그대로 더해진다.
        sidePushed = null;
        if (Mathf.Abs(up.x) > .01f)
        {
            sideDirection = Mathf.Sign(up.x);
            player.externalForce.x = sideDirection * SideLaunchForce;
            sidePushed = player;
        }
        // 발사된 뒤에도 이동·점프·대시·공격은 막지 않는다. 땅을 밟은 것처럼 공중 점프 한 번을 채워 준다.
        if (abilities != null && abilities.JumpAbility != null)
        {
            int total = jumpData != null ? jumpData.maxJumpCount : 2;
            abilities.JumpAbility.currentJumpCount = Mathf.Max(abilities.JumpAbility.currentJumpCount, Mathf.Max(0, total - 1));
        }

        LaunchEffects();
    }

    // 발판이 솟는 시각·재장전·발사 수·효과(Player와 광차 발사가 같이 쓴다).
    private void LaunchEffects()
    {
        launchedAt = Time.time;
        nextReadyTime = Time.time + rearmTime;
        LaunchCount++;
        PlayFeedback(launchFeedback, transform.TransformPoint(feedbackOffset), transform.rotation);
    }

    // 옆으로 밀려가는 동안 반대 방향을 누르면 밀림을 더 빨리 줄인다. 같은 방향을 누르거나 손을 떼면 원래대로 밀린다.
    private void SteerSidePush()
    {
        if (sidePushed == null) return;
        float push = sidePushed.externalForce.x * sideDirection;
        if (push <= 0f || !sidePushed.isActiveAndEnabled) { sidePushed = null; return; }
        float input = sidePushed.MoveInput.x;
        if (input * sideDirection < -.1f)
            sidePushed.externalForce.x = sideDirection * Mathf.MoveTowards(push, 0f, steerBrake * Mathf.Abs(input) * Time.fixedDeltaTime);
    }

    // ── 표시 ─────────────────────────────

    // 장치 기본 클래스가 LateUpdate(소리 모으기)를 쓰므로 표시는 Update에서 그린다.
    private void Update()
    {
        if (!Application.isPlaying) return;
        SyncRegistration();
        float dt = Time.deltaTime;
        if (dt <= 0f || fx == null) return;
        fx.Tick(dt);
        if (IsOperating) ApplyPose(dt);
        fx.style = new ZipAnchorFx.Style
        {
            WireWidth = wireWidth, WireSpacing = wireSpacing, WireTightSpacing = wireTightSpacing, WireExtendTime = wireExtendTime,
            AimWidth = aimWidth, AimDash = aimDash, AimGap = aimGap, AimFlow = aimFlow, AimStartGap = aimStartGap,
        };
        fx.DrawWire(ZipHookPoint);
        fx.DrawTow(dt);
        DrawAim(dt);
        if (focused) fx.PlacePrompt(PromptPoint);
    }

    // 발판 높이·압력계 바늘·충전 막대·표시등. dt = 0이면 바로 그 자세로.
    private void ApplyPose(float dt)
    {
        float elapsed = Time.time - launchedAt;
        if (plate != null) plate.localPosition = plateRest + Vector3.up * PlateLift(elapsed);

        float charge = Charge;
        float wantAngle = Mathf.Lerp(needleEmptyAngle, needleFullAngle, charge);
        // 쏘는 순간 바늘이 빠르게 떨어지고(0.06초), 충전 중에는 충전량을 따라 오른다.
        needleAngle = dt > 0f ? Mathf.MoveTowards(needleAngle, wantAngle, 2500f * dt) : wantAngle;
        if (gaugeNeedle != null) gaugeNeedle.localRotation = Quaternion.Euler(0f, 0f, needleAngle);

        bool usable = ZipAvailable;
        bool full = charge >= 1f;
        int lit = 0;
        for (int i = 0; i < chargeBarLights.Length; i++)
        {
            int step = i % 3;
            bool on = charge >= (step + 1) / 3f - 1e-3f;
            if (on) lit++;
            chargeLamp.SetOne(i, on ? (full ? (usable ? 1.4f : .45f) : 1f) : 0f);
        }
        LitBars = lit;
        float burst = elapsed >= 0f && elapsed < .18f ? 1f - elapsed / .18f : 0f;
        float steady = usable ? (focused ? 1.5f : 1f) : .3f;
        cylinderLamp.Set(Mathf.Max(steady, 2.4f * burst));
        plateGlowLamp.Set(Mathf.Max(steady, 2.2f * burst));
    }

    // 압축 공기로 빠르게 솟은 뒤(plateRiseTime) 잠깐 버티고 부드럽게 내려앉는다. 끝에서는 정확히 원위치다.
    private float PlateLift(float elapsed)
    {
        if (elapsed < 0f || elapsed > plateRiseTime + plateSettleTime) return 0f;
        if (elapsed < plateRiseTime) { float r = elapsed / plateRiseTime; return plateRise * (1f - (1f - r) * (1f - r)); }
        float t = (elapsed - plateRiseTime) / plateSettleTime;
        const float hold = .15f;
        if (t < hold) return plateRise;
        float s = (t - hold) / (1f - hold);
        return plateRise * (1f - s * s * (3f - 2f * s));
    }

    // 선택된 동안 몸 중심 → 표적 괄호 직선(흐르는 점선) + 괄호, 반경 안이지만 선택되지 않았으면 흐린 괄호만(크레인과 같은 규칙).
    private void DrawAim(float dt)
    {
        var runner = FacilityZip.Runner;
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        bool shown = registered && runner != null && runner.CandidatesShown && player != null;
        if (shown && focused && fx.Incoming == null && pendingRider == null)
        {
            float level = ReferenceEquals(runner.Locked, this) ? lockedLevel : focusLevel;
            fx.DrawAim(dt, ZipAnchorFx.ShownBodyCenter(player), AimCenter, AimHalf, level, level >= lockedLevel - 1e-3f, 0f);
            return;
        }
        fx.HideAimLine();
        if (shown && !focused && ZipAvailable)
        {
            Vector2 own = ZipFeet + Vector2.up * ZipCraneBase.BodyHalfHeight;
            if (Vector2.Distance(FacilityAccess.BodyRect(player).center, own) <= activeRadius)
            {
                fx.ShowCandidate(AimCenter, candidateLevel);
                return;
            }
        }
        fx.HideBrackets();
    }
}
