using UnityEngine;

// RockCrusherRig 상부 선회 부분(3차 검수 '방향을 바꾸는 패턴은 무한궤도를 내버려 두고 본체를 회전시키는(Pioneer와 비슷) 방법').
// - 단계(시간은 순찰 SO turnStowTime/turnYawTime/turnUnstowTime): 접기(지금 자세 → 운반 자세, StowPose) →
//   선회(0 → 180도, 가감속): 상부 옆모습 부품을 숨기고 회전 그림 13장(0~90도 7.5도 간격, 운반 자세로 구움)을 보인다.
//   90도에서 FacingUpdate와 같은 순간 Chassis x를 거울로 바꿔 무한궤도의 월드 모습을 그대로 두고, 90~180도는 같은 그림을 거울로 되짚는다 →
//   펴기(운반 자세 → 쉬는 자세, 같은 경로) → TurnCount++. 선회 중 드릴 회전·흔들림은 0으로 줄인다.
// - 회전 그림이 보이는 동안 상부 피격 깜빡임(TouchDamageBox)·상부 쉴드 빛(ShieldBody)도 같은 번호의 회전 실루엣·쉴드 그림으로 바꾼다.
//   무한궤도 깜빡임·쉴드 빛은 Chassis 아래라 궤도를 따라간다.
// - 패턴이 자세를 정하거나(Pose) 선회를 시작한 패턴(순찰) 대신 다른 패턴이 돌거나 브레이크·강경직이 걸리면 그 프레임에 멈춘다
//   (AbortTurn — 옆모습 복귀, 이미 90도를 지났으면 돈 쪽 그대로).
//   OnDisable·ResetPose(풀 재사용)는 Chassis를 1로 되돌린다.
public partial class RockCrusherRig
{
    public enum TurnStage { None, Stow, Yaw, Unstow }

    [Header("Turn (상부 선회)")]
    [Tooltip("무한궤도 묶음(궤도·마디·보기륜·구동 톱니·유동륜, 원점 = Body x 0)")]
    [SerializeField] private Transform chassis;
    [Tooltip("회전 그림이 보이는 동안 숨길 상부 옆모습 부품(실루엣·팔 깜빡임·나팔 발광 포함)")]
    [SerializeField] private SpriteRenderer[] upperRenderers;
    [Tooltip("회전 그림: 몸통(붉은 테두리)·그 실루엣·톱니(주황)·코어(노랑)")]
    [SerializeField] private SpriteRenderer turnBody;
    [SerializeField] private SpriteRenderer turnBodySil;
    [SerializeField] private SpriteRenderer turnGear;
    [SerializeField] private SpriteRenderer turnCore;
    [SerializeField] private Sprite[] turnBodyFrames;
    [SerializeField] private Sprite[] turnSilFrames;
    [SerializeField] private Sprite[] turnGearFrames;
    [SerializeField] private Sprite[] turnCoreFrames;
    [SerializeField] private Sprite[] turnShieldFrames;
    [Tooltip("상부 피격 깜빡임(TouchDamageBox)·상부 쉴드 빛 — 선회 중 같은 번호의 회전 실루엣·쉴드 그림으로 바꿔 끼운다")]
    [SerializeField] private SpriteRenderer hitFlash;
    [SerializeField] private SpriteRenderer shieldBody;

    private TurnStage turnStage;
    private float turnAge, turnStowTime, turnYawTime, turnUnstowTime;
    private float turnFromBoom, turnFromStick, turnFromDrill, turnFromFeed, turnFromSpin;
    private int turnTarget = 1, turnPoseMark;
    private AiAbility turnOwner;
    private bool turnFlipped, turnShown, turnRestCaptured;
    private bool[] upperEnabled;
    private Sprite hitFlashRest, shieldRest;
    private FeedbackDataSO turnLockFeedback;

    public bool IsTurning => turnStage != TurnStage.None;
    public TurnStage CurrentTurnStage => turnStage;
    /// <summary>회전 그림이 보이는 중(선회 단계)</summary>
    public bool TurnShown => turnShown;
    /// <summary>선회 진행(도, 0 → 180). 선회 단계가 아니면 0.</summary>
    public float TurnYaw { get; private set; }
    /// <summary>보이는 회전 그림 번호(0 = 옆모습 ~ 12 = 정면). 선회 단계가 아니면 -1.</summary>
    public int TurnFrameIndex { get; private set; } = -1;
    /// <summary>끝까지 마친 선회 수(풀 재사용 때 0)</summary>
    public int TurnCount { get; private set; }
    /// <summary>이번 선회에서 90도를 지나 Facing을 바꿨다(선회 중일 때만 의미).</summary>
    public bool TurnFlipped => turnFlipped;
    /// <summary>무한궤도 묶음의 x 거울(1 = 상부와 같은 쪽, -1 = 선회 뒤 반대쪽)</summary>
    public int ChassisSign => chassis != null && chassis.localScale.x < 0f ? -1 : 1;
    public Transform Chassis => chassis;
    public int TurnFrameCount => turnBodyFrames != null ? turnBodyFrames.Length : 0;

    /// <summary>
    /// dir 쪽을 보도록 상부를 돌린다(접기 → 선회 → 펴기, 시간은 초). 이미 그쪽이거나 선회 중이면 false.
    /// 도는 동안 순찰은 멈춰 IsTurning이 끝나기를 기다린다. lockFeedback = 선회대가 맞물리는 순간(선회 끝) 소리.
    /// </summary>
    public bool TurnTo(int dir, float stowTime, float yawTime, float unstowTime, FeedbackDataSO lockFeedback = null)
    {
        dir = dir >= 0 ? 1 : -1;
        if (controller == null || IsTurning || (controller.Facing >= 0 ? 1 : -1) == dir) return false;
        if (turnBody == null || turnBodyFrames == null || turnBodyFrames.Length < 2)
        {
            // 회전 그림이 없으면 예전처럼 바로 돌아선다(무한궤도까지 함께).
            controller.FacingUpdate(dir);
            return true;
        }
        turnTarget = dir;
        turnStowTime = Mathf.Max(0f, stowTime);
        turnYawTime = Mathf.Max(.05f, yawTime);
        turnUnstowTime = Mathf.Max(0f, unstowTime);
        turnLockFeedback = lockFeedback;
        turnFromBoom = boomAngle; turnFromStick = stickAngle; turnFromDrill = drillAngle; turnFromFeed = feed; turnFromSpin = spin;
        turnFlipped = false;
        turnAge = 0f;
        TurnYaw = 0f;
        turnPoseMark = poseFrame;   // 이 뒤에 패턴이 Pose를 부르면 선회를 멈춘다
        turnOwner = controller.Brain != null ? controller.Brain.current : null;   // 다른 패턴이 돌기 시작해도 멈춘다
        turnStage = TurnStage.Stow;
        return true;
    }

    // 선회를 끊을 일: 패턴이 자세를 정함(Pose)·선회를 시작한 패턴이 아닌 패턴이 돎·브레이크·강경직
    private bool TurnInterrupted()
    {
        if (poseFrame != turnPoseMark) return true;
        if (controller == null) return false;
        if (controller.IsKnockedDown || controller.IsBreakFalling) return true;
        var brain = controller.Brain;
        return brain != null && brain.current != turnOwner && brain.current != null && brain.current.IsRunning;
    }

    private void UpdateTurn(float dt)
    {
        turnAge += dt;
        HoldSway(0f);
        switch (turnStage)
        {
            case TurnStage.Stow:
            {
                float k = turnStowTime > 0f ? Mathf.Clamp01(turnAge / turnStowTime) : 1f;
                StowPose(k, turnFromBoom, turnFromStick, turnFromDrill, turnFromFeed, out boomAngle, out stickAngle, out drillAngle, out feed);
                spin = Mathf.Lerp(turnFromSpin, 0f, k);
                if (k >= 1f)
                {
                    turnStage = TurnStage.Yaw;
                    turnAge = 0f;
                    ShowTurn(true);
                    SetTurnFrame(0f);
                }
                break;
            }
            case TurnStage.Yaw:
            {
                // 무거운 상부: 천천히 출발해 가운데서 빠르고 끝에서 감속(0 → 180도)
                float k = Mathf.Clamp01(turnAge / turnYawTime);
                float yaw = 180f * k * k * (3f - 2f * k);
                if (!turnFlipped && yaw >= 90f) FlipFacing();
                boomAngle = StowBoom; stickAngle = StowStick; drillAngle = StowDrill; feed = StowFeed; spin = 0f;
                SetTurnFrame(yaw);
                if (k >= 1f)
                {
                    if (!turnFlipped) FlipFacing();
                    ShowTurn(false);
                    turnStage = TurnStage.Unstow;
                    turnAge = 0f;
                    TurnYaw = 0f;
                    TurnFrameIndex = -1;
                    var player = FeedbackPlayer.Instance;
                    if (turnLockFeedback != null && player != null && controller != null)
                        player.PlayExact(turnLockFeedback, FloorWorld, Quaternion.identity, controller);
                }
                break;
            }
            case TurnStage.Unstow:
            {
                float k = turnUnstowTime > 0f ? Mathf.Clamp01(turnAge / turnUnstowTime) : 1f;
                StowPose(1f - k, restBoom, restStick, restDrill, 0f, out boomAngle, out stickAngle, out drillAngle, out feed);
                spin = Mathf.Lerp(0f, restSpin, k);
                if (k >= 1f)
                {
                    turnStage = TurnStage.None;
                    TurnCount++;
                }
                break;
            }
        }
    }

    // 90도: 상부가 반대쪽을 본다. 같은 순간 무한궤도 묶음을 거울로 되돌려 월드 모습을 그대로 둔다(FacingUpdate와 같은 ±1).
    private void FlipFacing()
    {
        turnFlipped = true;
        controller.FacingUpdate(turnTarget);
        if (chassis != null)
        {
            Vector3 scale = chassis.localScale;
            scale.x = -scale.x;
            chassis.localScale = scale;
        }
    }

    private void SetTurnFrame(float yaw)
    {
        TurnYaw = yaw;
        float shown = yaw <= 90f ? yaw : 180f - yaw;
        int last = turnBodyFrames.Length - 1;
        int index = Mathf.Clamp(Mathf.RoundToInt(shown / 90f * last), 0, last);
        TurnFrameIndex = index;
        Swap(turnBody, turnBodyFrames, index);
        Swap(turnBodySil, turnSilFrames, index);
        Swap(turnGear, turnGearFrames, index);
        Swap(turnCore, turnCoreFrames, index);
        Swap(hitFlash, turnSilFrames, index);
        Swap(shieldBody, turnShieldFrames, index);
    }

    private void CaptureTurnRest()
    {
        if (turnRestCaptured) return;
        turnRestCaptured = true;
        hitFlashRest = hitFlash != null ? hitFlash.sprite : null;
        shieldRest = shieldBody != null ? shieldBody.sprite : null;
    }

    private void ShowTurn(bool turning)
    {
        CaptureTurnRest();
        int count = upperRenderers != null ? upperRenderers.Length : 0;
        if (upperEnabled == null || upperEnabled.Length != count) upperEnabled = new bool[count];
        if (turning != turnShown)
            for (int i = 0; i < count; i++)
            {
                var r = upperRenderers[i];
                if (r == null) continue;
                if (turning) { upperEnabled[i] = r.enabled; r.enabled = false; }
                else r.enabled = upperEnabled[i];
            }
        turnShown = turning;
        foreach (var r in new[] { turnBody, turnBodySil, turnGear, turnCore })
            if (r != null && r.enabled != turning) r.enabled = turning;
        if (!turning)
        {
            if (hitFlash != null && hitFlashRest != null) hitFlash.sprite = hitFlashRest;
            if (shieldBody != null && shieldRest != null) shieldBody.sprite = shieldRest;
        }
    }

    /// <summary>선회를 바로 멈추고 옆모습으로 돌아간다(90도 전이면 원래 쪽, 지났으면 돈 쪽). 자세는 Rig 복귀 보간이 잇는다.</summary>
    public void AbortTurn()
    {
        if (turnShown) ShowTurn(false);
        turnStage = TurnStage.None;
        turnOwner = null;
        TurnYaw = 0f;
        TurnFrameIndex = -1;
    }

    // 풀 재사용·비활성: 선회를 멈추고 무한궤도 묶음을 상부와 같은 쪽(1)으로 둔다.
    private void ResetTurn()
    {
        AbortTurn();
        turnFlipped = false;
        TurnCount = 0;
        if (chassis != null && chassis.localScale.x < 0f)
        {
            Vector3 scale = chassis.localScale;
            scale.x = -scale.x;
            chassis.localScale = scale;
        }
    }
}
