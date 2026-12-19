using UnityEngine;

// 중기관총의 첫 탄과 함께 반복음을 시작한다. 실행·회수·다음 연사 사이에는 같은 음원을 유지한다.
// 키를 놓거나 장착이 끝나면 시안처럼 그 시점부터 짧게 감쇠한다. 감쇠 중 다시 쏘면 첫 격발부터 재개한다.
// 일시정지와 Player 비활성화 시에는 SoundManager에서 빌린 소스를 함께 정리한다.
[DisallowMultipleComponent]
public sealed class MachineGunFireLoop : MonoBehaviour
{
    private PlayerWeaponAbility ability;
    private MachineGunWeaponSO weapon;
    private SoundHandle handle;
    private bool releasing, paused;
    private float releaseElapsed;

    // 검증·디버그가 읽기만 하는 값
    public bool IsPlaying => handle != null && handle.IsValid;
    public bool IsReleasing => releasing && IsPlaying;
    public AudioClip Clip => IsPlaying ? handle.GetSource().clip : null;
    public float Volume => IsPlaying ? handle.GetSource().volume : 0f;
    public int TimeSamples => IsPlaying ? handle.GetSource().timeSamples : 0;

    public static void Begin(PlayerController player, MachineGunWeaponSO weapon)
    {
        if (player == null || weapon == null || weapon.fireLoop == null || weapon.fireLoop.clip == null || SoundManager.Instance == null) return;
        if (!player.TryGetComponent(out MachineGunFireLoop loop)) loop = player.gameObject.AddComponent<MachineGunFireLoop>();
        loop.Play(player, weapon);
    }

    private void Play(PlayerController player, MachineGunWeaponSO gun)
    {
        ability = player.AbilityManager != null ? player.AbilityManager.AttackAbility : null;
        if (IsPlaying && weapon == gun && handle.GetSource().clip == gun.fireLoop.clip)
        {
            if (!releasing) return;                        // 이어 쏘는 중
            var source = handle.GetSource();               // 끝내는 중에 다시 쐈다: 발 시작부부터 다시
            source.timeSamples = 0;
            source.volume = gun.fireLoop.volume;
            if (paused) { source.UnPause(); paused = false; }
            releasing = false;
            return;
        }
        Stop();
        weapon = gun;
        handle = SoundManager.Instance.PlayLoop(gun.fireLoop, transform.position, transform);
        releasing = paused = false;
    }

    private void Update()
    {
        if (handle == null) return;
        if (!handle.IsValid) { Forget(); return; }        // 장면 전환 등으로 SoundManager가 반복음을 거뒀다
        var source = handle.GetSource();
        bool firing = ability != null && ability.isActiveAndEnabled && ability.IsMachineGunAttacking;
        if (Time.timeScale <= 0f)
        {
            if (!firing) { Stop(); return; }
            if (!paused) { source.Pause(); paused = true; }
            return;
        }
        if (paused) { source.UnPause(); paused = false; }
        if (firing) return;
        if (!releasing)
        {
            releasing = true;
            releaseElapsed = 0f;
        }
        else releaseElapsed += Time.unscaledDeltaTime;
        // 오디오 장치별 버퍼 크기와 현재 반복 위치가 달라도 같은 시간 동안 페이드한다.
        float fade = Mathf.Max(.005f, weapon.fireLoopFadeOut);
        // 10ms 세 번의 합이 30ms보다 수 ns 작을 때도 같은 프레임에 반환한다.
        if (releaseElapsed + .000001f >= fade) { Stop(); return; }
        source.volume = weapon.fireLoop.volume * (1f - releaseElapsed / fade);
    }

    private void Stop()
    {
        if (handle != null && handle.IsValid) handle.Stop();
        Forget();
    }

    private void Forget()
    {
        handle = null;
        releasing = paused = false;
    }

    private void OnDisable() => Stop();
}
