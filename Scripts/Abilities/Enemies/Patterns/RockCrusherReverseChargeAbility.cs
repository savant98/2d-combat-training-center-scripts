using UnityEngine;

// 쇄석 크러셔 후진 돌진(3차 검수 '배기 패턴은 삭제하고 뒤로 돌진하는 패턴으로') — 뒤에 붙은 Player를 돌아서지 않고 들이받는다.
// - 준비(예고): 나팔이 붉게 달아오르며 깜빡이고(나팔 발광 재사용) 굴뚝·나팔에서 연기가 끊어 나온다.
//   앞으로 살짝 밀렸다가(무게를 실음) 차체 앞이 들린다. 돌아서지 않는다(바라보는 쪽 그대로).
// - 실행: 뒤로 빠르게 돌진한다(RockCrusherChargeAbility, Direction -1). 뒤 상자 안의 대상을 한 번씩 맞혀 뒤로 밀어낸다.
// - 회수: 미끄러지며 멈추고 차체가 출렁인다. 드릴 팔은 쉬는 자세 그대로라 관성 흔들림(RockCrusherRig)이 크게 출렁인다.
// 몸통 접촉 피해는 없다.
public sealed class RockCrusherReverseChargeAbility : RockCrusherChargeAbility
{
    private RockCrusherReverseChargeDataSO settings;
    private float nextPuff;

    protected override int Direction => -1;
    protected override Vector2 HitX => settings.hitX;
    protected override Vector2 HitY => settings.hitY;
    public override bool RearAttack => true;

    protected override void Awake()
    {
        base.Awake();
        settings = (RockCrusherReverseChargeDataSO)data;
    }

    public override bool CanBegin()
    {
        if (rig == null || controller.Motor == null || !controller.IsGrounded || !AcquireTarget()) return false;
        Vector2 local = TargetLocal;
        if (local.x > -settings.minBehindDistance || local.x < -settings.maxBehindDistance || Mathf.Abs(local.y - .9f) > settings.maxHeight) return false;
        return ClearPathToTarget();
    }

    protected override void OnWindupStart()
    {
        AcquireTarget();
        BeginCharge();
        nextPuff = 0f;
    }

    protected override void OnWindup(float t)
    {
        float u = Mathf.Clamp01(t / Mathf.Max(.01f, data.windupTime));
        // 앞으로 살짝 밀렸다가 멈춘다(뒤로 튀어 나가기 전 무게를 싣는다).
        controller.Velocity.x = u < settings.creepPortion ? FacingSign * settings.creepSpeed * Mathf.Sin(u / settings.creepPortion * Mathf.PI) : 0f;
        rig.Exhaust(settings.exhaustGlow * u + .08f * Mathf.Sin(t * 40f));
        rig.Boost(u);
        rig.Lean(1.4f * Smooth(u));
        if (Time.time >= nextPuff)
        {
            nextPuff = Time.time + settings.puffInterval;
            Play(settings.puffFeedback, rig.StackTopWorld, Quaternion.identity);
            Play(settings.puffFeedback, rig.HornWorld(Random.Range(0, rig.HornCount)), Quaternion.identity);
        }
    }

    protected override void ChargePose(float t)
    {
        // 뒤로 내달리는 동안 나팔이 남은 열로 빛나다 식는다. 뒤로 가속하면 차체 앞이 들린다.
        float u = Mathf.Clamp01(t / Mathf.Max(.01f, data.executeTime));
        rig.Exhaust(Mathf.Lerp(.6f, .2f, u));
        rig.Lean(1.8f);
        rig.Boost(1f);
    }

    protected override void RecoverPose(float u)
    {
        float k = Smooth(u);
        // 멈추며 한 번 출렁인다(앞으로 쏠림).
        rig.Lean(Mathf.Lerp(1.8f, 0f, k) - 1.6f * Mathf.Sin(u * Mathf.PI * 2f) * (1f - u));
        rig.Boost(1f - u);
    }
}
