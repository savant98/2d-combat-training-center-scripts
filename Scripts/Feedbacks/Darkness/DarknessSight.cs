using System.Collections.Generic;
using UnityEngine;

// Player 시야 반경 배수의 시간 부스트(2026-12-08). 조명탄처럼 잠깐 시야를 넓히는 연출이 Boost로 요청하고,
// DarknessPass가 Volume 시야 반경에 Current를 곱해 0번 광원(Player 시야)의 반경으로 쓴다.
// - 부스트 하나: fadeIn초 동안 1 → multiplier로 오르고 duration초 유지한 뒤 fadeOut초 동안 1로 돌아온다(끝나면 목록에서 빠진다).
// - 여러 부스트가 겹치면 넓히는 것(1 이상) 중 가장 큰 배수 × 좁히는 것(1 미만) 중 가장 작은 배수를 쓴다(같은 방향끼리 더하지 않는다).
// - 시간은 게임 시간(Time.time)이라 일시정지(timeScale 0) 중에는 남은 시간이 줄지 않는다.
public static class DarknessSight
{
    private struct Entry
    {
        public float multiplier, start, fadeIn, hold, fadeOut;
    }

    private static readonly List<Entry> entries = new();
    private static int evaluatedFrame = -1;
    private static float current = 1f;

    /// <summary>지금 시야 반경 배수(부스트가 없으면 1).</summary>
    public static float Current
    {
        get
        {
            Evaluate();
            return current;
        }
    }

    /// <summary>아직 끝나지 않은 부스트 수.</summary>
    public static int ActiveCount
    {
        get
        {
            Evaluate();
            return entries.Count;
        }
    }

    // Domain Reload를 끈 Play 설정에서도 이전 Play의 부스트가 남지 않게 한다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Clear();

    /// <summary>
    /// 시야 반경을 multiplier배로 바꾼다: fadeIn초 동안 오르고 duration초 유지한 뒤 fadeOut초 동안 1로 돌아온다.
    /// 예) 조명탄 DarknessSight.Boost(2f, 20f, 3f) — 20초 동안 2배, 그 뒤 3초에 걸쳐 원래대로.
    /// </summary>
    public static void Boost(float multiplier, float duration, float fadeOut, float fadeIn = 0.2f)
    {
        if (multiplier <= 0f || Mathf.Approximately(multiplier, 1f))
            return;

        var entry = new Entry
        {
            multiplier = multiplier,
            start = Time.time,
            fadeIn = Mathf.Max(0f, fadeIn),
            hold = Mathf.Max(0f, duration),
            fadeOut = Mathf.Max(0f, fadeOut),
        };
        if (entry.fadeIn + entry.hold + entry.fadeOut <= 0f)
            return;

        entries.Add(entry);
        evaluatedFrame = -1;
    }

    /// <summary>모든 부스트를 바로 끝낸다(사망·방 이탈 등).</summary>
    public static void Clear()
    {
        entries.Clear();
        evaluatedFrame = -1;
        current = 1f;
    }

    private static void Evaluate()
    {
        if (evaluatedFrame == Time.frameCount)
            return;

        evaluatedFrame = Time.frameCount;
        float now = Time.time;
        float widen = 1f, narrow = 1f;
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            var entry = entries[i];
            float age = now - entry.start;
            if (age >= entry.fadeIn + entry.hold + entry.fadeOut)
            {
                entries.RemoveAt(i);
                continue;
            }

            float weight;
            if (age < entry.fadeIn)
                weight = Smooth(age / entry.fadeIn);
            else if (age < entry.fadeIn + entry.hold)
                weight = 1f;
            else
                weight = 1f - Smooth((age - entry.fadeIn - entry.hold) / Mathf.Max(0.0001f, entry.fadeOut));

            float value = Mathf.LerpUnclamped(1f, entry.multiplier, weight);
            if (entry.multiplier > 1f)
                widen = Mathf.Max(widen, value);
            else
                narrow = Mathf.Min(narrow, value);
        }

        current = widen * narrow;
    }

    private static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }
}
