using UnityEngine;

// 부채꼴 조준 공용 규칙(2026-12-20). 라이플·작열탄·기관총(PlayerStarShotAim)과 레일건 기본 사격(PlayerRailgunAim)이 같은 상태 기계를 쓴다.
// 원래 PlayerStarShotAim.ResolveFireAim의 라이플 분기였던 것을 옮겼다(규칙·수치 그대로). 무기마다 다른 값(반각·사거리·키보드 속도·한계)은 Settings로 받는다.
// - 키보드: ↑↓로 앙각(elevation)을 돌린다. 사격 중 표적을 잡으면(locked) 앙각을 멈추고 보정각(correction)으로 총신을 표적에 당긴다.
//   표적이 사라지면 보정각을 0으로 되돌린다. 마우스: 조준축은 커서 방향이고 앙각·보정각은 쓰지 않는다.
// - 조준점 재설정(사용자 요청 2026-12-20, "자동조준으로 공격한 대상을 중심으로 항상 조준점이 재설정"): 자동조준으로 잡은 표적을 쏘면(MarkShot)
//   그 표적 방향이 부채꼴의 중심이 되도록 조준축을 옮긴다(포착과 같은 속도 — 반각을 0.05초에). 부채꼴 끝에서 잡은 표적이 조금 움직여도 풀리지 않고,
//   쏠 때마다 다시 맞추므로 천천히 움직이는 표적은 계속 따라가며 쏜다.
//   · 키보드는 앙각 자체를 옮긴다(키보드 한계 안에서. 넘는 만큼은 보정각으로 남는다).
//   · 마우스는 커서를 옮길 수 없으므로 커서 방향에 더하는 오프셋(mouseOffset)을 옮긴다(커서가 부채꼴 안에 남도록 반각까지, 표적을 놓치면 0으로 돌아온다).
//   · 쏘던 표적(tracked)은 사격을 잇는 동안 부채꼴 안에 남아 있으면 더 가까운 표적보다 먼저 고른다(축을 옮기다 다른 표적으로 갈아타지 않게).
//   전방위(omni, 기관총)는 부채꼴이 없으므로 재설정도 쏘던 표적 우선도 없다.
// 물리 질의는 PlayerAutoAim(모터 질의)만 쓴다.
public sealed class PlayerSectorAim
{
    public struct Settings
    {
        public float halfAngle;         // 부채꼴 반각(도). 전방위면 쓰지 않는다
        public float range;             // 탐색 반경(칸)
        public float keyboardLimit;     // 키보드 앙각 한계(도)
        public float keyboardSpeed;     // 키보드 앙각 속도(도/초)
        public LayerMask targets;       // 표적 레이어
        public LayerMask blockLayer;    // 시야를 막는 지형(통과 발판은 지나간다)
        public float probeRadius;       // 탄의 지형 판정 반지름(직선이면 0)
        public bool omni;               // 전방위 보정(기관총)
        public RifleSight sightPrefab;  // 조준경(없으면 표시하지 않는다)
    }

    private const float ReturnDuration = .22f;    // 표적을 놓친 뒤 보정이 풀리는 시간(반각 기준)
    private const float AcquireDuration = .05f;   // 표적 쪽으로 당기는 시간(반각 기준)

    private float elevation, correction, mouseOffset;
    private bool locked, centering;
    private Collider2D tracked;
    private int blockedDirection;
    private RifleSight sight;
    private Vector2 lastDirection = Vector2.right;
    private int resolvedFrame = -1;

    /// <summary>키보드 앙각(도, 보는 쪽 기준 위가 양수).</summary>
    public float Elevation => elevation;
    /// <summary>표적 쪽으로 당긴 보정각(도).</summary>
    public float Correction => correction;
    /// <summary>키보드 조작으로 표적을 잡고 있는가.</summary>
    public bool Locked => locked;
    /// <summary>자동조준으로 쏜 표적(사격을 잇는 동안 먼저 고른다).</summary>
    public Collider2D Tracked => tracked;
    /// <summary>쏜 표적을 부채꼴 중심으로 옮기는 중인가.</summary>
    public bool Centering => centering;
    /// <summary>마우스 조준축에 더한 재설정 오프셋(도, 반시계가 양수).</summary>
    public float MouseOffset => mouseOffset;
    public RifleSight Sight => sight;

    // 카메라는 탄을 보낸 방향을 읽는다. 사격 전 앙각과 사격 뒤 사라지는 조준경은 제외한다.
    internal Vector2 FiringDirection { get; private set; }

    public void Reset()
    {
        FiringDirection = default;
        elevation = correction = mouseOffset = 0f;
        locked = centering = false;
        tracked = null;
    }

    /// <summary>입력이 막힌 동안 누르고 있던 방향은 놓은 뒤부터 다시 받는다.</summary>
    public void Block(int direction) => blockedDirection = direction;

    public void HideSight()
    {
        if (sight != null && sight.gameObject.activeSelf) sight.gameObject.SetActive(false);
    }

    public static int AimInput(float y) => y > .5f ? 1 : y < -.5f ? -1 : 0;

    /// <summary>자동조준으로 잡은 표적을 쏜 순간: 다음 프레임부터 이 표적이 부채꼴의 중심이 되게 조준축을 옮긴다.</summary>
    public void MarkShot(Collider2D target)
    {
        if (target == null) return;
        tracked = target;
        centering = true;
    }

    /// <summary>
    /// 한 프레임의 조준. firing = 준비·실행·회수 전체(한 발의 생성 프레임이 아니다), shotPending = 이 프레임에 탄을 내보낸다(조준점과 정확히 일치).
    /// 돌려주는 값: 총신을 direction으로 돌려야 하는가(사격 중이거나 키보드 각도가 남아 있다). target = 자동조준으로 잡은 표적(없으면 null).
    /// </summary>
    public bool Resolve(PlayerController owner, Transform sightParent, in Settings s, Vector3 origin, bool firing, bool shotPending,
        out Vector2 direction, out Collider2D target)
    {
        direction = default;
        target = null;
        resolvedFrame = Time.frameCount;
        bool mouse = owner.TryGetMouseAim(origin, out var cursor);
        // 기어 3의 전방위 보정은 기관총에만 적용한다. 저장된 옵션은 건드리지 않는다.
        bool assist = s.omni || OptionSettingsService.Instance?.Current?.rangedAutoAim == true;
        if (mouse)
        {
            elevation = correction = 0f;
            locked = false;
        }
        else mouseOffset = 0f;

        // 보정 전 각도로만 부채꼴을 돌린다. 연사 중에는 표적이 사라진 프레임에 멈췄던 각도부터 이어 간다.
        float limit = s.keyboardLimit;
        float speed = s.keyboardSpeed;
        elevation = Mathf.Clamp(elevation, -limit, limit);
        int vertical = AimInput(owner.MoveInput.y);
        if (vertical != blockedDirection) blockedDirection = 0;
        float goal = blockedDirection == 0 && (!s.omni || firing) ? vertical * limit : 0f;
        float next = Mathf.MoveTowards(elevation, goal, speed * Time.deltaTime);
        // 전방위는 현재 각도와 무관하게 먼저 탐색한다. 표적을 처음 포착한 프레임에도 수동 각도를 밀지 않는다.
        bool hold = (s.omni || locked) && firing && assist;
        if (!mouse && !hold) elevation = next;
        Vector2 axis = mouse ? Turn(cursor, mouseOffset) : Axis(owner.Facing, elevation);

        if (!firing) tracked = null;
        // 한 발의 생성 프레임이 아니라 준비·실행·회수 전체를 사격으로 본다.
        if (assist && firing)
        {
            bool found = Acquire(owner, in s, origin, axis, out direction, out target, out var point);
            if (hold && !found && next != elevation)
            {
                elevation = next;
                axis = Axis(owner.Facing, elevation);
                if (!s.omni) found = Acquire(owner, in s, origin, axis, out direction, out target, out point);
            }
            if (sight == null && s.sightPrefab != null) sight = Object.Instantiate(s.sightPrefab, sightParent);
            if (sight != null) sight.Show(origin, axis, s.range, found ? point : null, s.omni, target, s.halfAngle);
        }
        else if (!assist) HideSight();
        else if (sight != null && sight.gameObject.activeSelf)
            sight.FadeOut(origin, axis, s.range);

        locked = !mouse && target != null;
        if (target == null || target != tracked) tracked = null;
        if (tracked == null) centering = false;
        // 뒤의 표적도 조준하므로 부채꼴에만 쓰는 보정각을 남기지 않는다.
        // 표적이 없을 때는 기본 라이플과 같은 수동 조준축으로 발사한다.
        if (s.omni)
        {
            correction = 0f;
            if (target == null) direction = axis;
            lastDirection = direction;
            FiringDirection = firing ? direction : default;
            return firing || (!mouse && elevation != 0f);
        }
        if (target != null && centering)
        {
            // 쏜 표적이 부채꼴의 중심이 되도록 조준축을 옮긴다. 총신은 표적을 그대로 겨눈다.
            float turn = s.halfAngle / AcquireDuration * Time.deltaTime;
            float delta = Vector2.SignedAngle(axis, direction);
            if (mouse)
            {
                float before = mouseOffset;
                mouseOffset = Mathf.Clamp(mouseOffset + Mathf.Clamp(delta, -turn, turn), -s.halfAngle, s.halfAngle);
                if (Mathf.Abs(delta) <= turn || mouseOffset == before) centering = false;
            }
            else
            {
                float whole = delta * owner.Facing;
                float before = elevation;
                elevation = Mathf.Clamp(elevation + Mathf.Clamp(whole, -turn, turn), -limit, limit);
                correction = whole - (elevation - before);
                if (Mathf.Abs(correction) < .0001f || elevation == before) centering = false;
            }
        }
        else if (locked)
        {
            // 스치며 잡은 표적 쪽으로 총신을 당긴다. 탄을 내보내는 프레임에는 반드시 조준점과 일치시킨다.
            float whole = Vector2.SignedAngle(axis, direction) * owner.Facing;
            correction = elevation != 0f && !shotPending
                ? Mathf.MoveTowards(correction, whole, s.halfAngle / AcquireDuration * Time.deltaTime)
                : whole;
            if (correction != whole) direction = Axis(owner.Facing, elevation + correction);
        }
        else if (target == null)
        {
            // 저속에서도 조준선이 움직이는 쪽으로 붙은 보정을 더 빨리 지우면 총신이 거꾸로 튄다.
            float returnSpeed = s.halfAngle / ReturnDuration;
            if ((goal - elevation) * correction > 0f) returnSpeed = Mathf.Min(returnSpeed, speed);
            correction = assist ? Mathf.MoveTowards(correction, 0f, returnSpeed * Time.deltaTime) : 0f;
            // 수직에 닿은 뒤 남은 보정으로 표적 없는 총신이 반대편으로 넘어가지 않게 한다.
            correction = Mathf.Clamp(correction, -90f - elevation, 90f - elevation);
            direction = correction == 0f ? axis : Axis(owner.Facing, elevation + correction);
        }
        // 마우스: 표적을 놓치면 재설정 오프셋을 풀어 커서 방향으로 돌아온다.
        if (mouse && target == null)
            mouseOffset = Mathf.MoveTowards(mouseOffset, 0f, s.halfAngle / ReturnDuration * Time.deltaTime);
        lastDirection = direction;
        FiringDirection = firing ? direction : default;
        return firing || (!mouse && (elevation != 0f || correction != 0f));
    }

    /// <summary>
    /// 탄을 내보내는 순간(Resolve와 다른 시점에 쏘는 무기용 — 레일건은 실행 첫 프레임의 Update에서 쏜다). 시간은 흐르지 않는다.
    /// 지금의 조준축으로 표적을 다시 찾아 조준점과 정확히 맞추고, 잡았으면 쏜 표적으로 기록한다(MarkShot).
    /// 직전 프레임까지 Resolve가 돌지 않았으면(꺼진 모형·직접 호출) 수평에서 시작한다.
    /// </summary>
    public void ResolveShot(PlayerController owner, in Settings s, Vector3 origin, out Vector2 direction, out Collider2D target)
    {
        target = null;
        bool fresh = resolvedFrame >= Time.frameCount - 1;
        if (!fresh) Reset();
        bool mouse = owner.TryGetMouseAim(origin, out var cursor);
        Vector2 axis = mouse ? Turn(cursor, mouseOffset) : Axis(owner.Facing, elevation);
        direction = fresh && lastDirection.sqrMagnitude > .0001f ? lastDirection
            : mouse || correction == 0f ? axis : Axis(owner.Facing, elevation + correction);
        bool assist = s.omni || OptionSettingsService.Instance?.Current?.rangedAutoAim == true;
        if (!assist || !Acquire(owner, in s, origin, axis, out var aim, out var enemy, out _)) return;
        direction = aim;
        target = enemy;
        if (s.omni) return;
        if (locked) correction = Vector2.SignedAngle(axis, aim) * owner.Facing;
        MarkShot(enemy);
    }

    private bool Acquire(PlayerController owner, in Settings s, Vector3 origin, Vector2 forward,
        out Vector2 aim, out Collider2D enemy, out Vector2 point)
        => PlayerAutoAim.TryFind(owner, origin,
            new PlayerAutoAim.Sector(forward, s.omni ? 180f : s.halfAngle, s.range),
            s.targets, s.blockLayer, s.probeRadius, s.omni ? null : tracked, out aim, out enemy, out point);

    private static Vector2 Axis(int facing, float angle)
    {
        if (angle == 90f) return Vector2.up;
        if (angle == -90f) return Vector2.down;
        float radians = angle * Mathf.Deg2Rad;
        return new Vector2(facing * Mathf.Cos(radians), Mathf.Sin(radians));
    }

    private static Vector2 Turn(Vector2 direction, float degrees)
    {
        if (degrees == 0f) return direction;
        float radians = degrees * Mathf.Deg2Rad, cos = Mathf.Cos(radians), sin = Mathf.Sin(radians);
        return new Vector2(direction.x * cos - direction.y * sin, direction.x * sin + direction.y * cos);
    }
}
