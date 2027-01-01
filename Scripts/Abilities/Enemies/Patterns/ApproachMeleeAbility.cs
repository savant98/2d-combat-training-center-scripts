using UnityEngine;

// 접근 베기. 준비 단계에서 플레이어 앞(approachOffsetX)까지 다가가고 실행 단계에서 벤다.
// rushApproach(2026-12-21 Supervisor 적 검수 SV-approach)를 켜면 준비 단계의 접근이 "접근 기술"이 된다:
// 칼날을 모으는 예고(rushDelay) 뒤 그 적의 순간이동 연출(고속 이동)로 다가가고, 도착하면 곧바로 베기로 이어진다.
// 한 패턴 안에서 준비 -> 실행으로 넘어가므로 Animation Override가 바뀌지 않고 자세가 그대로 이어진다.
public class ApproachMeleeAbility : AiAbility
{
    private Transform playerTr;
    private ApproachMeleeDataSO meleeData;
    private EnemyTeleporter teleporter;

    private int moveDirection;
    private float targetStopX;
    private bool rushing, rushStarted, rushDone;
    private float rushStartTime;

    /// <summary>검증용: 이번 준비 단계에서 고속 접근을 시작했는지.</summary>
    public bool UsedRush { get; private set; }
    /// <summary>검증용: 고속 접근 목표 자리.</summary>
    public Vector2 RushTarget { get; private set; }

    private void Awake()
    {
        meleeData = (ApproachMeleeDataSO)data;
        teleporter = GetComponent<EnemyTeleporter>();
    }

    protected override void OnWindupStart()
    {
        playerTr = EnemyTargeting.PlayerTarget(controller);

        controller.Velocity = Vector2.zero;

        if (playerTr == null)
            return;

        float deltaX = playerTr.position.x - controller.transform.position.x;

        if (Mathf.Abs(deltaX) <= meleeData.faceDeadZone)
        {
            moveDirection = controller.Facing;
        }
        else
        {
            moveDirection = deltaX > 0f ? 1 : -1;
            controller.FacingUpdate(moveDirection);
        }

        float offsetX = Mathf.Abs(meleeData.approachOffsetX) * moveDirection;
        targetStopX = playerTr.position.x - offsetX;

        rushStarted = rushDone = false;
        UsedRush = false;
        rushing = meleeData.rushApproach && teleporter != null && teleporter.Style != null
            && (targetStopX - controller.transform.position.x) * moveDirection >= meleeData.rushMinDistance;
    }

    protected override void OnWindup(float t)
    {
        if (rushing)
        {
            // 이동은 순간이동 연출이 물리 단계마다 정한다. 시작 전에는 제자리에서 칼날을 모은다.
            if (!rushStarted)
            {
                controller.Velocity = Vector2.zero;
                if (t >= meleeData.rushDelay) StartRush();
            }
            return;
        }

        if (playerTr == null)
        {
            controller.Velocity = Vector2.zero;
            return;
        }

        float currentX = controller.transform.position.x;
        float remainX = targetStopX - currentX;

        bool passedTarget =
            (moveDirection > 0 && currentX >= targetStopX) ||
            (moveDirection < 0 && currentX <= targetStopX);

        if (passedTarget || Mathf.Abs(remainX) <= meleeData.approachDeadZone)
        {
            controller.Velocity = Vector2.zero;
            return;
        }

        controller.Velocity = new Vector2(moveDirection * meleeData.approachSpeed, 0f);
    }

    private void StartRush()
    {
        rushStarted = true;
        rushStartTime = Time.time;
        // 예고 동안 플레이어가 움직였을 수 있어 출발 순간의 자리로 목표를 다시 잡는다(방향은 준비 시작 때 그대로).
        if (playerTr != null)
            targetStopX = playerTr.position.x - Mathf.Abs(meleeData.approachOffsetX) * moveDirection;
        if ((targetStopX - controller.transform.position.x) * moveDirection < meleeData.rushMinDistance)
        {
            rushDone = true;
            return;
        }
        UsedRush = true;
        RushTarget = new Vector2(targetStopX, controller.transform.position.y);
        teleporter.TeleportSequence(RushTarget, feedbackPlayer, null, null,
            meleeData.rushDepartPause, meleeData.rushArrivePause, () => rushDone = true);
    }

    protected override bool CanFinishWindup(float elapsed)
    {
        if (!rushing)
            return base.CanFinishWindup(elapsed);
        if (rushStarted && !rushDone && Time.time - rushStartTime >= meleeData.rushTimeout)
        {
            teleporter.Cancel();
            rushDone = true;
        }
        return rushDone && elapsed >= meleeData.rushMinWindup;
    }

    protected override void OnExecuteStart()
    {
        controller.Velocity = Vector2.zero;
    }

    protected override void OnExecute(float t)
    {
        controller.Velocity = Vector2.zero;
    }

    protected override void OnRecoverStart()
    {
        controller.Velocity = Vector2.zero;
    }

    protected override void OnRecover(float t)
    {
        controller.Velocity = Vector2.zero;
    }

    protected override void OnStop()
    {
        // 도착 전에 끊기면 고속 접근을 바로 되돌린다.
        if (rushing && rushStarted && !rushDone && teleporter != null)
            teleporter.Cancel();
        rushing = false;
        controller.Velocity = Vector2.zero;
    }
}