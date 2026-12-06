using System.Collections.Generic;
using UnityEngine;

// 파이오니어 드릴 찌르기(2026-11-29 새 패턴, 영상 21~23초·36~41초·68~72초).
// 준비: 플레이어 쪽을 보고(뒤면 회전대로 돈다) 드릴 끝 앞 높은 곳에 스크랩 덩어리(PioneerOreBlock)가 하얀 실루엣으로 번쩍 나타났다가
//       가속하며 떨어져 꽂힌다(피해 없음 — 2026-11-30 사용자 요청, 큰 진동·쿵 소리). 그동안 보스는 드릴을 빠르게 돌리며 피스톤을 당겨 뒤로 버틴다.
// 실행: 2단 유압 램으로 드릴을 찔러 덩어리에 박고, 덩어리가 덜덜 떨며 불꽃·쇳조각을 튀기는 동안 갈아 대다(grindTime) 한 번에 박살 낸다.
//       기어·발판 잔해 파편(PioneerSlagShell Prefab)이 높은 포물선을 그리며 플레이어 둘레 착지점으로 흩날려 터진다.
//       찌르는 동안 드릴(밑동 ~ 끝)에 닿은 Player도 한 번 맞는다. 잠깐 버틴 뒤 드릴을 거둬들인다.
// 판정·자리는 모두 모터 질의(RaycastEnvironment·RaycastFloorBelow·OverlapAttackBox)를 쓰고, 이동은 하지 않는다.
// 2026-11-30 5차 사용자 요청: 덩어리는 높은 곳에서 생겨 떨어질 때 진동·큰 소리, 부술 때는 드릴로 박살 내는 느낌, 파편은 영상처럼 높이(약 13칸) 휘날린다.
// 2026-12-06 13차 사용자 요청: "드릴이 가만히 있다가 바로 찌르지 말고, 기계적으로 안쪽으로 살짝 들어갔다가 더 길게 찌르도록(Scale 조정 금지),
//   길어진 만큼 패턴 속도는 느리게" — 준비 끝에 드릴을 경첩 안으로 당겨(cock) 멈췄다가, 실행에서 당긴 자리부터 더 긴 3단 램으로 찌른다.
//   "파편 중 2개는 맵의 Crane 위치까지, 그중 하나는 Player를 향해" — 덩어리가 부서질 때 크레인 높이 파편(PioneerCraneVolley)을 더 쏜다.
public sealed class PioneerDrillThrustAbility : AiAbility
{
    public enum Phase { None, Thrusting, Grinding, Holding, Retracting, Done }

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
    private float dropTop;
    private float grindFrom, nextGrindFx;
    private Vector2[] lastTargets = new Vector2[0];
    private readonly List<PioneerSlagShell> fired = new();
    private readonly List<PioneerCraneVolley.Shot> craneShots = new();
    // 찌르기 전 당김(13차): 시작 시각(-1 = 아직), 실행이 시작될 때의 드릴 자리(당긴 자리)
    private float cockStart = -1f;
    private float thrustFrom, retractFrom;

    public Phase CurrentPhase => phase;
    // 검증용(13차): 당김을 시작했는지·가장 깊이 당긴 길이(음수)·크레인 높이 파편 계획
    public bool Cocked => cockStart >= 0f;
    public float DeepestCock { get; private set; }
    public IReadOnlyList<PioneerCraneVolley.Shot> CraneShots => craneShots;
    public bool HasStructure => hasStructure;
    public bool StructureLanded => landed;
    public bool StructureShattered => shattered;
    public int FragmentsFired { get; private set; }
    public Vector2[] LastTargets => lastTargets;
    public Vector2 StructurePoint { get; private set; }
    public float PeakExtension { get; private set; }
    // 검증용(5차): 덩어리가 나타난 높이(바닥 기준, 칸)·갈아 댄 시간(초)·파편 계획 꼭대기(바닥 기준, 칸)
    public float StructureDropHeight => dropTop;
    public float LastGrindDuration { get; private set; }
    public float LastFragmentApex { get; private set; }
    public IReadOnlyList<PioneerSlagShell> FiredFragments => fired;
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
        LastGrindDuration = 0f;
        prepStart = -1f;
        cockStart = -1f;
        DeepestCock = 0f;
        craneShots.Clear();
        phase = Phase.None;
        var target = GameManager.Instance != null ? GameManager.Instance.Player : null;
        windupTurning = target != null && rig.TurnToward(target.transform.position.x);
        if (!windupTurning) BeginPrep();
    }

    // 드릴 끝 앞에 구조물 자리를 잡는다. 벽이 가까우면 벽 앞으로 당기고, 그래도 좁으면 구조물 없이 찌른다.
    // 덩어리는 그 자리 위 dropHeight(천장 아래로 줄임)에 번쩍 나타난다.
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
        // 위쪽 천장까지 재서, 나타난 덩어리 위가 천장 아래 ceilingMargin에 오도록 높이를 줄인다.
        float height = settings.dropHeight;
        float probe = height + structure.Size.y + settings.ceilingMargin + .5f;
        var ceiling = controller.Motor.RaycastEnvironment(new Vector2(x, y + .2f), Vector2.up, probe);
        if (ceiling.collider != null) height = Mathf.Min(height, ceiling.distance + .2f - structure.Size.y - settings.ceilingMargin);
        dropTop = Mathf.Max(1f, height);
        hasStructure = true;
        structure.ShowHigh(StructurePoint, dropTop);
        Play(settings.structureWarningFeedback, StructurePoint + Vector2.up * (dropTop + structure.Size.y * .5f));
    }

    // 준비 = 덩어리 낙하(있으면) → 드릴 당김(cockTime) → 당긴 채 멈춤(cockHold). 당김은 준비 시간 끝에 붙고, 덩어리가 떨어진 뒤에 시작한다.
    protected override bool CanFinishWindup(float elapsed)
    {
        if (windupTurning || prepStart < 0f || cockStart < 0f) return false;
        float t = Time.time - prepStart;
        return t >= Mathf.Max(data.windupTime, StructureReadyTime + CockDuration) && Time.time - cockStart >= CockDuration;
    }

    private float StructureReadyTime => hasStructure ? settings.ghostTime + settings.dropTime + .12f : 0f;
    private float CockDuration => settings.cockTime + settings.cockHold;
    private float CockDepth => Mathf.Max(Mathf.Min(0f, settings.cockExtension), rig != null ? rig.MinExtension : 0f);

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
        if (hasStructure && !landed)
        {
            if (p < settings.ghostTime) structure.TickAppear(Time.deltaTime, settings.ghostTime);
            else
            {
                float k = (p - settings.ghostTime) / Mathf.Max(.02f, settings.dropTime);
                structure.SetFall(k, dropTop);
                if (k >= 1f) LandStructure();
            }
        }
        UpdateCock(p);
    }

    // 드릴 당김: 덩어리가 자리 잡은 뒤, 준비가 끝나기 CockDuration 전부터 드릴 전체를 경첩 안으로 미끄러뜨려 넣고(감속) 멈춘다.
    // 피스톤이 빠지며 차체가 살짝 숙여지는 반동만 주고 크기는 바꾸지 않는다.
    private void UpdateCock(float p)
    {
        if (cockStart < 0f)
        {
            bool structureReady = !hasStructure || landed;
            if (!structureReady || p < Mathf.Max(StructureReadyTime, data.windupTime - CockDuration)) return;
            cockStart = Time.time;
            Play(settings.cockFeedback, rig.DrillBaseWorld);
        }
        float k = settings.cockTime > 0f ? Mathf.Clamp01((Time.time - cockStart) / settings.cockTime) : 1f;
        // 처음엔 빠르게 빠지고 끝에서 멈칫한다(유압이 빠지는 느낌).
        float pull = 1f - (1f - k) * (1f - k) * (1f - k);
        rig.Extension = CockDepth * pull;
        rig.Pitch += -.35f * Mathf.Sin(pull * Mathf.PI);
        DeepestCock = Mathf.Min(DeepestCock, rig.Extension);
    }

    // 스크랩 덩어리는 피해가 없는 소환물이다(2026-11-30 사용자 요청) — 떨어져 꽂히는 연출만 한다(큰 진동·쿵 소리 두 겹).
    private void LandStructure()
    {
        landed = true;
        structure.Land();
        Play(settings.structureLandFeedback, StructurePoint);
        Play(settings.structureImpactFeedback, StructurePoint);
    }

    // ===================== 실행: 찌르기 → (덩어리에 박혀 갈기 → 박살) → 버팀 → 거둬들임
    protected override void OnExecuteStart()
    {
        if (hasStructure && !landed) LandStructure();
        phase = Phase.Thrusting;
        phaseStart = Time.time;
        struck.Clear();
        // 당긴 자리에서 출발한다(당기지 못했으면 0).
        thrustFrom = Mathf.Min(0f, rig.Extension);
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
                rig.Extension = Mathf.LerpUnclamped(thrustFrom, settings.thrustExtension, k);
                CheckThrust();
                if (phase == Phase.Thrusting && k >= 1f) { phase = Phase.Holding; phaseStart = Time.time; rig.Thrust = .2f; }
                break;
            }
            case Phase.Grinding:
                UpdateGrind(elapsed);
                break;
            case Phase.Holding:
            {
                // 박살 낸 뒤 남은 길이를 마저 뚫고 나간다(빠르게).
                rig.Extension = Mathf.MoveTowards(rig.Extension, settings.thrustExtension, settings.thrustExtension * 12f * Time.deltaTime);
                CheckThrust();
                if (elapsed >= settings.holdTime)
                {
                    phase = Phase.Retracting;
                    phaseStart = Time.time;
                    retractFrom = rig.Extension;
                    rig.ApplyPose();
                    Play(settings.retractFeedback, rig.DrillBaseWorld);
                }
                break;
            }
            case Phase.Retracting:
            {
                // 지금 뻗은 자리(갈다 멈춘 자리일 수 있다)에서 접는다.
                float k = Mathf.Clamp01(elapsed / settings.retractTime);
                rig.Extension = retractFrom * (1f - Smooth(k));
                if (k >= 1f) phase = Phase.Done;
                break;
            }
        }
        PeakExtension = Mathf.Max(PeakExtension, rig.Extension);
    }

    // 지금 뻗은 드릴(밑동 ~ 끝)이 구조물 앞면에 닿았는지(→ 갈기 시작), Player가 맞았는지 본다.
    private void CheckThrust()
    {
        rig.ApplyPose();
        int facing = controller.Facing >= 0 ? 1 : -1;
        Vector2 tip = rig.DrillTipWorld;
        if (hasStructure && landed && !shattered && phase == Phase.Thrusting)
        {
            float nearFace = StructurePoint.x - facing * structure.Size.x * .5f;
            if ((tip.x - nearFace) * facing >= 0f) BeginGrind(tip, nearFace, facing);
        }
        // 드릴 찌르기 범위 안에 2페이즈 낙하 고철 덩어리가 있으면 함께 부순다(추가 탄막 없음).
        if (PioneerFallingScrapPlatform.ActivePiles.Count > 0)
        {
            Vector2 hinge = rig.HingeWorld;
            var center = (hinge + tip) * 0.5f;
            var sweep = new Bounds(new Vector3(center.x, center.y, 0f),
                new Vector3(Mathf.Abs(tip.x - hinge.x) + 1.2f, Mathf.Max(2.6f, settings.thrustHitHeight), 2f));
            PioneerFallingScrapPlatform.TryShatterInBounds(controller, sweep, new Vector2(facing * 18f, 0f));
        }
        HitPlayers(tip);
    }

    private void HitPlayers(Vector2 tip)
    {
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

    // ===================== 드릴로 박살 내기: 박힌 끝이 덩어리를 갈아 대다(떨림·불꽃·쇳조각) 한 번에 부순다
    private void BeginGrind(Vector2 tip, float nearFace, int facing)
    {
        if (settings.grindTime <= 0f) { Shatter(); return; }
        // 앞면을 지나친 만큼 되돌려 드릴 끝을 앞면에 맞춘다(한 프레임에 지나쳐도 박힌 자리는 앞면).
        float over = (tip.x - nearFace) * facing;
        grindFrom = Mathf.Max(0f, rig.Extension - over);
        rig.Extension = grindFrom;
        phase = Phase.Grinding;
        phaseStart = Time.time;
        nextGrindFx = Time.time;
        rig.DrillSpinTarget = settings.thrustSpin * 1.4f;
        rig.Thrust = .9f;
        rig.ApplyPose();
        Play(settings.grindStartFeedback, rig.DrillTipWorld);
    }

    private void UpdateGrind(float elapsed)
    {
        float k = Mathf.Clamp01(elapsed / settings.grindTime);
        // 파고들수록 버거워진다: 처음엔 쑥 들어가다 끝에 걸린다.
        rig.Extension = grindFrom + settings.grindPenetration * (1f - (1f - k) * (1f - k));
        // 갈리는 반동으로 차체가 떨린다.
        rig.Pitch = .6f * Mathf.Sin(elapsed * 71f) * (1f - .3f * k);
        rig.ApplyPose();
        structure.SetGrind(settings.grindShake * Mathf.Lerp(.55f, 1f, k), Time.time);
        if (Time.time >= nextGrindFx)
        {
            nextGrindFx = Time.time + settings.grindInterval;
            Play(settings.grindFeedback, rig.DrillTipWorld);
        }
        HitPlayers(rig.DrillTipWorld);
        if (k < 1f) return;
        LastGrindDuration = elapsed;
        rig.Pitch = 0f;
        Shatter();
        phase = Phase.Holding;
        phaseStart = Time.time;
        rig.Thrust = .2f;
    }

    private void Shatter()
    {
        shattered = true;
        var center = StructurePoint + Vector2.up * structure.Size.y * .5f;
        structure.SetGrind(0f, 0f);
        structure.Hide();
        Play(settings.shatterFeedback, center);
        FireFragments(center);
    }

    // 파편은 구조물 안 여러 자리에서 플레이어 둘레 착지점으로 높은 포물선을 그리며 날아간다(꼭대기 fragmentApexHeight, 천장 아래).
    // 착지점은 벽 안·바닥 위로 맞추고 보스 몸 위는 피한다. 쏘는 순간 초기 속도만 정한다(유도하지 않는다).
    private void FireFragments(Vector2 center)
    {
        fired.Clear();
        var offsets = settings.fragmentTargetOffsets;
        var prefabs = settings.fragmentPrefabs;
        if (prefabs == null || prefabs.Length == 0 || offsets == null || offsets.Length == 0 || WorldEntityPool.Instance == null || controller.Motor == null) return;
        lastTargets = new Vector2[offsets.Length];
        var target = GameManager.Instance != null ? GameManager.Instance.Player : null;
        float rootX = transform.position.x, feetY = rig.FeetWorldY;
        int facing = controller.Facing >= 0 ? 1 : -1;
        float baseX = center.x;
        if (target != null)
            baseX = center.x + Mathf.Clamp(target.transform.position.x - center.x, -4.5f, 4.5f);
        var size = structure.Size;
        var terrain = LayerMask.GetMask("Platform");
        float g = settings.fragmentGravity;
        // 꼭대기 높이: 바닥(StructurePoint) 기준, 덩어리 자리 위 천장 아래로 줄인다(9차: 낮은 비산 각도로 X축 넓게 전개).
        float apexTop = StructurePoint.y + settings.fragmentApexHeight;
        var ceiling = controller.Motor.RaycastEnvironment(center, Vector2.up, settings.fragmentApexHeight + 2f);
        if (ceiling.collider != null) apexTop = Mathf.Min(apexTop, ceiling.point.y - .8f);
        LastFragmentApex = apexTop - StructurePoint.y;
        for (int i = 0; i < offsets.Length; i++)
        {
            float x = baseX + offsets[i];
            float away = x - rootX;
            if (Mathf.Abs(away) < settings.fragmentMinDistanceFromBody)
                x = rootX + (Mathf.Abs(away) > .01f ? Mathf.Sign(away) : facing) * settings.fragmentMinDistanceFromBody;
            float dir = Mathf.Abs(x - center.x) > 0.01f ? Mathf.Sign(x - center.x) : facing;
            var wall = controller.Motor.RaycastEnvironment(new Vector2(center.x, feetY + .5f), Vector2.right * dir, Mathf.Abs(x - center.x) + .01f);
            if (wall.collider != null)
                x = wall.point.x - dir * Mathf.Max(.5f, settings.fragmentExplosionRadius * .5f);
            var floor = controller.Motor.RaycastFloorBelow(new Vector2(x, feetY + 4f), 0f, 12f);
            var landing = new Vector2(x, floor.collider != null ? floor.point.y : feetY);
            lastTargets[i] = landing;
            // 구조물 안에서 정해진 자리(가로 4줄 × 세로 2단)에서 나온다(전역 난수를 쓰지 않는다).
            var origin = center + new Vector2(((i % 4) - 1.5f) * size.x * .22f, ((i / 4) % 2 == 0 ? .18f : -.22f) * size.y);
            // 파편마다 꼭대기를 조금씩 다르게(0·−0.55·−1.1칸) 해 한 덩어리로 겹쳐 날지 않게 한다.
            float apex = Mathf.Max(origin.y + 0.8f, apexTop - .55f * ((i * 2) % 3));
            float vy = Mathf.Sqrt(2f * g * (apex - origin.y));
            float time = vy / g + Mathf.Sqrt(2f * Mathf.Max(.05f, apex - landing.y) / g);
            var velocity = new Vector2((landing.x - origin.x) / time, vy);
            var prefab = prefabs[i % prefabs.Length];
            if (prefab == null) continue;
            var shell = WorldEntityPool.Instance.Spawn(prefab, origin, Quaternion.identity);
            if (shell == null) continue;
            shell.Initialize(controller, settings.fragmentDamageInfo, 0f, i, terrain);
            shell.Launch(velocity, g, landing, time, settings.fragmentExplosionRadius, settings.fragmentExplosionFeedback);
            fired.Add(shell);
            FragmentsFired++;
        }
        // 13차: 크레인 높이까지 솟는 파편(첫 발 = Player, 다음 = 가장 가까운 크레인 자리). 덩어리 위쪽 가운데에서 나온다.
        craneShots.Clear();
        FragmentsFired += PioneerCraneVolley.Fire(settings.craneVolley, controller, center + Vector2.up * size.y * .2f, StructurePoint.y,
            prefabs, offsets.Length, g, settings.fragmentDamageInfo, settings.fragmentExplosionRadius, settings.fragmentExplosionFeedback, fired, craneShots);
    }

    protected override bool CanFinishExecute(float elapsed) => phase == Phase.Done || elapsed >= 3.5f;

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
