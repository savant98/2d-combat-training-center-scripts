public static class ArmamentMenuGuide
{
    public static string TraitName(PlayerArmamentSO armament) => armament?.armamentId switch
    {
        "Hammer" => "충전 방어막",
        "Rifle" => "탄창 · 화상",
        "Sword" => "필살 스택",
        "Railgun" => "과열 · 충전",
        _ => null
    };

    public static string CardDescription(PlayerArmamentSO armament) => armament?.armamentId switch
    {
        "Hammer" => $"평타 {PlayerWeaponTraits.BarrierHitsToFull}번으로 최대 {PlayerWeaponTraits.BarrierCapacity:0} 방어막 충전\n받는 피해를 먼저 막으며 파괴 후 {PlayerWeaponTraits.BarrierRebuildDelay:0}초 뒤 충전 가능",
        "Rifle" => $"{PlayerWeaponTraits.MagazineCapacity}발 탄창 · 단발 연사 · 다 쓰거나 {PlayerWeaponTraits.IdleReloadDelay:0.#}초 쉬면 장전\n화상 최대 {EnemyBurn.Capacity}중첩 · 기관총 피해 증가",
        "Sword" => $"돌진 베기 적중 시 필살 +1 · 최대 {PlayerWeaponTraits.ResolveCapacity}스택\n표식에 추적섬멸 · 기어 2칸 소모 · 성공 시 필살 +3",
        "Railgun" => $"연속 {PlayerWeaponTraits.RailShotsToOverheat}발에 과열 · 사격 중지 시 냉각\n폭발 후 {PlayerWeaponTraits.OverheatDuration:0}초 동안 무장 복구",
        _ => armament != null ? armament.description : string.Empty
    };

    public static string SecondaryDescription(WeaponBaseSO weapon) => weapon switch
    {
        HealingWeaponSO heal => $"준비가 끝나면 체력을 {heal.damageInfo.damage:0.##} 회복합니다.",
        DroneSpawnWeaponSO drone when drone.dronePrefab is AutoBreakDrone =>
            $"{drone.droneLifeTime:0.##}초 동안 적에게 돌진하는 드론을 소환합니다.",
        DroneSpawnWeaponSO drone when drone.dronePrefab is AutoAttackDrone =>
            $"{drone.droneLifeTime:0.##}초 동안 적을 향해 사격하는 드론을 소환합니다.",
        _ => weapon != null ? weapon.unlockInfo.description : string.Empty
    };

    public static (string summary, string synergy) Gear(WeaponBaseSO weapon) => weapon switch
    {
        CounterWeaponSO => ("반격 성공 후 공격을 누르면 게이지 2칸을 더 써서 같은 범위의 2연타와 지면 평탄화까지 무적으로 이어갑니다. 연계 시 반격 재사용 대기 10초.",
            "재생성 대기 중이 아닐 때 반격에 성공하면 해머 방어막이 100%로 채워집니다."),
        HammerMobileStrikeWeaponSO => ("최대 12칸 돌진하며 적을 모아 올려친 뒤 내려찍습니다. 강적 앞에서 최대 3회 타격합니다. 브레이크 중에도 강적이 물러난 만큼만 전진합니다.",
            "추가 속성 엘리트 적도 경직·끌려나가며(본래 쉴드 적 제외), 타격 피해로 해머 방어막이 충전됩니다."),
        HammerGroundFlatteningWeaponSO => ("몸과 해머를 360° 회전시킨 뒤 도약해 바닥을 내려찍고, 착탄점에서 응축된 폭발을 한 번 일으킵니다.",
            "강경직으로 일반·비행·추가 속성 엘리트 적을 날려 보내며(본래 쉴드 적 제외), 적중 시 해머 방어막이 크게 충전됩니다."),
        HammerGroundExplosionWeaponSO => ($"게이지를 모두 써 바닥을 내려찍습니다. 잠시 뒤 착탄점에서 빛기둥이 솟아 넓은 범위를 {HammerGroundFlatteningColumn.Hits}회 타격합니다.",
            "지면 평탄화와 재사용 대기시간을 따로 씁니다. 마지막 타격이 강경직으로 적을 날려 보내며, 적중 시 해머 방어막이 크게 충전됩니다."),
        RangedWeaponSO ranged when ranged.projectilePrefab is SpinningHammerShot
            => ("회전하는 해머를 던져 진행 경로의 적을 공격합니다.",
                "멀리 있는 적에게 피해를 줘도 해머 방어막이 충전됩니다."),
        MeleeWeaponSO => ("해머를 내려쳐 지면을 강하게 타격합니다.",
            "타격 피해로 해머 방어막을 충전합니다. 방어막 유지 중과 파괴 직후에는 충전이 멈춥니다."),
        HandCannonWeaponSO => ("정면의 좁은 부채꼴 범위를 한 번에 공격합니다.",
            "화상에 걸린 적을 맞히면 화상 중첩 수만큼 연속 폭발해 추가 피해를 주고, 그 화상은 모두 꺼집니다."),
        IncendiaryMountWeaponSO => ($"기본 공격을 최대 {PlayerWeaponTraits.IncendiaryCapacity}발의 관통 작열탄으로 바꿉니다. 공격 키를 누르고 있으면 연사하며, 탄을 소진하거나 장착 시간이 끝나면 라이플로 돌아옵니다.",
            $"적을 관통할 때마다 폭발합니다. 폭발에 맞은 적은 탄 한 발당 화상이 1중첩 쌓입니다. 화상은 최대 {EnemyBurn.Capacity}중첩이며 {EnemyBurn.TickInterval:0.#}초마다 피해를 주고, 마지막 부여 {EnemyBurn.Duration:0}초 뒤부터 {EnemyBurn.Duration:0}초마다 1중첩씩 꺼집니다."),
        MachineGunMountWeaponSO mount => ($"{mount.mountDuration:0.#}초 동안 기본 공격을 무한탄창 기관총으로 바꿉니다.",
            $"기관총은 {PlayerWeaponTraits.MachineGunHitsPerBurn}발 적중마다 화상 1중첩을 쌓고, 중첩 수에 비례해 피해가 증가합니다."),
        SwordDashWeaponSO => ("정면으로 돌진한 뒤 지나온 경로의 적을 4회 벱니다. 돌진 중에는 무적입니다.",
            "한 번의 돌진 베기가 한 명 이상에게 적중하면 필살 1스택을 얻습니다."),
        SwordWaveWeaponSO wave => ("빠르게 뛰어올라 회전하며 대각선 아래로 검기를 날립니다. 검기는 지형을 통과합니다.",
            $"필살 {wave.ResolveCost}스택을 소모합니다. 적중한 대상마다 {wave.WavePrefab.HitsPerTarget}회 피해를 줍니다."),
        SwordPursuitWeaponSO pursuit => ($"{pursuit.targetRange:0}칸 안의 가장 가까운 적에게 파고들어 주변을 {SwordPursuit.CutCount}번 벤 뒤, 폭발과 함께 되돌아오며 크게 벱니다.",
            $"기어 3단계에서 필살 {pursuit.ResolveCost}스택을 소모합니다. 브레이크 표식이 뜬 적에게는 필살 없이 기어 2칸만으로 바로 발동합니다."),
        SwordFinisherWeaponSO finisher => ("화면을 가르는 참격으로 범위 안의 적을 공격합니다.",
            $"기어 4단계에서 필살 {finisher.ResolveCost}스택을 소모합니다. HP 피해를 받으면 필살이 1스택 감소합니다."),
        RailgunChargeWeaponSO => ($"총열을 바로 식혀 과열을 0%로 되돌리고 {PlayerWeaponTraits.ChargeDuration:0}초 동안 레일건 계열 공격을 강화합니다.",
            "기본 사격과 유도탄 뒤 약 0.067초 간격으로 추가타 2발이 이어집니다. 파괴 광선은 본체 피해 2틱마다 미니 레이저 2발을 발사합니다."),
        StarSpearWeaponSO => ("유도탄을 소환합니다. 유도탄은 주변의 적을 찾아 날아가 폭발합니다.",
            "레일건 충전 중 소환하면 유도탄마다 미니 유도탄 2발이 약 0.067초 간격으로 뒤따라 날아갑니다."),
        LaserWeaponSO => ("정면으로 지속 광선을 발사해 적에게 반복 피해를 줍니다.",
            "레일건 충전 상태에서 발사하면 본체 피해 2틱마다 미니 레이저 2발을 시간차로 발사합니다."),
        _ => (string.Empty, string.Empty)
    };
}
