using UnityEngine;

// 파이오니어 돌진(2026-11-29 다시 만듦 — 사용자 요청 "전방·후방 돌진 모두 더 빠르게, Stomper ForwardDash처럼").
// 준비: 제자리 헛바퀴로 추진기를 예열하며 경로를 예고한다(전방 돌진은 플레이어가 뒤에 있으면 먼저 회전대로 돈다).
// 실행: dashDistance를 dashDuration에 가는 평균 속도 × speedCurve(진행률)로 달린다(Stomper ForwardDash와 같은 방식, 출발이 가장 빠르다).
//   전방(reverse = false): 드릴부터. 드릴 끝으로 벽을 미리 보고 닿으면 드릴을 벽에 박고 갈아 댄다(반격 기회).
//   후방(reverse = true): 돌지 않고 꼬리부터 후진한다. 벽에 닿으면 꼬리로 들이받고 앞으로 튕겨 잠깐 멈춘다.
//   relayReverse를 켜면 전방 돌진이 벽에 박힌 뒤 드릴을 빼고 그대로 후방 돌진으로 이어 간다(2페이즈 왕복 돌진).
// 2026-11-30 사용자 요청:
//   전방 돌진은 드릴 둘레로 바람을 가르는 효과(drillWind)를 낸다. 차체 흔들림은 PioneerRig 서스펜션이 속도 변화로 만든다.
//   후방 돌진은 예고선으로 후진 방향·멈출 자리를 알리고, 브레이크를 밟아 '끼이익' 멈춘다 — 거리 진행을 시간 Ease 곡선(brakeEase)으로 정해
//   처음이 가장 빠르고 속도가 급격히 줄어든다(useBrakeProfile). 브레이크 동안 바퀴가 잠겨 미끄러지며 불꽃·떨림·관성 쏠림이 난다.
// 몸통 공격 피해는 공통 필드 bodyAttackDamage(달리는 구간에서만)를 쓴다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Pioneer Drill Charge")]
public class PioneerDrillChargeDataSO : EnemyAbilityDataSO
{
    [Header("Direction")]
    [Tooltip("켜면 꼬리부터 후진하는 후방 돌진입니다(돌지 않는다).")]
    public bool reverse;
    [Tooltip("켜면 전방 돌진이 벽에 박힌 뒤 드릴을 빼고 그대로 후방 돌진으로 이어 갑니다(왕복).")]
    public bool relayReverse;
    [Tooltip("왕복 돌진: 후진하기 전에 후진 경로 예고 띠를 보여 주며 버티는 시간(초)입니다. 벽에서 드릴을 빼는 동안(벽 없이 다 달렸으면 멈춘 채) 함께 흐른다. " +
        "2026-12-01 사용자 요청 \"후방 돌진을 다른 기술과 연계할 때 경고 표시가 없어 피하기 너무 어렵다\".")]
    [Min(0f)] public float relayWarningTime = .65f;

    [Header("Windup")]
    [Tooltip("제자리에서 헛도는 바퀴 회전수(초당, 달릴 방향으로 구르는 쪽)입니다.")]
    public float burnoutWheelSpin = 3.6f;
    [Tooltip("예열 불꽃 세기(0~1)입니다.")]
    [Range(0f, 1f)] public float pilotThrust = .4f;
    [Tooltip("준비 동안 드릴 회전수(초당)입니다.")]
    [Min(0f)] public float aimSpin = 8f;
    [Tooltip("준비 마지막에 달릴 반대쪽으로 버티듯 낮추는 차체 각도(도)입니다.")]
    public float crouchDegrees = 1.4f;

    [Header("Preview")]
    public LaserPreviewLine previewLinePrefab;
    [Tooltip("돌진 경로 예고 띠의 두께(칸)입니다. 몸 높이를 덮습니다.")]
    [Min(.01f)] public float previewWidth = 3.4f;
    [Tooltip("예고 띠 가운데의 높이(발밑 기준, 칸)입니다.")]
    public float previewHeight = 1.75f;
    public Color previewColor = new(1f, .22f, .03f, 1f);
    public LayerMask previewBlockMask = 64;
    [Min(.05f)] public float previewLength = 34f;

    [Header("Dash (Stomper ForwardDash 방식)")]
    [Tooltip("달리는 거리(칸)입니다.")]
    [Min(.5f)] public float dashDistance = 28f;
    [Tooltip("거리를 가는 기준 시간(초)입니다. 평균 속도 = 거리 / 시간, 실제 속도 = 평균 × speedCurve.")]
    [Min(.05f)] public float dashDuration = .62f;
    [Tooltip("진행률(0~1)별 속도 배율입니다. 출발이 가장 빠르고 끝에서 멈춥니다.")]
    public AnimationCurve speedCurve = new(new Keyframe(0f, 1f), new Keyframe(.62f, .9f), new Keyframe(1f, 0f));
    [Tooltip("곡선이 0에 가까워도 끝까지 가도록 두는 최소 속도 배율입니다.")]
    [Range(0f, 1f)] public float minimumSpeedFactor = .06f;
    [Min(0f)] public float chargeSpin = 14f;
    [Tooltip("출발할 때 차체가 젖혀지는 각도(도)입니다.")]
    public float launchKickDegrees = 3f;
    [Tooltip("달리는 동안 이어지는 화면 떨림 세기(출발 속도일 때, 속도에 비례해 잦아든다). 2026-12-01 사용자 요청 \"패턴에 화면 진동도 추가\".")]
    [Min(0f)] public float chargeRumble = .3f;
    [Tooltip("달리는 동안 바퀴 접지점에서 불꽃을 튀기는 간격(초)입니다.")]
    [Min(.02f)] public float skidInterval = .05f;

    [Header("Drill Wind (전방 돌진 바람 가르기, 2026-11-30)")]
    [Tooltip("달리는 동안 드릴 둘레 바람 효과의 세기(0이면 없음). 실제 세기 = 이 값 × 지금 속도 ÷ 출발 속도.")]
    [Range(0f, 1f)] public float drillWind = 1f;
    [Tooltip("출발 순간 드릴 끝에서 재생합니다(공기가 찢기는 충격파·바람 소리).")]
    public FeedbackDataSO windCutFeedback;

    [Header("Brake Profile (후방 돌진 브레이크, 2026-11-30)")]
    [Tooltip("켜면 거리 진행을 시간 Ease 곡선(brakeEase)으로 정합니다. 처음이 가장 빠르고 속도가 급격히 줄어 멈춥니다(끄면 speedCurve 방식).")]
    public bool useBrakeProfile;
    [Tooltip("시간 진행률(0~1) → 거리 진행률(0~1). 기울기가 속도입니다. 기본은 ease-out quart(출발 속도 = 4 × 거리 ÷ 시간에서 급격히 줄어 멈춤).")]
    public AnimationCurve brakeEase = EaseOutQuart();
    [Tooltip("Ease 전체 시간(초). 출발 속도 = 거리 ÷ 시간 × 곡선 첫 기울기.")]
    [Min(.1f)] public float brakeDuration = 1.8f;
    [Tooltip("이 시간 진행률부터 바퀴를 잠그고 불꽃·'끼이익' 소리를 냅니다(튀어 나가자마자 밟는다).")]
    [Range(0f, 1f)] public float brakeStart = .05f;
    [Tooltip("브레이크 동안 바퀴 접지점에서 불꽃을 튀기는 간격(초)입니다.")]
    [Min(.02f)] public float brakeSparkInterval = .03f;
    [Tooltip("브레이크로 감속할 때 관성으로 쏠리는 차체 각도(도)입니다. 후진이면 꼬리가 눌리고 드릴 쪽이 들립니다.")]
    public float brakePitchDegrees = 1.2f;
    [Tooltip("이 속도(칸/초)보다 느리면 몸통 피해를 끕니다(미끄러져 멈추는 끝은 피해가 없다).")]
    [Min(0f)] public float bodyAttackMinSpeed = 6f;
    [Tooltip("바퀴가 잠겨 미끄러지는 동안 brakeSparkInterval마다 바퀴 접지점에서 재생합니다(불꽃·연기).")]
    public FeedbackDataSO brakeSparkFeedback;
    [Tooltip("브레이크를 밟는 동안 이어지는 '끼이이익' 소리입니다. 음량은 속도에 비례해 줄어듭니다.")]
    public SoundOptions brakeSqueal;
    [Tooltip("완전히 멈추는 순간 재생합니다(제동 공기 배출·연기).")]
    public FeedbackDataSO brakeStopFeedback;

    [Header("Wall Impact (전방: 드릴이 벽에 박힘)")]
    [Tooltip("마지막 돌진 뒤 벽에 박힌 드릴이 갈리는 시간(초)입니다. 플레이어의 반격 기회입니다.")]
    [Min(0f)] public float stuckTime = .9f;
    [Tooltip("왕복 돌진에서 후진으로 이어 가기 전에 박혀 있는 시간(초)입니다.")]
    [Min(0f)] public float relayStuckTime = .28f;
    [Tooltip("벽에 닿을 때 드릴 축이 벽 속으로 뻗는 길이(칸)입니다.")]
    [Min(0f)] public float impactExtension = .5f;
    [Tooltip("벽 충돌 때 드릴을 박는 최대 길이(칸)입니다.")]
    [Min(0f)] public float maxImpactExtension = 1.5f;
    [Tooltip("벽 충돌 때 차체가 튀는 각도(도)입니다.")]
    public float impactKickDegrees = 3.5f;
    [Min(.01f)] public float grindInterval = .1f;

    [Header("Rear Impact (후방: 꼬리로 들이받음)")]
    [Tooltip("꼬리로 벽을 들이받은 뒤 앞으로 튕기는 거리(칸)와 시간(초)입니다.")]
    [Min(0f)] public float rearBounceDistance = .7f;
    [Min(.05f)] public float rearBounceTime = .3f;
    [Tooltip("들이받은 뒤 멈춰 있는 시간(초)입니다.")]
    [Min(0f)] public float rearStunTime = .55f;
    public float rearKickDegrees = -3f;

    [Header("Recover")]
    [Tooltip("드릴이 박힌 뒤 회수 처음에 드릴을 빼며 물러나는 거리(칸)와 시간(초)입니다.")]
    [Min(0f)] public float backOffDistance = 1.4f;
    [Min(.05f)] public float backOffTime = .45f;

    [Header("Feedback")]
    [Tooltip("예열을 시작할 때 노즐에서 재생합니다.")]
    public FeedbackDataSO igniteFeedback;
    [Tooltip("출발할 때 노즐(후방이면 앞쪽 바퀴)에서 재생합니다.")]
    public FeedbackDataSO launchFeedback;
    [Tooltip("달리는 동안 skidInterval마다 바퀴 접지점에서 재생합니다(불꽃·먼지).")]
    public FeedbackDataSO skidFeedback;
    [Tooltip("벽 없이 멈출 때 재생합니다.")]
    public FeedbackDataSO brakeFeedback;
    [Tooltip("드릴이 벽에 닿을 때 드릴 끝에서 재생합니다.")]
    public FeedbackDataSO impactFeedback;
    [Tooltip("벽에 박혀 갈리는 동안 grindInterval마다 드릴 끝에서 재생합니다.")]
    public FeedbackDataSO grindFeedback;
    [Tooltip("드릴을 빼며 물러날 때 재생합니다.")]
    public FeedbackDataSO retractFeedback;
    [Tooltip("꼬리로 벽을 들이받을 때 꼬리에서 재생합니다.")]
    public FeedbackDataSO rearImpactFeedback;

    /// <summary>ease-out quart(1 - (1 - t)^4) 곡선. 키마다 정확한 기울기를 넣어 Hermite 보간이 원래 함수를 따라가게 한다.</summary>
    public static AnimationCurve EaseOutQuart()
    {
        float[] ts = { 0f, .1f, .22f, .38f, .58f, .8f, 1f };
        var keys = new Keyframe[ts.Length];
        for (int i = 0; i < ts.Length; i++)
        {
            float t = ts[i], u = 1f - t;
            float value = 1f - u * u * u * u;
            float slope = 4f * u * u * u;
            keys[i] = new Keyframe(t, value, slope, slope);
        }
        return new AnimationCurve(keys);
    }
}
