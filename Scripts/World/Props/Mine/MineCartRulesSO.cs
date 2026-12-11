using System;
using UnityEngine;

/// <summary>
/// 광차 한 상태(빈 광차·적재 광차)의 주행 값(폐광 3차 G3 — 사용자 결정 D1). 직렬화 데이터라 SO 접미사를 붙이지 않는다.
/// 옛 MineCart 직렬화 키(maxSpeed·topSpeed·accelTime·departSpeed·minRunSpeed·brakeDecel·reverseBrake·arriveSpeed)를 옮겨 왔다.
/// </summary>
[Serializable]
public sealed class MineCartDriveProfile
{
    [Min(1f), Tooltip("순항 속도(칸/초 — 평지에서 모터가 맞추는 속도, 옛 maxSpeed).")] public float cruiseSpeed = 22f;
    [Min(1f), Tooltip("최고 속도(칸/초 — 내리막 중력 가속의 상한).")] public float topSpeed = 34f;
    [Min(.1f), Tooltip("정지에서 순항 속도까지 모터만으로 걸리는 시간(초).")] public float accelTime = 2f;
    [Min(0f), Tooltip("출발 직후 속도(칸/초).")] public float departSpeed = 4f;
    [Min(0f), Tooltip("오르막에서도 모터가 지키는 최저 속도(칸/초 — 멈춰 뒤로 굴러가지 않는다).")] public float minRunSpeed = 10f;
    [Min(1f), Tooltip("도크·하역 단말기·닫힌 출입구 앞 감속(칸/초²).")] public float brakeDecel = 14f;
    [Min(1f), Tooltip("방향 전환 제동(칸/초², 반대 방향키 유지). 45° 경사 중력(28 × sin45 ≈ 19.8)보다 커야 언덕에서도 선다.")] public float reverseBrake = 40f;
    [Min(0f), Tooltip("정차 자리에 닿을 때의 최저 속도(칸/초).")] public float arriveSpeed = 1.5f;

    public MineCartDriveProfile() { }

    public MineCartDriveProfile(float cruise, float top, float accel, float depart, float minRun, float brake, float reverse, float arrive)
    {
        cruiseSpeed = cruise;
        topSpeed = top;
        accelTime = accel;
        departSpeed = depart;
        minRunSpeed = minRun;
        brakeDecel = brake;
        reverseBrake = reverse;
        arriveSpeed = arrive;
    }

    /// <summary>빈 광차 기본값(D1): 순항 22·최고 34·가속 2초·출발 4·오르막 최저 10·제동 14·방향 전환 40·도착 1.5.</summary>
    public static MineCartDriveProfile EmptyDefault() => new MineCartDriveProfile(22f, 34f, 2f, 4f, 10f, 14f, 40f, 1.5f);

    /// <summary>적재 광차 기본값(D1 6차 확정): 순항 7·최고 14·가속 4초·출발 1.5·오르막 최저 3.5·제동 10·방향 전환 24·도착 1.2.</summary>
    public static MineCartDriveProfile LoadedDefault() => new MineCartDriveProfile(7f, 14f, 4f, 1.5f, 3.5f, 10f, 24f, 1.2f);
}

/// <summary>
/// 던전 광차 규칙(폐광 3차 G3 — 설계 A3 3.1). 던전 광차 Prefab(DungeonPropMineCart)의 MineCart.rules가 가리킨다.
/// - 빈 광차·적재 광차 주행 프로필(사용자 결정 D1): 빈 광차는 빠르게 방을 오가고(무적 — D2), 적재 광차는 적이 따라붙을 만큼 느리다.
///   적재 순항 7은 지상 적의 지속 속도(6~7)보다 조금 빠르고, 오르막(최저 3.5)에서는 따라잡히고 내리막(최고 14)에서는 떼어 낸다.
/// - 공통: 레일 기울기 중력·순항 초과 감쇠·갈림길 감속.
/// - 들이받기(G4)·잔해 재출발(G4)·충돌 탐침(G8) 키도 이 에셋에 둔다(그 단계가 읽는다).
///   에셋은 G3에서 이 필드 기본값으로 한 번 만든다(생성 도구는 에셋이 있으면 값을 건드리지 않는다). 그 뒤 기본값을 바꾸면 이미 만든 에셋에는
///   반영되지 않으므로 에셋 값도 함께 고친다(해당 키만 SerializedObject로 쓰고 그 에셋만 저장).
/// - 에셋이 비어 있어도(회귀가 에셋 없이 광차를 만들 때) MineCart는 코드 안 기본값(Default)으로 같은 값을 쓴다.
/// </summary>
[CreateAssetMenu(menuName = "Training/Dungeon Mine/Cart Rules", fileName = "MineCartRules")]
public sealed class MineCartRulesSO : ScriptableObject
{
    public const float DefaultSlopeAccel = 28f, DefaultOverspeedDrag = .9f, DefaultJunctionDrag = .04f;
    // 들이받기·잔해 재출발 코드 기본값(G4) — 필드 기본값과 MineCart(규칙 에셋이 비었을 때)가 같은 상수를 쓴다.
    public const float DefaultRamMinSpeed = 4f, DefaultRamDamagePerSpeed = 4f, DefaultRamPushPerSpeed = .6f, DefaultRamPushMax = 16f,
        DefaultRamLift = 5f, DefaultRamShieldPushScale = .35f, DefaultRamCooldown = .6f, DefaultRamDrag = .08f, DefaultBarrierResumeDelay = .6f;
    // 끊긴 레일 포물선 대표 속도의 옛 비율(옛 순항 18에서 {13, 21}).
    private const float FlightLowRatio = 13f / 18f, FlightHighRatio = 21f / 18f;

    [Header("주행 프로필(사용자 결정 D1)")]
    [Tooltip("빈 광차(화물 없음 — 적 공격·함정 피해 면제).")] public MineCartDriveProfile empty = MineCartDriveProfile.EmptyDefault();
    [Tooltip("적재 광차(화물 실음 — 피해·조준 대상).")] public MineCartDriveProfile loaded = MineCartDriveProfile.LoadedDefault();

    [Header("공통 주행")]
    [Min(0f), Tooltip("레일 기울기 중력(칸/초² × sin θ, 내리막 +·오르막 −) — 롤러코스터 가감속.")] public float slopeAccel = DefaultSlopeAccel;
    [Min(0f), Tooltip("순항 속도를 넘은 만큼을 초당 이 비율로 줄인다(내리막에서 붙은 속도가 평지에서 순항으로 돌아온다).")] public float overspeedDrag = DefaultOverspeedDrag;
    [Min(0f), Tooltip("갈림길을 지날 때 잃는 속도 비율.")] public float junctionDrag = DefaultJunctionDrag;

    [Header("들이받기(G4 — 설계 A3 3.2.4)")]
    [Min(0f)] public float ramMinSpeed = DefaultRamMinSpeed;
    [Min(0f)] public float ramDamagePerSpeed = DefaultRamDamagePerSpeed;
    [Min(0f)] public float ramPushPerSpeed = DefaultRamPushPerSpeed;
    [Min(0f)] public float ramPushMax = DefaultRamPushMax;
    [Min(0f)] public float ramLift = DefaultRamLift;
    [Min(0f)] public float ramShieldPushScale = DefaultRamShieldPushScale;
    [Min(0f)] public float ramCooldown = DefaultRamCooldown;
    [Min(0f)] public float ramDrag = DefaultRamDrag;

    [Header("잔해 재출발(G4 — 설계 A3 3.2.3)")]
    [Min(0f)] public float barrierResumeDelay = DefaultBarrierResumeDelay;

    [Header("충돌 탐침(G8 — 설계 A3 3.3.4)")]
    [Min(0f)] public float crashProbeInset = .15f;
    [Min(0f)] public float crashProbeBottom = .35f;

    /// <summary>화물 상태에 맞는 주행 프로필(비어 있으면 코드 안 기본값). 에셋이 가진 인스턴스 그대로라 읽기 전용 — 수정 금지.</summary>
    public MineCartDriveProfile For(bool loaded) => (loaded ? this.loaded : empty) ?? Default(loaded);

    /// <summary>코드 안 기본 프로필(새 개체 — 에셋이 없을 때 MineCart가 쓴다).</summary>
    public static MineCartDriveProfile Default(bool loaded) => loaded ? MineCartDriveProfile.LoadedDefault() : MineCartDriveProfile.EmptyDefault();

    /// <summary>끊긴 레일 포물선 대표 속도(느림, 빠름) — 순항 × 13/18, × 21/18(옛 {13, 21}과 옛 순항 18의 비율). 빈 22 → (15.9, 25.7), 적재 7 → (5.1, 8.2).</summary>
    public Vector2 FlightSpeeds(bool loaded)
    {
        float cruise = For(loaded).cruiseSpeed;
        return new Vector2(cruise * FlightLowRatio, cruise * FlightHighRatio);
    }
}
