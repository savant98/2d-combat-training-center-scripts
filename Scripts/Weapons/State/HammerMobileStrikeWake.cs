using UnityEngine;

/// <summary>기동타격의 전방 쉴드와 짧은 기류. 제동 뒤에는 올려치기를 따라가지 않고 마지막 위치에서 분해된다.</summary>
internal sealed class HammerMobileStrikeWake
{
    private const float ReleaseDuration = .21f;
    private static readonly int Alpha = Shader.PropertyToID("_Alpha");
    private static readonly int Clock = Shader.PropertyToID("_FlowClock");
    private static readonly int FloorY = Shader.PropertyToID("_FloorLocalY");
    private static readonly int BreakAge = Shader.PropertyToID("_BreakAge");

    private readonly SpriteRenderer shield;
    private readonly MaterialPropertyBlock block = new();
    private float windup, releasedAt;
    private bool active;
    public bool Visible => active && shield.enabled;
    public Vector3 LastPosition { get; private set; }

    public HammerMobileStrikeWake(SpriteRenderer renderer) => shield = renderer;

    public void Begin(int facing, float windupDuration)
    {
        active = true;
        releasedAt = -1f;
        windup = windupDuration;
        // 원본 6.2칸 쿼드와 셰이더의 기류·파편 영역을 맞춘다. 전개와 소멸 중 크기는 고정한다.
        shield.transform.localScale = new Vector3(facing * (9.2f / 6.2f), 6.4f / 6.2f, 1f);
    }

    public void Release(float now)
    {
        if (releasedAt < 0f) releasedAt = now;
    }

    public void Update(CharacterController2D actor, Vector3 center, float now, bool followBody)
    {
        if (!active) return;
        float age = releasedAt < 0f ? -1f : now - releasedAt;
        if (age >= ReleaseDuration)
        {
            Clear();
            return;
        }
        if (followBody)
        {
            LastPosition = center;
            var hit = actor.Motor.RaycastFloorBelow(center, .25f, 3.6f);
            block.SetFloat(FloorY, hit.collider == null ? -20f : hit.point.y - center.y);
        }
        shield.transform.SetPositionAndRotation(LastPosition, Quaternion.identity);
        block.SetFloat(Alpha, Mathf.SmoothStep(0f, 1f, now / .048f));
        block.SetFloat(Clock, now - windup);
        block.SetFloat(BreakAge, age);
        shield.SetPropertyBlock(block);
        shield.enabled = now > 0f;
    }

    public void Clear()
    {
        active = false;
        shield.enabled = false;
    }
}
