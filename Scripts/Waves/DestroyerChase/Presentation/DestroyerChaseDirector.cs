using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// 파괴자 추격전의 진행 담당. 규칙 계산(DestroyerChaseSimulation)에 Player의 실제 자리를 넘겨 한 틱씩 진행하고,
/// 그 결과를 지형 Collider·보스 몸·효과·HUD·소리·카메라 진동에 전한다. 피해와 되돌아가기는 게임의 기존 경로로 처리한다.
/// 방 좌표(이 오브젝트 기준)는 코스 좌표와 같다. 입력이 막히는 때는 시작 전, 포효 등장, 잡혔을 때뿐이다.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(100)]
public sealed class DestroyerChaseDirector : MonoBehaviour, IDestroyerChaseHost
{
    private enum State
    {
        /// <summary>웨이브가 아직 시작되지 않았다.</summary>
        Idle,
        /// <summary>시작 안내가 뜨는 동안 Player를 시작 자리에 세워 둔다.</summary>
        Waiting,
        Playing,
        /// <summary>잡혔다. 화면을 가리고 되돌아올 자리로 보낸다.</summary>
        Returning,
    }

    // 잡힌 뒤: 어두워지기 시작 → 되돌리기 → 다시 밝아지기. 잡힌 까닭은 밝아지기 시작할 때까지 암전 위에 남는다.
    private const float FadeOutAt = 0.45f, FadeOutTime = 0.25f, RestoreAt = 0.75f, FadeInAt = 1.15f, FadeInTime = 0.3f;
    private const float ClearDelay = 2.6f;
    private const float ShownRoarDistance = 26f;
    /// <summary>시작할 때 이만큼 가까이 서 있으면 옮기지 않는다.</summary>
    private const float StartTolerance = 0.6f;

    [SerializeField] private WaveManager waves;
    [SerializeField] private CinemachineCamera roomCamera;
    [SerializeField] private DestroyerChaseCourseSO course;
    [SerializeField] private DestroyerChaseRulesSO rules;
    [SerializeField] private DestroyerChaseBossArtSO bossArt;
    [Tooltip("지형·파편·먼지·예고를 그리는 재질(Training/DestroyerChaseEffect).")]
    [SerializeField] private Material effectMaterial;
    [Tooltip("보스가 쏘는 레이저(Hidden/2DCTC/DestroyerChaseBeam).")]
    [SerializeField] private Material beamMaterial;
    [Tooltip("포효 때 화면을 일렁이게 하는 재질(노멀맵 두 장).")]
    [SerializeField] private Material howlMaterial;
    [SerializeField] private DestroyerChaseAudio sound;
    [Tooltip("레버와 옥상 문의 상호작용 지점 묶음.")]
    [SerializeField] private DestroyerChaseSwitches switches;
    [Tooltip("옥상 전투에 들어가면 보내는 웨이브 완료 신호. 웨이브 데이터의 사용자 트리거와 같아야 한다.")]
    [SerializeField] private string clearKey = "DestroyerChaseBattle";

    private DestroyerChaseTerrain terrain;
    private DestroyerChaseBossRig rig;
    private DestroyerChaseEffects effects;
    private DestroyerChaseDevices devices;
    private DestroyerChaseBeam beam;
    private DestroyerChaseHowl howl;
    private DestroyerChaseFraming framing;
    private DestroyerChaseHud hud;
    private DestroyerChaseRumble rumble;
    private WavePlayerStart hold;
    private State state;
    private float returnTime, battleTime;
    private bool restored, lockWanted, inputLocked, cleared;
    private readonly List<(Renderer renderer, bool off)> hiddenRenderers = new();
    private readonly List<(Canvas canvas, bool on)> hiddenCanvases = new();

    public DestroyerChaseSimulation Simulation { get; private set; }
    /// <summary>화면에 나와 있는 보스(검증용).</summary>
    public DestroyerChaseBossRig Boss => rig;
    /// <summary>잡히거나 떨어져 되돌아간 횟수.</summary>
    public int Catches { get; private set; }
    /// <summary>피해를 입은 횟수(되돌아간 것 제외).</summary>
    public int Hits { get; private set; }
    /// <summary>움직일 수 있게 된 뒤 걸린 시간(되돌아가는 시간 포함).</summary>
    public float Seconds { get; private set; }
    public bool IsReturning => state == State.Returning;
    public bool IsCleared => cleared;

    private static PlayerController Player => GameManager.Instance != null ? GameManager.Instance.Player : null;
    private static bool IsRoomChanging => RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning;

    // ------------------------------------------------------------------ 준비

    private void Awake()
    {
        Simulation = new DestroyerChaseSimulation(course.course, rules.rules, this);
        var themes = RowThemes(course.course);

        Child<DestroyerChaseBackdrop>("Backdrop").Configure(course.course, effectMaterial);
        terrain = Child<DestroyerChaseTerrain>("Terrain");
        terrain.Configure(Simulation.Grid, themes, course.course.roof, effectMaterial);
        rig = Child<DestroyerChaseBossRig>("Boss");
        rig.Configure(Simulation, bossArt, effectMaterial);
        effects = Child<DestroyerChaseEffects>("Effects");
        effects.Configure(Simulation, rig, themes, effectMaterial);
        devices = new DestroyerChaseDevices(waves, transform, Simulation, effects);
        switches.Configure(Simulation, effectMaterial);
        beam = Child<DestroyerChaseBeam>("Beam");
        beam.Configure(Simulation, rig, beamMaterial);
        howl = Child<DestroyerChaseHowl>("Howl");
        howl.Configure(Simulation, rig, beam, howlMaterial);
        rumble = new DestroyerChaseRumble();
        framing = roomCamera.gameObject.AddComponent<DestroyerChaseFraming>();
        framing.Configure(transform, Simulation, rig);
        hold = gameObject.AddComponent<WavePlayerStart>();
        rig.Growled += OnGrowled;
        ConnectPortal();
    }

    // 방 Prefab은 씬의 Lobby를 참조할 수 없으므로 복귀 포탈의 목적지를 들어올 때 잇는다.
    private void ConnectPortal()
    {
        if (!TryGetComponent(out TrainingRoomContent content) || content.clearPortal == null || content.clearPortal.TargetRoom != null || GameManager.Instance == null) return;
        WaveRoomBinding.Apply(content.clearPortal, "room", GameManager.Instance.LobbyRoom);
    }

    private T Child<T>(string name) where T : Component
    {
        var node = new GameObject(name);
        node.transform.SetParent(transform, false);
        return node.AddComponent<T>();
    }

    /// <summary>행(y)마다 그 층의 색.</summary>
    private static DestroyerChaseTheme[] RowThemes(DestroyerChaseCourse source)
    {
        var rows = new DestroyerChaseTheme[source.height];
        int zone = 0;
        for (int y = 0; y < rows.Length; y++)
        {
            while (zone + 1 < source.zones.Length && y >= source.zones[zone + 1].bottom) zone++;
            rows[y] = DestroyerChasePalette.Theme(source.zones[zone].id);
        }
        return rows;
    }

    private void OnEnable()
    {
        waves.WavesReset += ResetChase;
        waves.WaveIntroStarted += PlaceAtStart;
        waves.WaveStarted += Begin;
    }

    private void OnDisable()
    {
        waves.WavesReset -= ResetChase;
        waves.WaveIntroStarted -= PlaceAtStart;
        waves.WaveStarted -= Begin;
        LeaveReturn();
        StopFeedback();
        SetInputLock(false);
        devices.Clear();
        state = State.Idle;
        if (hud != null) Destroy(hud.gameObject);
        hud = null;
    }

    private void OnDestroy()
    {
        if (rig != null) rig.Growled -= OnGrowled;
    }

    /// <summary>웨이브를 처음부터 시작하거나 정리할 때: 지형과 보스를 처음 상태로 되돌린다.</summary>
    private void ResetChase()
    {
        LeaveReturn();
        StopFeedback();
        SetInputLock(false);
        state = State.Idle;
        devices.Clear();
        Simulation.Reset();
        ApplyRestoredState();
        Catches = Hits = 0;
        Seconds = battleTime = 0f;
        cleared = false;
        framing.Active = false;
        if (hud == null) hud = DestroyerChaseHud.Create();
        if (hud == null) return;
        hud.Bind(Simulation);
        hud.Clear();
        hud.Visible = false;
    }

    private void PlaceAtStart(int wave)
    {
        state = State.Waiting;
        if (rules.startCheckpoint > 0)
        {
            Simulation.StartAtCheckpoint(rules.startCheckpoint);
            ApplyRestoredState();
        }
        MovePlayer(StartTolerance);
        framing.Active = true;
        framing.Cut();
        SetInputLock(true);
    }

    private void Begin(Wave wave)
    {
        if (state != State.Waiting) PlaceAtStart(1);
        state = State.Playing;
        devices.Begin(wave);
        if (hud != null) hud.Visible = true;
    }

    /// <summary>규칙 쪽 상태가 한꺼번에 바뀐 뒤 화면·Collider를 그 상태로 맞춘다.</summary>
    private void ApplyRestoredState()
    {
        rig.ResetPose();
        effects.Clear();
        beam.Clear();
        howl.Clear();
        terrain.ApplyColliders();
        devices.Restore();
    }

    private void StopFeedback()
    {
        rumble.Stop();
        howl.Clear();
        if (sound != null) sound.Silence();
    }

    // ------------------------------------------------------------------ Player

    /// <summary>규칙이 정한 자리로 Player를 옮긴다. 이미 그 근처면 옮기지 않는다.</summary>
    private void MovePlayer(float near)
    {
        var player = Player;
        if (player == null) return;
        // 크레인에 매달린 채 옮기면 크레인이 계속 붙잡고 있으므로 먼저 놓게 한다.
        FacilityZip.HangingOn(player)?.ReleaseForZip(player);
        Vector3 target = transform.TransformPoint(new Vector3((float)Simulation.Player.x, (float)Simulation.Player.y, 0f));
        target.z = player.transform.position.z;
        if (Vector2.Distance(player.transform.position, target) < near) return;
        WavePlayerStart.Relocate(player, target, true);
    }

    private void SetInputLock(bool on)
    {
        lockWanted = on;
        ApplyInputLock();
    }

    // 방 전환은 끝날 때 모든 입력 막기를 지운다. 전환 중에는 전환이 막고 있으므로 걸지 않고, 끝난 프레임의 LateUpdate에서 건다.
    private void ApplyInputLock()
    {
        bool on = lockWanted && !IsRoomChanging;
        var ui = UIManager.Instance;
        if (on == inputLocked || ui == null) return;
        inputLocked = on;
        if (on) ui.PushGameplayBlock();
        else ui.PopGameplayBlock();
    }

    private void HidePlayer(PlayerController player)
    {
        if (hiddenRenderers.Count > 0) return;
        foreach (var part in player.GetComponentsInChildren<Renderer>(true))
        {
            hiddenRenderers.Add((part, part.forceRenderingOff));
            part.forceRenderingOff = true;
        }
        foreach (var canvas in player.GetComponentsInChildren<Canvas>(true))
        {
            hiddenCanvases.Add((canvas, canvas.enabled));
            canvas.enabled = false;
        }
    }

    private void ShowPlayer()
    {
        foreach (var (part, off) in hiddenRenderers) if (part != null) part.forceRenderingOff = off;
        foreach (var (canvas, on) in hiddenCanvases) if (canvas != null) canvas.enabled = on;
        hiddenRenderers.Clear();
        hiddenCanvases.Clear();
    }

    bool IDestroyerChaseHost.TryHurt(double damage, ChaseHitCause cause)
    {
        var player = Player;
        if (player == null || rules.ignoreCatch || state != State.Playing) return false;
        PlayerHealth health = player.Health;
        // 체력이 모두 닳을 피해면 사망 대신 되돌아올 자리로 보낸다. 피격 반응은 그대로 주되 체력 1을 남긴다.
        float scale = Mathf.Max(0.01f, DifficultyRules.IncomingDamageMultiplier(DataManager.Difficulty));
        var traits = player.AbilityManager.AttackAbility != null ? player.AbilityManager.AttackAbility.Traits : null;
        float barrier = traits != null ? traits.Barrier : 0f;
        bool fatal = (float)damage * scale - barrier >= health.currentHP;
        float given = fatal ? Mathf.Max(0.01f, health.currentHP - 1f + barrier) / scale : (float)damage;
        Vector3 source = SourceOf(cause);
        float taken = health.TakeDamageAndGetLoss(new WeaponBaseSO.DamageInfo { damage = given, damageType = DamageType.Normal }, source);
        if (taken <= 0f) return false;
        effects.PlayerHit(new Vector2((float)Simulation.Player.x, (float)Simulation.Player.y), false);
        if (sound != null) sound.PlayerHurt(player.transform.position);
        if (hud != null) hud.PlayerHurt();
        if (fatal) Simulation.Catch(cause);
        else Hits++;
        return true;
    }

    /// <summary>피해가 온 자리: 바위는 머리 위, 톱날은 가장 가까운 톱날.</summary>
    private Vector3 SourceOf(ChaseHitCause cause)
    {
        ChasePlayerState body = Simulation.Player;
        var from = new Vector2((float)body.x, (float)body.y + 1f);
        double nearest = double.MaxValue;
        if (cause == ChaseHitCause.Saw)
            foreach (ChaseAnchor saw in course.course.saws)
            {
                double distance = DestroyerChaseMath.Distance(saw.x, saw.y, body.x, body.y);
                if (distance >= nearest) continue;
                nearest = distance;
                from = new Vector2((float)saw.x, (float)saw.y);
            }
        return transform.TransformPoint(from);
    }

    bool IDestroyerChaseHost.TryCatch(ChaseHitCause cause)
    {
        var player = Player;
        if (player == null || state != State.Playing || (rules.ignoreCatch && cause != ChaseHitCause.Fall)) return false;
        state = State.Returning;
        returnTime = 0f;
        restored = false;
        Catches++;
        SetInputLock(true);
        player.ResetCombatState();
        FacilityZip.HangingOn(player)?.ReleaseForZip(player);
        hold.HoldForPassage(true);
        player.Velocity = player.externalForce = Vector2.zero;
        var at = new Vector2((float)Simulation.Player.x, (float)Simulation.Player.y);
        effects.PlayerHit(at, true);
        if (cause == ChaseHitCause.Bite) HidePlayer(player);
        else if (!Simulation.Boss.hidden && Vector2.Distance(at, new Vector2((float)Simulation.Boss.x, (float)Simulation.Boss.y)) < ShownRoarDistance)
        {
            // 물린 것이 아니면 멈춰 선 보스가 포효한다.
            Bellow(0.8f, 0.7f, 0f, true);
        }
        if (sound != null) sound.PlayerCaught(player.transform.position);
        if (hud != null) hud.ShowCaught(cause, course.course.checkpoints[Simulation.Checkpoint].displayName);
        return true;
    }

    // ------------------------------------------------------------------ 진행

    private void FixedUpdate()
    {
        var player = Player;
        if (player == null || waves.IsHalted) return;
        // 방 전환은 Player를 입구로 옮기고 끝난다. 중간 자리에서 시작하는 시험이면 전환이 끝난 뒤 그 자리로 다시 옮긴다.
        if (state == State.Waiting && !IsRoomChanging) MovePlayer(StartTolerance);
        if (state != State.Playing && state != State.Returning) return;
        ChasePlayerState body = Simulation.Player;
        if (state == State.Playing)
        {
            SetInputLock(Simulation.Phase == ChasePhase.Intro);
            Vector3 at = transform.InverseTransformPoint(player.transform.position);
            body.x = at.x;
            body.y = at.y;
            body.velocityY = player.Velocity.y;
            body.grounded = player.IsGrounded;
            body.attaching = FacilityZip.Runner != null && FacilityZip.Runner.IsZipping;
        }
        rig.Remember();
        Simulation.Step();
        foreach (var cue in Simulation.Cues) Handle(cue);
        Simulation.Cues.Clear();
        effects.FlushBroken();
        terrain.ApplyColliders();
        devices.Step();
        if (Simulation.Phase == ChasePhase.Run || state == State.Returning) Seconds += Time.fixedDeltaTime;
        if (state == State.Returning) StepReturn(player);
        else if (Simulation.BattleTime >= 0 && !cleared) StepClear();
    }

    private void StepClear()
    {
        battleTime += Time.fixedDeltaTime;
        if (battleTime < ClearDelay) return;
        cleared = true;
        waves.HandleCustomTrigger(clearKey);
    }

    private void StepReturn(PlayerController player)
    {
        float before = returnTime;
        returnTime += Time.fixedDeltaTime;
        if (before < FadeOutAt && returnTime >= FadeOutAt) UIManager.Instance.StartScreenFade(1f, FadeOutTime);
        if (!restored && returnTime >= RestoreAt)
        {
            restored = true;
            Simulation.RestoreCheckpoint();
            ApplyRestoredState();
            if (sound != null) sound.Silence();
            MovePlayer(0f);
            player.Health.Heal(new WeaponBaseSO.DamageInfo { damage = player.Health.maxHP }, false);
            ShowPlayer();
            framing.Cut();
        }
        if (returnTime < FadeInAt) return;
        if (hud != null) hud.HideCaught();
        UIManager.Instance.StartScreenFade(0f, FadeInTime);
        FinishReturn();
        state = State.Playing;
        SetInputLock(Simulation.Phase == ChasePhase.Intro);
    }

    /// <summary>되돌아가는 도중에 웨이브가 끊기거나 방을 나가면 가려 둔 화면과 Player를 원래대로 돌려놓는다.</summary>
    private void LeaveReturn()
    {
        if (state != State.Returning) return;
        if (UIManager.Instance != null) UIManager.Instance.StartScreenFade(0f, 0f);
        FinishReturn();
        state = State.Idle;
    }

    private void FinishReturn()
    {
        ShowPlayer();
        if (hold != null && hold.IsHoldingPlayer) hold.Release();
        if (hud != null) hud.HideCaught();
    }

    private void Handle(in ChaseCue cue)
    {
        switch (cue.kind)
        {
            case ChaseCueKind.Roar:
                Bellow((float)cue.duration, cue.big ? 1f : cue.strong ? 0.85f : 0.5f, cue.big ? 1f : 0f);
                break;
            case ChaseCueKind.Bite: Bellow(0.4f, 0.5f, 0f); break;
            case ChaseCueKind.BeamFired:
                rig.Life.Fired();
                beam.Fired();
                break;
            case ChaseCueKind.BattleReady:
                if (hud != null) hud.Say("전투 시작 — 시험 훈련은 여기까지", 4f);
                break;
        }
        effects.Handle(cue);
        if (hud != null) hud.Handle(cue);
        var player = Player;
        if (sound != null && player != null) sound.Handle(cue, Simulation, player.transform.position);
    }

    /// <summary>포효 한 번: 몸(움츠렸다 내지르고 떤다)과 화면(노멀맵 굴절)을 함께 울린다. self = 멈춰 서서 스스로 내는 울음.</summary>
    private void Bellow(float duration, float amount, float wide, bool self = false)
    {
        rig.Life.Roar(duration, amount, self);
        howl.Add(duration, amount, wide);
    }

    private void OnGrowled(float duration, float amount)
    {
        howl.Add(duration, amount, 1f);
        var player = Player;
        if (sound != null && player != null) sound.Growl(amount, player.transform.position);
    }

    // 카메라와 Player의 화면 자리는 FixedMotionPresentation(실행 순서 99)이 먼저 정한다.
    private void LateUpdate()
    {
        ApplyInputLock();
        var player = Player;
        if (player == null) return;
        bool running = !waves.IsHalted && (state == State.Playing || state == State.Returning);
        float dt = running ? Time.deltaTime : 0f;
        float alpha = Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
        FixedMotionBody.GetPresentationPose(player.transform, out Vector3 world, out _);
        Vector2 at = transform.InverseTransformPoint(world);
        Camera view = Camera.main;
        Rect window = Window(view, at);

        rig.Present(alpha, dt);
        beam.Present(dt);
        effects.Present(dt, window, at, state == State.Playing && Simulation.Phase == ChasePhase.Run);
        switches.Present(window);
        terrain.ApplyMeshes();
        if (!running)
        {
            howl.Clear();
            rumble.Stop();
            if (sound != null) sound.Silence();
            if (hud != null) hud.Present(dt, view, world, Seconds, Catches);
            return;
        }
        howl.Present(dt, at);
        if (dt > 0f) rumble.Update((float)Simulation.Shake, world);
        if (sound != null) sound.Present(Simulation, rig.Life, world, dt);
        if (hud == null) return;
        Vector2 mouth = rig.Pose.MouthAt((float)DestroyerChaseBoss.HeadReach);
        hud.Present(dt, view, transform.TransformPoint(mouth), Seconds, Catches);
    }

    /// <summary>카메라에 보이는 범위(방 좌표).</summary>
    private Rect Window(Camera view, Vector2 fallback)
    {
        if (view == null) return new Rect(fallback, Vector2.zero);
        Vector2 center = transform.InverseTransformPoint(view.transform.position);
        var half = new Vector2(view.orthographicSize * view.aspect, view.orthographicSize);
        return new Rect(center - half, half * 2f);
    }
}
