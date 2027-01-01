using UnityEngine;

public class CentralAreaAttackAbility : AiAbility
{
    public override bool IsBodyAttackActive => State == AbilityState.Windup && windupPhase == WindupPhase.Dropping && controller.Velocity.y < -.01f;

    private enum WindupPhase
    {
        WaitingForTeleport,
        Teleporting,
        Hovering,
        Dropping,
        Landed
    }

    private EnemyTeleporter teleporter;
    private Transform playerTr;
    private CentralAreaAttackDataSO areaData;

    private WindupPhase windupPhase;
    private Vector2 teleportTarget;
    private float targetLandY;
    private float hoverStartTime;
    private bool slamTriggered;

    private LaserPreviewLine activePreview;

    private void Awake()
    {
        areaData = (CentralAreaAttackDataSO)data;
    }

    protected override void OnWindupStart()
    {
        teleporter = GetComponent<EnemyTeleporter>();
        playerTr = EnemyTargeting.PlayerTarget(controller);

        windupPhase = WindupPhase.WaitingForTeleport;
        teleportTarget = controller.transform.position;
        targetLandY = controller.transform.position.y;
        hoverStartTime = 0f;
        slamTriggered = false;

        ReturnPreview();
        controller.Velocity = Vector2.zero;
    }

    protected override void OnWindup(float t)
    {
        switch (windupPhase)
        {
            case WindupPhase.WaitingForTeleport:
                UpdateWaitingForTeleport(t);
                break;

            case WindupPhase.Teleporting:
                controller.Velocity = Vector2.zero;
                break;

            case WindupPhase.Hovering:
                UpdateHovering();
                break;

            case WindupPhase.Dropping:
                UpdateDropping();
                break;

            case WindupPhase.Landed:
                controller.Velocity = Vector2.zero;
                FacePlayer();
                break;
        }
    }

    // 2026-12-22 적 검수 2차(SV-central): 공중 내려찍기는 반드시 땅까지 찍는다 — 준비는 시간이 아니라 착지로 끝난다.
    // 시간으로만 끝나면 순간이동 연출이 길어진 만큼 낙하 도중 실행 단계로 넘어가 공중에 멈추고 착지 판정(RedCube)이 나오지 않았다.
    // 착지가 windupTime보다 빠르면 예전처럼 windupTime까지 기다린다. 순간이동이 끊기는 등 끝내 착지하지 못하면 landTimeout초 더 기다린 뒤 끝낸다(안전장치).
    protected override bool CanFinishWindup(float elapsed)
    {
        if (windupPhase == WindupPhase.Landed)
            return elapsed >= data.windupTime;
        return elapsed >= data.windupTime + areaData.landTimeout;
    }

    protected override void OnExecuteStart()
    {
        controller.Velocity = Vector2.zero;
        FacePlayer();
    }

    protected override void OnExecute(float t)
    {
        controller.Velocity = Vector2.zero;
    }

    protected override void OnRecoverStart()
    {
        controller.Velocity = Vector2.zero;
        ReturnPreview();
    }

    protected override void OnRecover(float t)
    {
        controller.Velocity = Vector2.zero;
    }

    protected override void OnStop()
    {
        controller.Velocity = Vector2.zero;
        ReturnPreview();
    }

    private void UpdateWaitingForTeleport(float t)
    {
        if (t < areaData.teleportTriggerTime)
        {
            controller.Velocity = Vector2.zero;
            return;
        }

        teleportTarget = CalculateTeleportTarget();

        windupPhase = WindupPhase.Teleporting;

        teleporter.TeleportSequence(
            teleportTarget,
            feedbackPlayer,
            areaData.teleportStartFeedback,
            areaData.teleportEndFeedback,
            areaData.teleportDisappearDelay,
            areaData.teleportAppearDelay,
            () =>
            {
                controller.Velocity = Vector2.zero;
                hoverStartTime = Time.time;
                slamTriggered = false;

                SpawnPreview();
                UpdatePreview();

                windupPhase = WindupPhase.Hovering;
            });
    }

    private void UpdateHovering()
    {
        controller.Velocity = new Vector2(0f, areaData.hoverRiseSpeed);

        UpdatePreview();
        activePreview?.UpdatePreviewVisual(
            Mathf.Max(0f, (hoverStartTime + areaData.hoverTime) - Time.time),
            Mathf.Max(0.0001f, areaData.hoverTime));

        if (Time.time >= hoverStartTime + areaData.hoverTime)
        {
            windupPhase = WindupPhase.Dropping;
            controller.Velocity = Vector2.zero;
            targetLandY = SampleDropLandY();
        }
    }

    private void UpdateDropping()
    {
        float currentY = controller.transform.position.y;
        float deltaY = targetLandY - currentY;

        controller.Velocity = new Vector2(0f, -areaData.dropSpeed);
        UpdatePreview();

        // 목표 높이(바닥 + landOffsetY)에 닿거나, 그 전에 몸이 바닥에 닿으면(모터 아래 충돌) 착지한다.
        if (deltaY > -areaData.landDeadZone || controller.IsGrounded)
        {
            if (!slamTriggered)
            {
                slamTriggered = true;
                SpawnSlamHitbox();
                ReturnPreview();
            }

            controller.Velocity = Vector2.zero;
            windupPhase = WindupPhase.Landed;
            FacePlayer();
        }
    }

    private void SpawnSlamHitbox()
    {
        if (areaData.meleeHitbox == null)
            return;

        MeleeHitbox meleeHitBox = WorldEntityPool.Instance.Spawn(
            areaData.meleeHitbox,
            recoverPoint.position,
            Quaternion.identity);

        meleeHitBox.Initialize(controller, areaData.slamDamageInfo);
        meleeHitBox.SetHitFeedback(null);
    }

    private void SpawnPreview()
    {
        if (areaData.previewLinePrefab == null)
            return;

        if (activePreview != null)
            return;

        activePreview = WorldEntityPool.Instance.Spawn(
            areaData.previewLinePrefab,
            executePoint.position,
            Quaternion.identity);

        activePreview.Show(
            executePoint.position,
            Vector2.down,
            areaData.previewLineLength,
            areaData.previewLineWidth,
            areaData.previewBlockMask,
            areaData.previewLineColor,
            areaData.hoverTime);
    }

    private void UpdatePreview()
    {
        if (activePreview == null)
            return;

        activePreview.SetOrigin(executePoint.position);
        activePreview.SetDirection(Vector2.down);
    }

    private void ReturnPreview()
    {
        if (activePreview == null)
            return;

        activePreview.ForceReturnToPool();
        activePreview = null;
    }

    private Vector2 CalculateTeleportTarget()
    {
        Vector2 currentPos = controller.transform.position;

        bool foundLeftWall = TryGetWallPoint(-1, out RaycastHit2D leftHit);
        bool foundRightWall = TryGetWallPoint(1, out RaycastHit2D rightHit);

        if (!foundLeftWall && !foundRightWall)
            return currentPos + Vector2.up * areaData.teleportHeightOffset;

        float targetX;

        if (foundLeftWall && foundRightWall)
        {
            float leftDistance = Mathf.Abs(currentPos.x - leftHit.point.x);
            float rightDistance = Mathf.Abs(currentPos.x - rightHit.point.x);

            bool leftIsCloser = leftDistance <= rightDistance;

            if (leftIsCloser)
                targetX = leftHit.point.x + Mathf.Abs(areaData.wallOffsetX);
            else
                targetX = rightHit.point.x - Mathf.Abs(areaData.wallOffsetX);
        }
        else if (foundLeftWall)
        {
            targetX = leftHit.point.x + Mathf.Abs(areaData.wallOffsetX);
        }
        else
        {
            targetX = rightHit.point.x - Mathf.Abs(areaData.wallOffsetX);
        }

        float targetY = GetGroundY(targetX) + areaData.teleportHeightOffset;
        return new Vector2(targetX, targetY);
    }

    private bool TryGetWallPoint(int dir, out RaycastHit2D hit)
    {
        Vector2 origin = new Vector2(
            controller.transform.position.x,
            controller.transform.position.y + areaData.wallCheckHeightOffset);

        Vector2 direction = dir > 0 ? Vector2.right : Vector2.left;

        hit = RaycastMotor2D.RaycastPattern(
            origin,
            direction,
            areaData.wallSearchDistance,
            areaData.teleportBlockMask);

        return hit.collider != null;
    }

    // 낙하 목표(2026-12-22 적 검수 2차): 낙하를 시작하는 자리 바로 아래에서 모터가 실제로 멈출 면(이동 광선 — 통과 발판 규칙 포함)
    // + landOffsetY. 순간이동 전에 목표 x의 groundCheckStartHeight 위에서 잰 값은 위층·천장이 그보다 낮은 방에서 엉뚱한 면을 읽거나
    // 순간이동이 막혀 다른 자리에 섰을 때 맞지 않아 공중에서 착지 판정이 났다. 바닥이 없으면 착지 높이 없이 모터가 바닥에 닿을 때까지 떨어진다.
    private float SampleDropLandY()
    {
        var hit = controller.Motor.RaycastEnvironment(controller.transform.position, Vector2.down, areaData.groundCheckDistance);
        return hit.collider != null ? hit.point.y + areaData.landOffsetY : float.NegativeInfinity;
    }

    private float GetGroundY(float x)
    {
        return SampleGroundY(x, controller.transform.position.y,
            areaData.groundCheckStartHeight, areaData.groundCheckDistance, areaData.teleportBlockMask);
    }

    private void FacePlayer()
    {
        if (playerTr == null)
            return;

        float deltaX = playerTr.position.x - controller.transform.position.x;

        if (Mathf.Abs(deltaX) <= areaData.faceDeadZone)
            return;

        controller.FacingUpdate(deltaX > 0f ? 1 : -1);
    }
}