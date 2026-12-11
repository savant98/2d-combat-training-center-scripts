using UnityEngine;

/// <summary>
/// 구 로비 공용 설정(2026-12-08). Resources/OldLobby/OldLobbySettings 한 벌만 둔다(TrainingCatalogSO와 같은 방식). 실행 중에 바꾸지 않는다.
/// - 개발용 카드키 지급, SECTOR 02 문·통로 전환의 소리·연출 값, 광차 이동 장치 Prefab을 모은다.
/// - 결투장으로 돌아갈 때는 기존 비밀방 설정(CombatSecretEventSO: Pioneer 결투장 WaveData·승강기·미리보기 Prefab)을 그대로 쓴다.
/// </summary>
[CreateAssetMenu(menuName = "Training/Old Lobby Settings", fileName = "OldLobbySettings")]
public sealed class OldLobbySettingsSO : ScriptableObject
{
    public const string ResourcePath = "OldLobby/OldLobbySettings";

    [Header("개발용")]
    [Tooltip("켜면 세이브와 관계없이 관리자 권한 카드키를 가진 것으로 본다(획득 경로가 정해지기 전 시험용). 기본 꺼짐")]
    public bool grantKeycardForTesting;

    [Header("연결")]
    [Tooltip("Pioneer 결투장으로 돌아갈 때 쓰는 비밀방 설정(결투장 WaveData·승강기·SECTOR 02 미리보기 Prefab)")]
    public CombatSecretEventSO combatSecret;
    [Tooltip("구 로비 ↔ 훈련장 광차 이동 장치(처음 쓸 때 Scene 루트에 하나 만든다)")]
    public MineCartTransitRide transitRidePrefab;

    [Header("SECTOR 02 ↔ 구 로비 통로")]
    [Min(.05f)] public float passageFadeOut = .55f;
    [Min(0f)] public float passageDarkHold = .25f;
    [Min(.05f)] public float passageFadeIn = .75f;
    [Tooltip("통로를 지날 때(어두운 복도 발소리·바람)")] public SoundOptions passageSound;

    [Header("광차 호출 컷씬")]
    [Tooltip("훈련 메뉴에서 광차를 부를 때의 컷씬 설정(시간표·카메라·건너뛰기·소리). 비우면 컷씬 없이 광차만 도착한다(조작 유지)")]
    public MineCartCallCutsceneSO callCutscene;

    private static OldLobbySettingsSO cached;
    private static bool missingReported;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        cached = null;
        missingReported = false;
    }

    /// <summary>Resources의 설정. 없으면 null(한 번만 경고한다).</summary>
    public static OldLobbySettingsSO Load()
    {
        if (cached != null) return cached;
        cached = Resources.Load<OldLobbySettingsSO>(ResourcePath);
        if (cached == null && !missingReported)
        {
            missingReported = true;
            Debug.LogWarning($"[OldLobby] Resources/{ResourcePath} 에셋이 없습니다. 구 로비 연결이 동작하지 않습니다.");
        }
        return cached;
    }
}
