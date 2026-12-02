using System;
using UnityEngine;

// 연구소 3차(2026-12-01) 원격 방어·포탑 Enemy 접점.
// 게임플레이(DungeonManager)가 읽기 전용 상태·이벤트를 내주고 UI는 'source is IDungeonRemoteDefenseSource'로 확인해 구독만 한다.

/// <summary>
/// 원격 방어 장치 종류(서버 홀 방어 장치·방 안 원격 콘솔 공용, 배치 설정 값과 같은 정수).
/// 7차(2026-12-02 사용자 — 전격 수류탄 방어 시설 삭제): 값 2(옛 전격 수류탄)는 비워 둔다 — 템플릿에 저장된 3·4가 그대로 맞도록 값을 당기지 않는다.
/// </summary>
public enum LabDefenseKind
{
    /// <summary>게틀링(기관총 탄 연사 — 9차: 탄창 7초분, 다 쓰면 3초 재장전).</summary>
    Gatling = 0,
    /// <summary>레이저포(짧은 충전 → 관통 광선 — 9차: 4초 연사하면 과열, 과열되면 5초 발사 불가).</summary>
    LaserCannon = 1,
    /// <summary>서버 방어막 즉시 재생성(콘솔마다 던전당 1회).</summary>
    ShieldRestore = 3,
    /// <summary>서버 본체 일부 회복(콘솔마다 던전당 1회).</summary>
    ServerRepair = 4,
}

/// <summary>
/// 원격 방어 상태(선택 인터페이스 — DungeonManager가 구현). 원격 조종 화면(UI)은 이것만 읽고, 취소(ESC)로 EndRemote를 부른다.
/// 서버 방어가 없는 던전이면 RemoteActive = false이고 나머지는 기본값이다.
/// </summary>
public interface IDungeonRemoteDefenseSource
{
    /// <summary>원격(또는 서버 홀에서 직접) 조종 중인지.</summary>
    bool RemoteActive { get; }
    LabDefenseKind RemoteKind { get; }
    /// <summary>서버 홀에서 장치를 직접 조종 중인지(원격 콘솔이 아니라).</summary>
    bool RemoteIsLocal { get; }
    /// <summary>
    /// 원격 시야(서버 홀 실시간 카메라 — 화면과 같은 비율의 RenderTexture, 후처리 포함). 원격 콘솔로 조종할 때만 있고 서버 홀에서 직접 조종하면 null이다.
    /// UI는 화면 가득(늘여서) 깔고 그 위에 조준점·상태를 그린다. 메인 카메라는 그대로 Player 쪽을 그리므로 이 그림이 덮어야 서버 홀이 보인다.
    /// </summary>
    Texture RemoteViewTexture { get; }
    /// <summary>조준점(화면 픽셀 — 크로스헤어). 원격이면 RemoteViewTexture를 화면 가득 깔았을 때의 화면 좌표, 직접이면 메인 카메라 화면 좌표.</summary>
    Vector2 RemoteAimScreen { get; }
    /// <summary>
    /// 같은 종류 장치 중 지금 조종하는 것(0부터)과 그 수. 9차(2026-12-03 사용자 — '원격 방어 시설도 시설마다 연결된 방어 체계가 달라야'):
    /// 원격 콘솔은 홀 장치 하나에 묶이므로 원격 조종 중에는 늘 0·1이다(무기 교체 키로 다른 장치로 바꾸지 않는다).
    /// </summary>
    int RemoteDeviceIndex { get; }
    int RemoteDeviceCount { get; }
    /// <summary>9차: 조종 중인 장치 이름(층 포함 — 예: "1층 게틀링", "2층 레이저포"). 조종 중이 아니면 빈 문자열.</summary>
    string RemoteDeviceLabel { get; }
    /// <summary>레이저 충전(0~1).</summary>
    float RemoteCharge01 { get; }
    /// <summary>9차 게틀링 탄약(사용자 — '최대 7초 동안 발사할 탄약, 다 쓰면 3초 재장전'): 남은 탄·탄창 크기(게틀링이 아니면 0·0).</summary>
    int RemoteAmmo { get; }
    int RemoteAmmoMax { get; }
    /// <summary>9차 게틀링 재장전 중인지와 진행(0 → 1, 재장전이 아니면 0).</summary>
    bool RemoteReloading { get; }
    float RemoteReload01 { get; }
    /// <summary>9차 레이저포 과열 게이지(0~1, 사용자 — '4초 연사하면 과열, 쉬면 빠르게 줄어듦'). 레이저포가 아니면 0.</summary>
    float RemoteHeat01 { get; }
    /// <summary>9차 레이저포 과열 잠금(게이지가 가득 차면 5초 발사 불가)인지와 남은 잠금 비율(1 → 0, 잠금이 아니면 0).</summary>
    bool RemoteOverheated { get; }
    float RemoteOverheat01 { get; }
    /// <summary>1회 원격 콘솔(방어막 재생성·서버 회복)을 이미 썼는지(지도 배지를 흐리게).</summary>
    bool IsConsoleSpent(int room, int propIndex);
    /// <summary>조종 시작·종료·소진 등 큰 변화(같은 프레임 여러 번이어도 한 번).</summary>
    event Action RemoteChanged;
    /// <summary>원격 조종을 끝낸다(UI 취소).</summary>
    void EndRemote();
}

/// <summary>
/// 포탑 받침(PropTurretMount)이 낸 포탑 Enemy(LabSentryFloor·LabSentryCeiling)에 정지·재가동을 알리는 접점. 포탑 Enemy 루트의 부품이 구현한다
/// (방 클리어 = 정지: AI 멈춤·정지 자세, 해제 = 다시 작동). instant면 연출 없이 바로 그 자세로.
/// </summary>
public interface IDungeonSentry
{
    void SetSentryHalted(bool halted, bool instant);
    bool SentryHalted { get; }
}

/// <summary>
/// 원격 방어 장치(방 안 콘솔·서버 홀 방어 장치)가 던전 진행에 묻고 요청하는 접점(DungeonManager가 구현). 장치는 DungeonFacilityHost.Current as IDungeonRemoteHost로 찾는다.
/// </summary>
public interface IDungeonRemoteHost
{
    /// <summary>이 콘솔을 지금 쓸 수 있는지(그 방 제압·서버 방어 진행 중·서버 살아 있음·1회 콘솔 미소진·연결할 홀 장치 있음).</summary>
    bool CanUseConsole(PropRemoteConsole console);
    /// <summary>콘솔을 쓴다(무기 = 원격 조종 시작, 지원 = 바로 작동). 받아들이면 true.</summary>
    bool TryUseConsole(PropRemoteConsole console);
    /// <summary>1회 콘솔을 이미 썼는지.</summary>
    bool ConsoleSpent(PropRemoteConsole console);
    /// <summary>서버 홀에서 이 방어 장치를 직접 조종할 수 있는지.</summary>
    bool CanUseDefenseLocally(PropDefenseWeapon weapon);
    bool TryUseDefenseLocally(PropDefenseWeapon weapon);
    /// <summary>방어 장치가 노리는 적(서버 홀의 습격 적).</summary>
    System.Collections.Generic.IReadOnlyList<EnemyController> DefenseTargets { get; }
}
