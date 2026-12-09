using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// Pioneer 결투장 오른쪽 승강기 홀 끝의 SECTOR 02 봉쇄 통로(2026-12-08 사용자 요청: "관리자 권한 카드키가 있어야 이벤트가 활성화 되면서 문이 열리게").
/// - 통로 왼쪽 기둥의 카드 리더(FacilityInteractPoint)가 상호작용을 받는다.
///   · 카드키 있음: 카드 삽입 → 리더 표시등이 붉은빛에서 흰빛으로 → 잠금 볼트 → 에너지 차단막이 위에서부터 깜박이며 꺼짐 → 막는 충돌체 해제.
///     시작하자마자 OldLobbyFlags.Sector02Opened를 저장한다(도중에 끊겨도 다음 방문에는 열린 채로 선다).
///   · 카드키 없음: 붉은 점멸·짧은 버저·'관리자 권한 카드키 필요' 안내. 문은 그대로.
/// - 이미 연 세이브면 처음부터 열린 모습(차단막 없음·충돌체 꺼짐·OPEN 표지)으로 선다.
/// - 차단막·표시등은 에너지 면이라 투명도·발광만 바꾼다(기계 몸체는 움직이지 않는다).
/// 생성: tools/Unity/CombatSecretRemakeSetup.cs의 BuildNextWingPreview(UpdateSector02DoorOnly).
/// </summary>
[DisallowMultipleComponent]
public sealed class Sector02Door : MonoBehaviour, IFacilityInteractTarget
{
    [Header("구성")]
    [SerializeField, Tooltip("통로를 막는 Platform 층 충돌체")] private Collider2D blockCollider;
    [SerializeField, Tooltip("꺼지는 에너지 차단막(채움·리브·가로 막대)")] private Renderer[] barrierRenderers;
    [SerializeField, Tooltip("리더 표시등(잠김 = 붉은빛, 허가 = 흰빛)")] private Renderer[] readerLamps;
    [SerializeField, Tooltip("문틀의 경고선(열리면 흰빛으로 바뀐다)")] private Renderer[] frameAccents;
    [SerializeField] private TMP_Text sign;
    [SerializeField, Tooltip("거부 안내 글씨(평소에는 숨김)")] private TMP_Text notice;
    [SerializeField] private FacilityInteractPoint reader;
    [SerializeField, Tooltip("통로 끝에서 구 로비로 넘어가는 입구(열리기 전에는 꺼 둔다)")] private OldLobbyPassage passage;

    [Header("글씨")]
    [SerializeField] private string lockedText = "SECTOR 02  |  LOCKED";
    [SerializeField] private string grantedText = "SECTOR 02  |  ACCESS GRANTED";
    [SerializeField] private string openText = "SECTOR 02  |  OPEN";
    [SerializeField] private string deniedNotice = "관리자 권한 카드키가 필요합니다";
    [SerializeField, ColorUsage(true, true)] private Color lockedColor = new Color(1f, .82f, .36f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color openColor = new Color(.9f, .97f, 1f, 1f);

    [Header("빛")]
    [SerializeField, ColorUsage(true, true)] private Color lampLocked = new Color(3.2f, .18f, .16f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color lampGranted = new Color(2.6f, 2.75f, 2.9f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color accentOpen = new Color(2.2f, 2.35f, 2.5f, 1f);

    [Header("연출")]
    [SerializeField, Min(.2f)] private float barrierFadeTime = 1.4f;
    [SerializeField] private SoundOptions acceptSound;
    [SerializeField] private SoundOptions denySound;
    [SerializeField] private SoundOptions boltSound;
    [SerializeField] private SoundOptions barrierOffSound;
    [SerializeField] private FeedbackDataSO boltFeedback;
    [SerializeField] private FeedbackDataSO denyFeedback;

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private MaterialPropertyBlock block;
    private Coroutine routine, denyRoutine;
    private bool ownsBlock;

    public bool IsOpen { get; private set; }
    public bool IsOpening => routine != null;
    /// <summary>카드키 없이 리더를 쓴 횟수(검사용).</summary>
    public int Denials { get; private set; }
    public Collider2D BlockCollider => blockCollider;
    public FacilityInteractPoint Reader => reader;
    public OldLobbyPassage Passage => passage;

    private void OnEnable()
    {
        block ??= new MaterialPropertyBlock();
        ApplyState(OldLobbyFlags.Sector02IsOpen);
        SetNotice(0f);
    }

    private void OnDisable()
    {
        if (routine != null) { StopCoroutine(routine); routine = null; }
        if (denyRoutine != null) { StopCoroutine(denyRoutine); denyRoutine = null; }
        ReleaseBlock();
        // 여는 도중에 꺼졌으면(방 전환) 저장된 기록대로 확정한다.
        ApplyState(OldLobbyFlags.Sector02IsOpen);
    }

    public bool ShowFacilityHint(PlayerController player, FacilityInteractPoint point) =>
        !IsOpen && routine == null && player != null && player.Health != null && !player.Health.IsDead
        && (RoomTransitionManager.Instance == null || !RoomTransitionManager.Instance.IsTransitioning);

    public void FacilityInteract(PlayerController player, FacilityInteractPoint point)
    {
        if (!ShowFacilityHint(player, point)) { point.Reject(); return; }
        if (!OldLobbyFlags.HasAdminKeycard) { Deny(); return; }
        point.HideHint();
        routine = StartCoroutine(OpenRoutine());
    }

    /// <summary>열린 상태를 즉시 적용한다(재방문·검사용). 기록은 바꾸지 않는다.</summary>
    public void ApplyState(bool open)
    {
        IsOpen = open;
        if (blockCollider != null) blockCollider.enabled = !open;
        SetBarrier(open ? 0f : 1f);
        SetLamps(open ? lampGranted : lampLocked);
        SetAccents(open ? 1f : 0f);
        if (sign != null)
        {
            sign.text = open ? openText : lockedText;
            sign.color = open ? openColor : lockedColor;
        }
        if (passage != null) passage.enabled = open;
        RaycastMotor2D.InvalidateAttackQuerySync();
    }

    private IEnumerator OpenRoutine()
    {
        // 시작하자마자 기록한다: 도중에 방을 떠나거나 게임을 꺼도 다음에는 열린 채로 선다.
        if (DataManager.Instance != null) DataManager.Instance.CompleteEvent(OldLobbyFlags.Sector02Opened);
        AcquireBlock();
        try
        {
            var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
            if (player != null) player.Velocity = new Vector2(0f, player.Velocity.y);
            Vector3 readerAt = reader != null ? reader.transform.position : transform.position;

            // 1. 카드 삽입: 리더가 짧게 세 번 깜박이고 흰빛으로 바뀐다.
            FacilityFeedback.Play(acceptSound, readerAt);
            for (int i = 0; i < 3; i++)
            {
                SetLamps(lampGranted);
                yield return Wait(.09f);
                SetLamps(lampLocked * .35f);
                yield return Wait(.07f);
            }
            SetLamps(lampGranted);
            if (sign != null) { sign.text = grantedText; sign.color = openColor; }
            yield return Wait(.35f);

            // 2. 잠금 볼트: 소리와 짧은 흔들림.
            FacilityFeedback.Play(boltSound, transform.position + Vector3.up * 3f);
            if (boltFeedback != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(boltFeedback, transform.position + Vector3.up * 3f);
            yield return Wait(.3f);

            // 3. 에너지 차단막이 깜박이며 꺼진다. 절반쯤에서 통로를 연다.
            FacilityFeedback.Play(barrierOffSound, transform.position + Vector3.up * 3f);
            bool released = false;
            for (float t = 0f; t < barrierFadeTime; t += Time.deltaTime)
            {
                float p = t / barrierFadeTime;
                // 깜박임: 끝으로 갈수록 빠르고 약해진다.
                float flicker = Mathf.Lerp(1f, .15f, p) * (.55f + .45f * Mathf.Sign(Mathf.Sin(t * Mathf.Lerp(18f, 46f, p))));
                SetBarrier(Mathf.Clamp01((1f - p * p) * flicker));
                SetAccents(Mathf.SmoothStep(0f, 1f, p));
                if (!released && p >= .5f)
                {
                    released = true;
                    if (blockCollider != null) blockCollider.enabled = false;
                    RaycastMotor2D.InvalidateAttackQuerySync();
                }
                yield return null;
            }
            ApplyState(true);
        }
        finally
        {
            routine = null;
            ReleaseBlock();
        }
    }

    private void Deny()
    {
        Denials++;
        Vector3 at = reader != null ? reader.transform.position : transform.position;
        FacilityFeedback.Play(denySound, at);
        if (denyFeedback != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(denyFeedback, at);
        if (denyRoutine != null) StopCoroutine(denyRoutine);
        denyRoutine = StartCoroutine(DenyRoutine());
    }

    private IEnumerator DenyRoutine()
    {
        if (notice != null) notice.text = deniedNotice;
        for (int i = 0; i < 3; i++)
        {
            SetLamps(lampLocked * 1.8f);
            SetNotice(1f);
            yield return Wait(.12f);
            SetLamps(lampLocked * .25f);
            yield return Wait(.1f);
        }
        SetLamps(lampLocked);
        yield return Wait(1.6f);
        for (float t = 0f; t < .4f; t += Time.deltaTime) { SetNotice(1f - t / .4f); yield return null; }
        SetNotice(0f);
        denyRoutine = null;
    }

    private static IEnumerator Wait(float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
    }

    private void SetBarrier(float alpha)
    {
        if (barrierRenderers == null) return;
        foreach (var r in barrierRenderers)
        {
            if (r == null) continue;
            r.enabled = alpha > .001f;
            if (!r.enabled) continue;
            Tint(r, BaseColor(r), alpha);
        }
    }

    private void SetLamps(Color color)
    {
        if (readerLamps == null) return;
        foreach (var r in readerLamps) if (r != null) Tint(r, color, 1f);
    }

    private void SetAccents(float open)
    {
        if (frameAccents == null) return;
        foreach (var r in frameAccents)
        {
            if (r == null) continue;
            if (open <= 0f) { r.SetPropertyBlock(null); continue; }
            Tint(r, Color.Lerp(BaseColor(r), accentOpen, open), 1f);
        }
    }

    private void SetNotice(float alpha)
    {
        if (notice == null) return;
        var c = notice.color;
        c.a = alpha;
        notice.color = c;
        notice.enabled = alpha > .001f;
    }

    private static Color BaseColor(Renderer r)
    {
        var m = r.sharedMaterial;
        if (m == null) return Color.white;
        if (m.HasProperty(ColorId)) return m.GetColor(ColorId);
        if (m.HasProperty(BaseColorId)) return m.GetColor(BaseColorId);
        return Color.white;
    }

    private void Tint(Renderer r, Color color, float alpha)
    {
        block ??= new MaterialPropertyBlock();
        r.GetPropertyBlock(block);
        color.a *= alpha;
        var m = r.sharedMaterial;
        if (m != null && m.HasProperty(BaseColorId)) block.SetColor(BaseColorId, color);
        block.SetColor(ColorId, color);
        r.SetPropertyBlock(block);
    }

    private void AcquireBlock()
    {
        if (ownsBlock || UIManager.Instance == null) return;
        UIManager.Instance.PushGameplayBlock();
        ownsBlock = true;
    }

    private void ReleaseBlock()
    {
        if (!ownsBlock) return;
        ownsBlock = false;
        if (UIManager.Instance != null) UIManager.Instance.PopGameplayBlock();
    }
}
