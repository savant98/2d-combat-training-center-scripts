using System.Collections.Generic;
using UnityEngine;

public class AngleChargeShot : ProjectileBase
{
    private enum ShotState
    {
        Preparing,
        Fired
    }

    [Header("Timing")]
    [SerializeField] private float prepareTime = 0.6f;
    [SerializeField] private float lifeTimeAfterFire = 3f;

    [Header("Aim")]
    // 패턴이 Aim으로 방향을 넘기지 않았을 때만 쓰는 기본 방향(쏜 적의 Facing 쪽 기준 수직 각도).
    [SerializeField, Range(0f, 89f)] private float angleFromVertical = 30f;

    [Header("Preview")]
    [SerializeField] private LaserPreviewLine previewLinePrefab;
    [SerializeField] private float previewLineLength = 12f;
    [SerializeField] private float previewLineWidth = 0.2f;
    [SerializeField] private Color previewLineColor = Color.red;
    [SerializeField] private LayerMask previewBlockMask;

    [Header("Optional")]
    [SerializeField] private Animator animator;
    [SerializeField] private string prepareTriggerName = "Prepare";
    [SerializeField] private string fireTriggerName = "Fire";
    [SerializeField] private FeedbackDataSO emptyHitFeedbackData;

    private ShotState state;
    private float stateStartTime;
    private Vector2 fireDirection;
    private LaserPreviewLine activePreview;

    // 패턴이 쏘기 전에 정한 방향. 풀에서 나올 때마다 지워 이전 사용처의 조준이 남지 않게 한다.
    private bool hasAim;
    private Vector2 aimDirection;

    // 관통하면서 같은 대상을 여러 번 때리지 않도록
    private readonly HashSet<HealthBase> hitSet = new(8);

    // 준비(예고) 단계에서는 아직 발사되지 않았으므로 발사 후 비행 중인 투사체만 반사 대상으로 본다.
    public override bool CanBeCounterReflected => base.CanBeCounterReflected && state == ShotState.Fired;

    /// <summary>
    /// 발사 방향을 월드 방향으로 정한다. 데이터의 수직 기준 각도는 AngleShotAim.FromVertical로 바꿔 넘긴다.
    /// Initialize 앞뒤 어디서 불러도 결과가 같고, 발사한 뒤에는 바꾸지 않는다.
    /// </summary>
    public void Aim(Vector2 worldDirection)
    {
        if (state == ShotState.Fired || worldDirection.sqrMagnitude < 1e-6f)
            return;

        aimDirection = worldDirection.normalized;
        hasAim = true;
        fireDirection = aimDirection;
        FaceFireDirection();
    }

    public Vector2 FireDirection => fireDirection;

    /// <summary>준비(예고)를 마치고 날아가는 중인지</summary>
    protected bool IsFired => state == ShotState.Fired;

    public override void OnSpawnedFromPool()
    {
        base.OnSpawnedFromPool();

        state = ShotState.Preparing;
        stateStartTime = Time.time;
        velocity = Vector2.zero;
        fireDirection = Vector2.zero;
        hitSet.Clear();

        hasAim = false;
        aimDirection = Vector2.zero;

        ReturnPreview();
    }

    public override void Initialize(
        CharacterController2D owner,
        WeaponBaseSO.DamageInfo damageInfo,
        float speed,
        int count,
        LayerMask collideLayer)
    {
        base.Initialize(owner, damageInfo, speed, count, collideLayer);

        state = ShotState.Preparing;
        stateStartTime = Time.time;
        velocity = Vector2.zero;
        hitSet.Clear();

        fireDirection = CalculateFireDirection();
        FaceFireDirection();
        SpawnPreview();

        if (animator != null && !string.IsNullOrEmpty(prepareTriggerName))
            animator.SetTrigger(prepareTriggerName);
    }

    protected override void FixedUpdate()
    {
        if (state == ShotState.Preparing)
        {
            UpdatePreparing();
            return;
        }

        if (Time.time >= stateStartTime + lifeTimeAfterFire)
        {
            if (emptyHitFeedbackData != null)
                FeedbackPlayer.Instance.Play(emptyHitFeedbackData, transform.position);

            ReturnToPool();
            return;
        }

        base.FixedUpdate();
    }

    private void UpdatePreparing()
    {
        velocity = Vector2.zero;

        FaceFireDirection();
        UpdatePreview();

        if (Time.time < stateStartTime + prepareTime)
            return;

        Fire();
    }

    private void Fire()
    {
        state = ShotState.Fired;
        stateStartTime = Time.time;
        velocity = fireDirection * speed;

        ReturnPreview();

        if (animator != null && !string.IsNullOrEmpty(fireTriggerName))
            animator.SetTrigger(fireTriggerName);

        OnFired();
    }

    /// <summary>발사 순간(하위 탄의 점화·분사 연출)</summary>
    protected virtual void OnFired() { }
    private Vector2 CalculateFireDirection()
    {
        if (hasAim)
            return aimDirection;

        // 조준을 받지 못한 탄만 기본 각도를 쏜 적의 Facing 쪽 기준으로 쓴다.
        int side = owner != null && owner.Facing < 0 ? -1 : 1;
        return AngleShotAim.FromVertical(angleFromVertical, side);
    }

    private void FaceFireDirection()
    {
        if (fireDirection.sqrMagnitude < 1e-6f)
            return;

        float angle = Mathf.Atan2(fireDirection.y, fireDirection.x) * Mathf.Rad2Deg;
        transform.rotation = Quaternion.Euler(0f, 0f, angle + 90f);
    }

    private void SpawnPreview()
    {
        if (previewLinePrefab == null)
            return;

        if (activePreview != null)
            return;

        activePreview = WorldEntityPool.Instance.Spawn(
            previewLinePrefab,
            transform.position,
            Quaternion.identity);

        activePreview.Show(
            transform.position,
            fireDirection,
            previewLineLength,
            previewLineWidth,
            previewBlockMask,
            previewLineColor,
            -1f);
    }

    private void UpdatePreview()
    {
        if (activePreview == null)
            return;

        activePreview.SetOrigin(transform.position);
        activePreview.SetDirection(fireDirection);

        float remaining = Mathf.Max(0f, (stateStartTime + prepareTime) - Time.time);
        activePreview.UpdatePreviewVisual(remaining, Mathf.Max(0.0001f, prepareTime));
    }

    private void ReturnPreview()
    {
        if (activePreview == null)
            return;

        activePreview.ForceReturnToPool();
        activePreview = null;
    }

    protected override bool UsesPathHitDetection => state == ShotState.Fired;

    protected override void HitTarget(HealthBase health, Vector2 hitPoint)
    {
        if (hitSet.Add(health))
            ApplyHitDamage(health, hitPoint);
    }

    protected override void ReturnToPool()
    {
        //ReturnPreview();
        hitSet.Clear();
        base.ReturnToPool();
    }
}