using UnityEngine;
using static UnityEngine.Mathf;
using static RailFxKit;
using Tint = RailFxCanvas.Tint;

// 레일건 기어 유지 연출 '안 C 전류 수렴'(2026-12-20 사용자 확정안 — "기어 안 C로 하고, 효과음은 공용 차징 효과음에 추가").
// 사격실 시안(tools/Art/RailgunPreview/styles/real_gear.js의 gearC · groundC · motes · lockFlash · ground · anim · shake · stage · sustain)을 같은 식 · 같은 시드로 옮겼다.
// - 그림: 둘레 공기와 바닥에서 코어로 뛰어드는 아크, 모여드는 빛 알갱이, 단계마다 한 겹씩 조여 걸리는 방전 고리, 걸리는 순간 총열을 타고 달리는 방전과 섬광,
//   2단계부터 바닥을 타고 모여드는 기류와 전류, 3단계의 바닥 부스러기와 레일 사이 아크. 떼면 고리가 코어로 빨려 들며 번쩍인다(0.4초 동안 이어진다).
//   선 · 고리 · 아크는 기존 인게임 발광 방식(흰 심 + 셰이더 번짐, RailFxCanvas.Neon)으로 그린다.
// - 자세: 몸 톱니(Circle · Hub)와 코어가 단계가 오를수록 빨리 돌고, 총이 잘게 떨며 걸릴 때마다 한 번 튄다. Animator · 조준이 정한 값 위에 더하고 끝나면 돌려놓는다.
//   Circle의 회전만은 공용 기어 차징과 같이 누르는 동안 대기 Clip의 회전을 덮어쓴다. 총을 늘이거나 찌그러뜨리지 않는다(회전 · 작은 떨림 · 코어 맥동뿐).
// - 소리: 공용 기어 체결음과 차징음은 PlayerGearVisual이 그대로 재생한다. 여기서는 단계마다의 전류 튐 층과 1단계부터 이어지는 정전기 층만 덧댄다.
// - 흔들림: 공용 체결 킥과 단계별 지속 진동은 PlayerGearVisual이 그대로 낸다. 여기서는 걸릴 때마다 시안의 짧은 흔들림 한 번을 그 위에 더한다.
//   공용 체결 파티클 · 빛 알갱이 · 지면 기류와 부스러기 파티클은 이 연출이 대신 그리므로 쓰지 않는다(PlayerGearVisual).
// 시안과 다른 점(인게임 규칙에 맞춘 것):
// - 누른 뒤 0.09초(순간 탭 유예) 동안은 게임 규칙대로 연출이 없다. 단계가 걸리는 시각은 실제로 걸린 시각을 쓴다(보유 게이지가 모자라면 다음 단계는 걸리지 않는다).
// - 4단계(게이지 가득)는 레일건에 기술이 없어 3단계 그림을 유지한다. 발동 없이 끝나면(점프 · 대쉬 · 거부) 그 자리에서 지운다.
// - 떼면 Circle은 바로 Animator의 회전으로 돌아가고, Hub · 코어의 감긴 각은 가까운 쪽으로 0.09초에 걸쳐 풀린다(시안은 감긴 각 전체를 되감는다 — 화면에서는 같은 5프레임의 깜박임이다).
// - 바닥이 FloorReach보다 멀면 바닥 그림(바닥 빛 · 기류 · 바닥 전류 · 바닥으로 튀는 방전)을 그리지 않는다.
// - 손떨림처럼 이어지는 미세 화면 떨림(1px 미만)은 옮기지 않았다.
// 그리는 자리: Player의 화면 보간 위치(FixedMotionBody). 원점 = 몸 중심, +x = 보는 쪽, y는 아래가 +(시안 좌표).
// PlayerRailgunAim(120) 뒤, RailgunBarrelVisual(125) 앞에 돌아 이 프레임의 조준이 끝난 총에 자세를 더한다.
[DefaultExecutionOrder(122)]
public sealed class RailGearVisual : MonoBehaviour
{
    private static readonly float[] GearAt = { 90f, 590f, 1590f };   // 시안 GEAR_AT(ms): 누른 뒤 1~3단계가 걸리는 시각
    private const float GearOut = 400f;                              // 시안 GEAR_OUT(ms): 뗀 뒤 연출이 이어지는 시간
    private static readonly float[] Rings = { 1.3f, 1.08f, .88f };    // 단계마다 걸리는 방전 고리의 반지름(칸)
    private static readonly int[] MoteCounts = { 4, 8, 12, 16 };
    private const float RailTip = 1.76f;                             // 총 좌표의 레일 끝(칸)
    private const float FloorReach = 6f;                             // 바닥을 찾는 깊이(칸)
    private const float StaticFadeIn = .3f, StaticFadeOut = .06f;    // 정전기 층이 커지고 줄어드는 시간(초, 시안 값)
    private const float D = 1f, L = 1f;                              // 시안 조절값(확정): 디테일 · 광량 100%
    private const uint BlueLight = 0xe6fcff, BlueEdge = 0x5edaff, BlueAura = 0x227fff;

    // 한 Transform에 자세를 더한다. 이 프레임에 Animator · 조준이 값을 다시 썼으면 그 값을, 아무도 쓰지 않았으면(지난 프레임에 내가 쓴 값 그대로면) 지난 기준을 쓴다.
    private struct Joint
    {
        internal Transform node;
        private Vector3 basePosition, wrotePosition, baseScale, wroteScale;
        private Quaternion baseRotation, wroteRotation;
        private bool posed;

        // keepTurn: 회전은 처음 잡은 기준에서만 돌린다(그 사이 Animator가 다시 쓴 회전은 덮어쓴다).
        internal void Pose(Vector3 move, float turn, float grow, bool keepTurn = false)
        {
            if (node == null) return;
            Vector3 position = node.localPosition, scale = node.localScale;
            Quaternion rotation = node.localRotation;
            if (!posed || !Same(position, wrotePosition)) basePosition = position;
            if (!posed || !keepTurn && !Same(rotation, wroteRotation)) baseRotation = rotation;
            if (!posed || !Same(scale, wroteScale)) baseScale = scale;
            posed = true;
            node.localPosition = basePosition + move;
            node.localRotation = baseRotation * Quaternion.Euler(0f, 0f, turn);
            node.localScale = new Vector3(baseScale.x * (1f + grow), baseScale.y * (1f + grow), baseScale.z);
            wrotePosition = node.localPosition;
            wroteRotation = node.localRotation;
            wroteScale = node.localScale;
        }

        // 더한 자세를 걷는다. 그 사이 다른 쪽이 값을 다시 썼으면 건드리지 않는다.
        internal void Release()
        {
            if (!posed) return;
            posed = false;
            if (node == null) return;
            if (Same(node.localPosition, wrotePosition)) node.localPosition = basePosition;
            if (Same(node.localRotation, wroteRotation)) node.localRotation = baseRotation;
            if (Same(node.localScale, wroteScale)) node.localScale = baseScale;
        }

        private static bool Same(Vector3 a, Vector3 b) => a.x == b.x && a.y == b.y && a.z == b.z;
        private static bool Same(Quaternion a, Quaternion b) => a.x == b.x && a.y == b.y && a.z == b.z && a.w == b.w;
    }

    private PlayerController player;
    private PlayerWeaponAbility attack;
    private RailgunWeaponSO rail;
    private Transform model, gun;
    private Joint circle, hub, barrel, core;
    private RailFxCanvas ground, body;
    private readonly float[] lockedAt = new float[3];   // 단계가 걸린 시각(Time.time). 아직이면 +∞
    private readonly float[] since = new float[3];      // 이 프레임: 단계가 걸린 뒤 지난 시간(ms). 아직이면 큰 음수
    private readonly float[] at = new float[3];         // 이 프레임: 누른 뒤 단계가 걸린 시각(ms). 아직이면 +∞
    private float pressedAt, releasedAt;
    private int stage, slot;
    private bool held, showing;
    // 이 프레임의 시안 값
    private float t, outMs, gunX, gunY, gunAngle;
    // 정전기 층(반복음)
    private SoundHandle loop;
    private float loopGain, loopLevel, loopFall;
    private bool loopRising, loopAsked;

    /// <summary>기어를 누르고 있는 중인가(뗀 뒤의 여운은 포함하지 않는다).</summary>
    internal bool Charging => held;
    /// <summary>검증용: 연출을 그리고 있는가(뗀 뒤 0.4초의 여운 포함).</summary>
    public bool Showing => showing;
    /// <summary>검증용: 걸린 단계(0~3).</summary>
    public int Stage => stage;
    /// <summary>검증용: 정전기 층이 재생 중인가.</summary>
    public bool IsStaticPlaying => loop != null && loop.IsValid;
    /// <summary>검증용: 이 프레임에 몸 톱니에 더한 회전(도).</summary>
    public float BodyTurn { get; private set; }
    /// <summary>검증용: 이 프레임에 그린 층 수(바닥 · 몸).</summary>
    public int DrawnLayers => (ground != null && ground.Visible ? 1 : 0) + (body != null && body.Visible ? 1 : 0);

    internal void Bind(PlayerController owner, PlayerWeaponAbility source)
    {
        player = owner;
        attack = source;
        model = owner.model.transform;
        gun = model.Find(RailgunWeaponSO.ModelPath);
        circle.node = model.Find("Circle");
        hub.node = model.Find("Hub");
        barrel.node = gun;
        core.node = gun != null ? gun.Find("RailgunCore") : null;
    }

    /// <summary>기어를 누르고 있는 동안 매 프레임. level = 지금 걸린 단계(1~4).</summary>
    internal void Charge(RailgunWeaponSO weapon, int level)
    {
        if (weapon == null || weapon.shotFxMaterial == null || gun == null)
        {
            Cancel();
            return;
        }
        float now = Time.time;
        int target = Clamp(level, 1, 3);
        if (!held)
        {
            Cancel();   // 지난 유지의 여운을 지우고 새로 시작한다
            rail = weapon;
            slot = attack.CurrentSetIndex;
            held = showing = true;
            // 지금 걸린 단계가 시안의 그 단계 시각에 걸린 것으로 보고 누른 순간을 정한다(보통 1단계 = 누른 뒤 0.09초).
            pressedAt = now - GearAt[target - 1] / 1000f;
            if (ground == null)
            {
                ground = new RailFxCanvas(player.transform, "RailGearGround", weapon.shotFxMaterial, RailFxStage.Layer.Back);
                body = new RailFxCanvas(player.transform, "RailGearBody", weapon.shotFxMaterial, RailFxStage.Layer.Mid);
            }
        }
        while (stage < target)
        {
            // 여러 단계가 한꺼번에 걸리면 마지막 단계만 지금 걸린 것으로 치고, 앞 단계는 시안의 간격만큼 먼저 걸린 것으로 둔다(소리 · 흔들림은 마지막 단계만).
            bool last = stage == target - 1;
            lockedAt[stage] = last ? now : now - (GearAt[target - 1] - GearAt[stage]) / 1000f;
            if (last) Locked(stage);
            stage++;
        }
        if (!loopAsked) StartStatic();
    }

    /// <summary>기술이 나가며 뗀 순간: 고리가 코어로 빨려 드는 여운으로 넘어간다.</summary>
    internal void Release()
    {
        if (!held) return;
        held = false;
        releasedAt = Time.time;
        EndStatic();
    }

    /// <summary>발동 없이 끝남(점프 · 대쉬 · 거부 · 무기 변경): 그 자리에서 지우고 자세를 돌려놓는다.</summary>
    internal void Cancel()
    {
        held = showing = false;
        stage = 0;
        BodyTurn = 0f;
        for (int k = 0; k < 3; k++) lockedAt[k] = float.PositiveInfinity;
        ground?.Hide();
        body?.Hide();
        RestorePose();
        EndStatic();
    }

    private void Awake()
    {
        for (int k = 0; k < 3; k++) lockedAt[k] = float.PositiveInfinity;
    }

    private void OnDisable()
    {
        Cancel();
        StopStatic();
    }

    private void OnDestroy()
    {
        StopStatic();
        Dispose(ref ground);
        Dispose(ref body);
    }

    private static void Dispose(ref RailFxCanvas canvas)
    {
        if (canvas == null) return;
        canvas.Dispose();
        if (canvas.Transform != null) Destroy(canvas.Transform.gameObject);
        canvas = null;
    }

    private void LateUpdate()
    {
        UpdateStatic();
        if (!showing) return;
        float now = Time.time;
        if (player.Health != null && player.Health.IsDead || gun == null || !gun.gameObject.activeInHierarchy
            || attack.ActiveArmamentId != RailChargeAura.RailgunArmamentId || attack.CurrentSetIndex != slot
            || held && !attack.IsGearCharging)
        {
            Cancel();
            return;
        }
        outMs = held ? 0f : (now - releasedAt) * 1000f;
        if (!held && outMs >= GearOut)
        {
            Cancel();
            return;
        }
        t = ((held ? now : releasedAt) - pressedAt) * 1000f;
        for (int k = 0; k < 3; k++)
        {
            bool locked = !float.IsPositiveInfinity(lockedAt[k]);
            since[k] = locked ? (now - lockedAt[k]) * 1000f : -1e6f;
            at[k] = locked ? (lockedAt[k] - pressedAt) * 1000f : float.PositiveInfinity;
        }

        float facing = model.lossyScale.x < 0f ? -1f : 1f;
        ApplyPose();

        // 총의 지금 자세(조준 · 더한 떨림 포함)를 몸 기준 시안 좌표로 읽는다(시안 inGun).
        Vector2 offset = gun.position - player.transform.position;
        Vector2 axis = gun.TransformVector(Vector3.right);
        gunX = offset.x * facing;
        gunY = -offset.y;
        gunAngle = Atan2(-axis.y, axis.x * facing);

        // 화면 보간 위치에 그린다(총 · 몸 그림과 같은 차이만큼 옮겨진다). 바닥까지의 거리도 그 위치에서 잰다.
        FixedMotionBody.GetPresentationPose(player.transform, out Vector3 shown, out _);
        RaycastHit2D hit = player.Motor != null ? player.Motor.RaycastEnvironment(player.transform.position, Vector2.down, FloorReach) : default;
        bool hasFloor = hit.collider != null && shown.y > hit.point.y;
        float floor = hasFloor ? shown.y - hit.point.y : float.PositiveInfinity;

        ground.Transform.SetPositionAndRotation(shown, Quaternion.identity);
        ground.Begin(facing);
        ground.Neon = 1;
        if (hasFloor) GroundC(ground, floor);
        ground.End();

        body.Transform.SetPositionAndRotation(shown, Quaternion.identity);
        body.Begin(facing);
        body.Neon = 1;
        GearC(body, floor, hasFloor);
        body.End();
    }

    // ---------- 시안 수식 ----------
    // 단계 k(0~2)가 걸린 정도(걸린 뒤 d ms에 걸쳐 0 → 1)와 걸린 직후의 짧은 되튐
    private float Eng(int k, float d = 60f) => Ease(since[k] / d);
    private float Snap(int k) => since[k] >= 0f ? Exp(-since[k] / 45f) * Sin(since[k] * .09f) : 0f;
    private float EngAll(float d) => Eng(0, d) + Eng(1, d) + Eng(2, d);
    private float SnapAll() => Snap(0) + Snap(1) + Snap(2);
    // 뗀 뒤 사라지는 정도(1 → 0)
    private float Live(float d = 140f) => held ? 1f : 1f - Smooth(0f, d, outMs);

    // 단계가 오를수록 빨라지는 회전의 누적 각(도). r0~r3 = 걸린 단계 수 0~3일 때의 속도(도/ms)
    private float Wound(float r0, float r1, float r2, float r3)
    {
        float a = 0f, prev = 0f;
        for (int k = 0; k <= 3; k++)
        {
            float end = k < 3 ? Min(t, at[k]) : t;
            if (end <= prev) continue;
            a += (end - prev) * (k == 0 ? r0 : k == 1 ? r1 : k == 2 ? r2 : r3);
            prev = end;
        }
        return a;
    }

    // ---------- 자세(시안 anim) ----------
    private void ApplyPose()
    {
        float n = EngAll(120f), o = SnapAll(), amp = .003f * n;
        float k = held ? 1f : 1f - Smooth(0f, 90f, outMs);   // 뗀 뒤 0.09초에 걸쳐 풀린다
        // 누르고 있는 동안은 감긴 각 그대로, 뗀 뒤에는 가까운 쪽으로 풀린다.
        float bodyTurn = Unwind(Wound(.03f, .08f, .16f, .3f), k);
        float coreTurn = Unwind(-Wound(.2f, .5f, 1f, 1.8f), k);
        float x = (amp * Sin(t * .19f) - .01f * o) * k, y = amp * .7f * Sin(t * .236f + .7f) * k;
        float turn = (.25f * n * Sin(t * .283f + 1f) + .8f * o) * k;
        float grow = (.05f * n + .04f * n * Sin(t * .045f)) * k;

        BodyTurn = bodyTurn;
        // 몸 톱니(Circle)는 대기 Clip이 늘 돌리고 있다. 공용 기어 차징처럼 누르는 동안은 그 회전을 덮어써 누른 순간의 방향에서 감기 시작하고, 떼면 Animator에 돌려준다
        // (대기 회전 위에 더하면 서로 반대 방향이라 단계가 오를수록 오히려 느려 보인다).
        if (held) circle.Pose(Vector3.zero, bodyTurn, 0f, true);
        else circle.Release();
        hub.Pose(Vector3.zero, bodyTurn, 0f);
        // 총의 흔들림은 몸(Model) 기준 값이다(+x = 보는 쪽, 시안의 y는 아래가 +). 총 자신이 뒤집혀 있으면(정밀 조준) 총구가 들리는 쪽을 맞춘다.
        Transform parent = gun.parent;
        Vector3 move = parent != null ? parent.InverseTransformVector(model.TransformVector(new Vector3(x, -y, 0f))) : new Vector3(x, -y, 0f);
        barrel.Pose(move, turn * (gun.localScale.x < 0f ? -1f : 1f), 0f);
        core.Pose(Vector3.zero, coreTurn, grow);
    }

    private float Unwind(float angle, float k) => held ? Repeat(angle, 360f) : DeltaAngle(0f, angle) * k;

    private void RestorePose()
    {
        circle.Release();
        hub.Release();
        barrel.Release();
        core.Release();
    }

    // ---------- 그림 ----------
    private void InGun(RailFxCanvas c)
    {
        c.Save();
        c.Translate(gunX, gunY);
        c.Rotate(gunAngle);
    }

    // 몸으로 모여드는 빛 알갱이(시안 motes). 단계가 오를수록 많아지고, 바닥 아래에서는 오지 않는다.
    private void Motes(RailFxCanvas c, float power, float floor)
    {
        if (power <= .01f) return;
        int count = MoteCounts[stage];
        float low = Asin(Clamp01((floor - .06f) / 2.55f));
        int neon = c.Neon;
        c.Neon = 0;   // 시안의 streak는 번짐 없이 긋는다
        for (int j = 0; j < count; j++)
        {
            float period = 230f + 90f * H(3780, j, 1), ph = (t + period * H(3780, j, 2)) / period, cycle = Floor(ph), u = ph - cycle;
            float a = low - (PI + 2f * low) * H(3780, j, cycle, 3), r = 2.3f * (1f - u) + .25f, x = Cos(a), y = Sin(a), len = .12f + .3f * u;
            c.Streak(x * r, y * r, x * len, y * len, .035f, (j & 1) == 0 ? BlueLight : BlueEdge, Smooth(0f, .2f, u) * (1f - Smooth(.8f, 1f, u)) * power);
        }
        c.Neon = neon;
    }

    // 걸림 섬광(시안 lockFlash): 단계마다 몸에서 번쩍이고 고리 하나가 퍼진다(단계가 오를수록 크다).
    private void LockFlash(RailFxCanvas c)
    {
        for (int k = 0; k < 3; k++)
        {
            float a = since[k];
            if (a < 0f || a > 320f) continue;
            c.Dot(Tint.Hot, 0f, 0f, .5f + .2f * k, .5f + .2f * k, Exp(-a / 40f) * .8f * L);
            c.Glow(0f, 0f, 1.2f + .35f * k, 1.2f + .35f * k, BlueAura, Exp(-a / 110f) * .6f * L);
            if (a < 180f)
            {
                float u = a / 180f;
                c.ShockRing(0f, 0f, .6f + (1.1f + .4f * k) * Ease(u), Pow(1f - u, 1.4f) * .7f * D);
            }
        }
    }

    // 시안 gearC
    private void GearC(RailFxCanvas c, float floor, bool hasFloor)
    {
        float on = Live(), bucket = Floor(t / 22f), pull = held ? 0f : Ease(outMs / 120f);
        c.RoundCap = true;
        Motes(c, on * L, floor);
        // 둘레 공기와 바닥에서 코어로 뛰어드는 아크
        float p = (.25f + .25f * stage) * on;
        for (int j = 0; j < 2 + stage; j++)
        {
            if (H(bucket, j, 401) > .25f + .2f * stage) continue;
            float ang = TAU * H(bucket, j, 402), r = 1.5f + 1.1f * H(bucket, j, 403), sx = Cos(ang) * r, sy = Min(floor, Sin(ang) * r * .85f);
            c.Arc(sx, sy, .3f * Cos(ang), .3f * Sin(ang), bucket * 31f + j, Min(1f, p * 1.2f) * L * D, .012f + .004f * stage);
            if (sy >= floor - .01f) c.Dot(Tint.Hot, sx, floor - .02f, .12f, .05f, p * L);
        }
        // 단계마다 한 겹씩 조여 걸리는 방전 고리(떼면 코어로 빨려 든다)
        for (int k = 0; k < 3; k++)
        {
            if (since[k] < 0f) continue;
            float e = Eng(k, 70f), r = (Rings[k] + .55f * (1f - e)) * (1f - .8f * pull);
            c.ArcRing(0f, 0f, r, Floor(t / 30f) + k * 40, e * on * L * .9f, .016f + .003f * k, 8 - k);
        }
        // 걸리는 순간: 코어에서 총구까지 총열을 타고 굵은 방전이 한 번 달리고 바닥으로도 튄다
        for (int k = 0; k < 3; k++)
        {
            float a = since[k];
            if (a < 0f || a >= 90f) continue;
            float f = (a < 30f ? 1f : 1f - (a - 30f) / 60f) * L, b = Floor(a / 20f);
            InGun(c);
            c.Arc(0f, 0f, RailTip, 0f, 3900 + k * 13 + b, f, .022f + .006f * k);
            c.Dot(Tint.Hot, RailTip, 0f, .2f + .06f * k, .16f, f * .9f);
            c.Restore();
            if (!hasFloor) continue;
            for (int j = 0; j <= k; j++)
                c.Arc(0f, .3f, ((j & 1) != 0 ? -1f : 1f) * (.5f + .5f * j) + .2f, floor, 3920 + k * 7 + j * 3 + b, f * D, .016f);
        }
        LockFlash(c);
        // 3단계: 레일 사이 아크가 이어진다
        if (stage >= 3 && held)
        {
            float b = Floor(t / 40f);
            if (H(b, 411) <= .8f)
            {
                float x = .5f + 1.2f * H(b, 412);
                InGun(c);
                c.Arc(x, -.15f, x + .05f, .15f, b * 7f, .8f * L * D, .013f);
                c.Dot(Tint.Blue, x, 0f, .16f, .2f, .4f * L);
                c.Restore();
            }
        }
        float n = EngAll(120f);
        c.Dot(Tint.Blue, 0f, 0f, .5f + .12f * n, .5f + .12f * n, .16f * n * on * L);
        if (!held && outMs < 120f) c.Dot(Tint.Hot, 0f, 0f, .5f, .5f, Pow(1f - outMs / 120f, 2f) * .8f * L);
    }

    // 시안 groundC: 몸 아래 빛, 2단계부터 몸 쪽으로 빨려 드는 지면 기류와 전류, 3단계에 튀어 오르는 부스러기
    private void GroundC(RailFxCanvas c, float floor)
    {
        float on = Live(200f), n = EngAll(200f), flash = 0f;
        for (int k = 0; k < 3; k++)
            if (since[k] >= 0f) flash += Exp(-since[k] / 70f);
        c.RoundCap = true;
        c.FloorBand(floor, 0f, 0f, 1f + .3f * n, Tint.Blue, (.1f * n + .3f * flash) * on * L);
        if (stage >= 2)
        {
            int count = Nearest((stage >= 3 ? 14 : 8) * D);
            float p = Eng(1, 200f) * on;
            for (int j = 0; j < count; j++)
            {
                float period = 260f + 120f * H(3800, j, 1), ph = (t + period * H(3800, j, 2)) / period, cycle = Floor(ph), u = ph - cycle;
                float side = H(3800, j, cycle, 3) < .5f ? -1f : 1f;
                float x = side * (.7f + 2.6f * Pow(1f - u, 1.3f)), y = floor - .03f - .14f * H(3800, j, cycle, 4), len = .18f + .3f * u;
                c.Line(x, y, x + side * len, y - .01f, .014f, (j & 1) == 0 ? BlueLight : BlueEdge, Smooth(0f, .2f, u) * (1f - Smooth(.8f, 1f, u)) * .7f * p * L);
            }
        }
        if (stage >= 3)
        {
            int count = Nearest(7 * D);
            float p = Eng(2, 200f) * on;
            for (int j = 0; j < count; j++)
            {
                float period = 420f + 160f * H(3810, j, 1), ph = (t + period * H(3810, j, 2)) / period, cycle = Floor(ph), u = ph - cycle;
                float side = H(3810, j, cycle, 3) < .5f ? -1f : 1f;
                float x = side * (.5f + 1.6f * H(3810, j, cycle, 4)) * (1f - .5f * u), y = floor - .03f - (.25f + .45f * H(3810, j, cycle, 5)) * Sin(PI * u);
                float size = .02f + .015f * H(3810, j, 6);
                c.Dot((j & 1) != 0 ? Tint.Pale : Tint.Blue, x, y, size, size, Sin(PI * u) * .8f * p * L);
            }
        }
        if (stage < 2) return;
        // 바닥을 타고 몸 쪽으로 모여드는 전류
        float live = Live(160f), b = Floor(t / 30f), power = (.3f + .25f * (stage - 1)) * live;
        for (int j = 0; j < 2 + stage; j++)
        {
            if (H(b, j, 421) > .3f + .15f * stage) continue;
            float side = H(b, j, 422) < .5f ? -1f : 1f, x0 = side * (.5f + 2.2f * H(b, j, 423)), x1 = x0 - side * (.3f + .5f * H(b, j, 424));
            c.Arc(x0, floor - .02f, x1, floor - .04f - .12f * H(b, j, 425), b * 19f + j, power * L * D, .013f);
        }
    }

    // ---------- 소리 · 흔들림 ----------
    // k+1단계가 걸린 순간: 짧은 흔들림과 공용 체결음에 덧대는 전류 튐 층
    private void Locked(int k)
    {
        Vector3 position = player.transform.position;
        FeedbackDataSO[] kicks = rail.gearLockKickFeedbacks;
        if (kicks != null && k < kicks.Length && kicks[k] != null && FeedbackPlayer.Instance != null)
            FeedbackPlayer.Instance.Play(kicks[k], position);
        AudioClip[] clips = rail.gearLockLayerClips;
        if (clips != null && k < clips.Length) rail.PlayLayerClip(clips[k], position);
    }

    // 정전기 층: 1단계가 걸린 뒤부터 뗄 때까지 반복한다(0.3초에 걸쳐 커진다).
    private void StartStatic()
    {
        loopAsked = true;
        StopStatic();
        if (rail.gearStaticLoopClip == null || rail.layerVolume <= 0f || SoundManager.Instance == null) return;
        loop = SoundManager.Instance.PlayLoop(rail.LayerSound(rail.gearStaticLoopClip), player.transform.position, player.transform);
        if (loop == null || !loop.IsValid)
        {
            loop = null;
            return;
        }
        AudioSource source = loop.GetSource();
        loopGain = source.volume;
        loopLevel = 0f;
        loopRising = true;
        source.volume = 0f;
    }

    // 지금 음량에서 0.06초에 걸쳐 줄인 뒤 멈춘다(시안 stopLoop).
    private void EndStatic()
    {
        loopAsked = false;
        if (loop == null || !loopRising) return;
        loopRising = false;
        loopFall = loopLevel;
        if (loopFall <= 0f) StopStatic();
    }

    private void StopStatic()
    {
        if (loop != null && loop.IsValid) loop.Stop();
        loop = null;
    }

    private void UpdateStatic()
    {
        if (loop == null) return;
        if (!loop.IsValid)
        {
            loop = null;   // SoundManager가 먼저 멈췄다(전체 정지 등)
            return;
        }
        float dt = Time.unscaledDeltaTime;
        if (loopRising) loopLevel = Min(1f, loopLevel + dt / StaticFadeIn);
        else
        {
            loopLevel -= loopFall * dt / StaticFadeOut;
            if (loopLevel <= 0f)
            {
                StopStatic();
                return;
            }
        }
        loop.GetSource().volume = loopGain * loopLevel;
    }
}
