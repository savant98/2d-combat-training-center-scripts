using UnityEngine;
using static UnityEngine.Mathf;
using static RailFxKit;
using Tint = RailFxCanvas.Tint;

// 레일건 파괴 광선(Gear 3). '안 C 전류 수렴'의 본 광선에 사격실 실사형(Review/effects.js의 spine · focused)을 겹친다.
// 사격실 시안(tools/Art/RailgunPreview/styles/real_g3.js의 preview · previewC · windupC · floorC · fluxC · outletC · bodyC · 흔들림 · 소리,
// styles/real.js의 beamBody · backLightA · dummyMarks · wallMarks · gunDetail · miniBeamDetail, skills.js의 flux · beamOutlet · coils,
// laser.js의 railPressure)을 같은 식 · 같은 시드로 옮겼다. 판정 · 시간(준비 0.5초 · 광선 3초 · 폭 2칸 · 0.1초마다 타격) · 조준은 PlayerLaserBeam 그대로다.
// - 준비(0.5초): 코어는 제자리에서 과급되고(푸른 빛), 앞쪽 공기와 바닥에서 총구로 뛰어드는 아크가 점점 잦아진다. 레일 사이로 사다리 아크가 달리고
//   0.175 · 0.275 · 0.375초에는 굵게 한 번씩 친다. 총구 앞에는 들쭉날쭉한 방전 고리가 조여들고 예고선이 뻗는다. 0.425초부터 방전이 멎고 총구의 백열점만 남는다.
// - 광선(3초): 타격마다 두꺼워지는 흰 중심광과 푸른 외곽을 따라 흐르는 세 줄의 섬광, 총구의 방전 고리, 방출 순간 총구 테두리에서 뒤 · 바깥으로 터지는 방전 관,
//   광선 가장자리의 불씨와 열 아지랑이, 뒤쪽 배기 증기, 바닥에 드리우는 푸른 빛. 맞는 표적 · 벽에는 용융 비산 · 녹은 방울 · 연기 기둥 · 달아오른 자국 ·
//   튀는 전류가 생기고, 타격(0.1초)마다 표적 자리에서 세로 섬광이 번쩍인다.
// - 종료: 광선이 가늘어지며 꺼지고 축을 따라 열선이 식는다. 가는 연기, 배기구의 큰 증기, 레일 끝에서 떨어지는 식은 방울, 총과 바닥에 남은 방전이 잦아든다.
//   총열에는 잔열이 남는다(RailBarrelFx).
//   선 · 고리 · 아크는 기존 인게임 발광 방식(흰 심 + 셰이더 번짐, RailFxCanvas.Neon)으로, 원본 그리기(광선 몸통 · 빛줄 · 코일 · 압축파 고리)는 시안처럼 번짐 없이 긋는다.
// - 소리: 기존 큐(준비 · 방출 · 반복음 · 임팩트 · 적중)는 그대로 두고 준비 층(정전기 + 전류 튐 세 번), 방출 층, 유지 층(전류 · 지글거림 · 접촉면 불꽃),
//   종료 층(식는 소리)을 덧댄다. 준비 층과 유지 층은 기술이 끊기면 함께 멎는다.
// - 흔들림: 기존 흔들림(방출 Feedback · 임팩트 · 유지 흔들림)은 그대로 두고 시안의 짧은 흔들림(준비 중 세 번 · 방출 한 번)을 그 위에 더한다.
// 이 연출이 대신 그리므로 PlayerLaserBeam의 예고선 · 조준 표식 · 광선 · 포구 별 · 벽 임팩트 · 입자는 켜지 않고,
// 방출 · 임팩트 · 적중 Feedback의 파티클은 쓰지 않는다(tools/Unity/PlayerRailgunOverhaulSetup.cs가 비운다).
// 충전 추가타는 시안의 분홍 조준 코일과 빛줄기에 열 아지랑이 · 출발점과 적중점의 불꽃 · 식는 열선을 겹친다.
// 다만 3초 동안 서른 발이 이어지므로 빛줄기 세기는 시안 값(유지 0.47 · 쏘는 순간 0.95)으로 낮추고, 발사 큐(RailCross)는 화면 섬광 · 비네트 · 번짐 증폭을 뺀
// 사본 Feedback(RailgunWeaponSO.beamMiniFireFeedback — 소리 · 흔들림 · 입자는 그대로)으로 낸다. 원본 큐는 건드리지 않는다.
// 시안과 다른 점(인게임 규칙에 맞춘 것):
// - 꺼지는 때: 시안은 3초를 다 쏜 뒤 0.15초에 걸쳐 가늘어지지만, 실제 판정은 마지막 0.15초 동안 가늘어져 3초에 끝난다. 그림은 판정을 따른다
//   (종료 그림 · 종료 층이 시작하는 '멈춤' = 끝나기 0.15초 전, 기존 종료 임팩트가 나는 순간).
// - 축 · 길이 · 벽은 실제 광선(PlayerLaserBeam)을 따른다: 쏘는 동안 조준을 돌리면 그림도 함께 돌고, 꺼진 뒤에는 멈춘 자리에 남는다.
// - 접촉점은 실제로 피해를 받은 적(최대 6)과 광선이 막힌 벽이다. 적이 광선에 들어오면 생기고, 벗어나거나 쓰러지면 그때부터 식는다(적마다 제 시계).
//   적 · 총 · 광선 끝이 움직이면 이미 튄 불꽃 · 연기는 태어난 자리에 남는다(RailFxKit.Track). 자국은 표적 판정 상자 크기에 맞추고 표적을 따라간다.
// - 바닥은 총구 · 접촉점 아래의 실제 바닥이다. 광선 아래의 긴 바닥 빛은 총구 · 중간 · 끝의 바닥 높이가 같을 때만 그린다.
//   벽 자국 · 연기는 막힌 면의 방향에 맞추고, 흘러내리는 방울은 세운 면에서만 그린다.
// - 시안처럼 바닥선 아래와 막힌 면 너머는 그리지 않는다(clipField — 준비 그림 · 광선 · 둘레 디테일 · 소형 광선 덧그림. 바닥 빛 · 표적 자국 · 벽 자국은 자르지 않는다).
//   바닥선은 화면에 들어오는 구간(총구에서 12칸)에서 찾은 실제 바닥 가운데 가장 낮은 것이고, 접촉점 · 소형 광선의 그림은 제 바닥이 더 낮으면 거기까지 그린다.
//   바닥을 하나도 못 찾으면(공중) 바닥으로는 자르지 않는다.
// - 그을음과 자국은 화면에 남지 않도록 접촉이 끝난 뒤 1.9초 안에 사라진다(시안은 장면이 되풀이될 때 지워진다).
// - 기술이 끊기면(피격 · 대시 등) 광선 그림은 0.1초에 꺼지고 종료 그림(열선 · 가는 연기 · 큰 증기 · 방울 · 잔열)과 종료 층은 내지 않는다. 준비 중에 끊기면 바로 지운다.
// 그리는 자리: 준비를 시작한 순간의 몸 중심이 원점, 그때 보던 쪽이 +x, y는 아래가 +(시안 좌표). 실제 자리는 모두 이 좌표로 옮겨 그린다.
// PlayerRailgunAim(120) · RailGearVisual(122) · RailChargeFx(123) 뒤, PlayerLaserBeam · RailgunBarrelVisual(125) 앞에 돌아 이 프레임의 자세가 끝난 총을 읽는다.
[DefaultExecutionOrder(124)]
public sealed class RailBeamFx : MonoBehaviour
{
    private const int MaxContacts = 6, WallSlot = MaxContacts, MaxMinis = 10, MaxMiniHits = 4, PoolDrops = 4, EndDrops = 4;
    private const int TrackSize = 64;
    private const float TrackStep = 30f;                 // 방출 자리 기록 간격(ms) — 64칸이면 1.9초
    private const float FloorReach = 6f;                 // 바닥을 찾는 깊이(칸)
    private const float ContactGap = .16f;               // 이 시간 넘게 맞지 않은 표적의 접촉점은 끝난 것으로 본다(초, 타격 간격 0.1초의 1.6배)
    private const float ContactLife = 1950f;             // 접촉이 끝난 뒤 불꽃 · 연기 · 자국이 이어지는 시간(ms)
    private const float AfterLife = 1350f, CutLife = 300f;   // 광선이 꺼진 뒤 총 둘레 그림이 이어지는 시간(ms): 끝까지 쏨 · 끊김
    private const float VoiceFade = .06f;                // 끊길 때 준비 층 · 유지 층이 줄어드는 시간(초)
    private const float D = 1f, L = 1f, S = 1f, Z = 1f, N = .35f;   // 시안 조절값(확정): 디테일 · 광량 · 연기 · 아지랑이 100%, 불꽃 35%
    private const float BeamDim = .6f;                   // 광선 몸통 세기(시안 BEAM_DIM — 3초 동안 화면을 가로지르는 빛이라 한 번 더 낮춘다)
    // 충전 소형 광선(RailEchoShot)의 빛줄기 세기: 유지 · 쏘는 순간. 시안 drawBeam은 소형 광선 몸통을 p × (.47 + .48 × 터짐)으로 긋는다
    // (같은 축의 앞선 발이 겹쳐도 흰 막으로 덮이지 않게). PlayerLaserBeam이 이 연출이 그릴 때 요청에 실어 보낸다.
    internal const float MiniPowerHold = .47f, MiniPowerBurst = .95f;
    private const uint BlueLight = 0xe6fcff, BlueEdge = 0x5edaff, BlueAura = 0x227fff, White = 0xffffff;
    private static readonly float[] IgniteAt = { 175f, 275f, 375f };
    // 광선 몸통 번짐의 세로 그라디언트(시안 flux): 위치(0~1)와 불투명도(00 · 36 · 90 · b2 · ff)
    private static readonly float[] FluxStops = { 0f, .27f, .34f, .41f, .5f, .59f, .66f, .73f, 1f };
    private static readonly float[] FluxAlphas = { 0f, .2118f, .5647f, .698f, 1f, .698f, .5647f, .2118f, 0f };
    // 실사형의 푸른 외곽. 중심에서 양쪽으로 원래 광선 폭의 0.48배 떨어진 곳이 가장 밝다.
    private static readonly float[] FocusStops = { -1f, -.56f, -.48f, -.35f, 0f, .35f, .48f, .56f, 1f };
    private static readonly float[] FocusAlphas = { 0f, 56f / 255f, 192f / 255f, .4f, 0f, .4f, 192f / 255f, 56f / 255f, 0f };
    private static readonly float[] bandY = new float[FluxStops.Length];
    private static readonly float[] poly = new float[8];

    // 광선(또는 소형 광선) 축: 연출 좌표
    private struct Axis
    {
        internal Vector2 o, f, n;      // 출발점 · 방향 · 방향에 수직(화면 아래쪽)
        internal float a, len, sx;     // 방향 각 · 길이 · 앞쪽 부호(+x로 쏘면 1)
        internal bool flip, blocked;
        internal Vector2 P(float along, float across) => o + f * along + n * across;
        internal float Dir(float phi)
        {
            Vector2 d = f * Cos(phi) + n * Sin(phi);
            return Atan2(d.y, d.x);
        }
    }

    // 접촉점 하나(맞는 적 또는 막힌 벽)
    private sealed class Contact
    {
        internal bool used, wall, gone;
        internal int slot;
        internal Transform target;
        internal Collider2D body;
        internal float bornAt, hitAt, endedAt = -1f;
        internal Vector2 point;                // 접촉점(연출 좌표): 광선 축이 표적에 들어가는 자리, 벽이면 벽 바로 앞
        internal Vector2 f = Vector2.right, n = Vector2.up;   // 접촉면 좌표: 표적 = 광선 방향 · 벽 = 면 안쪽, 그에 수직(아래쪽)
        internal float sx = 1f;                // 광선이 나아가는 쪽 부호
        internal float along;                  // 표적 중심의 축 위 거리(칸)
        internal Vector2 markOffset;           // 자국 자리(표적 기준, 월드)
        internal float size = 1f;              // 자국 크기(시안 더미 기준 1)
        internal float floor = float.NaN;      // 접촉점 아래 바닥(연출 좌표의 y)
        internal Vector2 wallOut, wallEnd;     // 벽: 면 바깥 방향 · 광선이 닿은 자리(연출 좌표)
        internal float turn;                   // 벽: 시안의 벽(법선이 -x)에서 돌아간 각
        internal bool steep;                   // 벽: 세운 면인가
        internal readonly float[] poolX = new float[PoolDrops];
        internal readonly bool[] poolSet = new bool[PoolDrops];
        internal readonly Track track = new(TrackSize, TrackStep);

        internal void Begin(bool isWall, Transform enemy, Collider2D collider, float now)
        {
            used = true;
            wall = isWall;
            gone = false;
            target = enemy;
            body = collider;
            bornAt = hitAt = now;
            endedAt = -1f;
            floor = float.NaN;
            track.Reset();
            for (int j = 0; j < PoolDrops; j++) poolSet[j] = false;
        }

        internal void Free()
        {
            used = false;
            target = null;
            body = null;
        }

        internal float Dir(float phi)
        {
            Vector2 d = f * Cos(phi) + n * Sin(phi);
            return Atan2(d.y, d.x);
        }
    }

    // 충전 소형 광선 한 발. 발사 뒤에는 풀로 돌아간 투사체를 참조하지 않는다.
    private sealed class Mini
    {
        internal bool used;
        internal int n, i;                     // 묶음 번호(쏜 타격 차례) · 묶음 안 차례(1부터)
        internal bool drawCore;
        internal float firedAt, holdOnly, hold, peak, thin, settle, burst, powerHold, powerBurst;
        internal Axis ax;
        internal float floor = float.NaN;
        internal int hitCount;
        internal readonly float[] hitAlong = new float[MaxMiniHits], hitFloor = new float[MaxMiniHits];
    }

    // 중간에 끊을 수 있는 소리 층 하나
    private sealed class Voice
    {
        internal SoundHandle handle;
        internal float gain, level, fall, left;   // 처음 음량 · 줄이는 중의 비율 · 초당 줄이는 양 · 다 울릴 때까지 남은 시간(초)
    }

    private PlayerController player;
    private PlayerWeaponAbility attack;
    private RailgunWeaponSO rail;
    private Transform model, gun, core, muzzlePoint;
    private RailFxCanvas ground, body, top;
    private readonly Contact[] contacts = new Contact[MaxContacts + 1];
    private readonly Mini[] minis = new Mini[MaxMinis];
    private readonly RailEchoShot[] previews = new RailEchoShot[4];
    private readonly Voice windupVoice = new(), sustainVoice = new();
    private readonly Track[] ventTrack = { new(TrackSize, TrackStep), new(TrackSize, TrackStep) };
    private readonly Track dustTrack = new(TrackSize, TrackStep);

    // 기술 한 번(준비부터 마지막 그림이 사라질 때까지)
    private bool active, running;              // running = 실제 광선이 살아 있다(준비 · 발사 중)
    private PlayerLaserBeam source;
    private LaserWeaponSO weapon;
    private Vector2 anchor;                    // 원점(준비를 시작한 순간의 몸 중심, 월드)
    private float m = 1f;                      // 그때 보던 쪽
    private float begunAt, firedAt = -1f, stopAt = -1f, cutAt = -1f;
    private float first = 1000f;               // 준비 시간(ms)
    private float half = 1f, weaponWidth = 2f, burstScale = 2f, burstMs = 80f, settleMs = 150f, fadeMs = 150f, cutMs = 100f, tickMs = 100f, firstTickMs = 50f;
    private int ignited;
    private Axis ax, ax0;                      // 지금(꺼진 뒤에는 멈춘 순간) · 방출 순간의 광선 축
    private Vector2 blockNormal;               // 막힌 면의 바깥 방향(연출 좌표)
    private float muzzleFloor = float.NaN, muzzleFloor0 = float.NaN, midFloor = float.NaN, endFloor = float.NaN;
    private bool flatFloor;
    // 시안 clipField: 그림을 자르는 바닥선(연출 좌표의 y, 없으면 NaN)과 막힌 면(끝점 · 바깥 방향)
    private float clipFloor = float.NaN;
    private bool clipWall;
    private Vector2 clipNormal, clipEnd;
    // 총 자세(연출 좌표, 총이 보이지 않으면 마지막 자세)
    private bool hasGun, gunFlip;
    private Vector2 gunO, gunF = Vector2.right, gunN = Vector2.up, coreO;
    // 제때 잡아 두는 자리(연출 좌표): 방출 0.03초 뒤 · 멈춤 0.02초 뒤의 배기구, 멈춤 0.04초 뒤의 증기 구멍, 레일 끝의 방울
    private bool ventSet, endSet, steamSet;
    private readonly Vector2[] ventAt = new Vector2[2], endAt = new Vector2[2], steamAt = new Vector2[2], dropAt = new Vector2[EndDrops];
    private readonly float[] ventDir = new float[2], heldDir = new float[2], endDir = new float[2], steamDir = new float[2], dropSx = new float[EndDrops];
    private readonly bool[] dropSet = new bool[EndDrops];
    // 소형 광선이 이번에 맞힌 적(쏘는 순간 RailEcho.Cast가 알려 준다)
    private readonly Vector2[] pendingPoint = new Vector2[MaxMiniHits];
    private readonly float[] pendingInset = new float[MaxMiniHits];
    private int pendingCount, pendingFrame = -1;
    // 이 프레임
    private Vector3 shown, physics;
    private Vector2 gunWorld, coreWorld, muzzleWorld, gunAxis = Vector2.right;
    private float facing = 1f;
    private bool gunShown;

    /// <summary>검증용: 그리는 중인가(준비부터 마지막 그림이 사라질 때까지).</summary>
    public bool Active => active;
    /// <summary>검증용: 준비 그림 · 광선 그림을 그리는 중인가.</summary>
    public bool Charging => active && firedAt < 0f;
    public bool Firing => active && firedAt >= 0f && stopAt < 0f && cutAt < 0f;
    /// <summary>검증용: 준비를 시작한 횟수 · 방출한 횟수 · 끝까지 쏜 횟수 · 끊긴 횟수.</summary>
    public int Begun { get; private set; }
    public int Fires { get; private set; }
    public int Stops { get; private set; }
    public int Cuts { get; private set; }
    /// <summary>검증용: 준비 중의 짧은 흔들림을 낸 누적 수.</summary>
    public int IgniteKicks { get; private set; }
    /// <summary>검증용: 적 접촉점을 만든 누적 수 · 지금 맞고 있는 적 접촉점 수 · 벽 접촉점이 살아 있는가.</summary>
    public int ContactsBegun { get; private set; }
    public int LiveContacts { get; private set; }
    public bool WallContact => contacts[WallSlot] != null && contacts[WallSlot].used && contacts[WallSlot].endedAt < 0f;
    /// <summary>검증용: 덧그린 소형 광선 수 · 그 가운데 적에게 닿은 수.</summary>
    public int MinisRegistered { get; private set; }
    public int MiniHitShots { get; private set; }
    /// <summary>검증용: 준비 층 · 유지 층 · 종료 층을 재생한 누적 수.</summary>
    public int WindupLayers { get; private set; }
    public int SustainLayers { get; private set; }
    public int EndLayers { get; private set; }
    /// <summary>검증용: 지금 그리는 광선의 축(월드 출발점 · 방향 · 길이)과 폭(칸).</summary>
    public Vector2 ShownOrigin => World(ax.o);
    public Vector2 ShownDirection => new(ax.f.x * m, -ax.f.y);
    public float ShownLength => ax.len;
    public float ShownWidth { get; private set; }
    /// <summary>검증용: 이 프레임에 그린 층 수(바닥 · 몸 · 위).</summary>
    public int DrawnLayers => (ground != null && ground.Visible ? 1 : 0) + (body != null && body.Visible ? 1 : 0) + (top != null && top.Visible ? 1 : 0);

    /// <summary>Player에 붙은 파괴 광선 연출을 찾고, 없으면 붙인다. 레일건 무기 에셋에 연출 재질이 없으면 null(예전 모습 그대로).</summary>
    public static RailBeamFx Ensure(CharacterController2D owner)
    {
        if (owner is not PlayerController p || p.model == null) return null;
        RailgunWeaponSO weapon = RailgunWeaponSO.FindFor(p);
        if (weapon == null || weapon.shotFxMaterial == null) return null;
        if (!p.TryGetComponent(out RailBeamFx fx))
        {
            PlayerWeaponAbility attackSource = p.AbilityManager != null ? p.AbilityManager.AttackAbility : null;
            if (attackSource == null) return null;
            fx = p.gameObject.AddComponent<RailBeamFx>();
            fx.player = p;
            fx.attack = attackSource;
            fx.model = p.model.transform;
            fx.gun = fx.model.Find(RailgunWeaponSO.ModelPath);
            fx.core = fx.gun != null ? fx.gun.Find("RailgunCore") : null;
            fx.muzzlePoint = fx.gun != null ? fx.gun.Find(RailgunWeaponSO.MuzzleName) : null;
            for (int n = 0; n < fx.contacts.Length; n++) fx.contacts[n] = new Contact { slot = n };
            for (int n = 0; n < fx.minis.Length; n++) fx.minis[n] = new Mini();
        }
        fx.rail = weapon;
        return fx;
    }

    // ---------- 실제 광선이 알려 주는 순간들 ----------
    /// <summary>준비 시작(PlayerLaserBeam.BeginCharge). 이 연출이 그리면 true(광선은 제 그림을 켜지 않는다).</summary>
    internal bool Begin(PlayerLaserBeam beam, LaserWeaponSO laser)
    {
        if (rail == null || beam == null || laser == null || !isActiveAndEnabled) return false;
        ReadPose();
        if (!gunShown) return false;
        EndCast(true);
        active = running = true;
        source = beam;
        weapon = laser;
        begunAt = Time.time;
        firedAt = stopAt = cutAt = -1f;
        first = Max(50f, laser.windupTime * 1000f);
        weaponWidth = laser.laserWidth;
        half = weaponWidth * .5f;
        tickMs = Max(1f, laser.tickInterval * 1000f);
        burstScale = beam.BurstWidthMultiplier;
        burstMs = Max(1f, beam.BurstDuration * 1000f);
        settleMs = Max(1f, beam.SettleDuration * 1000f);
        fadeMs = Max(1f, beam.FadeOutDuration * 1000f);
        cutMs = Max(1f, beam.CancelFade * 1000f);
        firstTickMs = beam.FirstTickDelay * 1000f;
        anchor = shown;
        m = facing;
        ignited = 0;
        hasGun = ventSet = endSet = steamSet = false;
        for (int j = 0; j < EndDrops; j++) dropSet[j] = false;
        ventTrack[0].Reset();
        ventTrack[1].Reset();
        dustTrack.Reset();
        ShownWidth = 0f;
        ReadGun();
        ReadAxis();
        ReadFloors();
        muzzleFloor0 = muzzleFloor;
        Begun++;
        if (Play(windupVoice, rail.beamWindupLayerClip)) WindupLayers++;
        return true;
    }

    /// <summary>방출한 순간(PlayerLaserBeam.Fire).</summary>
    internal void Fired(PlayerLaserBeam beam)
    {
        if (!active || beam != source || firedAt >= 0f) return;
        firedAt = Time.time;
        ReadPose();
        ReadGun();
        ReadAxis();
        ax0 = ax;
        ReadFloors();
        muzzleFloor0 = muzzleFloor;
        Fires++;
        Vector3 position = player.transform.position;
        Kick(rail.beamFireKickFeedback);
        rail.PlayLayerClip(rail.beamFireLayerClip, position);
        if (Play(sustainVoice, rail.beamSustainLayerClip)) SustainLayers++;
    }

    /// <summary>피해를 준 적(PlayerLaserBeam.ApplyDamage, 타격마다 적마다). hit = 맞은 판정.</summary>
    internal void Hit(PlayerLaserBeam beam, EnemyHealth enemy, Collider2D hit)
    {
        if (!active || beam != source || !running || firedAt < 0f || stopAt >= 0f || cutAt >= 0f || enemy == null || hit == null) return;
        Transform target = enemy.transform;
        Contact found = null, free = null;
        for (int n = 0; n < MaxContacts; n++)
        {
            Contact k = contacts[n];
            if (k.used && k.endedAt < 0f && k.target == target)
            {
                found = k;
                break;
            }
            if (!k.used && free == null) free = k;
        }
        if (found == null)
        {
            if (free == null) return;   // 한꺼번에 여섯 넘게 맞으면 나머지는 접촉점 없이 지나간다
            found = free;
            found.Begin(false, target, hit, Time.time);
            ContactsBegun++;
        }
        // 판정이 여럿인 적은 처음 맞은 판정을 계속 쓴다(타격마다 접촉점이 이리저리 튀지 않게)
        if (found.body == null || !found.body.enabled || !found.body.gameObject.activeInHierarchy) found.body = hit;
        found.hitAt = Time.time;
        Place(found);
    }

    /// <summary>꺼지기 시작한 순간(끝나기 fadeOutDuration 전, 종료 임팩트가 나는 때). 여기서부터 종료 그림이 시작된다.</summary>
    internal void Fading(PlayerLaserBeam beam)
    {
        if (!active || beam != source || firedAt < 0f || stopAt >= 0f || cutAt >= 0f) return;
        stopAt = Time.time;
        EndContacts(stopAt);
        Stops++;
        if (rail.beamEndLayerClip != null)
        {
            rail.PlayLayerClip(rail.beamEndLayerClip, player.transform.position);
            EndLayers++;
        }
        // 총열 잔열(시안 gunDetail): 총열 덧그림이 맡는다
        PlayerRailgunAim aim = RailgunWeaponSO.FindAim(player);
        if (aim != null && aim.isActiveAndEnabled) aim.Barrel.BeamEnded();
    }

    /// <summary>실제 광선이 꺼진 순간(PlayerLaserBeam.BeginExit). natural = 끝까지 쐈다.</summary>
    internal void Ended(PlayerLaserBeam beam, bool natural)
    {
        if (!active || beam != source || !running) return;
        running = false;
        if (firedAt < 0f)
        {
            EndCast(false);   // 준비 중에 끊겼다
            return;
        }
        if (stopAt >= 0f || cutAt >= 0f) return;
        if (natural)
        {
            // 꺼지기 시작했다는 알림 없이 끝까지 쐈다(있을 수 없는 경우의 안전장치): 지금을 멈춤으로 본다
            running = true;
            Fading(beam);
            running = false;
        }
        else Cut(Time.time);
    }

    /// <summary>실제 광선 개체가 풀로 돌아갔다(PlayerLaserBeam.ResetState).</summary>
    internal void Released(PlayerLaserBeam beam)
    {
        if (beam == null || beam != source) return;
        source = null;
        if (!active || !running) return;
        running = false;
        if (firedAt < 0f) EndCast(false);
        else if (stopAt < 0f && cutAt < 0f) Cut(Time.time);
    }

    internal bool ShowMiniPreview(RailEchoShot shot)
    {
        if (!active || !isActiveAndEnabled || shot == null) return false;
        for (int i = 0; i < previews.Length; i++)
        {
            RailEchoShot old = previews[i];
            if (old != null && old != shot && old.isActiveAndEnabled && old.IsSummoning) continue;
            previews[i] = shot;
            return true;
        }
        return false;
    }

    /// <summary>충전 소형 광선이 피해를 준 적(RailEcho.Cast — 쏘는 순간, MiniFired 바로 앞에 온다). point = 그 적의 빛줄기 위 자리.</summary>
    internal void MiniHit(EnemyHealth enemy, Vector2 point)
    {
        if (pendingFrame != Time.frameCount)
        {
            pendingFrame = Time.frameCount;
            pendingCount = 0;
        }
        if (pendingCount >= MaxMiniHits || enemy == null) return;
        Collider2D hit = enemy.GetComponentInChildren<Collider2D>();
        pendingPoint[pendingCount] = point;
        pendingInset[pendingCount] = Clamp((hit != null ? hit.bounds.extents.x : .4f) * .44f, .15f, .6f);
        pendingCount++;
    }

    /// <summary>충전 소형 광선을 쏜 순간(RailEchoShot.Fire). tick = 이 묶음을 내보낸 타격 차례.</summary>
    internal void MiniFired(PlayerLaserBeam beam, RailEchoShot shot, int tick)
    {
        int hits = pendingFrame == Time.frameCount ? pendingCount : 0;
        pendingCount = 0;
        if (!active || beam == null || beam != source || shot == null || firedAt < 0f) return;
        Mini e = null;
        foreach (Mini each in minis)
        {
            if (!each.used)
            {
                e = each;
                break;
            }
            if (e == null || each.firedAt < e.firedAt) e = each;
        }
        e.used = true;
        e.n = tick;
        e.i = shot.Index + 1;
        e.firedAt = Time.time;
        e.ax = MakeAxis(Local(shot.Origin), LocalDir(shot.Direction), shot.Length, shot.Blocked);
        e.holdOnly = shot.HoldTime * 1000f;
        e.hold = (shot.HoldTime + shot.FadeTime) * 1000f;
        e.peak = shot.PeakHalfWidth;
        e.drawCore = shot.UsesSkillFx;
        e.thin = shot.ThinHalfWidth;
        e.settle = shot.SettleTime * 1000f;
        e.burst = shot.BurstTime * 1000f;
        e.powerHold = shot.BeamPowerHold;
        e.powerBurst = shot.BeamPowerBurst;
        e.floor = FloorBelow(World(e.ax.P(.1f, 0f)));
        e.hitCount = 0;
        for (int n = 0; n < hits; n++)
        {
            float along = Vector2.Dot(Local(pendingPoint[n]) - e.ax.o, e.ax.f) - pendingInset[n];
            if (along > e.ax.len) continue;
            along = Max(0f, along);
            e.hitAlong[e.hitCount] = along;
            e.hitFloor[e.hitCount] = FloorBelow(World(e.ax.P(along, 0f)));
            e.hitCount++;
        }
        MinisRegistered++;
        if (hits <= 0) return;
        MiniHitShots++;
        // 소형 광선: 적에게 닿은 발에만 작은 불꽃 튐 층을 덧댄다.
        rail.PlayLayerClip(Pick(rail.beamMiniHitLayerClips, shot.Index), shot.Origin);
    }

    private static AudioClip Pick(AudioClip[] clips, int index) =>
        clips != null && clips.Length > 0 ? clips[((index % clips.Length) + clips.Length) % clips.Length] : null;

    private static FeedbackDataSO Pick(FeedbackDataSO[] list, int index) => list != null && index >= 0 && index < list.Length ? list[index] : null;

    private void Kick(FeedbackDataSO data)
    {
        if (data != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(data, player.transform.position);
    }

    // ---------- 기록 ----------
    // 광선이 끊겼다(피격 · 대시 등): 그 자리에서 빠르게 꺼지고 유지 층도 멎는다.
    private void Cut(float now)
    {
        cutAt = now;
        EndContacts(now);
        Fade(sustainVoice, VoiceFade);
        Cuts++;
    }

    private void EndContacts(float now)
    {
        foreach (Contact k in contacts)
            if (k != null && k.used && k.endedAt < 0f)
                k.endedAt = now;
    }

    // 그림 · 소리를 끝낸다. silent = 소리를 바로 끊는다(새 기술이 시작됨 · 사망 · 꺼짐), 아니면 짧게 줄인다.
    private void EndCast(bool silent)
    {
        if (silent)
        {
            Silence(windupVoice);
            Silence(sustainVoice);
        }
        else
        {
            Fade(windupVoice, VoiceFade);
            Fade(sustainVoice, VoiceFade);
        }
        active = running = false;
        source = null;
        weapon = null;
        foreach (Contact k in contacts) k?.Free();
        System.Array.Clear(previews, 0, previews.Length);
        foreach (Mini e in minis)
            if (e != null)
                e.used = false;
        LiveContacts = 0;
        ShownWidth = 0f;
        ground?.Hide();
        body?.Hide();
        top?.Hide();
    }

    private void OnDisable() => EndCast(true);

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

    // ---------- 소리: 끊을 수 있는 층 ----------
    // 한 번만 울리되 기술이 끊기면 멈출 수 있게 반복 재생 자리(SoundManager.PlayLoop)에서 반복을 끄고 튼다.
    private bool Play(Voice v, AudioClip clip)
    {
        Silence(v);
        if (clip == null || rail.layerVolume <= 0f || SoundManager.Instance == null) return false;
        SoundHandle handle = SoundManager.Instance.PlayLoop(rail.LayerSound(clip), player.transform.position, player.transform);
        if (handle == null || !handle.IsValid) return false;
        AudioSource voice = handle.GetSource();
        voice.loop = false;
        v.handle = handle;
        v.gain = voice.volume;
        v.level = 1f;
        v.fall = 0f;
        v.left = clip.length / Max(.01f, Abs(voice.pitch)) + .05f;
        return true;
    }

    // 다 울렸거나 줄이는 중이면 정리한다(매 프레임). dt = 실제 시간(히트스톱 · 느린 화면과 무관하게 소리와 같이 간다).
    // 다 울렸는지는 재생 상태 대신 클립 길이로 센다: 소리가 멈춰 있는 동안(AudioListener.pause)과 길게 끊긴 프레임(0.1초 넘는 몫)은 세지 않아
    // 덜 울린 층을 끊지 않는다(다 울린 자리를 조금 늦게 돌려줄 뿐이다).
    private static void Tend(Voice v, float dt)
    {
        if (v.handle == null) return;
        if (!v.handle.IsValid)
        {
            v.handle = null;   // SoundManager가 먼저 멈췄다(전체 정지 등)
            return;
        }
        if (!AudioListener.pause) v.left -= Min(dt, .1f);
        if (v.fall > 0f) v.level -= v.fall * dt;
        if (v.left <= 0f || v.level <= 0f)
        {
            Silence(v);
            return;
        }
        if (v.fall > 0f) v.handle.GetSource().volume = v.gain * v.level;
    }

    private static void Fade(Voice v, float seconds)
    {
        if (v.handle != null && v.fall <= 0f) v.fall = 1f / Max(.01f, seconds);
    }

    private static void Silence(Voice v)
    {
        if (v.handle != null && v.handle.IsValid) v.handle.Stop();
        v.handle = null;
        v.fall = 0f;
    }

    // ---------- 자리 ----------
    private Vector2 Local(Vector2 world) => new((world.x - anchor.x) * m, anchor.y - world.y);
    private Vector2 LocalDir(Vector2 world) => new(world.x * m, -world.y);
    private Vector2 World(Vector2 local) => new(anchor.x + local.x * m, anchor.y - local.y);

    // 월드의 한 점 아래 바닥(연출 좌표의 y). 없으면 NaN.
    private float FloorBelow(Vector2 world)
    {
        RaycastMotor2D motor = player != null ? player.Motor : null;
        if (motor == null) return float.NaN;
        RaycastHit2D hit = motor.RaycastEnvironment(world, Vector2.down, FloorReach);
        return hit.collider != null ? anchor.y - hit.point.y : float.NaN;
    }

    // 둘 가운데 더 낮은 바닥(연출 좌표는 아래가 +). 못 찾은 쪽(NaN)은 뺀다.
    private static float Lowest(float a, float b) => float.IsNaN(a) ? b : float.IsNaN(b) ? a : Max(a, b);

    // 총구 · 가운데 · 끝 아래의 바닥과, 그림을 자를 바닥선 · 막힌 면(시안 clipField)을 지금 축에 맞춘다.
    private void ReadFloors()
    {
        muzzleFloor = FloorBelow(World(ax.o));
        float end = Min(ax.len, ax.blocked ? ax.len : 12f);
        midFloor = FloorBelow(World(ax.P(end * .5f, 0f)));
        endFloor = FloorBelow(World(ax.P(Max(0f, end - .15f), 0f)));
        flatFloor = Abs(muzzleFloor - midFloor) < .12f && Abs(midFloor - endFloor) < .12f;   // NaN이 있으면 false
        // 자르는 바닥선: 화면에 들어오는 구간(12칸)에서 찾은 바닥 가운데 가장 낮은 것. 못 찾은 자리는 빼고 고른다
        // (위로 겨눠 광선 끝이 바닥에서 멀어져도 발밑 바닥에서는 잘린다). 하나도 못 찾으면 자르지 않는다.
        bool far = end > 12f;
        float mid = far ? FloorBelow(World(ax.P(6f, 0f))) : midFloor, last = far ? FloorBelow(World(ax.P(11.85f, 0f))) : endFloor;
        clipFloor = Lowest(muzzleFloor, Lowest(mid, last));
        clipWall = ax.blocked;
        clipNormal = blockNormal;
        clipEnd = ax.P(ax.len, 0f);
    }

    // 시안 clipField로 들어간다: floor(연출 좌표의 y, NaN이면 자르지 않는다) 아래와 막힌 면 너머는 그리지 않는다. Restore로 나온다.
    private void EnterField(RailFxCanvas c, float floor)
    {
        c.Save();
        if (!float.IsNaN(floor)) c.Clip(0f, -1f, floor);
        if (clipWall) c.Clip(clipNormal.x, clipNormal.y, -Vector2.Dot(clipNormal, clipEnd));
    }

    // 자르는 바닥선만 바꾼다(막힌 면과 그리기 상태는 그대로). clipField 바로 안쪽(좌표를 옮기지 않은 자리)에서만 부른다.
    private void Refield(RailFxCanvas c, float floor)
    {
        bool lighter = c.Lighter, cap = c.RoundCap;
        c.Restore();
        EnterField(c, floor);
        c.Lighter = lighter;
        c.RoundCap = cap;
    }

    // 이 바닥이 공통 바닥선보다 낮은가(접촉점 · 소형 광선의 그림은 제 바닥까지 그린다)
    private bool Deeper(float floor) => !float.IsNaN(clipFloor) && !float.IsNaN(floor) && floor > clipFloor + .01f;

    private static Axis MakeAxis(Vector2 o, Vector2 f, float len, bool blocked)
    {
        f = f.sqrMagnitude > 1e-8f ? f.normalized : Vector2.right;
        bool flip = f.x < 0f;
        return new Axis
        {
            o = o, f = f, n = flip ? new Vector2(f.y, -f.x) : new Vector2(-f.y, f.x), a = Atan2(f.y, f.x), len = Max(0f, len), sx = flip ? -1f : 1f,
            flip = flip, blocked = blocked
        };
    }

    // 축 좌표로 들어간다(+x = 축 방향, +y = 화면 아래쪽). 뒤로 쏠 때는 뒤집어 위아래가 바뀌지 않게 한다.
    private static void Enter(RailFxCanvas c, in Axis x)
    {
        c.Save();
        c.Translate(x.o.x, x.o.y);
        if (x.flip)
        {
            c.Scale(-1f, 1f);
            c.Rotate(PI - x.a);
        }
        else c.Rotate(x.a);
    }

    // 이 프레임의 보는 쪽, 화면 보간 위치, 총 · 코어 · 총구의 자리(조준 · 기술 자세 포함)를 월드 좌표로 읽는다.
    private void ReadPose()
    {
        facing = model != null && model.lossyScale.x < 0f ? -1f : 1f;
        physics = player.transform.position;
        FixedMotionBody.GetPresentationPose(player.transform, out shown, out _);
        gunShown = gun != null && gun.gameObject.activeInHierarchy && attack.ActiveArmamentId == RailChargeAura.RailgunArmamentId;
        if (!gunShown) return;
        // 판정 위치 기준의 어긋남을 화면 보간 위치에 얹는다(그림은 화면 보간 위치에 그린다).
        gunWorld = (Vector2)shown + (Vector2)(gun.position - physics);
        gunAxis = gun.TransformVector(Vector3.right);
        coreWorld = core != null ? (Vector2)shown + (Vector2)(core.position - physics) : gunWorld;
        muzzleWorld = muzzlePoint != null ? (Vector2)shown + (Vector2)(muzzlePoint.position - physics) : gunWorld + gunAxis.normalized * 1.7f;
    }

    // 총 좌표(원점 = 총 중심, +x = 총구, +y = 총열 아래쪽)를 연출 좌표로 잡는다. 총이 보이지 않으면 마지막 자세를 그대로 쓴다.
    private void ReadGun()
    {
        if (!gunShown) return;
        gunO = Local(gunWorld);
        Vector2 f = LocalDir(gunAxis);
        gunF = f.sqrMagnitude > 1e-8f ? f.normalized : Vector2.right;
        gunFlip = gunF.x < 0f;
        gunN = gunFlip ? new Vector2(gunF.y, -gunF.x) : new Vector2(-gunF.y, gunF.x);
        coreO = Local(coreWorld);
        hasGun = true;
    }

    private Vector2 GunPoint(float lx, float ly) => gunO + gunF * lx + gunN * ly;

    private float GunDir(float phi)
    {
        Vector2 d = gunF * Cos(phi) + gunN * Sin(phi);
        return Atan2(d.y, d.x);
    }

    private void EnterGun(RailFxCanvas c)
    {
        float a = Atan2(gunF.y, gunF.x);
        c.Save();
        c.Translate(gunO.x, gunO.y);
        if (gunFlip)
        {
            c.Scale(-1f, 1f);
            c.Rotate(PI - a);
        }
        else c.Rotate(a);
    }

    // 실제 광선의 축(총구 · 방향 · 길이 · 벽)을 읽는다. 광선이 꺼진 뒤에는 멈춘 순간의 축이 남는다.
    private void ReadAxis()
    {
        if (!running || source == null) return;
        Vector2 o = gunShown ? Local(muzzleWorld) : Local((Vector2)shown + (source.Origin - (Vector2)physics));
        ax = MakeAxis(o, LocalDir(source.Direction), source.Length, source.HasBlock);
        Vector2 normal = LocalDir(source.BlockNormal);
        blockNormal = ax.blocked && normal.sqrMagnitude > 1e-6f ? normal.normalized : -ax.f;
    }

    // 접촉점의 자리 · 크기 · 바닥을 지금 축과 표적에 맞춘다.
    private void Place(Contact k)
    {
        k.sx = ax.sx;
        if (k.wall)
        {
            k.wallOut = blockNormal;
            k.f = -blockNormal;
            k.n = k.f.x < 0f ? new Vector2(k.f.y, -k.f.x) : new Vector2(-k.f.y, k.f.x);
            k.point = ax.P(Max(0f, ax.len - .02f), 0f);
            k.wallEnd = ax.P(ax.len, 0f);
            k.turn = Repeat(Atan2(blockNormal.y, blockNormal.x), TAU) - PI;
            k.steep = Abs(blockNormal.x) > .5f;
            k.floor = FloorBelow(World(k.point + blockNormal * .15f));   // 끝점은 면 위라 조금 물러나서 찾는다
            return;
        }
        if (k.body == null || k.target == null) return;
        Bounds bounds = k.body.bounds;
        Vector2 centre = Local(bounds.center);
        float along = Clamp(Vector2.Dot(centre - ax.o, ax.f), 0f, ax.len);
        // 시안의 접촉점(더미 중심 0.42칸 앞 — 판정 반폭 0.95칸쯤)을 표적 판정 상자 크기에 맞춘다.
        float inset = .44f * Min(bounds.extents.x / Max(Abs(ax.f.x), .05f), bounds.extents.y / Max(Abs(ax.f.y), .05f));
        k.along = along;
        k.f = ax.f;
        k.n = ax.n;
        k.point = ax.P(Clamp(along - inset, 0f, ax.len), 0f);
        k.size = Clamp(Min(bounds.extents.x / .95f, bounds.extents.y / 1.4f), .45f, 1.3f);
        // 자국: 표적 중심을 광선 축에 내린 자리(표적 판정 상자 밖으로 나가지 않게)
        Vector2 mark = bounds.ClosestPoint(World(ax.P(along, 0f)));
        k.markOffset = mark - (Vector2)k.target.position;
        k.floor = FloorBelow(World(k.point));
    }

    // ---------- 진행 ----------
    private void LateUpdate()
    {
        float dt = Time.unscaledDeltaTime;
        Tend(windupVoice, dt);
        Tend(sustainVoice, dt);
        if (!active) return;
        if (player == null || attack == null || rail == null || (player.Health != null && player.Health.IsDead))
        {
            EndCast(true);
            return;
        }
        float now = Time.time;
        ReadPose();
        Advance(now);
        if (!active) return;
        Draw(now);
    }

    private void Advance(float now)
    {
        // 알림 없이 사라진 광선(개체가 꺼짐)
        if (source != null && !source.gameObject.activeInHierarchy) Released(source);
        if (!active) return;
        ReadGun();
        ReadAxis();
        if (firedAt < 0f)
        {
            float ms = (now - begunAt) * 1000f;
            if (!running || ms > first + 300f)
            {
                EndCast(false);
                return;
            }
            // 굵은 레일 방전마다 짧게 흔든다(시안 0.175 · 0.275 · 0.375초)
            while (ignited < IgniteAt.Length && ms >= IgniteAt[ignited])
            {
                Kick(Pick(rail.beamIgniteKickFeedbacks, ignited));
                ignited++;
                IgniteKicks++;
            }
            ReadFloors();
            return;
        }

        float t = (now - firedAt) * 1000f;
        if (running)
        {
            if (stopAt < 0f && t > (weapon.executeTime + 1f) * 1000f)
            {
                // 끝 알림이 오지 않았다(있을 수 없는 경우의 안전장치)
                running = false;
                Cut(now);
            }
            else
            {
                ReadFloors();
                if (hasGun)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        int bit = side > 0 ? 1 : 0;
                        ventTrack[bit].Record(t, GunPoint(.3f, .26f * side));
                        heldDir[bit] = GunDir(PI - side * .55f);
                    }
                if (!float.IsNaN(muzzleFloor)) dustTrack.Record(t, new Vector2(ax.o.x + .6f * ax.sx, muzzleFloor - .06f));
            }
        }
        if (!ventSet && t >= 30f && hasGun)
        {
            ventSet = true;
            for (int side = -1; side <= 1; side += 2)
            {
                int bit = side > 0 ? 1 : 0;
                ventAt[bit] = GunPoint(.3f, .26f * side);
                ventDir[bit] = GunDir(PI - side * .55f);
            }
        }
        if (stopAt >= 0f && hasGun)
        {
            float q = (now - stopAt) * 1000f;
            if (!endSet && q >= 20f)
            {
                endSet = true;
                for (int side = -1; side <= 1; side += 2)
                {
                    int bit = side > 0 ? 1 : 0;
                    endAt[bit] = GunPoint(.3f, .26f * side);
                    endDir[bit] = GunDir(PI - side * .55f);
                }
            }
            if (!steamSet && q >= 40f)
            {
                steamSet = true;
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    int bit = sign > 0 ? 1 : 0;
                    steamAt[bit] = GunPoint(.55f, .24f * sign);
                    steamDir[bit] = GunDir(sign * PI / 2f);
                }
            }
            for (int j = 0; j < EndDrops; j++)
            {
                if (dropSet[j] || q < 40f + 110f * j + 50f * H(j, 61)) continue;
                dropSet[j] = true;
                dropAt[j] = GunPoint(1.74f, .16f * ((j & 1) != 0 ? -1f : 1f));
                dropSx[j] = gunFlip ? -1f : 1f;
            }
        }

        UpdateContacts(now);
        bool busy = false;
        foreach (Contact k in contacts) busy |= k.used;
        foreach (Mini e in minis)
        {
            if (!e.used) continue;
            if ((now - e.firedAt) * 1000f >= Max(e.hold + 450f, 620f)) e.used = false;
            else busy = true;
        }
        if (busy) return;
        if (stopAt >= 0f && (now - stopAt) * 1000f >= AfterLife) EndCast(false);
        else if (cutAt >= 0f && (now - cutAt) * 1000f >= CutLife) EndCast(false);
    }

    private void UpdateContacts(float now)
    {
        bool beamOn = running && stopAt < 0f && cutAt < 0f;
        int live = 0;
        for (int n = 0; n < MaxContacts; n++)
        {
            Contact k = contacts[n];
            if (!k.used) continue;
            bool there = k.target != null && k.target.gameObject.activeInHierarchy && k.body != null && k.body.enabled && k.body.gameObject.activeInHierarchy;
            if (k.endedAt < 0f)
            {
                if (!beamOn || !there || now - k.hitAt > ContactGap) k.endedAt = now;
                else
                {
                    Place(k);
                    k.track.Record((now - k.bornAt) * 1000f, k.point);
                    live++;
                }
            }
            if (k.target == null || !k.target.gameObject.activeInHierarchy) k.gone = true;   // 쓰러져 사라진 표적의 자국은 함께 지운다
            Pool(k, now);
            if (k.endedAt >= 0f && (now - k.endedAt) * 1000f >= ContactLife) k.Free();
        }
        LiveContacts = live;

        Contact w = contacts[WallSlot];
        if (beamOn && ax.blocked)
        {
            if (!w.used || w.endedAt >= 0f) w.Begin(true, null, null, now);
            w.hitAt = now;
            Place(w);
            w.track.Record((now - w.bornAt) * 1000f, w.point);
        }
        else if (w.used && w.endedAt < 0f) w.endedAt = now;
        if (!w.used) return;
        Pool(w, now);
        if (w.endedAt >= 0f && (now - w.endedAt) * 1000f >= ContactLife) w.Free();
    }

    // 바닥에 떨어져 고이는 녹은 방울: 떨어질 때가 된 방울의 자리를 그때의 접촉점 기준으로 잡아 둔다(접촉점이 움직여도 고인 방울은 그 자리에 남는다).
    private static void Pool(Contact k, float now)
    {
        float run = ((k.endedAt >= 0f ? k.endedAt : now) - k.bornAt) * 1000f, index = k.wall ? -1f : k.slot;
        for (int j = 0; j < PoolDrops; j++)
        {
            if (k.poolSet[j] || run < 250f + 700f * H(index, j, 2)) continue;
            k.poolSet[j] = true;
            k.poolX[j] = k.point.x + (k.wall ? (-.15f - .5f * H(index, j, 1)) * k.sx : (H(index, j, 1) - .5f) * .9f);
        }
    }

    // ---------- 그림 ----------
    private void Draw(float now)
    {
        if (ground == null)
        {
            ground = new RailFxCanvas(player.transform, "RailBeamGround", rail.shotFxMaterial, RailFxStage.Layer.Back);
            body = new RailFxCanvas(player.transform, "RailBeamBody", rail.shotFxMaterial, RailFxStage.Layer.Mid);
            top = new RailFxCanvas(player.transform, "RailBeamTop", rail.shotFxMaterial, RailFxStage.Layer.Front);
        }
        Vector3 origin = anchor;
        ground.Transform.SetPositionAndRotation(origin, Quaternion.identity);
        body.Transform.SetPositionAndRotation(origin, Quaternion.identity);
        top.Transform.SetPositionAndRotation(origin, Quaternion.identity);
        ground.Begin(m);
        body.Begin(m);
        top.Begin(m, false);

        bool fired = firedAt >= 0f, natural = stopAt >= 0f;
        // 준비 시간이 다 찬 뒤 실제 방출이 시작되는 프레임까지는 방출 직전 그림에 머문다.
        float ms = fired ? first + (now - firedAt) * 1000f : Min((now - begunAt) * 1000f, first - 1f), t = ms - first;
        float q = natural ? (now - stopAt) * 1000f : cutAt >= 0f ? (now - cutAt) * 1000f : -1f;
        float on = !fired ? 0f : q < 0f ? 1f : natural ? (q < fadeMs ? 1f - Smooth(0f, fadeMs, q) : 0f) : Clamp01(1f - q / cutMs);
        float stopT = natural ? (stopAt - firedAt) * 1000f : cutAt >= 0f ? (cutAt - firedAt) * 1000f : float.NaN;

        DrawGround(ground, ms, t, on, now);
        Marks(body, now);
        EnterField(body, clipFloor);
        if (!fired)
        {
            Preview(body, ms);
            WindupC(body, ms);
            ShownWidth = 0f;
        }
        else
        {
            ShownWidth = on > 0f ? Width(t, on) : 0f;
            if (on > 0f) Beam(body, t, on);
            BeamBody(body, ms, t, q, on, stopT, natural, now);
            BodyC(body, ms, t, q, on, natural, now);
        }
        DrawMiniPreviews(body);
        foreach (Mini e in minis)
            if (e.used)
                DrawMini(body, e, now);
        body.Restore();
        WallMarks(top, now);

        ground.End();
        body.End();
        top.End();
    }

    // 타격 박자(0.1초마다 1 → 0으로 꺼지는 값). t = 방출 뒤 ms.
    private float BeatAt(float t, float decayMs = 33f) => Exp(-((t + tickMs - firstTickMs) % tickMs) / decayMs);

    // 시안 drawBeam의 광선 폭: 방출 순간 터졌다가 제 폭으로 돌아오고 타격마다 살짝 부푼다.
    private float Width(float t, float fade)
    {
        float pop = (burstScale - 1f) * (1f - Smooth(0f, burstMs, t));
        return weaponWidth * fade * (.98f + .055f * BeatAt(t) + .55f * pop + .12f * (1f - Smooth(0f, settleMs, t)));
    }

    private static uint Blend(uint a, uint b, float t)
    {
        uint r = (uint)Lerp((a >> 16) & 255, (b >> 16) & 255, t), g = (uint)Lerp((a >> 8) & 255, (b >> 8) & 255, t), u = (uint)Lerp(a & 255, b & 255, t);
        return (r << 16) | (g << 8) | u;
    }

    // ---------- 그림: 바닥(시안 floorC · backLightA의 파괴 광선 부분) ----------
    private void DrawGround(RailFxCanvas c, float ms, float t, float on, float now)
    {
        c.Neon = 0;
        if (firedAt < 0f)
        {
            // 준비: 총구 아래 바닥에 푸른 빛이 고이고 굵은 방전마다 번쩍인다(정적 전까지는 잘게 떨린다)
            float u = UnitT(ms / first), b = Floor(ms / 22f), calm = 1f - Smooth(.85f, .93f, u), flash = 0f;
            foreach (float when in IgniteAt)
            {
                float a = ms - when;
                if (a >= 0f) flash += Exp(-a / 70f);
            }
            c.FloorBand(muzzleFloor, ax.o.x - .3f * ax.sx, ax.o.y, .9f + 1.1f * u, Tint.Blue, (u * .3f + flash * .3f + .16f * u * calm * H(b, 381)) * L);
            return;
        }
        if (on > 0f)
        {
            float end = Min(ax.len, ax.blocked ? ax.len : 12f), beat = BeatAt(t);
            Vector2 e = ax.P(end, 0f);
            if (flatFloor) c.FloorBand(midFloor, (ax.o.x + e.x) / 2f, (ax.o.y + e.y) / 2f, Abs(e.x - ax.o.x) / 2f, Tint.Blue, on * (.42f + .1f * beat) * L);
            c.FloorBand(muzzleFloor, ax.o.x + .5f * ax.sx, ax.o.y, 1.3f, Tint.Blue, on * .45f * L);
        }
        foreach (Contact k in contacts)
        {
            if (!k.used) continue;
            float run = ((k.endedAt >= 0f ? k.endedAt : now) - k.bornAt) * 1000f, q = k.endedAt >= 0f ? (now - k.endedAt) * 1000f : -1f;
            float leave = q > 0f ? 1f - Smooth(1300f, ContactLife, q) : 1f;
            float hot = Smooth(0f, 500f, run) * (q > 0f ? Exp(-q / 700f) : 1f);
            c.FloorBand(k.floor, k.point.x, k.point.y, k.wall ? .9f : .75f, Tint.Orange, hot * .5f * L * leave);
            // 바닥에 떨어져 고인 녹은 방울
            if (D <= 0f || float.IsNaN(k.floor)) continue;
            float index = k.wall ? -1f : k.slot;
            for (int j = 0; j < PoolDrops; j++)
            {
                if (!k.poolSet[j]) continue;
                float born = 250f + 700f * H(index, j, 2), grown = Smooth(born, born + 150f, run);
                c.Dot(Tint.Orange, k.poolX[j], k.floor - .005f, .06f + .04f * H(index, j, 3), .025f, grown * (q > 0f ? Exp(-q / 600f) : 1f) * .85f * L * D);
                c.Dot(Tint.Ember, k.poolX[j], k.floor - .005f, .14f, .04f, grown * (q > 0f ? Exp(-q / 1200f) : 1f) * .45f * L * D * leave);
            }
        }
    }

    // ---------- 그림: 표적 자국(시안 dummyMarks의 파괴 광선 부분) ----------
    // 광선이 지나는 자리가 달아오르고 그을음이 남는다(표적을 따라간다). 시안의 더미 기준 값을 표적 판정 상자 크기에 맞춘다.
    private void Marks(RailFxCanvas c, float now)
    {
        c.Neon = 0;
        for (int n = 0; n < MaxContacts; n++)
        {
            Contact k = contacts[n];
            if (!k.used || k.gone || k.target == null) continue;
            float run = ((k.endedAt >= 0f ? k.endedAt : now) - k.bornAt) * 1000f, q = k.endedAt >= 0f ? Max(0f, (now - k.endedAt) * 1000f) : 0f;
            float leave = 1f - Smooth(1300f, ContactLife, q), hot = Smooth(0f, 500f, run) * Exp(-q / 650f), s = k.size;
            Vector2 at = Local((Vector2)k.target.position + k.markOffset);
            c.Save();
            c.Translate(at.x, at.y);
            c.Rotate(Atan2(k.f.y, k.f.x));
            c.Lighter = false;
            c.Dot(Tint.Soot, 0f, 0f, .8f * s, .55f * s, .42f * Smooth(0f, 1500f, run) * Min(1f, S + .3f) * leave);
            c.Lighter = true;
            c.Dot(Tint.Orange, 0f, 0f, .62f * s, .36f * s, hot * .7f * L);
            c.Dot(Tint.Ember, 0f, 0f, .8f * s, .5f * s, Smooth(0f, 500f, run) * Exp(-q / 1400f) * .55f * L * leave);
            for (int j = 0; j < 4; j++)
            {
                float lx = (H(k.slot, j, 5) - .5f) * .6f * s, ly = (H(k.slot, j, 6) - .5f) * .5f * s;
                c.Dot(Tint.Hot, lx, ly, .06f * s, .06f * s, Exp(-q / 240f) * Smooth(0f, 300f, run) * .8f * L);
            }
            c.Restore();
        }
        c.Lighter = true;
    }

    // ---------- 그림: 준비(시안 preview + previewC, windupC) ----------
    // 총구 빛 · 조여드는 방전 고리 · 모여드는 두 줄 · 가운데 예고선 · 발사 0.18초 전부터의 깜박임.
    private void Preview(RailFxCanvas c, float ms)
    {
        float u = Clamp01(ms / first), p = Smooth(0f, .15f, u), len = ax.len, reach = len * Ease(2.4f * u), t = ms - first;
        Enter(c, ax);
        c.Neon = 0;
        c.Glow(0f, 0f, .52f + u, .52f + u, BlueAura, p);
        c.Glow(0f, 0f, .16f + .64f * u, .16f + .64f * u, BlueLight, p);
        // 원본의 두 겹 코일 대신 들쭉날쭉한 방전 고리가 조여든다(정적 구간에는 안쪽 고리가 원본 코일로 가라앉는다)
        float b = Floor(ms / 26f), calm = 1f - Smooth(.85f, .93f, u);
        c.RoundCap = true;
        c.Neon = 1;
        c.ArcRing(0f, 0f, 1.41f - 1.05f * u, b + 800f, p * (.35f + .65f * calm), .018f, 8, .62f);
        c.ArcRing(0f, 0f, .57f + .48f * u, b + 850f, p * (.35f + .65f * calm), .014f, 6, .54f);
        c.Neon = 0;
        if (calm < 1f) Coils(c, .57f + .48f * u, -4f * u, p * (1f - calm), .54f, BlueAura, BlueEdge, BlueLight);
        c.RoundCap = false;
        for (int sign = -1; sign <= 1; sign += 2)
        {
            c.Streak(0f, sign * (.96f - .76f * u), reach, 0f, .026f, BlueEdge, p * .78f);
            for (int j = 0; j < 4; j++)
            {
                float k = (u * 2f + j / 4f) % 1f;
                c.Streak(2.5f * (1f - k), sign * .24f, .45f, 0f, .032f, BlueLight, p * k);
            }
        }
        c.Streak(0f, 0f, reach, 0f, .024f + u * u * .091f, BlueEdge, p);
        c.Streak(0f, 0f, reach, 0f, .016f + .025f * u, BlueLight, p);
        if (t >= -180f && FloorToInt(ms * .06f) % 2 == 0) c.Streak(0f, 0f, reach, 0f, .11f, White, .85f);
        if (ax.blocked) c.Glow(len, 0f, .36f, .7f, BlueEdge, u);
        c.Restore();
    }

    // 앞쪽 공기와 바닥에서 총구로 뛰어드는 아크, 레일 사다리 아크, 코어 과급, 총구의 백열점.
    private void WindupC(RailFxCanvas c, float ms)
    {
        float u = UnitT(ms / first), F = muzzleFloor, calm = 1f - Smooth(.85f, .93f, u), bucket = Floor(ms / 22f);
        float mx = ax.o.x, my = ax.o.y, p = Smooth(.15f, .85f, u) * calm, sx = ax.sx;
        c.Neon = 1;
        c.RoundCap = true;
        for (int j = 0; j < 4; j++)
        {
            if (H(bucket, j, 301) > .12f + .7f * p) continue;
            float ang = (H(bucket, j, 302) - .5f) * 2.8f, R = 1.4f + 1.6f * H(bucket, j, 303);
            float x0 = mx + Cos(ang) * R * sx, y0 = my + Sin(ang) * R;
            if (!float.IsNaN(F)) y0 = Min(F, y0);
            c.Arc(x0, y0, mx + .02f * sx, my + (H(bucket, j, 304) - .5f) * .3f, bucket * 37f + j, (.4f + .6f * p) * L * D, .013f + .01f * p);
            if (y0 >= F - .01f) c.Dot(Tint.Hot, x0, F - .02f, .14f, .05f, p * .7f * L);
        }
        if (hasGun)
        {
            EnterGun(c);
            // 레일 사다리 아크(뒤에서 앞으로, 점점 빨라진다)
            float period = 150f - 90f * Smooth(.2f, .85f, u), x = .4f + 1.35f * (ms % period / period);
            c.Arc(x, -.15f, x + .05f, .15f, bucket * 7f + 5f, (.35f + .65f * p) * calm * Smooth(.06f, .2f, u) * L * D, .014f);
            c.Dot(Tint.Blue, x, 0f, .2f, .22f, .4f * p * L);
            for (int i = 0; i < IgniteAt.Length; i++)
            {
                float a = ms - IgniteAt[i];
                if (a < 0f || a > 120f) continue;
                float f = (1f - a / 120f) * L, xx = .5f + 1.3f * Ease(a / 90f);
                c.Arc(xx, -.17f, xx + .04f, .17f, 3500f + i * 11f + Floor(a / 20f), f, .024f);
                c.Dot(Tint.Hot, xx, 0f, .2f, .26f, f * .8f);
                c.Dot(Tint.Blue, xx, 0f, .5f, .5f, f * .4f);
            }
            // 코어에서 레일로 튀는 아크
            for (int j = 0; j < 2; j++)
            {
                if (H(bucket, j, 311) > .1f + .6f * p) continue;
                float side = H(bucket, j, 312) < .5f ? -1f : 1f;
                c.Arc(0f, .1f * side, .5f + 1.1f * H(bucket, j, 313), side * (.2f + .35f * H(bucket, j, 314)), bucket * 23f + j, p * .9f * L * D, .013f);
            }
            for (int j = 0; j < 3; j++)
                c.Haze(.4f, 1.5f, -.22f - .08f * j, .012f + .012f * u, 7f + 2.5f * j, ms * .014f + j * 2f, .2f * u * Z * D, 0xdce9ff, .01f);
            float k = Smooth(.85f, .97f, u);
            c.Dot(Tint.Blue, 1.78f, 0f, .5f + .5f * u - .3f * k, .4f + .4f * u - .25f * k, u * .4f * L);
            c.Dot(Tint.Hot, 1.78f, 0f, .1f + .2f * u - .14f * k, .1f + .16f * u - .1f * k, (.3f + .7f * u) * L);
            c.Dot(Tint.Hot, 1.78f, 0f, .06f, .06f, k * .9f * L);
            c.Restore();
            // 코어 과급(실제 코어 자리)
            c.Dot(Tint.Blue, coreO.x, coreO.y, .4f + .5f * u, .4f + .5f * u, u * .5f * L);
            c.Dot(Tint.Pale, coreO.x, coreO.y, .14f + .22f * u, .14f + .22f * u, u * .8f * L);
        }
        // 바닥을 타고 총구 아래로 모여드는 전류
        if (F - my < 1.8f)
        {
            float b2 = Floor(ms / 30f);
            for (int j = 0; j < 3; j++)
            {
                if (H(b2, j, 321) > .1f + .6f * p) continue;
                float side = H(b2, j, 322) < .5f ? -1f : 1f, x0 = mx - .3f * sx + side * (.6f + 2.2f * H(b2, j, 323)), x1 = x0 - side * (.3f + .5f * H(b2, j, 324));
                c.Arc(x0, F - .02f, x1, F - .04f - .12f * H(b2, j, 325), b2 * 19f + j, p * .8f * L * D, .013f);
            }
        }
    }

    // ---------- 그림: 광선(시안 drawBeam의 발사 구간 — fluxC · outletC · 벽 끝 beamOutlet · 표적 섬광) ----------
    private void Beam(RailFxCanvas c, float t, float fade)
    {
        float width = Width(t, fade), len = ax.len, beat = BeatAt(t), w = width * .54f;
        Enter(c, ax);
        Flux(c, len, width, fade * BeamDim, t);
        FocusedBeam(c, len, width, fade, t);
        // 총구: 도는 코일 대신 깜박이는 방전 고리(옆에서 본 납작한 타원)
        c.Neon = 0;
        c.Glow(0f, 0f, w * 1.6f, w * 1.77f, BlueEdge, fade);
        c.Glow(0f, 0f, w * .78f, w * 1.44f, BlueLight, fade);
        c.RoundCap = true;
        c.Neon = 1;
        c.ArcRing(0f, 0f, w * 1.14f, Floor(t / 30f) + 700f, fade, .022f, 9, .31f);
        c.Neon = 0;
        Diamond(c, 0f, 1.58f * w, .062f * w, BlueLight, fade);
        if (ax.blocked) WallOutlet(c, len, width, t, fade);
        // 맞고 있는 표적마다 타격 박자에 맞춰 번쩍이는 세로 섬광
        for (int n = 0; n < MaxContacts; n++)
        {
            Contact k = contacts[n];
            if (!k.used || k.endedAt >= 0f || k.along > len) continue;
            c.Glow(k.along, 0f, .45f, 1.77f * half, 0xffaa54, beat * .64f * fade);
            Diamond(c, k.along, 1.5f * half, .046f, 0xfff9ca, fade * beat);
        }
        c.Restore();
    }

    // 시안 flux: 광선 몸통. 세로로 번지는 띠 위에 네 겹의 빛줄, 위아래 가장자리 선과 가장자리를 따라 흐르는 짧은 빛줄.
    private static void Flux(RailFxCanvas c, float len, float width, float power, float age, bool mini = false)
    {
        if (power < .002f || width <= .001f) return;
        uint edge = mini ? RoseEdge : BlueEdge, light = mini ? RoseLight : BlueLight, aura = mini ? RoseAura : BlueAura;
        c.Neon = 0;
        c.RoundCap = false;
        for (int i = 0; i < FluxStops.Length; i++) bandY[i] = width * (2.7f * FluxStops[i] - 1.35f);
        c.Band(0f, len, bandY, FluxAlphas, aura, .82f * power);
        c.Streak(0f, 0f, len, 0f, width * .78f, aura, power * .42f);
        c.Streak(0f, 0f, len, 0f, width * .53f, edge, power * .68f);
        c.Streak(0f, 0f, len, 0f, width * .31f, light, power);
        c.Streak(0f, 0f, len, 0f, width * .12f, White, power);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            float y = width * .5f * sign;
            c.Streak(0f, y, len, 0f, .033f * width, edge, power * .91f);
            c.Streak(0f, y * .79f, len, 0f, .015f * width, light, power * .72f);
            if (mini) continue;
            for (int j = 0; j < 5; j++)
            {
                float x = (age * .031f + 3.47f * j + (sign > 0 ? 1.74f : 0f)) % 17.35f;
                if (x >= len) continue;
                float d = Min(1.74f + .37f * Sin(j + sign), len - x);
                c.Streak(x, y * 1.08f, d, 0f, .027f, light, .71f * power);
                c.Streak(x, y * .63f, d * .57f, 0f, .049f, light, .45f * power);
            }
        }
    }

    // 사격실 실사형. 기존 광선에만 더하고 분홍색 추가타와 총구·착탄 효과의 광량은 유지한다.
    private void FocusedBeam(RailFxCanvas c, float len, float width, float fade, float t)
    {
        if (len <= 0f || width < .01f || fade < .005f) return;
        const uint blueFire = 0x125cff, edge = 0x499cff, ice = 0xacf2ff;
        float pulse = BeatAt(t, 34f) * .04f;
        for (int i = 0; i < FocusStops.Length; i++) bandY[i] = width * FocusStops[i];
        c.Band(0f, len, bandY, FocusAlphas, blueFire, .89f * fade);
        c.Streak(0f, 0f, len, 0f, width * (.39f + pulse), edge, .36f * fade);
        c.Streak(0f, 0f, len, 0f, width * (.21f + pulse), White, .89f * fade);

        // 총구보다 뒤에서 시작하는 섬광과 벽에 닿은 섬광만큼은 광선 양 끝에서 잘라 낸다.
        c.Save();
        c.Clip(1f, 0f, 0f);
        c.Clip(-1f, 0f, len);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            float side = sign * width;
            c.Streak(0f, side * .43f, len, 0f, width * .055f, edge, .66f * fade);
            c.Streak(0f, side * .49f, len, 0f, width * .018f, ice, .86f * fade);
            c.Streak(0f, side * .32f, len, 0f, width * .055f, ice, .79f * fade);
            c.Streak(0f, side * .555f, len, 0f, width * .028f, edge, .91f * fade);
            for (int j = 0; j < 3; j++)
            {
                float span = 4.1f + 1.65f * j, speed = .049f - .008f * j;
                float y = side * (.245f + .136f * j), d = span * (.4f + .12f * Sin(2.7f * j + t * .009f + sign));
                float start = (t * speed + 2.3f * j + sign * .81f + span) % span - span;
                for (float x = start; x < len; x += span)
                {
                    poly[0] = x; poly[1] = y;
                    poly[2] = x + d; poly[3] = y + side * .058f;
                    poly[4] = x + d + .36f; poly[5] = y;
                    poly[6] = x + d; poly[7] = y - side * .026f;
                    c.Polygon(ice, .8f * fade, poly);
                    c.Streak(x + d * .61f, y, d * .43f, 0f, width * .022f, White, .97f * fade);
                    if (j == 2) c.Glow(x + d, y, width * .51f, width * .14f, edge, .85f * fade);
                }
            }
        }
        c.Restore();
    }

    // 세로로 긴 마름모 섬광(x를 중심으로 위아래 tall, 좌우 thin)
    private static void Diamond(RailFxCanvas c, float x, float tall, float thin, uint color, float alpha)
    {
        poly[0] = x; poly[1] = -tall;
        poly[2] = x + thin; poly[3] = 0f;
        poly[4] = x; poly[5] = tall;
        poly[6] = x - thin; poly[7] = 0f;
        c.Polygon(color, alpha, poly);
    }

    // 시안 beamOutlet(벽 끝, 뒤집어 그린다): 빛 + 도는 코일 + 번져 나가는 압축파 고리 + 세로 섬광
    private static void WallOutlet(RailFxCanvas c, float x, float width, float age, float power)
    {
        float w = width * .54f;
        c.Save();
        c.Translate(x, 0f);
        c.Scale(-1f, 1f);
        c.Neon = 0;
        c.Glow(0f, 0f, w * 1.6f, w * 1.77f, BlueEdge, power);
        c.Glow(0f, 0f, w * .78f, w * 1.44f, BlueLight, power);
        c.RoundCap = true;
        Coils(c, w * 1.12f, age * .004f, power, .31f, BlueAura, BlueEdge, BlueLight);
        if (width > 1f)
        {
            for (int i = 0; i < 2; i++)
            {
                float t = (age / 356f + i * .5f) % 1f;
                Pressure(c, t * .77f, w * (1f + t * .7f), power * (1f - t) * .82f);
            }
            Diamond(c, 0f, 1.58f * w, .062f * w, BlueLight, power);
        }
        c.Restore();
    }

    // 시안 railPressure: 앞쪽 가장자리가 밝은 압축파 고리(옆에서 본 납작한 타원). 가로 그라디언트(옅은 청록 → 청록 → 흰 청록)를 16토막의 색 · 세기로 나눠 긋는다.
    private static void Pressure(RailFxCanvas c, float x, float radius, float strength)
    {
        if (strength <= 0f) return;
        const int cuts = 16;
        bool cap = c.RoundCap;
        c.RoundCap = false;
        for (int n = 0; n < cuts; n++)
        {
            float from = TAU * n / cuts, to = TAU * (n + 1) / cuts, g = (.34f * Cos((from + to) * .5f) + .36f) / .72f;
            uint color = g < .63f ? BlueEdge : Blend(BlueEdge, BlueLight, (g - .63f) / .37f);
            float a = strength * (g < .63f ? Lerp(.133f, 1f, g / .63f) : 1f);
            c.Ring(x, 0f, radius, .13f * radius, color, a * .24f, .34f, from, to);
            c.Ring(x, 0f, radius, .044f * radius, color, a, .34f, from, to);
        }
        c.RoundCap = cap;
    }

    // ---------- 그림: 광선 둘레의 디테일(시안 beamBody — 포구 불꽃 분수 · 방출 순간 포구 불꽃 · 코어 잔열은 안 C에서 뺀다) ----------
    private void BeamBody(RailFxCanvas c, float ms, float t, float q, float on, float stopT, bool natural, float now)
    {
        float view = Min(ax.len, 14f), rimMin = half + .1f;
        c.Neon = 1;
        c.RoundCap = true;
        // 끝난 뒤: 레일 옆 배기구에서 짧게 뿜고 떠오르는 증기(시안 gunDetail — 세상에 남는다)
        if (natural && q >= 0f && q < 1300f && S > 0f && hasGun)
            for (int sign = -1; sign <= 1; sign += 2)
            {
                int bit = sign > 0 ? 1 : 0;
                Vector2 at = steamSet ? steamAt[bit] : GunPoint(.55f, .24f * sign);
                float dir = steamSet ? steamDir[bit] : GunDir(sign * PI / 2f);
                c.Smokes(Emitter.Smoke(520f + bit, 5f, at.x, at.y, dir, .7f, 1.5f, 3.5f, 550f, 1100f, 6f, 1.6f, .12f, .7f, .2f * S * 1.2f, SmokeLit, 120f), q, 1f);
            }

        Enter(c, ax);
        // 광선 표면 열 아지랑이(끝난 뒤에는 위로 떠오르며 흩어진다)
        float surf = (on > 0f ? on : natural ? Exp(-Max(0f, q) / 420f) : 0f) * Z;
        if (surf > .01f)
        {
            bool after = natural && q > 0f;
            float rise = after ? -q * .0012f : 0f;
            for (int j = 0; j < 4; j++)
            {
                int pair = j >> 1;
                float side = (j & 1) != 0 ? -1f : 1f, off = side * (half + .02f + .16f * pair) + rise;
                c.Haze(.6f, view - .6f, off, .035f + .02f * pair, 1.6f + .5f * j, ms * .014f * (1f + .2f * j) + j * 1.7f, .22f * surf * (after ? .8f : 1f),
                    pair != 0 ? 0xffe6c4u : 0xdce9ffu, .013f);
            }
        }
        // 끝난 뒤: 축을 따라 열선이 식는다
        if (natural && q > 0f && q < 900f)
        {
            float u = q / 900f;
            uint color = u < .3f ? ORANGE : u < .65f ? 0xe0642au : EMBER;
            c.Line(0f, 0f, view, 0f, .06f * (1f - .5f * u), color, .5f * (1f - Smooth(.35f, 1f, u)) * Smooth(0f, 120f, q) * L, .08f);
            c.Line(0f, 0f, view, 0f, .32f, color, .1f * (1f - u) * L, .08f);
        }
        c.Restore();
        // 끝난 뒤: 축을 따라 가는 연기가 오른다
        if (natural && q > 0f && q < 1100f && S > 0f)
        {
            int count = CeilToInt(view / .7f);
            for (int j = 0; j < count; j++)
            {
                Vector2 at = ax.P((j + .5f) * view / count, 0f);
                c.Smokes(Emitter.Smoke(1300f + j, 2f, at.x, at.y, -PI / 2f, .8f, .4f, 1f, 650f, 1050f, 4f, 1.2f, .35f, 1.2f, .2f * S, SmokeLit, 220f, .4f, .6f), q, 1f);
            }
        }
        // 광선 위아래 가장자리를 따라 흘러가는 작은 불씨(표면이 타는 느낌을 빛 밖에서)
        if (on > 0f && D > 0f)
        {
            Enter(c, ax);
            int count = CeilToInt(view / 2.5f);
            for (int side = -1; side <= 1; side += 2)
                for (int j = 0; j < count; j++)
                {
                    float seed = 1450f + (side > 0 ? 1f : 0f), sp = 3.5f + 3f * H(seed, j, 1), cycle = view / sp * 1000f;
                    float ph = (t + H(seed, j, 2) * cycle) % cycle, x = ph / cycle * view;
                    float y = side * (half + .06f + .14f * H(seed, j, 3)) - .15f * x / view;
                    float fl = (.55f + .45f * Sin(t * .05f + j * 2.1f + H(seed, j, 4) * 6f)) * Smooth(0f, 1f, x) * Smooth(0f, 1.5f, view - x);
                    c.Line(Max(0f, x - .3f), y + .02f, x, y, .018f, ORANGE, on * fl * .75f * L * D);
                    c.Dot(Tint.Orange, x, y, .05f, .05f, on * fl * .9f * L * D);
                    c.Dot(Tint.Hot, x, y, .022f, .022f, on * fl * .8f * L * D);
                }
            c.Restore();
        }
        // 표적 · 벽 접촉점: 용융 비산, 녹은 방울, 연기 기둥, 접촉면 용융 광
        for (int ci = 0; ci < contacts.Length; ci++) ContactFx(c, contacts[ci], ci, rimMin, now);

        if (S > 0f)
        {
            // 뒤쪽 배기구: 방출 순간 위아래 뒤로 증기를 내뿜고, 유지되는 동안 가늘게 이어지다가, 끝나면 한 번 크게 뿜는다
            if (hasGun)
                for (int side = -1; side <= 1; side += 2)
                {
                    int bit = side > 0 ? 1 : 0;
                    if (t < 700f)
                    {
                        Vector2 v = ventSet ? ventAt[bit] : GunPoint(.3f, .26f * side);
                        float dir = ventSet ? ventDir[bit] : GunDir(PI - side * .55f);
                        c.Smokes(Emitter.Smoke(1660f + bit, 5f, v.x, v.y, dir, .35f, 6f, 13f, 240f, 460f, 7f, .8f, .12f, .7f, .3f * S, SmokeLit, 30f), t, 1f);
                    }
                    if (ventTrack[bit].Any)
                    {
                        Emitter held = Emitter.Smoke(1680f + bit, 0f, 0f, 0f, heldDir[bit], .4f, 3f, 7f, 300f, 560f, 6f, 1f, .1f, .55f, .16f * S, SmokeLit);
                        held.every = 120f;
                        held.until = stopT;
                        held.track = ventTrack[bit];
                        c.Smokes(held, t, 1f);
                    }
                    if (natural && q >= 0f && q < 1100f)
                    {
                        Vector2 e = endSet ? endAt[bit] : GunPoint(.3f, .26f * side);
                        float dir = endSet ? endDir[bit] : GunDir(PI - side * .55f);
                        c.Smokes(Emitter.Smoke(1690f + bit, 6f, e.x, e.y, dir, .5f, 5f, 11f, 450f, 900f, 6f, 1.3f, .15f, .9f, .28f * S, SmokeLit, 50f), q, 1f);
                    }
                }
            // 광선 아래 바닥(광선이 바닥 가까이 수평에 가까울 때): 방출 순간 먼지가 양쪽으로 터지고, 유지되는 동안 광선 방향으로 쓸려 간다
            float F0 = muzzleFloor0;
            if (F0 - ax0.o.y < half + .8f && Abs(ax0.f.y) < .35f)
            {
                if (t < 1000f)
                    for (int back = 0; back <= 1; back++)
                    {
                        float dir = (back != 0) == (ax0.sx > 0f) ? PI : 0f;
                        c.Smokes(Emitter.Smoke(1640f + back, 5f, ax0.o.x - .1f * ax0.sx, F0 - .07f, dir, .3f, back != 0 ? 4f : 5f, back != 0 ? 9f : 12f,
                            520f, 950f, 5f, .35f, .2f, .95f, .24f * S, SmokeLit, 60f, .5f), t - 15f, 1f);
                    }
                if (Abs(ax.f.y) < .35f && dustTrack.Any)
                {
                    Emitter sweep = Emitter.Smoke(1670f, 0f, 0f, 0f, ax.sx > 0f ? 0f : PI, .25f, 5f, 11f, 500f, 900f, 4f, .3f, .18f, .8f, .15f * S, SmokeLit, 0f, 1.4f);
                    sweep.every = 95f;
                    sweep.until = stopT;
                    sweep.track = dustTrack;
                    c.Smokes(sweep, t, 1f);
                }
            }
        }
        // 종료: 총구 레일 끝에서 식은 방울이 떨어진다
        if (natural && q >= 0f && q < 1300f && N > 0f)
            for (int j = 0; j < EndDrops; j++)
            {
                if (!dropSet[j]) continue;
                float age = q - (40f + 110f * j + 50f * H(j, 61));
                if (age < 0f) continue;
                var p = new Particle
                {
                    life = 700f + 300f * H(j, 62), x = dropAt[j].x, y = dropAt[j].y, vx = (.2f + .4f * H(j, 64)) * dropSx[j], vy = .3f, k = 2f, g = 9f, e = .08f
                };
                c.Spark(p, age, muzzleFloor, .02f, L, 30f, .25f, 0f, H(j, 9, 63), H(j, 10, 63));
            }
    }

    // 접촉점 하나: 위아래 뒤쪽으로 갈라져 튀는 용융 비산, 접촉면을 타고 떨어지는 녹은 방울, 광선 가장자리에서 오르는 연기, 접촉면 용융 광.
    // 시계는 접촉점마다 따로 간다(t = 닿기 시작한 뒤, q = 접촉이 끝난 뒤). 불꽃 · 연기는 태어난 순간의 접촉점에서 나온다.
    private void ContactFx(RailFxCanvas c, Contact k, int ci, float rimMin, float now)
    {
        if (!k.used) return;
        bool wall = k.wall, ended = k.endedAt >= 0f;
        float t = (now - k.bornAt) * 1000f, stopT = ended ? (k.endedAt - k.bornAt) * 1000f : float.NaN, q = ended ? (now - k.endedAt) * 1000f : -1f;
        float run = ended ? Min(t, stopT) : t, seed = 1700f + ci * 97f, F = k.floor;
        bool deeper = Deeper(F);
        if (deeper) Refield(c, F);
        if (N > 0f)
        {
            float rate = (wall ? 11f : 19f) / Max(N, .05f);
            int last = FloorToInt(run / rate);
            for (int n = Max(0, FloorToInt((t - 820f) / rate)); n <= last; n++)
            {
                float age = t - n * rate, up = H(seed, n, 20) < .58f ? -1f : 1f, off = up * (.25f + .75f * H(seed, n, 21));
                Vector2 at = k.track.At(n * rate) - k.f * .05f + k.n * (off * .9f);
                Emitter o = Emitter.Sparks(seed, 0f, at.x, at.y, k.Dir(PI - up * (wall ? .55f : .8f)), wall ? 1.6f : 1.2f, 5f, wall ? 18f : 16f, 300f, 780f,
                    2.8f, 26f, 0f, .03f, F);
                Particle p = Launch(o, n);
                p.delay = 0f;
                c.Spark(p, age, F, .03f, L, 16f, .12f);
            }
        }
        if (D > 0f)
        {
            int drip = FloorToInt(run / 90f);
            float s3 = seed + 3f;
            for (int n = Max(0, FloorToInt((t - 1100f) / 90f)); n <= drip; n++)
            {
                float age = t - n * 90f, life = 700f + 500f * H(s3, n, 1);
                if (age < 0f || age > life) continue;
                Vector2 at = k.track.At(n * 90f) + k.f * (wall ? 0f : (H(s3, n, 2) - .5f) * .3f) + k.n * ((H(s3, n, 3) - .3f) * .9f);
                var p = new Particle { seed = s3, index = n, life = life, x = at.x, y = at.y, vx = (-.15f - .4f * H(s3, n, 4)) * k.sx, vy = .2f, k = 2.4f, g = 9f, e = .1f };
                c.Spark(p, age, F, .02f, L * D, 32f, .3f);
            }
        }
        if (S > 0f)
        {
            // 연기는 접촉점 위쪽 광선 가장자리에서 나와 광선 진행 방향으로 비스듬히 찢긴다(벽은 면에서 되밀린다)
            Vector2 a = wall ? k.wallOut * .2f + new Vector2(0f, -rimMin * Abs(k.wallOut.x)) : new Vector2(.1f * k.sx, -rimMin);
            Emitter lit = Emitter.Smoke(seed + 5f, 0f, a.x, a.y, -PI / 2f, .6f, 1f, 2.2f, 1000f, 1600f, 3f, 2.2f, .22f, 1.5f, .24f * S, SmokeLit, 0f, .6f, .15f);
            lit.every = 60f;
            lit.until = stopT + 250f;
            lit.lift = .9f;
            lit.wind = (wall ? -.3f : .5f) * k.sx;
            lit.track = k.track;
            c.Smokes(lit, t, 1f);
            Vector2 b = wall ? k.wallOut * .1f + new Vector2(0f, -(rimMin - .1f) * Abs(k.wallOut.x)) : new Vector2(.15f * k.sx, -rimMin + .1f);
            Emitter soot = Emitter.Smoke(seed + 6f, 0f, b.x, b.y, -PI / 2f, .6f, .5f, 1.1f, 800f, 1200f, 4f, 1.2f, .25f, 1.1f, .2f * S, SmokeSoot, 0f, .4f);
            soot.every = 140f;
            soot.until = stopT;
            soot.lift = .4f;
            soot.wind = (wall ? -.2f : .35f) * k.sx;
            soot.track = k.track;
            c.Smokes(soot, t, 1f);
        }
        // 접촉면 용융 광(빛 아래에 깔리고, 끝난 뒤 식는다)
        float leave = q > 0f ? 1f - Smooth(1300f, ContactLife, q) : 1f, heat = Smooth(0f, 350f, run);
        c.Save();
        c.Translate(k.point.x, k.point.y);
        c.Rotate(Atan2(k.f.y, k.f.x));
        c.Dot(Tint.Orange, 0f, 0f, .4f, .75f * half, heat * (q > 0f ? Exp(-q / 500f) : 1f) * .38f * L);
        c.Dot(Tint.Ember, 0f, 0f, .55f, .95f * half, heat * (q > 0f ? Exp(-q / 1100f) : 1f) * .3f * L * leave);
        c.Restore();
        if (deeper) Refield(c, clipFloor);
    }

    // ---------- 그림: 안 C의 방전(시안 bodyC) ----------
    private void BodyC(RailFxCanvas c, float ms, float t, float q, float on, bool natural, float now)
    {
        float bucket = Floor(ms / 26f);
        c.Neon = 1;
        c.RoundCap = true;
        Enter(c, ax);
        // 방출 순간: 총구 테두리에서 뒤 · 바깥으로 터지는 방전 관(0.15초)
        if (t < 150f)
        {
            float bb = Floor(t / 22f), a = (t < 50f ? 1f : 1f - (t - 50f) / 100f) * L;
            for (int j = 0; j < 8; j++)
            {
                float side = (j & 1) != 0 ? -1f : 1f, ang = side * (1.5f + 1.1f * H(bb, j, 331)), R = 1.2f + 1.3f * H(bb, j, 332), y0 = side * (half + .02f);
                c.Arc(.1f, y0, .1f + Cos(ang) * R, y0 + Sin(ang) * R, 3600f + bb * 9f + j, a * D, .022f);
            }
        }
        // 유지: 총구 테두리에서 짧게 튀는 방전(광선 밖, 총구 근처에서만)
        if (on > 0f)
            for (int j = 0; j < 3; j++)
            {
                if (H(bucket, j, 341) > .55f) continue;
                float side = H(bucket, j, 342) < .5f ? -1f : 1f, ang = side * (1.2f + 1.2f * H(bucket, j, 343)), R = .5f + .7f * H(bucket, j, 344);
                float x0 = .05f + .5f * H(bucket, j, 345), y0 = side * (half + .04f);
                c.Arc(x0, y0, x0 + Cos(ang) * R, y0 + Sin(ang) * R, bucket * 29f + j, on * .85f * L * D, .015f);
            }
        c.Restore();
        // 접촉점: 광선 위 가장자리에서 표적 몸 위로 튀는 전류와 표적 발치 바닥을 타는 전류
        if (on > 0f)
            for (int ci = 0; ci < contacts.Length; ci++)
            {
                Contact k = contacts[ci];
                if (!k.used || k.endedAt >= 0f) continue;
                bool deeper = Deeper(k.floor);
                if (deeper) Refield(c, k.floor);
                for (int j = 0; j < 2; j++)
                {
                    if (H(bucket, ci, j, 351) > .6f) continue;
                    float x0 = k.point.x + (H(bucket, ci, j, 353) - .5f) * .5f, y0 = k.point.y - half - .05f;
                    c.Arc(x0, y0, x0 + (H(bucket, ci, j, 354) - .5f) * 1.2f, y0 - .5f - .8f * H(bucket, ci, j, 355), bucket * 41f + ci * 7f + j, on * .8f * L * D, .014f);
                }
                float F = k.floor;
                if (F - k.point.y < 3f && H(bucket, ci, 356) < .5f)
                {
                    float x0 = k.point.x - (.2f + 1.2f * H(bucket, ci, 357)) * k.sx;
                    c.Arc(x0, F - .02f, x0 - (.3f + .5f * H(bucket, ci, 358)) * k.sx, F - .05f - .12f * H(bucket, ci, 359), bucket * 43f + ci, on * .7f * L * D, .013f);
                }
                if (deeper) Refield(c, clipFloor);
            }
        // 종료: 총과 바닥에 남은 방전
        if (!natural || q < 0f || q >= 600f) return;
        float p = 1f - q / 600f, b2 = Floor(ms / 30f);
        if (hasGun && gunShown)
        {
            EnterGun(c);
            for (int j = 0; j < 2; j++)
            {
                if (H(b2, j, 361) > p) continue;
                float x = .5f + 1.2f * H(b2, j, 362), side = H(b2, j, 363) < .5f ? -1f : 1f;
                c.Arc(x, .15f * side, x + .2f + .4f * H(b2, j, 364), side * (.4f + .4f * H(b2, j, 365)), b2 * 17f + j, p * .9f * L * D, .014f);
            }
            c.Restore();
            c.Dot(Tint.Blue, coreO.x, coreO.y, .4f, .4f, Exp(-q / 300f) * .5f * L);
        }
        if (muzzleFloor - ax.o.y < 1.8f)
            for (int j = 0; j < 3; j++)
            {
                if (H(b2, j, 371) > p * .8f) continue;
                float x0 = ax.o.x + 3.5f * H(b2, j, 372) * ax.sx, x1 = x0 + (H(b2, j, 373) - .5f) * 1.2f;
                c.Arc(x0, muzzleFloor - .02f, x1, muzzleFloor - .04f - .12f * H(b2, j, 374), b2 * 23f + j, p * .8f * L * D, .013f);
            }
    }

    // ---------- 그림: 충전 소형 광선(시안 drawBeam · miniBeamDetail) ----------
    private void DrawMiniPreviews(RailFxCanvas c)
    {
        for (int i = 0; i < previews.Length; i++)
        {
            RailEchoShot shot = previews[i];
            if (shot == null || !shot.isActiveAndEnabled || !shot.IsSummoning || !shot.UsesSkillFx)
            {
                previews[i] = null;
                continue;
            }
            float u = Smooth(0f, 1f, shot.SummonProgress);
            Axis ax = MakeAxis(Local(shot.Emitter), LocalDir(shot.transform.right), 7f, false);
            Enter(c, ax);
            c.Neon = 0;
            c.RoundCap = false;
            Coils(c, .42f - .19f * u, 0f, u, .59f, RoseAura, RoseEdge, RoseLight);
            c.Streak(0f, 0f, ax.len * u, 0f, .024f, RoseEdge, .73f * u);
            c.Glow(0f, 0f, .47f, .47f, RoseEdge, u);
            c.Restore();
        }
    }

    private static void MiniOutlet(RailFxCanvas c, float x, float width, float age, float power)
    {
        float w = .54f * width;
        c.Save();
        c.Translate(x, 0f);
        if (x > 0f) c.Scale(-1f, 1f);
        c.Glow(0f, 0f, w * 1.6f, w * 1.77f, RoseEdge, power);
        c.Glow(0f, 0f, w * .78f, w * 1.44f, RoseLight, power);
        Coils(c, w * 1.12f, age * .004f, power, .31f, RoseAura, RoseEdge, RoseLight);
        c.Restore();
    }

    private void DrawMini(RailFxCanvas c, Mini e, float now)
    {
        float age = (now - e.firedAt) * 1000f;
        if (age < 0f) return;
        float hold = e.hold, seed = 2100f + e.n * 13f + e.i, view = Min(e.ax.len, 13f), w = 2f * e.peak, deep = e.floor;
        for (int index = 0; index < e.hitCount; index++) deep = Lowest(deep, e.hitFloor[index]);
        bool deeper = Deeper(deep);
        c.Neon = 0;
        c.RoundCap = true;
        if (deeper) Refield(c, deep);
        if (age < hold)
        {
            float p = 1f - Smooth(e.holdOnly, hold, age);
            Enter(c, e.ax);
            if (e.drawCore)
            {
                float width = 2f * Lerp(e.peak, e.thin, Smooth(0f, e.settle, age));
                float power = p * Lerp(e.powerBurst, e.powerHold, Smooth(0f, e.burst, age));
                Flux(c, e.ax.len, width, power, age, true);
                MiniOutlet(c, 0f, width, age, p);
                if (e.ax.blocked) MiniOutlet(c, e.ax.len, width, age, p);
                c.RoundCap = true;
            }
            for (int side = -1; side <= 1; side += 2) c.Haze(.3f, view - .3f, side * w * .78f, .02f, 2.4f, age * .016f + side, .2f * p * Z, 0xffe2f2, .011f);
            c.Restore();
        }
        Vector2 at = e.ax.P(.1f, 0f);
        c.Sparks(Emitter.Sparks(seed, 5f, at.x, at.y, e.ax.a + PI, 2.6f, 2f, 8f, 180f, 400f, 3.2f, 24f, 20f, .02f, e.floor, 11f), age, N, L * .8f);
        for (int index = 0; index < e.hitCount; index++)
        {
            Vector2 hit = e.ax.P(e.hitAlong[index], 0f);
            c.Sparks(Emitter.Sparks(seed + 5f + index, 6f, hit.x, hit.y, e.ax.sx > 0f ? PI - .3f : .3f, 2.2f, 2f, 9f, 200f, 460f, 3.3f, 26f, 120f, .022f,
                e.hitFloor[index], 12f, .2f), age, N, L * .8f);
        }
        // 끝난 뒤 짧게 식는 열선
        if (age > hold * .6f && age < hold + 450f)
        {
            float u = UnitT((age - hold * .6f) / (450f + hold * .4f));
            Enter(c, e.ax);
            c.Line(0f, 0f, view, 0f, .024f, u < .4f ? ORANGE : EMBER, .32f * (1f - u) * L * D, .1f);
            c.Restore();
        }
        if (deeper) Refield(c, clipFloor);
    }

    // ---------- 그림: 막힌 면의 자국(시안 wallMarks의 파괴 광선 부분) ----------
    // 그을음과 달아오른 용융 자국. 쏘는 동안 달아올라 있다가 꺼진 뒤 식는다. 방울은 세운 면에서만 면을 따라 아래로 흐른다.
    private void WallMarks(RailFxCanvas c, float now)
    {
        Contact k = contacts[WallSlot];
        if (!k.used) return;
        float t = (now - k.bornAt) * 1000f, cool = k.endedAt >= 0f ? Max(0f, (now - k.endedAt) * 1000f) : 0f;
        float leave = 1f - Smooth(1300f, ContactLife, cool), warm = Smooth(0f, 200f, t), glow = (cool > 0f ? Exp(-cool / 500f) : 1f) * warm;
        c.Neon = 0;
        c.RoundCap = true;
        c.Save();
        c.Translate(k.wallEnd.x, k.wallEnd.y);
        c.Rotate(k.turn);   // +x = 면 안쪽
        c.Lighter = false;
        c.Dot(Tint.Soot, .14f, 0f, .36f, .62f, .55f * Smooth(0f, 90f, t) * Min(1f, S + .3f) * leave);
        c.Lighter = true;
        c.Dot(Tint.Hot, .04f, 0f, .07f, .12f, glow * .7f * L);
        c.Dot(Tint.Orange, .08f, 0f, .16f, .26f, glow * .75f * L);
        c.Dot(Tint.Ember, .1f, 0f, .22f, .38f, (cool > 0f ? Exp(-cool / 1200f) : 1f) * warm * .55f * L * leave);
        c.Restore();
        if (D > 0f && k.steep)
        {
            float dt = Min(t, 600f) / 1000f, drop = .7f * dt * dt;
            var down = new Vector2(-k.wallOut.y, k.wallOut.x);
            if (down.y < 0f) down = -down;
            float x0 = k.wallEnd.x + k.wallOut.x * .03f + down.x * .03f, y0 = k.wallEnd.y + k.wallOut.y * .03f + down.y * .03f;
            c.Line(x0, y0, x0 + down.x * drop, y0 + down.y * drop, .016f, ORANGE, glow * .6f * L * D);
        }
        c.Lighter = false;
    }
}
