using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// 레일건(Railgun 무장의 기본 무기, 2026-11-18 1차 시안).
// 사용자 지시: Player 무장을 4종으로 정리 — Railgun = 기본 '레일건'(새로 만듦) / Gear 1단계 없음 / 2단계 별창 발사 / 3단계 파괴 광선.
//   "현재 개발되지 않은 무장들은 개발된 무장을 참고해서 만들어봐." 무장 설명: "충전한 관통탄으로 일직선을 꿰뚫는다."
// - 손맛: Rifle(StarShot, 단발 연사)과 다르게 한 발씩 쏜다. 짧은 충전(준비 단계, 모형의 코어가 밝아진다) → 실행 첫 프레임에
//   화면을 가르는 얇은 빛줄기가 즉시 관통(히트스캔) → 잔광. 키를 누르고 있으면 PlayerWeaponAbility가 기본 공격처럼 이어 쏜다(쿨다운 = cooldown).
// - 방향(2026-12-20부터): 라이플과 같은 부채꼴 조준(PlayerSectorAim — 키보드 ↑↓ 앙각, 마우스, 자동조준 반각 autoAimHalfAngle·사거리 autoAimRange,
//   쏜 표적 중심으로 조준점 재설정). 상태는 모형의 PlayerRailgunAim이 갖고, 쏘는 순간 TryResolveShot으로 받는다.
//   부채꼴 조준을 쓸 수 없을 때(모형 없음)만 예전 규칙 — PlayerWeaponAbility.PrimaryFireDirection(위를 누르고 쏘면 위 30도), 보는 쪽과 어긋난 값이면 보는 쪽 수평.
// - 출발점: 레일건 모형의 총구(WeaponModel/RailgunModel/RailgunMuzzlePoint). 쏘는 순간 모형의 PlayerRailgunAim이 총신을 조준 방향으로 맞춘 뒤 읽는다.
//   모형이 없으면 Player 중심에서 조준 방향으로 fallbackMuzzleOffset.x, 위로 fallbackMuzzleOffset.y만큼 떨어진 곳이다.
// - 판정(규칙: RaycastMotor2D 기반, 위치를 직접 바꾸지 않는다):
//   벽은 모터의 RaycastEnvironment로 찾는다(통과 발판은 지나간다). 총구가 얇은 벽을 넘어가 있어도 막히도록 몸 중심 높이의 총구 축(총구를 조준선 위로
//   몸 쪽에 내린 점)에서 한 줄을 쏜다(PlayerLaserBeam.UpdateBlock과 같은 방식).
//   적은 그 점에서 벽(또는 최대 사거리)까지 덮는 회전 상자를 모터의 OverlapAttackBox로 찾는다. 겹친 모든 적에게 한 번씩 피해를 준다(관통).
//   피해·쉴드·소환 잠금·적중 Feedback·적중 보상(OnHitEnemy) 처리는 PlayerLaserBeam.ApplyDamage와 ProjectileBase.ApplyHitDamage를 따른다.
//   넉백 출처(knockbackOrigin·knockbackFacing)는 WorldEntityBase.Initialize가 Player 탄에 넣는 값과 같게 쏜 순간의 Player 위치·방향이다.
// - 발사선과 피격점은 RailgunTracer에 넘긴다. 총구 연기는 더 오래 남으므로 따로 회수한다.
// - 무장 특성(2026-11-21 3차, 사용자 요청 — 사용자 검수 전 시안):
//   · 과열: 한 발마다 PlayerWeaponTraits.RailHeatPerShot(0.1) → 연속 10발에 과열 잠금. 총열이 달아오르는 표시는 RailgunBarrelVisual(모형에 붙음)이 맡는다.
//   · 충전 추가타: 레일건 충전(기어 1단계, RailgunCharge) 상태로 쏘면 본 사격 뒤 echoInterval(약 0.067초)마다 echoCount(2)발의 미니 레일 사격을 쏜다.
//     별창의 미니 별창·파괴 광선의 미니 레이저 값도 이 에셋이 가진다(같은 무장의 충전 추가타).
//   · RailgunWeaponSO.FindFor로 Player의 레일건 무기 에셋을 찾는다(별창·파괴 광선은 Railgun 무장에만 있으므로 실행 중인 자리의 기본 무기가 레일건이다).
// - 4차(2026-11-21, 사용자 요청 "추가타는 총구가 아니라 플레이어 주위에서 날아가는 거야, 시간차로, 각 공격 이펙트의 미니 사이즈로" — 사용자 화면 검수 전 시안):
//   추가타는 총구에서 같은 방향으로 나가지 않고 Player 몸 위쪽·아래쪽 바깥에 작은 소환 문양(RailEchoShot)이 나타나 본 사격이 맞힌 적
//   (사라졌으면 조준 방향의 가장 가까운 적, 없으면 본 사격 끝점)으로 모이듯 쏜다(규칙·판정은 RailEcho). 총을 들고 있게 하던 처리(HoldForEcho)·추가타 반동은 없앴다.
//   피해 배율·발 수는 3차 값 그대로(밸런스 담당이 이 에셋에서 조정한다). 충전 지속 표시(RailChargeAura)의 Prefab도 이 에셋이 가진다.
[CreateAssetMenu(menuName = "Weapon/Railgun")]
public class RailgunWeaponSO : WeaponBaseSO
{
    public const string ModelPath = "WeaponModel/RailgunModel";   // Player 모형(Model) 아래 레일건 모형 경로
    public const string MuzzleName = "RailgunMuzzlePoint";

    [Header("Railgun")]
    [Tooltip("빛줄기를 막는 지형 레이어. 통과 발판은 지나간다.")]
    public LayerMask platformLayer;
    [Tooltip("피해를 줄 적 판정 레이어")]
    public LayerMask damageMask;
    [Min(1f)] public float maxRange = 30f;                          // 막히지 않을 때 빛줄기 길이(총구부터, 칸)
    [Min(0.01f)] public float hitHalfWidth = 0.3f;                  // 판정 상자의 반폭(칸). 보이는 빛줄기보다 조금 넉넉하다
    public Vector2 fallbackMuzzleOffset = new Vector2(1.7f, 0f);    // 모형을 못 찾을 때의 총구(조준 방향으로 x, 위로 y)
    public RailgunTracer tracerPrefab;
    public Material laserMaterial;
    public RailgunMuzzleSmoke muzzleSmokePrefab;
    [Tooltip("쏘는 순간 총구에서 조준 방향으로 돌려 재생(섬광·흔들림·소리)")]
    public FeedbackDataSO fireFeedback;
    [Tooltip("맞은 적마다 맞은 곳에서 재생")]
    public FeedbackDataSO hitFeedback;

    [Header("Aim (부채꼴 조준 — 라이플과 같은 체계, 2026-12-20)")]
    [Tooltip("자동조준 부채꼴 반각(도). 라이플(20도)보다 좁다")]
    [Range(1f, 90f)] public float autoAimHalfAngle = 10f;
    [Tooltip("자동조준 사거리(칸, Player 중심 기준)")]
    [Min(0.1f)] public float autoAimRange = 12f;
    [Tooltip("키보드 ↑↓ 조준 속도(도/초)")]
    [Min(1f)] public float keyboardAimSpeed = 180f;
    [Tooltip("키보드 ↑↓ 조준 한계(도)")]
    [Range(0f, 90f)] public float keyboardAimLimit = 60f;
    [Tooltip("조준경(라이플과 같은 Prefab — 반각만 다르게 그린다)")]
    public RifleSight sightPrefab;

    [Header("Real Shot Fx (실사풍 사격 연출 — 사격실 시안 확정안, 2026-12-20)")]
    [Tooltip("실사풍 덧그림 재질(Player/RailFx). 비어 있으면 덧그림 없이 예전 모습으로 쏜다")]
    public Material shotFxMaterial;
    [Tooltip("본탄을 쏘는 순간 발사 Feedback에 더하는 짧은 화면 흔들림(시안의 추가 반동)")]
    public FeedbackDataSO shotKickFeedback;
    [Tooltip("충전 추가타를 쏘는 순간의 작은 화면 흔들림")]
    public FeedbackDataSO echoKickFeedback;
    [Tooltip("본탄 발사음에 덧대는 녹음 층(공기 균열·잔향·불꽃·금속 걸림을 미리 섞은 클립). 여러 개면 돌아가며 쓴다")]
    public AudioClip[] shotLayerClips;
    [Tooltip("충전 추가타 발사음에 덧대는 녹음 층")]
    public AudioClip[] echoLayerClips;
    [Tooltip("과열 잠금이 걸리는 순간(RailOverheat 큐)에 덧대는 녹음 층")]
    public AudioClip[] overheatLayerClips;
    [Tooltip("덧대는 층의 음량(클립은 시안의 음량 그대로 구워져 있다)")]
    [Range(0f, 1f)] public float layerVolume = 1f;

    [Header("Gear Hold Fx (기어 유지 연출 — 사격실 시안 '안 C 전류 수렴', 2026-12-20)")]
    [Tooltip("1~3단계가 걸리는 순간의 짧은 화면 흔들림(단계 차례). 비어 있으면 흔들지 않는다")]
    public FeedbackDataSO[] gearLockKickFeedbacks;
    [Tooltip("1~3단계가 걸리는 순간 공용 체결음에 덧대는 녹음 층(단계 차례)")]
    public AudioClip[] gearLockLayerClips;
    [Tooltip("1단계가 걸린 뒤부터 뗄 때까지 공용 차징음에 덧대는 정전기 층(끊김 없이 반복되는 클립)")]
    public AudioClip gearStaticLoopClip;

    [Header("Charge Fx (레일건 충전 연출 — 사격실 시안 '안 C 과급 방전', 2026-12-20, RailChargeFx)")]
    [Tooltip("충전이 걸리는 순간 완료 큐(RailCharge)의 흔들림에 더하는 짧은 화면 흔들림. 비어 있으면 더하지 않는다")]
    public FeedbackDataSO chargeKickFeedback;
    [Tooltip("준비가 끝나기 0.2초 전부터 오르는 전류 튐 층(네 번, 점점 높아진다)")]
    public AudioClip chargeRiseLayerClip;
    [Tooltip("충전이 걸리는 순간 완료음에 덧대는 방전 층")]
    public AudioClip chargeLayerClip;

    [Header("Spear Fx (자동추적 발사 연출 — 사격실 시안 '안 C 전류 유도', 2026-12-20, RailSpearFx)")]
    [Tooltip("방출 순간 방출 Feedback의 흔들림에 더하는 짧은 화면 흔들림. 비어 있으면 더하지 않는다")]
    public FeedbackDataSO spearReleaseKickFeedback;
    [Tooltip("본 추적탄이 폭발하는 순간 폭발 Feedback의 흔들림에 더하는 짧은 화면 흔들림")]
    public FeedbackDataSO spearBlastKickFeedback;
    [Tooltip("본 추적탄의 발사 Feedback(연출이 대신 그리므로 파티클이 없는 사본). 비어 있으면 탄 Prefab의 것을 그대로 쓴다")]
    public FeedbackDataSO spearFireFeedback;
    [Tooltip("본 추적탄의 폭발 Feedback(파티클이 없는 사본 — 원본은 창 드론과 같이 쓴다). 비어 있으면 탄 Prefab의 것을 그대로 쓴다")]
    public FeedbackDataSO spearExplosionFeedback;
    [Tooltip("방출 순간 방출음에 덧대는 방전 층")]
    public AudioClip spearReleaseLayerClip;
    [Tooltip("방출 뒤부터 첫 발사까지 깔리는 정전기 층(끊김 없이 반복되는 클립)")]
    public AudioClip spearStaticLoopClip;
    [Tooltip("본 추적탄마다 발사 0.07초 전에 내는 걸림 틱(추적탄 차례, 점점 높아진다)")]
    public AudioClip[] spearLockLayerClips;
    [Tooltip("본 추적탄 발사음에 덧대는 공기 가름 층(추적탄 차례). 충전 상태에서는 첫 발에만 낸다")]
    public AudioClip[] spearFireLayerClips;
    [Tooltip("본 추적탄 발사음에 덧대는 전류 끊김 층(추적탄 차례)")]
    public AudioClip[] spearSnapLayerClips;
    [Tooltip("본 추적탄 폭발음에 덧대는 폭발 층(추적탄 차례)")]
    public AudioClip[] spearBlastLayerClips;
    [Tooltip("충전 소형 추적탄 발사에 덧대는 층(소형 추적탄 차례)")]
    public AudioClip[] spearMiniFireLayerClips;
    [Tooltip("충전 소형 추적탄이 적에게 닿은 폭발에 덧대는 층(소형 추적탄 차례)")]
    public AudioClip[] spearMiniHitLayerClips;

    [Header("Beam Fx (파괴 광선 연출 — 사격실 시안 '안 C 전류 수렴', 2026-12-20, RailBeamFx)")]
    [Tooltip("준비 중 굵은 레일 방전(0.35 · 0.55 · 0.75초)마다 더하는 짧은 화면 흔들림(차례대로, 점점 세진다)")]
    public FeedbackDataSO[] beamIgniteKickFeedbacks;
    [Tooltip("방출 순간 방출 Feedback의 흔들림에 더하는 짧은 화면 흔들림")]
    public FeedbackDataSO beamFireKickFeedback;
    [Tooltip("준비음에 덧대는 층(정전기 + 전류 튐 세 번). 준비 중에 기술이 끊기면 함께 멎는다")]
    public AudioClip beamWindupLayerClip;
    [Tooltip("방출음에 덧대는 층(방전 · 금속 울림 · 긴 잔향)")]
    public AudioClip beamFireLayerClip;
    [Tooltip("광선이 유지되는 2초 동안 반복음에 덧대는 층(전류 · 지글거림 · 접촉면 불꽃). 광선이 끊기면 함께 멎는다")]
    public AudioClip beamSustainLayerClip;
    [Tooltip("광선이 꺼질 때 종료 임팩트에 덧대는 층(식는 소리 · 전류 잦아듦)")]
    public AudioClip beamEndLayerClip;
    [Tooltip("충전 소형 광선이 적에게 닿았을 때 덧대는 층(소형 광선 차례)")]
    public AudioClip[] beamMiniHitLayerClips;
    [Tooltip("충전 소형 광선의 발사 Feedback: 원본 큐(RailCross)에서 화면 섬광 · 비네트 · 번짐 증폭만 뺀 사본(소리 · 흔들림 · 입자는 그대로). "
        + "광선 2초 동안 스무 번 재생되어 화면이 계속 하얗게 뜨지 않게 한다. 비우면 원본 큐를 쓴다")]
    public FeedbackDataSO beamMiniFireFeedback;

    [Header("Charged Echo (레일건 충전 추가타 — 4차: Player 둘레에서 목표로 모여드는 미니 공격)")]
    [Tooltip("미니 레일 사격 한 발(소환 문양 + 본 레일건과 같은 재질의 가는 빛줄기)")]
    public RailEchoShot echoShotPrefab;
    [Min(0)] public int echoCount = 2;                              // 충전 사격 한 발 뒤 미니 레일 사격 수
    [Min(0.01f)] public float echoInterval = 1f / 15f;             // 돌진베기 연타와 같은 간격. 미니 별창·미니 레이저에도 사용한다.
    [Min(0f)] public float echoDamageScale = 0.45f;                 // 미니 레일 사격 피해 = 본 사격 × 이 값
    [Min(0.01f)] public float echoHalfWidth = 0.24f;                // 미니 레일 사격 판정 반폭(칸)
    [Min(0.1f)] public float echoSearchHalfWidth = 2.5f;            // 맞힌 적이 사라졌을 때 '조준 방향의 가장 가까운 적'을 찾는 상자 반폭(칸, 판단값)

    [Header("Charged Echo - Star Spear (미니 별창)")]
    public StarSpear miniSpearPrefab;
    [Tooltip("미니 별창 소환 문양(별 문양 — 미니 별창을 들고 있다가 쏜다)")]
    public RailEchoShot miniSpearShotPrefab;
    [Min(0)] public int miniSpearCount = 2;                         // 본 창 하나마다 뒤따르는 미니 별창 수
    [Min(0f)] public float miniSpearDamageScale = 0.45f;            // 미니 별창 피해 = 별창 피해 × 이 값
    [Min(0f)] public float miniSpearRadiusScale = 0.4f;             // 미니 별창 폭발 반경 = 별창 폭발 반경 × 이 값(3.75 → 1.5칸)

    [Header("Charged Echo - Laser (미니 레이저)")]
    [Tooltip("미니 레이저 한 발(조준선 → 본 레이저와 같은 재질의 작은 레이저)")]
    public RailEchoShot miniLaserShotPrefab;
    [Min(0)] public int miniLaserCount = 2;                         // 미니 레이저 한 묶음(순차 타격)의 발 수
    [Min(0f)] public float miniLaserDamageScale = 0.65f;            // 미니 레이저 피해 = 파괴 광선 한 틱 피해 × 이 값
    [Min(0.01f)] public float miniLaserHalfWidth = 0.35f;           // 미니 레이저 판정 반폭(칸)

    [Header("Charge Aura (충전 지속 표시, 4차)")]
    [Tooltip("Player 몸 둘레의 충전 궤도·칸(RailChargeAura) — 충전할 때 Player 아래에 한 번 복제한다")]
    public RailChargeAura chargeAuraPrefab;

    [Header("Barrel Heat (총열 과열·충전 표시, RailgunBarrelVisual)")]
    [Tooltip("총 Sprite 덧그림(Player/RailBarrelHeat _Mode 0)")]
    public Material barrelHeatMaterial;
    [Tooltip("총구·통풍구 흰 증기(_Mode 1)")]
    public Material steamMaterial;
    [Tooltip("불티·전류 불꽃(_Mode 2, 색은 입자 색)")]
    public Material sparkMaterial;
    [Tooltip("과열 잠금 연기(_Mode 3)")]
    public Material smokeMaterial;

    // 무기 SO는 Player마다 공유되지만 한 번 쏘는 동안만 쓰는 임시 버퍼다(직렬화하지 않는다).
    [NonSerialized] private Collider2D[] overlapResults;
    [NonSerialized] private float[] hitDistances;
    [NonSerialized] private HashSet<HealthBase> damagedTargets;
    [NonSerialized] private RailShotFx.Plan shotPlan;
    [NonSerialized] private int layerTurn;

    // 검증·디버그용: 마지막으로 쏜 빛줄기
    public Vector2 LastOrigin { get; private set; }
    public Vector2 LastDirection { get; private set; }
    public float LastLength { get; private set; }
    public bool LastBlocked { get; private set; }
    public int LastHitCount { get; private set; }
    public bool LastCharged { get; private set; }
    // 검증·디버그용: 마지막 추가 레일 사격
    public Vector2 LastEchoOrigin { get; private set; }
    public Vector2 LastEchoDirection { get; private set; }
    public int LastEchoHitCount { get; private set; }

    /// <summary>부채꼴 조준 값(PlayerRailgunAim이 매 프레임, Fire가 쏘는 순간 쓴다). 벽 판정이 반지름 0 광선이므로 시야도 직선으로 본다.</summary>
    public PlayerSectorAim.Settings AimSettings => new PlayerSectorAim.Settings
    {
        halfAngle = autoAimHalfAngle,
        range = autoAimRange,
        keyboardLimit = keyboardAimLimit,
        keyboardSpeed = keyboardAimSpeed,
        targets = damageMask,
        blockLayer = platformLayer,
        probeRadius = 0f,
        omni = false,
        sightPrefab = sightPrefab,
    };

    // 준비 시작: 총신 조준은 PlayerRailgunAim이 같은 프레임의 LateUpdate부터 부채꼴 조준으로 맡는다(준비·실행·회수 내내).
    // 모형이 꺼져 있어 그 갱신이 돌지 않을 때만 예전처럼 한 번 맞춘다.
    public override void OnWindupStarted(CharacterController2D controller)
    {
        if (controller == null) return;
        var aim = FindAim(controller);
        if (aim == null || aim.isActiveAndEnabled) return;
        aim.Aim(ResolveDirection(controller));
    }

    // 실행 첫 프레임에 바로 쏜다(StartCoroutine이 첫 yield 전까지를 그 자리에서 실행한다).
    public override IEnumerator WeaponUseSequence(CharacterController2D controller, Action forceRecover = null)
    {
        Fire(controller);
        yield break;
    }

    private void Fire(CharacterController2D controller)
    {
        if (controller == null || controller.Motor == null) return;
        overlapResults ??= new Collider2D[64];
        hitDistances ??= new float[overlapResults.Length];
        damagedTargets ??= new HashSet<HealthBase>();

        Vector2 center = controller.transform.position;
        var aim = FindAim(controller);
        // 부채꼴 조준(키보드 앙각·마우스·자동조준)이 정한 방향으로 쏜다. 총신은 그 방향과 정확히 맞춘다(라이플과 같다).
        Vector2 direction = default;
        bool assisted = false;   // 총신을 방향과 정확히 맞추는 사격(자동조준 표적·마우스 조준)
        if (aim == null || !aim.TryResolveShot(this, out direction, out assisted)) direction = ResolveDirection(controller);
        Vector2 muzzle;
        if (aim != null && aim.Muzzle != null)
        {
            aim.Aim(direction, assisted);   // 이 프레임의 조준을 먼저 적용해 총구 위치가 조준 방향과 맞게 한다
            muzzle = aim.Muzzle.position;
        }
        else
            muzzle = center + direction * fallbackMuzzleOffset.x + Vector2.up * fallbackMuzzleOffset.y;

        // 몸 중심 높이의 총구 축: 총구를 조준선 위로 몸 쪽에 내린 점. 여기서 벽을 찾고 판정 상자도 여기서 시작한다.
        float back = Mathf.Max(0f, Vector2.Dot(muzzle - center, direction));
        Vector2 from = muzzle - direction * back;
        RaycastHit2D wall = controller.Motor.RaycastEnvironment(from, direction, maxRange + back, platformLayer);
        bool blocked = wall.collider != null;
        float reach = blocked ? wall.distance : maxRange + back;   // from에서 끝까지
        float length = Mathf.Max(0f, reach - back);                 // 총구에서 끝까지(보이는 빛줄기)
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

        LastOrigin = muzzle;
        LastDirection = direction;
        LastLength = length;
        LastBlocked = blocked;
        var traits = WeaponTraitEffects.Attack(controller)?.Traits;
        bool charged = traits != null && traits.IsRailCharged;
        LastCharged = charged;
        WeaponBaseSO.DamageInfo info = ShotInfo(controller);
        if (charged && echoShotPrefab != null && echoCount > 0)
        {
            info.popupGroup = NewPopupGroup();
            info.popupAnchorOnly = true;
        }
        // 실사풍 덧그림(재질이 있을 때만): 이 한 발의 정보를 모은다. 관통한 적은 ApplyDamage가 채운다.
        RailShotFx.Plan plan = null;
        if (shotFxMaterial != null && laserMaterial != null)
        {
            plan = shotPlan ??= new RailShotFx.Plan();
            plan.Begin(center, controller.Facing, muzzle, direction, length, blocked, wall.normal, 0);
        }
        LastHitCount = ApplyDamage(controller, from, direction, reach, angle, muzzle, length, info, plan, out Collider2D firstHit);
        // 2026-11-21 사용자 지시 3차: 연속 10발에 과열 상한(한 발 = RailHeatPerShot)
        bool wasLocked = traits != null && traits.OverheatRemaining > 0f;
        traits?.AddRailHeat(PlayerWeaponTraits.RailHeatPerShot);
        bool overheated = traits != null && !wasLocked && traits.OverheatRemaining > 0f;   // 이 사격으로 과열 잠금이 걸렸다

        controller.AddRecoil(assisted ? recoilPower * Mathf.Abs(direction.x) : recoilPower,
            assisted && direction.x != 0f ? (direction.x > 0f ? 1 : -1) : controller.Facing);
        if (aim != null) aim.Barrel.Shot(laserMaterial != null, overheated);

        if (fireFeedback != null && FeedbackPlayer.Instance != null)
            FeedbackPlayer.Instance.PlayExact(fireFeedback, muzzle, Quaternion.Euler(0f, 0f, angle));
        // 실사풍: 발사 순간의 짧은 추가 반동과 발사음에 덧대는 녹음 층(과열이 걸리면 과열 층도)
        if (shotKickFeedback != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(shotKickFeedback, muzzle);
        PlayLayer(shotLayerClips, muzzle);
        if (overheated) PlayLayer(overheatLayerClips, muzzle);

        if (tracerPrefab != null && WorldEntityPool.Instance != null)
        {
            var tracer = WorldEntityPool.Instance.Spawn(tracerPrefab, muzzle, Quaternion.Euler(0f, 0f, angle));
            if (laserMaterial != null)
            {
                float heat = traits != null ? traits.Heat : PlayerWeaponTraits.RailHeatPerShot;
                tracer.PlayLaser(muzzle, direction, length, blocked, laserMaterial, wall.normal, heat, hitDistances, LastHitCount);
                if (plan != null)
                {
                    plan.gun = aim != null ? aim.transform : null;
                    plan.heat = heat;
                    plan.overheated = overheated;
                    plan.SampleFloors(controller.Motor);
                    tracer.PlayShotFx(shotFxMaterial, plan);
                }
                if (muzzleSmokePrefab != null)
                {
                    var smoke = WorldEntityPool.Instance.Spawn(muzzleSmokePrefab, muzzle, Quaternion.identity);
                    smoke.Play(laserMaterial, aim != null ? aim.Muzzle : null, heat, direction.x);
                }
            }
            else tracer.Play(muzzle, direction, length, blocked);
        }
        plan?.Clear();

        // 충전 추가타: 이 사격으로 과열 잠금이 걸렸으면(충전이 끊김) 쏘지 않는다.
        if (charged && traits.OverheatRemaining <= 0f && controller is PlayerController player)
            BeginEcho(player, muzzle, direction, length, info, firstHit);
    }

    // 미니 레일 사격 echoCount발: Player 둘레 자리에서 본 사격이 맞힌 적(총구에서 가장 가까운 적)으로 모여든다.
    private void BeginEcho(PlayerController player, Vector2 muzzle, Vector2 direction, float length, WeaponBaseSO.DamageInfo shot, Collider2D firstHit)
    {
        if (echoShotPrefab == null || echoCount <= 0) return;
        shot.damage *= echoDamageScale;
        shot.knockbackFacing = 0;
        RailEcho.Begin(new RailEchoRequest
        {
            owner = player,
            rail = this,
            kind = RailEchoKind.Rail,
            prefab = echoShotPrefab,
            fireSound = fireFeedback?.sound,
            damage = shot,
            count = echoCount,
            interval = echoInterval,
            facing = player.Facing,
            target = firstHit,
            fallbackPoint = muzzle + direction * length,
            searchDirection = direction,
            searchRange = maxRange,
            searchHalfWidth = echoSearchHalfWidth,
            range = maxRange,
            halfWidth = echoHalfWidth,
            platformLayer = platformLayer,
            damageMask = damageMask,
        });
    }

    /// <summary>발사음에 덧대는 녹음 층 하나를 재생한다(여러 개면 돌아가며). 기존 발사음은 그대로 두고 그 위에 겹친다.</summary>
    public void PlayLayer(AudioClip[] clips, Vector2 position)
    {
        if (clips == null || clips.Length == 0 || layerVolume <= 0f || SoundManager.Instance == null) return;
        PlayLayerClip(clips[layerTurn++ % clips.Length], position);
    }

    /// <summary>덧대는 녹음 층 한 클립을 재생한다(기어 단계 걸림처럼 정해진 클립을 고를 때).</summary>
    public void PlayLayerClip(AudioClip clip, Vector2 position)
    {
        if (clip == null || layerVolume <= 0f || SoundManager.Instance == null) return;
        SoundManager.Instance.PlaySound(LayerSound(clip), position);
    }

    /// <summary>덧대는 녹음 층의 재생 설정. 클립은 시안의 음량 그대로 구워져 있어 layerVolume(기본 1)로만 재생한다.</summary>
    public SoundOptions LayerSound(AudioClip clip)
    {
        SoundOptions basis = fireFeedback != null ? fireFeedback.sound : null;
        return new SoundOptions
        {
            bus = basis != null ? basis.bus : default,
            clip = clip,
            volume = layerVolume,
            pitch = 1f,
            spatialBlend = 0f,
            minInterval = 0f,
            maxSimultaneous = 8,
            crowdedVolumeMultiplier = 1f,
        };
    }

    /// <summary>미니 레일 사격을 쏜 순간(RailEchoShot): 검증·디버그용 기록.</summary>
    public void RecordEcho(Vector2 origin, Vector2 direction, int hits)
    {
        LastEchoOrigin = origin;
        LastEchoDirection = direction;
        LastEchoHitCount = hits;
    }

    // 쏜 순간의 피해 정보: 넉백 출처는 WorldEntityBase.Initialize가 Player 탄에 넣는 값과 같다.
    private WeaponBaseSO.DamageInfo ShotInfo(CharacterController2D controller)
    {
        WeaponBaseSO.DamageInfo info = WithSource(damageInfo, controller);
        if (controller.Faction == Faction.Player)
        {
            info.knockbackOrigin = controller.transform.position;
            info.knockbackFacing = controller.Facing;
        }
        else info.knockbackFacing = 0;
        return info;
    }

    // 몸 중심 높이의 총구 축(from)에서 끝(reach)까지 덮는 회전 상자 안의 적에게 한 번씩 피해를 준다. 맞은 적 수를 돌려준다.
    // firstHit = 맞힌 적 가운데 총구에서 가장 가까운 것(충전 추가타의 목표).
    private int ApplyDamage(CharacterController2D controller, Vector2 from, Vector2 direction, float reach, float angle, Vector2 muzzle, float length,
        WeaponBaseSO.DamageInfo info, RailShotFx.Plan plan, out Collider2D firstHit)
    {
        firstHit = null;
        if (reach <= 0f) return 0;
        Vector2 boxCenter = from + direction * (reach * 0.5f);
        var size = new Vector2(reach, hitHalfWidth * 2f);

        // 이 프레임에 움직인 Transform을 판정에 반영한다(실행 단계는 Update에서 시작된다).
        RaycastMotor2D.InvalidateAttackQuerySync();
        int count = controller.Motor.OverlapAttackBox(boxCenter, size, angle, overlapResults, damageMask);
        if (count <= 0) return 0;

        int hits = 0;
        float nearest = float.MaxValue;
        damagedTargets.Clear();
        for (int i = 0; i < count; i++)
        {
            Collider2D hit = overlapResults[i];
            overlapResults[i] = null;
            if (hit == null) continue;
            HealthBase health = hit.GetComponentInParent<HealthBase>();
            if (health == null || !damagedTargets.Add(health)) continue;
            if (health is not EnemyHealth enemy || health.IsInvincible) continue;
            if (enemy.enemyShieldSystem != null && enemy.enemyShieldSystem.IsSpawnLocked) continue;

            // 맞은 위치: 표적 중심을 빛줄기 중심선에 내린 점(총구 뒤로 붙은 적은 총구)
            float along = Mathf.Clamp(Vector2.Dot((Vector2)hit.bounds.center - muzzle, direction), 0f, length);
            Vector2 hitPoint = muzzle + direction * along;
            if (along < nearest)
            {
                nearest = along;
                firstHit = hit;
            }

            WeaponTraitEffects.ApplyEnemyHit(enemy, info, hitPoint);
            OnHitEnemy?.Invoke(controller, hitPoint);
            hitDistances[hits] = along;
            plan?.AddHit(enemy.transform, hitPoint, along, hit.bounds.extents.x);
            // 새 섬광과 기존 별 탄환의 충돌 효과가 겹치지 않도록 한다.
            if (laserMaterial == null && hitFeedback != null && FeedbackPlayer.Instance != null)
                FeedbackPlayer.Instance.Play(hitFeedback, hitPoint);
            hits++;
        }
        damagedTargets.Clear();
        return hits;
    }

    // 부채꼴 조준을 쓸 수 없을 때(모형 없음)의 조준 방향. 보는 쪽과 어긋나면(다른 자리의 지난 값) 보는 쪽 수평.
    private static Vector2 ResolveDirection(CharacterController2D controller)
    {
        float facing = controller.Facing < 0 ? -1f : 1f;
        if (controller is PlayerController player && player.AbilityManager != null && player.AbilityManager.AttackAbility != null)
        {
            Vector2 aim = player.AbilityManager.AttackAbility.PrimaryFireDirection;
            if (aim.sqrMagnitude > 0.0001f && Mathf.Abs(aim.x) > 0.0001f && Mathf.Sign(aim.x) == facing)
                return aim.normalized;
        }
        return new Vector2(facing, 0f);
    }

    /// <summary>Player 모형의 레일건 총신 조준(꺼진 모형이어도 찾는다). 없으면 null.</summary>
    public static PlayerRailgunAim FindAim(CharacterController2D controller)
    {
        if (controller == null || controller.model == null) return null;
        Transform model = controller.model.transform.Find(ModelPath);
        return model != null ? model.GetComponent<PlayerRailgunAim>() : null;
    }

    /// <summary>
    /// Player의 레일건 무기 에셋(실행용 사본). 지금 실행 중인 자리의 기본 무기가 레일건이면 그것을, 아니면 레일건을 든 다른 자리를 찾는다.
    /// 별창·파괴 광선·레일건 충전은 Railgun 무장의 Gear 기술이라 실행 자리의 기본 무기가 곧 레일건이다. 없으면 null.
    /// </summary>
    public static RailgunWeaponSO FindFor(CharacterController2D owner)
    {
        var attack = WeaponTraitEffects.Attack(owner);
        if (attack == null) return null;
        if (attack.GetWeaponSet(attack.ExecutingSetIndex)?.normal is RailgunWeaponSO executing) return executing;
        for (int i = 0; i < attack.WeaponSetCount; i++)
            if (attack.GetWeaponSet(i)?.normal is RailgunWeaponSO rail) return rail;
        return null;
    }
}
