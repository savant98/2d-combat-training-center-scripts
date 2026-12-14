using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 자가치유 엘리트의 회복 장판(2026-12-14). healDuration 동안 healTickInterval마다 범위 안의 모든 적(놓은 적 포함, 엘리트가 아니어도)을
/// 각자 최대 체력의 healPercent만큼 치유한다(쉴드는 치유하지 않는다). 장판은 놓은 적과 따로 남아 시간이 끝나면 풀로 돌아간다.
/// 3판(2026-12-15): 놓는 순간의 코어 자리가 중심인 원. 원이 피격 판정(상자 범위)에 닿은 적을 치유한다(공중 적 포함).
/// </summary>
public sealed class EliteHealZone : MonoBehaviour
{
    private const float FadeOut = .45f;
    private static readonly Stack<EliteHealZone> pool = new Stack<EliteHealZone>();
    private static readonly List<EliteHealZone> active = new List<EliteHealZone>();
    private static Transform container;

    /// <summary>지금 놓여 있는 장판(검사용, 읽기 전용).</summary>
    public static IReadOnlyList<EliteHealZone> Active => active;
    /// <summary>모든 장판이 실제로 치유한 체력의 합과 치유 틱 수(검사용).</summary>
    public static float TotalHealed { get; private set; }
    public static int HealTicks { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        pool.Clear();
        active.Clear();
        container = null;
        TotalHealed = 0f;
        HealTicks = 0;
    }

    private EliteAffixSettingsSO settings;
    private EliteAuraQuad view;
    private float age, nextTick;

    /// <summary>원 중심(월드, 놓는 순간의 코어 자리).</summary>
    public Vector2 Center { get; private set; }
    /// <summary>원 반경(칸).</summary>
    public float Radius { get; private set; }
    public float Age => age;

    public static EliteHealZone Deploy(EliteAffixSettingsSO settings, Vector2 center, float radius)
    {
        if (settings == null) return null;
        EliteHealZone zone = null;
        while (zone == null && pool.Count > 0) zone = pool.Pop();
        if (zone == null)
        {
            if (container == null) container = new GameObject("EliteHealZones").transform;
            var obj = new GameObject("EliteHealZone");
            obj.transform.SetParent(container, false);
            zone = obj.AddComponent<EliteHealZone>();
        }
        zone.Begin(settings, center, radius);
        return zone;
    }

    /// <summary>놓인 장판을 모두 거둔다(검사·방 정리용).</summary>
    public static void ClearAll()
    {
        for (int i = active.Count - 1; i >= 0; i--)
            if (active[i] != null) active[i].Finish();
        active.Clear();
    }

    private void Begin(EliteAffixSettingsSO source, Vector2 center, float radius)
    {
        settings = source;
        Center = center;
        Radius = Mathf.Max(.1f, radius);
        age = 0f;
        nextTick = settings.healTickInterval * .5f;
        transform.position = new Vector3(center.x, center.y, 0f);
        if (view == null) view = new EliteAuraQuad("View", transform, settings.auraMaterial, 3, EliteAuraKind.HealZone, Random.value * 100f);
        float size = 2f * (Radius + .45f);
        view.Layout(Vector2.zero, new Vector2(size, size), Vector2.zero);
        view.Style(settings.healColor, settings.healDeepColor, settings.auraIntensity, Vector2.one);
        view.Set(EliteAuraQuad.ParamId, new Vector4(Radius, 0f, settings.healTickInterval, 0f));
        view.Set(EliteAuraQuad.DurationId, settings.healDuration);
        view.Set(EliteAuraQuad.AgeId, 0f);
        view.Apply();
        view.Visible = true;
        gameObject.SetActive(true);
        if (!active.Contains(this)) active.Add(this);
    }

    private void Update()
    {
        if (settings == null) { Finish(); return; }
        age += Time.deltaTime;
        while (age >= nextTick && nextTick < settings.healDuration)
        {
            nextTick += settings.healTickInterval;
            Pulse();
        }
        view.Set(EliteAuraQuad.AgeId, age);
        view.Apply();
        if (age >= settings.healDuration + FadeOut) Finish();
    }

    private void Pulse()
    {
        HealTicks++;
        var enemies = EnemyPool.Instance != null ? EnemyPool.Instance.ActiveEnemies : null;
        if (enemies == null) return;
        bool healedAny = false;
        foreach (var enemy in enemies)
        {
            if (enemy == null || !enemy.isActiveAndEnabled) continue;
            var health = enemy.Health;
            if (health == null || health.currentHP <= 0f || health.currentHP >= health.maxHP || !Contains(health)) continue;
            float amount = Mathf.Max(1f, Mathf.Round(health.maxHP * settings.healPercent));
            float healed = health.RestoreHealth(amount, true);
            if (healed <= 0f) continue;
            healedAny = true;
            TotalHealed += healed;
        }
        if (healedAny && SoundManager.Instance != null) SoundManager.Instance.PlaySound(settings.healPulseSound, transform.position);
    }

    /// <summary>원이 적의 피격 판정(상자 범위)에 닿는지. 판정이 없으면 적 위치로 본다.</summary>
    public bool Contains(EnemyHealth health)
    {
        if (health == null || settings == null) return false;
        Vector2 nearest = health.transform.position;
        var body = health.GetComponent<Collider2D>();
        if (body != null && body.enabled)
        {
            var bounds = body.bounds;
            nearest = new Vector2(Mathf.Clamp(Center.x, bounds.min.x, bounds.max.x), Mathf.Clamp(Center.y, bounds.min.y, bounds.max.y));
        }
        return (nearest - Center).sqrMagnitude <= Radius * Radius;
    }

    private void Finish()
    {
        active.Remove(this);
        if (view != null) view.Visible = false;
        gameObject.SetActive(false);
        if (!pool.Contains(this)) pool.Push(this);
    }

    private void OnDestroy() => active.Remove(this);
}
