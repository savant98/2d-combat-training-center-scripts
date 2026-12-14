using UnityEngine;

[CreateAssetMenu(menuName = "Player/Ability Data/Jump Data")]
[UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "", sourceAssembly: "Assembly-CSharp", sourceClassName: "PlayerJumpData")]
public class PlayerJumpDataSO : PlayerAbilityDataSO
{
    public const float DefaultMinDoubleJumpHeight = 0.70f;

    [Header("Jump Option")]
    public float jumpForce = 10f;
    public int maxJumpCount = 2;
    public float lowGravity = -15f;
    public float highGravity = -55f;
    [Tooltip("더블 점프(공중 점프) 발동에 필요한 최소 발밑 지면 높이(칸). 이 높이 미만에서는 공중 점프를 소비하지 않고 선입력으로 남겨 착지 직후 지상 점프가 나가게 한다.")]
    [Min(0f)] public float minDoubleJumpHeight = DefaultMinDoubleJumpHeight;

    [Header("Feedback")]
    public FeedbackDataSO startJumpFeedback;
    public FeedbackDataSO extraJumpFeedback;
}
