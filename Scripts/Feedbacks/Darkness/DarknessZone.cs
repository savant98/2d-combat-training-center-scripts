using UnityEngine;
using UnityEngine.Rendering;

// 이 개체가 켜져 있는 동안 지정한 Volume 프로필의 어둠을 요청한다(2026-12-08 — 예: 구 로비 방 루트, 폐광 던전 무대).
// DarknessController가 켜진 Zone 중 priority가 가장 높은(같으면 나중에 켜진) Zone의 프로필을 실행 중 Global Volume에 걸고
// 그 Zone의 blendTime 동안 weight를 올린다. 꺼지면 내린다. 방 전환 암전 중에 켜지고 꺼지는 것을 전제로 전환은 짧게(0.3~0.5초) 둔다.
// 프로필은 Assets/Data/Darkness(tools/Unity/DarknessProfileSetup.Run)에 있다. 실행 중 Profile을 바꾸면 weight를 내렸다가 바꿔 올린다.
[DisallowMultipleComponent]
public sealed class DarknessZone : MonoBehaviour
{
    [Tooltip("이 Zone이 켜져 있는 동안 쓸 어둠 프로필(DarknessVolume만 넣는다)")]
    [SerializeField] private VolumeProfile profile;
    [Tooltip("여러 Zone이 켜져 있으면 큰 값이 이긴다(같으면 나중에 켜진 Zone)")]
    [SerializeField] private int priority;
    [Tooltip("weight 전환 시간(초, 실제 시간)")]
    [SerializeField, Min(0f)] private float blendTime = 0.4f;

    public VolumeProfile Profile
    {
        get => profile;
        set => profile = value;
    }

    public int Priority
    {
        get => priority;
        set => priority = value;
    }

    public float BlendTime
    {
        get => blendTime;
        set => blendTime = Mathf.Max(0f, value);
    }

    // 같은 priority끼리 나중에 켜진 Zone이 이기게 DarknessController가 켤 때마다 매긴다.
    internal int EnableOrder { get; set; }

    private void OnEnable() => DarknessController.Register(this);

    private void OnDisable() => DarknessController.Unregister(this);
}
