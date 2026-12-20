using UnityEngine;

// 집게 크레인 진자 휘두르기 값(2026-12-19 광산 새 적). 패턴: ClawCraneSwingAbility.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Claw Crane Swing")]
public class ClawCraneSwingDataSO : FlyingAbilityDataSO
{
    [Header("Approach")]
    [Min(0f)] public float maxStartDistance = 9f;
    [Tooltip("준비 시간이 지나도 공격할 자리에 가로로 이 거리(칸) 안에 들 때까지 준비를 늘린다 — 멀리서 고른 공격이 Player에게서 떨어진 곳에 나가지 않게. 세로는 이 거리 안이거나 천장·배관에 막혀 더 못 다가가면 된다.")]
    [Min(.05f)] public float arriveDistance = .5f;
    [Tooltip("자리를 따라가며 준비를 늘릴 수 있는 최대 시간(초). 이 안에 못 닿으면 공격을 내지 않고 그만둔다(쿨타임은 적용).")]
    [Min(0f)] public float maxApproachTime = 3f;

    [Header("Swing")]
    [Tooltip("휘두를 때 케이블 길이(칸) — 순찰 때(1.3)보다 길게 풀어 높은 곳에서 넓게 휘두른다. 천장이 낮으면 swingCableMin까지 줄인다.")]
    [Min(.2f)] public float swingCable = 4f;
    [Min(.2f)] public float swingCableMin = 2f;
    [Tooltip("집게가 바로 아래를 지날 때 집게 끝과 바닥 사이(칸)")]
    [Min(0f)] public float tipClearance = .2f;
    [Tooltip("공중 대상이면 집게 끝이 대상 가운데보다 이만큼 아래를 지난다(칸)")]
    [Min(0f)] public float tipBelowCenter = .6f;
    [Tooltip("집게가 바로 아래를 지나는 가로 자리를 대상보다 이만큼 앞(바라보는 쪽)으로 옮긴다(칸)")]
    public float standLead = 0f;
    [Tooltip("준비 마지막에 집게를 치켜드는 꼭대기 각(바라보는 쪽 기준 화면 각, 음수 = 뒤, −90보다 작으면 흔들림 축보다 높이). 천장이 가까우면 집게 끝이 닿지 않는 각까지만.")]
    public float backAngle = -105f;
    public float forwardAngle = 75f;
    public float fistJaw = -3f;
    [Tooltip("실행 동안 몸이 앞으로 돌진하는 가장 빠른 속도(칸/초). 집게가 바로 아래를 지날 때 대상 위에 오도록 실행 때 거리에 맞춰 키운다(0.6~1.6배).")]
    [Min(0f)] public float lungeSpeed = 7.5f;
    [Tooltip("돌진 뒤 급제동할 때 뒤로 밀리는 속도 비율(최고 속도 대비)")]
    [Min(0f)] public float lungeRecoil = .35f;
    [Tooltip("휘두르는 동안 몸이 아래로 출렁이는 세로 속도(칸/초)")]
    [Min(0f)] public float bodyDip = 1f;
    [Tooltip("준비 마지막에 몸을 뒤로 당기는 거리(칸)·시간(초) — 휘두르기 전 예비 동작. 그 시간 동안 집게를 꼭대기 각(backAngle)까지 치켜들고, 닿는 순간 휘두른다.")]
    [Min(0f)] public float windupPullBack = .8f;
    [Min(0f)] public float windupPullTime = .45f;
    [Tooltip("판정 상자(집게 그림 크기)에 더하는 여유(칸)")]
    [Min(0f)] public float hitPadding = 0f;
    public WeaponBaseSO.DamageInfo damage = new() { damage = 24f };
    [Tooltip("집게 끝이 이 속도(칸/초)보다 빠를 때만 궤적을 그린다 — 느린 처음·끝과 되흔들림에는 궤적이 없다")]
    [Min(0f)] public float ribbonMinSpeed = 9f;
    [Tooltip("궤적이 꺼진 뒤 남은 띠가 사라지는 시간(초)")]
    [Min(.02f)] public float ribbonAfterglow = .12f;
    [Tooltip("회수에서 케이블을 감기 시작하기 전 기다리는 시간(초) — 감으며 흔들림이 커지지 않게")]
    [Min(0f)] public float reelDelay = .15f;
    public FeedbackDataSO hitFeedback;
}
