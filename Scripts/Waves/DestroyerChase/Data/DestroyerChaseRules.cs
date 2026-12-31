using System;
using UnityEngine;

/// <summary>최솟값~최댓값. 그때그때 이 안에서 고른다.</summary>
[Serializable]
public struct ChaseRange
{
    public double min, max;

    public ChaseRange(double min, double max)
    {
        this.min = min;
        this.max = max;
    }
}

/// <summary>
/// 추격 규칙값. 거리 단위는 칸, 속도는 칸/초이고, 거리는 모두 드릴 끝에서 Player까지다.
/// 간격을 일정하게 맞추려 조금씩 늦추거나 당기지 않는다 — 훑기·멈칫·돌진·물기를 불규칙하게 오가고, 바로 뒤까지 붙으면 오히려 빨라져 잡는다.
/// 보정은 '돌진을 멈추는 거리'에만 숨어 있어, 제 빠르기로 달리면 물리지 않고 느려지면 그 거리가 줄어 결국 물린다.
/// </summary>
[Serializable]
public sealed class DestroyerChaseRules
{
    [Header("제 빠르기(보통 Player가 그 구간을 나아가는 빠르기)")]
    public double paceRun = 6.5;
    public double paceClimb = 4.2;
    public double paceDrop = 7.0;
    [Tooltip("보스 속도 전체에 곱하는 값.")]
    public double speedScale = 1.0;
    [Tooltip("돌진을 멈추는 거리에 더하는 값. 키우면 멀리서 쫓아온다.")]
    public double roomBonus;

    [Header("물기: 이 거리 안에 들어오면 늦추지 않고 더 빨라져 잡는다")]
    public double biteDistance = 5;
    [Tooltip("보스 길로 잰 거리가 이만큼 더 멀어도 바로 뒤로 본다.")]
    public double biteLaneSlack = 2.6;
    [Tooltip("Player 빠르기에 더하는 값과 최소 속도.")]
    public double biteExtraSpeed = 5;
    public double biteMinSpeed = 11.5;
    [Tooltip("무는 시간. 이 거리를 벗어나면 그만두고 잠깐 쉰다.")]
    public double biteTime = 0.9;
    public double biteExit = 6.2;
    public ChaseRange biteRest = new ChaseRange(0.6, 1.0);

    [Header("숨은 보정: 돌진을 멈추는 거리")]
    [Tooltip("제 빠르기로 달리면 최댓값까지 늘고, 느려지면 최솟값까지 준다.")]
    public ChaseRange room = new ChaseRange(3.0, 6.6);
    public double roomClimbBonus = 1.0;
    [Tooltip("제 빠르기의 이 배수보다 빠르면 늘기 시작한다.")]
    public double roomParity = 0.86;
    public double roomShrink = 3.0;
    public double roomGrow = 1.5;

    [Header("훑기 · 멈칫 · 돌진")]
    [Tooltip("이만큼(그때그때 다르게) 벌어지면 갑자기 돌진한다.")]
    public ChaseRange farDistance = new ChaseRange(8.5, 13);
    [Tooltip("훑기: Player 빠르기의 배수와 시간.")]
    public ChaseRange cruiseScale = new ChaseRange(0.72, 1.05);
    public ChaseRange cruiseTime = new ChaseRange(0.4, 1.3);
    [Tooltip("멈칫: 제 빠르기의 배수와 시간.")]
    public ChaseRange creepScale = new ChaseRange(0.08, 0.32);
    public ChaseRange creepTime = new ChaseRange(0.5, 1.2);
    [Tooltip("돌진: 제 빠르기의 배수와, 멈추는 거리를 넘겨 더 다가가는 정도.")]
    public ChaseRange lungeScale = new ChaseRange(1.8, 2.7);
    public ChaseRange lungeOver = new ChaseRange(0, 1.8);
    public double acceleration = 34;
    public double deceleration = 30;
    public double maxSpeed = 27;

    [Header("느려질 때(뚝 멈추지 않게)")]
    [Tooltip("멈칫하는 동안 밀었다 걸렸다 하는 횟수(초당)와 그 배율.")]
    public double heaveRate = 1.5;
    public double heaveLow = 0.35;
    public double heaveHigh = 1.75;
    [Tooltip("목표 속도까지 이만큼 남으면 천천히 늦추기 시작해, 끝에는 감속의 이 배수만 쓴다.")]
    public double easeSpan = 5;
    public double easeEnd = 0.3;

    [Header("달리며 하는 포효(특수 구간에서는 쉰다)")]
    public ChaseRange roarInterval = new ChaseRange(8.0, 11.5);
    public double roarSlow = 0.35;
    public double roarOpen = 1.0;

    [Header("되돌아왔을 때")]
    [Tooltip("보스를 길로 이만큼 뒤에 두고, 직선으로도 드릴 끝·몸통이 이만큼 넘게 떨어지게 한다.")]
    public double restoreGap = 24;
    public double restoreClear = 10;
    public double restoreSide = 7;
    [Tooltip("이 시간 동안은 물지 않고, 돌진도 이 거리에서 멈춘다.")]
    public double restoreGrace = 2.6;
    public double restoreRoom = 8.5;

    [Header("닿음 · 피해(보스 몸·레이저·구멍은 피해가 아니라 '잡힘'이다)")]
    [Tooltip("머리는 목에서 끝으로 갈수록 좁아지는 드릴 모양이고, 벌리면 끝 쪽이 넓어진다.")]
    public double headNeckRadius = 1.5;
    public double headTipRadius = 0.3;
    public double headOpenRadius = 1.05;
    public double bodyRadius = 1.25;
    public double playerRadius = 0.55;
    public double sawDamage = 20;
    public double rockDamage = 20;

    [Header("막혀 있거나 머뭇거릴 때 길을 버리고 곧장 달려듦")]
    [Tooltip("나아가지 못한 시간 · 새 자리로 못 나아간 시간 · 달려드는 거리.")]
    public double huntWait = 2.8;
    public double huntBestWait = 4.5;
    public double huntDistance = 11;
    [Tooltip("이만큼 머뭇거리면 이 거리 안에서 덮친다.")]
    public double huntIdle = 0.7;
    public double huntReach = 9;
    public double huntSpeed = 11.5;
    [Tooltip("머리를 트는 빠르기(라디안/초).")]
    public double huntTurn = 2.7;
    public double huntMaxTime = 2.6;
    public double huntLastTime = 6;

    [Header("낙석: 보스가 물건·발판을 부수면 천장 바위가 차례로 떨어진다")]
    [Tooltip("바닥에서 천장까지 이만큼 넘는 곳에서만 떨어진다.")]
    public double rockRoom = 9;
    public double rockWarn = 0.55;
    [Tooltip("바위와 바위 사이의 시간, 한 번에 이어지는 수, 부서진 자리에서 Player 쪽으로 번지는 간격.")]
    public ChaseRange rockInterval = new ChaseRange(0.28, 0.48);
    public int rockChain = 3;
    public double rockPitch = 3.1;
    [Tooltip("이 거리·시간 안에서 부서진 것은 한 번으로 친다.")]
    public double rockMergeDistance = 3.2;
    public double rockMergeTime = 1.0;
    public int rockMax = 4;
    [Tooltip("보스 몸에서 이 거리 안에 닿으면 등에 맞고 부서진다.")]
    public double rockBossRadius = 1.5;
    [Tooltip("부서지고 남은 조각이 하나씩 떨어지는 시간과 번지는 깊이.")]
    public double looseFirst = 0.09;
    public double looseInterval = 0.07;
    public int looseDepth = 3;

    [Header("레이저(Admin 레이저와 같은 폭과 켜짐)")]
    public double beamWidth = 0.85;
    public double beamWarn = 0.7;
    public double beamGrow = 0.08;
    public double beamSettle = 0.15;
    public double beamFade = 0.15;
    public double beamRange = 70;
    [Tooltip("지나가는 물건·발판을 자르는 폭.")]
    public double beamCut = 0.85;

    [Header("몸")]
    [Tooltip("목 2 · 꼬리 3을 뺀 몸 마디 수.")]
    public int bodySegments = 9;
    [Tooltip("머리가 지형을 뚫는 반지름과 입을 벌릴 때 더하는 값.")]
    public double carveRadius = 2.05;
    public double carveRadiusOpen = 0.7;

    [Header("길에서 벗어남")]
    [Tooltip("동선에서 이보다 멀어진 채 이 시간이 지나면 되돌린다.")]
    public double lostDistance = 8.5;
    public double lostDistanceInSequence = 12;
    public double lostTime = 0.7;
}
