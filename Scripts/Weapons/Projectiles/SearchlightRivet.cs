using UnityEngine;

// 탐조 드론 리벳탄(2026-12-19 광산 새 적). Drone 탄(DroneEnemyBullet)의 충돌·피해·최대 거리·반격 반사를 그대로 쓰고,
// 날아가는 방향만 쏜 적이 정한다(탐조등이 비추는 방향 — Aim). 달아오른 리벳 그림(visual)은 날아가는 방향으로 돌린다.
// 2026-12-19 2차 검수: '총알만 더 잘 보이게' → Drone 탄보다 큰 빛 몸(붉은 테두리 + 노란 심 + 빛무리)과 굵은 Trail.
public class SearchlightRivet : DroneEnemyBullet
{
    [Tooltip("날아가는 방향으로 돌리는 리벳 그림(앞 = +x)입니다.")]
    [SerializeField] private Transform visual;

    public Vector2 Direction { get; private set; }

    public override void OnSpawnedFromPool()
    {
        base.OnSpawnedFromPool();
        Direction = Vector2.right;
        if (visual != null) visual.localRotation = Quaternion.identity;
    }

    /// <summary>Initialize 뒤에 부른다. 속력은 그대로 두고 방향만 바꾼다.</summary>
    public void Aim(Vector2 direction)
    {
        if (direction.sqrMagnitude < 1e-6f) return;
        Direction = direction.normalized;
        velocity = Direction * Mathf.Max(speed, velocity.magnitude);
        Face(Direction);
    }

    // 반격으로 튕겨 나가는 등 속도가 바뀌어도 그림이 날아가는 방향을 본다.
    protected override void FixedUpdate()
    {
        base.FixedUpdate();
        if (isReturning || velocity.sqrMagnitude < 1e-4f) return;
        Vector2 now = velocity.normalized;
        if (Vector2.Dot(now, Direction) < .9999f)
        {
            Direction = now;
            Face(now);
        }
    }

    private void Face(Vector2 direction)
    {
        if (visual != null) visual.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
    }
}
