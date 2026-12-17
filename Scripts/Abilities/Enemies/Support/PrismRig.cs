using UnityEngine;

// 프리즘(Prism) 자세(2026-12-17 광학병기훈련 새 적 — Jumper 자리). 표시 전용이며 충돌·이동은 바꾸지 않는다(Scale 변형 없음).
// - rock(도, Clip이 기록): 뒤쪽 아래 꼭짓점을 축으로 몸을 뒤로 젖힌다.
// - 송곳 돌진(PrismPierceAbility, 2026-12-18) 중에는 몸이 무게중심을 축으로 패턴이 정한 각도(PoseAngle — 조준 회전·돌진·바로 서기)만큼 돈다.
//   정삼각형 테두리는 120도 돌면 같은 모양이라 패턴이 끝나면 0도로 되돌린다.
// - 코어는 몸이 구르거나 돌아도 바로 선 채로 둔다(네 꼭짓점 코어는 120도마다 모양이 달라 되돌릴 때 튀므로 — 짐벌처럼 매달린 코어).
// body는 Model의 부모(TumblePivot 아래, 원점 = 무게중심)다. 구르기(EnemyTumbleVisual)보다 늦게 돈다.
[DefaultExecutionOrder(100)]
public class PrismRig : MonoBehaviour
{
    [Tooltip("젖힘·돌진 회전을 적용할 Transform(Model의 부모, 원점 = 무게중심)입니다.")]
    [SerializeField] private Transform body;
    [Tooltip("항상 바로 세워 둘 코어 Transform입니다.")]
    [SerializeField] private Transform core;
    [SerializeField] private PrismPierceAbility pierce;
    [Tooltip("뒤쪽 아래 꼭짓점(무게중심 기준, 앞 = +x, 칸)입니다. 젖힘의 축입니다.")]
    [SerializeField] private Vector2 rearVertex = new(-.95f, -.548f);

    [Tooltip("뒤로 젖힘(도). Clip이 기록합니다.")]
    public float rock;

    /// <summary>지금 몸 회전(도, 반시계 +).</summary>
    public float SpinAngle => pierce != null && pierce.IsRunning ? pierce.PoseAngle : 0f;

    private void OnEnable()
    {
        rock = 0f;
        Apply();
    }

    private void LateUpdate() => Apply();

    // 뒤 꼭짓점 축 젖힘 R 다음 무게중심 축 회전 S: p' = S·(R·(p - v) + v). 원점(무게중심)은 S·(v - R·v)로 옮겨진다.
    private void Apply()
    {
        if (body != null)
        {
            var rockRotation = Quaternion.Euler(0f, 0f, rock);
            var spinRotation = Quaternion.Euler(0f, 0f, SpinAngle);
            Vector3 vertex = rearVertex;
            body.localRotation = spinRotation * rockRotation;
            body.localPosition = spinRotation * (vertex - rockRotation * vertex);
        }
        if (core != null)
            core.rotation = Quaternion.identity;
    }
}
