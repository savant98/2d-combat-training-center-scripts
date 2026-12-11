using UnityEngine;

/// <summary>
/// 광차 탑승(2026-12-08 광차 P2). 경로 크레인과 같은 붙기(↑, FacilityZip)로 타고, FacilityRide의 '보호 없는 구속'(피해는 받고 공격은 된다)으로 차체 바닥에 세운다.
/// - 탑승 이동: [DefaultExecutionOrder(-55)] — 광차(−60)의 탑승 발판(cart.Deck — 폐광 3차 G8부터 두 량 기관차 갑판이라 곡선에서 핀과 다르게 움직인다)이
///   이번 틱에 움직인 양을 Player(0)가 움직이기 전에 RaycastMotor2D.ShiftConfinement로 넘긴다
///   (같은 틱에 함께 움직인다 — 위치 직접 대입 없음). 붙기 도착 오차(달리는 광차를 쫓아온 차이)는 한 번 더해 바닥에 맞춘다.
/// - 내리기(크레인과 같은 규칙): 점프 → 내리며 점프(JumpAbility.Jumped, 못 읽은 프레임엔 InputManager.Pressed(Jump)), 대시 → 그 방향 대시.
///   내릴 때 광차 속도의 carryRatio만큼을 가로 외부 힘으로 이어받는다(빠른 광차에서 뛰어내리면 앞으로 밀려 나간다).
///   광차가 부서지면 그 자리에서 튕겨 떨어뜨린다. Player가 내려도 광차는 멈추지 않는다(사용자 결정).
/// - ↑/↓: 탑승 중에는 갈림길 노선 선택(MineCart.LaneInput, 사용자 결정). 같은 ↑가 크레인 붙기로 새지 않게 붙기 연쇄를 막는다(IZipRideLock) —
///   크레인으로 옮겨 타려면 점프로 내린 뒤 ↑(사용자 요청 '주변 이동 크레인으로 전투·수호·노선 변경').
/// - 붙기 대상(IZipAnchor): 부서지지 않았고 공중이 아닌 광차는 붙기 반경 안에서 ↑로 날아와 탈 수 있다. 도크·정차 자리의 광차는 타는 순간 출발한다.
///   2차 재설계(사용자 결정 2026-12-09 '광차를 조종하려면 탑승 — 광차도 이동 크레인처럼 멀리서 탑승하는 상호작용 오브젝트'): 크레인과 같은
///   청록 강조 테두리(FacilityHighlight — 탈 수 있으면 깜박임, 붙기 대상으로 골라지면 꾸준히 밝음, 탔거나 못 타면 숨김)를 차체와 함께 기울여 그리고,
///   붙기 반경은 크레인(8)보다 넓은 10칸이다(빠르게 달리는 차체).
/// - 방향 전환(사용자 결정 2026-12-09 '반대 방향키 유지'): 탑승 중 가로 방향키를 steerHold초 넘게 누르고 있으면 그 방향을 MineCart.SteerInput으로 넘긴다
///   (짧게 눌러 몸만 돌려 뒤를 쏘는 입력은 광차를 세우지 않는다). 진행 반대쪽이면 광차가 제동 → 멈춤 → 반대로 출발한다.
///   정차(막다른 끝)한 광차는 끝에서 멀어지는 쪽을 누르고 있으면 출발한다(적재 중에는 기다린다).
///   막힌 출입구 앞에 선 광차(Barred — 폐광 3차 G4)도 같은 SteerInput으로 반대쪽을 누르고 있으면 곧바로 반대로 출발한다(MineCart가 처리 — 설계 A3 3.2.3).
/// - 탑승 알림(폐광 3차 G4 — A4 탑승 반응): 탈 때·내릴 때(점프·대시 하차, 부서져 튕김, 탑승 끊김, 풀 반환) MineCart.NotifyRider로 알린다.
///   방 넘기기(PassageLock) 중에는 탑승이 이어지므로 알리지 않고, 넘기기가 끝난 뒤 실제 탑승 상태와 다르면 그때 알린다(넘기기 중 끊김 보정).
///   노선 입력(MineCart.LaneInput)은 공개 속성이라 A4가 읽기 전용으로 쓴다.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-55)]
public sealed class MineCartRide : MonoBehaviour, IDungeonPropPart, IZipAnchor, IZipRideLock, IFacilityHighlightSource
{
    [SerializeField] private MineCart cart;
    [SerializeField, Range(4f, 14f), Tooltip("붙기 반경(칸 — Player 몸 중심 ↔ 차체 바닥 위 몸 중심). 2차 재설계: 크레인 8보다 넓게.")] private float zipRadius = 10f;
    [SerializeField, Tooltip("붙기 강조 테두리(크레인과 같은 청록 — 생성 도구가 연결).")] private FacilityHighlight highlight;
    [SerializeField, Min(0f), Tooltip("방향 전환으로 보는 가로 방향키 유지 시간(초). 이보다 짧은 누름은 몸만 돌린다.")] private float steerHold = .22f;
    [SerializeField, Range(0f, 1f), Tooltip("내릴 때 이어받는 광차 속도 비율(가로).")] private float carryRatio = .45f;
    [SerializeField, Min(0f), Tooltip("↑/↓를 뗀 뒤에도 노선 선택을 기억하는 시간(초) — 갈림길 직전에 짧게 눌러도 든다.")] private float laneMemory = .6f;
    [SerializeField, Tooltip("점프로 내릴 때 넣는 점프 속도·횟수(Player_Jump_Data).")] private PlayerJumpDataSO jumpData;
    [SerializeField] private FeedbackDataSO boardFeedback;
    [SerializeField] private FeedbackDataSO dropFeedback;

    private FacilityRide ride;
    private Vector2 lastDeck;   // 폐광 3차 G8: 지난 틱 탑승 발판(cart.Deck) — 곡선에서 갑판은 핀과 다르게 움직인다
    private Vector2 correction;
    private JumpAbility jumpSource;
    private int lane;
    private float laneClock;
    private int steerDirection;
    private float steerClock;
    private bool live;
    private bool registered;

    /// <summary>지금 탄 Player(없으면 null).</summary>
    public PlayerController Rider => ride != null ? ride.Rider : null;
    public bool IsRiding => ride != null && ride.IsRiding;
    /// <summary>붙기 대상으로 골라졌는지(검사·표시용).</summary>
    public bool Focused { get; private set; }
    /// <summary>검사용 노선 입력 덮어쓰기(null이면 실제 입력).</summary>
    public int? LaneOverride { get; set; }
    /// <summary>검사용 방향 입력 덮어쓰기(월드 −1·0·+1, 유지 시간 없이 바로 — null이면 실제 입력). 타지 않았어도 넣는다.</summary>
    public int? SteerOverride { get; set; }
    /// <summary>방 넘기기 연출 중(점프·대시 하차를 막는다 — DungeonManager.Mine이 켜고 끈다).</summary>
    public bool PassageLock { get; set; }
    public int Boardings { get; private set; }
    public int Dismounts { get; private set; }
    public int Drops { get; private set; }

    private void Awake()
    {
        if (cart == null) cart = GetComponent<MineCart>();
        ride = new FacilityRide(this);
    }

    // ── 수명 ─────────────────────────────

    public void OnPropSpawned(DungeonProp prop)
    {
        live = true;
        lane = 0;
        laneClock = 0f;
        steerDirection = 0;
        steerClock = 0f;
        correction = Vector2.zero;
        LaneOverride = null;
        SteerOverride = null;
        Focused = false;
        if (highlight != null) highlight.SetFocus(false);
        PassageLock = false;
        Boardings = Dismounts = Drops = 0;
        lastDeck = cart != null ? cart.Deck : (Vector2)transform.position;
        Register();
    }

    public void OnPropReturning(DungeonProp prop)
    {
        if (IsRiding) EndRide(true);
        // 풀로 돌아가면 방 넘기기 중(PassageLock)이어도 내린 것으로 알린다(넘기기 중 광차를 잃은 경우 — 다음 생애는 알림 없이 0부터).
        if (cart != null && cart.HasRider) cart.NotifyRider(false);
        live = false;
        Unregister();
    }

    private void OnDisable()
    {
        if (IsRiding) EndRide(true);
        Unregister();
    }

    private void OnEnable()
    {
        if (live) Register();
    }

    private void Register()
    {
        if (registered || !Application.isPlaying || !isActiveAndEnabled) return;
        registered = true;
        FacilityZip.Register(this);
    }

    private void Unregister()
    {
        if (!registered) return;
        registered = false;
        FacilityZip.Unregister(this);
    }

    // ── 물리 틱: 광차가 움직인 양만큼 탑승자 구속을 옮긴다 ─────────────────────────────

    private void FixedUpdate()
    {
        if (cart == null) return;
        Vector2 now = cart.Deck;
        if (IsRiding)
        {
            var rider = ride.Rider;
            if (rider != null && rider.Motor != null && rider.Motor.IsConfined)
            {
                Vector2 delta = now - lastDeck + correction;
                correction = Vector2.zero;
                if (delta.sqrMagnitude > 0f) rider.Motor.ShiftConfinement(delta);
            }
        }
        lastDeck = now;
    }

    // ── 매 프레임: 노선 입력·내리기·끊김 ─────────────────────────────

    private void Update()
    {
        if (!live || cart == null) return;
        SyncRider();   // 방 넘기기 중 끊긴 탑승을 넘기기가 끝난 뒤 알린다(평소에는 탈 때·내릴 때 이미 맞춰져 있다)
        // 방 넘기기 중에는 고른 노선을 그대로 둔다(터널 앞 갈림길에서 갈래가 바뀌지 않게). 방향 전환도 넘기기 중에는 받지 않는다.
        if (!PassageLock) { UpdateLane(); UpdateSteer(); }
        else cart.SteerInput = 0;
        if (!IsRiding) return;
        var rider = ride.Rider;
        if (!cart.Usable) { Drop(); return; }
        if (ride.Interrupted) { EndRide(true); return; }
        var dash = rider != null && rider.AbilityManager != null ? rider.AbilityManager.DashAbility : null;
        if (PassageLock) return;
        if (dash != null && dash.IsActive) { DismountForDash(); return; }
        // 점프 키로 내리기: 보통은 Player 자신의 점프(Jumped 이벤트)가 먼저 받는다. 그 점프가 입력을 읽지 않은 프레임에만 직접 읽는다.
        if (rider != null && rider.CanReceiveInput && InputManager.Pressed(Button.Jump)) Dismount(true);
    }

    private void UpdateLane()
    {
        int want = 0;
        if (LaneOverride.HasValue) want = Mathf.Clamp(LaneOverride.Value, -1, 1);
        else if (IsRiding && ride.Rider != null && ride.Rider.CanReceiveInput && InputManager.Instance != null)
        {
            float y = InputManager.Instance.Move.y;
            if (y > .5f) want = 1;
            else if (y < -.5f) want = -1;
        }
        if (want != 0) { lane = want; laneClock = laneMemory; }
        else if (laneClock > 0f)
        {
            laneClock -= Time.deltaTime;
            if (laneClock <= 0f) lane = 0;
        }
        cart.LaneInput = IsRiding || LaneOverride.HasValue ? lane : 0;
    }

    // 방향 전환 입력(사용자 결정 2026-12-09 '반대 방향키 유지'): 가로 방향키를 steerHold초 넘게 누르고 있어야 광차에 넘긴다.
    // 정차한 광차는 막다른 끝에서 멀어지는 쪽(지금 진행 부호의 반대)을 누르고 있으면 출발한다(적재 중이면 Depart가 거절 — 다 실은 뒤 출발).
    private void UpdateSteer()
    {
        int want;
        if (SteerOverride.HasValue) want = Mathf.Clamp(SteerOverride.Value, -1, 1);
        else
        {
            int held = 0;
            if (IsRiding && ride.Rider != null && ride.Rider.CanReceiveInput && InputManager.Instance != null)
            {
                float x = InputManager.Instance.Move.x;
                if (x > .5f) held = 1;
                else if (x < -.5f) held = -1;
            }
            if (held == 0 || held != steerDirection) { steerDirection = held; steerClock = 0f; }
            else steerClock += Time.deltaTime;
            want = held != 0 && steerClock >= steerHold ? held : 0;
        }
        cart.SteerInput = IsRiding || SteerOverride.HasValue ? want : 0;
        if (want != 0 && cart.Mode == MineCart.State.Parked && want == -cart.TravelSign) cart.Depart();
    }

    // ── 내리기 ─────────────────────────────

    private void WatchJump(JumpAbility jump)
    {
        if (jumpSource == jump) return;
        if (jumpSource != null) jumpSource.Jumped -= OnRiderJumped;
        jumpSource = jump;
        if (jumpSource != null) jumpSource.Jumped += OnRiderJumped;
    }

    // Player 자신의 점프가 나갔다(입력을 막지 않으므로 구속 안에서 점프 속도가 이미 들어갔다) → 구속을 풀어 그대로 뛰어오르게 한다.
    private void OnRiderJumped(bool extraJump)
    {
        if (!PassageLock) Dismount(false);
    }

    /// <summary>탑승을 끝내고 뛰어내린다(점프 키와 같은 경로, 검사에서도 쓴다). applyJump면 점프 속도를 직접 넣는다. 탑승 중이 아니면 false.</summary>
    public bool Dismount(bool applyJump)
    {
        if (!IsRiding) return false;
        var player = ride.Rider;
        Vector2 carry = cart.WorldVelocity * carryRatio;
        EndRide(false);
        Dismounts++;
        if (player == null) return true;
        var jump = player.AbilityManager != null ? player.AbilityManager.JumpAbility : null;
        int total = jumpData != null ? jumpData.maxJumpCount : 2;
        if (applyJump)
        {
            if (player.AbilityManager != null && player.AbilityManager.DashAbility != null) player.AbilityManager.DashAbility.Interrupt();
            player.Velocity.y = jumpData != null ? jumpData.jumpForce : 10f;
            if (jump != null) jump.ClearPendingInput();
            if (player.animator != null) player.animator.SetTrigger("Jump");
        }
        // 광차에서 뛰어오른 점프는 땅에서 뛴 것으로 친다(공중 점프 한 번이 남는다 — 크레인·점프대와 같은 방식).
        if (jump != null) jump.currentJumpCount = Mathf.Max(jump.currentJumpCount, Mathf.Max(0, total - 1));
        player.externalForce.x += carry.x;
        return true;
    }

    /// <summary>대시로 내린다(대시 속도는 대시가 이미 넣었다 — 구속만 푼다). 탑승 중이 아니면 false.</summary>
    public bool DismountForDash()
    {
        if (!IsRiding) return false;
        EndRide(false);
        Dismounts++;
        return true;
    }

    // 광차가 부서졌다: 그 자리에서 위로 튕겨 떨어뜨린다(몸이 지형과 겹치면 출발 자리로).
    private void Drop()
    {
        var player = ride.Rider;
        Vector2 carry = cart.WorldVelocity * carryRatio;
        bool blocked = ride.BlockedAt(ride.Feet);
        EndRide(blocked);
        Drops++;
        if (player != null && !blocked)
        {
            player.Velocity.y = Mathf.Max(player.Velocity.y, jumpData != null ? jumpData.jumpForce * .6f : 6f);
            player.externalForce.x += carry.x;
        }
        if (dropFeedback != null) DungeonPropFeedback.Play(dropFeedback, cart.Deck, Quaternion.identity);
    }

    /// <summary>광차와 탑승자를 함께 순간이동한 뒤(방 넘기기) 다음 물리 틱이 광차가 옮겨진 양을 탑승자에게 다시 더하지 않게 기준을 맞춘다.</summary>
    public void Resync()
    {
        lastDeck = cart != null ? cart.Deck : (Vector2)transform.position;
        correction = Vector2.zero;
    }

    private void EndRide(bool interrupted)
    {
        WatchJump(null);
        ride?.End(interrupted);
        correction = Vector2.zero;
        SyncRider();
    }

    // 실제 탑승 상태가 광차에 알린 상태와 다르면 알린다. 방 넘기기(PassageLock) 중에는 알리지 않는다(설계 A3 3.4 — RideRoutine의 방 교체는 탑승이 이어진다).
    private void SyncRider()
    {
        if (cart == null || PassageLock) return;
        bool riding = IsRiding;
        if (cart.HasRider != riding) cart.NotifyRider(riding);
    }

    // ── IZipAnchor ─────────────────────────────

    public bool ZipAvailable => live && cart != null && cart.Boardable && !IsRiding;
    public Vector2 ZipFeet => cart != null ? cart.Deck : (Vector2)transform.position;
    public float ZipRadius => zipRadius;
    public Vector2 ZipHookPoint => ZipFeet + Vector2.up * .9f;
    public bool HasRider(PlayerController player) => IsRiding && ride.Rider == player;

    public void SetZipFocus(bool focused)
    {
        Focused = focused;
        if (highlight != null) highlight.SetFocus(focused);
    }

    // ── IFacilityHighlightSource(2차 재설계 — 크레인과 같은 강조) ─────────────────────────────

    /// <summary>탈 수 있는 광차면 강조가 깜박인다(탔거나 부서짐·터널·승강기면 숨김 — Prefab의 disabledLevel 0).</summary>
    public bool FacilityReady => ZipAvailable;
    public void BeginZipIn(PlayerController player) { }

    public void EndZipIn(bool arrived)
    {
        if (arrived && boardFeedback != null) DungeonPropFeedback.Play(boardFeedback, ZipFeet, Quaternion.identity);
    }

    public bool AcceptZip(PlayerController player)
    {
        if (!ZipAvailable || player == null) return false;
        if (!ride.BeginHandoff(player, FacilityUse.Anytime, false, false)) return false;
        // 붙기가 끝난 자리와 차체 바닥의 차이(달리는 광차를 쫓아온 오차)를 다음 틱 이동에 한 번 더한다.
        correction = cart.Deck - ride.Feet;
        lastDeck = cart.Deck;
        WatchJump(player.AbilityManager != null ? player.AbilityManager.JumpAbility : null);
        Boardings++;
        if (cart.Mode == MineCart.State.Docked || cart.Mode == MineCart.State.Parked) cart.Depart();
        SyncRider();
        return true;
    }

    public void ReleaseForZip(PlayerController player)
    {
        if (HasRider(player)) EndRide(false);
    }

    // ── IZipRideLock ─────────────────────────────

    /// <summary>탑승 중에는 ↑/↓가 노선 선택이다 — 붙기 연쇄를 막는다.</summary>
    public bool BlocksChainZip => IsRiding;
}
