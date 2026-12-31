using Unity.Cinemachine;
using UnityEngine;

// 움직이는 승강기 좌표계에서 플레이한다. 바닥과 캐릭터 모터는 계속 같은 좌표를 쓴다.
// 하나의 Wave 안에서 DungeonEncounter를 교체하므로 분기 때 방을 다시 만들지 않는다.
[DisallowMultipleComponent]
public sealed class SoloLiftTraining : MonoBehaviour
{
    public const string Goal = "SoloLiftSummit";
    public const float Left = -4, Middle = 11, Floor = -3, Pitch = 46, Rise = 64;
    const float TurnSpeed = 30, ApproachTime = 1.5f, BrakeTime = 2.8f;
    public enum Segment { Entry, Fight, Fork, Diagonal, Brake, Summit, Express }
    public const float ExpressDuration = 4.4f;
    const float Acceleration = 1.12f, Cruise = 2.08f, Deceleration = 1.2f, Peak = 156;
    public SoloLiftCourseSO course;
    public SoloLiftHud hudPrefab;
    public Segment State { get; private set; }
    public int Stage { get; private set; }
    public int Lever { get; private set; } = -1;
    public int ArrivalDirection { get; private set; }
    public float Altitude { get; private set; }
    public float TravelX { get; private set; }
    public float Speed { get; private set; }
    public float Heading { get; private set; }
    public float TimeInSegment { get; private set; }
    public float ForkHeight { get; private set; }
    public float ForkX { get; private set; }
    public float ShaftStart { get; private set; } = 15;
    public float Elapsed { get; private set; }
    public float ExpressProgress { get; private set; }
    public int Zone => Stage >= 9 || Stage == 8 && ExpressProgress >= .5f ? 2 :
        Stage >= 6 || Stage == 5 && ExpressProgress >= .5f ? 1 : 0;
    public float Wide => State switch
    {
        Segment.Fork => Ease(TimeInSegment / .88f),
        Segment.Diagonal or Segment.Express => 1,
        Segment.Fight when Stage > 1 => firstSpawn < 0 ? 1 : 1 - Ease((TimeInSegment-firstSpawn)/1.08f),
        _ => 0
    };
    public float SummitHeight { get; private set; }
    public float Distance { get; private set; }
    public int Defeated { get; private set; }
    public int[] History { get; private set; }
    public DungeonEncounter Encounter { get; private set; }
    public WaveManager Waves { get; private set; }
    public bool Running { get; private set; }
    public float RemainingSeconds => Mathf.Max(0, course.selectionSeconds - TimeInSegment);
    public bool AtTop => State == Segment.Summit;
    public Vector3 Deck => transform.TransformPoint(new Vector3(Middle, Floor));
    public float Elevation
    {
        get
        {
            if (Stage == 0) return 0;
            if (AtTop) return course.stages.Length;
            float approach = State switch
            {
                Segment.Fork => .72f * Ease(TimeInSegment / course.selectionSeconds),
                Segment.Diagonal => .72f + .28f * Ease(TimeInSegment * TurnSpeed / Rise),
                Segment.Brake => Ease(TimeInSegment / BrakeTime),
                Segment.Express => 1,
                _ => 0
            };
            return Stage - (1 - approach) * Mathf.Exp(-(Altitude - startHeight) / 360f);
        }
    }

    float startHeight, startSpeed, lane, forkStart, previousAxis, firstSpawn;
    int clearedBefore;
    BoxCollider2D backRail;
    SoloLiftCamera motion;
    SoloLiftHud hud;
    CinemachineImpulseManager.ImpulseEvent shake;
    Coroutine spawning;
    Transform Player => GameManager.Instance != null && GameManager.Instance.Player != null ? GameManager.Instance.Player.transform : null;
    static float Ease(float t) => Mathf.SmoothStep(0, 1, t);

    void OnEnable()
    {
        var content = GetComponentInParent<TrainingRoomContent>();
        if (!Application.isPlaying || content == null || content.waves == null) return;
        Waves = content.waves;
        if (Waves.Data == null || Waves.Data.waves.Length != 1 || Waves.Data.waves[0].customTriggerKey != Goal) return;
        if (backRail == null)
        {
            var gate = new GameObject("BoardingRail") { layer = LayerMask.NameToLayer("Platform") };
            gate.transform.SetParent(transform, false);
            gate.transform.localPosition = new Vector3(Left - .5f, Floor + 8.5f);
            backRail = gate.AddComponent<BoxCollider2D>();
            backRail.size = new Vector2(1, 17);
        }
        if (motion == null && content.roomCamera != null)
            motion = content.roomCamera.gameObject.AddComponent<SoloLiftCamera>();
        if (motion != null) motion.Source = this;
        ResetRun();
        Waves.WaveStarted += Begin;
        Waves.WavesReset += ResetRun;
        Waves.WaveEnded += End;
        if (Waves.IsWaveActive) Begin(Waves.Data.waves[0]);
    }

    void OnDisable()
    {
        if (Waves != null)
        {
            Waves.WaveStarted -= Begin;
            Waves.WavesReset -= ResetRun;
            Waves.WaveEnded -= End;
        }
        if (motion != null) motion.Source = null;
        if (backRail != null) backRail.enabled = false;
        End();
    }

    void OnDestroy()
    {
        if (motion != null) Destroy(motion);
        if (hud != null) Destroy(hud.gameObject);
    }

    void StopEncounter()
    {
        if (spawning != null) StopCoroutine(spawning);
        spawning = null;
        if (Encounter == null) return;
        Encounter.EnemySpawned -= Spawned;
        Encounter.Stop(true, true);
        Encounter = null;
    }

    void End()
    {
        Running = false;
        ReleaseShake();
        StopEncounter();
        Speed = Heading = 0;
    }

    void ReleaseShake()
    {
        if (shake != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.EndHeldShake(shake);
        shake = null;
    }

    void ResetRun()
    {
        End();
        backRail.enabled = false;
        Stage = ArrivalDirection = Defeated = clearedBefore = 0;
        Lever = -1;
        lane = TravelX = Altitude = Distance = startHeight = previousAxis = 0;
        ForkHeight = SummitHeight = float.PositiveInfinity;
        ForkX = 0;
        ShaftStart = 15;
        Elapsed = ExpressProgress = 0;
        History = new int[course.stages.Length - 1];
        Switch(Segment.Entry);
    }

    void Begin(Wave wave)
    {
        if (wave.customTriggerKey != Goal) return;
        ResetRun();
        GetComponent<SoloLiftScenery>().CoverTerrain();
        Running = true;
        if (hud == null)
        {
            var ui = DungeonUiPlacement.Instantiate(hudPrefab.gameObject, DungeonUiPlacement.Slot.AfterScoreboard);
            if (ui != null)
            {
                hud = ui.GetComponent<SoloLiftHud>();
                hud.Bind(this);
            }
        }
    }

    void Switch(Segment next)
    {
        State = next;
        TimeInSegment = 0;
        startSpeed = Speed;
    }

    static float GroundPivot(EnemyController enemy)
    {
        if (enemy.TryGetComponent<BoxCollider2D>(out var box)) return box.size.y * .5f - box.offset.y;
        if (enemy.TryGetComponent<CircleCollider2D>(out var disk)) return disk.radius - disk.offset.y;
        if (enemy.TryGetComponent<CapsuleCollider2D>(out var capsule)) return capsule.size.y * .5f - capsule.offset.y;
        return 1.5f;
    }

    void StartFight()
    {
        StopEncounter();
        Stage++;
        ExpressProgress = 0;
        firstSpawn = -1;
        Heading = 0;
        startHeight = Altitude;
        Switch(Segment.Fight);
        var row = course.stages[Stage - 1];
        var lineup = row.Lineup(ArrivalDirection);
        var spawns = new WaveSpawnInfo[lineup.Length];
        for (int i = 0; i < spawns.Length; i++)
        {
            var enemy = lineup[i];
            float x = row.boss ? 4.5f : (i % 2 == 0 ? 1 : -1) * (4.5f + (i % 3) * 2.6f);
            float height = course.IsFlying(enemy) ? (row.boss ? 5.8f : 4.4f + i % 3 * 1.7f) : GroundPivot(enemy) + .12f;
            spawns[i] = new WaveSpawnInfo {
                prefab = enemy.gameObject, isRequiredToClear = true, isBossEnemy = row.boss,
                spawnPosition = new Vector2(x, height), spawnDelay = i == spawns.Length - 1 ? 0 : row.interval
            };
        }
        var pacing = new DungeonEncounterPacing {
            concurrentCap = course.concurrentLimit, closeWaitLimit = .38f, relocateAttempts = 1,
            tooClose = point => Player != null && Vector2.Distance(point, Player.position) < (row.boss ? 5f : 3f),
            relocate = (items, from, to, attempt, points) =>
            {
                for (int i = 0; i < points.Length; i++) points[i].x *= -1;
                return true;
            }
        };
        clearedBefore = Defeated;
        Encounter = new DungeonEncounter(Waves, spawns, Deck, .58f, transform, pacing, false);
        Encounter.EnemySpawned += Spawned;
        spawning = StartCoroutine(Encounter.Run());
    }

    void Spawned(EnemyController enemy, Vector3 point)
    {
        if (firstSpawn < 0) firstSpawn = TimeInSegment;
    }

    void FinishFight()
    {
        // 다음 교전도 같은 Wave다. 방 전환을 기다리지 않고 보스 연출을 여기서 끝낸다.
        if (course.stages[Stage - 1].boss)
        {
            if (RoomManager.Instance != null && RoomManager.Instance.CurrentRoom != null)
                RoomManager.Instance.CurrentRoom.ResetBossEntryCamera();
            if (UIManager.Instance != null) UIManager.Instance.ShowBossHP(false);
        }
        if (Stage == course.stages.Length)
        {
            SummitHeight = Altitude + Speed * BrakeTime * .5f;
            Switch(Segment.Brake);
            return;
        }
        Switch(Segment.Fork);
        forkStart = Altitude;
        ForkX = lane;
        ForkHeight = forkStart + TurnSpeed * course.selectionSeconds + (startSpeed - TurnSpeed) * ApproachTime * .5f;
        previousAxis = ReadAxis();
    }

    static float ReadAxis() => InputManager.Instance == null ? 0 : InputManager.Instance.Move.x;
    void Update()
    {
        if (!Running || Waves == null) return;
        if (Waves.IsHalted || !Waves.IsWaveActive) { End(); return; }
        if (Time.deltaTime <= 0 || Player == null) return;
        if (State == Segment.Fork)
        {
            // 분기 직전부터 누르고 있던 이동 키는 새 조작으로 보지 않는다.
            float axis = ReadAxis();
            if (Mathf.Abs(axis) > .5f && (Mathf.Abs(previousAxis) <= .5f || axis * previousAxis < 0))
                Lever = axis < 0 ? -1 : 1;
            previousAxis = axis;
        }
        float dt = Time.deltaTime;
        float duration = State == Segment.Fork ? course.selectionSeconds : State == Segment.Diagonal ? Rise / TurnSpeed :
            State == Segment.Express ? ExpressDuration : float.PositiveInfinity;
        float step = Mathf.Min(dt, duration - TimeInSegment);
        Advance(step);
        if (dt > step) Advance(dt - step);
        if (Speed < 4) ReleaseShake();
        else if (shake == null && FeedbackPlayer.Instance != null) shake = FeedbackPlayer.Instance.BeginHeldShake(.12f, Deck);
    }

    void Advance(float dt)
    {
        float y = Altitude, x = TravelX;
        Elapsed += dt;
        TimeInSegment += dt;
        float t = TimeInSegment;
        switch (State)
        {
            case Segment.Entry:
                if (Player.position.x >= Deck.x - 8f)
                {
                    backRail.enabled = true;
                    StartFight();
                }
                break;
            case Segment.Fight:
                Speed = Mathf.Lerp(startSpeed, 48 + Stage * 2, Ease((t-(Stage==1?.34f:0))/1.33f));
                Altitude += Speed * dt;
                Defeated = clearedBefore + Encounter.RequiredTotal - Encounter.RequiredRemaining;
                if (Encounter.IsCleared) FinishFight();
                break;
            case Segment.Fork:
                float u = Mathf.Clamp01(t / ApproachTime);
                Speed = Mathf.Lerp(startSpeed, TurnSpeed, Ease(u));
                Altitude = forkStart + TurnSpeed * t + (startSpeed - TurnSpeed) * ApproachTime * (u - u*u*u + .5f*u*u*u*u);
                if (t >= course.selectionSeconds - .00001f)
                {
                    Altitude = ForkHeight;
                    History[Stage - 1] = Lever;
                    Switch(Segment.Diagonal);
                }
                break;
            case Segment.Diagonal:
                float p = Mathf.Clamp01(t * TurnSpeed / Rise);
                TravelX = lane + Lever * Pitch * Ease(p);
                Heading = Lever * Mathf.Atan(6 * p * (1 - p) * Pitch / Rise);
                Altitude = ForkHeight + p * Rise;
                if (p >= .999999f)
                {
                    ArrivalDirection = Lever;
                    lane += Lever * Pitch;
                    TravelX = lane;
                    Altitude = ForkHeight + Rise;
                    Heading = 0;
                    ShaftStart = Altitude + 6;
                    if (Stage == 5 || Stage == 8) Switch(Segment.Express);
                    else StartFight();
                }
                break;
            case Segment.Express:
                Express(t);
                if (t >= ExpressDuration-.00001f) StartFight();
                break;
            case Segment.Brake:
                float k = Mathf.Clamp01(t / BrakeTime), rest = 1 - k;
                Speed = startSpeed * (1 - Ease(k));
                Altitude = SummitHeight - startSpeed * BrakeTime * (rest * rest * rest - .5f * rest * rest * rest * rest);
                if (k >= 1) Switch(Segment.Summit);
                break;
            case Segment.Summit:
                if (t >= 1.6f) Waves.HandleCustomTrigger(Goal);
                break;
        }
        Distance += new Vector2(TravelX-x, Altitude-y).magnitude;
    }

    // 시안과 같은 가속도 적분으로 매 프레임 고도와 구름 경계를 함께 계산한다.
    static float Integral(float u) => u*u*u*(1-.5f*u);
    void Express(float t)
    {
        float a = Mathf.Clamp01(t / Acceleration), b = Mathf.Clamp01((t-Acceleration-Cruise)/Deceleration);
        float target = 50 + Stage * 2;
        float length = (startSpeed+Peak)*Acceleration*.5f + Peak*Cruise + (Peak+target)*Deceleration*.5f;
        float distance = Acceleration*(startSpeed*a+(Peak-startSpeed)*Integral(a))
            + Peak*Mathf.Clamp(t-Acceleration,0,Cruise) + Deceleration*(Peak*b+(target-Peak)*Integral(b));
        Speed = Mathf.Lerp(Mathf.Lerp(startSpeed,Peak,Ease(a)),target,Ease(b));
        Altitude = ForkHeight + Rise + distance;
        ExpressProgress = Mathf.Clamp01(distance/length);
    }
}
