using UnityEngine;
using static UnityEngine.Mathf;
using static RailFxKit;
using Tint = RailFxCanvas.Tint;

// 레일건 충전(Gear 1) 연출 '안 C 과급 방전'(2026-12-20 사용자 확정안 — "g1은 C").
// 사격실 시안(tools/Art/RailgunPreview/styles/real_g1.js의 chargeUpC · railFill · crossFlare · chargeC · armedC · floorC · shake · sound,
// skills.js의 inwardMotes · chargedCoils)을 같은 식 · 같은 시드로 옮겼다. 판정과 시간(준비 0.25초 · 충전 10초)은 그대로다.
// - 준비: 둘레에서 모여드는 빛 알갱이, 조여드는 두 겹 방전 고리, 둘레 공기와 바닥에서 레일로 뛰어드는 아크(뒤로 갈수록 잦고 굵다),
//   레일 사이를 뒤에서 앞으로 달리는 사다리 아크, 푸르게 차오르는 코어, 뒤에서 모인 전류가 두 레일을 채우는 빛.
// - 완료(충전이 걸린 순간): 퍼져 나가는 방전 고리와 십자 섬광, 총 둘레로 뻗는 방전, 총구에서 앞쪽 바닥으로 떨어지는 굵은 번개,
//   닿은 자리에서 양쪽으로 번지는 바닥 전류와 불꽃, 압력파 고리, 레일에 남는 잔류 방전, 오존 증기, 바닥의 빛과 그을음.
// - 충전 상태: 몸 둘레의 분홍 코일 표식, 레일 사이를 0.09초마다 자리를 옮기며 튀는 아크, 레일 끝의 푸른 빛, 가끔 레일 끝에서 바닥으로 떨어지는 방전.
//   선 · 고리 · 아크는 기존 인게임 발광 방식(흰 심 + 셰이더 번짐, RailFxCanvas.Neon)으로 그린다. 원본 그리기(빛줄 · 코일 · 가는 고리)는 시안처럼 번짐 없이 긋는다.
// - 소리: 완료음(RailCharge 큐)은 그대로 두고, 준비가 끝나기 0.2초 전부터 오르는 전류 튐 층과 완료 순간의 방전 층을 덧댄다.
// - 흔들림: 완료 큐의 흔들림은 그대로 두고, 시안의 짧은 흔들림 한 번을 그 위에 더한다.
// 이 연출이 대신 그리므로 준비 · 완료 Feedback(RailChargeUp · RailCharge)의 파티클은 쓰지 않는다(tools/Unity/PlayerRailgunOverhaulSetup.cs가 비운다).
// 총 자체의 표현(총열 덧그림의 코일 점등 · 충전 물듦, 코어 발광, 상태 파티클)과 몸 둘레 충전 지속 표시(RailChargeAura)는 그대로다.
// 시안과 다른 점(인게임 규칙에 맞춘 것):
// - 레일을 채우는 빛은 실제 총의 자리 · 각도에 맞춘다(시안은 수평 총 기준). 나머지 준비 그림은 시안처럼 몸 중심에 그린다.
// - 몸에 붙는 그림(고리 · 섬광 · 총 둘레 방전 · 레일 아크 · 충전 표식)은 Player를 따라가고, 세상에 남는 그림(바닥에 닿은 번개의 끝 · 바닥 전류 ·
//   불꽃 · 증기 · 그을음)은 완료한 자리에 남는다(시안은 모두 몸을 따라간다). 총구에서 바닥으로 떨어지는 번개는 총구 쪽 끝만 총을 따라간다.
// - 방전이 닿는 자리는 총구 앞 0.9칸의 실제 바닥이다. 벽이 가까우면 벽 앞으로 당기고, 바닥이 총구 아래 2.4칸 안에 없으면 바닥 방전을 내지 않는다.
//   바닥 전류는 바닥이 같은 높이로 이어진 곳까지만 번진다(벽 · 턱 · 낭떠러지에서 끊긴다).
// - 준비가 충전 없이 끝나면(끊김 · 과열 잠금) 그 자리에서 지운다. 기술을 거치지 않고 충전이 걸려도 완료 그림은 그린다.
// - 손떨림처럼 이어지는 미세 화면 떨림(1px 미만)은 옮기지 않았다.
// 그리는 자리: Player의 화면 보간 위치(FixedMotionBody). 원점 = 몸 중심, +x = 보는 쪽, y는 아래가 +(시안 좌표).
// PlayerRailgunAim(120) · RailGearVisual(122) 뒤, RailgunBarrelVisual(125) 앞에 돌아 이 프레임의 조준 · 자세가 끝난 총을 읽는다.
[DefaultExecutionOrder(123)]
public sealed class RailChargeFx : MonoBehaviour
{
    private const float RailTip = 1.76f;                 // 총 좌표의 레일 끝(칸)
    private const float FloorReach = 6f;                 // 몸 아래 바닥을 찾는 깊이(칸)
    private const float StrikeAhead = .9f;               // 방전이 닿는 자리: 총구 앞(칸, 시안 값)
    private const float StrikeDrop = 2.4f;               // 총구 아래 이 안에 바닥이 있어야 방전이 닿는다(칸, 시안 값)
    private const float WallGap = .15f;                  // 벽 앞에 두는 틈(칸)
    private const float FloorStep = .7f;                 // 바닥 전류가 번질 자리를 재는 간격(칸)
    private const float FloorRoom = 3.6f;                // 바닥 전류가 번지는 최대 거리(칸, 시안 2.8 + 끝 0.8)
    private const float RiseLead = .2f;                  // 전류 튐 층은 준비가 끝나기 이만큼 전부터 오른다(초, 시안 값)
    private const float CompleteGrace = .1f;             // 준비가 끝난 뒤 충전이 걸리기를 기다리는 시간(초)
    private const float EarlyMargin = 40f;               // 준비가 이만큼 넘게 남았는데 단계가 바뀌면 끊긴 것으로 본다(ms)
    private const float SkinLife = 395f, BurstLife = 1500f, FloorLife = 1300f;   // 완료 뒤 그림이 이어지는 시간(ms, 시안 값)
    private const float D = 1f, L = 1f, S = 1f, Z = 1f, N = .35f;                 // 시안 조절값(확정): 디테일 · 광량 · 연기 · 아지랑이 100%, 불꽃 35%
    private const uint BlueLight = 0xe6fcff, BlueEdge = 0x5edaff, BlueAura = 0x227fff;
    private const uint RoseLight = 0xfff2fd, RoseEdge = 0xff99d1, RoseAura = 0xc055b5;
    private static readonly float[] MoteBorn = { 0f, 50f };
    private static readonly int[] MoteCount = { 10, 8 };
    private static readonly float[] kite = new float[8];

    private PlayerController player;
    private PlayerWeaponAbility attack;
    private RailgunWeaponSO rail;
    private Transform model, gun, core;
    private RailFxCanvas ground, body;
    // 준비
    private bool casting, riseDue;
    private float begunAt, riseAt, leftWindupAt, windupMs = 250f;
    // 완료(그 순간의 값. 좌표는 완료한 자리 기준 — 원점 = 그때의 몸 중심, +x = 그때 보던 쪽)
    private float completedAt = float.NegativeInfinity;
    private Vector2 anchor, doneMuzzle, smokeAt;
    private float anchorFacing = 1f, doneX, doneY, doneAngle, strikeX, strikeFloor, roomAhead, roomBack;
    private bool grounded;
    // 충전 상태
    private float armed, lastLeft;
    // 이 프레임
    private Vector3 shown;
    private float facing = 1f, gunX, gunY, gunAngle, floor;
    private bool hasFloor, gunShown;

    /// <summary>검증용: 준비 그림을 그리는 중인가.</summary>
    public bool Casting => casting;
    /// <summary>검증용: 완료 그림이 이어지는 중인가(완료 뒤 1.5초).</summary>
    public bool Bursting => (Time.time - completedAt) * 1000f < BurstLife;
    /// <summary>검증용: 충전 상태 그림의 세기(0~1).</summary>
    public float ArmedLevel => armed;
    /// <summary>검증용: 완료 그림을 시작한 횟수.</summary>
    public int Completions { get; private set; }
    /// <summary>검증용: 마지막 완료에서 방전이 바닥에 닿았는가.</summary>
    public bool Grounded => grounded;
    /// <summary>검증용: 마지막 완료에서 방전이 닿은 자리(월드).</summary>
    public Vector2 StrikePoint => new(anchor.x + strikeX * anchorFacing, anchor.y - strikeFloor);
    /// <summary>검증용: 전류 튐 층을 재생한 횟수.</summary>
    public int RiseLayers { get; private set; }
    /// <summary>검증용: 이 프레임에 그린 층 수(바닥 · 몸).</summary>
    public int DrawnLayers => (ground != null && ground.Visible ? 1 : 0) + (body != null && body.Visible ? 1 : 0);

    /// <summary>Player에 붙은 충전 연출을 찾고, 없으면 붙인다. 레일건 무기 에셋에 연출 재질이 없으면 null(예전 모습 그대로).</summary>
    public static RailChargeFx Ensure(CharacterController2D owner)
    {
        if (owner is not PlayerController p || p.model == null) return null;
        RailgunWeaponSO weapon = RailgunWeaponSO.FindFor(p);
        if (weapon == null || weapon.shotFxMaterial == null) return null;
        if (!p.TryGetComponent(out RailChargeFx fx))
        {
            PlayerWeaponAbility source = p.AbilityManager != null ? p.AbilityManager.AttackAbility : null;
            if (source == null) return null;
            fx = p.gameObject.AddComponent<RailChargeFx>();
            fx.player = p;
            fx.attack = source;
            fx.model = p.model.transform;
            fx.gun = fx.model.Find(RailgunWeaponSO.ModelPath);
            fx.core = fx.gun != null ? fx.gun.Find("RailgunCore") : null;
        }
        fx.rail = weapon;
        return fx;
    }

    /// <summary>준비 시작(RailgunChargeWeaponSO.OnWindupStarted). windupTime = 준비 시간(초).</summary>
    public void Begin(float windupTime)
    {
        if (rail == null || gun == null) return;
        casting = true;
        begunAt = Time.time;
        windupMs = Max(50f, windupTime * 1000f);
        leftWindupAt = -1f;
        riseDue = rail.chargeRiseLayerClip != null;
        riseAt = begunAt + Max(0f, windupTime - RiseLead);
    }

    private void OnDisable() => Clear();

    private void OnDestroy()
    {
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

    // 모든 그림을 그 자리에서 지운다(사망 · 꺼짐).
    private void Clear()
    {
        casting = riseDue = false;
        completedAt = float.NegativeInfinity;
        armed = 0f;
        ground?.Hide();
        body?.Hide();
    }

    private void LateUpdate()
    {
        if (player == null || attack == null || rail == null) return;
        float now = Time.time;
        PlayerWeaponTraits traits = attack.Traits;
        float left = traits != null ? traits.ChargeRemaining : 0f;
        bool charged = left > 0f;
        // 새 충전(또는 다시 충전): 남은 시간이 늘었고 가득 찬 직후다(붙인 순간에 이미 한참 걸려 있던 충전은 새 충전으로 보지 않는다).
        bool fresh = charged && (lastLeft <= 0f || left > lastLeft + .05f) && left > PlayerWeaponTraits.ChargeDuration - .5f;
        lastLeft = left;

        if (player.Health != null && player.Health.IsDead)
        {
            Clear();
            return;
        }
        gunShown = gun != null && gun.gameObject.activeInHierarchy && attack.ActiveArmamentId == RailChargeAura.RailgunArmamentId;
        ReadPose();

        if (casting)
        {
            float waited = (now - begunAt) * 1000f - windupMs;
            if (!gunShown || waited > 150f) casting = false;
            else if (!fresh && attack.AttackPhase != AbilityState.Windup)
            {
                // 준비가 다 차기 전에 단계가 바뀌었으면 끊긴 것이고, 과열 잠금이면 충전이 걸리지 않는다: 그 자리에서 지운다.
                // 다 찬 뒤라면 충전이 걸리는 프레임까지 잠깐 기다린다.
                bool early = waited < -EarlyMargin;
                bool locked = traits != null && traits.OverheatRemaining > 0f;
                if (early || locked) casting = false;
                else if (leftWindupAt < 0f) leftWindupAt = now;
                else if (now - leftWindupAt > CompleteGrace) casting = false;
            }
        }
        if (casting && riseDue && now >= riseAt)
        {
            riseDue = false;
            RiseLayers++;
            rail.PlayLayerClip(rail.chargeRiseLayerClip, player.transform.position);
        }
        if (fresh)
        {
            casting = false;
            if (gunShown) Complete(now);
        }
        armed = !gunShown ? 0f : charged ? 1f : MoveTowards(armed, 0f, Time.deltaTime * 5f);

        // 준비 시간이 다 찬 뒤 충전이 실제로 걸리는 프레임까지는(한 프레임쯤) 완료 직전 그림에 머문다(완료 섬광이 먼저 나오지 않게).
        float clock = casting ? Min((now - begunAt) * 1000f, windupMs - 1f) : 0f;
        float after = (now - completedAt) * 1000f;
        bool burst = after < BurstLife;
        if (!casting && !burst && armed <= 0f)
        {
            ground?.Hide();
            body?.Hide();
            return;
        }
        if (ground == null)
        {
            ground = new RailFxCanvas(player.transform, "RailChargeGround", rail.shotFxMaterial, RailFxStage.Layer.Back);
            body = new RailFxCanvas(player.transform, "RailChargeBody", rail.shotFxMaterial, RailFxStage.Layer.Mid);
        }

        ground.Transform.SetPositionAndRotation(shown, Quaternion.identity);
        ground.Begin(facing);
        ground.Neon = 1;
        ground.RoundCap = true;
        if (casting) FloorC(ground, clock, clock - windupMs);
        if (burst) FloorC(ground, windupMs + after, after);
        ground.End();

        body.Transform.SetPositionAndRotation(shown, Quaternion.identity);
        body.Begin(facing);
        body.Neon = 1;
        if (casting)
        {
            Skin(body, clock, clock - windupMs);
            Gather(body, clock);
        }
        if (burst)
        {
            if (gunShown) Skin(body, windupMs + after, after);
            Burst(body, after);
        }
        if (armed > 0f)
        {
            float ms = (float)(Time.timeAsDouble * 1000.0 % 3600000.0);
            ChargedCoils(body, ms, armed);
            ArmedC(body, ms, armed);
        }
        body.End();
    }

    // ---------- 자리 ----------
    // 이 프레임의 보는 쪽, 화면 보간 위치, 몸 아래 바닥, 총의 자세(조준 · 기술 자세 포함)를 몸 기준 시안 좌표로 읽는다.
    private void ReadPose()
    {
        facing = model.lossyScale.x < 0f ? -1f : 1f;
        FixedMotionBody.GetPresentationPose(player.transform, out shown, out _);
        RaycastHit2D hit = player.Motor != null ? player.Motor.RaycastEnvironment(player.transform.position, Vector2.down, FloorReach) : default;
        hasFloor = hit.collider != null && shown.y > hit.point.y;
        floor = hasFloor ? shown.y - hit.point.y : float.PositiveInfinity;
        if (!gunShown) return;
        Vector2 offset = gun.position - player.transform.position;
        Vector2 axis = gun.TransformVector(Vector3.right);
        gunX = offset.x * facing;
        gunY = -offset.y;
        gunAngle = Atan2(-axis.y, axis.x * facing);
    }

    private void InGun(RailFxCanvas c)
    {
        c.Save();
        c.Translate(gunX, gunY);
        c.Rotate(gunAngle);
    }

    // 총 좌표의 점 → 몸 기준 좌표(시안 gunPoint)
    private Vector2 GunPoint(float lx, float ly)
    {
        float cos = Cos(gunAngle), sin = Sin(gunAngle);
        return new Vector2(gunX + cos * lx - sin * ly, gunY + sin * lx + cos * ly);
    }

    // 완료 순간의 총 자세로 본 총 좌표의 점(시안 at(d, …))
    private Vector2 DonePoint(float lx, float ly)
    {
        float cos = Cos(doneAngle), sin = Sin(doneAngle);
        return new Vector2(doneX + cos * lx - sin * ly, doneY + sin * lx + cos * ly);
    }

    // 코어의 지금 자리(기술 자세가 옮긴 값 포함)
    private Vector2 CorePoint()
    {
        if (core == null) return new Vector2(gunX, gunY);
        Vector2 offset = core.position - player.transform.position;
        return new Vector2(offset.x * facing, -offset.y);
    }

    // 지금의 몸 기준 좌표 → 완료한 자리 기준 좌표
    private Vector2 ToStrike(Vector2 p) => new((shown.x + p.x * facing - anchor.x) * anchorFacing, anchor.y - (shown.y - p.y));

    // 완료한 자리 기준 좌표로 그린다(Restore로 푼다).
    private void InStrike(RailFxCanvas c)
    {
        c.Save();
        c.Translate((anchor.x - shown.x) * facing, shown.y - anchor.y);
        if (anchorFacing != facing) c.Scale(-1f, 1f);
    }

    // ---------- 완료 ----------
    private void Complete(float now)
    {
        completedAt = now;
        Completions++;
        anchor = shown;
        anchorFacing = facing;
        doneX = gunX;
        doneY = gunY;
        doneAngle = gunAngle;
        doneMuzzle = DonePoint(RailTip, 0f);
        smokeAt = DonePoint(1.05f, -.1f);
        FindStrike();

        Vector3 position = player.transform.position;
        if (rail.chargeKickFeedback != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(rail.chargeKickFeedback, position);
        rail.PlayLayerClip(rail.chargeLayerClip, position);
    }

    // 방전이 닿을 바닥: 총구 앞 0.9칸(벽이 가까우면 벽 앞)의 아래. 닿은 자리에서 양쪽으로 바닥이 이어진 거리도 잰다.
    private void FindStrike()
    {
        grounded = false;
        strikeX = doneMuzzle.x + StrikeAhead;
        strikeFloor = float.NaN;
        roomAhead = roomBack = 0f;
        RaycastMotor2D motor = player.Motor;
        if (motor == null) return;
        // 판정은 물리 위치에서 잰다(그림은 화면 보간 위치에 그린다).
        Vector2 tip = new Vector2(player.transform.position.x + doneMuzzle.x * facing, player.transform.position.y - doneMuzzle.y);
        var ahead = new Vector2(facing, 0f);
        float reach = StrikeAhead;
        RaycastHit2D wall = motor.RaycastEnvironment(tip, ahead, reach + WallGap);
        if (wall.collider != null) reach = Max(0f, wall.distance - WallGap);
        RaycastHit2D down = motor.RaycastEnvironment(tip + ahead * reach, Vector2.down, StrikeDrop);
        if (down.collider == null || !(down.distance > .1f) || down.distance >= StrikeDrop) return;
        grounded = true;
        strikeX = doneMuzzle.x + reach;
        strikeFloor = doneMuzzle.y + down.distance;
        Vector2 spot = tip + ahead * reach + Vector2.down * down.distance;
        roomAhead = Room(motor, spot, facing);
        roomBack = Room(motor, spot, -facing);
    }

    // 닿은 자리에서 한쪽으로 바닥이 같은 높이로 이어지는 거리(칸). 벽 · 턱 · 낭떠러지에서 끊는다.
    private static float Room(RaycastMotor2D motor, Vector2 spot, float side)
    {
        for (int k = 1; k * FloorStep < FloorRoom; k++)
        {
            RaycastHit2D hit = motor.RaycastEnvironment(spot + new Vector2(side * FloorStep * k, .5f), Vector2.down, 1f);
            if (hit.collider == null || Abs(hit.distance - .5f) > .15f) return FloorStep * (k - 1) + .1f;
        }
        return FloorRoom;
    }

    // ---------- 그림: 준비 ----------
    // 시안 inwardMotes: 둘레에서 중심으로 모여드는 빛 알갱이(처음 10개, 0.05초 뒤 8개가 2.2칸 둘레에서 0.2초 동안 모여든다).
    private static void Motes(RailFxCanvas c, float clock)
    {
        const float radius = 2.2f, life = 200f, len = radius / life * 40f + .1f;
        for (int k = 0; k < MoteBorn.Length; k++)
        {
            float u = (clock - MoteBorn[k]) / life;
            if (u <= 0f || u >= 1f) continue;
            float alpha = Smooth(0f, .2f, u) * (1f - Smooth(.8f, 1f, u)), r = radius * (1f - u);
            for (int j = 0; j < MoteCount[k]; j++)
            {
                float a = TAU * H(53, MoteBorn[k], j), x = Cos(a), y = Sin(a);
                c.Streak(x * r, y * r, x * len, y * len, .04f, (j & 1) != 0 ? RoseEdge : BlueEdge, alpha);
            }
        }
    }

    // 시안 railFill: 뒤에서 모인 전류가 두 레일을 채운다(총 좌표).
    private static void RailFill(RailFxCanvas c, float locked, float power)
    {
        for (int sign = -1; sign <= 1; sign += 2)
        {
            float y = sign * (.69f - .56f * locked);
            c.Streak(-2.3f + locked * 2f, y, 1.71f * (1f - locked), 0f, .034f, RoseEdge, power);
            c.Streak(.11f, .13f * sign, 1.6f * locked, 0f, .12f, RoseAura, power);
            c.Streak(.11f, .13f * sign, 1.6f * locked, 0f, .034f, RoseLight, power);
            c.Glow(.11f + 1.6f * locked, .13f * sign, .31f, .23f, RoseEdge, power);
        }
        c.Glow(0f, 0f, .3f + .65f * locked, .3f + .65f * locked, RoseLight, power * locked);
    }

    // 시안 crossFlare: 완료 순간 좌우 · 위아래로 뻗는 섬광
    private static void CrossFlare(RailFxCanvas c, float p, float post)
    {
        for (int sign = -1; sign <= 1; sign += 2)
        {
            kite[0] = 0f; kite[1] = 0f; kite[2] = sign * .5f; kite[3] = -.069f;
            kite[4] = sign * (1.6f + 1.45f * post); kite[5] = 0f; kite[6] = sign * .5f; kite[7] = .069f;
            c.Polygon(RoseLight, p, kite);
            kite[0] = 0f; kite[1] = 0f; kite[2] = .06f; kite[3] = sign * .35f;
            kite[4] = 0f; kite[5] = sign * (1.1f + 1.16f * post); kite[6] = -.06f; kite[7] = sign * .35f;
            c.Polygon(BlueLight, p, kite);
        }
        c.Glow(0f, 0f, 3.1f, .46f, RoseEdge, p);
    }

    // 시안 chargeUpC: 원본 충전 그림 자리를 바꿔 그린다 — 모여드는 빛 알갱이, 푸른 빛, 조여드는 두 겹 방전 고리, 레일 채움,
    // 완료 순간 퍼지는 방전 고리와 십자 섬광. clock = 준비 시작부터의 ms, t = 완료부터의 ms(준비 중에는 음수).
    private void Skin(RailFxCanvas c, float clock, float t)
    {
        if (t > SkinLife) return;
        float u = Clamp01(clock / windupMs), locked = Smooth(0f, 1f, u), post = Ease(t / 370f), fade = 1f - Smooth(25f, 390f, t);
        float power = Smooth(0f, .12f, u) * fade, b = Floor(clock / 26f);
        c.Neon = 0;   // 시안의 원본 그리기(streak · arcLine)는 번짐 없이 긋는다
        c.RoundCap = false;
        Motes(c, clock);
        c.Glow(0f, 0f, 2.35f, 2.35f, BlueAura, power * .45f);
        c.RoundCap = true;
        c.Neon = 1;
        c.ArcRing(0f, 0f, 1.96f - 1.31f * locked + .44f * post, b, power, .02f, 8);
        c.ArcRing(0f, 0f, 1.42f - .92f * locked + .34f * post, b + 50f, power * .9f, .016f, 6);
        c.Neon = 0;
        InGun(c);
        RailFill(c, locked, power);
        c.Restore();
        if (t >= 0f)
        {
            float p = Pow(1f - post, .62f), r = .4f + post * 2.54f;
            c.Neon = 1;
            c.ArcRing(0f, 0f, r, b + 90f, p, .022f, 10);
            c.Neon = 0;
            c.Ring(0f, 0f, r, .02f, BlueLight, p * .45f);
            CrossFlare(c, p, post);
        }
        c.Neon = 1;
    }

    // 시안 chargeC의 준비 부분: 둘레 공기와 바닥에서 레일로 뛰어드는 아크, 푸르게 차오르는 코어, 레일 사이 사다리 아크
    private void Gather(RailFxCanvas c, float clock)
    {
        float u = clock / windupMs, bucket = Floor(clock / 18f);
        c.RoundCap = true;
        for (int j = 0; j < 4; j++)
        {
            if (H(bucket, j, 201) > .2f + .7f * u) continue;
            float ang = TAU * H(bucket, j, 202), r = 1.4f + .9f * H(bucket, j, 203);
            Vector2 g = GunPoint(.5f + 1.2f * H(bucket, j, 204), (H(bucket, j, 205) < .5f ? -1f : 1f) * .15f);
            float sx = g.x + Cos(ang) * r, sy = Min(floor, g.y + Sin(ang) * r * .8f);
            c.Arc(sx, sy, g.x, g.y, bucket * 31f + j, (.45f + .55f * u) * L * D, .014f + .008f * u);
            if (sy >= floor - .01f) c.Dot(Tint.Hot, sx, floor - .02f, .14f, .05f, u * .7f * L);
        }
        Vector2 at = CorePoint();
        c.Dot(Tint.Blue, at.x, at.y, .4f + .5f * u, .4f + .5f * u, u * .5f * L);
        c.Dot(Tint.Pale, at.x, at.y, .16f + .2f * u, .16f + .2f * u, u * .8f * L);
        // 레일 사이 사다리 아크: 뒤에서 앞으로 달리고 점점 빨라진다
        float period = 110f - 50f * u, x = .45f + 1.3f * (clock % period / period);
        InGun(c);
        c.Arc(x, -.15f, x + .05f, .15f, bucket * 7f + 3f, (.5f + .5f * u) * L * D, .014f);
        c.Dot(Tint.Blue, x, 0f, .2f, .2f, .4f * u * L);
        c.Restore();
    }

    // ---------- 그림: 완료 ----------
    // 시안 chargeC의 완료 부분. t = 완료부터의 ms
    private void Burst(RailFxCanvas c, float t)
    {
        c.RoundCap = true;
        if (t < 130f)
        {
            float b = Floor(t / 22f), a = (t < 50f ? 1f : 1f - (t - 50f) / 80f) * L;
            if (grounded)
            {
                // 총구에서 앞쪽 바닥으로 떨어지는 굵은 번개: 바닥 쪽 끝은 닿은 자리에 남고 총구 쪽 끝은 총을 따라간다
                Vector2 from = gunShown ? ToStrike(GunPoint(RailTip, 0f)) : doneMuzzle;
                InStrike(c);
                c.Arc(from.x, from.y, strikeX, strikeFloor, 3100f + b, a, .034f);
                c.Arc(from.x, from.y, strikeX - .5f, strikeFloor, 3110f + b, a * .6f, .018f);
                c.Dot(Tint.Hot, strikeX, strikeFloor - .03f, .4f, .12f, a);
                c.Restore();
            }
            if (gunShown)
            {
                for (int j = 0; j < 6; j++)
                {
                    float ang = -PI / 2f + (j - 2.5f) * .62f + (H(b, j, 211) - .5f) * .4f, r = 1.3f + 1.1f * H(b, j, 212);
                    Vector2 o = DonePoint(.4f + 1.3f * H(j, 213), 0f);
                    c.Arc(o.x, o.y, o.x + Cos(ang) * r, Min(floor, o.y + Sin(ang) * r), 3120f + b * 7f + j, a * D, .02f);
                }
                Vector2 m = DonePoint(RailTip, 0f);
                c.Dot(Tint.Hot, m.x - .6f, m.y, 1.3f, .5f, Pow(1f - t / 130f, 2f) * .8f * L);
                c.Dot(Tint.Blue, m.x - .6f, m.y, 2.2f, 1.2f, (1f - t / 130f) * .5f * L);
            }
        }
        // 바닥을 타는 전류: 닿은 자리에서 양쪽으로 번져 나간다(바닥이 이어진 곳까지만)
        if (grounded && t < 420f)
        {
            float b = Floor(t / 26f), spread = 2.8f * Ease(t / 260f), a = (1f - t / 420f) * L * D;
            InStrike(c);
            for (int j = 0; j < 5; j++)
            {
                float s = (j & 1) != 0 ? -1f : 1f, room = s > 0f ? roomAhead : roomBack;
                float off = Min(spread * H(b, j, 221), room), more = Min(.3f + .5f * H(b, j, 222), Max(.05f, room - off));
                float x0 = strikeX + s * off, x1 = x0 + s * more;
                c.Arc(x0, strikeFloor - .02f, x1, strikeFloor - .04f - .14f * H(b, j, 223), 3200f + b * 11f + j, a, .014f);
            }
            c.Sparks(Emitter.Sparks(3251f, 10f, strikeX, strikeFloor - .02f, -PI / 2f, 2.4f, 4f, 12f, 200f, 460f, 3.2f, 24f, 20f, .022f, strikeFloor, 12f), t, N, L);
            c.Restore();
        }
        if (t < 170f && gunShown)
        {
            float u = t / 170f;
            Vector2 at = DonePoint(.9f, 0f);
            c.ShockRing(at.x, at.y, .5f + 2.4f * Ease(u), Pow(1f - u, 1.4f) * .75f * D);
        }
        // 잔류 방전: 레일 둘레에 남은 아크가 0.5초에 걸쳐 잦아든다
        if (t >= 110f && t < 650f && gunShown)
        {
            float b = Floor(t / 30f), p = 1f - (t - 110f) / 540f;
            InGun(c);
            for (int j = 0; j < 2; j++)
            {
                if (H(b, j, 231) > p) continue;
                float x = .6f + 1.1f * H(b, j, 232), side = H(b, j, 233) < .5f ? -1f : 1f;
                c.Arc(x, .15f * side, x + .2f + .4f * H(b, j, 234), side * (.4f + .4f * H(b, j, 235)), b * 17f + j, p * .9f * L * D, .014f);
            }
            c.Restore();
        }
        // 오존 증기: 완료한 자리의 레일 위에서 피어오른다
        if (S > 0f)
        {
            InStrike(c);
            c.Smokes(Emitter.Smoke(3261f, 5f, smokeAt.x, smokeAt.y, -PI / 2f, 1.4f, .6f, 1.6f, 600f, 1150f, 5f, 1.8f, .2f, .9f, .24f * S, SmokeLit, 140f, 1.1f, .2f), t, 1f);
            c.Restore();
        }
    }

    // ---------- 그림: 충전 상태 ----------
    // 시안 coils: 두 갈래 코일이 닫히는 문양(원본 그리기 — 번짐 없는 호)
    private static void Coils(RailFxCanvas c, float r, float rotation, float p)
    {
        for (int side = 0; side < 2; side++)
        {
            float a = rotation + side * PI;
            c.Ring(0f, 0f, r, .075f, RoseAura, p * .83f, 1f, a - .95f, a + .95f);
            c.Ring(0f, 0f, r, .03f, RoseEdge, p, 1f, a - .92f, a + .92f);
            c.Ring(0f, 0f, r * 1.12f, .024f, RoseLight, p, 1f, a - .8f, a - .28f);
            c.Ring(0f, 0f, r * 1.12f, .024f, RoseLight, p, 1f, a + .28f, a + .8f);
        }
    }

    // 시안 chargedCoils: 충전 상태 표식(몸 둘레를 도는 분홍 코일과 뒤쪽의 두 줄기 빛)
    private static void ChargedCoils(RailFxCanvas c, float ms, float k)
    {
        float p = (.75f + .15f * Cos(ms * .007f)) * k;
        c.Neon = 0;
        c.RoundCap = false;
        Coils(c, .86f, Repeat(ms * .0018f - .78f, TAU), p);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            float y = sign * (.61f + .032f * Sin(ms * .007f));
            c.Glow(-.89f, y, .48f, .24f, RoseAura, p);
            c.Streak(-1.14f, y, .52f, 0f, .06f, RoseEdge, p);
            c.Streak(-1.05f, y, .35f, 0f, .025f, RoseLight, p);
        }
        c.Neon = 1;
    }

    // 시안 armedC: 레일 사이 아크가 0.09초마다 자리를 옮기며 튀고, 가끔 레일 끝에서 바닥으로 방전이 떨어진다.
    private void ArmedC(RailFxCanvas c, float ms, float k)
    {
        c.RoundCap = true;
        InGun(c);
        float bucket = Floor(ms / 90f), a = ms - bucket * 90f;
        if (a < 60f && H(bucket, 7, 1) < .85f)
        {
            float x = .5f + 1.25f * H(bucket, 7, 2), f = (1f - a / 60f) * L * D * k;
            c.Arc(x, -.15f, x + (H(bucket, 7, 3) - .5f) * .2f, .15f, bucket * 5f + Floor(a / 20f), f * .85f, .013f);
            c.Dot(Tint.Blue, x, 0f, .16f, .2f, f * .5f);
        }
        // 총열 바깥을 타는 전류 한 가닥
        float b2 = Floor(ms / 50f);
        if (H(b2, 8, 1) < .5f)
        {
            float x = .4f + 1.2f * H(b2, 8, 2), s = H(b2, 8, 3) < .5f ? -1f : 1f;
            c.Arc(x, s * .16f, x + .35f, s * (.24f + .12f * H(b2, 8, 4)), b2 * 9f, .6f * L * D * k, .011f);
        }
        for (int sign = -1; sign <= 1; sign += 2)
            c.Dot(Tint.Blue, 1.74f, .15f * sign, .12f, .08f, (.35f + .15f * Sin(ms * .013f + sign)) * L * k);
        for (int j = 0; j < 2; j++)
            c.Haze(.5f, 1.3f, -.2f - .07f * j, .014f, 8f + 3f * j, ms * .012f + j * 2.1f, .16f * Z * D * k, 0xdce9ff, .009f);
        c.Restore();
        // 가끔 레일 끝에서 바닥으로 떨어지는 방전
        float n = Floor(ms / 520f), born = n * 520f + 200f * H(n, 9, 1), t = ms - born;
        if (t < 0f || t >= 80f || H(n, 9, 2) > .6f) return;
        Vector2 tip = GunPoint(1.74f, .15f);
        float drop = floor - tip.y;
        if (!(drop > .1f) || drop >= 1.7f) return;
        float gx = tip.x + .2f + .3f * H(n, 9, 3);
        c.Arc(tip.x, tip.y, gx, floor, n * 7f + Floor(t / 20f), (1f - t / 80f) * L * D * k, .014f);
        c.Dot(Tint.Hot, gx, floor - .02f, .14f, .05f, (1f - t / 80f) * .7f * L * k);
    }

    // ---------- 그림: 바닥 ----------
    // 시안 floorC: 총구의 빛이 바닥에 드리우는 띠(몸을 따라간다), 방전이 닿은 자리의 빛과 그을음(그 자리에 남는다)
    private void FloorC(RailFxCanvas c, float clock, float t)
    {
        if (t > FloorLife) return;
        if (t < 0f)
        {
            if (!hasFloor || !gunShown) return;
            float u = clock / windupMs, b = Floor(clock / 18f);
            Vector2 m = GunPoint(RailTip, 0f);
            c.FloorBand(floor, m.x - .8f, m.y, 1.2f + .5f * u, Tint.Blue, (u * .3f + .2f * u * H(b, 251)) * L);
            return;
        }
        if (hasFloor)
        {
            Vector2 m = DonePoint(RailTip, 0f);
            c.FloorBand(floor, m.x - .4f, m.y, 2.8f, Tint.Blue, Exp(-t / 70f) * .7f * L);
            c.FloorBand(floor, m.x - .6f, m.y, 1.3f, Tint.Rose, Exp(-t / 260f) * .22f * L);
        }
        if (!grounded) return;
        InStrike(c);
        c.FloorBand(strikeFloor, strikeX, strikeFloor - .1f, .7f, Tint.Pale, Exp(-t / 120f) * .5f * L);
        c.Lighter = false;
        c.Dot(Tint.Soot, strikeX, strikeFloor + .04f, .7f, .08f, .45f * Smooth(0f, 80f, t) * (1f - Smooth(500f, 1200f, t)) * Min(1f, S + .2f));
        c.Lighter = true;
        c.Restore();
    }
}
