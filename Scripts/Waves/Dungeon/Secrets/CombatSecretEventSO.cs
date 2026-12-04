using UnityEngine;

[CreateAssetMenu(menuName = "Training/Combat Secret Event", fileName = "CombatSecretEvent")]
public sealed class CombatSecretEventSO : ScriptableObject
{
    public const int RoomCount = 4;
    public const int ColorCount = 5;
    public const string PioneerClearedEvent = "CombatSecret.PioneerCleared";

    public DungeonRoomTemplateSO[] rooms;
    public DestructibleProp breakableWall;
    public DungeonSecretProjection projection;
    public CombatSecretGate gate;
    public CombatSecretKeypad keypad;
    public CombatSecretShaft shaft;
    public FieldElevatorCar wornCar;
    public FieldElevatorCar returnCar;
    public GameObject lobbyLiftModel;
    public WaveDataSO pioneerArena;
    public EnemyController stomper;
    public Vector2 pioneerLiftPosition = new(26f, 0f);
    public FeedbackDataSO landingFeedback;

    public static Color32 Color(int slot) => slot switch
    {
        0 => new Color32(255, 78, 79, 255),
        1 => new Color32(255, 207, 77, 255),
        2 => new Color32(69, 154, 255, 255),
        3 => new Color32(20, 23, 29, 255),
        _ => new Color32(242, 248, 252, 255),
    };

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
