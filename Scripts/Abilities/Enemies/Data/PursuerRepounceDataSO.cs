using UnityEngine;

// 추적자(Pursuer) 광폭 재덮치기: 광폭(샘플 운반 중)에서 잡기 돌진이 빗나가면, 잡기 돌진이 끝날 때 한 번만 예약되어 다시 덮친다(예약 전용, 가중치 선택 없음).
// 예고(톱날 1080°/s·불꽃·배 가시 .45·마지막 .15초 코어 깜빡임·예고선)는 잡기 돌진과 같고, 끝나면 잡기 돌진의 쿨타임을 처음부터 다시 센다.
// 조준·돌진 속도·사거리·잡기 피해·밀어냄·물러남은 잡기 돌진(Pursuer_Lunge_Data) 값을 씁니다(돌진·천장 낙하·재덮치기 공용).
// 이 SO의 공통 시간 필드: windupTime = 재덮치기 준비(0.35초), executeTime = 돌진 최대 시간, recoverTime = 빗나간 뒤 멈춤(0.45초), cooldown = 0(잡기 돌진 1회당 1번).
[CreateAssetMenu(menuName = "Enemy/Ability Data/Pursuer Repounce")]
public class PursuerRepounceDataSO : EnemyAbilityDataSO
{
    [Header("Repounce (공용 수치 = Pursuer_Lunge_Data)")]
    [Tooltip("켜면 광폭일 때만 재덮치기합니다. 조준·돌진·잡기 피해·밀어냄·물러남은 잡기 돌진(Pursuer_Lunge_Data) 값을 씁니다(돌진·천장 낙하·재덮치기 공용).")]
    public bool requireBerserk = true;
}
