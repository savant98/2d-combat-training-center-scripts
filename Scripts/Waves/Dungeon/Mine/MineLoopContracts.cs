// 폐광 3차 리메이크(2026-12-10 G1) 던전 루프의 공용 계약 — 위협 척도·잔해 상태. 게임플레이가 읽기 전용 값·이벤트를 내주고 규칙·UI가 읽는다.
// 다른 던전 작업과 충돌을 줄이려고 DungeonContracts.cs와 따로 둔다. 이 단계에서는 형만 두고 구현은 뒤 단계에서 붙는다(지금 실행 경로는 이 형을 쓰지 않는다).

/// <summary>
/// 던전 위협(적 구성 단계)을 무엇으로 잴지. 조우 규칙 SO가 직렬화해 쓰므로 번호를 바꾸지 않는다(끝에만 덧붙인다).
/// </summary>
public enum DungeonThreatMeasure
{
    /// <summary>클리어한 방 수(기존 동작).</summary>
    RoomClears = 0,
    /// <summary>운송 진행.</summary>
    HaulProgress = 1,
}

/// <summary>위협 척도를 알려 주는 선택 인터페이스.</summary>
public interface IDungeonThreatMeasureSource
{
    DungeonThreatMeasure Measure { get; }
}

/// <summary>
/// 출입구를 막은 잔해의 상태(선택 인터페이스). 소켓 번호는 IDungeonDetailSource.DoorState(roomId, socket)와 같다.
/// 체력은 남은 체력이다(0이 되면 치워진다).
/// </summary>
public interface IDungeonRubbleSource
{
    /// <summary>이 층의 잔해 수.</summary>
    int RubbleTotal { get; }
    /// <summary>치운 잔해 수.</summary>
    int RubbleCleared { get; }
    /// <summary>roomId 방 socket번 출입구에 잔해가 남아 있으면 true와 남은 체력·최대 체력.</summary>
    bool RubbleAt(int roomId, int socket, out float health, out float healthMax);
    /// <summary>잔해의 금 단계(남은 체력 4등분)나 치움 여부가 바뀔 때만(roomA, roomB — 잔해가 막은 연결의 두 방).</summary>
    event System.Action<int, int> RubbleChanged;
}
