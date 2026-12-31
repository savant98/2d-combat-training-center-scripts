using System;

// 무너지는 바닥 · 사건 · 레버와 셔터 · 톱날 · 구덩이. 점프대·크레인·견인 광선·컨베이어는 게임 쪽 장치가 움직이고, 여기서는 부서졌는지만 센다.
public sealed partial class DestroyerChaseSimulation
{
    /// <summary>레버를 당긴 뒤 셔터가 열릴 때까지의 시간.</summary>
    public const double LeverTime = 0.45;
    private const double LeverReachY = 1.2, SawPlayerRadius = 0.6;

    private readonly double[] incidentProgress, leverProgress;
    private readonly float[] crumbleTimers, incidentTimers, leverTimers;
    private readonly bool[] padsBroken, hooksBroken, sawsBroken;

    /// <summary>무너지는 바닥이 흔들리기 시작한 뒤 남은 시간(0 = 멀쩡함, 음수 = 무너짐).</summary>
    public double CrumbleTimer(int index) => crumbleTimers[index];
    /// <summary>사건이 예고된 뒤 지난 시간(0 = 아직, 음수 = 끝남).</summary>
    public double IncidentTimer(int index) => incidentTimers[index];
    /// <summary>레버를 당긴 뒤 지난 시간(0 = 아직).</summary>
    public double LeverTimer(int index) => leverTimers[index];
    public bool IsPadBroken(int index) => padsBroken[index];
    public bool IsHookBroken(int index) => hooksBroken[index];
    public bool IsSawBroken(int index) => sawsBroken[index];

    private void ResetTerrain()
    {
        Array.Clear(crumbleTimers, 0, crumbleTimers.Length);
        Array.Clear(incidentTimers, 0, incidentTimers.Length);
        Array.Clear(leverTimers, 0, leverTimers.Length);
        Array.Clear(padsBroken, 0, padsBroken.Length);
        Array.Clear(hooksBroken, 0, hooksBroken.Length);
        Array.Clear(sawsBroken, 0, sawsBroken.Length);
        ResetRocks();
    }

    // ------------------------------------------------------------------ 상호작용(게임 쪽이 부른다)

    /// <summary>레버에 손이 닿고 아직 당기지 않았는지.</summary>
    public bool CanPullLever(int index)
    {
        ChaseLever lever = Course.levers[index];
        return Phase == ChasePhase.Run && leverTimers[index] == 0
            && DestroyerChaseMath.Distance(lever.x, lever.y + LeverReachY, Player.x, Player.y) <= lever.radius;
    }

    public bool PullLever(int index)
    {
        if (!CanPullLever(index)) return false;
        leverTimers[index] = (float)Tick;
        ChaseLever lever = Course.levers[index];
        Cue(new ChaseCue { kind = ChaseCueKind.LeverPulled, index = index, x = lever.x, y = lever.y });
        return true;
    }

    public bool CanOpenDoor(int incident)
    {
        ChaseIncident door = Course.incidents[incident];
        return door.kind == ChaseIncidentKind.Door && Phase == ChasePhase.Run && incidentTimers[incident] == 0
            && DestroyerChaseMath.Distance(Player.x, Player.y, door.near.x, door.near.y) < door.nearRadius;
    }

    public bool OpenDoor(int incident)
    {
        if (!CanOpenDoor(incident)) return false;
        incidentTimers[incident] = (float)Tick;
        Cue(new ChaseCue { kind = ChaseCueKind.IncidentWarned, index = incident, area = Course.incidents[incident].area });
        return true;
    }

    // ------------------------------------------------------------------ 한 틱

    private void StepTerrain()
    {
        if (Player.grounded) StepCrumbleContact();
        for (int i = 0; i < crumbleTimers.Length; i++)
        {
            if (!(crumbleTimers[i] > 0)) continue;
            crumbleTimers[i] = (float)(crumbleTimers[i] - Tick);
            if (crumbleTimers[i] > 0) continue;
            crumbleTimers[i] = -1;
            Grid.BreakRect(Course.crumbles[i].area, ChaseBreakCause.Crumble);
        }
        for (int i = 0; i < incidentTimers.Length; i++) StepIncident(i);
        for (int i = 0; i < leverTimers.Length; i++) StepLever(i);
        for (int i = 0; i < Course.saws.Length; i++)
        {
            ChaseAnchor saw = Course.saws[i];
            if (!sawsBroken[i] && DestroyerChaseMath.Distance(saw.x, saw.y, Player.x, Player.y) < saw.radius + SawPlayerRadius) Hurt(Rules.sawDamage, ChaseHitCause.Saw);
        }
        if (Phase == ChasePhase.Run) StepPits();
    }

    private void StepCrumbleContact()
    {
        int row = (int)DestroyerChaseMath.Round(Player.y - ChasePlayerState.Half) - 1;
        for (int x = DestroyerChaseMath.Floor(Player.x - 0.7); x <= DestroyerChaseMath.Floor(Player.x + 0.7); x++)
        {
            int id = Grid.CrumbleAt(x, row);
            if (id < 0 || crumbleTimers[id] != 0 || Grid.IsEmpty(x, row)) continue;
            crumbleTimers[id] = (float)Course.crumbles[id].delay;
            Cue(new ChaseCue { kind = ChaseCueKind.CrumbleStarted, index = id, area = Course.crumbles[id].area });
        }
    }

    private void StepIncident(int index)
    {
        ChaseIncident incident = Course.incidents[index];
        if (incidentTimers[index] == 0)
        {
            if (incident.kind == ChaseIncidentKind.Door || Progress < incidentProgress[index] || Progress >= incidentProgress[index] + 30) return;
            incidentTimers[index] = (float)Tick;
            Jolt(0.25);
            Cue(new ChaseCue { kind = ChaseCueKind.IncidentWarned, index = index, area = incident.area });
            if (incident.kind != ChaseIncidentKind.Fall) return;
            // 매달려 있던 덩어리가 통째로 떨어진다. 내려앉는 것은 낙석(.Rocks)이 맡는다.
            Grid.SetRect(incident.area, (byte)ChaseCellKind.Empty);
            DropRock(incident.area.x, incident.area.y, incident.area.width, incident.area.height, incident.delay, pile: true);
            incidentTimers[index] = -1;
            return;
        }
        if (!(incidentTimers[index] > 0)) return;
        incidentTimers[index] = (float)(incidentTimers[index] + Tick);
        if (incidentTimers[index] < incident.delay) return;
        incidentTimers[index] = -1;
        Jolt(incident.kind == ChaseIncidentKind.Door ? 0.1 : 0.55);
        Grid.BreakRect(incident.area, incident.kind == ChaseIncidentKind.Door ? ChaseBreakCause.Door : ChaseBreakCause.Opened);
        Cue(new ChaseCue { kind = ChaseCueKind.IncidentDone, index = index, area = incident.area });
    }

    private void StepLever(int index)
    {
        if (!(leverTimers[index] > 0 && leverTimers[index] < LeverTime)) return;
        leverTimers[index] = (float)(leverTimers[index] + Tick);
        if (leverTimers[index] < LeverTime) return;
        ChaseRect gate = Course.levers[index].gate;
        for (int y = gate.y; y < gate.Top; y++)
            for (int x = gate.x; x < gate.Right; x++)
                if (ChaseCell.Skin(Grid[x, y]) == ChaseCellSkin.Shutter) Grid.Set(x, y, (byte)ChaseCellKind.Empty);
        Cue(new ChaseCue { kind = ChaseCueKind.GateOpened, index = index, area = gate });
    }

    private void StepPits()
    {
        foreach (var pit in Course.pits)
        {
            if (!(Player.x > pit.x && Player.x < pit.x + pit.width && Player.y - ChasePlayerState.Half < pit.y + pit.height && Player.y > pit.y - 1)) continue;
            if (pit.ranged && !(Progress >= Track.Progress(pit.from) && Progress < Track.Progress(pit.to))) continue;
            Catch(ChaseHitCause.Fall);
            return;
        }
    }

    /// <summary>막아 둔 벽·천장을 터뜨린다. 무너진 자리는 그대로 빈다.</summary>
    internal void OpenPlug(string id)
    {
        ChasePlug plug = Course.FindPlug(id);
        if (plug == null) return;
        Grid.BreakRect(plug.area, ChaseBreakCause.Opened);
        Cue(new ChaseCue { kind = ChaseCueKind.PlugOpened, area = plug.area });
        Jolt(0.7);
    }

    // ------------------------------------------------------------------ 장치 부수기

    internal void BreakHook(int index)
    {
        if (hooksBroken[index]) return;
        hooksBroken[index] = true;
        CueDevice(ChaseDeviceKind.Hook, index, Course.hooks[index]);
    }

    private void CueDevice(ChaseDeviceKind device, int index, ChaseAnchor anchor) =>
        Cue(new ChaseCue { kind = ChaseCueKind.DeviceBroken, device = device, index = index, x = anchor.x, y = anchor.y });

    /// <summary>보스 머리가 지나가는 길의 장치도 함께 부서진다.</summary>
    private void BreakDevices(double radius, double c, double s)
    {
        bool Near(double x, double y, double margin)
        {
            for (int i = 0; i < 3; i++)
            {
                double q = i == 0 ? 0 : i == 1 ? 2.2 : 4.2;
                if (DestroyerChaseMath.Distance(x, y, Boss.x + c * q, Boss.y + s * q) < radius + margin) return true;
            }
            return false;
        }
        for (int i = 0; i < hooksBroken.Length; i++)
            if (!hooksBroken[i] && Near(Course.hooks[i].x, Course.hooks[i].y, 0.3)) BreakHook(i);
        for (int i = 0; i < sawsBroken.Length; i++)
        {
            if (sawsBroken[i] || !Near(Course.saws[i].x, Course.saws[i].y, 0.6)) continue;
            sawsBroken[i] = true;
            CueDevice(ChaseDeviceKind.Saw, i, Course.saws[i]);
        }
        for (int i = 0; i < padsBroken.Length; i++)
        {
            if (padsBroken[i] || !Near(Course.pads[i].x, Course.pads[i].y + 0.3, 0.2)) continue;
            padsBroken[i] = true;
            CueDevice(ChaseDeviceKind.Pad, i, Course.pads[i]);
        }
    }
}
