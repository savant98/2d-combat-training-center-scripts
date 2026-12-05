using System;
using UnityEngine;

/// <summary>
/// 파이오니어 2페이즈 환경 패턴으로 주기적으로 떨어지는 Player 크기만한 낙석(10차).
/// - 커다란 압착 스크랩 플랫폼과 달리 바닥에 닿으면 즉시 부서진다(발판으로 남지 않음).
/// - 물리 질의는 모두 보스의 RaycastMotor2D(RaycastFloorBelow·OverlapAttackBox)만 사용한다.
/// </summary>
[DisallowMultipleComponent]
public sealed class PioneerFallingRockHazard : MonoBehaviour
{
    public enum State { Warning, Falling, Shattered }

    [Header("참조")]
    [SerializeField] private Transform visualRoot;
    [SerializeField] private SpriteRenderer warningLineRenderer;
    [SerializeField] private SpriteRenderer warningRingRenderer;

    private readonly Collider2D[] hits = new Collider2D[6];
    private EnemyController owner;
    private PioneerPhase2ScrapRainDataSO settings;
    private Action<PioneerFallingRockHazard> onShattered;
    private State state = State.Warning;
    private float stateStart;
    private float floorY;
    private float spawnY;
    private float fallSpeed;
    private float spinRate;
    private Vector2 size = new(1.25f, 1.35f);
    private LayerMask playerLayer;
    private bool hitPlayer;

    public State CurrentState => state;
    public bool IsAlive => state != State.Shattered && isActiveAndEnabled;
    public Vector2 Size => size;

    public void Initialize(EnemyController boss, PioneerPhase2ScrapRainDataSO data,
        Vector2 landingPoint, float startHeight, Action<PioneerFallingRockHazard> shatteredCallback)
    {
        if (visualRoot == null) visualRoot = transform.Find("Visual");
        owner = boss;
        settings = data;
        onShattered = shatteredCallback;
        floorY = landingPoint.y;
        spawnY = landingPoint.y + Mathf.Max(4f, startHeight);
        fallSpeed = 0f;
        spinRate = (Mathf.Abs(Mathf.RoundToInt(landingPoint.x)) % 2 == 0 ? 1f : -1f) * 145f;
        size = data != null && data.rockSize.x > 0.3f && data.rockSize.y > 0.3f ? data.rockSize : new Vector2(1.25f, 1.35f);
        playerLayer = LayerMask.GetMask("Player");
        hitPlayer = false;

        transform.position = new Vector3(landingPoint.x, floorY, 0f);
        transform.rotation = Quaternion.identity;

        if (visualRoot != null)
        {
            visualRoot.gameObject.SetActive(false);
            visualRoot.localPosition = new Vector3(0f, spawnY - floorY, 0f);
            visualRoot.localRotation = Quaternion.identity;
        }
        SetWarningVisible(true, 0f);

        state = State.Warning;
        stateStart = Time.time;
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
                warningLineRenderer.transform.localScale = new Vector3(0.09f + 0.06f * pulse, h, 1f);
                var c = warningLineRenderer.color;
                c.a = Mathf.Lerp(0.22f, 0.78f, pulse);
                warningLineRenderer.color = c;
            }
        }
        if (warningRingRenderer != null)
        {
            warningRingRenderer.enabled = visible;
            if (visible)
            {
                warningRingRenderer.transform.localPosition = new Vector3(0f, 0.06f, 0f);
                warningRingRenderer.transform.localScale = new Vector3(size.x * Mathf.Lerp(1.2f, 0.9f, pulse), 0.24f, 1f);
                var c = warningRingRenderer.color;
                c.a = Mathf.Lerp(0.32f, 0.90f, pulse);
                warningRingRenderer.color = c;
            }
        }
    }

    private void FixedUpdate()
    {
        if (state == State.Shattered) return;
        float elapsed = Time.time - stateStart;

        if (state == State.Warning)
        {
            float warnDur = settings != null ? Mathf.Max(0.15f, settings.rockWarningDuration) : 0.72f;
            float k = Mathf.Clamp01(elapsed / warnDur);
            SetWarningVisible(true, 0.5f + 0.5f * Mathf.Sin(k * Mathf.PI * 6f));
            if (k >= 1f)
            {
                state = State.Falling;
                stateStart = Time.time;
                fallSpeed = 2.5f;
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
            float g = settings != null ? settings.rockFallGravity : 30f;
            float maxV = settings != null ? settings.rockMaxFallSpeed : 26f;
            float prevLocalY = visualRoot != null ? visualRoot.localPosition.y : 0f;
            fallSpeed = Mathf.Min(maxV, fallSpeed + g * Time.fixedDeltaTime);
            float nextLocalY = prevLocalY - fallSpeed * Time.fixedDeltaTime;

            CheckPlayerHit(floorY + Mathf.Max(0f, nextLocalY), floorY + prevLocalY);

            if (nextLocalY <= 0f)
            {
                ShatterOnFloor();
            }
            else
            {
                if (visualRoot != null)
                {
                    visualRoot.localPosition = new Vector3(0f, nextLocalY, 0f);
                    visualRoot.Rotate(0f, 0f, spinRate * Time.fixedDeltaTime);
                }
                SetWarningVisible(true, 0.85f);
            }
        }
    }

    private void CheckPlayerHit(float lowBottomY, float highBottomY)
    {
        if (hitPlayer || owner == null || owner.Motor == null || settings == null) return;
        float damage = settings.rockDamageInfo.damage;
        if (damage <= 0f) return;

        float minY = lowBottomY;
        float maxY = highBottomY + size.y;
        var center = new Vector2(transform.position.x, (minY + maxY) * 0.5f);
        var boxSize = new Vector2(size.x * 0.92f, Mathf.Max(size.y, maxY - minY));
        int count = owner.Motor.OverlapAttackBox(center, boxSize, 0f, hits, playerLayer);
        for (int i = 0; i < count; i++)
        {
            var health = hits[i] != null ? hits[i].GetComponentInParent<PlayerHealth>() : null;
            if (health != null && !health.IsDead)
            {
                hitPlayer = true;
                health.TakeDamage(settings.rockDamageInfo, center);
                break;
            }
        }
    }

    private void ShatterOnFloor()
    {
        if (state == State.Shattered) return;
        state = State.Shattered;
        SetWarningVisible(false, 0f);
        if (visualRoot != null) visualRoot.gameObject.SetActive(false);

        var fb = settings != null ? (settings.rockBreakFeedback != null ? settings.rockBreakFeedback : settings.playerBreakFeedback) : null;
        if (fb != null && FeedbackPlayer.Instance != null)
            FeedbackPlayer.Instance.Play(fb, new Vector2(transform.position.x, floorY + size.y * 0.35f));

        onShattered?.Invoke(this);
        Destroy(gameObject);
    }

    public void ForceCleanup()
    {
        if (state == State.Shattered) return;
        state = State.Shattered;
        SetWarningVisible(false, 0f);
        Destroy(gameObject);
    }
}
