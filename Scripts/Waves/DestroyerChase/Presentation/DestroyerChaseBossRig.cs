using UnityEngine;

/// <summary>
/// 추격하는 Destroyer의 몸을 부품 그림으로 조립한다. 규칙이 놓은 마디(고정 틱)를 화면 주사율에 맞춰 이은 뒤 ChaseBossLife로 생기를 더한다.
/// 그리는 순서는 꼬리 → 관절 → 톱날 → 드럼·장갑 → 마디 빛 → 머리 → 눈·목 안쪽 빛이고, 지형 속 부분은 지형 뒤에 따로 둔다.
/// </summary>
public sealed class DestroyerChaseBossRig : MonoBehaviour
{
    private const float SawHeight = 1.22f;
    private static readonly Vector2 EyeSpot = new(-0.5f, 0.28f), CoreSpot = new(0.8f, 0f);
    /// <summary>한 틱에 이보다 멀리 옮겨 간 마디는 사이를 잇지 않는다.</summary>
    private const float JumpDistance = 1.5f;
    /// <summary>이웃한 드럼의 무늬를 어긋나게 하는 장수.</summary>
    private const int DrumStagger = 9;
    /// <summary>레이저 예고가 다 차오르는 시간과, 옥상에 선 뒤 스스로 으르렁대기 시작하는 때.</summary>
    private const float ChargeTime = 0.6f, StandingGrowlAfter = 2.6f;

    private sealed class Segment
    {
        public Transform root, plate, saw;
        public SpriteRenderer drum, plateRenderer, sawRenderer;
        public float scale;
    }

    private DestroyerChaseSimulation sim;
    private DestroyerChaseBossArtSO art;
    private Segment[] segments;
    private Transform[] joints;
    private SpriteRenderer[] jointRenderers;
    private Transform tail, head;
    private SpriteRenderer tailRenderer, headRenderer;
    private ChaseMeshBuilder lights, face;
    private MeshRenderer lightRenderer, faceRenderer;
    private int plateOrder, lightOrder, headOrder;

    private double[] beforeX, beforeY;
    private double beforeAngle;
    private bool hasBefore;

    public ChaseBossPose Pose { get; private set; }
    public ChaseBossLife Life { get; private set; }

    /// <summary>방금 스스로 으르렁댔다(길이, 세기).</summary>
    public event System.Action<float, float> Growled;

    public void Configure(DestroyerChaseSimulation simulation, DestroyerChaseBossArtSO bossArt, Material effectMaterial)
    {
        sim = simulation;
        art = bossArt;
        int n = sim.Boss.Segments.Length;
        beforeX = new double[n + 1];
        beforeY = new double[n + 1];

        // 순서 번호: 꼬리 0, 관절 1~, 톱날, 드럼·장갑(꼬리 쪽부터 두 칸씩), 마디 빛, 머리, 얼굴 빛
        tailRenderer = Part("Tail", transform, art.tail[0], art.partMaterial);
        tail = tailRenderer.transform;
        joints = new Transform[n + 1];
        jointRenderers = new SpriteRenderer[n + 1];
        for (int i = 0; i <= n; i++)
        {
            jointRenderers[i] = Part("Joint", transform, art.joint, art.partMaterial);
            joints[i] = jointRenderers[i].transform;
            float s = i == 0 ? 0.92f : i == n ? (float)sim.Boss.Segments[n - 1].scale * 0.85f : (float)System.Math.Min(sim.Boss.Segments[i - 1].scale, sim.Boss.Segments[i].scale);
            joints[i].localScale = new Vector3(s, s, 1);
        }
        segments = new Segment[n];
        for (int i = 0; i < n; i++)
        {
            ChaseBodySegment data = sim.Boss.Segments[i];
            var segment = new Segment { root = new GameObject($"Segment {i}").transform, scale = (float)data.scale };
            segment.root.SetParent(transform, false);
            segment.drum = Part("Drum", segment.root, art.drum[0], art.partMaterial);
            segment.plateRenderer = Part("Plate", segment.root, data.saw ? art.plateSaw : art.platePlain, art.partMaterial);
            segment.plate = segment.plateRenderer.transform;
            if (data.saw)
            {
                segment.sawRenderer = Part("Saw", transform, art.saw, art.partMaterial);
                segment.saw = segment.sawRenderer.transform;
                segment.saw.localScale = new Vector3(segment.scale, segment.scale, 1);
            }
            segments[i] = segment;
        }
        plateOrder = 2 + n + n;
        lightOrder = plateOrder + n * 2;
        headOrder = lightOrder + 1;
        head = new GameObject("Head").transform;
        head.SetParent(transform, false);
        headRenderer = Part("Head", head, art.headSpin[0], art.headMaterial);
        headRenderer.transform.localPosition = new Vector3(-(float)DestroyerChaseBoss.HeadJointX, 0, 0);

        var bounds = ChaseMeshBuilder.RoomBounds(sim.Course);
        lights = new ChaseMeshBuilder("ChaseBossLights", bounds, 24);
        lightRenderer = lights.CreateRenderer("Lights", transform, effectMaterial, 0, DestroyerChaseSorting.BossFront + lightOrder);
        face = new ChaseMeshBuilder("ChaseBossFace", bounds, 4);
        faceRenderer = face.CreateRenderer("Face Light", transform, effectMaterial, 0, DestroyerChaseSorting.BossFront + headOrder + 1);
        ResetPose();
    }

    private void OnDestroy()
    {
        lights?.Dispose();
        face?.Dispose();
    }

    private static SpriteRenderer Part(string name, Transform parent, Sprite sprite, Material material)
    {
        var node = new GameObject(name);
        node.transform.SetParent(parent, false);
        var renderer = node.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sharedMaterial = material;
        renderer.enabled = false;
        return renderer;
    }

    // ------------------------------------------------------------------ 자세

    /// <summary>되돌아온 직후처럼 보스가 새 자리에 놓였을 때.</summary>
    public void ResetPose()
    {
        hasBefore = false;
        Pose = new ChaseBossPose(sim.Boss.Segments.Length);
        Life = new ChaseBossLife(sim.Boss.Segments.Length);
        Life.Growled += (duration, amount) => Growled?.Invoke(duration, amount);
    }

    /// <summary>규칙을 한 틱 진행하기 직전에 부른다.</summary>
    public void Remember()
    {
        DestroyerChaseBoss boss = sim.Boss;
        System.Array.Copy(boss.NodeX, beforeX, beforeX.Length);
        System.Array.Copy(boss.NodeY, beforeY, beforeY.Length);
        beforeAngle = boss.HeadAngle;
        hasBefore = true;
    }

    /// <summary>alpha는 마지막 틱에서 다음 틱까지 지나온 정도(0~1).</summary>
    public void Present(float alpha, float deltaTime)
    {
        Interpolate(alpha);
        Life.Update(ReadLife(), deltaTime);
        Life.Apply(Pose);
        Place();
    }

    private void Interpolate(float alpha)
    {
        DestroyerChaseBoss boss = sim.Boss;
        int n = Pose.segments;
        for (int i = 0; i <= n; i++)
        {
            double x = boss.NodeX[i], y = boss.NodeY[i];
            bool far = !hasBefore || System.Math.Abs(beforeX[i] - x) + System.Math.Abs(beforeY[i] - y) > JumpDistance;
            Pose.x[i] = (float)(far ? x : DestroyerChaseMath.Lerp(beforeX[i], x, alpha));
            Pose.y[i] = (float)(far ? y : DestroyerChaseMath.Lerp(beforeY[i], y, alpha));
            Pose.layers[i] = boss.NodeLayers[i];
        }
        for (int i = 0; i < n; i++)
        {
            if (Pose.layers[i] == ChaseNodeLayer.Hidden || Pose.layers[i + 1] == ChaseNodeLayer.Hidden) continue;
            Pose.angles[i] = Mathf.Atan2(Pose.y[i] - Pose.y[i + 1], Pose.x[i] - Pose.x[i + 1]);
            Pose.flips[i] = Flip(Pose.angles[i], Pose.flips[i]);
        }
        double angle = boss.HeadAngle;
        Pose.headAngle = (float)(hasBefore ? beforeAngle + DestroyerChaseMath.AngleDelta(angle, beforeAngle) * alpha : angle);
        Pose.headFlip = Flip((float)angle, Pose.headFlip);
        Pose.headHidden = boss.hidden;
    }

    // 등이 위로 오게 뒤집는다. 세로로 오를 때 앞뒤로 자꾸 바뀌지 않게 여유를 둔다.
    private static float Flip(float angle, float current)
    {
        float c = Mathf.Cos(angle);
        return c > 0.3f ? 1f : c < -0.3f ? -1f : current;
    }

    /// <summary>쫓다가 느려졌다: 멈칫하거나 늦추는 동안 드릴을 헛돌리며 버둥거린다. 숨었거나 포효·레이저 중이면 아니다.</summary>
    public bool Straining
    {
        get
        {
            DestroyerChaseBoss boss = sim.Boss;
            return sim.Phase == ChasePhase.Run && !boss.hidden && boss.roarTime < 0 && sim.Beam == null && boss.mode != ChaseBossMode.Intro
                && (sim.Sequence == null || !sim.Sequence.Braced);
        }
    }

    private ChaseLifeInput ReadLife()
    {
        DestroyerChaseBoss boss = sim.Boss;
        ChaseBeam beam = sim.Beam;
        bool standing = sim.Phase == ChasePhase.Finale && sim.Sequence is ChaseRooftopSequence { Stage: 2 };
        bool arriving = sim.Phase == ChasePhase.Intro || boss.mode == ChaseBossMode.Descend;
        bool warned = beam != null && beam.stage == ChaseBeamStage.Warning;
        return new ChaseLifeInput
        {
            speed = (float)boss.speed, open = (float)boss.open,
            beam = beam == null ? 0 : beam.Firing ? 2 : warned ? 1 : 0,
            charge = warned ? Mathf.Clamp01((float)beam.time / ChargeTime) : 0f,
            rev = sim.Sequence != null ? (float)sim.Sequence.DrillRev : 0f,
            straining = Straining,
            wide = standing ? 1f : arriving ? 0.45f : 0f,
            bitten = sim.Phase == ChasePhase.Caught && sim.CatchCause == ChaseHitCause.Bite,
            idleInterval = standing && sim.Sequence.Elapsed > StandingGrowlAfter ? 3f : 0f, idleAmount = 0.55f, idleDuration = 0.8f,
        };
    }

    // ------------------------------------------------------------------ 부품 놓기

    private static void Show(SpriteRenderer renderer, ChaseNodeLayer layer, int order)
    {
        bool visible = layer != ChaseNodeLayer.Hidden;
        if (renderer.enabled != visible) renderer.enabled = visible;
        if (!visible) return;
        int value = (layer == ChaseNodeLayer.Buried ? DestroyerChaseSorting.BossBuried : DestroyerChaseSorting.BossFront) + order;
        if (renderer.sortingOrder != value) renderer.sortingOrder = value;
    }

    private static void Put(Transform target, Vector2 position, float angle) =>
        target.SetLocalPositionAndRotation(position, Quaternion.Euler(0, 0, angle * Mathf.Rad2Deg));

    private ChaseNodeLayer SegmentLayer(int i)
    {
        ChaseNodeLayer a = Pose.layers[i], b = Pose.layers[i + 1];
        if (a == ChaseNodeLayer.Hidden || b == ChaseNodeLayer.Hidden) return ChaseNodeLayer.Hidden;
        return a == ChaseNodeLayer.Buried || b == ChaseNodeLayer.Buried ? ChaseNodeLayer.Buried : ChaseNodeLayer.Front;
    }

    private void Place()
    {
        int n = Pose.segments;
        lights.Clear();
        Show(tailRenderer, Pose.layers[n], 0);
        if (tailRenderer.enabled)
        {
            SetSprite(tailRenderer, art.tail[DestroyerChaseBossArtSO.Frame(Life.TailPhase, DestroyerChaseBossArtSO.PartFrames)]);
            Put(tail, new Vector2(Pose.x[n], Pose.y[n]), Pose.angles[n - 1]);
            tail.localScale = new Vector3(1, Pose.flips[n - 1], 1);
        }
        for (int i = 0; i <= n; i++)
        {
            Show(jointRenderers[i], Pose.layers[i], 1 + n - i);
            if (!jointRenderers[i].enabled) continue;
            var at = new Vector2(Pose.x[i], Pose.y[i]);
            Put(joints[i], at, ChaseBossLife.NodeAngle(Pose, i));
            if (i > 0 && Pose.layers[i] == ChaseNodeLayer.Front && Life.Light[i] > 0.02f)
                lights.Disc(at, 1.15f * segments[Mathf.Min(i, n - 1)].scale, ChaseMeshBuilder.Fade(new Color32(255, 96, 34, 255), 0.42f * Life.Light[i]), ChaseMeshBuilder.Fill.Glow, true);
        }
        int drumFrame = DestroyerChaseBossArtSO.Frame(Life.DrumPhase, DestroyerChaseBossArtSO.PartFrames);
        for (int i = 0; i < n; i++)
        {
            Segment segment = segments[i];
            ChaseNodeLayer layer = SegmentLayer(i);
            int order = plateOrder + (n - 1 - i) * 2;
            Show(segment.drum, layer, order);
            Show(segment.plateRenderer, layer, order + 1);
            if (segment.sawRenderer != null) Show(segment.sawRenderer, layer, 2 + n + n - 1 - i);
            if (layer == ChaseNodeLayer.Hidden) continue;
            float angle = Pose.angles[i], flip = Pose.flips[i], s = segment.scale;
            var center = new Vector2((Pose.x[i] + Pose.x[i + 1]) * 0.5f, (Pose.y[i] + Pose.y[i + 1]) * 0.5f);
            Put(segment.root, center, angle);
            segment.root.localScale = new Vector3(s, s * flip, 1);
            SetSprite(segment.drum, art.drum[(drumFrame + i * DrumStagger) % DestroyerChaseBossArtSO.PartFrames]);
            Put(segment.plate, new Vector2(Life.Slide[i], Life.Lift[i]), Life.Tilt[i]);
            if (segment.saw == null) continue;
            float k = SawHeight * s * flip;
            Put(segment.saw, center + new Vector2(-Mathf.Sin(angle), Mathf.Cos(angle)) * k, angle + Life.SawAngle * flip + i * 0.7f);
        }
        lightRenderer.enabled = lights.QuadCount > 0;
        if (lights.QuadCount > 0) lights.Upload();
        PlaceHead();
    }

    private void PlaceHead()
    {
        ChaseNodeLayer layer = Pose.headHidden ? ChaseNodeLayer.Hidden : Pose.layers[0];
        Show(headRenderer, layer, headOrder);
        face.Clear();
        if (layer != ChaseNodeLayer.Hidden)
        {
            float open = Life.Open, angle = Pose.headAngle;
            SetSprite(headRenderer, art.Head(open, Life.SpinPhase));
            Put(head, new Vector2(Pose.x[0], Pose.y[0]), angle);
            head.localScale = new Vector3(1, Pose.headFlip, 1);
            face.Disc(HeadPoint(EyeSpot), 0.75f, ChaseMeshBuilder.Fade(new Color32(255, 210, 40, 255), 0.25f * Life.Eye), ChaseMeshBuilder.Fill.Glow, true);
            if (open > 0.05f || Life.Core > 0f)
            {
                float heat = Mathf.Max(Life.Core, 0f) * Mathf.Clamp01(open * 1.4f);
                face.Disc(HeadPoint(CoreSpot + new Vector2(0.3f, 0)), 1.2f + 1.4f * heat, ChaseMeshBuilder.Fade(new Color32(255, 190, 40, 255), 0.13f + 0.40f * heat), ChaseMeshBuilder.Fill.Glow, true);
                face.Disc(HeadPoint(CoreSpot + new Vector2(0.2f, 0)), 0.5f + 0.4f * heat, ChaseMeshBuilder.Fade(new Color32(255, 250, 200, 255), 0.22f + 0.5f * heat), ChaseMeshBuilder.Fill.Glow, true);
            }
            faceRenderer.sortingOrder = headRenderer.sortingOrder + 1;
            face.Upload();
        }
        faceRenderer.enabled = face.QuadCount > 0;
    }

    /// <summary>머리 그림 안의 자리를 방 좌표로 바꾼다.</summary>
    private Vector2 HeadPoint(Vector2 local)
    {
        float x = local.x - (float)DestroyerChaseBoss.HeadJointX, y = local.y * Pose.headFlip, c = Mathf.Cos(Pose.headAngle), s = Mathf.Sin(Pose.headAngle);
        return new Vector2(Pose.x[0] + x * c - y * s, Pose.y[0] + x * s + y * c);
    }

    private static void SetSprite(SpriteRenderer renderer, Sprite sprite)
    {
        if (renderer.sprite != sprite) renderer.sprite = sprite;
    }
}
