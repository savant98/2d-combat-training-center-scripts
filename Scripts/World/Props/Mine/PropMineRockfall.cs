using System;
using System.Collections.Generic;
using UnityEngine;

// 폐광 낙석(폐광 3차 누락 보완 A5 — 4차 승인 시안 '천장 광석 빈 출구 깔때기 슈트 + 공통 축 이중 클램셸(섹터) 게이트 + 걸쇠 폴 + 해제용 공압 실린더').
// 천장 면에 붙은 광석 빈 출구다(차지 3×1 — 루트 = 차지 가운데, 천장 면 = 루트 + ceilingLocal). 가장 낮은 점은 천장 아래 0.86칸(열림 0.74칸)이다.
//   대기(Armed): 날개 닫힘 · 폴이 오른쪽 날개 팔의 핀을 물고 붉은 폴 끝이 켜져 있다. 빈 안에 광석이 보인다.
//   → Player 몸통이 감지 구역(천장 아래 triggerTop ~ 감지 깊이(기본 6)칸 · 폭 2.2칸)에 들면 경고(Warning, 기본 0.8초): 폴이 30° 들리고 날개가 7° 벌어져
//     틈에 광석 2개가 보인다. 붉은 폴 끝이 커지고(1.8배 그림) 6Hz로 깜박이며, 틈에서 먼지 줄기와 작은 돌 7개(어둠 속 흰 점)가 떨어진다. 경고음 1회.
//   → 쏟아짐(Released): 날개 38° · 폴 40°로 열리고 붉은 빛은 꺼진다. 광석 덩이 a·b·c가 출구 아래에서 가로 −1.4·0·+1.4칸/초로 떨어진다(가속 34 · 최고 24칸/초).
//     덩이는 고체 받침(지형·고체 Prop — OneWay는 지나간다)이나 폐광 레일 윗면에 닿으면 부서진다. 대상당 한 번 피해(Player 20 · 적 80 기본)를 주고, 맞힌 덩이도 부서진다.
//   → 비움(Spent): 열린 채 비어 있다. 다시 작동하지 않고 방 기록(IDungeonPropMemory 값 1)에 남아 다시 들어와도 빈 채로 선다.
// - 물리 판정은 루트 RaycastMotor2D(정적 질의 전용 — 몸통 없음)만 쓴다. 감지 = Player 몸통 Collider.bounds(PropHazardKit.TryPlayerBody — 물리 질의 없음).
//   착지 = 물리 틱마다 덩이 아랫점이 지난 구간에 RaycastEnvironment(Platform — OneWay는 지나간다)와 레일 기하(MineRailNetwork.TryLand — 물리 질의 없음).
//   피해 = 덩이가 지난 구간을 덮는 상자(덩이 그림 덮개의 85%)를 OverlapAttackBox(PropHazardKit.OverlapBox)로 묻는다.
// - 움직이는 것은 표시 부품(날개·폴 회전, 덩이 이동·회전)뿐이다. Scale은 쓰지 않는다.
// - 방 클리어 정지(IDungeonRoomHazard): 폐광 던전은 함정이 멈추지 않는다(HazardsAlwaysOn). 다른 Wave에서는 감지·피해를 그 호출에서 끄고, 외형은 정전 물결 차례에
//   대기 = 붉은 빛 끔, 경고 중 = 닫힌 자세로 돌아감, 쏟아지는 중 = 덩이가 그 자리에서 부서짐(피해 없음). 정지를 풀면 대기일 때만 감지를 다시 켠다.
// - 소리(새 음원 없음 — 기존 낙석 구조물의 효과음을 임시로 쓴다, 청취 후보는 따로 고른다): 경고(걸쇠 풀림)·쏟아짐·덩이 충돌.
// - 던전 컷씬(DungeonCutsceneDirector.AnyPlaying) 동안과 꺼낸 뒤 유예 시간에는 감지하지 않는다.
// - 매 프레임 할당 없음: 피해 질의는 미리 잡은 배열·HashSet을 다시 쓴다.
[DisallowMultipleComponent]
public sealed class PropMineRockfall : MonoBehaviour, IDungeonPropPart, IDungeonPropSettings, IDungeonRoomHazard, IDungeonPropMemory
{
    public enum Stage { Armed, Warning, Released, Spent }

    public const string EnemyDamageKey = "rockEnemyDamage";
    public const string WarningKey = "rockWarning";
    public const string GraceKey = "rockGrace";
    public const string DepthKey = "oreTriggerDepth";
    public const int ChunkCount = 3;
    public const float MinDepth = 2f, MaxDepth = 12f;

    [Header("배치 기본값")]
    [SerializeField, Min(0f)] private float damage = 20f;
    [SerializeField, Min(0f)] private float enemyDamage = 80f;
    [SerializeField, Min(.2f), Tooltip("감지 뒤 경고(폴 들림·틈 벌어짐·붉은 깜박임) 시간(초). 끝나면 게이트가 열려 광석이 쏟아진다.")] private float warningTime = .8f;
    [SerializeField, Min(0f), Tooltip("꺼낸 뒤 감지하지 않는 시간(초).")] private float grace = .8f;
    [SerializeField, Min(1f), Tooltip("감지 구역 아래 끝(천장 면 아래 칸).")] private float triggerDepth = 6f;

    [Header("기하(칸 — 천장 면 기준)")]
    [SerializeField, Tooltip("천장 면 가운데(루트 기준). 차지 3×1의 윗변.")] private Vector2 ceilingLocal = new Vector2(0f, .5f);
    [SerializeField, Min(0f), Tooltip("감지 구역 위 끝(천장 면 아래 칸).")] private float triggerTop = .9f;
    [SerializeField, Min(.1f), Tooltip("감지 구역 반폭(칸).")] private float triggerHalfWidth = 1.1f;
    [SerializeField, Tooltip("덩이 a·b·c가 나오는 자리(천장 면 기준).")] private Vector2[] chunkStart = { new Vector2(-.22f, -.84f), new Vector2(0f, -.9f), new Vector2(.22f, -.84f) };
    [SerializeField, Tooltip("덩이 가로 속도(칸/초).")] private float[] chunkSpeedX = { -1.4f, 0f, 1.4f };
    [SerializeField, Tooltip("덩이 회전 속도(°/초 — 표시만).")] private float[] chunkSpin = { 230f, -160f, 260f };
    [SerializeField, Tooltip("덩이 피해·착지 상자(그림 덮개의 85%, 칸).")] private Vector2[] chunkBox = { new Vector2(.3f, .27f), new Vector2(.29f, .2f), new Vector2(.3f, .26f) };
    [SerializeField, Min(1f)] private float gravity = 34f;
    [SerializeField, Min(1f)] private float maxFallSpeed = 24f;
    [SerializeField, Min(1f), Tooltip("받침을 못 찾을 때 덩이가 사라지는 낙하 거리(칸).")] private float maxDrop = 48f;
    [SerializeField] private LayerMask playerMask;
    [SerializeField] private LayerMask enemyMask;
    [SerializeField] private LayerMask floorMask;

    [Header("자세(°)")]
    [SerializeField] private float leafWarn = 7f;
    [SerializeField] private float leafOpen = 38f;
    [SerializeField] private float pawlWarn = 30f;
    [SerializeField] private float pawlOpen = 40f;
    [SerializeField, Min(.01f), Tooltip("대기 → 경고 자세로 바뀌는 시간(초).")] private float crackTime = .08f;
    [SerializeField, Min(.01f), Tooltip("경고 → 열림 자세로 바뀌는 시간(초).")] private float openTime = .14f;
    [SerializeField, Min(.05f), Tooltip("정지 신호 때 경고 자세에서 닫힌 자세로 돌아가는 시간(초).")] private float haltSettle = .2f;
    [SerializeField, Min(1f), Tooltip("경고 중 붉은 폴 끝 깜박임(Hz).")] private float blinkHz = 6f;
    [SerializeField, Min(0), Tooltip("경고 동안 떨어지는 작은 돌 수.")] private int warningPebbles = 7;
    [SerializeField, Min(.02f), Tooltip("경고 동안 틈에서 먼지 줄기를 내는 간격(초).")] private float dustInterval = .07f;

    [Header("부품")]
    [SerializeField, Tooltip("왼쪽 날개(축 = 공통 축 — 음의 Z로 열림).")] private Transform leafL;
    [SerializeField, Tooltip("오른쪽 날개(양의 Z로 열림).")] private Transform leafR;
    [SerializeField, Tooltip("걸쇠 폴(축 — 음의 Z로 들림).")] private Transform pawl;
    [SerializeField, Tooltip("광석 덩이 a·b·c(쏟아질 때만 켠다).")] private Transform[] chunks = Array.Empty<Transform>();
    [SerializeField, Tooltip("대기 때 빈 안에 보이는 광석.")] private Renderer[] oreHeld = Array.Empty<Renderer>();
    [SerializeField, Tooltip("경고 때 틈에 보이는 광석 2개.")] private Renderer[] oreGap = Array.Empty<Renderer>();
    [SerializeField, Tooltip("상태 덧층(흰 외곽) — 대기.")] private Renderer[] armedEdge = Array.Empty<Renderer>();
    [SerializeField, Tooltip("상태 덧층 — 경고.")] private Renderer[] warnEdge = Array.Empty<Renderer>();
    [SerializeField, Tooltip("상태 덧층 — 열림.")] private Renderer[] openEdge = Array.Empty<Renderer>();
    [SerializeField, Tooltip("붉은 폴 끝(대기 — 늘 켜짐).")] private Renderer[] tipOn = Array.Empty<Renderer>();
    [SerializeField, Tooltip("붉은 폴 끝(경고 — 큰 그림, 깜박임).")] private Renderer[] tipWarn = Array.Empty<Renderer>();
    [SerializeField, Tooltip("경고 때 틈에서 떨어지는 먼지 줄기.")] private ParticleSystem dustStream;
    [SerializeField, Tooltip("경고 때 떨어지는 작은 돌(흰 점).")] private ParticleSystem pebbles;
    [SerializeField] private ParticleSystem impactDebris;
    [SerializeField] private ParticleSystem impactDust;
    [SerializeField] private ParticleSystem impactSparks;

    [Header("소리")]
    [SerializeField] private SoundOptions warningSound;
    [SerializeField] private SoundOptions releaseSound;
    [SerializeField] private SoundOptions impactSound;
    [SerializeField, Range(0f, 1f)] private float impactVolume = .45f;

    private readonly WaveTrapDamage trapDamage = new WaveTrapDamage();
    private readonly HazardHalt halt = new HazardHalt();
    private readonly HashSet<Component> hitThisDrop = new HashSet<Component>();
    private readonly Vector2[] chunkOrigin = new Vector2[ChunkCount];
    private readonly Vector2[] chunkPrev = new Vector2[ChunkCount];
    private readonly Vector2[] chunkNow = new Vector2[ChunkCount];
    private readonly bool[] chunkLive = new bool[ChunkCount];
    private readonly bool[] chunkOnRail = new bool[ChunkCount];
    private readonly Vector2[] chunkLanding = new Vector2[ChunkCount];
    private Collider2D[] hits = new Collider2D[16];
    private Collider2D[] pending = new Collider2D[16];
    private RaycastMotor2D motor;
    private Quaternion leafLHome = Quaternion.identity, leafRHome = Quaternion.identity, pawlHome = Quaternion.identity;
    private Vector3[] particleHome = Array.Empty<Vector3>();
    private ParticleSystem[] particles = Array.Empty<ParticleSystem>();
    private float activeDamage, activeEnemyDamage, activeWarning, activeGrace, activeDepth;
    private Stage stage = Stage.Armed;
    private float stageTime, spawnTime, fallTime;
    private float poseLeaf, posePawl, poseFromLeaf, poseFromPawl;
    private int nextPebble;
    private float nextDust;
    private bool haltPosed;
    private bool cached;
    private bool live;
    private Action<float> write;

    public Stage CurrentStage => stage;
    public bool IsSpent => stage == Stage.Spent;
    public bool IsRunning => live && !halt.Halted && (stage == Stage.Armed || stage == Stage.Warning || stage == Stage.Released);
    public bool IsHalted => halt.Halted;
    /// <summary>이번 대여에서 쏟아진 수(0 또는 1 — 검사용).</summary>
    public int Drops { get; private set; }
    public int PlayerHits { get; private set; }
    public int EnemyHits { get; private set; }
    public int PropsCrushed { get; private set; }
    /// <summary>받침(지형·고체 Prop)에 닿아 부서진 덩이 수 · 레일에 닿아 부서진 덩이 수(검사용).</summary>
    public int GroundLandings { get; private set; }
    public int RailLandings { get; private set; }
    public float LastWarningTime { get; private set; } = -1f;
    public float LastReleaseTime { get; private set; } = -1f;
    public float LastHitTime { get; private set; } = -1f;
    public float LeafAngle => poseLeaf;
    public float PawlLift => posePawl;
    public bool RedLit => AnyEnabled(tipOn) || AnyEnabled(tipWarn);
    public bool WarnTipShown => AnyEnabled(tipWarn);
    public bool OreHeldShown => AnyEnabled(oreHeld);
    public bool OreGapShown => AnyEnabled(oreGap);
    public int LiveChunks { get { int n = 0; for (int i = 0; i < ChunkCount; i++) if (chunkLive[i]) n++; return n; } }
    public bool ChunkLive(int i) => i >= 0 && i < ChunkCount && chunkLive[i];
    public Vector2 ChunkPosition(int i) => i >= 0 && i < ChunkCount ? chunkNow[i] : Vector2.zero;
    public Vector2 ChunkLanding(int i) => i >= 0 && i < ChunkCount ? chunkLanding[i] : Vector2.zero;
    public bool ChunkLandedOnRail(int i) => i >= 0 && i < ChunkCount && chunkOnRail[i];
    /// <summary>천장 면 가운데(월드).</summary>
    public Vector2 CeilingPoint => transform.TransformPoint(ceilingLocal);
    /// <summary>감지 구역(월드 — 회전 0 기준 축 정렬).</summary>
    public Rect TriggerRect
    {
        get
        {
            Vector2 c = CeilingPoint;
            return Rect.MinMaxRect(c.x - triggerHalfWidth, c.y - activeDepth, c.x + triggerHalfWidth, c.y - triggerTop);
        }
    }

    private void Awake()
    {
        Cache();
        motor = GetComponent<RaycastMotor2D>();
        if (motor == null) motor = gameObject.AddComponent<RaycastMotor2D>();   // 정적 질의만 쓴다(몸통 없음)
        if (playerMask.value == 0) playerMask = LayerMask.GetMask("Player");
        if (enemyMask.value == 0) enemyMask = LayerMask.GetMask("Enemy");
        if (floorMask.value == 0) floorMask = LayerMask.GetMask("Platform");
    }

    private void Cache()
    {
        if (cached) return;
        cached = true;
        ReadSettings(WaveDeviceSettings.None);
        if (leafL != null) leafLHome = leafL.localRotation;
        if (leafR != null) leafRHome = leafR.localRotation;
        if (pawl != null) pawlHome = pawl.localRotation;
        particles = new[] { dustStream, pebbles, impactDebris, impactDust, impactSparks };
        particleHome = new Vector3[particles.Length];
        for (int i = 0; i < particles.Length; i++) particleHome[i] = particles[i] != null ? particles[i].transform.localPosition : Vector3.zero;
    }

    // ── IDungeonPropPart ─────────────────────────────

    public void OnPropSpawned(DungeonProp prop)
    {
        Cache();
        if (motor == null) motor = GetComponent<RaycastMotor2D>();
        live = true;
        write = null;
        halt.Reset();
        haltPosed = false;
        trapDamage.Cancel();
        spawnTime = Time.time;
        Drops = PlayerHits = EnemyHits = PropsCrushed = GroundLandings = RailLandings = 0;
        LastWarningTime = LastReleaseTime = LastHitTime = -1f;
        hitThisDrop.Clear();
        ClearParticles();
        EnterArmed();
    }

    public void OnPropReturning(DungeonProp prop)
    {
        live = false;
        write = null;
        trapDamage.Cancel();
        halt.Reset();
        haltPosed = false;
        ClearParticles();
        EnterArmed();
    }

    private void OnDisable() => trapDamage.Cancel();

    /// <summary>방 기록: 한 번 쏟아진 빈은 다시 들어와도 빈 채(열림)로 선다. 던전 밖에서는 부르지 않는다.</summary>
    public void BindMemory(bool has, float value, Action<float> writer)
    {
        write = writer;
        if (has && value > .5f && stage != Stage.Spent) EnterSpent();
        else if (!has && (stage == Stage.Released || stage == Stage.Spent)) write?.Invoke(1f);
    }

    // ── 단계 ─────────────────────────────

    /// <summary>검사용: 유예·감지를 건너뛰고 지금 경고를 시작한다. 정지 신호 중이거나 대기가 아니면 false.</summary>
    public bool Trigger()
    {
        if (!live || halt.Halted || stage != Stage.Armed) return false;
        BeginWarning();
        return true;
    }

    private void EnterArmed()
    {
        stage = Stage.Armed;
        stageTime = fallTime = 0f;
        for (int i = 0; i < ChunkCount; i++) HideChunk(i);
        SetPose(0f, 0f);
        Show(oreHeld, true);
        Show(oreGap, false);
        ShowEdge(armedEdge);
        Show(tipOn, live && !halt.Halted);
        Show(tipWarn, false);
        ResetParticlePlaces();
    }

    private void EnterSpent()
    {
        stage = Stage.Spent;
        stageTime = 0f;
        for (int i = 0; i < ChunkCount; i++) HideChunk(i);
        SetPose(leafOpen, pawlOpen);
        Show(oreHeld, false);
        Show(oreGap, false);
        ShowEdge(openEdge);
        Show(tipOn, false);
        Show(tipWarn, false);
        PropHazardKit.Stop(dustStream);
        PropHazardKit.Stop(pebbles);
    }

    private void BeginWarning()
    {
        stage = Stage.Warning;
        stageTime = 0f;
        LastWarningTime = Time.time;
        nextPebble = 0;
        nextDust = 0f;
        poseFromLeaf = poseLeaf;
        poseFromPawl = posePawl;
        Show(oreHeld, false);
        Show(oreGap, true);
        ShowEdge(null);   // 날개가 움직이는 동안은 덧층을 숨긴다(자세가 닿으면 경고 덧층)
        Show(tipOn, false);
        Show(tipWarn, true);
        PropHazardKit.PlayClip(warningSound, CeilingPoint);
    }

    private void BeginRelease()
    {
        stage = Stage.Released;
        stageTime = 0f;
        fallTime = 0f;
        LastReleaseTime = Time.time;
        Drops++;
        hitThisDrop.Clear();
        poseFromLeaf = poseLeaf;
        poseFromPawl = posePawl;
        Show(oreGap, false);
        ShowEdge(null);
        Show(tipOn, false);
        Show(tipWarn, false);
        PropHazardKit.Stop(dustStream);
        Vector2 ceiling = CeilingPoint;
        for (int i = 0; i < ChunkCount; i++)
        {
            chunkOrigin[i] = ceiling + (i < chunkStart.Length ? chunkStart[i] : Vector2.zero);
            chunkPrev[i] = chunkNow[i] = chunkOrigin[i];
            chunkLive[i] = true;
            chunkOnRail[i] = false;
            chunkLanding[i] = chunkOrigin[i];
            if (i < chunks.Length && chunks[i] != null)
            {
                chunks[i].gameObject.SetActive(true);
                PlaceChunk(i, chunkOrigin[i], 0f);
            }
        }
        PropHazardKit.PlayClip(releaseSound, ceiling);
        write?.Invoke(1f);
    }

    private void FixedUpdate()
    {
        if (!live) return;
        switch (stage)
        {
            case Stage.Armed:
                if (CanSense() && PlayerInside()) BeginWarning();
                break;
            case Stage.Released:
                StepChunks(Time.fixedDeltaTime);
                break;
        }
    }

    private bool CanSense() => !halt.Halted && Time.time - spawnTime >= activeGrace && !DungeonCutsceneDirector.AnyPlaying;

    private bool PlayerInside()
    {
        if (!PropHazardKit.TryPlayerBody(out var player, out Bounds body)) return false;
        if (player.Health == null || player.Health.IsDead) return false;
        var zone = TriggerRect;
        return body.max.x > zone.xMin && body.min.x < zone.xMax && body.max.y > zone.yMin && body.min.y < zone.yMax;
    }

    private void Update()
    {
        if (!live) return;
        float dt = Time.deltaTime;
        if (halt.Halted || halt.Blend > 0f)
        {
            halt.Step(dt, haltSettle, out _, out _);
            if (halt.VisualHalting && !haltPosed) BeginHaltPose();
        }
        switch (stage)
        {
            case Stage.Warning:
                if (haltPosed) { SettleToArmed(); break; }
                stageTime += dt;
                float crack = PropHazardKit.Smooth(Mathf.Clamp01(stageTime / crackTime));
                SetPose(Mathf.Lerp(poseFromLeaf, leafWarn, crack), Mathf.Lerp(poseFromPawl, pawlWarn, crack));
                if (crack >= 1f) ShowEdge(warnEdge);
                Show(tipWarn, Mathf.Repeat(stageTime * blinkHz, 1f) < .5f);
                if (warningPebbles > 0 && nextPebble < warningPebbles && stageTime >= activeWarning * nextPebble / warningPebbles)
                {
                    PropHazardKit.Burst(pebbles, 1);
                    nextPebble++;
                }
                if (stageTime >= nextDust)
                {
                    nextDust = stageTime + dustInterval;
                    PropHazardKit.Burst(dustStream, 2);
                }
                if (!halt.Halted && stageTime >= activeWarning) BeginRelease();
                break;
            case Stage.Released:
            {
                stageTime += dt;
                float open = PropHazardKit.Smooth(Mathf.Clamp01(stageTime / openTime));
                SetPose(Mathf.Lerp(poseFromLeaf, leafOpen, open), Mathf.Lerp(poseFromPawl, pawlOpen, open));
                if (open >= 1f) ShowEdge(openEdge);
                DrawChunks();
                if (LiveChunks == 0 && open >= 1f) EnterSpent();
                break;
            }
        }
    }

    // 덩이: 물리 틱마다 궤적 구간(아랫점)에서 받침·레일 착지를 찾고, 지난 구간을 덮는 상자로 피해를 준다.
    private void StepChunks(float dt)
    {
        float from = fallTime;
        fallTime += dt;
        for (int i = 0; i < ChunkCount; i++)
        {
            if (!chunkLive[i]) continue;
            Vector2 a = Trajectory(i, from), b = Trajectory(i, fallTime);
            chunkPrev[i] = chunkNow[i];
            Vector2 half = BoxHalf(i);
            Vector2 foot = new Vector2(0f, -half.y);
            bool landed = false, onRail = false;
            Vector2 end = b;
            Vector2 seg = b - a;
            float length = seg.magnitude;
            if (length > 1e-5f && motor != null)
            {
                var hit = motor.RaycastEnvironment(a + foot, seg / length, length, floorMask);
                if (hit.collider != null)
                {
                    landed = true;
                    end = a + seg / length * hit.distance;
                }
            }
            // 레일 윗면(기하 — 물리 질의 없음): 받침보다 먼저 닿으면 레일에서 부서진다(end = 받침 착지점 또는 구간 끝).
            Vector2 velocity = new Vector2(SpeedX(i), -FallSpeed(fallTime));
            if (MineRailNetwork.TryLand(a + foot, end + foot, velocity, null, 0f, out _, out float fraction))
            {
                landed = true;
                onRail = true;
                end = Vector2.Lerp(a, end, Mathf.Clamp01(fraction));
            }
            if (!landed && FallDistance(fallTime) >= maxDrop) { HideChunk(i); continue; }
            chunkNow[i] = end;
            bool struck = !halt.Halted && Damage(i, a, end);
            if (landed)
            {
                chunkOnRail[i] = onRail;
                chunkLanding[i] = end;
                if (onRail) RailLandings++; else GroundLandings++;
                Shatter(i, end + foot, true, onRail);
            }
            else if (struck) Shatter(i, end, false, false);
        }
    }

    private Vector2 Trajectory(int i, float t) => chunkOrigin[i] + new Vector2(SpeedX(i) * t, -FallDistance(t));
    private float SpeedX(int i) => i < chunkSpeedX.Length ? chunkSpeedX[i] : 0f;
    private Vector2 BoxHalf(int i) => (i < chunkBox.Length ? chunkBox[i] : new Vector2(.28f, .24f)) * .5f;

    private float FallDistance(float t)
    {
        float reach = maxFallSpeed / gravity;
        if (t <= reach) return .5f * gravity * t * t;
        return .5f * gravity * reach * reach + maxFallSpeed * (t - reach);
    }

    private float FallSpeed(float t) => Mathf.Min(maxFallSpeed, gravity * t);

    // 표시: 마지막 두 물리 틱 사이를 보간해 덩이를 옮기고 돌린다(회전·이동만).
    private void DrawChunks()
    {
        float alpha = Time.fixedDeltaTime > 0f ? Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime) : 1f;
        for (int i = 0; i < ChunkCount; i++)
            if (chunkLive[i]) PlaceChunk(i, Vector2.Lerp(chunkPrev[i], chunkNow[i], alpha), fallTime);
    }

    private void PlaceChunk(int i, Vector2 at, float t)
    {
        if (i >= chunks.Length || chunks[i] == null) return;
        var c = chunks[i];
        c.position = new Vector3(at.x, at.y, c.position.z);
        c.rotation = Quaternion.Euler(0f, 0f, (i < chunkSpin.Length ? chunkSpin[i] : 0f) * t);
    }

    private void HideChunk(int i)
    {
        chunkLive[i] = false;
        if (i < chunks.Length && chunks[i] != null) chunks[i].gameObject.SetActive(false);
    }

    // 덩이가 부서진다: 받침·레일에 닿음(파편·먼지, 레일이면 불꽃) 또는 대상을 맞힘·정지 신호(그 자리).
    private void Shatter(int i, Vector2 at, bool landed, bool onRail)
    {
        HideChunk(i);
        Vector3 point = at;
        PropHazardKit.Burst(impactDebris, landed ? 10 : 7, point);
        PropHazardKit.Burst(impactDust, landed ? 5 : 3, point);
        if (onRail) PropHazardKit.Burst(impactSparks, 6, point);
        PropHazardKit.PlayClip(impactSound, point, impactVolume);
    }

    // 덩이 i가 a → b로 지난 구간을 덮는 상자에 피해(대상당 이번 쏟아짐에서 한 번). 맞힌 대상이 있으면 true(덩이가 부서진다).
    private bool Damage(int i, Vector2 a, Vector2 b)
    {
        Vector2 box = BoxHalf(i) * 2f;
        Vector2 center = (a + b) * .5f;
        var size = new Vector2(box.x + Mathf.Abs(b.x - a.x), box.y + Mathf.Abs(b.y - a.y));
        int count = PropHazardKit.OverlapBox(motor, center, size, 0f, ref hits, playerMask | enemyMask);
        if (pending.Length < count) Array.Resize(ref pending, hits.Length);
        Array.Copy(hits, pending, count);
        for (int k = 0; k < count; k++) hits[k] = null;
        bool struck = false;
        for (int k = 0; k < count; k++)
        {
            var hit = pending[k];
            pending[k] = null;
            if (hit == null || halt.Halted || !live) continue;
            Vector2 point = hit.ClosestPoint(center);
            if ((playerMask.value & (1 << hit.gameObject.layer)) != 0)
            {
                var target = WaveTrapDamage.TargetOf(hit);
                if (target == null || activeDamage <= 0f || !hitThisDrop.Add(target)) continue;
                var info = new WeaponBaseSO.DamageInfo { damage = activeDamage, damageType = DamageType.Normal, knockbackOrigin = point };
                if (trapDamage.TryDamage(this, target, info, point, activeDamage, false))
                {
                    if (target is PlayerHealth) PlayerHits++;
                    LastHitTime = Time.time;
                    struck = true;
                }
                continue;
            }
            var health = hit.GetComponentInParent<EnemyHealth>();
            if (health == null || hitThisDrop.Contains(health)) continue;
            if (DungeonPropTargeting.IsProp(health))
            {
                hitThisDrop.Add(health);
                if (health is DestructibleProp breakable && !breakable.IsBroken)
                {
                    breakable.Break(point);
                    PropsCrushed++;
                    struck = true;
                }
                continue;
            }
            var enemy = health.GetComponentInParent<EnemyController>();
            if (enemy != null && EnemyPool.Instance != null && EnemyPool.Instance.IsSpawning(enemy)) continue;   // 등장 연출 중인 적은 맞지 않는다
            if (activeEnemyDamage <= 0f) continue;
            hitThisDrop.Add(health);
            var enemyInfo = new WeaponBaseSO.DamageInfo { damage = activeEnemyDamage, damageType = DamageType.Normal, knockbackOrigin = point };
            if (WeaponTraitEffects.ApplyEnemyHit(health, enemyInfo, point))
            {
                EnemyHits++;
                LastHitTime = Time.time;
                struck = true;
            }
        }
        return struck;
    }

    // ── 방 클리어 정지 ─────────────────────────────

    public void SetHazardHalted(bool halted, bool instant)
    {
        bool changed = halt.Signal(halted, instant);
        if (!live) return;
        if (halted)
        {
            trapDamage.Cancel();   // 감지·피해는 이 호출에서 바로 끈다(FixedUpdate·Damage가 halt.Halted를 본다)
            if (instant) HaltNow();
            return;
        }
        if (!changed) return;
        haltPosed = false;
        if (stage == Stage.Armed) Show(tipOn, true);
    }

    private void HaltNow()
    {
        if (stage == Stage.Warning) EnterArmed();
        else if (stage == Stage.Released) BreakAllChunks();
        if (stage == Stage.Armed) Darken();
        haltPosed = true;
    }

    private void BeginHaltPose()
    {
        haltPosed = true;
        switch (stage)
        {
            case Stage.Armed:
                Darken();
                break;
            case Stage.Warning:
                poseFromLeaf = poseLeaf;
                poseFromPawl = posePawl;
                Show(tipWarn, false);
                PropHazardKit.Stop(dustStream);
                break;
            case Stage.Released:
                BreakAllChunks();
                break;
        }
    }

    // 경고 중 정지: haltSettle초 안에 닫힌 자세로 돌아가 불 꺼진 대기로.
    private void SettleToArmed()
    {
        float blend = PropHazardKit.Smooth(halt.Blend);
        SetPose(Mathf.Lerp(poseFromLeaf, 0f, blend), Mathf.Lerp(poseFromPawl, 0f, blend));
        if (halt.Blend < 1f) return;
        EnterArmed();
        Darken();
    }

    private void Darken()
    {
        Show(tipOn, false);
        Show(tipWarn, false);
        PropHazardKit.Stop(dustStream);
        PropHazardKit.Stop(pebbles);
    }

    private void BreakAllChunks()
    {
        for (int i = 0; i < ChunkCount; i++)
            if (chunkLive[i]) Shatter(i, chunkNow[i], false, false);
    }

    // ── 표시 보조 ─────────────────────────────

    // 날개 개방각(L은 음의 Z · R은 양의 Z)과 폴 들림각(음의 Z) — 회전만.
    private void SetPose(float leaf, float lift)
    {
        poseLeaf = leaf;
        posePawl = lift;
        if (leafL != null) leafL.localRotation = leafLHome * Quaternion.Euler(0f, 0f, -leaf);
        if (leafR != null) leafR.localRotation = leafRHome * Quaternion.Euler(0f, 0f, leaf);
        if (pawl != null) pawl.localRotation = pawlHome * Quaternion.Euler(0f, 0f, -lift);
    }

    private void ShowEdge(Renderer[] which)
    {
        Show(armedEdge, which == armedEdge);
        Show(warnEdge, which == warnEdge);
        Show(openEdge, which == openEdge);
    }

    private static void Show(Renderer[] renderers, bool on)
    {
        if (renderers == null) return;
        foreach (var r in renderers) if (r != null) r.enabled = on;
    }

    private static bool AnyEnabled(Renderer[] renderers)
    {
        if (renderers == null) return false;
        foreach (var r in renderers) if (r != null && r.enabled) return true;
        return false;
    }

    private void ClearParticles()
    {
        for (int i = 0; i < particles.Length; i++) PropHazardKit.Stop(particles[i], true);
    }

    private void ResetParticlePlaces()
    {
        for (int i = 0; i < particles.Length; i++) if (particles[i] != null) particles[i].transform.localPosition = particleHome[i];
    }

    // ── 배치별 설정 ─────────────────────────────

    private WaveDeviceParameter EnemyDamageParameter => new WaveDeviceParameter(EnemyDamageKey, "적 피해량",
        "떨어진 광석 덩이에 맞은 적이 받는 피해량입니다(쉴드가 있으면 쉴드부터 — 등장 연출 중인 적은 맞지 않습니다). 파괴형 Prop은 피해량과 관계없이 부서집니다.", "", 0f, 10000f, 1f, enemyDamage);
    private WaveDeviceParameter WarningParameter => new WaveDeviceParameter(WarningKey, "경고 시간",
        "Player가 감지 구역에 든 뒤 폴이 들리고 틈이 벌어져 붉은 끝이 깜박이는 예고 시간입니다. 끝나면 게이트가 열려 광석이 쏟아집니다.", "초", .3f, 3f, .05f, warningTime);
    private WaveDeviceParameter GraceParameter => new WaveDeviceParameter(GraceKey, "입장 유예",
        "생성된 뒤 이 시간 동안은 감지하지 않습니다.", "초", 0f, 5f, .1f, grace);
    private WaveDeviceParameter DepthParameter => new WaveDeviceParameter(DepthKey, "감지 깊이",
        "천장 면 아래 몇 칸까지 Player 몸통을 감지하는지입니다(폭 2.2칸, 천장 아래 0.9칸부터). 레일·보행로 높이에 맞춥니다.", "칸", MinDepth, MaxDepth, .5f, triggerDepth);

    public WaveDeviceParameter[] PropParameters => new[]
    {
        WaveTrapDamage.DamageParameter(damage), EnemyDamageParameter, WarningParameter, GraceParameter, DepthParameter,
    };

    public void ApplyPropSettings(WaveDeviceSetting[] overrides) => ReadSettings(overrides);

    private void ReadSettings(WaveDeviceSetting[] overrides)
    {
        overrides ??= WaveDeviceSettings.None;
        activeDamage = WaveDeviceSettings.Value(overrides, WaveTrapDamage.DamageParameter(damage));
        activeEnemyDamage = WaveDeviceSettings.Value(overrides, EnemyDamageParameter);
        activeWarning = Mathf.Max(.05f, WaveDeviceSettings.Value(overrides, WarningParameter));
        activeGrace = Mathf.Max(0f, WaveDeviceSettings.Value(overrides, GraceParameter));
        activeDepth = Mathf.Clamp(WaveDeviceSettings.Value(overrides, DepthParameter), MinDepth, MaxDepth);
    }

    public bool TryGetPropRange(WaveDeviceSetting[] overrides, out WaveDeviceRange range)
    {
        float depth = Mathf.Clamp(WaveDeviceSettings.Value(overrides ?? WaveDeviceSettings.None, DepthParameter), MinDepth, MaxDepth);
        // 편집기에는 감지 구역(천장 아래 triggerTop ~ 감지 깊이)을 보인다. 실제 위험은 덩이가 떨어지는 받침까지 — 템플릿 검사가 칸으로 본다.
        range = new WaveDeviceRange(WaveEnvironmentTool.RangeShape.Box, ceilingLocal + new Vector2(0f, -(triggerTop + depth) * .5f),
            new Vector2(triggerHalfWidth * 2f, Mathf.Max(.1f, depth - triggerTop)), new Color(1f, .22f, .16f, .9f));
        return true;
    }
}
