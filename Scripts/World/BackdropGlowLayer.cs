using UnityEngine;

/// <summary>
/// 배경 발광 층 표식(폐광 3차 B6). BackdropGlow 재질(가산 + 어둠 보호 패스)을 쓰는 배경 Glow 노드(Default 레이어)에 붙인다.
/// 켜진 수(<see cref="ActiveCount"/>)가 0이면 DarknessPass가 보호 RT를 만들지 않는다 — 배경 발광이 없는 방·어둠은 지금과 같다.
/// </summary>
[DisallowMultipleComponent]
public sealed class BackdropGlowLayer : MonoBehaviour
{
    /// <summary>켜져 있는 배경 발광 층 수.</summary>
    public static int ActiveCount { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCount() => ActiveCount = 0;

    private void OnEnable() => ActiveCount++;

    private void OnDisable() => ActiveCount = Mathf.Max(0, ActiveCount - 1);
}
