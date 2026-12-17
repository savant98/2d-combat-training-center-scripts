using UnityEngine;

/// <summary>
/// Player.prefab 안의 칼 일반 공격 전용 리깅(SwordComboRig)을 관리한다.
/// - 주검·부검 3D 칼(WeaponModel/SwordComboRig), 2.5D 궤적(Model/SwordComboArcs: 칼마다 몸 뒤 반쪽·앞 반쪽), 전용 판정(Model/SwordComboHitboxes),
///   5타 돌진 베기가 지나간 길의 빛줄기 3줄(Model/SwordComboDashTrail)을 묶는다.
/// - 기어 1번 기술(SwordDash)·피니셔가 쓰는 기존 WeaponModel/SwordRig와 분리되어 공존한다. 대기 모형(검집 + 손잡이)은 기존 SwordModel을 그대로 쓴다.
/// - 칼은 칼끝이 깊이 쪽(Model z > 0.05)이면 몸 뒤에, 아니면 몸 앞에 그린다(해머 리깅과 같은 기준).
/// </summary>
public sealed class PlayerSwordComboRig : MonoBehaviour, IWeaponComboVisualRig, IWeaponDashVisualRig, IWeaponExplosionVisualRig
{
    private const float BehindDepth = 0.05f;
    private const float ArcRadiusUnit = 0.72f;

    [SerializeField] private string rigId = "SwordComboRig";
    [SerializeField] private Transform actorTransform;
    [SerializeField] private GameObject comboRoot;
    [SerializeField] private GameObject legacyIdleModel;
    [SerializeField] private MeshRenderer mainBlade;
    [SerializeField] private MeshRenderer offBlade;
    [SerializeField] private MeshRenderer bloodBlade;
    [Tooltip("손잡이 끝에서 칼끝까지 길이(칼 배율 1 기준, 칸).")]
    [SerializeField] private float tipLength = 1.34f;
    [SerializeField] private int frontOrder = 3;
    [SerializeField] private int behindOrder = -1;
    [SerializeField] private SpriteRenderer[] arcRenderers;
    [SerializeField] private Transform coreTransform;
    [SerializeField] private Collider2D bodyCollider;
    [SerializeField] private MeleeHitbox[] hitboxes;

    [System.Serializable]
    public struct DashCutSpec
    {
        public float delay;
        public float u;
        public float yOffset;
        public float angleDeg;
        public float length;
        public float thickness;
        public float life;
    }

    [Header("Dash Trail")]
    [Tooltip("지나간 길 빛줄기(흰 심·위 분홍·아래 청록). 위치·크기는 이 리깅이 월드 좌표로 맞춘다.")]
    [SerializeField] private SpriteRenderer[] dashBeams;
    [Tooltip("빛줄기마다 (Player 위치 기준 높이, 반두께, 시작점 뒤로 늘리는 거리).")]
    [SerializeField] private Vector3[] dashBeamLayout;
    [Tooltip("머리가 Player 몸 가운데보다 이만큼 뒤에 머문다(칸).")]
    [SerializeField] private float dashBeamHeadLag = 0.06f;
    [Tooltip("돌진 도착 후 빛줄기를 선명하게 유지하는 시간(초).")]
    [SerializeField] private float dashBeamHold = 0.08f;
    [Tooltip("유지 시간이 끝난 뒤 빛줄기가 사라지는 시간(초).")]
    [SerializeField] private float dashBeamFade = 0.40f;
    [Tooltip("5타 돌진 경로에 순차적으로 그려지는 X자 교차 검격선.")]
    [SerializeField] private SpriteRenderer[] dashCutRenderers;
    [SerializeField] private DashCutSpec[] dashCutSpecs;

    [System.Serializable]
    public struct ExplosionArcSpec
    {
        public float delay;
        public float life;
        public float a0;
        public float sweep;
        public float r0;
        public float r1;
        public float width;
        public Vector2 offset;
    }

    [Header("Blood Sword Explosion")]
    [Tooltip("6타 블러드 소드 폭발 시 사방으로 휘어져 전개되는 초승달 검격(SwordSlashArc).")]
    [SerializeField] private SpriteRenderer[] explosionArcRenderers;
    [SerializeField] private ExplosionArcSpec[] explosionArcSpecs;

    private bool trailActive;
    private Vector2 trailStart;
    private float trailHead;
    private float trailSpan;
    private int trailFacing = 1;
    private float trailStartTime;
    private float trailFadeTime;

    private bool explActive;
    private Vector2 explOrigin;
    private Vector2 explOffset;
    private int explFacing = 1;
    private float explStartTime;
    private float explDuration;
    private float explRadiusScale = 1f;
    private bool explFollowActor;
    private MaterialPropertyBlock explBlock;
    private static readonly int HeadProp = Shader.PropertyToID("_Head");
    private static readonly int TailProp = Shader.PropertyToID("_Tail");
    private static readonly int WidthProp = Shader.PropertyToID("_Width");
    private static readonly int AlphaProp = Shader.PropertyToID("_Alpha");
    private static readonly int FlareProp = Shader.PropertyToID("_Flare");

    public string RigId => rigId;
    internal MeshRenderer MainBlade => mainBlade;
    internal GameObject LegacyIdleModel => legacyIdleModel;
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
        SortBlade(bloodBlade, false);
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
        if (bloodBlade != null) bloodBlade.sortingOrder = frontOrder;
        HideDashTrail();
        HideExplosionArcs();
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
                return GetBladeTipWorld(mainBlade, actorPos, off);
            case AttackVfxAnchor.OffTip:
                return GetBladeTipWorld(offBlade, actorPos, off);
            default:
                return actorPos + off;
        }
    }

    private Vector3 GetBladeTipWorld(MeshRenderer blade, Vector3 fallback, Vector3 off)
    {
        if (blade != null && blade.gameObject.activeInHierarchy)
        {
            Vector3 tip = blade.transform.TransformPoint(Vector3.up * tipLength);
            return new Vector3(tip.x, tip.y, 0f) + off;
        }
        return fallback + off;
    }

    // ==================== 5타 돌진 빛줄기 + 경로 X교차 검격선 ====================
    public void UpdateDashTrail(Vector2 start, Vector2 current, int facing, bool running)
    {
        if ((dashBeams == null || dashBeams.Length == 0) && (dashCutRenderers == null || dashCutRenderers.Length == 0)) return;
        int dir = facing >= 0 ? 1 : -1;
        if (!trailActive || trailStart != start || trailFacing != dir)
        {
            trailActive = true;
            trailStart = start;
            trailFacing = dir;
            trailHead = 0f;
            trailSpan = 0f;
            trailStartTime = Time.time;
            trailFadeTime = -1f;
        }
        float rawMoved = (current.x - start.x) * dir;
        trailSpan = Mathf.Max(trailSpan, rawMoved);
        // 머리는 몸 가운데보다 조금 뒤를 따라가고, 지나온 것보다 줄어들지 않는다.
        trailHead = Mathf.Max(trailHead, rawMoved - dashBeamHeadLag);
        // 돌진이 끝난(도착·막힘) 순간부터 유지 시간(dashBeamHold) 후 사라지기 시작한다.
        if (!running && trailFadeTime < 0f) trailFadeTime = Time.time + Mathf.Max(0f, dashBeamHold);
    }

    public void StartExplosion(Vector2 origin, int facing, Vector2 offset, float duration, float radiusScale = 1f, bool followActor = false)
    {
        if (explosionArcRenderers == null || explosionArcRenderers.Length == 0 || explosionArcSpecs == null || explosionArcSpecs.Length == 0)
            return;
        explActive = true;
        explOrigin = origin;
        explFacing = facing >= 0 ? 1 : -1;
        explOffset = offset;
        explStartTime = Time.time;
        explDuration = Mathf.Max(0.15f, duration);
        explRadiusScale = radiusScale > 0.01f ? radiusScale : 1f;
        explFollowActor = followActor;
        if (explBlock == null) explBlock = new MaterialPropertyBlock();
    }

    private void LateUpdate()
    {
        if (explActive) UpdateExplosionArcs();
        if (!trailActive) return;
        float u = trailFadeTime < 0f ? 0f : Mathf.Clamp01((Time.time - trailFadeTime) / Mathf.Max(0.01f, dashBeamFade));
        float execAge = Time.time - trailStartTime;
        bool cutsAlive = UpdateDashCuts(execAge);
        if (u >= 1f && !cutsAlive)
        {
            HideDashTrail();
            return;
        }
        float alpha = Mathf.Pow(1f - u, 1.3f);
        float thin = Mathf.Lerp(1f, 0.35f, u);
        if (dashBeams != null)
        {
            for (int i = 0; i < dashBeams.Length; i++)
            {
                SpriteRenderer sr = dashBeams[i];
                if (sr == null) continue;
                if (u >= 1f)
                {
                    if (sr.enabled) sr.enabled = false;
                    continue;
                }
                Vector3 layout = dashBeamLayout != null && i < dashBeamLayout.Length ? dashBeamLayout[i] : new Vector3(0f, 0.05f, 0.1f);
                float x0 = trailStart.x - trailFacing * layout.z;
                float x1 = trailStart.x + trailFacing * Mathf.Max(trailHead, 0.05f);
                float length = Mathf.Abs(x1 - x0);
                float height = Mathf.Max(0.005f, layout.y * thin * 2f);

                ApplyWorldSpriteTransform(sr, new Vector2((x0 + x1) * 0.5f, trailStart.y + layout.x), 0f, length, height);
                sr.flipX = trailFacing < 0;   // 머리(+x 쪽)가 돌진 방향에 오게 한다
                Color c = sr.color;
                c.a = alpha;
                sr.color = c;
                if (!sr.enabled) sr.enabled = true;
            }
        }
    }

    private void UpdateExplosionArcs()
    {
        if (explosionArcRenderers == null || explosionArcSpecs == null)
        {
            HideExplosionArcs();
            return;
        }
        float localT = Time.time - explStartTime;
        if (localT > explDuration + 0.05f)
        {
            HideExplosionArcs();
            return;
        }
        int count = Mathf.Min(explosionArcRenderers.Length, explosionArcSpecs.Length);
        bool anyAlive = false;
        if (explBlock == null) explBlock = new MaterialPropertyBlock();
        Vector2 curOrigin = explFollowActor && actorTransform != null ? (Vector2)actorTransform.position : explOrigin;
        Vector2 baseCenter = new Vector2(curOrigin.x + explFacing * explOffset.x, curOrigin.y + explOffset.y);
        Quaternion rot = explFacing >= 0 ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
        float rScale = explRadiusScale > 0.01f ? explRadiusScale : 1f;
        float wScale = Mathf.Lerp(1f, rScale, 0.35f);

        for (int i = 0; i < count; i++)
        {
            SpriteRenderer sr = explosionArcRenderers[i];
            if (sr == null) continue;
            ExplosionArcSpec sp = explosionArcSpecs[i];
            float life = sp.life > 0.01f ? sp.life : 0.22f;
            float pAge = localT - sp.delay;
            if (pAge < 0f)
            {
                anyAlive = true;
                if (sr.enabled) sr.enabled = false;
                continue;
            }
            if (pAge >= life)
            {
                if (sr.enabled) sr.enabled = false;
                continue;
            }
            anyAlive = true;
            float pu = Mathf.Clamp01(pAge / life);
            float easeP = 1f - Mathf.Pow(1f - pu, 2.5f);
            float pFade = 1f - Mathf.Clamp01((pAge - life * 0.36f) / Mathf.Max(0.01f, life * 0.64f));
            float rad = Mathf.Lerp(sp.r0, sp.r1, easeP) * rScale;
            float aTail = sp.a0 + sp.sweep * 0.45f * Mathf.Pow(pu, 1.4f);
            float aHead = sp.a0 + sp.sweep * easeP;
            float width = Mathf.Max(0.04f, sp.width * wScale * (1f - 0.35f * pu));
            float flare = Mathf.Clamp01(1f - pu * 1.4f);
            Vector2 c = baseCenter + new Vector2(explFacing * sp.offset.x * easeP * rScale, sp.offset.y * easeP * rScale);
            float quadWorldSize = 2f * rad / ArcRadiusUnit;

            Transform tr = sr.transform;
            tr.position = new Vector3(c.x, c.y, tr.position.z);
            tr.rotation = rot;
            Vector3 pScale = tr.parent != null ? tr.parent.lossyScale : Vector3.one;
            float px = Mathf.Abs(pScale.x) > 1e-4f ? Mathf.Abs(pScale.x) : 1f;
            float py = Mathf.Abs(pScale.y) > 1e-4f ? Mathf.Abs(pScale.y) : 1f;
            Vector2 spriteSize = sr.sprite != null ? (Vector2)sr.sprite.bounds.size : Vector2.one;
            tr.localScale = new Vector3(quadWorldSize / Mathf.Max(spriteSize.x, 1e-4f) / px, quadWorldSize / Mathf.Max(spriteSize.y, 1e-4f) / py, 1f);

            sr.GetPropertyBlock(explBlock);
            explBlock.SetFloat(HeadProp, aHead);
            explBlock.SetFloat(TailProp, aTail);
            explBlock.SetFloat(WidthProp, width);
            explBlock.SetFloat(AlphaProp, pFade);
            explBlock.SetFloat(FlareProp, flare);
            sr.SetPropertyBlock(explBlock);
            if (!sr.enabled) sr.enabled = true;
        }

        if (!anyAlive && localT > 0.05f) HideExplosionArcs();
    }

    private void HideExplosionArcs()
    {
        explActive = false;
        if (explosionArcRenderers == null) return;
        for (int i = 0; i < explosionArcRenderers.Length; i++)
            if (explosionArcRenderers[i] != null && explosionArcRenderers[i].enabled) explosionArcRenderers[i].enabled = false;
    }

    private bool UpdateDashCuts(float execAge)
    {
        if (dashCutRenderers == null || dashCutSpecs == null) return false;
        int count = Mathf.Min(dashCutRenderers.Length, dashCutSpecs.Length);
        bool anyAlive = false;
        float span = Mathf.Max(trailSpan, 0.8f);
        for (int i = 0; i < count; i++)
        {
            SpriteRenderer sr = dashCutRenderers[i];
            if (sr == null) continue;
            DashCutSpec spec = dashCutSpecs[i];
            float age = execAge - spec.delay;
            if (age < 0f)
            {
                anyAlive = true;
                if (sr.enabled) sr.enabled = false;
                continue;
            }
            if (age >= spec.life)
            {
                if (sr.enabled) sr.enabled = false;
                continue;
            }
            anyAlive = true;
            float drawU = Mathf.Clamp01(age / 0.024f);
            float fade = 1f - Mathf.Clamp01((age - 0.16f) / Mathf.Max(0.01f, spec.life - 0.16f));
            float curLen = Mathf.Max(0.05f, spec.length * drawU);
            float curThick = Mathf.Max(0.01f, spec.thickness * (1f - 0.58f * Mathf.Clamp01(age / spec.life)));
            float ang = trailFacing >= 0 ? spec.angleDeg : -spec.angleDeg;
            float rad = ang * Mathf.Deg2Rad;
            Vector2 dirVec = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            Vector2 center = new Vector2(trailStart.x + trailFacing * (span * spec.u), trailStart.y + spec.yOffset);
            Vector2 startPt = center - dirVec * (spec.length * 0.5f);
            Vector2 curCenter = startPt + dirVec * (curLen * 0.5f);

            ApplyWorldSpriteTransform(sr, curCenter, ang, curLen, curThick);
            Color c = sr.color;
            c.a = fade;
            sr.color = c;
            if (!sr.enabled) sr.enabled = true;
        }
        return anyAlive;
    }

    private static void ApplyWorldSpriteTransform(SpriteRenderer sr, Vector2 worldCenter, float angleDeg, float worldWidth, float worldHeight)
    {
        Transform t = sr.transform;
        t.position = new Vector3(worldCenter.x, worldCenter.y, t.position.z);
        t.rotation = Quaternion.Euler(0f, 0f, angleDeg);
        Vector3 parentScale = t.parent != null ? t.parent.lossyScale : Vector3.one;
        float px = Mathf.Abs(parentScale.x) > 1e-4f ? Mathf.Abs(parentScale.x) : 1f;
        float py = Mathf.Abs(parentScale.y) > 1e-4f ? Mathf.Abs(parentScale.y) : 1f;
        Vector2 spriteSize = sr.sprite != null ? (Vector2)sr.sprite.bounds.size : Vector2.one;
        t.localScale = new Vector3(worldWidth / Mathf.Max(spriteSize.x, 1e-4f) / px, worldHeight / Mathf.Max(spriteSize.y, 1e-4f) / py, 1f);
    }

    private void HideDashTrail()
    {
        trailActive = false;
        trailFadeTime = -1f;
        if (dashBeams != null)
        {
            for (int i = 0; i < dashBeams.Length; i++)
                if (dashBeams[i] != null) dashBeams[i].enabled = false;
        }
        if (dashCutRenderers != null)
        {
            for (int i = 0; i < dashCutRenderers.Length; i++)
                if (dashCutRenderers[i] != null) dashCutRenderers[i].enabled = false;
        }
    }
}
