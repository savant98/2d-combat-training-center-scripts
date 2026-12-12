using UnityEngine;

/// <summary>
/// 돌진하며 지나간 길 전체를 덮는 근접 판정(칼 5타 '돌진 베기 3연타' 등).
/// - 공격 실행기(WeaponComboAttackRunner)가 돌진 시작점과 현재 위치로 SetPath를 불러 BoxCollider2D를 길 상자로 맞춘다.
/// - 맞은 적은 돌진을 시작한 자리를 기준으로 밀린다. 지나간 뒤 Player 위치를 기준으로 하면 적이 Player 쪽(뒤)으로 끌려오기 때문이다
///   (기어 1번 기술 SwordDashSlash와 같은 기준).
/// 판정·피해·적중 피드백은 MeleeHitbox 그대로 쓴다(열 때마다 맞은 대상 목록을 비우므로 다시 열면 같은 적이 또 맞는다).
/// </summary>
[RequireComponent(typeof(BoxCollider2D))]
public sealed class PathMeleeHitbox : MeleeHitbox
{
    private BoxCollider2D box;
    private bool hasPath;
    private Vector2 pathOrigin;
    private int pathFacing = 1;

    protected override void Awake()
    {
        base.Awake();
        box = GetComponent<BoxCollider2D>();
    }

    public bool HasPath => hasPath;
    public Bounds PathBounds => box != null ? box.bounds : default;

    /// <summary>
    /// 지나온 길 상자를 정한다. start = 돌진 시작 위치, current = 현재 위치(월드), facing = 돌진 방향,
    /// back·front = 시작점 뒤·현재 위치 앞으로 늘리는 거리, centerY·halfHeight = Player 위치 기준 가운데 높이와 반높이.
    /// </summary>
    public void SetPath(Vector2 start, Vector2 current, int facing, float back, float front, float centerY, float halfHeight)
    {
        if (box == null) box = GetComponent<BoxCollider2D>();
        pathFacing = facing >= 0 ? 1 : -1;
        pathOrigin = start;
        hasPath = true;

        float near = start.x - pathFacing * Mathf.Max(0f, back);
        float far = current.x + pathFacing * Mathf.Max(0f, front);
        float minX = Mathf.Min(near, far), maxX = Mathf.Max(near, far);
        // 돌진 뒤 낙하·발판 높이 차이로 시작점과 현재 높이가 다르면 둘 다 덮는다.
        float lowY = Mathf.Min(start.y, current.y) + centerY - Mathf.Max(0.05f, halfHeight);
        float highY = Mathf.Max(start.y, current.y) + centerY + Mathf.Max(0.05f, halfHeight);

        transform.position = new Vector3((minX + maxX) * 0.5f, (lowY + highY) * 0.5f, transform.position.z);
        Vector3 lossy = transform.lossyScale;
        float sx = Mathf.Max(Mathf.Abs(lossy.x), 1e-4f), sy = Mathf.Max(Mathf.Abs(lossy.y), 1e-4f);
        if (box != null)
        {
            box.offset = Vector2.zero;
            box.size = new Vector2(Mathf.Max(0.05f, maxX - minX) / sx, Mathf.Max(0.05f, highY - lowY) / sy);
        }
        Physics2D.SyncTransforms();
    }

    public void ClearPath() => hasPath = false;

    public override void Initialize(CharacterController2D owner, WeaponBaseSO.DamageInfo damageInfo, int count = 0)
    {
        base.Initialize(owner, damageInfo, count);
        // 기본 판정은 Player 현재 위치를 넉백 기준으로 둔다. 길 판정은 돌진 시작점 기준으로 바꿔 적을 돌진 방향(앞)으로 민다.
        if (hasPath && owner != null && ownerFaction == Faction.Player)
        {
            this.damageInfo.knockbackOrigin = pathOrigin;
            this.damageInfo.knockbackFacing = pathFacing;
        }
    }
}
