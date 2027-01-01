using UnityEngine;
using System.Collections;

[CreateAssetMenu(menuName = "Room/Transition/PlayerDeath")]
[UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "", sourceAssembly: "Assembly-CSharp", sourceClassName: "PlayerDeathTransition")]
public class PlayerDeathTransitionSO : RoomTransitionEffectSO
{
    [Header("PlayerDeathSettings")]
    [SerializeField] private float windupDeathTime = 1.5f;
    [SerializeField] private float deathEffectTime = 0.3f;

    [Header("Feedbacks")]
    [SerializeField] private FeedbackDataSO crossHairFeedback;
    [SerializeField] private FeedbackDataSO deathFeedback;
    [SerializeField, Tooltip("조준 Clip의 DestroyStart와 같은 피드백. 부활 시 준비음을 중단하고 되감는 데 사용한다.")]
    private FeedbackDataSO windupStartFeedback;

    internal PlayerRevivePresentation CreateRevival(PlayerController player)
        => PlayerRevivePresentation.Create(player, crossHairFeedback, windupStartFeedback, windupDeathTime);

    internal FeedbackDataSO Burst => deathFeedback;

    public override IEnumerator Play(RoomTransitionContext context)
    {
        FeedbackPlayer.Instance.Play(crossHairFeedback, GameManager.Instance.Player.transform);
        Time.timeScale = 0f;

        yield return new WaitForSecondsRealtime(windupDeathTime);

        Time.timeScale = 1f;
        GameManager.Instance.Player.animator.SetBool(changePlayerAnim, true);
        FeedbackPlayer.Instance.Play(deathFeedback, GameManager.Instance.Player.transform);

        yield return new WaitForSeconds(deathEffectTime);
        
        UIManager.Instance.StartWireframeEffect(3f, Color.red, 2f);
    }
}
