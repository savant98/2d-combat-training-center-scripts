using System.Collections.Generic;
using UnityEngine;

// 파이오니어 드릴 찌르기(2026-11-29 새 패턴, 영상 21~23초·68~71초).
// 준비: 플레이어 쪽을 보고(뒤면 회전대로 돈다) 드릴 끝 앞에 광석 구조물(PioneerOreBlock)이 떨어질 자리를 예고한다.
//       구조물이 위에서 떨어져 꽂히고(깔린 Player는 피해), 그동안 보스는 드릴을 빠르게 돌리며 피스톤을 당겨 뒤로 버틴다.
// 실행: 2단 유압 램으로 드릴을 길게 찔러 구조물을 부순다. 파편(PioneerSlagShell Prefab)이 플레이어 둘레 착지점으로 포물선을 그리며 날아가 터진다.
//       찌르는 동안 드릴(밑동 ~ 끝)에 닿은 Player도 한 번 맞는다. 잠깐 버틴 뒤 드릴을 거둬들인다.
// 판정·자리는 모두 모터 질의(RaycastEnvironment·RaycastFloorBelow·OverlapAttackBox)를 쓰고, 이동은 하지 않는다.
public sealed class PioneerDrillThrustAbility : AiAbility
{
    public enum Phase { None, Thrusting, Holding, Retracting, Done }

    [SerializeField] private PioneerRig rig;

    private PioneerDrillThrustDataSO settings;
    private PioneerOreBlock structure;
    private readonly HashSet<PlayerHealth> struck = new();
    private readonly Collider2D[] hits = new Collider2D[8];
    private LayerMask playerLayer;
    private bool windupTurning;
    private float prepStart = -1f;
    private bool hasStructure, landed, shattered;
    private Phase phase;
    private float phaseStart;
    private Vector2[] lastTargets = new Vector2[0];

    public Phase CurrentPhase => phase;
    public bool HasStructure => hasStructure;
    public bool StructureLanded => landed;
    public bool StructureShattered => shattered;
    public int FragmentsFired { get; private set; }
    public Vector2[] LastTargets => lastTargets;
    public Vector2 StructurePoint { get; private set; }
    public float PeakExtension { get; private set; }
    public override bool IsBodyAttackActive => false;

    private void Awake()
    {
        settings = (PioneerDrillThrustDataSO)data;
        if (rig == null) rig = GetComponent<PioneerRig>();
        playerLayer = LayerMask.GetMask("Player");
        // 구조물은 보스와 따로 움직이지 않도록 씬 루트에 둔다(한 개를 다시 쓴다).
        if (settings != null && settings.structurePrefab != null)
        {
            structure = Instantiate(settings.structurePrefab);
            structure.name = name + "_OreBlock";
            structure.Hide();
        }
    }

    private void OnDestroy()
    {
        if (structure != null) Destroy(structure.gameObject);
    }

    private void OnDisable() => Cleanup();

    // ===================== 준비
    protected override void OnWindupStart()
    {
        if (rig == null)
        {
            StopAbility();
            return;
        }
        controller.IgnoreExternalForces = true;
        rig.ResetMechanism();
        rig.Pivot = PioneerRig.PosePivot.RearWheel;
        struck.Clear();
        hasStructure = landed = shattered = false;
        FragmentsFired = 0;
        PeakExtension = 0f;
        prepStart = -1f;
        phase = Phase.None;
        var target = GameManager.Instance != null ? GameManager.Instance.Player : null;
        windupTurning = target != null && rig.TurnToward(target.transform.position.x);
        if (!windupTurning) BeginPrep();
    }

    // 드릴 끝 앞에 구조물 자리를 잡는다. 벽이 가까우면 벽 앞으로 당기고, 그래도 좁으면 구조물 없이 찌른다.
    private void BeginPrep()
    {
        prepStart = Time.time;
        rig.DrillSpinTarget = settings.aimSpin;
        rig.ApplyPose();
        Play(settings.revFeedback, rig.DrillBaseWorld);
        if (structure == null || controller.Motor == null) return;
        int facing = controller.Facing >= 0 ? 1 : -1;
        float half = structure.Size.x * .5f;
        Vector2 tip = rig.DrillTipWorld;
        float x = tip.x + facing * (settings.structureGap + half);
        var wall = controller.Motor.RaycastEnvironment(new Vector2(tip.x, rig.FeetWorldY + .5f), Vector2.right * facing, settings.structureGap + half * 2f + .2f);
        if (wall.collider != null)
        {
            float room = wall.distance;
            if (room < settings.minimumStructureRoom) return;
            x = wall.point.x - facing * (half + .1f);
        }
        var floor = controller.Motor.RaycastFloorBelow(new Vector2(x, rig.FeetWorldY + 1f), 0f, 4f);
        float y = floor.collider != null ? floor.point.y : rig.FeetWorldY;
        StructurePoint = new Vector2(x, y);
        hasStructure = true;
        structure.ShowGhost(StructurePoint);
        Play(settings.structureWarningFeedback, StructurePoint + Vector2.up * structure.Size.y * .5f);
    }

    protected override bool CanFinishWindup(float elapsed)
    {
        if (windupTurning || prepStart < 0f) return false;
        float t = Time.time - prepStart;
        float need = hasStructure ? settings.ghostTime + settings.dropTime + .12f : 0f;
        return t >= Mathf.Max(data.windupTime, need);
    }

    protected override void OnWindup(float t)
    {
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 60f * Time.deltaTime);
        if (windupTurning)
        {
            if (rig.IsTurning) return;
            windupTurning = false;
            BeginPrep();
        }
        if (prepStart < 0f) return;
        float p = Time.time - prepStart;
        float heat = Mathf.Clamp01(p / Mathf.Max(.05f, data.windupTime));
        // 피스톤을 당기듯 앞이 살짝 들리며 버티고, 드릴이 점점 빨리 돈다.
        rig.Pitch = settings.anticipationPitch * Smooth(heat) + .4f * heat * Mathf.Sin(p * 52f);
        rig.Thrust = .25f * heat;
        rig.SmokeBoost = .3f + .5f * heat;
        if (!hasStructure || landed) return;
        if (p < settings.ghostTime) structure.TickGhost(Time.deltaTime);
        else
        {
            float k = (p - settings.ghostTime) / Mathf.Max(.02f, settings.dropTime);
            structure.SetFall(k, settings.dropHeight);
            if (k >= 1f) LandStructure();
        }
    }

    private void LandStructure()
    {
        landed = true;
        structure.Land();
        Play(settings.structureLandFeedback, StructurePoint);
        // 떨어진 구조물에 깔린 Player는 한 번 맞는다.
        float damage = settings.landDamageInfo.damage;
        if (controller.Motor == null || damage <= 0f || !controller.CanDealContactDamage) return;
        var size = structure.Size;
        var center = StructurePoint + Vector2.up * size.y * .5f;
        RaycastMotor2D.InvalidateAttackQuerySync();
        int count = controller.Motor.OverlapAttackBox(center, new Vector2(size.x - .2f, size.y - .1f), 0f, hits, playerLayer);
        for (int i = 0; i < count; i++)
        {
            var health = hits[i] != null ? hits[i].GetComponentInParent<PlayerHealth>() : null;
            if (health != null) controller.RequestTouchDamage(health, damage, false);
        }
    }

    // ===================== 실행: 찌르기 → 버팀 → 거둬들임
    protected override void OnExecuteStart()
    {
        if (hasStructure && !landed) LandStructure();
        phase = Phase.Thrusting;
        phaseStart = Time.time;
        struck.Clear();
        rig.Pitch = 0f;
        rig.Thrust = .7f;
        rig.DrillSpinTarget = settings.thrustSpin;
        rig.Kick(settings.thrustKickDegrees);
        rig.ApplyPose();
        Play(settings.thrustFeedback, rig.DrillBaseWorld);
    }

    protected override void OnExecute(float t)
    {
        controller.Velocity.x = 0f;
        float elapsed = Time.time - phaseStart;
        switch (phase)
        {
            case Phase.Thrusting:
            {
                float k = Mathf.Clamp01(elapsed / settings.thrustTime);
                k = 1f - (1f - k) * (1f - k);
                rig.Extension = settings.thrustExtension * k;
                CheckThrust();
                if (k >= 1f) { phase = Phase.Holding; phaseStart = Time.time; rig.Thrust = .2f; }
                break;
            }
            case Phase.Holding:
                rig.Extension = settings.thrustExtension;
                CheckThrust();
                if (elapsed >= settings.holdTime)
                {
                    phase = Phase.Retracting;
                    phaseStart = Time.time;
                    rig.ApplyPose();
                    Play(settings.retractFeedback, rig.DrillBaseWorld);
                }
                break;
            case Phase.Retracting:
            {
                float k = Mathf.Clamp01(elapsed / settings.retractTime);
                rig.Extension = settings.thrustExtension * (1f - Smooth(k));
                if (k >= 1f) phase = Phase.Done;
                break;
            }
        }
        PeakExtension = Mathf.Max(PeakExtension, rig.Extension);
    }

    // 지금 뻗은 드릴(밑동 ~ 끝)로 구조물이 부서졌는지, Player가 맞았는지 본다.
    private void CheckThrust()
    {
        rig.ApplyPose();
        int facing = controller.Facing >= 0 ? 1 : -1;
        Vector2 tip = rig.DrillTipWorld;
        if (hasStructure && landed && !shattered)
        {
            float nearFace = StructurePoint.x - facing * structure.Size.x * .5f;
            if ((tip.x - nearFace) * facing >= 0f) Shatter();
        }
        float damage = settings.thrustDamageInfo.damage;
        if (controller.Motor == null || damage <= 0f || !controller.CanDealContactDamage) return;
        Vector2 hinge = rig.HingeWorld;
        var center = (hinge + tip) * .5f;
        var size = new Vector2(Mathf.Abs(tip.x - hinge.x), settings.thrustHitHeight);
        RaycastMotor2D.InvalidateAttackQuerySync();
        int count = controller.Motor.OverlapAttackBox(center, size, 0f, hits, playerLayer);
        for (int i = 0; i < count; i++)
        {
            var health = hits[i] != null ? hits[i].GetComponentInParent<PlayerHealth>() : null;
            if (health != null && struck.Add(health)) controller.RequestTouchDamage(health, damage, false);
        }
    }

    private void Shatter()
    {
        shattered = true;
        var center = StructurePoint + Vector2.up * structure.Size.y * .5f;
        structure.Hide();
        Play(settings.shatterFeedback, center);
        FireFragments(center);
    }

    // 파편은 구조물 안 여러 자리에서 플레이어 둘레 착지점으로 flightTime 뒤 닿도록 던진다(벽 안·바닥 위, 보스 몸 위는 피한다).
    private void FireFragments(Vector2 center)
    {
        var offsets = settings.fragmentTargetOffsets;
        var prefabs = settings.fragmentPrefabs;
        if (prefabs == null || prefabs.Length == 0 || offsets == null || offsets.Length == 0 || WorldEntityPool.Instance == null || controller.Motor == null) return;
        lastTargets = new Vector2[offsets.Length];
        var target = GameManager.Instance != null ? GameManager.Instance.Player : null;
        float rootX = transform.position.x, feetY = rig.FeetWorldY;
        int facing = controller.Facing >= 0 ? 1 : -1;
        float baseX = target != null ? target.transform.position.x : center.x + facing * 6f;
        var size = structure.Size;
        var terrain = LayerMask.GetMask("Platform");
        for (int i = 0; i < offsets.Length; i++)
        {
            float x = baseX + offsets[i];
            float away = x - rootX;
            if (Mathf.Abs(away) < settings.fragmentMinDistanceFromBody)
                x = rootX + (Mathf.Abs(away) > .01f ? Mathf.Sign(away) : facing) * settings.fragmentMinDistanceFromBody;
            float dir = Mathf.Sign(x - center.x);
            var wall = controller.Motor.RaycastEnvironment(new Vector2(center.x, feetY + .5f), Vector2.right * dir, Mathf.Abs(x - center.x) + .01f);
            if (wall.collider != null) x = wall.point.x - dir * Mathf.Max(.5f, settings.fragmentExplosionRadius * .5f);
            var floor = controller.Motor.RaycastFloorBelow(new Vector2(x, feetY + 4f), 0f, 12f);
            var landing = new Vector2(x, floor.collider != null ? floor.point.y : feetY);
            lastTargets[i] = landing;
            // 구조물 안에서 정해진 자리(가로 3줄 × 세로 2단)에서 나온다(전역 난수를 쓰지 않는다).
            var origin = center + new Vector2(((i % 3) - 1) * size.x * .28f, ((i / 3) % 2 == 0 ? .2f : -.25f) * size.y);
            float time = settings.fragmentFlightTime * (1f + .06f * (i % 3));
            float g = settings.fragmentGravity;
            var velocity = new Vector2((landing.x - origin.x) / time, (landing.y - origin.y + .5f * g * time * time) / time);
            var prefab = prefabs[i % prefabs.Length];
            if (prefab == null) continue;
            var shell = WorldEntityPool.Instance.Spawn(prefab, origin, Quaternion.identity);
            if (shell == null) continue;
            shell.Initialize(controller, settings.fragmentDamageInfo, 0f, i, terrain);
            shell.Launch(velocity, g, landing, time, settings.fragmentExplosionRadius, settings.fragmentExplosionFeedback);
            FragmentsFired++;
        }
    }

    protected override bool CanFinishExecute(float elapsed) => phase == Phase.Done || elapsed >= 3f;

    // ===================== 회수
    protected override void OnRecoverStart()
    {
        rig.Extension = 0f;
        rig.Thrust = 0f;
        rig.DrillSpinTarget = settings.aimSpin * .3f;
        rig.SmokeBoost = .4f;
        phase = Phase.None;
        // 부수지 못한 구조물(드릴이 닿기 전에 끝났을 때)은 그대로 부순다(투사체 없이 남기지 않는다).
        if (hasStructure && landed && !shattered) Shatter();
    }

    protected override void OnRecover(float t)
    {
        controller.Velocity.x = 0f;
        rig.Pitch = Mathf.Lerp(rig.Pitch, 0f, 1f - Mathf.Exp(-8f * Time.deltaTime));
        rig.SmokeBoost = .4f * (1f - Mathf.Clamp01(t / Mathf.Max(.05f, data.recoverTime)));
    }

    protected override void OnStop()
    {
        bool paused = brain != null && brain.IsPaused;
        Cleanup();
        if (paused) controller.Velocity = Vector2.zero;
    }

    private void Cleanup()
    {
        windupTurning = false;
        if (rig != null && rig.IsTurning) rig.AbortTurn();
        // 떨어지는 중이거나 남아 있는 구조물은 치운다(브레이크·사망·풀 반환).
        if (structure != null && structure.gameObject.activeSelf) structure.Hide();
        if (rig != null) rig.ResetMechanism();
        if (controller != null) controller.IgnoreExternalForces = false;
        phase = Phase.None;
        prepStart = -1f;
    }

    private static float Smooth(float k)
    {
        k = Mathf.Clamp01(k);
        return k * k * (3f - 2f * k);
    }

    private void Play(FeedbackDataSO feedback, Vector2 position)
    {
        if (feedback == null || feedbackPlayer == null) return;
        var rotation = controller.Facing >= 0 ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
        feedbackPlayer.PlayExact(feedback, position, rotation, controller);
    }

    // 검증용: 구조물 표시
    public PioneerOreBlock Structure => structure;
}
