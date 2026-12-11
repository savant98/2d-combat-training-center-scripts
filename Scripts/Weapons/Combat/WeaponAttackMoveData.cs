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
