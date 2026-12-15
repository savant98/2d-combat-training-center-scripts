using UnityEngine;
public struct RaycastCollisionInfo2D
{
    public bool up;
    public bool down;
    public bool left;
    public bool right;
    // [경사] 경사·레일 위에서 이동을 마쳤을 때만 채운다(평지·공중이면 기본값 그대로라 기존 사용처는 영향이 없다).
    public bool onSlope;          // 바닥 법선이 기울어 있다
    public bool onRail;           // 레일(통과 발판 층의 걷는 면) 위다(평평한 구간·끝 받침도 true)
    public bool climbingSlope;    // 기울어진 바닥을 오르는 중(이번 이동 y > 0)
    public bool descendingSlope;  // 기울어진 바닥을 내려가는 중(이번 이동 y < 0)
    public bool slidingSteep;     // 걸을 수 없는 고체 경사에서 미끄러지는 중(접지 아님)
    public float slopeAngle;      // 바닥 기울기(도, 평지 0)
    public Vector2 groundNormal;  // 경사·레일·급경사 받침 법선(그 밖에는 zero)

    public void Reset()
    {
        up = down = left = right = false;
        onSlope = onRail = climbingSlope = descendingSlope = slidingSteep = false;
        slopeAngle = 0f;
        groundNormal = Vector2.zero;
    }
}
public struct RaycastMoveResult2D
{
    public Vector2 move;                // 보정된 이동값
    public RaycastCollisionInfo2D info; // 충돌 정보
}
//https://www.youtube.com/watch?v=vfpnyz1a_no Raycast 충돌처리 참조
public class RaycastMotor2D : MonoBehaviour
{
    // 설정
    private Collider2D col;
    private LayerMask collisionLayer;
    private float skinWidth;
    private int horizontalRayCount;
    private int verticalRayCount;

    // 내부 상태
    private Bounds bounds;
    private float horizontalRaySpacing;
    private float verticalRaySpacing;

    public RaycastCollisionInfo2D collisionInfo;

    public void SetRaycastMotor2D(Collider2D col, LayerMask collisionLayer, float skinWidth, int horizontalRayCount, int verticalRayCount)
    {
        this.col = col;
        this.collisionLayer = collisionLayer;
        this.skinWidth = skinWidth;
        this.horizontalRayCount = horizontalRayCount;
        this.verticalRayCount = verticalRayCount;
        FixedMotionBody.Attach(transform);
    }
    public void SetCollideLayer(LayerMask collisionLayer)
    {
        this.collisionLayer = collisionLayer;
    }

    // 패턴 SO가 지정한 레이어를 그대로 조회한다. 이동용 RaycastEnvironment의 통과 발판 제외,
    // 공격용 동기화와 별개로, 기존 순간이동 후보 검사와 같은 트리거 설정과 시작점 판정을 쓴다.
    public static RaycastHit2D RaycastPattern(Vector2 origin, Vector2 direction, float distance, LayerMask mask)
        => Physics2D.Raycast(origin, direction, distance, mask);

    public static bool IsPatternPathBlocked(Vector2 from, Vector2 to, LayerMask mask)
        => Physics2D.Linecast(from, to, mask).collider != null;

    public static bool IsPatternAreaBlocked(Vector2 center, float radius, LayerMask mask)
        => Physics2D.OverlapCircle(center, radius, mask) != null;

    public static int CollectInteractables(Vector2 center, float radius, LayerMask mask,
        System.Collections.Generic.List<Collider2D> results)
    {
        var filter = new ContactFilter2D { useTriggers = Physics2D.queriesHitTriggers };
        filter.SetLayerMask(mask);
        return Physics2D.OverlapCircle(center, radius, filter, results);
    }

    public RaycastHit2D RaycastEnvironment(Vector2 origin, Vector2 direction, float distance)
    {
        return RaycastMovement(origin, direction, distance, direction.y < -.5f);
    }

    // 이동 충돌 레이어와 다른 지형만 막는 공격(Player 레이저는 통과 발판을 지나간다)이 쓰는 벽 찾기.
    public RaycastHit2D RaycastEnvironment(Vector2 origin, Vector2 direction, float distance, LayerMask blockLayer)
    {
        return CircleCastEnvironment(origin, 0f, direction, distance, blockLayer);
    }

    // 몸 바닥이 feet 높이에 놓인다고 보고 그 몸이 설 바닥을 찾는다(Wave 준비 중 크레인이 구속 상자를 내려놓을 높이).
    // feet보다 above만큼 위에서 아래로 above + below만큼 본다. 통과 발판은 윗면이 feet보다 높으면 바닥으로 보지 않는다
    // (그 자리에 선 몸은 발판 아래에 있다). 지금 몸이 어디에 떠 있는지와는 관계없다.
    public RaycastHit2D RaycastFloorBelow(Vector2 feet, float above, float below)
    {
        return RaycastMovement(feet + Vector2.up * above, Vector2.down, above + below, true, feet.y);
    }

    // 몸통을 지금 자리에서 offset만큼 옮긴 곳이 이동을 막는 지형과 겹치는지(통과 발판은 제외).
    // 구속 상자에 실려 지형을 지나던 몸을 그 자리에 풀어도 되는지, 옮겨 놓을 자리가 비어 있는지 볼 때 쓴다.
    // 바닥에 서 있거나 벽에 붙어 있는 것은 겹친 것이 아니다. 물리 질의는 맞닿은 도형도(접촉 여유만큼 떨어져 있어도) 겹쳤다고 알리므로 몸통을 조금 줄여서 본다.
    public bool IsBodyBlockedAt(Vector2 offset)
    {
        if (col == null) return false;
        // Transform을 방금 옮겼어도 지금 위치의 몸통을 읽는다.
        Physics2D.SyncTransforms();
        return BodyOverlapsTerrain(offset);
    }

    // IsBodyBlockedAt의 겹침 검사(물리 동기화 없음). [경사] 이동 계산 도중(레일 착지)에는 이것만 써서 전역 동기화를 만들지 않는다
    // - 몸통은 이동 광선과 같은 지난 물리 틱의 자리를 읽는다.
    private bool BodyOverlapsTerrain(Vector2 offset)
    {
        Bounds body = col.bounds;
        float inset = (skinWidth + .06f) * 2f;
        var size = new Vector2(Mathf.Max(.01f, body.size.x - inset), Mathf.Max(.01f, body.size.y - inset));
        var filter = new ContactFilter2D();
        filter.SetLayerMask(collisionLayer); filter.useTriggers = Physics2D.queriesHitTriggers;
        bodyOverlaps.Clear();
        Physics2D.OverlapBox((Vector2)body.center + offset, size, 0f, filter, bodyOverlaps);
        bool blocked = false;
        foreach (var other in bodyOverlaps)
        {
            if (other == null || other == col || OneWayPlatform.IsSurface(other)) continue;
            blocked = true;
            break;
        }
        bodyOverlaps.Clear();
        return blocked;
    }

    // 몸통을 Transform이 position에 있다고 보고 direction으로 distance만큼 쓸어 처음 막는 지형을 찾는다(없으면 collider가 null).
    // 몸통은 이동 광선이 나가는 상자와 같다(Collider의 AABB를 skin만큼 줄인 상자). 걸러내기도 이동(RaycastMovement)과 같다:
    // 이동 충돌 레이어만 막고, 통과 발판·움직이는 발판은 그 개체가 지원하고 아래로 쓸 때만 몸 바닥보다 낮은 것을 막는다. 자기 몸통은 건너뛴다.
    // 시작 자리에서 이미 겹친 지형은 거리 0으로 맞는다(distance가 0이면 그 자리의 겹침만 본다).
    // 물리 동기화(SyncTransforms)는 하지 않는다. 지형은 대부분 멈춰 있고, 움직이는 Prop은 한 물리 틱 늦게 보여도 되는 질의(비행 적 경로 찾기·순간이동 경로 검사)에 쓴다.
    // 이동·다른 질의는 이 함수를 쓰지 않으므로 기존 개체의 동작은 그대로다.
    public RaycastHit2D CastBody(Vector2 position, Vector2 direction, float distance)
    {
        if (col == null) return default;
        GetBodyBox(position, out Vector2 center, out Vector2 size);
        float inset = skinWidth * 2f;
        size = new Vector2(Mathf.Max(.01f, size.x - inset), Mathf.Max(.01f, size.y - inset));
        float length = direction.magnitude;
        direction = length > 1e-5f ? direction / length : Vector2.up;
        bool allowOneWay = direction.y < -.5f;
        int movingBit = MovingLayer;
        int moving = allowOneWay && SupportsMovingPlatforms ? movingBit : 0;
        int mask = collisionLayer.value | (allowOneWay && SupportsOneWayPlatforms ? OneWayLayer : 0) | moving;
        var filter = new ContactFilter2D();
        filter.SetLayerMask(mask); filter.useTriggers = Physics2D.queriesHitTriggers;
        movementHits.Clear();
        Physics2D.BoxCast(center, size, 0f, direction, filter, movementHits, Mathf.Max(distance, 1e-4f));
        // 통과 발판 규칙의 몸 바닥은 실제 몸통(줄이기 전) 바닥이다.
        float bodyBottom = center.y - size.y * .5f - skinWidth;
        RaycastHit2D nearest = default;
        float nearestDistance = float.PositiveInfinity;
        foreach (var hit in movementHits)
        {
            if (hit.collider == null || hit.collider == col) continue;
            if (OneWayPlatform.IsSurface(hit.collider))
            {
                if (!allowOneWay || !SupportsOneWayPlatforms || hit.collider == ignoredOneWay) continue;
                if (IsCenterHit(hit))
                {
                    // [경사] 레일: 경사 지원·비구속 모터만 막고 맞은 점 높이로 정한다. 시작부터 닿아 있는 레일(거리 0)은 막지 않는다.
                    CountSlope(0);
                    if (!RailsVisible || hit.distance <= 0f || !AcceptsRail(hit, bodyBottom, 0f)) continue;
                }
                else if (bodyBottom < hit.collider.bounds.max.y - skinWidth * 2f) continue;
            }
            else if ((mask & movingBit) != 0 && MovingPlatform.IsSurface(hit.collider))
            {
                if (moving == 0 || hit.collider == ignoredOneWay) continue;
                if (bodyBottom < hit.collider.bounds.max.y - skinWidth * 2f) continue;
            }
            else if ((collisionLayer.value & (1 << hit.collider.gameObject.layer)) == 0) continue;
            if (hit.distance >= nearestDistance) continue;
            nearest = hit; nearestDistance = hit.distance;
        }
        movementHits.Clear();
        return nearest;
    }

    // [파편] Collider 없는 작은 정사각 몸(적 파괴 파편 - EnemyDebrisSystem)을 옮기는 질의. 회전하지 않는 상자를 BoxCast로 보내
    // CastBody와 같은 규칙으로 가장 가까운 차단점을 돌려준다: 통과 발판·움직이는 발판은 아래로 갈 때 몸 바닥이 윗면 위에 있을 때만 막고,
    // 레일·경사·구속·발판 실어 나르기는 하지 않는다. 상자는 DebrisSkin만큼 줄여 보내므로 이동량은 hit.distance - DebrisSkin이다.
    public const float DebrisSkin = .01f;
    private static readonly System.Collections.Generic.List<RaycastHit2D> debrisHits = new();
    public static RaycastHit2D CastDebrisBox(Vector2 center, float half, Vector2 direction, float distance, LayerMask solidLayer)
    {
        float size = Mathf.Max(.01f, (half - DebrisSkin) * 2f);
        bool down = direction.y < 0f;   // 아래 성분이 있는 대각선 이동도 포함(날아가는 파편은 이동 방향으로 한 번에 보낸다)
        int mask = solidLayer.value | (down ? OneWayLayer | MovingLayer : 0);
        var filter = new ContactFilter2D();
        filter.SetLayerMask(mask); filter.useTriggers = Physics2D.queriesHitTriggers;
        debrisHits.Clear();
        Physics2D.BoxCast(center, new Vector2(size, size), 0f, direction, filter, debrisHits, Mathf.Max(distance, 1e-4f));
        float bodyBottom = center.y - half;
        RaycastHit2D nearest = default;
        float nearestDistance = float.PositiveInfinity;
        foreach (var hit in debrisHits)
        {
            Collider2D c = hit.collider;
            if (c == null) continue;
            if (OneWayPlatform.IsSurface(c) || MovingPlatform.IsSurface(c))
            {
                if (!down || bodyBottom < c.bounds.max.y - DebrisSkin * 2f) continue;
            }
            else if ((solidLayer.value & (1 << c.gameObject.layer)) == 0) continue;
            if (hit.distance >= nearestDistance) continue;
            nearest = hit; nearestDistance = hit.distance;
        }
        debrisHits.Clear();
        return nearest;
    }

    // 발밑 지면(고체 플랫폼·통과 발판·움직이는 발판·레일)까지의 수직 거리(칸)를 구한다.
    // 머리 위 천장 겹침 오검출을 막기 위해 발바닥 바로 위 얇은 가로 조각(skinWidth*2)만 아래로 투사한다.
    // maxDistance 안에 지면이 없으면 float.PositiveInfinity를 반환한다.
    public float GetGroundClearance(float maxDistance)
    {
        if (col == null || maxDistance <= 0f) return float.PositiveInfinity;
        GetBodyBox(transform.position, out Vector2 center, out Vector2 bodySize);
        float bodyBottom = center.y - bodySize.y * .5f;
        float inset = skinWidth * 2f;
        Vector2 sliceSize = new Vector2(Mathf.Max(.01f, bodySize.x - inset), Mathf.Max(.01f, inset));
        // 조각의 아랫면이 bodyBottom + skinWidth에 놓여 바닥과 맞닿아 있어도 겹치지 않고 거리 skinWidth로 맞는다.
        Vector2 sliceCenter = new Vector2(center.x, bodyBottom + skinWidth * 2f);
        int movingBit = MovingLayer;
        int moving = SupportsMovingPlatforms ? movingBit : 0;
        int mask = collisionLayer.value | (SupportsOneWayPlatforms ? OneWayLayer : 0) | moving;
        var filter = new ContactFilter2D();
        filter.SetLayerMask(mask); filter.useTriggers = Physics2D.queriesHitTriggers;
        movementHits.Clear();
        Physics2D.BoxCast(sliceCenter, sliceSize, 0f, Vector2.down, filter, movementHits, maxDistance + skinWidth);
        float nearestDistance = float.PositiveInfinity;
        foreach (var hit in movementHits)
        {
            if (hit.collider == null || hit.collider == col) continue;
            if (OneWayPlatform.IsSurface(hit.collider))
            {
                if (!SupportsOneWayPlatforms || hit.collider == ignoredOneWay) continue;
                if (IsCenterHit(hit))
                {
                    CountSlope(0);
                    if (!RailsVisible || hit.distance <= 0f || !AcceptsRail(hit, bodyBottom, 0f)) continue;
                }
                else if (bodyBottom < hit.collider.bounds.max.y - skinWidth * 2f) continue;
            }
            else if ((mask & movingBit) != 0 && MovingPlatform.IsSurface(hit.collider))
            {
                if (moving == 0 || hit.collider == ignoredOneWay) continue;
                if (bodyBottom < hit.collider.bounds.max.y - skinWidth * 2f) continue;
            }
            else if ((collisionLayer.value & (1 << hit.collider.gameObject.layer)) == 0) continue;
            if (hit.distance < nearestDistance) nearestDistance = hit.distance;
        }
        movementHits.Clear();
        return float.IsPositiveInfinity(nearestDistance) ? float.PositiveInfinity : Mathf.Max(0f, nearestDistance - skinWidth);
    }

    // position에 놓인 몸통 상자(중심·크기). 원·상자·캡슐은 모양으로 계산해 꺼진 Collider나 물리 동기화 전의 Transform 이동도 반영한다.
    private void GetBodyBox(Vector2 position, out Vector2 center, out Vector2 size)
    {
        Transform body = col.transform;
        Vector3 lossy = body.lossyScale;
        float scaleX = Mathf.Abs(lossy.x), scaleY = Mathf.Abs(lossy.y);
        Vector2 local = (Vector2)body.TransformPoint(col.offset) - (Vector2)transform.position;
        switch (col)
        {
            case CircleCollider2D circle:
                float diameter = circle.radius * 2f * Mathf.Max(scaleX, scaleY);
                size = new Vector2(diameter, diameter);
                break;
            case BoxCollider2D box:
                size = new Vector2(box.size.x * scaleX, box.size.y * scaleY) + Vector2.one * (box.edgeRadius * 2f * Mathf.Max(scaleX, scaleY));
                break;
            case CapsuleCollider2D capsule:
                size = new Vector2(capsule.size.x * scaleX, capsule.size.y * scaleY);
                break;
            default:
                Bounds bounds = col.bounds;
                size = bounds.size;
                local = (Vector2)bounds.center - (Vector2)transform.position;
                break;
        }
        center = position + local;
    }

    private static readonly System.Collections.Generic.List<RaycastHit2D> environmentCastHits = new();
    private static readonly System.Collections.Generic.List<Collider2D> bodyOverlaps = new();
    private readonly System.Collections.Generic.List<RaycastHit2D> movementHits = new();
    private Collider2D groundCollider;
    private Collider2D ignoredOneWay;
    private float ignoreOneWayUntil;
    // 레이어 번호는 OneWayPlatform이 처음 한 번만 찾아 둔 값을 쓴다(광선마다 하던 NameToLayer 문자열 검색 제거, 값은 같다).
    private static int OneWayLayer => 1 << OneWayPlatform.SurfaceLayer;
    public bool SupportsOneWayPlatforms { get; set; }
    // 자기 몸통(col)에 맞은 이동 광선을 건너뛴다. 기본은 꺼짐이라 기존 개체의 동작은 그대로다.
    // 몸통이 충돌 레이어 안의 고체인 개체(던전 중력 Prop의 SolidMount)만 켠다: 광선이 몸통 안에서 시작해 거리 0으로 자기 몸통에 맞으면
    // 아래로 움직일 때도 위로 밀려 올라가므로, 자기 몸통을 빼고 그 아래의 받침만 본다.
    public bool IgnoreOwnBodyHits { get; set; }
    // 움직이는 발판(MovingPlatform 레이어) 지원. 켠 개체만 그 발판 위에 서고(통과 발판과 같은 규칙: 위에서만 서고 아래·옆에서는 지나간다)
    // 발판이 이번 물리 틱에 움직일 양만큼 함께 옮겨진다(운반 이동). 끈 개체(적·투사체)는 그 발판을 통과하고 이동 계산은 예전과 같다. 지금은 Player만 켠다.
    public bool SupportsMovingPlatforms { get; set; }
    // 레이어 번호는 MovingPlatform이 처음 한 번만 찾아 둔 값을 쓴다. 레이어가 없으면 0(아무 발판도 없는 것과 같다).
    private static int MovingLayer => MovingPlatform.SurfaceLayer >= 0 ? 1 << MovingPlatform.SurfaceLayer : 0;
    // 운반 이동을 계산하는 동안 건너뛰는 발판(운반하는 발판 자신). 계산이 끝나면 바로 지운다.
    private Collider2D ignoredCarrier;
    // 움직이는 발판에서 위로 뛰어오른 순간 캐릭터가 이어받을 발판 속도(CharacterController2D가 한 번 읽고 지운다).
    private Vector2 takeoffVelocity;
    private bool hasTakeoff;
    // 마지막 이동에서 찾은 바닥 Collider(물리 질의 없음). 움직이는 발판이 자기 위에 선 Player를 알 때 쓴다.
    public Collider2D GroundCollider => groundCollider;

    // 발 중심 아래에 일반 Platform이 연속으로 쌓였는지 확인한다. 합성 충돌체는 빈 곳까지 bounds에 들어가므로
    // 각 칸 안쪽을 직접 확인하고, 서로 다른 충돌체를 쌓아 만든 바닥도 허용한다.
    public bool TryGetSolidFloor(int rows, out float surfaceY, float distance = 0f)
    {
        surfaceY = 0f;
        if (col == null || rows <= 0) return false;
        var body = col.bounds;
        var floor = groundCollider;
        surfaceY = body.min.y;
        if (distance > 0f)
        {
            var hit = RaycastFloorBelow(new Vector2(body.center.x, surfaceY), .05f, distance);
            floor = hit.collider;
            surfaceY = hit.point.y;
        }
        if (floor == null || floor.isTrigger || floor.gameObject.layer != LayerMask.NameToLayer("Platform")) return false;

        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(1 << floor.gameObject.layer);
        // 칸 중심과 마지막 칸의 하단까지 확인한다. 접촉 오차만큼 안쪽에서 잰다.
        for (int i = 0; i <= rows; i++)
        {
            float depth = i < rows ? i + .5f : rows - .01f;
            var point = new Vector2(body.center.x, surfaceY - depth);
            if (floor.OverlapPoint(point)) continue;
            if (Physics2D.OverlapPoint(point, filter, bodyOverlaps) == 0) return false;
            bodyOverlaps.Clear();
        }
        return true;
    }

    // ───── [경사] 경사면·레일 공통 처리 ─────
    // 축 정렬이 아닌 면(경사 법선)을 만났거나 레일(통과 발판 층의 EdgeCollider2D)이 있을 때만 들어가는 분기를 기존 이동 계산에 덧붙인다.
    // 축 정렬 지형만 있는 장면에서는 새 분기 조건이 모두 거짓이라 이동 결과가 예전과 같고 새 광선도 쏘지 않는다.
    // - 레일 = 가운데 발 지지면: 몸 가운데 x 아래의 면 높이에 발을 맞춘다(통과 발판이라 몸통과 겹쳐도 막힘이 아니다).
    // - 고체 경사 = 모서리 지지(Lague 방식): 맨 아래 가로 광선이 오르기를 시작하고, 뒤쪽 아래 모서리 광선으로 내리막에 붙는다.
    // - 가로 속도는 그대로 두고(AI·대시 거리가 가로 기준) 경사에서는 y만 기울기에서 구한다.

    // 기본 최대 경사(도). 레일 걷는 면 분할·템플릿 검사·격자 Tool이 같은 값을 쓴다.
    public const float DefaultMaxSlopeAngle = 50f;
    // 각도 비교 여유(도). 모터의 걸을 수 있음 경계 cos(최대 + 여유)와 레일 걷는 면 분할(최대 + 여유 이하)이 같은 경계를 쓴다.
    public const float SlopeAngleEpsilon = .01f;

    // 켜진 경사 표식(SlopeSurface) 수. 둘 다 0이면 경사 탐사 광선을 하나도 쏘지 않는다.
    public static int CenterSurfaceCount { get; private set; }   // 레일(통과 발판 층의 표식)
    public static int SolidSlopeCount { get; private set; }      // 고체 경사 표식
    internal static void AddSlopeSurface(bool center, int delta)
    {
        if (center) CenterSurfaceCount = Mathf.Max(0, CenterSurfaceCount + delta);
        else SolidSlopeCount = Mathf.Max(0, SolidSlopeCount + delta);
    }
    // Domain Reload를 끈 Play 반복에서도 Play마다 0부터 센다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSlopeCounts() => CenterSurfaceCount = SolidSlopeCount = 0;

    // 레일(통과 발판 층의 EdgeCollider2D)인지. AI가 레일을 발판 점프 대상에서 뺄 때 쓴다(물리 질의 없음).
    public static bool IsRailSurface(Collider2D c) => c is EdgeCollider2D && OneWayPlatform.IsSurface(c);
    // 같은 레일인지. 한 레일의 걷는 면 조각은 모두 같은 GameObject(Edge)에 있다.
    public static bool SameRail(Collider2D a, Collider2D b) => a != null && b != null && (a == b || a.gameObject == b.gameObject);
    // 레일에서 아래 + 점프로 내려갈 때 함께 지나갈 발 아래 띠(칸). 갈림 마디·겹친 조각은 함께 지나가고 0.5칸 아래의 다른 층은 지나가지 않는다.
    public const float RailDropBand = .35f;
    // 레일 받침을 잃은 뒤 거리 0 가로 맞음(이미 겹친 고체)을 벽으로 보지 않는 틱 수(0.1초).
    private const int RailOverlapGraceTicks = 10;

    // 경사·레일 처리 지원. 켠 개체만 경사면을 오르내리고 레일 위에 선다. 기본은 꺼짐이라 다른 개체(광차·Prop·투사체)는 예전과 같다.
    // 컨트롤러가 SupportsOneWayPlatforms와 같은 값으로 둔다(Player·중력 적). 구속 중에는 꺼진 것과 같다.
    public bool SupportsSlopes { get; set; }
    // 서서 걸을 수 있는 최대 기울기(도, 5~75). 레일 걷는 면은 DefaultMaxSlopeAngle에서 잘리므로 이보다 크게 해도 더 가파른 레일에는 서지 못한다.
    public float MaxSlopeAngle
    {
        get => maxSlopeAngle;
        set
        {
            maxSlopeAngle = Mathf.Clamp(value, 5f, 75f);
            maxSlopeTan = Mathf.Tan(maxSlopeAngle * Mathf.Deg2Rad);
            minWalkNormalY = Mathf.Cos((maxSlopeAngle + SlopeAngleEpsilon) * Mathf.Deg2Rad);
        }
    }
    private float maxSlopeAngle = DefaultMaxSlopeAngle;
    private float maxSlopeTan = Mathf.Tan(DefaultMaxSlopeAngle * Mathf.Deg2Rad);
    private float minWalkNormalY = Mathf.Cos((DefaultMaxSlopeAngle + SlopeAngleEpsilon) * Mathf.Deg2Rad);

    // [경사] 이동 사이에 남는 상태
    private Collider2D railGround;              // 지난 이동을 레일 위에서 마쳤으면 그 조각
    private float railSlope;                    // 그 레일 면 기울기 dy/dx(끝 받침이면 0)
    private Vector2 railPick;                   // 이번 이동 뒤 레일 받침점(레일 선 = railPick을 지나는 기울기 railSlope 직선)
    private bool railHold;                      // 끝 모서리 받침 중(가운데는 레일 끝을 지났고 아래 모서리가 같은 레일 위)
    private bool onSolidSlope;                  // 지난 이동을 고체 경사 위에서 마쳤다
    private int railGrace;                      // 남은 겹침 유예 틱
    private float dropBandUntil, dropBandTopY;  // 레일 드롭 띠: 이 높이 이상의 레일 면을 이 시각까지 지나간다
    private bool dropBandBoxes;                 // 레일에서 내려간 띠면 같은 띠의 일반 통과 상자(레일이 덮은 상자 윗면)도 지나간다
    private Vector2 groundNormal = Vector2.up;
    private float groundSlopeAngle;
    private RaycastHit2D[] slopeRayHits;        // 고체 경사 장면에서만 처음 한 번 만든다(세로 광선 수 길이)
    // [경사] 한 번의 Move 안에서만 쓰는 값
    private bool slopePass, cornerRays, sawCenterSurface, railStepped, climbing, descending, wasOnSolidSlope, slopeAirborne, solidSlopeScene;
    private float climbTan, climbStart;
    private Vector2 climbNormal, groundNormalNow;
    private Collider2D climbCollider, slopePrevGround;
    private Vector2 slopePrevNormal = Vector2.up;   // [경사] 지난 이동을 마친 바닥 법선(내리막 끝 붙기용)
    private RaycastHit2D cornerRail;            // 모서리 세로 광선이 건너뛴 레일 중 가장 가까운 것(끝 모서리 착지 후보)

    // 마지막 이동을 레일 위에서 마쳤는지(끝 받침 포함).
    public bool OnRail => railGround != null;
    // 마지막 이동을 기울어진 바닥 위에서 마쳤는지.
    public bool OnSlope => groundSlopeAngle > SlopeAngleEpsilon;
    // 마지막 이동의 바닥 법선(평지·공중이면 위)과 기울기(도).
    public Vector2 GroundNormal => groundNormal;
    public float GroundSlopeAngle => groundSlopeAngle;

    private bool RailsVisible => SupportsSlopes && !confined;
    // 운반 발판(승강기) 위인지. 그 위에서는 레일로 옮겨 타지 않는다(운반이 우선).
    private bool OnCarrier(Collider2D c) => SupportsMovingPlatforms && MovingPlatform.IsSurface(c);
    private static bool IsSlopeNormal(Vector2 n) => (n.x > 1e-3f || n.x < -1e-3f) && (n.y > 1e-3f || n.y < -1e-3f);
    // 통과 발판임을 확인한 맞음에만 쓴다: 레일(가운데 발 지지면)인지. 레일 걷는 면은 늘 EdgeCollider2D다.
    // 법선으로 고르지 않는다: 축 정렬 통과 상자도 광선이 상자 안에서 시작하거나 상자 모서리를 쓸면 기운 법선을 돌려줄 수 있는데, 그때도 기존(AABB) 규칙을 탄다.
    private static bool IsCenterHit(in RaycastHit2D hit) => hit.collider is EdgeCollider2D;
    private bool IsDropBanded(in RaycastHit2D hit) => dropBandUntil > 0f && hit.point.y >= dropBandTopY;
    private float RailLineY(float x) => railPick.y + railSlope * (x - railPick.x);
    // 레일 점 규칙: 아래·옆·가파른 면과 드롭 띠를 거르고, 면 접선을 몸의 지금 x까지 늘인 높이와 맞은 점 중 낮은 쪽보다
    // 몸 바닥이 위(2skin 여유)면 받는다. run = 광선이 몸의 지금 x에서 가로로 옮겨 간 양(이동 광선은 move.x, 질의는 0).
    private bool AcceptsRail(in RaycastHit2D hit, float bottom, float run)
    {
        Vector2 n = hit.normal;
        if (n.y < minWalkNormalY || IsDropBanded(hit)) return false;
        float startY = hit.point.y + n.x / n.y * run;
        return bottom >= Mathf.Min(hit.point.y, startY) - skinWidth * 2f;
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // 회귀용 계측: 새 경사 분기 진입 수와 새 분기가 쏜 물리 질의 수(평지 장면에서는 둘 다 0이어야 한다).
    public static int SlopeBranchEntries;
    public static int SlopeQueryCount;
#endif
    [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    private static void CountSlope(int queries)
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        SlopeBranchEntries++;
        SlopeQueryCount += queries;
#endif
    }
    [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    private static void CountSlopeQuery()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        SlopeQueryCount++;
#endif
    }

    // 이동 구속: 켜져 있는 동안 몸통이 이 월드 사각형 밖으로 나가지 못한다.
    // 실제 Collider를 만들지 않고 이 모터의 이동량만 막으므로 탄환·적·다른 물리 질의에는 영향이 없다(Wave 준비 중 Player 구속 상자).
    private bool confined;
    private Rect confinement;
    private Vector2 confinedBodyOffset;   // 몸통 중심의 Transform 기준 위치
    private Vector2 confinedBodySize;
    private float confinedSide, confinedTop;
    // 구속 영역을 옮기라고 받아 둔 양. 다음 이동에서 영역과 몸통에 함께 더한다.
    private Vector2 confinementCarry;
    public bool IsConfined => confined;
    public Rect Confinement => confinement;
    // 구속 계산에 쓰는 지금 몸통 사각형(Transform 기준). 구속 상자 표시가 어느 벽에 닿았는지 볼 때 쓴다.
    public Rect ConfinedBody
    {
        get
        {
            Vector2 center = (Vector2)transform.position + confinedBodyOffset;
            return new Rect(center - confinedBodySize * 0.5f, confinedBodySize);
        }
    }

    // 지금 몸통 둘레로 구속 영역을 잡는다. side는 좌우 여유, top은 머리 위 여유다. 바닥은 넓히지 않아 그 자리(공중이어도)에 선다.
    public Rect ConfineAroundBody(float side, float top)
    {
        // Transform을 방금 옮겼어도(텔레포트) 지금 위치의 몸통을 읽는다. 이후 계산은 Transform 기준이라 물리 동기화를 기다리지 않는다.
        Physics2D.SyncTransforms();
        Bounds body = col.bounds;
        confinedBodyOffset = (Vector2)body.center - (Vector2)transform.position;
        confinedBodySize = body.size;
        confinement = Rect.MinMaxRect(body.min.x - Mathf.Max(0f, side), body.min.y, body.max.x + Mathf.Max(0f, side), body.max.y + Mathf.Max(0f, top));
        confinedSide = side; confinedTop = top;
        confinementCarry = Vector2.zero;
        confined = true;
        return confinement;
    }
    // 구속 영역을 통째로 옮긴다(Wave 준비 중 크레인이 구속 상자를 들어 옮긴다). 다음 이동에서 영역과 몸통이 같은 양만큼 함께 옮겨지므로
    // 영역 안에서의 위치·접지·움직임(점프·무장)은 그대로다. 지형 충돌보다 구속이 우선하므로 옮기는 동안에는 지형을 지나간다.
    public void ShiftConfinement(Vector2 delta)
    {
        if (confined) confinementCarry += delta;
    }
    // 구속된 채 다른 곳이 몸을 순간이동시켰을 때 구속 영역도 같은 여유로 그 자리에 다시 잡는다.
    public void RefitConfinement()
    {
        if (confined) ConfineAroundBody(confinedSide, confinedTop);
    }
    public void ClearConfinement()
    {
        confined = false;
        confinementCarry = Vector2.zero;
    }

    // 모든 투사체는 OneWay를 통과하고 일반 지형의 가장 가까운 차단점만 사용한다.
    public static RaycastHit2D CircleCastEnvironment(Vector2 origin, float radius, Vector2 direction,
        float distance, LayerMask blockLayer)
    {
        if ((blockLayer.value & OneWayLayer) == 0)
            return radius <= 0f ? Physics2D.Raycast(origin, direction, distance, blockLayer)
                : Physics2D.CircleCast(origin, radius, direction, distance, blockLayer);
        var filter = new ContactFilter2D();
        filter.SetLayerMask(blockLayer); filter.useTriggers = Physics2D.queriesHitTriggers;
        environmentCastHits.Clear();
        if (radius <= 0f) Physics2D.Raycast(origin, direction, filter, environmentCastHits, distance);
        else Physics2D.CircleCast(origin, radius, direction, filter, environmentCastHits, distance);
        RaycastHit2D nearest = default;
        float nearestDistance = float.PositiveInfinity;
        foreach (var hit in environmentCastHits)
        {
            if (hit.collider == null || OneWayPlatform.IsSurface(hit.collider)) continue;
            if (hit.distance >= nearestDistance) continue;
            nearest = hit; nearestDistance = hit.distance;
        }
        environmentCastHits.Clear();
        return nearest;
    }

    public void ResetOneWayState()
    {
        // 순간이동하면 통과 발판 무시와 함께 운반 상태(서 있던 움직이는 발판)도 지운다. 다음 이동에서 바닥을 다시 찾는다.
        groundCollider = ignoredOneWay = ignoredCarrier = null;
        ignoreOneWayUntil = 0f;
        takeoffVelocity = Vector2.zero;
        hasTakeoff = false;
        // [경사] 순간이동하면 경사·레일 상태도 지운다.
        railGround = null; railHold = false; onSolidSlope = false; railSlope = 0f; railGrace = 0; dropBandUntil = 0f; dropBandBoxes = false;
        groundNormal = Vector2.up; groundSlopeAngle = 0f;
    }

    public bool TryDropThroughOneWay()
    {
        // 움직이는 발판도 통과 발판처럼 아래 + 점프로 내려간다(지원하는 개체만).
        if (groundCollider == null) return false;
        bool oneWay = SupportsOneWayPlatforms && OneWayPlatform.IsSurface(groundCollider);
        if (!oneWay && !(SupportsMovingPlatforms && MovingPlatform.IsSurface(groundCollider))) return false;
        // 움직이는 발판 바로 아래에 단단한 바닥이 맞닿아 있으면(승강기 아래 정지점·출입구 바닥에 걸쳐 섬) 내려갈 곳이 없으므로
        // 하차로 보지 않는다: 점프 입력이 사라지지 않고 보통 점프로 나간다.
        if (!oneWay && HasSolidSupportBelow()) return false;
        // [경사] 레일이 고체 바닥 위에 깔려 몸 바로 아래가 고체면 내려갈 곳이 없다: 하차로 보지 않고 보통 점프로 둔다.
        bool rail = oneWay && railGround != null && railGround == groundCollider;
        if (rail && HasSolidSupportBelow()) return false;
        ignoredOneWay = groundCollider;
        ignoreOneWayUntil = Time.time + .4f;
        // [경사] 레일에서 내려가면 발 바로 아래 띠의 레일 면(갈림 마디·겹친 조각)과 일반 통과 상자(레일이 덮은 상자 윗면)도 같은 시간 동안 지나간다.
        // ignoredOneWay는 밟던 조각 하나뿐이다. 레일이 있는 장면에서 통과 상자에서 내려갈 때도 같은 띠의 레일 면을 지나간다(상자 윗면에 겹쳐 깔린 레일에 다시 서지 않게).
        if (rail || (oneWay && RailsVisible && CenterSurfaceCount > 0))
        {
            dropBandTopY = col.bounds.min.y - RailDropBand;
            dropBandUntil = ignoreOneWayUntil;
            dropBandBoxes = rail;
        }
        groundCollider = null;
        railGround = null; railHold = false;
        return true;
    }

    // bodyBottom을 주면 통과 발판을 막을지 정할 때 몸 바닥이 그 높이에 있는 것으로 본다(주지 않으면 지금 몸통).
    // [경사] run은 레일 맞음에만 쓴다: 광선이 몸의 지금 x에서 가로로 옮겨 간 양(세로 이동 광선은 move.x, 질의는 0).
    private RaycastHit2D RaycastMovement(Vector2 origin, Vector2 direction, float distance, bool allowOneWay, float bodyBottom = float.NaN, float run = 0f)
    {
        int movingBit = MovingLayer;
        int moving = allowOneWay && SupportsMovingPlatforms ? movingBit : 0;
        int mask = collisionLayer.value | (allowOneWay && SupportsOneWayPlatforms ? OneWayLayer : 0) | moving;
        var filter = new ContactFilter2D();
        filter.SetLayerMask(mask); filter.useTriggers = Physics2D.queriesHitTriggers;
        movementHits.Clear();
        Physics2D.Raycast(origin, direction, filter, movementHits, distance);
        RaycastHit2D nearest = default;
        float nearestDistance = float.PositiveInfinity;
        foreach (var hit in movementHits)
        {
            if (hit.collider == null || (IgnoreOwnBodyHits && hit.collider == col)) continue;
            bool oneWay = OneWayPlatform.IsSurface(hit.collider);
            if (oneWay)
            {
                if (!allowOneWay || !SupportsOneWayPlatforms || hit.collider == ignoredOneWay) continue;
                // [경사] 레일에서 아래 + 점프로 내려가는 동안만 발 아래 띠의 일반 통과 상자도 지나간다(레일 드롭이 아니면 꺼져 있다).
                if (dropBandBoxes && dropBandUntil > 0f && !IsCenterHit(hit) && hit.collider.bounds.max.y >= dropBandTopY) continue;
                if (IsCenterHit(hit))
                {
                    // [경사] 레일(가운데 발 지지면) - 기존 콘텐츠에는 없다. 충돌체 꼭대기가 아니라 맞은 점의 높이로 판정한다.
                    CountSlope(0);
                    if (!RailsVisible || col == null) continue;   // 경사 미지원·구속 중: 레일은 충돌체가 없던 때와 같다
                    if (!AcceptsRail(hit, float.IsNaN(bodyBottom) ? col.bounds.min.y : bodyBottom, run)) continue;
                    if (cornerRays)
                    {
                        // 이동 중 모서리 광선은 레일에 서지 않는다(가운데 발이 맡는다). 끝 모서리 착지 후보로만 기록한다.
                        sawCenterSurface = true;
                        if (cornerRail.collider == null || hit.distance < cornerRail.distance) cornerRail = hit;
                        continue;
                    }
                }
                else if (col == null || (float.IsNaN(bodyBottom) ? col.bounds.min.y : bodyBottom) < hit.collider.bounds.max.y - skinWidth * 2f) continue;
            }
            // 움직이는 발판: 지원하는 개체의 아래 방향 광선에서만 통과 발판과 같은 규칙으로 막는다. 지원하지 않으면 늘 통과한다
            // (이동 충돌 레이어에 그 레이어가 들어 있어도). 마스크에 그 레이어가 없으면 이 검사 자체를 하지 않는다.
            else if ((mask & movingBit) != 0 && MovingPlatform.IsSurface(hit.collider))
            {
                if (moving == 0 || hit.collider == ignoredOneWay || hit.collider == ignoredCarrier) continue;
                if (col == null || (float.IsNaN(bodyBottom) ? col.bounds.min.y : bodyBottom) < hit.collider.bounds.max.y - skinWidth * 2f) continue;
            }
            else if ((collisionLayer.value & (1 << hit.collider.gameObject.layer)) == 0) continue;
            if (hit.distance >= nearestDistance) continue;
            nearest = hit; nearestDistance = hit.distance;
        }
        movementHits.Clear();
        return nearest;
    }

    public float ClampHeightAboveFloor(Vector2 referencePosition, float maxDistance)
    {
        var floor = RaycastEnvironment(referencePosition + Vector2.up * 0.1f, Vector2.down, maxDistance);
        if (floor.collider == null || col == null) return referencePosition.y;
        float bottomOffset = col.bounds.min.y - transform.position.y;
        return Mathf.Max(referencePosition.y, floor.point.y - bottomOffset + skinWidth + 0.01f);
    }

    // 바닥을 순찰하는 적이 발판 끝에서 돌아서도록, 진행 방향 쪽 몸 끝에서 lookAhead만큼 앞의 발밑에 바닥이 있는지 확인한다.
    // 광선은 몸 바닥 바로 위에서 depth만큼 아래로 쏜다. 앞이 벽이라 광선이 벽 속에서 시작하면 바닥이 있는 것으로 본다.
    public bool HasFloorAhead(int direction, float lookAhead, float depth)
    {
        if (col == null) return true;
        Bounds bodyBounds = col.bounds;
        float x = direction >= 0 ? bodyBounds.max.x + lookAhead : bodyBounds.min.x - lookAhead;
        float startY = bodyBounds.min.y + skinWidth * 2f;
        if (RaycastEnvironment(new Vector2(x, startY), Vector2.down, depth + skinWidth * 2f).collider != null) return true;
        // [경사] 기존 판정이 바닥을 못 찾았을 때만 경사를 이어 본다(경사·레일이 없는 장면은 질의 없이 false - 기존과 같다).
        return SlopeFloorAt(x, depth).collider != null;
    }

    /// <summary>
    /// [경사] x에서 지금 받침(서 있는 레일 조각·고체 경사·평지)을 이어 걸었을 때 닿을 바닥(없으면 collider == null). HasFloorAhead가 기존 광선으로 바닥을 못 찾았을 때만 부른다.
    /// - 서 있는 레일 조각(또는 고체 경사 충돌체)이 x까지 이어지면 그 면을 받는다. 조각은 걸을 수 있는 기울기로만 이어지므로
    ///   오르막·내리막·능선·골짜기 모두 받침 점에서 (|dx| + 반폭)·tan(최대) 안에 있다(지금 기울기와 무관한 대칭 창).
    /// - 다른 면(다른 레일·같은 레일의 다른 조각·바닥)은 지금 받침 선(받침 점에서 받침 기울기로 그은 선)과 이어질 때만 받는다:
    ///   그 면이 받침 쪽에서 시작하는 곳(충돌체 x 범위의 받침 쪽 끝, 받침 점까지)부터 x까지 받침 선과의 높이 차가 [-depth, 0](여유 2skin)에 한 번이라도 들어와야 한다.
    ///   받침 끝에서 이어지는 오르막·내리막 입구와 depth 안의 낮은 면은 받고, 낭떠러지 아래 면·떠 있는 면은 받지 않는다(기존 깊이 규칙을 받침 선으로 옮긴 것).
    /// - 평지에 서 있으면 새 경사면(레일·기운 면)만 이어 본다(평평한 바닥은 기존 광선이 맡는다).
    /// 경사 미지원·구속 중이거나 장면에 경사 표식이 없으면 질의하지 않고 빈 결과를 준다.
    /// </summary>
    public RaycastHit2D SlopeFloorAt(float x, float depth) => SlopeFloorAt(x, depth, default);

    /// <summary>
    /// [경사] from(앞 탐침이 찾은 바닥 맞음)을 받침으로 보고 x의 바닥을 이어 찾는다. 돌진 거리 계획처럼 탐침을 사슬로 이을 때 쓴다
    /// (탐침마다 앞 탐침에서 이어 보므로 실행 중 HasFloorAhead와 같은 규칙이 된다). from이 비었으면 지금 몸의 받침에서 본다.
    /// </summary>
    public RaycastHit2D SlopeFloorAt(float x, float depth, in RaycastHit2D from)
    {
        bool onSlope = railGround != null || onSolidSlope;
        if (col == null || !RailsVisible || (!onSlope && CenterSurfaceCount + SolidSlopeCount == 0)) return default;
        CountSlope(1);
        Bounds body = col.bounds;
        float tol = skinWidth * 2f;
        depth = Mathf.Max(0f, depth);
        // 받침: 점(px, py)·기울기 m·충돌체. sameSurface면 같은 충돌체를 이어진 걷는 면으로 본다(레일 조각·고체 경사).
        float px, py, m, ext, bottomRef;
        Collider2D support;
        bool sameSurface, newSlopesOnly;
        if (from.collider != null)
        {
            Vector2 n = from.normal;
            px = from.point.x; py = bottomRef = from.point.y; ext = 0f;
            support = from.collider;
            m = n.y > 1e-4f && IsSlopeNormal(n) ? -n.x / n.y : 0f;
            sameSurface = IsRailSurface(support) || (IsSlopeNormal(n) && !OneWayPlatform.IsSurface(support));
            newSlopesOnly = false;
        }
        else
        {
            px = body.center.x; ext = body.extents.x; bottomRef = body.min.y;
            if (railGround != null)
            {
                // 레일은 가운데 발 지지라 몸 가운데 아래가 레일 선 위의 점이다(끝 받침이면 받침 높이의 평평한 선).
                support = railGround; m = railHold ? 0f : railSlope; py = body.min.y; sameSurface = true;
            }
            else if (onSolidSlope && groundNormal.y > 1e-4f)
            {
                // 고체 경사는 모서리 지지라 가운데 아래의 면은 발보다 반폭·|기울기|만큼 낮다.
                support = groundCollider; m = -groundNormal.x / groundNormal.y; py = body.min.y - ext * Mathf.Abs(m); sameSurface = true;
            }
            else { support = groundCollider; m = 0f; py = body.min.y; sameSurface = false; }
            newSlopesOnly = !onSlope;
        }
        float dx = x - px, adx = Mathf.Abs(dx);
        float lineY = py + dx * m;
        float sameRange = (adx + ext) * maxSlopeTan + tol;
        // 창: 같은 면(받침 점 ± (|dx| + 반폭)·tan)과 다른 면(받침 선 ± |dx|·(tan + |m|), 아래로 depth 더)을 모두 덮는다.
        float reach = sameRange + 2f * adx * Mathf.Abs(m);
        float top = py + reach, bottom = py - reach - depth;
        var filter = new ContactFilter2D();
        filter.SetLayerMask((collisionLayer.value | (SupportsOneWayPlatforms ? OneWayLayer : 0)) & ~MovingLayer);
        filter.useTriggers = Physics2D.queriesHitTriggers;
        movementHits.Clear();
        Physics2D.Raycast(new Vector2(x, top), Vector2.down, filter, movementHits, top - bottom);
        RaycastHit2D same = default, other = default;
        float sameDistance = float.PositiveInfinity, otherDistance = float.PositiveInfinity;
        foreach (var hit in movementHits)
        {
            var c = hit.collider;
            if (c == null || c == col || c == ignoredOneWay || hit.distance <= 0f || hit.normal.y < minWalkNormalY) continue;
            bool oneWay = OneWayPlatform.IsSurface(c), rail = oneWay && IsCenterHit(hit);
            if (rail && IsDropBanded(hit)) continue;
            if (oneWay && !rail && bottomRef < c.bounds.max.y - tol) continue;               // 일반 통과 발판은 기존 규칙
            if (!oneWay && (collisionLayer.value & (1 << c.gameObject.layer)) == 0) continue;
            if (newSlopesOnly && !(rail || IsSlopeNormal(hit.normal))) continue;              // 평지에서는 새 경사면만
            if (sameSurface && c == support)
            {
                // 서 있는 걷는 면이 x까지 이어진다.
                if (hit.point.y <= py + sameRange && hit.point.y >= py - sameRange - depth && hit.distance < sameDistance) { same = hit; sameDistance = hit.distance; }
                continue;
            }
            if (hit.distance < otherDistance && JoinsSupport(hit, x, px, lineY, m, depth, tol)) { other = hit; otherDistance = hit.distance; }
        }
        movementHits.Clear();
        return same.collider != null ? same : other;
    }

    // [경사] 다른 면의 맞음(x)이 받침 선(x에서 높이 lineY, 기울기 m, 받침 점 x = px)과 이어지는지. 그 면이 받침 쪽에서 시작하는 x
    // (충돌체 x 범위의 받침 쪽 끝 - 받침 점보다 뒤면 받침 점)부터 x까지, 면과 받침 선의 높이 차가 [-depth - tol, tol]에 한 번이라도 들어오면 받는다.
    // 면은 맞은 점의 접선으로 본다(직선이라 두 끝의 높이 차만 보면 된다).
    private static bool JoinsSupport(in RaycastHit2D hit, float x, float px, float lineY, float m, float depth, float tol)
    {
        Vector2 n = hit.normal;
        float mc = n.y > 1e-4f ? -n.x / n.y : 0f;
        Bounds b = hit.collider.bounds;
        float start = x >= px ? Mathf.Clamp(b.min.x, px, x) : Mathf.Clamp(b.max.x, x, px);
        float atX = hit.point.y - lineY;
        float atStart = atX - (x - start) * (mc - m);
        return Mathf.Max(atX, atStart) >= -depth - tol && Mathf.Min(atX, atStart) <= tol;
    }

    public int OverlapAttackBox(Vector2 center, Vector2 size, float angle,
        Collider2D[] results, LayerMask targetLayer)
    {
        PrepareAttackQueries();
        var filter = new ContactFilter2D();
        filter.SetLayerMask(targetLayer);
        filter.useTriggers = true;
        return Physics2D.OverlapBox(center, size, angle, filter, results);
    }

    // 범위 공격도 기존 모터에서 동기화한 물리 상태를 사용한다.
    public int OverlapAttackCircle(Vector2 center, float radius, ContactFilter2D filter,
        System.Collections.Generic.List<Collider2D> results)
    {
        PrepareAttackQueries();
        results.Clear();
        return Physics2D.OverlapCircle(center, Mathf.Max(0f, radius), filter, results);
    }

    private static double lastAttackQuerySyncTime = double.NaN;

    // 캐릭터 이동 후 실행되는 ProjectileBase에서 물리 틱당 한 번만 동기화한다.
    public static void PrepareAttackQueries()
    {
        double fixedTime = Time.fixedTimeAsDouble;
        if (lastAttackQuerySyncTime == fixedTime) return;
        Physics2D.SyncTransforms();
        lastAttackQuerySyncTime = fixedTime;
    }

    // 같은 틱의 판정 도중 새 탄이 배치된 경우에도 시작 위치를 반영한다.
    public static void InvalidateAttackQuerySync()
    {
        lastAttackQuerySyncTime = double.NaN;
    }

    // position·angle은 이 Collider가 연결된 기존 Rigidbody2D의 월드 배치다.
    // 실제 Collider 형상과 오프셋을 사용하며 결과는 진행 거리순으로 반환된다.
    public int CastAttackPath(Vector2 position, float angle, Vector2 move,
        ContactFilter2D filter, System.Collections.Generic.List<RaycastHit2D> results)
    {
        float distance = move.magnitude;
        if (distance <= 0f)
        {
            results.Clear();
            return 0;
        }
        return col.Cast(position, angle, move / distance, filter, results, distance, true);
    }

    public int OverlapAttackCollider(Vector2 position, float angle,
        ContactFilter2D filter, System.Collections.Generic.List<Collider2D> results)
    {
        return col.Overlap(position, angle, filter, results);
    }

    // 몸통 Collider의 실제 형상을 재사용한다. 별도 Rigidbody나 충돌 모터는 만들지 않는다.
    public int OverlapAttackCollider(Collider2D source, ContactFilter2D filter,
        System.Collections.Generic.List<Collider2D> results)
    {
        PrepareAttackQueries();
        results.Clear();
        return source.Overlap(filter, results);
    }

    private void CalculateRaySpacing()
    {
        bounds = col.bounds;
        bounds.Expand(skinWidth * -2);

        horizontalRaySpacing = bounds.size.y / (horizontalRayCount - 1);
        verticalRaySpacing = bounds.size.x / (verticalRayCount - 1);
    }
    public RaycastMoveResult2D Move(Vector2 desiredMove)
    {
        if (ignoredOneWay != null && (Time.time >= ignoreOneWayUntil || !ignoredOneWay.enabled
            || !ignoredOneWay.gameObject.activeInHierarchy || col.bounds.max.y < ignoredOneWay.bounds.min.y))
            ignoredOneWay = null;
        // [경사] 레일 드롭 띠 만료(평지에서는 늘 0이라 시간을 읽지 않는다).
        if (dropBandUntil > 0f && Time.time >= dropBandUntil) dropBandUntil = 0f;
        CalculateRaySpacing();
        // 지난 이동에서 서 있던 바닥(움직이는 발판에서 뛰어오른 틱을 알기 위해 지우기 전에 둔다).
        Collider2D previousGround = groundCollider;
        groundCollider = null;

        RaycastCollisionInfo2D collisionInfo = new();
        collisionInfo.Reset();

        Vector2 move = desiredMove;

        // [경사] 이번 이동의 경사 상태. 경사 미지원·구속 중이면 slopes가 false라 아래 새 분기를 모두 건너뛴다.
        bool slopes = RailsVisible;
        Collider2D lastRail = railGround;
        bool lastHold = railHold;
        wasOnSolidSlope = onSolidSlope; slopePrevGround = previousGround; slopePrevNormal = groundNormal;
        if (lastRail != null) railGrace = RailOverlapGraceTicks; else if (railGrace > 0) railGrace--;
        railGround = null; railHold = false; onSolidSlope = false;
        groundNormal = Vector2.up; groundSlopeAngle = 0f; groundNormalNow = Vector2.zero;
        climbing = descending = railStepped = sawCenterSurface = false; climbCollider = null; cornerRail = default;
        slopePass = cornerRays = slopes;
        slopeAirborne = previousGround == null;
        solidSlopeScene = slopes && (SolidSlopeCount > 0 || wasOnSolidSlope);

        // [경사] 레일 걷기: 레일 위였거나, 땅(운반 발판 제외)에서 움직이고 장면에 레일이 있을 때만. 점프(위로 이동) 중에는 하지 않는다.
        if (slopes && desiredMove.y <= 0f && (lastRail != null
            || (previousGround != null && move.x != 0f && CenterSurfaceCount > 0 && !OnCarrier(previousGround))))
            railStepped = TryRailStep(ref move, ref collisionInfo, lastRail, lastHold);
        // [경사] 고체 내리막 붙기: 고체 경사 위였거나, 땅에서 움직이고 장면에 고체 경사가 있을 때만.
        if (slopes && !railStepped && desiredMove.y <= 0f && move.x != 0f && (wasOnSolidSlope || (previousGround != null && SolidSlopeCount > 0)))
            DescendSolidSlope(ref move, ref collisionInfo);

        float stepX = move.x;
        if (move.x != 0)
            HorizontalCollisions(ref move, ref collisionInfo);
        // [경사] 레일 걷기 중 벽에 막혀 덜 간 만큼 덜 오른다.
        if (railStepped && move.x != stepX) move.y -= StepSlope() * (stepX - move.x);

        float fallY = move.y;
        if (move.y != 0)
            VerticalCollisions(ref move, ref collisionInfo);
        else if (!railStepped)   // [경사] 레일 걷기가 접지를 정했으면 모서리 접지 확인은 하지 않는다
            collisionInfo.down = HasGroundSupport(move.x);

        // [경사] 공중에서 레일에 내려앉기(모서리 광선이 레일을 지나쳤거나, 공중(레일에서 막 뛴 틱 포함)이고 장면에 레일이 있을 때만). 운반 발판 위에서는 하지 않는다.
        // 떨어질 때와, 오르는 양이 이번 가로 이동으로 최대 경사 레일이 오를 높이보다 작을 때(오르막 레일 위 진행 방향 점프에서 레일 선이 발을 따라잡는 틱) 본다.
        // 세로 이동이 0인 공중 대시는 보지 않는다(공중 대시는 레일을 수평으로 지나간다 - 사양 R11 결정).
        if (slopes && !railStepped && (fallY < 0f || (fallY > 0f && fallY < Mathf.Abs(move.x) * maxSlopeTan))
            && (sawCenterSurface || (CenterSurfaceCount > 0 && (previousGround == null || (lastRail != null && desiredMove.y > 0f))))
            && !OnCarrier(previousGround))
            TryLandOnRail(ref move, ref collisionInfo, fallY);
        if (slopes) FinishSlopeState();
        // [경사] 운반·이륙 계산은 기존 방식 그대로(경사 처리 없음). cornerRays는 켜 둔 채라 운반 광선도 레일을 보지 않는다.
        slopePass = false;

        // 공중에서 움직이는 발판으로 내려앉기: 발판은 이번 틱 끝(순서 100)에 PendingDelta만큼 움직이므로 발판 기준 상대 이동으로 다시 본다
        // (올라오는 승강기로 떨어지거나, 올라가는 승강기에서 뛰었다가 내려앉을 때 발판을 뚫지 않게). 막 뛰어오른 그 발판은 이번 틱에 보지 않는다.
        if (SupportsMovingPlatforms && !confined && groundCollider == null)
            TryLandOnMovingPlatform(ref move, ref collisionInfo, desiredMove.y > 0f ? previousGround : null);

        if (confined)
        {
            ApplyConfinement(ref move, ref collisionInfo);
            if (confinementCarry != Vector2.zero)
            {
                // 영역이 서 있는 것처럼 구속을 적용한 뒤 영역과 몸통을 함께 옮긴다.
                confinement.position += confinementCarry;
                move += confinementCarry;
                confinementCarry = Vector2.zero;
            }
        }
        // 움직이는 발판 위에 섰으면 발판이 이번 틱에 움직일 양을 더한다. 구속 중에는 구속이 우선이라 운반하지 않는다.
        else if (SupportsMovingPlatforms && groundCollider != null)
            ApplyPlatformCarry(ref move, ref collisionInfo);
        // 움직이는 발판에서 위로 뛰어오른 틱: 발판이 이번 틱에 오를 양을 함께 더하고, 발판의 위쪽 속도를 캐릭터가 이어받게 알린다.
        // 이어받지 않으면 점프 속도보다 빨리 오르는 승강기에 곧바로 다시 붙잡혀 내릴 수 없다. 내려가는 발판의 속도는 이어받지 않는다.
        else if (SupportsMovingPlatforms && previousGround != null && desiredMove.y > 0f && groundCollider == null
                 && MovingPlatform.IsSurface(previousGround) && MovingPlatform.TryGet(previousGround, out var leftPlatform)
                 && leftPlatform.Velocity.y > 0f)
        {
            move += TakeoffCarry(previousGround, new Vector2(0f, Mathf.Max(0f, leftPlatform.PendingDelta.y)), move);
            takeoffVelocity = leftPlatform.Velocity;
            hasTakeoff = true;
        }

        cornerRays = false;
        if (slopes) PublishSlope(ref collisionInfo, move);
        return new RaycastMoveResult2D
        {
            move = move,
            info = collisionInfo
        };
    }

    // 지형 충돌을 처리한 이동량을 구속 영역 안으로 다시 줄인다. 막힌 면은 실제 벽·바닥·천장과 같은 충돌 정보로 알린다.
    private void ApplyConfinement(ref Vector2 move, ref RaycastCollisionInfo2D info)
    {
        Vector2 center = (Vector2)transform.position + confinedBodyOffset;
        Vector2 min = center - confinedBodySize * 0.5f;
        Vector2 max = center + confinedBodySize * 0.5f;

        // 영역이 몸통보다 좁은 축은 가운데에 맞춘다.
        float left = confinement.xMin - min.x;
        float right = confinement.xMax - max.x;
        if (left > right) left = right = (left + right) * 0.5f;

        if (move.x < left) { move.x = left; info.left = true; }
        else if (move.x > right) { move.x = right; info.right = true; }

        float down = confinement.yMin - min.y;
        float up = confinement.yMax - max.y;
        if (down > up) down = up = (down + up) * 0.5f;

        if (move.y < down) { move.y = down; info.down = true; }
        else if (move.y > up) { move.y = up; info.up = true; }
        // 구속 바닥에 닿아 서 있으면 실제 바닥처럼 접지로 본다(공중에서 갇혀도 그 자리에 선다).
        else if (move.y <= 0f && move.y - down <= skinWidth + 0.001f) info.down = true;
    }

    // 운반 이동: 서 있는 움직이는 발판(MovingPlatform)이 이번 물리 틱에 움직일 양(PendingDelta)을 자기 이동 뒤에 더한다.
    // 발판은 계획(순서 -100) → 캐릭터 이동(순서 0) → 적용(순서 100)으로 움직이므로 여기서 보는 발판 Collider는 늘 틱 시작 자리다.
    // 운반 양도 일반 이동과 같은 광선으로 벽·천장·아래 지형에 막히는지 본다(운반하는 발판 자신은 제외).
    // 천장에 막히면 덜 올라가고 발판은 계속 올라가므로 몸은 발판 아래로 빠진다(위에서만 서는 발판이라 끼지 않는다).
    // 몸 바로 아래(skin 두 배 안)에 이동 충돌 레이어의 고체가 있는지(통과 발판·움직이는 발판 제외).
    private bool HasSolidSupportBelow()
    {
        CalculateRaySpacing();
        for (int i = 0; i < verticalRayCount; i++)
        {
            Vector2 origin = new Vector2(bounds.min.x + verticalRaySpacing * i, bounds.min.y);
            if (RaycastMovement(origin, Vector2.down, skinWidth * 2f + .02f, false)) return true;
        }
        return false;
    }

    // 발판이 한 물리 틱에 움직일 수 있는 양의 여유(승강기 최고 14칸/초 × 0.01초 = 0.14보다 넉넉히).
    private const float MovingPlatformReach = .3f;

    // 공중일 때 아래의 움직이는 발판을 발판 기준 상대 이동으로 본다. 이번 틱에 몸 바닥이 발판 윗면(이동 뒤)보다 내려가게 되면 그 윗면에 세운다:
    // 자기 이동은 지금 간격만큼(move.y = -간격), 발판 이동은 뒤이은 운반(ApplyPlatformCarry)이 더한다.
    private void TryLandOnMovingPlatform(ref Vector2 move, ref RaycastCollisionInfo2D info, Collider2D skip)
    {
        int movingBit = MovingLayer;
        if (movingBit == 0 || col == null) return;
        float reach = Mathf.Max(0f, -move.y) + skinWidth + MovingPlatformReach;
        var filter = new ContactFilter2D();
        filter.SetLayerMask(movingBit); filter.useTriggers = Physics2D.queriesHitTriggers;
        float bodyBottom = col.bounds.min.y;
        for (int i = 0; i < verticalRayCount; i++)
        {
            Vector2 origin = new Vector2(bounds.min.x + verticalRaySpacing * i + move.x, bounds.min.y);
            movementHits.Clear();
            Physics2D.Raycast(origin, Vector2.down, filter, movementHits, reach);
            foreach (var hit in movementHits)
            {
                var surface = hit.collider;
                if (surface == null || surface == skip || surface == ignoredOneWay || !MovingPlatform.IsSurface(surface)) continue;
                if (!MovingPlatform.TryGet(surface, out var platform)) continue;
                // 몸 바닥이 이미 발판 윗면 아래면(지나침) 통과 발판 규칙대로 건너뛴다.
                if (bodyBottom < surface.bounds.max.y - skinWidth * 2f) continue;
                float gap = Mathf.Max(0f, hit.distance - skinWidth);
                float relative = move.y - platform.PendingDelta.y;
                if (relative >= 0f || -relative < gap) continue;
                move.y = -gap;
                info.down = true;
                groundCollider = surface;
                return;
            }
        }
    }

    /// <summary>움직이는 발판에서 뛰어오른 순간 이어받을 발판 속도를 한 번 꺼낸다(없으면 false). CharacterController2D가 이동 직후 부른다.</summary>
    public bool TryConsumeTakeoffVelocity(out Vector2 velocity)
    {
        velocity = takeoffVelocity;
        bool had = hasTakeoff;
        hasTakeoff = false;
        takeoffVelocity = Vector2.zero;
        return had;
    }

    // 뛰어오른 틱의 추가 이동(발판이 이번 틱에 오를 양). 천장에 막히는지 본다(떠난 발판 자신은 제외).
    private Vector2 TakeoffCarry(Collider2D carrier, Vector2 carry, Vector2 move)
    {
        if (carry == Vector2.zero) return carry;
        Bounds start = bounds;
        bounds.center += (Vector3)move;
        var carryInfo = new RaycastCollisionInfo2D();
        ignoredCarrier = carrier;
        try { VerticalCollisions(ref carry, ref carryInfo); }
        finally
        {
            ignoredCarrier = null;
            bounds = start;
        }
        return carry;
    }

    private void ApplyPlatformCarry(ref Vector2 move, ref RaycastCollisionInfo2D info)
    {
        Collider2D carrier = groundCollider;
        if (!MovingPlatform.IsSurface(carrier) || !MovingPlatform.TryGet(carrier, out var platform)) return;
        Vector2 carry = platform.PendingDelta;
        if (carry == Vector2.zero) return;
        Bounds start = bounds;
        // 자기 이동을 마친 몸 자리에서 광선을 쏜다.
        bounds.center += (Vector3)move;
        var carryInfo = new RaycastCollisionInfo2D();
        ignoredCarrier = carrier;
        try
        {
            if (carry.x != 0) HorizontalCollisions(ref carry, ref carryInfo);
            if (carry.y != 0) VerticalCollisions(ref carry, ref carryInfo);
        }
        finally
        {
            ignoredCarrier = null;
            bounds = start;
        }
        move += carry;
        // 운반되는 동안에도 발판 위에 선 것이다. 내려가다 아래 지형에 닿았으면 VerticalCollisions가 그 지형을 새 바닥으로 바꿔 둔다.
        info.down = true;
    }

    private bool HasGroundSupport(float horizontalMove)
    {
        // 수평 대시나 정지 중에도 이동 후 발밑을 확인해 실제 발판 이탈만 알린다.
        // 위치는 보정하지 않고 기존 바닥 충돌과 같은 레이 간격·레이어를 사용한다.
        float distance = skinWidth + 0.001f;
        for (int i = 0; i < verticalRayCount; i++)
        {
            Vector2 origin = new Vector2(bounds.min.x + verticalRaySpacing * i + horizontalMove, bounds.min.y);
            var hit = RaycastMovement(origin, Vector2.down, distance, true);
            if (hit.collider != null) { groundCollider = hit.collider; return true; }
        }
        return false;
    }

    private void HorizontalCollisions(ref Vector2 move, ref RaycastCollisionInfo2D info)
    {
        float direction = Mathf.Sign(move.x);
        float distance = Mathf.Abs(move.x) + skinWidth;
        bool slopeAhead = false;   // [경사] 맨 아래 광선이 걸을 수 있는 고체 경사를 만났다

        for (int i = 0; i < horizontalRayCount; i++)
        {
            Vector2 rayOrigin = (direction == 1)
                ? new Vector2(bounds.max.x, bounds.min.y)
                : new Vector2(bounds.min.x, bounds.min.y);

            rayOrigin += Vector2.up * (horizontalRaySpacing * i);

            RaycastHit2D hit = RaycastMovement(rayOrigin, Vector2.right * direction, distance, false);

            if (!hit) continue;

            // [경사] 경사 처리 중에만 벽이 아닌 맞음(레일이 덮은 턱·겹침·오르는 비탈)을 거른다. 축 정렬 지형에서는 늘 거짓이다.
            if (slopePass && IsSlopePassThrough(ref move, ref info, hit, i, ref slopeAhead)) continue;

            move.x = (hit.distance - skinWidth) * direction;
            //distance = hit.distance;

            if (direction == -1) info.left = true;
            else info.right = true;
            // [경사] 오르다 벽(경사 꼭대기의 벽): 줄어든 가로 거리에 맞춰 오를 높이도 줄인다.
            if (slopePass && climbing) move.y = climbTan * Mathf.Max(0f, Mathf.Abs(move.x) - climbStart);

            break;
        }
    }

    private void VerticalCollisions(ref Vector2 move, ref RaycastCollisionInfo2D info)
    {
        float direction = Mathf.Sign(move.y);
        float distance = Mathf.Abs(move.y) + skinWidth;
        // [경사] 경사 상황이면 맨 처음 맞은 광선 대신 가장 가까운 맞음을 고른다. 레일 걷기 뒤 아래 검사는 고체만 본다(레일 높이는 이미 정했다).
        bool nearest = slopePass && (climbing || descending || wasOnSolidSlope || (slopeAirborne && SolidSlopeCount > 0));
        bool allowOneWay = direction < 0f && !(slopePass && railStepped);
        bool railLine = slopePass && railStepped && railGround != null && direction < 0f;
        bool solidScene = slopePass && solidSlopeScene && direction < 0f;
        float wantedY = move.y, best = float.PositiveInfinity;
        if (solidScene)
        {
            if (slopeRayHits == null || slopeRayHits.Length < verticalRayCount) slopeRayHits = new RaycastHit2D[verticalRayCount];   // 한 번만
            System.Array.Clear(slopeRayHits, 0, slopeRayHits.Length);
        }

        for (int i = 0; i < verticalRayCount; i++)
        {
            Vector2 rayOrigin = (direction == 1)
                ? new Vector2(bounds.min.x, bounds.max.y)
                : new Vector2(bounds.min.x, bounds.min.y);

            rayOrigin += Vector2.right * (verticalRaySpacing * i + move.x);

            RaycastHit2D hit = RaycastMovement(rayOrigin, Vector2.up * direction, distance, allowOneWay, float.NaN, move.x);

            if (!hit) continue;

            // [경사] 레일 걷기 중에는 레일 선보다 낮은 고체(레일이 덮은 턱·바닥)를 받침으로 보지 않는다.
            if (railLine && hit.point.y <= RailLineY(hit.point.x) + skinWidth * 2f) continue;
            if (solidScene && (nearest || IsSlopeNormal(hit.normal))) slopeRayHits[i] = hit;   // [경사] 능선 보정용 기록
            if (nearest && hit.distance >= best) continue;

            move.y = (hit.distance - skinWidth) * direction;

            if (direction == 1) info.up = true;
            else { info.down = true; groundCollider = hit.collider; }

            // [경사] 맨 처음 맞은 면이 경사면이면 남은 광선도 마저 보고 가장 가까운 맞음을 고른다(평지 면이면 여기서 끝 - 기존과 같다).
            if (slopePass && (nearest || IsSlopeNormal(hit.normal)))
            {
                nearest = true;
                best = hit.distance;
                if (direction < 0f) groundNormalNow = hit.normal;
                continue;
            }

            break;
        }

        if (!slopePass) return;
        if (direction < 0f)
        {
            // [경사] 고체 능선 꼭짓점이 광선 사이에 있으면 그 꼭짓점에 받친다.
            if (info.down && solidScene && nearest) RaiseOverSolidApex(ref move);
            // [경사] 땅을 걷던 몸 아래의 꼭짓점이 광선 사이에 있어 이번 낙하 거리 안의 광선이 아무것도 맞히지 못했으면 더 길게 보고 꼭짓점에 받친다.
            // 레일 걷기가 레일 끝에서 가운데 아래 고체 바닥을 고른 틱(railGround 없음)도 같다: 그 바닥이 몸 아래 꼭대기(레일 끝에 붙은 오르막 꼭대기 등)보다
            // 낮으면 이미 접지라도 꼭대기 모서리에 박히므로 더 길게 보고 꼭대기까지 올린다(올리기만 한다).
            else if (solidScene && slopePrevGround != null && (railStepped ? railGround == null : !info.down)) ProbeSolidApex(ref move, ref info);
            // [경사] 걸을 수 없는 고체 경사에 막힌 낙하는 면을 따라 미끄러진다(접지 아님).
            if (info.down && !railStepped && IsSlopeNormal(groundNormalNow) && groundNormalNow.y < minWalkNormalY && !OneWayPlatform.IsSurface(groundCollider))
                SlideSteepSolid(ref move, ref info, wantedY);
            return;
        }
        // [경사] 오르는 중(고체 경사·레일) 천장에 막히면 가로 이동을 남은 높이에 맞추고 옆 막힘으로 알린다(순찰 AI가 돌아선다).
        if (info.up)
        {
            bool railRising = railStepped && railGround != null && !railHold && railSlope * Mathf.Sign(move.x) > 1e-4f;
            if (climbing || railRising)
            {
                float tan = climbing ? climbTan : Mathf.Abs(railSlope);
                float start = climbing ? climbStart : 0f;
                // 레일: 이동 시작 때 발이 레일 선보다 낮았으면(천장에 밀려 내려간 몸) 그 높이는 제자리에서 먼저 되찾는다(가로로 가며 레일 선 아래로 파고들지 않는다).
                float under = climbing ? 0f : Mathf.Max(0f, RailLineY(bounds.center.x) - (bounds.min.y - skinWidth));
                if (tan > 1e-4f)
                {
                    float allowed = Mathf.Max(0f, move.y - under) / tan + start;
                    if (allowed < Mathf.Abs(move.x))
                    {
                        if (move.x > 0f) info.right = true; else info.left = true;
                        move.x = allowed * Mathf.Sign(move.x);
                    }
                }
            }
        }
        // [경사] 오르는 중 앞에 기울기가 다른 면(더 가파른 비탈·벽)이 오면 그 면 앞에서 멈춘다(Lague 새 경사 확인).
        else if (climbing)
        {
            float dirX = Mathf.Sign(move.x);
            Vector2 origin = (dirX < 0f ? new Vector2(bounds.min.x, bounds.min.y) : new Vector2(bounds.max.x, bounds.min.y)) + Vector2.up * move.y;
            CountSlopeQuery();
            RaycastHit2D hit = RaycastMovement(origin, Vector2.right * dirX, Mathf.Abs(move.x) + skinWidth, false);
            if (hit && hit.distance > 0f && Vector2.Angle(hit.normal, climbNormal) > .5f) move.x = (hit.distance - skinWidth) * dirX;
            // [경사] 오르막 꼭대기(능선·평지·덜 가파른 비탈로 바뀌는 곳)를 지나친 만큼은 오르지 않는다.
            SettleClimbOnCrest(ref move);
        }
    }

    // ───── [경사] 경사·레일 전용 단계(평지에서는 호출되지 않는다) ─────

    // 가로 광선 맞음 중 벽이 아닌 것을 거른다. true면 이 광선을 건너뛴다.
    private bool IsSlopePassThrough(ref Vector2 move, ref RaycastCollisionInfo2D info, in RaycastHit2D hit, int index, ref bool slopeAhead)
    {
        // 기운 레일을 걷는 중에는 레일 선보다 낮은 고체(레일이 덮은 턱·바닥)를 막힘으로 보지 않는다(몸 아래 모서리가 레일 선 아래로 내려가는 만큼).
        // 평평한 레일(끝 받침 포함)에서는 몸 바닥이 레일 선과 같아 가로 광선에 맞은 낮은 턱도 벽이다(일반 바닥과 같다).
        if (railStepped && railGround != null && !railHold && (railSlope > 1e-4f || railSlope < -1e-4f)
            && hit.point.y <= RailLineY(hit.point.x) + skinWidth * 2f) return true;
        // 레일을 막 떠난 몸이 위 규칙 때문에 이미 겹쳐 있던 고체(마지막 레일 선 아래의 거리 0 맞음)는 벽이 아니다. 레일 선보다 높은 곳의 겹침(얇은 벽 등)은 벽이다.
        if (railGrace > 0 && hit.distance <= 0f && hit.point.y <= RailLineY(hit.point.x) + skinWidth * 2f) return true;
        if (railStepped) return false;
        // 서 있던·오르는 고체 경사 표면에 살짝 파묻힌 시작점(같은 받침 충돌체)은 벽이 아니다(아래 세로 검사가 들어 올린다).
        if (hit.distance <= 0f && ((wasOnSolidSlope && hit.collider == slopePrevGround) || (climbing && hit.collider == climbCollider))) return true;
        // 걸을 수 있는 고체 경사: 맨 아래 광선이 오르기를 시작하고, 위 광선이 같은 비탈을 다시 맞으면 벽이 아니다.
        if (hit.normal.y >= minWalkNormalY && IsSlopeNormal(hit.normal))
        {
            if (index == 0) { slopeAhead = true; ClimbSolidSlope(ref move, ref info, hit); return true; }
            if (slopeAhead) return true;
        }
        return false;
    }

    // 레일 걷기 결과 바닥의 기울기 dy/dx(끝 받침·평지면 0).
    private float StepSlope() => railHold || groundNormalNow.y <= 1e-4f ? 0f : -groundNormalNow.x / groundNormalNow.y;

    // 아래 검사가 바닥을 다른 것(고체)으로 바꿨으면 레일 상태를 끝내고, 고체 경사 위인지 기록한다.
    private void FinishSlopeState()
    {
        if (railGround != null && groundCollider != railGround) { railGround = null; railHold = false; }
        onSolidSlope = railGround == null && groundCollider != null && IsSlopeNormal(groundNormalNow);
    }

    // 레일·경사 위면 충돌 정보와 공개 값을 채운다. 평지·공중이면 아무것도 쓰지 않는다.
    private void PublishSlope(ref RaycastCollisionInfo2D info, Vector2 move)
    {
        if (info.slidingSteep) { groundNormal = info.groundNormal; groundSlopeAngle = info.slopeAngle; return; }
        if (!info.down || (railGround == null && !onSolidSlope)) return;
        info.onRail = railGround != null;
        info.groundNormal = groundNormalNow == Vector2.zero ? Vector2.up : groundNormalNow;
        info.onSlope = IsSlopeNormal(info.groundNormal);
        info.slopeAngle = info.onSlope ? Vector2.Angle(Vector2.up, info.groundNormal) : 0f;
        info.climbingSlope = info.onSlope && move.y > 1e-5f;
        info.descendingSlope = info.onSlope && move.y < -1e-5f;
        groundNormal = info.groundNormal;
        groundSlopeAngle = info.slopeAngle;
    }

    // 레일 걷기(가운데 발 지지): 몸 가운데(이동 뒤 x) 아래의 레일 높이에 발을 맞춘다. 정했으면 true(move.y·바닥·접지를 이미 정했다).
    // 광선 1개: 발 + reach 높이에서 아래로 2·reach. reach = |dx|·tan(최대 경사) + 2·skin(걸을 수 있는 기울기면 한 틱 안에 늘 닿는다).
    // 고르는 순서: 타던 레일(같은 레일의 다른 조각 포함) → 기울기를 이어 간 높이에 가장 가까운 다른 레일(동률이면 높은 쪽) → 레일 끝에 이어진 일반 바닥.
    // 레일보다 높은 일반 바닥이 있으면 그 바닥이 이긴다. 가운데가 레일 끝을 지났으면 아래 모서리 받침(TryHoldRailEnd)을 본다.
    private bool TryRailStep(ref Vector2 move, ref RaycastCollisionInfo2D info, Collider2D lastRail, bool lastHold)
    {
        CountSlope(1);
        Bounds body = col.bounds;
        float feet = body.min.y, tol = skinWidth * 2f;
        float x = body.center.x + move.x;
        float reach = Mathf.Abs(move.x) * maxSlopeTan + tol;
        float expected = feet + (lastRail != null && !lastHold ? railSlope * move.x : 0f);   // 지금 기울기를 이어 갔을 때 발 높이
        var filter = new ContactFilter2D();
        filter.SetLayerMask((collisionLayer.value | OneWayLayer) & ~MovingLayer); filter.useTriggers = Physics2D.queriesHitTriggers;
        movementHits.Clear();
        Physics2D.Raycast(new Vector2(x, feet + reach), Vector2.down, filter, movementHits, reach * 2f);
        RaycastHit2D same = default, other = default, floor = default;
        float sameScore = float.PositiveInfinity, otherScore = float.PositiveInfinity;
        foreach (var hit in movementHits)
        {
            var c = hit.collider;
            if (c == null || c == col || c == ignoredOneWay || hit.normal.y < minWalkNormalY) continue;   // 아래 면·가파른 면·벽
            if (OneWayPlatform.IsSurface(c))
            {
                if (!SupportsOneWayPlatforms) continue;
                if (IsCenterHit(hit))
                {
                    if (IsDropBanded(hit)) continue;
                    float score = Mathf.Abs(hit.point.y - expected);
                    if (SameRail(c, lastRail)) { if (score < sameScore) { same = hit; sameScore = score; } }
                    else if (score < otherScore - 1e-4f || (score <= otherScore + 1e-4f && hit.point.y > other.point.y)) { other = hit; otherScore = score; }
                    continue;
                }
                if (feet < c.bounds.max.y - tol) continue;                          // 일반 통과 발판은 기존 규칙
            }
            else if ((collisionLayer.value & (1 << c.gameObject.layer)) == 0) continue;
            if (hit.distance <= 0f) continue;                                       // 시작부터 고체 속
            // 발보다 높은 평평한 면은 턱이다(자동으로 올라서지 않는다). 단 타던 레일의 기울기를 이어 간 높이(+ 여유) 안의 면은
            // 레일 끝이 이어지는 턱 윗면이라 바닥으로 받는다(이음에서 한 틱 걸렸다가 튀어 오르지 않게).
            if (hit.point.y > feet + tol && !IsSlopeNormal(hit.normal) && !(lastRail != null && !lastHold && hit.point.y <= expected + tol)) continue;
            if (floor.collider == null || hit.point.y > floor.point.y) floor = hit; // 일반 바닥은 가장 높은 것
        }
        movementHits.Clear();

        RaycastHit2D pick = same;                       // 1) 같은 레일(교차·갈림길에서도 타던 레일을 이어 간다)
        if (pick.collider == null && other.collider != null)
        {
            float y = other.point.y, side = Mathf.Sign(move.x);
            bool slope = IsSlopeNormal(other.normal);
            bool rises = slope && -Mathf.Sign(other.normal.x) == side;    // 진행 방향으로 오른다
            bool falls = slope && Mathf.Sign(other.normal.x) == side;     // 진행 방향으로 내려간다
            if (lastRail != null                                            // 2) 레일 → 다른 레일(합류·이어진 끝)
                || (y >= feet - tol && rises)                               // (a) 발 높이(± 여유) 이상에서 오르는 레일 입구(바닥에 맞닿은 입구도 바로 탄다)
                || (Mathf.Abs(y - feet) <= tol && floor.collider == null)   // (b) 발 높이, 가운데 아래에 일반 바닥 없음
                || (y < feet - tol && falls && floor.collider == null))     // (c) 발보다 낮고 내려가는 레일(내리막 출입 붙기)
                pick = other;
        }
        if (pick.collider != null && floor.collider != null && floor.point.y > pick.point.y + skinWidth)
            pick = lastRail != null ? floor : default;                      // 레일보다 높은 일반 바닥이 이긴다
        if (pick.collider == null)
        {
            if (lastRail != null && floor.collider == null && TryHoldRailEnd(ref move, ref info, lastRail)) return true;   // 끝 모서리 받침
            if (lastRail == null || floor.collider == null) return false;   // 레일 밖이면 기존 흐름, 레일 끝·허공이면 떨어진다
            pick = floor;                                                    // 레일 끝이 일반 바닥에 이어진다
        }
        move.y = pick.point.y - feet;
        info.down = true;
        groundCollider = pick.collider;
        groundNormalNow = pick.normal;
        if (OneWayPlatform.IsSurface(pick.collider) && IsCenterHit(pick))
        {
            railGround = pick.collider;
            railSlope = -pick.normal.x / pick.normal.y;
            railPick = pick.point;
        }
        return true;
    }

    // 끝 모서리 받침: 가운데가 레일 끝을 지났어도 아래 모서리(앞·뒤)가 같은 레일 위면 지금 높이에 그대로 선다(일반 발판 모서리와 같은 손맛).
    // 광선 2개: 모서리 x(이동 뒤)에서 발 + 2skin부터 반폭·tan(최대) + 4skin 아래까지. 같은 레일·걸을 수 있는 면·발보다 높지 않은 맞음 중
    // 그 면의 접선을 몸 가운데까지 늘인 높이가 발보다 낮지 않은 것(오르막 끝·평평한 끝)만 받는다(CornerSupports). 가파른 구간 뒤의 더 낮은 조각에 떠서 받치지 않는다.
    private bool TryHoldRailEnd(ref Vector2 move, ref RaycastCollisionInfo2D info, Collider2D lastRail)
    {
        if (!SupportsOneWayPlatforms) return false;
        CountSlope(2);
        Bounds body = col.bounds;
        float feet = body.min.y, tol = skinWidth * 2f, length = body.extents.x * maxSlopeTan + tol * 2f;
        var filter = new ContactFilter2D();
        filter.SetLayerMask(OneWayLayer); filter.useTriggers = Physics2D.queriesHitTriggers;
        RaycastHit2D best = default;
        for (int side = 0; side < 2; side++)
        {
            float x = (side == 0 ? body.min.x : body.max.x) + move.x;
            movementHits.Clear();
            Physics2D.Raycast(new Vector2(x, feet + tol), Vector2.down, filter, movementHits, length);
            foreach (var hit in movementHits)
                if (SameRail(hit.collider, lastRail) && hit.normal.y >= minWalkNormalY && !IsDropBanded(hit) && hit.distance > 0f
                    && CornerSupports(hit, body.center.x + move.x, feet)
                    && (best.collider == null || hit.point.y > best.point.y)) best = hit;
        }
        movementHits.Clear();
        if (best.collider == null) return false;
        move.y = 0f;
        info.down = true;
        groundCollider = best.collider;
        groundNormalNow = Vector2.up;
        railGround = best.collider; railSlope = 0f; railHold = true;
        railPick = new Vector2(body.center.x + move.x, feet);
        return true;
    }

    // 공중에서 레일에 내려앉기. 몸 가운데(이동 뒤 x) 아래 광선 1개: 원점을 |dx|·tan(최대) + 2skin만큼 올려 도착 x의 레일이 지금 발보다 높아도 찾고,
    // 레일 점 규칙(run)으로 아래에서 올라온 몸은 거른다. 가운데 아래가 허공이면 모서리 세로 광선이 찾은 레일 끝에 선다(끝 모서리 받침).
    // 광선은 이번 낙하보다 반폭·tan(최대)만큼 더 길게 쏜다: 가운데 아래에 같은 레일이 이어지면 모서리가 먼저 닿은 경사일 뿐이라 끝 받침을 하지 않는다.
    // 오르는 중(fallY > 0)에는 이동 뒤 발이 그 레일 선보다 낮아질 때(레일이 발을 따라잡을 때)만 내려앉는다.
    // 끝 모서리 착지는 끝 받침과 같은 높이 규칙(CornerSupports)을 따르고, 드롭 띠가 켜져 있거나 같은 레일이 몸 가운데에서 착지 높이보다 위를 지나면
    // (몸이 레일 선 아래에 있고 모서리만 레일에 걸쳤다) 하지 않는다.
    private void TryLandOnRail(ref Vector2 move, ref RaycastCollisionInfo2D info, float fallY)
    {
        CountSlope(1);
        Bounds body = col.bounds;
        float feet = body.min.y, tol = skinWidth * 2f;
        float lift = Mathf.Abs(move.x) * maxSlopeTan + tol;
        float limit = lift + Mathf.Max(0f, -fallY) + skinWidth;
        float beyond = body.extents.x * maxSlopeTan + tol;
        float centerX = body.center.x + move.x;
        cornerRays = false;
        var hit = RaycastMovement(new Vector2(centerX, feet + lift), Vector2.down, limit + beyond, true, feet, move.x);
        cornerRays = true;
        bool center = hit.collider != null && OneWayPlatform.IsSurface(hit.collider) && IsCenterHit(hit);
        RaycastHit2D land;
        if (center && hit.distance <= limit) land = hit;
        else if (cornerRail.collider != null && !(center && SameRail(hit.collider, cornerRail.collider)) && dropBandUntil <= 0f
                 && CornerSupports(cornerRail, centerX, cornerRail.point.y)
                 && !RailPassesAbove(cornerRail.collider, centerX, cornerRail.point.y + tol, feet + body.size.y))
        { land = cornerRail; center = false; }
        else return;
        float need = land.point.y - feet;
        if (fallY > 0f && need <= move.y) return;                             // 오르는 중: 이동 뒤에도 발이 레일 선 위다
        if (info.down && feet + move.y >= land.point.y - 1e-5f) return;       // 모서리 광선이 찾은 고체 바닥이 같거나 높다(바닥 우선)
        if (need > 0f)
        {
            CountSlopeQuery();
            if (BodyOverlapsTerrain(new Vector2(move.x, need))) return;       // 위로 올라앉는 착지가 천장·고체와 겹치면 하지 않는다(동기화 없음)
        }
        move.y = need;
        info.down = true;
        groundCollider = land.collider;
        groundNormalNow = center ? land.normal : Vector2.up;
        railGround = land.collider; railHold = !center;
        railSlope = center ? -land.normal.x / land.normal.y : 0f;
        railPick = center ? land.point : new Vector2(centerX, land.point.y);
    }

    // [경사] 끝 모서리 받침 높이 규칙: 모서리 광선이 맞은 면의 접선을 몸 가운데 x까지 늘인 높이가 받칠 높이 y보다 2skin 넘게 낮지 않아야 한다.
    // 오르막 끝·평평한 끝은 받치고, 내리막 끝·가파른 구간 뒤의 더 낮은 조각은 받치지 않는다(떠서 걷지 않고 S6 규칙대로 떨어진다).
    private bool CornerSupports(in RaycastHit2D hit, float centerX, float y)
    {
        Vector2 n = hit.normal;
        return n.y > 1e-4f && hit.point.y - n.x / n.y * (centerX - hit.point.x) >= y - skinWidth * 2f;
    }

    // [경사] 같은 레일 조각이 x에서 높이 [low, high] 안을 지나는지(윗면 맞음만). 몸 가운데 위로 그 조각이 지나면 몸은 레일 선 아래에 있다.
    // 같은 레일의 다른 조각(S자·고리의 위 조각)은 보지 않는다.
    private bool RailPassesAbove(Collider2D piece, float x, float low, float high)
    {
        if (high <= low) return false;
        CountSlopeQuery();
        var filter = new ContactFilter2D();
        filter.SetLayerMask(OneWayLayer); filter.useTriggers = Physics2D.queriesHitTriggers;
        movementHits.Clear();
        Physics2D.Raycast(new Vector2(x, high), Vector2.down, filter, movementHits, high - low);
        bool above = false;
        foreach (var hit in movementHits)
            if (hit.normal.y > 0f && hit.collider == piece) { above = true; break; }
        movementHits.Clear();
        return above;
    }

    // 고체 오르막: 비탈 시작까지 간 뒤 남은 가로 거리 × tan만큼 오른다. 점프로 더 빨리 오르는 중이면 오르기를 적용하지 않는다.
    private void ClimbSolidSlope(ref Vector2 move, ref RaycastCollisionInfo2D info, in RaycastHit2D hit)
    {
        CountSlope(0);
        float tan = Mathf.Abs(hit.normal.x / hit.normal.y);
        // 비탈 시작까지 갈 거리. 오른 뒤 앞 광선 자리의 면이 발보다 skin·(1 - tan)(45° 이상이면 0)만큼 높게 놓인다(평지에서 비탈로 들어설 때와 같은 자리).
        // 몸이 그보다 깊이 들어가 있으면(먼 좌표에서 위치 float 반올림이 틱마다 쌓인 것) 음수가 되어 그만큼 더 올라 같은 자리로 되돌린다.
        // 0으로 자르면 오르는 동안 오차가 아래로만 쌓여, 앞 아래 모서리가 skin보다 깊어지는 틱에 가로 맨 아래 광선이 비탈 속에서 시작해
        // 오르기를 놓치고(거리 0 맞음은 벽이 아님) 몸이 비탈에 박혔다가 뒤로 밀려난다.
        float toStart = hit.distance - skinWidth * Mathf.Min(1f, 1f / tan);
        float climbY = tan * Mathf.Max(0f, Mathf.Abs(move.x) - toStart);
        if (move.y > climbY) return;
        move.y = climbY;
        climbing = true; climbTan = tan; climbStart = toStart; climbNormal = hit.normal; climbCollider = hit.collider;
        info.down = true;
        groundCollider = hit.collider;
        groundNormalNow = hit.normal;
    }

    // 고체 내리막: 뒤쪽 아래 모서리 아래의 비탈이 진행 방향으로 내려가면 그 비탈에 붙는다(점프 중 제외 - Move가 원하는 y ≤ 0일 때만 부른다).
    // 뒤 모서리의 이동 뒤 자리(x + move.x)에서 본다: 능선 꼭짓점·평지 끝·덜 가파른 비탈 끝을 이번 이동 중에 지나도 같은 틱에 붙는다
    // (이동 전 자리에서 보면 그 모서리를 지난 틱에 몸이 한 번 떠서, 빠른 몸은 내리막보다 늦게 떨어져 여러 틱 공중이 된다).
    // 내리막 끝: 지난 이동을 진행 방향으로 내려가는 비탈 위에서 마쳤고 뒤 모서리가 이번 이동 중에 그 비탈 끝을 지나 평지 위로 왔으면,
    // 몸은 아직 비탈 높이(뒤 모서리가 비탈을 떠난 자리)에 있어 평지보다 최대 (지난 비탈 tan)·|dx|만큼 떠 있다. 이번 낙하 거리 안의 세로 광선은
    // 평지에 닿지 않으므로 그대로 두면 1~5틱 공중이 된다. 그 높이 차까지는 같은 틱에 평지로 내려 붙는다(덜 가파른 내리막도 지난 비탈 tan까지 본다).
    private void DescendSolidSlope(ref Vector2 move, ref RaycastCollisionInfo2D info)
    {
        CountSlope(1);
        float dir = Mathf.Sign(move.x);
        Vector2 origin = new Vector2((dir < 0f ? bounds.max.x : bounds.min.x) + move.x, bounds.min.y);
        RaycastHit2D hit = RaycastMovement(origin, Vector2.down, Mathf.Abs(move.x) * maxSlopeTan + skinWidth * 2f, false);   // 고체만
        if (!hit || hit.normal.y < minWalkNormalY) return;
        bool downhill = IsSlopeNormal(hit.normal) && Mathf.Sign(hit.normal.x) == dir;
        bool fromDownhill = wasOnSolidSlope && slopePrevNormal.y >= minWalkNormalY && IsSlopeNormal(slopePrevNormal) && Mathf.Sign(slopePrevNormal.x) == dir;
        if (!downhill && !(fromDownhill && !IsSlopeNormal(hit.normal))) return;   // 오르막·평지(내리막 끝이 아닌)는 붙지 않는다
        float tan = downhill ? Mathf.Abs(hit.normal.x / hit.normal.y) : 0f, gap = hit.distance - skinWidth;
        if (fromDownhill) tan = Mathf.Max(tan, Mathf.Abs(slopePrevNormal.x / slopePrevNormal.y));
        if (gap > tan * Mathf.Abs(move.x) + skinWidth) return;   // 비탈보다 높이 떠 있다(뛰어내림)
        move.y = -gap;
        descending = true;
        info.down = true;
        groundCollider = hit.collider;
        groundNormalNow = hit.normal;
    }

    // 이웃 세로 광선 둘 사이의 볼록 꼭대기가 몸 바닥을 받친다(꼭대기가 광선 사이에 있으면 어느 광선도 그 높이를 맞히지 못해 몸이 꼭대기 모서리에 박힌다).
    // - 같은 고체의 볼록 두 면(능선): 두 접선의 교점(광선을 더 쏘지 않음).
    // - 꼭대기 끝(낭떠러지·내림 턱·다른 면으로 바뀌는 곳): 한 광선이 맞힌 걸을 수 있는 비탈이 이웃 광선 쪽으로 오르는데 이웃 광선이 그 비탈을 맞히지 못했다(EdgeApex).
    //   같은 고체라 능선 교점이 나와도 실제로는 두 면 사이에 수직 면(내림 턱)이 있을 수 있어, 능선이면 EdgeApex 광선 1개로 교점이 맞는지 확인한다.
    // 꼭대기로 몸을 올렸으면 그 고체를 돌려준다(올리지 않았으면 null).
    private Collider2D RaiseOverSolidApex(ref Vector2 move)
    {
        CountSlope(0);
        Collider2D raised = null;
        float feetAfter = bounds.min.y - skinWidth + move.y;
        for (int i = 0; i + 1 < verticalRayCount; i++)
        {
            var a = slopeRayHits[i];
            var b = slopeRayHits[i + 1];
            if (a.collider == null && b.collider == null) continue;
            bool ridge = false;
            float yApex = float.NegativeInfinity;
            Collider2D owner = a.collider;
            if (a.collider != null && a.collider == b.collider && a.distance > 0f && b.distance > 0f && a.normal.y > 0f && b.normal.y > 0f)
            {
                float ma = -a.normal.x / a.normal.y, mb = -b.normal.x / b.normal.y;
                if (ma - mb > 1e-4f)                                              // 볼록(능선)만
                {
                    float xApex = (b.point.y - a.point.y + ma * a.point.x - mb * b.point.x) / (ma - mb);
                    if (xApex > a.point.x && xApex < b.point.x) { ridge = true; yApex = a.point.y + ma * (xApex - a.point.x); }
                }
            }
            // 광선 x(세로 이동 광선과 같은 자리): 맞음이 없는 광선도 자리는 있다.
            float xa = bounds.min.x + verticalRaySpacing * i + move.x, xb = xa + verticalRaySpacing;
            float edge = EdgeApex(a, b, xb, ridge, out bool confirmed);
            if (edge > yApex) { yApex = edge; owner = a.collider; }
            if (!confirmed)
            {
                edge = EdgeApex(b, a, xa, ridge, out _);
                if (edge > yApex) { yApex = edge; owner = b.collider; }
            }
            if (yApex > feetAfter)
            {
                move.y += yApex - feetAfter;
                feetAfter = yApex;
                groundNormalNow = Vector2.up;
                raised = owner;
            }
        }
        return raised;
    }

    // [경사] 꼭대기 끝: s(걸을 수 있는 고체 비탈 맞음)가 이웃 광선(x = xo, 맞음 o) 쪽으로 오르는데 o가 그 비탈을 맞히지 못했으면(허공이거나 비탈 접선보다 skin 넘게 낮은 면)
    // 비탈은 두 광선 사이의 꼭대기에서 끝난다(비탈이 xo까지 이어졌다면 o가 s보다 더 가까이 맞혔다). xo에서 비탈 접선보다 skin 아래를 접선을 따라 s 쪽으로
    // 되돌아 쏘아(광선 1개, 고체만) 꼭대기 너머 면(낭떠러지·턱 옆면·내리막·덜 가파른 면)에 닿으면 그 면과 비탈 접선의 교점이 꼭대기다(수직 면이면 정확히 모서리).
    // 그 면을 못 찾으면(열린 Edge 비탈 등) 접선을 xo까지 늘인 높이(꼭대기 상한)를 준다 - 박히지 않는 쪽으로 남는다.
    // 능선(같은 고체의 두 면 교점이 광선 사이)이고 되돌아 쏜 광선이 o의 면에 닿았으면 그 교점이 맞으므로 confirmed = true와 -무한을 준다. 해당 없으면 -무한.
    private float EdgeApex(in RaycastHit2D s, in RaycastHit2D o, float xo, bool ridge, out bool confirmed)
    {
        confirmed = false;
        if (s.collider == null || s.distance <= 0f || s.normal.y < minWalkNormalY || !IsSlopeNormal(s.normal) || OneWayPlatform.IsSurface(s.collider))
            return float.NegativeInfinity;
        float m = -s.normal.x / s.normal.y, run = xo - s.point.x;
        if (m * run <= 0f) return float.NegativeInfinity;                     // o 쪽으로 오르지 않는다(내리막·골짜기)
        float lineY = s.point.y + m * run;
        if (o.collider != null && (o.distance <= 0f || o.point.y >= lineY - skinWidth)) return float.NegativeInfinity;   // 비탈이 o까지 이어지거나 o가 더 높다(o가 고체 속 시작이면 판단하지 않음)
        CountSlopeQuery();
        Vector2 from = new Vector2(xo, lineY - skinWidth);
        Vector2 path = new Vector2(s.point.x, s.point.y - skinWidth) - from;
        float length = path.magnitude;
        if (length <= 1e-5f) return float.NegativeInfinity;
        RaycastHit2D hit = RaycastMovement(from, path / length, length, false);
        if (hit.collider == null) return lineY;
        if (hit.distance <= 0f) return float.NegativeInfinity;               // 시작점이 다른 고체 속(몸 앞을 막는 벽 - 가로 검사가 맡는다)
        if (ridge && hit.collider == o.collider && Vector2.Angle(hit.normal, o.normal) < .5f) { confirmed = true; return float.NegativeInfinity; }
        Vector2 n = hit.normal;
        float denom = n.x + n.y * m;                                          // 면과 접선이 평행하면 0
        float x = Mathf.Abs(denom) > 1e-4f ? (n.x * hit.point.x + n.y * (hit.point.y - s.point.y + m * s.point.x)) / denom : hit.point.x;
        x = run > 0f ? Mathf.Clamp(x, s.point.x, xo) : Mathf.Clamp(x, xo, s.point.x);
        return s.point.y + m * (x - s.point.x);
    }

    // [경사] 땅을 걷던 몸 아래의 고체 능선 꼭짓점이 세로 광선 사이에 있으면 이번 낙하 거리(+ skin) 안에서는 어느 광선도 면에 닿지 않는다
    // (꼭짓점 양쪽 면은 광선 자리에서 꼭짓점보다 간격·tan만큼 낮다). 그대로 두면 능선 위를 지나는 동안 공중이 되고 몸이 꼭짓점 쪽으로 가라앉는다.
    // 그때만 광선을 광선 간격·tan(최대 경사)만큼 더 길게 쏘아(고체만) 이웃 두 광선의 접선 교점이 이동 뒤 발보다 높으면 그 꼭짓점에 선다.
    private void ProbeSolidApex(ref Vector2 move, ref RaycastCollisionInfo2D info)
    {
        CountSlope(verticalRayCount);
        if (slopeRayHits == null || slopeRayHits.Length < verticalRayCount) slopeRayHits = new RaycastHit2D[verticalRayCount];   // 한 번만
        System.Array.Clear(slopeRayHits, 0, slopeRayHits.Length);
        float reach = Mathf.Abs(move.y) + skinWidth + verticalRaySpacing * maxSlopeTan;
        for (int i = 0; i < verticalRayCount; i++)
            slopeRayHits[i] = RaycastMovement(new Vector2(bounds.min.x + verticalRaySpacing * i + move.x, bounds.min.y), Vector2.down, reach, false);
        Collider2D apex = RaiseOverSolidApex(ref move);
        if (apex == null) return;
        info.down = true;
        groundCollider = apex;
    }

    // [경사] 오르막 꼭대기를 지나치는 오르기: ClimbSolidSlope는 이번 가로 이동 전체를 같은 기울기로 오르므로, 앞 모서리가 꼭대기(능선 꼭짓점·평지·덜 가파른 비탈·
    // 낭떠러지·내림 턱)를 넘는 틱에 몸이 꼭대기보다 최대 (|dx| - 남은 거리)·tan만큼 높이 뜬다. 다음 틱에는 뒤 모서리가 아직 오르막 위라 내리막 붙기가 없고 세로 광선도
    // 닿지 않아 빠른 몸은 내리막보다 늦게 떨어져 여러 틱 공중이 된다. 오른 자리에서 세로 광선을 아래로 쏘아, 몸 아래의 가장 높은 면이 비탈을 계속 오를 때보다 낮으면
    // 그 면까지만 오른다. 가장 가까운 맞음만 보면 꼭대기가 광선 사이에 있을 때(앞 광선은 꼭대기 너머 허공·낮은 면, 뒤 광선은 꼭대기보다 낮은 비탈) 꼭대기보다
    // 낮게 내려 몸이 꼭대기 모서리에 박히므로, 광선 사이의 꼭대기(능선·꼭대기 끝)는 RaiseOverSolidApex가 찾아 그 높이까지 다시 올린다(0 ≤ 오름 ≤ 비탈을 계속 오른 양).
    private void SettleClimbOnCrest(ref Vector2 move)
    {
        float climbed = move.y;
        if (climbed <= 0f) return;
        CountSlope(verticalRayCount);
        if (slopeRayHits == null || slopeRayHits.Length < verticalRayCount) slopeRayHits = new RaycastHit2D[verticalRayCount];   // 한 번만
        System.Array.Clear(slopeRayHits, 0, slopeRayHits.Length);
        float originY = bounds.min.y + climbed;
        float reach = climbed + skinWidth + verticalRaySpacing * maxSlopeTan;
        // 이동 중 모서리 광선의 레일 후보 기록은 이번 이동의 레일 착지 판단에 쓰이므로 이 확인이 바꾸지 않게 되돌린다.
        RaycastHit2D savedCorner = cornerRail;
        bool savedSaw = sawCenterSurface;
        float best = float.PositiveInfinity;
        RaycastHit2D nearestHit = default;
        for (int i = 0; i < verticalRayCount; i++)
        {
            var hit = RaycastMovement(new Vector2(bounds.min.x + verticalRaySpacing * i + move.x, originY), Vector2.down, reach, true, originY - skinWidth, 0f);
            slopeRayHits[i] = hit;
            if (hit && hit.distance < best) { best = hit.distance; nearestHit = hit; }
        }
        cornerRail = savedCorner; sawCenterSurface = savedSaw;
        // 비탈 중간이면 앞 광선(앞 모서리보다 skin 안쪽)이 오른 발에서 skin·tan 아래의 같은 비탈에 닿는다. 그보다 멀 때만 지나친 것이다.
        if (nearestHit.collider == null || best <= skinWidth * Mathf.Max(1f, climbTan) + 1e-4f) return;
        move.y = climbed - (best - skinWidth);
        groundCollider = nearestHit.collider;
        groundNormalNow = nearestHit.normal;
        Collider2D apex = RaiseOverSolidApex(ref move);
        if (apex != null) groundCollider = apex;
        move.y = Mathf.Clamp(move.y, 0f, climbed);
    }

    // 걸을 수 없는 고체 경사에 막힌 낙하를 면을 따라 내려가는 가로 이동으로 바꾼다(Lague SlideDownMaxSlope, 한 번만). 접지가 아니다.
    // 접지가 아니므로 컨트롤러의 세로 속도는 0이 되지 않고 중력이 쌓여 미끄럼이 빨라진다.
    private void SlideSteepSolid(ref Vector2 move, ref RaycastCollisionInfo2D info, float wantedY)
    {
        CountSlope(0);
        Vector2 n = groundNormalNow;
        info.down = false;
        groundCollider = null;
        info.slidingSteep = true;
        info.groundNormal = n;
        info.slopeAngle = Vector2.Angle(Vector2.up, n);
        float blocked = move.y - wantedY;                                     // 면에 막힌 낙하량(0 이상)
        if (blocked <= 1e-5f) return;
        float dir = Mathf.Sign(n.x), slide = blocked * n.y / Mathf.Abs(n.x);  // blocked / tanθ
        Vector2 origin = new Vector2(dir > 0f ? bounds.max.x : bounds.min.x, bounds.min.y) + move;
        CountSlopeQuery();
        var wall = RaycastMovement(origin, Vector2.right * dir, slide + skinWidth, false);
        if (wall) slide = Mathf.Max(0f, wall.distance - skinWidth);
        move.x += dir * slide;
    }

}

