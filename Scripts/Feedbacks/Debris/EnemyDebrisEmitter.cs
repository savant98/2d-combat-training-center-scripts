using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 적 파괴 파편 발생기. 부품의 실제 자세를 읽어 EnemyDebrisSystem에 넘긴다. 폭발·타임스톱·소리는 기존 destroyFeedback 그대로다.
/// - 일반 적: 적 루트에 붙고 죽는 순간(HealthBase.OnDeath) 튄다.
/// - 강적·보스: 파괴 효과 Prefab의 본체 Animator 오브젝트에 붙고, 파괴 Animation 마지막 큰 폭발 순간의 Animation 이벤트(EmitDebris)에서
///   튄 뒤 본체 그림을 끈다(풀에서 다시 꺼내면 되돌린다). 깜빡임 연출로 잠깐 꺼진 부품도 조각으로 낸다.
/// </summary>
[DisallowMultipleComponent]
public sealed class EnemyDebrisEmitter : MonoBehaviour
{
    [SerializeField] private EnemyDebrisProfileSO profile;
    [Tooltip("파편이 부딪히는 지형 레이어(적 이동 충돌 레이어와 같게 Editor 도구가 채운다). 통과 발판은 위에서 떨어질 때만 막는다.")]
    [SerializeField] private LayerMask solidLayer;
    [Tooltip("강적·보스 파괴 효과: Animation 이벤트로 튀고 본체 그림(Sprite·Line)을 끈다")]
    [SerializeField] private bool hideBodyOnEmit;

    private HealthBase health;
    private Collider2D body;
    private Transform[] anchors;
    private SpriteRenderer[][] partRenderers;
    private SpriteRenderer[] vanishRenderers;
    private bool emitted;
    private readonly List<Renderer> bodyRenderers = new();
    private readonly List<Renderer> hidden = new();

    public EnemyDebrisProfileSO Profile => profile;
    public LayerMask SolidLayer => solidLayer;
    internal Transform[] Anchors => anchors;
    internal SpriteRenderer[][] PartRenderers => partRenderers;
    internal SpriteRenderer[] VanishRenderers => vanishRenderers;
    // 파괴 효과는 깜빡임 연출과 관계없이 모든 부품을 조각으로 낸다.
    internal bool IgnoreVisibility => hideBodyOnEmit;
    // 조각이 지형 안에서 시작하면 옮겨 놓을 빈자리(적 몸통 중심 — 모터가 지형 밖에 두는 자리)
    internal Vector2 BodyCenter => body != null ? (Vector2)body.bounds.center : (Vector2)transform.position;

    private void Awake()
    {
        // 적 루트에 붙고(부품 경로가 루트 기준), 체력은 자식(HitBox)에 있다.
        health = GetComponentInChildren<HealthBase>(true);
        body = GetComponent<Collider2D>();
        Cache();
        // 적을 미리 만들 때(입장 로딩) 조각 그림·풀을 함께 준비해 처음 죽는 순간 끊기지 않게 한다.
        if (profile != null) EnemyDebrisSystem.Prepare(profile);
    }

    private void OnEnable()
    {
        emitted = false;
        ShowBody();
        if (health != null) health.OnDeath += HandleDeath;
    }

    private void OnDisable()
    {
        if (health != null) health.OnDeath -= HandleDeath;
        ShowBody();
    }

    /// <summary>Animation 이벤트: 파괴 Animation 마지막 큰 폭발 순간(강적·보스 파괴 효과).</summary>
    public void EmitDebris()
    {
        if (emitted || profile == null) return;
        emitted = true;
        EnemyDebrisSystem.Emit(this);
        if (!hideBodyOnEmit) return;
        // 실행 중에 붙는 자식(대비 선 등)까지 그 순간 모아 끈다.
        GetComponentsInChildren(true, bodyRenderers);
        foreach (var r in bodyRenderers)
        {
            if (r == null || r.forceRenderingOff || !(r is SpriteRenderer || r is LineRenderer)) continue;
            r.forceRenderingOff = true;
            hidden.Add(r);
        }
        bodyRenderers.Clear();
    }

    private void ShowBody()
    {
        foreach (var r in hidden) if (r != null) r.forceRenderingOff = false;
        hidden.Clear();
    }

    private void Cache()
    {
        if (profile == null) return;
        var pieces = profile.pieces;
        anchors = new Transform[pieces.Length];
        partRenderers = new SpriteRenderer[pieces.Length][];
        for (int i = 0; i < pieces.Length; i++)
        {
            anchors[i] = Find(pieces[i].anchorPath);
            var parts = pieces[i].parts;
            partRenderers[i] = new SpriteRenderer[parts.Length];
            for (int j = 0; j < parts.Length; j++)
            {
                Transform t = Find(parts[j].path);
                partRenderers[i][j] = t != null ? t.GetComponent<SpriteRenderer>() : null;
            }
        }
        vanishRenderers = new SpriteRenderer[profile.vanish.Length];
        for (int i = 0; i < vanishRenderers.Length; i++)
        {
            Transform t = Find(profile.vanish[i].path);
            vanishRenderers[i] = t != null ? t.GetComponent<SpriteRenderer>() : null;
        }
    }

    private Transform Find(string path) => string.IsNullOrEmpty(path) ? null : transform.Find(path);

    private void HandleDeath()
    {
        if (emitted || profile == null) return;
        emitted = true;
        EnemyDebrisSystem.Emit(this);
    }
}
