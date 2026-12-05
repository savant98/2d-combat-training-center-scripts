using System;
using System.Collections;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>사망 직전의 조준 연출과 소리를 재생한 뒤 재생 위치를 되감는다.</summary>
internal sealed class PlayerRevivePresentation : IDisposable
{
    private const float RewindSpeed = 1.5f;
    private const float AudioFadeSeconds = .012f;

    private readonly GameObject reticle;
    private readonly AnimationClip animation;
    private readonly FeedbackDataSO startFeedback;
    private readonly float duration;
    private readonly UIManager ui;
    private readonly GameTimeController clock;
    private SoundHandle sound;
    private AudioClip reversedClip;

    internal static PlayerRevivePresentation Create(PlayerController player, FeedbackDataSO windup, FeedbackDataSO startFeedback, float duration)
    {
        if (windup?.particlePrefabs == null || UIManager.Instance == null || GameTimeController.Instance == null) return null;
        foreach (var prefab in windup.particlePrefabs)
        {
            if (prefab == null || !prefab.TryGetComponent<Animator>(out var animator)) continue;
            var clips = animator.runtimeAnimatorController?.animationClips;
            if (clips == null || clips.Length != 1 || clips[0] == null) continue;

            var part = Object.Instantiate(prefab, player.transform.TransformPoint(windup.offset), player.transform.rotation);
            return new PlayerRevivePresentation(part, clips[0], startFeedback, Mathf.Min(duration, clips[0].length));
        }
        return null;
    }

    private PlayerRevivePresentation(GameObject reticle, AnimationClip animation, FeedbackDataSO startFeedback, float duration)
    {
        this.reticle = reticle;
        this.animation = animation;
        this.startFeedback = startFeedback;
        this.duration = duration;
        ui = UIManager.Instance;
        clock = GameTimeController.Instance;
        reticle.GetComponent<Animator>().enabled = false;
        ui.PushGameplayBlock();
        clock.PushPause();
    }

    internal IEnumerator Play()
    {
        animation.SampleAnimation(reticle, 0f);
        var cue = startFeedback != null ? startFeedback.sound : null;
        if (startFeedback != null)
        {
            var point = reticle.transform;
            Vector3 position = point.TransformPoint(startFeedback.offset);
            FeedbackPlayer.Instance?.PlayExact(startFeedback, position, point.rotation, soundOverride: new SoundOptions());
            sound = PlaySound(cue, position);
        }

        float volume = sound?.GetSource()?.volume ?? 0f;
        float start = Time.unscaledTime;
        for (float elapsed = 0f; elapsed < duration; elapsed = Time.unscaledTime - start)
        {
            animation.SampleAnimation(reticle, elapsed);
            var source = sound?.GetSource();
            if (source != null) source.volume = volume * Mathf.Clamp01((duration - elapsed) / AudioFadeSeconds);
            yield return null;
        }
        animation.SampleAnimation(reticle, duration);
        sound?.Stop();
        sound = null;

        if (cue?.clip != null)
        {
            reversedClip = ReverseOpening(cue.clip, duration * cue.pitch);
            if (reversedClip != null)
            {
                var rewind = cue.WithPitchMultiplier(RewindSpeed);
                rewind.clip = reversedClip;
                rewind.randomizePitch = false;
                sound = PlaySound(rewind, reticle.transform.position);
            }
        }

        start = Time.unscaledTime;
        for (float remaining = duration; remaining > 0f; remaining = duration - (Time.unscaledTime - start) * RewindSpeed)
        {
            animation.SampleAnimation(reticle, remaining);
            yield return null;
        }
        animation.SampleAnimation(reticle, 0f);
    }

    private static SoundHandle PlaySound(SoundOptions options, Vector3 position)
    {
        var handle = SoundManager.Instance?.PlayLoop(options, position);
        if (handle != null && handle.IsValid) handle.GetSource().loop = false;
        return handle;
    }

    // 원본 음원에서 실제 준비 연출 동안 들은 구간만 메모리에서 채널별 역순으로 읽는다.
    private static AudioClip ReverseOpening(AudioClip source, float seconds)
    {
        int frames = Mathf.Min(source.samples, Mathf.RoundToInt(seconds * source.frequency));
        if (frames <= 0) return null;
        int channels = source.channels;
        var samples = new float[frames * channels];
        if (!source.GetData(samples, 0)) return null;

        for (int left = 0, right = frames - 1; left < right; left++, right--)
        {
            for (int channel = 0; channel < channels; channel++)
            {
                int first = left * channels + channel;
                int last = right * channels + channel;
                (samples[first], samples[last]) = (samples[last], samples[first]);
            }
        }

        int fade = Mathf.Min(frames / 2, Mathf.RoundToInt(AudioFadeSeconds * source.frequency));
        for (int frame = 0; frame < fade; frame++)
        {
            float gain = Mathf.SmoothStep(0f, 1f, frame / (float)fade);
            for (int channel = 0; channel < channels; channel++)
            {
                samples[frame * channels + channel] *= gain;
                samples[(frames - 1 - frame) * channels + channel] *= gain;
            }
        }

        var reverse = AudioClip.Create("PlayerReviveRewind", frames, channels, source.frequency, false);
        reverse.SetData(samples, 0);
        return reverse;
    }

    public void Dispose()
    {
        sound?.Stop();
        if (reversedClip != null) Object.Destroy(reversedClip);
        if (reticle != null)
        {
            reticle.SetActive(false);
            Object.Destroy(reticle);
        }
        if (clock != null) clock.PopPause();
        if (ui != null) ui.PopGameplayBlock();
    }
}
