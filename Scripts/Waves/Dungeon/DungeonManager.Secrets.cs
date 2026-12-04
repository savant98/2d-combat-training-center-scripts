using System;
using System.Collections;
using System.Linq;
using UnityEngine;

public sealed partial class DungeonManager : ICombatSecretClueSource
{
    private DungeonSecretRoom insideSecret;
    private DestructibleProp secretWall;
    private DungeonSecretProjection secretProjection;
    private CombatSecretGate secretGate;
    private UIManager secretPassageUi;
    private bool secretPassage;
    private bool killedStomper;
    private EnemyHealth stomperHealth;

    private CombatSecretEventSO SecretEvent => run?.FloorFor(0)?.settings.secretEvent;

    public bool CanReviewSecretClues
    {
        get
        {
            if (!isActiveAndEnabled || waves == null || waves.IsHalted || waves.currentWaveIndex != waves.TotalWaveCount
                || SecretEvent == null) return false;

            var room = RoomManager.Instance?.CurrentRoom;
            if (room == null || room.WaveManager != waves || !room.TryGetComponent(out TrainingRoomHost host)) return false;
            var portal = host.Content?.clearPortal;
            return portal != null && portal.gameObject.activeInHierarchy;
        }
    }

    public int DiscoveredDigit(int colorSlot)
    {
        var secrets = run?.FloorFor(0)?.secrets;
        if (secrets != null)
            foreach (var secret in secrets)
                if (secret.Visited && secret.ColorSlot == colorSlot) return secret.Digit;
        return -1;
    }

    private void WatchSecretWall(DungeonRoomData room)
    {
        LeaveSecretStage();
        var secret = room.secret;
        if (secret == null) return;
        if (secret.WallBroken) { PlaceSecretProjection(secret); return; }
        secretWall = ActiveStage.PropObject(secret.WallPropIndex)?.GetComponent<DestructibleProp>();
        if (secretWall != null) secretWall.Broken += OpenSecretWall;
    }

    private void OpenSecretWall(IDungeonBreakable broken)
    {
        var secret = floor?.Room(currentRoom)?.secret;
        if (secret == null || secret.WallBroken || !ReferenceEquals(broken, secretWall)) return;
        secretWall.Broken -= OpenSecretWall;
        secretWall = null;
        secret.WallBroken = true;
        terrain?.ShowRoom(secret.OpenCells, (Vector2)PlayerPoint() - (Vector2)Origin());
        PlaceSecretProjection(secret);
    }

    private void PlaceSecretProjection(DungeonSecretRoom secret)
    {
        if (secretProjection != null || SecretEvent == null || SecretEvent.projection == null) return;
        var wall = (Vector3)secret.ProjectionPosition;
        secretProjection = Instantiate(SecretEvent.projection, Origin() + wall, Quaternion.identity, transform);
        secretProjection.Display(secret.ColorSlot, secret.Digit);
    }

    private bool CheckSecretPassage()
    {
        if (secretPassage) return true;
        var host = floor?.Room(currentRoom);
        var secret = insideSecret ?? host?.secret;
        if (secret == null || !secret.WallBroken) return false;
        bool returning = insideSecret != null;
        var player = GameManager.Instance?.Player;
        if (player == null || !player.isActiveAndEnabled || player.Health == null || player.Health.IsDead
            || player.Motor == null || player.Motor.IsConfined || WaveHalted()) return returning;
        var body = BodyCenter(player) - (Vector2)Origin();
        Vector2 face = returning ? secret.ChamberFace : secret.HostFace;
        int direction = returning ? -1 : secret.Direction;
        float depth = (body.x - face.x) * direction;
        if (depth >= .55f && depth < 2.1f && body.y >= face.y && body.y < face.y + DungeonDoor.Height)
        {
            secretPassage = true;
            StartCoroutine(TraverseSecret(secret, returning, player, floorSerial));
            return true;
        }
        return returning;
    }

    private IEnumerator TraverseSecret(DungeonSecretRoom secret, bool returning, PlayerController player, int serial)
    {
        const float fade = .15f;
        secretPassageUi = UIManager.Instance;
        secretPassageUi?.PushGameplayBlock();
        secretPassageUi?.StartScreenFade(1f, fade);
        yield return new WaitForSecondsRealtime(fade);
        if (serial == floorSerial && !WaveHalted() && player != null && !player.Health.IsDead)
        {
            if (returning)
            {
                insideSecret = null;
                terrain?.ShowRoom(secret.OpenCells, secret.ToHost);
                ActiveStage.ReapplyBackdrop();
            }
            else
            {
                insideSecret = secret;
                terrain?.ShowRoom(secret.OpenCells, secret.ToChamber);
                ActiveStage.ApplySecretBackdrop(secret.Chamber);
                if (!secret.Visited) RevealSecret(secret);
            }
            Teleport(player, (Vector2)Origin() + (returning ? secret.ToHost : secret.ToChamber));
            SoundManager.Instance?.SetBGMEnclosure(!returning);
            Raise(HostilesChanged, HostilesRemaining, HostilesTotal);
            NotifyMapChanged();
            RoomEntered?.Invoke(CurrentRoom);
        }
        ReleaseSecretPassage();
    }

    private void RevealSecret(DungeonSecretRoom secret)
    {
        secret.Visited = true;
        var chamber = secret.Chamber;
        var connected = secret.MapUnit == secret.HostUnit + DungeonShapes.Outward(secret.Opening.side);
        if (connected)
        {
            var host = mapRooms[secret.HostId];
            host.links = host.links.Append((secret.HostUnit, secret.Opening.side, chamber.Id)).ToArray();
        }
        mapRooms.Add(new DungeonMapRoom
        {
            id = chamber.Id,
            kind = DungeonRoomKind.Secret,
            sizeClass = DungeonRoomSize.Small,
            known = true,
            visited = true,
            cleared = true,
            units = new[] { secret.MapUnit },
            links = connected
                ? new[] { (secret.MapUnit, DungeonShapes.Opposite(secret.Opening.side), secret.HostId) }
                : Array.Empty<(Vector2Int, DungeonDoorSide, int)>(),
        });
    }

    private DungeonRoomDetail SecretDetail(int id)
    {
        var secrets = floor?.secrets;
        if (secrets == null) return null;
        foreach (var secret in secrets)
            if (secret.Visited && secret.Chamber.Id == id) return secret.MapDetail;
        return null;
    }

    private void ReleaseSecretPassage()
    {
        if (secretPassageUi != null)
        {
            secretPassageUi.StartScreenFade(0f, .18f);
            secretPassageUi.PopGameplayBlock();
        }
        secretPassageUi = null;
        secretPassage = false;
    }

    private void LeaveSecretStage()
    {
        if (secretWall != null) secretWall.Broken -= OpenSecretWall;
        secretWall = null;
        if (secretProjection != null) Destroy(secretProjection.gameObject);
        secretProjection = null;
        if (insideSecret != null) SoundManager.Instance?.SetBGMEnclosure(false);
        insideSecret = null;
        ReleaseSecretPassage();
    }

    private void TrackSecretBoss(DungeonRoomData room, EnemyController enemy)
    {
        var secret = SecretEvent;
        if (secret == null || secret.stomper == null || floor?.waveIndex != 1 || room.Id != floor.layout.bossRoom
            || enemy == null || enemy.Poolkey != secret.stomper || enemy.Health == null || !enemy.Health.IsBossEnemy) return;
        UntrackSecretBoss();
        stomperHealth = enemy.Health;
        stomperHealth.OnDeath += MarkStomperDefeated;
    }

    private void MarkStomperDefeated()
    {
        killedStomper = true;
        UntrackSecretBoss();
    }

    private void UntrackSecretBoss()
    {
        if (stomperHealth != null) stomperHealth.OnDeath -= MarkStomperDefeated;
        stomperHealth = null;
    }

    private void CreateSecretGate()
    {
        var secret = SecretEvent;
        var clues = run?.FloorFor(0)?.secrets;
        if (!killedStomper || secret == null || secret.gate == null || clues?.Length != CombatSecretEventSO.RoomCount
            || clues.Any(c => !c.Visited) || secretGate != null) return;
        var room = floor.Room(currentRoom);
        if (room == null || room.Id != floor.layout.bossRoom) return;
        var at = new Vector3(room.interior.xMin + 6f, room.interior.yMin);
        secretGate = Instantiate(secret.gate, Origin() + at, Quaternion.identity, transform);
        secretGate.Configure(secret, clues, GetComponentInParent<Room>(), waves);
    }

#if UNITY_EDITOR
    internal bool TryPreviewStomperCleared(PlayerController player, Room room)
    {
        const int stomperWave = 1;
        var clues = run?.FloorFor(0)?.secrets;
        var bossFloor = run?.FloorFor(stomperWave);
        var boss = bossFloor?.layout != null ? bossFloor.Room(bossFloor.layout.bossRoom) : null;
        if (room == null || player == null || player.Health == null || player.Health.IsDead
            || waves == null || waves.TotalWaveCount != stomperWave + 1 || waves.IsWaveActive
            || SecretEvent?.gate == null || boss == null || clues?.Length != CombatSecretEventSO.RoomCount)
            return false;

        TryBeginFloor(stomperWave);
        if (floor != bossFloor) return false;
        foreach (var clue in clues)
        {
            clue.WallBroken = true;
            clue.Visited = true;
        }

        states[boss.Id].cleared = true;
        SwapRoom(boss.Id, false, -1);
        var bodyOffset = BodyCenter(player) - (Vector2)player.transform.position;
        Teleport(player, (Vector2)Origin() + boss.entry + bodyOffset);
        MarkStomperDefeated();
        PlaceClearPortal();
        waves.CompleteFinalWaveForPreview();
        room.ShowCompletionPortal();
        return secretGate != null;
    }
#endif

    private void ResetSecretGate()
    {
        killedStomper = false;
        if (secretGate != null)
        {
            secretGate.gameObject.SetActive(false);
            Destroy(secretGate.gameObject);
        }
        secretGate = null;
    }
}
