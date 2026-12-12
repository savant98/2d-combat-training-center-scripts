using UnityEngine;

/// <summary>
/// 구 로비 낡은 발판의 깜박이는 네온 잔해(표시 전용, 2026-12-11 폐광 3차 누락 보완 A2 — 2차 '네온 81% 꺼짐' 승인안).
/// 대부분 꺼진 발판 네온 가운데 '깜박임 칸' 타일과 OneWay 흰 윗선의 깜박이는 토막만 세기를 바꾼다. 판정·이동과는 무관하다.
/// - 평소: 대상마다 정한 대기 세기(idle) 근처에서 아주 약하게 흔들린다(타일 = 1, OneWay 토막 = 시안 순간 값 .32/.95).
/// - 가끔: 낡은 네온처럼 짧은 동안(0.25~0.7초) 켜짐(1)·꺼짐(0)을 40~120ms 간격으로 되풀이한다. 대상마다 따로 쉰다.
/// 세기는 FacilityLights(발광 재질 _Intensity 배수)로 바꾼다. 그림·대상 목록은 tools/Unity/OldLobbyLayoutSetup.cs가 넣는다.
/// </summary>
[DisallowMultipleComponent]
public sealed class OldLobbyNeonFlicker : MonoBehaviour
{
    [SerializeField, Tooltip("깜박이는 발광 Renderer(발광 재질)")] private Renderer[] targets;
    [SerializeField, Tooltip("대상마다 평소 세기(같은 순서, 비면 1)")] private float[] idle;
    [SerializeField, Tooltip("깜박임 사이 쉬는 시간(초, 최소·최대)")] private Vector2 rest = new Vector2(1.6f, 5.5f);
    [SerializeField, Tooltip("한 번 깜박일 때 걸리는 시간(초, 최소·최대)")] private Vector2 burst = new Vector2(.25f, .7f);

    private FacilityLights lights;
    private System.Random random;
    private float[] next, end, toggle;
    private bool[] on;

    public int Count => targets != null ? targets.Length : 0;
    public int Bursts { get; private set; }
    public float Level(int index) => levels != null && index >= 0 && index < levels.Length ? levels[index] : 0f;

    private float[] levels;

    private void Awake()
    {
        lights = new FacilityLights(targets);
        int count = Count;
        next = new float[count];
        end = new float[count];
        toggle = new float[count];
        on = new bool[count];
        levels = new float[count];
    }

    private void OnEnable()
    {
        // 방마다 다른 무늬(같은 무늬가 동시에 깜박이지 않게)
        random = new System.Random(unchecked(GetInstanceID() * 7919 + 31));
        float now = Time.time;
        for (int i = 0; i < Count; i++)
        {
            next[i] = now + Range(rest) * (float)random.NextDouble();
            end[i] = 0f;
        }
        Tick(now);
    }

    private void OnDisable() => lights?.Restore();

    private void Update() => Tick(Time.time);

    private void Tick(float now)
    {
        if (lights == null) return;
        for (int i = 0; i < Count; i++)
        {
            if (targets[i] == null) continue;
            float baseLevel = idle != null && i < idle.Length ? idle[i] : 1f;
            float level = baseLevel * (.9f + .1f * Mathf.PerlinNoise(now * 2.3f, i * 1.7f));
            if (end[i] <= 0f && now >= next[i])
            {
                end[i] = now + Range(burst);
                toggle[i] = now;
                on[i] = false;
                Bursts++;
            }
            if (end[i] > 0f)
            {
                if (now >= end[i])
                {
                    end[i] = 0f;
                    next[i] = now + Range(rest);
                }
                else
                {
                    if (now >= toggle[i])
                    {
                        on[i] = !on[i];
                        toggle[i] = now + Mathf.Lerp(.04f, .12f, (float)random.NextDouble());
                    }
                    level = on[i] ? 1f : 0f;
                }
            }
            levels[i] = level;
            lights.SetOne(i, level);
        }
    }

    private float Range(Vector2 range) => Mathf.Lerp(range.x, range.y, (float)random.NextDouble());
}
