using UnityEngine;

/// <summary>
/// 구 로비의 크게 부서진 훈련 메뉴 장치(표시 전용, 2026-12-11 폐광 3차 누락 보완 A1 — 2차 혼합안 H 승인 시안, 4차·5차 장면에서도 승인).
/// 몸체·정적 발광(흰 주 외곽·TR·붉은 렌즈와 표적)은 Sprite 그대로 두고, 움직이는 발광의 세기만 여기서 바꾼다. 판정·이동과는 무관하다.
/// 메뉴는 OldLobbyTrainingTerminal이 연다(이 장치는 메뉴가 열렸는지만 읽는다).
/// - TRAINING의 'A': 대기 세기(시안 순간 값 .28)에 머물다 가끔 낡은 네온처럼 켜졌다(1) 꺼졌다(0)를 짧게 되풀이한다.
/// - 홀로그램: 일부 호만 남은 표적 홀로그램이 지직인다(세기 흔들림·잠깐 꺼짐·띠 밀림 = 옆으로 잠깐 밀림, 크기 변형 없음).
///   메뉴가 열려 있으면 흔들림 없이 밝게 선다(장치가 메뉴를 송출하는 중).
/// - 끊긴 전선 불꽃 5곳: 자리마다 따로 짧게 터지고(0.05~0.16초) 쉰다. 터질 때마다 전선 끝을 중심으로 조금 돌려 모양을 바꾸고,
///   자리마다 붙은 실시간 광원(StationSpark 묶음)이 함께 깜박인다(쉬는 동안은 불씨 세기).
/// 그림·자리·광원 값은 tools/Unity/OldLobbyTrainingDeviceSetup.cs가 Prefab에 넣는다.
/// 크게 부서진 업그레이드·자율훈련장 장치(2026-12-12 B3, tools/Unity/OldLobbyBrokenStationSetup.cs)도 이 컴포넌트를 불꽃만 채워 쓴다
/// (간판 글자·홀로그램·단말기는 비움 — 비어 있으면 그 부분은 건너뛴다. 광원은 앞쪽 불꽃에만 있을 수 있다).
/// </summary>
[DisallowMultipleComponent]
public sealed class OldLobbyTrainingDevice : MonoBehaviour
{
    [SerializeField, Tooltip("메뉴를 여는 단말기(메뉴가 열렸는지 읽는다). 비우면 늘 닫힌 것으로 본다")] private OldLobbyTrainingTerminal terminal;

    [Header("TRAINING의 'A'")]
    [SerializeField] private Renderer signA;
    [SerializeField, Range(0f, 1f), Tooltip("평소 세기(시안 순간 값)")] private float signIdle = .28f;
    [SerializeField, Tooltip("깜박임 사이 쉬는 시간(초, 최소·최대)")] private Vector2 signRest = new Vector2(2.2f, 6.5f);
    [SerializeField, Tooltip("한 번 깜박일 때 걸리는 시간(초, 최소·최대)")] private Vector2 signBurst = new Vector2(.25f, .6f);

    [Header("홀로그램")]
    [SerializeField] private Renderer hologram;
    [SerializeField, Tooltip("표적 붉은빛(실시간 광원)")] private DarknessLight hologramLight;
    [SerializeField, Range(0f, 1f), Tooltip("메뉴가 닫혀 있을 때 평소 세기")] private float hologramIdle = .85f;
    [SerializeField, Tooltip("잠깐 꺼짐·띠 밀림 사이 시간(초, 최소·최대)")] private Vector2 glitchRest = new Vector2(1.2f, 3.6f);
    [SerializeField, Min(0f), Tooltip("띠 밀림 거리(칸)")] private float glitchShift = .05f;

    [Header("끊긴 전선 불꽃")]
    [SerializeField] private Renderer[] sparks;
    [SerializeField, Tooltip("불꽃 자리마다 광원(같은 순서)")] private DarknessLight[] sparkLights;
    [SerializeField, Tooltip("터짐 사이 쉬는 시간(초, 최소·최대)")] private Vector2 sparkRest = new Vector2(.45f, 2.4f);
    [SerializeField, Tooltip("한 번 터지는 시간(초, 최소·최대)")] private Vector2 sparkBurst = new Vector2(.05f, .16f);
    [SerializeField, Range(0f, 30f), Tooltip("터질 때마다 돌리는 각도(±도)")] private float sparkTwist = 14f;
    [SerializeField, Range(0f, 1f), Tooltip("쉬는 동안 광원 세기(불씨, 광원 묶음 세기 대비)")] private float sparkEmber = .3f;

    private const int SignIndex = 0, HologramIndex = 1, SparkStart = 2;
    private FacilityLights lights;
    private System.Random random;
    private float signNext, signEnd, signToggle;
    private bool signOn;
    private float glitchNext, glitchEnd;
    private Vector3 hologramHome;
    private float[] sparkNext, sparkEnd, sparkLightBase;
    private Quaternion[] sparkHome;
    private float hologramLightBase;

    public bool MenuOpen => terminal != null && terminal.Menu != null && terminal.Menu.IsOpen;
    public float SignLevel { get; private set; }
    public float HologramLevel { get; private set; }
    public int SparkCount => sparks != null ? sparks.Length : 0;
    public int SparkBursts { get; private set; }
    public int SignFlickers { get; private set; }
    public int HologramGlitches { get; private set; }
    public float SparkLevel(int index) => sparkLevels != null && index >= 0 && index < sparkLevels.Length ? sparkLevels[index] : 0f;
    public OldLobbyTrainingTerminal Terminal => terminal;

    private float[] sparkLevels;

    private void Awake()
    {
        int count = sparks != null ? sparks.Length : 0;
        var targets = new Renderer[SparkStart + count];
        targets[SignIndex] = signA;
        targets[HologramIndex] = hologram;
        for (int i = 0; i < count; i++) targets[SparkStart + i] = sparks[i];
        lights = new FacilityLights(targets);
        sparkNext = new float[count];
        sparkEnd = new float[count];
        sparkLevels = new float[count];
        sparkHome = new Quaternion[count];
        sparkLightBase = new float[count];
        for (int i = 0; i < count; i++)
        {
            sparkHome[i] = sparks[i] != null ? sparks[i].transform.localRotation : Quaternion.identity;
            var light = Light(i);
            sparkLightBase[i] = light != null ? light.Intensity : 0f;
        }
        if (hologram != null) hologramHome = hologram.transform.localPosition;
        hologramLightBase = hologramLight != null ? hologramLight.Intensity : 0f;
    }

    private void OnEnable()
    {
        // 장치마다 다른 무늬(같은 방에 여러 대가 있어도 함께 깜박이지 않는다).
        random = new System.Random(unchecked(GetInstanceID() * 7919 + 17));
        float now = Time.time;
        signNext = now + Range(signRest) * .5f;
        signEnd = 0f;
        signOn = false;
        glitchNext = now + Range(glitchRest);
        glitchEnd = 0f;
        for (int i = 0; i < SparkCount; i++)
        {
            sparkNext[i] = now + Range(sparkRest) * (float)random.NextDouble();
            sparkEnd[i] = 0f;
        }
        Tick(now);
    }

    private void OnDisable()
    {
        lights?.Restore();
        if (hologram != null) hologram.transform.localPosition = hologramHome;
        for (int i = 0; i < SparkCount; i++)
            if (sparks[i] != null) sparks[i].transform.localRotation = sparkHome[i];
    }

    private void Update() => Tick(Time.time);

    private void Tick(float now)
    {
        if (lights == null) return;
        TickSign(now);
        TickHologram(now);
        for (int i = 0; i < SparkCount; i++) TickSpark(i, now);
    }

    // 'A': 평소 대기 세기 → 가끔 40~110ms 간격으로 켜짐(1)·꺼짐(0)을 되풀이한다.
    private void TickSign(float now)
    {
        if (signA == null) return;
        float level = signIdle * (.92f + .08f * Noise(now * 3.1f, 1));
        if (now >= signNext && signEnd <= 0f)
        {
            signEnd = now + Range(signBurst);
            signToggle = now;
            signOn = true;
            SignFlickers++;
        }
        if (signEnd > 0f)
        {
            if (now >= signEnd)
            {
                signEnd = 0f;
                signNext = now + Range(signRest);
            }
            else
            {
                if (now >= signToggle)
                {
                    signOn = !signOn;
                    signToggle = now + Mathf.Lerp(.04f, .11f, (float)random.NextDouble());
                }
                level = signOn ? 1f : 0f;
            }
        }
        SignLevel = level;
        lights.SetOne(SignIndex, level);
    }

    // 홀로그램: 닫혀 있으면 흔들리다 가끔 잠깐 꺼지며 띠가 밀린다. 메뉴가 열려 있으면 안정.
    private void TickHologram(float now)
    {
        if (hologram == null) return;
        float level;
        Vector3 offset = Vector3.zero;
        if (MenuOpen)
        {
            level = .96f + .04f * Noise(now * 9f, 2);
            glitchEnd = 0f;
            glitchNext = Mathf.Max(glitchNext, now + glitchRest.x);
        }
        else
        {
            level = hologramIdle * (.82f + .18f * Noise(now * 7.3f, 2));
            if (now >= glitchNext && glitchEnd <= 0f)
            {
                glitchEnd = now + Mathf.Lerp(.06f, .16f, (float)random.NextDouble());
                HologramGlitches++;
            }
            if (glitchEnd > 0f)
            {
                if (now >= glitchEnd)
                {
                    glitchEnd = 0f;
                    glitchNext = now + Range(glitchRest);
                }
                else
                {
                    level *= .25f;
                    offset.x = (random.NextDouble() < .5 ? -1f : 1f) * glitchShift;
                }
            }
        }
        hologram.transform.localPosition = hologramHome + offset;
        HologramLevel = level;
        lights.SetOne(HologramIndex, level);
        if (hologramLight != null) hologramLight.Intensity = hologramLightBase * Mathf.Lerp(.7f, 1f, level);
    }

    // 불꽃: 쉬다가 짧게 터진다(터지는 동안 매 프레임 세기가 흔들린다). 터질 때마다 전선 끝을 중심으로 조금 돌린다.
    private void TickSpark(int i, float now)
    {
        var spark = sparks[i];
        if (spark == null) return;
        float level = 0f;
        if (sparkEnd[i] <= 0f && now >= sparkNext[i])
        {
            sparkEnd[i] = now + Range(sparkBurst);
            float twist = Mathf.Lerp(-sparkTwist, sparkTwist, (float)random.NextDouble());
            spark.transform.localRotation = sparkHome[i] * Quaternion.Euler(0f, 0f, twist);
            SparkBursts++;
        }
        if (sparkEnd[i] > 0f)
        {
            if (now >= sparkEnd[i])
            {
                sparkEnd[i] = 0f;
                sparkNext[i] = now + Range(sparkRest);
            }
            else level = Mathf.Lerp(.55f, 1f, (float)random.NextDouble());
        }
        sparkLevels[i] = level;
        lights.SetOne(SparkStart + i, level);
        var light = Light(i);
        if (light != null) light.Intensity = sparkLightBase[i] * Mathf.Max(sparkEmber, level);
    }

    private DarknessLight Light(int i) => sparkLights != null && i < sparkLights.Length ? sparkLights[i] : null;

    private float Range(Vector2 range) => Mathf.Lerp(range.x, range.y, (float)random.NextDouble());

    private static float Noise(float t, int seed) => Mathf.PerlinNoise(t, seed * 13.37f);
}
