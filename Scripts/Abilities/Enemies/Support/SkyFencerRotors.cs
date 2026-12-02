using UnityEngine;

// SkyFencer(스카이 펜서)의 드론 로터(날개) 회전 구동기. Drone 로터처럼 X축으로 눕힌 4엽 날개를 Z축으로 돌리고, 앞·뒤 로터는 서로 반대로 돈다.
// 회전 속도 = 대기 속도 + 이동 속도 × spinPerSpeed + 추진(FencerRig.JetBoost) × spinPerBoost(최대 maxSpin)를 부드럽게 따라간다
// — 날아들기·돌진·백스텝 때 날개가 빨라진다. 로터는 Model 아래에 있어 몸 기울기(드론처럼 진행 방향으로 숙임)를 함께 따른다.
// 표시만 바꾸며 이동·충돌·판정과 무관하다. Animation Clip은 발광만 기록하고 로터 Transform은 이 컴포넌트가 쓴다(Scale은 바꾸지 않는다).
[DefaultExecutionOrder(-40)]
public sealed class SkyFencerRotors : MonoBehaviour
{
    [SerializeField] private EnemyController controller;
    [SerializeField] private FencerRig rig;
    [Tooltip("돌릴 로터 노드입니다. 짝수 번째와 홀수 번째가 반대로 돕니다.")]
    [SerializeField] private Transform[] rotors = new Transform[0];
    [Tooltip("로터 원판을 눕히는 X축 기울기(도)입니다(Drone과 같은 76도 — 옆에서 본 납작한 원판).")]
    [SerializeField] private float tilt = 76f;
    [Tooltip("대기 회전 속도(도/초)입니다.")]
    [SerializeField, Min(0f)] private float idleSpin = 450f;
    [Tooltip("이동 속도(칸/초)당 더하는 회전 속도(도/초)입니다.")]
    [SerializeField, Min(0f)] private float spinPerSpeed = 60f;
    [Tooltip("추진 배율(FencerRig.JetBoost) 1당 더하는 회전 속도(도/초)입니다.")]
    [SerializeField, Min(0f)] private float spinPerBoost = 150f;
    [SerializeField, Min(0f)] private float maxSpin = 1500f;
    [Tooltip("목표 회전 속도를 따라가는 빠르기(1/초)입니다.")]
    [SerializeField, Min(.1f)] private float spinResponse = 6f;

    private float[] angles = new float[0];

    /// <summary>지금 회전 속도(도/초).</summary>
    public float CurrentSpin { get; private set; }
    public int RotorCount => rotors != null ? rotors.Length : 0;
    public float IdleSpin => idleSpin;
    public Transform Rotor(int index) => rotors[index];

    private void Awake()
    {
        if (controller == null) controller = GetComponent<EnemyController>();
        if (rig == null) rig = GetComponent<FencerRig>();
        angles = new float[RotorCount];
        // 개체마다 날개 위상이 달라 여러 마리가 같은 모양으로 돌지 않는다(표시용이라 전역 난수를 쓰지 않는다).
        var random = new System.Random(GetInstanceID());
        for (int i = 0; i < angles.Length; i++) angles[i] = (float)random.NextDouble() * 90f;
    }

    private void OnEnable()
    {
        CurrentSpin = idleSpin;
        Apply();
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        float speed = controller != null ? controller.Velocity.magnitude : 0f;
        float boost = rig != null ? Mathf.Max(0f, rig.JetBoost) : 0f;
        float goal = Mathf.Min(maxSpin, idleSpin + speed * spinPerSpeed + boost * spinPerBoost);
        CurrentSpin = Mathf.Lerp(CurrentSpin, goal, 1f - Mathf.Exp(-spinResponse * dt));
        for (int i = 0; i < angles.Length; i++)
            angles[i] = Mathf.Repeat(angles[i] + CurrentSpin * dt * (i % 2 == 0 ? 1f : -1f), 360f);
        Apply();
    }

    private void Apply()
    {
        if (rotors == null) return;
        if (angles.Length != rotors.Length) angles = new float[rotors.Length];
        for (int i = 0; i < rotors.Length; i++)
            if (rotors[i] != null) rotors[i].localRotation = Quaternion.Euler(tilt, 0f, angles[i]);
    }
}
