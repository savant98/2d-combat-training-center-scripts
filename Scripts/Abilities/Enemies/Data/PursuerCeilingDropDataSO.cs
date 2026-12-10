using UnityEngine;

// 추적자(Pursuer) 천장 낙하 덮치기. 두 가지로 시작한다.
// - 직접: 실제 천장에 붙어 있고 플레이어가 거의 바로 아래(|dx| < directMaxDx, 아래 maxDropHeight칸 안)면 바로 예고한다.
// - 찾아가기: 플레이어가 seekMinPlayerDistance보다 멀고 플레이어 위 seekMaxCeilingHeight칸 안에 천장이 있으면, 그 천장 아래 몸 높이 자리로
//   길찾기(추격 속도 × seekSpeedScale)로 벽을 타고 머리부터 올라간다. 실제 천장을 디뎌야(SpiderRig.IsOnCeiling) 도착이다. seekTimeout을 넘기면 무해하게 끝난다(쿨타임 seekFailCooldown).
// 예고(windupTime·광폭 berserkWindupTime): 몸을 teleDescend만큼 내리고 천장 케이블·아래 예고선·톱날 불꽃 비를 보인다. 머리는 플레이어 쪽이다.
// 낙하(실행): 몸을 180° 뒤집으며(중간에 머리가 아래) fallSpeed로 떨어지고, 남은 거리가 landPoseDistance보다 작으면 몸을 세워 배 가시 함정을 편다.
//   몸 중심의 catchWidth × catchHeight 상자로 잡는다. 빗나가면 landStunSeconds 동안 착지 경직.
// 잡기 피해·밀어냄·물러남은 잡기 돌진(Pursuer_Lunge_Data) 값을 씁니다(돌진·천장 낙하·재덮치기 공용 — 잡기 규칙 '잡히면 35%/50%'가 하나이기 때문).
// 비행값(위의 Flight Speed 등)은 추격과 같은 값을 쓴다(찾아가기 길찾기). 공통 시간 필드: windupTime = 예고(0.6초), executeTime = 낙하 최대 시간(2초),
// recoverTime = 쓰지 않음(빗나감은 landStunSeconds, 잡기는 잡기 돌진의 잡기 자세 + 물러남), cooldown = 평상 쿨타임(6초).
[CreateAssetMenu(menuName = "Enemy/Ability Data/Pursuer Ceiling Drop")]
public class PursuerCeilingDropDataSO : FlyingAbilityDataSO
{
    [Header("Trigger — Direct")]
    [Tooltip("직접 낙하: 천장에 붙어 있을 때 플레이어와의 최대 가로 거리(칸)입니다.")]
    [Min(0f)] public float directMaxDx = 1.5f;
    [Tooltip("직접 낙하: 플레이어가 이 높이(칸) 안 아래에 있어야 합니다.")]
    [Min(0f)] public float maxDropHeight = 7f;

    [Header("Trigger — Seek")]
    [Tooltip("켜면 플레이어 위 천장을 찾아가 낙하합니다(끄면 천장에 붙어 있을 때의 직접 낙하만).")]
    public bool seekEnabled = true;
    [Tooltip("찾아가기를 시작하는 플레이어와의 최소 거리(칸)입니다(가까우면 잡기 돌진·톱날 찌르기가 맡는다).")]
    [Min(0f)] public float seekMinPlayerDistance = 4f;
    [Tooltip("플레이어 위로 이 높이(칸) 안에 천장이 있어야 찾아갑니다.")]
    [Min(0f)] public float seekMaxCeilingHeight = 7f;
    [Tooltip("찾아가는 속도 = 추격 속도 × 이 비율입니다.")]
    [Min(0f)] public float seekSpeedScale = 1.15f;
    [Tooltip("이 시간(초) 안에 천장에 닿지 못하면 무해하게 끝냅니다.")]
    [Min(.1f)] public float seekTimeout = 5f;
    [Tooltip("찾아가기에 실패했을 때의 쿨타임(초)입니다.")]
    [Min(0f)] public float seekFailCooldown = 2f;
    [Tooltip("천장 아래 몸 높이 자리까지 이 거리(칸) 안이고 실제 천장을 디디면 도착입니다(강제 Up만으로는 도착하지 않는다).")]
    [Min(.05f)] public float arriveDistance = .8f;
    [Tooltip("천장이 몸 높이 + 이 거리(칸) 안일 때만 몸을 천장 쪽으로 반쯤 뒤집습니다(멀리서는 벽을 타고 머리부터 오른다).")]
    [Min(0f)] public float ceilingSoftUpReach = .6f;

    [Header("Telegraph (Windup)")]
    [Tooltip("광폭일 때의 예고 시간(초)과 쿨타임(초)입니다. 평상 값은 위의 windupTime·cooldown입니다.")]
    [Min(.05f)] public float berserkWindupTime = .45f;
    [Min(0f)] public float berserkCooldown = 4f;
    [Tooltip("예고 동안 천장에서 몸을 내리는 거리(칸)입니다.")]
    [Min(0f)] public float teleDescend = .3f;

    [Header("Fall (Execute)")]
    [Tooltip("낙하 속도(칸/초)입니다. 낙하 시간 안에 몸을 180° 뒤집습니다.")]
    [Min(1f)] public float fallSpeed = 30f;
    [Tooltip("바닥까지 남은 거리(칸, 몸 높이 기준)가 이 값보다 작으면 몸을 세워 배 가시 함정을 폅니다.")]
    [Min(0f)] public float landPoseDistance = 1.2f;
    [Tooltip("잡기 판정 상자(몸 중심)의 너비·높이(칸)입니다. 이번 프레임에 떨어진 만큼 위로 늘립니다. 잡기 피해·밀어냄·물러남은 잡기 돌진(Pursuer_Lunge_Data) 값을 씁니다(돌진·천장 낙하·재덮치기 공용).")]
    [Min(.1f)] public float catchWidth = 3.2f;
    [Min(.1f)] public float catchHeight = 2.4f;

    [Header("Land (Recover after miss)")]
    [Tooltip("빗나가 착지한 뒤 멈춰 있는 시간(초)입니다.")]
    [Min(0f)] public float landStunSeconds = .8f;

    [Header("Preview Line")]
    public LaserPreviewLine previewLinePrefab;
    [Min(.01f)] public float previewWidth = .9f;
    [Tooltip("예고선 색(HDR)입니다(잡기 돌진과 같은 위험 색).")]
    [ColorUsage(true, true)] public Color previewColor = new(2.2f, .025f, .12f, 1f);
    public LayerMask previewBlockMask = 64;

    [Header("Feedback")]
    [Tooltip("예고 시작(몸 자리), 낙하 시작(몸 자리), 빗나가 착지한 순간(착지 자리)에 재생합니다.")]
    public FeedbackDataSO teleFeedback;
    public FeedbackDataSO fallFeedback;
    public FeedbackDataSO landFeedback;
}
