using UnityEngine;

/// <summary>
/// 광차 도착 곡선(2026-12-11 폐광 3차 G6b — 구 로비 광차 호출 컷씬). 물리 질의가 없는 순수 계산이다.
/// 대기 거리 D를 순항 속도 v0로 달리다 마지막 제동 거리 B를 등감속(a = v0²/2B)해 끝점에서 정확히 멈춘다(넘침 없음).
/// - 순항 시간 t1 = (D − B)/v0, 제동 시간 2B/v0, 전체 = t1 + 2B/v0.
/// - 남은 거리: t ≤ t1이면 D − v0·t, 그 뒤는 B − (v0·τ − ½·a·τ²)(τ = t − t1). Duration에서 0, Speed(Duration)도 0이다.
/// 정거장 도착 실행자(MineCartStation.ArriveSequence)의 곡선과 같은 식·같은 범위 제한을 쓴다(값이 다르면 둘을 함께 고친다).
/// </summary>
public readonly struct MineCartArrivalProfile
{
    /// <summary>대기 자리에서 정박대까지(칸, 최소 .01).</summary>
    public readonly float Distance;
    /// <summary>순항 속도(칸/초, 최소 .1).</summary>
    public readonly float Cruise;
    /// <summary>제동 거리(칸, .01 ~ Distance).</summary>
    public readonly float Brake;

    public MineCartArrivalProfile(float distance, float cruise, float brake)
    {
        Distance = Mathf.Max(.01f, distance);
        Cruise = Mathf.Max(.1f, cruise);
        Brake = Mathf.Clamp(brake, .01f, Distance);
    }

    /// <summary>제동을 시작하는 시각(초) = (D − B)/v0.</summary>
    public float BrakeStart => (Distance - Brake) / Cruise;
    /// <summary>제동에 걸리는 시간(초) = 2B/v0.</summary>
    public float BrakeTime => 2f * Brake / Cruise;
    /// <summary>출발에서 정지까지(초).</summary>
    public float Duration => BrakeStart + BrakeTime;
    /// <summary>제동 감속도(칸/초²) = v0²/2B.</summary>
    public float Deceleration => Cruise * Cruise / (2f * Brake);

    /// <summary>t초 뒤 정박대까지 남은 거리(칸). 0 이전은 D, Duration 이후는 0.</summary>
    public float Remaining(float t)
    {
        float cruiseTime = BrakeStart;
        if (t <= cruiseTime) return Distance - Cruise * Mathf.Max(0f, t);
        float tau = Mathf.Min(t - cruiseTime, BrakeTime);
        return Mathf.Max(0f, Brake - (Cruise * tau - .5f * Deceleration * tau * tau));
    }

    /// <summary>t초의 속도(칸/초). 출발 전(t &lt; 0)과 Duration 이후는 0.</summary>
    public float Speed(float t)
    {
        if (t < 0f || t >= Duration) return 0f;
        if (t <= BrakeStart) return Cruise;
        return Mathf.Max(0f, Cruise - Deceleration * (t - BrakeStart));
    }

    /// <summary>t초에 제동 중인가(BrakeStart ≤ t &lt; Duration).</summary>
    public bool IsBraking(float t) => t >= BrakeStart && t < Duration;
}
