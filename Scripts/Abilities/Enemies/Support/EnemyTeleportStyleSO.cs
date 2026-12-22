using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 적 순간이동 한 번의 정보. <see cref="EnemyTeleporter"/>가 만들어 <see cref="EnemyTeleportStyleSO.Play"/>에 넘긴다.
/// 연출은 목표에 도착하면 <see cref="Complete"/>를 부른다(패턴이 다음 동작으로 넘어간다). 색 복구 같은 뒤처리는 그 뒤에 이어 가도 된다.
/// </summary>
public sealed class EnemyTeleportContext
{
    public readonly EnemyTeleportStyleSO Style;
    public readonly EnemyTeleporter Teleporter;
    public readonly EnemyController Controller;
    public readonly Vector2 Target;
    public readonly FeedbackPlayer FeedbackPlayer;
    /// <summary>패턴이 넘긴 시작·끝 피드백(기존 연출용 포털 등). 쓸지는 연출 모듈이 정한다.</summary>
    public readonly FeedbackDataSO StartFx, EndFx;
    /// <summary>패턴이 넘긴 사라진 뒤·나타나기 전 대기(초). 연출 모듈은 출발 전·도착 뒤 멈춤으로 쓸 수 있다.</summary>
    public readonly float DisappearDelay, AppearDelay;
    /// <summary>연출 대상 Renderer(EnemyTeleporter의 targetRenderers와 targetObjects 아래 Renderer).</summary>
    public readonly IReadOnlyList<Renderer> Renderers;
    /// <summary>연출이 붙을 자리(EnemyTeleporter의 styleAnchors, 비우면 적 자신).</summary>
    public readonly IReadOnlyList<Transform> Anchors;
    /// <summary>연출 모듈이 이번 순간이동에 쓰는 상태(취소 때 되돌리기용).</summary>
    public object State;
    public bool Completed { get; private set; }
    /// <summary>EnemyTeleporter가 취소했다(Complete 안에서 다음 순간이동이 시작된 경우 포함). 연출은 더 진행하지 않는다.</summary>
    public bool Cancelled { get; internal set; }
    private Action onDone;

    internal EnemyTeleportContext(EnemyTeleportStyleSO style, EnemyTeleporter teleporter, EnemyController controller, Vector2 target,
        FeedbackPlayer feedbackPlayer, FeedbackDataSO startFx, FeedbackDataSO endFx, float disappearDelay, float appearDelay,
        IReadOnlyList<Renderer> renderers, IReadOnlyList<Transform> anchors, Action onDone)
    {
        Style = style;
        Teleporter = teleporter;
        Controller = controller;
        Target = target;
        FeedbackPlayer = feedbackPlayer;
        StartFx = startFx;
        EndFx = endFx;
        DisappearDelay = disappearDelay;
        AppearDelay = appearDelay;
        Renderers = renderers;
        Anchors = anchors;
        this.onDone = onDone;
    }

    /// <summary>패턴에 도착을 알린다(한 번만). 취소되면 부르지 않는다(기존 EnemyTeleporter.Cancel과 같음).</summary>
    public void Complete()
    {
        if (Completed) return;
        Completed = true;
        var callback = onDone;
        onDone = null;
        callback?.Invoke();
    }

    /// <summary>피드백을 적의 FeedbackPlayer로 재생한다(없으면 건너뜀).</summary>
    public void PlayFeedback(FeedbackDataSO data, Vector3 position)
    {
        if (FeedbackPlayer != null && data != null) FeedbackPlayer.PlayExact(data, position, Quaternion.identity);
    }
}

/// <summary>
/// 적 순간이동 연출 모듈. <see cref="EnemyTeleporter"/>의 style에 넣어 적마다 고른다(비우면 기존 연출 — 빛나며 사라졌다가 목표에서 나타남).
/// 구현 규칙:
/// - 위치는 <see cref="EnemyController.BeginTravel"/>(Velocity → FixedUpdate → RaycastMotor2D.Move)로만 옮긴다.
/// - 무적·접촉 피해·Renderer 값을 바꿨으면 도착 뒤나 <see cref="Cancel"/>에서 되돌린다. Cancel은 Complete를 부르지 않는다.
/// - 프레임 진행은 <c>yield return null</c>이나 YieldInstruction만 쓴다(EnemyTeleporter가 직접 돌리므로 중첩 IEnumerator는 취소되지 않는다).
/// </summary>
public abstract class EnemyTeleportStyleSO : ScriptableObject
{
    /// <summary>순간이동 한 번. 도착하면 context.Complete()를 부른다(안 부르고 끝나면 EnemyTeleporter가 끝에 부른다).</summary>
    public abstract IEnumerator Play(EnemyTeleportContext context);

    /// <summary>중간에 끊겼을 때(경직·잡기·등장 초기화·비활성화) 바꾼 것을 바로 되돌린다.</summary>
    public abstract void Cancel(EnemyTeleportContext context);
}
