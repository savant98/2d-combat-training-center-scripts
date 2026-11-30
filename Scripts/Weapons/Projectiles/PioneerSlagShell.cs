using System.Collections.Generic;
using UnityEngine;

// 파이오니어 슬래그 포격 탄. BomberFallingBomb와 같은 모터·경로 판정을 쓰고, 쏘는 순간 받은 초기 속도·중력으로 포물선을 그린다.
// 바닥·벽·천장에 닿거나 플레이어를 직격하면 원형 폭발로만 피해를 준다(직격 별도 피해 없음).
// 착지점 예고 표시는 Awake에서 떼어 월드에 두고(탄의 화면 보간이 예고에 전해지지 않게), 남은 시간에 맞춰 고리를 좁힌다.
// 2026-11-29 가시성 개선(사용자 요청 "폭탄을 더 많이, 더 빨리, 가시성 높게"): 탄 둘레 후광(halo) 맥동, 연기 꼬리(smokeTrail),
//   착지점에서 위로 선 얇은 빛기둥(markerBeam)이 남은 시간에 맞춰 밝아진다. 드릴 찌르기의 구조물 파편도 같은 클래스를 쓴다(예고 없는 Prefab).
// 2026-11-30 사용자 요청: 포격 탄은 "처음 날아갈 때 피하기 너무 어려우니 날아가는 것에는 피격 판정이 없도록" — detonateOnTargets를 끈 탄은
//   날아가는 동안 Player에 닿아도 터지지 않고 지형에 닿을 때만 폭발한다(대신 폭발 반경을 2배로 키웠다 — 데이터).
//   스크랩 파편·땅속 습격 파편은 켜 둔다(날아오는 파편 자체가 위험하다).
public sealed class PioneerSlagShell : ProjectileBase
{
    [SerializeField] private Transform visualRoot;
    [Tooltip("켜면 날아가는 동안 Player에 닿는 순간 터진다(파편). 끄면 지형에 닿을 때만 터진다(포격 탄 — 비행 중 피격 판정 없음).")]
    [SerializeField] private bool detonateOnTargets = true;
    [SerializeField] private ParticleSystem embers;
    [Tooltip("착지점 예고(Awake에서 월드로 뗀다).")]
    [SerializeField] private Transform marker;
    [SerializeField] private SpriteRenderer markerRing;
    [SerializeField] private SpriteRenderer markerCore;
    [Tooltip("착지점에서 위로 선 얇은 예고 빛기둥(marker 아래, 선택).")]
    [SerializeField] private SpriteRenderer markerBeam;
    [Tooltip("탄 둘레 후광(선택). 맥동해 어두운 배경에서도 탄이 보이게 한다.")]
    [SerializeField] private SpriteRenderer halo;
    [SerializeField] private ParticleSystem smokeTrail;
    [SerializeField, Min(0f)] private float haloIntensity = 2.2f;
    [SerializeField, Min(0f)] private float beamIntensity = 2f;
    [Tooltip("쏜 뒤 이 시간(초) 동안은 대상(Player)에 닿아도 터지지 않는다(지형 충돌은 그대로). 구조물 파편이 생기자마자 그 자리에서 터지지 않게 한다.")]
    [SerializeField, Min(0f)] private float armTime;
    [SerializeField, Min(.1f)] private float lifeTime = 5f;
    [SerializeField, Min(1f)] private float maxFallSpeed = 30f;
    [SerializeField, Min(0f)] private float spinDegreesPerSecond = 220f;
    [SerializeField, Min(0f)] private float markerStartScale = 1.25f;
    [SerializeField, Min(0f)] private float markerEndScale = .55f;
    [SerializeField, Min(0f)] private float markerIntensity = 3f;

    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private readonly List<Collider2D> blastHits = new(16);
    private readonly HashSet<HealthBase> damaged = new();
    private ContactFilter2D playerFilter;
    private MaterialPropertyBlock block;
    private FeedbackDataSO explosionFeedback;
    private float gravity = 26f;
    private float explosionRadius = 1.4f;
    private float flightTime = 1f;
    private float age;
    private bool launched;

    public bool Exploded { get; private set; }
    public bool IsLaunched => launched;
    public Vector2 LandingPoint { get; private set; }
    public Vector3 ExplosionPosition { get; private set; }
    public float ExplosionRadius => explosionRadius;
    public bool MarkerVisible => marker != null && marker.gameObject.activeSelf;
    public Vector3 MarkerPosition => marker != null ? marker.position : Vector3.zero;
    public bool DetonatesOnTargets => detonateOnTargets;

    // 비행 중 대상 판정이 없는 탄은 경로의 대상 검사(모터 CastAttackPath)를 건너뛴다(지형 충돌은 모터가 그대로 본다).
    protected override bool UsesPathHitDetection => detonateOnTargets;

    protected override void Awake()
    {
        base.Awake();
        block = new MaterialPropertyBlock();
        if (marker != null)
        {
            marker.SetParent(null, true);
            marker.gameObject.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        if (marker != null) Destroy(marker.gameObject);
    }

    public override void OnSpawnedFromPool()
    {
        base.OnSpawnedFromPool();
        launched = false;
        Exploded = false;
        age = 0f;
        velocity = Vector2.zero;
        HideMarker();
        StopEmbers();
        if (visualRoot != null) visualRoot.localRotation = Quaternion.identity;
    }

    public override void Initialize(CharacterController2D owner, WeaponBaseSO.DamageInfo damage, float speed, int count, LayerMask collideLayer)
    {
        base.Initialize(owner, damage, 0f, count, collideLayer);
        playerFilter.SetLayerMask(LayerMask.GetMask("Player"));
        playerFilter.useTriggers = true;
        velocity = Vector2.zero;
        age = 0f;
        Exploded = false;
    }

    /// <summary>초기 속도와 중력으로 포물선을 시작한다. landingPoint는 예고 표시 위치(바닥)다.</summary>
    public void Launch(Vector2 initialVelocity, float shellGravity, Vector2 landingPoint, float plannedFlightTime, float radius, FeedbackDataSO explosion)
    {
        velocity = initialVelocity;
        gravity = Mathf.Max(.1f, shellGravity);
        flightTime = Mathf.Max(.05f, plannedFlightTime);
        explosionRadius = Mathf.Max(.05f, radius);
        explosionFeedback = explosion;
        LandingPoint = landingPoint;
        age = 0f;
        launched = true;
        ShowMarker(landingPoint);
        if (embers != null) embers.Play(true);
        if (smokeTrail != null) smokeTrail.Play(true);
    }

    protected override void FixedUpdate()
    {
        if (!launched || isReturning) return;
        age += Time.fixedDeltaTime;
        if (age >= lifeTime) { ReturnToPool(); return; }
        velocity.y = Mathf.Max(velocity.y - gravity * Time.fixedDeltaTime, -maxFallSpeed);
        base.FixedUpdate();
    }

    protected override void HandleCollision(RaycastCollisionInfo2D info)
    {
        if (!launched || isReturning || Exploded) return;
        if (info.down || info.left || info.right || info.up)
        {
            CheckMovementHits();
            if (!isReturning) Explode();
        }
    }

    protected override void HitTarget(HealthBase health, Vector2 hitPoint)
    {
        if (!detonateOnTargets || age < armTime) return;
        Explode();
    }

    private void Explode()
    {
        if (Exploded || isReturning) return;
        Exploded = true;
        ExplosionPosition = transform.position;
        damaged.Clear();
        motor.OverlapAttackCircle(ExplosionPosition, explosionRadius, playerFilter, blastHits);
        foreach (var hit in blastHits)
        {
            var health = hit != null ? hit.GetComponentInParent<PlayerHealth>() : null;
            if (health != null && damaged.Add(health)) health.TakeDamage(damageInfo, ExplosionPosition);
        }
        if (FeedbackPlayer.Instance != null && explosionFeedback != null)
            FeedbackPlayer.Instance.PlayExact(explosionFeedback, ExplosionPosition, Quaternion.identity);
        ReturnToPool();
    }

    protected override void ReturnToPool()
    {
        if (isReturning) return;
        launched = false;
        velocity = Vector2.zero;
        HideMarker();
        StopEmbers();
        base.ReturnToPool();
    }

    private void LateUpdate()
    {
        if (!launched || isReturning) return;
        if (visualRoot != null) visualRoot.localRotation = Quaternion.Euler(0f, 0f, -age * spinDegreesPerSecond);
        if (halo != null) SetIntensity(halo, haloIntensity * (.75f + .25f * Mathf.Sin(age * 24f)));
        if (marker == null || !marker.gameObject.activeSelf) return;
        float k = Mathf.Clamp01(age / flightTime);
        float scale = Mathf.Lerp(markerStartScale, markerEndScale, k);
        marker.localScale = new Vector3(scale * explosionRadius, scale * explosionRadius, 1f);
        float pulse = .5f + .5f * Mathf.Sin(age * (10f + 26f * k));
        SetIntensity(markerRing, markerIntensity * Mathf.Lerp(.6f, 1.25f, k));
        SetIntensity(markerCore, markerIntensity * .45f * (.4f + .6f * pulse) * k);
        SetIntensity(markerBeam, beamIntensity * Mathf.Lerp(.35f, 1f, k) * (.7f + .3f * pulse));
    }

    private void ShowMarker(Vector2 point)
    {
        if (marker == null) return;
        marker.position = new Vector3(point.x, point.y, marker.position.z);
        marker.localScale = Vector3.one * markerStartScale * explosionRadius;
        marker.gameObject.SetActive(true);
    }

    private void HideMarker()
    {
        if (marker != null) marker.gameObject.SetActive(false);
    }

    private void StopEmbers()
    {
        if (embers != null) embers.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        // 연기 꼬리는 남은 입자가 흩어지게 둔다(방출만 멈춘다). 탄이 비활성화되면 함께 사라진다.
        if (smokeTrail != null) smokeTrail.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private void SetIntensity(SpriteRenderer renderer, float value)
    {
        if (renderer == null) return;
        renderer.GetPropertyBlock(block);
        block.SetFloat(IntensityId, value);
        renderer.SetPropertyBlock(block);
    }

    private void OnDisable()
    {
        launched = false;
        HideMarker();
        StopEmbers();
    }
}
