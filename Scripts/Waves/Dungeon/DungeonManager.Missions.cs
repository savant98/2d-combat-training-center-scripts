using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class DungeonManager
{
    // 임무의 시작 조건과 완료 이벤트 목록을 분리한다. 보상·컷씬·후속 시설은 순서대로 조합할 수 있다.
    private interface IMission
    {
        bool Start(DungeonManager host, Action complete);
    }

    private sealed class Reinforcements : IMission
    {
        public bool Start(DungeonManager host, Action complete)
        {
            var room = host.floor.Room(host.currentRoom);
            var state = host.RoomState(host.currentRoom);
            var level = host.ThreatLevel + 1;
            var items = host.ComposeDynamic(room, state, false, null, out var pacing, level);
            if (!HasRequiredEnemy(items)) return false;
            host.LockMission(state);
            host.StartCoroutine(host.RunFight(room, host.floorSerial, items, .5f, pacing, false,
                (_, serial, fight) => host.FinishMission(serial, fight, complete)));
            return true;
        }
    }

    private sealed class SupervisorDuel : IMission
    {
        public bool Start(DungeonManager host, Action complete)
        {
            if (host.Arena == null || host.MissionRules.supervisor == null) return false;
            host.StopMissionEnemies();
            host.openGates.Add(host.currentRoom, complete);
            host.StartCoroutine(host.RevealGate(host.boardFeet));
            return true;
        }
    }

    private interface IMissionEvent
    {
        void Execute(DungeonManager host, Vector3 at);
    }

    private sealed class MedalDrop : IMissionEvent
    {
        private readonly int count;
        public MedalDrop(int count) => this.count = count;
        public void Execute(DungeonManager host, Vector3 at)
        {
            if (count <= 0) return;
            TrainingRunTracker.Instance?.CollectMedals(count);
            host.StartCoroutine(MissionBeacon.MedalBurst(at, GameManager.Instance.Player.transform));
        }
    }

    private sealed class ReturnGate : IMissionEvent
    {
        public void Execute(DungeonManager host, Vector3 at) =>
            host.StartCoroutine(host.RevealGate(host.arenaFeet));
    }

    private MissionBeacon beacon;
    private readonly HashSet<int> completedBoards = new();
    private readonly Dictionary<int, Action> openGates = new();
    private bool missionTransition, missionFighting, hiddenArena;
    private Vector3 boardFeet, arenaFeet;
    private Vector2 homeBody, homeStart;
    private UIManager transitionUI;
    private LeverObjectiveSO MissionRules => floor?.objective as LeverObjectiveSO;
    private DungeonRoomData Arena
    {
        get
        {
            var next = run?.FloorFor(floor.waveIndex + 1);
            return next?.Room(next.layout.bossRoom);
        }
    }

    internal bool MissionReady(MissionBeacon source) => source == beacon && !missionFighting && CanUseFacilities;

    private void PlaceBeacon(DungeonRoomData room)
    {
        if (!floor.layout.missionSlots.TryGetValue(room.Id, out int slot)) return;
        boardFeet = Origin() + (Vector3)room.objectives[slot].info.spawnPosition - Vector3.up * 3f;
        bool portal = openGates.ContainsKey(room.Id);
        beacon = MissionBeacon.Create(this, MissionRules, boardFeet, portal);
        if (completedBoards.Contains(room.Id)) beacon.Close(true);
    }

    internal void ActivateMission(MissionBeacon source, PlayerController player)
    {
        if (!MissionReady(source)) return;
        if (hiddenArena || openGates.ContainsKey(currentRoom))
        {
            source.Charge();
            StartCoroutine(TravelGate(player, hiddenArena));
            return;
        }
        if (completedBoards.Contains(currentRoom)) return;
        bool special = ThreatLevel == DungeonThreatLevel.Extreme;
        IMission mission = special ? new SupervisorDuel() : new Reinforcements();
        IMissionEvent[] rewards = special
            ? new IMissionEvent[] { new MedalDrop(MissionRules.supervisorMedals), new ReturnGate() }
            : new IMissionEvent[] { new MedalDrop(MissionRules.missionMedals) };
        if (mission.Start(this, () =>
        {
            completedBoards.Add(currentRoom);
            if (!hiddenArena && beacon != null) beacon.Close(true);
            SyncMap();
            NotifyMapChanged();
            openGates.Remove(currentRoom);
            var at = hiddenArena ? arenaFeet : boardFeet;
            foreach (var reward in rewards) reward.Execute(this, at + Vector3.up * 2);
        })) source.Close();
    }

    private void StopMissionEnemies()
    {
        encounter?.Stop(true, true);
        encounter = null;
        phase = DungeonRoomPhase.Cleared;
        Raise(HostilesChanged, 0, 0);
    }

    private void LockMission(DungeonRoomState state)
    {
        StopMissionEnemies();
        missionFighting = true;
        state.locked = true;
        ActiveStage.SetDoorStates(DoorStateFor, false, true);
        Play(Rules != null ? Rules.doorLockFeedback : null, PlayerPoint());
        SyncMap();
        NotifyMapChanged();
    }

    private void FinishMission(int serial, DungeonEncounter fight, Action complete)
    {
        if (serial != floorSerial || fight != encounter || !missionFighting || WaveHalted()) return;
        missionFighting = false;
        phase = DungeonRoomPhase.Cleared;
        fight.RetractDevices(false);
        // 첫 클리어를 다시 기록하지 않는다. 실패한 생성에는 보상을 주지 않는다.
        if (hiddenArena)
        {
            RoomState(currentRoom).locked = false;
            UIManager.Instance?.ShowBossHP(false);
        }
        else StartCoroutine(UnlockAfter(currentRoom, serial));
        if (fight.RequiredSpawned > 0)
        {
            Play(Rules != null ? Rules.roomClearFeedback : null, PlayerPoint());
            complete();
        }
        else if (hiddenArena) StartCoroutine(RevealGate(arenaFeet));
        else
        {
            RemoveBeacon();
            PlaceBeacon(floor.Room(currentRoom));
        }
    }

    private void BeginMissionShot()
    {
        missionTransition = true;
        transitionUI = UIManager.Instance;
        transitionUI?.PushGameplayBlock();
    }

    private void EndMissionShot()
    {
        if (!missionTransition) return;
        missionTransition = false;
        RoomManager.Instance?.CurrentRoom?.ReleaseLandingFocus();
        if (transitionUI != null)
        {
            transitionUI.StartScreenFade(0, .16f);
            transitionUI.PopGameplayBlock();
            transitionUI = null;
        }
    }

    private IEnumerator RevealGate(Vector3 feet)
    {
        BeginMissionShot();
        RoomManager.Instance?.CurrentRoom?.HoldArenaLandingFocus(feet + Vector3.up * 2);
        yield return new WaitForSeconds(.28f);
        RemoveBeacon();
        beacon = MissionBeacon.Create(this, MissionRules, feet, true, hiddenArena);
        Play(Rules != null ? Rules.doorUnlockFeedback : null, feet);
        yield return new WaitForSeconds(.86f);
        EndMissionShot();
    }

    private IEnumerator TravelGate(PlayerController player, bool returning)
    {
        BeginMissionShot();
        transitionUI?.StartScreenFade(1, .18f);
        yield return new WaitForSecondsRealtime(.2f);
        if (!WaveHalted() && player != null && !player.Health.IsDead)
        {
            StopMissionEnemies();
            EnemyDebrisSystem.ClearAll();
            RemoveBeacon();
            hiddenArena = !returning;
            TrainingRunTracker.Instance?.SetHiddenArena(hiddenArena);
            if (returning)
            {
                var home = floor.Room(currentRoom);
                EnterRoomStage(home, RoomState(currentRoom), homeBody);
                SetWaveBounds(home);
                SetWaveStart(homeStart);
                WatchSecretWall(home);
                PlaceBeacon(home);
                ApplyRoomCamera(home);
                Teleport(player, (Vector2)Origin() + homeBody);
            }
            else
            {
                homeBody = BodyCenter(player) - (Vector2)Origin();
                homeStart = FloorWave().playerStart;
                LeaveSecretStage();
                // 다음 층의 지형만 빌린다. 본편 보스·목표·방문 수는 그대로 둔다.
                var arena = Arena;
                var boss = Array.Find(arena.encounter, item => item != null && item.isBossEnemy);
                var spawn = boss != null ? boss.spawnPosition : arena.entry;
                var feet = new Vector2(spawn.x - 6, arena.interior.yMin);
                arenaFeet = Origin() + (Vector3)feet;
                stage.Enter(arena, new DungeonRoomState(), true, feet + Vector2.up, _ => DungeonDoor.DoorState.Locked);
                SetWaveBounds(arena);
                SetWaveStart(feet);
                ApplyRoomCamera(arena);
                Teleport(player, (Vector2)arenaFeet + Vector2.up * .755f);
                LockMission(RoomState(currentRoom));
                var item = new WaveSpawnInfo { prefab = MissionRules.supervisor, isBossEnemy = true,
                    isRequiredToClear = true, spawnPosition = spawn + Vector2.right * 3 };
                StartCoroutine(RunFight(arena, floorSerial, new[] { item }, .6f, null, false,
                    (_, serial, fight) => FinishMission(serial, fight, openGates[currentRoom])));
            }
            SyncMap();
            NotifyMapChanged();
        }
        EndMissionShot();
    }

    private void RemoveBeacon()
    {
        if (beacon == null) return;
        beacon.gameObject.SetActive(false);
        Destroy(beacon.gameObject);
        beacon = null;
    }

    private void ResetMissions()
    {
        EndMissionShot();
        RemoveBeacon();
        if (hiddenArena) TrainingRunTracker.Instance?.SetHiddenArena(false);
        hiddenArena = missionFighting = false;
        completedBoards.Clear();
        openGates.Clear();
    }
}
