using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// 잔해 실물이 체력 원본(장부)에 피해를 넘기는 곳(폐광 3차 G5a — DungeonManager.MineLoop이 구현한다).
/// </summary>
public interface IMineRubbleHost
{
    /// <summary>잔해 link에 피해 damage를 준다(장부 MineRubbleBook.TryDamage). 받아들이면 true.</summary>
    bool HitRubble(MineRubbleLink link, float damage);
    /// <summary>잔해 link의 남은 체력(장부에 없거나 치웠으면 0).</summary>
    float RubbleHealth(MineRubbleLink link);
}

/// <summary>
/// 폐광 루프 층의 출입구 잔해 실물(폐광 3차 G5a, 6차 D16·D66~D68·D76). 잔해가 막은 출입구(DoorState.Blocked)의 파인 칸에 DungeonManager가 세우고,
/// 방을 떠날 때 거둔다. 체력의 원본은 장부(MineRubbleBook)다 — 실물은 피해를 장부에 넘기고 장부 값으로 금 단계·부서짐을 보인다.
/// </summary>
/// <remarks>
/// - 무기 판정이 그대로 맞히도록 EnemyHealth를 상속한다(Enemy 레이어 hurtbox + 부모의 EnemyHealth). DestructibleProp·IDungeonBreakable은 일부러 상속하지 않는다
///   (광차 들이받기·낙석이 DestructibleProp을 바로 부수고, 풀 대여 Prop 수명·배치 설정이 출입구 부속과 맞지 않으며, 체력 원본이 장부여야 하므로).
/// - IDungeonPropTarget 표식으로 자동 조준·별창 유도·드론 표적·일격필살·광차 들이받기에서 빠진다(DungeonPropTargeting.IsProp).
/// - TakeDamage 순서(3.11-10·11): 스킬 게이지 제외 기록(DungeonPropHitLog — 맨 먼저, 무시되는 타격도) → Player 출처만(화상 틱·낙석·광차·함정·적은 무시)
///   → 부서짐·피해 차단·꺼짐이면 끝 → 체크리스트 피해 보정 → 0 이하·무한 피해 무시 → 장부에서 뺌 → 장부 값으로 금 단계·부서짐.
///   계산 순서는 DestructibleProp.TakeDamage와 같고 체력 원본만 장부다. base.TakeDamage는 부르지 않는다(EnemyHealth.DamageApplied — 훈련 통계·해머 방어막·
///   피해 숫자 — 가 잔해를 적으로 세지 않게).
/// - 적 체력 칸(currentHP)은 고정한다(D76): 맞아도 줄지 않고 부서질 때도 maxHP 그대로라 WeaponTraitEffects.ApplyEnemyHit가 늘 거짓이 되어 화상 부여·기관총 적중 수·
///   돌진 베기 각오·스킬 게이지가 잔해에서 생기지 않는다(부수는 타격·같은 프레임의 남은 타격 포함). 피격 반응(번쩍임·흔들림·금 단계·소리·파편)은 잔해 자신이 낸다. 피해 숫자·체력바는 없다.
/// - 그래도 붙은 화상(EnemyBurn)은 바로 지운다(D68 — 배지가 피해를 주는 것처럼 보이지 않게).
/// - Prefab은 오른쪽 벽 출입구(Outward +x) 기준으로 만든다. 왼쪽 벽이면 세우는 쪽이 루트를 좌우 거울(localScale.x = −1)로 둔다(크기 변형 아님).
/// - 물리 질의·위치 이동이 없다(표시 묶음 흔들림만).
/// - Prefab 요건: 루트에 DungeonProp·이 컴포넌트·Kinematic Rigidbody2D(이동 없음 — 근접 판정 트리거 이벤트용, 기존 파괴형 Prop과 같은 구성), 자식 "Visual"(외형·금 선·발광 부품),
///   Enemy 레이어 트리거 hurtbox, 입자는 Visual 밖. 고체 Collider는 두지 않는다(막는 고체는 출입구 blocker). EnemyController·AiBrain·쉴드는 두지 않는다.
/// </remarks>
[DisallowMultipleComponent]
public class MineDoorRubble : EnemyHealth, IDungeonPropTarget, IDungeonPropPart
{
    [Header("출입구 잔해")]
    [Tooltip("피격 기준 hurtbox(Enemy 레이어 트리거 — 파인 칸 2×3 + 실내 쪽 0.4칸). 비우면 자식에서 Enemy 레이어 Collider를 찾는다.")]
    [SerializeField] private Collider2D hurtbox;
    [Tooltip("금 선 묶음(표시 묶음 안). 금 단계 n(0~3)이면 앞의 n개를 켜고 나머지는 끈다 — 3개를 넣는다.")]
    [SerializeField] private GameObject[] crackLines = Array.Empty<GameObject>();
    [Tooltip("폐광 3차 B4 최종 아트: 몸체·발광 그림(State = 금 단계 0~3 — 단계마다 통째로 교체, 누적 덧층 없음). 비면 금 선 묶음만 쓴다.")]
    [SerializeField] private MineArtSprite[] stageArt = Array.Empty<MineArtSprite>();
    [Tooltip("맞을 때마다 내는 작은 효과(먼지·돌 부딪힘). 비워도 된다.")]
    [SerializeField] private FeedbackDataSO hitFeedback;
    [Tooltip("금 단계가 올라갈 때 내는 효과(갈라짐). 비워도 된다.")]
    [SerializeField] private FeedbackDataSO crackFeedback;
    [Tooltip("치워질 때(남은 체력 0) 내는 파괴 효과. 출입구 해제음 대신이다.")]
    [SerializeField] private FeedbackDataSO breakFeedback;
    [Tooltip("맞을 때 번쩍이는 발광 부품(흰 외곽선 등). 비우면 번쩍임 없음.")]
    [SerializeField] private Renderer[] flashRenderers = Array.Empty<Renderer>();
    [Tooltip("번쩍일 때 밝기 배율(원래 밝기에 더하는 양).")]
    [SerializeField, Min(0f)] private float flashBoost = 1.6f;
    [SerializeField, Min(0.01f)] private float flashTime = 0.12f;
    [Tooltip("피격 흔들림 폭(칸). 표시 묶음만 흔든다.")]
    [SerializeField, Min(0f)] private float hitShakeDistance = 0.05f;
    [SerializeField, Min(0.01f)] private float hitShakeTime = 0.14f;
    [Tooltip("맞을 때 맞은 자리에서 튀는 입자(월드 공간, Emit으로만 낸다). 표시 묶음 밖에 둔다. 비워도 된다.")]
    [SerializeField] private ParticleSystem hitParticles;
    [SerializeField, Min(0)] private int hitParticleCount = 6;
    [Tooltip("치워질 때 한 번 내보내는 입자 묶음(돌 파편·먼지). 표시 묶음 밖(루트 아래)에 둔다.")]
    [SerializeField] private DestructibleProp.ParticleBurst[] breakParticles = Array.Empty<DestructibleProp.ParticleBurst>();
    [Tooltip("치워진 뒤 스스로 풀로 돌아가기까지의 시간(초). 0보다 작으면 스스로 돌아가지 않는다(방 정리가 돌려보낸다).")]
    [SerializeField] private float returnDelay = 0.6f;

    private DungeonProp prop;
    private DungeonPropGlow glow;
    private EnemyBurn burn;
    private Coroutine hitRoutine, returnRoutine;
    private IMineRubbleHost host;
    private MineRubbleLink link;
    private bool bound, broken, held;
    private int stage;

    /// <summary>세운 쪽이 연결한 잔해 링크(Bind 전이면 기본값).</summary>
    public MineRubbleLink Link => link;
    /// <summary>장부에 연결되어 피해를 받을 수 있는지(Bind 뒤, 부서지기 전).</summary>
    public bool IsBound => bound && host != null && !broken;
    public bool IsBroken => broken;
    /// <summary>남은 체력(장부 값 — 연결 전이면 0). 체력 칸(currentHP)은 고정이라 이 값을 읽는다.</summary>
    public float Health => host != null && bound ? host.RubbleHealth(link) : 0f;
    /// <summary>최대 체력(Bind 때 장부 값).</summary>
    public float HealthMax => maxHP;
    /// <summary>지금 보이는 금 단계 0~3.</summary>
    public int CrackStage => stage;
    public Collider2D Hurtbox => hurtbox;
    /// <summary>hurtbox 중심(없으면 루트).</summary>
    public Vector3 Center => hurtbox != null ? hurtbox.bounds.center : transform.position;
    /// <summary>이번 대여에서 장부가 받아들인 타격 수(검사용).</summary>
    public int Hits { get; private set; }
    /// <summary>이번 대여에서 장부에 넘긴 피해 합(검사용).</summary>
    public float DamageTaken { get; private set; }
    /// <summary>이번 대여에서 출처 규칙(Player 출처만)으로 무시한 타격 수(검사용).</summary>
    public int IgnoredHits { get; private set; }
    /// <summary>마지막으로 장부가 받아들인 피해 정보(검사용).</summary>
    public WeaponBaseSO.DamageInfo LastDamage { get; private set; }
    /// <summary>이번 대여에서 피격 입자를 낸 횟수(검사용).</summary>
    public int HitEffects { get; private set; }
    /// <summary>마지막으로 치워질 때 내보낸 입자 수(검사용).</summary>
    public int LastBreakParticles { get; private set; }
    /// <summary>이번 대여에서 지운 화상 수(검사용 — D68).</summary>
    public int BurnsCleared { get; private set; }

    protected override void Awake()
    {
        // EnemyHealth.Awake: healthData 없음 → maxHP 유지, EnemyController 없음(넉백 없음). 쉴드는 두지 않는다.
        base.Awake();
        prop = GetComponent<DungeonProp>();
        if (hurtbox == null) hurtbox = FindHurtbox();
        glow = new DungeonPropGlow(flashRenderers);
        DungeonPropHitLog.EnsureHooked();   // 실제 적 피해 순서 기록(적 보상이 잔해 기록에 먹히지 않게)
        if (enemyShieldSystem != null)
        {
            Debug.LogWarning($"[MineDoorRubble] {name}: 출입구 잔해에는 쉴드를 두지 않는다. 연결을 무시한다.", this);
            enemyShieldSystem = null;
        }
        IsBossEnemy = false;
        currentHP = maxHP;
    }

    private Collider2D FindHurtbox()
    {
        int enemyLayer = LayerMask.NameToLayer("Enemy");
        foreach (var c in GetComponentsInChildren<Collider2D>(true))
            if (c != null && c.gameObject.layer == enemyLayer) return c;
        return null;
    }

    /// <summary>
    /// 장부의 잔해 하나에 연결한다(DungeonManager가 출입구에 세운 직후). healthMax = 장부 최대 체력, outward = 출입구가 나가는 방향(+1 오른쪽 벽, −1 왼쪽 벽).
    /// 지금 장부 값으로 금 단계를 맞춘다(효과 없음). 체력 칸(currentHP)은 healthMax로 고정한다(D76).
    /// </summary>
    public void Bind(IMineRubbleHost owner, MineRubbleLink rubbleLink, float healthMax, int outward)
    {
        StopRoutines();
        host = owner;
        link = rubbleLink;
        bound = owner != null;
        broken = false;
        held = false;
        IsInvincible = false;
        maxHP = Mathf.Max(1f, healthMax);
        currentHP = maxHP;
        transform.localScale = new Vector3(outward < 0 ? -1f : 1f, 1f, 1f);
        glow?.Clear();
        ClearBurn();
        Hits = 0;
        IgnoredHits = 0;
        DamageTaken = 0f;
        HitEffects = 0;
        LastBreakParticles = 0;
        BurnsCleared = 0;
        LastDamage = default;
        float left = Health;
        if (bound && left <= 0f)
        {
            // 이미 치운 잔해(세우는 쪽 실수) — 보이지 않게 바로 정리한다.
            Break(Center, false);
            return;
        }
        ApplyStage(MineRubbleBook.StageFor(left, maxHP), false);
    }

    /// <summary>
    /// 미리보기(다른 방을 잠깐 세우는 컷씬) 동안 숨긴다: 표시 묶음과 Collider를 끈다. false면 되돌린다(부서진 잔해는 그대로).
    /// </summary>
    public void SetHeld(bool hold)
    {
        if (held == hold) return;
        held = hold;
        if (broken) return;
        var p = Prop;
        if (p != null)
        {
            p.SetVisualVisible(!hold);
            p.SetCollidersEnabled(!hold);
        }
        else
        {
            foreach (var c in GetComponentsInChildren<Collider2D>(true)) c.enabled = !hold;
            RaycastMotor2D.InvalidateAttackQuerySync();
        }
    }

    private DungeonProp Prop => prop != null ? prop : prop = GetComponent<DungeonProp>();

    // ── IDungeonPropPart ─────────────────────────────

    public void OnPropSpawned(DungeonProp owner)
    {
        prop = owner;
        StopRoutines();
        host = null;
        bound = false;
        broken = false;
        held = false;
        IsInvincible = false;
        glow?.Clear();
        ClearParticles();
        ApplyStage(0, false);
        currentHP = maxHP;
        ClearBurn();
    }

    public void OnPropReturning(DungeonProp owner)
    {
        StopRoutines();
        glow?.Clear();
        ClearBurn();
        host = null;
        bound = false;
    }

    private void StopRoutines()
    {
        if (hitRoutine != null) StopCoroutine(hitRoutine);
        if (returnRoutine != null) StopCoroutine(returnRoutine);
        hitRoutine = returnRoutine = null;
        var p = Prop;
        if (p != null && p.VisualRoot != null) p.VisualRoot.localPosition = p.VisualHome;
    }

    // ── 체력 ─────────────────────────────

    public override void ResetHealth()
    {
        // base(EnemyHealth.ResetHealth)는 hitSprites를 null 검사 없이 훑는다. 체력 칸은 고정값으로만 둔다(원본은 장부).
        currentHP = maxHP;
        ClearBurn();
    }

    // 회복 무시(체력 칸 고정 — HealthBase.Heal은 Player 체력 UI를 갱신한다).
    public override void Heal(WeaponBaseSO.DamageInfo damageInfo) { }

    public override void TakeDamage(WeaponBaseSO.DamageInfo damageInfo, Vector3 hitPosition)
    {
        // 3.11-10: 피해가 막히거나 무시돼도 무기는 곧바로 OnHitEnemy를 부른다 — 스킬 게이지 제외 기록을 맨 먼저 남긴다(무기 출처가 없는 피해는 기록하지 않는다).
        DungeonPropHitLog.Record(hurtbox, damageInfo, hitPosition);
        // 6차 D16·D68: Player 출처 피해만 깎는다(화상 틱·낙석·광차 폭발·들이받기·함정·적은 출처가 Player가 아니다).
        if (!(damageInfo.sourceOwner is PlayerController))
        {
            IgnoredHits++;
            return;
        }
        // DestructibleProp.TakeDamage와 같은 계산 순서(차단 → 체크리스트 보정 → 0 이하·무한 무시). 체력 원본만 장부다.
        if (broken || held || !IsBound || IsDamageBlocked || !isActiveAndEnabled) return;
        TrainingChecklistEffects.AdjustOutgoingDamage(ref damageInfo);
        float damage = damageInfo.damage;
        if (!(damage > 0f) || float.IsInfinity(damage)) return;
        // 3.11-11: 장부에서 뺀다. 장부가 바뀐 금 단계·치움을 알리면 DungeonManager가 출입구(Blocked → Open)·방 클리어를 처리한다.
        if (!host.HitRubble(link, damage)) return;
        LastDamage = damageInfo;
        Hits++;
        DamageTaken += damage;
        float left = Health;
        if (left <= 0f)
        {
            Break(hitPosition, true);
            return;
        }
        int next = MineRubbleBook.StageFor(left, maxHP);
        bool cracked = next > stage;
        ApplyStage(next, cracked);
        if (hitFeedback != null) DungeonPropFeedback.Play(hitFeedback, hitPosition, Quaternion.identity);
        EmitHit(hitPosition, hitParticleCount);
        if (hitRoutine != null) StopCoroutine(hitRoutine);
        hitRoutine = StartCoroutine(HitReaction(hitPosition));
    }

    // 체력 칸이 0이 되는 경로는 없다(고정) — 다른 코드가 Die를 직접 불러도 잔해 파괴 연출만 낸다(장부는 바꾸지 않는다).
    protected override void Die() => Break(Center, true);

    // 금 단계 표시: 앞의 n개 금 선을 켠다. feedback이면 갈라짐 효과.
    private void ApplyStage(int next, bool feedback)
    {
        stage = Mathf.Clamp(next, 0, MineRubbleBook.CrackStages - 1);
        if (crackLines != null)
            for (int i = 0; i < crackLines.Length; i++)
                if (crackLines[i] != null && crackLines[i].activeSelf != i < stage) crackLines[i].SetActive(i < stage);
        for (int i = 0; i < stageArt.Length; i++) if (stageArt[i] != null) stageArt[i].State = stage;
        if (feedback && crackFeedback != null) DungeonPropFeedback.Play(crackFeedback, Center, Quaternion.identity);
    }

    // 치워짐: 표시 숨김·Collider 끔·파괴 효과·파편 → returnDelay 뒤 풀 반환. 출입구(고체)는 DungeonManager가 장부 알림으로 이미 열었다.
    private void Break(Vector3 point, bool effects)
    {
        if (broken) return;
        broken = true;
        bound = false;
        // 체력 칸(currentHP)은 부서질 때도 maxHP 그대로 둔다(D76). 0으로 내리면 부수는 타격에서 ApplyEnemyHit가 참이 되어 기관총 적중 수·각오 등이 생기고,
        // 같은 프레임의 남은 타격은 TakeDamage 전에 거절되어 게이지 제외 기록이 남지 않는다(레이저·레일건은 결과와 무관하게 보상을 부른다).
        // 부서진 뒤의 타격은 broken·Collider 끔으로 막힌다 — 그래도 TakeDamage까지 와서 기록만 남기고 끝난다.
        StopRoutines();
        glow?.Clear();
        ClearBurn();
        Vector3 center = Center;   // Collider를 끄기 전에 읽는다
        var p = Prop;
        if (p != null)
        {
            p.SetCollidersEnabled(false);
            p.SetVisualVisible(false);
        }
        else
        {
            foreach (var c in GetComponentsInChildren<Collider2D>(true)) c.enabled = false;
            RaycastMotor2D.InvalidateAttackQuerySync();
        }
        if (effects)
        {
            if (breakFeedback != null) DungeonPropFeedback.Play(breakFeedback, center, Quaternion.identity);
            EmitHit(point, hitParticleCount * 2);
            EmitBreak();
        }
        if (returnDelay >= 0f && isActiveAndEnabled) returnRoutine = StartCoroutine(ReturnAfterBreak());
    }

    private IEnumerator ReturnAfterBreak()
    {
        if (returnDelay > 0f) yield return new WaitForSeconds(returnDelay);
        returnRoutine = null;
        var p = Prop;
        if (p != null) p.ForceReturnToPool();
        else gameObject.SetActive(false);
    }

    // D68: 붙은 화상은 바로 지운다(D76으로 화상이 붙는 경로는 없지만 검토 창 등이 직접 붙일 수 있다).
    private void LateUpdate()
    {
        if (burn == null && !TryGetComponent(out burn)) return;
        if (!burn.enabled) return;
        burn.Clear();
        BurnsCleared++;
    }

    private void ClearBurn()
    {
        if (burn == null) TryGetComponent(out burn);
        if (burn != null) burn.Clear();
    }

    private void EmitHit(Vector3 point, int count)
    {
        if (hitParticles == null || count <= 0 || !hitParticles.gameObject.activeInHierarchy) return;
        var emit = new ParticleSystem.EmitParams
        {
            position = new Vector3(point.x, point.y, hitParticles.transform.position.z),
            applyShapeToPosition = true,
        };
        hitParticles.Emit(emit, count);
        HitEffects++;
    }

    private void EmitBreak()
    {
        int total = 0;
        if (breakParticles != null)
            foreach (var b in breakParticles)
            {
                if (b.system == null || b.count <= 0 || !b.system.gameObject.activeInHierarchy) continue;
                b.system.Emit(b.count);
                total += b.count;
            }
        LastBreakParticles = total;
    }

    private void ClearParticles()
    {
        if (hitParticles != null) hitParticles.Clear(true);
        if (breakParticles == null) return;
        foreach (var b in breakParticles)
            if (b.system != null) b.system.Clear(true);
    }

    private IEnumerator HitReaction(Vector3 hitPosition)
    {
        var p = Prop;
        Transform visual = p != null ? p.VisualRoot : null;
        Vector3 home = p != null ? p.VisualHome : Vector3.zero;
        // 맞은 쪽 반대로 먼저 밀렸다가 줄어드는 흔들림(표시만 — 위치·Collider는 그대로).
        Vector2 away = (Vector2)(Center - hitPosition);
        float side = Mathf.Abs(away.x) > 1e-3f ? Mathf.Sign(away.x) : 1f;
        // 루트가 좌우 거울이면 표시 묶음의 지역 x가 뒤집히므로 월드 방향을 맞춘다.
        if (transform.lossyScale.x < 0f) side = -side;
        float duration = Mathf.Max(hitShakeTime, flashTime);
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float shake = t < hitShakeTime ? 1f - t / hitShakeTime : 0f;
            if (visual != null)
            {
                float wave = Mathf.Cos(t / hitShakeTime * Mathf.PI * 3f);
                visual.localPosition = home + new Vector3(side * hitShakeDistance * shake * wave, 0f, 0f);
            }
            if (glow != null && glow.Count > 0)
            {
                float flash = t < flashTime ? 1f - t / flashTime : 0f;
                glow.Set(1f + flashBoost * flash * flash);
            }
            yield return null;
        }
        if (visual != null) visual.localPosition = home;
        glow?.Clear();
        hitRoutine = null;
    }
}
