using System;
using UnityEngine;

/// <summary>
/// 공격 중 방향키 입력(전방 / 중립 / 후방 제동)에 따른 수평 전진 프로필.
/// 모든 이동은 CharacterController2D.Velocity를 통해 RaycastMotor2D.Move로 처리한다.
/// </summary>
[Serializable]
public struct AttackAdvanceSpec
{
    [Tooltip("전방 방향키 유지 시 총 전진 거리(칸).")]
    public float advanceForward;
    [Tooltip("중립(방향키 미입력) 시 미세 전진 거리(칸). 후방 입력 시 0칸 제동.")]
    public float advanceNeutral;
    [Tooltip("Execute 시작 기준 전진 개시 시각(초). Windup 중 전진은 음수로 지정한다.")]
    public float advanceStart;
    [Tooltip("사인 벨 커브로 전진하는 구간 길이(초).")]
    public float advanceDuration;

    [Tooltip("다단 회전 등 유지 구간 중 전방 입력 시 추가 압박 전진 거리(칸).")]
    public float sustainedForward;
    public float sustainedStart;
    public float sustainedDuration;

    public float EvaluateHorizontalSpeed(float relTime, int facing, float horizontalInput)
    {
        float dirSign = horizontalInput * facing;
        float targetDist = dirSign > 0.1f
            ? advanceForward
            : dirSign < -0.1f
                ? 0f
                : advanceNeutral;

        if (advanceDuration > 0.001f && relTime >= advanceStart && relTime <= advanceStart + advanceDuration)
        {
            float u = Mathf.Clamp01((relTime - advanceStart) / advanceDuration);
            float bell = Mathf.Sin(u * Mathf.PI) * (Mathf.PI * 0.5f);
            return facing * (targetDist / advanceDuration) * bell;
        }

        if (sustainedDuration > 0.001f && sustainedForward > 0.001f && dirSign > 0.1f
            && relTime >= sustainedStart && relTime <= sustainedStart + sustainedDuration)
        {
            return facing * (sustainedForward / sustainedDuration);
        }

        return 0f;
    }
}

/// <summary>
/// 공격 단계의 Execute 동안 일정 속도로 앞으로 지나가는 돌진(칼 5타처럼 적을 지나가며 베기) 사양.
/// distanceForward가 0이면 돌진하지 않는다(돌진이 없는 기존 단계 데이터는 영향 없음).
/// 이동은 다른 전진과 같이 CharacterController2D.Velocity → RaycastMotor2D.Move 경로만 쓰고, 벽에 막히면 그 자리에서 멈춘다.
/// </summary>
[Serializable]
public struct AttackDashSpec
{
    [Tooltip("앞 방향키를 누를 때 돌진 거리(칸). 0이면 이 단계는 돌진하지 않는다.")]
    public float distanceForward;
    [Tooltip("방향키 중립·뒤 방향키일 때 돌진 거리(칸).")]
    public float distanceNeutral;
    [Tooltip("Execute 시작 기준 돌진 개시 시각(초).")]
    public float startTime;
    [Tooltip("돌진 속도(칸/초). 마지막 물리 틱은 남은 거리만큼만 간다.")]
    public float speed;
    [Tooltip("돌진하는 동안 바람·넉백 같은 외부 힘을 무시할지.")]
    public bool ignoreExternalForces;

    [Tooltip("0 이상이면 이 번호의 판정(PathMeleeHitbox)을 지나온 길 전체를 덮는 상자로 맞춘다. -1이면 쓰지 않는다.")]
    public int pathHitboxIndex;
    [Tooltip("길 상자를 돌진 시작점 뒤로 늘리는 거리(칸).")]
    public float pathBack;
    [Tooltip("길 상자를 현재 위치 앞으로 늘리는 거리(칸).")]
    public float pathFront;
    [Tooltip("길 상자 가운데 높이(Player 위치 기준, 칸).")]
    public float pathCenterY;
    [Tooltip("길 상자 높이의 절반(칸).")]
    public float pathHalfHeight;

    public bool Enabled => distanceForward > 0.001f && speed > 0.001f;
}

/// <summary>
/// 칼 6타 블러드 소드 폭발(10개 곡선 초승달 검격 파열) 연출 사양.
/// </summary>
[Serializable]
public struct AttackExplosionSpec
{
    public bool enabled;
    public Vector2 offset;
    public float duration;
    [Tooltip("Execute 시작 후 파열 초승달 전개를 시작하기까지 지연 시간(초). 0이면 Execute 시작 즉시 전개한다.")]
    public float startDelay;
    [Tooltip("파열 초승달 반경 배율. 0 이하면 기본값 1.0을 사용한다.")]
    public float radiusScale;
    [Tooltip("켜면 파열 중심이 플레이어 이동을 따라간다(공중 360도 원형 난무 등).")]
    public bool followActor;

    public bool Enabled => enabled && duration > 0.01f;
    public float EffectiveRadiusScale => radiusScale > 0.01f ? radiusScale : 1f;
}

/// <summary>
/// 공중 마지막 타수 등 단일 콤보 단계의 Execute 종료 직후 자동으로 이어지는 급강하 내려찍기 사양.
/// Execute(예: 고속 2회전) → Fall(고속 하강 루프 + 비쉴드 적 동반 하강) → Impact(바닥 착탄) → Recover를 하나의 공격으로 잇는다.
/// </summary>
[Serializable]
public struct AttackStepPlungeSpec
{
    public bool enabled;
    [Tooltip("급강하 Fall(루프) + Recover를 담은 AnimationSetSO.")]
    public AnimationSetSO diveAnimationSet;
    [Tooltip("바닥 착탄 Impact + Recover를 담은 AnimationSetSO.")]
    public AnimationSetSO impactAnimationSet;

    [Header("Spiral Early Dive (Execute 후반부 조기 하강)")]
    [Tooltip("Execute 구간에서 조기 하강 가속을 시작할 시각(초). 0 이하이거나 earlyDiveGravity >= 0이면 사용하지 않는다.")]
    public float earlyDiveStartTime;
    [Tooltip("Execute 후반부 조기 하강 중력(음수, 칸/초²).")]
    public float earlyDiveGravity;
    [Tooltip("Execute 후반부 조기 하강 최대 속도(음수, 칸/초).")]
    public float earlyDiveMaxSpeed;
    [Tooltip("Execute 중 이 시각 이후 적중된 비쉴드 적을 동반 하강 대상에 선포착한다.")]
    public float captureStartTime;

    [Header("Fall & Impact Timing")]
    public float fallSpeed;
    public float steerForward;
    public float steerNeutral;
    public float maxFallDuration;
    public float impactTime;
    public float recoverTime;

    [Header("Enemy Drag-Down")]
    [Tooltip("켜면 급강하에 맞은 비쉴드 적을 무기와 함께 바닥까지 끌고 내려온다.")]
    public bool dragEnemies;
    [Tooltip("끌려오는 적이 추종할 플레이어 기준 목표 오프셋(facing 적용).")]
    public Vector2 dragTargetOffset;
    [Tooltip("끌려오는 적의 최대 추종 속도(칸/초).")]
    public float dragMaxSpeed;

    [Header("Feedbacks & Hitboxes")]
    public FeedbackDataSO fallStartFeedback;
    public FeedbackDataSO fallTrailFeedback;
    public float trailInterval;
    public Vector2 fallTrailOffset;
    public FeedbackDataSO impactFeedback;
    public float impactFeedbackTime;
    public Vector2 impactOffset;
    public AttackHitWindow fallHit;
    public AttackHitWindow impactHit;

    public bool Enabled => enabled && diveAnimationSet != null && impactAnimationSet != null;
}

/// <summary>
/// 공격 단계의 판정(MeleeHitbox) 활성 창과 피해·적중 피드백·다단 히트 주기 설정.
/// </summary>
[Serializable]
public struct AttackHitWindow
{
    public AbilityState phase;
    [Tooltip("무기 리깅(IWeaponComboVisualRig)에 등록된 MeleeHitbox 인덱스.")]
    public int hitboxIndex;
    public float startTime;
    public float endTime;
    [Tooltip("0보다 크면 [startTime, endTime] 구간 동안 이 간격마다 판정을 재개방해 다단 타격한다.")]
    public float multiHitInterval;
    public WeaponBaseSO.DamageInfo damageInfo;
    public FeedbackDataSO hitFeedback;
    [Tooltip("방어막 충전·스킬 게이지 보상 배율(0 이하면 1.0). 다단 히트 틱 밸런스용.")]
    public float rewardScale;
}

/// <summary>
/// 공격 단계 중 특정 시각(또는 반복 주기)에 재생하는 VFX·사운드 피드백 항목.
/// </summary>
[Serializable]
public struct AttackTimedFeedback
{
    public AbilityState phase;
    public float time;
    [Tooltip("0보다 크면 repeatCount회만큼 일정 간격으로 반복 재생한다(예: 3타 회전 틱).")]
    public float repeatInterval;
    public int repeatCount;
    public FeedbackDataSO feedback;
    public AttackVfxAnchor anchor;
    public Vector2 localOffset;
}

/// <summary>
/// 투척 회전(예: 해머 지상 3타) 등 전방으로 날아가는 구간에서 맞은 비쉴드 적을 회전 중심 위치까지 전방으로만 밀어주는 사양.
/// 이미 목표 앞쪽에 있는 적은 절대 뒤로 당기지 않으며(몹 모으기 없음), 이동은 RaycastMotor2D 경로만 사용한다.
/// </summary>
[Serializable]
public struct AttackForwardPushSpec
{
    public bool enabled;
    [Tooltip("Execute 시작 후 전방 밀기 포착이 유효한 시간 창(예: 해머 전방 투척 구간 0.095초).")]
    public float captureEndTime;
    [Tooltip("밀기가 유지되는 최대 시간(예: 0.145초).")]
    public float pushDuration;
    [Tooltip("플레이어 기준 전방 목표 X 오프셋(회전 중심 근방). 이미 이보다 앞에 있는 적은 당기지 않는다.")]
    public float targetForwardOffset;
    [Tooltip("최대 전방 밀기 속도(칸/초).")]
    public float maxSpeed;

    public bool Enabled => enabled && captureEndTime > 0f && targetForwardOffset > 0f;
}

/// <summary>
/// 지상·공중 콤보의 단일 타격 단계 정의.
/// </summary>
[Serializable]
public class WeaponAttackStepSpec
{
    public string stepId;
    public string label;
    public AnimationSetSO animationSet;

    [Header("Timing")]
    public float windupTime = 0.10f;
    public float executeTime = 0.15f;
    public float recoverTime = 0.09f;
    public float comboQueueWindow = 0.12f;
    [Tooltip("켜면 다음 타격 예약 시 Recover를 건너뛰고 Execute 종료 직후 즉시 이어간다.")]
    public bool chainWithoutRecover;
    [Tooltip("켜면 Recover가 대기 자세에서 끝나므로 종료 시 Idle 블렌드 없이 즉시 전환한다.")]
    public bool recoverEndsAtIdle;

    [Header("Air / Physics")]
    [Tooltip("공중 타격 시작 시 짧은 상향 체공 팝 속도(칸/초).")]
    public float airPopY;
    [Tooltip("공중 Windup·Execute 중 적용할 완화된 중력(음수). 0이면 기본 중력을 유지한다.")]
    public float airHangGravity = -7f;
    [Tooltip("공중 타격 Recover 중 적용할 하강 중력(음수).")]
    public float airRecoverGravity = -38f;
    [Tooltip("지상 타격 중 지형 중력을 유지할지(발판 끝에서 자연스럽게 낙하).")]
    public bool keepGroundGravity = true;

    [Header("Directional Advance")]
    public AttackAdvanceSpec advance;

    [Header("Dash Through")]
    [Tooltip("Execute 중 일정 속도로 앞으로 지나가는 돌진. 거리가 0이면 쓰지 않고, 쓰는 동안 Execute의 advance는 무시한다.")]
    public AttackDashSpec dash;

    [Header("Explosion Arcs")]
    [Tooltip("켜면 Execute 시작 시 전방 지정 오프셋에 360도 곡선 초승달 검격 파열(PlayerSwordComboRig)을 전개한다.")]
    public AttackExplosionSpec explosion;

    [Header("Integrated Follow-Up Plunge")]
    [Tooltip("켜면 Execute 직후 바닥까지 급강하 내려찍기(비쉴드 적 동반 하강 포함)로 바로 이어진다.")]
    public AttackStepPlungeSpec stepPlunge;

    [Header("Forward Throw Push")]
    [Tooltip("켜면 Execute 초반 전방 투척 구간에 맞은 비쉴드 적을 회전 위치까지 전방으로만 밀어낸다(역방향 당김·몹 모으기 없음).")]
    public AttackForwardPushSpec forwardPush;

    [Header("Presentation Flags")]
    [Tooltip("2.5D 수평 스윙처럼 해머가 본체 뒤로 넘어갈 때 정렬 순서를 전환할지.")]
    public bool useDepthSortBehindBody;
    [Tooltip("3타 투척·회전·회수처럼 코어↔회전축 자력 연결선을 구동할지.")]
    public bool useRecallTether;

    [Header("Feedbacks & Hitboxes")]
    public FeedbackDataSO windupFeedback;
    public FeedbackDataSO executeFeedback;
    public FeedbackDataSO recoverFeedback;
    public AttackHitWindow[] hitWindows;
    public AttackTimedFeedback[] timedFeedbacks;
}

/// <summary>
/// 공중 ↓+공격 급강하 내려찍기(예비 전방 선타 → 고속 직하강 → 플랫폼 착탄 강타 → 복귀) 사양.
/// </summary>
[Serializable]
public class WeaponPlungeSpec
{
    [Tooltip("Windup(선타) + Fall(루프 직하강) + Recover를 담은 AnimationSetSO.")]
    public AnimationSetSO diveAnimationSet;
    [Tooltip("착탄(Impact) + Recover를 담은 AnimationSetSO.")]
    public AnimationSetSO impactAnimationSet;

    [Header("Timing & Speed")]
    public float windupTime = 0.13f;
    public float impactTime = 0.18f;
    public float recoverTime = 0.24f;
    public float fallSpeed = -34f;
    public float steerForward = 2.6f;
    public float steerNeutral = 0.45f;
    public float maxFallDuration = 2.5f;
    public float trailInterval = 0.042f;

    [Header("Feedbacks")]
    public FeedbackDataSO windupStartFeedback;
    public FeedbackDataSO windupSwingFeedback;
    public float windupSwingTime = 0.085f;
    public Vector2 windupSwingOffset = new(2.35f, 0.95f);

    public FeedbackDataSO fallTrailFeedback;
    public Vector2 fallTrailOffset = new(2.15f, 0.65f);

    public FeedbackDataSO impactFeedback;
    public float impactFeedbackTime = 0.036f;
    public Vector2 impactOffset = new(2.90f, 0f);

    [Header("Hitboxes")]
    public AttackHitWindow windupHit;
    public AttackHitWindow fallHit;
    public AttackHitWindow impactHit;
}
