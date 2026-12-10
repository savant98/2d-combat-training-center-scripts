using System;
using UnityEngine;

// 추적자(Pursuer) 본체: 던전 추적 감독(DungeonManager.Chase)이 루트에서 찾는 계약(IDungeonPursuer)을 구현하고,
// 광폭 단계·자세(Pose)·잡기 알림·등장 방향을 맡는다.
// - 파괴되지 않는다: 체력·경직은 HitBox의 PursuerHealth, 이동·잡기는 패턴(PursuerHuntAbility·PursuerLungeAbility 등)이 맡는다.
// - 외형(몸 자세·다리·톱날·발광 MaterialPropertyBlock)은 거미 리그(SpiderRig)가 전부 맡는다. 여기서는 Pose와 광폭 혼합값(BerserkBlend)만 내고,
//   리그가 Pose를 기본 Stance로 대응시킨다(Windup → Prep, Dash → Tuck, 그 밖 → Walk).
// - 광폭: 단계(운반 중인 샘플 수)는 감독이 정하고, 속도·준비 시간·쿨타임·피해는 패턴 데이터가 단계를 읽어 정한다.
// - 등장: OnEmerge에서 리그를 방 안쪽 방향으로 즉시 놓는다(rig.Snap). 리그가 없으면 방향만 바꾼다.
// - 풀로 돌아가면(OnDisable) 붙잡힘 알림 구독을 비운다. 감독은 생성할 때마다 다시 구독하고 SetBerserk·OnEmerge를 부른다.
[DisallowMultipleComponent]
public sealed class PursuerUnit : MonoBehaviour, IDungeonPursuer
{
    public enum Pose { Hunt, Windup, Dash, Retreat }

    [Header("Links")]
    [SerializeField] private EnemyController controller;
    [SerializeField] private PursuerHealth health;
    [Tooltip("거미 리그(외형·방향 전환). 비어 있으면 같은 루트에서 찾는다.")]
    [SerializeField] private SpiderRig rig;
    [Tooltip("평상 ↔ 광폭 혼합값이 바뀌는 시간(초)입니다.")]
    [SerializeField, Min(.01f)] private float colorBlendTime = .35f;

    private float berserkBlend;
    private int berserkLevel;
    private Pose pose = Pose.Hunt;
    private float emergeTime = float.NegativeInfinity;
    private Vector2 emergeDirection;

    public event Action<IDungeonPursuer> CaughtPlayer;

    public Transform Root => transform;
    public int BerserkLevel => berserkLevel;
    public bool IsStaggered => health != null && health.IsStaggered;
    public PursuerHealth Health => health;
    public SpiderRig Rig => rig;

    // 검증용
    public Pose CurrentPose => pose;
    public float BerserkBlend => berserkBlend;
    public int CatchEvents { get; private set; }
    public Vector2 EmergeDirection => emergeDirection;

    private void Awake()
    {
        if (controller == null) controller = GetComponent<EnemyController>();
        if (health == null) health = GetComponentInChildren<PursuerHealth>(true);
        if (rig == null) rig = GetComponent<SpiderRig>();
    }

    private void OnEnable()
    {
        // 풀에서 다시 나올 때는 평상 상태로 시작한다. 감독이 생성 직후 SetBerserk로 현재 단계를 다시 알려 준다.
        berserkLevel = 0;
        berserkBlend = 0f;
        pose = Pose.Hunt;
        emergeTime = float.NegativeInfinity;
        emergeDirection = Vector2.zero;
        CatchEvents = 0;
    }

    private void OnDisable()
    {
        CaughtPlayer = null;
        emergeTime = float.NegativeInfinity;
        if (health != null) health.ClearStagger(false);
    }

    public void SetBerserk(int level)
    {
        level = Mathf.Max(0, level);
        if (level == berserkLevel) return;
        berserkLevel = level;
    }

    public void OnEmerge(Vector2 inward)
    {
        emergeDirection = inward.sqrMagnitude > 1e-6f ? inward.normalized : Vector2.zero;
        emergeTime = Time.time;
        int facing = Mathf.Abs(emergeDirection.x) > .01f
            ? (emergeDirection.x > 0f ? 1 : -1)
            : (controller != null ? (controller.Facing >= 0 ? 1 : -1) : 1);
        if (rig != null) rig.Snap(facing);
        else if (controller != null && controller.Facing != facing) controller.FacingUpdate(facing);
    }

    /// <summary>출입구에서 나온 직후 duration초 동안 true와 방 안쪽 방향을 준다(추격 패턴이 그동안 곧게 나온다).</summary>
    public bool IsEmerging(float duration, out Vector2 direction)
    {
        direction = emergeDirection;
        return emergeDirection != Vector2.zero && Time.time - emergeTime < duration;
    }

    public void SetPose(Pose next) => pose = next;

    /// <summary>잡기 돌진이 Player에게 실제로 피해를 준 순간 부른다(감독의 HUD 알림·소리).</summary>
    public void NotifyCaught()
    {
        CatchEvents++;
        var handler = CaughtPlayer;
        if (handler == null) return;
        try { handler(this); }
        catch (Exception e) { Debug.LogException(e, this); }
    }

    private void LateUpdate()
    {
        berserkBlend = Mathf.MoveTowards(berserkBlend, berserkLevel > 0 ? 1f : 0f, Time.deltaTime / colorBlendTime);
    }
}
