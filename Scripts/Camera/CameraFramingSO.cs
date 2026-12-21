using UnityEngine;

// Player를 따라가는 가상 카메라 공통 프레이밍(PlayerCameraFraming) 수치. 실행 중에는 Resources/Camera/CameraFraming을 읽는다.
[CreateAssetMenu(fileName = "CameraFraming", menuName = "Camera/Camera Framing")]
public sealed class CameraFramingSO : ScriptableObject
{
    private static CameraFramingSO cached;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCache() => cached = null;

    public static CameraFramingSO Default => cached != null ? cached : cached = Resources.Load<CameraFramingSO>("Camera/CameraFraming");

    [Tooltip("끄면 방의 원래 Cinemachine 추적과 렌즈를 그대로 쓴다. Play 중에 켜고 끄며 비교할 수 있다.")]
    public bool framingEnabled = true;
    [Tooltip("일반 방에 저장된 기본 렌즈 크기(직교 반높이). 아래 거리의 기준이기도 하다.")]
    public float referenceOrthographicSize = 7f;
    [Min(.1f), Tooltip("게임플레이와 컷씬의 기본 직교 반높이. 방별 보정값을 더하며 Pioneer 결투는 자체 줌을 쓴다.")]
    public float playerOrthographicSize = 5.8f;

    [Range(0f, .5f), Tooltip("일반 Platform이 발밑 3칸을 채울 때 바닥 아래에 보일 화면 높이 비율. 종전 14칸 중 3칸에 해당한다.")]
    public float floorViewport = 3f / 14f;

    [Header("중앙 추적")]
    [Min(.01f), Tooltip("몸 중심을 가로로 따라가는 시간(초). 이동 방향과 속도가 달라져도 같은 값을 쓴다.")]
    public float smoothTimeX = .055f;
    [Min(.01f), Tooltip("몸 중심을 세로로 따라가는 시간(초). 점프·착지·낙하에 같은 값을 쓴다.")]
    public float smoothTimeY = .075f;
    [Tooltip("한 프레임에 이보다 멀리(칸) 옮겨지면 순간이동으로 보고 바로 맞춘다.")]
    public float snapDistance = 5f;
    [Tooltip("보스 소개·컷씬처럼 Player가 아닌 대상을 비추다 돌아올 때(또는 그 반대) 섞는 시간(초).")]
    public float blendTime = .3f;

    [Header("둘러보기·마우스 조준")]
    [Tooltip("멈춰 서서 ↑를 누르고 있으면 위로 더 보는 거리(칸). 0이면 끔.")]
    public float lookUp = 1f;
    [Tooltip("멈춰 서서 ↓를 누르고 있으면 아래로 더 보는 거리(칸). 0이면 끔.")]
    public float lookDown = 2.5f;
    [Tooltip("둘러보기가 시작되기까지 누르고 있어야 하는 시간(초). 위 조준·상호작용처럼 짧게 누르는 입력에는 움직이지 않는다.")]
    public float lookDelay = .6f;
    [Tooltip("둘러보기가 옮겨 가는 시간(초).")]
    public float lookSmoothTime = .45f;
    [Tooltip("마우스 조준 중 커서 쪽으로 보는 최대 거리(칸). 기본값 0은 몸 중심을 유지한다.")]
    public Vector2 mouseAimLead;

    [Header("사격 중 조준 카메라")]
    [Tooltip("기본 렌즈에서 조준 방향으로 더 보는 최대 거리(가로·세로 칸). 두 값이 0이면 끈다.")]
    public Vector2 fireAimLead = new(3.4f, 2f);
    [Min(0f), Tooltip("조준 방향으로 이동하는 시간(초).")]
    public float fireAimEnter = .26f;
    [Min(0f), Tooltip("사격이 멈춘 뒤 마지막 방향을 유지하는 시간(초).")]
    public float fireAimHold = .12f;
    [Min(0f), Tooltip("조준이 끝나고 몸 중심으로 돌아오는 시간(초).")]
    public float fireAimReturn = .36f;
    [Tooltip("마우스 기본 사격은 커서가 몸 가까이 있을수록 카메라를 덜 이동한다.")]
    public bool scaleFireAimByCursor = true;
}
