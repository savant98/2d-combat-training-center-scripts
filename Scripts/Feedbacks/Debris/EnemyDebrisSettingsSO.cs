using UnityEngine;

/// <summary>
/// 적 파괴 파편의 공통 값(2026-12-16 웹 시안에서 사용자가 정한 값, 같은 날 튀는 힘·튕김 '강'·수명 20초로 조정).
/// 파편 양·식은 색(채도·밝기)은 Editor 도구가 적별 파편 설계(EnemyDebrisProfileSO)에 미리 굽고, 여기 값은 실행 중 물리·식음·수명에 쓴다.
/// </summary>
[CreateAssetMenu(menuName = "Feedback/Enemy Debris Settings", fileName = "EnemyDebrisSettings")]
public sealed class EnemyDebrisSettingsSO : ScriptableObject
{
    [Header("튀는 힘")]
    [Tooltip("폭발 중심에서 바깥으로 튀는 기본 속도(칸/초). 작은 조각일수록 빠르고 무거운 부품은 느리다.")]
    public float force = 12f;
    public float gravity = -32f;

    [Header("바닥")]
    [Tooltip("바닥에 부딪힐 때 남는 세로 속도 비율")]
    public float bounce = .5f;
    [Tooltip("이보다 느리게 떨어지면 튀지 않고 바로 눕는다(칸/초)")]
    public float bounceMinSpeed = 2.4f;
    public float slideFriction = 5f;
    public float rollFriction = 1.2f;

    [Header("식음")]
    [Tooltip("보통 조각이 처치 뒤 밝은 발광에서 다 식은 잔해 색이 될 때까지의 시간(초). 코어는 coreCoolScale배로 늦게, 부스러기는 crumbCoolScale배로 빨리 식는다. " +
             "밝기는 처음에 빨리, 끝으로 갈수록 천천히 내려간다(2026-12-17 사용자: 8초. 그 전 값 0.8은 계수라 실제로는 약 1.7초에 다 식었다).")]
    public float coolTime = 8f;
    public float coreCoolScale = 1.7f;
    public float crumbCoolScale = .6f;
    [Tooltip("처음 과열 섬광 시간과 밝기 배율(이 시간 동안 1배까지 부드럽게 내려간다)")]
    public float flashTime = .08f;
    public float flashBoost = 1.6f;

    [Header("수명")]
    [Tooltip("처치부터 사라지기 시작할 때까지의 시간(초). 멈췄든 아니든 이 시간이 지나면 fadeTime에 걸쳐 투명해진다(2026-12-16 사용자: 20초).")]
    public float lifeTime = 20f;
    public float fadeTime = .6f;

    [Header("성능")]
    [Tooltip("동시에 움직이는 조각 상한. 넘으면 오래 멈춰 있던 조각부터 빨리 사라지고, 그래도 넘치면 부스러기·작은 조각을 덜 낸다.")]
    public int maxActivePieces = 600;
    [Tooltip("한 프레임에 꺼내는 조각 수(한꺼번에 많이 죽을 때 나눠 낸다)")]
    public int spawnPerFrame = 160;

    [Header("잔해 어두워짐")]
    [Tooltip("사라지기 시작하기 전 이 시간(초) 동안 화면 밝기를 식은 색에서 darkMin 배까지 낮춘다(2026-12-16 사용자: 사라지기 5초 전부터). 불투명 잔해는 채도도 함께 0까지 뺀다. 그 전에는 식은 색 그대로다. 0이면 어두워지지 않는다.")]
    public float darkTime = 5f;
    [Tooltip("다 어두워졌을 때 화면 밝기 배율(식은 색 기준). 불투명 잔해는 0이면 완전히 검정이 된 뒤 사라진다")]
    [Range(0f, 1f)] public float darkMin = .45f;

    [Header("식은 색(Editor 도구가 굽는 값)")]
    [Range(0f, 1f)] public float deadSaturation = .8f;
    [Range(0f, 1f)] public float deadBrightness = .25f;

    [Header("튀지 않는 칸")]
    [Tooltip("잘게 나눈 판·고리에서 이번에 튀지 않은 칸이 밝게 타며 사라지는 시간(초). 0이면 바로 사라진다.")]
    public float burnTime = .25f;
    [Tooltip("타는 동안 폭발 중심에서 바깥으로 밀려나는 속도(칸/초)")]
    public float burnDrift = 1.6f;

    [Header("조각 테두리(Enemy/DebrisBorder)")]
    [Tooltip("조각 둘레 바깥 검은 대비 선(마스크 R 채널)")]
    public Material borderRingMaterial;
    [Tooltip("잘린 면 발광선(마스크 G 채널). 색은 조각과 함께 뜨거운 색 → 식은 색")]
    public Material borderLineMaterial;

    // 불투명 잔해(2026-12-17 사용자: 가산 재질이라 잔해가 투명해 보임 → 채도가 낮을수록 검정에 가깝고 투명하지 않게)
    [Header("불투명 잔해(Enemy/DebrisSolid)")]
    [Tooltip("잔해 재질 원본(Enemy/DebrisSolid). 부품 재질마다 실행 중 사본을 만든다. 비면 원래 부품 재질(가산)로 그린다.")]
    public Material solidMaterial;
    [Tooltip("다 식은 선(부품 그림·잘린 면 발광선)의 밝기(선형, 가장 밝은 채널). 식는 동안 이 값까지 어두워진다")]
    public float deadLineGray = .025f;
    [Tooltip("다 식은 잔해에 남기는 채도(뜨거운 색 채도에 곱함, 화면 값 HSV). 사라지기 darkTime초 전부터 darkMin까지 어두워지며 채도도 0이 된다(2026-12-17 사용자: 반쯤 남겼다가 사라지기 전 완전히 검정)")]
    [Range(0f, 1f)] public float deadSaturationKeep = .5f;
    [Tooltip("조각 뒤 판(부품 그림의 선으로 닫힌 안쪽)의 밝기(선형). 처음부터 깔려 선 사이로 배경이 비치지 않게 한다")]
    public float plateGray = .005f;
}
