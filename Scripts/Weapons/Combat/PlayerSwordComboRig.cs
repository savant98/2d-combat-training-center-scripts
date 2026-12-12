using UnityEngine;

/// <summary>
/// Player.prefab 안의 칼 일반 공격 전용 리깅(SwordComboRig)을 관리한다.
/// - 주검·부검 3D 칼(WeaponModel/SwordComboRig), 2.5D 궤적(Model/SwordComboArcs: 칼마다 몸 뒤 반쪽·앞 반쪽), 전용 판정(Model/SwordComboHitboxes),
///   5타 돌진 베기가 지나간 길의 빛줄기 3줄(Model/SwordComboDashTrail)을 묶는다.
/// - 기어 1번 기술(SwordDash)·피니셔가 쓰는 기존 WeaponModel/SwordRig와 분리되어 공존한다. 대기 모형(검집 + 손잡이)은 기존 SwordModel을 그대로 쓴다.
/// - 칼은 칼끝이 깊이 쪽(Model z > 0.05)이면 몸 뒤에, 아니면 몸 앞에 그린다(해머 리깅과 같은 기준).
/// </summary>
public sealed class PlayerSwordComboRig : MonoBehaviour, IWeaponComboVisualRig, IWeaponDashVisualRig
{
    private const float BehindDepth = 0.05f;

    [SerializeField] private string rigId = "SwordComboRig";
    [SerializeField] private Transform actorTransform;
    [SerializeField] private GameObject comboRoot;
    [SerializeField] private GameObject legacyIdleModel;
    [SerializeField] private MeshRenderer mainBlade;
    [SerializeField] private MeshRenderer offBlade;
    [Tooltip("손잡이 끝에서 칼끝까지 길이(칼 배율 1 기준, 칸).")]
    [SerializeField] private float tipLength = 1.34f;
    [SerializeField] private int frontOrder = 3;
    [SerializeField] private int behindOrder = -1;
    [SerializeField] private SpriteRenderer[] arcRenderers;
    [SerializeField] private Transform coreTransform;
    [SerializeField] private Collider2D bodyCollider;
    [SerializeField] private MeleeHitbox[] hitboxes;

    [Header("Dash Trail")]
    [Tooltip("지나간 길 빛줄기(흰 심·위 분홍·아래 청록). 위치·크기는 이 리깅이 월드 좌표로 맞춘다.")]
    [SerializeField] private SpriteRenderer[] dashBeams;
    [Tooltip("빛줄기마다 (Player 위치 기준 높이, 반두께, 시작점 뒤로 늘리는 거리).")]
    [SerializeField] private Vector3[] dashBeamLayout;
    [Tooltip("머리가 Player 몸 가운데보다 이만큼 뒤에 머문다(칸).")]
    [SerializeField] private float dashBeamHeadLag = 0.12f;
    [Tooltip("돌진이 끝난 뒤 빛줄기가 사라지는 시간(초).")]
    [SerializeField] private float dashBeamFade = 0.42f;

    private bool trailActive;
    private Vector2 trailStart;
    private float trailHead;
    private int trailFacing = 1;
    private float trailFadeTime;

    public string RigId => rigId;
    public int HitboxCount => hitboxes != null ? hitboxes.Length : 0;

    private void Awake()
    {
        if (actorTransform == null)
        {
            var pc = GetComponentInParent<PlayerController>();
            actorTransform = pc != null ? pc.transform : transform.root;
        }
        ResetVisuals();
    }

    public MeleeHitbox GetHitbox(int index)
    {
        if (hitboxes == null || index < 0 || index >= hitboxes.Length) return null;
        return hitboxes[index];
    }

    public void PrepareForAnimatorRebind()
    {
        // Override Clip을 바꿀 때 Animator가 그 순간 값을 기본값으로 잡으므로, 공격 리깅은 끈 상태·대기 모형은 켠 상태로 바인딩되게 한다.
        SetAttackRigVisible(false);
        if (legacyIdleModel != null && !legacyIdleModel.activeSelf)
            legacyIdleModel.SetActive(true);
    }

    public void SetAttackRigVisible(bool visible)
    {
        if (comboRoot != null && comboRoot.activeSelf != visible)
            comboRoot.SetActive(visible);
        if (!visible && arcRenderers != null)
        {
            for (int i = 0; i < arcRenderers.Length; i++)
                if (arcRenderers[i] != null) arcRenderers[i].enabled = false;
        }
    }

    public void UpdateDepthSorting(bool behindBodyEligible)
    {
        SortBlade(mainBlade, behindBodyEligible);
        SortBlade(offBlade, behindBodyEligible);
    }

    private void SortBlade(MeshRenderer blade, bool behindBodyEligible)
    {
        if (blade == null) return;
        bool behind = false;
        if (behindBodyEligible)
        {
            Transform bt = blade.transform;
            Vector3 tipLocal = bt.localPosition + bt.localRotation * (Vector3.up * (tipLength * bt.localScale.y));
            behind = tipLocal.z > BehindDepth;
        }
        int order = behind ? behindOrder : frontOrder;
        if (blade.sortingOrder != order) blade.sortingOrder = order;
    }

    public void UpdateRecallTether(bool visible, float executeElapsed) { }

    public void DisableAllHitboxes()
    {
        if (hitboxes == null) return;
        for (int i = 0; i < hitboxes.Length; i++)
        {
            if (hitboxes[i] == null) continue;
            hitboxes[i].DisableHitbox();
            hitboxes[i].gameObject.SetActive(false);
        }
    }

    public void ResetVisuals()
    {
        DisableAllHitboxes();
        SetAttackRigVisible(false);
        if (mainBlade != null) mainBlade.sortingOrder = frontOrder;
        if (offBlade != null) offBlade.sortingOrder = frontOrder;
        HideDashTrail();
    }

    public Vector3 GetAnchorWorldPosition(AttackVfxAnchor anchor, int facing, Vector2 localOffset)
    {
        Vector3 off = new Vector3(localOffset.x * (facing >= 0 ? 1 : -1), localOffset.y, 0f);
        Vector3 actorPos = actorTransform != null ? actorTransform.position : transform.root.position;
        switch (anchor)
        {
            case AttackVfxAnchor.Feet:
                if (bodyCollider != null && bodyCollider.enabled)
                    return new Vector3(bodyCollider.bounds.center.x, bodyCollider.bounds.min.y, 0f) + off;
                return actorPos + new Vector3(0f, -0.752f, 0f) + off;
            case AttackVfxAnchor.Core:
                return (coreTransform != null ? coreTransform.position : actorPos) + off;
            case AttackVfxAnchor.SpinPivot:
                // 칼에는 회전축이 없으므로 주검 칼끝을 기준점으로 쓴다(휘두름 중 칼끝 불티).
                if (mainBlade != null && mainBlade.gameObject.activeInHierarchy)
                {
                    Transform bt = mainBlade.transform;
                    Vector3 tip = bt.TransformPoint(Vector3.up * tipLength);
                    return new Vector3(tip.x, tip.y, 0f) + off;
                }
                return actorPos + off;
            default:
                return actorPos + off;
        }
    }

    // ==================== 5타 돌진 빛줄기 ====================
    public void UpdateDashTrail(Vector2 start, Vector2 current, int facing, bool running)
    {
        if (dashBeams == null || dashBeams.Length == 0) return;
        int dir = facing >= 0 ? 1 : -1;
        if (!trailActive || trailStart != start || trailFacing != dir)
        {
            trailActive = true;
            trailStart = start;
            trailFacing = dir;
            trailHead = 0f;
            trailFadeTime = -1f;
        }
        // 머리는 몸 가운데보다 조금 뒤를 따라가고, 지나온 것보다 줄어들지 않는다.
        float travelled = (current.x - start.x) * dir - dashBeamHeadLag;
        trailHead = Mathf.Max(trailHead, travelled);
        // 돌진이 끝난(도착·막힘) 순간부터 사라지기 시작한다.
        if (!running && trailFadeTime < 0f) trailFadeTime = Time.time;
    }

    private void LateUpdate()
    {
        if (!trailActive) return;
        float u = trailFadeTime < 0f ? 0f : Mathf.Clamp01((Time.time - trailFadeTime) / Mathf.Max(0.01f, dashBeamFade));
        if (u >= 1f)
        {
            HideDashTrail();
            return;
        }
        float alpha = Mathf.Pow(1f - u, 1.3f);
        float thin = Mathf.Lerp(1f, 0.35f, u);
        for (int i = 0; i < dashBeams.Length; i++)
        {
            SpriteRenderer sr = dashBeams[i];
            if (sr == null) continue;
            Vector3 layout = dashBeamLayout != null && i < dashBeamLayout.Length ? dashBeamLayout[i] : new Vector3(0f, 0.05f, 0.1f);
            float x0 = trailStart.x - trailFacing * layout.z;
            float x1 = trailStart.x + trailFacing * Mathf.Max(trailHead, 0.05f);
            float length = Mathf.Abs(x1 - x0);
            float height = Mathf.Max(0.005f, layout.y * thin * 2f);

            Transform t = sr.transform;
            t.position = new Vector3((x0 + x1) * 0.5f, trailStart.y + layout.x, t.position.z);
            t.rotation = Quaternion.identity;
            Vector3 parentScale = t.parent != null ? t.parent.lossyScale : Vector3.one;
            float px = Mathf.Abs(parentScale.x) > 1e-4f ? parentScale.x : 1f;
            float py = Mathf.Abs(parentScale.y) > 1e-4f ? parentScale.y : 1f;
            Vector2 spriteSize = sr.sprite != null ? (Vector2)sr.sprite.bounds.size : Vector2.one;
            t.localScale = new Vector3(length / Mathf.Max(spriteSize.x, 1e-4f) / px, height / Mathf.Max(spriteSize.y, 1e-4f) / py, 1f);
            sr.flipX = trailFacing < 0;   // 머리(+x 쪽)가 돌진 방향에 오게 한다
            Color c = sr.color;
            c.a = alpha;
            sr.color = c;
            if (!sr.enabled) sr.enabled = true;
        }
    }

    private void HideDashTrail()
    {
        trailActive = false;
        trailFadeTime = -1f;
        if (dashBeams == null) return;
        for (int i = 0; i < dashBeams.Length; i++)
            if (dashBeams[i] != null) dashBeams[i].enabled = false;
    }
}
