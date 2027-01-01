using System.Collections.Generic;
using UnityEngine;

public class ZigzagAttackAbility : AiAbility, IEnemyThrusterFlight
{
    // 날개 로켓 추진기 세기(SupervisorRig가 읽는다): 떠오름 0.8, 비행 1, 방향 전환 0.75, 내려찍기 준비 0.6, 급강하 1.3, 착지 뒤 0
    public float ThrusterLevel => State switch
    {
        AbilityState.Windup => .8f,
        AbilityState.Execute => isCycleTurning ? .75f : 1f,
        AbilityState.Recover => recoverSlamTriggered ? 0f : recoverDropping ? 1.3f : .6f,
        _ => 0f,
    };

    public override bool IsBodyAttackActive => (State == AbilityState.Execute && !isCycleTurning && controller.Velocity.sqrMagnitude > .0001f)
        || (State == AbilityState.Recover && recoverDropping && controller.Velocity.y < -.01f);

    private Transform playerTr;
    private ZigzagAttackDataSO zigzagData;
    private int dashDirection;

    //turning cycle
    private bool isCycleTurning;
    private float cycleMoveTimer;
    private float cycleTurnTimer;
    private Vector2 turnStartVelocity;

    // scatter projectile
    private float lastTimeShot = -999f;
    private int currentProjectileCount = 0;
    private ProjectileBase projectile;
    // 사격 한 번(재배치 한 번)마다 정하는 기울기 기준 쪽과 이미 쓴 자리
    private int volleySide = 1;
    private readonly HashSet<int> volleySlots = new();

    // recover
    private MeleeHitbox hitbox;
    private LaserPreviewLine activePreview;
    private float recoverTargetY;
    private bool recoverSlamTriggered;
    private bool recoverDropping;
    private void Awake()
    {
        zigzagData = (ZigzagAttackDataSO)data;
        hitbox = zigzagData.meleeHitbox;
    }

    protected override void OnWindupStart()
    {
        playerTr = EnemyTargeting.PlayerTarget(controller);
        controller.Velocity = Vector2.zero;
        ReturnPreview();

        if (playerTr != null)
        {
            float playerDeltaX = playerTr.position.x - controller.transform.position.x;

            if (Mathf.Abs(playerDeltaX) > zigzagData.faceDeadZone)
                controller.FacingUpdate(playerDeltaX > 0f ? 1 : -1);
        }

        dashDirection = controller.Facing;
    }

    protected override void OnWindup(float t)
    {
        if (playerTr == null)
        {
            controller.Velocity = Vector2.zero;
            return;
        }

        // 플레이어 기준으로 "멀어지는" 방향 유지
        dashDirection = controller.transform.position.x < playerTr.position.x ? -1 : 1;
        controller.FacingUpdate(dashDirection);

        float targetX = playerTr.position.x + zigzagData.windupRiseOffset.x * dashDirection;
        float targetY = GetGroundY(targetX) + zigzagData.windupRiseOffset.y;

        Vector2 currentPos = controller.transform.position;
        Vector2 delta = new Vector2(targetX - currentPos.x, targetY - currentPos.y);

        float vx = 0f;
        float vy = 0f;

        if (Mathf.Abs(delta.x) > zigzagData.windupDeadZone)
            vx = Mathf.Sign(delta.x) * zigzagData.windupMoveSpeedX;

        if (Mathf.Abs(delta.y) > zigzagData.windupDeadZone)
            vy = Mathf.Sign(delta.y) * zigzagData.windupMoveSpeedY;

        controller.Velocity = new Vector2(vx, vy);


        float playerDeltaX = playerTr.position.x - controller.transform.position.x;

        if (Mathf.Abs(playerDeltaX) > zigzagData.faceDeadZone)
            controller.FacingUpdate(playerDeltaX > 0f ? 1 : -1);
    }

    protected override void OnExecuteStart()
    {
        if (playerTr != null)
        {
            dashDirection = controller.transform.position.x < playerTr.position.x ? 1 : -1;
            controller.FacingUpdate(dashDirection);
        }

        isCycleTurning = false;
        cycleMoveTimer = 0f;
        cycleTurnTimer = 0f;
        turnStartVelocity = Vector2.zero;

        // scatter Projectile Initialize
        lastTimeShot = Time.time;
        currentProjectileCount = 1;
    }
    protected override void OnExecute(float t)
    {
        // 재배치 중
        if (isCycleTurning)
        {
            // 발사체 발사
            if (currentProjectileCount < zigzagData.projectileCount && Time.time >= lastTimeShot + zigzagData.scatterInterval)
            {
                ScatterProjectile();
            }
            
            cycleTurnTimer += Time.deltaTime;

            float turnProgress = Mathf.Clamp01(cycleTurnTimer / zigzagData.cycleTurnDuration);

            float speedX = Mathf.Abs(turnStartVelocity.x) * Mathf.Pow(Mathf.Cos(turnProgress * Mathf.PI * 0.5f), 3f);
            float speedY = Mathf.Abs(zigzagData.cycleTurnRiseSpeed) * Mathf.Pow(Mathf.Cos(turnProgress * Mathf.PI * 0.5f), 3f);

            float vx = -Mathf.Sign(turnStartVelocity.x) * speedX;
            float vy = Mathf.Sign(zigzagData.cycleTurnRiseSpeed) * speedY;

            controller.Velocity = new Vector2(vx, vy);

            if (turnProgress >= 1f)
            {
                isCycleTurning = false;
                cycleTurnTimer = 0f;
                cycleMoveTimer = 0f;

                if (playerTr != null)
                    dashDirection = controller.transform.position.x < playerTr.position.x ? 1 : -1;

                controller.FacingUpdate(dashDirection);
            }

            return;
        }

        // 내려찍기 중

        // 총알 초기화
        currentProjectileCount = 0;

        cycleMoveTimer += Time.deltaTime;

        float cycleDuration = Mathf.Max(0.0001f, zigzagData.executeCycleDuration);
        float cycleNormalized = Mathf.Clamp01(cycleMoveTimer / cycleDuration);
        float phase = cycleNormalized * Mathf.PI * 2f;

        int xDirection = dashDirection;

        float cycleProgress = (phase % (Mathf.PI * 2f)) / (Mathf.PI * 2f);
        float speedScaleX = Mathf.Sin((cycleProgress - 0.15f) * Mathf.PI * 0.5f);
        float speedScaleY = Mathf.Cos((cycleProgress) * Mathf.PI * 0.5f);

        controller.Velocity.x = zigzagData.executeHorizontalSpeed * speedScaleX * xDirection;
        controller.Velocity.y = -Mathf.Sin(phase) * zigzagData.executeVerticalAmplitude * speedScaleY;

        if (cycleMoveTimer >= cycleDuration)
        {
            isCycleTurning = true;
            cycleTurnTimer = 0f;
            turnStartVelocity = controller.Velocity;
        }
    }
    protected override void OnRecoverStart()
    {
        recoverSlamTriggered = false;
        recoverDropping = false;

        float currentX = controller.transform.position.x;
        recoverTargetY = GetGroundY(currentX) + zigzagData.recoverGroundOffset;

        controller.Velocity = Vector2.zero;

        SpawnPreview();
        UpdatePreview();
    }
    protected override void OnRecover(float t)
    {
        // 내려찍은 뒤에는 그 자리에 멈춘다.
        if (recoverSlamTriggered)
        {
            controller.Velocity = Vector2.zero;
            return;
        }

        float currentY = controller.transform.position.y;
        float deltaY = recoverTargetY - currentY;

        // 낙하 중(2026-12-22 적 검수 2차): 목표 높이(낙하를 시작한 자리 바로 아래 바닥 + recoverGroundOffset)에 닿거나 그 전에 몸이
        // 바닥에 닿으면(모터 아래 충돌) 내려찍는다. 예전에는 회복 시작 자리의 바닥으로 목표를 정해, Player를 따라 바닥 높이가 다른 곳에서
        // 떨어지면 바닥에 붙은 채 목표에 못 닿거나 목표 근처 정지 검사에 먼저 걸려 내려찍기가 나오지 않았다.
        if (recoverDropping)
        {
            controller.Velocity = new Vector2(0f, -zigzagData.recoverDropSpeed);
            if (deltaY > -zigzagData.windupDeadZone || controller.IsGrounded)
                Slam();
            return;
        }

        // 이미 목표 높이에 거의 도달했으면 정지
        if (Mathf.Abs(deltaY) <= zigzagData.windupDeadZone)
        {
            controller.Velocity = Vector2.zero;
            return;
        }

        // 초반: 잠깐 멈추거나 아주 살짝 상승
        if (t < zigzagData.recoverHoldTime)
        {
            float vx = 0f;

            if (playerTr != null)
            {
                float deltaX = playerTr.position.x - controller.transform.position.x;

                if (Mathf.Abs(deltaX) > zigzagData.windupDeadZone)
                {
                    vx = Mathf.Sign(deltaX) * zigzagData.recoverTrackSpeed;
                }
            }

            controller.Velocity = new Vector2(vx, zigzagData.recoverRiseSpeed);

            UpdatePreview();
            activePreview?.UpdatePreviewVisual(
                zigzagData.recoverHoldTime - t,
                zigzagData.recoverHoldTime);

            return;
        }

        // 이후: 수직으로 내려찍기. 목표는 지금 자리 바로 아래 바닥이다.
        recoverDropping = true;
        recoverTargetY = SampleDropLandY();
        controller.Velocity = new Vector2(0f, -zigzagData.recoverDropSpeed);
    }

    private void Slam()
    {
        recoverSlamTriggered = true;
        recoverDropping = false;
        controller.Velocity = Vector2.zero;
        feedbackPlayer.Play(zigzagData.slamFeedback, controller.transform);
        ReturnPreview();

        MeleeHitbox meleeHitBox = WorldEntityPool.Instance.Spawn(
            hitbox,
            recoverPoint.position,
            Quaternion.identity);

        meleeHitBox.Initialize(controller, zigzagData.slamDamageInfo);
        meleeHitBox.SetHitFeedback(null);
    }

    // 낙하 목표: 지금 자리 바로 아래에서 모터가 실제로 멈출 면(이동 광선, 통과 발판 규칙 포함) + recoverGroundOffset.
    // 바닥이 없으면 목표 없이 모터가 바닥에 닿을 때까지 떨어진다.
    private float SampleDropLandY()
    {
        var hit = controller.Motor.RaycastEnvironment(controller.transform.position, Vector2.down, zigzagData.groundCheckDistance);
        return hit.collider != null ? hit.point.y + zigzagData.recoverGroundOffset : float.NegativeInfinity;
    }

    protected override void OnStop()
    {
        controller.Velocity = Vector2.zero;
        ReturnPreview();
    }
    private void ScatterProjectile()
    {
        // 사격 첫 발에서 기울기 쪽을 한 번 정한다. 재배치 중 Facing은 날아온 방향이라 회차마다 뒤집히므로 쓰지 않는다.
        if (currentProjectileCount == 0)
        {
            volleySlots.Clear();
            int fallbackSide = controller.Facing >= 0 ? 1 : -1;
            volleySide = playerTr != null
                ? AngleShotAim.SideToward(controller.transform.position, playerTr.position, fallbackSide, zigzagData.faceDeadZone)
                : fallbackSide;
        }

        ProjectileSpawnUtility.SpawnValidationSettings validationSettings =
            new ProjectileSpawnUtility.SpawnValidationSettings
            {
                checkRadius = zigzagData.projectileSpawnCheckRadius,
                blockMask = zigzagData.projectileSpawnBlockMask,
                overlapMask = zigzagData.projectileOverlapMask
            };

        Vector2 spawnPos = ProjectileSpawnUtility.GetValidSpawnPosition(
            GetPlayerGroundAnchor(),
            zigzagData.projectileSpawnOffset,
            currentProjectileCount,
            ProjectileSpawnUtility.SpawnPattern.AlternatingHorizontal,
            validationSettings,
            usedSlots: volleySlots
        );

        projectile = WorldEntityPool.Instance.Spawn(
            zigzagData.projectile,
            spawnPos,
            controller.transform.rotation
        );

        if (projectile is AngleChargeShot angleChargeShot)
        {
            angleChargeShot.Aim(AngleShotAim.FromVertical(zigzagData.projectileShotAngle, volleySide));
        }

        projectile.Initialize(
            controller,
            zigzagData.projectileDamageInfo,
            zigzagData.projectileSpeed,
            currentProjectileCount,
            zigzagData.groundCheckMask
        );

        currentProjectileCount++;
        lastTimeShot = Time.time;
    }
    private Vector2 GetPlayerGroundAnchor()
    {
        Vector2 pos = playerTr.position;
        pos.y = GetGroundY(playerTr.position.x);
        return pos;
    }
    private float GetGroundY(float x)
    {
        if (playerTr == null) return controller.transform.position.y;
        return SampleGroundY(x, playerTr.position.y,
            zigzagData.groundCheckStartHeight, zigzagData.groundCheckDistance, zigzagData.groundCheckMask);
    }
    private void SpawnPreview()
    {
        if (zigzagData.previewLinePrefab == null)
            return;

        if (activePreview != null)
            return;

        activePreview = WorldEntityPool.Instance.Spawn(
            zigzagData.previewLinePrefab,
            executePoint.position,
            Quaternion.identity);

        activePreview.Show(
            executePoint.position,
            Vector2.down,
            zigzagData.previewLineLength,
            zigzagData.previewLineWidth,
            zigzagData.previewBlockMask,
            zigzagData.previewLineColor,
            zigzagData.recoverHoldTime);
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
}