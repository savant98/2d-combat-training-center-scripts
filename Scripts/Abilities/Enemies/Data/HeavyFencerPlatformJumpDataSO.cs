using UnityEngine;

[CreateAssetMenu(menuName = "Enemy/Ability Data/Heavy Fencer Platform Jump")]
public sealed class HeavyFencerPlatformJumpDataSO : EnemyAbilityDataSO
{
    [Header("Landing")]
    [Tooltip("출발 발밑과 Player가 딛고 있는 발판의 높이 차이입니다(칸).")]
    [Min(.1f)] public float minHeightDifference = .75f;
    [Min(0f)] public float maxRise = 5f;
    [Min(0f)] public float maxDrop = 6f;
    [Tooltip("도약의 최대 가로 거리와 공중 가로 속도입니다.")]
    [Min(.1f)] public float maxDistance = 12f;
    [Min(.1f)] public float horizontalSpeed = 17f;
    [Tooltip("높은 쪽 발판 위로 발이 더 뜨는 높이와, 가능한 경우 Player 앞에서 멈추는 거리입니다.")]
    [Min(.1f)] public float apexClearance = 1.6f;
    [Min(0f)] public float landingOffset = 2.75f;

    [Header("Jump Poses")]
    [Tooltip("코어를 낮추고 칼을 몸 쪽에 당긴 도약 준비 자세입니다.")]
    public HeavyFencerPose crouchPose = new(22f, 4f, .71f, -18f, 8f, 0f, new Vector2(-.13f, -.46f), 8f);
    [Tooltip("이륙할 때 팔과 몸을 펴고 칼을 뒤로 둔 자세입니다.")]
    public HeavyFencerPose takeoffPose = new(4f, 36f, .92f, -30f, 12f, 0f, new Vector2(.12f, .38f), 13f);
    [Tooltip("낙하 중 착지를 대비해 고쳐 잡는 자세입니다.")]
    public HeavyFencerPose bracePose = new(28f, 20f, .79f, -6f, 10f, 0f, new Vector2(.08f, .01f), -7f);
    [Tooltip("착지할 때 코어·어깨를 내려 충격을 받는 자세와 그 자세에 닿기까지 걸리는 시간(초)입니다.")]
    public HeavyFencerPose landingPose = new(18f, 5f, .76f, 8f, 8f, 0f, new Vector2(.13f, -.57f), -15f);
    [Min(.02f)] public float landingCompressionTime = .095f;
}
