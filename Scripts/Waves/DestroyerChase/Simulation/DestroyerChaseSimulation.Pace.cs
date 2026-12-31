using System;

// 추격 완급: 훑기 · 멈칫 · 돌진 · 물기.
// 간격을 일정하게 맞추려 조금씩 늦추거나 당기지 않는다. 가까워지면 눈에 띄게 멈칫했다가 갑자기 돌진하고, 정말 바로 뒤까지 오면 늦추지 않고 더 빨라져 잡는다.
// 보정은 '돌진을 멈추는 거리'(Boss.room)에만 숨어 있다: 제 빠르기로 달리면 물 거리 바깥에서 멈칫하고, 느려지면 그 거리가 줄어 결국 물린다.
public sealed partial class DestroyerChaseSimulation
{
    /// <summary>바로 뒤로 치는 각(입이 향한 쪽에서 약 ±70도)의 코사인.</summary>
    private const double FrontCosine = 0.34;
    private const double PounceRest = 1.5;

    private void Cruise() => Boss.SetPace(ChasePace.Cruise, Pick(Rules.cruiseScale), Pick(Rules.cruiseTime));

    private void Creep(ChaseRange time)
    {
        Boss.SetPace(ChasePace.Creep, Pick(Rules.creepScale), Pick(time));
        if (!(Time > Boss.nextRoar && Sequence == null && Boss.mode == ChaseBossMode.Lane && MouthDistance > 4)) return;
        // 때가 되면 멈칫하는 동안 포효하고, 끝나면 돌진한다.
        Boss.roarTime = 0;
        Boss.paceScale = 0.16;
        Boss.paceLength = Rules.roarSlow + Rules.roarOpen;
    }

    private void Lunge()
    {
        double x = Boss.MouthX, y = Boss.MouthY, angle = Boss.HeadAngle;
        Boss.SetPace(ChasePace.Lunge, Pick(Rules.lungeScale), 0);
        Boss.lungeOver = Pick(Rules.lungeOver);
        Boss.lungeFrom = Pick(Rules.farDistance);
        Cue(new ChaseCue { kind = ChaseCueKind.Lunge, x = x, y = y, angle = angle });
        Jolt(0.45);
    }

    /// <summary>멈칫하는 동안에도 가만히 있지 않는다: 바위를 밀었다가 걸리고, 다시 민다(평균 빠르기는 그대로).</summary>
    private double Heave(double time)
    {
        double q = 0.5 - 0.5 * Math.Cos(time * Math.PI * 2 * Rules.heaveRate);
        return Rules.heaveLow + (Rules.heaveHigh - Rules.heaveLow) * q * q * 0.99;
    }

    /// <summary>이번 틱에 바꿀 빠르기. 늦출 때는 목표에 가까워질수록 천천히 늦춰 뚝 끊기지 않는다.</summary>
    private double Ease(double velocity, double target)
    {
        double d = target - velocity;
        if (d >= 0) return Math.Min(d, Rules.acceleration * Tick);
        double soft = DestroyerChaseMath.Clamp(Rules.easeEnd + (1 - Rules.easeEnd) * -d / Rules.easeSpan, Rules.easeEnd, 1);
        return -Math.Min(-d, Rules.deceleration * soft * Tick);
    }

    /// <summary>이번 틱의 목표 빠르기. distance = 드릴 끝에서 Player(또는 곧 지나갈 길)까지, near = 정말 바로 뒤인가.</summary>
    private double NextPace(double distance, bool near)
    {
        double natural = PaceHere, v = Math.Max(0, PlayerPace), playerPace = DestroyerChaseMath.Clamp(v, natural * 0.5, natural * 1.8);
        double slack = 1 - v / (natural * Rules.roomParity);
        Boss.room = DestroyerChaseMath.Clamp(Boss.room + (slack > 0 ? -Rules.roomShrink * Math.Pow(slack, 1.5) : Rules.roomGrow) * Tick, Rules.room.min, Rules.room.max);
        double room = (Time < Boss.graceUntil ? Rules.restoreRoom : Boss.room + (Climbing ? Rules.roomClimbBonus : 0)) + Rules.roomBonus;
        Boss.paceTime += Tick;

        if (Boss.pace != ChasePace.Bite && near && Time > Boss.graceUntil)
        {
            Boss.roarTime = -1;
            Boss.SetPace(ChasePace.Bite, 1, Rules.biteTime);
            Jolt(0.5);
            CueMouth(ChaseCueKind.Bite);
        }
        double target;
        switch (Boss.pace)
        {
            case ChasePace.Bite:
                target = Math.Max(v + Rules.biteExtraSpeed, Rules.biteMinSpeed);
                if (Boss.paceTime > Boss.paceLength || distance > Rules.biteExit) Creep(Rules.biteRest);
                break;
            case ChasePace.Lunge:
                target = Math.Max(Math.Max(natural * Boss.paceScale, playerPace * 1.3 + 3), Math.Min(Rules.maxSpeed, (distance - 6) * 1.6));
                double excess = Math.Max(0, Boss.speed - v);
                // 멈출 거리까지 셈해 늦추기 시작한다.
                if (distance - excess * excess / (2 * Rules.deceleration) <= room + Boss.lungeOver || Boss.paceTime > 4)
                {
                    if (NextRandom() < 0.78) Creep(Rules.creepTime);
                    else Cruise();
                }
                break;
            case ChasePace.Creep:
                target = natural * Boss.paceScale * Heave(Boss.paceTime);
                if (!(Boss.paceTime > Boss.paceLength)) break;
                if (distance > Boss.lungeFrom || Boss.roarTime >= 0 || Time < Boss.graceUntil
                    || (distance > room + (v < natural * 0.4 ? 0.6 : 2) && NextRandom() < 0.6)) Lunge();
                else Cruise();
                break;
            default:
                target = playerPace * Boss.paceScale;
                // 가만히 서 있으면 뜸 들이지 않고 덮친다.
                if (distance > Boss.lungeFrom || (v < natural * 0.4 && distance > room + 0.6)) Lunge();
                else if (distance < room + 0.3) Creep(Rules.creepTime);
                else if (Boss.paceTime > Boss.paceLength)
                {
                    double q = NextRandom();
                    if (q < 0.5) Creep(Rules.creepTime);
                    else if (q < 0.85 && distance > room + 2.5) Lunge();
                    else Cruise();
                }
                break;
        }
        return target * Rules.speedScale;
    }

    /// <summary>드릴 끝에서 Player, 그리고 Player가 곧 지나갈 길까지의 거리 중 가까운 쪽. 내려갔다 다시 오르는 자리에서 길목을 먼저 막지 않게 한다.</summary>
    private double DistanceAhead()
    {
        double distance = MouthDistance;
        if (IdleTime > 0) return distance;      // 멈춰 있으면 길목을 생각할 까닭이 없다
        double x = Boss.MouthX, y = Boss.MouthY;
        for (int q = 3; q <= 12; q += 3)
        {
            ChasePoint p = Track.Route.At(Math.Min(Track.Route.Length, Progress + q));
            distance = Math.Min(distance, DestroyerChaseMath.Distance(p.x, p.y - 0.8, x, y));
        }
        return distance;
    }

    /// <summary>바로 뒤인가: 드릴 끝 가까이에서 입이 향한 쪽. 바위를 뚫고 나오는 중이어도 친다.</summary>
    internal bool IsInFront()
    {
        double angle = Boss.HeadAngle;
        return MouthDistance < Rules.biteDistance
            && (Player.x - Boss.MouthX) * Math.Cos(angle) + (Player.y - Boss.MouthY) * Math.Sin(angle) > FrontCosine * MouthDistance;
    }

    /// <summary>바로 앞에서 머뭇거리는데 지금 가는 길로는 물 수 없거나(길이 접혀 있거나 옆에 있다) 가까이에서 계속 멈춰 있으면, 길을 버리고 덮친다.</summary>
    internal bool TryPounce()
    {
        if (Phase != ChasePhase.Run || Time < Boss.graceUntil || Time < Boss.pounceAfter || Boss.pace == ChasePace.Bite || !(IdleTime > 0)
            || MouthDistance > (IdleTime > Rules.huntIdle ? Rules.huntReach : Rules.biteDistance)) return false;
        BeginHunt();
        StallTime = Math.Max(StallTime, 1);
        Boss.pounceAfter = Time + PounceRest;
        StepHunt();
        return true;
    }
}
