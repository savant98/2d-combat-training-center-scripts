using UnityEngine;

// 빠른 돌아서기 속도 제한. 패턴(추격 등)은 매 Update에 controller.Velocity를 다시 쓰므로 한 번 줄이는 것으로는 막을 수 없다.
// 그래서 리그(SpiderRig)가 들고 있는 한도 상태를 모터 이동(CharacterController2D.FixedUpdate, 순서 0) 직전에 읽어 속도 크기만 자른다.
// - 90° 전: 한도가 물리 스텝마다 제동 한도(PursuerHuntDataSO.turnBrakeLimit) × dt씩 줄어 사실상 멈춘다(뒷걸음 없음).
// - 90° 뒤: 시작 속도 × turnSlowTo. 끝나면 제한 없음. 패턴 안의 속도 상태(추격 조향 속도 등)는 건드리지 않는다.
// - 위치를 직접 바꾸지 않는다. 이동은 그대로 Velocity → RaycastMotor2D 경로다.
[DefaultExecutionOrder(-50)]
[DisallowMultipleComponent]
public sealed class SpiderTurnBrake : MonoBehaviour
{
    [SerializeField] private SpiderRig rig;
    [SerializeField] private EnemyController controller;

    /// <summary>마지막 물리 스텝에 속도를 자른 횟수(검증용 누적값).</summary>
    public int ClampCount { get; private set; }

    private void Awake()
    {
        if (rig == null) rig = GetComponent<SpiderRig>();
        if (controller == null) controller = GetComponent<EnemyController>();
    }

    private void OnEnable() => ClampCount = 0;

    private void FixedUpdate()
    {
        if (rig == null || controller == null || !rig.isActiveAndEnabled) return;
        float limit = rig.AdvanceTurnSpeedLimit(Time.fixedDeltaTime);
        if (float.IsPositiveInfinity(limit) || float.IsNaN(limit)) return;
        Vector2 velocity = controller.Velocity;
        float speed = velocity.magnitude;
        if (speed <= limit) return;
        controller.Velocity = limit > 1e-5f && speed > 1e-6f ? velocity * (limit / speed) : Vector2.zero;
        ClampCount++;
    }
}
