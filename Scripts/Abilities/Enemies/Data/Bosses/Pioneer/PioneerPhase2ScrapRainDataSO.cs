using UnityEngine;

/// <summary>
/// 파이오니어 2페이즈 상시 랜덤 환경 낙하 설정 SO.
/// 1) 고철을 뭉친 커다란 스크랩 덩어리(PioneerFallingScrapPlatform): 착지 뒤에도 남지만 발판이 아니다(2026-12-06 11차 사용자 요청).
///    서거나 막히는 충돌 없이 Player 공격으로 부술 수 있고, 파이오니어가 어떤 이동으로든 몸·드릴로 닿으면 보스를 멈추지 않고 부서진다(추가 스크랩 탄막 없음).
/// 2) Player 크기만한 낙석(PioneerFallingRockHazard): 주기적으로 계속 떨어지며 바닥에 닿는 즉시 부서진다.
/// </summary>
[CreateAssetMenu(menuName = "Enemy/Pioneer/Phase 2 Scrap Rain Data")]
public sealed class PioneerPhase2ScrapRainDataSO : ScriptableObject
{
    [Header("2페이즈 커다란 스크랩 덩어리 낙하 주기")]
    public bool enabled = true;
    [Min(0.2f)] public float initialDelay = 1.4f;
    [Min(0.8f)] public float spawnInterval = 4.6f;
    [Min(0f)] public float intervalJitter = 1.2f;
    [Min(1)] public int maxActivePiles = 4;

    [Header("압착 스크랩 배치·낙하 물리")]
    [Min(2f)] public float wallMargin = 7.0f;
    [Min(2f)] public float minSpacingBetweenPiles = 10.0f;
    [Min(1f)] public float minPlayerOffsetX = 4.0f;
    [Min(0.2f)] public float warningDuration = 0.70f;
    [Min(2f)] public float spawnHeight = 14.5f;
    [Min(5f)] public float fallGravity = 34f;
    [Min(5f)] public float maxFallSpeed = 32f;
    public Vector2 pileSize = new(4.2f, 3.4f);

    [Header("파괴 가능 체력(Player 공격)")]
    [Min(1f)] public float pileMaxHealth = 120f;

    [Header("2페이즈 Player 크기 낙석 환경 패턴(바닥 충돌 시 즉시 파괴)")]
    public bool enableFallingRocks = true;
    [Min(0.2f)] public float rockInitialDelay = 1.0f;
    [Min(0.5f)] public float rockSpawnInterval = 2.4f;
    [Min(0f)] public float rockIntervalJitter = 0.7f;
    [Min(1)] public int maxActiveRocks = 3;
    [Min(0.2f)] public float rockWarningDuration = 0.72f;
    [Min(5f)] public float rockFallGravity = 30f;
    [Min(5f)] public float rockMaxFallSpeed = 26f;
    public Vector2 rockSize = new(1.25f, 1.35f);
    public WeaponBaseSO.DamageInfo rockDamageInfo = new() { damage = 15f };

    [Header("프리팹")]
    public PioneerFallingScrapPlatform pilePrefab;
    public PioneerFallingRockHazard rockPrefab;

    [Header("연출 피드백")]
    public FeedbackDataSO warningFeedback;
    public FeedbackDataSO landFeedback;
    public FeedbackDataSO playerBreakFeedback;
    public FeedbackDataSO bossShatterFeedback;
    public FeedbackDataSO rockBreakFeedback;
}
