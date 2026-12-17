// 충전 단계와 별개로 기어 키를 누르는 순간 대상을 확정하는 기술.
// 표식과 시전 상태는 무장을 공유하는 다른 플레이어와 섞이지 않도록 시전자에 둔다.
public abstract class ContextGearWeaponSO : WeaponBaseSO
{
    public abstract bool FindTarget(PlayerController player, bool commit);
    public abstract void HideTarget(PlayerController player);
    public abstract void Cancel(PlayerController player);
}
