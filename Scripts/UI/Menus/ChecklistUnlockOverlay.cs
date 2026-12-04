using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 훈련전 점검표 항목 잠금 해제 전용 기계식 해금 연출(UpgradeMenu의 ArmamentLockOverlay 어휘와 박자 통일).
/// - 부품: 흑연색 잠금 톱니(HudSlotGear) + 좌우 걸쇠 2개(흑연 몸체 + 안쪽 흰 선) + 흰 선 자물쇠(ArmamentLockGlyph) + 발광 링(ArmamentLockedRing → HudSlotNormal).
/// - 연출(실제 시간 1.8초): 톱니 장전(-15°) 및 걸쇠 긴장(0~0.15초) → 톱니 180° 회전 및 볼트 해제음(0.35초) → 걸쇠 벌어짐·기울어짐(0.40~0.70초) →
///   톱니·자물쇠 낙하 소멸 및 링 발광 충전·120° 추가 회전(0.55~1.05초) → 점검표 체크박스 엠블럼 상승·기울임 후 1.05초 체결(EngageTime) + 잠금음·체크 플래시 →
///   발광 진정 및 오버레이 퇴장(1.48~1.80초).
/// - 기계 부품(gear·jawLeft·jawRight·glyph)은 크기(Scale)를 바꾸지 않고 회전·이동으로만 움직인다.
/// - DOTween 없이 매 프레임 Evaluate(t)로 계산하고, 중단/비활성화 시 재질 사본과 상태를 즉시 정리한다.
/// </summary>
[DisallowMultipleComponent]
public sealed class ChecklistUnlockOverlay : MonoBehaviour
{
    // 시간표(초, 실제 시간). ArmamentLockOverlay·LobbyChecklist_Unlocking.anim·회귀 테스트가 공유한다.
    public const float Length = 1.80f;
    public const float FadeInEnd = 0.12f;
    public const float WindupEnd = 0.15f;
    public const float ReleaseSoundTime = 0.35f;
    public const float JawStart = 0.40f;
    public const float TurnEnd = 0.55f;
    public const float DropStart = 0.55f;
    public const float JawFadeStart = 0.60f;
    public const float FillStart = 0.60f;
    public const float JawEnd = 0.70f;
    public const float JawFadeEnd = 0.80f;
    public const float DropEnd = 0.80f;
    public const float LiftStart = 0.80f;
    public const float SeatStart = 0.98f;
    public const float EngageTime = 1.05f;
    public const float CheckDrawEnd = 1.26f;
    public const float SettleEnd = 1.45f;
    public const float FadeOutStart = 1.48f;

    // 기계 부품 이동·각도(D = 링 지름 200 기준).
    public const float WindupDegrees = -15f;
    public const float TurnDegrees = 180f;
    public const float JawPreload = 0.025f;
    public const float JawTravel = 0.26f;
    public const float JawTilt = 14f;
    public const float DropDistance = 0.26f;
    public const float EmblemLift = 0.07f;
    public const float EmblemSeatTilt = -20f;
    public const float RingPeak = 1.55f;
    public const float RingSpinExtra = 120f;
    public const float LockedEmblemAlpha = 0.34f;

    private const float MaxStep = 0.1f;

    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    [Header("Overlay Container")]
    [SerializeField] private CanvasGroup rootCanvasGroup;
    [SerializeField] private TextMeshProUGUI captionText;
    [SerializeField] private TextMeshProUGUI itemTitleText;
    [SerializeField] private TextMeshProUGUI statusText;

    [Header("Target Ring & Checklist Emblem")]
    [SerializeField] private Image ring;
    [SerializeField] private Material lockedRingMaterial;
    [SerializeField] private Material unlockedRingMaterial;
    [SerializeField] private RectTransform emblemRoot;
    [SerializeField] private CanvasGroup emblemCanvasGroup;
    [SerializeField] private ChecklistGlyphGraphic emblemCheckmark;
    [SerializeField] private ChecklistGlyphGraphic impactRing;

    [Header("Mechanical Lock Parts (Rotation & Translation Only)")]
    [SerializeField] private RectTransform gear;
    [SerializeField] private RectTransform jawLeft;
    [SerializeField] private RectTransform jawRight;
    [SerializeField] private RectTransform glyph;
    [SerializeField] private Graphic[] parts = Array.Empty<Graphic>();

    [Header("Sounds")]
    [SerializeField] private SoundOptions releaseSound;
    [SerializeField] private SoundOptions engageSound;

    private bool cached;
    private float diameter = 200f;
    private Vector2 gearRest, jawLeftRest, jawRightRest, glyphRest, emblemRest;
    private float ringRestAngle;
    private float[] partAlphas = Array.Empty<float>();
    private bool[] partIsJaw = Array.Empty<bool>();

    private Material ringCopy;
    private float ringSpinApplied;
    private bool releasedCue;
    private bool engagedCue;

    public bool IsPlaying { get; private set; }
    public float Elapsed { get; private set; }
    public Material RingCopy => ringCopy;
    public event Action Engaged;

    private void Awake()
    {
        CacheRest();
    }

    private void OnDisable()
    {
        ReleaseRingCopy(true);
        IsPlaying = false;
    }

    private void OnDestroy()
    {
        ReleaseRingCopy(false);
    }

    /// <summary>전용 기계식 해금 연출(1.8초)을 재생한다. 호출자 코루틴이 직접 순회한다.</summary>
    public IEnumerator PlayUnlock(string itemDisplayName)
    {
        CacheRest();
        ReleaseRingCopy(false);
        IsPlaying = true;
        gameObject.SetActive(true);

        if (captionText != null) captionText.text = "전술 항목 봉인 해제";
        if (itemTitleText != null) itemTitleText.text = itemDisplayName ?? string.Empty;
        if (statusText != null)
        {
            statusText.text = "기계 봉인 해제 중...";
            statusText.color = TrainingBoardStyle.Gold;
        }

        ResetParts();
        BeginRing();
        releasedCue = false;
        engagedCue = false;
        Elapsed = 0f;

        Evaluate(0f);
        while (Elapsed < Length)
        {
            yield return null;
            if (!IsPlaying) yield break;
            Elapsed = Mathf.Min(Length, Elapsed + Mathf.Min(Time.unscaledDeltaTime, MaxStep));
            Evaluate(Elapsed);
            FireCues(Elapsed);
        }

        IsPlaying = false;
        ReleaseRingCopy(true);
        ringSpinApplied = 0f;
        gameObject.SetActive(false);
    }

    /// <summary>중단 시 재질 사본과 상태를 즉시 정리하고 오버레이를 숨긴다.</summary>
    public void CompleteImmediately()
    {
        CacheRest();
        IsPlaying = false;
        Elapsed = Length;
        ReleaseRingCopy(true);
        ringSpinApplied = 0f;
        ResetParts();
        if (rootCanvasGroup != null) rootCanvasGroup.alpha = 0f;
        gameObject.SetActive(false);
    }

    /// <summary>t초 자세를 정확히 계산해 적용한다(소리·이벤트는 FireCues가 별도로 처리).</summary>
    public void Evaluate(float t)
    {
        CacheRest();
        float d = diameter;

        // 0. 전체 오버레이 페이드 인(0~0.12) / 페이드 아웃(1.48~1.80)
        if (rootCanvasGroup != null)
        {
            float alpha = t < FadeInEnd
                ? OutQuad(Ratio(t, 0f, FadeInEnd))
                : t > FadeOutStart
                    ? 1f - InQuad(Ratio(t, FadeOutStart, Length))
                    : 1f;
            rootCanvasGroup.alpha = alpha;
        }

        // 1. 잠금 톱니: 장전(-15°) → 반 바퀴(+180°) 회전 → 0.55~0.80초 자물쇠와 함께 아래로 낙하 소멸
        float gearAngle = t < WindupEnd
            ? Mathf.Lerp(0f, WindupDegrees, OutQuad(Ratio(t, 0f, WindupEnd)))
            : Mathf.Lerp(WindupDegrees, WindupDegrees + TurnDegrees, InOutCubic(Ratio(t, WindupEnd, TurnEnd)));
        float drop = InQuad(Ratio(t, DropStart, DropEnd));
        Vector2 down = Vector2.down * (DropDistance * d * drop);

        if (gear != null)
        {
            gear.anchoredPosition = gearRest + down;
            gear.localRotation = Quaternion.Euler(0f, 0f, gearAngle);
        }
        if (glyph != null)
            glyph.anchoredPosition = glyphRest + down;

        // 2. 좌우 걸쇠: 장전 중 안쪽으로 물리며 긴장 → 0.40~0.70초 바깥으로 벌어지며 ±14° 기울어 빠짐
        float preload = OutQuad(Ratio(t, 0f, WindupEnd)) * JawPreload * d;
        float open = t < JawStart ? 0f : OutBack(Ratio(t, JawStart, JawEnd));
        float outward = t < JawStart ? -preload : Mathf.LerpUnclamped(-JawPreload * d, JawTravel * d, open);
        float tilt = JawTilt * Mathf.Clamp01(open);

        if (jawLeft != null)
        {
            jawLeft.anchoredPosition = jawLeftRest + new Vector2(-outward, 0f);
            jawLeft.localRotation = Quaternion.Euler(0f, 0f, tilt);
        }
        if (jawRight != null)
        {
            jawRight.anchoredPosition = jawRightRest + new Vector2(outward, 0f);
            jawRight.localRotation = Quaternion.Euler(0f, 0f, -tilt);
        }

        float jawAlpha = 1f - Ratio(t, JawFadeStart, JawFadeEnd);
        float dropAlpha = 1f - drop;
        for (int i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part == null) continue;
            float baseAlpha = i < partAlphas.Length ? partAlphas[i] : 1f;
            bool jaw = i < partIsJaw.Length && partIsJaw[i];
            SetAlpha(part, baseAlpha * (jaw ? jawAlpha : dropAlpha));
        }

        // 3. 외곽 발광 링: 0.60~1.05초 동안 회색 잠금 재질 → 시안 피크(1.55배)로 차오르며 120° 회전 → 1.45초까지 진정
        if (ring != null)
        {
            float extra = RingSpinExtra * OutCubic(Ratio(t, FillStart, EngageTime));
            if (!Mathf.Approximately(extra, ringSpinApplied))
            {
                ring.rectTransform.localRotation = Quaternion.Euler(0f, 0f, ringRestAngle + extra);
                ringSpinApplied = extra;
            }
        }
        if (ringCopy != null && lockedRingMaterial != null && unlockedRingMaterial != null)
        {
            float fromIntensity = Intensity(lockedRingMaterial);
            float toIntensity = Intensity(unlockedRingMaterial);
            float peak = toIntensity * RingPeak;
            Color fromColor = Emission(lockedRingMaterial);
            Color toColor = Emission(unlockedRingMaterial);

            if (t < EngageTime)
            {
                float fill = InQuad(Ratio(t, FillStart, EngageTime));
                ringCopy.SetFloat(IntensityId, Mathf.Lerp(fromIntensity, peak, fill));
                ringCopy.SetColor(EmissionColorId, Color.LerpUnclamped(fromColor, toColor, fill));
            }
            else
            {
                float settle = OutCubic(Ratio(t, EngageTime, SettleEnd));
                ringCopy.SetFloat(IntensityId, Mathf.Lerp(peak, toIntensity, settle));
                ringCopy.SetColor(EmissionColorId, toColor);
            }
            if (t >= SettleEnd) ReleaseRingCopy(true);
        }

        // 4. 중앙 점검표 엠블럼(체크박스): 흐린 채 대기 → 0.80~0.98초 상승·기울임 → 1.05초 제자리 체결(InBack)
        if (emblemRoot != null)
        {
            if (t < LiftStart)
            {
                ApplyEmblem(emblemRest, 0f, LockedEmblemAlpha);
            }
            else if (t < SeatStart)
            {
                float p = OutQuad(Ratio(t, LiftStart, SeatStart));
                ApplyEmblem(emblemRest + Vector2.up * (EmblemLift * d * p), EmblemSeatTilt * p, Mathf.Lerp(LockedEmblemAlpha, 1f, p));
            }
            else if (t < EngageTime)
            {
                float p = InBack(Ratio(t, SeatStart, EngageTime));
                ApplyEmblem(emblemRest + Vector2.up * (EmblemLift * d * (1f - p)), EmblemSeatTilt * (1f - p), 1f);
            }
            else
            {
                ApplyEmblem(emblemRest, 0f, 1f);
            }
        }

        // 5. 체결 순간(1.05초) 승인 체크마크 그리기 + 방사형 충격 링
        if (emblemCheckmark != null)
        {
            bool showCheck = t >= EngageTime;
            if (emblemCheckmark.gameObject.activeSelf != showCheck) emblemCheckmark.gameObject.SetActive(showCheck);
            if (showCheck)
                emblemCheckmark.Progress = OutCubic(Ratio(t, EngageTime, CheckDrawEnd));
        }

        if (impactRing != null)
        {
            bool showRing = t >= EngageTime && t < SettleEnd;
            if (impactRing.gameObject.activeSelf != showRing) impactRing.gameObject.SetActive(showRing);
            if (showRing)
            {
                float p = OutCubic(Ratio(t, EngageTime, SettleEnd));
                impactRing.Progress = p;
                Color c = TrainingBoardStyle.LineBright;
                c.a = (1f - p) * 0.95f;
                impactRing.color = c;
            }
        }
    }

    private void FireCues(float t)
    {
        if (!releasedCue && t >= ReleaseSoundTime)
        {
            releasedCue = true;
            PlaySound(releaseSound);
        }
        if (!engagedCue && t >= EngageTime)
        {
            engagedCue = true;
            PlaySound(engageSound);
            if (statusText != null)
            {
                statusText.text = "잠금 해제 완료  ·  체크하여 활성화 가능";
                statusText.color = TrainingBoardStyle.LineBright;
            }
            try { Engaged?.Invoke(); }
            catch (Exception ex) { Debug.LogException(ex, this); }
        }
    }

    private void PlaySound(SoundOptions sound)
    {
        if (sound == null || sound.clip == null || SoundManager.Instance == null) return;
        SoundManager.Instance.PlaySFX(sound, transform.position);
    }

    private void CacheRest()
    {
        if (cached) return;
        cached = true;
        if (ring != null)
        {
            float size = Mathf.Min(ring.rectTransform.rect.width, ring.rectTransform.rect.height);
            if (size <= 1f) size = Mathf.Min(ring.rectTransform.sizeDelta.x, ring.rectTransform.sizeDelta.y);
            if (size > 1f) diameter = size;
            ringRestAngle = Mathf.DeltaAngle(0f, ring.rectTransform.localEulerAngles.z);
        }
        if (gear != null) gearRest = gear.anchoredPosition;
        if (jawLeft != null) jawLeftRest = jawLeft.anchoredPosition;
        if (jawRight != null) jawRightRest = jawRight.anchoredPosition;
        if (glyph != null) glyphRest = glyph.anchoredPosition;
        if (emblemRoot != null) emblemRest = emblemRoot.anchoredPosition;

        parts ??= Array.Empty<Graphic>();
        partAlphas = new float[parts.Length];
        partIsJaw = new bool[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            partAlphas[i] = parts[i] != null ? parts[i].color.a : 1f;
            partIsJaw[i] = parts[i] != null && (Under(parts[i].transform, jawLeft) || Under(parts[i].transform, jawRight));
        }
    }

    private void ResetParts()
    {
        if (gear != null) { gear.anchoredPosition = gearRest; gear.localRotation = Quaternion.identity; }
        if (jawLeft != null) { jawLeft.anchoredPosition = jawLeftRest; jawLeft.localRotation = Quaternion.identity; }
        if (jawRight != null) { jawRight.anchoredPosition = jawRightRest; jawRight.localRotation = Quaternion.identity; }
        if (glyph != null) { glyph.anchoredPosition = glyphRest; glyph.localRotation = Quaternion.identity; }
        if (ring != null) ring.rectTransform.localRotation = Quaternion.Euler(0f, 0f, ringRestAngle);
        if (emblemRoot != null) ApplyEmblem(emblemRest, 0f, LockedEmblemAlpha);
        if (emblemCheckmark != null) { emblemCheckmark.Progress = 0f; emblemCheckmark.gameObject.SetActive(false); }
        if (impactRing != null) { impactRing.Progress = 0f; impactRing.gameObject.SetActive(false); }

        for (int i = 0; i < parts.Length; i++)
            if (parts[i] != null) SetAlpha(parts[i], i < partAlphas.Length ? partAlphas[i] : 1f);
    }

    private void ApplyEmblem(Vector2 pos, float angle, float alpha)
    {
        if (emblemRoot != null)
        {
            emblemRoot.anchoredPosition = pos;
            emblemRoot.localRotation = Quaternion.Euler(0f, 0f, angle);
        }
        if (emblemCanvasGroup != null) emblemCanvasGroup.alpha = alpha;
    }

    private void BeginRing()
    {
        if (ring == null) return;
        ringSpinApplied = 0f;
        Material source = lockedRingMaterial != null ? lockedRingMaterial : ring.material;
        if (source == null) return;
        ringCopy = new Material(source) { name = source.name + " (ChecklistUnlock)", hideFlags = HideFlags.DontSave };
        ring.material = ringCopy;
    }

    private void ReleaseRingCopy(bool useUnlocked)
    {
        if (ringCopy == null) return;
        if (ring != null && ring.material == ringCopy)
            ring.material = useUnlocked && unlockedRingMaterial != null ? unlockedRingMaterial : lockedRingMaterial;
        var copy = ringCopy;
        ringCopy = null;
        if (Application.isPlaying) Destroy(copy);
        else DestroyImmediate(copy);
    }

    private static float Intensity(Material m) => m != null && m.HasProperty(IntensityId) ? m.GetFloat(IntensityId) : 1f;
    private static Color Emission(Material m) => m != null && m.HasProperty(EmissionColorId) ? m.GetColor(EmissionColorId) : Color.white;

    private static void SetAlpha(Graphic g, float alpha)
    {
        Color c = g.color;
        if (Mathf.Approximately(c.a, alpha)) return;
        c.a = alpha;
        g.color = c;
    }

    private static bool Under(Transform target, Transform root)
    {
        if (root == null) return false;
        for (var cur = target; cur != null; cur = cur.parent)
            if (cur == root) return true;
        return false;
    }

    private static float Ratio(float t, float a, float b) => b <= a ? (t >= b ? 1f : 0f) : Mathf.Clamp01((t - a) / (b - a));
    private static float InQuad(float x) => x * x;
    private static float OutQuad(float x) => 1f - (1f - x) * (1f - x);
    private static float OutCubic(float x) { float k = 1f - x; return 1f - k * k * k; }
    private static float InOutCubic(float x) => x < 0.5f ? 4f * x * x * x : 1f - Mathf.Pow(-2f * x + 2f, 3f) * 0.5f;
    private static float OutBack(float x) { const float c1 = 1.70158f, c3 = c1 + 1f; float k = x - 1f; return 1f + c3 * k * k * k + c1 * k * k; }
    private static float InBack(float x) { const float c1 = 1.70158f, c3 = c1 + 1f; return c3 * x * x * x - c1 * x * x; }
}
