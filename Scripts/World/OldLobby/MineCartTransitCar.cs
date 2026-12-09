using UnityEngine;

/// <summary>
/// 구 로비 ↔ 훈련장을 오가는 광차의 외형(2026-12-08). 움직임은 MineCartTransitRide가 맡고, 여기서는 표시만 바꾼다.
/// - 원점 = 레일 위 바퀴 바닥 가운데. Player는 원점 위 deckHeight(차체 안쪽 바닥)에 선다.
/// - 바퀴는 지나간 거리만큼 돈다(회전만 — 기계 몸체는 늘이거나 줄이지 않는다).
/// - 전원: 전조등·차체 발광선. 경고등: 붉은 점멸. 불꽃: 가속·제동 때 바퀴에서 튄다.
/// - lights: 어둠 후처리의 광원 같은 Behaviour를 전원과 함께 켜고 끈다(형식에 묶이지 않게 Behaviour로 받는다).
/// - 제동(2026-12-09 폐광 2차 재설계 R3): SetBraking(true) 동안 붉은 경고등이 깜박임 대신 beaconBrake로 꾸준히 밝게 켜진다(던전 광차만 부른다).
/// </summary>
[DisallowMultipleComponent]
public sealed class MineCartTransitCar : MonoBehaviour
{
    [SerializeField] private Transform[] wheels = System.Array.Empty<Transform>();
    [SerializeField, Min(.05f)] private float wheelRadius = .3f;
    [SerializeField, Min(0f), Tooltip("레일 위 원점에서 차체 안쪽 바닥까지")] private float deckHeight = .55f;
    [SerializeField, Tooltip("전원과 함께 켜지는 빛(전조등 빛줄기 등)")] private Renderer[] headlight = System.Array.Empty<Renderer>();
    [SerializeField, Tooltip("전원이 들어오면 밝아지는 차체 발광선")] private Renderer[] trim = System.Array.Empty<Renderer>();
    [SerializeField, Tooltip("붉은 경고등(점멸)")] private Renderer[] beacons = System.Array.Empty<Renderer>();
    [SerializeField] private ParticleSystem[] sparks = System.Array.Empty<ParticleSystem>();
    [SerializeField, Tooltip("전원과 함께 켜고 끄는 광원(어둠 후처리 광원 등)")] private Behaviour[] lights = System.Array.Empty<Behaviour>();
    [SerializeField, Min(0f), Tooltip("어둠 광원이 켜지고 꺼지는 시간(초)")] private float lightFade = .3f;
    [SerializeField, ColorUsage(true, true)] private Color trimOff = new Color(.32f, .34f, .36f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color trimOn = new Color(2.1f, 2.25f, 2.4f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color beaconOn = new Color(3.4f, .22f, .16f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color beaconOff = new Color(.18f, .02f, .02f, 1f);
    [SerializeField, Min(.1f)] private float beaconPeriod = .55f;
    [SerializeField, ColorUsage(true, true), Tooltip("제동하는 동안 붉은 경고등을 이 색으로 꾸준히 밝힌다(2차 재설계 R3).")]
    private Color beaconBrake = new Color(6.5f, .42f, .3f, 1f);

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private MaterialPropertyBlock block;
    private bool beaconsOn;
    private bool braking;
    private float beaconClock;
    private float sparkRate;

    public float DeckHeight => deckHeight;
    /// <summary>Player가 서는 차체 안쪽 바닥(월드).</summary>
    public Vector2 Deck => (Vector2)transform.position + Vector2.up * deckHeight;
    public bool Powered { get; private set; }
    /// <summary>제동 표시 중인지(검사용).</summary>
    public bool Braking => braking;
    /// <summary>지금까지 굴러간 거리(검사용, 앞 = +).</summary>
    public float Travel { get; private set; }

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        braking = false;
        SetPowered(false, 0f);
        SetBeacons(false);
        SetSparks(0f);
    }

    /// <summary>전조등·차체 발광선·광원을 켜고 끈다. 어둠 광원(DarknessLight)은 lightFade초에 걸쳐 밝아지고 어두워진다.</summary>
    public void SetPowered(bool on) => SetPowered(on, lightFade);

    public void SetPowered(bool on, float fade)
    {
        Powered = on;
        foreach (var r in headlight) if (r != null) r.enabled = on;
        foreach (var r in trim) if (r != null) Tint(r, on ? trimOn : trimOff);
        foreach (var l in lights)
        {
            if (l == null) continue;
            if (l is DarknessLight dark)
            {
                dark.enabled = true;
                dark.SetOn(on, fade);
            }
            else l.enabled = on;
        }
    }

    public void SetBeacons(bool on)
    {
        beaconsOn = on;
        beaconClock = 0f;
        if (braking) ApplyBrake();
        else ApplyBeacons(on);
    }

    /// <summary>제동 표시(2차 재설계 R3): 켜면 붉은 경고등이 더 밝게 꾸준히, 끄면 다시 경고등 상태(점멸·꺼짐)로. 같은 값이면 아무것도 하지 않는다.</summary>
    public void SetBraking(bool on)
    {
        if (braking == on) return;
        braking = on;
        if (on) ApplyBrake();
        else ApplyBeacons(beaconsOn && Mathf.Repeat(beaconClock, beaconPeriod) < beaconPeriod * .5f);
    }

    /// <summary>바퀴 불꽃 세기(0 = 끔, 1 = 최대).</summary>
    public void SetSparks(float strength)
    {
        strength = Mathf.Clamp01(strength);
        if (Mathf.Approximately(strength, sparkRate)) return;
        sparkRate = strength;
        foreach (var ps in sparks)
        {
            if (ps == null) continue;
            var emission = ps.emission;
            emission.enabled = strength > .01f;
            emission.rateOverTimeMultiplier = Mathf.Lerp(0f, 90f, strength);
            if (strength > .01f && !ps.isPlaying) ps.Play();
        }
    }

    /// <summary>지나간 거리만큼 바퀴를 돌린다(dx: 오른쪽 = +).</summary>
    public void AddTravel(float dx)
    {
        Travel += dx;
        float degrees = -dx / wheelRadius * Mathf.Rad2Deg;
        foreach (var w in wheels) if (w != null) w.Rotate(0f, 0f, degrees, Space.Self);
    }

    private void Update()
    {
        if (!beaconsOn || braking) return;
        beaconClock += Time.deltaTime;
        ApplyBeacons(Mathf.Repeat(beaconClock, beaconPeriod) < beaconPeriod * .5f);
    }

    private void ApplyBeacons(bool lit)
    {
        foreach (var r in beacons) if (r != null) Tint(r, lit ? beaconOn : beaconOff);
    }

    private void ApplyBrake()
    {
        foreach (var r in beacons) if (r != null) Tint(r, beaconBrake);
    }

    private void Tint(Renderer r, Color color)
    {
        block ??= new MaterialPropertyBlock();
        r.GetPropertyBlock(block);
        var m = r.sharedMaterial;
        if (m != null && m.HasProperty(BaseColorId)) block.SetColor(BaseColorId, color);
        block.SetColor(ColorId, color);
        r.SetPropertyBlock(block);
    }
}
