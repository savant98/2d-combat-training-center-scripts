using UnityEngine;

/// <summary>추격 규칙값 에셋. 실행 중에 고친 값도 바로 반영된다(몸 마디 수는 다시 들어올 때).</summary>
[CreateAssetMenu(menuName = "Training/Destroyer Chase Rules", fileName = "DestroyerChaseRules")]
public sealed class DestroyerChaseRulesSO : ScriptableObject
{
    [Tooltip("시험용: 이 되돌아올 자리에서 시작한다(0 = 처음부터, 포효 등장 포함).")]
    [Min(0)] public int startCheckpoint;
    [Tooltip("시험용: 잡히거나 맞아도 되돌아가지 않는다.")]
    public bool ignoreCatch;
    public DestroyerChaseRules rules = new DestroyerChaseRules();
}
