using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// 추격하는 동안 이어지는 화면 진동. 세기는 규칙이 계산한 값(가까울수록·빠를수록·많이 부술수록 크다)을 따라 끊김 없이 커졌다 작아진다.
/// 기존 카메라 진동(Cinemachine Impulse)의 지속 진동 하나를 빌려 쓴다.
/// </summary>
public sealed class DestroyerChaseRumble : ISignalSource6D
{
    /// <summary>세기 1일 때 흔들리는 거리(칸).</summary>
    private const float Reach = 0.15f;

    private CinemachineImpulseManager.ImpulseEvent impulse;
    private float strength;

    public float SignalDuration => 0f;
    public bool IsHeld => impulse != null;

    public void GetSignal(float timeSinceSignalStart, out Vector3 pos, out Quaternion rot)
    {
        float t = Time.time, k = strength * Reach;
        pos = new Vector3(k * (Mathf.Sin(t * 71f) * 0.6f + Mathf.Sin(t * 43.7f + 1.3f) * 0.4f), k * (Mathf.Sin(t * 63.1f + 0.7f) * 0.6f + Mathf.Sin(t * 38.3f) * 0.4f), 0f);
        rot = Quaternion.identity;
    }

    /// <summary>shake 0~1.1, listener는 화면이 따라가는 자리.</summary>
    public void Update(float shake, Vector3 listener)
    {
        strength = shake;
        if (impulse == null && FeedbackPlayer.Instance != null)
        {
            impulse = FeedbackPlayer.Instance.BeginHeldShake(1f, listener);
            if (impulse == null) return;
            impulse.PropagationSpeed = float.PositiveInfinity;
            impulse.Envelope.DecayTime = 0f;
            impulse.SignalSource = this;
        }
        if (impulse != null) impulse.Position = listener;
    }

    public void Stop()
    {
        if (impulse == null) return;
        if (FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.EndHeldShake(impulse);
        else impulse.Cancel(CinemachineImpulseManager.Instance.CurrentTime, true);
        impulse = null;
        strength = 0f;
    }
}
