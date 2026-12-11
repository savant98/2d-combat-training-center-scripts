using UnityEngine;

/// <summary>
/// Player.prefab 안의 3D 해머 일반 공격 전용 리깅(HammerComboRig)·2.5D 앞/뒤 궤적·회전축·자력 연결선·전용 히트박스 묶음을 관리한다.
/// 기존 HammerSkill(지면 평탄화)·SpinningHammerShot(무기 투척)이 쓰는 WeaponModel/MeleeWeapon과 완전히 분리되어 공존한다.
/// </summary>
public sealed class PlayerHammerComboRig : MonoBehaviour, IWeaponComboVisualRig
{
    private static readonly int TetherAlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int TetherSurgeId = Shader.PropertyToID("_Surge");
    private static readonly int TetherFlowId = Shader.PropertyToID("_FlowDir");

    [SerializeField] private string rigId = "HammerComboRig";
    [SerializeField] private Transform actorTransform;
    [SerializeField] private GameObject hammerComboRoot;
    [SerializeField] private GameObject legacyHammerModel;
    [SerializeField] private MeshRenderer hammerMeshRenderer;
    [SerializeField] private Transform coreTransform;
    [SerializeField] private Transform spinPivot;
    [SerializeField] private SpriteRenderer arcFront;
    [SerializeField] private SpriteRenderer arcBack;
    [SerializeField] private SpriteRenderer spinArcOuter;
    [SerializeField] private SpriteRenderer spinArcInner;
    [SerializeField] private SpriteRenderer recallTether;
    [SerializeField] private Collider2D bodyCollider;
    [SerializeField] private int spinHitboxIndex = 2;
    [SerializeField] private MeleeHitbox[] hitboxes;

    private MaterialPropertyBlock tetherBlock;

    public string RigId => rigId;
    public int HitboxCount => hitboxes != null ? hitboxes.Length : 0;

    private void Awake()
    {
        tetherBlock = new MaterialPropertyBlock();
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
        SetAttackRigVisible(false);
        if (legacyHammerModel != null && !legacyHammerModel.activeSelf)
            legacyHammerModel.SetActive(true);
    }

    public void SetAttackRigVisible(bool visible)
    {
        if (hammerComboRoot != null && hammerComboRoot.activeSelf != visible)
            hammerComboRoot.SetActive(visible);
        if (!visible)
        {
            if (arcFront != null) arcFront.enabled = false;
            if (arcBack != null) arcBack.enabled = false;
            if (spinArcOuter != null) spinArcOuter.enabled = false;
            if (spinArcInner != null) spinArcInner.enabled = false;
            if (recallTether != null) recallTether.enabled = false;
        }
    }

    public void UpdateDepthSorting(bool behindBodyEligible)
    {
        if (hammerMeshRenderer == null) return;
        bool behindBody = false;
        if (behindBodyEligible)
        {
            Transform ht = hammerMeshRenderer.transform;
            Vector3 headLocal = ht.localPosition + ht.localRotation * (Vector3.up * (0.96f * ht.localScale.y));
            behindBody = headLocal.z > 0.05f;
        }
        hammerMeshRenderer.sortingOrder = behindBody ? -1 : 3;
    }

    public void UpdateRecallTether(bool visible, float executeElapsed)
    {
        if (visible && spinPivot != null && hitboxes != null && spinHitboxIndex >= 0 && spinHitboxIndex < hitboxes.Length && hitboxes[spinHitboxIndex] != null)
        {
            hitboxes[spinHitboxIndex].transform.position = spinPivot.position;
        }
        if (recallTether == null || coreTransform == null || spinPivot == null) return;
        if (!visible)
        {
            recallTether.enabled = false;
            return;
        }

        float alpha;
        float surge = 0f;
        float flow;

        if (executeElapsed < 0.08f)
        {
            alpha = Mathf.SmoothStep(0f, 0.80f, Mathf.Clamp01((executeElapsed - 0.01f) / 0.05f));
            flow = 1f;
        }
        else if (executeElapsed < 0.58f)
        {
            float su = (executeElapsed - 0.08f) / 0.50f;
            alpha = 0.84f;
            surge = Mathf.SmoothStep(0f, 0.65f, Mathf.Clamp01((su - 0.84f) / 0.16f));
            flow = su < 0.86f ? 1f : -1f;
        }
        else
        {
            float ru = Mathf.Clamp01((executeElapsed - 0.58f) / 0.10f);
            alpha = Mathf.Lerp(1f, 0f, Mathf.Clamp01((ru - 0.62f) / 0.38f));
            surge = 1f;
            flow = -1f;
        }

        Vector3 a = coreTransform.position;
        Vector3 b = spinPivot.position;
        Vector3 delta = b - a;
        float dist = delta.magnitude;
        if (alpha <= 0.01f || dist < 0.25f)
        {
            recallTether.enabled = false;
            return;
        }

        recallTether.enabled = true;
        Transform tt = recallTether.transform;
        tt.position = (a + b) * 0.5f;
        tt.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
        float spriteUnit = recallTether.sprite != null ? recallTether.sprite.bounds.size.x : 1f;
        float thickness = Mathf.Lerp(0.32f, 0.54f, surge);
        tt.localScale = new Vector3(dist / Mathf.Max(spriteUnit, 0.01f), thickness / Mathf.Max(spriteUnit, 0.01f), 1f);

        if (tetherBlock == null) tetherBlock = new MaterialPropertyBlock();
        recallTether.GetPropertyBlock(tetherBlock);
        tetherBlock.SetFloat(TetherAlphaId, alpha);
        tetherBlock.SetFloat(TetherSurgeId, surge);
        tetherBlock.SetFloat(TetherFlowId, flow);
        recallTether.SetPropertyBlock(tetherBlock);
    }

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
        if (hammerMeshRenderer != null) hammerMeshRenderer.sortingOrder = 3;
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
                return (spinPivot != null ? spinPivot.position : actorPos) + off;
            default:
                return actorPos + off;
        }
    }
}
