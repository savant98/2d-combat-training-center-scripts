using UnityEngine;

[CreateAssetMenu(menuName = "Training/Combat Secret Event", fileName = "CombatSecretEvent")]
public sealed class CombatSecretEventSO : ScriptableObject
{
    public const int RoomCount = 4;
    public const int ColorCount = 5;
    public const string PioneerClearedEvent = "CombatSecret.PioneerCleared";

    public DungeonRoomTemplateSO[] rooms;
    public DungeonRoomTemplateSO gateRoom;
    public DestructibleProp breakableWall;
    public DungeonSecretProjection projection;
    public CombatSecretTerminal lockTerminal;
    public CombatSecretBarrier exitBarrier;
    public CombatSecretGate gate;
    public CombatSecretKeypad keypad;
    public CombatSecretShaft shaft;
    [Tooltip("해치 낙하와 승강기가 지나는 파란 통로")] public CombatSecretChute chute;
    [Tooltip("Pioneer 보스방 천장의 도착 해치")] public CombatSecretArrivalHatch arrivalHatch;
    [Tooltip("승강기 홀로 들어오면 무너지는 보스방 쪽 입구")] public CombatSecretCollapse entranceCollapse;
    public FieldElevatorCar wornCar;
    public FieldElevatorCar returnCar;
    public GameObject lobbyLiftModel;
    public GameObject arenaReturnLiftModel;
    public GameObject nextWingPreviewModel;
    public WaveDataSO pioneerArena;
    public EnemyController stomper;
    public Vector2 pioneerLiftPosition = new(26f, 0f);
    public FeedbackDataSO landingFeedback;

    [Header("비밀방 습격 적")]
    public EnemyController fencer;
    public EnemyController skyFencer;
    public EnemyController jumper;
    public EnemyController roller;
    public EnemyController bulwark;
    public EnemyController heavyFencer;

    [Header("비밀방·잠긴문·승강기 효과음")]
    public SoundOptions alarmBurstSound;
    public SoundOptions alarmLoopSound;
    public SoundOptions unlockSound;
    public SoundOptions boltSound;
    public SoundOptions sealSound;
    public SoundOptions openSound;
    public SoundOptions spinUpSound;
    public SoundOptions motorLoopSound;
    public SoundOptions railTickSound;
    public FeedbackDataSO alarmFeedback;

    public static Color32 Color(int slot) => slot switch
    {
        0 => new Color32(255, 78, 79, 255),
        1 => new Color32(255, 207, 77, 255),
        2 => new Color32(69, 154, 255, 255),
        3 => new Color32(20, 23, 29, 255),
        _ => new Color32(242, 248, 252, 255),
    };

    public static Color32 SlotBackingColor(int slot) => slot == 3
        ? new Color32(214, 234, 242, 238)
        : new Color32(9, 20, 29, 224);

    public static string ColorName(int slot) => slot switch
    {
        0 => "빨강",
        1 => "노랑",
        2 => "파랑",
        3 => "검정",
        _ => "흰색",
    };
}

/// <summary>현장 단말기가 읽는 방문 완료 암구호. 비발견 슬롯은 -1이다.</summary>
public interface ICombatSecretClueSource
{
    bool CanReviewSecretClues { get; }
    int DiscoveredDigit(int colorSlot);
}
