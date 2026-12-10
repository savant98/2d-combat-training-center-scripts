using UnityEngine;

// 추적자(Pursuer) 잡기 돌진(덮치기): 사거리(minRange ~ range) 안에서 몸이 지나갈 길이 열리면 플레이어를 겨누고(준비 — 톱날 가속·불꽃·배 가시 반쯤·붉은 예고선, 마지막 0.15초 코어 깜빡임)
// → 겨눔을 고정한 뒤 머리·톱날부터 직선으로 빠르게 덮친다(실행) → 닿으면 Player 최대 체력의 catchMaxHealthRatio(광폭 berserkCatchMaxHealthRatio)만큼 피해를 주고 밀어낸 뒤,
// 잡기 자세(catchPoseSeconds)를 지나 돌아서서 retreatSeconds 동안 물러났다가 다시 쫓는다(회수). 빗나가면 짧게 멈췄다가 추격으로 돌아간다(광폭이면 재덮치기 1회).
// 잡기 피해·밀어냄·물러남 값은 잡기 돌진·천장 낙하·광폭 재덮치기가 함께 쓴다(공용 — 잡기 규칙 '잡히면 35%/50%'가 하나이기 때문).
// 준비·실행 피드백(충전음·추진 분사)은 위의 windupFeedback·executeFeedback을 쓴다(AiAbility가 단계 시작에 재생).
[CreateAssetMenu(menuName = "Enemy/Ability Data/Pursuer Lunge")]
public class PursuerLungeDataSO : EnemyAbilityDataSO
{
    [Header("Trigger")]
    [Tooltip("돌진을 시작하는 최대 거리(칸, 몸 중심 ~ 겨눔점)입니다.")]
    [Min(0f)] public float range = 7f;
    [Tooltip("돌진을 시작하는 최소 거리(칸)입니다. 이보다 가까우면 톱날 찌르기가 맡습니다.")]
    [Min(0f)] public float minRange = 2.2f;
    [Tooltip("광폭일 때의 준비 시간(초)과 쿨타임(초)입니다. 평상 값은 위의 windupTime·cooldown입니다. 쿨타임은 회수(물러남)가 끝난 때부터 셉니다.")]
    [Min(.05f)] public float berserkWindupTime = .35f;
    [Min(0f)] public float berserkCooldown = 1.6f;

    [Header("Aim (Windup)")]
    [Tooltip("준비 시간 중 이 비율까지는 플레이어를 따라 겨누고, 그 뒤에는 방향·거리를 고정합니다. 준비 중에 돌아서면 준비 시간을 처음부터 다시 셉니다.")]
    [Range(0f, 1f)] public float aimLockRatio = .55f;
    [Tooltip("플레이어 위치에 더해 겨누는 높이(칸)입니다(낮게 겨누면 몸이 바닥에 걸린다).")]
    public float aimHeight = .45f;

    [Header("Preview Line")]
    public LaserPreviewLine previewLinePrefab;
    [Min(.01f)] public float previewWidth = .9f;
    [Tooltip("예고선 색(HDR)입니다. 기본값은 거미형 추적자의 위험 색(2.2, 0.025, 0.12)입니다.")]
    [ColorUsage(true, true)] public Color previewColor = new(2.2f, .025f, .12f, 1f);
    public LayerMask previewBlockMask = 64;

    [Header("Dash (Execute)")]
    [Tooltip("돌진 속도(칸/초)와 최고 속도까지 오르는 시간(초)입니다.")]
    [Min(1f)] public float lungeSpeed = 26f;
    [Min(0f)] public float accelTime = .05f;
    [Tooltip("돌진 거리 = 겨눔점까지 거리 + overshoot(최대 maxDistance칸)입니다. 몸은 지형 앞 bodyMargin에서 멈춥니다.")]
    [Min(0f)] public float overshoot = 1.5f;
    [Min(.5f)] public float maxDistance = 9f;
    [Min(0f)] public float bodyMargin = .1f;

    [Header("Catch (돌진·천장 낙하·재덮치기 공용)")]
    [Tooltip("잡기 피해 = Player 최대 체력 × 이 비율입니다(돌진·천장 낙하·재덮치기 공용). 0이면 아래 고정 피해를 씁니다.")]
    [Range(0f, 1f)] public float catchMaxHealthRatio = .35f;
    [Tooltip("광폭(샘플 운반 중) 잡기 피해 = Player 최대 체력 × 이 비율입니다(공용). 0이면 아래 광폭 고정 피해를 씁니다.")]
    [Range(0f, 1f)] public float berserkCatchMaxHealthRatio = .5f;
    [Tooltip("켜면 난이도 피해 배율을 상쇄해 어느 난이도에서도 정확히 위 비율만큼 잃습니다. 끄면 비율 피해에 난이도 배율이 그대로 곱해집니다.")]
    public bool catchIgnoresDifficulty = true;
    [Tooltip("잡기 고정 피해(평상·광폭)입니다. 위 비율이 0일 때만 씁니다(출처 등 나머지 값은 항상 씁니다).")]
    public WeaponBaseSO.DamageInfo catchDamageInfo = new() { damage = 35f };
    public WeaponBaseSO.DamageInfo berserkCatchDamageInfo = new() { damage = 50f };
    [Tooltip("잡기 판정 상자의 길이(돌진 방향, 칸)와 두께(칸)입니다. 이번 프레임에 나아간 만큼 뒤로 늘립니다.")]
    [Min(.1f)] public float catchLength = 2f;
    [Min(.1f)] public float catchThickness = 2f;
    [Tooltip("잡힌 Player를 추적자 반대쪽으로 미는 힘(가로, 칸/초)과 띄우는 힘(세로, 칸/초)입니다(공용).")]
    [Min(0f)] public float pushForce = 16f;
    [Min(0f)] public float pushLift = 6f;

    [Header("Retreat (Recover after catch, 공용)")]
    [Tooltip("잡은 뒤 잡기 자세로 멈춰 있는 시간(초)입니다. 그 뒤 돌아서서 머리부터 물러납니다.")]
    [Min(0f)] public float catchPoseSeconds = .3f;
    [Tooltip("물러나는 시간(초)·거리(칸)·최고 속도(칸/초)입니다. 시간은 잡기 자세가 끝난 뒤부터 셉니다(잡기 자세 0.3 + 물러남 2.0 = 2.3초). 빗나가면 recoverTime만 멈춰 있습니다.")]
    [Min(0f)] public float retreatSeconds = 2f;
    [Min(0f)] public float retreatDistance = 5f;
    [Min(0f)] public float retreatSpeed = 9f;

    [Header("Feedback")]
    [Tooltip("몸이 지형에 막혀 멈춘 순간(막힌 자리)과 Player를 잡은 순간(Player 자리)에 재생합니다.")]
    public FeedbackDataSO wallHitFeedback;
    public FeedbackDataSO catchFeedback;
}
