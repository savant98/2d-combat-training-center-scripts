using UnityEngine;

[CreateAssetMenu(menuName = "Enemy/Ability Data/Approach Melee")]
[UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "", sourceAssembly: "Assembly-CSharp", sourceClassName: "ApproachMeleeData")]
public class ApproachMeleeDataSO : EnemyAbilityDataSO
{
    [Header("Approach")]
    public float approachSpeed = 18f;
    public float approachOffsetX = 1.2f;
    public float approachDeadZone = 0.05f;
    public float faceDeadZone = 0.05f;

    // 2026-12-21 Supervisor 적 검수(SV-approach): 접근 기술 + 근접 베기. 켜면 준비 단계에서 미끄러지는 대신
    // 그 적의 순간이동 연출(EnemyTeleporter style — Supervisor는 고속 이동)로 다가간다. 연출이 없으면 예전처럼 미끄러진다.
    [Header("Rush Approach")]
    [Tooltip("준비 단계의 접근을 순간이동 연출(고속 이동)로 한다")]
    public bool rushApproach;
    [Tooltip("준비 시작부터 고속 접근을 시작할 때까지(초) - 칼날을 모으는 예고")]
    [Min(0f)] public float rushDelay = 0.12f;
    [Tooltip("목표까지 이보다 가까우면 고속 접근 없이 예전처럼 다가간다(칸)")]
    [Min(0f)] public float rushMinDistance = 0.6f;
    [Tooltip("고속 접근을 쓸 때 준비 단계의 최소 시간(초)")]
    [Min(0f)] public float rushMinWindup = 0.3f;
    [Tooltip("순간이동 연출에 넘길 출발 전 멈춤(초)")]
    [Min(0f)] public float rushDepartPause = 0.03f;
    [Tooltip("순간이동 연출에 넘길 도착 뒤 멈춤(초)")]
    [Min(0f)] public float rushArrivePause = 0.02f;
    [Tooltip("고속 접근이 끝나지 않을 때 준비 단계를 끊는 시간(초, 접근 시작부터)")]
    [Min(0.1f)] public float rushTimeout = 1.2f;
}
