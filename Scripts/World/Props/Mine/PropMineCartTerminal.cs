using System;
using UnityEngine;

/// <summary>
/// 광차 하역 단말기(2026-12-08 광차 P2) — 레일 막다른 끝의 완충기 + 하역 팔 + 승강기. 화물을 실은 광차가 닿으면 화물을 내리고 운송 수를 센 뒤,
/// 빈 광차를 단말기 아래 승강기로 내려 거둔다.
/// - 사용자 결정(2026-12-08 '시작 방 = 하역장'): 던전 시작 방에 둔다. 화물 광차 3대가 1~3방 떨어진 도크에서 이곳으로 온다
///   (화물 목표 — 팔이 화물을 잡는 순간 MineCart.CargoUnloaded로 던전 기록이 목표를 채운다).
/// - 자리: 배치 설정 terminalSide(0 = 완충기 오른쪽 — 왼쪽에서 들어오는 광차, 1 = 완충기 왼쪽)의 바닥선 = StopPoint. 레일 막다른 끝을 0.75칸 안에 둔다.
/// - 하역: 광차가 서면 unloadTime초 동안 하역 팔이 내려와 화물 상자를 들어 올린다(이동·회전만) → Delivered 증가 → CargoDelivered 이벤트.
///   팔이 화물을 잡기 전에 광차가 부서지면 운송으로 세지 않는다.
/// - 승강기(사용자 결정 2026-12-08 '승강기로 내려 거둠'): 하역이 끝나면 탑승자를 내리고(점프 없이) liftDelay초 뒤 승강기 판과 빈 광차 외형이
///   lowerTime초 동안 liftDepth칸 내려간다(이동만 — 바닥선 아래는 승강로 앞판이 가린다, 광차 모터는 멈춘 채). 바닥에 닿으면 광차를 거두고
///   (MineCart.FinishLowering → 던전 기록이 '거둠'으로 적고 풀로 돌려보냄, 기록이 없으면 단말기가 돌려보냄) 빈 판이 raiseTime초 동안 올라와 잠긴다.
///   승강기가 움직이는 동안 다음 광차 하역은 기다린다(끝난 뒤 RecheckParked가 찾는다). 운송을 마친 도크는 새 광차를 내지 않는다(PropMineCartDock).
/// - 빈 차(사용자 결정 2026-12-08 '빈 차도 승강기로 거둠'): 화물 없이 선 광차도 하역 없이 바로 승강기로 거둔다 — 하역장 자리가 늘 비어
///   뒤에 줄 선 화물 광차가 막히지 않는다(단말기에서 타고 되돌아가기는 없다). 빈 차를 낸 도크는 다시 조립할 수 있다.
/// </summary>
[DisallowMultipleComponent]
public sealed class PropMineCartTerminal : MonoBehaviour, IDungeonPropPart, IDungeonPropSettings, IMineRailStop
{
    public const string SideKey = "terminalSide";
    private static readonly string[] SideOptions = { "완충기 오른쪽(왼쪽에서 들어옴)", "완충기 왼쪽(오른쪽에서 들어옴)" };

    [SerializeField, Tooltip("완충기 바닥선(루트 기준, 완충기 오른쪽일 때 — 왼쪽이면 x를 뒤집는다).")] private Vector2 bufferLocal = new Vector2(1.9f, -2f);
    [SerializeField, Min(0f)] private float stopGap = 1.4f;
    [SerializeField, Min(.1f)] private float unloadTime = 1f;
    [SerializeField] private int sideDefault;

    [Header("외형(생성 도구가 연결)")]
    [SerializeField, Tooltip("완충기 방향으로 거울(±1)하는 외형 기준점.")] private Transform mirror;
    [SerializeField, Tooltip("하역 팔(내려왔다 올라간다 — 이동만).")] private Transform arm;
    [SerializeField, Tooltip("하역 때 팔이 움직이는 세로 거리(양수 = 내려감, 음수 = 올라감 — 최종 아트 덤프 램은 −0.55 = 위로 밀어 올림).")] private float armDrop = .9f;
    [SerializeField, Tooltip("하역 팔 수레(윗보에 걸린 소매 — 가로로만 움직인다). 폐광 3차 G9: 조합 광차의 광석 통은 방향에 따라 핀 ±1.88에 서므로 팔과 수레가 " +
        "하역하는 동안 광석 통 입구(MineCart.CargoPoint) 위로 가로 이동했다가 돌아온다. 비면 수레 없이 팔만 옮긴다.")] private Transform armTrolley;
    [SerializeField, Tooltip("들어 올리는 화물 상자 표시(하역 중에만 켠다).")] private GameObject liftedCargo;
    [SerializeField] private Renderer[] statusLights = Array.Empty<Renderer>();
    [SerializeField, Tooltip("폐광 3차 B4 최종 아트: 운송 화면(State = 배달 수 0~3 — 운송 n/3, 거울에서도 글자가 뒤집히지 않음). 비면 화면 없음.")]
    private MineArtSprite[] deliveryScreens = Array.Empty<MineArtSprite>();
    [SerializeField] private FeedbackDataSO arriveFeedback;
    [SerializeField] private FeedbackDataSO unloadFeedback;

    [Header("승강기(사용자 결정 2026-12-08 '승강기로 내려 거둠')")]
    [SerializeField, Tooltip("광차를 받치는 승강기 판(이동만 — 빈 광차와 함께 내려갔다가 혼자 올라온다).")] private Transform liftDeck;
    [SerializeField, Min(.5f), Tooltip("광차 외형·승강기 판이 내려가는 깊이(칸). 차체 꼭대기가 바닥선 아래로 숨는 만큼.")] private float liftDepth = 2.1f;
    [SerializeField, Min(0f), Tooltip("하역이 끝난 뒤 내려가기 시작할 때까지(초 — 고정 풀림·탑승자 내림).")] private float liftDelay = .25f;
    [SerializeField, Min(.1f)] private float lowerTime = 1.1f;
    [SerializeField, Min(.1f)] private float raiseTime = .6f;
    [SerializeField, Tooltip("승강로 가장자리 붉은 표시등(승강기가 움직이는 동안 점멸).")] private Renderer[] liftLights = Array.Empty<Renderer>();
    [SerializeField, Tooltip("승강로 가장자리 불꽃(내려가기 시작·판이 잠길 때).")] private ParticleSystem[] liftSparks = Array.Empty<ParticleSystem>();
    [SerializeField] private FeedbackDataSO liftStartFeedback;
    [SerializeField] private FeedbackDataSO liftDriveFeedback;
    [SerializeField] private FeedbackDataSO liftLockFeedback;

    private const float RecheckInterval = .25f;
    private const float LampPeriod = .3f;

    private enum LiftPhase { Idle, Hold, Lower, Raise }

    private int side;
    private bool live;
    private bool registered;
    private MineCart unloading;
    private bool grabbed;
    private float unloadClock = -1f;
    private float recheckClock;
    private Vector3 armHome, trolleyHome;
    private bool armCached, trolleyCached;
    private float armShift;   // 하역 중 팔이 광석 통 위로 옮겨 갈 가로 거리(팔 부모 좌표)
    private FacilityLights statusLamp;
    private LiftPhase liftPhase;
    private float liftClock;
    private MineCart lowering;
    private WorldEntityBase loweringEntity;
    private uint loweringLease;
    private Vector3 deckHome;
    private bool deckCached;
    private FacilityLights liftLamp;

    /// <summary>이번 대여에서 하역한 화물 수.</summary>
    public int Delivered { get; private set; }

    // 운송 화면: 배달 수(0~3 — 그 위는 3)를 그림 단계로.
    private void SetScreens()
    {
        for (int i = 0; i < deliveryScreens.Length; i++) if (deliveryScreens[i] != null) deliveryScreens[i].State = Mathf.Min(Delivered, 3);
    }
    /// <summary>화물을 내렸다(광차).</summary>
    public event Action<PropMineCartTerminal, MineCart> CargoDelivered;
    public bool Unloading => unloadClock >= 0f;
    /// <summary>승강기가 움직이는 중(빈 광차를 내리거나 빈 판이 올라오는 중 — 그동안 다음 하역은 기다린다).</summary>
    public bool LiftBusy => liftPhase != LiftPhase.Idle;
    /// <summary>승강기 판의 지금 깊이(칸, 검사용).</summary>
    public float LiftDepth { get; private set; }
    /// <summary>승강기가 내리는 최대 깊이(칸).</summary>
    public float LiftMaxDepth => liftDepth;
    /// <summary>이번 대여에서 승강기로 거둔 광차 수(검사용).</summary>
    public int Collected { get; private set; }
    /// <summary>지금 승강기로 내리고 있는 광차(없으면 null — 검사용).</summary>
    public MineCart Lowering => LoweringAlive ? lowering : null;

    public Vector2 StopPoint => transform.TransformPoint(new Vector2(side == 0 ? bufferLocal.x : -bufferLocal.x, bufferLocal.y));
    public float StopGap => stopGap;

    private bool LoweringAlive => lowering != null && (loweringEntity != null
        ? loweringEntity.PoolLease == loweringLease && loweringEntity.gameObject.activeSelf
        : lowering.gameObject.activeSelf);

    private WaveDeviceParameter SideParameter => new WaveDeviceParameter(SideKey, "완충기 방향",
        "완충기(레일 막다른 끝)가 있는 쪽입니다. 광차는 반대쪽에서 들어와 완충기 앞에 섭니다.", SideOptions, sideDefault);
    public WaveDeviceParameter[] PropParameters => new[] { SideParameter };

    public void ApplyPropSettings(WaveDeviceSetting[] overrides)
    {
        side = Mathf.Clamp(Mathf.RoundToInt(WaveDeviceSettings.Value(overrides ?? WaveDeviceSettings.None, SideParameter)), 0, 1);
        if (mirror != null) mirror.localScale = new Vector3(side == 0 ? 1f : -1f, 1f, 1f);
        if (Application.isPlaying && registered) MineRailNetwork.MarkDirty();
    }

    public bool TryGetPropRange(WaveDeviceSetting[] overrides, out WaveDeviceRange range)
    {
        range = default;
        return false;
    }

    /// <summary>편집기·검사용: 이 설정의 완충기 바닥선(루트 기준 로컬)과 광차가 들어오는 방향(+1 = 왼쪽에서 오른쪽으로). 실행 상태에 기대지 않는다.</summary>
    public Vector2 StopLocal(WaveDeviceSetting[] overrides, out int arriveDirection)
    {
        int s = Mathf.Clamp(Mathf.RoundToInt(WaveDeviceSettings.Value(overrides ?? WaveDeviceSettings.None, SideParameter)), 0, 1);
        arriveDirection = s == 0 ? 1 : -1;
        return new Vector2(s == 0 ? bufferLocal.x : -bufferLocal.x, bufferLocal.y);
    }

    public void OnPropSpawned(DungeonProp prop)
    {
        live = true;
        Delivered = 0;
        SetScreens();
        Collected = 0;
        unloading = null;
        grabbed = false;
        unloadClock = -1f;
        recheckClock = 0f;
        if (arm != null && !armCached) { armHome = arm.localPosition; armCached = true; }
        if (arm != null) arm.localPosition = armHome;
        if (armTrolley != null && !trolleyCached) { trolleyHome = armTrolley.localPosition; trolleyCached = true; }
        if (armTrolley != null) armTrolley.localPosition = trolleyHome;
        armShift = 0f;
        if (liftedCargo != null) liftedCargo.SetActive(false);
        statusLamp ??= new FacilityLights(statusLights);
        statusLamp.Set(.5f);
        if (liftDeck != null && !deckCached) { deckHome = liftDeck.localPosition; deckCached = true; }
        ResetLift();
        if (!registered) { registered = true; MineRailNetwork.RegisterStop(this); }
    }

    public void OnPropReturning(DungeonProp prop)
    {
        live = false;
        unloading = null;
        unloadClock = -1f;
        // 승강기로 내리던 광차가 남아 있으면 거둔다(던전은 방을 떠날 때 기록이 먼저 거둔다 — 그때는 이미 풀로 돌아갔다).
        if (LoweringAlive) CollectCart();
        ResetLift();
        if (registered) { registered = false; MineRailNetwork.UnregisterStop(this); }
    }

    private void OnDisable()
    {
        if (registered) { registered = false; MineRailNetwork.UnregisterStop(this); }
    }

    public void CartArrived(MineCart cart)
    {
        if (!live || cart == null) return;
        if (arriveFeedback != null) DungeonPropFeedback.Play(arriveFeedback, StopPoint + Vector2.up * .6f, Quaternion.identity);
        Accept(cart);
    }

    // 선 광차를 받는다: 화물이면 하역(끝나면 승강기), 빈 차면 바로 승강기(사용자 결정 2026-12-08 — 단말기에 선 광차는 모두 거둔다).
    private void Accept(MineCart cart)
    {
        if (cart == null || !cart.Usable || Unloading || LiftBusy) return;
        if (cart.HasCargo) BeginUnload(cart);
        else BeginLift(cart);
    }

    private void BeginUnload(MineCart cart)
    {
        if (!cart.HasCargo || Unloading || LiftBusy) return;
        unloading = cart;
        grabbed = false;
        unloadClock = 0f;
        // 팔이 내려갈 가로 자리 = 광석 통 입구(방향 무관 — 설계 A3 3.3.5). 팔 부모(거울) 좌표라 완충기 방향 거울도 그대로 따른다.
        armShift = arm != null && arm.parent != null ? arm.parent.InverseTransformPoint(cart.CargoPoint).x - armHome.x : 0f;
    }

    // 이 완충기 앞에 서 있는 광차를 RecheckInterval초마다 찾아 받는다(화물이면 하역, 빈 차면 승강기). 도착 알림(CartArrived)이 다시 오지 않는 경우 —
    // 하역 전에 방을 떠났다가 던전 기록이 정차 자리에 되살린 광차(P2 3단계)·승강기가 움직이는 동안 도착한 광차 — 에도 단말기 앞에 남지 않게 한다.
    private void RecheckParked()
    {
        recheckClock += Time.deltaTime;
        if (recheckClock < RecheckInterval) return;
        recheckClock = 0f;
        foreach (var cart in MineCart.Active)
        {
            if (cart == null || !cart.Usable || cart.Mode != MineCart.State.Parked) continue;
            if (!MineRailNetwork.DistanceToStop(cart.Cursor, 0, .5f, out _, out var stop) || !ReferenceEquals(stop, this)) continue;
            Accept(cart);
            return;
        }
    }

    private void Update()
    {
        if (!live) return;
        if (liftPhase != LiftPhase.Idle) { TickLift(Time.deltaTime); return; }
        if (unloadClock < 0f) { RecheckParked(); return; }
        unloadClock += Time.deltaTime;
        float t = Mathf.Clamp01(unloadClock / unloadTime);
        // 팔: 앞 40% 내려옴 → 화물을 잡아 → 뒤 60% 올라감(이동만).
        float down = t < .4f ? Mathf.SmoothStep(0f, 1f, t / .4f) : Mathf.SmoothStep(1f, 0f, (t - .4f) / .6f);
        // 팔·수레는 내려가는 동안 광석 통 위로 옮겨 가고 올라오는 동안 돌아온다(이동만).
        if (arm != null) arm.localPosition = armHome + new Vector3(armShift * down, -armDrop * down, 0f);
        if (armTrolley != null) armTrolley.localPosition = trolleyHome + Vector3.right * (armShift * down);
        if (t >= .4f && unloading != null && unloading.HasCargo)
        {
            if (unloading.Unload())
            {
                grabbed = true;
                if (liftedCargo != null) liftedCargo.SetActive(true);
                if (unloadFeedback != null) DungeonPropFeedback.Play(unloadFeedback, unloading.CargoPoint, Quaternion.identity);   // 폐광 3차 G8: 광석 통 입구
            }
        }
        statusLamp?.Set(Mathf.Lerp(.5f, 1f, down));
        if (t < 1f) return;
        unloadClock = -1f;
        if (liftedCargo != null) liftedCargo.SetActive(false);
        var cart = unloading;
        unloading = null;
        if (!grabbed) return;   // 팔이 잡기 전에 부서졌다 — 운송이 아니다
        grabbed = false;
        Delivered++;
        SetScreens();
        try { CargoDelivered?.Invoke(this, cart); }
        catch (Exception e) { Debug.LogException(e, this); }
        BeginLift(cart);
    }

    // ── 승강기 ─────────────────────────────

    // 빈 광차(하역을 마쳤거나 화물 없이 온 광차)를 승강기로 거두기 시작한다(정차한 채 부서지지 않았을 때만). 탑승자는 점프 없이 먼저 내린다.
    private void BeginLift(MineCart cart)
    {
        if (cart == null || !cart.Usable || cart.Mode != MineCart.State.Parked || cart.HasCargo) return;
        if (cart.TryGetComponent<MineCartRide>(out var ride) && ride.IsRiding) ride.Dismount(false);
        if (!cart.BeginLowering()) return;
        lowering = cart;
        loweringEntity = cart.GetComponent<WorldEntityBase>();
        loweringLease = loweringEntity != null ? loweringEntity.PoolLease : 0u;
        liftPhase = LiftPhase.Hold;
        liftClock = 0f;
        Play(liftStartFeedback, (Vector2)cart.transform.position + Vector2.up * .5f);
    }

    private void TickLift(float dt)
    {
        liftClock += dt;
        liftLamp?.Set(Mathf.Repeat(liftClock, LampPeriod) < LampPeriod * .5f ? 1f : .15f);
        switch (liftPhase)
        {
            case LiftPhase.Hold:
                if (liftClock < liftDelay) return;
                liftPhase = LiftPhase.Lower;
                liftClock = 0f;
                Play(liftDriveFeedback, DeckPoint);
                Sparks(18);
                return;
            case LiftPhase.Lower:
                SetDepth(liftDepth * Mathf.SmoothStep(0f, 1f, liftClock / lowerTime));
                if (liftClock < lowerTime) return;
                CollectCart();
                liftPhase = LiftPhase.Raise;
                liftClock = 0f;
                return;
            case LiftPhase.Raise:
                SetDepth(liftDepth * Mathf.SmoothStep(1f, 0f, liftClock / raiseTime));
                if (liftClock < raiseTime) return;
                SetDepth(0f);
                liftPhase = LiftPhase.Idle;
                liftLamp?.Set(0f);
                Play(liftLockFeedback, DeckPoint);
                Sparks(10);
                return;
        }
    }

    // 승강기 판과(남아 있으면) 광차 외형을 같은 깊이로 둔다 — 이동만.
    private void SetDepth(float depth)
    {
        LiftDepth = depth;
        if (liftDeck != null) liftDeck.localPosition = deckHome + Vector3.down * depth;
        if (LoweringAlive) lowering.SetLowerDepth(depth);
    }

    // 바닥에 닿았다: 광차를 거둔다(던전 기록이 받아 풀로 돌려보낸다 — 기록이 없으면 여기서 돌려보낸다).
    private void CollectCart()
    {
        if (LoweringAlive)
        {
            lowering.FinishLowering();
            if (LoweringAlive)
            {
                if (loweringEntity != null) loweringEntity.ForceReturnToPool();
                else lowering.gameObject.SetActive(false);
            }
            Collected++;
        }
        lowering = null;
        loweringEntity = null;
        loweringLease = 0u;
    }

    private void ResetLift()
    {
        liftPhase = LiftPhase.Idle;
        liftClock = 0f;
        lowering = null;
        loweringEntity = null;
        loweringLease = 0u;
        LiftDepth = 0f;
        if (liftDeck != null && deckCached) liftDeck.localPosition = deckHome;
        liftLamp ??= new FacilityLights(liftLights);
        liftLamp.Set(0f);
    }

    private Vector2 DeckPoint => liftDeck != null ? (Vector2)liftDeck.position : StopPoint;

    private void Sparks(int count)
    {
        foreach (var system in liftSparks) FacilityFeedback.Burst(system, count);
    }

    private static void Play(FeedbackDataSO data, Vector2 position)
    {
        if (data != null) DungeonPropFeedback.Play(data, position, Quaternion.identity);
    }
}
