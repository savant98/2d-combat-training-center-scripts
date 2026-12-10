using System;
using UnityEngine;

/// <summary>추적자 상태(최종훈련 W1 추적 감독 <see cref="DungeonChase"/>).</summary>
public enum DungeonChaseState
{
    /// <summary>활성 전(또는 층이 끝나 멈춤).</summary>
    Dormant = 0,
    /// <summary>활성화 알림 — 이 동안 이동 시계가 멈춘다.</summary>
    Alerting = 1,
    /// <summary>Player가 없는 방을 지나 다가오는 중(논리 위치 = 방 id).</summary>
    Roaming = 2,
    /// <summary>Player 방 출입구 밖 — 경고가 끝나면 그 출입구로 나온다.</summary>
    Arriving = 3,
    /// <summary>실물이 Player 방에 있다.</summary>
    Present = 4,
    /// <summary>Player 방이 잠겨 문을 두드리는 중 — 끝나면 부수고 들어온다(잠금 해제).</summary>
    Breaching = 5,
    /// <summary>Player가 안전 방(휴식 방)에 있어 문 밖에서 기다리는 중 — 포기하면 물러난다.</summary>
    Waiting = 6,
}

/// <summary>
/// 추격 HUD용 읽기 전용 상태(최종훈련 W1, 2026-12-08). DungeonManager가 구현하고 화면 요소(<see cref="IDungeonChaseView"/>, DungeonChaseAlert)가 구독한다.
/// 게임플레이는 상태·이벤트만 내주고 그리기는 UI가 한다(AGENTS.md UI 접점 규칙). 남은 시간은 매 프레임 바뀌므로 이벤트 없이 읽는다.
/// </summary>
public interface IDungeonChaseSource
{
    /// <summary>지금 층에 추격 규칙이 있고 아직 끝나지 않았는지.</summary>
    bool HasChase { get; }
    /// <summary>추적자 상태.</summary>
    DungeonChaseState State { get; }
    /// <summary>Player 방까지 남은 방 수(출현 0, 문 밖·대기 1, 그 밖 BFS 거리, 모르면 -1).</summary>
    int RoomsAway { get; }
    /// <summary>지금 단계의 남은 시간(초 — 활성화 알림·출입구 경고·문 부수기·대기 포기). 시계가 없는 단계는 0.</summary>
    float PhaseRemaining { get; }
    /// <summary>광폭 단계(0 = 평상, 1~3 = 운반 중인 샘플 수).</summary>
    int BerserkLevel { get; }
    /// <summary>실물이 있고 경직 중인지.</summary>
    bool PursuerStaggered { get; }
    /// <summary>실물이 있으면 몸 중심 월드 좌표(화면 밖 화살표용).</summary>
    bool TryGetPursuerPoint(out Vector3 world);
    /// <summary>상태·남은 방 수·광폭 단계·경직이 바뀔 때.</summary>
    event Action Changed;
    /// <summary>추적자가 Player를 붙잡은 순간.</summary>
    event Action Caught;
}

/// <summary>추격 상태를 그리는 화면 요소. DungeonManager가 만든 뒤 Bind로 연결한다.</summary>
public interface IDungeonChaseView
{
    void Bind(IDungeonChaseSource source);
    void Unbind();
}
