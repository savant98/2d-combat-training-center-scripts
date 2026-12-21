using UnityEngine;

// 총구 정렬·경로 충돌·탄창과 풀 반환은 기존 단발 투사체 경로를 그대로 쓴다.
public sealed class RifleBullet : StarShot
{
    public const float HalfAngle = 20f;
    [SerializeField, Min(.1f)] private float autoAimRange = 12f;
    [SerializeField] private RifleSight sightPrefab;

    [Header("키보드 조준")]
    [SerializeField, Range(15f, 360f), Tooltip("위·아래 입력과 정면 복귀 속도(도/초). 180이면 60도까지 1/3초.")]
    private float keyboardAimSpeed = 180f;
    [SerializeField, Range(0f, 90f), Tooltip("정면에서 위아래로 돌릴 수 있는 조준선 각도. 자동 조준 보정은 이 축에서 좌우 20도까지 적용한다.")]
    private float keyboardAimLimit = 60f;

    [Header("실탄 충돌 효과")]
    [SerializeField] private FeedbackDataSO enemyImpact;
    [SerializeField] private FeedbackDataSO surfaceImpact;

    public float KeyboardAimSpeed => keyboardAimSpeed;
    public float KeyboardAimLimit => keyboardAimLimit;
    public float AutoAimRange => autoAimRange;
    public RifleSight SightPrefab => sightPrefab;

    public override void OnSpawnedFromPool()
    {
        base.OnSpawnedFromPool();
        // 공통 발사체가 이번 발의 콜백을 초기화한 뒤 적중이 확정된 경우에만 불티와 소리를 낸다.
        OnHitEnemy += PlayEnemyImpact;
    }

    private void PlayEnemyImpact(CharacterController2D source, Vector2 point)
    {
        FeedbackPlayer.Instance.PlayExact(enemyImpact, point, Quaternion.Euler(0f, 0f, PlayerController.AimAngle(-velocity)));
    }

    protected override void OnHitSomething()
    {
        // 같은 틱에 벽 앞의 적을 먼저 맞혔다면 지형 불티를 중복으로 내지 않는다.
        CheckMovementHits();
        if (isReturning) return;
        FeedbackPlayer.Instance.PlayExact(surfaceImpact, transform.position, Quaternion.Euler(0f, 0f, 90f));
        ReturnToPool();
    }
}
