using UnityEngine;

/// <summary>
/// 포탑 받침(연구소 3차, 2026-12-01 사용자 요청 — DESIGN_V3 §3.6: 포탑은 Enemy와 같은 체력 시스템). 템플릿에 놓는 물체(LabTurretFloor·LabTurretCeiling)는 이 받침이고,
/// 방을 세우면 그 자리에 포탑 Enemy(LabSentryFloor·LabSentryCeiling)를 등장 연출 없이 즉시 낸다(EnemyPool 즉시 생성 — 방 클리어 조건에 들지 않음).
/// 포탑 Enemy는 기존 Enemy의 체력·HP 표시·피격·자동 조준 대상을 그대로 쓴다(2차의 따로 만든 체력 고리·번쩍임은 지웠다).
/// - 방 클리어(IDungeonRoomHazard) = 포탑 정지(IDungeonSentry.SetSentryHalted — AI 멈춤·정지 자세), 포탑이 죽으면 받침은 잔해 모습(Visual/Wreck).
/// - 방을 떠나면(Prop 반환) 살아 있는 포탑을 풀로 돌려보낸다. 풀에서 다른 쪽이 다시 꺼낸 포탑은 건드리지 않는다(체력 수명 번호로 확인).
/// 자식: Visual/Base, Visual/Wreck(평소 꺼짐), SpawnPoint(포탑 Enemy 루트 자리).
/// </summary>
[DisallowMultipleComponent]
public sealed class PropTurretMount : MonoBehaviour, IDungeonPropSettings, IDungeonPropPart, IDungeonRoomHazard, IDungeonSpawnRangeExempt
{
    [SerializeField, Tooltip("낼 포탑 Enemy Prefab(LabSentryFloor·LabSentryCeiling)")] private EnemyController sentryPrefab;
    [SerializeField, Min(1f), Tooltip("격자 Tool 범위 원 반지름(칸) — 포탑 패턴 사거리와 맞춘다")] private float previewRange = 16f;

    private Transform spawnPoint;
    private Renderer[] wreck;
    private EnemyController sentry;
    private uint sentryLife;
    private bool halted, broken, cached;

    /// <summary>지금 낸 포탑 Enemy(없거나 죽었으면 null — 검사용).</summary>
    public EnemyController Sentry => SentryAlive ? sentry : null;
    public bool IsBroken => broken;
    public bool IsHalted => halted || broken;

    public WaveDeviceParameter[] PropParameters => System.Array.Empty<WaveDeviceParameter>();
    public void ApplyPropSettings(WaveDeviceSetting[] overrides) { }

    public bool TryGetPropRange(WaveDeviceSetting[] overrides, out WaveDeviceRange range)
    {
        // 원형 범위의 Size.x는 반지름이다.
        range = new WaveDeviceRange(WaveEnvironmentTool.RangeShape.Circle, Vector2.zero, Vector2.one * previewRange, new Color(1f, .22f, .16f, .5f));
        return true;
    }

    private void Awake() => Cache();

    private void Cache()
    {
        if (cached) return;
        cached = true;
        spawnPoint = LabPropSettings.Find(transform, "SpawnPoint");
        wreck = LabPropSettings.Renderers(transform, "Visual/Wreck");
    }

    private bool SentryAlive => sentry != null && sentry.gameObject.activeInHierarchy && (sentry.Health == null || sentry.Health.LifeVersion == sentryLife);

    public void OnPropSpawned(DungeonProp prop)
    {
        Cache();
        halted = broken = false;
        LabPropSettings.Show(wreck, false);
        SpawnSentry();
    }

    public void OnPropReturning(DungeonProp prop) => ReleaseSentry();

    // 방을 떠날 때 무대는 Prop을 풀로 바로 돌려보낸다(DungeonRoomStage 즉시 반환 — OnPropReturning 없이 끄기만 함).
    // 그때도 포탑 Enemy를 거둔다(안 거두면 같은 원격 좌표에 겹쳐 선 다른 방에서 떠 있는 채 Player를 쏜다 — 3차 검수 중 발견).
    private void OnDisable()
    {
        if (Application.isPlaying && gameObject.scene.isLoaded) ReleaseSentry();
    }

    private void ReleaseSentry()
    {
        // 풀 반환이 처치 처리기도 지운다(EnemyController.OnDespawn).
        if (SentryAlive && EnemyPool.Instance != null && sentry.gameObject.scene.isLoaded) EnemyPool.Instance.Despawn(sentry);
        sentry = null;
    }

    private void SpawnSentry()
    {
        sentry = null;
        if (sentryPrefab == null || EnemyPool.Instance == null || !Application.isPlaying) return;
        Vector3 at = spawnPoint != null ? spawnPoint.position : transform.position;
        var unit = EnemyPool.Instance.Spawn(sentryPrefab, at, false, true);
        if (unit == null) return;
        sentry = unit;
        sentryLife = unit.Health != null ? unit.Health.LifeVersion : 0u;
        unit.SetWaveDeathHandler(OnSentryDied);
        var control = unit.GetComponent<IDungeonSentry>();
        if (control != null) control.SetSentryHalted(halted, true);
    }

    private void OnSentryDied()
    {
        var unit = sentry;
        broken = true;
        sentry = null;
        LabPropSettings.Show(wreck, true);
        if (unit != null && EnemyPool.Instance != null) EnemyPool.Instance.Despawn(unit);
    }

    public void SetHazardHalted(bool halt, bool instant)
    {
        halted = halt;
        if (!SentryAlive) return;
        var control = sentry.GetComponent<IDungeonSentry>();
        if (control != null) control.SetSentryHalted(halt, instant);
    }
}
