using UnityEngine;

// 헤비 펜서 바닥 충격파 표시 개체(표시 전용 — 판정은 HeavyFencerShockwave가 모터로 한다).
// 두 파면(Back·Forward)이 판정과 같은 이동 식(HeavyFencerShockwave.Front)으로 바닥을 따라 퍼진다. 파면마다 붙은 입자는 월드 공간이라
// 지나간 자리에 불길·흙먼지·균열 빛이 남는다. 끝(벽·발판 끝·최대 거리)에 닿은 파면은 방출을 멈추고 남은 입자가 스스로 사라진다.
// 패턴이 한 번 만들어 두고(Instantiate) 내려찍을 때마다 Play로 다시 쓴다.
public sealed class HeavyFencerShockwaveVisual : MonoBehaviour
{
    [SerializeField] private Transform backFront;
    [SerializeField] private Transform forwardFront;
    [Tooltip("파면마다 켜고 끄는 입자(월드 공간)입니다.")]
    [SerializeField] private ParticleSystem[] backSystems = new ParticleSystem[0];
    [SerializeField] private ParticleSystem[] forwardSystems = new ParticleSystem[0];

    private Vector2 origin;
    private int facing = 1;
    private float backLimit, forwardLimit, startOffset, startSpeed, acceleration, maxSpeed, startedAt;
    private bool playing, backEnded, forwardEnded;

    public bool Playing => playing;
    /// <summary>검증용: 지금 두 파면의 거리(칸, origin 기준).</summary>
    public float BackDistance { get; private set; }
    public float ForwardDistance { get; private set; }
    public int Plays { get; private set; }

    public void Play(HeavyFencerShockwave wave)
    {
        if (wave == null) return;
        origin = wave.Origin;
        facing = wave.Facing;
        backLimit = wave.BackLimit;
        forwardLimit = wave.ForwardLimit;
        startOffset = wave.StartOffset;
        startSpeed = wave.StartSpeed;
        acceleration = wave.Acceleration;
        maxSpeed = wave.MaxSpeed;
        startedAt = wave.LaunchedAt;
        backEnded = backLimit <= startOffset + .05f;
        forwardEnded = forwardLimit <= startOffset + .05f;
        playing = !(backEnded && forwardEnded);
        Plays++;
        Place(Mathf.Min(startOffset, backLimit), Mathf.Min(startOffset, forwardLimit));
        Restart(backSystems, !backEnded);
        Restart(forwardSystems, !forwardEnded);
    }

    public void StopAll()
    {
        playing = false;
        backEnded = forwardEnded = true;
        Stop(backSystems);
        Stop(forwardSystems);
    }

    private void LateUpdate()
    {
        if (!playing) return;
        float elapsed = Time.time - startedAt;
        float back = HeavyFencerShockwave.Front(elapsed, startOffset, backLimit, startSpeed, acceleration, maxSpeed);
        float forward = HeavyFencerShockwave.Front(elapsed, startOffset, forwardLimit, startSpeed, acceleration, maxSpeed);
        Place(back, forward);
        if (!backEnded && back >= backLimit - 1e-4f)
        {
            backEnded = true;
            Stop(backSystems);
        }
        if (!forwardEnded && forward >= forwardLimit - 1e-4f)
        {
            forwardEnded = true;
            Stop(forwardSystems);
        }
        if (backEnded && forwardEnded) playing = false;
    }

    // 파면을 바닥 위에 두고, 퍼지는 쪽을 보도록 좌우를 뒤집는다(입자 원뿔·기울기 방향).
    private void Place(float back, float forward)
    {
        BackDistance = back;
        ForwardDistance = forward;
        if (backFront != null)
        {
            backFront.position = new Vector3(origin.x - facing * back, origin.y, 0f);
            backFront.localScale = new Vector3(-facing, 1f, 1f);
        }
        if (forwardFront != null)
        {
            forwardFront.position = new Vector3(origin.x + facing * forward, origin.y, 0f);
            forwardFront.localScale = new Vector3(facing, 1f, 1f);
        }
    }

    private static void Restart(ParticleSystem[] systems, bool play)
    {
        foreach (var system in systems)
        {
            if (system == null) continue;
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (!play) continue;
            // 지난 재생의 끝 자리에서 이번 출발 자리까지 순간 이동한 거리를 이동 거리 방출(rateOverDistance)로 세지 않도록
            // 상태를 처음으로 되돌린 뒤(멈춤 상태) 재생한다.
            system.Simulate(0f, true, true);
            system.Play(true);
        }
    }

    private static void Stop(ParticleSystem[] systems)
    {
        foreach (var system in systems)
            if (system != null) system.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }
}
