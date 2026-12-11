using UnityEngine;

/// <summary>
/// 구 로비 ↔ 훈련장을 오가는 광차의 외형(2026-12-08). 움직임은 MineCartTransitRide가 맡고, 여기서는 표시만 바꾼다.
/// - 원점 = 레일 위 바퀴 바닥 가운데. Player는 원점 위 deckLocal.y(DeckHeight — 차체 안쪽 바닥)에 선다.
/// - 바퀴는 지나간 거리만큼 돈다(회전만 — 기계 몸체는 늘이거나 줄이지 않는다).
/// - 전원: 전조등·차체 발광선. 경고등: 붉은 점멸. 불꽃: 가속·제동 때 바퀴에서 튄다.
/// - lights: 어둠 후처리의 광원 같은 Behaviour를 전원과 함께 켜고 끈다(형식에 묶이지 않게 Behaviour로 받는다).
/// - 제동(2026-12-09 폐광 2차 재설계 R3): SetBraking(true) 동안 붉은 경고등이 깜박임 대신 beaconBrake로 꾸준히 밝게 켜진다(던전 광차만 부른다).
/// - 진행 방향 전조등(2026-12-10 폐광 3차 G2): Lead(+1 = 원점 +x 끝이 앞장섬, −1 = 광석차 끝이 앞장섬)가 이끄는 쪽의 렌즈·원뿔만 전원을 따르고
///   반대쪽은 끈다(꺼진 렌즈 = 회색 유리). 앞 = headlight(빛줄기)·frontBeams(원뿔), 뒤 = rearHeadlight(렌즈)·rearBeams(원뿔).
///   기본 Lead는 +1이고 뒤 배열이 비어 있으면 SetLead는 아무것도 하지 않으므로, 부르지 않는 쪽은 지금 동작 그대로다.
///   지금 외형은 앞 렌즈가 차체 발광선(trim) 메시에 합쳐져 있어 Lead −1에도 앞 렌즈는 trim을 따른다(앞 빛줄기·원뿔만 꺼짐 — 최종 아트에서 앞 렌즈를 분리).
/// - 두 량 자세·치수 자리(G2): loco·oreCar가 비어 있으면(지금 한 량 외형) SetCarPoses·ResetPose는 무시하고 Deck은 원점 바로 위 deckLocal.y다.
///   치수 키(frontReach·rearReach·emptyTop·loadedTop·축 x)는 생성 도구가 지금 외형 경계에서 재어 넣는다. 두 량 노드는 조합 광차 단계에서 연결한다.
/// - 두 량 조합(폐광 3차 G8): 생성 도구(MineCartTransitSetup.RebuildCarConsist)가 기관차·광석차 노드(원점 = 연결 핀, +x = 기관차 쪽)를 만들고
///   바퀴 4개·몸·짐(load)·앞뒤 렌즈·원뿔·불꽃점을 그 아래에 둔다. 던전 광차는 SetCarPoses로 두 차량을 각자 레일 자세에 놓고, 정거장은 처음(직선) 자세를 쓴다.
///   Deck = 기관차 deckLocal(.52, 1.15), CargoWorld = 광석차 cargoLocal(−1.69, 2.0).
/// - 최종 아트(폐광 3차 B2): 몸·바퀴·렌즈·연결 고리는 Sprite다. 적재는 빈 광석차 그림(empty)을 끄고 적재 그림(load)을 켜는 통째 교체다.
///   부모가 거울 반전(Facing — 음수 배율)이면 mirrorRenderers를 _M 그림(빛 방향 왼쪽 위로 다시 그린 거울판)으로 바꾸고 flipX로 부모 반전을 상쇄한다
///   (flipX만으로 거울을 만들지 않는다 — 빛이 오른쪽 위로 뒤집힘). 연결 고리(link)는 두 차량 핀 가운데에 핀 방향으로 놓인다(늘이지 않음).
///   켜진 뒤 렌즈가 Sprite면 Lead에 따라 켜고 끈다(꺼짐 = 몸 그림의 회색 유리).
/// </summary>
[DisallowMultipleComponent]
public sealed class MineCartTransitCar : MonoBehaviour
{
    [SerializeField] private Transform[] wheels = System.Array.Empty<Transform>();
    [SerializeField, Min(.05f)] private float wheelRadius = .3f;
    [SerializeField, Tooltip("바퀴별 반지름(wheels와 같은 순서 — 폐광 3차 조합 광차는 기관차 .35·광석차 .2917). 비었거나 .05 미만인 칸은 wheelRadius")]
    private float[] wheelRadii = System.Array.Empty<float>();
    [SerializeField, Tooltip("탑승 발판(차체 안쪽 바닥) — 기관차 좌표. 기관차 노드가 없으면 원점 기준이고 Deck은 y만 쓴다(레일 위 원점에서 바닥까지)")]
    private Vector2 deckLocal = new Vector2(0f, .55f);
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

    [Header("진행 방향 전조등(폐광 3차)")]
    [SerializeField, Tooltip("광석차 끝 보조 전조등 렌즈. 이끄는 쪽이면 전원과 함께 밝아지고(trimOn), 아니면 꺼진 회색 유리(trimOff)")]
    private Renderer[] rearHeadlight = System.Array.Empty<Renderer>();
    [SerializeField, Tooltip("원점 +x 끝 전조등 원뿔 광원 — 이끄는 쪽이면 전원을 따른다")]
    private Behaviour[] frontBeams = System.Array.Empty<Behaviour>();
    [SerializeField, Tooltip("광석차 끝 보조 전조등 원뿔 광원 — 이끄는 쪽이면 전원을 따른다")]
    private Behaviour[] rearBeams = System.Array.Empty<Behaviour>();

    [Header("두 량 자세·치수(폐광 3차 — 노드가 비어 있으면 한 량 외형)")]
    [SerializeField, Tooltip("기관차 노드(비어 있으면 자세 API를 무시한다)")] private Transform loco;
    [SerializeField, Tooltip("광석차 노드(비어 있으면 자세 API를 무시한다)")] private Transform oreCar;
    [SerializeField, Tooltip("광석 더미(적재 표시). 비어 있으면 SetLoad는 상태만 바꾼다")] private GameObject load;
    [SerializeField, Tooltip("광석 통 입구(하역·적재 점) — 광석차 좌표. 광석차 노드가 없으면 원점 기준")]
    private Vector2 cargoLocal = new Vector2(0f, 1.2f);
    [SerializeField, Min(0f), Tooltip("원점에서 앞(+x) 끝까지(칸)")] private float frontReach = 1.54f;
    [SerializeField, Min(0f), Tooltip("원점에서 뒤(−x) 끝까지(칸)")] private float rearReach = 1.45f;
    [SerializeField, Min(0f), Tooltip("빈 차 꼭대기 높이(원점 기준)")] private float emptyTop = 1.94f;
    [SerializeField, Min(0f), Tooltip("적재했을 때 꼭대기 높이(원점 기준)")] private float loadedTop = 1.94f;
    [SerializeField, Tooltip("기관차 바퀴 축 x 두 개(원점 기준)")] private Vector2 locoAxles = new Vector2(-.7f, .7f);
    [SerializeField, Tooltip("광석차 바퀴 축 x 두 개(원점 기준)")] private Vector2 oreAxles = new Vector2(-.7f, .7f);

    [Header("최종 아트(폐광 3차 B2 — 비어 있으면 자리 표시 외형 동작)")]
    [SerializeField, Tooltip("적재 때 끄는 빈 광석차 그림. 비어 있으면 SetLoad는 load만 켜고 끈다")] private GameObject empty;
    [SerializeField, Tooltip("부모 거울 반전 때 _M 그림으로 바꾸고 flipX로 반전을 상쇄할 렌더러(normalSprites·mirrorSprites와 같은 순서)")]
    private SpriteRenderer[] mirrorRenderers = System.Array.Empty<SpriteRenderer>();
    [SerializeField] private Sprite[] normalSprites = System.Array.Empty<Sprite>();
    [SerializeField] private Sprite[] mirrorSprites = System.Array.Empty<Sprite>();
    [SerializeField, Tooltip("두 량 사이 연결 고리(원점 = 고리 가운데). 두 핀 가운데·핀 방향으로 놓는다")] private Transform link;
    [SerializeField, Tooltip("연결 고리 핀 — 기관차 좌표(기관차 뒤 끝)")] private Vector2 locoPin = new Vector2(-.039f, .5833f);
    [SerializeField, Tooltip("연결 고리 핀 — 광석차 좌표(광석차 앞 끝)")] private Vector2 orePin = new Vector2(-.35f, .5833f);

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private MaterialPropertyBlock block;
    private bool beaconsOn;
    private bool braking;
    private float beaconClock;
    private float sparkRate;
    private float lead = 1f;
    private bool restCaptured;
    private Vector3 locoRestPosition, oreRestPosition;
    private Quaternion locoRestRotation, oreRestRotation;
    private int mirrorState;   // 0 = 아직 안 맞춤, 1 = 정방향 그림, −1 = 거울판

    public float DeckHeight => deckLocal.y;
    /// <summary>탑승 발판(기관차 좌표 — 기관차 노드가 없으면 원점 기준).</summary>
    public Vector2 DeckLocal => deckLocal;
    /// <summary>광석 통 입구(광석차 좌표 — 광석차 노드가 없으면 원점 기준).</summary>
    public Vector2 CargoLocal => cargoLocal;
    /// <summary>기관차·광석차 노드(한 량 외형이면 null).</summary>
    public Transform LocoNode => loco;
    public Transform OreNode => oreCar;
    /// <summary>Player가 서는 차체 안쪽 바닥(월드). 기관차 노드가 없으면 지금처럼 원점 바로 위 deckLocal.y(차체 기울기와 무관).</summary>
    public Vector2 Deck => loco != null ? (Vector2)loco.TransformPoint(deckLocal) : (Vector2)transform.position + Vector2.up * deckLocal.y;
    /// <summary>탑승 발판 deckLocal을 기관차(없으면 이 외형) 좌표로 옮긴 월드점 — 기울기·거울 반전을 따른다.</summary>
    public Vector2 DeckWorld => (loco != null ? loco : transform).TransformPoint(deckLocal);
    /// <summary>광석 통 입구 cargoLocal을 광석차(없으면 이 외형) 좌표로 옮긴 월드점.</summary>
    public Vector2 CargoWorld => (oreCar != null ? oreCar : transform).TransformPoint(cargoLocal);
    /// <summary>반 차체 = 앞·뒤 끝 중 먼 쪽(원점 기준).</summary>
    public float HalfLength => Mathf.Max(frontReach, rearReach);
    public float FrontReach => frontReach;
    public float RearReach => rearReach;
    public float EmptyTop => emptyTop;
    public float LoadedTop => loadedTop;
    /// <summary>지금 꼭대기 높이(적재 표시 상태에 따라 빈 차·적재).</summary>
    public float Top => Loaded ? loadedTop : emptyTop;
    public Vector2 LocoAxles => locoAxles;
    public Vector2 OreAxles => oreAxles;
    public float WheelRadius => wheelRadius;
    public int WheelCount => wheels.Length;
    public Transform WheelAt(int index) => wheels[index];
    /// <summary>index번 바퀴 반지름(wheelRadii 칸이 없거나 .05 미만이면 wheelRadius).</summary>
    public float WheelRadiusAt(int index) => index < wheelRadii.Length && wheelRadii[index] >= .05f ? wheelRadii[index] : wheelRadius;
    /// <summary>기관차·광석차 노드가 모두 있어 두 량 자세를 쓸 수 있는지.</summary>
    public bool HasCarPoses => loco != null && oreCar != null;
    /// <summary>적재 표시 상태(SetLoad).</summary>
    public bool Loaded { get; private set; }
    /// <summary>앞장서는 끝(+1 = 원점 +x 끝, −1 = 광석차 끝). 기본 +1.</summary>
    public float Lead => lead;
    public bool Powered { get; private set; }
    /// <summary>제동 표시 중인지(검사용).</summary>
    public bool Braking => braking;
    /// <summary>지금까지 굴러간 거리(검사용, 앞 = +).</summary>
    public float Travel { get; private set; }
    /// <summary>지금 거울판(_M) 그림을 쓰는지(부모 거울 반전 — RefreshMirror가 맞춘 상태).</summary>
    public bool ShowingMirror => mirrorState < 0;
    public Transform Link => link;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        braking = false;
        SetPowered(false, 0f);
        SetBeacons(false);
        SetSparks(0f);
        RefreshMirror();
    }

    /// <summary>전조등·차체 발광선·광원을 켜고 끈다. 어둠 광원(DarknessLight)은 lightFade초에 걸쳐 밝아지고 어두워진다.</summary>
    public void SetPowered(bool on) => SetPowered(on, lightFade);

    public void SetPowered(bool on, float fade)
    {
        Powered = on;
        foreach (var r in trim) if (r != null) Tint(r, on ? trimOn : trimOff);
        foreach (var l in lights) SetLight(l, on, fade);
        ApplyLead(fade);
    }

    /// <summary>
    /// 진행 방향 전조등(폐광 3차 G2): direction ≥ 0이면 원점 +x 끝, 음수면 광석차 끝이 앞장선다. 이끄는 쪽 렌즈·원뿔만 전원을 따르고 반대쪽은 끈다.
    /// 뒤 전조등(rearHeadlight·rearBeams)이 없는 외형이면 아무것도 하지 않는다(늘 앞이 이끈다).
    /// </summary>
    public void SetLead(float direction)
    {
        if (rearHeadlight.Length == 0 && rearBeams.Length == 0) return;
        float next = direction < 0f ? -1f : 1f;
        if (next == lead) return;
        lead = next;
        ApplyLead(lightFade);
    }

    /// <summary>
    /// 두 차량 자세(폐광 3차 — 조합 광차가 부른다). 위치는 각 차량 원점의 월드 좌표, 각도는 그 차량 +x(기관차 쪽) 축의 월드 방향(도)이다.
    /// 부모가 거울 반전(Facing)·기울기(Tilt)여도 부모 좌표로 바꿔 넣는다. 기관차·광석차 노드가 없으면(한 량 외형) 무시한다.
    /// 표시 전용 노드라 충돌체가 없다(판정은 던전 광차 루트의 모터·피격 상자가 맡는다).
    /// </summary>
    public void SetCarPoses(Vector2 locoPos, float locoDeg, Vector2 orePos, float oreDeg)
    {
        if (loco == null || oreCar == null) return;
        CaptureRest();
        Place(loco, locoPos, locoDeg);
        Place(oreCar, orePos, oreDeg);
        PlaceLink();
    }

    /// <summary>두 차량을 처음(직선) 자세로 되돌린다. 정거장이 처음 상태로 쓴다. 노드가 없거나 자세를 바꾼 적이 없으면 그대로 둔다.</summary>
    public void ResetPose()
    {
        if (loco == null || oreCar == null || !restCaptured) return;
        loco.localPosition = locoRestPosition;
        loco.localRotation = locoRestRotation;
        oreCar.localPosition = oreRestPosition;
        oreCar.localRotation = oreRestRotation;
        PlaceLink();
    }

    /// <summary>
    /// 부모 거울 반전에 맞춰 그림을 고른다: 반전이면 _M 그림 + flipX(부모 반전 상쇄 — 화면에는 _M 그림 그대로), 아니면 원래 그림.
    /// 실행 중에는 LateUpdate가 바뀔 때만 부르고, 편집 검사는 직접 부른다.
    /// </summary>
    public void RefreshMirror()
    {
        var m = transform.localToWorldMatrix;
        int want = m.m00 * m.m11 - m.m01 * m.m10 < 0f ? -1 : 1;
        if (want == mirrorState) return;
        mirrorState = want;
        for (int i = 0; i < mirrorRenderers.Length; i++)
        {
            var r = mirrorRenderers[i];
            if (r == null) continue;
            var sprite = want < 0 ? (i < mirrorSprites.Length ? mirrorSprites[i] : null) : (i < normalSprites.Length ? normalSprites[i] : null);
            if (sprite == null) continue;
            r.sprite = sprite;
            r.flipX = want < 0;
        }
    }

    /// <summary>적재 표시(광석 더미)를 켜고 끈다. 노드가 없으면 상태(Loaded·Top)만 바꾼다.</summary>
    public void SetLoad(bool on)
    {
        Loaded = on;
        if (load != null) load.SetActive(on);
        if (empty != null) empty.SetActive(!on);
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
        for (int i = 0; i < wheels.Length; i++)
            if (wheels[i] != null) wheels[i].Rotate(0f, 0f, -dx / WheelRadiusAt(i) * Mathf.Rad2Deg, Space.Self);
    }

    private void LateUpdate()
    {
        if (mirrorRenderers.Length > 0) RefreshMirror();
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

    // 이끄는 쪽 렌즈·원뿔만 전원을 따르고 반대쪽은 끈다. Lead +1이면 지금 동작과 같다(앞 빛줄기·원뿔이 전원을 따르고 뒤는 늘 꺼짐).
    private void ApplyLead(float fade)
    {
        bool frontOn = Powered && lead >= 0f, rearOn = Powered && lead < 0f;
        foreach (var r in headlight) if (r != null) r.enabled = frontOn;
        foreach (var l in frontBeams) SetLight(l, frontOn, fade);
        foreach (var l in rearBeams) SetLight(l, rearOn, fade);
        foreach (var r in rearHeadlight)
        {
            if (r == null) continue;
            if (r is SpriteRenderer) r.enabled = rearOn;   // 최종 아트: 켜진 렌즈 그림을 켜고 끈다(꺼짐 = 몸 그림의 회색 유리)
            else Tint(r, rearOn ? trimOn : trimOff);
        }
    }

    // 어둠 광원은 켜 둔 채 SetOn으로 밝기를 부드럽게 바꾸고, 다른 Behaviour는 켜고 끈다.
    private static void SetLight(Behaviour light, bool on, float fade)
    {
        if (light == null) return;
        if (light is DarknessLight dark)
        {
            dark.enabled = true;
            dark.SetOn(on, fade);
        }
        else light.enabled = on;
    }

    // 연결 고리: 두 핀(기관차 뒤·광석차 앞) 가운데, 광석차 핀 → 기관차 핀 방향(조립 +x). 길이는 바꾸지 않는다.
    private void PlaceLink()
    {
        if (link == null || loco == null || oreCar == null) return;
        Vector3 a = loco.TransformPoint(locoPin), b = oreCar.TransformPoint(orePin);
        link.position = new Vector3((a.x + b.x) * .5f, (a.y + b.y) * .5f, link.position.z);
        Vector3 local = link.parent != null ? link.parent.InverseTransformVector(a - b) : a - b;
        link.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(local.y, local.x) * Mathf.Rad2Deg);
    }

    private void CaptureRest()
    {
        if (restCaptured) return;
        restCaptured = true;
        locoRestPosition = loco.localPosition;
        locoRestRotation = loco.localRotation;
        oreRestPosition = oreCar.localPosition;
        oreRestRotation = oreCar.localRotation;
    }

    // 월드 위치와 '+x 축의 월드 방향 각'을 부모 좌표로 바꿔 넣는다. InverseTransformVector는 음수 배율(거울 반전)을 반영한다.
    private static void Place(Transform node, Vector2 world, float degrees)
    {
        var axis = new Vector3(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad), 0f);
        Vector3 local = node.parent != null ? node.parent.InverseTransformVector(axis) : axis;
        node.position = new Vector3(world.x, world.y, node.position.z);
        node.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(local.y, local.x) * Mathf.Rad2Deg);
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
