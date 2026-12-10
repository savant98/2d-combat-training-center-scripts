using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 추격 경보 띠(최종훈련 W1, 2026-12-08). 게임플레이(DungeonManager)가 <see cref="IDungeonChaseSource"/>로 내주는 읽기 전용 상태를 매 프레임 읽어 그리기만 한다
/// (AGENTS.md UI 접점 규칙). MainScene을 고치지 않고 DungeonManager가 방 상태 띠와 같은 UI Canvas에 실행 중 만들고(<see cref="Create"/>) Bind로 연결한다.
/// - 자리: 위 가운데(anchor·pivot (0.5,1), (0,−114), 400×40) — 방 상태 띠(0,−6)·'잠금 해제!'(0,−50) 아래, 연구소 서버 경보 띠와 같은 줄(최종훈련에는 서버 경보가 없다).
/// - 문구(정적 글꼴 — 공백은 여백 태그, 가운뎃점은 마침표 대용, '×'는 x, '—'는 가운뎃점으로 대신):
///   Alerting '추적자 활성화'(붉은 판·깜박임, 활성화 알림 시간 동안) · Roaming '추적자 · N구역 밖'(1구역이면 앰버, 그 밖은 어두운 앰버) ·
///   Arriving '추적자 접근!'(붉은 판·글자 깜박임) · Present '추적자'(붉은 판, 실물이 화면 밖이면 화면 가장자리 붉은 화살) ·
///   Breaching '문 파괴까지 2.4초'(붉은 판, 0.1초 단위) · Waiting '추적자 대기 · 안전 구역'(파란 판) · 경직 '추적자 경직'(금색 판).
///   광폭(운반 샘플 1개 이상)이면 끝에 붉은 '광폭화 xN'을 붙인다. 붙잡힌 순간 띠가 한 번 튄다.
/// - 보임: 원본 있음 && 추격 중(Dormant 아님) && <see cref="DungeonHudGate.ShouldShowDungeonUi"/> && 컷씬 아님. 루트 CanvasGroup으로 페이드.
/// - 시간: 실제 시간(Time.unscaledDeltaTime). 글자는 내용이 바뀔 때만 StringBuilder → TMP SetText.
/// - 원본(DungeonManager)이 파괴되면 스스로 파괴한다.
/// </summary>
[DisallowMultipleComponent]
public sealed class DungeonChaseAlert : MonoBehaviour, IDungeonChaseView
{
    public const string FontName = "esamanru Medium SDF";
    public static readonly Vector2 BandPosition = new Vector2(0f, -114f);
    public static readonly Vector2 BandSize = new Vector2(400f, 40f);
    private const float FontSize = 22f;
    private const float FadeTime = .2f;
    private const float OpenTime = .18f;
    private const float PunchTime = .35f;
    /// <summary>화면 밖 화살: 위쪽 HUD 띠 높이·가장자리 거리(기준 해상도 px — 적 위치 마커와 같은 방식).</summary>
    private const float TopInset = 60f;
    private const float EdgePadding = 52f;

    private static readonly Color BerserkColor = new Color32(255, 74, 60, 255);
    private static readonly Color32 HostileText = new Color32(255, 214, 204, 255);
    private static readonly Color32 SafeText = new Color32(214, 240, 255, 255);
    private static readonly Color32 StaggerText = new Color32(255, 236, 178, 255);
    private static readonly Color32 AmberText = new Color32(255, 226, 170, 255);
    private static readonly Color32 ArrowColor = new Color32(255, 90, 60, 255);
    private static readonly Color32 ArrowShade = new Color32(20, 9, 11, 220);

    private enum Kind { None, Activation, Distance, Approach, Present, Breach, Waiting, Stagger }

    private RectTransform root;
    private CanvasGroup group;
    private RectTransform band;
    private CanvasGroup bandGroup;
    private DungeonStatusPlateGraphic plate;
    private TMP_Text label;
    private RectTransform arrow;
    private CanvasGroup arrowGroup;
    private Canvas canvas;

    private IDungeonChaseSource source;
    private UnityEngine.Object sourceObject;
    private bool sourceIsUnity;
    private readonly StringBuilder text = new();
    private Kind shownKind = Kind.None;
    private int shownAway = int.MinValue, shownBerserk = -1, shownTenths = -1;
    private bool dirty = true;
    private float alpha, arrowAlpha, clock, openTimer = OpenTime, punchTimer = PunchTime;

    /// <summary>검증용: 지금 보이는 글자(태그 포함)와 루트 알파.</summary>
    public string Text => label != null ? label.text : string.Empty;
    public float Alpha => alpha;

    /// <summary>
    /// UI Canvas(canvasParent — 없으면 ScreenEffect.OverlayRoot의 부모) 아래에 경보 띠를 만든다. font가 없으면 이름으로 esamanru 글꼴을 찾는다.
    /// Canvas를 찾지 못하면 null(TitleScene처럼 ScreenEffect가 없는 장면).
    /// </summary>
    public static DungeonChaseAlert Create(Transform canvasParent, TMP_FontAsset font)
    {
        if (canvasParent == null)
        {
            var effect = FindFirstObjectByType<ScreenEffect>(FindObjectsInactive.Include);
            if (effect != null && effect.OverlayRoot != null) canvasParent = effect.OverlayRoot.parent;
        }
        if (canvasParent == null) return null;
        var node = new GameObject("DungeonChaseAlert", typeof(RectTransform), typeof(CanvasGroup));
        node.layer = canvasParent.gameObject.layer;
        var rect = (RectTransform)node.transform;
        rect.SetParent(canvasParent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        var alert = node.AddComponent<DungeonChaseAlert>();
        alert.Build(font);
        return alert;
    }

    public void Bind(IDungeonChaseSource chaseSource)
    {
        Unbind();
        source = chaseSource;
        sourceObject = chaseSource as UnityEngine.Object;
        sourceIsUnity = sourceObject is not null;
        if (source == null) return;
        source.Changed += OnChanged;
        source.Caught += OnCaught;
        dirty = true;
    }

    public void Unbind()
    {
        if (source != null)
        {
            source.Changed -= OnChanged;
            source.Caught -= OnCaught;
        }
        source = null;
        sourceObject = null;
        sourceIsUnity = false;
    }

    private void OnDestroy() => Unbind();

    private void OnChanged() => dirty = true;

    private void OnCaught() => punchTimer = 0f;

    private void LateUpdate()
    {
        // 원본(DungeonManager)이 파괴되면 함께 사라진다.
        if (sourceIsUnity && sourceObject == null) { Unbind(); Destroy(gameObject); return; }
        if (group == null) return;
        float dt = Time.unscaledDeltaTime;
        clock += dt;
        var kind = Resolve(out int away, out int tenths, out int berserk);
        bool visible = kind != Kind.None && DungeonHudGate.ShouldShowDungeonUi() && !DungeonCutsceneDirector.AnyPlaying;
        alpha = Mathf.MoveTowards(alpha, visible ? 1f : 0f, dt / FadeTime);
        group.alpha = alpha;
        if (visible)
        {
            if (shownKind == Kind.None || (kind == Kind.Activation && shownKind != Kind.Activation)) openTimer = 0f;
            if (dirty || kind != shownKind || away != shownAway || berserk != shownBerserk || tenths != shownTenths) Compose(kind, away, tenths, berserk);
        }
        else if (alpha <= 0f) shownKind = Kind.None;
        Animate(dt);
        UpdateArrow(visible && (kind == Kind.Present || kind == Kind.Stagger), dt);
    }

    // 원본 상태 → 보일 문구 종류.
    private Kind Resolve(out int away, out int tenths, out int berserk)
    {
        away = -1;
        tenths = -1;
        berserk = 0;
        if (source == null || !source.HasChase) return Kind.None;
        berserk = Mathf.Max(0, source.BerserkLevel);
        switch (source.State)
        {
            case DungeonChaseState.Alerting: return Kind.Activation;
            case DungeonChaseState.Roaming: away = source.RoomsAway; return Kind.Distance;
            case DungeonChaseState.Arriving: return Kind.Approach;
            case DungeonChaseState.Present: return source.PursuerStaggered ? Kind.Stagger : Kind.Present;
            case DungeonChaseState.Breaching:
                tenths = Mathf.Max(0, Mathf.CeilToInt(source.PhaseRemaining * 10f - .0001f));
                return Kind.Breach;
            case DungeonChaseState.Waiting: return Kind.Waiting;
            default: return Kind.None;
        }
    }

    private void Compose(Kind kind, int away, int tenths, int berserk)
    {
        dirty = false;
        shownKind = kind;
        shownAway = away;
        shownTenths = tenths;
        shownBerserk = berserk;
        text.Clear();
        DungeonStatusPlateGraphic.Tone tone;
        Color32 color;
        switch (kind)
        {
            case Kind.Activation:
                text.AppendStatic("추적자 활성화");
                tone = DungeonStatusPlateGraphic.Tone.Hostile; color = HostileText;
                break;
            case Kind.Distance:
                text.AppendStatic("추적자");
                if (away > 0) text.AppendSeparator().AppendNumber(away).AppendStatic("구역 밖");
                tone = away <= 1 ? DungeonStatusPlateGraphic.Tone.Exit : DungeonStatusPlateGraphic.Tone.Patrol; color = AmberText;
                break;
            case Kind.Approach:
                text.AppendStatic("추적자 접근!");
                tone = DungeonStatusPlateGraphic.Tone.Hostile; color = HostileText;
                break;
            case Kind.Breach:
                text.AppendStatic("문 파괴까지 ").AppendNumber(tenths / 10).Append('.').Append((char)('0' + tenths % 10)).AppendStatic("초");
                tone = DungeonStatusPlateGraphic.Tone.Hostile; color = HostileText;
                break;
            case Kind.Waiting:
                text.AppendStatic("추적자 대기").AppendSeparator().AppendStatic("안전 구역");
                tone = DungeonStatusPlateGraphic.Tone.Clear; color = SafeText;
                break;
            case Kind.Stagger:
                text.AppendStatic("추적자 경직");
                tone = DungeonStatusPlateGraphic.Tone.Sector; color = StaggerText;
                break;
            default:
                text.AppendStatic("추적자");
                tone = DungeonStatusPlateGraphic.Tone.Hostile; color = HostileText;
                break;
        }
        if (berserk > 0 && kind != Kind.Activation)
            text.AppendSeparator().AppendColorTag(BerserkColor).AppendStatic("광폭화 x").AppendNumber(berserk).Append("</color>");
        plate.CurrentTone = tone;
        label.color = color;
        label.SetText(text);
    }

    // 열림(가로 OutBack)·붙잡힘 튐·깜박임(실제 시간).
    private void Animate(float dt)
    {
        openTimer = Mathf.Min(OpenTime, openTimer + dt);
        punchTimer = Mathf.Min(PunchTime, punchTimer + dt);
        float open = OutBack(openTimer / OpenTime);
        float punch = 1f + .14f * (1f - punchTimer / PunchTime);
        band.localScale = new Vector3(open * punch, punch, 1f);
        float bandAlpha = 1f, labelAlpha = 1f;
        switch (shownKind)
        {
            case Kind.Activation: bandAlpha = Mathf.Repeat(clock * 4f, 1f) < .5f ? 1f : .6f; break;
            case Kind.Approach: labelAlpha = .45f + .55f * (.5f + .5f * Mathf.Cos(clock * Mathf.PI * 2f * 2.2f)); break;
            case Kind.Breach: labelAlpha = .7f + .3f * (.5f + .5f * Mathf.Cos(clock * Mathf.PI * 2f * 1.25f)); break;
        }
        bandGroup.alpha = bandAlpha;
        label.alpha = labelAlpha;
    }

    // 실물이 화면 밖이면 가장자리 붉은 이중 화살(자리 계산은 적 위치 마커와 같은 DungeonEnemyMarkers.ComputePlacement).
    private void UpdateArrow(bool want, float dt)
    {
        bool show = false;
        if (want && source != null && source.TryGetPursuerPoint(out var world))
        {
            var cam = Camera.main;
            var rootCanvas = ResolveCanvas();
            if (cam != null && rootCanvas != null)
            {
                Vector3 projected = cam.WorldToScreenPoint(world);
                float scale = rootCanvas.scaleFactor;
                if (DungeonEnemyMarkers.ComputePlacement(cam.pixelRect, Screen.safeArea, TopInset * scale, projected, projected, EdgePadding * scale, out var point, out var angle))
                {
                    Camera uiCamera = rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : rootCanvas.worldCamera;
                    var dir = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
                    float bob = (Mathf.Sin(clock * 6f) * .5f + .5f) * 6f * scale;
                    if (RectTransformUtility.ScreenPointToLocalPointInRectangle(root, point - dir * bob, uiCamera, out var local))
                    {
                        arrow.localPosition = new Vector3(local.x, local.y, 0f);
                        arrow.localRotation = Quaternion.Euler(0f, 0f, angle);
                        show = true;
                    }
                }
            }
        }
        arrowAlpha = Mathf.MoveTowards(arrowAlpha, show ? 1f : 0f, dt / FadeTime);
        arrowGroup.alpha = arrowAlpha;
    }

    private Canvas ResolveCanvas()
    {
        if (canvas == null) canvas = GetComponentInParent<Canvas>();
        return canvas != null ? canvas.rootCanvas : null;
    }

    private static float OutBack(float t)
    {
        t = Mathf.Clamp01(t);
        const float c1 = 1.70158f, c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    // ── 부품 만들기(실행 중 한 번) ──
    private void Build(TMP_FontAsset font)
    {
        root = (RectTransform)transform;
        group = GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;

        band = NewRect("Band", root);
        band.anchorMin = band.anchorMax = band.pivot = new Vector2(.5f, 1f);
        band.anchoredPosition = BandPosition;
        band.sizeDelta = BandSize;
        bandGroup = band.gameObject.AddComponent<CanvasGroup>();
        bandGroup.interactable = false;
        bandGroup.blocksRaycasts = false;
        plate = band.gameObject.AddComponent<DungeonStatusPlateGraphic>();
        plate.raycastTarget = false;
        plate.CurrentTone = DungeonStatusPlateGraphic.Tone.Hostile;

        var labelRect = NewRect("Label", band);
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(14f, 2f);
        labelRect.offsetMax = new Vector2(-14f, -2f);
        var tmp = labelRect.gameObject.AddComponent<TextMeshProUGUI>();
        var resolved = font != null ? font : FindFont();
        if (resolved != null) tmp.font = resolved;
        else Debug.LogWarning($"[DungeonChaseAlert] 글꼴 '{FontName}'을 찾지 못해 기본 TMP 글꼴로 표시합니다(한글이 보이지 않을 수 있음).", this);
        tmp.fontSize = FontSize;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.richText = true;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.raycastTarget = false;
        tmp.color = HostileText;
        label = tmp;

        arrow = NewRect("Arrow", root);
        arrow.anchorMin = arrow.anchorMax = arrow.pivot = new Vector2(.5f, .5f);
        arrow.sizeDelta = new Vector2(44f, 44f);
        arrowGroup = arrow.gameObject.AddComponent<CanvasGroup>();
        arrowGroup.alpha = 0f;
        arrowGroup.interactable = false;
        arrowGroup.blocksRaycasts = false;
        // +x를 가리키는 이중 갈매기(뒤 갈매기는 작고 흐리게). 어두운 테두리 막대 위에 붉은 막대.
        Chevron(arrow, new Vector2(4f, 0f), 1f, 1f);
        Chevron(arrow, new Vector2(-9f, 0f), .72f, .6f);
    }

    private static void Chevron(RectTransform parent, Vector2 tip, float size, float strength)
    {
        float length = 17f * size, thick = 6f * size;
        float off = length * .5f * .7071f;
        Bar(parent, tip + new Vector2(-off, off), -45f, length + 3f, thick + 3f, ArrowShade, strength);
        Bar(parent, tip + new Vector2(-off, -off), 45f, length + 3f, thick + 3f, ArrowShade, strength);
        Bar(parent, tip + new Vector2(-off, off), -45f, length, thick, ArrowColor, strength);
        Bar(parent, tip + new Vector2(-off, -off), 45f, length, thick, ArrowColor, strength);
    }

    private static void Bar(RectTransform parent, Vector2 center, float angle, float length, float thick, Color32 color, float strength)
    {
        var rect = NewRect("Bar", parent);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = center;
        rect.sizeDelta = new Vector2(length, thick);
        rect.localRotation = Quaternion.Euler(0f, 0f, angle);
        var image = rect.gameObject.AddComponent<Image>();
        Color c = color;
        c.a *= strength;
        image.color = c;
        image.raycastTarget = false;
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        var node = new GameObject(name, typeof(RectTransform));
        node.layer = parent.gameObject.layer;
        var rect = (RectTransform)node.transform;
        rect.SetParent(parent, false);
        return rect;
    }

    // esamanru 정적 글꼴(던전 HUD 공용 — Resources 밖 에셋이라 로드된 것 중 이름으로 찾는다).
    private static TMP_FontAsset FindFont()
    {
        foreach (var asset in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            if (asset != null && asset.name == FontName) return asset;
        return null;
    }
}
