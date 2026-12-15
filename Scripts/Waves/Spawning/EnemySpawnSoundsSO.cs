using UnityEngine;

// 기존 음원 참조와 등장 전용 음량·재생 제한을 한곳에 둔다. 원래 사용처의 설정은 공유하지 않는다.
public sealed class EnemySpawnSoundsSO : ScriptableObject
{
    public const string ResourcePath = "Enemies/EnemySpawnSounds";
    private static EnemySpawnSoundsSO instance;
    public static EnemySpawnSoundsSO Instance
    {
        get
        {
            if (!instance) instance = Resources.Load<EnemySpawnSoundsSO>(ResourcePath);
            return instance;
        }
    }

    [Header("비행형 빛 기둥")]
    public SoundOptions beamStart;
    public SoundOptions beamArrival;

    [Header("지상형 투입 장치")]
    public SoundOptions carrierLower;
    public SoundOptions carrierLand;
    public SoundOptions shutterOpen;
    public SoundOptions carrierLift;

    [Header("강적 조립 장치")]
    public SoundOptions mastDeploy;
    public SoundOptions nozzleApproach;
    public SoundOptions nozzleBrake;
    public SoundOptions assemblyLock;
    public SoundOptions nozzleRelease;
}
