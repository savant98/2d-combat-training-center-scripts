using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 연구소 3차 원격 방어(2026-12-01 사용자 요청). 방 곳곳의 원격 콘솔(PropRemoteConsole)·
/// 서버 홀 방어 장치(PropDefenseWeapon)와 던전 진행을 잇고(IDungeonRemoteHost), UI에는 읽기 전용 상태(IDungeonRemoteDefenseSource)만 내준다.
/// - 무기 콘솔(게틀링·레이저포): 화면이 서버 홀 실시간 시야로 바뀌고(DungeonServerCctv 실시간 — Player는 그 자리, 게임 입력 차단)
///   그 콘솔에 연결된 서버 홀 장치 한 대를 조종한다(9차 — 아래). 지원 콘솔(방어막 재생성·서버 회복)은 그 자리에서 바로 작동한다.
///   7차(2026-12-02 사용자 — 전격 수류탄 방어 시설 삭제): 무기는 게틀링·레이저포 두 가지다(LabDefenseKind 값 2는 비워 둔다).
/// - 무기 콘솔은 횟수 제한 없이 쓴다(4차). 9차(2026-12-03 사용자): 게틀링 탄창·재장전과 레이저포 과열 잠금은 장치(PropDefenseWeapon)가 스스로 막고,
///   여기서는 그 상태를 UI에 넘긴다(RemoteAmmo·RemoteReloading·RemoteHeat01·RemoteOverheated 등 — 장치 StateChanged = RemoteChanged).
///   지원 콘솔(방어막 재생성·서버 회복)만 콘솔마다 던전당 1회(방·Prop 번호로 기억 — 방을 다시 세워도 같다).
/// - 9차(2026-12-03 사용자 — '생성된 전체 방의 절반에만 원격 방어 시설', '게틀링·레이저포가 1층·2층에 나뉘어 있으니 원격 방어 시설도 시설마다
///   연결된 방어 체계가 달라야'): 무기 콘솔은 생성 때 서버 홀을 뺀 방의 절반에만 서고(DungeonGenerator.PlanRemoteConsoles — 방어막 재생성·서버 회복 콘솔은
///   예외로 늘 선다), 콘솔마다 서버 홀 장치 한 대(DungeonFloor.remoteLinks — "1층 게틀링")에 묶인다. 무기 교체 키로 같은 종류 장치를 바꾸는 전환은 지웠다.
/// - 서버 홀에서는 방어 장치를 직접 상호작용해 같은 방식으로 조종한다(화면은 그대로).
/// - 5차(2026-12-02 사용자 요청 — 방어 시설을 그것이 없는 방에도): 일반 방에 놓인 방어 장치도 그 방에서 직접 조종해 그 방의 적·포탑 Enemy를 쏜다
///   (서버 상태와 무관 — 방을 떠나면 끝).
/// - 7차(2026-12-02 사용자 — '서버실을 중앙으로 … 서버실 중앙과 조종 장비가 같이 보이도록'): 원격 실시간 시야는 서버를 가로 가운데에 두고
///   서버 둘레와 조종 중인 장치가 함께 들어오는 크기로 그린다(최소 Player 평소 시야 — 메인 카메라 직교 크기). 어느 장치를 조종해도 서버 근처 적이 보인다.
/// - 조종 입력: 이동 키 방향으로 포신을 돌리고(키보드 프로필 = 방향키), 마우스를 움직이면 커서를 겨눈다(마우스 조준 프로필의 기본). 발사 = 지금 공격 키(Attack).
///   종료(2026-12-04 사용자 — '원격 방어 시설·방어 시설 모두 공격 키로 공격, 점프 키로 취소'): 직접·원격 모두 점프 키(Jump)를 누르면 끝난다(TickRemote).
///   ESC도 그대로 원격 조종 화면(UI)이 EndRemote를 부른다. 메뉴 취소 키(공격 키와 같은 X)로는 끝내지 않는다.
///   끝낼 때 버튼 상태와 점프 입력 버퍼를 비워 그 점프가 Player 점프로 새지 않게 하고, 시작한 프레임의 점프 눌림은 버린다(시작하자마자 끝나지 않게).
/// - 저절로 끝남: 서버 파괴·구역 제압, 던전 끝·패배·방 이동·컷씬, Player 피격·사망, 일시정지 메뉴, 장치가 사라짐.
/// </summary>
public sealed partial class DungeonManager : IDungeonRemoteHost, IDungeonRemoteDefenseSource, IDungeonRemoteLinkSource
{
    private PropDefenseWeapon remoteWeapon;
    private bool remoteLocal;
    private long remoteSourceKey = -1;
    private PropRemoteConsole remoteConsole;
    private PlayerController remotePlayer;
    private bool remoteBlockPushed;
    private bool remoteMouseAim;
    private Vector2 remoteLastMouse;
    private bool remoteDamaged;
    private bool remoteChangedPending;
    // 9차: 조종 중인 장치 이름(세션을 시작할 때 정한다 — "1층 게틀링", 일반 방 장치는 종류만).
    private string remoteLabel = "";
    private static PauseMenuController remotePauseMenu;
    private readonly HashSet<long> spentConsoles = new HashSet<long>();
    private readonly List<EnemyController> defenseTargets = new List<EnemyController>();
    private readonly List<PropTurretMount> mountBuffer = new List<PropTurretMount>();
    // 직접 조종하는 장치가 놓인 방(서버 홀이면 hallRoom, 5차 — 일반 방이면 그 방). 그 방을 떠나면 끝난다.
    private int remoteRoom = -1;
    private int defenseTargetsFrame = -1;

    /// <summary>지금 조종 중인 방어 장치(검사용, 없으면 null).</summary>
    public PropDefenseWeapon RemoteWeapon => remoteWeapon;
    /// <summary>검증용 입력 대신(회귀 검사 전용 — null이면 실제 입력): 조준 월드 점·발사.</summary>
    public static (Vector2 aim, bool fire)? RemoteInputOverride { get; set; }
    /// <summary>검증용 종료 입력 대신(회귀 검사 전용): 참이면 다음 TickRemote가 점프 키를 누른 것처럼 세션을 끝내고 거짓으로 되돌린다.</summary>
    public static bool RemoteExitOverride { get; set; }
    // 원격 콘솔로 서버 홀을 보는 중(습격 연산 절감을 풀고 홀 소리를 듣는다).
    private bool RemoteViewingHall => remoteWeapon != null && !remoteLocal;

    // ── IDungeonRemoteDefenseSource(UI 읽기 전용) ──
    public bool RemoteActive => remoteWeapon != null;
    public LabDefenseKind RemoteKind => remoteWeapon != null ? remoteWeapon.Kind : LabDefenseKind.Gatling;
    public bool RemoteIsLocal => remoteWeapon != null && remoteLocal;
    public Texture RemoteViewTexture => RemoteViewingHall && cctv != null ? cctv.LiveTexture : null;
    public float RemoteCharge01 => remoteWeapon != null ? remoteWeapon.Charge01 : 0f;
    // 9차: 콘솔·장치마다 장치 한 대에 묶여 바꾸지 않으므로 조종 중에는 늘 0·1(아니면 0·0).
    public int RemoteDeviceIndex => 0;
    public int RemoteDeviceCount => remoteWeapon != null ? 1 : 0;
    public string RemoteDeviceLabel => remoteWeapon != null ? remoteLabel : "";
    // 9차 장치 상태(장치가 종류별로 이미 0을 돌려준다 — 게틀링이 아니면 탄 0·0, 레이저포가 아니면 과열 0).
    public int RemoteAmmo => remoteWeapon != null ? remoteWeapon.Ammo : 0;
    public int RemoteAmmoMax => remoteWeapon != null ? remoteWeapon.AmmoMax : 0;
    public bool RemoteReloading => remoteWeapon != null && remoteWeapon.Reloading;
    public float RemoteReload01 => remoteWeapon != null ? remoteWeapon.Reload01 : 0f;
    public float RemoteHeat01 => remoteWeapon != null ? remoteWeapon.Heat01 : 0f;
    public bool RemoteOverheated => remoteWeapon != null && remoteWeapon.Overheated;
    public float RemoteOverheat01 => remoteWeapon != null ? remoteWeapon.Overheat01 : 0f;
    public event Action RemoteChanged;

    public Vector2 RemoteAimScreen
    {
        get
        {
            var view = RemoteViewCamera();
            if (remoteWeapon == null || view == null) return Vector2.zero;
            Vector2 p = view.WorldToViewportPoint(remoteWeapon.AimPoint);
            // 7차: 원격 시야가 서버 중심이라 장치가 화면 가장자리에 있으면 방향키 조준점(포신 앞 — 지형 또는 최대 사거리)이 화면 밖일 수 있다.
            // 그때는 포신에서 조준점으로 가는 선이 화면 가장자리와 만나는 곳에 조준점을 둔다(조준점이 사라지지 않고 겨눈 방향을 보인다).
            if (p.x < 0f || p.x > 1f || p.y < 0f || p.y > 1f) p = ClipToView(view.WorldToViewportPoint(remoteWeapon.MuzzlePoint), p, .03f);
            return new Vector2(p.x * Screen.width, p.y * Screen.height);
        }
    }

    // from(화면 비율 좌표)에서 to로 가는 선을 화면 안(가장자리 edge 여유)에서 자른 끝점.
    private static Vector2 ClipToView(Vector2 from, Vector2 to, float edge)
    {
        float t = 1f;
        Vector2 d = to - from;
        if (d.x > 1e-5f && to.x > 1f - edge) t = Mathf.Min(t, (1f - edge - from.x) / d.x);
        if (d.x < -1e-5f && to.x < edge) t = Mathf.Min(t, (edge - from.x) / d.x);
        if (d.y > 1e-5f && to.y > 1f - edge) t = Mathf.Min(t, (1f - edge - from.y) / d.y);
        if (d.y < -1e-5f && to.y < edge) t = Mathf.Min(t, (edge - from.y) / d.y);
        var q = from + d * Mathf.Clamp01(t);
        return new Vector2(Mathf.Clamp(q.x, edge, 1f - edge), Mathf.Clamp(q.y, edge, 1f - edge));
    }

    public bool IsConsoleSpent(int room, int propIndex) => spentConsoles.Contains(ConsoleKey(room, propIndex));

    public void EndRemote() => EndRemoteSession(true);

    // ── 9차 원격 콘솔 연결(콘솔 → 서버 홀 장치 한 대) ──

    /// <summary>9차: 지금 방에 선 이 콘솔의 연결(생성 때 정한 서버 홀 장치 한 대 — 무기 콘솔이 아니거나 연결이 없으면 null).</summary>
    public DungeonRemoteLink RemoteLinkOf(PropRemoteConsole console)
    {
        if (console == null || floor == null || stage == null) return null;
        return floor.RemoteLink(currentRoom, stage.PropIndexOf(console));
    }

    /// <summary>9차: 이 콘솔이 조종할 서버 홀 장치(서버 홀에 선 것 — 연결이 없거나 장치가 없으면 null). 조종 중인지 등 지금 상태는 보지 않는다.</summary>
    public PropDefenseWeapon LinkedHallDevice(PropRemoteConsole console)
    {
        var link = RemoteLinkOf(console);
        if (link == null || !HallMode) return null;
        var go = hallStage.PropObject(link.hallProp);
        var weapon = go != null ? go.GetComponentInChildren<PropDefenseWeapon>(true) : null;
        return weapon != null && weapon.Kind == link.kind ? weapon : null;
    }

    /// <summary>9차(IDungeonRemoteLinkSource): 이 콘솔이 조종할 서버 홀 장치 이름(층 포함 — "1층 게틀링"). 연결이 없으면 빈 문자열.</summary>
    public string LinkedDeviceLabel(PropRemoteConsole console)
    {
        var link = RemoteLinkOf(console);
        return link != null ? link.Label : "";
    }

    // 콘솔이 지금 조종을 넘겨받을 수 있는 연결 장치(켜져 있고 콘솔과 같은 종류, 조종 중이 아님).
    private PropDefenseWeapon FreeLinkedDevice(PropRemoteConsole console)
    {
        var weapon = LinkedHallDevice(console);
        return weapon != null && weapon.Kind == console.Kind && weapon.isActiveAndEnabled && !weapon.Controlled ? weapon : null;
    }

    // ── IDungeonRemoteHost(장치가 묻고 요청) ──
    public bool CanUseConsole(PropRemoteConsole console)
    {
        if (console == null || remoteWeapon != null || !HallMode || !HasServer || currentRoom == hallRoom || !CanUseFacilities || !siege.AcceptsSupport) return false;
        int prop = stage != null ? stage.PropIndexOf(console) : -1;
        if (prop < 0) return false;
        if (console.OneShot && spentConsoles.Contains(ConsoleKey(currentRoom, prop))) return false;
        switch (console.Kind)
        {
            case LabDefenseKind.ShieldRestore: return siege.Shield < siege.ShieldMax - .01f;
            case LabDefenseKind.ServerRepair: return siege.Health < siege.HealthMax - .01f;
            default: return FreeLinkedDevice(console) != null;
        }
    }

    public bool TryUseConsole(PropRemoteConsole console)
    {
        if (!CanUseConsole(console)) return false;
        var player = ActivePlayer();
        if (player == null) return false;
        long key = ConsoleKey(currentRoom, stage.PropIndexOf(console));
        var rules = siege.Rules;
        switch (console.Kind)
        {
            case LabDefenseKind.ShieldRestore:
                if (!siege.RestoreShield()) return false;
                LabFeedback.Play(console.ActivateFeedback != null ? console.ActivateFeedback : rules != null ? rules.shieldRestoreFeedback : null, console.transform.position);
                MarkConsoleSpent(key, console);
                return true;
            case LabDefenseKind.ServerRepair:
                if (!siege.Repair(rules != null ? rules.repairFraction : .35f)) return false;
                LabFeedback.Play(console.ActivateFeedback != null ? console.ActivateFeedback : rules != null ? rules.serverRepairFeedback : null, console.transform.position);
                MarkConsoleSpent(key, console);
                return true;
            default:
                // 9차: 생성 때 이 콘솔에 연결한 서버 홀 장치 한 대만 조종한다.
                var weapon = FreeLinkedDevice(console);
                return weapon != null && BeginRemoteSession(weapon, player, false, key, console);
        }
    }

    public bool ConsoleSpent(PropRemoteConsole console)
    {
        if (console == null || !console.OneShot || !HallMode || stage == null) return false;
        int prop = stage.PropIndexOf(console);
        return prop >= 0 && spentConsoles.Contains(ConsoleKey(currentRoom, prop));
    }

    public bool CanUseDefenseLocally(PropDefenseWeapon weapon)
    {
        if (weapon == null || remoteWeapon != null || !HallMode || !CanUseFacilitiesInCombat) return false;
        // 서버 홀 장치: 홀에서, 서버가 지원을 받을 때(3차). 5차 — 일반 방 장치: 그 방에서(방 적 상대 — 서버 상태와 무관).
        if (currentRoom == hallRoom) return HasServer && siege.AcceptsSupport && hallStage.PropIndexOf(weapon) >= 0;
        return stage != null && stage.PropIndexOf(weapon) >= 0;
    }

    public bool TryUseDefenseLocally(PropDefenseWeapon weapon)
    {
        if (!CanUseDefenseLocally(weapon)) return false;
        var player = ActivePlayer();
        return player != null && BeginRemoteSession(weapon, player, true, -1, null);
    }

    public IReadOnlyList<EnemyController> DefenseTargets
    {
        get
        {
            if (defenseTargetsFrame != Time.frameCount)
            {
                defenseTargetsFrame = Time.frameCount;
                defenseTargets.Clear();
                if (HallMode && siege.Active) foreach (var enemy in siege.RaiderEnemies) if (enemy != null) defenseTargets.Add(enemy);
                // 5차: 일반 방 방어 장치는 지금 방의 전투 적과 포탑 Enemy도 노린다(서버 홀 장치에는 멀리 떨어진 방이라 닿지 않는다).
                foreach (var enemy in HostileEnemies) if (enemy != null && !defenseTargets.Contains(enemy)) defenseTargets.Add(enemy);
                if (stage != null)
                {
                    mountBuffer.Clear();
                    stage.FindInProps(mountBuffer);
                    foreach (var mount in mountBuffer)
                    {
                        var sentry = mount != null ? mount.Sentry : null;
                        if (sentry != null && !defenseTargets.Contains(sentry)) defenseTargets.Add(sentry);
                    }
                }
            }
            return defenseTargets;
        }
    }

    // ── 세션 ──
    private bool BeginRemoteSession(PropDefenseWeapon weapon, PlayerController player, bool local, long sourceKey, PropRemoteConsole console)
    {
        if (weapon == null || player == null) return false;
        if (remoteWeapon != null) EndRemoteSession(false);
        if (!local)
        {
            EnsureCctv();
            var hall = floor.Room(hallRoom);
            // 7차: 서버를 가로 가운데로, 서버 둘레 + 조종 장치를 담는 크기(최소 Player 평소 시야 = 지금 메인 카메라 직교 크기 — 5차).
            var main = Camera.main;
            float ortho = main != null && main.orthographic ? main.orthographicSize : 0f;
            if (cctv == null || hall == null || !cctv.BeginLive(hall.interior, Origin(), terrain != null ? terrain.transform : transform, HallViewKit(hall), false, RemoteFrame(weapon), ortho)) return false;
            LabFeedback.RemoteListener = cctv.LiveCenter;
        }
        remoteWeapon = weapon;
        remoteLocal = local;
        remoteSourceKey = sourceKey;
        remoteConsole = console;
        remotePlayer = player;
        remoteDamaged = false;
        remoteRoom = local ? currentRoom : hallRoom;
        remoteLabel = DeviceLabelOf(weapon);
        weapon.BeginControl(player);
        // 9차: 재장전·과열 같은 장치 상태 변화를 UI에 알린다(같은 프레임 여러 번이어도 RemoteChanged는 한 번).
        weapon.StateChanged += OnRemoteDeviceChanged;
        if (player.Health != null) player.Health.OnDamageApplied += OnRemotePlayerDamaged;
        // Player는 그 자리에 선다(게임 입력 차단 — 원격 조종 화면의 입력 층과 별개로 세션이 직접 막는다).
        var ui = UIManager.Instance;
        if (ui != null) { ui.PushGameplayBlock(); remoteBlockPushed = true; }
        StopPlayerForRemote(player);
        // 2026-12-04: 점프 키 = 나가기. 시작한 프레임에 눌린 점프는 버린다(시작하자마자 끝나지 않게).
        InputManager.Pressed(Button.Jump);
        var input = InputManager.Instance;
        remoteMouseAim = input != null && input.MouseAim;
        remoteLastMouse = MousePosition();
        LabFeedback.Play(siege.Rules != null ? siege.Rules.remoteLinkOnFeedback : null, local ? weapon.transform.position : player.transform.position);
        RaiseRemoteChanged();
        return true;
    }

    private void EndRemoteSession(bool playOff)
    {
        var weapon = remoteWeapon;
        if (weapon == null) return;
        remoteWeapon = null;
        weapon.StateChanged -= OnRemoteDeviceChanged;
        weapon.EndControl();
        var player = remotePlayer;
        if (player != null && player.Health != null) player.Health.OnDamageApplied -= OnRemotePlayerDamaged;
        if (remoteBlockPushed)
        {
            remoteBlockPushed = false;
            if (UIManager.Instance != null) UIManager.Instance.PopGameplayBlock();
        }
        if (!remoteLocal && cctv != null) cctv.EndLive();
        LabFeedback.RemoteListener = null;
        // 조종하던 발사 입력이 끝난 뒤 Player 공격으로 새지 않게 눌린 버튼 상태를 비운다.
        if (InputManager.Instance != null) InputManager.Instance.ClearButtonStates();
        // 2026-12-04: 점프 키로 끝냈을 때 그 점프가 Player 점프 입력 버퍼에 남지 않게 한다(버튼 상태 비우기와 함께).
        var abilities = player != null ? player.AbilityManager : null;
        if (abilities != null && abilities.JumpAbility != null) abilities.JumpAbility.ClearPendingInput();
        if (playOff && player != null) LabFeedback.Play(siege.Rules != null ? siege.Rules.remoteLinkOffFeedback : null, remoteLocal ? weapon.transform.position : player.transform.position);
        remotePlayer = null;
        remoteConsole = null;
        remoteSourceKey = -1;
        remoteLabel = "";
        RaiseRemoteChanged();
    }

    // Update 맨 앞(TickLab 안): 저절로 끝낼 조건 → 점프 키 나가기 → 입력.
    private void TickRemote()
    {
        if (remoteWeapon == null) return;
        if (ShouldEndRemote()) { EndRemoteSession(true); return; }
        // 2026-12-04 사용자: 점프 키 = 나가기(직접·원격 모두). 게임 입력이 막힌 동안 Player는 점프 눌림을 읽지 않으므로 세션이 읽는다.
        if (ConsumeRemoteExit()) { EndRemoteSession(true); return; }
        ReadRemoteInput(Time.deltaTime);
        if (!remoteLocal && cctv != null) cctv.TickLive();
    }

    // 점프 키로 끝낼지(눌림을 소비한다). 검증용 입력 대신(RemoteInputOverride)이 있으면 실제 키보드는 보지 않는다.
    private static bool ConsumeRemoteExit()
    {
        if (RemoteExitOverride) { RemoteExitOverride = false; return true; }
        if (RemoteInputOverride.HasValue) return false;
        return InputManager.Pressed(Button.Jump);
    }

    private bool ShouldEndRemote()
    {
        // 5차: 일반 방 장치(직접 조종 — 그 방 적 상대)는 서버 상태와 무관하다.
        bool roomDevice = remoteLocal && remoteRoom != hallRoom;
        if (!HallMode) return true;
        if (!roomDevice && (!HasServer || siege.Destroyed || !siege.AcceptsSupport)) return true;
        if (floorCleared || passing || CutsceneBlocking || waves == null || !waves.IsWaveActive || WaveHalted()) return true;
        if (remoteWeapon == null || !remoteWeapon.isActiveAndEnabled) return true;
        var player = remotePlayer;
        if (player == null || !player.isActiveAndEnabled || player.Health == null || player.Health.IsDead || remoteDamaged) return true;
        if (remoteLocal ? currentRoom != remoteRoom : currentRoom == hallRoom) return true;
        if (remotePauseMenu == null) remotePauseMenu = UnityEngine.Object.FindFirstObjectByType<PauseMenuController>(FindObjectsInactive.Include);
        return remotePauseMenu != null && remotePauseMenu.IsOpen;
    }

    private void ReadRemoteInput(float dt)
    {
        if (RemoteInputOverride.HasValue)
        {
            var test = RemoteInputOverride.Value;
            remoteWeapon.AimAt(test.aim);
            remoteWeapon.SetTrigger(test.fire);
            return;
        }
        var input = InputManager.Instance;
        if (input == null) { remoteWeapon.SetTrigger(false); return; }
        Vector2 mouse = MousePosition();
        bool mouseMoved = (mouse - remoteLastMouse).sqrMagnitude > 4f;
        remoteLastMouse = mouse;
        Vector2 move = input.Move;
        if (move.sqrMagnitude > .04f)
        {
            remoteMouseAim = false;
            remoteWeapon.TurnToward(move, dt);
        }
        else if ((mouseMoved || remoteMouseAim) && Mouse.current != null)
        {
            remoteMouseAim = true;
            var view = RemoteViewCamera();
            if (view != null)
            {
                var world = view.ViewportToWorldPoint(new Vector3(mouse.x / Mathf.Max(1, Screen.width), mouse.y / Mathf.Max(1, Screen.height), 0f));
                remoteWeapon.AimAt(world);
            }
        }
        remoteWeapon.SetTrigger(InputManager.Pressed(Button.Attack) || InputManager.Held(Button.Attack));
    }

    // 9차: 조종하는 장치 이름 — 서버 홀 장치는 층 포함("1층 게틀링", DungeonFloor.hallDevices), 일반 방 장치(5차 — 그 방에서 직접 조종)는 종류만.
    // BeginRemoteSession이 remoteRoom을 정한 뒤 부른다.
    private string DeviceLabelOf(PropDefenseWeapon weapon)
    {
        if (weapon == null) return "";
        var device = floor != null && hallStage != null && remoteRoom == hallRoom ? floor.HallDevice(hallStage.PropIndexOf(weapon)) : null;
        return device != null ? device.Label : DungeonHallDevice.LabelFor(weapon.Kind, 0);
    }

    private void OnRemoteDeviceChanged() => RaiseRemoteChanged();

    private void MarkConsoleSpent(long key, PropRemoteConsole console)
    {
        if (!spentConsoles.Add(key)) return;
        if (console != null) console.PlaySpent();
        RaiseRemoteChanged();
    }

    // 장치 자리에서 조금 위(Player가 장치 옆에 섰을 때 카메라가 보는 높이 — 장치 몸통·포신의 가운데).
    private static Vector3 LiveFocus(PropDefenseWeapon weapon) => weapon != null ? weapon.transform.position + Vector3.up * 1.5f : Vector3.zero;

    // 7차 원격 실시간 시야에 담을 범위(칸): 서버 둘레(가로 반폭·세로 반높이 — 습격 적이 서버에 붙는 곳)와 조종 장치 둘레(몸통·포신).
    private const float ServerViewHalfWidth = 8f, ServerViewHalfHeight = 5f, DeviceViewHalf = 3f;

    // 7차(2026-12-02 사용자 — '서버실을 중앙으로 … 서버실 중앙과 조종 장비가 같이 보이도록'): 서버(코어 — 서버 문 가운데)를 가로 가운데로,
    // 서버 둘레와 조종 장치가 함께 들어오게. 서버를 못 찾으면 장치만 담는다(5차 구도).
    private DungeonServerCctv.LiveFrame RemoteFrame(PropDefenseWeapon weapon)
    {
        Vector2 device = LiveFocus(weapon);
        var deviceKeep = new Rect(device.x - DeviceViewHalf, device.y - DeviceViewHalf, DeviceViewHalf * 2f, DeviceViewHalf * 2f);
        var core = siege.Core;
        if (core == null) return new DungeonServerCctv.LiveFrame(device, deviceKeep);
        Vector2 server = core.transform.position;
        var keep = Rect.MinMaxRect(Mathf.Min(server.x - ServerViewHalfWidth, deviceKeep.xMin), Mathf.Min(server.y - ServerViewHalfHeight, deviceKeep.yMin),
            Mathf.Max(server.x + ServerViewHalfWidth, deviceKeep.xMax), Mathf.Max(server.y + ServerViewHalfHeight, deviceKeep.yMax));
        return new DungeonServerCctv.LiveFrame(server, keep);
    }

    private Camera RemoteViewCamera()
    {
        if (remoteWeapon == null) return null;
        if (remoteLocal) return Camera.main;
        return cctv != null ? cctv.LiveCamera : null;
    }

    private static Vector2 MousePosition() => Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;

    private PlayerController ActivePlayer()
    {
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        if (player == null || !player.isActiveAndEnabled || player.Health == null || player.Health.IsDead) return null;
        if (player.Motor != null && player.Motor.IsConfined) return null;
        return player;
    }

    // 원격 조종 동안 Player는 그 자리에 선다: 대시를 끊고 눌러 둔 입력을 지우고 속도를 0으로(위치는 바꾸지 않는다).
    private static void StopPlayerForRemote(PlayerController player)
    {
        var abilities = player.AbilityManager;
        if (abilities != null)
        {
            if (abilities.DashAbility != null) { abilities.DashAbility.Interrupt(); abilities.DashAbility.ClearPendingInput(); }
            if (abilities.JumpAbility != null) abilities.JumpAbility.ClearPendingInput();
        }
        player.Velocity = Vector2.zero;
    }

    private void OnRemotePlayerDamaged(WeaponBaseSO.DamageInfo info, float applied)
    {
        if (applied > 0f) remoteDamaged = true;
    }

    private static long ConsoleKey(int room, int prop) => room < 0 || prop < 0 ? -1L : ((long)room << 20) | (uint)prop;

    private void RaiseRemoteChanged() => remoteChangedPending = true;

    // Update마다 한 번: 모인 변화를 한 번만 알린다.
    private void FlushRemoteChanged()
    {
        if (!remoteChangedPending) return;
        remoteChangedPending = false;
        try { RemoteChanged?.Invoke(); }
        catch (Exception e) { Debug.LogException(e, this); }
    }

    // 던전 시작·끝: 세션을 끝내고 1회 콘솔 기록을 비운다.
    private void ResetRemote()
    {
        EndRemoteSession(false);
        spentConsoles.Clear();
        defenseTargets.Clear();
        defenseTargetsFrame = -1;
        LabFeedback.RemoteListener = null;
        RaiseRemoteChanged();
    }
}
