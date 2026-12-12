using UnityEngine;

[CreateAssetMenu(menuName = "Enemy/Shield Data")]
[UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "", sourceAssembly: "Assembly-CSharp", sourceClassName: "EnemyShieldData")]
public class EnemyShieldDataSO : ScriptableObject
{
    [Header("쉴드 설정")]
    [Tooltip("등장할 때 쉴드를 적용합니다. 끄면 체력이 직접 피해를 받고 경직될 수 있습니다.")]
    public bool useShield = true;
    public float maxShield = 50f;
    public float shieldRegenRate = 5f; // 초당 5씩 회복
    public float regenDelay = 2f; // 피해 후 2초 뒤 회복 시작
    public float breakDuration = 7f; // 브레이크 상태 유지 시간(2026-12-04 사용자 결정: 쉴드를 가진 모든 적 7초)
    public float breakableDuration = 3f; // 브레이크 가능 상태 유지 시간
    public float breakFailedRecoveryValue = 0.3f; // 브레이크 실패 시 쉴드 회복 계수

    [Header("Regen Display")]
    [Tooltip("쉴드 재생 중 머리 위 막대·보스 쉴드 막대를 갱신하는 간격(초)입니다. 칸 막대의 칸 수가 바뀌거나 가득 차면 바로 갱신합니다. 0이면 매 프레임 갱신합니다.")]
    [Min(0f)] public float regenDisplayInterval = 0.1f;

    [Header("Feedbacks")]
    public FeedbackDataSO breakFeedback;
    public FeedbackDataSO shieldBreakFeedback;
    public FeedbackDataSO shieldRegenFeedback;

    [Header("Animation")]
    public string breakAnimTrigger;
}
