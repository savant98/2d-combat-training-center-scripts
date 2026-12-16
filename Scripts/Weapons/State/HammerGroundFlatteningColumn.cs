using Unity.Cinemachine;
using UnityEngine;

/// <summary>4단계 전용 연출. 풀의 해머 한 개마다 최초 사용 시 한 번만 만든다.</summary>
[DefaultExecutionOrder(120)]
public sealed class HammerGroundFlatteningColumn : MonoBehaviour, ISignalSource6D
{
    public const float ApexDuration = 1f / 60f;
    public const float DescentDuration = 4f / 60f;
    public const float Delay = .75f;
    public const float Interval = .12f;
    public const int Hits = 5;
    public const float Duration = (Hits - 1) * Interval + .515f;
    public const float Height = 12.5f;
    private const float WorldRate = .02f;
    private const float FinaleGain = 1.85f;

    [SerializeField] private SpriteRenderer darkness;
    [SerializeField] private SpriteRenderer beam;
    [SerializeField] private HammerGroundFlatteningDebris debris;
    [SerializeField] private ParticleSystem[] burst;
    [SerializeField] private FeedbackDataSO explosionShake;
    [SerializeField] private FeedbackDataSO pulseShake;
    [Tooltip("4단계 회전·도약·강하 동작음. 풀차징 유지음은 해머 리그에서 별도로 재생한다.")]
    [SerializeField] private SoundOptions chargeSound;
    [SerializeField] private SoundOptions impactSound;

    private static readonly int AgeId = Shader.PropertyToID("_Age");
    private static readonly int RadiusId = Shader.PropertyToID("_Radius");
    private MaterialPropertyBlock properties;
    private GameTimeController time;
    private Animator animator;
    private AnimatorUpdateMode previousMode;
    private SoundHandle sound;
    private bool lifting, paused, touching;
    private CinemachineImpulseManager.ImpulseEvent impulse;
    private float airOpacity;
    private float previousAge;
    private HammerGroundFlatteningFocus focus;
    private Vector3 anchor;
    internal Vector3 BlastPoint => anchor;
    internal bool HasChargeMix => chargeSound != null && chargeSound.clip != null;

    public float Age { get; private set; }
    public bool AirDark => airOpacity > 0f;
    public bool Lifting => lifting;
    public int Pulses { get; private set; }

    internal void Begin(PlayerController player, float radius)
    {
        gameObject.SetActive(true);
        transform.localPosition = Vector3.zero;
        properties ??= new MaterialPropertyBlock();
        time = GameTimeController.Instance;
        animator = player != null ? player.animator : null;
        Age = -1f;
        Pulses = 0;
        previousAge = 0f;
        airOpacity = 0f;
        paused = false;
        darkness.enabled = beam.enabled = false;
        properties.SetFloat(RadiusId, radius);
        // 폭은 첫 폭발 반경에, 높이는 판정과 지면 충격파 영역에 맞춘다.
        beam.transform.localScale = new Vector3(3.6f * radius, Height + 2f, 1f) / beam.sprite.bounds.size.x;
        foreach (var system in burst)
            system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (HasChargeMix) PlayClip(chargeSound, transform.position);
    }

    internal void DarkenAir(float secondsToApex)
    {
        airOpacity = .77f * Mathf.SmoothStep(0f, 1f, (.046f - secondsToApex) / .055f);
    }

    internal void Charge(Vector3 tip, float clock)
    {
        if (!touching) debris.Charge(tip, clock);
    }

    internal void Contact(Vector3 point)
    {
        airOpacity = 0f;
        anchor = point;
        Age = 0f;
        transform.position = point;
        lifting = touching = true;
        if (time != null) time.SetSlowMotion(this, WorldRate);
        if (animator != null)
        {
            previousMode = animator.updateMode;
            animator.updateMode = AnimatorUpdateMode.UnscaledTime;
        }
        // 실제 타격 시계로 한 신호를 구동한다. 일반 피드백의 합산 창에서 연타가 겹치지 않는다.
        if (FeedbackPlayer.Instance != null && !SoundManager.IsWorldMuted(point))
        {
            focus = HammerGroundFlatteningFocus.Begin(this);
            impulse = FeedbackPlayer.Instance.BeginHeldShake(1f, point);
            if (impulse != null)
            {
                // 감속된 월드의 전파 지연이 실제 시간의 착탄 반동보다 길어지지 않게 한다.
                impulse.PropagationSpeed = float.PositiveInfinity;
                impulse.SignalSource = this;
            }
        }
        PlayClip(impactSound, point);
    }

    private void PlayClip(SoundOptions clip, Vector3 point)
    {
        // 동작음과 착탄음은 실제 접지 시점에 교대한다. 메뉴 정지와 취소를 위해 핸들은 유지한다.
        sound?.Stop();
        sound = SoundManager.Instance != null ? SoundManager.Instance.PlayLoop(clip, point) : null;
        if (sound != null && sound.IsValid) sound.GetSource().loop = false;
    }

    private void EndLift()
    {
        if (!lifting) return;
        lifting = false;
        if (time != null) time.EndSlowMotion(this);
        if (animator != null) animator.updateMode = previousMode;
    }

    internal void Pulse(int index) => Pulses = index + 1;

    float ISignalSource6D.SignalDuration => Delay + Duration;

    void ISignalSource6D.GetSignal(float elapsed, out Vector3 pos, out Quaternion rot)
    {
        pos = Vector3.zero;
        rot = Quaternion.identity;
        // 시안의 64픽셀을 한 칸으로 환산한다. 착탄과 첫 발사는 같고, 마지막 한 번만 더 길고 크게 흔들린다.
        for (int i = -1; i < Pulses; ++i)
        {
            float t = i < 0 ? Age : Age - Delay - Interval * i;
            if (t < -.0001f || t > .36f) continue;
            t = Mathf.Max(0, t);
            bool last = i == Hits - 1;
            var feedback = i <= 0 || last ? explosionShake : pulseShake;
            float strength = feedback.shakeIntensity * (19f / (64f * 2.4f)) * (last ? FinaleGain : 1f);
            float k = strength * Mathf.Exp(-(last ? 10f : 18f) * t);
            float sign = i > 0 && i % 2 != 0 ? -1f : 1f;
            pos.x += sign * k * (.58f * Mathf.Cos((last ? 72f : 99f) * t) + .18f * Mathf.Sin(141f * t));
            pos.y += k * (.9f * Mathf.Cos((last ? 84f : 116f) * t + .32f) + .14f * Mathf.Sin(71f * t));
            if (last) rot = Quaternion.Euler(0, 0, Mathf.Rad2Deg * .004f * Mathf.Sin(68f * t) * Mathf.Exp(-13f * t));
        }
    }

    private void EndFocus()
    {
        if (focus == null) return;
        focus.End(this);
        focus = null;
    }

    private void StopImpulse()
    {
        if (impulse == null) return;
        impulse.Cancel(CinemachineImpulseManager.Instance.CurrentTime, true);
        impulse = null;
    }

    internal void Advance(float age)
    {
        Age = age;
        if (age >= Delay - .0001f) EndLift();
        // 첫 폭발과 부유물은 월드 감속과 독립적으로 진행한다.
        if (age < .7f && age > previousAge)
        {
            foreach (var system in burst)
                system.Simulate(age - previousAge, false, previousAge <= 0f, false);
        }
        else if (age >= .7f && previousAge < .7f)
        {
            foreach (var system in burst)
                system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        previousAge = age;
        float elapsed = age - Delay;
        debris.Lift(age);
        if (elapsed >= .085f) EndFocus();
        if (elapsed >= Duration) StopImpulse();
        beam.enabled = age >= .10f && elapsed < Duration;
        if (beam.enabled)
        {
            properties.SetFloat(AgeId, elapsed);
            beam.SetPropertyBlock(properties);
        }
    }

    internal float HammerRecoil()
    {
        float angle = .049f * Mathf.Exp(-19f * Age) * Mathf.Sin(123f * Age);
        float released = Age - Delay;
        for (int i = 0; i < Pulses; i++)
        {
            float t = Mathf.Max(0f, released - Interval * i);
            angle += (i == Hits - 1 ? .077f : i == 0 ? .065f : .045f) * Mathf.Exp(-19f * t) * Mathf.Sin(128f * t);
        }
        if (released > 0f)
            angle += .009f * Mathf.Sin(82f * released) * (1f - Mathf.SmoothStep(0f, 1f, (released - .48f) / .39f));
        return angle * Mathf.Rad2Deg;
    }

    private void LateUpdate()
    {
        if (touching) transform.position = anchor;
        bool freeze = Time.timeScale <= 0f;
        if (freeze != paused)
        {
            paused = freeze;
            if (lifting && animator != null)
                animator.updateMode = paused ? AnimatorUpdateMode.Normal : AnimatorUpdateMode.UnscaledTime;
            if (sound != null && sound.IsValid)
            {
                if (paused) sound.GetSource().Pause();
                else sound.GetSource().UnPause();
            }
        }
        if (!AirDark && !touching) { darkness.enabled = false; return; }
        float opacity = airOpacity;
        if (lifting) opacity = .86f;
        else if (touching) opacity = .31f * Mathf.Clamp01(1f - (Age - Delay - .48f) * 2.4f);

        var camera = Camera.main;
        darkness.enabled = camera != null && opacity > 0f;
        if (!darkness.enabled) return;
        var c = camera.transform.position;
        darkness.transform.position = new Vector3(c.x, c.y, 0f);
        float span = camera.orthographicSize * 2.35f / darkness.sprite.bounds.size.x;
        darkness.transform.localScale = new Vector3(span * camera.aspect, span, 1f);
        darkness.color = new Color(.003f, 0f, AirDark || lifting ? .02f : .12f, opacity);
    }

    private void OnDisable()
    {
        airOpacity = 0f;
        EndFocus();
        StopImpulse();
        EndLift();
        sound?.Stop();
        sound = null;
        touching = false;
        if (debris != null) debris.Clear();
        animator = null;
        time = null;
    }
}
