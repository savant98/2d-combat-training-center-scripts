using UnityEngine;

/// <summary>
/// 연구소 포탑 Enemy(LabSentryFloor·LabSentryCeiling)의 조준 → 고정 → 연발 패턴 데이터(2026-12-01, 설계 DESIGN_V3 §3.6).
/// 2차 Prop 포탑(PropTurret)의 박자를 그대로 옮겼다: 조준선이 Player를 따라가는 시간 0.8초 → 고정 0.22초 → 3연발(0.13초 간격) → 회수 0.3초 + 쿨타임 2.1초(= 주기 2.4초).
/// 공통 시간 필드의 뜻: windupTime = 조준선이 Player를 따라가는 시간(시야에 들어오기 전 대기는 세지 않는다), recoverTime = 연발 뒤 회수,
/// cooldown = 회수가 끝난 뒤 다음 조준까지. executeTime은 쓰지 않는다(연발을 다 쏘면 실행이 끝난다).
/// Enemy Tool(Tools/Enemy/밸런스 및 AI 설정)의 패턴 카드에서 가중치·쿨타임을, '선택'으로 연 Inspector에서 아래 고유값을 고치고 '설정 저장'으로 저장한다.
/// 탄 피해는 projectileDamageInfo.damage('총알 · 투사체 피해'로 표시)다.
/// </summary>
[CreateAssetMenu(menuName = "Enemy/Ability Data/Lab Sentry Burst")]
public class LabSentryBurstDataSO : EnemyAbilityDataSO
{
    [Header("탄")]
    [Tooltip("쏘는 탄(Assets/Prefabs/Projectiles/LabTurretBolt).")]
    public TurretBolt boltPrefab;
    [Tooltip("탄이 부딪혀 사라지는 Layer(지형 Platform + 방어 필드 EnemyShield).")]
    public LayerMask boltCollideLayers;
    [Tooltip("탄 한 발의 피해.")]
    public WeaponBaseSO.DamageInfo projectileDamageInfo = new WeaponBaseSO.DamageInfo { damage = 8f };
    [Tooltip("탄 속도(칸/초).")]
    [Min(.1f)] public float boltSpeed = 17f;

    [Header("연발")]
    [Tooltip("한 번에 쏘는 탄 수. 첫 발은 실행을 시작할 때 쏜다.")]
    [Min(1)] public int burstCount = 3;
    [Tooltip("연발 사이(초).")]
    [Min(.02f)] public float burstSpacing = .13f;

    [Header("조준 — 조준선이 따라가는 시간은 공통 Windup Time")]
    [Tooltip("Player를 노리는 거리(칸). 머리 회전축에서 Player 몸통 가운데까지.")]
    [Min(1f)] public float range = 16f;
    [Tooltip("휴식 방향(지상형 위·천장형 아래) 기준 조준 한계(±도).")]
    [Range(10f, 89f)] public float maxAimAngle = 80f;
    [Tooltip("조준선을 고정한 뒤 첫 발까지(초). 이 동안 조준선이 굵어지고 멈춘다.")]
    [Min(0f)] public float lockTime = .22f;
    [Tooltip("켜면 머리에서 Player까지 지형(Platform)이 막지 않을 때만 조준을 시작한다.")]
    public bool requireLineOfSight = true;
    [Tooltip("시야 확인(지형 광선) 간격(초). 0이면 매 프레임. 조준선 길이는 매 프레임 그린다.")]
    [Min(0f)] public float sightCheckInterval = .1f;

    [Header("머리 회전(도/초)")]
    [Tooltip("조준 중 머리가 Player를 따라가는 속도.")]
    [Min(1f)] public float aimTurnSpeed = 260f;
    [Tooltip("대기·쿨타임 중 머리가 보이는 Player를 따라가는 속도.")]
    [Min(1f)] public float trackTurnSpeed = 90f;

    [Header("첫 조준 지연")]
    [Tooltip("등장하거나 정지가 풀린 뒤 첫 조준을 시작할 수 있을 때까지(초).")]
    [Min(0f)] public float engageDelay = .6f;
    [Tooltip("개체마다 0 ~ 이 값(초)만큼 더 늦춘다(같은 방의 포탑이 동시에 쏘지 않게, 전역 난수 대신 생성 순번 위상).")]
    [Min(0f)] public float engageStagger = .5f;

    [Header("소리·진동")]
    [Tooltip("조준 시작(LabTurretAimFeedback).")]
    public FeedbackDataSO aimFeedback;
    [Tooltip("발사 한 발(LabTurretFireFeedback).")]
    public FeedbackDataSO fireFeedback;
}
