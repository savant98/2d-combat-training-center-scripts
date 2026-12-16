/// <summary>
/// 장착한 3단계 기술이 같은 쿨다운을 쓰는 완전 차지도 지원할 때 구현한다.
/// 비용 확인과 사용 처리가 끝난 뒤 준비하고, 발동 중 취소되면 전용 연출을 즉시 해제한다.
/// </summary>
public interface IFullChargeGearSkill
{
    void PrepareFullCharge(CharacterController2D actor);
    void InterruptFullCharge(CharacterController2D actor);
}
