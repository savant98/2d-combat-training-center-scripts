using UnityEngine;

/// <summary>기동타격 W2. 태클이 실제로 지나간 지점에만 바람을 남기고, 앞면에서 뒷면으로 흘려 보낸다.</summary>
internal sealed class HammerMobileStrikeWake
{
    private const int Count = 9;
    private const float Lifetime = 0.20f;
    private static readonly int Alpha = Shader.PropertyToID("_Alpha");
    private static readonly int Grow = Shader.PropertyToID("_Grow");
    private static readonly int Clock = Shader.PropertyToID("_FlowClock");
    private static readonly int FloorY = Shader.PropertyToID("_FloorLocalY");
    private static readonly int FloorProximity = Shader.PropertyToID("_FloorProximity");

    private struct Gust
    {
        public SpriteRenderer front, back;
        public Vector3 position;
        public float time, floorY, proximity, grow;
    }

    private readonly Gust[] gusts = new Gust[Count];
    private readonly MaterialPropertyBlock block = new();
    private float distance, duration, previousDistance, previousTime;
    private Vector3 previousPosition;
    private int first, next;
    public bool Visible => first < next;
    public Vector3 LastPosition => Visible ? gusts[next - 1].position : previousPosition;

    public HammerMobileStrikeWake(SpriteRenderer template)
    {
        // 연출 인스턴스가 풀에 있는 동안 동일한 렌더러와 원본 머티리얼을 재사용한다.
        for (int i = 0; i < Count; i++)
        {
            ref Gust gust = ref gusts[i];
            gust.front = i == 0 ? template : Object.Instantiate(template, template.transform.parent);
            gust.back = Object.Instantiate(template, template.transform.parent);
            gust.back.sortingLayerName = "Player";
            gust.back.sortingOrder = -3;
            gust.front.enabled = gust.back.enabled = false;
        }
    }

    public void Begin(CharacterController2D actor, float dashDistance, int facing, float now, float dashDuration)
    {
        Clear();
        duration = dashDuration;
        distance = Mathf.Max(.01f, dashDistance);
        previousTime = now;
        previousPosition = actor.transform.position;
        previousDistance = 0f;
        Emit(actor, 0f, facing, now);
    }

    public void Emit(CharacterController2D actor, float moved, int facing, float now)
    {
        if (next == Count || moved < previousDistance) return;
        Vector3 current = actor.transform.position;
        // 한 프레임에 여러 구간을 지나도 생성 위치가 겹치지 않는다. 벽에 막히면 다음 지점을 만들지 않는다.
        while (next < Count && moved >= distance * next / Count)
        {
            float along = distance * next / Count;
            float u = Mathf.InverseLerp(previousDistance, moved, along);
            ref Gust gust = ref gusts[next];
            gust.position = Vector3.Lerp(previousPosition, current, u);
            gust.time = Mathf.Lerp(previousTime, now, u);
            gust.grow = Mathf.Round(6f * next / Count) / 6f;
            gust.front.transform.localScale = gust.back.transform.localScale =
                new Vector3(facing * (9.2f / 6.2f), 6.4f / 6.2f, 1f);

            var hit = actor.Motor.RaycastFloorBelow(gust.position, .25f, 3.6f);
            gust.floorY = hit.collider == null ? -20f : hit.point.y - gust.position.y;
            float halfHeight = Mathf.Lerp(1.62f, 2.08f, gust.grow);
            gust.proximity = Mathf.Clamp01(1f + (gust.floorY + halfHeight * .82f) / .72f);
            next++;
        }
        previousTime = now;
        previousPosition = current;
        previousDistance = moved;
    }

    public void Update(float now)
    {
        for (int i = first; i < next; i++)
        {
            ref Gust gust = ref gusts[i];
            float age = now - gust.time;
            if (age >= Lifetime)
            {
                gust.front.enabled = gust.back.enabled = false;
                first = i + 1;
                continue;
            }
            float alpha = .65f * Mathf.SmoothStep(0f, 1f, (age + .004f) / .025f)
                * (1f - Mathf.SmoothStep(0f, 1f, (age / Lifetime - .14f) / .86f));
            float behind = Mathf.SmoothStep(0f, 1f, (age - .025f) / .049f);
            block.SetFloat(Grow, gust.grow);
            block.SetFloat(Clock, gust.grow * distance * .56f + (.025f + gust.grow * duration + age) * 2.6f);
            block.SetFloat(FloorY, gust.floorY);
            block.SetFloat(FloorProximity, gust.proximity);
            Draw(gust.front, gust.position, alpha * (1f - behind));
            Draw(gust.back, gust.position, alpha * behind);
        }
    }

    private void Draw(SpriteRenderer renderer, Vector3 point, float alpha)
    {
        renderer.enabled = alpha > .004f;
        if (!renderer.enabled) return;
        // 해머 리그가 이동해도 바람은 최초 월드 좌표와 바닥 높이를 보존한다.
        renderer.transform.SetPositionAndRotation(point, Quaternion.identity);
        block.SetFloat(Alpha, alpha);
        renderer.SetPropertyBlock(block);
    }

    public void Clear()
    {
        for (int i = first; i < next; i++)
            gusts[i].front.enabled = gusts[i].back.enabled = false;
        first = next = 0;
    }
}
