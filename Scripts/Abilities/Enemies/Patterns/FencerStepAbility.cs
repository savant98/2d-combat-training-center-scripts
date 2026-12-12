using System;
using UnityEngine;

// 지상·비행 펜서의 조합 한 단계. 자체 중력·착지 복구가 필요한 급강하는 별도 AiAbility다.
public abstract class FencerStepAbility : AiAbility
{
    [SerializeField] protected FencerRig rig;
    private FencerComboRunner combo;
    private EnemyController wallSource;
    private Action wallHandler;

    protected void Awake()
    {
        if (rig == null) rig = GetComponent<FencerRig>();
        combo = GetComponent<FencerComboRunner>();
        InitializeStep();
    }

    protected abstract void InitializeStep();
    protected virtual void ResetStep() { }

    protected void WatchWall(Action handler)
    {
        StopWatchingWall();
        if (controller == null) return;
        wallSource = controller;
        wallHandler = handler;
        wallSource.OnWallHit += handler;
    }

    private void StopWatchingWall()
    {
        if (wallSource != null) wallSource.OnWallHit -= wallHandler;
        wallSource = null;
        wallHandler = null;
    }

    private void Cleanup()
    {
        StopWatchingWall();
        ResetStep();
        if (rig != null) rig.ResetPose();
        if (controller != null) controller.IgnoreExternalForces = false;
    }

    // 풀 반환 때는 구독·자세만 정리한다. 다음 단계 예약은 실제 패턴 종료에서만 한다.
    protected virtual void OnDisable() => Cleanup();

    protected sealed override void OnStop()
    {
        bool paused = brain != null && brain.IsPaused;
        Cleanup();
        if (paused && controller != null) controller.Velocity = Vector2.zero;
        if (combo != null) combo.StepFinished(this, paused);
    }
}
