using UnityEngine;
using System.Collections;

public class RoomTransitionManager : MonoBehaviour
{
    public static RoomTransitionManager Instance { get; private set; }

    private bool isTransitioning;
    public bool IsTransitioning => isTransitioning;

    private void Awake()
    {
        if (Instance != null)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    public void RequestTransition(RoomTransitionRequest request)
    {
        if (isTransitioning)
            return;

        // 구 로비 훈련을 마치고 Lobby로 가는 요청은 구 로비(광차 귀환)로 바꾼다. 그 밖의 요청은 그대로다(TrainingHome).
        request = TrainingHome.Redirect(request);

        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        var from = RoomManager.Instance != null ? RoomManager.Instance.CurrentRoom : null;
        var to = request.targetRoom;
        bool leavingPractice = from != null && from.roomType == RoomType.SelfTraining && from != to;
        if (player != null && (leavingPractice || (to != null && to.roomType == RoomType.Training)))
            player.ResetCombatState();
        else player?.AbilityManager?.Grab?.Abort();
        StartCoroutine(TransitionRoutine(request));
    }

    private IEnumerator TransitionRoutine(RoomTransitionRequest request)
    {
        isTransitioning = true;

        // Player 입력 차단
        UIManager.Instance.PushGameplayBlock();

        var context = new RoomTransitionContext
        {
            request = request
        };

        // Effect 실행
        if (request.transitionEffect != null)
            yield return request.transitionEffect.Play(context);
        else
            context.SwitchRoom();

        // TrainingRoom 입장 로딩이 남아 있으면 끝날 때까지 입력 차단과 전환 상태를 유지한다.
        yield return context.WaitForLoading();

        // 잠시 대기 -> 후처리
        yield return new WaitForSeconds(0.25f);

        UIManager.Instance.ClearGameplayBlocks();
        isTransitioning = false;

        GameManager.Instance.Player.AbilityManager.InterruptAllAbilities();
    }
}
