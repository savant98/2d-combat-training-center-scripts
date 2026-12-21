using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using static RailFxKit;
using Tint = RailFxCanvas.Tint;

// 레일건 자동추적 발사(Gear 2, 구 별창 발사) 연출 '안 C 전류 유도'(2026-12-20 사용자 확정안 — "G2도 C").
// 사격실 시안(tools/Art/RailgunPreview/styles/real_g2.js의 motesOnly · nodeC · plasma · heldC · crawl · flight · shotC · burst · burstC ·
// edgeDust · dummyArcs · kicks · sound · cues, styles/real.js의 spearLock · spearTrail · spearBlast · backLightA · dummyMarks,
// skills.js의 inwardMotes · lance)을 같은 식 · 같은 시드로 옮겼다. 판정과 시간(준비 0.25초 · 발사 간격 · 속도 · 폭발 반경)은 그대로다.
// - 준비: 둘레에서 모여드는 빛 알갱이, 레일 사이를 타고 오르는 아크, 푸르게 차오르는 코어와 위로 뻗는 전류, 몸 아래 바닥으로 튀는 접지 방전.
// - 방출: 코어에서 발사점으로 번개가 치고 발사점에 전류 마디가 맺힌다. 마디에서 뻗은 전류가 추적탄(전류 탄체)을 붙든다.
// - 조준: 표적 쪽으로 짧은 방전이 띄엄띄엄 튀고, 표적에는 주황 꺾쇠(고정 표시)가 조여들며 추적탄 수만큼의 칸이 차례로 켜진다.
// - 발사: 붙들던 전류가 굵게 한 번 치며 끊긴다. 굵은 빛줄기와 창끝의 활 모양 충격파, 궤적을 타는 방전과 식어 가는 열선이 남는다.
// - 폭발: 반경 끝까지 밀려 나가 잠깐 서는 굵은 고리(폭발 반경이 그대로 보인다) · 고리를 타는 방전 · 십자 섬광 · 불꽃과 연기 ·
//   바닥에 닿는 폭만큼 빛나는 바닥선과 바닥을 타는 방전 · 표적을 훑는 전류와 표적에 남는 불씨.
//   선 · 고리 · 아크는 기존 인게임 발광 방식(흰 심 + 셰이더 번짐, RailFxCanvas.Neon)으로, 원본 그리기(빛줄 · 창 · 굵은 고리)는 시안처럼 번짐 없이 긋는다.
// - 소리: 기존 큐(준비 · 방출 · 발사 · 폭발)는 그대로 두고 방출 층, 대기 정전기(반복), 발사 0.07초 전의 걸림 틱, 발사 층, 폭발 층을 덧댄다.
// - 흔들림: 기존 Feedback의 흔들림은 그대로 두고 시안의 짧은 흔들림(방출 한 번 · 본 추적탄 폭발마다)을 그 위에 더한다.
// 이 연출이 대신 그리므로 본 추적탄의 몸체 · 비행 자국(StarSpear가 숨긴다), 발사점 별 문양(StarSpearVolley가 숨긴다)과
// 준비 · 방출 · 발사점 등장 · 소환 Feedback의 파티클은 쓰지 않는다(tools/Unity/PlayerRailgunOverhaulSetup.cs가 비운다).
// 발사 · 폭발 Feedback은 창 드론과 같이 쓰는 에셋이라 고치지 않고, 파티클만 뺀 레일건용 사본(RailgunWeaponSO.spearFireFeedback ·
// spearExplosionFeedback)을 본 추적탄에 넘겨 대신 재생하게 한다.
// 충전 추가타는 사격실의 분홍색 소형 추적탄과 두 겹의 폭발 고리 위에 창끝 충격파 · 불꽃 · 연기 · 바닥 빛과 소리 층을 더한다.
// 시안과 다른 점(인게임 규칙에 맞춘 것):
// - 시간과 자리는 실제 일제 사격(StarSpearVolley)을 따른다: 적이 없어 발사를 미루면 마디와 붙든 전류가 그동안 이어지고, 추적탄은 실제 탄의 자리에 그린다.
//   폭발 자리 · 순간도 실제 판정을 따른다(적 · 벽 · 비행 시간 끝). 대기 중인 추적탄은 시안처럼 발사점에서 제자리로 0.165초에 걸쳐 나온다(판정 자리는 그대로).
// - 바닥은 폭발 자리 아래의 실제 바닥이다. 폭발 고리는 바닥이 닿는 폭의 3/4 넘게 이어질 때만 바닥에서 자르고(좁은 발판 · 공중에서는 온전한 고리),
//   바닥선 · 바닥 방전 · 먼지 · 불씨는 바닥이 같은 높이로 이어진 곳까지만 그린다.
// - 표적 고정 표시는 실제로 추적할 표적이 있을 때만 그리고 표적 크기에 맞춘다. 아직 겨누지 않은 추적탄은 앞 추적탄과 같은 표적으로 센다.
// - 표적의 불씨 · 그을음 · 훑는 전류는 표적 판정 상자 크기에 맞추고 표적을 따라간다.
// - 그을음과 불씨는 화면에 남지 않도록 1.6초에 걸쳐 사라진다(시안은 장면이 되풀이될 때 지워진다).
// 그리는 자리: 준비를 시작한 순간의 몸 중심이 원점, 그때 보던 쪽이 +x, y는 아래가 +(시안 좌표). 실제 자리는 모두 이 좌표로 옮겨 그린다.
// PlayerRailgunAim(120) · RailGearVisual(122) · RailChargeFx(123) 뒤, RailgunBarrelVisual(125) 앞에 돌아 이 프레임의 자세가 끝난 총을 읽는다.
[DefaultExecutionOrder(124)]
public sealed class RailSpearFx : MonoBehaviour
{
    private const int MaxCasts = 2, MaxMains = 8, MaxMinis = 16, MaxLocks = 6, MaxHits = 6;
    // 소환·대기 중인 본탄 그림만 축소한다. 비행과 폭발 판정은 원래 크기다.
    private const float HeldScale = .64f;
    private const int Held = 1, Flying = 2, Burst = 3, Gone = 4;
    private const float FloorReach = 6f;                 // 몸 아래 바닥을 찾는 깊이(칸)
    private const float TrailFloorReach = 14f;           // 발사 자리 아래 바닥을 찾는 깊이(칸)
    private const float FloorStep = .7f;                 // 폭발 자리에서 바닥이 이어진 거리를 재는 간격(칸)
    private const float WallGap = .15f;                  // 벽에 닿은 폭발은 이만큼 물러난 자리에서 바닥을 찾는다(칸)
    private const float AimReach = 36f;                  // 표적 없이 겨눌 때 방전이 튀는 최대 거리(칸, 최대 비행 거리)
    private const float EarlyMargin = 40f;               // 준비가 이만큼 넘게 남았는데 단계가 바뀌면 끊긴 것으로 본다(ms)
    private const float ReleaseGrace = .1f;              // 준비가 끝난 뒤 일제 사격이 시작되기를 기다리는 시간(초)
    private const float RingOut = 90f, RingHold = 340f;  // 폭발 고리: 밀려 나가는 시간 · 선 채로 옅어지는 시간(ms, 시안 값)
    private const float ShotLife = 1615f, MiniLife = 900f;   // 폭발 뒤 그림이 이어지는 시간(ms, 시안 315 + 1300)
    private const float LockLead = .07f;                 // 걸림 틱: 발사 이만큼 전(초, 시안 값)
    private const float StaticDelay = .06f, StaticRise = .08f, StaticFall = .12f;   // 대기 정전기: 방출 뒤 시작 · 커지는 시간 · 줄어드는 시간(초, 시안 값)
    private const float D = 1f, L = 1f, S = 1f, Z = 1f, N = .35f;   // 시안 조절값(확정): 디테일 · 광량 · 연기 · 아지랑이 100%, 불꽃 35%
    private const uint BlueLight = 0xe6fcff, BlueEdge = 0x5edaff, BlueAura = 0x227fff;
    private const uint White = 0xffffff, Flare = 0xffe0ae, LockColor = 0xff871b;
    private static readonly float[] MoteBorn = { 0f, 80f };
    private static readonly int[] MoteCount = { 12, 10 };
    private static readonly float[] poly = new float[12];

    // 추적탄 한 발(본 추적탄 또는 충전 소형 추적탄)
    private sealed class Shot
    {
        internal int id;                      // 0 = 빈 자리
        internal int j, i;                    // j = 본 추적탄 차례, i = 0 본 추적탄 · 1부터 소형 추적탄
        internal int state;
        internal StarSpear spear;             // 실제 탄(폭발하거나 사라지면 null)
        internal float heldAt, firedAt, arrivedAt;
        internal Vector2 origin, tip, point;  // 월드: 쏜 자리 · 지금 탄 자리(화면 보간) · 폭발 자리
        internal Vector2 direction;           // 쏜 방향(월드)
        internal float radius = 3.75f;
        internal float originFloor = float.NaN, burstFloor = float.NaN;   // 월드 높이(없으면 NaN)
        internal float roomLeft, roomRight;   // 폭발 자리에서 바닥이 같은 높이로 이어진 거리(월드 왼쪽 · 오른쪽, 칸)
        // 대기 중(매 프레임 일제 사격에서 읽는다)
        internal float angle, focus, fireAt = -1f;
        internal bool aiming, lockPlayed;
        internal Collider2D target;
        internal Vector2 aimPoint, drawn;     // 겨누는 곳(월드) · 이 프레임에 그린 자리(연출 좌표)
        internal int lockGroup = -1;
        // 폭발 반경 안의 표적
        internal int hitCount;
        internal readonly Transform[] hitTargets = new Transform[MaxHits];
        internal readonly Vector2[] hitOffsets = new Vector2[MaxHits], hitExtents = new Vector2[MaxHits];

        internal void Reset()
        {
            id = state = 0;
            spear = null;
            target = null;
            heldAt = firedAt = arrivedAt = 0f;
            originFloor = burstFloor = float.NaN;
            roomLeft = roomRight = 0f;
            angle = focus = 0f;
            fireAt = -1f;
            aiming = lockPlayed = false;
            lockGroup = -1;
            for (int n = 0; n < hitCount; n++) hitTargets[n] = null;
            hitCount = 0;
        }
    }

    // 표적 고정 표시 하나(표적마다)
    private sealed class Lock
    {
        internal bool used;
        internal Collider2D target;
        internal Vector2 point;               // 표적 중심(월드, 사라지면 마지막 자리)
        internal float size = 1f, begunAt, goneAt = -1f;
    }

    // 기술 한 번(준비부터 마지막 폭발이 사라질 때까지)
    private sealed class Cast
    {
        internal bool active;
        internal int token;
        internal StarSpearVolley volley;      // 일제 사격(끝나면 null)
        internal Vector2 anchor;              // 원점(준비를 시작한 순간의 몸 중심, 월드)
        internal float m = 1f;                // 그때 보던 쪽
        internal float begunAt, releasedAt = -1f, windupMs = 250f, leftWindupAt = -1f, lastFireAt = -1f;
        internal Vector2 corePoint, bodyPoint, hub;   // 방출 순간의 코어 · 총 중심, 지금 발사점(월드)
        internal float bodyFloor = float.NaN;         // 방출 순간 몸 아래 바닥(월드 높이)
        internal bool charged, fired;
        internal readonly Shot[] mains = new Shot[MaxMains];
        internal readonly Shot[] minis = new Shot[MaxMinis];
        internal readonly Lock[] locks = new Lock[MaxLocks];
        // 대기 정전기
        internal SoundHandle loop;
        internal int loopStage;               // 0 시작 전 · 1 커짐 · 2 줄어듦 · 3 끝
        internal float loopGain, loopLevel, loopFall, loopFallTime;

        internal Cast()
        {
            for (int n = 0; n < MaxMains; n++) mains[n] = new Shot();
            for (int n = 0; n < MaxMinis; n++) minis[n] = new Shot();
            for (int n = 0; n < MaxLocks; n++) locks[n] = new Lock();
        }
    }

    private PlayerController player;
    private PlayerWeaponAbility attack;
    private RailgunWeaponSO rail;
    private Transform model, gun, core;
    private RailFxCanvas ground, body, top;
    private readonly Cast[] casts = new Cast[MaxCasts];
    private int tokens, serial;
    // 이 프레임
    private Vector3 shown;
    private Vector2 gunWorld, coreWorld, gunAxis = Vector2.right;
    private float facing = 1f, floorWorld = float.NaN;
    private bool gunShown;

    /// <summary>검증용: 준비 그림을 그리는 중인가.</summary>
    public bool Casting
    {
        get
        {
            foreach (Cast k in casts) if (k != null && k.active && k.releasedAt < 0f) return true;
            return false;
        }
    }
    /// <summary>검증용: 그리는 중인 기술 수(준비부터 마지막 폭발이 사라질 때까지).</summary>
    public int ActiveCasts
    {
        get
        {
            int n = 0;
            foreach (Cast k in casts) if (k != null && k.active) n++;
            return n;
        }
    }
    /// <summary>검증용: 준비를 시작한 횟수 · 일제 사격이 붙은 횟수.</summary>
    public int Begun { get; private set; }
    public int Releases { get; private set; }
    /// <summary>검증용: 이 연출이 그리는 본 추적탄 · 소형 추적탄을 맡은 누적 수.</summary>
    public int MainsRegistered { get; private set; }
    public int MinisRegistered { get; private set; }
    /// <summary>검증용: 발사 · 폭발을 받은 누적 수(본 추적탄 / 소형 추적탄).</summary>
    public int Launches { get; private set; }
    public int Bursts { get; private set; }
    public int MiniLaunches { get; private set; }
    public int MiniBursts { get; private set; }
    /// <summary>검증용: 걸림 틱 · 대기 정전기를 재생한 누적 수.</summary>
    public int LockTicks { get; private set; }
    public int StaticLoops { get; private set; }
    /// <summary>검증용: 대기 정전기 층이 지금 울리는가.</summary>
    public bool StaticPlaying
    {
        get
        {
            foreach (Cast k in casts) if (k != null && k.active && k.loop != null && k.loop.IsValid) return true;
            return false;
        }
    }
    /// <summary>검증용: 지금 그리는 표적 고정 표시 수.</summary>
    public int LocksShown { get; private set; }
    /// <summary>검증용: 마지막 본 추적탄 폭발의 자리 · 반경 · 바닥(없으면 NaN) · 반경 안의 표적 수.</summary>
    public Vector2 LastBurstPoint { get; private set; }
    public float LastBurstRadius { get; private set; }
    public float LastBurstFloor { get; private set; } = float.NaN;
    public int LastBurstTargets { get; private set; }
    /// <summary>검증용: 이 프레임에 그린 층 수(바닥 · 몸 · 위).</summary>
    public int DrawnLayers => (ground != null && ground.Visible ? 1 : 0) + (body != null && body.Visible ? 1 : 0) + (top != null && top.Visible ? 1 : 0);

    /// <summary>Player에 붙은 자동추적 발사 연출을 찾고, 없으면 붙인다. 레일건 무기 에셋에 연출 재질이 없으면 null(예전 모습 그대로).</summary>
    public static RailSpearFx Ensure(CharacterController2D owner)
    {
        if (owner is not PlayerController p || p.model == null) return null;
        RailgunWeaponSO weapon = RailgunWeaponSO.FindFor(p);
        if (weapon == null || weapon.shotFxMaterial == null) return null;
        if (!p.TryGetComponent(out RailSpearFx fx))
        {
            PlayerWeaponAbility source = p.AbilityManager != null ? p.AbilityManager.AttackAbility : null;
            if (source == null) return null;
            fx = p.gameObject.AddComponent<RailSpearFx>();
            fx.player = p;
            fx.attack = source;
            fx.model = p.model.transform;
            fx.gun = fx.model.Find(RailgunWeaponSO.ModelPath);
            fx.core = fx.gun != null ? fx.gun.Find("RailgunCore") : null;
        }
        fx.rail = weapon;
        return fx;
    }

    /// <summary>준비 시작(StarSpearWeaponSO.OnWindupStarted). windupTime = 준비 시간(초).</summary>
    public void Begin(float windupTime)
    {
        if (rail == null || !isActiveAndEnabled) return;
        Cast k = Take();
        ReadPose();
        k.begunAt = Time.time;
        k.windupMs = Max(50f, windupTime * 1000f);
        k.anchor = shown;
        k.m = facing;
        Begun++;
    }

    /// <summary>일제 사격 시작(StarSpearVolley.Begin). 이 연출이 맡으면 0이 아닌 번호를 돌려준다(그 뒤의 Register에 넘긴다).</summary>
    internal int Attach(StarSpearVolley volley)
    {
        if (rail == null || volley == null || !isActiveAndEnabled) return 0;
        ReadPose();
        // 준비 중인 기술에 붙인다. 준비 없이 시작한 일제 사격이면 방출부터 그린다.
        Cast k = null;
        foreach (Cast each in casts)
            if (each != null && each.active && each.releasedAt < 0f && (k == null || each.begunAt > k.begunAt)) k = each;
        if (k == null)
        {
            k = Take();
            k.windupMs = 250f;
            k.begunAt = Time.time - k.windupMs / 1000f;
            k.anchor = shown;
            k.m = facing;
        }
        k.releasedAt = Time.time;
        k.volley = volley;
        k.charged = volley.IsRailCharged;
        k.corePoint = gunShown ? coreWorld : (Vector2)shown;
        k.bodyPoint = gunShown ? gunWorld : (Vector2)shown;
        k.bodyFloor = floorWorld;
        k.hub = volley.AnchorPosition;
        Releases++;

        Vector3 position = player.transform.position;
        if (rail.spearReleaseKickFeedback != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(rail.spearReleaseKickFeedback, position);
        rail.PlayLayerClip(rail.spearReleaseLayerClip, position);
        return k.token;
    }

    /// <summary>
    /// 소환한 추적탄을 맡는다(StarSpearVolley.Summon · RailEchoShot.SpawnSpear). index = 본 추적탄 차례, mini = 0 본 추적탄 · 1부터 소형 추적탄.
    /// 본탄과 소형 추적탄 모두 이 연출이 대신 그린다. 탄의 몸체와 비행 자국은 숨긴다.
    /// </summary>
    internal void Register(int token, StarSpear spear, int index, int mini)
    {
        Cast k = Find(token);
        if (k == null || spear == null || index < 0) return;
        Shot s;
        if (mini <= 0)
        {
            if (index >= MaxMains) return;
            s = k.mains[index];
            MainsRegistered++;
        }
        else
        {
            int per = Max(1, rail != null ? rail.miniSpearCount : 2), at = index * per + mini - 1;
            if (mini > per || at >= MaxMinis) return;
            s = k.minis[at];
            MinisRegistered++;
        }
        s.Reset();
        s.id = ++serial;
        s.j = index;
        s.i = Max(0, mini);
        s.state = Held;
        s.spear = spear;
        s.heldAt = Time.time;
        s.tip = spear.transform.position;
        s.radius = spear.ExplosionRadius;
        if (mini <= 0) spear.UseFx(this, s.id, true, rail.spearFireFeedback, rail.spearExplosionFeedback);
        else spear.UseFx(this, s.id, true);
    }

    /// <summary>추적탄을 쏜 순간(StarSpear.Launch). position = 쏜 자리, direction = 쏜 방향.</summary>
    internal void Launched(int shot, Vector2 position, Vector2 direction)
    {
        if (!TryFind(shot, out Cast k, out Shot s) || s.state != Held) return;
        s.state = Flying;
        s.firedAt = Time.time;
        s.origin = s.tip = position;
        s.direction = direction.sqrMagnitude > 1e-8f ? direction.normalized : new Vector2(k.m, 0f);
        RaycastMotor2D motor = player != null ? player.Motor : null;
        if (motor != null && s.i == 0)
        {
            RaycastHit2D hit = motor.RaycastEnvironment(position, Vector2.down, TrailFloorReach);
            s.originFloor = hit.collider != null ? hit.point.y : float.NaN;
        }
        if (s.i > 0)
        {
            MiniLaunches++;
            rail.PlayLayerClip(Pick(rail.spearMiniFireLayerClips, s.i - 1), position);
            return;
        }
        Launches++;
        // 충전 상태에서는 소형 추적탄의 발사음이 겹쳐 본 추적탄 발사음이 첫 발만 들린다(시안의 큐 제한과 같다): 공기 가름 층도 첫 발에만 덧댄다.
        bool whoosh = !k.charged || !k.fired;
        k.fired = true;
        rail.PlayLayerClip(Pick(rail.spearSnapLayerClips, s.j), position);
        if (whoosh) rail.PlayLayerClip(Pick(rail.spearFireLayerClips, s.j), position);
    }

    /// <summary>추적탄이 폭발한 순간(StarSpear.Detonate). hits = 폭발 반경 안에서 찾은 판정(피해를 주지 않는 폭발이면 null).</summary>
    internal void Detonated(int shot, Vector2 center, bool wall, List<Collider2D> hits)
    {
        if (!TryFind(shot, out Cast k, out Shot s) || s.state == Burst || s.state == Gone) return;
        if (s.state == Held)
        {
            // 쏘기 전에 터지는 일은 없지만, 그렇게 되어도 자리를 잃지 않게 한다.
            s.firedAt = Time.time;
            s.origin = center;
            s.direction = new Vector2(k.m, 0f);
        }
        s.state = Burst;
        s.spear = null;
        s.arrivedAt = Time.time;
        s.point = s.tip = center;
        SampleFloor(s, wall);
        CollectTargets(s, hits);
        if (s.i > 0)
        {
            MiniBursts++;
            // 소형 추적탄: 적에게 닿은 폭발에만 작은 불꽃 튐 층을 덧댄다.
            if (s.hitCount > 0) rail.PlayLayerClip(Pick(rail.spearMiniHitLayerClips, s.i - 1), center);
            return;
        }
        Bursts++;
        LastBurstPoint = center;
        LastBurstRadius = s.radius;
        LastBurstFloor = s.burstFloor;
        LastBurstTargets = s.hitCount;
        if (rail.spearBlastKickFeedback != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(rail.spearBlastKickFeedback, center);
        rail.PlayLayerClip(Pick(rail.spearBlastLayerClips, s.j), center);
    }

    private static AudioClip Pick(AudioClip[] clips, int index) =>
        clips != null && clips.Length > 0 ? clips[((index % clips.Length) + clips.Length) % clips.Length] : null;

    // ---------- 기록 ----------
    // 빈 자리(없으면 가장 오래된 것을 비워서)를 새 기술로 쓴다.
    private Cast Take()
    {
        int at = -1;
        for (int n = 0; n < MaxCasts; n++)
        {
            casts[n] ??= new Cast();
            if (!casts[n].active)
            {
                at = n;
                break;
            }
            if (at < 0 || casts[n].begunAt < casts[at].begunAt) at = n;
        }
        Cast k = casts[at];
        End(k);
        k.active = true;
        k.token = ++tokens;
        k.volley = null;
        k.releasedAt = k.leftWindupAt = k.lastFireAt = -1f;
        k.bodyFloor = float.NaN;
        k.charged = k.fired = false;
        k.loopStage = 0;
        return k;
    }

    private Cast Find(int token)
    {
        if (token == 0) return null;
        foreach (Cast k in casts) if (k != null && k.active && k.token == token) return k;
        return null;
    }

    private bool TryFind(int shot, out Cast cast, out Shot found)
    {
        cast = null;
        found = null;
        if (shot == 0) return false;
        foreach (Cast k in casts)
        {
            if (k == null || !k.active) continue;
            foreach (Shot s in k.mains) if (s.id == shot) { cast = k; found = s; return true; }
            foreach (Shot s in k.minis) if (s.id == shot) { cast = k; found = s; return true; }
        }
        return false;
    }

    // 기술 하나의 그림 · 소리를 그 자리에서 끝낸다.
    private void End(Cast k)
    {
        if (k == null) return;
        StopStatic(k);
        k.active = false;
        k.volley = null;
        foreach (Shot s in k.mains) s.Reset();
        foreach (Shot s in k.minis) s.Reset();
        foreach (Lock g in k.locks)
        {
            g.used = false;
            g.target = null;
        }
    }

    // 폭발 자리 아래의 바닥과, 바닥이 같은 높이로 이어진 거리를 잰다. 벽에 닿은 폭발은 날아온 쪽으로 조금 물러난 자리에서 찾는다.
    private void SampleFloor(Shot s, bool wall)
    {
        s.burstFloor = float.NaN;
        s.roomLeft = s.roomRight = 0f;
        RaycastMotor2D motor = player != null ? player.Motor : null;
        if (motor == null) return;
        Vector2 from = s.point;
        Vector2 back = s.origin - s.point;
        if (wall && back.sqrMagnitude > 1e-6f) from += back.normalized * WallGap;
        RaycastHit2D hit = motor.RaycastEnvironment(from, Vector2.down, s.radius + .6f);
        if (hit.collider == null) return;
        s.burstFloor = hit.point.y;
        if (s.i > 0) return;   // 소형 추적탄은 바닥 높이만 쓴다
        var spot = new Vector2(from.x, hit.point.y);
        float reach = s.radius + FloorStep;
        s.roomLeft = Room(motor, spot, -1f, reach);
        s.roomRight = Room(motor, spot, 1f, reach);
    }

    // 닿은 자리에서 한쪽으로 바닥이 같은 높이로 이어지는 거리(칸). 벽 · 턱 · 낭떠러지에서 끊는다.
    private static float Room(RaycastMotor2D motor, Vector2 spot, float side, float reach)
    {
        for (int n = 1; n * FloorStep < reach; n++)
        {
            RaycastHit2D hit = motor.RaycastEnvironment(spot + new Vector2(side * FloorStep * n, .5f), Vector2.down, 1f);
            if (hit.collider == null || Abs(hit.distance - .5f) > .15f) return FloorStep * (n - 1) + .1f;
        }
        return reach;
    }

    // 폭발 반경 안의 표적(적)을 적어 둔다: 자국과 전류가 표적을 따라가도록 표적 기준 자리와 판정 상자 크기를 갖는다.
    private static void CollectTargets(Shot s, List<Collider2D> hits)
    {
        for (int n = 0; n < s.hitCount; n++) s.hitTargets[n] = null;
        s.hitCount = 0;
        if (hits == null) return;
        foreach (Collider2D hit in hits)
        {
            // 이 폭발로 쓰러져 판정이 꺼진 표적은 뺀다(꺼진 판정은 크기와 자리를 알 수 없다)
            if (hit == null || s.hitCount >= MaxHits || !hit.enabled || !hit.gameObject.activeInHierarchy) continue;
            HealthBase health = hit.GetComponentInParent<HealthBase>();
            if (health is not EnemyHealth) continue;
            Transform target = health.transform;
            bool known = false;
            for (int n = 0; n < s.hitCount && !known; n++) known = s.hitTargets[n] == target;
            if (known) continue;
            Bounds bounds = hit.bounds;
            if (bounds.extents.x <= .01f || bounds.extents.y <= .01f) continue;
            s.hitTargets[s.hitCount] = target;
            s.hitOffsets[s.hitCount] = (Vector2)bounds.center - (Vector2)target.position;
            s.hitExtents[s.hitCount] = bounds.extents;
            s.hitCount++;
        }
    }

    private void OnDisable() => Clear();

    private void OnDestroy()
    {
        Dispose(ref ground);
        Dispose(ref body);
        Dispose(ref top);
    }

    private static void Dispose(ref RailFxCanvas canvas)
    {
        if (canvas == null) return;
        canvas.Dispose();
        if (canvas.Transform != null) Destroy(canvas.Transform.gameObject);
        canvas = null;
    }

    // 모든 그림 · 소리를 그 자리에서 지운다(사망 · 꺼짐).
    private void Clear()
    {
        foreach (Cast k in casts) End(k);
        LocksShown = 0;
        ground?.Hide();
        body?.Hide();
        top?.Hide();
    }

    private void LateUpdate()
    {
        if (player == null || attack == null || rail == null) return;
        if (player.Health != null && player.Health.IsDead)
        {
            Clear();
            return;
        }
        Cast first = null;
        foreach (Cast k in casts)
        {
            if (k == null || !k.active) continue;
            first ??= k;
        }
        if (first == null)
        {
            LocksShown = 0;
            ground?.Hide();
            body?.Hide();
            top?.Hide();
            return;
        }
        float now = Time.time;
        ReadPose();
        first = null;
        foreach (Cast k in casts)
        {
            if (k == null || !k.active) continue;
            Advance(k, now);
            if (k.active && (first == null || k.begunAt < first.begunAt)) first = k;
        }
        if (first == null)
        {
            LocksShown = 0;
            ground?.Hide();
            body?.Hide();
            top?.Hide();
            return;
        }
        if (ground == null)
        {
            ground = new RailFxCanvas(player.transform, "RailSpearGround", rail.shotFxMaterial, RailFxStage.Layer.Back);
            body = new RailFxCanvas(player.transform, "RailSpearBody", rail.shotFxMaterial, RailFxStage.Layer.Mid);
            top = new RailFxCanvas(player.transform, "RailSpearTop", rail.shotFxMaterial, RailFxStage.Layer.Front);
        }

        // 캔버스는 가장 먼저 시작한 기술의 원점에 둔다(수가 작아 정밀도를 잃지 않는다). 기술마다 자기 원점 · 보는 쪽으로 옮겨 그린다.
        Vector3 origin = first.anchor;
        ground.Transform.SetPositionAndRotation(origin, Quaternion.identity);
        body.Transform.SetPositionAndRotation(origin, Quaternion.identity);
        top.Transform.SetPositionAndRotation(origin, Quaternion.identity);
        ground.Begin();
        body.Begin();
        top.Begin(1f, false);
        int locks = 0;
        foreach (Cast k in casts)
        {
            if (k == null || !k.active) continue;
            Enter(ground, k, origin);
            Enter(body, k, origin);
            Enter(top, k, origin);
            float age = k.releasedAt >= 0f ? (now - k.releasedAt) * 1000f : -1f;
            // 준비 시간이 다 찬 뒤 일제 사격이 실제로 시작되는 프레임까지는(한 프레임쯤) 방출 직전 그림에 머문다.
            float ms = k.releasedAt >= 0f ? k.windupMs + age : Min((now - k.begunAt) * 1000f, k.windupMs - 1f);
            DrawGround(ground, k, ms, age, now);
            DrawBody(body, k, ms, age, now);
            locks += DrawLocks(top, k, now);
            top.Restore();
            body.Restore();
            ground.Restore();
        }
        LocksShown = locks;
        ground.End();
        body.End();
        top.End();
    }

    private static void Enter(RailFxCanvas c, Cast k, Vector3 origin)
    {
        c.Save();
        c.Translate(k.anchor.x - origin.x, origin.y - k.anchor.y);
        if (k.m < 0f) c.Scale(-1f, 1f);
    }

    // ---------- 자리 ----------
    // 이 프레임의 보는 쪽, 화면 보간 위치, 몸 아래 바닥, 총 · 코어의 자리(조준 · 기술 자세 포함)를 월드 좌표로 읽는다.
    private void ReadPose()
    {
        facing = model != null && model.lossyScale.x < 0f ? -1f : 1f;
        Vector3 physics = player.transform.position;
        FixedMotionBody.GetPresentationPose(player.transform, out shown, out _);
        RaycastHit2D hit = player.Motor != null ? player.Motor.RaycastEnvironment(physics, Vector2.down, FloorReach) : default;
        floorWorld = hit.collider != null && physics.y > hit.point.y ? hit.point.y + (shown.y - physics.y) : float.NaN;
        gunShown = gun != null && gun.gameObject.activeInHierarchy && attack.ActiveArmamentId == RailChargeAura.RailgunArmamentId;
        if (!gunShown) return;
        // 판정 위치 기준의 어긋남을 화면 보간 위치에 얹는다(그림은 화면 보간 위치에 그린다).
        gunWorld = (Vector2)shown + (Vector2)(gun.position - physics);
        gunAxis = gun.TransformVector(Vector3.right);
        coreWorld = core != null ? (Vector2)shown + (Vector2)(core.position - physics) : gunWorld;
    }

    private static Vector2 Local(Cast k, Vector2 world) => new((world.x - k.anchor.x) * k.m, k.anchor.y - world.y);
    private static float LocalFloor(Cast k, float worldY) => float.IsNaN(worldY) ? float.NaN : k.anchor.y - worldY;
    private static float LocalAngle(Cast k, Vector2 direction) => Atan2(-direction.y, direction.x * k.m);

    private static float Smooth01(float t)
    {
        t = Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    // ---------- 진행 ----------
    private void Advance(Cast k, float now)
    {
        if (k.releasedAt < 0f)
        {
            // 준비: 다 차기 전에 단계가 바뀌었으면 끊긴 것이다. 다 찬 뒤라면 일제 사격이 시작되는 프레임까지 잠깐 기다린다.
            float waited = (now - k.begunAt) * 1000f - k.windupMs;
            bool stop = !gunShown || waited > 150f;
            if (!stop && attack.AttackPhase != AbilityState.Windup)
            {
                if (waited < -EarlyMargin) stop = true;
                else if (k.leftWindupAt < 0f) k.leftWindupAt = now;
                else if (now - k.leftWindupAt > ReleaseGrace) stop = true;
            }
            if (stop) End(k);
            return;
        }

        StarSpearVolley volley = k.volley;
        if (volley != null && (!volley.IsRunning || volley.FxToken != k.token)) volley = k.volley = null;
        if (volley != null) k.hub = volley.ShownAnchor;
        float sub = Max(0f, now - Time.fixedTime);   // 마지막 고정 단계 뒤 지난 시간
        RaycastMotor2D motor = player.Motor;

        int left = 0, previous = -1;
        float lastFired = -1f, firstFire = -1f;
        bool alive = false;
        for (int j = 0; j < MaxMains; j++)
        {
            Shot s = k.mains[j];
            if (s.id == 0) continue;
            Track(s);
            if (s.state == Held && volley == null)
            {
                // 일제 사격이 끝났는데(중단) 쏘지 않고 남은 추적탄은 그리지 않는다.
                s.state = Gone;
                s.spear = null;
                s.lockGroup = -1;
            }
            if (s.state == Held)
            {
                left++;
                alive = true;
                s.aiming = volley != null && volley.IsAiming(j);
                s.focus = volley != null ? Smooth01(volley.AimBlendOf(j)) : 0f;
                float angle = s.spear.VisualAngle * Deg2Rad;
                var pointing = new Vector2(Cos(angle), Sin(angle));
                s.angle = LocalAngle(k, pointing);
                if (s.aiming)
                {
                    s.fireAt = now + Max(0f, volley.TimeToLaunch(j) - sub);
                    Collider2D target = volley.AimTargetOf(j);
                    s.target = StarSpear.IsTrackable(target) ? target : null;
                    if (s.target != null) s.aimPoint = s.target.bounds.center;
                    else
                    {
                        // 표적 없이 겨눈다(마우스 조준 · 끝까지 적이 없음): 겨누는 쪽으로 지형에 닿는 곳까지
                        RaycastHit2D hit = motor != null ? motor.RaycastEnvironment(s.tip, pointing, AimReach) : default;
                        s.aimPoint = s.tip + pointing * (hit.collider != null ? hit.distance : AimReach);
                    }
                    if (firstFire < 0f || s.fireAt < firstFire) firstFire = s.fireAt;
                    if (!s.lockPlayed && s.fireAt - now <= LockLead)
                    {
                        s.lockPlayed = true;
                        LockTicks++;
                        rail.PlayLayerClip(Pick(rail.spearLockLayerClips, j), s.tip);
                    }
                    s.lockGroup = s.target != null ? LockFor(k, s.target, now) : -1;
                }
                else
                {
                    s.fireAt = -1f;
                    s.target = null;
                    s.lockPlayed = false;
                    s.lockGroup = previous;   // 아직 겨누지 않은 추적탄은 앞 추적탄과 같은 표적으로 센다
                }
            }
            else if (s.state == Flying || s.state == Burst)
            {
                if (s.firedAt > lastFired) lastFired = s.firedAt;
                if (s.state == Flying || (now - s.arrivedAt) * 1000f < ShotLife) alive = true;
            }
            if (s.state != Gone) previous = s.lockGroup;
        }
        if (volley != null && volley.SummonedCount < volley.SlotCount) left++;   // 아직 소환하지 않은 추적탄이 남았다
        if (left > 0) k.lastFireAt = -1f;
        else if (k.lastFireAt < 0f) k.lastFireAt = lastFired >= 0f ? lastFired : now;

        foreach (Shot s in k.minis)
        {
            if (s.id == 0) continue;
            Track(s);
            if (s.state == Held || s.state == Flying || (s.state == Burst && (now - s.arrivedAt) * 1000f < MiniLife)) alive = true;
        }

        UpdateLocks(k, now);
        UpdateStatic(k, now, firstFire);

        float since = (now - k.releasedAt) * 1000f;
        bool node = k.lastFireAt < 0f || (now - k.lastFireAt) * 1000f < 260f;
        if (!alive && !node && since >= 500f) End(k);
    }

    // 실제 탄을 따라간다. 폭발 없이 사라진 탄(풀 일괄 회수 · 일제 사격 중단)은 그림도 지운다.
    private static void Track(Shot s)
    {
        if (s.state != Held && s.state != Flying) return;
        StarSpear spear = s.spear;
        if (spear == null || spear.FxShot != s.id || !spear.gameObject.activeInHierarchy)
        {
            s.state = Gone;
            s.spear = null;
            s.lockGroup = -1;
            return;
        }
        FixedMotionBody.GetPresentationPose(spear.transform, out Vector3 at, out _);
        s.tip = at;
    }

    // ---------- 표적 고정 표시 ----------
    private static int LockFor(Cast k, Collider2D target, float now)
    {
        int free = -1;
        for (int n = 0; n < MaxLocks; n++)
        {
            Lock g = k.locks[n];
            if (g.used && g.target == target) return n;
            if (!g.used && free < 0) free = n;
        }
        if (free < 0) return -1;
        Lock made = k.locks[free];
        made.used = true;
        made.target = target;
        made.begunAt = now;
        made.goneAt = -1f;
        made.point = target.bounds.center;
        made.size = 1f;
        return free;
    }

    private static void UpdateLocks(Cast k, float now)
    {
        for (int n = 0; n < MaxLocks; n++)
        {
            Lock g = k.locks[n];
            if (!g.used) continue;
            if (StarSpear.IsTrackable(g.target))
            {
                Bounds bounds = g.target.bounds;
                g.point = bounds.center;
                // 시안의 꺾쇠(반폭 0.8칸)는 몸통 반폭이 0.8칸쯤인 더미에 맞춘 값이다: 표적 판정 상자의 좁은 쪽 반폭에 맞춘다.
                g.size = Clamp(Min(bounds.extents.x, bounds.extents.y), .4f, 1.2f) / .8f;
            }
            int members = 0;
            bool done = true;
            float last = -1f;
            foreach (Shot s in k.mains)
            {
                if (s.id == 0 || s.lockGroup != n || s.state == Gone) continue;
                members++;
                if (s.state != Burst) done = false;
                else if (s.arrivedAt > last) last = s.arrivedAt;
            }
            if (members > 0 && !done) g.goneAt = -1f;
            else if (g.goneAt < 0f) g.goneAt = members > 0 ? last : now;
            if (g.goneAt >= 0f && (now - g.goneAt) * 1000f >= 170f)
            {
                g.used = false;
                g.target = null;
                foreach (Shot s in k.mains) if (s.lockGroup == n) s.lockGroup = -1;
            }
        }
    }

    // 시안 spearLock: 표적을 조여드는 주황 꺾쇠와 추적탄 수만큼의 칸(걸린 만큼 켜진다). 덮어 그린다(가산 아님).
    private int DrawLocks(RailFxCanvas c, Cast k, float now)
    {
        int drawn = 0;
        const float w = .024f;
        c.Lighter = false;
        c.Neon = 0;
        c.RoundCap = false;
        for (int n = 0; n < MaxLocks; n++)
        {
            Lock g = k.locks[n];
            if (!g.used) continue;
            float since = (now - g.begunAt) * 1000f, gone = g.goneAt >= 0f ? Smooth(0f, 170f, (now - g.goneAt) * 1000f) : 0f;
            if (gone >= 1f) continue;
            int members = 0, locks = 0;
            float pulse = 0f;
            foreach (Shot s in k.mains)
            {
                if (s.id == 0 || s.lockGroup != n || s.state == Gone) continue;
                members++;
                float fire = s.state == Held ? s.fireAt : s.firedAt;
                if (s.state == Held && !s.aiming) continue;
                float a = (now - (fire - LockLead)) * 1000f;
                if (a < 0f) continue;
                locks++;
                pulse += Exp(-a / 55f);
            }
            if (members == 0) continue;
            float half = (Lerp(1.25f, .8f, Smooth(0f, 160f, since)) - .035f * locks + .07f * pulse) * g.size * (1f - .45f * gone);
            float arm = .26f * g.size * (1f - .3f * gone), alpha = Smooth(0f, 70f, since) * (1f - gone) * Min(1f, .55f + .45f * D);
            Vector2 p = Local(k, g.point);
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    // 모서리가 겹치거나 비지 않게 가로 토막이 모서리를 덮고 세로 토막은 그 안쪽에서 시작한다.
                    float x = p.x + sx * half, y = p.y + sy * half;
                    c.Line(x - sx * arm, y, x + sx * w * .5f, y, w, LockColor, alpha);
                    c.Line(x, y - sy * w * .5f, x, y - sy * arm, w, LockColor, alpha);
                }
            float py = p.y + half + .12f + .0175f;
            for (int q = 0; q < members; q++)
            {
                float x0 = p.x + (q - (members - 1) * .5f) * .15f - .05f;
                c.Line(x0, py, x0 + .1f, py, .035f, LockColor, alpha * (q < locks ? 1f : .3f));
            }
            drawn++;
        }
        return drawn;
    }

    // ---------- 소리: 대기 정전기 ----------
    // 방출 0.06초 뒤부터 반복하고(0.08초에 걸쳐 커진다), 첫 발사 0.12초 전부터 줄여 첫 발사에 맞춰 끊는다. 적이 없어 기다리는 동안은 이어진다.
    private void UpdateStatic(Cast k, float now, float firstFire)
    {
        if (k.loopStage >= 3) return;
        float dt = Time.deltaTime;
        if (k.loopStage == 0)
        {
            if (k.fired || k.volley == null)
            {
                k.loopStage = 3;
                return;
            }
            if (now - k.releasedAt < StaticDelay) return;
            k.loopStage = 3;
            if (rail.spearStaticLoopClip == null || rail.layerVolume <= 0f || SoundManager.Instance == null) return;
            k.loop = SoundManager.Instance.PlayLoop(rail.LayerSound(rail.spearStaticLoopClip), player.transform.position, player.transform);
            if (k.loop == null || !k.loop.IsValid)
            {
                k.loop = null;
                return;
            }
            AudioSource source = k.loop.GetSource();
            k.loopGain = source.volume;
            k.loopLevel = 0f;
            source.volume = 0f;
            k.loopStage = 1;
            StaticLoops++;
            return;
        }
        if (k.loop == null || !k.loop.IsValid)
        {
            k.loop = null;   // SoundManager가 먼저 멈췄다(전체 정지 등)
            k.loopStage = 3;
            return;
        }
        if (k.loopStage == 1)
        {
            k.loopLevel = Min(1f, k.loopLevel + dt / StaticRise);
            bool ending = k.fired || k.volley == null || (firstFire >= 0f && firstFire - now <= StaticFall);
            if (ending)
            {
                k.loopStage = 2;
                k.loopFall = k.loopLevel;
                k.loopFallTime = k.fired || k.volley == null ? .03f : Max(.02f, firstFire - now);
            }
        }
        else
        {
            k.loopLevel -= k.loopFall * dt / k.loopFallTime;
            if (k.loopLevel <= 0f)
            {
                StopStatic(k);
                return;
            }
        }
        k.loop.GetSource().volume = k.loopGain * k.loopLevel;
    }

    private static void StopStatic(Cast k)
    {
        if (k.loop != null && k.loop.IsValid) k.loop.Stop();
        k.loop = null;
        k.loopStage = 3;
    }

    // ---------- 그림: 바닥(시안 backLightA의 자동추적 발사 부분) ----------
    private void DrawGround(RailFxCanvas c, Cast k, float ms, float age, float now)
    {
        // 준비 · 방출: 달아오르는 코어가 몸 아래 바닥을 비추고 방출 순간 번쩍인다(준비 중에는 몸을 따라가고 방출 뒤에는 그 자리에 남는다).
        if (age < 500f && (age >= 0f || gunShown))
        {
            Vector2 p = Local(k, age >= 0f ? k.bodyPoint : gunWorld);
            float floor = LocalFloor(k, age >= 0f ? k.bodyFloor : floorWorld), u = UnitT(ms / k.windupMs);
            c.FloorBand(floor, p.x, p.y, 1.1f + .5f * u, Tint.Orange, u * .3f * L * (age > 0f ? Exp(-age / 150f) : 1f));
            if (age >= 0f) c.FloorBand(floor, p.x, p.y, 1.7f, Tint.Pale, Exp(-age / 55f) * .5f * L);
        }
        // 폭발: 푸른 섬광과 주황 잔광이 바닥에 드리우고, 폭발이 바닥에 닿았으면 그을음이 잠깐 남는다.
        foreach (Shot s in k.mains)
        {
            if (s.id == 0 || s.state != Burst) continue;
            float t = (now - s.arrivedAt) * 1000f;
            if (t >= ShotLife) continue;
            Vector2 p = Local(k, s.point);
            float floor = LocalFloor(k, s.burstFloor);
            c.FloorBand(floor, p.x, p.y, 1.9f, Tint.Blue, Exp(-t / 50f) * .42f * L);
            c.FloorBand(floor, p.x, p.y, 1.6f, Tint.Orange, Smooth(0f, 50f, t) * Exp(-t / 200f) * .42f * L);
            if (float.IsNaN(floor) || Abs(floor - p.y) >= s.radius) continue;
            // 시안은 다섯 발이 한 자리에 쌓여 0.5까지 짙어진다: 발마다 0.12씩 덮어 그리면 같은 짙기가 된다.
            float soot = Smooth(0f, 140f, t) * (1f - Smooth(1100f, 1600f, t)) * Min(1f, S + .2f);
            c.Lighter = false;
            c.Dot(Tint.Soot, p.x, floor + .05f, 1.7f, .16f, .12f * soot * Max(.3f, D));
            c.Dot(Tint.Soot, p.x + .2f, floor + .02f, .9f, .08f, .096f * soot);
            c.Lighter = true;
        }
        foreach (Shot s in k.minis)
        {
            if (s.id == 0 || s.state != Burst) continue;
            float t = (now - s.arrivedAt) * 1000f;
            if (t >= 400f) continue;
            Vector2 p = Local(k, s.point);
            c.FloorBand(LocalFloor(k, s.burstFloor), p.x, p.y, .8f, Tint.Rose, Exp(-t / 40f) * .2f * L);
        }
    }

    // ---------- 그림: 몸(시안의 dummy 층 → drawSpears → spears 연결점 순서) ----------
    private void DrawBody(RailFxCanvas c, Cast k, float ms, float age, float now)
    {
        TargetMarks(c, k, now);
        TargetArcs(c, k, now);
        Motes(c, k, (now - k.begunAt) * 1000f);
        if (age < 0f)
        {
            if (gunShown) Gather(c, k, ms);
            return;
        }
        int per = Max(1, rail.miniSpearCount);
        for (int j = 0; j < MaxMains; j++)
        {
            DrawMain(c, k, k.mains[j], ms, now);
            for (int q = 0; q < per && j * per + q < MaxMinis; q++) DrawMini(c, k, k.minis[j * per + q], ms, now);
        }
        Node(c, k, ms, age, now);
    }

    // 시안 motesOnly(inwardMotes): 둘레에서 몸 중심으로 모여드는 빛 알갱이(처음 12개, 0.08초 뒤 10개가 2.4칸 둘레에서 0.42초 동안 모여든다 — 0.3초에 끊긴다).
    private void Motes(RailFxCanvas c, Cast k, float clock)
    {
        if (clock < 0f || clock >= 300f) return;
        const float radius = 2.4f, life = 420f, len = radius / life * 40f + .1f;
        float power = 1f - Smooth(270f, 300f, clock);
        Vector2 at = Local(k, shown);
        c.Neon = 0;
        c.RoundCap = false;
        for (int n = 0; n < MoteBorn.Length; n++)
        {
            float u = (clock - MoteBorn[n]) / life;
            if (u <= 0f || u >= 1f) continue;
            float alpha = Smooth(0f, .2f, u) * (1f - Smooth(.8f, 1f, u)) * power, r = radius * (1f - u);
            for (int j = 0; j < MoteCount[n]; j++)
            {
                float a = TAU * H(71, MoteBorn[n], j), x = Cos(a), y = Sin(a);
                c.Streak(at.x + x * r, at.y + y * r, x * len, y * len, .04f, (j & 1) != 0 ? RoseEdge : BlueEdge, alpha);
            }
        }
    }

    // 시안 nodeC의 준비 부분: 레일 사이를 타고 오르는 아크, 푸르게 차오르는 코어와 위로 뻗는 전류, 몸 아래 바닥으로 튀는 접지 방전(뒤로 갈수록 잦다).
    private void Gather(RailFxCanvas c, Cast k, float ms)
    {
        float u = ms / k.windupMs, bucket = Floor(ms / 20f);
        Vector2 g = Local(k, gunWorld), at = Local(k, coreWorld);
        float floor = LocalFloor(k, floorWorld);
        c.Neon = 1;
        c.RoundCap = true;
        c.Save();
        c.Translate(g.x, g.y);
        c.Rotate(LocalAngle(k, gunAxis));
        float x = .45f + 1.25f * (ms % 90f / 90f);
        c.Arc(x, -.15f, x + .05f, .15f, 2700f + bucket, (.5f + .5f * u) * L * D, .014f);
        c.Dot(Tint.Blue, x, 0f, .22f, .2f, .45f * u * L);
        c.Restore();
        c.Dot(Tint.Blue, at.x, at.y, .3f + .35f * u, .3f + .35f * u, u * .55f * L);
        c.Dot(Tint.Hot, at.x, at.y, .08f + .14f * u, .08f + .14f * u, u * .9f * L);
        for (int j = 0; j < 3; j++)
        {
            if (H(bucket, j, 91) > .25f + .65f * u) continue;
            float a = -PI / 2f + (H(bucket, j, 92) - .5f) * 2.2f, len = .7f + 1.7f * u * H(bucket, j, 93);
            c.Arc(at.x, at.y, at.x + Cos(a) * len, at.y + Sin(a) * len, bucket * 17f + j, u * L * D, .018f);
        }
        float drop = floor - at.y;
        if (drop > .1f && drop < 1.8f && H(bucket, 5, 90) < .15f + .5f * u)
        {
            float gx = at.x + (H(bucket, 6, 90) - .5f) * 1.6f;
            c.Arc(at.x, at.y, gx, floor, bucket * 21f + 3f, u * .9f * L * D, .016f);
            c.Dot(Tint.Hot, gx, floor - .02f, .16f, .06f, u * .7f * L);
        }
    }

    // 시안 nodeC의 방출 뒤 부분: 코어에서 발사점으로 치는 번개, 발사점의 전류 마디, 추적탄을 붙드는 전류, 표적 쪽으로 튀는 짧은 방전.
    private void Node(RailFxCanvas c, Cast k, float ms, float age, float now)
    {
        Vector2 from = Local(k, k.corePoint), hub = Local(k, k.hub);
        c.Neon = 1;
        c.RoundCap = true;
        if (age < 90f)
        {
            float b = Floor(age / 22f), a = (age < 40f ? 1f : 1f - (age - 40f) / 50f) * L;
            c.Arc(from.x, from.y, hub.x, hub.y, 2750f + b, a, .034f);
            c.Arc(from.x, from.y, hub.x, hub.y, 2760f + b, a * .7f, .018f);
            c.Dot(Tint.Hot, from.x, from.y, .45f, .45f, a * .8f);
            c.Dot(Tint.Hot, hub.x, hub.y, .55f, .55f, a * .9f);
        }
        if (age < 260f)
        {
            float f = Pow(1f - age / 260f, 2f);
            c.Line(from.x, from.y, hub.x, hub.y, .05f, BlueAura, f * .5f * L);
            c.Line(from.x, from.y, hub.x, hub.y, .014f, BlueLight, f * .6f * L);
        }
        if (age < 420f)
            c.Sparks(Emitter.Sparks(2771f, 8f, from.x, from.y, -PI / 2f, 2.2f, 4f, 12f, 160f, 380f, 3f, 24f, 8f, .022f, LocalFloor(k, k.bodyFloor), 12f), age, N, L);
        if (age < 160f)
        {
            float u = age / 160f;
            c.ShockRing(hub.x, hub.y, .15f + .7f * Ease(u), Pow(1f - u, 1.4f) * D);
        }

        int left = 0;
        float pulse = 0f;
        foreach (Shot s in k.mains)
        {
            if (s.id == 0) continue;
            if (s.state == Held) left++;
            else if (s.state == Flying || s.state == Burst) pulse += Exp(-(now - s.firedAt) * 1000f / 60f);
        }
        float on = Smooth(20f, 90f, age) * (k.lastFireAt < 0f ? 1f : 1f - Smooth(40f, 260f, (now - k.lastFireAt) * 1000f));
        if (on <= 0f) return;
        float size = .27f + .08f * left, bucket = Floor(ms / 36f);
        c.Dot(Tint.Blue, hub.x, hub.y, size * 3.2f, size * 3.2f, .5f * on * L);
        c.Dot(Tint.Pale, hub.x, hub.y, size * 1.5f, size * 1.5f, Min(1f, .6f + .4f * pulse) * on * L);
        c.Dot(Tint.Hot, hub.x, hub.y, size * .7f, size * .7f, on * L);
        for (int j = 0; j < 3; j++)
        {
            float a = TAU * H(bucket, j, 94), len = size * (1.6f + 1.8f * H(bucket, j, 95));
            c.Arc(hub.x, hub.y, hub.x + Cos(a) * len, hub.y + Sin(a) * len, bucket * 13f + j, .9f * on * L * D, .016f);
        }
        foreach (Shot s in k.mains)
        {
            if (s.id == 0 || s.state == Gone) continue;
            if (s.state != Held)
            {
                // 발사 순간: 붙들던 전류가 굵게 한 번 치며 끊긴다
                float t = (now - s.firedAt) * 1000f;
                if (t < 44f)
                {
                    Vector2 o = Local(k, s.origin);
                    c.Arc(hub.x, hub.y, o.x, o.y, 2800f + s.j * 5f + Floor(t / 22f), (1f - t / 44f) * L, .026f);
                }
                continue;
            }
            float focus = s.focus;
            if (age > 70f && H(bucket, s.j, 96) < .7f + .3f * focus)
                c.Arc(hub.x, hub.y, s.drawn.x, s.drawn.y, bucket * 7f + s.j, (.6f + .4f * focus) * on * L * D, .018f + .01f * focus);
            if (focus <= .05f || !s.aiming) continue;
            Vector2 aim = Local(k, s.aimPoint);
            float dx = aim.x - s.drawn.x, dy = aim.y - s.drawn.y;
            for (int q = 0; q < 3; q++)
            {
                if (H(bucket, s.j, q, 97) > .55f) continue;
                float f0 = .18f + .7f * H(bucket, s.j, q, 98), f1 = Min(.97f, f0 + .05f + .06f * H(bucket, s.j, q, 99));
                c.Arc(s.drawn.x + dx * f0, s.drawn.y + dy * f0, s.drawn.x + dx * f1, s.drawn.y + dy * f1, bucket * 11f + s.j * 3f + q, focus * .7f * L * D, .012f);
            }
        }
    }

    // ---------- 그림: 추적탄 ----------
    // 시안 lance(원본 창): 넓은 빛 위에 흰 창날과 두 날개(번짐 없는 원본 그리기).
    private static void Lance(RailFxCanvas c, float scale, float power, float locked, bool mini = false)
    {
        uint light = mini ? RoseLight : BlueLight, edge = mini ? RoseEdge : BlueEdge, aura = mini ? RoseAura : BlueAura;
        c.Save();
        c.Scale(scale, scale);
        c.Glow(-.04f, 0f, 1.84f, .53f, aura, .87f * power);
        c.Glow(.28f, 0f, 1.35f, .19f, edge, .82f * power);
        poly[0] = -1.24f; poly[1] = 0f; poly[2] = -.32f; poly[3] = -.082f; poly[4] = .75f; poly[5] = -.04f;
        poly[6] = 1.49f; poly[7] = 0f; poly[8] = .75f; poly[9] = .04f; poly[10] = -.32f; poly[11] = .082f;
        c.Polygon(light, power, poly);
        for (int side = -1; side <= 1; side += 2)
        {
            float h = side * (.25f - .09f * locked);
            poly[0] = -1.26f; poly[1] = h; poly[2] = -.69f; poly[3] = h * 1.12f; poly[4] = .37f; poly[5] = h * .52f;
            poly[6] = 1.15f; poly[7] = 0f; poly[8] = -.4f; poly[9] = h * .43f;
            c.Polygon(edge, power, new System.ReadOnlySpan<float>(poly, 0, 10));
            c.Streak(-1.36f, h, .7f, h * .1f, .026f, light, power);
            c.Streak(-1.84f, h * .53f, .81f, 0f, .028f, edge, power * .72f);
            poly[0] = -.4f; poly[1] = 0f; poly[2] = -.35f; poly[3] = h * 1.75f; poly[4] = -.295f; poly[5] = 0f;
            c.Polygon(light, power, new System.ReadOnlySpan<float>(poly, 0, 6));
        }
        c.Glow(-.34f, 0f, .46f, .46f, light, power);
        c.Restore();
    }

    // 시안 plasma(전류 탄체): 원본 창에 넓은 역광과 흰 중심, 몸을 감고 도는 전류 두 가닥.
    private static void Plasma(RailFxCanvas c, float scale, float power, float locked, float ms, int j)
    {
        if (power <= .002f || scale <= .01f) return;
        float k = 1.16f * scale, bucket = Floor(ms / 40f), fl = .85f + .15f * Sin(ms * .07f + j * 2f);
        c.Neon = 0;
        c.RoundCap = false;
        c.Glow(-.1f * k, 0f, 2.7f * k, .9f * k, BlueAura, .5f * power * fl);
        Lance(c, k, power, locked);
        c.RoundCap = true;
        c.Streak(-1.05f * k, 0f, 2.3f * k, 0f, .06f * k, White, power);
        c.Neon = 1;
        for (int side = -1; side <= 1; side += 2)
            c.Arc(-1.3f * k, side * .05f * k, 1.45f * k, -side * .04f * k, bucket * 43f + j * 7f + (side > 0 ? 1f : 0f), .85f * power, .013f);
        c.Neon = 0;
        c.Glow(1.3f * k, 0f, .3f * k, .3f * k, White, power * fl);
        c.Neon = 1;
    }

    // 시안 crawl: 추적탄 몸을 타는 작은 방전
    private static void Crawl(RailFxCanvas c, int j, float ms, float scale, float show)
    {
        float bucket = Floor(ms / 40f), k = 1.16f * scale * show;
        if (k <= .05f || H(bucket, j, 151) > .6f) return;
        float x = (-1f + 1.6f * H(bucket, j, 152)) * k, side = H(bucket, j, 153) < .5f ? -1f : 1f;
        c.Neon = 1;
        c.RoundCap = true;
        c.Arc(x, 0f, x + .35f * k, side * .26f * k, bucket * 41f + j, .7f * show, .011f);
    }

    // 본 추적탄 한 발: 대기(heldC) → 비행(flight) → 궤적(shotC) · 폭발(burstC)
    private void DrawMain(RailFxCanvas c, Cast k, Shot s, float ms, float now)
    {
        if (s.id == 0 || s.state == Gone) return;
        if (s.state == Held)
        {
            // 시안처럼 발사점에서 제자리로 0.165초에 걸쳐 나온다(실제 탄의 자리 = 판정 자리는 처음부터 제자리다).
            float emerge = Smooth(0f, 165f, (now - s.heldAt) * 1000f);
            Vector2 hub = Local(k, k.hub), real = Local(k, s.tip);
            s.drawn = new Vector2(Lerp(hub.x, real.x, emerge), Lerp(hub.y, real.y, emerge));
            c.Save();
            c.Translate(s.drawn.x, s.drawn.y);
            c.Rotate(s.angle);
            Plasma(c, HeldScale * emerge, emerge, s.focus, ms, s.j);
            Crawl(c, s.j, ms, HeldScale, emerge);
            c.Restore();
            return;
        }
        bool flying = s.state == Flying;
        float t = (now - s.firedAt) * 1000f, since = flying ? -1f : (now - s.arrivedAt) * 1000f;
        if (!flying && since >= ShotLife) return;
        Vector2 o = Local(k, s.origin), e = Local(k, flying ? s.tip : s.point);
        float theta0 = LocalAngle(k, s.direction), len = (e - o).magnitude, theta = len > .01f ? Atan2(e.y - o.y, e.x - o.x) : theta0;
        float tail = flying ? 0f : Smooth(0f, 146f, since);
        if (tail < 1f)
        {
            // 시안 flight: 굵은 빛줄기(폭발 뒤에는 꼬리부터 걷힌다)와 쏜 자리의 섬광, 날아가는 전류 탄체
            float width = 1f - .86f * tail, fade = (1f - tail) * (1f - tail), x = tail * len, dist = (1f - tail) * len;
            c.Save();
            c.Translate(o.x, o.y);
            c.Rotate(theta);
            c.Neon = 0;
            c.RoundCap = false;
            c.Streak(x, 0f, dist, 0f, width * .62f, BlueAura, .35f * fade);
            c.Streak(x, 0f, dist, 0f, width * .25f, BlueEdge, .82f * fade);
            c.Streak(x, 0f, dist, 0f, width * .105f, BlueLight, fade);
            c.Streak(x, 0f, dist, 0f, width * .04f, White, fade);
            c.Glow(0f, 0f, 1.3f, .6f, BlueEdge, 1f - Clamp01(t / 116f));
            if (flying)
            {
                c.Translate(len, 0f);
                Plasma(c, 1f, 1f, 1f, ms, s.j);
                Crawl(c, s.j, ms, 1f, 1f);
            }
            c.Restore();
        }
        Trail(c, k, s, ms, t, since, o, theta0, theta, len);
        if (!flying) BurstC(c, k, s, since);
    }

    // 사격실 skills.js의 소형 lance · spearBurst. 소환 중에는 분홍 레일이 닫히고 발사 후에는 88ms 동안 꼬리부터 사라진다.
    private const float MiniScale = .46f;

    private static void MiniBurst(RailFxCanvas c, float age, float radius, Vector2 point, float theta)
    {
        if (age < 0f || age >= 158f) return;
        float u = age / 158f, fade = (1f - u) * (1f - u), r = radius * Ease(u), w = radius * .68f;
        c.Save();
        c.Translate(point.x, point.y);
        c.Glow(0f, 0f, r * .95f, r * .95f, RoseAura, fade * .78f);
        c.Glow(0f, 0f, radius * .56f, radius * .3f, 0xffb067, fade * .89f);
        c.Ring(0f, 0f, r, .115f - .109f * u, RoseEdge, fade * .63f);
        c.Ring(0f, 0f, r * .94f, .028f, RoseLight, fade * .8f);
        c.Rotate(theta);
        c.Polygon(RoseLight, fade, stackalloc float[] { -w, 0f, 0f, -.075f, w, 0f, 0f, .075f });
        c.Polygon(Flare, fade, stackalloc float[] { 0f, -w * .82f, .04f, 0f, 0f, w * .82f, -.04f, 0f });
        for (int sign = -1; sign <= 1; sign += 2)
            for (int j = 0; j < 2; j++)
            {
                float a = sign * (j == 0 ? .35f : .92f), x = Cos(a), y = Sin(a);
                c.Streak(x * r * .73f, y * r * .73f, x * w * .29f, y * w * .29f, .033f, 0xffba68, fade * .93f);
            }
        c.Restore();
    }

    // 실제 소형 탄이 알려 주는 대기·비행·폭발 위치와 시각을 쓴다.
    private void DrawMini(RailFxCanvas c, Cast k, Shot s, float ms, float now)
    {
        if (s.id == 0 || s.state == Gone) return;
        c.Neon = 0;
        c.RoundCap = false;
        if (s.state == Held)
        {
            if (s.spear == null) return;
            Vector2 at = Local(k, s.tip);
            float age = now - s.heldAt;
            float show = Ease(age / .052f), focus = Smooth(0f, Max(.01f, rail.echoInterval * s.i), age);
            c.Save();
            c.Translate(at.x, at.y);
            c.Rotate(LocalAngle(k, Quaternion.Euler(0f, 0f, s.spear.VisualAngle) * Vector3.right));
            if (focus > .14f)
            {
                c.Streak(.75f * MiniScale, 0f, 1.25f * MiniScale * focus, 0f, .022f, RoseEdge, focus);
                Coils(c, .41f * MiniScale, 0f, focus, .46f, RoseAura, RoseEdge, RoseLight);
            }
            Lance(c, MiniScale * show, show, focus, true);
            c.Restore();
            return;
        }
        bool flying = s.state == Flying;
        float t = (now - s.firedAt) * 1000f, since = flying ? -1f : (now - s.arrivedAt) * 1000f;
        if (!flying && since >= MiniLife) return;
        Vector2 o = Local(k, s.origin), e = Local(k, flying ? s.tip : s.point);
        float theta0 = LocalAngle(k, s.direction), len = (e - o).magnitude, theta = len > .01f ? Atan2(e.y - o.y, e.x - o.x) : theta0;
        float tail = flying ? 0f : Smooth(0f, 88f, since);
        if (tail < 1f)
        {
            float width = MiniScale * (1f - .86f * tail), fade = (1f - tail) * (1f - tail);
            float x = tail * len, length = len - x;
            c.Save();
            c.Translate(o.x, o.y);
            c.Rotate(theta);
            c.Streak(x, 0f, length, 0f, width * .53f, RoseAura, .35f * fade);
            c.Streak(x, 0f, length, 0f, width * .2f, RoseEdge, .82f * fade);
            c.Streak(x, 0f, length, 0f, width * .085f, RoseLight, fade);
            c.Glow(0f, 0f, 1.12f * MiniScale, .52f * MiniScale, RoseEdge, 1f - UnitT(t / 116f));
            if (flying)
            {
                c.Translate(len, 0f);
                Lance(c, MiniScale, 1f, 1f, true);
            }
            c.Restore();
        }
        MiniBurst(c, since, s.radius, e, theta0);
        Trail(c, k, s, ms, t, since, o, theta0, theta, len);
        if (flying) return;
        // 시안 spearBlast의 소형 부분
        float seed = 900f + s.j * 41f + s.i * 7f, floor = LocalFloor(k, s.burstFloor);
        c.Neon = 1;
        c.RoundCap = true;
        if (since < 50f) c.Dot(Tint.Hot, e.x, e.y, .35f, .35f, Pow(1f - since / 50f, 2f) * .45f * L);
        c.Sparks(Emitter.Sparks(seed, 6f, e.x, e.y, -PI / 2f, TAU, 3f, 10f, 160f, 360f, 3.5f, 24f, 8f, .02f, floor, 11f), since, N, L * .8f);
        c.Smokes(Emitter.Smoke(seed + 1f, 2f, e.x, e.y, -PI / 2f, TAU, 1f, 2f, 500f, 800f, 6f, 1.2f, .15f, .6f, .22f * S, SmokeLit), since - 60f, 1f);
    }

    // 시안 spearTrail + shotC: 발사 순간의 꽁무니 섬광 · 압력 고리 · 불꽃 · 연기, 창끝 앞의 활 모양 충격파와 압력파 꼬리,
    // 창끝 뒤의 아지랑이, 식어 가는 열선, 궤적 위로 오르는 연기, 궤적을 타는 방전. t = 발사부터(ms), since = 폭발부터(ms, 비행 중에는 음수).
    // 쏜 자리의 그림은 쏜 방향(theta0)에, 궤적의 그림은 쏜 자리에서 지금 탄(폭발 뒤에는 폭발 자리)까지의 방향(theta)에 맞춘다.
    private void Trail(RailFxCanvas c, Cast k, Shot s, float ms, float t, float since, Vector2 o, float theta0, float theta, float len)
    {
        if (t < 0f) return;
        bool flying = since < 0f, mini = s.i > 0;
        float sc = mini ? MiniScale : 1f;
        c.Neon = 1;
        c.RoundCap = true;
        if (!mini && t < 760f)
        {
            c.Save();
            c.Translate(o.x, o.y);
            c.Rotate(theta0);
            if (t < 85f)
            {
                c.Dot(Tint.Hot, -.35f, 0f, .8f, .4f, Pow(1f - t / 85f, 2f) * .85f * L);
                c.Dot(Tint.Orange, -.5f, 0f, 1.1f, .5f, (1f - t / 85f) * .3f * L);
            }
            if (t < 130f)
            {
                float u = t / 130f;
                c.ShockRing(.25f + .9f * Ease(u), 0f, .2f + .6f * Ease(u), Pow(1f - u, 1.4f) * D, .3f);
            }
            c.Rotate(-theta0);   // 불꽃 · 연기는 중력을 받는다(세상 축)
            c.Sparks(Emitter.Sparks(1950f + s.j, 6f, 0f, 0f, theta0 + PI, .6f, 5f, 14f, 160f, 360f, 3f, 22f, 8f, .022f, LocalFloor(k, s.originFloor) - o.y, 12f),
                t, N, L * .8f);
            if (S > 0f)
                c.Smokes(Emitter.Smoke(1960f + s.j, 2f, 0f, 0f, theta0 + PI, .5f, 2.5f, 5f, 380f, 680f, 6f, .9f, .14f, .6f, .2f * S, SmokeLit, 20f), t - 10f, 1f);
            c.Restore();
        }
        c.Save();
        c.Translate(o.x, o.y);
        c.Rotate(theta);
        if (flying || since < 40f)
        {
            float a = (flying ? 1f : 1f - since / 40f) * D * L;
            c.Ring(len + .35f * sc, 0f, .32f * sc, .014f, 0xe9f1ff, a * .5f, .55f, -1.2f, 1.2f);
            for (int side = -1; side <= 1; side += 2)
            {
                c.Line(len - .1f * sc, side * .06f * sc, len - 2.2f * sc, side * .42f * sc, .013f, 0xe3edff, a * .42f);
                c.Line(len - .4f * sc, side * .12f * sc, len - 3.4f * sc, side * .75f * sc, .01f, BlueEdge, a * .16f);
            }
        }
        if (mini)
        {
            c.Restore();
            return;
        }
        if ((flying || since < 200f) && len > .2f)
        {
            float x0 = Max(0f, len - 2.5f), a = (flying ? 1f : 1f - since / 200f) * Smooth(0f, 20f, t) * Z, u = flying ? 0f : UnitT(since / 200f);
            for (int side = -1; side <= 1; side += 2)
                c.HazeBits(x0, len - x0, side * (.1f + .18f * Ease(u)), .05f, .018f + .02f * u, 4.2f, t * .02f + side, a * .55f, 0xdce9ff, .011f,
                    1900f + s.j * 7f + (side > 0 ? 1f : 0f), .55f);
        }
        if (t < 300f) HeatLine(c, len, .26f * (1f - Smooth(60f, 300f, t)) * Smooth(20f, 80f, t) * L);
        if (t >= 200f && t < 560f) c.Line(0f, 0f, len, 0f, .014f, EMBER, .22f * Smooth(200f, 300f, t) * (1f - Smooth(300f, 560f, t)) * L);
        if (S > 0f && !flying && since < 900f)
            for (int q = 0; q < 3; q++)
            {
                c.Save();
                c.Translate(len * (.25f + .25f * q), 0f);
                c.Rotate(-theta);
                c.Smokes(Emitter.Smoke(1970f + s.j * 3f + q, 1f, 0f, 0f, -PI / 2f, .8f, .3f, .8f, 450f, 800f, 4f, .9f, .2f, .6f, .12f * S, SmokeLit),
                    since - 20f - 30f * q, 1f);
                c.Restore();
            }
        // 시안 shotC: 궤적을 타는 방전(창끝 뒤 3칸 안에서 옆으로 튄다)
        if (flying || since <= 170f)
        {
            float bucket = Floor(ms / 24f), a = (flying ? 1f : 1f - since / 170f) * L * D;
            for (int q = 0; q < 3; q++)
            {
                if (H(bucket, s.j, q, 101) > .6f) continue;
                float x = Max(0f, len - 3f * H(bucket, s.j, q, 102)), side = H(bucket, s.j, q, 103) < .5f ? -1f : 1f, reach = .25f + .45f * H(bucket, s.j, q, 104);
                c.Arc(x, 0f, x - .15f, side * reach, bucket * 19f + s.j * 5f + q, a * .8f, .012f);
            }
        }
        c.Restore();
    }

    // 시안의 열선(투명 → 주황 → 암적 그라디언트 선): 앞 절반은 주황이 차오르고 뒤 절반은 암적으로 식는다(토막마다 색을 섞어 잇는다).
    private static void HeatLine(RailFxCanvas c, float reach, float a)
    {
        if (!(a > .003f) || reach <= .02f) return;
        const float w = .02f;
        const int cuts = 4;
        bool cap = c.RoundCap;
        c.RoundCap = false;
        float half = reach * .5f;
        for (int n = 0; n < cuts; n++)
        {
            float f0 = (float)n / cuts, f1 = (n + 1f) / cuts;
            c.Line(half * f0, 0f, half * f1, 0f, w, ORANGE, a * (f0 + f1) * .5f);
            c.Line(half + half * f0, 0f, half + half * f1, 0f, w, Blend(ORANGE, EMBER, (f0 + f1) * .5f), a);
        }
        c.RoundCap = cap;
    }

    private static uint Blend(uint a, uint b, float t)
    {
        uint r = (uint)Lerp((a >> 16) & 255, (b >> 16) & 255, t), g = (uint)Lerp((a >> 8) & 255, (b >> 8) & 255, t), u = (uint)Lerp(a & 255, b & 255, t);
        return (r << 16) | (g << 8) | u;
    }

    // ---------- 그림: 폭발 ----------
    // 시안 burstC: 폭발 반경 고리(burst 'emp') + 불꽃 · 연기(spearBlast — 압력파 고리 · 화구 · 금속 조각은 뺀다) + 먼지 + 바닥을 타는 방전.
    private void BurstC(RailFxCanvas c, Cast k, Shot s, float age)
    {
        if (age < 0f) return;
        Vector2 p = Local(k, s.point);
        float R = s.radius, floor = LocalFloor(k, s.burstFloor), d = floor - p.y;
        bool touch = !float.IsNaN(d) && Abs(d) < R;
        float hw = touch ? Sqrt(R * R - d * d) : 0f;
        // 바닥이 같은 높이로 이어진 거리(연출 좌표의 -x · +x쪽). 닿는 폭을 넘지 않는다.
        float minus = Min(hw, k.m > 0f ? s.roomLeft : s.roomRight), plus = Min(hw, k.m > 0f ? s.roomRight : s.roomLeft);
        bool wide = touch && minus + plus >= 1.5f * hw;

        Vector2 flown = s.point - s.origin;
        float theta = LocalAngle(k, flown.sqrMagnitude > 1e-6f ? flown : s.direction);
        BurstRing(c, s, age, p, R, theta, floor, touch, wide, hw, minus, plus);
        Blast(c, s, age, p, R, floor, minus, plus);

        if (!touch) return;
        // 시안 edgeDust: 고리가 바닥에 닿는 두 자리에서 먼지가 인다(그 자리까지 바닥이 이어질 때만)
        if (S > 0f && age >= RingOut - 20f && age <= RingOut + 1000f)
            for (int side = -1; side <= 1; side += 2)
            {
                if ((side < 0 ? minus : plus) < hw - .05f) continue;
                Emitter dust = Emitter.Smoke(2600f + s.j * 5f + (side > 0 ? 1f : 0f), 2f, p.x + side * hw, floor - .06f, side > 0 ? -.5f : PI + .5f, .5f,
                    2f, 5f, 420f, 760f, 6f, .5f, .14f, .6f, .2f * S, SmokeLit, 30f, .2f);
                c.Smokes(dust, age - RingOut + 20f, 1f);
            }
        if (age >= 300f) return;
        // 바닥을 타고 퍼지는 방전(바닥이 이어진 곳 안에서만)
        float bucket = Floor(age / 30f), a = (1f - age / 300f) * L * D;
        c.Neon = 1;
        c.RoundCap = true;
        for (int q = 0; q < 4; q++)
        {
            float x0 = p.x + (H(s.j, bucket, q, 111) * 2f - 1f) * hw * .9f;
            if (x0 < p.x - minus || x0 > p.x + plus) continue;
            float x1 = Clamp(x0 + (H(s.j, bucket, q, 112) - .5f) * 1.6f, p.x - minus, p.x + plus);
            c.Arc(x0, floor - .02f, x1, floor - .03f - .12f * H(s.j, bucket, q, 113), bucket * 23f + s.j * 3f + q, a, .014f);
        }
        if (age < 90f)
            c.Arc(p.x, p.y, Clamp(p.x + (H(s.j, bucket, 114) - .5f) * 1.4f, p.x - minus, p.x + plus), floor, 2900f + s.j * 3f + bucket, (1f - age / 90f) * L, .022f);
    }

    // 시안 burst(tone 'emp'): 0~0.09초 굵은 고리가 반경 끝까지 빠르게 밀려 나가고 0.34초 동안 반경 끝에 선 채로 옅어진다(안쪽은 옅은 빛으로 채운다).
    // 고리가 멎는 순간 가장자리 밖으로 짧은 불티가 튀고, 고리와 중심에서 방전이 인다. 폭발이 바닥에 닿으면 닿는 폭만큼 바닥선이 빛난다.
    private static void BurstRing(RailFxCanvas c, Shot s, float age, Vector2 p, float R, float theta, float floor, bool touch, bool wide, float hw,
        float minus, float plus)
    {
        if (age >= RingOut + RingHold + 120f) return;
        float grow = Ease(age / RingOut), r = R * grow, hold = UnitT((age - RingOut) / RingHold), a = age < RingOut ? 1f : Pow(1f - hold, 1.6f);
        c.Save();
        // 고리와 빛은 바닥 위에서만 보인다(바닥이 닿는 폭만큼 넓게 이어질 때). 닿는 폭은 바닥선으로 보여 준다.
        if (wide) c.Clip(0f, -1f, floor + .03f);
        c.Translate(p.x, p.y);
        c.Neon = 0;
        c.RoundCap = true;
        c.Glow(0f, 0f, R * .62f, R * .62f, White, Pow(1f - UnitT(age / 80f), 2f) * .9f);
        c.Glow(0f, 0f, R * 1.08f, R * 1.08f, BlueAura, .6f * Pow(1f - UnitT(age / 260f), 1.5f));
        if (r > .05f)
        {
            // 안쪽을 채우는 옅은 빛: 반지름 0.35r에서 0, 0.87r에서 0.141, 끝에서 0.416(시안의 방사형 그라디언트)을 고리 띠로 나눠 칠한다.
            float fill = a * .42f;
            for (int n = 0; n < 6; n++)
            {
                float f = (n + .5f) / 6f;
                c.Ring(0f, 0f, r * (.35f + .52f * f), r * .52f / 6f, BlueEdge, fill * .141f * f);
            }
            for (int n = 0; n < 4; n++)
            {
                float f = (n + .5f) / 4f;
                c.Ring(0f, 0f, r * (.87f + .13f * f), r * .13f / 4f, BlueEdge, fill * Lerp(.141f, .416f, f));
            }
            c.Ring(0f, 0f, r, .34f - .2f * grow, BlueAura, a * .5f);
            c.Ring(0f, 0f, r, .13f - .06f * grow, BlueEdge, a * .95f);
            c.Ring(0f, 0f, r, .04f, White, a);
        }
        // 가장자리 밖으로 튀는 짧은 불티
        if (age >= RingOut - 10f)
        {
            float fade = 1f - UnitT((age - RingOut) / 200f), reach = .4f + .6f * UnitT((age - RingOut + 10f) / 70f);
            for (int j = 0; j < 18; j++)
            {
                float ang = TAU * (j + H(s.j, j, 71)) / 18f, len = (.18f + .4f * H(s.j, j, 72)) * reach, x = Cos(ang), y = Sin(ang);
                c.Streak(x * (R + .04f), y * (R + .04f), x * len, y * len, .03f, j % 3 != 0 ? BlueLight : Flare, fade * .9f);
            }
        }
        // 진행 방향과 그 수직으로 뻗는 섬광(원본 폭발의 십자)
        c.Save();
        c.Rotate(theta);
        float fl = Pow(1f - UnitT(age / 230f), 2f), w = R * .9f;
        for (int sign = -1; sign <= 1; sign += 2)
        {
            poly[0] = 0f; poly[1] = -.085f; poly[2] = sign * w; poly[3] = 0f; poly[4] = 0f; poly[5] = .085f;
            c.Polygon(BlueLight, fl, new System.ReadOnlySpan<float>(poly, 0, 6));
            poly[0] = -.045f; poly[1] = 0f; poly[2] = 0f; poly[3] = sign * w * .8f; poly[4] = .045f; poly[5] = 0f;
            c.Polygon(Flare, fl, new System.ReadOnlySpan<float>(poly, 0, 6));
        }
        c.Restore();
        // 고리를 타는 방전과 중심에서 뻗는 방전
        if (age < RingOut + 200f)
        {
            float bucket = Floor(age / 28f), ea = age < RingOut ? 1f : 1f - (age - RingOut) / 200f;
            c.Neon = 1;
            for (int j = 0; j < 7; j++)
            {
                if (H(s.j, bucket, j, 121) > .7f) continue;
                float from = TAU * H(s.j, bucket, j, 122), to = from + .2f + .25f * H(s.j, bucket, j, 123);
                c.Arc(Cos(from) * r, Sin(from) * r, Cos(to) * r, Sin(to) * r, bucket * 29f + s.j * 7f + j, ea * .9f, .016f);
            }
            if (age < 110f)
                for (int j = 0; j < 3; j++)
                {
                    float ang = TAU * H(s.j, bucket, j, 124);
                    c.Arc(0f, 0f, Cos(ang) * r * .9f, Sin(ang) * r * .9f, bucket * 31f + s.j * 11f + j, (1f - age / 110f) * .8f, .018f);
                }
            c.Neon = 0;
        }
        c.Restore();
        // 바닥: 폭발이 닿는 폭(바닥이 이어진 곳까지). 고리의 끝이 바닥에 닿는 자리에는 짧은 눈금이 선다.
        if (!touch) return;
        float reachNow = hw * grow, x0 = p.x - Min(reachNow, minus), x1 = p.x + Min(reachNow, plus), fa = age < RingOut ? 1f : Pow(1f - hold, 1.2f);
        if (x1 - x0 < .05f) return;
        c.Neon = 0;
        c.RoundCap = true;
        c.Streak(x0, floor, x1 - x0, 0f, .2f, BlueAura, fa * .45f);
        c.Streak(x0, floor, x1 - x0, 0f, .07f, BlueEdge, fa * .9f);
        c.Streak(x0, floor, x1 - x0, 0f, .025f, White, fa);
        for (int side = -1; side <= 1; side += 2)
        {
            if ((side < 0 ? minus : plus) < reachNow - .01f) continue;
            float x = p.x + side * reachNow;
            c.Glow(x, floor, .45f, .22f, BlueLight, fa * .9f);
            c.Streak(x, floor, 0f, -.42f, .035f, BlueLight, fa * .9f);
        }
    }

    // 시안 spearBlast(본 추적탄 — 압력파 고리 · 화구 · 금속 조각은 안 C가 자기 고리로 대신한다): 섬광, 바닥을 훑는 먼지, 반경 밖으로 튀는 불꽃,
    // 위로 떠오르는 연기, 바닥에 떨어져 잠시 남는 불씨.
    private static void Blast(RailFxCanvas c, Shot s, float age, Vector2 p, float R, float floor, float minus, float plus)
    {
        float seed = 900f + s.j * 41f + s.i * 7f;
        bool hasFloor = !float.IsNaN(floor);
        c.Neon = 1;
        c.RoundCap = true;
        if (age < 70f) c.Dot(Tint.Hot, p.x, p.y, .85f, .85f, Pow(1f - age / 70f, 2f) * .5f * L);
        if (S > 0f && age < 1050f && hasFloor && p.y + R >= floor - .1f)
            for (int side = 0; side < 2; side++)
            {
                if ((side == 0 ? plus : minus) < FloorStep) continue;   // 그쪽으로 바닥이 이어질 때만 훑고 나간다
                c.Smokes(Emitter.Smoke(seed + 11f + side, 3f, p.x, floor - .07f, side == 0 ? 0f : PI, .3f, 4f, 10f, 500f, 950f, 5f, .3f, .2f, .9f, .14f * S,
                    SmokeLit, 50f, .5f), age - 40f, 1f);
            }
        Emitter sparks = Emitter.Sparks(seed + 3f, 26f, p.x, p.y, -PI / 2f, TAU, 8f, 24f, 300f, 780f, 2.8f, 24f, 14f, .028f, floor, 16f, .1f);
        sparks.jx = sparks.jy = .3f;
        c.Sparks(sparks, age, N, L);
        Emitter lit = Emitter.Smoke(seed + 5f, 6f, p.x, p.y - .5f, -PI / 2f, 1.6f, 2f, 4.5f, 800f, 1300f, 4f, 3.2f, .4f, 1.8f, .2f * S, SmokeLit, 140f, .9f, .4f);
        lit.lift = 1f;
        c.Smokes(lit, age - 150f, 1f);
        Emitter soot = Emitter.Smoke(seed + 7f, 2f, p.x, p.y - .6f, -PI / 2f, 1.2f, 1.5f, 3f, 700f, 1000f, 4f, 2.6f, .3f, 1.1f, .14f * S, SmokeSoot, 100f, .5f);
        soot.lift = .8f;
        c.Smokes(soot, age - 180f, 1f);
        if (age >= 1100f || D <= 0f || !hasFloor || Abs(floor - p.y) >= R) return;
        for (int j = 0; j < 5; j++)
        {
            float x = (H(seed + 6f, j, 1) - .5f) * 2.6f, t = age - (200f + 300f * H(seed + 6f, j, 2));
            if (t < 0f || t > 900f || x < -minus || x > plus) continue;
            c.Dot(Tint.Orange, p.x + x, floor - .01f, .05f, .03f, (1f - t / 900f) * .8f * L * D);
        }
    }

    // ---------- 그림: 표적 ----------
    // 시안 dummyMarks의 자동추적 발사 부분: 폭발 반경 안의 표적에 불씨가 식고 그을음이 잠깐 남는다(표적을 따라간다).
    // 시안의 더미(판정 반폭 0.95 × 1.4칸쯤) 기준 값을 표적의 판정 상자 크기에 맞춘다.
    private void TargetMarks(RailFxCanvas c, Cast k, float now)
    {
        Marks(c, k, k.mains, now, ShotLife);
        Marks(c, k, k.minis, now, MiniLife);
        c.Lighter = true;
    }

    private static void Marks(RailFxCanvas c, Cast k, Shot[] shots, float now, float life)
    {
        foreach (Shot s in shots)
        {
            if (s.id == 0 || s.state != Burst || s.hitCount == 0) continue;
            float t = (now - s.arrivedAt) * 1000f;
            if (t >= life) continue;
            bool mini = s.i > 0;
            float amount = mini ? .35f : 1f, fade = 1f - Smooth(life - 500f, life, t);
            int count = mini ? 1 : 4;
            for (int n = 0; n < s.hitCount; n++)
            {
                Transform target = s.hitTargets[n];
                if (target == null || !target.gameObject.activeInHierarchy) continue;   // 쓰러져 사라진 표적의 자국은 함께 지운다
                Vector2 at = Local(k, (Vector2)target.position + s.hitOffsets[n]);
                float ex = Clamp(s.hitExtents[n].x, .3f, 1.2f), ey = Clamp(s.hitExtents[n].y, .3f, 1.4f);
                c.Lighter = true;
                for (int q = 0; q < count; q++)
                {
                    float lx = (H(s.j, s.i, q, 1) - .5f) * 1.6f * ex, ly = (H(s.j, s.i, q, 2) - .5f) * 1.6f * ey;
                    c.Dot(Tint.Orange, at.x + lx, at.y + ly, .1f, .1f, Exp(-t / 260f) * .7f * L * amount * fade);
                    c.Dot(Tint.Ember, at.x + lx, at.y + ly, .17f, .17f, Exp(-t / 650f) * .5f * L * amount * fade);
                }
                // 시안은 다섯 발이 쌓여 0.22까지 짙어진다: 발마다 0.05씩 덮어 그리면 같은 짙기가 된다.
                c.Lighter = false;
                c.Dot(Tint.Soot, at.x, at.y, Clamp(1.6f * ex, .5f, 1.6f), Clamp(1.5f * ey, .6f, 2f),
                    (mini ? .018f : .05f) * Smooth(0f, 90f, t) * fade * Min(1f, S + .3f));
            }
        }
    }

    // 시안 dummyArcs: 폭발 반경 안의 표적을 훑는 전류(머리 위에서 발치로, 0.26초)
    private void TargetArcs(RailFxCanvas c, Cast k, float now)
    {
        c.Neon = 1;
        c.RoundCap = true;
        foreach (Shot s in k.mains)
        {
            if (s.id == 0 || s.state != Burst || s.hitCount == 0) continue;
            float t = (now - s.arrivedAt) * 1000f;
            if (t < 0f || t > 260f) continue;
            float bucket = Floor(t / 26f), a = (1f - t / 260f) * L * D;
            for (int n = 0; n < s.hitCount; n++)
            {
                Transform target = s.hitTargets[n];
                if (target == null || !target.gameObject.activeInHierarchy) continue;
                Vector2 at = Local(k, (Vector2)target.position + s.hitOffsets[n]);
                float sx = Clamp(s.hitExtents[n].x / .95f, .5f, 1.5f), sy = Clamp(s.hitExtents[n].y / 1.4f, .4f, 1.5f);
                for (int q = 0; q < 2; q++)
                {
                    if (H(s.j, bucket, q, 141) > .75f) continue;
                    c.Arc(at.x + (H(s.j, bucket, q, 142) - .5f) * 1.4f * sx, at.y + (-1.5f + 1.2f * H(s.j, bucket, q, 143)) * sy,
                        at.x + (H(s.j, bucket, q, 144) - .5f) * 1.2f * sx, at.y + 1.5f * sy, bucket * 37f + s.j * 3f + q + n * 100f, a * .8f, .014f);
                }
            }
        }
    }
}
