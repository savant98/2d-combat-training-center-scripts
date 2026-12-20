using UnityEngine;

// 집게 크레인 스크랩 투하 값(2026-12-19 광산 새 적 — 2차 검수: 광석 대신 Pioneer 보스전 스크랩, 3차 검수: Bomber와 같은 투하 조건). 패턴: ClawCraneScrapDropAbility.
// 투하 조건(가로 차·높이 범위)은 Bomber 폭탄 투하(Bomber_BombDrop_Data)와 같은 값·기준의 독립 사본이다 — 쥔 스크랩(그림 아래 끝)과 대상 자리의 차를 본다.
// 떨어지는 스크랩은 Pioneer 2페이즈 낙하 스크랩(PioneerFallingRockHazard)을 그대로 쓴다 — 경고·낙하·부서짐 값은 scrapData, 피해는 이 SO의 damage(Enemy Tool 패턴 피해 칸).
[CreateAssetMenu(menuName = "Enemy/Ability Data/Claw Crane Scrap Drop")]
public class ClawCraneScrapDropDataSO : FlyingAbilityDataSO
{
    [Tooltip("투하 순간 쥔 스크랩과 대상의 가로 차 한도(칸). Bomber 폭탄 투하와 같은 값·기준.")]
    [Min(0f)] public float alignmentTolerance = .45f;
    [Tooltip("투하 순간 쥔 스크랩(그림 아래 끝)이 대상보다 이만큼 이상 위여야 한다(칸). Bomber와 같은 값.")]
    [Min(0f)] public float minimumDropHeight = 2f;
    [Tooltip("투하 순간 쥔 스크랩이 대상보다 이만큼 이하 위여야 한다(칸). Bomber와 같은 값. 이 범위 안이면 지금 높이에서 떨어뜨린다.")]
    [Min(0f)] public float maximumDropHeight = 12f;
    [Min(0f)] public float maxStartDistance = 10f;
    [Tooltip("천장과 몸 위 사이에 남길 여유(칸). 높이 범위의 위 끝을 천장 아래로 줄인다.")]
    [Min(0f)] public float ceilingMargin = 1f;
    [Tooltip("준비 시간이 지나도 투하 조건(가로·높이·흔들림)을 채울 때까지 준비를 늘릴 수 있는 최대 시간(초). 넘으면 투하하지 않고 그만둔다(쿨타임은 적용).")]
    [Min(0f)] public float maxApproachTime = 3f;
    [Tooltip("준비 마지막에 쥔 스크랩의 흔들림을 가라앉히는 시간(초). 가라앉아야 경고 자리와 쥔 그림 자리가 맞는다.")]
    [Min(0f)] public float settleTime = .3f;
    [Tooltip("흔들림을 가라앉히는 끄는 힘의 진동수(라디안/초)")]
    [Min(.5f)] public float settleFrequency = 6f;
    [Tooltip("준비를 시작하며 집게를 한 번 닫는 시간(초). 그 뒤 놓을 때까지 고정한다.")]
    [Min(.01f)] public float closeTime = .15f;
    [Tooltip("지금 높이가 투하 높이 범위 밖일 때 범위 끝에서 안쪽으로 들어가 떠 있는 거리(칸)")]
    [Min(0f)] public float bandInset = .3f;
    [Tooltip("몸이 대상 위 이 가로 거리(칸) 안에 들면 쥔 스크랩의 흔들림을 가라앉히기 시작한다")]
    [Min(0f)] public float settleRange = 1.2f;
    [Tooltip("투하를 허락하는 흔들림 각(도) — 쥔 스크랩이 거의 바로 아래에 멈춰 있어야 경고 자리와 쥔 그림이 맞는다")]
    [Min(0f)] public float settleAngle = 2f;
    [Tooltip("투하를 허락하는 흔들림 각속도(도/초)")]
    [Min(0f)] public float settleRate = 20f;
    [Tooltip("몸이 지형(배관·턱)에 막혀 이 시간(초) 동안 떠 있을 자리로 거의 움직이지 못하고 투하 조건도 못 채우면 바로 그만둔다 — 준비를 헛되이 늘리지 않는다")]
    [Min(.05f)] public float blockedGiveUpTime = .5f;
    public float holdJaw = -3f;
    public float releaseJaw = 40f;
    [Tooltip("Pioneer 낙하 스크랩 값(경고 시간 = 집게를 여는 때까지, 낙하·부서짐 효과). 피해는 아래 damage를 쓴다.")]
    public PioneerPhase2ScrapRainDataSO scrapData;
    [Tooltip("떨어진 스크랩이 Player에 닿을 때 피해(Enemy Tool 패턴 피해 칸). scrapData의 낙하 피해 대신 이 값을 쓴다.")]
    public WeaponBaseSO.DamageInfo damage = new() { damage = 15f };
    public FeedbackDataSO releaseFeedback;
}
