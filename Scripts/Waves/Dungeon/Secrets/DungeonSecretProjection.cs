using System;
using TMPro;
using UnityEngine;

/// <summary>
/// Lobby의 훈련 실황 중계 화면(LobbyCctvMonitor) 양식으로 리메이크한 비밀방 벽면 암호 중계 스크린.
/// WorldSpace Canvas 대신 3D TextMeshPro + MeshRenderer(Player 정렬층)로 숫자를 선명하게 표시한다.
/// 평소·경보 중에는 보안 셔터와 잠금 화면으로 가려져 있으며, 습격 적을 모두 처치해 잠금이 풀리면
/// 셔터가 열리며 중계 화면 중앙에 색깔 숫자가 또렷하게 나타난다.
/// </summary>
public sealed class DungeonSecretProjection : MonoBehaviour
{
    public enum LockState
    {
        Locked = 0,
        Alarm = 1,
        Unlocked = 2,
    }

    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ScrollId = Shader.PropertyToID("_ScrollOffset");
    private static readonly int ClockId = Shader.PropertyToID("_Clock");
    private static readonly int NoiseStrengthId = Shader.PropertyToID("_NoiseStrength");
    private static readonly int ScanlineId = Shader.PropertyToID("_Scanline");
    private static readonly int GlitchId = Shader.PropertyToID("_Glitch");
    private static readonly int TintId = Shader.PropertyToID("_Tint");

    [Header("중계 화면·숫자 표시(3D TextMeshPro)")]
    [SerializeField] private TMP_Text digit;
    [SerializeField] private TMP_Text statusLabel;
    [SerializeField] private TMP_Text badgeLabel;
    [SerializeField] private Renderer screenBacking;
    [SerializeField] private Renderer cctvOverlay;
    [SerializeField] private Transform scanBar;
    [SerializeField] private float scanHalfHeight = 1.42f;
    [SerializeField] private GameObject projectionRoot;
    [SerializeField] private GameObject lockedOverlay;
    [SerializeField] private GameObject alarmOverlay;

    [Header("Lobby 중계 화면 연동 부품")]
    [SerializeField] private Transform cameraHead;
    [SerializeField] private Renderer[] cableRenderers = Array.Empty<Renderer>();
    [SerializeField] private Renderer liveBorder;
    [SerializeField] private Renderer recLamp;

    [Header("보안 셔터·잠금 장치")]
    [SerializeField] private Transform shutterLeft;
    [SerializeField] private Transform shutterRight;
    [SerializeField] private Transform boltTop;
    [SerializeField] private Transform boltBottom;
    [SerializeField] private Transform lockSeal;
    [SerializeField] private Renderer[] lockLamps = Array.Empty<Renderer>();
    [SerializeField] private Renderer[] alarmLamps = Array.Empty<Renderer>();
    [SerializeField] private Renderer[] unlockedLamps = Array.Empty<Renderer>();
    [SerializeField, Min(0f)] private float shutterTravel = 2.72f;
    [SerializeField, Min(0f)] private float boltTravel = 0.56f;
    [SerializeField, Min(0.05f)] private float boltDuration = 0.22f;
    [SerializeField, Min(0.05f)] private float shutterDuration = 0.45f;

    private Vector3 shutterLeftHome, shutterRightHome, boltTopHome, boltBottomHome;
    private Quaternion lockSealHome;
    private MaterialPropertyBlock block;
    private bool cached;
    private LockState lockState = LockState.Locked;
    private int currentColorSlot;
    private Color digitBaseColor = Color.white;
    private Color backingColor = new Color32(10, 22, 32, 245);
    private float boltT;
    private float shutterT;
    private float revealAlpha;
    private float cableScroll;
    private float glitchBurst;

    public LockState CurrentLockState => lockState;
    public bool IsRevealed => lockState == LockState.Unlocked;
    public TMP_Text DigitText => digit;
    public Renderer CctvOverlay => cctvOverlay;

    private void Awake() => Cache();

    private void Cache()
    {
        if (cached) return;
        cached = true;
        block = new MaterialPropertyBlock();
        if (shutterLeft != null) shutterLeftHome = shutterLeft.localPosition;
        if (shutterRight != null) shutterRightHome = shutterRight.localPosition;
        if (boltTop != null) boltTopHome = boltTop.localPosition;
        if (boltBottom != null) boltBottomHome = boltBottom.localPosition;
        if (lockSeal != null) lockSealHome = lockSeal.localRotation;
        if (projectionRoot == null && digit != null) projectionRoot = digit.gameObject;
        ApplyMechanics();
        ApplyVisualState(0f);
    }

    public void Display(int color, int value)
    {
        Cache();
        currentColorSlot = color;
        digitBaseColor = CombatSecretEventSO.Color(color);
        backingColor = CombatSecretEventSO.SlotBackingColor(color);
        if (digit != null)
        {
            digit.text = value.ToString();
            digit.color = digitBaseColor;
        }
        ApplyScreenBacking();
    }

    public void SetLockState(LockState next, bool instant = false)
    {
        Cache();
        lockState = next;
        bool unlocked = next == LockState.Unlocked;
        if (instant)
        {
            boltT = unlocked ? 1f : 0f;
            shutterT = unlocked ? 1f : 0f;
            revealAlpha = unlocked ? 1f : 0f;
            glitchBurst = 0f;
        }
        else
        {
            glitchBurst = 1f;
            if (!unlocked)
            {
                boltT = 0f;
                shutterT = 0f;
                revealAlpha = 0f;
            }
        }

        if (projectionRoot != null) projectionRoot.SetActive(unlocked);
        if (lockedOverlay != null) lockedOverlay.SetActive(next == LockState.Locked);
        if (alarmOverlay != null) alarmOverlay.SetActive(next == LockState.Alarm);
        UpdateLabels();
        ApplyScreenBacking();
        ApplyMechanics();
        ApplyVisualState(Time.time);
    }

    private void UpdateLabels()
    {
        if (statusLabel != null)
        {
            switch (lockState)
            {
                case LockState.Locked:
                    statusLabel.text = "LOCKED";
                    statusLabel.color = new Color(0.95f, 0.72f, 0.30f, 1f);
                    break;
                case LockState.Alarm:
                    statusLabel.text = "ALERT";
                    statusLabel.color = new Color(1f, 0.32f, 0.32f, 1f);
                    break;
                default:
                    statusLabel.text = "LIVE";
                    statusLabel.color = new Color(0.45f, 0.96f, 1f, 1f);
                    break;
            }
        }
        if (badgeLabel != null)
        {
            badgeLabel.text = lockState == LockState.Unlocked ? "LIVE" : (lockState == LockState.Alarm ? "WARN" : "LOCK");
        }
    }

    private void ApplyScreenBacking()
    {
        if (screenBacking == null) return;
        Color target = lockState == LockState.Unlocked
            ? backingColor
            : (lockState == LockState.Alarm ? new Color(0.14f, 0.03f, 0.04f, 0.96f) : new Color(0.03f, 0.05f, 0.08f, 0.96f));
        var mat = screenBacking.sharedMaterial;
        if (mat == null) return;
        screenBacking.GetPropertyBlock(block);
        if (mat.HasProperty(ColorId)) block.SetColor(ColorId, target);
        if (mat.HasProperty(BaseColorId)) block.SetColor(BaseColorId, target);
        screenBacking.SetPropertyBlock(block);
    }

    private void Update()
    {
        Cache();
        float dt = Time.deltaTime;
        float time = Time.time;

        if (lockState == LockState.Unlocked)
        {
            if (boltT < 1f) boltT = Mathf.Min(1f, boltT + dt / Mathf.Max(0.05f, boltDuration));
            else if (shutterT < 1f) shutterT = Mathf.Min(1f, shutterT + dt / Mathf.Max(0.05f, shutterDuration));
            if (shutterT > 0.15f && revealAlpha < 1f) revealAlpha = Mathf.Min(1f, revealAlpha + dt * 3.2f);
            if (projectionRoot != null && !projectionRoot.activeSelf) projectionRoot.SetActive(true);
            ApplyMechanics();
        }
        else if (projectionRoot != null && projectionRoot.activeSelf)
        {
            projectionRoot.SetActive(false);
        }

        // 숫자 가독성 유지(검정 숫자는 불투명하게, 다른 색상은 미세 홀로그램 호흡만 적용)
        if (digit != null && lockState == LockState.Unlocked)
        {
            float alpha = currentColorSlot == 3
                ? revealAlpha
                : Mathf.Clamp01((0.90f + Mathf.Sin(time * 4.2f) * 0.08f) * revealAlpha);
            var c = digitBaseColor;
            c.a = alpha;
            digit.color = c;
        }

        if (scanBar != null)
        {
            bool showScan = lockState == LockState.Unlocked || lockState == LockState.Alarm;
            if (scanBar.gameObject.activeSelf != showScan) scanBar.gameObject.SetActive(showScan);
            if (showScan)
            {
                float speed = lockState == LockState.Alarm ? 2.8f : 1.15f;
                float y = scanHalfHeight - Mathf.Repeat(time * speed, scanHalfHeight * 2f);
                var lp = scanBar.localPosition;
                scanBar.localPosition = new Vector3(lp.x, y, lp.z);
            }
        }

        // Lobby 중계 화면의 감시 카메라 천천히 좌우 패닝 + 전원선 스크롤
        if (cameraHead != null)
        {
            float cycle = Mathf.Repeat(time, 12f);
            float deg = cycle < 4.4f ? 8f
                : cycle < 5.6f ? Mathf.Lerp(8f, 22f, Smooth((cycle - 4.4f) / 1.2f))
                : cycle < 10.4f ? 22f
                : cycle < 11.6f ? Mathf.Lerp(22f, 8f, Smooth((cycle - 10.4f) / 1.2f))
                : 8f;
            cameraHead.localRotation = Quaternion.Euler(0f, 0f, deg);
        }

        if (cableRenderers != null && cableRenderers.Length > 0)
        {
            cableScroll = Mathf.Repeat(cableScroll - dt * 0.55f, 1f);
            for (int i = 0; i < cableRenderers.Length; i++)
            {
                var r = cableRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetFloat(ScrollId, cableScroll);
                r.SetPropertyBlock(block);
            }
        }

        if (glitchBurst > 0f) glitchBurst = Mathf.Max(0f, glitchBurst - dt * 1.6f);
        UpdateCctvNoise(time);
        ApplyVisualState(time);
    }

    private void UpdateCctvNoise(float time)
    {
        if (cctvOverlay == null) return;
        // 잠금·경보 중에는 거친 정적 노이즈, 해금 후에는 숫자 가독성을 유지하는 은은한 CCTV 그레인·주사선·간헐 글리치
        float baseNoise = lockState == LockState.Unlocked ? 0.24f : (lockState == LockState.Alarm ? 0.56f : 0.44f);
        float periodicSpike = Mathf.Repeat(time, 3.7f) < 0.14f ? 0.26f : 0f;
        float glitch = Mathf.Clamp01((lockState == LockState.Alarm ? 0.42f : 0.09f) + glitchBurst * 0.72f + periodicSpike);
        float scan = lockState == LockState.Unlocked ? 0.34f : 0.46f;
        Color tint = lockState == LockState.Alarm
            ? new Color(1f, 0.42f, 0.42f, 1f)
            : (lockState == LockState.Unlocked && currentColorSlot == 3
                ? new Color(0.55f, 0.72f, 0.80f, 1f)
                : new Color(0.72f, 0.94f, 1f, 1f));

        cctvOverlay.GetPropertyBlock(block);
        block.SetFloat(ClockId, time);
        block.SetFloat(NoiseStrengthId, Mathf.Clamp01(baseNoise + glitchBurst * 0.38f));
        block.SetFloat(ScanlineId, scan);
        block.SetFloat(GlitchId, glitch);
        block.SetColor(TintId, tint);
        cctvOverlay.SetPropertyBlock(block);
    }

    private void ApplyMechanics()
    {
        float b = Smooth(boltT);
        float s = Smooth(shutterT);
        if (boltTop != null) boltTop.localPosition = boltTopHome + Vector3.up * (boltTravel * b);
        if (boltBottom != null) boltBottom.localPosition = boltBottomHome + Vector3.down * (boltTravel * b);
        if (lockSeal != null) lockSeal.localRotation = lockSealHome * Quaternion.Euler(0f, 0f, -180f * b);
        if (shutterLeft != null)
        {
            shutterLeft.localPosition = shutterLeftHome + Vector3.left * (shutterTravel * s);
            shutterLeft.gameObject.SetActive(s < 0.99f);
        }
        if (shutterRight != null)
        {
            shutterRight.localPosition = shutterRightHome + Vector3.right * (shutterTravel * s);
            shutterRight.gameObject.SetActive(s < 0.99f);
        }
        if (lockSeal != null) lockSeal.gameObject.SetActive(s < 0.85f);
    }

    private void ApplyVisualState(float time)
    {
        bool locked = lockState == LockState.Locked;
        bool alarm = lockState == LockState.Alarm;
        bool unlocked = lockState == LockState.Unlocked;

        SetLamps(lockLamps, locked, 0.9f + 0.25f * Mathf.Sin(time * 2.2f));
        SetLamps(alarmLamps, alarm, 0.8f + 1.3f * (0.5f + 0.5f * Mathf.Sin(time * 14f)));
        SetLamps(unlockedLamps, unlocked, 1.15f + 0.2f * Mathf.Sin(time * 2.5f));

        if (liveBorder != null)
            SetIntensity(liveBorder, unlocked ? 1.8f + 1.4f * (0.5f + 0.5f * Mathf.Sin(time * 2.1f))
                : alarm ? 0.8f + 2.8f * (0.5f + 0.5f * Mathf.Sin(time * 12f)) : 0.7f);
        if (recLamp != null)
            SetIntensity(recLamp, alarm ? 0.6f + 3.8f * (0.5f + 0.5f * Mathf.Sin(time * 12f))
                : 0.8f + 2.2f * (0.5f + 0.5f * Mathf.Sin(time * 4.2f)));
    }

    private void SetLamps(Renderer[] renderers, bool visible, float intensity)
    {
        if (renderers == null) return;
        for (int i = 0; i < renderers.Length; i++)
        {
            var r = renderers[i];
            if (r == null) continue;
            if (r.enabled != visible) r.enabled = visible;
            if (!visible) continue;
            SetIntensity(r, intensity);
        }
    }

    private void SetIntensity(Renderer r, float intensity)
    {
        var mat = r.sharedMaterial;
        if (mat != null && mat.HasProperty(IntensityId))
        {
            r.GetPropertyBlock(block);
            block.SetFloat(IntensityId, intensity);
            r.SetPropertyBlock(block);
        }
    }

    private static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }
}
