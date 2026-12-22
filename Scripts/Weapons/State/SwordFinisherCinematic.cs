using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// 일격필살이 소유한 시간 정지와 외형만 복구한다. 메뉴의 별도 정지는 유지한다.
public sealed class SwordFinisherCinematic : MonoBehaviour
{
    private struct Order { public Renderer renderer; public int layer, order; public uint mask; }
    private readonly List<Order> orders = new();
    private readonly List<(ParticleSystem system, bool unscaled)> particles = new();
    private Canvas damageCanvas;
    private bool damageOverrideSorting;
    private int damageSortingLayer, damageSortingOrder;
    private CharacterController2D actor;
    private GameTimeController time;
    private AnimatorUpdateMode updateMode;
    private float animatorSpeed;
    private GameObject backdrop;
    private Sprite sprite;
    private Texture2D texture;
    private bool ownsPause;
    private int layer;
    public int Generation { get; private set; }
    public bool IsRunning => ownsPause;
    internal SwordFinisherSlash Slash { get; set; }
    private SpriteRenderer black;

    internal void Darken(float opacity)
    {
        if (black != null) black.color = new Color(0f, 0f, .012f, .94f * opacity);
    }
    public static bool MenuBlocked => UIManager.Instance != null && UIManager.Instance.BlocksGameplayInput;
    public static SwordFinisherCinematic For(CharacterController2D owner) => owner != null ? owner.GetComponent<SwordFinisherCinematic>() : null;
    public static float DeltaFor(CharacterController2D owner)
    {
        var cinematic = For(owner);
        bool stopped = cinematic != null && cinematic.IsRunning;
        // 표식이 뜬 직후의 감속 중에도 추적섬멸의 준비와 진입은 발도음에 맞춘다.
        bool pursuing = Time.timeScale > 0f && Time.timeScale < 1f && owner != null
            && owner.TryGetComponent<SwordPursuit>(out var pursuit) && pursuit.Running;
        if (!stopped && !pursuing) return Time.deltaTime;
        if (MenuBlocked) return 0f;
        return stopped && cinematic.Slash != null
            ? cinematic.Slash.FrameDelta(Time.unscaledDeltaTime) : Time.unscaledDeltaTime;
    }
    public static void Begin(CharacterController2D owner) => Begin(owner, .94f);

    internal static void Begin(CharacterController2D owner, float darkness)
    {
        if (owner == null) return;
        var cinematic = For(owner);
        if (cinematic == null) cinematic = owner.gameObject.AddComponent<SwordFinisherCinematic>();
        cinematic.StartPresentation(owner, darkness);
    }
    public static void End(CharacterController2D owner)
    {
        var cinematic = For(owner);
        if (cinematic != null) cinematic.Finish();
    }
    public static void End(CharacterController2D owner, int generation)
    {
        var cinematic = For(owner);
        if (cinematic != null && cinematic.Generation == generation) cinematic.Finish();
    }
    private void StartPresentation(CharacterController2D owner, float darkness)
    {
        Finish();
        Generation++;
        actor = owner;
        time = GameTimeController.Instance;
        if (time == null) return;
        updateMode = actor.animator.updateMode;
        animatorSpeed = actor.animator.speed;
        actor.animator.updateMode = AnimatorUpdateMode.UnscaledTime;
        time.PushPause(); ownsPause = true;
        var layers = SortingLayer.layers;
        layer = layers[layers.Length - 1].id;
        texture = new Texture2D(1, 1); texture.SetPixel(0, 0, Color.white); texture.Apply();
        sprite = Sprite.Create(texture, new Rect(0, 0, 1, 1), Vector2.one * .5f, 1f);
        backdrop = new GameObject("FinisherDarkness");
        black = backdrop.AddComponent<SpriteRenderer>();
        black.sprite = sprite; black.color = new Color(0f, 0f, .012f, darkness);
        black.sortingLayerID = layer; black.sortingOrder = 30000;
        var foreground = new List<Renderer>(owner.GetComponentsInChildren<Renderer>(true));
        foreach (var enemy in FindObjectsByType<EnemyController>(FindObjectsSortMode.None))
            foreground.AddRange(enemy.GetComponentsInChildren<Renderer>(true));
        Promote(foreground.ToArray());
        if (WorldEntityPool.Instance != null)
        {
            foreach (var entity in WorldEntityPool.Instance.ActiveSnapshot())
                if (entity != null && entity.IsOwnedBy(owner))
                    Promote(entity.GetComponentsInChildren<Renderer>(true));
        }
        FeedbackPlayer.Instance?.PromoteOwnedParticles(owner, this);

        damageCanvas = FloatingTextManager.Instance?.DamageCanvas;
        if (damageCanvas != null)
        {
            damageOverrideSorting = damageCanvas.overrideSorting;
            damageSortingLayer = damageCanvas.sortingLayerID;
            damageSortingOrder = damageCanvas.sortingOrder;
            damageCanvas.overrideSorting = true;
            damageCanvas.sortingLayerID = layer;
            damageCanvas.sortingOrder = 32500;
        }
        // 적 체력바는 다른 맵처럼 검은 막 뒤에 둔다(어두운 맵에서는 어둠 뒤에 따로 그려 막 위로 나온다).
        DarknessRenderer.HoldExtraCanvases = true;
        PositionBackdrop();
    }
    internal void PromoteFeedback(GameObject effect)
    {
        if (!ownsPause) return;
        Promote(effect.GetComponentsInChildren<Renderer>(true));
        foreach (var system in effect.GetComponentsInChildren<ParticleSystem>(true))
        {
            var main = system.main;
            particles.Add((system, main.useUnscaledTime));
            main.useUnscaledTime = true;
        }
    }

    public void Promote(Renderer[] renderers)
    {
        if (!ownsPause) return;
        foreach (var renderer in renderers.OrderBy(r => SortingLayer.GetLayerValueFromID(r.sortingLayerID)).ThenBy(r => r.sortingOrder))
        {
            bool exists = false;
            foreach (var order in orders) if (order.renderer == renderer) { exists = true; break; }
            if (exists) continue;
            orders.Add(new Order { renderer = renderer, layer = renderer.sortingLayerID, order = renderer.sortingOrder, mask = renderer.renderingLayerMask });
            AboveDarkness.Include(renderer);
            renderer.sortingLayerID = layer;
            renderer.sortingOrder = 31000 + Mathf.Min(orders.Count, 900);
        }
    }
    private void PositionBackdrop()
    {
        var camera = Camera.main;
        if (backdrop == null || camera == null) return;
        Vector3 center = camera.ViewportToWorldPoint(new Vector3(.5f, .5f, Mathf.Abs(camera.transform.position.z)));
        center.z = 0f; backdrop.transform.position = center;
        backdrop.transform.localScale = new Vector3(camera.orthographicSize * camera.aspect * 2.2f, camera.orthographicSize * 2.2f, 1f);
    }
    private void LateUpdate()
    {
        if (!ownsPause) return;
        if (actor == null || !actor.gameObject.activeInHierarchy) { Finish(); return; }
        actor.animator.speed = MenuBlocked ? 0f : animatorSpeed;
        PositionBackdrop();
    }
    public void Finish()
    {
        Slash = null;
        foreach (var order in orders)
            if (order.renderer != null) { order.renderer.sortingLayerID = order.layer; order.renderer.sortingOrder = order.order; order.renderer.renderingLayerMask = order.mask; }
        orders.Clear();
        AboveDarkness.RequestPlayerScan();
        DarknessRenderer.HoldExtraCanvases = false;
        foreach (var (system, unscaled) in particles)
        {
            if (system == null) continue;
            var main = system.main;
            main.useUnscaledTime = unscaled;
        }
        particles.Clear();
        if (damageCanvas != null)
        {
            damageCanvas.sortingLayerID = damageSortingLayer;
            damageCanvas.sortingOrder = damageSortingOrder;
            damageCanvas.overrideSorting = damageOverrideSorting;
            damageCanvas = null;
        }
        if (backdrop != null)
        {
            backdrop.SetActive(false);
            Destroy(backdrop);
        }
        if (sprite != null) Destroy(sprite);
        if (texture != null) Destroy(texture);
        if (ownsPause)
        {
            ownsPause = false;
            if (actor != null && actor.animator != null) { actor.animator.updateMode = updateMode; actor.animator.speed = animatorSpeed; }
            if (time != null) time.PopPause();
        }
    }
    private void OnDisable() => Finish();
}
