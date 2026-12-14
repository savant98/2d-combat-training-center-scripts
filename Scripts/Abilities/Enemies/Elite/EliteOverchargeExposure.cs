using System.Collections.Generic;
using UnityEngine;
using static WeaponBaseSO;

/// <summary>
/// 과전하 누적(2026-12-14). 플레이어의 누적 타이머는 하나뿐이다 — 과전하 엘리트의 자기장이 여러 개 겹쳐도 1배속으로 쌓이고,
/// 모든 자기장 밖에서는 초당 overchargeDecay만큼 준다. 누적이 overchargeThreshold에 닿으면 가장 가까운 과전하 엘리트가 방전해
/// 전격 피해(overchargeDamage × 그 엘리트의 공격 배율)를 주고 누적을 0으로 되돌린다.
/// 과전하 엘리트가 매 프레임 Report로 "플레이어가 내 자기장 안인가"를 알리고, 이 개체가 LateUpdate에서 한 번만 계산한다(처음 보고 때 생긴다).
/// 플레이어 둘레의 누적 고리, 충전 중 작은 불꽃, 방전 번개와 충전 루프음도 여기서 그린다.
/// </summary>
public sealed class EliteOverchargeExposure : MonoBehaviour
{
    private static EliteOverchargeExposure instance;
    private static int reportFrame = -1, reportCount;
    private static EnemyEliteAffix nearest;
    private static float nearestDistance;
    private static Vector2 nearestCenter;

    /// <summary>지금 누적(초). 0 → overchargeThreshold.</summary>
    public static float Charge { get; private set; }
    /// <summary>이번 프레임에 플레이어를 품은 자기장 수(겹침 확인용).</summary>
    public static int FieldCount { get; private set; }
    /// <summary>방전 횟수와 마지막 방전 피해(검사용).</summary>
    public static int Discharges { get; private set; }
    public static float LastDischargeDamage { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        reportFrame = -1;
        reportCount = 0;
        nearest = null;
        Charge = 0f;
        FieldCount = 0;
        Discharges = 0;
        LastDischargeDamage = 0f;
    }

    /// <summary>검사가 누적·기록을 처음 상태로 되돌린다.</summary>
    public static void ResetForTest()
    {
        Charge = 0f;
        FieldCount = 0;
        Discharges = 0;
        LastDischargeDamage = 0f;
        if (instance != null) instance.cooldown = 0f;
    }

    private sealed class Bolt
    {
        public EliteAuraQuad quad;
        public float age, life;
    }

    private readonly List<Bolt> bolts = new List<Bolt>();
    private float cooldown;
    private SoundHandle loop;
    private EliteAuraQuad indicator;
    private Transform indicatorOwner;

    private static PlayerController Player => GameManager.Instance != null ? GameManager.Instance.Player : null;

    internal static void Report(EnemyEliteAffix source, Vector2 center, bool playerInside)
    {
        if (instance == null) instance = new GameObject("EliteOverchargeExposure").AddComponent<EliteOverchargeExposure>();
        if (reportFrame != Time.frameCount)
        {
            reportFrame = Time.frameCount;
            reportCount = 0;
            nearest = null;
            nearestDistance = float.MaxValue;
        }
        if (!playerInside) return;
        reportCount++;
        float distance = (center - PlayerCenter(Player)).sqrMagnitude;
        if (distance >= nearestDistance) return;
        nearestDistance = distance;
        nearest = source;
        nearestCenter = center;
    }

    private static Vector2 PlayerCenter(PlayerController player)
    {
        if (player == null) return Vector2.zero;
        var body = player.GetComponent<Collider2D>();
        return body != null && body.enabled ? (Vector2)body.bounds.center : (Vector2)player.transform.position + Vector2.up * .9f;
    }

    private void LateUpdate()
    {
        var settings = EliteAffixSettingsSO.Instance;
        if (settings == null) return;
        var player = Player;
        bool alive = player != null && player.isActiveAndEnabled && player.Health != null && player.Health.currentHP > 0f;
        int inside = alive && reportFrame == Time.frameCount ? reportCount : 0;
        var source = inside > 0 ? nearest : null;
        if (!alive) Charge = 0f;
        FieldCount = inside;
        float dt = Time.deltaTime;
        cooldown = Mathf.Max(0f, cooldown - dt);
        if (inside > 0) Charge += dt;
        else Charge = Mathf.Max(0f, Charge - settings.overchargeDecay * dt);

        if (source != null && Charge >= settings.overchargeThreshold && cooldown <= 0f)
        {
            Discharge(settings, player, source, nearestCenter);
            Charge = 0f;
            cooldown = settings.overchargeCooldown;
        }
        else if (source != null && Random.value < dt * (.8f + 5f * Charge / settings.overchargeThreshold))
        {
            // 충전 중: 엘리트에서 플레이어 쪽으로 작은 전류가 튄다.
            Vector2 target = PlayerCenter(player) + new Vector2(Random.Range(-.3f, .3f), Random.Range(-.6f, .6f));
            SpawnBolt(settings, nearestCenter, target, .09f, true);
        }
        UpdateLoop(settings, player, inside);
        UpdateIndicator(settings, player);
        UpdateBolts(dt);
    }

    private void Discharge(EliteAffixSettingsSO settings, PlayerController player, EnemyEliteAffix source, Vector2 sourceCenter)
    {
        var info = source.AffixDamage(settings.overchargeDamage);
        Vector2 target = PlayerCenter(player);
        player.Health.TakeDamage(info, sourceCenter);
        SpawnBolt(settings, sourceCenter, target, .26f, false);
        if (SoundManager.Instance != null) SoundManager.Instance.PlaySound(settings.overchargeZapSound, target);
        Discharges++;
        LastDischargeDamage = info.damage;
    }

    private void UpdateLoop(EliteAffixSettingsSO settings, PlayerController player, int inside)
    {
        var sound = settings.overchargeLoopSound;
        if (inside > 0 && sound != null && sound.clip != null && SoundManager.Instance != null)
        {
            if (loop == null || !loop.IsValid) loop = SoundManager.Instance.PlayLoop(sound, PlayerCenter(player), player.transform);
            var source = loop != null && loop.IsValid ? loop.GetSource() : null;
            if (source != null) source.volume = sound.volume * (.25f + .75f * Mathf.Clamp01(Charge / settings.overchargeThreshold));
            return;
        }
        loop?.Stop();
        loop = null;
    }

    // 플레이어 둘레 누적 고리(위에서 시계 방향으로 찬다). 플레이어 아래에 두어 보간 표시와 함께 움직인다.
    private void UpdateIndicator(EliteAffixSettingsSO settings, PlayerController player)
    {
        float ratio = Mathf.Clamp01(Charge / settings.overchargeThreshold);
        if (player == null || ratio <= .01f)
        {
            if (indicator != null) indicator.Visible = false;
            return;
        }
        if (indicator == null || indicatorOwner != player.transform || indicator.Renderer == null)
        {
            if (indicator != null && indicator.Renderer != null) Destroy(indicator.Renderer.gameObject);
            indicatorOwner = player.transform;
            indicator = new EliteAuraQuad("EliteOverchargeCharge", indicatorOwner, settings.auraMaterial, 8, EliteAuraKind.PlayerCharge, 0f);
            indicator.Layout(Vector2.zero, new Vector2(2.9f, 2.9f), Vector2.zero);
            indicator.Style(settings.overchargeColor, settings.overchargeDeepColor, settings.auraIntensity, Vector2.one);
            indicatorOwner.GetComponentInParent<FixedMotionBody>()?.RefreshGraphics();
        }
        var transformOfIndicator = indicator.Transform;
        Vector3 lossy = indicatorOwner.lossyScale;
        transformOfIndicator.position = PlayerCenter(player);
        transformOfIndicator.rotation = Quaternion.identity;
        transformOfIndicator.localScale = new Vector3(2.9f * Sign(lossy.x) / Mathf.Max(.0001f, Mathf.Abs(lossy.x)),
            2.9f / Mathf.Max(.0001f, Mathf.Abs(lossy.y)), 1f);
        indicator.Set(EliteAuraQuad.ProgressId, ratio);
        indicator.Visible = true;
        indicator.Apply();
    }

    private static float Sign(float value) => value < 0f ? -1f : 1f;

    private void SpawnBolt(EliteAffixSettingsSO settings, Vector2 from, Vector2 to, float life, bool small)
    {
        Bolt bolt = null;
        foreach (var candidate in bolts)
            if (!candidate.quad.Visible) { bolt = candidate; break; }
        if (bolt == null)
        {
            bolt = new Bolt { quad = new EliteAuraQuad("Bolt", transform, settings.auraMaterial, 9, EliteAuraKind.Bolt, Random.value) };
            bolts.Add(bolt);
        }
        Vector2 delta = to - from;
        float length = Mathf.Max(.1f, delta.magnitude);
        var quadTransform = bolt.quad.Transform;
        bolt.quad.Layout(Vector2.zero, new Vector2(length + .5f, .9f), Vector2.zero);
        quadTransform.position = (Vector3)((from + to) * .5f);
        quadTransform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
        bolt.quad.Style(settings.overchargeColor, settings.overchargeDeepColor, settings.auraIntensity, Vector2.one);
        bolt.quad.Set(EliteAuraQuad.ParamId, new Vector4(small ? 1f : 0f, length, 0f, 0f));
        bolt.age = 0f;
        bolt.life = life;
        bolt.quad.SetAlpha(1f);
        bolt.quad.Visible = true;
        bolt.quad.Apply();
    }

    private void UpdateBolts(float dt)
    {
        foreach (var bolt in bolts)
        {
            if (!bolt.quad.Visible) continue;
            bolt.age += dt;
            if (bolt.age >= bolt.life) { bolt.quad.Visible = false; continue; }
            bolt.quad.SetAlpha(1f - bolt.age / bolt.life);
            bolt.quad.Apply();
        }
    }

    private void OnDestroy()
    {
        loop?.Stop();
        loop = null;
        if (indicator != null && indicator.Renderer != null) Destroy(indicator.Renderer.gameObject);
        if (instance == this) instance = null;
        Charge = 0f;
    }
}
