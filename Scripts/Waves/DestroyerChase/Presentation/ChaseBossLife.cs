using System;
using UnityEngine;

/// <summary>화면에 그리는 몸의 자세(칸·라디안). 규칙이 놓은 마디를 틱 사이로 이은 뒤 ChaseBossLife가 생기를 더한다.</summary>
public sealed class ChaseBossPose
{
    public readonly int segments;
    public readonly float[] x, y;
    public readonly ChaseNodeLayer[] layers;
    /// <summary>마디가 향한 쪽과 등이 위로 오게 뒤집는 부호.</summary>
    public readonly float[] angles, flips;
    public float headAngle, headFlip = 1f;
    public bool headHidden = true;

    public ChaseBossPose(int segments)
    {
        this.segments = segments;
        x = new float[segments + 1];
        y = new float[segments + 1];
        layers = new ChaseNodeLayer[segments + 1];
        angles = new float[segments];
        flips = new float[segments];
        for (int i = 0; i < segments; i++) flips[i] = 1f;
        for (int i = 0; i <= segments; i++) layers[i] = ChaseNodeLayer.Hidden;
    }

    /// <summary>머리 관절에서 입 쪽으로 reach칸 나아간 자리.</summary>
    public Vector2 MouthAt(float reach) => new Vector2(x[0] + Mathf.Cos(headAngle) * reach, y[0] + Mathf.Sin(headAngle) * reach);
}

/// <summary>생기 계산에 넣는 지금 상태.</summary>
public struct ChaseLifeInput
{
    public float speed, open;
    /// <summary>0 없음, 1 예고, 2 발사. charge = 예고가 차오른 정도(0~1).</summary>
    public int beam;
    public float charge;
    /// <summary>돌진하려고 제자리에서 드릴을 세게 돌리는 정도(0~1).</summary>
    public float rev;
    /// <summary>쫓다가 느려졌다: 속도 대신 드릴·톱날의 헛도는 힘과 몸의 버둥거림으로 옮긴다.</summary>
    public bool straining;
    /// <summary>넓은 곳에 서 있는 정도(0~1).</summary>
    public float wide;
    public bool bitten;
    /// <summary>가만히 있을 때 스스로 으르렁대는 간격(초, 0 = 안 함)과 세기·길이.</summary>
    public float idleInterval, idleAmount, idleDuration;
}

/// <summary>
/// Destroyer의 생기: 멈춰 서 있어도 주둥이·몸통·장갑·빛이 계속 움직이게 한다. 판정(규칙의 마디 자리)은 그대로 두고 보이는 자세만 바꾼다.
/// 느려질 때는 힘이 빠지지 않는다: 달리던 기세로 앞마디가 밀렸다 돌아오고, 드릴과 톱날은 더 세게 헛돌며, 몸을 조여 미는 물결이 머리에서 꼬리로 흐른다.
/// 부품은 늘이지 않고 위치·회전·프레임만 움직인다. 떨림은 화면 주사율보다 충분히 느린 박자로 둔다. 단위는 칸·초·라디안.
/// </summary>
public sealed class ChaseBossLife
{
    private const float Tau = Mathf.PI * 2f;

    /// <summary>부품이 도는 빠르기: 멈춰 있을 때의 값과 상황마다 더하는 값. 주둥이·드럼·꼬리는 초당 무늬 한 주기, 톱날은 라디안/초.</summary>
    private readonly struct Turning
    {
        public readonly float still, run, howl, charge, rev, strain;

        public Turning(float still, float run, float howl, float charge, float rev, float strain)
        {
            this.still = still;
            this.run = run;
            this.howl = howl;
            this.charge = charge;
            this.rev = rev;
            this.strain = strain;
        }
    }

    private static readonly Turning Spin = new(1.2f, 2.3f, 2.2f, 2.4f, 5.0f, 3.4f), Saw = new(2.0f, 6.0f, 6.0f, 4.0f, 8.0f, 7.0f),
        Drum = new(1.1f, 3.4f, 2.4f, 1.5f, 1.0f, 3.6f), Tail = new(0.8f, 2.2f, 2.4f, 1.4f, 1.0f, 2.6f);

    // 천천히 꿈틀: 머리에서 꼬리로 늦게 전해진다
    private const float Sway = 0.26f, SwayWide = 0.62f, SwayHz = 0.52f, SwayLag = 0.39f;
    // 포효·발사·돌진 준비 때 떨림
    private const float Tremble = 0.10f, TrembleAlong = 0.055f, FireTremble = 0.05f, RevTremble = 0.045f;
    // 포효 직전 움츠렸다가 내지름, 발사 반동
    private const float DrawBack = -0.55f, Lunge = 0.55f, DrawTime = 0.11f, Recoil = 9.5f;
    private const float PlateLift = 0.15f, PlateRattle = 0.05f, BiteShake = 0.24f;
    // 공회전: 몸을 조여 미는 물결, 옆으로 버둥거림, 머리 비비기, 장갑 들썩임
    private const float StrainSpeed = 3.3f, StrainAlong = 0.20f, StrainAlongHz = 1.55f, StrainSide = 0.16f, StrainSideHz = 1.1f, StrainPlate = 0.10f;
    // 늦출 때 앞마디가 밀리는 만큼
    private const float SurgeDistance = 0.34f, SurgeDeceleration = 30f;

    private readonly int segments;
    private float still = 1f, wide, rev, strain, roarTime = -1f, roarDuration = 1f, roarAmount, lungeX, lungeV, recoilX, recoilV;
    private float lastSpeed = -1f, deceleration;
    private float bite = -1f, untilGrowl = 2.5f;
    private bool selfRoar;

    public ChaseBossLife(int segments)
    {
        this.segments = segments;
        Lift = new float[segments];
        Slide = new float[segments];
        Tilt = new float[segments];
        Light = new float[segments + 1];
    }

    public float Clock { get; private set; }
    /// <summary>포효의 지금 세기, 레이저 예고·발사(0~1).</summary>
    public float Howl { get; private set; }
    public float Charge { get; private set; }
    public float Fire { get; private set; }
    /// <summary>멈춰 선 정도, 돌진 준비, 공회전(0~1).</summary>
    public float Still => still;
    public float Rev => rev;
    public float Strain => strain;
    /// <summary>입 벌림(0~1), 목 안쪽 빛, 눈빛.</summary>
    public float Open { get; private set; }
    public float Core { get; private set; }
    public float Eye { get; private set; } = 0.6f;
    /// <summary>장갑판의 들썩임·밀림·기울기와 마디 사이로 흐르는 빛.</summary>
    public float[] Lift { get; }
    public float[] Slide { get; }
    public float[] Tilt { get; }
    public float[] Light { get; }
    public float SpinPhase { get; private set; }
    public float SawAngle { get; private set; }
    public float DrumPhase { get; private set; }
    public float TailPhase { get; private set; }

    /// <summary>방금 스스로 으르렁대기 시작했다(길이·세기). 화면 굴절과 소리를 함께 낼 때 쓴다.</summary>
    public event Action<float, float> Growled;

    /// <summary>발사 반동.</summary>
    public void Fired() => recoilV -= Recoil;

    /// <summary>포효. amount 1 = 등장·옥상, 0.5 = 달리는 중. self = 규칙이 입을 벌리지 않아도 스스로 벌린다(멈춰 있을 때).</summary>
    public void Roar(float duration, float amount, bool self = false)
    {
        roarTime = 0f;
        roarDuration = duration;
        roarAmount = amount;
        selfRoar = self;
    }

    private static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    private static float Sin(float v) => Mathf.Sin(v);

    private static void Spring(ref float x, ref float v, float goal, float frequency, float damping, float dt)
    {
        for (float left = dt; left > 1e-6f; left -= 0.008f)
        {
            float h = Mathf.Min(0.008f, left);
            v += ((goal - x) * frequency * frequency - 2f * damping * frequency * v) * h;
            x += v * h;
        }
    }

    public void Update(in ChaseLifeInput input, float dt)
    {
        if (dt <= 0f) return;
        Clock += dt;
        float t = Clock;
        float Toward(float rate) => 1f - Mathf.Exp(-rate * dt);
        still += (1f - Mathf.Clamp01(input.speed / 3.6f) - still) * Toward(5f);
        wide += (input.wide - wide) * Toward(3f);
        rev += (input.rev - rev) * Toward(input.rev > 0f ? 9f : 4f);
        float straining = input.straining ? Mathf.Clamp01(1f - input.speed / StrainSpeed) : 0f;
        strain += (straining - strain) * Toward(straining > strain ? 10f : 3.5f);

        StepGrowl(input, dt);
        StepRoar(dt);

        // 달리던 기세: 늦추는 동안 앞마디가 밀리고, 다 늦추면 용수철처럼 돌아온다.
        float change = lastSpeed < 0f ? 0f : (lastSpeed - input.speed) / dt;
        lastSpeed = input.speed;
        deceleration += (Mathf.Clamp(change / SurgeDeceleration, -0.5f, 1f) - deceleration) * Toward(14f);
        float push = 0.3f + 0.7f * still;
        float goal = roarTime < 0f || roarTime > roarDuration ? 0f : (roarTime < DrawTime ? DrawBack : Lunge) * roarAmount * push;
        Spring(ref lungeX, ref lungeV, goal + deceleration * SurgeDistance, 21f, 0.62f, dt);
        Spring(ref recoilX, ref recoilV, input.beam == 2 ? -0.16f : 0f, 15f, 0.55f, dt);

        float charge = input.beam == 2 ? 1f : input.beam == 1 ? input.charge : 0f;
        Charge += (charge - Charge) * Toward(charge > Charge ? 14f : 3.2f);
        Fire += ((input.beam == 2 ? 1f : 0f) - Fire) * Toward(input.beam == 2 ? 40f : 9f);
        bite = input.bitten ? (bite < 0f ? 0f : bite + dt) : -1f;

        // 입: 다물었을 때는 뾰족한 드릴 그대로, 포효할 때는 활짝. 떨림은 머리 각도와 몸으로 보인다.
        float open = input.open;
        if (selfRoar && roarTime >= 0f) open = Mathf.Max(open, Mathf.Clamp01(Howl / Mathf.Max(0.01f, roarAmount) * 1.7f));
        if (bite >= 0f) open = Mathf.Lerp(input.open, 0.10f + 0.13f * Mathf.Abs(Sin(bite * Tau * 2.6f)) * Mathf.Exp(-bite * 1.2f), Smooth(bite / 0.07f));
        Open = Mathf.Clamp01(open);
        Core = Mathf.Max(input.beam == 1 ? input.charge : 0f, Open > 0.35f ? 0.30f + 0.16f * Sin(t * Tau * 2.3f) + 0.45f * Howl : 0f);
        Eye = 0.6f + 0.3f * Mathf.Clamp01(input.speed / 10f) + 0.14f * still * Sin(t * Tau * SwayHz) + 0.35f * Howl + 0.3f * Charge + 0.3f * rev + 0.25f * strain;
        TurnParts(input.speed, dt);
    }

    private void StepGrowl(in ChaseLifeInput input, float dt)
    {
        if (input.idleInterval <= 0f || roarTime >= 0f || still <= 0.8f) return;
        untilGrowl -= dt;
        if (untilGrowl > 0f) return;
        Roar(input.idleDuration, input.idleAmount, true);
        untilGrowl = input.idleInterval * (0.8f + 0.4f * DestroyerChaseTerrain.Hash(Mathf.Floor(Clock * 7f), 3f));
        Growled?.Invoke(input.idleDuration, input.idleAmount);
    }

    private void StepRoar(float dt)
    {
        Howl = 0f;
        if (roarTime < 0f) return;
        roarTime += dt;
        if (roarTime > roarDuration + 0.7f) roarTime = -1f;
        else Howl = roarAmount * Smooth(roarTime / 0.10f) * (1f - Smooth((roarTime - roarDuration) / 0.45f));
    }

    private void TurnParts(float speed, float dt)
    {
        float pace = Mathf.Clamp(speed / 6.6f, 0f, 1.8f), bitten = bite >= 0f ? 1.7f : 1f;
        float Rate(in Turning k) => k.still + k.run * pace + k.howl * Howl + k.charge * Charge + k.rev * rev + k.strain * strain;
        SpinPhase = Mathf.Repeat(SpinPhase + Rate(Spin) * bitten * dt, 1f);
        SawAngle = Mathf.Repeat(SawAngle + Rate(Saw) * bitten * dt, Tau);
        DrumPhase = Mathf.Repeat(DrumPhase + Rate(Drum) * dt, 1f);
        TailPhase = Mathf.Repeat(TailPhase + Rate(Tail) * dt, 1f);
    }

    /// <summary>보이는 마디만 옮기고 마디 방향을 다시 구한다.</summary>
    public void Apply(ChaseBossPose pose)
    {
        int n = segments;
        float t = Clock, sway = t * Tau * SwayHz, calm = 1f - 0.85f * Mathf.Max(Charge, Fire), amount = still * calm * Mathf.Lerp(Sway, SwayWide, wide);
        float shiver = Fire * FireTremble + rev * RevTremble, headAngle = pose.headAngle;
        for (int i = 0; i <= n; i++)
        {
            if (pose.layers[i] == ChaseNodeLayer.Hidden) continue;
            float a = i == 0 ? headAngle : NodeAngle(pose, i), c = Mathf.Cos(a), s = Mathf.Sin(a), front = Mathf.Exp(-i / 3.1f);
            float lateral = amount * (Sin(sway - SwayLag * i) + 0.35f * Sin(sway * 1.73f - 0.55f * i + 1.1f))
                + Howl * Tremble * (0.6f * Sin(t * Tau * 9.1f + 1.9f * i) + 0.4f * Sin(t * Tau * 6.7f + 2.7f * i + 1f))
                + shiver * Sin(t * Tau * 11.5f + 2.1f * i)
                + strain * StrainSide * Sin(t * Tau * StrainSideHz - 0.55f * i);
            float along = (lungeX + recoilX) * front + Howl * TrembleAlong * Sin(t * Tau * 7.9f + 2.3f * i) + Fire * 0.03f * Sin(t * Tau * 12.7f + i)
                + strain * StrainAlong * Sin(t * Tau * StrainAlongHz - 0.75f * i);
            pose.x[i] += c * along - s * lateral;
            pose.y[i] += s * along + c * lateral;
        }
        for (int i = 0; i < n; i++)
            if (pose.layers[i] != ChaseNodeLayer.Hidden && pose.layers[i + 1] != ChaseNodeLayer.Hidden)
                pose.angles[i] = Mathf.Atan2(pose.y[i] - pose.y[i + 1], pose.x[i] - pose.x[i + 1]);
        pose.headAngle = headAngle + HeadTurn(t, sway, calm);
        ApplyPlates(t, sway);
        ApplyLight(t);
    }

    private float HeadTurn(float t, float sway, float calm)
    {
        float turn = still * calm * (0.052f * Sin(sway + 0.9f) + 0.020f * Sin(sway * 2.3f))
            + Howl * (0.024f * Sin(t * Tau * 8.7f) + 0.034f * Sin(t * Tau * 3.1f)) + (Fire * 0.007f + rev * 0.010f) * Sin(t * Tau * 11.9f)
            + strain * (0.060f * Sin(t * Tau * 2.1f) + 0.022f * Sin(t * Tau * 5.3f));      // 바위에 드릴을 좌우로 비빈다
        if (roarTime > roarDuration)
        {
            // 포효를 마치고 머리를 턴다.
            float q = roarTime - roarDuration;
            turn += roarAmount * 0.12f * Sin(q * Tau * 5.5f) * Mathf.Exp(-q * 6f);
        }
        // 문 채로 흔든다.
        if (bite >= 0f) turn += BiteShake * Sin(bite * Tau * 3.3f) * Mathf.Exp(-bite * 1.1f);
        return turn;
    }

    private void ApplyPlates(float t, float sway)
    {
        for (int i = 0; i < segments; i++)
        {
            float u = Mathf.Max(0f, Sin(t * Tau * 6.5f - 0.9f * i)), w = Mathf.Max(0f, Sin(t * Tau * 2.6f - 0.8f * i));
            Lift[i] = PlateLift * Howl * u * Mathf.Sqrt(u) + 0.045f * still * (0.5f + 0.5f * Sin(sway * 1.5f - 0.5f * i))
                + 0.05f * (Fire + rev) * Mathf.Abs(Sin(t * Tau * 5.6f + i)) + StrainPlate * strain * w * w;
            Slide[i] = 0.05f * Howl * Sin(t * Tau * 6.9f + 1.7f * i) + 0.03f * still * Sin(sway * 1.5f - 0.5f * i + 1f);
            Tilt[i] = PlateRattle * Howl * Sin(t * Tau * 7.3f + 2.3f * i) + 0.012f * still * Sin(sway - 0.6f * i);
        }
    }

    /// <summary>마디 사이로 흐르는 약한 빛: 평소와 포효는 머리 → 꼬리, 레이저를 채울 때는 꼬리 → 머리.</summary>
    private void ApplyLight(float t)
    {
        for (int i = 0; i <= segments; i++)
        {
            float g = Mathf.Max(0f, Charge > 0.05f ? Sin(Tau * (t * 2.6f + i * 0.13f)) : Sin(Tau * (t * (0.55f + 1.5f * Howl + 0.7f * strain) - i * 0.12f)));
            Light[i] = Mathf.Min(1.2f, g * g * g * (0.30f * still + 0.65f * Howl + 0.85f * Charge + 0.55f * strain));
        }
    }

    /// <summary>마디와 마디 사이 관절이 향한 쪽(앞뒤 마디의 가운데).</summary>
    public static float NodeAngle(ChaseBossPose pose, int node)
    {
        int n = pose.segments;
        if (node == 0) return pose.angles[0];
        if (node == n) return pose.angles[n - 1];
        float a = pose.angles[node - 1], b = pose.angles[node];
        return Mathf.Atan2(Mathf.Sin(a) + Mathf.Sin(b), Mathf.Cos(a) + Mathf.Cos(b));
    }
}
