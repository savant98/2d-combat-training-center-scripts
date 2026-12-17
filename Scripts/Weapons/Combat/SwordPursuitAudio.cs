using System.Collections;
using UnityEngine;

// 시안의 겹치는 소리를 진입·폭풍·마무리 단위로 재생한다. 진행 중에는 중단 가능한 핸들을 소유한다.
internal sealed class SwordPursuitAudio
{
    private readonly SoundOptions sound = new() { minInterval = 0f };
    private readonly SoundHandle[] tracks = new SoundHandle[3];
    private bool paused;

    internal void Start(int index, AudioClip clip, Vector2 at)
    {
        var manager = SoundManager.Instance;
        if (manager == null || clip == null || SoundManager.IsWorldMuted(at)) return;
        sound.clip = clip;
        // 풀의 중단 가능한 경로를 사용하되 실제 소스는 한 번만 재생한다.
        var handle = manager.PlayLoop(sound, at);
        if (handle == null) return;
        handle.GetSource().loop = false;
        tracks[index] = handle;
    }

    internal void SetPaused(bool blocked)
    {
        if (paused == blocked) return;
        paused = blocked;
        foreach (var handle in tracks)
        {
            if (handle == null || !handle.IsValid) continue;
            if (paused) handle.GetSource().Pause();
            else handle.GetSource().UnPause();
        }
    }

    internal void End(bool completed)
    {
        for (int i = 0; i < tracks.Length; ++i)
        {
            var handle = tracks[i];
            tracks[i] = null;
            if (handle == null || !handle.IsValid) continue;
            if (completed && !paused && handle.GetSource().isPlaying && SoundManager.Instance != null)
                SoundManager.Instance.StartCoroutine(ReturnAfterTail(handle));
            else handle.Stop();
        }
        paused = false;
    }

    private static IEnumerator ReturnAfterTail(SoundHandle handle)
    {
        while (handle.IsValid && (AudioListener.pause || handle.GetSource().isPlaying)) yield return null;
        handle.Stop();
    }

    internal void Play(AudioClip clip, Vector2 at)
    {
        sound.clip = clip;
        SoundManager.Instance?.PlaySound(sound, at);
    }
}
