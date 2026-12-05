using System;
using UnityEngine;

// 헤비 펜서(HeavyFencer) 2차(2026-12-04) 공격 자세 한 장.
// - 손: 어깨를 중심으로 한 수평 각(handYaw)·높이 각(handPitch)·팔 길이 비율(handReach). FencerRig의 두 관절 IK가 팔꿈치를 구한다.
// - 큰 검: 3D 방향(휘두르는 면 각도 bladeSwing·면 기울기 bladeTilt·면을 화면에서 돌리는 bladePitch). 면 각도는 연속값이라 360도를 넘겨 돌 수 있다.
// - 몸(Rig): 오프셋·기울기.
// 패턴은 키 자세 사이를 손·칼·몸마다 다른 빠르기로 섞는다(Blend). 손이 먼저 가고 칼이 늦게 따라와 타격 순간에 따라잡게 하면
// 어깨 → 팔꿈치 → 손목 → 칼끝 순서로 힘이 전해지는 무거운 휘두르기가 된다.
[Serializable]
public struct HeavyFencerPose
{
    [Tooltip("손: 어깨 기준 수평 각(도). 0 = 앞, 90 = 화면 쪽, 180 = 뒤, -90 = 화면 안쪽")]
    public float handYaw;
    [Tooltip("손: 어깨 기준 높이 각(도, + = 위)")]
    public float handPitch;
    [Tooltip("손: 팔 길이 비율(1 = 팔을 다 폄)")]
    [Range(.3f, 1f)] public float handReach;
    [Tooltip("큰 검: 휘두르는 면 각도(도). 0 = 위, 90 = 앞, 180 = 아래(면이 기울면 화면 쪽), -90 = 뒤. 연속값이라 -270도 앞이다.")]
    public float bladeSwing;
    [Tooltip("큰 검: 휘두르는 면 기울기(도). 0 = 화면 평면(세로 베기), 90 = 수평면(가로 베기)")]
    public float bladeTilt;
    [Tooltip("큰 검: 휘두르는 면을 화면에서 돌리는 각도(도, + = 앞쪽이 위로)")]
    public float bladePitch;
    [Tooltip("몸(Rig) 오프셋(칸, x = 앞, y = 위)")]
    public Vector2 bodyOffset;
    [Tooltip("몸 기울기(도, + = 뒤로 젖힘, - = 앞으로 숙임)")]
    public float lean;

    public HeavyFencerPose(float handYaw, float handPitch, float handReach, float bladeSwing, float bladeTilt, float bladePitch,
        Vector2 bodyOffset, float lean)
    {
        this.handYaw = handYaw;
        this.handPitch = handPitch;
        this.handReach = handReach;
        this.bladeSwing = bladeSwing;
        this.bladeTilt = bladeTilt;
        this.bladePitch = bladePitch;
        this.bodyOffset = bodyOffset;
        this.lean = lean;
    }

    /// <summary>a → b를 손·칼·몸 비율을 따로 주어 섞는다(값 그대로 보간 — 면 각도·수평 각은 연속값).</summary>
    public static HeavyFencerPose Blend(HeavyFencerPose a, HeavyFencerPose b, float hand, float blade, float body) => new(
        Mathf.LerpUnclamped(a.handYaw, b.handYaw, hand),
        Mathf.LerpUnclamped(a.handPitch, b.handPitch, hand),
        Mathf.LerpUnclamped(a.handReach, b.handReach, hand),
        Mathf.LerpUnclamped(a.bladeSwing, b.bladeSwing, blade),
        Mathf.LerpUnclamped(a.bladeTilt, b.bladeTilt, blade),
        Mathf.LerpUnclamped(a.bladePitch, b.bladePitch, blade),
        Vector2.LerpUnclamped(a.bodyOffset, b.bodyOffset, body),
        Mathf.LerpUnclamped(a.lean, b.lean, body));

    /// <summary>큰 검 3D 방향(오른쪽을 볼 때 x = 앞, y = 위, z = 화면 쪽).</summary>
    public Vector3 BladeDirection => Direction(bladeSwing, bladeTilt, bladePitch);

    /// <summary>휘두르는 면 각도·기울기(FencerSlashComboAbility.Direction)로 만든 방향을 화면에서 pitch도 돌린다.</summary>
    public static Vector3 Direction(float swing, float tilt, float pitch)
    {
        Vector3 d = FencerSlashComboAbility.Direction(swing, tilt);
        if (Mathf.Abs(pitch) < 1e-4f) return d;
        float p = pitch * Mathf.Deg2Rad, cos = Mathf.Cos(p), sin = Mathf.Sin(p);
        return new Vector3(d.x * cos - d.y * sin, d.x * sin + d.y * cos, d.z);
    }

    /// <summary>이 자세의 손 목표(Model 좌표 3D).</summary>
    public Vector3 HandTarget(FencerRig rig) => rig.HandAround(handYaw, handPitch, handReach);

    /// <summary>rig에 자세를 건다: 손 직접 지정(IK), 큰 검 3D 방향(3D 모드·직접 각도), 몸 오프셋·기울기.</summary>
    public void Apply(FencerRig rig)
    {
        rig.HandDirect = true;
        rig.HandTarget3D = HandTarget(rig);
        rig.BladeDirect = true;
        rig.Blade3D = true;
        rig.BladeDirection3D = BladeDirection;
        rig.BodyOffset = bodyOffset;
        rig.ExtraLean = lean;
    }

    /// <summary>기본 자세: 기본 손 자리, 큰 검은 기본 각도(화면 평면), 몸 제자리.</summary>
    public static HeavyFencerPose Rest(FencerRig rig)
    {
        Vector3 hand = rig.RestHandAngles();
        return new HeavyFencerPose(hand.x, hand.y, hand.z, -rig.RestBladeAngle, 0f, 0f, Vector2.zero, 0f);
    }

    /// <summary>지금 보이는 자세: 마지막 자세 적용의 손, 화면 평면의 큰 검 각도, 패턴이 준 몸 오프셋·기울기.</summary>
    public static HeavyFencerPose Current(FencerRig rig)
    {
        Vector3 hand = HandAngles(rig, rig.HandLocal3D);
        return new HeavyFencerPose(hand.x, hand.y, hand.z, -Mathf.DeltaAngle(0f, rig.BladeAngle), 0f, 0f, rig.BodyOffset, rig.ExtraLean);
    }

    /// <summary>손 자리(Model 좌표 3D)를 어깨 기준 수평 각·높이 각(도)·팔 길이 비율로 바꾼다.</summary>
    public static Vector3 HandAngles(FencerRig rig, Vector3 hand)
    {
        Vector3 delta = hand - rig.ShoulderLocal3D;
        float length = delta.magnitude;
        if (length < 1e-5f || rig.ArmLength <= 0f) return new Vector3(0f, 0f, .5f);
        return new Vector3(Mathf.Atan2(delta.z, delta.x) * Mathf.Rad2Deg, Mathf.Asin(Mathf.Clamp(delta.y / length, -1f, 1f)) * Mathf.Rad2Deg,
            length / rig.ArmLength);
    }

    /// <summary>from 수평 각을 to에서 180도 안쪽으로 옮긴다(섞을 때 손이 먼 길로 돌지 않게).</summary>
    public static float NearestYaw(float from, float to) => to + Mathf.DeltaAngle(to, from);

    /// <summary>
    /// 이 자세에서 보이는 큰 검 칼날(손 기준 inner~reach칸, 투영한 길이 비율을 곱함)을 덮는 판정 상자(월드 중심·크기·각도)와
    /// 칼의 화면 방향(Model 좌표 — x가 +면 앞을 가리킴)을 구한다. 샘플 시각의 몸 오프셋·기울기도 판정에 적용한다.
    /// </summary>
    public void BladeBox(FencerRig rig, float inner, float reach, float thickness,
        out Vector2 center, out Vector2 size, out float angle, out Vector2 localDirection)
        => BladeBoxFor(rig, HandTarget(rig), BladeDirection, bodyOffset, lean, inner, reach, thickness, out center, out size, out angle, out localDirection);

    /// <summary>
    /// 손 목표(Model 3D)·큰 검 3D 방향·몸 오프셋·기울기로 보이는 칼날 판정 상자를 구한다(BladeBox와 같은 규칙 — 키 자세가 아닌
    /// 궤도면 휘두르기 같은 직접 자세에도 쓴다).
    /// </summary>
    public static void BladeBoxFor(FencerRig rig, Vector3 handTarget, Vector3 bladeDirection, Vector2 bodyOffset, float lean,
        float inner, float reach, float thickness, out Vector2 center, out Vector2 size, out float angle, out Vector2 localDirection)
    {
        rig.SolveArm(handTarget, out Vector3 hand, out _);
        float bladeAngle = rig.ProjectBlade(bladeDirection, rig.BladeAngle, out float length, out _);
        localDirection = FencerRig.BladeLocalDirection(bladeAngle);
        float near = inner * length, far = reach * length;
        // 프레임 사이에 삽입한 자세가 팔과 칼뿐 아니라 몸의 높이까지 다시 따라가야 빠른 베기를 놓치지 않는다.
        Quaternion bodyTurn = Quaternion.Euler(0f, 0f, lean - rig.ExtraLean);
        Vector2 bodyDelta = bodyOffset - rig.BodyOffset;
        bodyDelta.x *= Mathf.Sign(rig.ModelDirection(Vector2.right).x);
        Vector2 centerLocal = new Vector2(hand.x, hand.y) + localDirection * ((near + far) * .5f);
        center = rig.ModelPoint((Vector2)(bodyTurn * centerLocal)) + bodyDelta;
        size = new Vector2(Mathf.Max(.05f, far - near), thickness);
        Vector2 world = rig.ModelDirection((Vector2)(bodyTurn * localDirection));
        angle = Mathf.Atan2(world.y, world.x) * Mathf.Rad2Deg;
    }

    /// <summary>이 자세의 큰 검 칼끝(Model 좌표 2D, 투영한 길이).</summary>
    public Vector2 TipLocal(FencerRig rig)
    {
        rig.SolveArm(HandTarget(rig), out Vector3 hand, out _);
        float bladeAngle = rig.ProjectBlade(BladeDirection, rig.BladeAngle, out float length, out _);
        return new Vector2(hand.x, hand.y) + FencerRig.BladeLocalDirection(bladeAngle) * (rig.BladeReach * length);
    }
}
