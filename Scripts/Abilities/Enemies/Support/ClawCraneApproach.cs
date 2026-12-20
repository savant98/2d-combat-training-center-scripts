using UnityEngine;

// 집게 크레인 공격(잡기·휘두르기·스크랩 투하) 준비의 자리 도착 판정.
// 가로는 arriveDistance 안이어야 하고, 세로는 arriveDistance 안이거나 지형(천장·배관 등)에 막혀 StallTime 동안 더 다가가지 못하면 도착으로 본다
// — 가로로 긴 몸(5.4칸)이 천장 가까운 자리까지 끝내 못 올라가 공격을 포기하지 않게. 집게·스크랩은 실제 몸 높이에서 내려가므로 세로 차이는 괜찮다.
public sealed class ClawCraneApproach
{
    private const float StallTime = .25f;
    private const float StallProgress = .05f;

    private float bestGapY, stalled;

    public bool Arrived { get; private set; }

    public void Begin()
    {
        Arrived = false;
        bestGapY = float.PositiveInfinity;
        stalled = 0f;
    }

    public void Update(Vector2 body, Vector2 point, float arriveDistance, float deltaTime)
    {
        Vector2 gap = point - body;
        float gapY = Mathf.Abs(gap.y);
        if (gapY < bestGapY - StallProgress) { bestGapY = gapY; stalled = 0f; }
        else stalled += deltaTime;
        Arrived = Mathf.Abs(gap.x) <= arriveDistance && (gapY <= arriveDistance || stalled >= StallTime);
    }
}
