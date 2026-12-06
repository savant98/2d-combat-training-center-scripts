using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 파이오니어 2페이즈 상시 랜덤 낙하 스크랩 관리자.
/// 다른 AI 패턴과 독립적으로 보스가 2페이즈에 진입해 살아 있는 동안 계속 하늘에서 고철 덩어리를 떨어뜨린다.
/// 2026-12-06 사용자 요청: 덩어리는 발판이 아니다. 보스가 어떤 방식으로 움직이든 몸(차체 윤곽·드릴)이 닿으면 보스를 멈추지 않고 부서진다(LateUpdate).
/// 보스 사망·비활성·풀 반환 시 남아 있는 덩어리를 모두 정리한다.
/// </summary>
[DisallowMultipleComponent]
public sealed class PioneerPhase2ScrapRain : MonoBehaviour
{
    [SerializeField] private EnemyController controller;
    [SerializeField] private AiPatternDirector director;
    [SerializeField] private PioneerRig rig;
    [SerializeField] private PioneerPhase2ScrapRainDataSO data;

    // 보스 몸과 덩어리가 닿았는지 볼 때: 드릴 굵기(칸, 원뿔 밑동 반지름 정도)와 차체 윤곽을 담을 버퍼
    private const float DrillContactRadius = .45f;
    private Vector2[] hullBuffer = new Vector2[0];

    private readonly List<PioneerFallingScrapPlatform> ownedPiles = new();
    private readonly List<PioneerFallingRockHazard> ownedRocks = new();
    private float nextSpawnTime;
    private float nextRockTime;
    private bool phase2Started;
    private int spawnSerial;
    private int rockSerial;

    public PioneerPhase2ScrapRainDataSO Data => data;
    public int ActivePileCount => ownedPiles.Count;
    public int ActiveRockCount => ownedRocks.Count;
    public int TotalSpawned { get; private set; }
    public int TotalRocksSpawned { get; private set; }
    public int RocksShatteredCount { get; private set; }
    public int BossShatteredCount { get; private set; }
    public int PlayerBrokenCount { get; private set; }
    public bool IsActiveInPhase2 => phase2Started && isActiveAndEnabled && controller != null
        && controller.Health != null && controller.Health.currentHP > 0f;

    private void Awake()
    {
        ResolveReferences();
    }

    private void ResolveReferences()
    {
        if (controller == null) controller = GetComponent<EnemyController>();
        if (director == null) director = GetComponent<AiPatternDirector>();
        if (rig == null) rig = GetComponent<PioneerRig>();
    }

    private void OnEnable()
    {
        ResolveReferences();
        phase2Started = false;
        nextSpawnTime = 0f;
        nextRockTime = 0f;
        TotalSpawned = 0;
        TotalRocksSpawned = 0;
        RocksShatteredCount = 0;
        BossShatteredCount = 0;
        PlayerBrokenCount = 0;
        spawnSerial = 0;
        rockSerial = 0;
        ClearAllPiles();
        if (controller != null && controller.Health != null)
            controller.Health.OnDeath += HandleOwnerDeath;
    }

    private void OnDisable()
    {
        if (controller != null && controller.Health != null)
            controller.Health.OnDeath -= HandleOwnerDeath;
        phase2Started = false;
        ClearAllPiles();
    }

    private void HandleOwnerDeath()
    {
        phase2Started = false;
        ClearAllPiles();
    }

    private void Update()
    {
        PruneDestroyed();
        if (data == null || !data.enabled || data.pilePrefab == null || controller == null || controller.Health == null)
            return;
        if (controller.Health.currentHP <= 0f || controller.Motor == null)
            return;

        bool inPhase2 = IsPhase2();
        if (!inPhase2)
        {
            if (phase2Started)
            {
                phase2Started = false;
                ClearAllPiles();
            }
            return;
        }

        if (!phase2Started)
        {
            phase2Started = true;
            nextSpawnTime = Time.time + data.initialDelay;
            nextRockTime = Time.time + data.rockInitialDelay;
        }

        if (controller.Brain != null && controller.Brain.IsPaused) return;

        // 1) 커다란 고철 덩어리 낙하(바닥에 착지 후 남는다 — 발판·장애물이 아니고, 보스 몸에 닿거나 Player가 부수면 사라진다)
        if (data.pilePrefab != null && ownedPiles.Count < Mathf.Max(1, data.maxActivePiles) && Time.time >= nextSpawnTime)
        {
            if (TrySpawnOne())
            {
                float jitter = data.intervalJitter > 0f ? Random.Range(-data.intervalJitter, data.intervalJitter) : 0f;
                nextSpawnTime = Time.time + Mathf.Max(0.8f, data.spawnInterval + jitter);
            }
            else
            {
                nextSpawnTime = Time.time + 0.6f;
            }
        }

        // 2) Player 크기만한 주기적 낙석 환경 패턴(바닥 충돌 시 즉시 파괴)
        if (data.enableFallingRocks && data.rockPrefab != null
            && ownedRocks.Count < Mathf.Max(1, data.maxActiveRocks) && Time.time >= nextRockTime)
        {
            if (SpawnRockAtOrRandom(null) != null)
            {
                float jitter = data.rockIntervalJitter > 0f ? Random.Range(-data.rockIntervalJitter, data.rockIntervalJitter) : 0f;
                nextRockTime = Time.time + Mathf.Max(0.6f, data.rockSpawnInterval + jitter);
            }
            else
            {
                nextRockTime = Time.time + 0.5f;
            }
        }
    }

    // 보스 몸이 덩어리에 닿으면 부순다(돌진·후방 돌진·땅속 습격의 비행·회전 등 모든 이동, 덩어리가 떨어지다 보스에 닿는 경우 포함).
    // 패턴이 움직인 뒤의 자세로 재도록 LateUpdate에서 본다. 땅속에 숨어 피격 판정이 꺼진 동안은 몸이 바닥 아래라 닿지 않는다.
    private void LateUpdate()
    {
        if (PioneerFallingScrapPlatform.ActivePiles.Count == 0 || controller == null || rig == null) return;
        if (controller.Health == null || controller.Health.currentHP <= 0f || !rig.IsHittable) return;
        if (hullBuffer.Length < rig.HullPointCount) hullBuffer = new Vector2[rig.HullPointCount];
        int count = rig.HullWorldNonAlloc(hullBuffer);
        if (count < 3) return;
        PioneerFallingScrapPlatform.ShatterTouching(controller, hullBuffer, count, rig.DrillBaseWorld, rig.DrillTipWorld, DrillContactRadius, controller.Velocity);
    }

    private bool IsPhase2()
    {
        if (director != null && director.PhaseIndex >= 1) return true;
        if (controller != null && controller.Health != null && controller.Health.maxHP > 0f)
            return controller.Health.currentHP / controller.Health.maxHP < 0.7f;
        return false;
    }

    /// <summary>검증·외부 트리거용: 지정 X 또는 랜덤 위치에 즉시 낙하 스크랩을 하나 소환한다.</summary>
    public PioneerFallingScrapPlatform SpawnAtOrRandom(float? explicitX = null)
    {
        PruneDestroyed();
        if (data == null || data.pilePrefab == null || controller == null || controller.Motor == null) return null;
        if (!ResolveArenaSpan(out float minX, out float maxX, out float floorY)) return null;

        float x;
        if (explicitX.HasValue)
        {
            x = Mathf.Clamp(explicitX.Value, minX, maxX);
        }
        else if (!TryPickSpawnX(minX, maxX, out x))
        {
            return null;
        }

        return SpawnAt(x, floorY);
    }

    private bool TrySpawnOne()
    {
        return SpawnAtOrRandom(null) != null;
    }

    private bool ResolveArenaSpan(out float minX, out float maxX, out float floorY)
    {
        float refX = transform.position.x;
        float feetY = rig != null ? rig.FeetWorldY : transform.position.y - 1.725f;
        var motor = controller.Motor;

        // 바닥 아래 레이로 기준 바닥선 확보
        var floorHit = motor.RaycastFloorBelow(new Vector2(refX, feetY + 1.5f), 0.5f, 16f);
        floorY = floorHit.collider != null ? floorHit.point.y : feetY;

        // 바닥 위 +5.5칸 높이에서 양쪽 벽을 잰다(바닥 가까이의 낮은 지형·장치에 걸리지 않게).
        var probe = new Vector2(refX, floorY + 5.5f);
        var left = motor.RaycastEnvironment(probe, Vector2.left, 180f);
        var right = motor.RaycastEnvironment(probe, Vector2.right, 180f);

        float margin = Mathf.Max(2.5f, data.wallMargin);
        minX = left.collider != null ? left.point.x + margin : refX - 40f;
        maxX = right.collider != null ? right.point.x - margin : refX + 40f;
        if (maxX <= minX + 1f) return false;
        return true;
    }

    private bool TryPickSpawnX(float minX, float maxX, out float chosenX)
    {
        chosenX = 0f;
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        float playerX = player != null ? player.transform.position.x : transform.position.x;
        float spacing = Mathf.Max(3f, data.minSpacingBetweenPiles);

        for (int attempt = 0; attempt < 16; attempt++)
        {
            // 플레이어 주변(±36칸)과 맵 전체를 섞어 자연스럽고 전투에 의미 있는 위치에 떨어뜨린다.
            float x = attempt < 10
                ? Mathf.Clamp(playerX + Random.Range(-32f, 32f), minX, maxX)
                : Random.Range(minX, maxX);

            if (attempt < 10 && Mathf.Abs(x - playerX) < data.minPlayerOffsetX) continue;
            bool overlaps = false;
            for (int i = 0; i < ownedPiles.Count; i++)
            {
                var p = ownedPiles[i];
                if (p != null && p.IsAlive && Mathf.Abs(p.transform.position.x - x) < spacing)
                {
                    overlaps = true;
                    break;
                }
            }
            if (overlaps) continue;
            chosenX = x;
            return true;
        }
        return false;
    }

    private PioneerFallingScrapPlatform SpawnAt(float x, float baseFloorY)
    {
        var motor = controller.Motor;
        var floorHit = motor.RaycastFloorBelow(new Vector2(x, baseFloorY + 6f), 0.5f, 16f);
        float landY = floorHit.collider != null ? floorHit.point.y : baseFloorY;

        float startHeight = data.spawnHeight;
        var ceiling = motor.RaycastEnvironment(new Vector2(x, landY + 1f), Vector2.up, startHeight + 3f);
        if (ceiling.collider != null)
            startHeight = Mathf.Clamp(ceiling.point.y - landY - data.pileSize.y - 0.4f, 4.5f, startHeight);

        var instance = Instantiate(data.pilePrefab, new Vector3(x, landY, 0f), Quaternion.identity);
        instance.name = "PioneerPhase2Scrap_" + (++spawnSerial);
        instance.Initialize(controller, data, new Vector2(x, landY), startHeight, HandlePileRemoved);
        ownedPiles.Add(instance);
        TotalSpawned++;

        if (data.warningFeedback != null && FeedbackPlayer.Instance != null)
            FeedbackPlayer.Instance.Play(data.warningFeedback, new Vector2(x, landY));
        return instance;
    }

    /// <summary>검증·외부 트리거용: 지정 X 또는 랜덤 위치에 Player 크기 낙석을 하나 소환한다(바닥 충돌 시 즉시 파괴).</summary>
    public PioneerFallingRockHazard SpawnRockAtOrRandom(float? explicitX = null)
    {
        PruneDestroyed();
        if (data == null || data.rockPrefab == null || controller == null || controller.Motor == null) return null;
        if (!ResolveArenaSpan(out float minX, out float maxX, out float floorY)) return null;

        float x;
        if (explicitX.HasValue)
        {
            x = Mathf.Clamp(explicitX.Value, minX, maxX);
        }
        else
        {
            var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
            float playerX = player != null ? player.transform.position.x : transform.position.x;
            // 플레이어 주변(±24칸)과 전장 전체에 고르게 낙석을 떨어뜨린다.
            x = Random.value < 0.72f
                ? Mathf.Clamp(playerX + Random.Range(-22f, 22f), minX, maxX)
                : Random.Range(minX, maxX);
        }

        var motor = controller.Motor;
        var floorHit = motor.RaycastFloorBelow(new Vector2(x, floorY + 6f), 0.5f, 16f);
        float landY = floorHit.collider != null ? floorHit.point.y : floorY;
        float startHeight = data.spawnHeight;
        var ceiling = motor.RaycastEnvironment(new Vector2(x, landY + 1f), Vector2.up, startHeight + 3f);
        if (ceiling.collider != null)
            startHeight = Mathf.Clamp(ceiling.point.y - landY - data.rockSize.y - 0.4f, 4.5f, startHeight);

        var rock = Instantiate(data.rockPrefab, new Vector3(x, landY, 0f), Quaternion.identity);
        rock.name = "PioneerPhase2Rock_" + (++rockSerial);
        rock.Initialize(controller, data, new Vector2(x, landY), startHeight, HandleRockShattered);
        ownedRocks.Add(rock);
        TotalRocksSpawned++;
        return rock;
    }

    private void HandleRockShattered(PioneerFallingRockHazard rock)
    {
        ownedRocks.Remove(rock);
        RocksShatteredCount++;
    }

    private void HandlePileRemoved(PioneerFallingScrapPlatform pile, bool byBoss)
    {
        ownedPiles.Remove(pile);
        if (byBoss) BossShatteredCount++;
        else PlayerBrokenCount++;
    }

    private void PruneDestroyed()
    {
        for (int i = ownedPiles.Count - 1; i >= 0; i--)
            if (ownedPiles[i] == null || !ownedPiles[i].IsAlive) ownedPiles.RemoveAt(i);
        for (int i = ownedRocks.Count - 1; i >= 0; i--)
            if (ownedRocks[i] == null || !ownedRocks[i].IsAlive) ownedRocks.RemoveAt(i);
    }

    public void ClearAllPiles()
    {
        for (int i = ownedPiles.Count - 1; i >= 0; i--)
        {
            var pile = ownedPiles[i];
            if (pile != null) pile.ForceCleanup();
        }
        ownedPiles.Clear();
        for (int i = ownedRocks.Count - 1; i >= 0; i--)
        {
            var rock = ownedRocks[i];
            if (rock != null) rock.ForceCleanup();
        }
        ownedRocks.Clear();
    }
}
