using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 던전 화면 어둠 연결(2026-12-09 폐광 2차 재설계 R3 — 사용자 요청 'URP 광원, 기본적으로 어둡고 플레이어 주위만 원형 밝기').
/// 던전 설정(DungeonWaveSettings.darkness)에 프로필이 있으면 이 개체의 DarknessZone이 던전 실행 동안 그 프로필을 요청한다
/// (DarknessController가 실제 시간 0.4초에 걸쳐 weight를 올린다 — 어둠 계산·광원은 Feedbacks/Darkness 모듈).
/// - 프로필: 진행 중인 층(floor)의 설정. 층 사이(W1 → W2 전환 연출)에는 마지막 프로필을 유지해 화면이 잠깐 밝아지지 않게 하고,
///   첫 층을 세우기 전(입장 직후)에는 첫 Wave 설정을 미리 건다.
/// - 끄기: 이 구성요소가 꺼지면(훈련 방 내용이 꺼짐·퇴장) Zone도 끄고, 조명탄 시야 부스트(DarknessSight)를 지운다. 재도전에도 부스트를 지운다.
/// - 어둠을 쓰지 않는 던전(전투훈련·연구소)은 Zone을 만들지 않는다.
/// </summary>
public sealed partial class DungeonManager
{
    private DarknessZone darknessZone;

    /// <summary>지금 이 던전이 요청하는 어둠 프로필(없으면 null — 검사·디버그용 읽기 전용).</summary>
    public VolumeProfile DarknessProfile => darknessZone != null && darknessZone.enabled ? darknessZone.Profile : null;

    // 실행 사본·층이 바뀔 때마다 부른다(Configure·OnEnable·BeginFloor). 같은 프로필이면 Zone을 건드리지 않는다.
    private void SyncDarkness()
    {
        VolumeProfile profile = null;
        if (run != null && isActiveAndEnabled)
        {
            if (floor != null) profile = floor.settings != null ? floor.settings.darkness : null;
            else if (darknessZone != null && darknessZone.enabled) profile = darknessZone.Profile;
            else profile = run.FloorFor(0)?.settings?.darkness;
        }
        if (profile == null && darknessZone == null) return;
        if (darknessZone == null)
        {
            darknessZone = gameObject.AddComponent<DarknessZone>();
            darknessZone.enabled = false;
        }
        if (darknessZone.Profile != profile) darknessZone.Profile = profile;
        darknessZone.enabled = profile != null;
    }

    // OnDisable·OnDestroy: Zone을 끄고 조명탄 부스트를 지운다(다른 방으로 시야 부스트가 넘어가지 않게).
    private void StopDarkness()
    {
        if (darknessZone == null) return;
        if (darknessZone.enabled) DarknessSight.Clear();
        darknessZone.enabled = false;
    }

    // 재도전(OnWavesReset): 어둠은 그대로 두고 조명탄 부스트만 지운다.
    private void ResetDarknessBoost()
    {
        if (darknessZone != null && darknessZone.enabled) DarknessSight.Clear();
    }
}
