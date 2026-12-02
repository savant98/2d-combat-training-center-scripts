using System;
using System.Collections.Generic;
using UnityEngine;

// 연구소 던전(광학병기훈련) 서버 방어의 화면 접점(2026-11-30, 2차 2026-12-01).
// 2차: 샘플 기믹 삭제(사용자 2차 지적 8) — 목표는 모든 전투 구역 제압(RoomsCleared/RoomsTotal), 다 채우면 서버가 출구 문으로 변한다.
// 게임플레이(DungeonManager)가 읽기 전용 상태·이벤트를 내주고, UI는 'source is IDungeonServerSource'로 확인해 구독만 한다.
// 기존 던전 인터페이스에는 멤버를 더하지 않는다(회귀의 가짜 구현 보호) — 새 기능은 이 선택 인터페이스로 묻는다.

/// <summary>서버 습격 진행 단계.</summary>
public enum DungeonSiegePhase
{
    /// <summary>아직 습격이 시작되지 않았다(첫 클리어 방 수가 문턱 미만) 또는 서버 방어가 없는 던전.</summary>
    Dormant = 0,
    /// <summary>습격 사이 휴식(다음 예고까지 기다림).</summary>
    Calm = 1,
    /// <summary>예고(경보·카운트다운) — 끝나면 습격대가 나온다.</summary>
    Warning = 2,
    /// <summary>습격대가 홀에 있다(남은 습격 적이 있으면 이 단계, 다음 예고 시각이 되면 Warning으로 겹쳐 넘어간다).</summary>
    Raid = 3,
    /// <summary>모든 전투 구역 제압 뒤 — 새 습격을 예약하지 않고, 남은 습격 적은 Player를 노리며, 서버는 더 피해를 받지 않는다.</summary>
    Secured = 4,
}

/// <summary>서버 경보 종류(화면 경보 띠·소리).</summary>
public enum DungeonSiegeAlert
{
    /// <summary>습격 시작 조건을 채웠다(첫 예고 전 안내).</summary>
    SiegeArmed = 0,
    /// <summary>예고가 시작됐다(곧 습격).</summary>
    RaidIncoming = 1,
    /// <summary>습격대가 나왔다.</summary>
    RaidStarted = 2,
    /// <summary>서버 쉴드가 깨졌다(본체 피해 시작).</summary>
    ShieldDown = 3,
    /// <summary>서버 본체가 위험 구간(판단값 35% 이하)에 들어섰다.</summary>
    ServerCritical = 4,
    /// <summary>홀의 습격 적을 모두 처치했다.</summary>
    RaidRepelled = 5,
    /// <summary>모든 전투 구역을 제압했다(습격 종료 — 서버가 출구 문으로 변한다).</summary>
    SectorSecured = 7,
    /// <summary>서버 본체가 파괴됐다(훈련 실패).</summary>
    ServerDestroyed = 8,
    // 6·9·10은 1차 샘플 경보(반납·집음·운반 거절) 자리였다 — 다시 쓰지 않는다.
    /// <summary>3차: 원격 콘솔로 서버 방어막을 즉시 재생성했다.</summary>
    ShieldRestored = 11,
    /// <summary>3차: 원격 콘솔로 서버 본체를 회복했다.</summary>
    ServerRepaired = 12,
}

/// <summary>습격 적 하나의 표시용 상태(CCTV 오버레이·HUD 수).</summary>
public readonly struct DungeonRaiderInfo
{
    /// <summary>적 종류 이름(Prefab 이름 — Roller·Swarmer·Drone·Jumper·Sniper 등).</summary>
    public readonly string kind;
    /// <summary>체력 비율(0~1).</summary>
    public readonly float health01;
    /// <summary>서버 홀 방 로컬 좌표(몸통 중심).</summary>
    public readonly Vector2 local;
    public readonly bool flying;

    public DungeonRaiderInfo(string kind, float health01, Vector2 local, bool flying)
    {
        this.kind = kind;
        this.health01 = health01;
        this.local = local;
        this.flying = flying;
    }
}

/// <summary>
/// 서버 방어 상태(선택 인터페이스 — DungeonManager가 구현). 서버 방어가 없는 던전이면 HasServer = false이고 나머지 값은 0·빈 값이다.
/// 좌표는 방 로컬(DungeonRoomDetail과 같은 기준)이다.
/// </summary>
public interface IDungeonServerSource
{
    /// <summary>지금 던전에 서버 방어가 있는지.</summary>
    bool HasServer { get; }
    float ShieldCurrent { get; }
    float ShieldMax { get; }
    float HealthCurrent { get; }
    float HealthMax { get; }
    DungeonSiegePhase SiegePhase { get; }
    /// <summary>지금 단계의 남은 시간(초): Calm = 다음 예고까지, Warning = 습격까지, 그 밖은 0.</summary>
    float PhaseTimeRemaining { get; }
    /// <summary>시작된 습격 수(1부터, 아직 없으면 0).</summary>
    int RaidNumber { get; }
    /// <summary>습격이 시작되기까지 더 클리어해야 하는 전투 방 수(시작됐으면 0).</summary>
    int RoomsUntilSiege { get; }
    /// <summary>살아 있는 습격 적(표시용 복사본 — 프레임마다 다시 만들지 않는다).</summary>
    IReadOnlyList<DungeonRaiderInfo> Raiders { get; }
    /// <summary>제압한 전투 구역 수(목표 진행 — 서버 홀 제외).</summary>
    int RoomsCleared { get; }
    /// <summary>제압해야 하는 전투 구역 수(다 채우면 서버가 출구 문으로 변한다).</summary>
    int RoomsTotal { get; }
    /// <summary>Player가 지금 서버 홀에 있는지.</summary>
    bool PlayerInHall { get; }
    /// <summary>서버 홀 방 id(없으면 -1).</summary>
    int HallRoom { get; }
    /// <summary>서버 홀 실내(방 로컬).</summary>
    Rect HallInterior { get; }
    /// <summary>CCTV 영상(RequestCctvFrame이 마지막으로 그린 RenderTexture). 아직 없으면 null.</summary>
    Texture CctvTexture { get; }
    /// <summary>CCTV 영상이 담는 범위(방 로컬). 오버레이 좌표 변환에 쓴다.</summary>
    Rect CctvLocalRect { get; }
    /// <summary>CCTV 영상을 지금 한 번 그린다(일시정지 중에도 된다). aspect = 영상 비율(UI 영상 자리 — 그 비율로 그려 여백 없이 꽉 채운다).
    /// 서버가 없거나 그릴 수 없으면 false.</summary>
    bool RequestCctvFrame(float aspect = 16f / 9f);
    /// <summary>쉴드·체력·단계·습격 적 수·구역 제압 수가 바뀌었을 때(같은 프레임에 여러 번 바뀌어도 한 번).</summary>
    event Action ServerChanged;
    event Action<DungeonSiegeAlert> Alert;
}
