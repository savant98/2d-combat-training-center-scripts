using UnityEngine;

// 쇄석 크러셔 배토판 밀어붙이기(2026-12-19 광산 새 적, 3차 검수 '돌진할 때는 드릴 장치를 접어서 거슬리지 않게 — 자연스럽게 연결').
// - 준비: 드릴을 운반 자세(지붕 위로 뒤로 눕힘 — RockCrusherRig.StowPose, 스틱이 위로 넘어가 접힘)로 접으며 배토판을 내린다.
//   잠깐 물러나며 궤도를 박고(엔진이 달아오름), 차체를 젖혔다 숙인다.
// - 실행: 접은 자세 그대로 무한궤도로 빠르게 돌진한다(RockCrusherChargeAbility, Direction +1). 배토판 앞 상자 안의 대상을 한 번씩 맞혀 앞으로 밀어낸다.
// - 회수: 미끄러지며 멈추고 차체가 한 번 출렁인다. unfoldStart부터 같은 경로를 되짚어 펴서 회수 끝에 정확히 쉬는 자세에 닿는다
//   (패턴이 끝난 뒤 Rig 복귀 이동이 없어 이음이 끊기지 않는다). 몸통 접촉 피해는 없다.
public sealed class RockCrusherPlowChargeAbility : RockCrusherChargeAbility
{
    private RockCrusherPlowChargeDataSO settings;
    private float startBoom, startStick, startDrill, startFeed, startSpin;

    protected override int Direction => 1;
    protected override Vector2 HitX => settings.plowX;
    protected override Vector2 HitY => settings.plowY;

    protected override void Awake()
    {
        base.Awake();
        settings = (RockCrusherPlowChargeDataSO)data;
    }

    public override bool CanBegin()
    {
        if (rig == null || controller.Motor == null || !controller.IsGrounded || !AcquireTarget()) return false;
        Vector2 local = TargetLocal;
        if (local.x < settings.startDistance.x || local.x > settings.startDistance.y || Mathf.Abs(local.y - .9f) > settings.maxHeight) return false;
        return ClearPathToTarget();
    }

    protected override void OnWindupStart()
    {
        AcquireTarget();
        FaceTarget();
        BeginCharge();
        startBoom = rig.Boom; startStick = rig.Stick; startDrill = rig.Drill; startFeed = rig.Feed; startSpin = rig.Spin;
    }

    protected override void OnWindup(float t)
    {
        float u = Mathf.Clamp01(t / Mathf.Max(.01f, data.windupTime));
        float fold = Mathf.Clamp01(u / settings.foldPortion);
        rig.PoseStowed(fold, startBoom, startStick, startDrill, startFeed, Mathf.Lerp(startSpin, 0f, fold));
        rig.LowerPlow(Smooth(fold));
        rig.Boost(u);
        // 물러나며 궤도를 박는다(뒤로 젖힘) → 숙이며 튀어 나갈 준비
        bool backing = u < settings.backUpPortion;
        controller.Velocity.x = backing ? -FacingSign * settings.backUpSpeed * Mathf.Sin(u / settings.backUpPortion * Mathf.PI) : 0f;
        rig.Lean(backing ? 1.8f * Mathf.Sin(u / settings.backUpPortion * Mathf.PI) : Mathf.Lerp(0f, -1.6f, Smooth((u - settings.backUpPortion) / (1f - settings.backUpPortion))));
    }

    protected override void ChargePose(float t)
    {
        rig.Pose(RockCrusherRig.StowBoom, RockCrusherRig.StowStick, RockCrusherRig.StowDrill, RockCrusherRig.StowFeed, 0f);
        rig.LowerPlow(1f);
        rig.Lean(-2.4f);
        rig.Boost(1f);
    }

    protected override void RecoverPose(float u)
    {
        float unfold = Mathf.Clamp01((u - settings.unfoldStart) / Mathf.Max(.01f, 1f - settings.unfoldStart));
        rig.PoseStowed(1f - unfold, rig.RestBoom, rig.RestStick, rig.RestDrill, 0f, Mathf.Lerp(0f, rig.RestSpin, unfold));
        float k = Smooth(u);
        rig.LowerPlow(1f - k);
        // 멈추며 한 번 출렁인다.
        rig.Lean(Mathf.Lerp(-2.4f, 0f, k) + 1.6f * Mathf.Sin(u * Mathf.PI * 2f) * (1f - u));
        rig.Boost(1f - u);
    }
}
