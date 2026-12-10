using System;
using UnityEngine;

// SpiderRig 무기·발광 부분: 톱날 팔 목표·톱날 회전·SawTrail(Enemy/SwingArc)·StabTrail(Enemy/ThrustStreak)·배 가시 함정·케이블·불꽃·발광 MPB.
// - 팔 목표 우선순위: 이번 프레임 SetThrust(즉시) > SetArmTarget(rate 칸/초, 0 = 즉시) > 자세 기본값(Body 로컬 자리로 지수 보간).
//   손목(톱날 중심) 상태는 몸 중심 기준 월드 벡터로 둔다. 그래서 90° 교환 때 월드 위치가 그대로 보존된다.
// - 톱날은 로컬 기준 시계 방향(각도 감소)으로 돈다. SawTrail의 _Head = 톱날 각, _Tail = _Head + 속도 × sawTrailSeconds(돌아온 쪽), _Alpha = (속도 − 180)/900.
// - 발광: MaterialPropertyBlock의 유일한 소유자다. 색은 재질 값 그대로, 세기만 역할 배율 × 경직 수준으로 바꾸고, 값이 바뀐 렌더러에만 쓴다.
//   녹색 채널 규칙(ENEMY_CREATION 154행): Hot 배율은 1을 넘지 않고, 광폭 ×berserkRedScale은 Red에만, Danger ×dangerGlowScale은 Red·Seam·Light에만 곱한다.
public sealed partial class SpiderRig
{
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int HeadId = Shader.PropertyToID("_Head");
    private static readonly int TailId = Shader.PropertyToID("_Tail");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int QuadSizeId = Shader.PropertyToID("_QuadSize");
    private static readonly int LengthId = Shader.PropertyToID("_Length");
    private static readonly int TipScaleId = Shader.PropertyToID("_TipScale");

    private const float StabTrailSeconds = .2f, StabTrailMargin = .3f;
    private const byte GlowBody = 0, GlowLimb = 1, GlowCore = 2, GlowHead = 3;

    // ----- 팔
    private readonly Vector2[] shoulderWorld = new Vector2[ArmCount], wristWorld = new Vector2[ArmCount], armOffset = new Vector2[ArmCount];
    private readonly bool[] armTargetOn = new bool[ArmCount], armHot = new bool[ArmCount];
    private readonly Vector2[] armTarget = new Vector2[ArmCount];
    private readonly float[] armTargetRate = new float[ArmCount];
    private bool armsReady;

    // ----- 찌르기
    private readonly int[] thrustFrame = { int.MinValue / 2, int.MinValue / 2 };
    private readonly float[] thrustExt = new float[ArmCount], thrustLength = new float[ArmCount];
    private readonly float[] thrustStartTime = { float.NegativeInfinity, float.NegativeInfinity };
    private readonly Vector2[] thrustTip = new Vector2[ArmCount], thrustStartWorld = new Vector2[ArmCount];
    private readonly float[] stabWidth = { .5f, .5f };

    // ----- 톱날·함정·케이블·불꽃
    private float sawSpeed, sawAngle, trapCurrent, waistAngle, nextSpark;
    private bool cableOn;
    private Vector2 cableAnchor;
    private Vector3[] bladeBase = Array.Empty<Vector3>();
    private Vector2 ramBaseSize, cableBaseSize;
    private Vector3 cableBase;
    private bool ramSliced, cableSliced;

    // ----- 발광
    private SpiderGlowSlot[] glowSlots;
    private float[] glowBase, glowLast;
    private Color[] glowColor;
    private byte[] glowGroup;
    private sbyte[] glowArm;
    private bool[] glowSlit;
    private float levelLimb = 1f, levelBody = 1f, levelCore = 1f, levelHead = 1f, levelSlit = 1f;

    // ===== 팔 요청 =====
    /// <summary>톱날 중심 목표(월드). rate = 따라가는 속도(칸/초, 0 = 즉시), active = 톱날 이빨 발광을 최대(Hot ×1)로.</summary>
    public void SetArmTarget(int arm, Vector2 world, float rate, bool active)
    {
        if (arm < 0 || arm >= ArmCount) return;
        armTargetOn[arm] = true;
        armTarget[arm] = world;
        armTargetRate[arm] = Mathf.Max(0f, rate);
        armHot[arm] = active;
    }

    public void ClearArmTarget(int arm)
    {
        if (arm < 0 || arm >= ArmCount) return;
        armTargetOn[arm] = false;
        armHot[arm] = false;
    }

    /// <summary>어깨에서 .97 × (upper + fore) 안으로 자른 점.</summary>
    public Vector2 ClampArmReach(int arm, Vector2 world)
    {
        EnsureInit();
        if (arm < 0 || arm >= ArmCount || !ready) return world;
        return SpiderIK.ClampReach(ShoulderNow(arm), world, ArmReach);
    }

    /// <summary>찌르기 표시: 이번 프레임 톱날 중심을 tipWorld에 두고, 1타(펼침이 0 근처에서 커지거나 2프레임 넘게 끊긴 뒤)마다 StabTrail을 그린다.</summary>
    public void SetThrust(int arm, float extend01, Vector2 tipWorld)
    {
        if (arm < 0 || arm >= ArmCount) return;
        EnsureInit();
        extend01 = float.IsNaN(extend01) ? 0f : Mathf.Clamp01(extend01);
        int frame = Time.frameCount;
        bool fresh = frame - thrustFrame[arm] > 2 || (thrustExt[arm] <= .05f && extend01 > thrustExt[arm]);
        if (fresh)
        {
            thrustStartWorld[arm] = armsReady ? wristWorld[arm] : tipWorld;
            thrustStartTime[arm] = Time.time;
            thrustLength[arm] = 0f;
        }
        thrustExt[arm] = extend01;
        thrustTip[arm] = tipWorld;
        thrustFrame[arm] = frame;
        thrustLength[arm] = Mathf.Max(thrustLength[arm], Vector2.Distance(thrustStartWorld[arm], tipWorld));
    }

    /// <summary>천장 낙하 예고 케이블(Body 붙는 점 → anchorWorld).</summary>
    public void SetCable(bool on, Vector2 anchorWorld)
    {
        cableOn = on;
        cableAnchor = anchorWorld;
    }

    /// <summary>톱날 중심(손목)의 논리 위치.</summary>
    public Vector2 SawCenterWorld(int arm)
    {
        if (arm < 0 || arm >= ArmCount) return transform.position;
        if (armsReady) return wristWorld[arm];
        EnsureInit();
        return body != null ? (Vector2)body.TransformPoint(Vec(layout.armRest, arm)) : (Vector2)transform.position;
    }

    private Vector2 ShoulderNow(int arm)
    {
        if (turning && armsReady) return shoulderWorld[arm];
        return body != null ? (Vector2)body.TransformPoint(Vec(layout.shoulders, arm)) : (Vector2)transform.position;
    }

    private Vector3 Shoulder3(int arm)
    {
        Vector3 s = Vec3(layout.shoulder3, arm);
        if (s == Vector3.zero)
        {
            Vector2 flat = Vec(layout.shoulders, arm);
            s = new Vector3(flat.x, flat.y, arm == ArmNear ? .3f : -.3f);
        }
        return s;
    }

    // 옆모습 2D 자리 → W3 3D 자리(yaw 0에서 같은 점이 되게 obl을 되돌린다).
    private Vector3 Unproject(Vector2 local, float z) => new(local.x - layout.obl.x * z, local.y + layout.obl.y * z, z);

    private void SwapArms()
    {
        (armOffset[0], armOffset[1]) = (armOffset[1], armOffset[0]);
        (wristWorld[0], wristWorld[1]) = (wristWorld[1], wristWorld[0]);
        (armTargetOn[0], armTargetOn[1]) = (armTargetOn[1], armTargetOn[0]);
        (armTarget[0], armTarget[1]) = (armTarget[1], armTarget[0]);
        (armTargetRate[0], armTargetRate[1]) = (armTargetRate[1], armTargetRate[0]);
        (armHot[0], armHot[1]) = (armHot[1], armHot[0]);
    }

    private void UpdateArms(float dt)
    {
        Vector2 bodyPos = body.position;
        BodyAxes(out var forward, out var back);
        float yaw = VisibleYaw, reach = ArmReach;
        int frame = Time.frameCount;
        for (int a = 0; a < ArmCount; a++)
        {
            shoulderWorld[a] = turning
                ? SpiderIK.W3(bodyPos, forward, back, layout.obl, yaw, Shoulder3(a))
                : (Vector2)body.TransformPoint(Vec(layout.shoulders, a));
            Vector2 target;
            float rate;
            int mode;   // 0 = 지수 보간, 1 = 일정 속도, 2 = 즉시
            if (frame - thrustFrame[a] <= 1)
            {
                target = thrustTip[a];
                rate = 0f;
                mode = 2;
            }
            else if (armTargetOn[a])
            {
                target = armTarget[a];
                rate = armTargetRate[a];
                mode = rate <= 0f ? 2 : 1;
            }
            else
            {
                target = DefaultArmTarget(a, bodyPos, forward, back, yaw, out rate);
                mode = 0;
            }
            target = SpiderIK.ClampReach(shoulderWorld[a], target, reach);
            Vector2 offset = target - bodyPos;
            armOffset[a] = mode switch
            {
                2 => offset,
                1 => Vector2.MoveTowards(armOffset[a], offset, rate * dt),
                _ => Vector2.Lerp(armOffset[a], offset, SpiderIK.Ease(rate, dt)),
            };
            wristWorld[a] = SpiderIK.ClampReach(shoulderWorld[a], bodyPos + armOffset[a], reach);
            armOffset[a] = wristWorld[a] - bodyPos;
        }
        armsReady = true;
    }

    private Vector2 DefaultArmTarget(int a, Vector2 bodyPos, Vector2 forward, Vector2 back, float yaw, out float rate)
    {
        Vector2 local;
        bool near = a == ArmNear;
        if (staggerStage == PursuerHealth.StaggerStage.Down)
        {
            local = new Vector2(near ? 2.45f : 2.05f, -rideCurrent + layout.sawRadius + .02f);
            rate = 10f;
        }
        else
        {
            switch (stance)
            {
                case Stance.Prep:
                    local = near ? new Vector2(2.55f, .85f) : new Vector2(2.25f, 1.2f);
                    rate = 18f;
                    break;
                case Stance.Raise:
                case Stance.Thrust:
                    local = near ? new Vector2(1.9f, 1f) : new Vector2(1.7f, 1.2f);
                    rate = 18f;
                    break;
                case Stance.Tuck:
                case Stance.Land:
                    local = near ? new Vector2(2.6f, -.1f) : new Vector2(2.4f, .2f);
                    rate = 22f;
                    break;
                case Stance.Grab:
                    var manager = GameManager.Instance;
                    if (manager != null && manager.Player != null)
                    {
                        rate = 26f;
                        return (Vector2)manager.Player.transform.position + (near ? new Vector2(0f, .5f) : new Vector2(.1f, -.4f));
                    }
                    local = near ? new Vector2(2.55f, .85f) : new Vector2(2.25f, 1.2f);
                    rate = 26f;
                    break;
                default:
                    local = Vec(layout.armRest, a);
                    rate = 12f;
                    break;
            }
        }
        if (turning) return SpiderIK.W3(bodyPos, forward, back, layout.obl, yaw, Unproject(local, Shoulder3(a).z));
        return body.TransformPoint(local);
    }

    // ===== 톱날·궤적·함정·케이블·불꽃 =====
    private void UpdateWeapons(float dt)
    {
        UpdateSaw(dt);
        UpdateSawTrail();
        UpdateStabTrails();
        UpdateTrap(dt);
        ApplyCable();
        UpdateSparks();
    }

    private void UpdateSaw(float dt)
    {
        float target = Saw switch
        {
            SawMode.Idle => layout.sawIdle,
            SawMode.Attack => layout.sawAttack,
            _ => layout.sawChase,
        };
        if (berserkLevel > 0) target = Mathf.Max(target, layout.sawBerserkMin * berserkBlend);
        if (staggerStage == PursuerHealth.StaggerStage.Down)
            sawSpeed = Mathf.Max(0f, sawSpeed - layout.sawStaggerDecel * dt);
        else if (staggerStage == PursuerHealth.StaggerStage.Reboot)
        {
            float reboot = Settings != null ? Mathf.Max(.05f, Settings.staggerRebootSeconds) : .7f;
            sawSpeed = Mathf.MoveTowards(sawSpeed, target, layout.sawChase / reboot * dt);
        }
        else sawSpeed += (target - sawSpeed) * SpiderIK.Ease(target > sawSpeed ? 6f : 3f, dt);
        sawAngle = Mathf.Repeat(sawAngle - sawSpeed * dt, 360f);
        if (parts.arms == null) return;
        for (int a = 0; a < ArmCount && a < parts.arms.Length; a++)
        {
            var spin = parts.arms[a] != null ? parts.arms[a].sawSpin : null;
            if (spin != null) spin.localRotation = Quaternion.Euler(0f, 0f, sawAngle + (a == ArmFar ? 9f : 0f));
        }
    }

    private void UpdateSawTrail()
    {
        var arm = parts.arms != null && parts.arms.Length > ArmNear ? parts.arms[ArmNear] : null;
        var trail = arm != null ? arm.sawTrail : null;
        if (trail == null) return;
        float alpha = Mathf.Clamp01((sawSpeed - 180f) / 900f);
        bool show = (Saw != SawMode.Idle || berserkLevel > 0) && alpha > .01f;
        if (!show)
        {
            HideTrail(trail);
            return;
        }
        float head = sawAngle + (arm.saw != null ? arm.saw.localEulerAngles.z : 0f) - trail.transform.localEulerAngles.z;
        float tail = head + sawSpeed * layout.sawTrailSeconds;
        trail.GetPropertyBlock(block);
        block.SetFloat(HeadId, head);
        block.SetFloat(TailId, tail);
        block.SetFloat(AlphaId, alpha);
        trail.SetPropertyBlock(block);
        mpbWrites++;
        if (!trail.enabled) trail.enabled = true;
    }

    private void UpdateStabTrails()
    {
        if (parts.arms == null) return;
        int frame = Time.frameCount;
        for (int a = 0; a < ArmCount && a < parts.arms.Length; a++)
        {
            var trail = parts.arms[a] != null ? parts.arms[a].stabTrail : null;
            if (trail == null) continue;
            float age = Time.time - thrustStartTime[a];
            float length = thrustLength[a];
            if (age < 0f || age >= StabTrailSeconds || length < .02f)
            {
                HideTrail(trail);
                continue;
            }
            Vector2 tip = thrustTip[a];
            Vector2 dir = tip - shoulderWorld[a];
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Forward;
            Vector2 center = tip - dir * (length * .5f);
            Transform node = trail.transform, parent = node.parent;
            Vector3 local = parent != null ? parent.InverseTransformPoint(center) : (Vector3)center;
            node.localPosition = new Vector3(local.x, local.y, node.localPosition.z);
            Vector2 localDir = parent != null ? (Vector2)parent.InverseTransformVector(dir) : dir;
            node.localRotation = Quaternion.Euler(0f, 0f, SpiderIK.Angle(localDir) - 90f);
            float width = stabWidth[a], quadLength = length + StabTrailMargin * 2f;
            if (trail.drawMode != SpriteDrawMode.Simple) trail.size = new Vector2(width, quadLength);
            trail.GetPropertyBlock(block);
            block.SetVector(QuadSizeId, new Vector4(width, quadLength, 0f, 0f));
            block.SetFloat(LengthId, length);
            block.SetFloat(AlphaId, 1f - age / StabTrailSeconds);
            block.SetFloat(TipScaleId, frame - thrustFrame[a] <= 1 && thrustExt[a] > .05f ? 1f : 0f);
            trail.SetPropertyBlock(block);
            mpbWrites++;
            if (!trail.enabled) trail.enabled = true;
        }
    }

    private void HideTrail(SpriteRenderer trail)
    {
        if (trail == null || !trail.enabled) return;
        block ??= new MaterialPropertyBlock();
        trail.GetPropertyBlock(block);
        block.SetFloat(AlphaId, 0f);
        trail.SetPropertyBlock(block);
        trail.enabled = false;
        mpbWrites++;
    }

    private void HideTrails()
    {
        if (parts == null || parts.arms == null) return;
        foreach (var arm in parts.arms)
        {
            if (arm == null) continue;
            HideTrail(arm.sawTrail);
            HideTrail(arm.stabTrail);
        }
        for (int a = 0; a < ArmCount; a++)
        {
            thrustStartTime[a] = float.NegativeInfinity;
            thrustLength[a] = 0f;
            thrustExt[a] = 0f;
        }
    }

    private void UpdateTrap(float dt)
    {
        float target;
        if (Staggered) target = 0f;
        else if (float.IsNaN(trapExtend)) target = .2f + .14f * Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * 2f * Time.time));
        else target = Mathf.Clamp01(trapExtend);
        trapCurrent = Mathf.Lerp(trapCurrent, target, SpiderIK.Ease(target > trapCurrent ? 30f : 6f, dt));
        ApplyTrap(trapCurrent);
        if (parts.waistGear != null)
        {
            if (staggerStage != PursuerHealth.StaggerStage.Down) waistAngle = Mathf.Repeat(waistAngle + 40f * dt, 360f);
            parts.waistGear.localRotation = Quaternion.Euler(0f, 0f, waistAngle);
        }
    }

    // 함정 펼침 e(0~1): Ram은 Sliced 높이로 늘이고(pivot 위쪽 — −y로 자람), 날 3개는 (−.38, −1) 방향으로 밀고, TrapGear는 e × 300° 돈다.
    private void ApplyTrap(float e)
    {
        float extend = e * layout.trapLen;
        if (parts.trapRam != null && ramSliced) parts.trapRam.size = new Vector2(ramBaseSize.x, ramBaseSize.y + extend);
        if (parts.blades != null)
        {
            Vector2 dir = new Vector2(-.38f, -1f).normalized * extend;
            for (int i = 0; i < parts.blades.Length && i < bladeBase.Length; i++)
                if (parts.blades[i] != null) parts.blades[i].localPosition = bladeBase[i] + (Vector3)dir;
        }
        if (parts.trapGear != null) parts.trapGear.localRotation = Quaternion.Euler(0f, 0f, e * 300f);
    }

    private void RestoreTrap()
    {
        if (parts == null || layout == null) return;
        trapCurrent = 0f;
        ApplyTrap(0f);
    }

    // 케이블: pivot이 아래(붙는 점)이고 +y로 길이만큼 그린다. 붙는 점 = 처음 자리(localPosition).
    private void ApplyCable()
    {
        var cable = parts != null ? parts.cable : null;
        if (cable == null) return;
        if (!cableOn || !ready)
        {
            if (cable.enabled) cable.enabled = false;
            return;
        }
        Transform node = cable.transform, parent = node.parent;
        Vector2 attach = parent != null ? (Vector2)parent.TransformPoint(cableBase) : (Vector2)node.position;
        Vector2 delta = cableAnchor - attach;
        float distance = delta.magnitude;
        if (distance < .05f)
        {
            if (cable.enabled) cable.enabled = false;
            return;
        }
        node.localPosition = cableBase;
        Vector2 localDir = parent != null ? (Vector2)parent.InverseTransformVector(delta) : delta;
        node.localRotation = Quaternion.Euler(0f, 0f, SpiderIK.Angle(localDir) - 90f);
        if (cableSliced) cable.size = new Vector2(cableBaseSize.x, distance);
        if (!cable.enabled) cable.enabled = true;
    }

    private void UpdateSparks()
    {
        bool want = (Sparks || berserkLevel > 0) && !Staggered && sawSpeed > 300f && sparkFeedback != null;
        float now = Time.time;
        if (!want || now < nextSpark) return;
        nextSpark = now + Mathf.Max(.02f, layout.sparkInterval) * UnityEngine.Random.Range(.5f, 1.5f);
        var player = FeedbackPlayer.Instance;
        if (player == null) return;
        int arm = UnityEngine.Random.value < .6f ? ArmNear : ArmFar;
        Vector2 dir = UnityEngine.Random.insideUnitCircle;
        dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : up;
        Vector2 point = SawCenterWorld(arm) + dir * layout.sawRadius;
        player.Play(sparkFeedback, new Vector3(point.x, point.y, BodyWorld.z), controller);
    }

    private void CaptureWeaponBases()
    {
        int count = parts.blades != null ? parts.blades.Length : 0;
        bladeBase = new Vector3[count];
        for (int i = 0; i < count; i++) bladeBase[i] = parts.blades[i] != null ? parts.blades[i].localPosition : Vector3.zero;
        if (parts.trapRam != null)
        {
            ramBaseSize = parts.trapRam.size;
            ramSliced = parts.trapRam.drawMode != SpriteDrawMode.Simple;
        }
        if (parts.cable != null)
        {
            cableBase = parts.cable.transform.localPosition;
            cableBaseSize = parts.cable.size;
            cableSliced = parts.cable.drawMode != SpriteDrawMode.Simple;
        }
        for (int a = 0; a < ArmCount; a++)
        {
            var trail = parts.arms != null && a < parts.arms.Length && parts.arms[a] != null ? parts.arms[a].stabTrail : null;
            if (trail == null) continue;
            if (trail.drawMode != SpriteDrawMode.Simple) stabWidth[a] = Mathf.Max(.05f, trail.size.x);
            else if (trail.sprite != null) stabWidth[a] = Mathf.Max(.05f, trail.sprite.bounds.size.x);
        }
    }

    // ===== 발광 =====
    private void ClassifyGlows()
    {
        glowSlots = parts.glows;
        int count = glowSlots != null ? glowSlots.Length : 0;
        glowBase = new float[count];
        glowLast = new float[count];
        glowColor = new Color[count];
        glowGroup = new byte[count];
        glowArm = new sbyte[count];
        glowSlit = new bool[count];
        for (int i = 0; i < count; i++)
        {
            var slot = glowSlots[i];
            var renderer = slot != null ? slot.renderer : null;
            glowLast[i] = float.NaN;
            glowArm[i] = -1;
            if (renderer == null) continue;
            glowBase[i] = slot.baseIntensity;
            glowColor[i] = slot.baseColor;
            var material = renderer.sharedMaterial;
            if (slot.baseIntensity <= 0f && material != null)
            {
                glowBase[i] = material.HasProperty(IntensityId) ? material.GetFloat(IntensityId) : 1f;
                if (material.HasProperty(EmissionColorId)) glowColor[i] = material.GetColor(EmissionColorId);
            }
            // 색을 비워 둔 슬롯(검정)은 재질 색을 쓴다(검게 꺼지지 않게).
            if (glowColor[i].maxColorComponent <= 0f && material != null && material.HasProperty(EmissionColorId))
                glowColor[i] = material.GetColor(EmissionColorId);
            Transform node = renderer.transform;
            if (slot.role == SpiderGlowRole.Core) glowGroup[i] = GlowCore;
            else if (parts.head != null && node.IsChildOf(parts.head)) glowGroup[i] = GlowHead;
            else if (UnderLimb(node)) glowGroup[i] = GlowLimb;
            else glowGroup[i] = GlowBody;
            if (parts.arms != null)
                for (int a = 0; a < parts.arms.Length && a < ArmCount; a++)
                    if (parts.arms[a] != null && parts.arms[a].root != null && node.IsChildOf(parts.arms[a].root)) glowArm[i] = (sbyte)a;
            glowSlit[i] = renderer.name.IndexOf("Slit", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    private bool UnderLimb(Transform node)
    {
        if (parts.legs != null)
            foreach (var leg in parts.legs)
                if (leg != null && leg.root != null && node.IsChildOf(leg.root)) return true;
        if (parts.arms != null)
            foreach (var arm in parts.arms)
                if (arm != null && arm.root != null && node.IsChildOf(arm.root)) return true;
        return false;
    }

    private void InvalidateGlowCache()
    {
        if (glowLast == null) return;
        for (int i = 0; i < glowLast.Length; i++) glowLast[i] = float.NaN;
    }

    private void UpdateGlow(float dt)
    {
        if (glowSlots == null || glowSlots.Length == 0) return;
        float now = Time.time;
        float stagger = layout.staggerGlowScale;
        if (staggerStage == PursuerHealth.StaggerStage.Down)
        {
            levelLimb = levelBody = stagger;
            levelCore = Mathf.Repeat(staggerTime * layout.coreBlinkHz, 1f) < .5f ? .6f : .1f;
            levelHead = levelSlit = Mathf.PerlinNoise(now * 9f, 3.1f) > .5f ? .35f : .12f;
        }
        else if (staggerStage == PursuerHealth.StaggerStage.Reboot)
        {
            // 다리 → 몸 → 코어 → 슬릿 순서로 다시 켠다.
            float k = rebootProgress;
            levelLimb = stagger + (1f - stagger) * SpiderIK.Smooth(k / .25f);
            levelBody = levelHead = stagger + (1f - stagger) * SpiderIK.Smooth((k - .25f) / .25f);
            levelCore = k > .5f ? 1f : .15f;
            levelSlit = k > .75f ? 1f : .2f;
        }
        else
        {
            float e = SpiderIK.Ease(8f, dt);
            levelLimb = Mathf.Lerp(levelLimb, 1f, e);
            levelBody = Mathf.Lerp(levelBody, 1f, e);
            levelCore = Mathf.Lerp(levelCore, 1f, e);
            levelHead = Mathf.Lerp(levelHead, 1f, e);
            levelSlit = Mathf.Lerp(levelSlit, 1f, e);
        }

        float b = berserkBlend;
        float danger = Danger ? layout.dangerGlowScale : 1f;
        float red = (1f + (layout.berserkRedScale - 1f) * b) * danger;
        float pulseHz = Mathf.Lerp(1.2f, layout.berserkCorePulseHz, b);
        float core = 1f + Mathf.Lerp(.12f, .25f, b) * Mathf.Sin(2f * Mathf.PI * pulseHz * now);
        if (coreBlink && Mathf.Repeat((now - coreBlinkStart) * layout.coreBlinkHz, 1f) < .5f) core *= .25f;
        if (turning) core *= Mathf.Max(0f, Mathf.Cos(VisibleYaw * Mathf.Deg2Rad));

        for (int i = 0; i < glowSlots.Length; i++)
        {
            var slot = glowSlots[i];
            var renderer = slot != null ? slot.renderer : null;
            if (renderer == null) continue;
            float role = slot.role switch
            {
                SpiderGlowRole.Red => red * (glowSlit[i] ? Mathf.Lerp(1f, 1.3f, heat) : 1f),
                SpiderGlowRole.Seam or SpiderGlowRole.Light => danger,
                SpiderGlowRole.Hot => Mathf.Lerp(.75f, 1f, Mathf.Max(heat, glowArm[i] >= 0 && armHot[glowArm[i]] ? 1f : 0f)),
                SpiderGlowRole.Core => core,
                _ => 1f,
            };
            float level = glowGroup[i] switch
            {
                GlowLimb => levelLimb,
                GlowCore => levelCore,
                GlowHead => glowSlit[i] ? levelSlit : levelHead,
                _ => levelBody,
            };
            float value = glowBase[i] * role * level;
            if (Mathf.Abs(value - glowLast[i]) < 1e-3f) continue;
            glowLast[i] = value;
            renderer.GetPropertyBlock(block);
            block.SetColor(EmissionColorId, glowColor[i]);
            block.SetFloat(IntensityId, value);
            renderer.SetPropertyBlock(block);
            mpbWrites++;
        }
    }
}
