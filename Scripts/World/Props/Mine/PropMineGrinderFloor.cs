using System.Collections.Generic;
using UnityEngine;

// 폐광 분쇄기 바닥(2026-12-09 폐광 2차 재설계 R2 — 사용자 결정 3 '피해 + 위로 튕김').
// 지하 금고 갱도의 바닥 대부분을 채우는 긴 분쇄 띠(폭 4~48칸, 높이 2칸)다. 광차는 레일을 따라 위를 달리고, 떨어진 Player는 튕겨 올라 다시 붙는다.
// - 늘 위험한 바닥이다: 방 클리어 정지(IDungeonRoomHazard)를 받지 않는다(지형처럼 남는다 — 템플릿 규칙이 복구 수단(크레인·발판)을 보장한다).
// - Player: 판정 상자(띠 윗부분)에 닿으면 함정 피해(WaveTrapDamage — 피격 무적·반격은 다른 함정과 같다)를 주고, 피해가 막혀도 늘 위로 튕긴다
//   (점프대와 같은 이륙 속도 — 약 9칸, 공중 점프 1회 채움). 튕긴 순간부터 1.4초 동안 붙기 반경 ×1.8(FacilityZip.BoostReach — 구조 창:
//   근처 크레인·광차에 ↑로 붙는다). 피해는 0.9초마다 다시 시도한다(이웃한 띠를 건너도 같은 간격 — 정적 시각 하나).
//   붙는 중·매달림·광차 탑승(모터 구속)·잡힘·입력 차단·사망 중에는 튕기지 않는다(다음 틱에 다시 본다).
// - 적: 분쇄 투입구와 같은 처리로 갈아 없앤다(PropShredder.CanShred·ShredEnemy — 보스·Prop 표적·등장 중 제외, 몸 가운데가 윗변보다 shredDepth 아래).
// - 광차: 공중(점프대·끊긴 레일의 포물선)에서 띠에 닿으면 폭발('분쇄기 바닥'). 레일 위 광차가 닿으면 함정 피해(광차 접촉 간격) — 레일은 띠 위에 둔다.
// - 판정은 루트 RaycastMotor2D.OverlapAttackBox(Player + Enemy 레이어)만 쓴다(AGENTS 물리 규칙). 이웃 칸이 잡히지 않게 좌우·위를 조금 줄여 묻는다.
// - 몸체: 추격 분쇄기 몸체(ChasingGrinderBody — 사용자가 승인한 분쇄 날·불꽃)를 고정 모드로 빌려 쓴다(분쇄 투입구와 같다 — 날 띠만 지형 뒤에,
//   늘이지 않고 폭에 맞춰 다시 그림). 폭은 배치 설정이며 왼쪽 끝은 footprint 왼쪽 변에 고정되고 오른쪽으로 늘어난다.
//   Prefab의 자식 EditorPreview(EditorOnly)는 격자 Tool 미리보기 그림이다(실행 중에는 WaveEnvironmentTool이 끈다).
// - 소리(임시 기존 효과음): 방 안 분쇄기 바닥 가운데 Player에 가장 가까운 띠 하나만 구동 루프를 내고, 그 소리는 Player x를 따라 띠 윗변 위를 미끄러진다
//   (긴 띠·여러 띠도 소리 하나). 튕김 = 점프대 발사음, 피격 = 추격 분쇄기 피격음, 적 분쇄 = 추격 분쇄기 분쇄음.
[DisallowMultipleComponent]
public sealed class PropMineGrinderFloor : MonoBehaviour, IDungeonPropPart, IDungeonPropSettings
{
    public const string WidthKey = "grinderWidth";
    public const int MinWidth = 4, MaxWidth = 48;
    /// <summary>공중 광차가 띠에 닿아 폭발할 때의 원인(MineCart.LastExplosion — 검사용).</summary>
    public const string CartExplodeReason = "분쇄기 바닥";

    [Header("배치 기본값")]
    [SerializeField, Range(MinWidth, MaxWidth)] private int width = 8;
    [SerializeField, Min(0f)] private float damage = 12f;

    [Header("판정")]
    [SerializeField, Min(1), Tooltip("footprint 가로 칸 수(왼쪽 끝 기준점).")] private int footprintCells = 2;
    [SerializeField, Min(.5f), Tooltip("띠 높이(칸) = footprint 세로.")] private float bandHeight = 2f;
    [SerializeField, Min(0f), Tooltip("좌우 이웃 칸이 맞닿음으로 잡히지 않게 줄이는 폭(칸).")] private float edgeInset = .06f;
    [SerializeField, Min(0f), Tooltip("띠 윗변을 스치기만 한 몸(옆 지형 위에 선 Player)은 맞지 않게 위를 줄이는 폭(칸).")] private float topInset = .12f;
    [SerializeField, Min(0f), Tooltip("적 몸 가운데가 윗변보다 이만큼 내려오면 갈린다(칸).")] private float shredDepth = .35f;
    [SerializeField] private LayerMask playerMask;
    [SerializeField] private LayerMask enemyMask;

    [Header("튕김·구조 창(사용자 결정 3)")]
    [SerializeField, Min(1f), Tooltip("튕겨 오르는 높이(칸, 점프대와 같은 고정 틱 보정).")] private float bounceHeight = 9f;
    [SerializeField, Min(.05f), Tooltip("Player 피해를 다시 시도하는 간격(초). 피격 무적이 남아 있으면 그 시도도 막힌다.")] private float rehitInterval = .9f;
    [SerializeField, Min(1f), Tooltip("튕긴 동안 붙기 반경 배율(크레인·광차).")] private float rescueReach = 1.8f;
    [SerializeField, Min(0f), Tooltip("붙기 반경을 넓혀 두는 시간(초).")] private float rescueTime = 1.4f;
    [SerializeField, Tooltip("이륙 속도 계산용(높은 중력·공중 점프 수). 비면 기본값(중력 55·점프 2회).")] private PlayerJumpDataSO jumpData;

    [Header("몸체(추격 분쇄기 몸체를 빌려 씀)")]
    [SerializeField, Tooltip("빌려 쓸 추격 분쇄기 몸체 Prefab(+Y가 나아가는 방향 = 띠 위).")] private ChasingGrinderBody bodyPrefab;
    [SerializeField, Tooltip("폐광 최종 아트 하우징(빌린 동안 몸체 설치 외곽 대신 붙는 Sprite 덧층). 비면 공용 설치 외곽을 그대로 쓴다.")] private MineGrinderSkin skin;

    [Header("효과(임시: 기존 효과음)")]
    [SerializeField] private FeedbackDataSO enemyFeedback;
    [SerializeField] private FeedbackDataSO hitFeedback;
    [SerializeField] private FeedbackDataSO bounceFeedback;
    [SerializeField] private SoundOptions grindLoop;

    // 방 안에 살아 있는 분쇄기 바닥(구동 루프를 낼 띠 하나를 고른다). 피해 간격은 띠마다가 아니라 하나로 센다(이웃 띠를 건너도 0.9초).
    private static readonly List<PropMineGrinderFloor> lives = new List<PropMineGrinderFloor>();
    private static PropMineGrinderFloor voice;
    private static int voiceFrame = -1;
    private static float nextPlayerDamage;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        lives.Clear();
        voice = null;
        voiceFrame = -1;
        nextPlayerDamage = 0f;
    }

    private readonly WaveTrapDamage trapDamage = new WaveTrapDamage();
    private readonly HashSet<PlayerController> touchedPlayers = new HashSet<PlayerController>();
    private readonly HashSet<MineCart> touchedCarts = new HashSet<MineCart>();
    private readonly HashSet<EnemyController> shredded = new HashSet<EnemyController>();
    private readonly HazardLoopSound loop = new HazardLoopSound();
    private Collider2D[] hits = new Collider2D[16];
    private RaycastMotor2D motor;
    private ChasingGrinderBody body;
    private float activeDamage;
    private int activeWidth;
    private bool cached;
    private bool live;

    public int Width => cached ? activeWidth : width;
    /// <summary>이번 대여에서 Player를 튕긴 횟수(검사용).</summary>
    public int Bounces { get; private set; }
    /// <summary>이번 대여에서 Player에 실제로 들어간 피해 횟수(검사용).</summary>
    public int PlayerHits { get; private set; }
    /// <summary>이번 대여에서 갈아 처치한 적 수(검사용).</summary>
    public int ShredCount { get; private set; }
    /// <summary>이번 대여에서 띠에 떨어져 폭발한 공중 광차 수(검사용).</summary>
    public int CartsDestroyed { get; private set; }
    /// <summary>마지막으로 튕긴 시각(Time.time, 없으면 −1 — 검사용).</summary>
    public float LastBounceTime { get; private set; } = -1f;
    /// <summary>지금 빌려 쓰는 몸체(없으면 null, 검사용).</summary>
    public ChasingGrinderBody Body => body;
    /// <summary>몸체 Prefab(입장 로딩 예열용).</summary>
    public ChasingGrinderBody BodyPrefab => bodyPrefab;
    /// <summary>방 안 분쇄기 바닥 가운데 지금 구동 루프를 내는 띠인지(검사용).</summary>
    public bool IsVoice => live && voice == this && voiceFrame == Time.frameCount;
    /// <summary>구동 루프가 지금 울리는지(검사용).</summary>
    public bool LoopPlaying => loop.IsPlaying;
    public float BounceHeight => bounceHeight;
    public float RescueReach => rescueReach;
    public float RescueTime => rescueTime;
    public float RehitInterval => rehitInterval;
    private float LeftLocal => -footprintCells * .5f;
    private float TopLocal => bandHeight * .5f;

    /// <summary>
    /// 튕김 이륙 속도(칸/초). 점프대(WaveJumpPad.LaunchSpeed)와 같다: 이륙 뒤에는 높은 중력만 받고, 고정 틱 적분은 속도를 먼저 줄인 뒤 움직이므로
    /// 연속식보다 v·dt/2만큼 낮게 오르는 것을 보정해 bounceHeight만큼 오르게 한다.
    /// </summary>
    public float LaunchSpeed
    {
        get
        {
            float high = Mathf.Max(.01f, Mathf.Abs(jumpData != null ? jumpData.highGravity : -55f));
            float half = high * Time.fixedDeltaTime * .5f;
            return half + Mathf.Sqrt(half * half + 2f * high * bounceHeight);
        }
    }

    private void Awake()
    {
        Cache();
        motor = GetComponent<RaycastMotor2D>();
        if (motor == null) motor = gameObject.AddComponent<RaycastMotor2D>();   // 정적 공격 질의만 쓴다
        if (playerMask.value == 0) playerMask = LayerMask.GetMask("Player");
        if (enemyMask.value == 0) enemyMask = LayerMask.GetMask("Enemy");
    }

    private void Cache()
    {
        if (cached) return;
        cached = true;
        ReadSettings(WaveDeviceSettings.None);
    }

    // ── 입장 로딩 예열 ─────────────────────────────

    /// <summary>
    /// 한 묶음(Wave 하나, 던전이면 방 하나)에 나오는 분쇄기 바닥의 폭별 몸체 Mesh·부품과 같은 몸체 Prefab의 동시 수만큼 몸체를 미리 만든다
    /// (PropShredder.WarmWave와 같은 방식 — 입장 로딩의 풀 예열이 부른다).
    /// </summary>
    public static void WarmWave(WaveSpawnInfo[] spawns)
    {
        if (spawns == null) return;
        var counts = new Dictionary<ChasingGrinderBody, int>();
        foreach (var info in spawns)
        {
            if (info == null || info.prefab == null || !info.prefab.TryGetComponent(out PropMineGrinderFloor floor) || floor.bodyPrefab == null) continue;
            int count = counts[floor.bodyPrefab] = (counts.TryGetValue(floor.bodyPrefab, out int n) ? n : 0) + 1;
            float span = Mathf.Clamp(Mathf.RoundToInt(WaveDeviceSettings.Value(info.deviceSettings, floor.WidthParameter)), MinWidth, MaxWidth);
            ChasingGrinderBody.Prewarm(floor.bodyPrefab, span, count);
        }
    }

    // ── IDungeonPropPart ─────────────────────────────

    public void OnPropSpawned(DungeonProp prop)
    {
        Cache();
        live = true;
        if (!lives.Contains(this)) lives.Add(this);
        Bounces = 0;
        PlayerHits = 0;
        ShredCount = 0;
        CartsDestroyed = 0;
        LastBounceTime = -1f;
        trapDamage.Cancel();
        shredded.Clear();
        RentBody();
    }

    public void OnPropReturning(DungeonProp prop)
    {
        live = false;
        lives.Remove(this);
        trapDamage.Cancel();
        loop.Stop();
        ReleaseBody();
    }

    private void OnDisable()
    {
        lives.Remove(this);
        loop.Stop();
        trapDamage.Cancel();
        // 방 이동의 즉시 반환(WorldEntityPool.Return)은 OnPropReturning 없이 꺼진다. 꺼지는 중에는 계층을 바꿀 수 없으므로(OnDisable 중 SetParent 불가)
        // 자식이 아닐 때만 여기서 돌려준다(자식이면 함께 꺼졌다가 다음 대여의 RentBody가 작동 외형으로 되돌려 그대로 쓴다 — PropShredder와 같다).
        if (Application.isPlaying && body != null && !body.transform.IsChildOf(transform)) ReleaseBody();
    }

    private void OnEnable()
    {
        if (live && !lives.Contains(this)) lives.Add(this);
    }

    private void OnDestroy()
    {
        lives.Remove(this);
        if (body != null && body.transform.IsChildOf(transform)) { body = null; return; }
        ReleaseBody();
    }

    // ── 몸체(빌려 쓰기) ─────────────────────────────

    private void RentBody()
    {
        if (bodyPrefab == null || !Application.isPlaying) return;
        if (body == null)
        {
            body = ChasingGrinderBody.Rent(bodyPrefab, activeWidth);
            if (body == null) return;
            // 빌린 동안 이 Prop의 자식으로 둔다: 방 보류(레버 컷씬 미리보기 — Prop 루트 아래 Renderer·Animator를 멈춤)가 몸체도 함께 숨기고 멈춘다.
            body.transform.SetParent(transform, true);
        }
        else body.Fit(activeWidth);
        body.SetFixedMode(true);
        body.SetDangerLights(true);
        body.SetDrive(1f);
        PlaceBody();
        SkinBody();
    }

    private void ReleaseBody()
    {
        if (body == null) return;
        var rented = body;
        body = null;
        if (skin != null) skin.Detach();
        if (rented != null) rented.Release();
    }

    // 폐광 하우징 덧층: 몸체 Fit·SetFixedMode가 설치 외곽 Renderer를 다시 켜므로 그 뒤마다 다시 입힌다(분쇄선 = 띠 윗변 가운데).
    private void SkinBody()
    {
        if (skin != null && body != null) skin.Attach(body, new Vector2(LeftLocal + activeWidth * .5f, TopLocal), activeWidth);
    }

    // 분쇄선(날 끝)을 띠 윗변 가운데에, +Y를 띠 위로 둔다.
    private void PlaceBody()
    {
        if (body == null) return;
        Vector2 edge = transform.TransformPoint(new Vector3(LeftLocal + activeWidth * .5f, TopLocal, 0f));
        body.PlaceFixed(edge, transform.up, 0f);
    }

    // ── 움직임·소리 ─────────────────────────────

    private void Update()
    {
        if (!live) return;
        if (body == null) RentBody();
        else PlaceBody();   // Prop을 옮겨도(검사·장면 배치) 몸체가 따라온다
        if (body != null) body.SetSparks(true, 1f, false);
        bool speaking = PropHazardKit.TryPlayerBody(out _, out var playerBody) && Voice(playerBody.center) == this;
        loop.Update(grindLoop, speaking ? LoopPoint(playerBody.center) : transform.position, speaking);
    }

    // 방 안 분쇄기 바닥 가운데 Player에 가장 가까운 띠(프레임마다 한 번 고른다).
    private static PropMineGrinderFloor Voice(Vector2 player)
    {
        if (voiceFrame == Time.frameCount) return voice;
        voiceFrame = Time.frameCount;
        voice = null;
        float best = float.MaxValue;
        for (int i = lives.Count - 1; i >= 0; i--)
        {
            var floor = lives[i];
            if (floor == null) { lives.RemoveAt(i); continue; }
            if (!floor.live || !floor.isActiveAndEnabled) continue;
            float distance = ((Vector2)floor.LoopPoint(player) - player).sqrMagnitude;
            if (distance < best) { best = distance; voice = floor; }
        }
        return voice;
    }

    // 구동 루프 자리: Player x를 띠 안으로 자른 윗변 위 점.
    private Vector3 LoopPoint(Vector2 player)
    {
        Vector3 local = transform.InverseTransformPoint(player);
        local.x = Mathf.Clamp(local.x, LeftLocal, LeftLocal + activeWidth);
        local.y = TopLocal;
        local.z = 0f;
        return transform.TransformPoint(local);
    }

    // ── 판정 ─────────────────────────────

    private void FixedUpdate()
    {
        if (!live) return;
        float left = LeftLocal + edgeInset, right = LeftLocal + activeWidth - edgeInset;
        float bottom = -bandHeight * .5f + .02f, top = TopLocal - topInset;
        if (right <= left || top <= bottom) return;
        Vector2 center = transform.TransformPoint(new Vector3((left + right) * .5f, (bottom + top) * .5f, 0f));
        var scale = transform.lossyScale;
        var size = new Vector2(Mathf.Abs((right - left) * scale.x), Mathf.Abs((top - bottom) * scale.y));
        int count = PropHazardKit.OverlapBox(motor, center, size, transform.eulerAngles.z, ref hits, playerMask.value | enemyMask.value);
        touchedPlayers.Clear();
        touchedCarts.Clear();
        shredded.Clear();
        for (int i = 0; i < count; i++)
        {
            var hit = hits[i];
            hits[i] = null;
            if (hit == null || !hit.gameObject.activeInHierarchy) continue;
            int layer = 1 << hit.gameObject.layer;
            if ((layer & playerMask.value) != 0)
            {
                var player = hit.GetComponentInParent<PlayerController>();
                if (player != null)
                {
                    if (touchedPlayers.Add(player)) TouchPlayer(player, hit);
                }
                else
                {
                    var cart = hit.GetComponentInParent<MineCart>();
                    if (cart != null && touchedCarts.Add(cart)) TouchCart(cart, hit);
                }
            }
            else if ((layer & enemyMask.value) != 0)
            {
                var enemy = hit.GetComponentInParent<EnemyController>();
                if (enemy == null || !enemy.gameObject.activeInHierarchy || !shredded.Add(enemy)) continue;
                if (!PropShredder.CanShred(enemy)) continue;
                Vector2 core = PropShredder.ShredPoint(enemy, hit);
                if (transform.InverseTransformPoint(core).y > TopLocal - shredDepth) continue;   // 아직 날에 닿지 않았다(띠 위를 스침)
                ShredCount++;
                PropHazardKit.PlayFeedback(enemyFeedback, core);
                if (body != null) body.EmitShred(core, transform.up, 1f);
                PropShredder.ShredEnemy(enemy);
            }
            if (!live) return;
        }
    }

    // 띠 윗변 위 Player 발밑 점(효과 자리).
    private Vector2 ContactPoint(Vector2 at)
    {
        Vector3 local = transform.InverseTransformPoint(at);
        local.x = Mathf.Clamp(local.x, LeftLocal, LeftLocal + activeWidth);
        local.y = TopLocal;
        local.z = 0f;
        return transform.TransformPoint(local);
    }

    private void TouchPlayer(PlayerController player, Collider2D hit)
    {
        var health = player.Health;
        if (health == null || health.IsDead) return;
        if (!player.CanReceiveInput) return;                                 // 잡힘·입력 차단: 속도가 매 프레임 0으로 되돌려진다 — 다음 틱에 다시 본다
        if (player.Motor != null && player.Motor.IsConfined) return;         // 붙는 중·매달림·광차 탑승·Wave 준비 구속
        if (Vector2.Dot(player.Velocity, transform.up) > .5f) return;        // 이미 튕겨 오르는 중
        Vector2 point = ContactPoint(hit.bounds.center);
        bool hurt = false;
        if (activeDamage > 0f && Time.time >= nextPlayerDamage)
        {
            nextPlayerDamage = Time.time + rehitInterval;
            var target = WaveTrapDamage.TargetOf(hit);
            var info = new WeaponBaseSO.DamageInfo { damage = activeDamage, damageType = DamageType.Normal, knockbackOrigin = point };
            if (target != null && trapDamage.TryDamage(this, target, info, point, activeDamage, false))
            {
                hurt = true;
                PlayerHits++;
                PropHazardKit.PlayFeedback(hitFeedback, point);
            }
            if (!live || health.IsDead) return;
        }
        Launch(player, hurt);
        Bounces++;
        LastBounceTime = Time.time;
        FacilityZip.BoostReach(player, rescueReach, rescueTime);
        PropHazardKit.PlayFeedback(bounceFeedback, point);
        if (body != null) body.EmitContact(point, transform.up, .25f, 1f);
    }

    // 점프대 발사(WaveJumpPad.Launch)와 같은 순서: 대시·공격·점프를 끊고 점프 선입력을 지운 뒤 위로 이륙 속도를 주고 공중 점프 한 번을 채운다.
    // 피해가 들어간 튕김이면 피격 넉백의 위쪽 몫을 지워 튕김 높이가 피해 여부와 관계없이 같게 한다(옆 넉백은 그대로).
    private void Launch(PlayerController player, bool hurt)
    {
        var abilities = player.AbilityManager;
        if (abilities != null)
        {
            if (abilities.DashAbility != null) abilities.DashAbility.Interrupt();
            if (abilities.AttackAbility != null && abilities.AttackAbility.AttackPhase != AbilityState.None) abilities.AttackAbility.Interrupt();
            if (abilities.JumpAbility != null)
            {
                abilities.JumpAbility.Interrupt();
                abilities.JumpAbility.ClearPendingInput();
            }
        }
        if (hurt && player.externalForce.y > 0f) player.externalForce.y = 0f;
        player.Velocity.y = LaunchSpeed;
        if (abilities != null && abilities.JumpAbility != null)
        {
            int total = jumpData != null ? jumpData.maxJumpCount : 2;
            abilities.JumpAbility.currentJumpCount = Mathf.Max(abilities.JumpAbility.currentJumpCount, Mathf.Max(0, total - 1));
        }
    }

    private void TouchCart(MineCart cart, Collider2D hit)
    {
        Vector2 point = ContactPoint(hit.bounds.center);
        if (cart.Mode == MineCart.State.Airborne)
        {
            CartsDestroyed++;
            PropHazardKit.PlayFeedback(enemyFeedback, point);
            if (body != null) body.EmitShred(point, transform.up, 1f);
            cart.Explode(CartExplodeReason);
            return;
        }
        // 레일 위 광차(레일을 띠에 너무 가깝게 둔 경우): 다른 함정과 같은 광차 피해(같은 함정 기준 접촉 간격마다 한 번).
        var target = WaveTrapDamage.TargetOf(hit);
        if (target == null || activeDamage <= 0f) return;
        var info = new WeaponBaseSO.DamageInfo { damage = activeDamage, damageType = DamageType.Normal, knockbackOrigin = point };
        if (trapDamage.TryDamage(this, target, info, point, activeDamage, false) && body != null) body.EmitContact(point, transform.up, .25f, 1f);
    }

    // ── 배치별 설정 ─────────────────────────────

    public WaveDeviceParameter WidthParameter => new WaveDeviceParameter(WidthKey, "폭",
        "분쇄기 바닥 폭(칸, 4~48)입니다. 왼쪽 끝은 그대로 두고 오른쪽으로 늘어납니다. 늘어난 칸에는 다른 것을 놓지 마세요(레일은 띠 위에 둡니다).",
        "칸", MinWidth, MaxWidth, 1f, width, true);

    public WaveDeviceParameter[] PropParameters => new[] { WidthParameter, WaveTrapDamage.DamageParameter(damage) };

    public void ApplyPropSettings(WaveDeviceSetting[] overrides)
    {
        int before = activeWidth;
        ReadSettings(overrides);
        // 몸체 폭은 실행 중 개체에만 바꾼다(편집기 미리보기·Prefab 에셋은 건드리지 않는다).
        if (Application.isPlaying && cached && live && body != null && before != activeWidth)
        {
            body.Fit(activeWidth);
            PlaceBody();
            SkinBody();
        }
        if (Application.isPlaying) RaycastMotor2D.InvalidateAttackQuerySync();
    }

    private void ReadSettings(WaveDeviceSetting[] overrides)
    {
        activeWidth = Mathf.Clamp(Mathf.RoundToInt(WaveDeviceSettings.Value(overrides, WidthParameter)), MinWidth, MaxWidth);
        activeDamage = WaveDeviceSettings.Value(overrides, WaveTrapDamage.DamageParameter(damage));
    }

    public bool TryGetPropRange(WaveDeviceSetting[] overrides, out WaveDeviceRange range)
    {
        int cellsWide = Mathf.Clamp(Mathf.RoundToInt(WaveDeviceSettings.Value(overrides, WidthParameter)), MinWidth, MaxWidth);
        range = new WaveDeviceRange(WaveEnvironmentTool.RangeShape.Box, new Vector2(LeftLocal + cellsWide * .5f, 0f), new Vector2(cellsWide, bandHeight),
            new Color(1f, .22f, .16f, .9f));
        return true;
    }
}
