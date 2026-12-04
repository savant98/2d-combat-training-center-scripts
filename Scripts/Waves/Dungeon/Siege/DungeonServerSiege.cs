using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>서버 방어 진행이 던전에 묻는 것(DungeonManager가 구현 — 습격 진행은 WaveManager·방 이동을 모른다).</summary>
internal interface IDungeonSiegeHost
{
    /// <summary>습격 시계가 흐르는지(던전·Wave 진행 중, 패배·던전 조건 충족·Wave 준비가 아님). 일시정지·단말기는 deltaTime 0으로 자연히 멈춘다.</summary>
    bool SiegeClockRunning { get; }
    /// <summary>실시간 난이도 단계(0 입문 ~ 4 특급).</summary>
    int SiegeTier { get; }
    /// <summary>훈련 한 판의 첫 클리어 전투 방 수.</summary>
    int SiegeFirstClears { get; }
    /// <summary>Player가 서버 홀에 있는지.</summary>
    bool PlayerInHall { get; }
    /// <summary>방 로컬 → 월드 기준점.</summary>
    Vector3 SiegeOrigin { get; }
    int HallRoomId { get; }
    int SiegeFloorSerial { get; }
    /// <summary>동적 구성 규칙(무리 교전 설정용, 없으면 null).</summary>
    DungeonEncounterRulesSO SiegeEncounterRules { get; }
    /// <summary>던전 시드(습격 구성 난수).</summary>
    int SiegeSeed { get; }
    /// <summary>습격 적 하나를 Wave 적으로 즉시 생성한다(WaveManager.SpawnEnemy instant — 기본 등장 연출 없이, 해치 문 연출이 등장을 맡는다).</summary>
    EnemyController SpawnRaider(GameObject prefab, Vector3 world);
    void OnSiegeAlert(DungeonSiegeAlert alert);
    void OnServerChanged();
    void OnServerDestroyed();
}

/// <summary>
/// 서버 방어 진행(연구소 광학병기훈련 W1, 2026-11-30). DungeonManager가 하나 갖는 일반 C# 클래스다.
/// - 서버 상태(쉴드 → 본체, 쉴드 재생)를 갖고 ServerHealth(서버 코어 돔)의 피해를 받는다(IServerDamageSink).
/// - 주기 습격(사용자 결정 — 예고 15초, 타이머 항상 진행): Dormant → (첫 클리어 n) Calm → Warning → 습격대 생성 → 다음 예고까지 Calm/Raid → … ,
///   이전 습격대가 남아 있어도 다음 습격은 예정대로 같은 크기로 나온다. 한 습격 안에서 묶음을 내는 간격은 생성 속도 배율로 조정한다.
///   광학병기훈련은 서버실 습격 적 목록을 쓰며 상급 이상 습격마다 Aegis를 1마리 넣는다.
///   모든 전투 구역 제압 = Secured(2차: 새 습격 없음·남은 습격 적은 Player를 노림·서버는 더 피해를 받지 않음).
/// - 습격 적은 서버 홀(원점, 상시 세워 둔 방)의 격리 해치에서 WaveManager.SpawnEnemy로 실제로 나와 서버 조준점을 노린다(EnemyController.TargetOverride).
///   Player가 홀에 없어도 실제로 싸운다(사용자 결정 — 상시 실제 방). 그동안 연산을 줄인다: 체력바 Canvas·소리 끔, Animator는 AlwaysAnimate(멈춰 보이지 않게).
/// - 2차(2026-12-01 사용자 지적 13 — 습격 적이 죽지 않음): 처치 처리기(SetWaveDeathHandler)로 처치 순간 풀에 돌려보낸다(던전 방 적과 같은 규칙 —
///   EnemyHealth.Die는 OnDeath만 알리므로 처리기가 없으면 체력 0인 채 남았다). 생성은 기본 등장 연출 없이 즉시(해치 문 연출이 등장을 맡는다).
/// </summary>
public sealed class DungeonServerSiege : IServerDamageSink
{
    private sealed class RaiderRef
    {
        public EnemyController enemy;
        public Action deathHandler;
        public bool dead;
        public float units;
        public bool flying;
        public string kind;
        public AnimatorCullingMode[] cullingModes;
        public bool away;
        /// <summary>생성 때 체력 수명 번호(풀에서 다른 쪽이 다시 꺼내 쓰면 바뀐다 — 남의 적을 건드리지 않게).</summary>
        public uint life;
    }

    private struct PendingSpawn
    {
        public DungeonSiegeRulesSO.Raider raider;
        public float at;
    }

    private IDungeonSiegeHost host;
    private DungeonSiegeRulesSO rules;
    private PropServerCore core;
    private readonly List<PropSiegeHatch> hatches = new List<PropSiegeHatch>();
    private readonly List<RaiderRef> raiders = new List<RaiderRef>();
    private readonly List<PendingSpawn> pending = new List<PendingSpawn>();
    private readonly List<DungeonSiegeRulesSO.Raider> raidPacks = new List<DungeonSiegeRulesSO.Raider>();
    // 이번 습격의 가중치 후보(rosterFromEncounter면 동적 구성 규칙의 종, 보장 습격 적 제외)와 보장 습격 적.
    private readonly List<DungeonSiegeRulesSO.Raider> candidates = new List<DungeonSiegeRulesSO.Raider>();
    private DungeonSiegeRulesSO.Raider guaranteed;
    private readonly List<DungeonRaiderInfo> raiderInfos = new List<DungeonRaiderInfo>();
    private readonly List<Canvas> canvasBuffer = new List<Canvas>();
    private readonly List<AudioSource> audioBuffer = new List<AudioSource>();
    private System.Random rng;
    private float clock;
    private float phaseTimer;
    private float untilNextWarning;
    private float lastDamageTime = -999f;
    private bool criticalAnnounced;
    private bool shieldBroken;
    private bool destroyed;
    private bool changed;
    private float infoRefreshAt;
    private bool lastAway;
    private int hatchCursor;

    public bool Active => host != null && rules != null;
    public DungeonSiegeRulesSO Rules => rules;
    public PropServerCore Core => core;
    public DungeonSiegePhase Phase { get; private set; } = DungeonSiegePhase.Dormant;
    public float Shield { get; private set; }
    public float Health { get; private set; }
    public float ShieldMax => rules != null ? rules.shieldMax : 0f;
    public float HealthMax => rules != null ? rules.healthMax : 0f;
    public int RaidNumber { get; private set; }
    public bool Destroyed => destroyed;
    public bool ShieldBroken => shieldBroken;
    /// <summary>지금 단계의 남은 시간(초) — Calm/Raid = 다음 예고까지, Warning = 습격까지.</summary>
    public float PhaseTimeRemaining => Phase == DungeonSiegePhase.Warning ? Mathf.Max(0f, phaseTimer)
        : Phase == DungeonSiegePhase.Calm || Phase == DungeonSiegePhase.Raid ? Mathf.Max(0f, untilNextWarning) : 0f;
    public int RoomsUntilSiege => !Active || Phase != DungeonSiegePhase.Dormant ? 0 : Mathf.Max(0, rules.startAfterClears - host.SiegeFirstClears);
    public IReadOnlyList<DungeonRaiderInfo> Raiders => raiderInfos;
    public int AliveRaiders { get { int n = 0; foreach (var r in raiders) if (!r.dead) n++; return n; } }
    /// <summary>살아 있는 습격 적(검사용).</summary>
    public IEnumerable<EnemyController> RaiderEnemies { get { foreach (var r in raiders) if (!r.dead && r.enemy != null) yield return r.enemy; } }
    /// <summary>받은 피해 합(검사용).</summary>
    public float DamageTaken { get; private set; }

    internal void Begin(IDungeonSiegeHost owner, DungeonSiegeRulesSO siegeRules)
    {
        End(true);
        host = owner;
        rules = siegeRules;
        if (rules == null) { host = null; return; }
        rng = new System.Random(unchecked(owner.SiegeSeed * 31 + 0x5E6E));
        Shield = rules.shieldMax;
        Health = rules.healthMax;
        Phase = DungeonSiegePhase.Dormant;
        phaseTimer = 0f;
        untilNextWarning = 0f;
        RaidNumber = 0;
        clock = 0f;
        lastDamageTime = -999f;
        criticalAnnounced = shieldBroken = destroyed = false;
        DamageTaken = 0f;
        lastAway = false;
        changed = true;
    }

    /// <summary>서버 홀에 세운 서버 코어·격리 해치를 연결한다(던전 시작 — 상시 서버 홀은 던전 끝까지 그대로다).</summary>
    public void Bind(PropServerCore server, IEnumerable<PropSiegeHatch> siegeHatches)
    {
        core = server;
        hatches.Clear();
        if (siegeHatches != null) foreach (var hatch in siegeHatches) if (hatch != null) hatches.Add(hatch);
        if (core != null) core.BindSink(this);
        PushCore(true);
    }

    /// <summary>던전 끝·재도전: 습격 적을 거두고 연결을 끊는다.</summary>
    public void End(bool despawn)
    {
        foreach (var r in raiders) Release(r, despawn);
        raiders.Clear();
        pending.Clear();
        raiderInfos.Clear();
        if (core != null) core.BindSink(null);
        core = null;
        hatches.Clear();
        host = null;
        rules = null;
        Phase = DungeonSiegePhase.Dormant;
    }

    /// <summary>
    /// 모든 전투 구역 제압: 새 습격을 예약하지 않고, 남은 습격 적은 서버 대신 Player를 노린다(조준 재정의 해제). 서버는 더 피해를 받지 않는다.
    /// 서버 모습(돔·판정)은 Player가 홀에서 출구 해금 연출을 볼 때 LabServerGate가 문으로 바꾸며 끈다.
    /// </summary>
    public void Secure()
    {
        if (!Active || Phase == DungeonSiegePhase.Secured) return;
        Phase = DungeonSiegePhase.Secured;
        pending.Clear();
        foreach (var hatch in hatches) hatch.SetWarning(false);
        foreach (var r in raiders) if (!r.dead && Owns(r)) r.enemy.TargetOverride = null;
        changed = true;
    }

    // ── 원격 지원(3차 — 방 안 원격 콘솔, DESIGN_V3 §3.3) ──
    /// <summary>방어막을 즉시 가득 채운다(파괴·제압 뒤에는 무시). 이미 가득이면 false.</summary>
    public bool RestoreShield()
    {
        if (!Active || destroyed || Phase == DungeonSiegePhase.Secured || Shield >= rules.shieldMax - .01f) return false;
        Shield = rules.shieldMax;
        shieldBroken = false;
        Alert(DungeonSiegeAlert.ShieldRestored);
        changed = true;
        return true;
    }

    /// <summary>서버 본체를 최대 체력의 fraction만큼 회복한다(파괴·제압 뒤에는 무시). 이미 가득이면 false.</summary>
    public bool Repair(float fraction)
    {
        if (!Active || destroyed || Phase == DungeonSiegePhase.Secured || Health >= rules.healthMax - .01f || fraction <= 0f) return false;
        Health = Mathf.Min(rules.healthMax, Health + rules.healthMax * fraction);
        // 위험 경고는 다시 위험 구간으로 내려가면 또 알린다.
        if (Health > rules.healthMax * rules.criticalRatio) criticalAnnounced = false;
        Alert(DungeonSiegeAlert.ServerRepaired);
        changed = true;
        return true;
    }

    /// <summary>원격 지원을 쓸 수 있는 진행 상태인지(서버가 살아 있고 제압 전).</summary>
    public bool AcceptsSupport => Active && !destroyed && Phase != DungeonSiegePhase.Secured;

    // ── 피해(IServerDamageSink) ──
    public void ApplyServerDamage(float amount, Vector3 point)
    {
        if (!Active || destroyed || Phase == DungeonSiegePhase.Secured || amount <= 0f || !float.IsFinite(amount)) return;
        DamageTaken += amount;
        lastDamageTime = clock;
        float left = amount;
        if (Shield > 0f)
        {
            float absorbed = Mathf.Min(Shield, left);
            Shield -= absorbed;
            left -= absorbed;
            if (core != null) core.PlayShieldHit(point, Shield <= 0f);
            if (Shield <= 0f && !shieldBroken)
            {
                shieldBroken = true;
                Alert(DungeonSiegeAlert.ShieldDown);
            }
        }
        if (left > 0f)
        {
            Health = Mathf.Max(0f, Health - left);
            if (core != null) core.PlayBodyHit(point);
            if (!criticalAnnounced && Health <= rules.healthMax * rules.criticalRatio)
            {
                criticalAnnounced = true;
                if (core != null) core.PlayCritical();
                Alert(DungeonSiegeAlert.ServerCritical);
            }
            if (Health <= 0f)
            {
                destroyed = true;
                if (core != null) core.PlayDestroyed();
                Alert(DungeonSiegeAlert.ServerDestroyed);
                changed = true;
                PushCore(false);
                host.OnServerDestroyed();
                return;
            }
        }
        changed = true;
    }

    // ── 진행 ──
    internal void Tick(float dt)
    {
        if (!Active) return;
        PruneRaiders();
        bool running = host.SiegeClockRunning && !destroyed;
        if (running && dt > 0f)
        {
            clock += dt;
            Regenerate(dt);
            Advance(dt);
            ProcessPending();
        }
        bool away = !host.PlayerInHall;
        if (away != lastAway)
        {
            lastAway = away;
            foreach (var r in raiders) if (!r.dead) ApplyAway(r, away && rules.reduceAwayLoad);
        }
        if (clock >= infoRefreshAt || changed)
        {
            infoRefreshAt = clock + .1f;
            RebuildInfos();
        }
        if (changed)
        {
            changed = false;
            PushCore(false);
            host.OnServerChanged();
        }
    }

    private void Regenerate(float dt)
    {
        if (Shield >= rules.shieldMax || clock - lastDamageTime < rules.shieldRegenDelay || rules.shieldRegenRate <= 0f) return;
        float before = Shield;
        Shield = Mathf.Min(rules.shieldMax, Shield + rules.shieldRegenRate * dt);
        if (shieldBroken && Shield >= rules.shieldMax * .25f) shieldBroken = false;
        // 쉴드 재생은 매 프레임 바뀌므로 0.1초마다만 알린다(정보 갱신 주기와 같다).
        if (Mathf.FloorToInt(before / 10f) != Mathf.FloorToInt(Shield / 10f)) changed = true;
    }

    private void Advance(float dt)
    {
        int tier = Mathf.Clamp(host.SiegeTier, 0, 4);
        switch (Phase)
        {
            case DungeonSiegePhase.Dormant:
                if (host.SiegeFirstClears >= rules.startAfterClears)
                {
                    Phase = DungeonSiegePhase.Calm;
                    untilNextWarning = rules.firstRaidDelay;
                    Alert(DungeonSiegeAlert.SiegeArmed);
                    changed = true;
                }
                break;
            case DungeonSiegePhase.Calm:
            case DungeonSiegePhase.Raid:
                untilNextWarning -= dt;
                if (untilNextWarning <= 0f)
                {
                    Phase = DungeonSiegePhase.Warning;
                    phaseTimer = rules.warningTime;
                    foreach (var hatch in hatches) hatch.SetWarning(true);
                    Alert(DungeonSiegeAlert.RaidIncoming);
                    changed = true;
                }
                else if (Phase == DungeonSiegePhase.Raid && AliveRaiders == 0 && pending.Count == 0)
                {
                    Phase = DungeonSiegePhase.Calm;
                    Alert(DungeonSiegeAlert.RaidRepelled);
                    changed = true;
                }
                break;
            case DungeonSiegePhase.Warning:
                phaseTimer -= dt;
                if (phaseTimer <= 0f)
                {
                    foreach (var hatch in hatches) hatch.SetWarning(false);
                    float interval = DungeonSiegeRulesSO.At(rules.raidIntervals, tier, 60f);
                    untilNextWarning = Mathf.Max(5f, interval - rules.warningTime);
                    // 다음 습격 시작까지 = 다음 예고까지 + 예고 시간.
                    StartRaid(tier, untilNextWarning + rules.warningTime);
                    Phase = DungeonSiegePhase.Raid;
                    changed = true;
                }
                break;
        }
    }

    // untilNextRaid = 다음 습격 시작까지(습격 간격). 묶음을 먼저 고른 뒤 생성 시각을 정한다.
    // 10차(2026-12-03 사용자 — '한꺼번에 많이 나와서 갑자기 어려워지는 구간'): spreadUntilNextWarning이면 묶음을 습격 시작부터 같은 간격으로 나눠 낸다.
    // 생성 속도 1배 기준으로 마지막 묶음은 다음 습격 시작 lastSpawnLead초 전이다. 배율은 한 습격 내 생성 대기 시간에 적용한다.
    // 이전 습격대가 남아 있어도 이번 습격대를 줄이지 않는다(안전 상한 maxAliveUnits는 생성 시점에 미루기만 한다 — ProcessPending).
    // 상급 이상이면 보장 습격 적(Aegis)을 첫 묶음으로 넣고 예산에서 뺀다. 끄면 예전처럼 습격 시작에 spawnSpacing 간격으로 몰아 낸다.
    private void StartRaid(int tier, float untilNextRaid)
    {
        RaidNumber++;
        float budget = DungeonSiegeRulesSO.At(rules.raidUnits, tier, 3f);
        BuildCandidates();
        raidPacks.Clear();
        if (guaranteed != null && tier >= rules.guaranteedFromTier)
            for (int i = 0; i < rules.guaranteedCount; i++)
            {
                raidPacks.Add(guaranteed);
                budget -= guaranteed.units;
            }
        int guard = 0;
        while (budget > .01f && guard++ < 32)
        {
            var pick = Pick(tier, budget);
            if (pick == null) break;
            raidPacks.Add(pick);
            budget -= pick.units;
        }
        bool spread = rules.spreadUntilNextWarning && raidPacks.Count > 1;
        float window = Mathf.Max(0f, untilNextRaid - rules.lastSpawnLead);
        float gap = spread ? Mathf.Max(rules.spawnSpacing, window / (raidPacks.Count - 1)) : 0f;
        float rate = Mathf.Max(1f, rules.spawnRateMultiplier);
        float delay = 0f;
        for (int k = 0; k < raidPacks.Count; k++)
        {
            var pick = raidPacks[k];
            if (spread) delay = k * gap;
            for (int i = 0; i < Mathf.Max(1, pick.pack); i++)
            {
                pending.Add(new PendingSpawn { raider = pick, at = clock + delay / rate });
                delay += i == pick.pack - 1 ? rules.spawnSpacing : .08f;
            }
        }
        raidPacks.Clear();
        Alert(DungeonSiegeAlert.RaidStarted);
    }

    // 습격 적 후보: rosterFromEncounter면 던전 동적 구성 규칙의 종을 그대로 쓰고(가중치 배열은 공유),
    // 보장 습격 적(상급 이상 Aegis)과 같은 Prefab은 가중치 추첨에서 뺀다. 규칙이 없으면 습격 적 목록(roster)을 쓴다. 습격마다 다시 만든다(Tool에서 고친 값 반영).
    private void BuildCandidates()
    {
        candidates.Clear();
        guaranteed = null;
        var encounter = rules.rosterFromEncounter && host != null ? host.SiegeEncounterRules : null;
        var special = rules.guaranteedRaider;
        var specialPrefab = special != null && rules.guaranteedCount > 0 ? special.prefab : null;
        if (encounter != null && encounter.species != null && encounter.species.Length > 0)
        {
            foreach (var species in encounter.species)
            {
                if (species == null || species.prefab == null) continue;
                var raider = new DungeonSiegeRulesSO.Raider
                {
                    prefab = species.prefab,
                    units = species.GroupUnits,
                    pack = Mathf.Max(1, species.groupSize),
                    flying = species.air,
                    weights = species.weights,
                };
                if (species.prefab == specialPrefab) guaranteed = raider;
                else candidates.Add(raider);
            }
        }
        else if (rules.roster != null)
            foreach (var r in rules.roster) if (r != null && r.prefab != null && r.prefab != specialPrefab) candidates.Add(r);
        if (guaranteed == null && specialPrefab != null) guaranteed = special;
    }

    /// <summary>이번 습격의 가중치 후보 Prefab 이름(검사용 — 습격 시작 때 다시 만든다).</summary>
    public IEnumerable<string> CandidateNames { get { foreach (var r in candidates) if (r?.prefab != null) yield return r.prefab.name; } }
    /// <summary>이번 습격의 보장 습격 적 Prefab 이름(검사용, 없으면 null).</summary>
    public string GuaranteedName => guaranteed?.prefab != null ? guaranteed.prefab.name : null;

    // 단계 가중치로 하나 고른다(남은 예산보다 큰 것은 예산이 1단위 넘게 남았을 때만).
    private DungeonSiegeRulesSO.Raider Pick(int tier, float budget)
    {
        float total = 0f;
        foreach (var r in candidates) total += Weight(r, tier, budget);
        if (total <= 0f) return null;
        double roll = rng.NextDouble() * total;
        foreach (var r in candidates)
        {
            float w = Weight(r, tier, budget);
            if (w <= 0f) continue;
            if (roll < w) return r;
            roll -= w;
        }
        return null;
    }

    private static float Weight(DungeonSiegeRulesSO.Raider r, int tier, float budget)
    {
        if (r == null || r.prefab == null || r.weights == null || r.weights.Length == 0) return 0f;
        if (r.units > budget + .51f) return 0f;
        return Mathf.Max(0f, r.weights[Mathf.Clamp(tier, 0, r.weights.Length - 1)]);
    }

    private void ProcessPending()
    {
        float alive = -1f;
        for (int i = 0; i < pending.Count; i++)
        {
            if (pending[i].at > clock) continue;
            // 안전 상한(2026-12-04): 살아 있는 습격 적 단위가 상한 이상이면 생성을 미룬다(처치되면 다음 프레임부터 이어서 나온다).
            if (alive < 0f) alive = AliveUnits();
            if (alive >= rules.maxAliveUnits) break;
            var entry = pending[i];
            pending.RemoveAt(i);
            i--;
            Spawn(entry.raider);
            alive += entry.raider.units;
        }
    }

    private float AliveUnits()
    {
        float alive = 0f;
        foreach (var r in raiders) if (!r.dead) alive += r.units;
        return alive;
    }

    private void Spawn(DungeonSiegeRulesSO.Raider raider)
    {
        var hatch = PickHatch(raider.flying);
        Vector3 world = hatch != null ? hatch.SpawnWorld : host.SiegeOrigin + (Vector3)(core != null ? (Vector2)core.transform.localPosition : Vector2.zero);
        // 같은 해치에서 묶음이 나오면 조금씩 흩뜨린다.
        world += new Vector3((float)(rng.NextDouble() - .5) * .8f, raider.flying ? (float)(rng.NextDouble() - .5) * .8f : 0f, 0f);
        var enemy = host.SpawnRaider(raider.prefab, world);
        if (enemy == null) return;
        var r = new RaiderRef { enemy = enemy, units = raider.units, flying = raider.flying, kind = enemy.DisplayName };
        r.life = enemy.Health != null ? enemy.Health.LifeVersion : 0u;
        // 처치 = 풀 반환(던전 방 적과 같은 규칙). 풀이 반환할 때 EnemyController.OnDespawn이 처리기를 지운다.
        r.deathHandler = () => OnRaiderDeath(r);
        enemy.SetWaveDeathHandler(r.deathHandler);
        enemy.TargetOverride = core != null && Phase != DungeonSiegePhase.Secured ? core.AimPoint : null;
        DungeonEnemyEngagement.Configure(enemy, world, host.SiegeFloorSerial, host.HallRoomId, false, host.SiegeEncounterRules);
        if (hatch != null) hatch.PlaySpawn(enemy);
        raiders.Add(r);
        if (!host.PlayerInHall && rules.reduceAwayLoad) ApplyAway(r, true);
        changed = true;
    }

    private PropSiegeHatch PickHatch(bool flying)
    {
        if (hatches.Count == 0) return null;
        for (int i = 0; i < hatches.Count; i++)
        {
            var hatch = hatches[(hatchCursor + i) % hatches.Count];
            if (hatch != null && (hatch.HatchKind == 1) == flying) { hatchCursor = (hatchCursor + i + 1) % hatches.Count; return hatch; }
        }
        // 맞는 종류가 없으면 아무 해치나.
        var any = hatches[hatchCursor % hatches.Count];
        hatchCursor = (hatchCursor + 1) % hatches.Count;
        return any;
    }

    private void PruneRaiders()
    {
        for (int i = raiders.Count - 1; i >= 0; i--)
        {
            var r = raiders[i];
            bool gone = r.dead || r.enemy == null || !r.enemy.gameObject.activeInHierarchy
                || (r.enemy.Health != null && r.enemy.Health.currentHP <= 0f);
            if (!gone) continue;
            Release(r, false);
            raiders.RemoveAt(i);
            changed = true;
        }
    }

    private void OnRaiderDeath(RaiderRef r)
    {
        if (r.dead) return;
        r.dead = true;
        changed = true;
        var enemy = r.enemy;
        if (enemy == null) return;
        if (r.away) ApplyAway(r, false);
        enemy.TargetOverride = null;
        if (EnemyPool.Instance != null) EnemyPool.Instance.Despawn(enemy);
    }

    // 이 습격 적이 아직 이 습격 진행이 낸 그 개체인지(풀에서 반환된 뒤 다른 쪽이 다시 꺼내 쓰면 체력 수명 번호가 바뀐다).
    private static bool Owns(RaiderRef r)
        => r.enemy != null && r.enemy.gameObject.activeInHierarchy && (r.enemy.Health == null || r.enemy.Health.LifeVersion == r.life);

    private void Release(RaiderRef r, bool despawn)
    {
        if (!r.dead && Owns(r))
        {
            if (r.away) ApplyAway(r, false);
            r.enemy.TargetOverride = null;
            if (despawn)
            {
                // 풀 반환이 처리기를 지운다(EnemyController.OnDespawn).
                if (EnemyPool.Instance != null) EnemyPool.Instance.Despawn(r.enemy);
            }
            else r.enemy.ClearWaveDeathHandler();
        }
        r.dead = true;
    }

    // Player가 홀에 없을 때의 연산 절감(사용자 결정: 멈춰 보이거나 움직이지 않거나 쏘지 않으면 안 된다 — AI·이동·발사·Animation은 그대로).
    // 줄이는 것: 체력바·이름표 Canvas(화면 밖 UI 다시 그리기), 소리(들리지 않음). Animator는 화면 밖에서도 갱신되게 AlwaysAnimate로 둔다
    // (단말기 CCTV가 그 순간을 그릴 때 자세가 멈춰 있지 않게).
    private void ApplyAway(RaiderRef r, bool away)
    {
        if (r.enemy == null || r.away == away) return;
        r.away = away;
        canvasBuffer.Clear();
        r.enemy.GetComponentsInChildren(true, canvasBuffer);
        foreach (var canvas in canvasBuffer) if (canvas != null && canvas.renderMode == RenderMode.WorldSpace) canvas.enabled = !away;
        audioBuffer.Clear();
        r.enemy.GetComponentsInChildren(true, audioBuffer);
        foreach (var source in audioBuffer) if (source != null) source.mute = away;
        var animators = r.enemy.GetComponentsInChildren<Animator>(true);
        if (away)
        {
            r.cullingModes = new AnimatorCullingMode[animators.Length];
            for (int i = 0; i < animators.Length; i++) { r.cullingModes[i] = animators[i].cullingMode; animators[i].cullingMode = AnimatorCullingMode.AlwaysAnimate; }
        }
        else if (r.cullingModes != null)
        {
            for (int i = 0; i < animators.Length && i < r.cullingModes.Length; i++) animators[i].cullingMode = r.cullingModes[i];
            r.cullingModes = null;
        }
    }

    private void RebuildInfos()
    {
        raiderInfos.Clear();
        var origin = host.SiegeOrigin;
        foreach (var r in raiders)
        {
            if (r.dead || r.enemy == null) continue;
            var health = r.enemy.Health;
            float ratio = health != null && health.maxHP > 0f ? Mathf.Clamp01(health.currentHP / health.maxHP) : 1f;
            Vector2 local = (Vector2)(r.enemy.transform.position - origin);
            raiderInfos.Add(new DungeonRaiderInfo(r.kind, ratio, local, r.flying));
        }
    }

    private void PushCore(bool instant)
    {
        if (core == null || rules == null) return;
        core.ShowState(Shield / Mathf.Max(1f, rules.shieldMax), Health / Mathf.Max(1f, rules.healthMax), Phase, destroyed, instant);
    }

    private void Alert(DungeonSiegeAlert alert)
    {
        try { host?.OnSiegeAlert(alert); }
        catch (Exception e) { Debug.LogException(e); }
    }
}
