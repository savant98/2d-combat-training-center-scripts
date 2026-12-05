using System;
using UnityEngine;

/// <summary>
/// 비밀방 중앙에 서서 암호 벽면을 잠그고 있는 보안 잠금 단말기.
/// 상호작용하면 경보·습격 이벤트를 시작하고, 모든 적을 처치하면 잠금 해제 상태로 전환한다.
/// 기계형 규칙에 따라 부품은 이동·회전만 수행하고 꺼진 발광 부품은 Renderer/활성 상태로 숨긴다.
/// </summary>
[DisallowMultipleComponent]
public sealed class CombatSecretTerminal : MonoBehaviour, IFacilityInteractTarget, IFacilityHighlightSource, IDungeonPropPart
{
    public enum LockState
    {
        Standby = 0,
        Alarm = 1,
        Unlocked = 2,
    }

    private static readonly int ScrollId = Shader.PropertyToID("_ScrollOffset");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    [Header("구동 부품")]
    [SerializeField] private Transform[] gears = Array.Empty<Transform>();
    [SerializeField] private float[] gearSpeeds = Array.Empty<float>();
    [SerializeField] private Transform iris;
    [SerializeField] private float irisSpeed = 36f;
    [SerializeField] private Renderer[] cableRenderers = Array.Empty<Renderer>();
    [SerializeField] private float cableScrollSpeed = -0.65f;

    [Header("잠금 빗장")]
    [SerializeField] private Transform clampLeft;
    [SerializeField] private Transform clampRight;
    [SerializeField, Min(0f)] private float clampTravel = 0.28f;
    [SerializeField, Min(0.05f)] private float clampDuration = 0.35f;

    [Header("상태 표시등")]
    [SerializeField] private Renderer[] standbyLamps = Array.Empty<Renderer>();
    [SerializeField] private Renderer[] alarmLamps = Array.Empty<Renderer>();
    [SerializeField] private Transform[] alarmFlares = Array.Empty<Transform>();
    [SerializeField] private Renderer[] unlockedLamps = Array.Empty<Renderer>();
    [SerializeField] private FacilityInteractPoint interactPoint;

    private Action onActivate;
    private LockState state = LockState.Standby;
    private Vector3 clampLeftHome, clampRightHome;
    private bool cached;
    private float clampT;
    private float cableScroll;
    private MaterialPropertyBlock block;

    public LockState CurrentState => state;
    public FacilityInteractPoint InteractPoint => interactPoint;
    public bool FacilityReady => state == LockState.Standby && onActivate != null;

    private void Awake() => Cache();

    private void Cache()
    {
        if (cached) return;
        cached = true;
        block = new MaterialPropertyBlock();
        if (clampLeft != null) clampLeftHome = clampLeft.localPosition;
        if (clampRight != null) clampRightHome = clampRight.localPosition;
        if (interactPoint == null) interactPoint = GetComponentInChildren<FacilityInteractPoint>(true);
        ApplyLamps(0f);
    }

    public void OnPropSpawned(DungeonProp prop)
    {
        Cache();
        onActivate = null;
        SetLockState(LockState.Standby, true);
    }

    public void OnPropReturning(DungeonProp prop)
    {
        onActivate = null;
        interactPoint?.HideHint();
    }

    public void Configure(Action activateCallback, LockState initialState = LockState.Standby)
    {
        Cache();
        onActivate = activateCallback;
        SetLockState(initialState, true);
    }

    public void SetLockState(LockState next, bool instant = false)
    {
        Cache();
        state = next;
        if (instant) clampT = next == LockState.Unlocked ? 1f : 0f;
        if (state != LockState.Standby) interactPoint?.HideHint();
        ApplyClamps();
        ApplyLamps(Time.time);
    }

    public bool ShowFacilityHint(PlayerController player, FacilityInteractPoint point)
        => state == LockState.Standby && onActivate != null && player != null && player.isActiveAndEnabled
           && player.Health != null && !player.Health.IsDead
           && (player.Motor == null || !player.Motor.IsConfined);

    public void FacilityInteract(PlayerController player, FacilityInteractPoint point)
    {
        if (!ShowFacilityHint(player, point)) { point?.Reject(); return; }
        onActivate?.Invoke();
    }

    private void Update()
    {
        Cache();
        float dt = Time.deltaTime;
        float speedScale = state == LockState.Alarm ? 2.4f : state == LockState.Unlocked ? 0.55f : 1f;

        if (gears != null)
        {
            for (int i = 0; i < gears.Length; i++)
            {
                if (gears[i] == null) continue;
                float spd = i < gearSpeeds.Length ? gearSpeeds[i] : (i % 2 == 0 ? 45f : -45f);
                gears[i].Rotate(0f, 0f, spd * speedScale * dt, Space.Self);
            }
        }
        if (iris != null) iris.Rotate(0f, 0f, irisSpeed * speedScale * dt, Space.Self);

        if (cableRenderers != null && cableRenderers.Length > 0)
        {
            cableScroll = Mathf.Repeat(cableScroll + cableScrollSpeed * speedScale * dt, 100f);
            for (int i = 0; i < cableRenderers.Length; i++)
            {
                var r = cableRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetVector(ScrollId, new Vector4(cableScroll, 0f, 0f, 0f));
                r.SetPropertyBlock(block);
            }
        }

        float targetClamp = state == LockState.Unlocked ? 1f : 0f;
        if (!Mathf.Approximately(clampT, targetClamp))
        {
            clampT = Mathf.MoveTowards(clampT, targetClamp, dt / Mathf.Max(0.05f, clampDuration));
            ApplyClamps();
        }

        if (state == LockState.Alarm && alarmFlares != null)
        {
            for (int i = 0; i < alarmFlares.Length; i++)
                if (alarmFlares[i] != null) alarmFlares[i].Rotate(0f, 0f, -420f * dt, Space.Self);
        }

        ApplyLamps(Time.time);
    }

    private void ApplyClamps()
    {
        float eased = clampT * clampT * (3f - 2f * clampT);
        float offset = clampTravel * eased;
        if (clampLeft != null) clampLeft.localPosition = clampLeftHome + Vector3.left * offset;
        if (clampRight != null) clampRight.localPosition = clampRightHome + Vector3.right * offset;
    }

    private void ApplyLamps(float time)
    {
        bool standby = state == LockState.Standby;
        bool alarm = state == LockState.Alarm;
        bool unlocked = state == LockState.Unlocked;

        float standbyPulse = 0.85f + 0.35f * (0.5f + 0.5f * Mathf.Sin(time * 2.6f));
        float alarmPulse = 0.65f + 1.15f * (0.5f + 0.5f * Mathf.Sin(time * 13f));
        float unlockedPulse = 1.05f + 0.2f * (0.5f + 0.5f * Mathf.Sin(time * 1.8f));

        SetLampGroup(standbyLamps, standby, standbyPulse);
        SetLampGroup(alarmLamps, alarm, alarmPulse);
        SetLampGroup(unlockedLamps, unlocked, unlockedPulse);

        if (alarmFlares != null)
        {
            for (int i = 0; i < alarmFlares.Length; i++)
                if (alarmFlares[i] != null && alarmFlares[i].gameObject.activeSelf != alarm)
                    alarmFlares[i].gameObject.SetActive(alarm);
        }
    }

    private void SetLampGroup(Renderer[] renderers, bool visible, float intensity)
    {
        if (renderers == null) return;
        for (int i = 0; i < renderers.Length; i++)
        {
            var r = renderers[i];
            if (r == null) continue;
            if (r.enabled != visible) r.enabled = visible;
            if (!visible) continue;
            var mat = r.sharedMaterial;
            if (mat != null && mat.HasProperty(IntensityId))
            {
                r.GetPropertyBlock(block);
                block.SetFloat(IntensityId, intensity);
                r.SetPropertyBlock(block);
            }
        }
    }
}
