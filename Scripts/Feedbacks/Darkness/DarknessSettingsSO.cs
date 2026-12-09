using UnityEngine;

// 화면 어둠 공통 설정(2026-12-08). 실행 중에는 Resources/Camera/DarknessSettings를 읽는다(tools/Unity/DarknessProfileSetup.Run이 만든다).
// 셰이더 참조를 여기에 두는 이유: Hidden 셰이더는 아무 에셋도 참조하지 않으면 빌드에서 빠지고 Shader.Find가 실패한다.
// 방마다 다른 값(어둠 세기·ambient·시야 반경 등)은 Volume 프로필(DarknessVolume)에 둔다.
[CreateAssetMenu(fileName = "DarknessSettings", menuName = "Camera/Darkness Settings")]
public sealed class DarknessSettingsSO : ScriptableObject
{
    private static DarknessSettingsSO cached;
    private static bool loaded;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCache()
    {
        cached = null;
        loaded = false;
    }

    /// <summary>설정 에셋(없으면 null — 그때는 아래 필드의 기본값과 Shader.Find를 쓴다).</summary>
    public static DarknessSettingsSO Default
    {
        get
        {
            if (cached == null && !loaded)
            {
                loaded = true;
                cached = Resources.Load<DarknessSettingsSO>("Camera/DarknessSettings");
            }

            return cached;
        }
    }

    [Tooltip("화면 어둠 셰이더(Hidden/2DCTC/ScreenDarkness). 빌드에 셰이더를 넣기 위한 참조다.")]
    public Shader shader;
    [Tooltip("Player 시야 중심 = 몸 중심(루트 Collider 중심)에서 위로 이 칸만큼(머리 쪽이 조금 더 밝게).")]
    public float sightHeight = 0.3f;
    [Tooltip("어둠을 쓰는 동안 피해 숫자·상태 팝업(FloatingTextManager Canvas)을 어둠 뒤에 다시 그려 밝게 남긴다.")]
    public bool protectFloatingText = true;
}
