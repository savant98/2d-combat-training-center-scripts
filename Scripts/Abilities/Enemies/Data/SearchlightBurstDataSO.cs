using UnityEngine;

// 탐조 드론(SearchlightDrone) 탐조등·포착 연사(2026-12-19 광산 새 적 — Drone 자리).
// 탐조등이 Player를 비춰 포착한 동안에만 쏘는 대신, 한 번의 사격(리벳 연사)과 다음 사격 사이 간격이 Drone보다 짧다.
// 탄·사거리·사격선·반동은 Drone 사격(FlyingShootDataSO)과 같은 칸을 쓰고, 탐조등 값은 아래 칸을 쓴다(SearchlightDroneRig가 읽는다).
[CreateAssetMenu(menuName = "Enemy/Ability Data/Searchlight Burst")]
public class SearchlightBurstDataSO : FlyingShootDataSO
{
    [Header("Searchlight")]
    [Tooltip("탐조등 빛이 닿는 거리(칸)입니다. 렌즈에서 이 거리 안이고 빛 각도 안이며 지형에 가리지 않아야 비춥니다.")]
    [Min(1f)] public float beamRange = 7f;
    [Tooltip("빛의 반각(도)입니다. 렌즈 정면에서 이 각도 안이면 비춥니다(보이는 넓은 빛과 같다).")]
    [Range(2f, 30f)] public float beamHalfAngle = 9f;
    [Tooltip("이 시간(초) 동안 이어서 비추면 포착합니다. 포착한 동안에만 쏩니다.")]
    [Min(0f)] public float lockTime = .3f;
    [Tooltip("포착 뒤 이 시간(초) 동안 이어서 비추지 못하면 놓치고 다시 훑습니다.")]
    [Min(0f)] public float loseTime = .6f;
    [Tooltip("Player가 이 거리(칸) 안에 있으면 Player 쪽을 중심으로 훑습니다. 밖이면 쉬는 각도 둘레를 훑습니다.")]
    [Min(0f)] public float searchRange = 11f;
    [Tooltip("훑는 반폭(도)입니다.")]
    [Range(0f, 60f)] public float sweepHalfAngle = 25f;
    [Tooltip("훑는 속도(도/초)입니다.")]
    [Min(1f)] public float sweepSpeed = 40f;
    [Tooltip("포착한 동안 Player를 따라가는 속도(도/초)입니다. Player가 이보다 빨리 돌아 나가면 빛에서 벗어납니다.")]
    [Min(1f)] public float trackSpeed = 70f;
    [Tooltip("몸이 방향을 바꿀 때 탐조등이 아래를 지나 새 앞쪽으로 넘어가는 최고 속도(도/초)입니다. 끝 30도에서 훑는 속도로 줄어듭니다. 포착 중에는 trackSpeed를 씁니다.")]
    [Min(1f)] public float turnSpeed = 180f;
    [Tooltip("Player가 없을 때 훑는 가운데 각도(도, 앞 = 0, 아래가 -)입니다. 방향을 바꾸면 아래를 지나 새 앞쪽의 이 각도로 넘어갑니다.")]
    [Range(-90f, 20f)] public float restAngle = -30f;
    [Tooltip("탐조등이 돌 수 있는 범위(도, 앞 = 0)입니다. 몸통 아래 짐벌이라 위로는 조금만 듭니다. 방향 전환 중에는 아래를 지나 잠시 뒤쪽까지 갑니다.")]
    public Vector2 aimLimits = new(-88f, 18f);
    [Tooltip("빛이 지형에 가리는지(사격선) 다시 확인하는 간격(초)입니다. 0이면 매 프레임 확인합니다.")]
    [Min(0f)] public float beamCheckInterval = .05f;

    [Header("Burst")]
    [Tooltip("쏠 때마다 탐조등·총이 뒤로 밀리는 거리(칸)입니다(표시만).")]
    [Min(0f)] public float headKick = .05f;
    [Tooltip("한 발마다 총구에서 재생합니다(발사음·불티). 연사 시작 한 번은 executeFeedback입니다.")]
    public FeedbackDataSO shotFeedback;
}
