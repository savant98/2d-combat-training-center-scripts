using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 포효의 소리 물결·레이저 둘레의 일렁임을 화면 굴절(DestroyerHowl 셰이더)로 낸다.
/// 물결은 울부짖는 동안 입을 따라다니고, 다 울부짖은 뒤에는 떠난 자리에서 마저 퍼진다. 그릴 것이 있을 때만 패스를 넣고, 레이저를 먼저 그려 함께 일렁이게 한다.
/// </summary>
public sealed class DestroyerChaseHowl : MonoBehaviour
{
    private const float MouthReach = 4.4f, BeamRadius = 0.6f, FadeOut = 1.4f;

    private struct Howl
    {
        public Vector2 at;
        public float angle, time, duration, amount, wide;
    }

    private DestroyerChaseSimulation sim;
    private DestroyerChaseBossRig rig;
    private DestroyerChaseBeam beam;
    private Material material;
    private readonly List<Howl> howls = new();
    private DestroyerChaseHowlPass pass;
    private ChaseHowlFrame frame;

    /// <summary>검증용: 지금 퍼지는 포효 수와 화면에 그린 횟수.</summary>
    public int HowlCount => howls.Count;
    public int RecordedCount => pass != null ? pass.RecordedCount : 0;

    public void Configure(DestroyerChaseSimulation simulation, DestroyerChaseBossRig bossRig, DestroyerChaseBeam bossBeam, Material howlMaterial)
    {
        sim = simulation;
        rig = bossRig;
        beam = bossBeam;
        material = howlMaterial;
    }

    private void OnEnable() => RenderPipelineManager.beginCameraRendering += OnBeginCamera;

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
        Clear();
    }

    private void OnDestroy() => pass?.Dispose();

    public void Clear()
    {
        howls.Clear();
        frame = default;
    }

    /// <summary>wide 1이면 뒤쪽까지 넓게 퍼진다(등장·옥상).</summary>
    public void Add(float duration, float amount, float wide)
    {
        if (howls.Count == ChaseHowlFrame.MaxHowls) howls.RemoveAt(0);
        howls.Add(new Howl { duration = duration, amount = amount, wide = wide });
    }

    /// <summary>playerAt은 화면에 보이는 Player 자리(방 좌표).</summary>
    public void Present(float dt, Vector2 playerAt)
    {
        ChaseBossPose pose = rig.Pose;
        ChaseBossLife life = rig.Life;
        for (int i = howls.Count - 1; i >= 0; i--)
        {
            Howl howl = howls[i];
            if (howl.time < howl.duration || howl.time == 0f)
            {
                howl.at = pose.MouthAt(MouthReach);
                howl.angle = pose.headAngle;
            }
            howl.time += dt;
            howls[i] = howl;
            if (howl.time > howl.duration + FadeOut) howls.RemoveAt(i);
        }
        frame = new ChaseHowlFrame { calm = World(playerAt) };
        if (howls.Count > 0) Fill(howls[0], out frame.center0, out frame.howl0, out frame.wide0);
        if (howls.Count > 1) Fill(howls[1], out frame.center1, out frame.howl1, out frame.wide1);
        if (pose.headHidden || sim.Beam == null || (life.Fire <= 0.01f && life.Charge <= 0.01f)) return;
        frame.beamFrom = World(pose.MouthAt((float)DestroyerChaseBoss.BeamReach));
        frame.beamTo = World(new Vector2((float)sim.Beam.EndX, (float)sim.Beam.EndY));
        frame.beamRadius = BeamRadius;
        frame.beamFire = life.Fire > 0.01f ? life.Fire : 0f;
        frame.beamCharge = sim.Beam.Firing ? 0.25f : life.Charge;
    }

    private Vector2 World(Vector2 local) => transform.TransformPoint(local);

    private void Fill(in Howl howl, out Vector2 center, out Vector4 value, out float wide)
    {
        center = World(howl.at);
        value = new Vector4(howl.time, howl.duration, howl.angle, howl.amount);
        wide = howl.wide;
    }

    private void OnBeginCamera(ScriptableRenderContext context, Camera camera)
    {
        // 게임 화면만 굴절한다(Scene 뷰·화면 안 모니터용 카메라 제외).
        if (camera.cameraType != CameraType.Game || !camera.CompareTag("MainCamera")) return;
        var data = camera.GetUniversalAdditionalCameraData();
        if (data == null || data.scriptableRenderer == null) return;
        if (beam != null) beam.Enqueue(camera, data.scriptableRenderer);
        if (!frame.IsActive) return;
        pass ??= new DestroyerChaseHowlPass();
        if (pass.Setup(camera, material, frame)) data.scriptableRenderer.EnqueuePass(pass);
    }
}
