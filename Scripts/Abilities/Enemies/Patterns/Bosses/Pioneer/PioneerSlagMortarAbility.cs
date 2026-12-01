using UnityEngine;

// 파이오니어 슬래그 포격.
// 준비: 플레이어 쪽을 보고 굴뚝을 달구며 연기를 짙게 뿜는다(굴뚝 발광은 Clip이 맡는다).
// 실행: 굴뚝에서 슬래그 탄을 launchInterval마다 거의 수직 위로 쏘아 올린다(2026-11-30 5차 사용자 요청 — 튕기는 대포 대신 수직 발사·흩뿌림).
//       탄마다 꼭대기 높이(apexHeight ± apexVariation, 천장 아래)와 착지점(플레이어 위치 + targetOffsets ± landingScatter)을 정해
//       쏘는 순간의 초기 속도만 계산한다 — 이후는 중력만 받는 포물선이다(유도하지 않는다). 높이 솟아 흩어지며 플레이어 둘레로 떨어진다.
//       착지점은 모터 질의로 벽 안·바닥 위에 두고, 보스 몸 위에는 떨어지지 않게 minDistanceFromBody만큼 뗀다. 쏠 때마다 차체가 젖혀지고 연기가 솟는다.
// 회수: 굴뚝을 식힌다. 이미 쏜 탄은 패턴이 끝나도 날아가 폭발한다.
public sealed class PioneerSlagMortarAbility : AiAbility
{
    [SerializeField] private PioneerRig rig;

    private PioneerSlagMortarDataSO settings;
    private LayerMask terrainMask;
    private int fired;
    private float nextFire;
    // 준비 단계에서 회전대 회전에 쓴 시간(포격 준비 시간표를 그만큼 미룬다)
    private bool windupTurning;
    private float windupShift;
    private Vector2[] lastTargets = new Vector2[0];
    private float[] lastApex = new float[0];
    private float[] lastTilt = new float[0];

    public int FiredCount => fired;
    public Vector2[] LastTargets => lastTargets;
    // 검증용(5차): 탄마다 계획한 꼭대기 높이(보스 발밑 기준, 칸)와 쏘는 방향이 수직에서 기운 각도(도)
    public float[] LastApexHeights => lastApex;
    public float[] LastLaunchTilts => lastTilt;
    public override bool IsBodyAttackActive => false;

    private int ShellCount => settings.targetOffsets != null ? settings.targetOffsets.Length : 0;

    private void Awake()
    {
        settings = (PioneerSlagMortarDataSO)data;
        if (rig == null) rig = GetComponent<PioneerRig>();
        terrainMask = LayerMask.GetMask("Platform");
    }

    private void OnDisable() => Cleanup();

    protected override void OnWindupStart()
    {
        if (rig == null || settings.shellPrefab == null || ShellCount == 0)
        {
            StopAbility();
            return;
        }
        controller.IgnoreExternalForces = true;
        rig.ResetMechanism();
        rig.Pivot = PioneerRig.PosePivot.RearWheel;
        fired = 0;
        lastTargets = new Vector2[ShellCount];
        lastApex = new float[ShellCount];
        lastTilt = new float[ShellCount];
        windupShift = 0f;
        // 플레이어가 뒤에 있으면 회전대로 먼저 돌아선다(도는 동안 준비 시간표를 미룬다).
        var target = GameManager.Instance != null ? GameManager.Instance.Player : null;
        windupTurning = target != null && rig.TurnToward(target.transform.position.x);
    }

    protected override bool CanFinishWindup(float elapsed) => !windupTurning && elapsed >= data.windupTime + windupShift;

    protected override void OnWindup(float t)
    {
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 40f * Time.deltaTime);
        if (windupTurning)
        {
            if (rig.IsTurning) return;
            windupTurning = false;
            windupShift = t;
        }
        t -= windupShift;
        float heat = Mathf.Clamp01(t / Mathf.Max(.05f, data.windupTime));
        rig.SmokeBoost = .25f + .75f * heat;
        // 쏘기 전 차체를 뒤로 버티듯 살짝 낮춘다(본체 회전만, 앞이 숙여진다).
        rig.Pitch = -1.2f * heat;
    }

    protected override void OnExecuteStart()
    {
        fired = 0;
        nextFire = Time.time;
        rig.Pitch = 0f;
    }

    protected override void OnExecute(float t)
    {
        controller.Velocity.x = 0f;
        rig.SmokeBoost = 1f;
        while (fired < ShellCount && Time.time >= nextFire)
        {
            Fire(fired);
            fired++;
            nextFire += settings.launchInterval;
        }
    }

    protected override bool CanFinishExecute(float elapsed)
        => fired >= ShellCount && elapsed >= (ShellCount - 1) * settings.launchInterval + .15f;

    private void Fire(int index)
    {
        if (WorldEntityPool.Instance == null || controller.Motor == null) return;
        rig.ApplyPose();
        Vector2 origin = rig.StackPortWorld;
        float rootX = transform.position.x;
        float feetY = rig.FeetWorldY;
        var target = GameManager.Instance != null ? GameManager.Instance.Player : null;
        float baseX = target != null ? target.transform.position.x : rootX + controller.Facing * 6f;
        // 탄마다 착지점을 조금씩 흩뜨린다(-1 ~ 1 사이의 정해진 순서).
        float scatter = (((index * 3) % 5) - 2) * .5f * settings.landingScatter;
        float x = baseX + settings.targetOffsets[index] + scatter;

        // 보스 몸 위에는 떨어뜨리지 않는다.
        float away = x - rootX;
        if (Mathf.Abs(away) < settings.minDistanceFromBody)
        {
            float side = Mathf.Abs(away) > .01f ? Mathf.Sign(away) : controller.Facing;
            x = rootX + side * settings.minDistanceFromBody;
        }
        // 벽 너머에는 떨어뜨리지 않는다(탄 폭발 반경의 절반만큼 벽에서 띄운다).
        float dir = Mathf.Sign(x - rootX);
        var wall = controller.Motor.RaycastEnvironment(new Vector2(rootX, feetY + .5f), Vector2.right * dir, Mathf.Abs(x - rootX) + .01f);
        if (wall.collider != null) x = wall.point.x - dir * Mathf.Max(.5f, settings.explosionRadius * .5f);

        // 착지점 높이: 그 자리 위쪽에서 아래로 바닥을 찾는다(없으면 보스 발밑 높이).
        var floor = controller.Motor.RaycastFloorBelow(new Vector2(x, feetY + 4f), 0f, 12f);
        float y = floor.collider != null ? floor.point.y : feetY;
        var landing = new Vector2(x, y);
        if (index < lastTargets.Length) lastTargets[index] = landing;

        // 꼭대기: 굴뚝 출구 위 apexHeight(탄마다 ±apexVariation), 위쪽 천장 아래로 줄인다. 쏘는 순간의 속도만 정하고 나머지는 중력이 맡는다.
        float g = settings.shellGravity;
        float variation = ((((index * 5) % 7) / 3f) - 1f) * settings.apexVariation;
        float apexY = origin.y + Mathf.Max(1f, settings.apexHeight + variation);
        var ceiling = controller.Motor.RaycastEnvironment(origin, Vector2.up, settings.apexHeight + settings.apexVariation + settings.ceilingMargin + 1f);
        if (ceiling.collider != null) apexY = Mathf.Min(apexY, ceiling.point.y - settings.ceilingMargin);
        apexY = Mathf.Max(apexY, Mathf.Max(origin.y, landing.y) + .5f);
        float vy = Mathf.Sqrt(2f * g * Mathf.Max(.05f, apexY - origin.y));
        float time = vy / g + Mathf.Sqrt(2f * Mathf.Max(.05f, apexY - landing.y) / g);
        var velocity = new Vector2((landing.x - origin.x) / time, vy);
        if (index < lastApex.Length) lastApex[index] = apexY - feetY;
        var shell = WorldEntityPool.Instance.Spawn(settings.shellPrefab, origin, Quaternion.identity);
        if (shell == null) return;
        shell.Initialize(controller, settings.shellDamageInfo, 0f, index, terrainMask);
        // 2026-12-01: 확실하게 수직으로 쏜 뒤(오르는 시간의 verticalPortion 동안 가로 0) 착지점으로 휘어 떨어진다. 0이면 예전처럼 한 번에 비스듬히 쏜다.
        if (settings.verticalPortion > 0f)
        {
            shell.LaunchVertical(apexY, settings.verticalPortion, g, landing, settings.explosionRadius, settings.explosionFeedback);
            if (index < lastTilt.Length) lastTilt[index] = 0f;
        }
        else
        {
            shell.Launch(velocity, g, landing, time, settings.explosionRadius, settings.explosionFeedback);
            if (index < lastTilt.Length) lastTilt[index] = Mathf.Atan2(Mathf.Abs(velocity.x), velocity.y) * Mathf.Rad2Deg;
        }

        rig.Kick(settings.recoilDegrees);
        rig.PuffSmoke(settings.smokePuff);
        if (settings.fireFeedback != null && feedbackPlayer != null)
            feedbackPlayer.PlayExact(settings.fireFeedback, origin, Quaternion.identity, controller);
    }

    protected override void OnRecoverStart() => rig.SmokeBoost = .6f;

    protected override void OnRecover(float t)
    {
        controller.Velocity.x = 0f;
        rig.SmokeBoost = .6f * (1f - Mathf.Clamp01(t / Mathf.Max(.05f, data.recoverTime)));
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
        if (rig != null) rig.ResetMechanism();
        if (controller != null) controller.IgnoreExternalForces = false;
    }
}
