#if UNITY_EDITOR || CTC_LOCAL_TEST
using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>한 PC에서 실행하는 개발 빌드의 창, 저장소, 보조 입력과 계측을 관리한다.</summary>
internal sealed class LocalCoopLab
{
    public static int Seat { get; private set; }
    public static int Port { get; private set; }
    public static int Count { get; private set; }
    public static ulong Run { get; private set; }
    static bool probe;
    static string runDirectory;
    readonly CoopSession session;
    readonly LocalParty network;
    readonly CoopPanel panel;
    readonly IntPtr[] windows = new IntPtr[4];
    bool started, assisted = true, metrics = true;
    int frames, fps, leader, attacks;
    float sample, nextRead, nextDisplay, nextJump, jumpUntil, previousX, stuckSince;
    bool attacking, requestTarget;
    int probeLeader = 1, sharedFrames;
    string display;
    static float Now => Time.realtimeSinceStartup;

#if CTC_LOCAL_TEST
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
    static void Configure()
    {
        var args = Environment.GetCommandLineArgs();
        string Arg(string key)
        {
            int i = Array.IndexOf(args, key);
            return i >= 0 && i + 1 < args.Length ? args[i+1] : "";
        }
        probe = Array.IndexOf(args, "-coopProbe") >= 0;
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "2DCTC", "CoopLab");
        // 잘못된 인자나 직접 실행 때도 일반 저장소가 선택되지 않게 한다.
        DataManager.DirectoryOverride = Path.Combine(root, "Unassigned", Guid.NewGuid().ToString("N"));
        if (!int.TryParse(Arg("-coopSeat"), out int seat) || !int.TryParse(Arg("-coopCount"), out int count)
            || !int.TryParse(Arg("-coopPort"), out int port) || !ulong.TryParse(Arg("-coopRun"), out ulong run)
            || run == 0 || port < 1024 || port > 65535 || count < 2 || count > 4 || seat < 1 || seat > count)
        {
            Debug.LogError("CoopLab.exe에서 인원을 선택하세요.");
            Application.Quit(2);
            return;
        }
        Seat = seat;
        Port = port;
        Count = count;
        Run = run;
        runDirectory = Path.Combine(root, "Runs", run.ToString());
        DataManager.DirectoryOverride = Path.Combine(probe ? runDirectory : root, "Profiles", seat + "P");
        Application.runInBackground = true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void PrepareProfile()
    {
        if (Seat == 0) return;
        string path = Path.Combine(DataManager.DirectoryOverride, "save_slot_1.json");
        Directory.CreateDirectory(DataManager.DirectoryOverride);
        if (File.Exists(path)) return;
        var save = new SaveData { isFirstStart = false, onboardingStep = SaveData.OnboardingDone };
        foreach (var entry in TrainingCatalogSO.Load().entries)
            if (entry != null && !entry.alwaysAvailable && !string.IsNullOrEmpty(entry.TrainingId))
                save.trainingRoomRecords.Add(new TrainingRoomSaveData
                {
                    trainingId = entry.TrainingId, bestGrade = Grade.Pass, bestHitCount = 1, bestTimeSeconds = 60f
                });
        save.completedEvents.AddRange(new[] { nameof(GameEventId.UnlockUpgrade), nameof(GameEventId.UnlockSelfTraining),
            nameof(GameEventId.UnlockChecklist), "FieldTerminalTutorial" });
        File.WriteAllText(path, JsonUtility.ToJson(save));
    }
#endif

    public LocalCoopLab(CoopSession session, LocalParty network, CoopPanel panel)
    {
        this.session = session;
        this.network = network;
        this.panel = panel;
        network.FindTarget = NearestEnemy;
        network.Disconnected = session.Disconnect;
        panel.hint.rectTransform.sizeDelta = new Vector2(1880, 95);
        panel.hint.rectTransform.anchoredPosition = new Vector2(0, -476);
        panel.hint.fontSize = 29;
        panel.hint.richText = true;
        panel.window.transform.Find("Channel").GetComponent<TMPro.TextMeshProUGUI>().text = "C T C    /    L O C A L";
        sample = Now;
        Debug.Log($"[CoopLab] {Seat}P  {DataManager.DirectoryOverride}");
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern IntPtr FindWindowW(string className, string windowName);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);

    int Selected()
    {
        if (probe) return probeLeader;
        var foreground = GetForegroundWindow();
        int selected = 0;
        for (int i = 0; i < Count; i++)
        {
            if (windows[i] == IntPtr.Zero || !IsWindow(windows[i]))
                windows[i] = FindWindowW(null, $"CTC Local {i+1}P [{Run}]");
            if (windows[i] != IntPtr.Zero && foreground == windows[i]) selected = i+1;
        }
        return selected == 0 && Application.isFocused ? Seat : selected;
    }

    public void Tick(bool lobby, CoopView view)
    {
        if (Seat == 0) return;
        if (!started && lobby && GameManager.Instance.Player.CanReceiveInput)
        {
            started = true;
            Connect();
        }
        leader = Selected();
        bool manual = !probe && leader == Seat && Application.isFocused;
        AudioListener.volume = manual ? 1f : 0f;
        if (manual && Keyboard.current is { } keyboard)
        {
            for (int i = 0; i < Count; i++)
                if (keyboard[(Key)((int)Key.F1+i)].wasPressedThisFrame && windows[i] != IntPtr.Zero)
                    SetForegroundWindow(windows[i]);
            if (keyboard.f5Key.wasPressedThisFrame) assisted = !assisted;
            if (keyboard.f6Key.wasPressedThisFrame && Seat == 1) network.NextDelay();
            if (keyboard.f7Key.wasPressedThisFrame && Seat == 1) network.NextLoss();
            if (keyboard.f8Key.wasPressedThisFrame) ToggleConnection(lobby);
            if (keyboard.f9Key.wasPressedThisFrame) metrics = !metrics;
        }
        if (probe && session.SharedFocus) sharedFrames++;
        if (probe && Now >= nextRead)
        {
            nextRead = Now + .1f;
            ReadCommand(lobby);
            if (requestTarget && session.Hosting && session.Party.Training) TrySpawnProbeTarget();
        }
        Drive(manual, view);
        if (probe && session.Hosting)
        {
            bool any = false;
            for (int i = 1; i < Count; i++)
                any |= session.bodies[i] != null && session.bodies[i].IsPerformingAttack;
            if (any && !attacking) attacks++;
            attacking = any;
        }
        frames++;
        if (Now - sample < 1) return;
        fps = Mathf.RoundToInt(frames / (Now - sample));
        frames = 0;
        sample = Now;
        if (probe) Report(view);
    }

    void Connect()
    {
        if (Seat == 1) session.Create();
        else session.Join(1);
    }

    void ToggleConnection(bool lobby)
    {
        if (session.Hosting || session.Guest || session.Busy)
        {
            // 먼저 소켓을 끊어 상대 창에서 실제 연결 종료 경로를 거치게 한다.
            network.Leave();
            session.Leave("로컬 연결 끊김 · 로비에서 F8로 복귀");
        }
        else if (lobby) Connect();
        else panel.Notify("로비로 돌아온 뒤 F8을 누르세요.");
    }

    Vector2? NearestEnemy(int index)
    {
        var body = session.bodies[index];
        if (body == null || !body.isActiveAndEnabled || !session.Party.Training || EnemyPool.Instance == null) return null;
        float best = 7 * 7;
        Vector2? result = null;
        foreach (var enemy in EnemyPool.Instance.ActiveEnemies)
        {
            if (enemy == null || !enemy.isActiveAndEnabled || enemy.Health == null || enemy.Health.currentHP <= 0) continue;
            float distance = (enemy.transform.position - body.transform.position).sqrMagnitude;
            if (distance >= best) continue;
            best = distance;
            result = enemy.transform.position;
        }
        return result;
    }

    Vector2? Position(int slot, CoopView view)
    {
        if (view != null) return view.active[slot] ? view.positions[slot] : null;
        var p = session.bodies[slot];
        return p != null && p.isActiveAndEnabled ? (Vector2)p.transform.position : null;
    }

    void Drive(bool manual, CoopView view)
    {
        var input = InputManager.Instance;
        if (input == null) return;
        if (manual) { input.SimulateLocalInput(false, 0, false, false); return; }
        float move = 0;
        bool jump = false, attack = false;
        if (assisted && leader > 0 && leader != Seat && !panel.Visible && (session.Hosting || session.Guest)
            && Position(Seat-1, view) is Vector2 me)
        {
            Vector2 follow = Position(leader-1, view) ?? me;
            var target = session.Hosting ? NearestEnemy(0) : network.Target;
            if ((follow - me).sqrMagnitude > 100) target = null;
            Vector2 delta = (target ?? follow) - me;
            float gap = target.HasValue ? 1.25f : 1f + .45f * Seat;
            if (Mathf.Abs(delta.x) > gap) move = Mathf.Sign(delta.x);
            if (move == 0 || Mathf.Abs(me.x - previousX) > .25f) { previousX = me.x; stuckSince = Now; }
            if (Now >= nextJump && (delta.y > 1.2f || Now - stuckSince > .65f))
            {
                jumpUntil = Now + .16f;
                nextJump = Now + .9f;
            }
            jump = Now < jumpUntil;
            attack = target.HasValue && Mathf.Abs(delta.x) < 2.8f && Mathf.Abs(delta.y) < 2.2f && Now % .45f < .32f;
            if (attack && Mathf.Abs(delta.x) > .35f) move = Mathf.Sign(delta.x);
        }
        if (probe && Seat == leader && Position(Seat-1, view).HasValue)
        {
            bool training = session.Hosting ? session.Party.Training : view != null && view.InTraining;
            if (!training && (!session.Hosting || session.Party.Count == Count))
                move = Now % 3 < 1.5f ? -1 : 1;
        }
        input.SimulateLocalInput(true, move, jump, attack);
    }

    public void Draw()
    {
        if (!metrics || Seat == 0) return;
        if (Now >= nextDisplay)
        {
            nextDisplay = Now + .25f;
            string status = session.Hosting ? $"호스트 {session.Party.Count}/{Count}" : session.Guest ? "참가" : session.Busy ? "연결 중" : "연결 끊김";
            string mode = leader == Seat ? "조작" : assisted && leader > 0 ? $"{leader}P 추적" : "대기";
            string color = ColorUtility.ToHtmlStringRGB(panel.badges[Seat-1].color);
            display = $"<color=#{color}>{Seat}P  {status}  {mode}</color>    {fps} FPS    RTT {network.Ping} ms    송신 {network.Up / 1024f:0.0}   수신 {network.Down / 1024f:0.0} KiB/s"
                + $"    지연 {network.Delay} ms    손실 {network.Loss}%";
        }
        string hint = panel.hint.text;
        panel.hint.text = display + "\n<size=25>" + (string.IsNullOrEmpty(hint) ? "" : hint + "    ")
            + $"F1~4 창    F5 자동 {(assisted ? "ON" : "OFF")}    " + (Seat == 1 ? "F6 지연    F7 손실    " : "")
            + "F8 접속/해제    F9 표시</size>";
    }

    // 검증 실행은 일반 프로필·실제 키보드와 격리한다. 시험 폴더에서 정해진 동작만 읽는다.
    void ReadCommand(bool lobby)
    {
        string path = Path.Combine(runDirectory, Seat + "P.action");
        if (!File.Exists(path)) return;
        string command;
        try { command = File.ReadAllText(path).Trim(); File.Delete(path); }
        catch (IOException) { return; }
        switch (command)
        {
            case "quit": Application.Quit(); break;
            case "lead2": probeLeader = 2; break;
            case "lead1": probeLeader = 1; break;
            case "agree": session.VoteLocal(true); break;
            case "decline": session.VoteLocal(false); break;
            case "door" when session.Hosting && session.Party.Training:
                var stage = session.Stage;
                if (stage == null) break;
                foreach (var door in stage.Doors)
                {
                    if (door == null || door.State != DungeonDoor.DoorState.Open) continue;
                    var avatar = session.bodies[0];
                    var offset = avatar.GetComponent<Collider2D>().bounds.center-avatar.transform.position;
                    var mouth = door.MouthRect;
                    var x = door.Side == DungeonDoorSide.Right ? mouth.xMin+.05f : mouth.xMax-.05f;
                    avatar.ResetPlayerPosition(new Vector3(x,mouth.center.y,0)-offset);
                    break;
                }
                break;
            case "target" when session.Hosting: requestTarget = true; break;
            case "toggle": ToggleConnection(lobby); break;
            case "lag" when session.Hosting: network.NextDelay(); network.NextLoss(); break;
            case "training" when session.Hosting && lobby:
                var host = UnityEngine.Object.FindFirstObjectByType<TrainingRoomHost>(FindObjectsInactive.Include);
                var entry = Array.Find(TrainingCatalogSO.Load().entries, e => e.TrainingId == "CombatBasic");
                RoomTransitionManager.Instance.RequestTransition(new RoomTransitionRequest
                {
                    targetRoom = host.GetComponent<Room>(), teleportPoint = host.entryPoint, waveData = entry.waveData
                });
                break;
        }
    }

    // 던전의 시작 방은 전투가 없다. 격리 검사에서만 카탈로그의 적 하나를 기존 풀로 잠시 꺼낸다.
    void TrySpawnProbeTarget()
    {
        var waves = RoomManager.Instance.CurrentRoom.WaveManager;
        if (waves == null || !waves.IsWaveActive || RoomTransitionManager.Instance.IsTransitioning) return;
        var course = Array.Find(TrainingCatalogSO.Load().entries, e => e.TrainingId == "CombatBasic");
        var info = Array.Find(course.waveData.waves[0].spawnObjects,
            item => item?.prefab != null && item.prefab.GetComponent<EnemyController>() != null);
        requestTarget = false;
        var origin = session.bodies[1].transform.position;
        var enemy = waves.SpawnEnemy(info, origin + Vector3.right * 1.65f, true);
        if (enemy == null) Debug.LogError("[CoopLab] 검사용 적 생성 실패");
        else Debug.Log($"[CoopLab] 검사용 적 {enemy.name} {enemy.transform.position}");
    }

    void Report(CoopView view)
    {
        int active = 0;
        for (int i = 0; i < 4; i++) if (Position(i, view).HasValue) active++;
        bool training = session.Hosting ? session.Party.Training : view != null && view.InTraining;
        string role = session.Hosting ? "host" : session.Guest ? "guest" : "out";
        Debug.Log($"[LOCAL] seat={Seat} role={role} count={session.Party?.Count ?? 0} active={active} training={training} leader={leader} " +
            $"x={Position(Seat-1,view)?.x:0.00} attacks={attacks} delay={network.Delay} loss={network.Loss} dropped={network.Dropped} " +
            $"chamber={session.Chamber} shared={sharedFrames} vote={session.Voting} " +
            $"fps={fps} ping={network.Ping} tx={network.Up} rx={network.Down} target={(session.Hosting ? NearestEnemy(0) : network.Target)?.x:0.00}");
    }
}
#endif
