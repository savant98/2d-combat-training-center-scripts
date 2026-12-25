using UnityEngine;
using System.Collections.Generic;
using System.Collections;
using System.Linq;

public class EnemyPool : MonoBehaviour
{
    public static EnemyPool Instance;

    private readonly Dictionary<EnemyController, Queue<EnemyController>> pool = new();
    private readonly HashSet<EnemyController> activeEnemies = new();
    private readonly Dictionary<EnemyController, Coroutine> spawnRoutines = new();
    private DataManager records;   // 조우 기록을 남길 세이브. 세이브가 없는 시험 Scene에서는 비어 있다.

    // 등장의 앞뒤 대기와 모델 공개가 끝났는지 UI가 읽기 전용으로 확인합니다.
    public bool IsSpawning(EnemyController enemy) => enemy != null && spawnRoutines.ContainsKey(enemy);
    // 지금 나와 있는 적(읽기 전용). 엘리트 회복 장판이 범위 안의 적을 찾는다.
    public IReadOnlyCollection<EnemyController> ActiveEnemies => activeEnemies;

    private void Awake()
    {
        Instance = this;
    }
    public EnemyController Spawn(EnemyController prefab, Vector3 pos, bool isBoss = false) => Spawn(prefab, pos, isBoss, false);

    // instant: 기본 등장 연출 없이 낸다(2026-12-01 연구소 서버 습격 - 해치 문 연출이 등장을 맡는다). 무적 해제는 한 프레임 뒤.
    public EnemyController Spawn(EnemyController prefab, Vector3 pos, bool isBoss, bool instant) => Spawn(prefab, pos, isBoss, instant, EliteAffixFlags.None);

    // elite: 엘리트 속성(2026-12-14). 등장 초기화(OnSpawn의 체력·쉴드 재설정) 전에 정해 배율·쉴드가 처음부터 반영된다. None이면 지난 등장의 엘리트 상태를 지운다.
    public EnemyController Spawn(EnemyController prefab, Vector3 pos, bool isBoss, bool instant, EliteAffixFlags elite)
    {
        // Enemy Spawn
        if (!pool.ContainsKey(prefab))
            pool[prefab] = new Queue<EnemyController>();

        EnemyController enemy;

        if (pool[prefab].Count > 0)
        {
            enemy = pool[prefab].Dequeue();
            CancelSpawn(enemy);
            enemy.Health.IsBossEnemy = isBoss;
            enemy.gameObject.SetActive(true);
        }
        else
        {
            enemy = Instantiate(prefab);
            enemy.Poolkey = prefab;
            enemy.Health.IsBossEnemy = isBoss;
        }

        activeEnemies.Add(enemy);
        enemy.Velocity = Vector2.zero;
        enemy.externalForce = Vector2.zero;
        enemy.transform.position = pos;
        EnemyEliteAffix.Prepare(enemy, elite);
        spawnRoutines[enemy] = StartCoroutine(SpawnRoutine(enemy, instant)); // 커스텀 초기화 (HP 회복 등)
        return enemy;
    }

    // 미리 만들어 풀에 넣어 둔다(TrainingRoom 입장 로딩). 처음 등장하는 순간에 Prefab을 새로 만드느라 화면이 끊기지 않게 한다.
    // 풀에 쉬고 있는 수가 count가 될 때까지 한 번에 perCall개씩 만들고, 만든 수를 돌려준다.
    public int Prewarm(EnemyController prefab, int count, int perCall = 1)
    {
        if (prefab == null) return 0;
        if (!pool.ContainsKey(prefab))
            pool[prefab] = new Queue<EnemyController>();

        int made = 0;
        while (pool[prefab].Count < count && made < perCall)
        {
            EnemyController enemy = Instantiate(prefab);
            enemy.Poolkey = prefab;
            enemy.gameObject.SetActive(false);
            pool[prefab].Enqueue(enemy);
            made++;
        }
        return made;
    }

    public void Despawn(EnemyController enemy)
    {
        if (!activeEnemies.Remove(enemy))
            return;

        // 생성 코루틴은 Pool 소유이므로 표적의 비활성화만으로 중단되지 않는다.
        CancelSpawn(enemy);
        // 브레이크·경직 자세가 다음 등장의 Animator 기본값으로 남지 않게 끄기 전에 Idle로 풀어 둔다(2026-12-15).
        enemy.ReleaseAnimatorPose();
        enemy.gameObject.SetActive(false);
        enemy.OnDespawn();
        pool[enemy.Poolkey].Enqueue(enemy);
    }

    private IEnumerator SpawnRoutine(EnemyController enemy, bool instant)
    {
        // 기존 StartCoroutine(OnSpawn)처럼 반환 전에 첫 단계(무적·생성 잠금)를 실행한다.
        var sequence = enemy.OnSpawn(instant);
        try
        {
            while (sequence.MoveNext())
                yield return sequence.Current;
            if (enemy != null && enemy.gameObject.activeInHierarchy && enemy.Poolkey != null && enemy.Poolkey.CodexId.Length > 0)
            {
                // 한꺼번에 등장하는 적마다 Scene 전체를 찾지 않도록 한 번 찾은 것을 계속 쓴다.
                if (records == null) records = FindFirstObjectByType<DataManager>();
                if (records != null) records.RecordEnemyEncounter(enemy.Poolkey.CodexId);
            }
        }
        finally
        {
            (sequence as System.IDisposable)?.Dispose();
            spawnRoutines.Remove(enemy);
        }
    }

    private void CancelSpawn(EnemyController enemy)
    {
        if (!spawnRoutines.TryGetValue(enemy, out var routine)) return;
        spawnRoutines.Remove(enemy);
        if (routine != null) StopCoroutine(routine);
    }

    public void DespawnAll()
    {
        var list = activeEnemies.ToArray();

        foreach (var enemy in list)
        {
            Despawn(enemy);
        }

        activeEnemies.Clear();
    }
    public void FreezeAll()
    {
        foreach (var enemy in activeEnemies)
        {
            enemy.EnterFreeze();
        }
    }
}
