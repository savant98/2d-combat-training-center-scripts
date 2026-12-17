using UnityEngine;

// 집광 드론(FocusDrone) 표시 자세(2026-12-17 광학병기훈련 새 적 — Bomber 자리). 물리 위치·판정은 바꾸지 않는다.
// - 로터: 옆에서 본 원판처럼 세로축(Y)으로 돌려 폭이 넓어졌다 좁아진다. 두 로터는 위상을 어긋나게 돈다.
//   교차 사격 준비 중에는 패턴(FocusDroneCrossFireAbility)이 SpinBoost를 올려 더 빨리 돈다.
// - 떠 있음: 몸통(Body)을 위아래로만 천천히 흔든다(좌우 위치는 경직 Clip이, Z 회전은 EnemyFlightTilt가 쓴다).
//   교차 사격 준비 중에는 BobScale을 낮춰 흔들림을 줄인다(조준이 단단해 보이게).
// Animator(재질 밝기·경직)보다 뒤에 쓴다. Scale 변형은 하지 않는다.
[DefaultExecutionOrder(250)]
public class FocusDroneRig : MonoBehaviour
{
    [SerializeField] private Transform body;
    [SerializeField] private Transform[] rotors;
    [Tooltip("로터 회전 속도(도/초)입니다.")]
    [SerializeField, Min(0f)] private float rotorSpeed = 1260f;
    [Tooltip("로터마다 더하는 위상(도)입니다.")]
    [SerializeField] private float rotorPhaseStep = 57f;
    [Tooltip("떠 있는 흔들림 높이(칸)입니다.")]
    [SerializeField, Min(0f)] private float bobAmplitude = .035f;
    [Tooltip("떠 있는 흔들림 빈도(Hz)입니다.")]
    [SerializeField, Min(0f)] private float bobFrequency = 1.3f;
    [Tooltip("BobScale이 목표값을 따라가는 속도(1/초)입니다.")]
    [SerializeField, Min(0f)] private float bobScaleResponse = 4f;

    private float spin;
    private float bobPhase;
    private float bobScale = 1f;

    // 패턴이 정하는 로터 회전 배율(1 = 평소)과 떠 있는 흔들림 배율(1 = 평소, 0 = 멈춤).
    public float SpinBoost { get; set; } = 1f;
    public float BobScale { get; set; } = 1f;
    // 검증용
    public float RotorAngle => spin;
    public float Bob { get; private set; }

    private void OnEnable() => ResetPose();
    private void OnDisable() => ResetPose();

    public void ResetPose()
    {
        SpinBoost = 1f;
        BobScale = 1f;
        bobScale = 1f;
        spin = 0f;
        bobPhase = 0f;
        Bob = 0f;
        Apply();
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        spin = Mathf.Repeat(spin + rotorSpeed * Mathf.Max(0f, SpinBoost) * dt, 360f);
        bobScale = Mathf.MoveTowards(bobScale, Mathf.Clamp01(BobScale), bobScaleResponse * dt);
        bobPhase = Mathf.Repeat(bobPhase + bobFrequency * dt, 1f);
        Bob = Mathf.Sin(bobPhase * 2f * Mathf.PI) * bobAmplitude * bobScale;
        Apply();
    }

    private void Apply()
    {
        if (rotors != null)
            for (int i = 0; i < rotors.Length; i++)
                if (rotors[i] != null) rotors[i].localRotation = Quaternion.Euler(0f, spin + i * rotorPhaseStep, 0f);
        if (body != null)
        {
            Vector3 p = body.localPosition;
            p.y = Bob;
            body.localPosition = p;
        }
    }
}
