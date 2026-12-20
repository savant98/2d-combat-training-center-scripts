using System;
using UnityEngine;

// 적 시각 부품의 관성 흔들림(질량-스프링-감쇠, 2026-12-19 광산 새 적 3차 검수 — 쇄석 크러셔 드릴·집게 크레인 집게 공용).
// 몸이 가속하면 매달린 부품이 늦게 따라오고, 목표를 살짝 지나쳤다 가라앉는다. 값의 단위는 쓰는 쪽이 정한다(각도·거리 등).
// - Step(가속도, dt): 목표 = 가속도 × perAcceleration(±max). 반-암시적 오일러를 dt × 120 하위 단계(1~8)로 나눠 푼다(PioneerRig 차체 서스펜션과 같은 계산).
// - Kick(속도): 충격(부딪힘·내리꽂기)을 스프링 속도에 더한다.
// - Meter: 이동 명령 속도(controller.Velocity 성분)의 프레임 차로 가속도를 재고 부드럽게 한다.
//   실제 Transform 이동을 미분하면 프레임마다 고정 단계 수가 달라 값이 튀므로 명령 속도를 쓴다.
// 시각 전용이다. 판정·이동에는 쓰지 않는다.
[Serializable]
public sealed class EnemyInertiaSpring
{
    [Tooltip("가속도 1(단위/s²)당 목표 값")]
    public float perAcceleration = .5f;
    [Tooltip("고유 진동수(Hz)")]
    [Min(.05f)] public float frequency = 1.5f;
    [Tooltip("감쇠비(1 = 지나치지 않음, 작을수록 오래 출렁임)")]
    [Range(0f, 2f)] public float damping = .25f;
    [Tooltip("목표 값 한도(결과는 이 값 × 1.3에서 자른다)")]
    [Min(0f)] public float max = 5f;

    [NonSerialized] private float value, velocity;

    public float Value => value;
    public float Velocity => velocity;

    public EnemyInertiaSpring() { }

    public EnemyInertiaSpring(float perAcceleration, float frequency, float damping, float max)
    {
        this.perAcceleration = perAcceleration;
        this.frequency = frequency;
        this.damping = damping;
        this.max = max;
    }

    /// <summary>가속도(단위/s²)를 받아 dt만큼 푼다. 가속이 없으면 0으로 가라앉는다.</summary>
    public void Step(float acceleration, float dt)
    {
        if (dt <= 0f) return;
        float target = Mathf.Clamp(acceleration * perAcceleration, -max, max);
        int steps = Mathf.Clamp(Mathf.CeilToInt(dt * 120f), 1, 8);
        float h = dt / steps;
        float w = Mathf.PI * 2f * Mathf.Max(.05f, frequency);
        for (int i = 0; i < steps; i++)
        {
            velocity += (w * w * (target - value) - 2f * damping * w * velocity) * h;
            value += velocity * h;
        }
        float limit = max * 1.3f;
        if (value > limit || value < -limit)
        {
            value = Mathf.Clamp(value, -limit, limit);
            velocity = 0f;
        }
    }

    /// <summary>스프링 속도에 충격을 더한다(단위/초).</summary>
    public void Kick(float impulse) => velocity += impulse;

    public void Reset()
    {
        value = 0f;
        velocity = 0f;
    }

    /// <summary>명령 속도 한 성분의 가속도 측정기. 첫 표본과 Reset 직후에는 0을 낸다.</summary>
    [Serializable]
    public sealed class Meter
    {
        [Tooltip("가속도를 부드럽게 따라가는 빠르기(초당)")]
        [Min(.1f)] public float smoothing = 12f;
        [Tooltip("한 프레임 가속도 한도(단위/s²) — 순간 이동·강제 정지 같은 튐을 자른다")]
        [Min(1f)] public float clamp = 2500f;

        [NonSerialized] private float last, smooth;
        [NonSerialized] private bool primed;

        public float Acceleration => smooth;

        public Meter() { }
        public Meter(float smoothing) { this.smoothing = smoothing; }

        public float Sample(float command, float dt)
        {
            if (dt <= 0f) return smooth;
            if (!primed) { last = command; primed = true; }
            float raw = Mathf.Clamp((command - last) / dt, -clamp, clamp);
            last = command;
            smooth = Mathf.Lerp(smooth, raw, 1f - Mathf.Exp(-smoothing * dt));
            return smooth;
        }

        /// <summary>다음 표본을 기준으로 다시 잡는다(방향 반전·순간 이동 때 튐 방지). keepSmooth = false면 부드럽게 한 값도 0으로.</summary>
        public void Reset(bool keepSmooth = false)
        {
            primed = false;
            if (!keepSmooth) smooth = 0f;
        }
    }
}
