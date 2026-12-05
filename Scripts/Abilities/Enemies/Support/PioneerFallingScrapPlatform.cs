using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 파이오니어 2페이즈에서 하늘에서 떨어지는 압착된 대형 네모 스크랩 플랫폼(10차).
/// - 낙하 중: RaycastMotor2D 바닥 질의로 구한 착지점까지 중력 가속 낙하하며 바닥에 닿아도 부서지지 않는다.
/// - 착지 후: Layer 6(Platform) BoxCollider2D를 활성화해 실제 발판이자 파이오니어 돌진·후방돌진을 멈추는 장애물 역할을 한다.
/// - Player 공격: DestructibleProp(EnemyHealth + Layer 10 Hurtbox)을 통해 피해·파괴 가능(추가 적 탄막 없음).
/// - Pioneer 충돌·공격: 추가 스크랩 탄막을 발사하지 않고 깔끔하게 부서진다(돌진·후방돌진은 이 스크랩에 부딪혀 멈춘다).
/// </summary>
[DisallowMultipleComponent]
public sealed class PioneerFallingScrapPlatform : MonoBehaviour
{
    public enum State { Warning, Falling, Landed, Broken }

    private static readonly List<PioneerFallingScrapPlatform> activePiles = new();
    public static IReadOnlyList<PioneerFallingScrapPlatform> ActivePiles => activePiles;

    [Header("참조")]
    [SerializeField] private DestructibleProp destructible;
    [SerializeField] private BoxCollider2D platformCollider;
    [SerializeField] private BoxCollider2D hurtboxCollider;
    [SerializeField] private Transform visualRoot;
    [SerializeField] private Renderer bodyRenderer;
    [SerializeField] private Renderer detailRenderer;
    [SerializeField] private SpriteRenderer warningLineRenderer;
    [SerializeField] private SpriteRenderer warningRingRenderer;

    private EnemyController owner;
    private PioneerPhase2ScrapRainDataSO settings;
    private Action<PioneerFallingScrapPlatform, bool> onRemoved;
    private State state = State.Warning;
    private float stateStart;
    private float floorY;
    private float spawnY;
    private float fallSpeed;
    private Vector2 size = new(4.2f, 3.4f);
    private bool registered;

    public State CurrentState => state;
    public bool IsLanded => state == State.Landed;
    public bool IsAlive => state != State.Broken && isActiveAndEnabled;
    public EnemyController Owner => owner;
    public Vector2 Size => size;
    public Bounds WorldBounds => new(new Vector3(transform.position.x, transform.position.y + size.y * 0.5f, 0f),
        new Vector3(size.x, size.y, 1f));
    public BoxCollider2D PlatformCollider => platformCollider;
    public DestructibleProp Destructible => destructible;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => activePiles.Clear();

    private void Awake()
    {
        ResolveReferences();
    }

    private void ResolveReferences()
    {
        if (destructible == null) destructible = GetComponent<DestructibleProp>();
        if (platformCollider == null)
        {
            var plat = transform.Find("PlatformBody");
            if (plat != null) platformCollider = plat.GetComponent<BoxCollider2D>();
        }
        if (hurtboxCollider == null)
        {
            var hb = transform.Find("Hurtbox");
            if (hb != null) hurtboxCollider = hb.GetComponent<BoxCollider2D>();
        }
        if (visualRoot == null) visualRoot = transform.Find("Visual");
    }

    public void Initialize(EnemyController boss, PioneerPhase2ScrapRainDataSO data,
        Vector2 landingPoint, float startHeight, Action<PioneerFallingScrapPlatform, bool> removedCallback)
    {
        ResolveReferences();
        owner = boss;
        settings = data;
        onRemoved = removedCallback;
        floorY = landingPoint.y;
        spawnY = landingPoint.y + Mathf.Max(4f, startHeight);
        fallSpeed = 0f;
        size = data != null && data.pileSize.x > 0.5f && data.pileSize.y > 0.5f ? data.pileSize : new Vector2(4.2f, 3.4f);

        transform.position = new Vector3(landingPoint.x, floorY, 0f);
        transform.rotation = Quaternion.identity;

        ConfigureColliders(false);

        if (destructible != null)
        {
            destructible.maxHP = data != null ? Mathf.Max(1f, data.pileMaxHealth) : 120f;
            destructible.ResetHealth();
            destructible.Broken -= HandlePlayerBroken;
            destructible.Broken += HandlePlayerBroken;
        }

        if (visualRoot != null)
        {
            visualRoot.gameObject.SetActive(false);
            visualRoot.localPosition = new Vector3(0f, spawnY - floorY, 0f);
        }
        SetWarningVisible(true, 0f);

        state = State.Warning;
        stateStart = Time.time;
        Register();
    }

    private void Register()
    {
        if (!registered)
        {
            activePiles.Add(this);
            registered = true;
        }
    }

    private void Unregister()
    {
        if (registered)
        {
            activePiles.Remove(this);
            registered = false;
        }
    }

    private void OnDisable()
    {
        Unregister();
        if (destructible != null) destructible.Broken -= HandlePlayerBroken;
        ConfigureColliders(false);
    }

    private void ConfigureColliders(bool active)
    {
        if (platformCollider != null)
        {
            platformCollider.size = size;
            platformCollider.offset = new Vector2(0f, size.y * 0.5f);
            platformCollider.enabled = active;
        }
        if (hurtboxCollider != null)
        {
            // Hurtbox를 Platform보다 사방 +0.06칸 크게 두어 Player 투사체·근접 공격이 벽에 막히기 전에 피해를 입힌다.
            hurtboxCollider.size = size + new Vector2(0.12f, 0.12f);
            hurtboxCollider.offset = new Vector2(0f, size.y * 0.5f);
            hurtboxCollider.enabled = active;
        }
        Physics2D.SyncTransforms();
        RaycastMotor2D.InvalidateAttackQuerySync();
    }

    private void SetWarningVisible(bool visible, float pulse)
    {
        if (warningLineRenderer != null)
        {
            warningLineRenderer.enabled = visible;
            if (visible)
            {
                float h = Mathf.Max(3f, spawnY - floorY);
                warningLineRenderer.transform.localPosition = new Vector3(0f, h * 0.5f, 0f);
                warningLineRenderer.transform.localScale = new Vector3(0.16f + 0.10f * pulse, h, 1f);
                var c = warningLineRenderer.color;
                c.a = Mathf.Lerp(0.25f, 0.85f, pulse);
                warningLineRenderer.color = c;
            }
        }
        if (warningRingRenderer != null)
        {
            warningRingRenderer.enabled = visible;
            if (visible)
            {
                warningRingRenderer.transform.localPosition = new Vector3(0f, 0.08f, 0f);
                warningRingRenderer.transform.localScale = new Vector3(size.x * Mathf.Lerp(1.15f, 0.92f, pulse), 0.35f, 1f);
                var c = warningRingRenderer.color;
                c.a = Mathf.Lerp(0.35f, 0.95f, pulse);
                warningRingRenderer.color = c;
            }
        }
    }

    private void FixedUpdate()
    {
        if (state == State.Broken) return;
        float elapsed = Time.time - stateStart;

        if (state == State.Warning)
        {
            float warnDur = settings != null ? Mathf.Max(0.15f, settings.warningDuration) : 0.65f;
            float k = Mathf.Clamp01(elapsed / warnDur);
            SetWarningVisible(true, 0.5f + 0.5f * Mathf.Sin(k * Mathf.PI * 6f));
            if (k >= 1f)
            {
                state = State.Falling;
                stateStart = Time.time;
                fallSpeed = 2f;
                if (visualRoot != null)
                {
                    visualRoot.gameObject.SetActive(true);
                    visualRoot.localPosition = new Vector3(0f, spawnY - floorY, 0f);
                }
            }
            return;
        }

        if (state == State.Falling)
        {
            float g = settings != null ? settings.fallGravity : 34f;
            float maxV = settings != null ? settings.maxFallSpeed : 32f;
            fallSpeed = Mathf.Min(maxV, fallSpeed + g * Time.fixedDeltaTime);
            float y = visualRoot != null ? visualRoot.localPosition.y - fallSpeed * Time.fixedDeltaTime : 0f;
            if (y <= 0f)
            {
                Land();
            }
            else
            {
                if (visualRoot != null) visualRoot.localPosition = new Vector3(0f, y, 0f);
                SetWarningVisible(true, 0.85f);
            }
        }
    }

    private void Land()
    {
        state = State.Landed;
        stateStart = Time.time;
        fallSpeed = 0f;
        if (visualRoot != null)
        {
            visualRoot.gameObject.SetActive(true);
            visualRoot.localPosition = Vector3.zero;
        }
        SetWarningVisible(false, 0f);
        ConfigureColliders(true);
        PlayFeedback(settings != null ? settings.landFeedback : null, new Vector2(transform.position.x, floorY));
    }

    private void HandlePlayerBroken(IDungeonBreakable _)
    {
        if (state == State.Broken) return;
        state = State.Broken;
        Unregister();
        ConfigureColliders(false);
        SetWarningVisible(false, 0f);
        if (visualRoot != null) visualRoot.gameObject.SetActive(false);
        PlayFeedback(settings != null ? settings.playerBreakFeedback : null, WorldBounds.center);
        onRemoved?.Invoke(this, false);
        Destroy(gameObject);
    }

    /// <summary>
    /// 파이오니어의 충돌·드릴·습격에 의해 파괴될 때 호출된다(10차: 추가 스크랩 탄막 없음).
    /// 발판 충돌체를 즉시 끄고 파괴 피드백만 재생한 뒤 정리한다.
    /// </summary>
    public bool BreakByBoss(EnemyController boss)
    {
        if (state == State.Broken || state == State.Warning) return false;
        state = State.Broken;
        Unregister();
        if (destructible != null) destructible.Broken -= HandlePlayerBroken;
        ConfigureColliders(false);
        SetWarningVisible(false, 0f);
        if (visualRoot != null) visualRoot.gameObject.SetActive(false);

        Vector2 center = WorldBounds.center;
        PlayFeedback(settings != null ? settings.bossShatterFeedback : null, center);
        onRemoved?.Invoke(this, true);
        Destroy(gameObject);
        return true;
    }

    public bool ShatterByBoss(EnemyController boss, Vector2 impulseDir) => BreakByBoss(boss);

    public static PioneerFallingScrapPlatform FindIntersecting(EnemyController boss, Bounds queryBounds)
    {
        for (int i = activePiles.Count - 1; i >= 0; i--)
        {
            var pile = activePiles[i];
            if (pile == null || !pile.IsAlive || !pile.IsLanded) continue;
            if (boss != null && pile.owner != null && pile.owner != boss) continue;
            if (pile.WorldBounds.Intersects(queryBounds)) return pile;
        }
        return null;
    }

    public void ForceCleanup()
    {
        if (state == State.Broken) return;
        state = State.Broken;
        Unregister();
        if (destructible != null) destructible.Broken -= HandlePlayerBroken;
        ConfigureColliders(false);
        SetWarningVisible(false, 0f);
        Destroy(gameObject);
    }

    /// <summary>
    /// 보스 공격 범위와 겹치는 착지/낙하 스크랩 플랫폼을 즉시 부수고 파편을 비산시킨다.
    /// Physics2D 질의 없이 등록된 활성 목록의 AABB만 비교한다.
    /// </summary>
    public static int TryShatterInBounds(EnemyController boss, Bounds attackBounds, Vector2 impulseDir)
    {
        if (activePiles.Count == 0) return 0;
        int shattered = 0;
        for (int i = activePiles.Count - 1; i >= 0; i--)
        {
            var pile = activePiles[i];
            if (pile == null || !pile.IsAlive) continue;
            if (pile.state == State.Warning) continue;
            if (boss != null && pile.owner != null && pile.owner != boss) continue;
            if (pile.WorldBounds.Intersects(attackBounds))
            {
                if (pile.ShatterByBoss(boss, impulseDir)) shattered++;
            }
        }
        return shattered;
    }

    private static void PlayFeedback(FeedbackDataSO feedback, Vector2 at)
    {
        if (feedback != null && FeedbackPlayer.Instance != null)
            FeedbackPlayer.Instance.Play(feedback, at);
    }
}
