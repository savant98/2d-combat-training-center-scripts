using UnityEngine;

// 쇄석 크러셔 착암 분출 값(2026-12-19 광산 새 적 — 2차 검수 '바닥에서 솟는 드릴은 Pioneer 것 그대로').
// 3차 검수: 드릴을 얌전히 내려놓지 않고 들어 올렸다가 거칠게 수직으로 박는다(유압 텔레스코프가 길어진다).
// 박은 자리에서 Pioneer 드릴 분출 가시(PioneerDrillSpike)가 Player 쪽으로 차례로 솟는다. 패턴: RockCrusherEruptionAbility.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Rock Crusher Eruption")]
public class RockCrusherEruptionDataSO : EnemyAbilityDataSO
{
    [Header("Range")]
    [Tooltip("시작할 수 있는 Player 가로 거리(칸, 앞쪽만)")]
    public Vector2 startDistance = new(4f, 15f);
    [Tooltip("시작할 수 있는 Player 높이 차(바닥 기준, 칸)")]
    [Min(0f)] public float maxHeight = 3f;

    [Header("Bore — 수직 박기(차체 기준, 바닥 = y 0)")]
    [Tooltip("드릴을 박는 자리(차체 가운데에서 앞쪽 거리, 칸). 수직으로 선 날이 배토판 앞 모서리에 닿지 않는 거리")]
    public float boreX = 3.1f;
    [Tooltip("들어 올린 스틱 끝 관절 높이(칸)")]
    public float liftHeight = 4.15f;
    [Tooltip("박은 스틱 끝 관절 높이(칸)")]
    public float boreHeight = 3.7f;
    [Tooltip("날 끝이 바닥 아래로 박히는 깊이(칸). 박은 날 밀기 = 박은 관절 높이 + 깊이 - 날 뿌리 - 날 길이")]
    [Min(0f)] public float boreDepth = .45f;
    [Tooltip("들어 올린 동안 날 밀기(칸, 음수 = 텔레스코프를 접음)")]
    public float liftFeed = -.15f;
    [Tooltip("버티는 동안 텔레스코프를 더 접는 날 밀기(칸) — 힘을 모으는 움찔. 내리꽂으며 크게 뻗는다")]
    public float braceFeed = -.3f;
    [Tooltip("준비 시간 중 들어 올리는 비율")]
    [Range(.1f, .8f)] public float liftPortion = .48f;
    [Tooltip("준비 시간 중 들어 올린 채 버티는 비율(나머지가 내리꽂기)")]
    [Range(0f, .6f)] public float bracePortion = .3f;
    [Tooltip("버티는 동안 관절이 떨리는 폭(칸)")]
    [Min(0f)] public float braceShudder = .025f;
    [Tooltip("내리꽂는 순간 팔·드릴 흔들림 충격(도/초, x = 팔, y = 드릴)")]
    public Vector2 slamKick = new(20f, -50f);
    [Tooltip("차체 숙임(도): 들어 올려 버틸 때(+ = 뒤로 젖힘). 크면 들어 올린 관절에 팔이 닿지 않는다")]
    public float liftLean = .6f;
    [Tooltip("차체 숙임(도): 박은 뒤(- = 앞으로 눌림)")]
    public float impactLean = -2.5f;
    [Tooltip("회수 시간 중 수직으로 뽑는 비율(나머지는 쉬는 자세로 돌아감)")]
    [Range(.1f, .9f)] public float pullPortion = .45f;
    [Min(0f)] public float boreSpin = 7f;
    [Tooltip("날 끝이 박힌 채 떨리는 폭(칸)")]
    [Min(0f)] public float grindJitter = .05f;
    [Min(.02f)] public float boreDustInterval = .09f;

    [Header("Spikes (Pioneer 드릴 분출)")]
    public PioneerDrillSpike spikePrefab;
    [Tooltip("첫 가시가 박은 자리에서 떨어진 거리(칸). 3차 검수 때 박는 자리를 옮겨도 첫 가시 자리(차체 앞 약 5.65칸)는 그대로")]
    [Min(0f)] public float firstSpikeOffset = 2.55f;
    [Min(.3f)] public float spikeSpacing = 1.5f;
    [Tooltip("다음 가시 예고가 시작되는 간격(초)")]
    [Min(.01f)] public float spikeInterval = .07f;
    [Min(1)] public int maxSpikes = 7;
    [Tooltip("Player 너머로 더 솟는 가시 수")]
    [Min(0)] public int spikesPastPlayer = 1;
    [Min(.05f)] public float spikeWarningTime = .55f;
    [Min(.01f)] public float spikeRiseTime = .05f;
    [Min(0f)] public float spikeHoldTime = .24f;
    [Min(.01f)] public float spikeSinkTime = .18f;
    [Tooltip("솟는 높이(칸). 3차 검수: Player 1단 점프 최고점(jumpForce² / (2 × |lowGravity|) = 3.33칸)을 0.1칸 단위로 내린 값. 생성 도구가 Player 점프 값에서 다시 계산한다. " +
             "1단 점프를 끝까지 누르고 때를 맞추면 겨우 넘는다(판정 끝 = 높이 - 안쪽 여백 3.2칸, spikeDamageWindow와 함께 정한다)")]
    [Min(.2f)] public float spikeHeight = 3.3f;
    [Min(0f)] public float ceilingMargin = .3f;
    [Min(.1f)] public float spikeWidth = .95f;
    [Min(0f)] public float spikeHitInset = .1f;
    [Tooltip("가시가 솟기 시작한 뒤 피해를 주는 시간(초). 솟는 시간 0.09 + 꼭대기 0.11. 1단 최대 점프의 피격 판정 바닥이 판정 끝 위에 머무는 시간(약 0.26초, 내려갈 때 중력이 커서 짧다)보다 짧아야 끝까지 뛰어 넘을 수 있다. " +
             "Pioneer는 0.4(높이 2.6이라 넉넉히 넘음)")]
    [Min(0f)] public float spikeDamageWindow = .2f;
    public WeaponBaseSO.DamageInfo spikeDamage = new() { damage = 20f };
    [Min(1)] public int blastSoundEvery = 2;

    [Header("Feedback")]
    public FeedbackDataSO boreFeedback;
    [Tooltip("날이 바닥에 박히는 순간(흙 폭발·충격음·화면 흔들림)")]
    public FeedbackDataSO boreSlamFeedback;
    public FeedbackDataSO spikeWarningFeedback;
    [Tooltip("가시 소리는 크러셔 전용 사본(Pioneer 원본 × 0.8 — 3차 검수 -20%)")]
    public FeedbackDataSO spikeBlastFeedback;
    public FeedbackDataSO spikeBlastQuietFeedback;
    public FeedbackDataSO spikeOnsetFeedback;
    public FeedbackDataSO spikeTipFeedback;
    public FeedbackDataSO pullOutFeedback;
}
