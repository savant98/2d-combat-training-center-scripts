using System.Collections.Generic;
using UnityEngine;

// 쇄석 크러셔 착암 분출(2026-12-19 광산 새 적 — 2차 검수 '바닥에서 솟는 드릴은 Pioneer 것을 그대로').
// 3차 검수 '드릴을 얌전히 땅에 내려놓는 게 아니라 거칠게 수직으로 박아 넣도록, 드릴 장치 길이가 기계적으로 길어져도 괜찮다(유압)':
// - 준비: 드릴을 박을 자리 위로 들어 올려 수직으로 세운다(텔레스코프 접음) → 버티며 떤다(더 접음) →
//   3제곱 가속으로 내리꽂는다(관절이 내려가며 텔레스코프가 크게 뻗는다). 날 끝 경로는 박는 자리 위 수직선이다(2관절 역기구학).
//   내리꽂기 시작부터 땅속 날은 Mask로 가린다(RockCrusherRig.BeginBoreMask).
// - 실행: 박히는 순간 흙 폭발·충격(BoreSlam), 박은 채 떨며 돌고, 박은 자리에서 Player 쪽으로 Pioneer 드릴 분출 가시
//   (PioneerDrillSpike — 같은 그림·예고·폭발)가 차례로 솟는다. 벽이나 바닥이 끊긴 곳에서 멈추고, Player 너머로 spikesPastPlayer개까지 솟는다.
//   솟은 가시 상자를 모터 공격 질의로 묻는다.
// - 회수: 날을 수직으로 뽑아(바닥 위로 나오면 Mask 끔) 쉬는 자세로 정확히 돌아간다.
public sealed class RockCrusherEruptionAbility : RockCrusherAbility
{
    private sealed class Spike
    {
        public float x, floorY, start, height;
        public int index;
        public bool erupted, topped, done;
        public PioneerDrillSpike view;
    }

    private RockCrusherEruptionDataSO settings;
    private readonly List<Spike> spikes = new();
    private readonly Stack<PioneerDrillSpike> pool = new();
    private Transform spikeRoot;
    private float startBoom, startStick, startDrill, startFeed, startSpin, nextDust;
    private float pullBoom, pullStick, pullDrill;
    private bool slamming, pullClear;
    private Vector2 borePoint;

    public int PlannedSpikes => spikes.Count;
    /// <summary>첫 가시 자리(월드 x, 계획이 없으면 NaN)</summary>
    public float FirstSpikeX => spikes.Count > 0 ? spikes[0].x : float.NaN;
    /// <summary>박는 자리 바닥점(월드)</summary>
    public Vector2 BorePoint => borePoint;
    /// <summary>박은 날 밀기 = 박은 관절 높이 + 깊이 - 날 뿌리 - 날 길이(칸)</summary>
    public float SlamFeed => Mathf.Clamp(settings.boreHeight + settings.boreDepth - RockCrusherRig.BitBase - RockCrusherRig.BitLength, RockCrusherRig.MinFeed, RockCrusherRig.MaxFeed);
    public int RisenSpikes
    {
        get
        {
            int n = 0;
            foreach (var spike in spikes) if (spike.view != null && spike.view.IsRisen) n++;
            return n;
        }
    }

    protected override void Awake()
    {
        base.Awake();
        settings = (RockCrusherEruptionDataSO)data;
        EnsurePool();
    }

    private void EnsurePool()
    {
        if (spikeRoot != null || settings.spikePrefab == null) return;
        spikeRoot = new GameObject(name + "_CrusherSpikes").transform;
        for (int i = 0; i < settings.maxSpikes; i++) pool.Push(CreateSpike());
    }

    private PioneerDrillSpike CreateSpike()
    {
        var spike = Instantiate(settings.spikePrefab, spikeRoot);
        spike.Hide();
        return spike;
    }

    private void OnDestroy()
    {
        if (spikeRoot != null) Destroy(spikeRoot.gameObject);
    }

    private void OnDisable() => Cleanup();

    public override bool CanBegin()
    {
        if (rig == null || settings.spikePrefab == null || controller.Motor == null || !controller.IsGrounded || !AcquireTarget()) return false;
        Vector2 local = TargetLocal;
        if (local.x < settings.startDistance.x || local.x > settings.startDistance.y || local.y > settings.maxHeight + 1f || local.y < -1f) return false;
        // 박는 자리와 첫 가시 자리에 바닥이 있어야 한다.
        return FloorAt(settings.boreX, out _) && FloorAt(settings.boreX + settings.firstSpikeOffset, out _);
    }

    // 차체 기준 앞쪽 거리 x의 바닥(월드). 차체 바닥과 높이가 크게 다르면 없는 것으로 본다.
    private bool FloorAt(float localX, out float floorY)
    {
        Vector2 point = rig.BodyToWorld(new Vector2(localX, 0f));
        floorY = rig.FloorWorld.y;
        var floor = controller.Motor.RaycastFloorBelow(point + new Vector2(0f, .05f), .6f, 1.2f);
        if (floor.collider == null || Mathf.Abs(floor.point.y - floorY) > .75f) return false;
        floorY = floor.point.y;
        return true;
    }

    // 스틱 끝 관절을 박는 자리 위 height(칸)에 두고 드릴을 월드 수직 아래로 세우는 자세. 차체 숙임·방향은 Body 변환이 반영한다.
    private void Vertical(float height, float shudder, out float boom, out float stick, out float drill)
    {
        Vector2 hingeWorld = new(borePoint.x, borePoint.y + height + shudder);
        Vector2 hinge = rig.WorldToBody(hingeWorld);
        RockCrusherRig.SolveArm(hinge, out boom, out stick);
        Vector2 down = rig.WorldToBody(hingeWorld + Vector2.down) - hinge;
        drill = Mathf.Atan2(down.y, down.x) * Mathf.Rad2Deg;
    }

    protected override void OnWindupStart()
    {
        EnsurePool();
        AcquireTarget();
        FaceTarget();
        BeginStrike();
        ReleaseAll();
        controller.Velocity.x = 0f;
        startBoom = rig.Boom; startStick = rig.Stick; startDrill = rig.Drill; startFeed = rig.Feed; startSpin = rig.Spin;
        FloorAt(settings.boreX, out float floorY);
        borePoint = new Vector2(rig.BodyToWorld(new Vector2(settings.boreX, 0f)).x, floorY);
        slamming = false;
        nextDust = 0f;
    }

    protected override void OnWindup(float t)
    {
        controller.Velocity.x = 0f;
        float u = Mathf.Clamp01(t / Mathf.Max(.01f, data.windupTime));
        float liftEnd = settings.liftPortion, braceEnd = Mathf.Min(.97f, settings.liftPortion + settings.bracePortion);
        float b, s, d, feed;
        if (u < liftEnd)
        {
            // 들어 올림: 쉬던 자세에서 박을 자리 위로 드릴을 수직으로 세운다(펼친 각 보간).
            float k = Smooth(u / liftEnd);
            Vertical(settings.liftHeight, 0f, out float lb, out float ls, out float ld);
            b = Mathf.Lerp(startBoom, lb, k); s = Mathf.Lerp(startStick, ls, k); d = Mathf.Lerp(startDrill, ld, k);
            feed = Mathf.Lerp(startFeed, settings.liftFeed, k);
            rig.Pose(b, s, d, feed, Mathf.Lerp(startSpin, settings.boreSpin * .5f, k));
            rig.Lean(settings.liftLean * k);
            rig.Boost(.3f + .4f * k);
        }
        else if (u < braceEnd)
        {
            // 버팀: 텔레스코프를 더 접고 떨며 힘을 모은다.
            float k = Smooth((u - liftEnd) / Mathf.Max(.01f, braceEnd - liftEnd));
            Vertical(settings.liftHeight, Mathf.Sin(t * 75f) * settings.braceShudder * k, out b, out s, out d);
            feed = Mathf.Lerp(settings.liftFeed, settings.braceFeed, k);
            rig.Pose(b, s, d, feed, Mathf.Lerp(settings.boreSpin * .5f, settings.boreSpin, k));
            rig.Lean(settings.liftLean);
            rig.Boost(1f);
        }
        else
        {
            // 내리꽂기: 3제곱 가속으로 관절이 내려가며 텔레스코프가 크게 뻗는다(날 끝은 수직선을 따라 바닥 아래 boreDepth까지).
            if (!slamming)
            {
                slamming = true;
                rig.BeginBoreMask(borePoint.y);
            }
            float k = (u - braceEnd) / Mathf.Max(.01f, 1f - braceEnd);
            k = k * k * k;
            Vertical(Mathf.Lerp(settings.liftHeight, settings.boreHeight, k), 0f, out b, out s, out d);
            feed = Mathf.Lerp(settings.braceFeed, SlamFeed, k);
            rig.Pose(b, s, d, feed, settings.boreSpin);
            rig.Lean(settings.liftLean);
            rig.Boost(1f);
        }
    }

    private void Dust()
    {
        if (Time.time < nextDust) return;
        nextDust = Time.time + settings.boreDustInterval;
        Play(settings.boreFeedback, borePoint, FacingRotation);
    }

    protected override void OnExecuteStart()
    {
        if (!slamming)
        {
            slamming = true;
            rig.BeginBoreMask(borePoint.y);
        }
        HoldBored(0f);
        Play(settings.boreSlamFeedback, borePoint, FacingRotation);
        rig.Kick(settings.slamKick.x, settings.slamKick.y);
        PlanSpikes();
    }

    // 박은 자세(날 끝 = 바닥 아래 boreDepth)에서 떨며 돈다.
    private void HoldBored(float t)
    {
        Vertical(settings.boreHeight, 0f, out float b, out float s, out float d);
        rig.Pose(b, s, d, SlamFeed + Mathf.Sin(t * 60f) * settings.grindJitter, settings.boreSpin);
        rig.Lean(settings.impactLean);
        rig.Boost(1f);
        rig.HoldSway(.2f);
    }

    private void PlanSpikes()
    {
        spikes.Clear();
        var motor = controller.Motor;
        if (motor == null || target == null) return;
        int facing = FacingSign;
        float spacing = Mathf.Max(.3f, settings.spikeSpacing);
        float floorY = borePoint.y;
        float prevX = borePoint.x;
        float x = borePoint.x + facing * settings.firstSpikeOffset;
        float targetX = target.position.x;
        int past = 0;
        float start = Time.time;
        for (int i = 0; i < settings.maxSpikes; i++)
        {
            float span = Mathf.Abs(x - prevX) + settings.spikeWidth * .5f;
            if (motor.RaycastEnvironment(new Vector2(prevX, floorY + .5f), Vector2.right * facing, span).collider != null) break;
            var floor = motor.RaycastFloorBelow(new Vector2(x, floorY + .05f), .6f, 1.5f);
            if (floor.collider == null || Mathf.Abs(floor.point.y - floorY) > .75f) break;
            float height = settings.spikeHeight;
            var ceiling = motor.RaycastEnvironment(new Vector2(x, floor.point.y + .2f), Vector2.up, height + settings.ceilingMargin + .2f);
            if (ceiling.collider != null) height = Mathf.Max(.5f, ceiling.distance + .2f - settings.ceilingMargin);
            spikes.Add(new Spike { x = x, floorY = floor.point.y, start = start + i * settings.spikeInterval, index = i, height = height });
            floorY = floor.point.y;
            prevX = x;
            if ((x - targetX) * facing > settings.spikeWidth * .5f && ++past > settings.spikesPastPlayer) break;
            x += facing * spacing;
        }
    }

    protected override void OnExecute(float t)
    {
        controller.Velocity.x = 0f;
        HoldBored(t);
        Dust();
        UpdateSpikes();
    }

    private void UpdateSpikes()
    {
        float now = Time.time;
        float life = settings.spikeWarningTime + settings.spikeRiseTime + settings.spikeHoldTime + settings.spikeSinkTime;
        foreach (var spike in spikes)
        {
            if (spike.done) continue;
            float local = now - spike.start;
            if (local < 0f) continue;
            if (spike.view == null)
            {
                spike.view = pool.Count > 0 ? pool.Pop() : CreateSpike();
                spike.view.Begin(new Vector2(spike.x, spike.floorY), spike.index, spike.height);
                Play(settings.spikeWarningFeedback, new Vector2(spike.x, spike.floorY), Quaternion.identity);
            }
            spike.view.Evaluate(local, settings.spikeWarningTime, settings.spikeRiseTime, settings.spikeHoldTime, settings.spikeSinkTime, spike.height);
            var foot = new Vector2(spike.x, spike.floorY);
            if (!spike.erupted && local >= settings.spikeWarningTime)
            {
                spike.erupted = true;
                bool loud = spike.index % Mathf.Max(1, settings.blastSoundEvery) == 0;
                Play(loud ? settings.spikeBlastFeedback : settings.spikeBlastQuietFeedback, foot, Quaternion.identity);
                if (spike.index == 0) Play(settings.spikeOnsetFeedback, foot, Quaternion.identity);
            }
            if (!spike.topped && local >= settings.spikeWarningTime + settings.spikeRiseTime)
            {
                spike.topped = true;
                Play(settings.spikeTipFeedback, foot + new Vector2(0f, spike.view.CurrentHeight), Quaternion.identity);
            }
            float active = local - settings.spikeWarningTime;
            if (active >= 0f && active <= settings.spikeDamageWindow)
            {
                float height = spike.view.CurrentHeight - settings.spikeHitInset;
                if (height > .05f)
                {
                    float width = Mathf.Max(.05f, settings.spikeWidth - settings.spikeHitInset * 2f);
                    Strike(new Vector2(spike.x, spike.floorY + height * .5f), new Vector2(width, height), 0f, settings.spikeDamage, foot, null);
                }
            }
            if (local >= life)
            {
                spike.done = true;
                Release(spike);
            }
        }
    }

    protected override bool CanFinishExecute(float elapsed)
    {
        foreach (var spike in spikes)
            if (!spike.done) return elapsed >= 6f;
        return elapsed >= settings.spikeWarningTime;
    }

    protected override void OnRecoverStart()
    {
        Play(settings.pullOutFeedback, borePoint, FacingRotation);
        pullClear = false;
        Vertical(settings.liftHeight, 0f, out pullBoom, out pullStick, out pullDrill);
    }

    protected override void OnRecover(float t)
    {
        float u = Mathf.Clamp01(t / Mathf.Max(.01f, data.recoverTime));
        float pullEnd = settings.pullPortion;
        if (u < pullEnd)
        {
            // 수직으로 뽑기: 박은 자세 → 들어 올린 자세(날 끝이 수직선을 따라 올라온다). 바닥 위로 나오면 Mask를 끈다.
            float k = Smooth(u / pullEnd);
            Vertical(Mathf.Lerp(settings.boreHeight, settings.liftHeight, k), 0f, out float b, out float s, out float d);
            float feed = Mathf.Lerp(SlamFeed, settings.liftFeed, k);
            rig.Pose(b, s, d, feed, Mathf.Lerp(settings.boreSpin, 1f, k));
            rig.Lean(Mathf.Lerp(settings.impactLean, 0f, k));
            float tipY = borePoint.y + Mathf.Lerp(settings.boreHeight, settings.liftHeight, k) - (RockCrusherRig.BitBase + feed + RockCrusherRig.BitLength);
            if (!pullClear && tipY > borePoint.y + .05f)
            {
                pullClear = true;
                rig.EndBoreMask();
            }
            // 뽑기 끝 자세(쉬는 자세로 돌아가는 출발점)
            pullBoom = b; pullStick = s; pullDrill = d;
        }
        else
        {
            // 쉬는 자세로: 회수가 끝나는 순간 정확히 쉬는 자세(이후 Rig 복귀와 끊김 없이 이어진다).
            if (!pullClear) { pullClear = true; rig.EndBoreMask(); }
            float k = Smooth((u - pullEnd) / Mathf.Max(.01f, 1f - pullEnd));
            rig.Pose(Mathf.Lerp(pullBoom, rig.RestBoom, k), Mathf.Lerp(pullStick, rig.RestStick, k), Mathf.Lerp(pullDrill, rig.RestDrill, k),
                Mathf.Lerp(settings.liftFeed, 0f, k), Mathf.Lerp(1f, rig.RestSpin, k));
        }
    }

    protected override void OnStop()
    {
        Cleanup();
        base.OnStop();
    }

    // 박힌 채 끊기면 Rig가 날이 바닥 위로 나온 뒤 Mask를 끈다(RockCrusherRig — 제어가 끝난 뒤 자동).
    private void Cleanup()
    {
        ReleaseAll();
        slamming = false;
    }

    private void Release(Spike spike)
    {
        if (spike.view == null) return;
        spike.view.Hide();
        pool.Push(spike.view);
        spike.view = null;
    }

    private void ReleaseAll()
    {
        foreach (var spike in spikes) Release(spike);
        spikes.Clear();
    }
}
