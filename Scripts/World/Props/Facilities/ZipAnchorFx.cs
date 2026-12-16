using DG.Tweening;
using UnityEngine;

/// <summary>
/// 붙기 대상(IZipAnchor) 공통 표시 — 직선(흐르는 점선)·표적 괄호·키 안내·와이어·견인 띠·십자 섬광·속도선·청록 불꽃.
/// 2026-12-16 점프대 상호작용 전환: ZipCraneBase에 있던 표시 코드를 그대로 옮겨 크레인(ZipCraneBase)과 점프대(WaveJumpPad)가 같이 쓴다.
/// - 직렬화 필드는 각 시설에 그대로 두고(Prefab 무수정) 시설이 Cache에서 부품을 넘겨 만든다(직렬화 없음).
/// - 순서: 시설 Update에서 Tick(붙어 오는 시간·섬광), 그리는 시점(크레인 LateUpdate·점프대 Update)에 style을 넘긴 뒤 DrawWire → DrawTow → DrawAim(또는 ShowCandidate) → PlacePrompt.
/// - 표시 값과 동작은 5차 S5·S6·6차 T4 크레인 규칙 그대로다(직선 끝 = 표적 괄호 상자 가장자리, 확정 대기 중 실선, 도착 뒤 꼬리가 0.12초에 머리를 따라잡음).
/// - 물리 질의 없음. 표시 부품의 Transform 이동·회전과 Mesh 정점만 바꾼다(Scale 변형 없음).
/// </summary>
public sealed class ZipAnchorFx
{
    /// <summary>표시 부품(생성 도구가 연결한 시설 필드). 없는 부품은 null — 그 표시만 건너뛴다.</summary>
    public struct Parts
    {
        public MeshFilter AimLine, Wire, TowBand, TowCore, TowHead;
        public Renderer[] AimLights, BracketLights, WireLights, TowBandLights, TowCoreLights, TowHeadLights, FlashLights;
        public Transform Brackets, Flash;
        public ParticleSystem Streaks, Flare;
        public CanvasGroup Prompt;
    }

    /// <summary>표시 값(시설의 직렬화 값 — 그리기 전에 시설이 넘긴다. 실행 중 인스펙터 값 변경도 그대로 따른다).</summary>
    public struct Style
    {
        public float WireWidth, WireSpacing, WireTightSpacing, WireExtendTime;
        public float AimWidth, AimDash, AimGap, AimFlow, AimStartGap;
    }

    /// <summary>여백을 줄인 뒤에도 남길 직선 최소 길이(칸). 괄호 상자 밖 길이가 이보다 짧으면 표적 괄호만 보인다.</summary>
    public const float MinAimLength = .35f;

    public Style style;

    private readonly Parts parts;
    private readonly UnityEngine.Object owner;
    private readonly FacilityLights aimLamp, bracketLamp, wireLamp, towBandLamp, towCoreLamp, towHeadLamp, flashLamp;
    private Mesh wireBuilt, aimBuilt, towBandBuilt, towCoreBuilt, towHeadBuilt;
    private string wireMeshName, aimMeshName, towBandName, towCoreName, towHeadName;   // Mesh 이름은 처음 그릴 때 한 번만 만든다(매 프레임 문자열 할당 방지)
    private bool wireShown, aimShown, towShown;
    private float aimOffset;
    private float flashTime = -1f;
    private float towFade = -1f;                 // 도착 뒤 꼬리가 머리를 따라잡는 시간(−1 = 진행 중 아님)
    private PlayerController incoming;
    private float incomingTime;
    private Vector2 zipStartBody, lastIncomingBody;

    public ZipAnchorFx(UnityEngine.Object owner, Parts parts)
    {
        this.owner = owner;
        this.parts = parts;
        aimLamp = new FacilityLights(parts.AimLights);
        bracketLamp = new FacilityLights(parts.BracketLights);
        wireLamp = new FacilityLights(parts.WireLights);
        towBandLamp = new FacilityLights(parts.TowBandLights);
        towCoreLamp = new FacilityLights(parts.TowCoreLights);
        towHeadLamp = new FacilityLights(parts.TowHeadLights);
        flashLamp = new FacilityLights(parts.FlashLights);
        if (parts.Prompt != null)
        {
            WorldInteractionBindingHint.Bind(parts.Prompt);
            parts.Prompt.alpha = 0f;
        }
    }

    /// <summary>붙어 오는 Player(BeginZipIn ~ EndZipIn, 없으면 null).</summary>
    public PlayerController Incoming => incoming;
    /// <summary>붙기를 시작한 순간의 몸 중심(화면 보간, 월드).</summary>
    public Vector2 ZipStartBody => zipStartBody;
    public float PromptAlpha => parts.Prompt != null ? parts.Prompt.alpha : 0f;
    public Vector2 PromptPosition => parts.Prompt != null ? (Vector2)parts.Prompt.transform.position : Vector2.zero;
    public bool WireShown => wireShown;
    public float WireSpacingNow { get; private set; }
    public float WireLevel { get; private set; }
    public bool AimShown => aimShown;
    public float AimLevel { get; private set; }
    public Vector2 AimStart { get; private set; }
    public Vector2 AimEnd { get; private set; }
    public float BracketLevel { get; private set; }
    public Vector2 BracketCenter => parts.Brackets != null ? (Vector2)parts.Brackets.position : Vector2.zero;
    public bool TowShown => towShown;
    public int LaunchFlashes { get; private set; }
    public int StreakEmits { get; private set; }

    /// <summary>Player 몸 중심의 화면 보간 위치(표시용).</summary>
    public static Vector2 ShownBodyCenter(PlayerController player)
    {
        FixedMotionBody.GetPresentationPose(player.transform, out var shown, out _);
        Rect body = FacilityAccess.BodyRect(player);
        return (Vector2)shown + body.center - (Vector2)player.transform.position;
    }

    /// <summary>
    /// 6차 T4: 표시 기준점 G에서 dir 반대쪽(몸 쪽)으로 가다 반크기 half 상자 가장자리를 만나는 거리 t = min(hx/|dx|, hy/|dy|).
    /// </summary>
    public static float FrameEdge(Vector2 dir, Vector2 half)
    {
        float tx = Mathf.Abs(dir.x) > 1e-5f ? half.x / Mathf.Abs(dir.x) : float.MaxValue;
        float ty = Mathf.Abs(dir.y) > 1e-5f ? half.y / Mathf.Abs(dir.y) : float.MaxValue;
        float t = Mathf.Min(tx, ty);
        return t < float.MaxValue ? t : 0f;
    }

    // ── 수명 ─────────────────────────────

    /// <summary>생성(대여) 초기화: 붙어 오는 대상·섬광·견인 띠를 지우고 모든 표시를 숨긴다. 검사용 횟수도 0으로.</summary>
    public void ResetState()
    {
        incoming = null;
        flashTime = towFade = -1f;
        LaunchFlashes = StreakEmits = 0;
        if (parts.Prompt != null) { parts.Prompt.DOKill(); parts.Prompt.alpha = 0f; }
        HideWire();
        HideAim();
        HideTow();
        flashLamp.Set(0f);
    }

    /// <summary>풀 반환 정리: 표시를 숨기고 밝기를 재질 값·Prefab 켜짐 상태로 되돌린다.</summary>
    public void Restore()
    {
        incoming = null;
        HideWire();
        HideAim();
        HideTow();
        wireLamp.Restore();
        aimLamp.Restore();
        bracketLamp.Restore();
        towBandLamp.Restore();
        towCoreLamp.Restore();
        towHeadLamp.Restore();
        flashLamp.Restore();
        FacilityFeedback.Emit(parts.Streaks, false);
    }

    /// <summary>꺼질 때 붙어 오는 대상을 잊는다(코루틴이 끊겨도 표시가 남지 않게).</summary>
    public void ClearIncoming() => incoming = null;

    /// <summary>실행 중에 만든 Mesh를 지운다(시설 OnDestroy).</summary>
    public void Release()
    {
        FacilityMesh.Release(ref wireBuilt);
        FacilityMesh.Release(ref aimBuilt);
        FacilityMesh.Release(ref towBandBuilt);
        FacilityMesh.Release(ref towCoreBuilt);
        FacilityMesh.Release(ref towHeadBuilt);
    }

    // ── 키 안내 ─────────────────────────────

    /// <summary>선택 표시의 키 안내를 켜고 끈다(선택 0.2초·해제 0.15초 페이드).</summary>
    public void SetPrompt(bool on)
    {
        if (parts.Prompt == null) return;
        parts.Prompt.DOKill();
        parts.Prompt.DOFade(on ? 1f : 0f, on ? .2f : .15f);
    }

    /// <summary>키 안내를 at(월드)으로 옮긴다(표시 전용 — 선택된 동안만 부른다. 선택이 풀려 사라지는 동안은 그 자리에 둔다).</summary>
    public void PlacePrompt(Vector2 at)
    {
        if (parts.Prompt == null) return;
        var t = parts.Prompt.transform;
        t.position = new Vector3(at.x, at.y, t.position.z);
    }

    // ── 붙기 이동 ─────────────────────────────

    /// <summary>붙기 이동 시작: 몸 중심의 십자 섬광(시설 쪽으로 향함)·청록 불꽃·출발음. 와이어·견인 띠는 이 뒤 Draw에서 그린다.</summary>
    public void BeginZipIn(PlayerController player, Vector2 hookPoint, SoundOptions launchSound)
    {
        incoming = player;
        incomingTime = 0f;
        towFade = -1f;
        if (player == null) return;
        zipStartBody = lastIncomingBody = ShownBodyCenter(player);
        Vector2 toward = hookPoint - zipStartBody;
        if (parts.Flash != null)
        {
            parts.Flash.position = new Vector3(zipStartBody.x, zipStartBody.y, parts.Flash.position.z);
            parts.Flash.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(toward.y, toward.x) * Mathf.Rad2Deg);
        }
        flashTime = 0f;
        LaunchFlashes++;
        if (parts.Flare != null)
        {
            parts.Flare.transform.position = new Vector3(zipStartBody.x, zipStartBody.y, parts.Flare.transform.position.z);
            FacilityFeedback.Burst(parts.Flare, 6);
        }
        FacilityFeedback.Play(launchSound, zipStartBody);
    }

    /// <summary>붙기 이동 끝: 와이어를 거둔다. 도착했으면 견인 띠 꼬리가 0.12초에 머리를 따라잡으며 사라지고, 아니면 바로 숨긴다.</summary>
    public void EndZipIn(bool arrived)
    {
        incoming = null;
        HideWire();
        if (!arrived) { HideTow(); return; }
        towFade = towShown ? 0f : -1f;
    }

    /// <summary>매 프레임 시간(붙어 오는 시간·십자 섬광 0.08초 밝기).</summary>
    public void Tick(float dt)
    {
        if (incoming != null) incomingTime += dt;
        if (flashTime < 0f) return;
        flashTime += dt;
        float t = flashTime / .08f;
        flashLamp.Set(t < 1f ? 2.2f * (1f - t) : 0f);
        if (t >= 1f) flashTime = -1f;
    }

    // ── 직선·표적 괄호(5차 S6 · 6차 T4) ─────────────────────────────

    /// <summary>
    /// 선택 표시: 몸 중심(body) → 표시 기준점 G(center) 흐르는 점선 + G를 두른 표적 괄호(반크기 half).
    /// 직선 끝 = 괄호 상자 가장자리, 상자 밖 길이가 짧으면 시작 여백부터 줄여 최소 길이를 남기고, 그보다 짧으면 괄호만. locked(확정 대기)면 실선·괄호 정지.
    /// </summary>
    public void DrawAim(float dt, Vector2 body, Vector2 center, Vector2 half, float level, bool locked, float spinDegrees)
    {
        Vector2 delta = center - body;
        float distance = delta.magnitude;
        Vector2 dir = distance > 1e-4f ? delta / distance : Vector2.right;
        float edge = FrameEdge(dir, half);
        float reach = distance - edge;
        float startGap = Mathf.Clamp(reach - MinAimLength, 0f, style.AimStartGap);
        Vector2 from = body + dir * startGap, to = center - dir * edge;
        aimOffset += style.AimFlow * dt;
        if (parts.AimLine != null && reach - startGap >= MinAimLength - 1e-4f)
        {
            var space = parts.AimLine.transform;
            if (aimMeshName == null) aimMeshName = OwnerName + "_AimLine";
            parts.AimLine.sharedMesh = aimBuilt = FacilityMesh.DashedSegment(aimBuilt, space.InverseTransformPoint(from), space.InverseTransformPoint(to),
                style.AimWidth, style.AimDash, locked ? 0f : style.AimGap, aimOffset, Color.white, aimMeshName);
            aimShown = true;
            AimLevel = level;
            AimStart = from;
            AimEnd = to;
            aimLamp.Set(level);
        }
        else HideAimLine();
        PlaceBrackets(center, level, locked ? 0f : spinDegrees);
    }

    /// <summary>반경 안이지만 선택되지 않은 대상: 직선 없이 흐린 표적 괄호만(회전 없음).</summary>
    public void ShowCandidate(Vector2 center, float level)
    {
        HideAimLine();
        PlaceBrackets(center, level, 0f);
    }

    private void PlaceBrackets(Vector2 center, float level, float spin)
    {
        BracketLevel = level;
        bracketLamp.Set(level);
        if (parts.Brackets == null) return;
        parts.Brackets.position = new Vector3(center.x, center.y, parts.Brackets.position.z);
        if (spin != 0f) parts.Brackets.localRotation *= Quaternion.Euler(0f, 0f, spin);
    }

    public void HideAimLine()
    {
        if (!aimShown) return;
        aimShown = false;
        AimLevel = 0f;
        aimLamp.Set(0f);
        if (aimBuilt != null) aimBuilt.Clear();
    }

    public void HideBrackets()
    {
        if (BracketLevel <= 0f) return;
        BracketLevel = 0f;
        bracketLamp.Set(0f);
    }

    /// <summary>직선·괄호를 모두 숨긴다(괄호 밝기 기록이 0이어도 끈다).</summary>
    public void HideAim()
    {
        HideAimLine();
        BracketLevel = .01f;
        HideBrackets();
    }

    // ── 와이어·견인 띠(5차 S5) ─────────────────────────────

    /// <summary>붙어 오는 동안 훅(hookPoint) → 몸 중심 와이어(0.05초에 뻗고 0.12초 동안 가닥이 모이며 밝아짐) + 시설 쪽으로 모이는 속도선.</summary>
    public void DrawWire(Vector2 hookPoint)
    {
        if (parts.Wire == null) return;
        if (incoming == null) { HideWire(); return; }
        var space = parts.Wire.transform;
        Vector2 to = ShownBodyCenter(incoming);
        float extend = Mathf.Clamp01(incomingTime / Mathf.Max(.01f, style.WireExtendTime));
        Vector2 end = Vector2.Lerp(hookPoint, to, extend);
        float tension = Mathf.Clamp01((incomingTime - style.WireExtendTime) / .12f);
        WireSpacingNow = Mathf.Lerp(style.WireSpacing, style.WireTightSpacing, tension);
        WireLevel = Mathf.Lerp(1.2f, 2f, tension);
        if (wireMeshName == null) wireMeshName = OwnerName + "_ZipWire";
        parts.Wire.sharedMesh = wireBuilt = FacilityMesh.Strands(wireBuilt, space.InverseTransformPoint(hookPoint), space.InverseTransformPoint(end), style.WireWidth, WireSpacingNow, 2, Color.white, wireMeshName);
        wireShown = true;
        wireLamp.Set(WireLevel);
        EmitStreaks(to, hookPoint);
    }

    public void HideWire()
    {
        if (!wireShown) return;
        wireShown = false;
        wireLamp.Set(0f);
        if (wireBuilt != null) wireBuilt.Clear();
    }

    // 시설 쪽으로 모이는 속도선: 몸 둘레·뒤쪽에서 시설 방향 속도로 프레임마다 2개(월드 공간, Stretch 입자). 할당 없음(EmitParams는 구조체).
    private void EmitStreaks(Vector2 body, Vector2 target)
    {
        if (parts.Streaks == null) return;
        Vector2 delta = target - body;
        float distance = delta.magnitude;
        if (distance < .3f) return;
        Vector2 dir = delta / distance, side = new Vector2(-dir.y, dir.x);
        var emit = new ParticleSystem.EmitParams();
        for (int i = 0; i < 2; i++)
        {
            Vector2 at = body + side * UnityEngine.Random.Range(-.75f, .75f) - dir * UnityEngine.Random.Range(.2f, .9f);
            emit.position = new Vector3(at.x, at.y, parts.Streaks.transform.position.z);
            emit.velocity = (Vector3)(dir * UnityEngine.Random.Range(16f, 24f));
            emit.applyShapeToPosition = false;
            parts.Streaks.Emit(emit, 1);
            StreakEmits++;
        }
    }

    /// <summary>견인 띠: 출발점(꼬리) → 지금 몸 중심(머리). 파랑 넓은 꼬리 → 청록 가운데 → 흰 머리. 도착 뒤에는 꼬리가 0.12초에 머리를 따라잡는다.</summary>
    public void DrawTow(float dt)
    {
        if (parts.TowBand == null && parts.TowCore == null && parts.TowHead == null) return;
        Vector2 headAt, tailAt;
        if (incoming != null)
        {
            headAt = lastIncomingBody = ShownBodyCenter(incoming);
            tailAt = zipStartBody;
        }
        else if (towFade >= 0f)
        {
            towFade += dt;
            float t = Mathf.Clamp01(towFade / .12f);
            headAt = lastIncomingBody;
            tailAt = Vector2.Lerp(zipStartBody, headAt, t * t * (3f - 2f * t));
            if (t >= 1f) { towFade = -1f; HideTow(); return; }
        }
        else { HideTow(); return; }
        Vector2 along = headAt - tailAt;
        float length = along.magnitude;
        if (length < .05f) { HideTow(); return; }
        Vector2 dir = along / length;
        Vector2 coreFrom = Vector2.Lerp(tailAt, headAt, .35f);
        if (towBandName == null) { string n = OwnerName; towBandName = n + "_TowBand"; towCoreName = n + "_TowCore"; towHeadName = n + "_TowHead"; }
        if (parts.TowBand != null)
        {
            var s = parts.TowBand.transform;
            parts.TowBand.sharedMesh = towBandBuilt = FacilityMesh.Taper(towBandBuilt, s.InverseTransformPoint(tailAt), s.InverseTransformPoint(headAt), .04f, .3f, Color.white, towBandName);
        }
        if (parts.TowCore != null)
        {
            var s = parts.TowCore.transform;
            parts.TowCore.sharedMesh = towCoreBuilt = FacilityMesh.Taper(towCoreBuilt, s.InverseTransformPoint(coreFrom), s.InverseTransformPoint(headAt), .02f, .14f, Color.white, towCoreName);
        }
        if (parts.TowHead != null)
        {
            var s = parts.TowHead.transform;
            parts.TowHead.sharedMesh = towHeadBuilt = FacilityMesh.Taper(towHeadBuilt, s.InverseTransformPoint(headAt - dir * Mathf.Min(.45f, length)), s.InverseTransformPoint(headAt + dir * .06f), .02f, .18f, Color.white, towHeadName);
        }
        towShown = true;
        float fade = towFade >= 0f ? 1f - Mathf.Clamp01(towFade / .12f) : 1f;
        towBandLamp.Set(.9f * fade);
        towCoreLamp.Set(1.4f * fade);
        towHeadLamp.Set(2f * fade);
    }

    public void HideTow()
    {
        if (!towShown) return;
        towShown = false;
        towBandLamp.Set(0f);
        towCoreLamp.Set(0f);
        towHeadLamp.Set(0f);
        if (towBandBuilt != null) towBandBuilt.Clear();
        if (towCoreBuilt != null) towCoreBuilt.Clear();
        if (towHeadBuilt != null) towHeadBuilt.Clear();
    }

    private string OwnerName => owner != null ? owner.name : "ZipAnchor";
}
