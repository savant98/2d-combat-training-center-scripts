using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 추격전 화면 정보: 층 이름, 짧은 안내와 경고 문구, 걸린 시간·잡힌 횟수, 보스가 다가오는 쪽의 붉은 빛, 잡혔을 때의 문구.
/// 규칙(DestroyerChaseSimulation)과 진행 담당(DestroyerChaseDirector)의 상태를 읽어 그리기만 한다. MainScene을 고치지 않고 UI Canvas 아래에 실행 중 만든다.
/// 글꼴이 정적이라 공백·가운뎃점은 DungeonUiText의 태그로 바꿔 넣는다.
/// </summary>
[DisallowMultipleComponent]
public sealed class DestroyerChaseHud : MonoBehaviour
{
    private const float ZoneTime = 2.6f, HintTime = 3.4f, MessageTime = 1.8f;
    private static readonly Color32 HintColor = new(255, 217, 176, 255), SubColor = new(223, 231, 242, 255), CaughtColor = new(255, 106, 85, 255);

    private static Texture2D edgeTexture, glowTexture;

    private CanvasGroup group;
    private RectTransform root, threatRect;
    private RawImage edge, threat, flash;
    private TMP_Text zoneIndex, zoneName, message, hint, clock, caught, caughtNote;
    private CanvasGroup zoneGroup, hintGroup, messageGroup, caughtGroup;
    private RectTransform hintPlate;

    private DestroyerChaseSimulation sim;
    private int zone = -1, shownTenths = -1, shownCatches = -1;
    private float zoneTime = ZoneTime, messageTime = MessageTime, messageLife = MessageTime, hintTime = HintTime, red, danger, flashAmount, alpha;
    private bool showCaught;
    private float caughtTime, caughtAlpha;
    private readonly StringBuilder text = new();

    public bool Visible { get; set; }
    /// <summary>검증용: 지금 보이는 큰 문구.</summary>
    public string Message => message != null ? message.text : string.Empty;

    public static DestroyerChaseHud Create()
    {
        var effect = FindFirstObjectByType<ScreenEffect>(FindObjectsInactive.Include);
        Transform cover = effect != null ? effect.OverlayRoot : null;
        Transform parent = cover != null ? cover.parent : null;
        if (parent == null) return null;
        var node = new GameObject("DestroyerChaseHud", typeof(RectTransform), typeof(CanvasGroup)) { layer = parent.gameObject.layer };
        var rect = (RectTransform)node.transform;
        rect.SetParent(parent, false);
        // 암전·로딩 표시보다 아래에 둔다.
        rect.SetAsFirstSibling();
        Stretch(rect);
        var hud = node.AddComponent<DestroyerChaseHud>();
        hud.Build();
        // 잡힌 까닭과 되돌아갈 곳은 어두워진 뒤에도 읽을 수 있게 암전 위에 둔다.
        hud.caughtGroup.transform.SetParent(parent, false);
        hud.caughtGroup.transform.SetSiblingIndex(cover.GetSiblingIndex() + 1);
        return hud;
    }

    public void Bind(DestroyerChaseSimulation simulation) => sim = simulation;

    // ------------------------------------------------------------------ 만들기

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private void Build()
    {
        root = (RectTransform)transform;
        group = GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = group.blocksRaycasts = false;
        TMP_FontAsset font = null;
        foreach (var asset in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            if (asset != null && asset.name == DungeonChaseAlert.FontName) font = asset;

        edge = Picture("Danger Edge", root, EdgeTexture());
        Stretch(edge.rectTransform);
        threat = Picture("Threat Glow", root, GlowTexture());
        threatRect = threat.rectTransform;
        threatRect.anchorMin = threatRect.anchorMax = Vector2.zero;
        flash = Picture("Flash", root, Texture2D.whiteTexture);
        Stretch(flash.rectTransform);

        zoneGroup = Group("Zone", new Vector2(0.5f, 1f), new Vector2(0f, -190f), out RectTransform zoneRoot);
        zoneIndex = Label("Index", zoneRoot, font, 26f, new Vector2(0f, 34f), SubColor);
        zoneName = Label("Name", zoneRoot, font, 48f, new Vector2(0f, -18f), Color.white);
        messageGroup = Group("Message", new Vector2(0.5f, 1f), new Vector2(0f, -330f), out RectTransform messageRoot);
        message = Label("Text", messageRoot, font, 50f, Vector2.zero, Color.white);
        hintGroup = Group("Hint", new Vector2(0.5f, 1f), new Vector2(0f, -400f), out RectTransform hintRoot);
        var plate = Picture("Plate", hintRoot, Texture2D.whiteTexture);
        plate.color = new Color(0.02f, 0.03f, 0.05f, 0.66f);
        hintPlate = plate.rectTransform;
        hint = Label("Text", hintRoot, font, 28f, Vector2.zero, HintColor);
        clock = Label("Clock", root, font, 30f, Vector2.zero, Color.white);
        Corner(clock, new Vector2(-36f, -40f));
        caught = Label("Caught", null, font, 62f, new Vector2(0f, 20f), CaughtColor);
        caughtGroup = Group("DestroyerChaseCaught", new Vector2(0.5f, 0.5f), Vector2.zero, out RectTransform caughtRoot);
        caughtGroup.interactable = caughtGroup.blocksRaycasts = false;
        caught.rectTransform.SetParent(caughtRoot, false);
        caughtNote = Label("Note", caughtRoot, font, 27f, new Vector2(0f, -40f), SubColor);
        zoneGroup.alpha = messageGroup.alpha = hintGroup.alpha = caughtGroup.alpha = 0f;
    }

    private void OnDestroy()
    {
        if (caughtGroup != null) Destroy(caughtGroup.gameObject);
    }

    private static void Corner(TMP_Text label, Vector2 position)
    {
        RectTransform rect = label.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
        rect.anchoredPosition = position;
        label.alignment = TextAlignmentOptions.TopRight;
    }

    private CanvasGroup Group(string name, Vector2 anchor, Vector2 position, out RectTransform rect)
    {
        var node = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup)) { layer = gameObject.layer };
        rect = (RectTransform)node.transform;
        rect.SetParent(root, false);
        rect.anchorMin = rect.anchorMax = anchor;
        rect.sizeDelta = Vector2.zero;
        rect.anchoredPosition = position;
        return node.GetComponent<CanvasGroup>();
    }

    private RawImage Picture(string name, Transform parent, Texture texture)
    {
        var node = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer)) { layer = gameObject.layer };
        node.transform.SetParent(parent, false);
        var image = node.AddComponent<RawImage>();
        image.texture = texture;
        image.raycastTarget = false;
        image.color = Color.clear;
        return image;
    }

    private TMP_Text Label(string name, Transform parent, TMP_FontAsset font, float size, Vector2 position, Color color)
    {
        var node = new GameObject(name, typeof(RectTransform)) { layer = gameObject.layer };
        node.transform.SetParent(parent != null ? parent : root, false);
        var label = node.AddComponent<TextMeshProUGUI>();
        if (font != null) label.font = font;
        label.fontSize = size;
        label.color = color;
        label.alignment = TextAlignmentOptions.Center;
        label.richText = true;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Overflow;
        label.raycastTarget = false;
        label.rectTransform.sizeDelta = new Vector2(900f, size * 1.5f);
        label.rectTransform.anchoredPosition = position;
        return label;
    }

    // 가장자리로 갈수록 짙은 판과, 가운데가 밝은 둥근 빛. 한 번 만들어 계속 쓴다.
    private static Texture2D EdgeTexture() => edgeTexture != null ? edgeTexture : edgeTexture = Radial("ChaseHudEdge", (x, y) => Mathf.InverseLerp(0.82f, 1.9f, Mathf.Sqrt(x * x * 3.16f + y * y)));
    private static Texture2D GlowTexture() => glowTexture != null ? glowTexture : glowTexture = Radial("ChaseHudGlow", (x, y) => Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y)));

    private static Texture2D Radial(string name, System.Func<float, float, float> alphaAt)
    {
        const int size = 96;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        var pixels = new Color32[size * size];
        for (int j = 0; j < size; j++)
            for (int i = 0; i < size; i++)
                pixels[j * size + i] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01(alphaAt((i + 0.5f) / size * 2f - 1f, (j + 0.5f) / size * 2f - 1f))));
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    // ------------------------------------------------------------------ 문구

    /// <summary>글꼴에 없는 공백·줄표·가운뎃점·따옴표를 바꿔 넣는다.</summary>
    private static string Write(string source) =>
        DungeonUiText.Static(source.Replace("—", DungeonUiText.MidDot).Replace("·", DungeonUiText.MidDot).Replace("’", string.Empty).Replace("‘", string.Empty));

    public void Clear()
    {
        zone = -1;
        zoneTime = ZoneTime;
        messageTime = messageLife;
        hintTime = HintTime;
        red = danger = flashAmount = 0f;
        showCaught = false;
        caughtAlpha = caughtGroup.alpha = 0f;
        shownTenths = shownCatches = -1;
    }

    public void Say(string words, float life = MessageTime)
    {
        message.SetText(Write(words));
        messageTime = 0f;
        messageLife = life;
    }

    private void Hint(string words)
    {
        hint.SetText(Write(words));
        hintPlate.sizeDelta = new Vector2(hint.GetPreferredValues().x + 52f, 46f);
        hintTime = 0f;
    }

    public void PlayerHurt() => red = Mathf.Max(red, 0.9f);

    public void ShowCaught(ChaseHitCause cause, string from)
    {
        showCaught = true;
        caughtTime = 0f;
        red = 1f;
        caught.SetText(Write(cause switch
        {
            ChaseHitCause.Bite => "잡혔다",
            ChaseHitCause.Body => "몸통에 치였다",
            ChaseHitCause.Beam => "레이저에 맞았다",
            ChaseHitCause.Saw => "톱날에 갈렸다",
            ChaseHitCause.Rock => "바위에 깔렸다",
            _ => "떨어졌다",
        }));
        caughtNote.SetText(Write(from + "부터 다시"));
    }

    public void HideCaught() => showCaught = false;

    public void Handle(in ChaseCue cue)
    {
        switch (cue.kind)
        {
            case ChaseCueKind.Roar: red = Mathf.Max(red, 0.35f); break;
            case ChaseCueKind.Released: Say("도망쳐!", 1.4f); break;
            case ChaseCueKind.Bite: red = Mathf.Max(red, 0.45f); break;
            case ChaseCueKind.Breach:
            case ChaseCueKind.Ram: flashAmount = Mathf.Max(flashAmount, 0.05f); break;
            case ChaseCueKind.BeamFired: flashAmount = Mathf.Max(flashAmount, 0.10f); break;
            case ChaseCueKind.PlugOpened:
                flashAmount = 0.10f;
                Say("길이 열렸다!", 1.3f);
                break;
            case ChaseCueKind.SequenceStarted:
                string note = sim.SequenceData(cue.index).hint;
                if (!string.IsNullOrEmpty(note)) Hint(note);
                break;
            case ChaseCueKind.Message:
                if (string.IsNullOrEmpty(cue.text)) hintTime = HintTime;
                else
                {
                    Say(cue.text);
                    if (hintTime > 0.5f) hintTime = HintTime;
                }
                break;
            case ChaseCueKind.IncidentWarned:
                if (sim.Course.incidents[cue.index].kind == ChaseIncidentKind.Fall) Say("앞이 막힌다 — 아래로!", 2f);
                break;
            case ChaseCueKind.IncidentDone:
                if (sim.Course.incidents[cue.index].kind == ChaseIncidentKind.Door) hintTime = HintTime;
                break;
        }
    }

    // ------------------------------------------------------------------ 매 프레임

    private static float Window(float time, float life, float fadeIn, float fadeOut) => Mathf.Clamp01(Mathf.Min(time / fadeIn, (life - time) / fadeOut));

    /// <summary>camera는 보스가 화면 밖 어느 쪽에 있는지 알아낼 때 쓴다. mouth는 보스 입 끝(월드).</summary>
    public void Present(float dt, Camera camera, Vector3 mouth, float seconds, int catches)
    {
        alpha = Mathf.MoveTowards(alpha, Visible && DungeonHudGate.ShouldShowDungeonUi() ? 1f : 0f, Time.unscaledDeltaTime / 0.2f);
        group.alpha = alpha;
        if (alpha <= 0f || sim == null)
        {
            caughtGroup.alpha = 0f;
            return;
        }

        int now = sim.Track.SegmentAt(sim.Progress).zone;
        if (now != zone && sim.Phase != ChasePhase.Intro)
        {
            zone = now;
            zoneTime = 0f;
            zoneIndex.SetText(Write($"{zone + 1}층"));
            zoneName.SetText(Write(sim.Course.zones[zone].displayName));
            zoneName.color = DestroyerChasePalette.Theme(sim.Course.zones[zone].id).label;
        }
        zoneTime += dt;
        messageTime += dt;
        hintTime += dt;
        zoneGroup.alpha = Window(zoneTime, ZoneTime, 0.25f, 0.5f);
        messageGroup.alpha = Window(messageTime, messageLife, 0.08f, 0.35f);
        messageGroup.transform.localScale = Vector3.one * (1f + 0.10f * (1f - Mathf.SmoothStep(0f, 1f, messageTime / 0.14f)));
        hintGroup.alpha = Window(hintTime, HintTime, 0.15f, 0.4f);
        caughtTime += dt;
        caughtAlpha = Mathf.MoveTowards(caughtAlpha, showCaught ? Mathf.SmoothStep(0f, 1f, caughtTime / 0.3f) : 0f, Time.unscaledDeltaTime * 6f);
        caughtGroup.alpha = caughtAlpha * alpha;

        ShowThreat(dt, camera, mouth);
        flashAmount *= Mathf.Exp(-dt * 7f);
        flash.color = new Color(1f, 0.89f, 0.75f, Mathf.Min(0.16f, flashAmount));

        int tenths = Mathf.FloorToInt(seconds * 10f);
        if (tenths == shownTenths && catches == shownCatches) return;
        shownTenths = tenths;
        shownCatches = catches;
        text.Clear().Append(tenths / 600).Append(':').Append(tenths / 10 % 60 / 10).Append(tenths / 10 % 10).Append('.').Append(tenths % 10);
        if (catches > 0) text.AppendSeparator().AppendStatic("잡힘 ").Append(catches);
        clock.SetText(text);
    }

    // 보스가 화면 밖에 있으면 그쪽 가장자리가 붉게 밝아지고, 아주 가까우면 화면 둘레가 붉어진다.
    private void ShowThreat(float dt, Camera camera, Vector3 mouth)
    {
        bool chasing = sim.Phase == ChasePhase.Run && !sim.Boss.hidden;
        float close = chasing ? Mathf.Clamp01(1f - ((float)sim.MouthDistance - 1.5f) / 4f) : 0f;
        danger = Mathf.Lerp(danger, close, 1f - Mathf.Exp(-dt * 7f));
        red *= Mathf.Exp(-dt * 3.2f);
        edge.color = new Color(1f, 0.14f, 0.1f, Mathf.Clamp(red * 0.42f + danger * (0.24f + 0.08f * Mathf.Sin(Time.time * 14f)), 0f, 0.7f));

        float near = chasing ? Mathf.Clamp01(1f - ((float)sim.MouthDistance - 4f) / 15f) : 0f;
        Color glow = Color.clear;
        if (near > 0f && camera != null)
        {
            Vector3 at = camera.WorldToViewportPoint(mouth);
            if (at.x < 0f || at.x > 1f || at.y < 0f || at.y > 1f)
            {
                Vector2 size = root.rect.size;
                threatRect.anchoredPosition = new Vector2(Mathf.Clamp01(at.x) * size.x, Mathf.Clamp01(at.y) * size.y);
                threatRect.sizeDelta = Vector2.one * (size.y * (0.68f + 0.44f * near));
                glow = new Color(1f, 0.2f, 0.13f, 0.5f * near * (0.8f + 0.2f * Mathf.Sin(Time.time * 9f)));
            }
        }
        threat.color = glow;
    }
}
