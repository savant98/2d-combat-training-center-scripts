using System;
using UnityEngine;

// 최종훈련(Summit) Prop의 왕복·상승 움직임(DungeonPropMotion이 못 하는 것만 — 회전·깜박임·흐르는 빛은 DungeonPropMotion).
// - 왕복(Shuttle): 대상 Transform을 처음 자리 ↔ 처음 자리 + offset 사이로 사인 곡선을 따라 옮긴다(이동 표적·드론 뜸·라이다 점).
// - 상승(Rise): 대상을 처음 자리에서 위로 distance만큼 올리며 나타났다 흐려지고, 다시 처음 자리에서 시작한다(텔레포트 주사 고리).
//   gate(DungeonTeleporter)를 주면 그 상태에 맞춘다: 꺼짐(Dormant) 숨김 · 잠김(Locked) 흐리고 느리게 · 이동 중(Busy) 빠르게.
// - 위치·밝기만 바꾼다(크기 변형 없음 — 기계형 규칙). 물리 질의 없음. 화면에 보이는 동안만 움직인다.
// - Prefab 루트에 있으면 DungeonProp가 풀에서 꺼낼 때 처음 상태로 되돌리고(IDungeonPropPart), 자식(Variant 스킨)에 있으면 켜질 때 되돌린다.
[DisallowMultipleComponent]
public sealed class SummitPropMotion : MonoBehaviour, IDungeonPropPart
{
    [Serializable]
    public struct Shuttle
    {
        public Transform target;
        [Tooltip("처음 자리에서 가장 멀리 가는 거리(칸). 사인 곡선으로 −offset ~ +offset을 오간다.")] public Vector2 offset;
        [Min(.1f), Tooltip("한 번 왕복하는 시간(초).")] public float period;
        [Range(0f, 1f), Tooltip("주기 시작 위치(0~1).")] public float phase;
    }

    [Serializable]
    public struct Rise
    {
        public Transform target;
        [Tooltip("밝기를 바꿀 발광 Renderer(대상 아래).")] public Renderer[] renderers;
        [Tooltip("한 주기 동안 올라가는 거리(칸).")] public float distance;
        [Min(.1f), Tooltip("한 주기 시간(초).")] public float period;
        [Range(0f, 1f), Tooltip("주기 시작 위치(0~1) — 여러 고리를 엇갈리게.")] public float phase;
    }

    [SerializeField] private Shuttle[] shuttles = Array.Empty<Shuttle>();
    [SerializeField] private Rise[] rises = Array.Empty<Rise>();
    [SerializeField, Tooltip("상태를 따를 텔레포트(비우면 늘 켜짐).")] private DungeonTeleporter gate;
    [SerializeField, Tooltip("화면에 보이는지 확인할 Renderer.")] private Renderer[] visibilityProbes = Array.Empty<Renderer>();

    // 발광 재질(Wave/EnvironmentTheme)은 알파 블렌드라 밝기 0이면 검은 선으로 남는다 — 이 값보다 어두우면 Renderer를 끈다.
    private const float OffLevel = .03f;

    private Vector3[] shuttleHome = Array.Empty<Vector3>();
    private Vector3[] riseHome = Array.Empty<Vector3>();
    private DungeonPropGlow[] riseGlows = Array.Empty<DungeonPropGlow>();
    private bool[][] riseEnabled = Array.Empty<bool[]>();
    private bool[] riseOn = Array.Empty<bool>();
    private float clock;
    private bool cached;

    private void Awake() => Cache();

    private void OnEnable() => ResetPose();

    private void OnDisable() => RestorePose();

    private void Cache()
    {
        if (cached) return;
        cached = true;
        shuttleHome = new Vector3[shuttles.Length];
        for (int i = 0; i < shuttles.Length; i++) shuttleHome[i] = shuttles[i].target != null ? shuttles[i].target.localPosition : Vector3.zero;
        riseHome = new Vector3[rises.Length];
        riseGlows = new DungeonPropGlow[rises.Length];
        riseEnabled = new bool[rises.Length][];
        riseOn = new bool[rises.Length];
        for (int i = 0; i < rises.Length; i++)
        {
            riseHome[i] = rises[i].target != null ? rises[i].target.localPosition : Vector3.zero;
            var list = rises[i].renderers ?? Array.Empty<Renderer>();
            riseGlows[i] = new DungeonPropGlow(list);
            riseEnabled[i] = new bool[list.Length];
            for (int k = 0; k < list.Length; k++) riseEnabled[i][k] = list[k] != null && list[k].enabled;
            riseOn[i] = true;
        }
    }

    // 상승 고리 Renderer를 켜고 끈다(저장 때 꺼져 있던 것은 켜지 않는다).
    private void SetRiseVisible(int index, bool on)
    {
        if (riseOn[index] == on) return;
        riseOn[index] = on;
        var list = rises[index].renderers ?? Array.Empty<Renderer>();
        for (int k = 0; k < list.Length; k++)
            if (list[k] != null) list[k].enabled = on && riseEnabled[index][k];
    }

    public void OnPropSpawned(DungeonProp prop) => ResetPose();

    public void OnPropReturning(DungeonProp prop) => RestorePose();

    private void ResetPose()
    {
        Cache();
        clock = 0f;
        RestorePose();
    }

    // 저장된 자리·밝기로 되돌린다(풀로 돌아가거나 꺼질 때).
    private void RestorePose()
    {
        if (!cached) return;
        for (int i = 0; i < shuttles.Length; i++) if (shuttles[i].target != null) shuttles[i].target.localPosition = shuttleHome[i];
        for (int i = 0; i < rises.Length; i++)
        {
            if (rises[i].target != null) rises[i].target.localPosition = riseHome[i];
            riseGlows[i]?.Clear();
            SetRiseVisible(i, true);
        }
    }

    private bool Visible()
    {
        if (visibilityProbes == null || visibilityProbes.Length == 0) return true;
        foreach (var probe in visibilityProbes)
            if (probe != null && probe.isVisible) return true;
        return false;
    }

    private void Update()
    {
        if (!Visible()) return;
        Cache();
        float speed = 1f, level = 1f;
        if (gate != null)
        {
            switch (gate.State)
            {
                case DungeonTeleporter.PadState.Dormant: level = 0f; break;
                case DungeonTeleporter.PadState.Locked: level = .3f; speed = .5f; break;
                case DungeonTeleporter.PadState.Busy: speed = 2.2f; break;
            }
        }
        clock += Time.deltaTime * speed;
        for (int i = 0; i < shuttles.Length; i++)
        {
            var s = shuttles[i];
            if (s.target == null) continue;
            float wave = Mathf.Sin((clock / Mathf.Max(.1f, s.period) + s.phase) * Mathf.PI * 2f);
            s.target.localPosition = shuttleHome[i] + (Vector3)(s.offset * wave);
        }
        for (int i = 0; i < rises.Length; i++)
        {
            var r = rises[i];
            if (r.target == null) continue;
            float t = Mathf.Repeat(clock / Mathf.Max(.1f, r.period) + r.phase, 1f);
            r.target.localPosition = riseHome[i] + Vector3.up * (r.distance * t);
            // 아래에서 빠르게 나타나 위로 갈수록 흐려진다.
            float value = level * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / .15f)) * (1f - t);
            bool on = value > OffLevel;
            SetRiseVisible(i, on);
            if (on) riseGlows[i].Set(value);
        }
    }
}
