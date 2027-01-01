using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class DungeonManager : ICombatSecretClueSource
{
    private const float AlarmLoudSeconds = 1.6f;
    private const float AlarmFadeSeconds = 1.2f;
    private const float AlarmQuietMultiplier = 0.50f;

    private DungeonSecretRoom insideSecret;
    private DestructibleProp secretWall;
    private CombatSecretWallVisual secretOpenLeak;
    private CombatSecretWallVisual secretExitLeak;
    private DungeonSecretProjection secretProjection;
    private CombatSecretTerminal secretTerminal;
    private CombatSecretBarrier secretBarrier;
    private readonly List<DungeonEncounter> secretEncounters = new();
    private readonly List<EnemyController> secretAliveBuffer = new();
    private Coroutine secretAmbushRoutine;
    private Coroutine secretAlarmFadeRoutine;
    private SoundHandle secretAlarmLoop;
    private bool secretAmbushActive;
    private bool secretSubWavesDone;
    private bool secretBaseSpawningDone;
    private int secretBaseFullCount;
    private int secretBaseCount;
    private int secretFencerSpawned;
    private int secretTotalHostiles;
    private int secretPendingAfter;
    private int secretAmbushOrder = -1;
    private int secretAmbushStage = -1;
    private int nextSecretEncounterOrder;

    // Wave 2 Stomper 보스 방 왼쪽 비밀 통로 → 잠금해제장치·바닥 해치 방(EndFloor 이후에도 유지, ResetSecretGate에서만 정리).
    private DungeonSecretRoom bossSecret;
    private DestructibleProp bossSecretWall;
    private CombatSecretWallVisual bossSecretWallVisual;
    private CombatSecretWallVisual bossChamberExitLeak;
    private bool bossSecretUnlocked;
    private bool insideBossSecret;
    private bool bossHatchCarved;
    private CombatSecretGate secretGate;

    private UIManager secretPassageUi;
    private bool secretPassage;
    private bool killedStomper;
    private EnemyHealth stomperHealth;

    private CombatSecretEventSO SecretEvent => run?.FloorFor(0)?.settings.secretEvent;

    public bool IsSecretAmbushActive => secretAmbushActive;
    public int SecretAmbushOrder => secretAmbushOrder;
    public int SecretAmbushStage => secretAmbushStage;
    public int SecretAmbushFullBaseCount => secretBaseFullCount;
    public int SecretAmbushBaseCount => secretBaseCount;
    public bool SecretAmbushBaseSpawningDone => secretBaseSpawningDone;
    public int SecretAmbushFencerSpawned => secretFencerSpawned;
    public float SecretAlarmLoopVolume => secretAlarmLoop != null && secretAlarmLoop.GetSource() != null
        ? secretAlarmLoop.GetSource().volume : 0f;
    public CombatSecretTerminal SecretTerminal => secretTerminal;
    public DungeonSecretProjection SecretProjection => secretProjection;
    public CombatSecretBarrier SecretBarrier => secretBarrier;
    public CombatSecretWallVisual SecretOpenLeak => secretOpenLeak;
    public CombatSecretWallVisual SecretExitLeak => secretExitLeak;
    public DungeonSecretRoom BossSecretRoom => bossSecret;
    public DestructibleProp BossSecretWall => bossSecretWall;
    public CombatSecretWallVisual BossSecretWallVisual => bossSecretWallVisual;
    public CombatSecretWallVisual BossChamberExitLeak => bossChamberExitLeak;
    public CombatSecretGate SecretGateInstance => secretGate;
    public bool IsInsideBossSecret => insideBossSecret;
    public bool IsBossHatchCarved => bossHatchCarved;

    private DungeonRoomPhase SecretCombatPhase => secretAmbushActive ? DungeonRoomPhase.Hostile : DungeonRoomPhase.None;

    private int SecretHostilesRemaining
    {
        get
        {
            if (!secretAmbushActive) return 0;
            int count = secretPendingAfter;
            for (int i = 0; i < secretEncounters.Count; i++)
                if (secretEncounters[i] != null) count += secretEncounters[i].RequiredRemaining;
            return count;
        }
    }

    private int SecretHostilesTotal => secretAmbushActive ? secretTotalHostiles : 0;

    private bool SecretHostilesAllSpawned
    {
        get
        {
            if (!secretAmbushActive) return true;
            if (!secretSubWavesDone) return false;
            for (int i = 0; i < secretEncounters.Count; i++)
                if (secretEncounters[i] != null && !secretEncounters[i].SpawningDone) return false;
            return true;
        }
    }

    private IReadOnlyList<EnemyController> SecretHostileEnemies
    {
        get
        {
            if (!secretAmbushActive || secretEncounters.Count == 0) return NoEnemies;
            secretAliveBuffer.Clear();
            for (int i = 0; i < secretEncounters.Count; i++)
            {
                var enc = secretEncounters[i];
                if (enc == null) continue;
                var list = enc.RequiredEnemies;
                for (int j = 0; j < list.Count; j++)
                    if (list[j] != null) secretAliveBuffer.Add(list[j]);
            }
            return secretAliveBuffer;
        }
    }

    private bool AllSecretCluesSolved
    {
        get
        {
            var clues = run?.FloorFor(0)?.secrets;
            return clues != null && clues.Length == CombatSecretEventSO.RoomCount && clues.All(c => c.Solved);
        }
    }

    public bool CanReviewSecretClues
    {
        get
        {
            if (!isActiveAndEnabled || waves == null || waves.IsHalted || waves.currentWaveIndex != waves.TotalWaveCount
                || SecretEvent == null) return false;

            var room = RoomManager.Instance?.CurrentRoom;
            if (room == null || room.WaveManager != waves || !room.TryGetComponent(out TrainingRoomHost host)) return false;
            var portal = host.Content?.clearPortal;
            return portal != null && portal.gameObject.activeInHierarchy;
        }
    }

    public int DiscoveredDigit(int colorSlot)
    {
        var secrets = run?.FloorFor(0)?.secrets;
        if (secrets != null)
            foreach (var secret in secrets)
                if (secret.Solved && secret.ColorSlot == colorSlot) return secret.Digit;
        return -1;
    }

    private void WatchSecretWall(DungeonRoomData room)
    {
        LeaveSecretStage();
        if (room == null) return;

        // Wave 2 보스 방: 단서 4개를 모두 해금한 상태라면 전투 시작 시점부터 왼쪽 벽에 봉인된 빛 틈을 미리 배치한다.
        if (floor != null && floor.waveIndex == 1 && room.Id == floor.layout.bossRoom
            && floor.bossSecret != null && AllSecretCluesSolved)
        {
            EnsureBossSecretWall(floor.bossSecret, !killedStomper);
        }

        var secret = room.secret;
        if (secret == null) return;
        if (secret.WallBroken)
        {
            // 이미 부서진 비밀 벽 자리에도 재입장 시 푸른 홀로그램 누광이 계속 새어 나오도록 표시한다.
            EnsureSecretOpenLeak(secret);
            PlaceSecretRoomFixtures(secret);
            return;
        }
        secretWall = ActiveStage.PropObject(secret.WallPropIndex)?.GetComponent<DestructibleProp>();
        if (secretWall != null) secretWall.Broken += OpenSecretWall;
    }

    private void EnsureSecretOpenLeak(DungeonSecretRoom secret)
    {
        var asset = SecretEvent;
        if (secretOpenLeak != null || asset == null || asset.breakableWall == null || secret == null) return;
        var local = secret.HostFace + new Vector2(-secret.Direction * .04f, 1.5f);
        var rot = Quaternion.Euler(0f, 0f, secret.Direction < 0 ? 180f : 0f);
        var instance = Instantiate(asset.breakableWall, Origin() + (Vector3)local, rot, transform);
        secretOpenLeak = instance.GetComponent<CombatSecretWallVisual>();
        if (secretOpenLeak != null) secretOpenLeak.ConfigureAsOpenPassage();
        else Destroy(instance.gameObject);
    }

    private void OpenSecretWall(IDungeonBreakable broken)
    {
        var secret = floor?.Room(currentRoom)?.secret;
        if (secret == null || secret.WallBroken || !ReferenceEquals(broken, secretWall)) return;
        secretWall.Broken -= OpenSecretWall;
        // 파괴된 직후에는 기존 벽 오브젝트의 PersistentLeak가 그대로 빛을 유지하므로 충돌체만 꺼진 상태를 보존한다.
        secretWall = null;
        secret.WallBroken = true;
        terrain?.ShowRoom(secret.OpenCells, (Vector2)PlayerPoint() - (Vector2)Origin());
        PlaceSecretRoomFixtures(secret);
    }

    private void PlaceSecretRoomFixtures(DungeonSecretRoom secret)
    {
        var asset = SecretEvent;
        if (asset == null || secret == null) return;
        var origin = Origin();

        if (secretProjection == null && asset.projection != null)
        {
            secretProjection = Instantiate(asset.projection, origin + (Vector3)secret.ProjectionPosition, Quaternion.identity, transform);
            secretProjection.Display(secret.ColorSlot, secret.Digit);
            secretProjection.SetLockState(
                secret.Solved ? DungeonSecretProjection.LockState.Unlocked : DungeonSecretProjection.LockState.Locked,
                true);
        }

        if (secretTerminal == null && asset.lockTerminal != null)
        {
            secretTerminal = Instantiate(asset.lockTerminal, origin + (Vector3)secret.TerminalPosition, Quaternion.identity, transform);
            var prop = secretTerminal.GetComponent<DungeonProp>();
            prop?.BeginStandalone();
            var initial = secret.Solved
                ? CombatSecretTerminal.LockState.Unlocked
                : CombatSecretTerminal.LockState.Standby;
            secretTerminal.Configure(() => StartSecretAmbush(secret), initial);
        }

        if (secretBarrier == null && asset.exitBarrier != null)
        {
            secretBarrier = Instantiate(asset.exitBarrier, origin + (Vector3)secret.ArenaEntrance, Quaternion.identity, transform);
            secretBarrier.SetActiveBarrier(false);
        }

        // 비밀방 안쪽에서 바깥으로 이어지는 통로 입구에서도 푸른 홀로그램 빛이 새어 나오도록 배치한다.
        if (secretExitLeak == null && asset.breakableWall != null)
        {
            var local = secret.ChamberFace + new Vector2(-secret.ChamberDirection * .04f, 1.5f);
            var rot = Quaternion.Euler(0f, 0f, secret.ChamberDirection < 0 ? 180f : 0f);
            var instance = Instantiate(asset.breakableWall, origin + (Vector3)local, rot, transform);
            secretExitLeak = instance.GetComponent<CombatSecretWallVisual>();
            if (secretExitLeak != null) secretExitLeak.ConfigureAsOpenPassage();
            else Destroy(instance.gameObject);
        }
    }

    private void StartSecretAmbush(DungeonSecretRoom secret)
    {
        if (secret == null || secret.Solved || secretAmbushActive || insideSecret != secret || WaveHalted() || courseReturn.IsRunning) return;
        if (secret.EncounterOrder < 0) secret.EncounterOrder = nextSecretEncounterOrder++;
        int order = Mathf.Clamp(secret.EncounterOrder, 0, CombatSecretEventSO.RoomCount - 1);

        secretAmbushActive = true;
        courseStage?.HaltHazards(PlayerPoint());
        secret.AmbushActive = true;
        secretAmbushOrder = order;
        secretAmbushStage = 0;
        secretSubWavesDone = false;
        secretBaseSpawningDone = false;
        secretBaseFullCount = 0;
        secretBaseCount = 0;
        secretFencerSpawned = 0;
        secretEncounters.Clear();

        secretBarrier?.SetActiveBarrier(true);
        secretTerminal?.SetLockState(CombatSecretTerminal.LockState.Alarm);
        secretProjection?.SetLockState(DungeonSecretProjection.LockState.Alarm);

        var asset = SecretEvent;
        var at = secretTerminal != null ? secretTerminal.transform.position : PlayerPoint();
        if (asset != null)
        {
            if (asset.alarmFeedback != null && FeedbackPlayer.Instance != null)
                FeedbackPlayer.Instance.Play(asset.alarmFeedback, at);
            if (asset.alarmBurstSound != null && asset.alarmBurstSound.clip != null && SoundManager.Instance != null)
                SoundManager.Instance.PlaySound(asset.alarmBurstSound, at);
            StartSecretAlarmLoop(asset, at);
        }

        secretAmbushRoutine = StartCoroutine(RunSecretAmbush(secret, order, floorSerial));
    }

    private IEnumerator RunSecretAmbush(DungeonSecretRoom secret, int order, int serial)
    {
        // 1단계: 기존 전투훈련의 실시간 난이도 적 테이블(DungeonEncounterComposer) 구성
        var baseItems = ComposeSecretBaseEncounter(secret, out var basePacing);
        // 2단계: 진입 순서(1~4번째)별 펜서 추가 구성 (난이도 적 전멸 후 출현)
        BuildSecretFencerWaves(secret, order, out var fencerWaveA, out var finalBigWave);

        secretBaseCount = CountRequired(baseItems);
        int fencerACount = CountRequired(fencerWaveA);
        int finalBigCount = CountRequired(finalBigWave);
        secretTotalHostiles = secretBaseCount + fencerACount + finalBigCount;
        secretPendingAfter = secretTotalHostiles;

        Raise(RoomHostile);
        Raise(HostilesChanged, secretTotalHostiles, secretTotalHostiles);

        bool Aborted() => serial != floorSerial || WaveHalted() || insideSecret != secret;

        // ---- Stage 0: 전투훈련 난이도별 일반 적 스폰 및 처치 대기 ----
        secretAmbushStage = 0;
        DungeonEncounter baseEncounter = null;
        if (baseItems.Length > 0)
        {
            secretPendingAfter = Mathf.Max(0, secretPendingAfter - secretBaseCount);
            baseEncounter = new DungeonEncounter(waves, baseItems, Origin(), 0f, transform, basePacing, false);
            RegisterSecretEncounter(baseEncounter, false);
            Raise(HostilesChanged, HostilesRemaining, HostilesTotal);
            yield return StartCoroutine(baseEncounter.Run());
            if (Aborted()) { AbortSecretAmbush(); yield break; }
        }
        secretBaseSpawningDone = true;

        // 난이도 적의 마지막 스폰과 처치가 끝나면 펜서 파도를 시작한다.
        while (baseEncounter != null && !baseEncounter.IsCleared)
        {
            if (Aborted()) { AbortSecretAmbush(); yield break; }
            yield return null;
        }
        if (Aborted()) { AbortSecretAmbush(); yield break; }

        // ---- Stage 1: 방 순서별 펜서 파도 스폰 ----
        secretAmbushStage = 1;
        DungeonEncounter fencerEncounter = null;
        if (fencerWaveA.Length > 0)
        {
            if (order == 3) AdjustHeavyFencerSide(secret, fencerWaveA);
            secretPendingAfter = Mathf.Max(0, secretPendingAfter - fencerACount);
            if (finalBigWave.Length == 0) secretSubWavesDone = true;
            fencerEncounter = new DungeonEncounter(waves, fencerWaveA, Origin(), 0f, transform);
            RegisterSecretEncounter(fencerEncounter, true);
            Raise(HostilesChanged, HostilesRemaining, HostilesTotal);
            yield return StartCoroutine(fencerEncounter.Run());
            if (Aborted()) { AbortSecretAmbush(); yield break; }
        }

        // ---- Stage 2: 3번째 방 마지막 BigFencer(HeavyFencer) 등장 ----
        if (finalBigWave.Length > 0)
        {
            while (fencerEncounter != null && !fencerEncounter.IsCleared)
            {
                if (Aborted()) { AbortSecretAmbush(); yield break; }
                yield return null;
            }
            yield return new WaitForSeconds(0.55f);
            if (Aborted()) { AbortSecretAmbush(); yield break; }

            secretAmbushStage = 2;
            AdjustHeavyFencerSide(secret, finalBigWave);
            secretPendingAfter = Mathf.Max(0, secretPendingAfter - finalBigCount);
            secretSubWavesDone = true;
            var finalBigEncounter = new DungeonEncounter(waves, finalBigWave, Origin(), 0f, transform);
            RegisterSecretEncounter(finalBigEncounter, true);
            Raise(HostilesChanged, HostilesRemaining, HostilesTotal);
            yield return StartCoroutine(finalBigEncounter.Run());
            if (Aborted()) { AbortSecretAmbush(); yield break; }
        }
        else
        {
            secretSubWavesDone = true;
        }

        // ---- Stage 3: 모든 습격 적 전멸 대기 ----
        secretAmbushStage = 3;
        while (AnySecretEncounterAlive())
        {
            if (Aborted()) { AbortSecretAmbush(); yield break; }
            yield return null;
        }

        CompleteSecretAmbush(secret);
    }

    private void RegisterSecretEncounter(DungeonEncounter enc, bool countsAsFencer)
    {
        if (enc == null) return;
        secretEncounters.Add(enc);
        enc.RequiredChanged += (_, _) => Raise(HostilesChanged, HostilesRemaining, HostilesTotal);
        if (countsAsFencer)
            enc.EnemySpawned += (_, _) => secretFencerSpawned++;
    }

    private bool AnySecretEncounterAlive()
    {
        for (int i = 0; i < secretEncounters.Count; i++)
            if (secretEncounters[i] != null && !secretEncounters[i].IsCleared) return true;
        return false;
    }

    private static int CountRequired(WaveSpawnInfo[] items)
    {
        if (items == null) return 0;
        int n = 0;
        for (int i = 0; i < items.Length; i++)
            if (DungeonEncounter.IsRequiredEnemy(items[i])) n++;
        return n;
    }

    private WaveSpawnInfo[] ComposeSecretBaseEncounter(DungeonSecretRoom secret, out DungeonEncounterPacing pacing)
    {
        pacing = null;
        var rules = floor?.EncounterRules ?? run?.FloorFor(0)?.EncounterRules;
        if (rules == null || secret?.Chamber == null) return Array.Empty<WaveSpawnInfo>();

        Vector2 origin = Origin();
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        Vector2 feet = player != null ? FacilityAccess.Feet(player) - origin : secret.ToChamber;
        int seed = EncounterSeedFor(run != null ? run.Seed : 1, floor != null ? floor.waveIndex : 0,
            secret.Chamber.Id, secret.EncounterOrder + 1);

        DungeonSpawnPointMap map = null;
        WaveSpawnInfo[] result = Array.Empty<WaveSpawnInfo>();
        try
        {
            // 코스의 빈 칸과 발판은 전투 인원 산정과 생성 후보에서 모두 뺀다.
            var input = DungeonRoomSpawnInput.Build(secret.Chamber, null, null, feet, rules.firstWaveClearance, out _);
            input.interior = DungeonRoomSpawnInput.InteriorCells(secret.Arena);
            int empty = DungeonRoomSpawnInput.EmptyCells(secret.Chamber, input.interior, input.solidProps);
            input.exclusions.Add(new Rect(secret.Arena.xMin, secret.Arena.yMin, DungeonRoomSpawnInput.DoorFrontWidth, DungeonDoor.Height + 1f));
            input.exclusions.Add(new Rect(secret.TerminalPosition.x - 1.8f, secret.TerminalPosition.y, 3.6f, 3.2f));
            map = DungeonSpawnPointMap.Build(input);
            var request = new DungeonEncounterRequest
            {
                rules = rules,
                map = map,
                level = threat.ThreatLevel,
                patrol = false,
                emptyCells = empty,
                interiorHeight = input.interior.height,
                orientation = DungeonRoomOrientation.Mixed,
                seed = seed,
            };
            var notes = new List<string>();
            var list = DungeonEncounterComposer.Compose(request, notes) ?? new List<WaveSpawnInfo>();
            var copy = new List<WaveSpawnInfo>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                var info = list[i];
                if (info == null || info.prefab == null) continue;
                info.isBossEnemy = false;
                copy.Add(info);
            }
            secretBaseFullCount = copy.Count;
            // 비밀방 전투의 동적 난이도 적은 절반으로 줄이되(최소 1마리), 마지막 펜서 파도는 그대로 유지한다.
            if (copy.Count >= 2)
            {
                int targetCount = Mathf.Max(1, copy.Count / 2);
                var halved = new List<WaveSpawnInfo>(targetCount);
                for (int i = 0; i < targetCount; i++)
                {
                    int srcIndex = (i * copy.Count) / targetCount;
                    halved.Add(copy[srcIndex]);
                }
                result = halved.ToArray();
            }
            else
            {
                result = copy.ToArray();
            }
        }
        catch (Exception e)
        {
            Debug.LogException(e, this);
            result = Array.Empty<WaveSpawnInfo>();
        }

        float clearance = Mathf.Max(0f, rules.playerClearance);
        var relocateMap = map != null && map.Count > 0 && clearance > 0f ? map : null;
        pacing = new DungeonEncounterPacing
        {
            concurrentCap = rules.ConcurrentCap(threat.ThreatLevel),
            tooClose = clearance > 0f ? (Func<Vector3, bool>)(position => PlayerNear(position, clearance)) : null,
            closeWaitLimit = SpawnCloseWaitLimit,
            relocate = relocateMap != null
                ? (DungeonWaveRelocator)((list, from, to, attempt, positions) => RelocateWave(rules, relocateMap, seed, origin, clearance, list, from, to, attempt, positions))
                : null,
            soloPrefab = rules.bulwark != null ? rules.bulwark.prefab : null,
            soloWaitLimit = rules.bulwark != null ? rules.bulwark.secondDelay : 6f,
        };
        return result;
    }

    private void BuildSecretFencerWaves(DungeonSecretRoom secret, int order,
        out WaveSpawnInfo[] fencerWaveA, out WaveSpawnInfo[] finalBigWave)
    {
        fencerWaveA = Array.Empty<WaveSpawnInfo>();
        finalBigWave = Array.Empty<WaveSpawnInfo>();
        var asset = SecretEvent;
        if (asset == null || secret?.Chamber == null) return;

        Rect room = secret.Arena;
        float floorY = room.yMin;
        float leftX = room.xMin + 3.2f;
        float rightX = room.xMax - 3.2f;
        float midLeftX = room.xMin + 7.0f;
        float midRightX = room.xMax - 7.0f;
        float centerX = room.center.x;
        float groundY = floorY + 1.0f;
        float skyY = floorY + 8.6f;
        float heavyY = floorY + 2.4f;

        WaveSpawnInfo Spawn(EnemyController prefab, float x, float y) => new WaveSpawnInfo
        {
            prefab = prefab != null ? prefab.gameObject : null,
            isRequiredToClear = true,
            spawnPosition = new Vector2(x, y),
            spawnDelay = 0f,
        };

        var waveA = new List<WaveSpawnInfo>(6);
        switch (order)
        {
            case 0:
                // 1번째 방: 난이도 적 전멸 후 Fencer 2 + SkyFencer 1
                if (asset.fencer != null)
                {
                    waveA.Add(Spawn(asset.fencer, leftX, groundY));
                    waveA.Add(Spawn(asset.fencer, rightX, groundY));
                }
                if (asset.skyFencer != null)
                    waveA.Add(Spawn(asset.skyFencer, centerX, skyY));
                break;

            case 1:
                // 2번째 방: 난이도 적 전멸 후 Fencer 3 + SkyFencer 2
                if (asset.fencer != null)
                {
                    waveA.Add(Spawn(asset.fencer, leftX, groundY));
                    waveA.Add(Spawn(asset.fencer, midRightX, groundY));
                    waveA.Add(Spawn(asset.fencer, rightX, groundY));
                }
                if (asset.skyFencer != null)
                {
                    waveA.Add(Spawn(asset.skyFencer, midLeftX, skyY));
                    waveA.Add(Spawn(asset.skyFencer, midRightX, skyY));
                }
                break;

            case 2:
                // 3번째 방: 2번째와 동일(Fencer 3 + SkyFencer 2) + 마지막에 BigFencer(HeavyFencer) 1
                if (asset.fencer != null)
                {
                    waveA.Add(Spawn(asset.fencer, leftX, groundY));
                    waveA.Add(Spawn(asset.fencer, midRightX, groundY));
                    waveA.Add(Spawn(asset.fencer, rightX, groundY));
                }
                if (asset.skyFencer != null)
                {
                    waveA.Add(Spawn(asset.skyFencer, midLeftX, skyY));
                    waveA.Add(Spawn(asset.skyFencer, midRightX, skyY));
                }
                if (asset.heavyFencer != null)
                    finalBigWave = new[] { Spawn(asset.heavyFencer, rightX - 1.2f, heavyY) };
                break;

            default:
                // 4번째 방: 난이도 적 전멸 후 Fencer 2 + SkyFencer 2 + BigFencer 1 동시 출현
                if (asset.fencer != null)
                {
                    waveA.Add(Spawn(asset.fencer, leftX, groundY));
                    waveA.Add(Spawn(asset.fencer, rightX, groundY));
                }
                if (asset.skyFencer != null)
                {
                    waveA.Add(Spawn(asset.skyFencer, midLeftX, skyY));
                    waveA.Add(Spawn(asset.skyFencer, midRightX, skyY));
                }
                if (asset.heavyFencer != null)
                    waveA.Add(Spawn(asset.heavyFencer, rightX - 1.2f, heavyY));
                break;
        }
        fencerWaveA = waveA.ToArray();
    }

    private void CompleteSecretAmbush(DungeonSecretRoom secret)
    {
        StopSecretAlarmLoop();
        secretAmbushActive = false;
        secretAmbushRoutine = null;
        secretSubWavesDone = true;
        secretPendingAfter = 0;
        secretEncounters.Clear();
        secretAliveBuffer.Clear();
        secret.AmbushActive = false;
        secret.Solved = true;
        MoveSecretExitToArena(secret);

        secretBarrier?.SetActiveBarrier(false);
        secretTerminal?.SetLockState(CombatSecretTerminal.LockState.Unlocked);
        secretProjection?.SetLockState(DungeonSecretProjection.LockState.Unlocked);

        var asset = SecretEvent;
        var at = secretProjection != null ? secretProjection.transform.position : PlayerPoint();
        if (asset != null && asset.unlockSound != null && asset.unlockSound.clip != null && SoundManager.Instance != null)
            SoundManager.Instance.PlaySound(asset.unlockSound, at);

        var rules = Rules;
        Play(rules != null ? rules.roomClearFeedback : null, PlayerPoint());
        PlayClearShake(rules, PlayerPoint());

        var mapRoom = mapRooms.FirstOrDefault(r => r.id == secret.Chamber.Id);
        if (mapRoom != null) mapRoom.cleared = true;

        Raise(HostilesChanged, 0, secretTotalHostiles);
        RoomCleared?.Invoke(secret.Chamber.Id);
        Raise(RoomUnlocked);
        NotifyMapChanged();
    }

    private void AbortSecretAmbush()
    {
        StopSecretAlarmLoop();
        if (secretAmbushRoutine != null) { StopCoroutine(secretAmbushRoutine); secretAmbushRoutine = null; }
        for (int i = 0; i < secretEncounters.Count; i++)
            secretEncounters[i]?.Stop(true, true);
        secretEncounters.Clear();
        secretAliveBuffer.Clear();
        if (insideSecret != null) insideSecret.AmbushActive = false;
        secretAmbushActive = false;
        secretSubWavesDone = false;
        secretBaseSpawningDone = false;
        secretBaseFullCount = 0;
        secretBaseCount = 0;
        secretFencerSpawned = 0;
        secretPendingAfter = 0;
        secretTotalHostiles = 0;
        secretAmbushOrder = -1;
        secretAmbushStage = -1;
        secretBarrier?.SetActiveBarrier(false);
    }

    private void AdjustHeavyFencerSide(DungeonSecretRoom secret, WaveSpawnInfo[] items)
    {
        var asset = SecretEvent;
        if (asset == null || asset.heavyFencer == null || items == null) return;
        var player = GameManager.Instance?.Player;
        if (player == null) return;

        Rect room = secret.Arena;
        float playerLocalX = player.transform.position.x - Origin().x;
        float targetX = playerLocalX < room.center.x ? room.xMax - 4.4f : room.xMin + 4.4f;
        for (int i = 0; i < items.Length; i++)
        {
            if (items[i] != null && items[i].prefab == asset.heavyFencer.gameObject)
                items[i].spawnPosition = new Vector2(targetX, items[i].spawnPosition.y);
        }
    }

    private void StartSecretAlarmLoop(CombatSecretEventSO asset, Vector3 at)
    {
        StopSecretAlarmLoop();
        if (asset.alarmLoopSound == null || asset.alarmLoopSound.clip == null || SoundManager.Instance == null) return;
        secretAlarmLoop = SoundManager.Instance.PlayLoop(asset.alarmLoopSound, at, transform);
        if (secretAlarmLoop != null)
            secretAlarmFadeRoutine = StartCoroutine(FadeSecretAlarmLoop(secretAlarmLoop));
    }

    private IEnumerator FadeSecretAlarmLoop(SoundHandle handle)
    {
        var source = handle != null ? handle.GetSource() : null;
        if (source == null) yield break;
        float initialVolume = source.volume;
        float targetVolume = initialVolume * AlarmQuietMultiplier;

        // 처음에는 경보를 크게 울린 뒤, 이후에는 작게 줄여 전투 중 귀에 거슬리지 않게 유지한다.
        for (float t = 0f; t < AlarmLoudSeconds; t += Time.deltaTime)
        {
            if (!ReferenceEquals(secretAlarmLoop, handle) || source == null) yield break;
            yield return null;
        }
        for (float t = 0f; t < AlarmFadeSeconds; t += Time.deltaTime)
        {
            if (!ReferenceEquals(secretAlarmLoop, handle) || source == null) yield break;
            source.volume = Mathf.Lerp(initialVolume, targetVolume, t / AlarmFadeSeconds);
            yield return null;
        }
        if (ReferenceEquals(secretAlarmLoop, handle) && source != null)
            source.volume = targetVolume;
        secretAlarmFadeRoutine = null;
    }

    private void StopSecretAlarmLoop()
    {
        if (secretAlarmFadeRoutine != null) { StopCoroutine(secretAlarmFadeRoutine); secretAlarmFadeRoutine = null; }
        if (secretAlarmLoop != null && SoundManager.Instance != null) SoundManager.Instance.StopLoop(secretAlarmLoop);
        secretAlarmLoop = null;
    }

    private bool CheckSecretPassage()
    {
        if (secretPassage) return true;
        if (secretAmbushActive) return true;
        var host = floor?.Room(currentRoom);
        var secret = insideSecret ?? host?.secret;
        if (secret == null || !secret.WallBroken) return false;
        bool returning = insideSecret != null;
        var player = GameManager.Instance?.Player;
        if (player == null || !player.isActiveAndEnabled || player.Health == null || player.Health.IsDead
            || player.Motor == null || player.Motor.IsConfined || WaveHalted()) return returning;
        if (returning && TickSecretCourse(secret, player)) return true;
        var body = BodyCenter(player) - (Vector2)Origin();
        // 일방 낙하가 있는 코스도 전투 후 아레나 왼쪽 문으로 바로 나갈 수 있다.
        Vector2 face = returning ? (secret.Solved ? secret.ArenaEntrance : secret.ChamberFace) : secret.HostFace;
        int direction = returning ? secret.ChamberDirection : secret.Direction;
        float depth = (body.x - face.x) * direction;
        if (depth >= .55f && depth < 2.1f && body.y >= face.y && body.y < face.y + DungeonDoor.Height)
        {
            void Traverse()
            {
                secretPassage = true;
                StartCoroutine(TraverseSecret(secret, returning, player, floorSerial));
            }
            int serial = floorSerial;
            if (CoopSession.Instance is { Hosting:true } team)
                team.RequestTravel(player, secret, returning ? "비밀 통로 복귀" : "비밀 통로 진입",
                    () => serial == floorSerial && !secretPassage && !passing && !WaveHalted()
                        && (insideSecret != null) == returning && !player.Motor.IsConfined, Traverse);
            else Traverse();
            return true;
        }
        return returning;
    }

    private IEnumerator TraverseSecret(DungeonSecretRoom secret, bool returning, PlayerController player, int serial)
    {
        const float fade = .15f;
        secretPassageUi = UIManager.Instance;
        secretPassageUi?.PushGameplayBlock();
        secretPassageUi?.StartScreenFade(1f, fade);
        yield return new WaitForSecondsRealtime(fade);
        if (serial == floorSerial && !WaveHalted() && player != null && !player.Health.IsDead)
        {
            if (returning)
            {
                LeaveSecretCourse();
                insideSecret = null;
                terrain?.ShowRoom(secret.OpenCells, secret.ToHost);
                ActiveStage.ReapplyBackdrop();
            }
            else
            {
                insideSecret = secret;
                terrain?.ShowRoom(secret.OpenCells, secret.EntryPoint);
                ActiveStage.ApplyBackdrop(secret.Chamber);
                PlaceSecretRoomFixtures(secret);
                EnterSecretCourse(secret, player);
                if (!secret.Visited) RevealSecret(secret);
            }
            Teleport(player, (Vector2)Origin() + (returning ? secret.ToHost : secret.EntryPoint));
            SoundManager.Instance?.SetBGMEnclosure(!returning);
            Raise(HostilesChanged, HostilesRemaining, HostilesTotal);
            NotifyMapChanged();
            RoomEntered?.Invoke(CurrentRoom);
        }
        ReleaseSecretPassage();
    }

    private void RevealSecret(DungeonSecretRoom secret)
    {
        secret.Visited = true;
        var chamber = secret.Chamber;
        var connected = secret.MapUnit == secret.HostUnit + DungeonShapes.Outward(secret.Opening.side);
        if (connected)
        {
            var host = mapRooms[secret.HostId];
            host.links = host.links.Append((secret.HostUnit, secret.Opening.side, chamber.Id)).ToArray();
        }
        mapRooms.Add(new DungeonMapRoom
        {
            id = chamber.Id,
            kind = DungeonRoomKind.Secret,
            sizeClass = DungeonRoomSize.Small,
            known = true,
            visited = true,
            cleared = secret.Solved,
            units = new[] { secret.MapUnit },
            links = connected
                ? new[] { (secret.MapUnit, DungeonShapes.Opposite(secret.Opening.side), secret.HostId) }
                : Array.Empty<(Vector2Int, DungeonDoorSide, int)>(),
        });
    }

    private DungeonRoomDetail SecretDetail(int id)
    {
        var secrets = floor?.secrets;
        if (secrets == null) return null;
        foreach (var secret in secrets)
            if (secret.Visited && secret.Chamber.Id == id) return secret.MapDetail;
        return null;
    }

    private void ReleaseSecretPassage()
    {
        if (secretPassageUi != null)
        {
            secretPassageUi.StartScreenFade(0f, .18f);
            secretPassageUi.PopGameplayBlock();
        }
        secretPassageUi = null;
        secretPassage = false;
    }

    private void LeaveSecretStage()
    {
        LeaveSecretCourse();
        AbortSecretAmbush();
        if (secretWall != null) secretWall.Broken -= OpenSecretWall;
        secretWall = null;
        if (secretOpenLeak != null) Destroy(secretOpenLeak.gameObject);
        secretOpenLeak = null;
        if (secretExitLeak != null) Destroy(secretExitLeak.gameObject);
        secretExitLeak = null;
        if (secretProjection != null) Destroy(secretProjection.gameObject);
        secretProjection = null;
        if (secretTerminal != null) Destroy(secretTerminal.gameObject);
        secretTerminal = null;
        if (secretBarrier != null) Destroy(secretBarrier.gameObject);
        secretBarrier = null;
        if (insideSecret != null) SoundManager.Instance?.SetBGMEnclosure(false);
        insideSecret = null;
        ReleaseSecretPassage();
    }

    // ── Wave 2 Stomper 처치 → 왼쪽 비밀 벽 → 잠금해제장치·바닥 해치 방 ──

    private void TrackSecretBoss(DungeonRoomData room, EnemyController enemy)
    {
        var secret = SecretEvent;
        if (secret == null || secret.stomper == null || floor?.waveIndex != 1 || room.Id != floor.layout.bossRoom
            || enemy == null || enemy.Poolkey != secret.stomper || enemy.Health == null || !enemy.Health.IsBossEnemy) return;
        UntrackSecretBoss();
        stomperHealth = enemy.Health;
        stomperHealth.OnDeath += MarkStomperDefeated;
    }

    private void MarkStomperDefeated()
    {
        killedStomper = true;
        UntrackSecretBoss();
    }

    private void UntrackSecretBoss()
    {
        if (stomperHealth != null) stomperHealth.OnDeath -= MarkStomperDefeated;
        stomperHealth = null;
    }

    private void CreateSecretGate()
    {
        var secret = SecretEvent;
        var bossFloor = floor != null && floor.waveIndex == 1 ? floor : run?.FloorFor(1);
        var chamber = bossFloor?.bossSecret;
        if (!killedStomper || secret == null || secret.gate == null || secret.breakableWall == null
            || chamber == null || !AllSecretCluesSolved) return;

        bossSecret = chamber;
        bossSecretUnlocked = true;
        EnsureBossSecretWall(chamber, false);
    }

    private void EnsureBossSecretWall(DungeonSecretRoom chamber, bool sealedState)
    {
        var asset = SecretEvent;
        if (asset == null || asset.breakableWall == null || chamber == null) return;
        bossSecret = chamber;

        if (bossSecretWall == null)
        {
            var local = chamber.HostFace + new Vector2(-chamber.Direction * .04f, 1.5f);
            var rot = Quaternion.Euler(0f, 0f, chamber.Direction < 0 ? 180f : 0f);
            bossSecretWall = Instantiate(asset.breakableWall, Origin() + (Vector3)local, rot, transform);
            bossSecretWall.Prop?.BeginStandalone();
            bossSecretWallVisual = bossSecretWall.GetComponent<CombatSecretWallVisual>();
            if (chamber.WallBroken)
            {
                bossSecretWallVisual?.ConfigureAsOpenPassage();
            }
            else
            {
                bossSecretWall.Broken += OpenBossSecretWall;
                bossSecretWallVisual?.SetSealed(sealedState, true);
                if (bossSecretWallVisual == null) bossSecretWall.IsInvincible = sealedState;
            }
        }
        else if (!chamber.WallBroken)
        {
            bossSecretWallVisual?.SetSealed(sealedState, false);
            if (bossSecretWallVisual == null) bossSecretWall.IsInvincible = sealedState;
        }
    }

    private void OpenBossSecretWall(IDungeonBreakable broken)
    {
        if (bossSecret == null || bossSecret.WallBroken || !ReferenceEquals(broken, bossSecretWall)) return;
        bossSecretWall.Broken -= OpenBossSecretWall;
        // 파괴 뒤에도 왼쪽 벽면의 푸른 홀로그램 빛(PersistentLeak)은 계속 새어 나오도록 bossSecretWallVisual을 유지한다.
        bossSecret.WallBroken = true;
        terrain?.ShowRoom(bossSecret.OpenCells, (Vector2)PlayerPoint() - (Vector2)Origin());
        EnsureBossGateSpawned();
    }

    private void EnsureBossGateSpawned()
    {
        var asset = SecretEvent;
        var clues = run?.FloorFor(0)?.secrets;
        if (asset == null || bossSecret == null) return;

        // Stomper 왼쪽 비밀방 안쪽에서 Stomper 방으로 돌아가는 통로 입구에서도 푸른 홀로그램 빛이 나오게 배치한다.
        if (bossChamberExitLeak == null && asset.breakableWall != null)
        {
            var local = bossSecret.ChamberFace + new Vector2(-bossSecret.ChamberDirection * .04f, 1.5f);
            var rot = Quaternion.Euler(0f, 0f, bossSecret.ChamberDirection < 0 ? 180f : 0f);
            var instance = Instantiate(asset.breakableWall, Origin() + (Vector3)local, rot, transform);
            bossChamberExitLeak = instance.GetComponent<CombatSecretWallVisual>();
            if (bossChamberExitLeak != null) bossChamberExitLeak.ConfigureAsOpenPassage();
            else Destroy(instance.gameObject);
        }

        if (secretGate != null || asset.gate == null || clues?.Length != CombatSecretEventSO.RoomCount) return;

        secretGate = Instantiate(asset.gate, Origin() + (Vector3)bossSecret.GatePosition, Quaternion.identity, transform);
        secretGate.Configure(asset, clues, GetComponentInParent<Room>(), waves, OnBossHatchOpened);
    }

    private void OnBossHatchOpened()
    {
        if (bossHatchCarved || bossSecret == null || bossSecret.HatchOpenCells == null) return;
        bossHatchCarved = true;
        terrain?.ShowRoom(bossSecret.HatchOpenCells, bossSecret.ToChamber);
        RaycastMotor2D.InvalidateAttackQuerySync();
    }

    private bool TickBossSecretPassage()
    {
        if (bossSecret == null || !bossSecretUnlocked) return false;
        if (secretPassage) return true;
        if (!bossSecret.WallBroken) return false;
        if (passing || CutsceneBlocking || (waves != null && (waves.IsWaveActive || waves.IsHalted))) return insideBossSecret;

        var player = GameManager.Instance?.Player;
        if (player == null || !player.isActiveAndEnabled || player.Health == null || player.Health.IsDead
            || player.Motor == null || player.Motor.IsConfined) return insideBossSecret;
        if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning) return insideBossSecret;

        var body = BodyCenter(player) - (Vector2)Origin();
        Vector2 face = insideBossSecret ? bossSecret.ChamberFace : bossSecret.HostFace;
        int direction = insideBossSecret ? bossSecret.ChamberDirection : bossSecret.Direction;
        float depth = (body.x - face.x) * direction;
        if (depth >= .55f && depth < 2.1f && body.y >= face.y && body.y < face.y + DungeonDoor.Height)
        {
            secretPassage = true;
            StartCoroutine(TraverseBossSecret(insideBossSecret, player));
            return true;
        }
        return insideBossSecret;
    }

    private IEnumerator TraverseBossSecret(bool returning, PlayerController player)
    {
        const float fade = .15f;
        var targetSecret = bossSecret;
        secretPassageUi = UIManager.Instance;
        secretPassageUi?.PushGameplayBlock();
        secretPassageUi?.StartScreenFade(1f, fade);
        yield return new WaitForSecondsRealtime(fade);
        if (targetSecret != null && ReferenceEquals(targetSecret, bossSecret) && isActiveAndEnabled
            && player != null && player.Health != null && !player.Health.IsDead)
        {
            var activeCells = bossHatchCarved && targetSecret.HatchOpenCells != null
                ? targetSecret.HatchOpenCells
                : targetSecret.OpenCells;
            if (returning)
            {
                insideBossSecret = false;
                terrain?.ShowRoom(activeCells, targetSecret.ToHost);
                // 보스 처치로 Wave가 끝나면 무대의 Room은 비워진다. 비밀 통로의 원래 방을 실행 데이터에서 다시 찾는다.
                var boss = run?.FloorFor(1)?.Room(targetSecret.HostId);
                if (boss != null) stage?.ApplyBackdrop(boss);
                else stage?.ClearBackdrop();
            }
            else
            {
                insideBossSecret = true;
                targetSecret.Visited = true;
                terrain?.ShowRoom(activeCells, targetSecret.ToChamber);
                stage?.ApplyBackdrop(targetSecret.Chamber);
                EnsureBossGateSpawned();
            }
            Teleport(player, (Vector2)Origin() + (returning ? targetSecret.ToHost : targetSecret.ToChamber));
            SoundManager.Instance?.SetBGMEnclosure(!returning);
        }
        ReleaseSecretPassage();
    }

    // 데모 훈련 'Stomper 처치 직후'(CombatSecretTestTransitionSO): Wave를 시작하지 않고 Wave 2 보스방을 처치 직후 상태로 연다. 빌드에서도 쓴다.
    internal bool TryPreviewStomperCleared(PlayerController player, Room room)
    {
        const int stomperWave = 1;
        var clues = run?.FloorFor(0)?.secrets;
        var bossFloor = run?.FloorFor(stomperWave);
        var boss = bossFloor?.layout != null ? bossFloor.Room(bossFloor.layout.bossRoom) : null;
        if (room == null || player == null || player.Health == null || player.Health.IsDead
            || waves == null || waves.TotalWaveCount != stomperWave + 1 || waves.IsWaveActive
            || SecretEvent?.gate == null || boss == null || bossFloor.bossSecret == null
            || clues?.Length != CombatSecretEventSO.RoomCount)
            return false;

        // SuppressAutomaticWaves 상태에서 WaveCellTerrain.ApplyLayout이 아직 돌지 않아
        // TrainingRoomBase의 기본 SpawnRoot 오프셋(9, -2)이 남아 있을 수 있으므로 지형 기준점에 정확히 맞춘다.
        if (terrain != null && waves.SpawnRoot != null)
        {
            var layout = WaveRoomState.LayoutAt(waves.Data, stomperWave);
            waves.SpawnRoot.position = terrain.transform.TransformPoint(layout.spawnOffset);
        }

        TryBeginFloor(stomperWave);
        if (floor != bossFloor) return false;
        for (int i = 0; i < clues.Length; i++)
        {
            clues[i].WallBroken = true;
            clues[i].Visited = true;
            clues[i].Solved = true;
            clues[i].EncounterOrder = i;
        }

        states[boss.Id].cleared = true;
        SwapRoom(boss.Id, false, -1);

        // 보스 방 바닥 위(clearPortal과 겹치지 않는 안전 지점)에 정확히 서도록 배치한다.
        Vector2 standFeet = new Vector2(boss.interior.center.x + 2.5f, boss.interior.yMin + 0.04f);
        Vector2 origin = Origin();
        Vector2 feetOffset = (Vector2)player.transform.position - FacilityAccess.Feet(player);
        player.ResetPlayerPosition(origin + standFeet + feetOffset);
        Physics2D.SyncTransforms();
        RaycastMotor2D.InvalidateAttackQuerySync();
        if (room.VirtualCamera != null) room.VirtualCamera.PreviousStateIsValid = false;

        MarkStomperDefeated();
        PlaceClearPortal();
        waves.CompleteFinalWaveForPreview();
        room.ShowCompletionPortal();
        return bossSecretWall != null && !bossSecretWall.IsInvincible;
    }

    private void ResetSecretGate()
    {
        killedStomper = false;
        bossSecretUnlocked = false;
        bossHatchCarved = false;
        if (insideBossSecret) SoundManager.Instance?.SetBGMEnclosure(false);
        insideBossSecret = false;
        if (bossSecretWall != null)
        {
            bossSecretWall.Broken -= OpenBossSecretWall;
            bossSecretWall.gameObject.SetActive(false);
            Destroy(bossSecretWall.gameObject);
        }
        bossSecretWall = null;
        bossSecretWallVisual = null;
        if (bossChamberExitLeak != null)
        {
            bossChamberExitLeak.gameObject.SetActive(false);
            Destroy(bossChamberExitLeak.gameObject);
        }
        bossChamberExitLeak = null;
        bossSecret = null;
        if (secretGate != null)
        {
            secretGate.gameObject.SetActive(false);
            Destroy(secretGate.gameObject);
        }
        secretGate = null;
    }
}
