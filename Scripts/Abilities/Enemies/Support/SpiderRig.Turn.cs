using UnityEngine;

// SpiderRig 돌아서기 부분. 리그가 controller 방향의 유일한 변경자이며 90° 지점에서 뒤집는다.
// - 단계(시간은 PursuerHuntDataSO.turnBrace/turnYaw/turnSettle): 버팀(발 고정·몸 낮춤) → 회전(회전 프레임 Sprite, 90°에서 FacingUpdate·near↔far 교환) → 정리(TurnCount++).
// - 회전 중 다리·팔 뿌리와 발 목표는 SpiderIK.W3로 투영한다(.Legs·.Weapons). 코어·허리 기어는 localPosition.x = rest.x × cos(yaw)로만 좁힌다(Scale 불변).
// - 속도 한도: 시작 순간 |v|에서 90° 전에는 물리 스텝마다 turnBrakeLimit × dt씩 줄이고, 90° 뒤에는 시작 |v| × turnSlowTo, 끝나면 +∞.
//   한도는 SpiderTurnBrake가 모터 이동 직전(FixedUpdate −50)에 AdvanceTurnSpeedLimit으로 진행·적용한다.
// - 경직(PursuerHealth.Stage != None)이 시작되면 진행 중인 돌아서기를 그 프레임에 멈춘다(AbortTurn).
public sealed partial class SpiderRig
{
    private bool turning, turnFlipped, framesShown;
    private float turnTime, turnTheta, turnStartSpeed, turnLimit = float.PositiveInfinity, turnCooldownUntil = float.NegativeInfinity;
    private int turnTarget = 1;

    private float TurnBrace => Settings != null ? Mathf.Max(0f, Settings.turnBrace) : .04f;
    private float TurnYaw => Settings != null ? Mathf.Max(.01f, Settings.turnYaw) : .12f;
    private float TurnSettle => Settings != null ? Mathf.Max(0f, Settings.turnSettle) : .04f;
    private float TurnSlowTo => Settings != null ? Mathf.Clamp01(Settings.turnSlowTo) : .3f;
    private float TurnCooldown => Settings != null ? Mathf.Max(0f, Settings.turnCooldown) : .25f;
    private float TurnBrakeLimit => Settings != null ? Mathf.Max(0f, Settings.turnBrakeLimit) : 60f;

    public bool IsTurning => turning;
    /// <summary>이번 돌아서기에서 90°를 지났다(돌아서는 중일 때만 true).</summary>
    public bool TurnFlipped => turning && turnFlipped;
    /// <summary>표시값: 90° 전 0, 뒤 turnSlowTo, 돌아서지 않으면 1.</summary>
    public float TurnSpeedScale => !turning ? 1f : turnFlipped ? TurnSlowTo : 0f;
    /// <summary>SpiderTurnBrake가 쓰는 현재 속도 한도(제한 없으면 +∞).</summary>
    public float TurnSpeedLimit => turning ? turnLimit : float.PositiveInfinity;
    /// <summary>돌아서기 진행 0~180(돌아서지 않으면 0).</summary>
    public float Yaw => turning ? turnTheta : 0f;
    private float VisibleYaw => !turning ? 0f : turnTheta <= 90f ? turnTheta : 180f - turnTheta;

    /// <summary>
    /// world 쪽이 정면 쪽(dot(방향, Forward) ≥ −threshold)이면 true. 반대쪽이면 쿨다운이 끝났을 때 돌아서기를 시작하고 false.
    /// 돌아서는 중이거나 LockFacing이면 false.
    /// </summary>
    public bool TurnToward(Vector2 world, float threshold)
    {
        EnsureInit();
        if (turning || LockFacing) return false;
        Vector2 delta = world - (Vector2)transform.position;
        if (delta.sqrMagnitude < 1e-6f) return true;
        if (Vector2.Dot(delta.normalized, Forward) >= -threshold) return true;
        if (!ready)
        {
            // 리그 부품이 없으면 1차 동작(즉시 반전)으로 대신한다.
            if (controller != null) controller.FacingUpdate(-FacingSign);
            lastFacing = FacingSign;
            return true;
        }
        if (Time.time >= turnCooldownUntil) StartTurn(-FacingSign);
        return false;
    }

    /// <summary>문턱 없이 facing 쪽으로 돌아선다(쿨다운·LockFacing 무시). 돌아서는 중 반대쪽을 요청하면 그 돌아서기를 멈추고 다시 판단한다.</summary>
    public void TurnTo(int facing)
    {
        EnsureInit();
        facing = facing >= 0 ? 1 : -1;
        if (!ready)
        {
            if (controller != null && controller.Facing != facing) controller.FacingUpdate(facing);
            lastFacing = facing;
            return;
        }
        if (turning)
        {
            if (turnTarget == facing) return;
            AbortTurn();
        }
        if (FacingSign == facing) return;
        StartTurn(facing);
    }

    /// <summary>회전 프레임 끄기·hideOnTurn 복구·코어 자리 복구. 방향은 지금 controller.Facing으로 확정한다.</summary>
    public void AbortTurn()
    {
        ClearTurnState();
        if (controller != null) lastFacing = controller.Facing >= 0 ? 1 : -1;
    }

    /// <summary>SpiderTurnBrake 전용: 물리 스텝 dt만큼 한도를 진행하고 이번 스텝의 속도 한도(+∞ = 제한 없음)를 돌려준다.</summary>
    public float AdvanceTurnSpeedLimit(float dt)
    {
        if (!turning) return float.PositiveInfinity;
        if (!turnFlipped) turnLimit = Mathf.Max(0f, turnLimit - TurnBrakeLimit * Mathf.Max(0f, dt));
        else turnLimit = turnStartSpeed * TurnSlowTo;
        return turnLimit;
    }

    private void StartTurn(int facing)
    {
        turning = true;
        turnFlipped = false;
        turnTime = 0f;
        turnTheta = 0f;
        turnTarget = facing >= 0 ? 1 : -1;
        turnStartSpeed = controller != null ? controller.Velocity.magnitude : 0f;
        turnLimit = turnStartSpeed;
    }

    private void UpdateTurn(float dt)
    {
        if (!turning) return;
        // 경직(주저앉음)은 행동을 멈춘다: 돌아서기를 그 자리에서 끝낸다(90° 전이면 방향 유지, 회전 프레임·hideOnTurn·코어 자리 복구).
        if (Staggered)
        {
            AbortTurn();
            return;
        }
        turnTime += dt;
        float brace = TurnBrace, yaw = TurnYaw, settle = TurnSettle;
        turnTheta = Mathf.Clamp01((turnTime - brace) / yaw) * 180f;
        if (turnTheta >= 90f && !turnFlipped) Flip();
        ShowTurnFrames(turnTime >= brace && turnTime < brace + yaw);
        float c = Mathf.Cos(VisibleYaw * Mathf.Deg2Rad);
        SetLocalXY(parts.core, new Vector2(layout.corePos.x * c, layout.corePos.y));
        SetLocalXY(parts.waistGear, new Vector2(layout.waistPos.x * c, layout.waistPos.y));
        if (turnTime >= brace + yaw + settle) EndTurn();
    }

    // 90°: 방향을 뒤집고 near_i ↔ far_i 디딤 상태와 팔 목표를 교환한다(팔 상태는 몸 기준 월드 벡터라 월드 위치가 보존된다).
    private void Flip()
    {
        turnFlipped = true;
        if (controller != null) controller.FacingUpdate(turnTarget);
        lastFacing = turnTarget;
        for (int i = 0; i < 3; i++) (legs[i], legs[i + 3]) = (legs[i + 3], legs[i]);
        SwapArms();
        SwapCount++;
    }

    private void EndTurn()
    {
        ClearTurnState();
        TurnCount++;
        turnCooldownUntil = Time.time + TurnCooldown;
    }

    private void ClearTurnState()
    {
        turning = false;
        turnFlipped = false;
        turnTime = 0f;
        turnTheta = 0f;
        turnLimit = float.PositiveInfinity;
        if (parts == null || layout == null) return;
        ShowTurnFrames(false, true);
        SetLocalXY(parts.core, layout.corePos);
        SetLocalXY(parts.waistGear, layout.waistPos);
    }

    // 회전 프레임: 22.5·45·67.5·90°. 켜진 동안 hideOnTurn 몸 부품을 끈다. 프레임 Sprite가 없으면 정상 판을 그대로 둔다.
    private void ShowTurnFrames(bool on, bool force = false)
    {
        if (on && parts.turnPlate != null)
        {
            float yaw = VisibleYaw;
            int index = yaw < 33.75f ? 0 : yaw < 56.25f ? 1 : yaw < 78.75f ? 2 : 3;
            Sprite plate = Frame(parts.turnPlateFrames, index), red = Frame(parts.turnRedFrames, index);
            if (plate == null) on = false;
            else
            {
                if (parts.turnPlate.sprite != plate) parts.turnPlate.sprite = plate;
                parts.turnPlate.enabled = true;
                if (parts.turnRed != null)
                {
                    if (red != null && parts.turnRed.sprite != red) parts.turnRed.sprite = red;
                    parts.turnRed.enabled = red != null;
                }
            }
        }
        else on = false;
        if (!on)
        {
            if (parts.turnPlate != null && parts.turnPlate.enabled) parts.turnPlate.enabled = false;
            if (parts.turnRed != null && parts.turnRed.enabled) parts.turnRed.enabled = false;
        }
        if (framesShown == on && !force) return;
        framesShown = on;
        if (parts.hideOnTurn == null) return;
        foreach (var renderer in parts.hideOnTurn)
            if (renderer != null) renderer.enabled = !on;
    }

    private static Sprite Frame(Sprite[] frames, int index) => frames != null && index >= 0 && index < frames.Length ? frames[index] : null;
}
