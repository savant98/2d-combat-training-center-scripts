using System;
using UnityEngine;

/// <summary>
/// 서버 방어(연구소 광학병기훈련 W1, 2026-11-30) 규칙. DungeonWaveSettings.serverDefense로 연결하면 그 던전은
/// '상시 서버 홀' 방식이 된다: 시작 방(서버 홀 — 서버 코어가 있는 템플릿)은 원점에 계속 세워 두고 다른 방은 remoteRoomOffset으로 옮겨 세운다.
/// 습격(사용자 결정 — 주기 습격 + 예고, 타이머 항상 진행): 첫 클리어 전투 방 수가 startAfterClears에 닿으면 무장 → firstRaidDelay 뒤 예고(warningTime)
/// → 습격대 등장(난이도 단계별 크기) → raidIntervals[단계]초마다 다음 예고. 서버는 쉴드 → 본체 순으로 피해를 받고 본체 0 = 훈련 실패.
/// 값은 판단값(사용자 미확인)이며 Wave 격자 Tool 던전 설정에서 이 SO를 인라인으로 고친다.
/// </summary>
[CreateAssetMenu(menuName = "Training/Dungeon/Server Defense Rules", fileName = "ServerDefenseRules")]
public sealed class DungeonSiegeRulesSO : ScriptableObject
{
    [Serializable]
    public sealed class Raider
    {
        [Tooltip("습격 적 Prefab(루트 EnemyController).")]
        public GameObject prefab;
        [Tooltip("습격대 크기 계산 단위(Swarmer 묶음 1.5, 보통 1).")]
        [Min(.1f)] public float units = 1f;
        [Tooltip("한 번에 함께 나오는 수(Swarmer = 3).")]
        [Min(1)] public int pack = 1;
        [Tooltip("공중 적(공중 해치로 나온다).")]
        public bool flying;
        [Tooltip("난이도 단계(0 입문 ~ 4 특급)별 가중치. 0이면 그 단계에서 나오지 않는다.")]
        public float[] weights = { 1f, 1f, 1f, 1f, 1f };
    }

    [Header("시작·주기")]
    [Tooltip("훈련 한 판의 첫 클리어 전투 방 수가 이 값에 닿으면 습격이 무장된다.")]
    [Min(0)] public int startAfterClears = 3;
    [Tooltip("무장 뒤 첫 예고까지(초).")]
    [Min(0f)] public float firstRaidDelay = 20f;
    [Tooltip("예고(경보·카운트다운) 길이(초).")]
    [Min(1f)] public float warningTime = 15f;
    [Tooltip("난이도 단계(0~4)별 습격 간격(초, 습격 시작 시각 기준).")]
    public float[] raidIntervals = { 225f, 204f, 180f, 156f, 135f }; // 9차(2026-12-03 사용자 — '서버실 침입 주기를 지금의 3배로'): 75·68·60·52·45초의 3배
    [Tooltip("난이도 단계(0~4)별 습격대 크기(단위).")]
    public float[] raidUnits = { 3f, 4f, 5f, 6.5f, 8f };
    [Tooltip("안전 상한: 홀에 살아 있는 습격 적 단위가 이 값 이상이면 다음 생성을 미룬다(처치되면 이어서 나온다). "
        + "2026-12-04 사용자 — 이전 습격대가 남아 있어도 다음 습격 카운트는 진행되고 습격대도 줄이지 않고 나온다(예전에는 남은 단위만큼 새 습격대를 줄였다).")]
    [Min(1f)] public float maxAliveUnits = 40f;
    [Tooltip("습격대 묶음 사이 최소 간격(초). 묶음 안(Swarmer 3마리)은 0.08초 간격으로 함께 나온다.")]
    [Min(0f)] public float spawnSpacing = .35f;
    [Tooltip("켜면 1배 기준으로 습격 시작부터 다음 습격 lastSpawnLead초 전까지 묶음을 나눠 낸다. 끄면 습격 시작부터 spawnSpacing 간격으로 낸다.")]
    public bool spreadUntilNextWarning = true;
    [Tooltip("생성 속도 1배 기준으로 마지막 묶음부터 다음 습격 시작까지 남기는 시간(초).")]
    [Min(0f)] public float lastSpawnLead = 20f;
    [Tooltip("습격 중 적 생성 속도. 첫 묶음 이후의 생성 대기 시간을 이 값으로 나눈다.")]
    [Min(1f)] public float spawnRateMultiplier = 1f;

    [Header("습격 적 테이블")]
    [Tooltip("켜면 습격 적의 종·단계별 가중치·공중 여부·단위·묶음 수를 던전 동적 구성 규칙에서 가져온다. 보장 습격 적과 같은 Prefab은 가중치 추첨에서 뺀다.")]
    public bool rosterFromEncounter = true;
    [Tooltip("습격 적 목록(rosterFromEncounter를 끄거나 던전에 동적 구성 규칙이 없을 때만 쓴다).")]
    public Raider[] roster = Array.Empty<Raider>();
    [Tooltip("난이도 단계가 guaranteedFromTier 이상이면 습격마다 정확히 guaranteedCount마리 넣는 적(2026-12-04 사용자 — '상급 이상부터 Aegis 한 마리'). "
        + "습격대 크기 예산에 포함되고 습격 첫 묶음으로 나온다. 단위·공중 여부는 동적 구성 규칙에 같은 Prefab이 있으면 그 값을 쓴다. 가중치는 쓰지 않는다.")]
    public Raider guaranteedRaider = new Raider { units = 3f, flying = true };
    [Tooltip("보장 습격 적이 나오기 시작하는 난이도 단계(0 입문 ~ 4 특급, 3 = 상급).")]
    [Range(0, 4)] public int guaranteedFromTier = 3;
    [Tooltip("습격마다 넣는 보장 습격 적 수.")]
    [Min(0)] public int guaranteedCount = 1;

    [Header("서버")]
    [Tooltip("서버 쉴드 최대치.")]
    [Min(1f)] public float shieldMax = 3250f;
    [Tooltip("마지막 피해 뒤 쉴드 재생이 시작되기까지(초).")]
    [Min(0f)] public float shieldRegenDelay = 4f;
    [Tooltip("쉴드 재생 속도(초당).")]
    [Min(0f)] public float shieldRegenRate = 40f;
    [Tooltip("서버 본체 체력 최대치(재생 없음).")]
    [Min(1f)] public float healthMax = 5000f;
    [Tooltip("본체가 이 비율 이하로 내려가면 위험 경보.")]
    [Range(0f, 1f)] public float criticalRatio = .35f;

    [Header("상시 서버 홀")]
    [Tooltip("서버 홀이 아닌 방을 세울 방 로컬 오프셋(칸 — 서버 홀·씬의 다른 방과 겹치지 않는 먼 자리).")]
    public Vector2Int remoteRoomOffset = new Vector2Int(640, 0);
    [Tooltip("Player가 홀에 없을 때 습격 적의 체력바·소리를 끄고 Animator는 항상 갱신(멈춰 보이지 않게)한다.")]
    public bool reduceAwayLoad = true;
    [Tooltip("홀 밖에서 찍는 CCTV·원격 실시간 시야에 깔 홀 벽면 키트(RoomWallBackdrop). 서버 홀이 시차 배경 방이면 방 설정에 키트가 없어서 이것을 쓴다"
        + "(없으면 홀 바깥·배경이 검게 찍힌다 — 4차 사용자 지적).")]
    public GameObject cctvWallKit;

    [Header("원격 방어(3차 — 방 안 원격 콘솔·서버 홀 방어 장치)")]
    [Tooltip("서버 회복 콘솔이 되돌리는 본체 체력 비율(최대 체력 기준).")]
    [Range(0f, 1f)] public float repairFraction = .35f;
    [Tooltip("원격 조종을 시작할 때(콘솔·서버 홀 장치).")]
    public FeedbackDataSO remoteLinkOnFeedback;
    [Tooltip("원격 조종을 끝낼 때.")]
    public FeedbackDataSO remoteLinkOffFeedback;
    [Tooltip("방어막 재생성 콘솔이 작동할 때(콘솔 자리와 서버 홀 서버 자리).")]
    public FeedbackDataSO shieldRestoreFeedback;
    [Tooltip("서버 회복 콘솔이 작동할 때(콘솔 자리와 서버 홀 서버 자리).")]
    public FeedbackDataSO serverRepairFeedback;

    /// <summary>단계(0~4)의 값(배열이 짧으면 마지막 값).</summary>
    public static float At(float[] values, int tier, float fallback)
    {
        if (values == null || values.Length == 0) return fallback;
        return values[Mathf.Clamp(tier, 0, values.Length - 1)];
    }
}
