using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GameTimeController : MonoBehaviour
{
    public static GameTimeController Instance { get; private set; }

    [Header("Default")]
    [SerializeField] private float defaultTimeScale = 1f;

    private float baseFixedDeltaTime;

    private int pauseCount;
    private Coroutine hitStopCoroutine;
    private float hitStopScale = 1f;
    private bool hitStopActive;
    private readonly Dictionary<Object, float> slowMotion = new();

    public bool IsPaused => pauseCount > 0;
    public bool IsHitStopActive => hitStopActive;

    private void Awake()
    {
        Instance = this;

        baseFixedDeltaTime = Time.fixedDeltaTime;
        ApplyTimeScale(defaultTimeScale);
    }

    public void PushPause()
    {
        pauseCount++;
        RefreshTimeScale();
    }

    public void PopPause()
    {
        pauseCount = Mathf.Max(0, pauseCount - 1);
        RefreshTimeScale();
    }

    public void ClearPause()
    {
        pauseCount = 0;
        RefreshTimeScale();
    }

    /// <summary>연출이 직접 수명을 관리하는 감속. 일시정지와 히트스톱이 끝나도 요청은 유지한다.</summary>
    internal void SetSlowMotion(Object owner, float scale)
    {
        if (owner == null) return;
        slowMotion[owner] = Mathf.Clamp(scale, 0.01f, 1f);
        RefreshTimeScale();
    }

    /// <summary>해당 연출의 감속만 해제한다. 사망 전환 등 외부에서 정지한 시간은 재개하지 않는다.</summary>
    internal void EndSlowMotion(Object owner)
    {
        if (slowMotion.Remove(owner) && (Time.timeScale > 0f || IsPaused))
            RefreshTimeScale();
    }

    public void PlayHitStop(float scale, float duration)
    {
        if (duration <= 0f)
            return;

        if (scale > Time.timeScale)
            return;

        if (hitStopCoroutine != null)
            StopCoroutine(hitStopCoroutine);

        CoopSession.Instance?.HitStop(scale, duration);
        hitStopCoroutine = StartCoroutine(HitStopRoutine(scale, duration));
    }

    private IEnumerator HitStopRoutine(float scale, float duration)
    {
        hitStopActive = true;
        hitStopScale = Mathf.Clamp(scale, 0.01f, 1f);

        RefreshTimeScale();

        yield return new WaitForSecondsRealtime(duration);

        hitStopActive = false;
        hitStopScale = 1f;
        hitStopCoroutine = null;

        RefreshTimeScale();
    }

    private void RefreshTimeScale()
    {
        if (pauseCount > 0)
        {
            ApplyTimeScale(0f);
            return;
        }

        float scale = hitStopActive ? hitStopScale : defaultTimeScale;
        foreach (float requested in slowMotion.Values)
            scale = Mathf.Min(scale, requested);
        ApplyTimeScale(scale);
    }

    private void ApplyTimeScale(float scale)
    {
        Time.timeScale = scale;
        Time.fixedDeltaTime = baseFixedDeltaTime * scale;
    }
}