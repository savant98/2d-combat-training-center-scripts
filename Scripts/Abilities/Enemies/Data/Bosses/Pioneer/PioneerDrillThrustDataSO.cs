using UnityEngine;

// 파이오니어 드릴 찌르기(2026-11-29 새 패턴 — 사용자 요청: "드릴을 앞으로 뻗었다가 돌아오는 패턴, 구조물을 생성해서 부수면 파편이 투사체").
// 준비: 플레이어 쪽을 보고(뒤면 회전대로 돈다) 드릴 앞 높은 곳에 스크랩 덩어리가 나타났다가 떨어져 꽂힌다.
//       그동안 드릴을 빠르게 돌리며 피스톤을 당겨 힘을 모은다.
// 실행: 2단 유압 램으로 드릴을 앞으로 찔러 덩어리에 박고 잠깐 갈아 댄 뒤 박살 낸다(파편이 높은 포물선을 그리며 플레이어 쪽으로 흩날린다).
//       찌르는 드릴 끝에 닿은 Player도 한 번 맞는다.
// 2026-11-30 사용자 요청: 소환하는 물체는 기어·플랫폼 잔해를 뭉친 스크랩 덩어리이고 피해가 없다(낙하 판정·붉은 위험색 삭제).
// 2026-11-30 5차 사용자 요청(영상 36~41초·68~72초 다시 보기):
//   - 암벽(덩어리)은 높은 곳에서 생겨 떨어지고, 떨어질 때 큰 진동과 큰 소리가 난다(dropHeight·structureImpactFeedback).
//   - 부술 때는 드릴로 박살 내는 느낌: 드릴 끝이 덩어리에 박혀 grindTime 동안 갈아 대며(불꽃·쇳조각·덩어리 떨림) 버티다 한 번에 박살 난다.
//   - 파편은 영상처럼 높이(바닥 위 약 13칸, 천장 아래) 포물선으로 휘날린다(fragmentApexHeight — 예전 꼭대기 약 2.2칸).
[CreateAssetMenu(menuName = "Enemy/Ability Data/Pioneer Drill Thrust")]
public class PioneerDrillThrustDataSO : EnemyAbilityDataSO
{
    [Header("Scrap Heap (스크랩 덩어리 — 피해 없음)")]
    public PioneerOreBlock structurePrefab;
    [Tooltip("쉬는 자세의 드릴 끝에서 스크랩 덩어리 가까운 면까지(칸)입니다.")]
    [Min(0f)] public float structureGap = 1.1f;
    [Tooltip("스크랩 덩어리를 놓을 자리가 이만큼(칸) 안 되면 덩어리 없이 찌르기만 합니다.")]
    [Min(0f)] public float minimumStructureRoom = 2.4f;
    [Tooltip("스크랩 덩어리가 나타나는 높이(바닥에서 덩어리 아래까지, 칸)입니다. 천장이 낮으면 천장 아래로 줄인다(영상: 화면 위에서 떨어진다).")]
    [Min(.5f)] public float dropHeight = 12f;
    [Tooltip("나타날 때 천장과 덩어리 위 사이에 남길 여유(칸)입니다.")]
    [Min(0f)] public float ceilingMargin = .6f;
    [Tooltip("높은 곳에 나타나 번쩍이는 시간(초)과 떨어지는 시간(초)입니다. 떨어질 때는 가속한다.")]
    [Min(.05f)] public float ghostTime = .35f;
    [Min(.05f)] public float dropTime = .3f;

    [Header("Thrust")]
    [Min(0f)] public float aimSpin = 22f;
    [Tooltip("준비 동안 피스톤을 당기며 차체가 뒤로 버티는 각도(도)입니다.")]
    public float anticipationPitch = 1.6f;
    [Tooltip("드릴을 찌르는 길이(칸)입니다. 2단 램이 덮습니다.")]
    [Min(0f)] public float thrustExtension = 3.4f;
    [Min(.02f)] public float thrustTime = .08f;
    [Min(0f)] public float holdTime = .28f;
    [Min(.05f)] public float retractTime = .32f;
    [Min(0f)] public float thrustSpin = 30f;
    [Tooltip("찌르는 순간 반동 각도(도)입니다.")]
    public float thrustKickDegrees = -2.5f;
    [Tooltip("찌르는 드릴 판정 높이(칸, 드릴 축 기준 위아래 합)입니다.")]
    [Min(.1f)] public float thrustHitHeight = 1.5f;
    public WeaponBaseSO.DamageInfo thrustDamageInfo = new() { damage = 25f };

    [Header("Grind (드릴로 박살 내기, 2026-11-30 5차)")]
    [Tooltip("드릴 끝이 덩어리에 닿은 뒤 갈아 대는 시간(초)입니다. 이 동안 덩어리가 떨고 불꽃·쇳조각이 튄다. 0이면 닿자마자 부서진다.")]
    [Min(0f)] public float grindTime = .24f;
    [Tooltip("갈아 대는 동안 드릴 끝이 덩어리 속으로 파고드는 길이(칸)입니다.")]
    [Min(0f)] public float grindPenetration = .55f;
    [Tooltip("갈아 대는 동안 불꽃·쇳조각을 튀기는 간격(초)입니다.")]
    [Min(.02f)] public float grindInterval = .045f;
    [Tooltip("갈아 대는 동안 덩어리가 떨리는 세기(칸·도 — 덩어리 표시 배율).")]
    [Min(0f)] public float grindShake = 1f;

    [Header("Fragments")]
    [Tooltip("파편 Prefab(기어 조각·발판 조각·I빔 토막 3종을 차례로 쓴다).")]
    public PioneerSlagShell[] fragmentPrefabs = new PioneerSlagShell[0];
    [Tooltip("파편 착지점 = 플레이어 x + 이 값(칸)들입니다. 개수만큼 파편이 날아갑니다.")]
    public float[] fragmentTargetOffsets = { 0f, -2.2f, 2.2f, -4.4f, 4.4f, -6.6f };
    [Tooltip("파편 포물선 꼭대기 높이(바닥 기준, 칸)입니다. 천장이 낮으면 천장 아래로 줄인다(영상 약 13칸). 파편마다 ±0.8칸씩 다르다.")]
    [Min(1f)] public float fragmentApexHeight = 12.5f;
    [Min(.1f)] public float fragmentGravity = 55f;
    [Min(.05f)] public float fragmentExplosionRadius = 1.05f;
    [Tooltip("보스 몸 위에는 떨어지지 않게 루트에서 이만큼(칸) 뗀다.")]
    [Min(0f)] public float fragmentMinDistanceFromBody = 5f;
    public WeaponBaseSO.DamageInfo fragmentDamageInfo = new() { damage = 15f };

    [Header("Feedback")]
    [Tooltip("스크랩 덩어리가 높은 곳에 나타날 때 재생합니다.")]
    public FeedbackDataSO structureWarningFeedback;
    [Tooltip("스크랩 덩어리가 바닥에 떨어질 때 재생합니다(고철 덩어리 낙하·검은 먼지).")]
    public FeedbackDataSO structureLandFeedback;
    [Tooltip("스크랩 덩어리가 바닥에 떨어질 때 함께 재생합니다(무거운 충격 — 큰 진동·쿵 소리, 2026-11-30 5차).")]
    public FeedbackDataSO structureImpactFeedback;
    [Tooltip("준비 동안 드릴을 돌리기 시작할 때 재생합니다.")]
    public FeedbackDataSO revFeedback;
    [Tooltip("찌르는 순간 드릴 밑동에서 재생합니다(피스톤).")]
    public FeedbackDataSO thrustFeedback;
    [Tooltip("드릴 끝이 덩어리에 박혀 갈아 대는 동안 grindInterval마다 닿은 자리에서 재생합니다(불꽃·쇳조각).")]
    public FeedbackDataSO grindFeedback;
    [Tooltip("드릴 끝이 덩어리에 처음 박힐 때 한 번 재생합니다(갈리는 소리·진동).")]
    public FeedbackDataSO grindStartFeedback;
    [Tooltip("스크랩 덩어리가 부서질 때 재생합니다(고철이 찢기는 파쇄).")]
    public FeedbackDataSO shatterFeedback;
    [Tooltip("파편이 떨어져 터질 때 재생합니다.")]
    public FeedbackDataSO fragmentExplosionFeedback;
    [Tooltip("드릴을 거둬들일 때 재생합니다.")]
    public FeedbackDataSO retractFeedback;
}
