/// <summary>규칙 계산이 화면·소리 쪽에 알리는 일의 종류.</summary>
public enum ChaseCueKind
{
    /// <summary>포효. duration = 길이, big = 등장·옥상의 큰 포효, strong = 특수 구간의 중간 포효.</summary>
    Roar,
    /// <summary>Player가 움직일 수 있다.</summary>
    Released,
    /// <summary>갑자기 돌진한다 / 바로 뒤에서 문다(x·y = 드릴 끝, angle = 향한 쪽).</summary>
    Lunge, Bite,
    SequenceStarted, SequenceEnded,
    /// <summary>이 자리를 곧 꿰뚫는다 / 꿰뚫었다. axis·position·near·far·direction(비스듬하면 x·y·angle).</summary>
    BreachWarning, Breach,
    /// <summary>바위 속에서 다시 나온다.</summary>
    Emerged,
    /// <summary>땅속·벽 속을 지나가는 기척.</summary>
    Rumble,
    /// <summary>곧 비스듬히 뚫고 나올 벽(x·y·angle·radius).</summary>
    WallWarning,
    /// <summary>돌진이 지나갈 띠(near~far, y, width = 폭, duration) / 돌진 시작.</summary>
    RamWarning, Ram,
    /// <summary>부풀어 오르는 벽(x·y = 왼쪽 아래, width·height, duration).</summary>
    SurgeWarning,
    /// <summary>곧 뚫고 올라올 바닥(x, y, width, duration).</summary>
    DigWarning,
    /// <summary>레이저 예고 시작(duration) / 발사 / 끝.</summary>
    BeamCharged, BeamFired, BeamEnded,
    CrumbleStarted,
    IncidentWarned, IncidentDone,
    /// <summary>막혀 있던 벽·천장이 터져 길이 열렸다(area).</summary>
    PlugOpened,
    /// <summary>천장 바위가 곧 떨어진다(x·y·width·height, near = 내려앉는 높이, big = 길을 막을 덩어리).</summary>
    RockWarned,
    /// <summary>바위가 부서져 흩어졌다 / 내려앉아 길을 막았다.</summary>
    RockShattered, RockPiled,
    /// <summary>부서지고 남은 조각이 떨어져 나왔다 / 바닥에 닿아 부스러졌다(code = 칸 코드).</summary>
    PieceLoosened, PieceCrumbled,
    /// <summary>레버를 당겼다 / 셔터가 열렸다(area) / 보스나 레이저가 장치를 부쉈다(device·index).</summary>
    LeverPulled, GateOpened, DeviceBroken,
    CheckpointReached,
    /// <summary>화면에 띄우는 말. 빈 말이면 지운다.</summary>
    Message,
    /// <summary>옥탑이 무너져 하늘이 보인다.</summary>
    TowerBroken,
    /// <summary>전투 진입.</summary>
    BattleReady,
}

/// <summary>관통하는 쪽. Horizontal = 가로 통로를 위아래로, Vertical = 벽을 좌우로, Diagonal = 비스듬히.</summary>
public enum ChaseAxis { Horizontal, Vertical, Diagonal }

public enum ChaseDeviceKind { Pad, Hook, Saw }

public struct ChaseCue
{
    public ChaseCueKind kind;
    public double x, y, angle, radius, width, height;
    public ChaseRect area;
    public double duration;
    public bool big, strong;
    /// <summary>특수 구간·무너지는 바닥·사건·장치·되돌아올 자리의 번호.</summary>
    public int index;
    public ChaseDeviceKind device;
    public byte code;
    public ChaseAxis axis;
    public double position, near, far;
    public int direction;
    public string text;
}

/// <summary>추격전에서 Player가 피해를 입거나 되돌아가는 까닭.</summary>
public enum ChaseHitCause
{
    /// <summary>입·머리에 잡힘 / 몸통에 깔림 / 레이저 / 구멍에 빠지거나 길에서 벗어남 — 모두 되돌아간다.</summary>
    Bite, Body, Beam, Fall,
    /// <summary>낙석 / 톱날 — 체력만 준다.</summary>
    Rock, Saw,
}

/// <summary>추격 규칙이 Player에게 하는 일. 실제 피해·무적·이동은 게임 쪽(DestroyerChaseDirector)이 처리한다.</summary>
public interface IDestroyerChaseHost
{
    /// <summary>피해를 준다. 무적 등으로 들어가지 않았으면 false.</summary>
    bool TryHurt(double damage, ChaseHitCause cause);

    /// <summary>잡히거나 구멍에 빠졌다. true면 추격을 멈추고 되돌아올 자리로 보낸다.</summary>
    bool TryCatch(ChaseHitCause cause);
}

/// <summary>한 틱의 Player 상태. 게임 쪽이 매 틱 채운다.</summary>
public sealed class ChasePlayerState
{
    public const double Half = 0.75;

    public double x, y, velocityY;
    public bool grounded;
    /// <summary>점프대나 크레인으로 날아가는 중(이 동안에는 닿아도 잡히지 않는다).</summary>
    public bool attaching;
}

/// <summary>관통 자리 하나: 예고 → 통과 → 꼬리가 빠짐(구멍은 그대로 남는다).</summary>
public sealed class ChaseBreach
{
    public enum State { Waiting, Warned, Passing, Done }

    public ChaseAxis axis;
    /// <summary>진행 방향의 자리와 뚫는 구간의 양 끝.</summary>
    public double position, near, far;
    /// <summary>뚫고 나가는 쪽(+1 위·오른쪽).</summary>
    public int direction;
    /// <summary>드릴 끝이 닿는 때와 꼬리가 빠지는 때(정해진 길 위의 거리).</summary>
    public double enterAt, leaveAt;
    public double warnedAt;
    public State state;
}

public enum ChaseBeamStage { Warning = 1, Firing = 2, Fading = 3 }

/// <summary>레이저. 쏘기 전에는 예고선이다.</summary>
public sealed class ChaseBeam
{
    public double x, y, angle, length;
    /// <summary>지금 보이는 폭(예고 중에는 0).</summary>
    public double width;
    public ChaseBeamStage stage;
    /// <summary>지금 단계가 시작된 뒤 지난 시간.</summary>
    public double time;

    public bool Firing => stage == ChaseBeamStage.Firing;
    public double EndX => x + System.Math.Cos(angle) * length;
    public double EndY => y + System.Math.Sin(angle) * length;
}

/// <summary>떨어지는 것 하나: 예고(delay) 동안 흔들리다가 떨어진다.</summary>
public sealed class ChaseFallingRock
{
    public double x, y, velocity, time, delay;
    public int width, height;
    /// <summary>내려앉아 길을 막는 덩어리(아니면 부서져 흩어진다).</summary>
    public bool pile;
    /// <summary>0이 아니면 부서지고 남은 조각의 칸 코드(맞아도 다치지 않는다).</summary>
    public byte code;
    /// <summary>내려앉을 높이와 떨어지기 시작한 높이.</summary>
    public double ground, startY;

    public bool IsPiece => code != 0;
    public bool IsWarning => time < delay;
}
