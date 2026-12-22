// 추진기로 나는 패턴(2026-12-21 Supervisor 지그재그 비행 — 날개 로켓 추진기). 외형 구동부(SupervisorRig)가 지금 패턴에서 읽는다.
// ThrusterLevel: 0 = 분사 없음, 1 = 보통 비행, 1보다 크면 더 세게(급강하 등). 방향은 구동부가 적의 속도 반대쪽으로 정한다.
public interface IEnemyThrusterFlight
{
    float ThrusterLevel { get; }
}
