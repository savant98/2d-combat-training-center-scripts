using UnityEngine;

[CreateAssetMenu(menuName = "Enemy/Ability Data/Forward Dash Data")]
[UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "", sourceAssembly: "Assembly-CSharp", sourceClassName: "ForwardDashData")]
public class ForwardDashDataSO : EnemyAbilityDataSO
{
    [Header("ForwardDash Settings")]
    public float dashDistance = 5f;  // 총 이동 거리
    public float dashDuration = 0.5f; // 대략적인 수행 시간
    public AnimationCurve speedCurve = AnimationCurve.EaseInOut(0, 1, 1, 0);

    [Header("Additional Feedback")]
    public FeedbackDataSO sparkFeedback;
    public float sparkInterval = 0.1f;
    // 켜면 불꽃을 실행 지점 바로 아래 바닥 표면(위아래 sparkGroundProbe 안, 통과 발판 포함)에 붙인다.
    // 떠서 도는 적의 칼날 끝이 바닥보다 조금 높거나 바닥 속에 들어가도 불꽃이 바닥에서 튄다. 그 안에 바닥이 없으면 불꽃을 내지 않는다.
    // 이때 불꽃 Feedback의 offset.y는 바닥 위 높이로 쓴다.
    public bool sparkSnapToGround;
    [Min(0.05f)] public float sparkGroundProbe = 0.6f;

    [Header("Preview (Optional)")]
    public LaserPreviewLine prevLinePrefab;
    public float prevLineWidth = 0.2f;
    public float prevLineLength = 10f; // dashDistance 대신 따로 써도 좋음
    public Color prevLineColor = Color.red;
    public LayerMask prevLineBlockMask;
}
