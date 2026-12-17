using UnityEngine;

// 정다각형 몸체가 진행 방향 아래 모서리를 축으로 한 면씩(정사각형 90도, 정삼각형 120도) 넘어가는 모습을 보여 주는 표시 전용 컴포넌트다.
// 순찰 패턴이 한 번 넘어가기를 시작할 때 출발 위치와 방향을 알려 주면, 실제 수평 이동 거리(motionSource)에서
// 넘어간 각도를 거꾸로 계산해 외형 루트(tumbleTarget)를 돌리고 들어 올린다.
// 각도가 실제 위치에서 나오므로 물리 이동이 막히거나 늦어도 축 모서리는 바닥의 한 점에 고정되어 미끄러지지 않는다.
// 물리 위치와 충돌 상자는 바꾸지 않는다. tumbleTarget은 Animator가 기록하지 않는 Transform(Model의 부모)이어야 한다.
// tumbleTarget의 원점은 몸체의 무게중심이어야 한다. 처음 놓인 로컬 위치(정삼각형은 충돌 상자 가운데보다 아래)를 기준으로 들어 올린다.
public class EnemyTumbleVisual : MonoBehaviour
{
    [Tooltip("회전·들림을 적용할 외형 루트입니다. Animator가 기록하지 않는 Transform(Model의 부모)이어야 합니다.")]
    [SerializeField] private Transform tumbleTarget;
    [Tooltip("이동 거리를 읽는 Transform(적 루트)입니다. 비워 두면 이 컴포넌트의 Transform을 사용합니다.")]
    [SerializeField] private Transform motionSource;

    private bool stepping;
    private float stepStartX;
    private float size = 1f;
    private int sides = 4;
    private int direction = 1;
    private Vector3 restPosition;
    private bool restCaptured;

    public bool IsStepping => stepping;
    // 이번에 넘어간 각도(도). 0은 바닥에 놓인 자세, 90은 다음 면이 바닥에 닿은 자세다.
    public float Angle { get; private set; }

    private Transform Source => motionSource != null ? motionSource : transform;

    private void Awake() => CaptureRest();

    // Pool에서 다시 꺼내면 바닥에 놓인 자세부터 시작한다.
    private void OnEnable() => EndStep();

    private void CaptureRest()
    {
        if (restCaptured || tumbleTarget == null)
            return;
        restPosition = tumbleTarget.localPosition;
        restCaptured = true;
    }

    public void BeginStep(float startX, int stepDirection, float tumbleSize, int polygonSides = 4)
    {
        stepping = true;
        stepStartX = startX;
        direction = stepDirection >= 0 ? 1 : -1;
        size = Mathf.Max(0.01f, tumbleSize);
        sides = Mathf.Max(3, polygonSides);
        Apply(0f);
    }

    public void EndStep()
    {
        stepping = false;
        Apply(0f);
    }

    private void LateUpdate()
    {
        if (!stepping)
            return;

        // 이번 프레임의 물리 이동이 끝난 실제 위치로 각도를 구한다.
        float offset = (Source.position.x - stepStartX) * direction;
        Apply(AngleFromOffset(size, offset, sides));
    }

    private void Apply(float angle)
    {
        Angle = angle;
        if (tumbleTarget == null)
            return;
        CaptureRest();

        // 오른쪽으로 넘어가면 시계 방향(월드 Z 음수)으로 돈다.
        // 부모(FacingObject)가 좌우 반전되면 로컬 회전이 화면에서 반대로 보이므로 부호를 맞춘다.
        Transform parent = tumbleTarget.parent;
        float mirror = parent != null && parent.lossyScale.x * parent.lossyScale.y < 0f ? -1f : 1f;
        tumbleTarget.localRotation = Quaternion.Euler(0f, 0f, -angle * direction * mirror);
        tumbleTarget.localPosition = restPosition + new Vector3(0f, Lift(size, angle, sides), 0f);
    }

    // ===== 모서리 축 회전의 기하 =====
    // 한 변 s인 정n각형이 앞쪽 아래 모서리를 축으로 θ만큼 넘어가면 무게중심은 그 모서리를 중심으로 반지름 R = s / (2·sin(180도/n))인 원을 따라간다.
    // 바닥에 놓였을 때 축에서 무게중심을 보는 각을 수평에서 α = 90도 - 180도/n(정사각형 45도, 정삼각형 30도)라 하면
    // 수평 이동은 R·(cos α - cos(α + θ)), 높이 변화는 R·(sin(α + θ) - sin α)이고, 한 면을 넘어가는 각은 360도/n, 꼭대기는 180도/n이다.
    // 정사각형(n = 4)은 기존 식 s/2·(1 + sinθ - cosθ), s/2·(sinθ + cosθ - 1)을 그대로 쓴다(Jumper·Bulwark 값이 바뀌지 않게).

    /// <summary>한 면을 넘어가는 각도(도). 정사각형 90, 정삼각형 120.</summary>
    public static float StepAngle(int sides) => 360f / Mathf.Max(3, sides);

    /// <summary>무게중심이 축 바로 위에 오는 꼭대기 각도(도). 정사각형 45, 정삼각형 60.</summary>
    public static float TopAngle(int sides) => 180f / Mathf.Max(3, sides);

    private static float Circumradius(float size, int sides) => size / (2f * Mathf.Sin(Mathf.PI / Mathf.Max(3, sides)));

    private static float RestAngle(int sides) => (90f - TopAngle(sides)) * Mathf.Deg2Rad;

    // 넘어간 각도(도) → 중심의 수평 이동(칸). 0도에서 0, 한 면(360도/n)에서 한 변이다.
    public static float ForwardOffset(float size, float angle, int sides = 4)
    {
        float radians = angle * Mathf.Deg2Rad;
        if (sides == 4)
            return size * 0.5f * (1f + Mathf.Sin(radians) - Mathf.Cos(radians));
        float alpha = RestAngle(sides);
        return Circumradius(size, sides) * (Mathf.Cos(alpha) - Mathf.Cos(alpha + radians));
    }

    // 중심의 수평 이동(칸) → 넘어간 각도(도). 0~한 변 밖의 값은 0~한 면 각도로 자른다.
    // 정사각형: sinθ - cosθ = √2·sin(θ - 45도)이므로 θ = 45도 + asin((2d/s - 1) / √2)이다.
    public static float AngleFromOffset(float size, float offset, int sides = 4)
    {
        if (sides == 4)
        {
            float normalized = Mathf.Clamp(2f * offset / size - 1f, -1f, 1f);
            return 45f + Mathf.Asin(normalized / Mathf.Sqrt(2f)) * Mathf.Rad2Deg;
        }
        float alpha = RestAngle(sides);
        float d = Mathf.Clamp(offset, 0f, size);
        float c = Mathf.Clamp(Mathf.Cos(alpha) - d / Circumradius(size, sides), -1f, 1f);
        return Mathf.Clamp((Mathf.Acos(c) - alpha) * Mathf.Rad2Deg, 0f, StepAngle(sides));
    }

    // 넘어간 각도(도) → 바닥에 놓였을 때보다 중심이 높아진 거리(칸). 꼭대기에서 가장 높다(정사각형 s·(√2 - 1)/2).
    public static float Lift(float size, float angle, int sides = 4)
    {
        float radians = angle * Mathf.Deg2Rad;
        if (sides == 4)
            return size * 0.5f * (Mathf.Sin(radians) + Mathf.Cos(radians) - 1f);
        float alpha = RestAngle(sides);
        return Circumradius(size, sides) * (Mathf.Sin(alpha + radians) - Mathf.Sin(alpha));
    }

    // 모서리 축 회전의 각가속도 계수(1/초², 중력 g를 곱하고 sin(각도 - 꼭대기 각)을 곱해 쓴다).
    // 고른 정n각형 판의 무게중심 관성은 m·R²·(1 + 2cos²(180도/n))/6이고, 모서리 축은 평행축 정리로 m·R²을 더한다.
    // 계수 = R / (R²·(7 + 2cos²(180도/n))/6). 정사각형은 3 / (2√2·s)다.
    public static float CornerGravityRate(float size, int sides = 4)
    {
        if (sides == 4)
            return 3f / (2f * Mathf.Sqrt(2f) * size);
        float r = Circumradius(size, sides);
        float c = Mathf.Cos(Mathf.PI / Mathf.Max(3, sides));
        return 6f / (r * (7f + 2f * c * c));
    }

    // 앞쪽 아래 모서리(축)에서 위로 이어지는 앞 변의 끝이 축보다 앞으로 나가는 거리가 gap이 되는 각도(도).
    // 앞 변은 수평에서 360도/n만큼 서 있으므로 끝의 수평 위치는 s·cos(360도/n - θ)다. 정사각형은 asin(gap / s)다.
    public static float FrontReachAngle(float size, float gap, int sides = 4)
    {
        float ratio = Mathf.Clamp01(gap / size);
        if (sides == 4)
            return Mathf.Asin(ratio) * Mathf.Rad2Deg;
        return Mathf.Max(0f, StepAngle(sides) - Mathf.Acos(ratio) * Mathf.Rad2Deg);
    }
}
