using UnityEngine;

/// <summary>
/// 해머 기술의 기어 유지음처럼 양끝에 페이드가 있는 클립을
/// 듀얼 보이스 크로스페이드로 끊김·볼륨 낙하·클립 끝 0초 랩어라운드 없이
/// 폭발 순간까지 연속 재생하는 공용 루퍼.
/// - 기동타격(HammerMobileStrikeEffect)과 지면 평탄화(HammerGroundFlatteningEffect)가 함께 사용한다.
/// - 실제 오디오 하드웨어 진행과 동기화되도록 Time.unscaledDeltaTime(일시정지 존중)으로 크로스페이드·페이드아웃을 갱신하므로,
///   히트스톱(Time.timeScale = 0.03x) 중에도 오디오가 클립 끝 무음 구간으로 넘어가지 않는다.
/// </summary>
public sealed class SeamlessChargeLoopPlayer
{
    private const float MinSafetyMarginFromClipEnd = 0.09f;

    private SoundOptions options;
    private Transform followTarget;
    private SoundHandle primary;
    private SoundHandle secondary;

    private float startOffset;
    private float loopStart;
    private float crossfadeTrigger;
    private float crossfadeDuration;
    private float baseVolume = 1f;

    private bool active;
    private bool paused;
    private int holdPeriodSamples;
    private bool fadingOut;
    private float fadeOutElapsed;
    private float fadeOutDuration;
    private float fadeStartPrimaryVol;
    private float fadeStartSecondaryVol;

    private bool crossfading;
    private float crossfadeElapsed;

    private float currentTargetVolume;
    private float currentPitch = 1f;
    private bool enteredLoopZone;

    // 검증·진단용 읽기 전용 상태
    public bool IsPlaying => active && HasLiveVoice();
    public bool IsFadingOut => fadingOut;
    public int CrossfadeCount { get; private set; }
    public float CurrentPitch => currentPitch;
    public float MaxObservedClipTime { get; private set; }
    public bool HitTailOrWrapped { get; private set; }

    /// <summary>동위상 유지음은 진폭, 일반 차지음은 전력 기준으로 합산한 음량.</summary>
    public float EffectiveVolume
    {
        get
        {
            float v1 = GetVoiceVolume(primary);
            float v2 = GetVoiceVolume(secondary);
            return holdPeriodSamples > 0 ? v1 + v2 : Mathf.Sqrt(v1 * v1 + v2 * v2);
        }
    }

    // Hold4는 0.6초 길이이며 110 Hz 공명과 5 Hz 맥동이 0.2초마다 함께 반복된다.
    // 한 주기 전의 같은 위상으로 돌아간다. 전환을 일찍 시작해 긴 프레임에도 끝의 무음 구간을 피한다.
    internal void StartHold(SoundOptions sound, Transform follow, float volumeRatio)
    {
        const float period = .2f, start = .06f;
        Start(sound, follow.position, follow, 0f, start, start + period, .07f, volumeRatio, 1f);
        if (active) holdPeriodSamples = Mathf.RoundToInt(sound.clip.frequency * period);
    }

    /// <summary>
    /// 무중단 차지 루프를 시작한다.
    /// clip 길이(예: 1.000s)를 기준으로 loopStart(0.48s) ~ crossfadeTrigger(0.72s) 구간을
    /// crossfadeDuration(0.14s) 동안 등전력 크로스페이드해 끝부분 페이드아웃(0.95~1.00s)에 절대 닿지 않게 한다.
    /// </summary>
    public void Start(
        SoundOptions soundOptions,
        Vector3 position,
        Transform follow,
        float initialOffset,
        float sustainLoopStart,
        float sustainCrossfadeTrigger,
        float sustainCrossfadeDuration,
        float initialVolumeRatio,
        float initialPitch)
    {
        StopImmediate();

        if (SoundManager.Instance == null || soundOptions == null || soundOptions.clip == null)
            return;

        options = soundOptions;
        followTarget = follow;

        float clipLen = soundOptions.clip.length;
        float safeCeiling = Mathf.Max(0.20f, clipLen - MinSafetyMarginFromClipEnd);
        crossfadeDuration = Mathf.Clamp(sustainCrossfadeDuration, 0.04f, Mathf.Max(0.05f, safeCeiling * 0.30f));
        crossfadeTrigger = Mathf.Clamp(sustainCrossfadeTrigger, 0.16f, Mathf.Max(0.18f, safeCeiling - crossfadeDuration));
        loopStart = Mathf.Clamp(sustainLoopStart, 0.04f, Mathf.Max(0.06f, crossfadeTrigger - 0.10f));
        startOffset = Mathf.Clamp(initialOffset, 0f, Mathf.Max(0f, crossfadeTrigger - 0.04f));

        primary = SoundManager.Instance.PlayLoop(options, position, followTarget);
        if (primary == null || !primary.IsValid)
        {
            StopImmediate();
            return;
        }

        AudioSource src = primary.GetSource();
        if (src == null)
        {
            StopImmediate();
            return;
        }

        baseVolume = Mathf.Max(0.01f, src.volume);
        currentPitch = Mathf.Clamp(initialPitch, 0.25f, 3.0f);
        currentTargetVolume = Mathf.Clamp01(baseVolume * Mathf.Max(0f, initialVolumeRatio));

        if (clipLen > startOffset + 0.04f)
            src.time = startOffset;
        src.pitch = currentPitch;
        src.volume = currentTargetVolume;

        active = true;
        fadingOut = false;
        crossfading = false;
        crossfadeElapsed = 0f;
        enteredLoopZone = startOffset >= loopStart - 0.02f;
        CrossfadeCount = 0;
        MaxObservedClipTime = src.time;
        HitTailOrWrapped = false;
    }

    /// <summary>
    /// 매 프레임(LateUpdate) 호출. 볼륨·피치 변조와 듀얼 보이스 크로스페이드를 실시간(unscaledDt)으로 갱신한다.
    /// </summary>
    public void Update(float unscaledDt, float volumeMultiplier, float targetPitch)
    {
        if (!active)
            return;

        bool freeze = GameTimeController.Instance != null && GameTimeController.Instance.IsPaused;
        if (paused != freeze)
        {
            paused = freeze;
            SetPaused(primary, paused);
            SetPaused(secondary, paused);
        }
        if (paused) return;

        float dt = Mathf.Clamp(unscaledDt, 0f, 0.10f);

        if (fadingOut)
        {
            UpdateFadeOut(dt);
            return;
        }

        AudioSource primarySrc = GetLiveSource(primary);
        if (primarySrc == null)
        {
            // 드물게 외부 정지된 경우 정리
            StopImmediate();
            return;
        }

        currentPitch = Mathf.Clamp(targetPitch, 0.25f, 3.0f);
        currentTargetVolume = Mathf.Clamp01(baseVolume * Mathf.Max(0f, volumeMultiplier));

        float clipLen = primarySrc.clip != null ? primarySrc.clip.length : 1f;
        float tPrimary = primarySrc.time;
        if (tPrimary > MaxObservedClipTime)
            MaxObservedClipTime = tPrimary;

        if (tPrimary >= loopStart - 0.02f)
            enteredLoopZone = true;

        // 비정상 랩어라운드/꼬리 침범 감지 (검증 지표)
        if (tPrimary >= clipLen - 0.04f || (enteredLoopZone && tPrimary < loopStart * 0.5f))
            HitTailOrWrapped = true;

        // 프라이머리 보이스가 크로스페이드 트리거 지점에 도달하면 세컨더리 보이스를 loopStart에서 미리 기동
        if (!crossfading && tPrimary >= crossfadeTrigger)
            BeginCrossfade();

        if (crossfading)
        {
            AudioSource secSrc = GetLiveSource(secondary);
            if (secSrc == null)
            {
                // 세컨더리 생성 불가 시 안전하게 단일 보이스 유지
                crossfading = false;
                primarySrc.pitch = currentPitch;
                primarySrc.volume = currentTargetVolume;
                return;
            }

            crossfadeElapsed += dt;
            float u = Mathf.Clamp01(crossfadeElapsed / Mathf.Max(0.02f, crossfadeDuration));
            float angle = u * (Mathf.PI * 0.5f);

            // 같은 위상의 유지음은 선형으로 합쳐 교차 중 음량이 솟지 않게 한다.
            primarySrc.pitch = currentPitch;
            primarySrc.volume = currentTargetVolume * (holdPeriodSamples > 0 ? 1f - u : Mathf.Cos(angle));

            secSrc.pitch = currentPitch;
            secSrc.volume = currentTargetVolume * (holdPeriodSamples > 0 ? u : Mathf.Sin(angle));

            if (secSrc.time > MaxObservedClipTime)
                MaxObservedClipTime = secSrc.time;

            // 크로스페이드 완료 또는 프라이머리가 안전 상한 직전에 도달하면 세컨더리로 깔끔하게 승격
            if (u >= 1f || primarySrc.time >= clipLen - 0.05f)
            {
                StopHandle(ref primary);
                primary = secondary;
                secondary = null;
                crossfading = false;
                crossfadeElapsed = 0f;
                secSrc.volume = currentTargetVolume;
            }
        }
        else
        {
            primarySrc.pitch = currentPitch;
            primarySrc.volume = currentTargetVolume;
        }
    }

    /// <summary>폭발 순간에 호출해 활성 보이스 전체를 짧고 자연스럽게 소멸시킨다.</summary>
    public void BeginFadeOut(float durationSeconds)
    {
        if (!active || fadingOut)
            return;

        fadingOut = true;
        fadeOutElapsed = 0f;
        fadeOutDuration = Mathf.Max(0.02f, durationSeconds);
        fadeStartPrimaryVol = GetVoiceVolume(primary);
        fadeStartSecondaryVol = GetVoiceVolume(secondary);
    }

    public void StopImmediate()
    {
        StopHandle(ref primary);
        StopHandle(ref secondary);
        active = false;
        paused = false;
        holdPeriodSamples = 0;
        fadingOut = false;
        crossfading = false;
        crossfadeElapsed = 0f;
        fadeOutElapsed = 0f;
        options = null;
        followTarget = null;
    }

    private void BeginCrossfade()
    {
        if (SoundManager.Instance == null || options == null || options.clip == null)
            return;

        StopHandle(ref secondary);
        Vector3 pos = followTarget != null ? followTarget.position : Vector3.zero;
        secondary = SoundManager.Instance.PlayLoop(options, pos, followTarget);
        AudioSource secSrc = GetLiveSource(secondary);
        if (secSrc == null)
        {
            StopHandle(ref secondary);
            return;
        }

        if (holdPeriodSamples > 0)
        {
            int start = Mathf.RoundToInt(loopStart * secSrc.clip.frequency);
            int elapsed = Mathf.Max(0, primary.GetSource().timeSamples - start);
            secSrc.timeSamples = start + elapsed % holdPeriodSamples;
        }
        else if (secSrc.clip != null && secSrc.clip.length > loopStart + 0.04f)
            secSrc.time = loopStart;
        secSrc.pitch = currentPitch;
        secSrc.volume = 0f;

        crossfading = true;
        crossfadeElapsed = 0f;
        CrossfadeCount++;
    }

    private void UpdateFadeOut(float dt)
    {
        fadeOutElapsed += dt;
        float u = Mathf.Clamp01(fadeOutElapsed / Mathf.Max(0.02f, fadeOutDuration));

        AudioSource pSrc = GetLiveSource(primary);
        AudioSource sSrc = GetLiveSource(secondary);

        if (pSrc != null)
            pSrc.volume = Mathf.Lerp(fadeStartPrimaryVol, 0f, u);
        if (sSrc != null)
            sSrc.volume = Mathf.Lerp(fadeStartSecondaryVol, 0f, u);

        if (u >= 1f || (pSrc == null && sSrc == null))
            StopImmediate();
    }

    private static void SetPaused(SoundHandle handle, bool pause)
    {
        var source = GetLiveSource(handle);
        if (source == null) return;
        if (pause) source.Pause();
        else source.UnPause();
    }

    private bool HasLiveVoice() => GetLiveSource(primary) != null || GetLiveSource(secondary) != null;

    private static AudioSource GetLiveSource(SoundHandle handle)
    {
        if (handle == null || !handle.IsValid) return null;
        AudioSource src = handle.GetSource();
        return src != null && src.clip != null ? src : null;
    }

    private static float GetVoiceVolume(SoundHandle handle)
    {
        AudioSource src = GetLiveSource(handle);
        return src != null ? src.volume : 0f;
    }

    private static void StopHandle(ref SoundHandle handle)
    {
        if (handle != null)
        {
            if (handle.IsValid)
                handle.Stop();
            handle = null;
        }
    }
}
