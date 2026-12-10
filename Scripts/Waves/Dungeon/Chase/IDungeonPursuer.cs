using System;
using UnityEngine;

/// <summary>
/// 던전 추적자(최종훈련 W1, 2026-12-08) 실물 계약. 추적 감독(DungeonManager.Chase)이 WaveManager.SpawnEnemy로 생성한 적의 루트에서 찾는다.
/// - 실물은 Player와 같은 방에 있을 때만 존재한다. 모든 방이 같은 원점에 서므로 방을 바꾸면 감독이 풀로 거둔다.
/// - 추적자는 파괴되지 않는다(체력이 줄지 않음). 짧은 시간에 큰 피해가 쌓이면 잠시 경직된다.
/// - 광폭 단계는 운반 중인 샘플 수로 감독이 정한다. 속도·피해·예고 시간 배율은 추적자 패턴 데이터(Enemy Tool에서 편집)가 정한다.
/// </summary>
public interface IDungeonPursuer
{
    /// <summary>루트 Transform(생성·회수·위치 계산 기준).</summary>
    Transform Root { get; }

    /// <summary>광폭 단계(0 = 평상, 1~3 = 운반 중인 샘플 수).</summary>
    int BerserkLevel { get; }

    /// <summary>광폭 단계를 바꾼다(같은 값이면 아무것도 하지 않는다). 생성 직후에도 감독이 한 번 부른다.</summary>
    void SetBerserk(int level);

    /// <summary>경직 중인가(큰 피해 누적 → 일정 시간 정지).</summary>
    bool IsStaggered { get; }

    /// <summary>
    /// 감독이 방에 내보낸 직후 한 번 부른다. inward = 출입구 바깥에서 방 안쪽을 향하는 단위 방향(처음 몇 프레임 이 방향으로 나와 문틀에 걸리지 않게 한다).
    /// </summary>
    void OnEmerge(Vector2 inward);

    /// <summary>Player를 붙잡아 큰 피해를 준 순간(감독이 HUD 알림·소리에 쓴다).</summary>
    event Action<IDungeonPursuer> CaughtPlayer;
}
