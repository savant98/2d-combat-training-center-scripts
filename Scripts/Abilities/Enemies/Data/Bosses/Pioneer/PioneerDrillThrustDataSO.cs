using UnityEngine;

// 파이오니어 드릴 찌르기(2026-11-29 새 패턴 — 사용자 요청: "드릴을 앞으로 뻗었다가 돌아오는 패턴, 구조물을 생성해서 부수면 파편이 투사체").
// 준비: 플레이어 쪽을 보고(뒤면 회전대로 돈다) 드릴 앞에 광석 구조물이 떨어질 자리를 예고한 뒤, 구조물이 떨어져 꽂힌다(깔리면 피해).
//       그동안 드릴을 빠르게 돌리며 피스톤을 당겨 힘을 모은다.
// 실행: 2단 유압 램으로 드릴을 앞으로 길게 찔러 구조물을 부수고(파편이 플레이어 쪽으로 포물선을 그리며 날아가 터진다), 잠깐 버틴 뒤 거둬들인다.
//       찌르는 드릴 끝에 닿은 Player도 한 번 맞는다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Pioneer Drill Thrust")]
public class PioneerDrillThrustDataSO : EnemyAbilityDataSO
{
    [Header("Structure")]
    public PioneerOreBlock structurePrefab;
    [Tooltip("쉬는 자세의 드릴 끝에서 구조물 가까운 면까지(칸)입니다.")]
    [Min(0f)] public float structureGap = 1.1f;
    [Tooltip("구조물을 놓을 자리가 이만큼(칸) 안 되면 구조물 없이 찌르기만 합니다.")]
    [Min(0f)] public float minimumStructureRoom = 2.4f;
    [Tooltip("구조물이 떨어지기 시작하는 높이(바닥 기준, 칸)입니다.")]
    [Min(.5f)] public float dropHeight = 7.5f;
    [Tooltip("떨어질 자리를 예고하는 시간(초)과 떨어지는 시간(초)입니다.")]
    [Min(.05f)] public float ghostTime = .4f;
    [Min(.05f)] public float dropTime = .2f;
    [Tooltip("구조물이 떨어지며 깔린 Player에게 주는 피해입니다.")]
    public WeaponBaseSO.DamageInfo landDamageInfo = new() { damage = 20f };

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

    [Header("Fragments")]
    [Tooltip("파편 Prefab(바위 조각 3종을 차례로 쓴다).")]
    public PioneerSlagShell[] fragmentPrefabs = new PioneerSlagShell[0];
    [Tooltip("파편 착지점 = 플레이어 x + 이 값(칸)들입니다. 개수만큼 파편이 날아갑니다.")]
    public float[] fragmentTargetOffsets = { 0f, -2.2f, 2.2f, -4.4f, 4.4f, -6.6f };
    [Min(.1f)] public float fragmentFlightTime = .85f;
    [Min(.1f)] public float fragmentGravity = 26f;
    [Min(.05f)] public float fragmentExplosionRadius = 1.05f;
    [Tooltip("보스 몸 위에는 떨어지지 않게 루트에서 이만큼(칸) 뗀다.")]
    [Min(0f)] public float fragmentMinDistanceFromBody = 5f;
    public WeaponBaseSO.DamageInfo fragmentDamageInfo = new() { damage = 15f };

    [Header("Feedback")]
    [Tooltip("떨어질 자리 예고가 켜질 때 재생합니다.")]
    public FeedbackDataSO structureWarningFeedback;
    [Tooltip("구조물이 바닥에 꽂힐 때 재생합니다.")]
    public FeedbackDataSO structureLandFeedback;
    [Tooltip("준비 동안 드릴을 돌리기 시작할 때 재생합니다.")]
    public FeedbackDataSO revFeedback;
    [Tooltip("찌르는 순간 드릴 밑동에서 재생합니다(피스톤).")]
    public FeedbackDataSO thrustFeedback;
    [Tooltip("구조물이 부서질 때 재생합니다.")]
    public FeedbackDataSO shatterFeedback;
    [Tooltip("파편이 떨어져 터질 때 재생합니다.")]
    public FeedbackDataSO fragmentExplosionFeedback;
    [Tooltip("드릴을 거둬들일 때 재생합니다.")]
    public FeedbackDataSO retractFeedback;
}
