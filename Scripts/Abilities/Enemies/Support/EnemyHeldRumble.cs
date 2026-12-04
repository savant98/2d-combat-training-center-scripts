using Unity.Cinemachine;
using UnityEngine;

// 적 패턴이 거는 계속 이어지는 화면 떨림 한 줄기(FeedbackPlayer.BeginHeldShake).
// 한 번에 터지는 떨림(FeedbackDataSO)은 짧은 창 안에서 세기가 잘리고 길이를 가질 수 없어, 기를 모으며 점점 커지는 떨림이나
// 큰 충격 뒤 서서히 잦아드는 떨림은 이 도우미로 건다. 세기가 조금 바뀌면 다시 걸지 않고(minStep), 0에 가까우면 끝낸다.
// 계속 이어지는 떨림이라 끝내지 않으면 영원히 남으므로, 쓰는 쪽은 중단·비활성 경로에서 반드시 Stop을 부른다.
public sealed class EnemyHeldRumble
{
    private CinemachineImpulseManager.ImpulseEvent impulse;
    private float level;
    private readonly float minStep;

    public EnemyHeldRumble(float minStep = .03f) => this.minStep = Mathf.Max(.005f, minStep);

    /// <summary>지금 걸린 떨림 세기(0이면 꺼짐).</summary>
    public float Level => impulse != null ? level : 0f;

    /// <summary>떨림 세기를 value로 맞춘다(0.01 미만이면 끈다).</summary>
    public void Set(float value, Vector3 position)
    {
        if (value < .01f)
        {
            Stop();
            return;
        }
        if (impulse != null && Mathf.Abs(value - level) < minStep) return;
        Stop();
        if (FeedbackPlayer.Instance == null) return;
        impulse = FeedbackPlayer.Instance.BeginHeldShake(value, position);
        if (impulse != null) level = value;
    }

    public void Stop()
    {
        if (impulse == null) return;
        // 씬 정리 순서 때문에 FeedbackPlayer가 먼저 사라졌어도 직접 끝낸다.
        if (FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.EndHeldShake(impulse);
        else if (CinemachineImpulseManager.Instance != null) impulse.Cancel(CinemachineImpulseManager.Instance.CurrentTime, false);
        impulse = null;
        level = 0f;
    }
}
