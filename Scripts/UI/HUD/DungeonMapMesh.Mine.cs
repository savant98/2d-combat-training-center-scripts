using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 폐광 3차 G7b: 지도 폐광 배지(소환·경유지·하역장)·광차 표식·범례 칸 그리기(DungeonMapMesh partial — 11차 기본안 D33·D34·D43·D71).
/// - 소환 지점(흰 강철 고리): 휴면 = 광차 옆면 윤곽 + 위 붉은 호출 점, 조립 중 = 위가 열린 윤곽 + 앰버 불꽃, 대기 = 옆면 채움,
///   출발 = 흐린 고리 + 빈 정차 틀(완충기 둘), 파손 = 붉은 고리 + 윤곽 + 사선 균열, 완료 = 회색 고리 + 윤곽 + 녹색 체크(D45 — 지우지 않는다).
/// - 경유지(앰버 고리): 깔때기 호퍼 + 아래 화물 덩어리(남은 운송이 없으면 흐린 앰버·화물 없음), 램프 줄 = 남은 운송 수.
///   하역장(녹색 고리): 승강 받침 + 아래 화살표(모두 하역하면 체크), 램프 줄 = 하역 수. 램프 줄은 출구 배지와 같은 기하(ExitLampRow).
/// - 광차 표식: 가로로 긴 픽토그램(폭 1.5h, 실제 축척 아님). 빈 차 = 청록 채움, 실은 차 = 붉은 외곽 + 앰버 화물.
///   달림·탑승이면 진행 방향 꺾쇠(탑승 = 흰색 — D36), 터널 대기는 알파 55%(D38). 제자리 정박 광차는 원본이 내지 않는다(D35).
/// 원본(IDungeonMineMapSource)이 없으면 상태 Unknown = 휴면 모양으로 그린다. 정점만 쓰고 할당은 없다.
/// </summary>
public static partial class DungeonMapMesh
{
    public sealed partial class Style
    {
        public Color32 mineSummon = new Color32(236, 244, 255, 255);      // 흰 강철(상호작용 물체 흰 외곽 언어)
        public Color32 mineSummonDim = new Color32(236, 244, 255, 130);   // 출발(광차가 나가 있음)
        public Color32 mineAccent = new Color32(255, 72, 72, 255);        // 붉은 호출 점
        public Color32 mineWaypoint = new Color32(255, 176, 33, 255);     // 화물 = 목표 앰버 #FFB021
        public Color32 mineWaypointDim = new Color32(255, 176, 33, 150);  // 남은 운송 없음
        public Color32 mineUnload = new Color32(51, 242, 89, 255);        // 도착·하역(레버 램프 녹색 계열)
        public Color32 mineCartEmpty = new Color32(143, 244, 255, 255);   // 빈 차 청록(lineBright)
        public Color32 mineCartCargo = new Color32(255, 176, 33, 255);    // 화물 덩어리 앰버
        public Color32 mineCartDanger = new Color32(255, 90, 60, 255);    // 실은 차 외곽 = 공격받음(doorLocked)
        /// <summary>광차 표식 높이(px) — 큰 지도(20~24 중 20)·미니맵(16).</summary>
        public float mineCartFloor = 20f, mineCartMini = 16f;
        /// <summary>터널 대기 광차 표식 알파(D38).</summary>
        public float mineWaitingAlpha = .55f;
    }

    /// <summary>폐광 배지 통계(회귀용 — 방 표식·큰 지도 통계에 함께 담는다).</summary>
    public struct MineBadgeStats
    {
        public int summons, waypoints, unloads, wrecked, finished, assembling, lamps, lampsLit;
    }

    /// <summary>범례 폐광 칸(광차·소환 지점·경유지·하역장)을 모두 켠 마스크.</summary>
    public const int LegendMineMask = 0b1111 << LegendMineCart;
    /// <summary>범례 칩 번호(비트 자리): 현재 위치 10 · 광차 11 · 소환 지점 12 · 경유지 13 · 하역장 14(폐광 3차).</summary>
    public const int LegendHere = 10, LegendMineCart = 11, LegendMineSummon = 12, LegendMineWaypoint = 13, LegendMineUnload = 14;
    /// <summary>폐광 칸을 뺀 이전 범례 전부(11칸 — 기존 호출의 '전부' 의미).</summary>
    public const int LegendBase = LegendAll & ~LegendMineMask & ~(1 << LegendMission);

    private static readonly Vector2[] CartBodyShape = { new Vector2(.8f, .3f), new Vector2(-.8f, .3f), new Vector2(-.55f, -.3f), new Vector2(.55f, -.3f) };
    private static readonly Vector2[] HopperShape = { new Vector2(.8f, .45f), new Vector2(-.8f, .45f), new Vector2(-.25f, -.35f), new Vector2(.25f, -.35f) };
    private static readonly Vector2[] MarkerBodyShape = { new Vector2(1f, .42f), new Vector2(-1f, .42f), new Vector2(-.72f, -.3f), new Vector2(.72f, -.3f) };

    private static bool IsMineSite(DungeonDetailMarkerKind kind) =>
        kind == DungeonDetailMarkerKind.MineSummon || kind == DungeonDetailMarkerKind.MineWaypoint || kind == DungeonDetailMarkerKind.MineUnload;

    // 방 표식·큰 지도 배지 switch의 폐광 갈래: 원본에서 상태를 읽어 그리고 통계를 센다.
    private static bool MineSiteBadge(ref Ctx ctx, Vector2 c, float side, DungeonRoomDetailPoint point, IDungeonDetailSource states, Style style, ref MineBadgeStats stats)
    {
        var info = states is IDungeonMineMapSource mine ? mine.SiteInfo(point.kind, point.index) : default;
        bool drawn;
        switch (point.kind)
        {
            case DungeonDetailMarkerKind.MineSummon:
                drawn = SummonBadge(ref ctx, c, side, info.state, style);
                if (drawn) stats.summons++;
                break;
            case DungeonDetailMarkerKind.MineWaypoint:
                drawn = HopperBadge(ref ctx, c, side, info, style, ref stats.lamps, ref stats.lampsLit);
                if (drawn) stats.waypoints++;
                break;
            case DungeonDetailMarkerKind.MineUnload:
                drawn = UnloadBadge(ref ctx, c, side, info, style, ref stats.lamps, ref stats.lampsLit);
                if (drawn) stats.unloads++;
                break;
            default:
                return false;
        }
        if (!drawn) return false;
        if (info.state == DungeonMineSiteState.Wrecked) stats.wrecked++;
        else if (info.state == DungeonMineSiteState.Finished) stats.finished++;
        else if (info.state == DungeonMineSiteState.Assembling) stats.assembling++;
        return true;
    }

    // 소환 지점 배지(6상태 — D71).
    private static bool SummonBadge(ref Ctx ctx, Vector2 c, float side, DungeonMineSiteState state, Style style)
    {
        var ring = state == DungeonMineSiteState.Out ? style.mineSummonDim
            : state == DungeonMineSiteState.Wrecked ? style.doorLocked
            : state == DungeonMineSiteState.Finished ? style.consoleSpent
            : style.mineSummon;
        if (!BadgeBase(ref ctx, c, side, ring, style)) return false;
        float i = BadgeInner(side);
        switch (state)
        {
            case DungeonMineSiteState.Docked:
                CartGlyph(ref ctx, c, i, true, style.mineSummon, false);
                break;
            case DungeonMineSiteState.Out:
                BerthGlyph(ref ctx, c, i, style.mineSummonDim);
                break;
            case DungeonMineSiteState.Wrecked:
                CartGlyph(ref ctx, c, i, false, style.doorLocked, false);
                Line(ref ctx, c + new Vector2(-.55f, .62f) * i, c + new Vector2(.45f, -.66f) * i, Mathf.Max(1.2f, i * .2f), style.doorLocked);
                break;
            case DungeonMineSiteState.Finished:
                CartGlyph(ref ctx, c, i, false, style.consoleSpent, false);
                CheckGlyph(ref ctx, c + new Vector2(.4f, -.34f) * i, i * .46f, style.leverLamp);
                break;
            case DungeonMineSiteState.Assembling:
                // 조립 중: 위 가장자리가 열린 윤곽 + 그 틈의 앰버 불꽃(용접)
                CartGlyph(ref ctx, c, i, false, style.mineSummon, true);
                Diamond(ref ctx, c + new Vector2(0f, .52f * i), Mathf.Max(2f, i * .24f), style.mineWaypoint);
                break;
            default:
                // 휴면(Ready)·원본 없음(Unknown): 윤곽 + 위 붉은 호출 점
                CartGlyph(ref ctx, c, i, false, style.mineSummon, false);
                AddClipped(ref ctx, CenteredRect(c + new Vector2(0f, .74f * i), Mathf.Max(2f, i * .32f)), style.mineAccent);
                break;
        }
        return true;
    }

    // 경유지(적재 호퍼) 배지: 깔때기 + 화물 덩어리 + 남은 운송 램프 줄.
    private static bool HopperBadge(ref Ctx ctx, Vector2 c, float side, DungeonMineSiteInfo info, Style style, ref int lamps, ref int lit)
    {
        bool spent = info.state == DungeonMineSiteState.Finished;
        var tint = spent ? style.mineWaypointDim : style.mineWaypoint;
        if (!BadgeBase(ref ctx, c, side, tint, style)) return false;
        float i = BadgeInner(side);
        FillPoly(ref ctx, c + new Vector2(0f, .25f * i), i, HopperShape, tint);
        if (!spent) AddClipped(ref ctx, Rect.MinMaxRect(c.x - .34f * i, c.y - .66f * i, c.x + .34f * i, c.y - .3f * i), style.mineCartCargo);
        MineLampRow(ref ctx, c, side, info.total, info.count, style.mineWaypoint, style, ref lamps, ref lit);
        return true;
    }

    // 하역장(승강 받침) 배지: 받침 + 아래 화살표(완료면 체크) + 하역 수 램프 줄.
    private static bool UnloadBadge(ref Ctx ctx, Vector2 c, float side, DungeonMineSiteInfo info, Style style, ref int lamps, ref int lit)
    {
        if (!BadgeBase(ref ctx, c, side, style.mineUnload, style)) return false;
        float i = BadgeInner(side), w = Mathf.Max(1.2f, i * .2f);
        AddClipped(ref ctx, Rect.MinMaxRect(c.x - .75f * i, c.y - .64f * i, c.x + .75f * i, c.y - .4f * i), style.mineUnload);
        if (info.state == DungeonMineSiteState.Finished) CheckGlyph(ref ctx, c + new Vector2(0f, .16f * i), i * .62f, style.mineUnload);
        else
        {
            Line(ref ctx, c + new Vector2(0f, .72f * i), c + new Vector2(0f, -.1f * i), w, style.mineUnload);
            Line(ref ctx, c + new Vector2(-.38f * i, .26f * i), c + new Vector2(0f, -.16f * i), w, style.mineUnload);
            Line(ref ctx, c + new Vector2(.38f * i, .26f * i), c + new Vector2(0f, -.16f * i), w, style.mineUnload);
        }
        MineLampRow(ref ctx, c, side, info.total, info.count, style.mineUnload, style, ref lamps, ref lit);
        return true;
    }

    // 광차 옆면(사다리꼴 + 바퀴 2): filled = 채움, 아니면 윤곽(openTop = 위 가장자리 가운데를 비움).
    private static void CartGlyph(ref Ctx ctx, Vector2 c, float i, bool filled, Color32 tint, bool openTop)
    {
        var b = c + new Vector2(0f, .12f * i);
        if (filled) FillPoly(ref ctx, b, i, CartBodyShape, tint);
        else
        {
            float w = Mathf.Max(1.1f, i * .17f);
            Vector2 tl = b + new Vector2(-.8f, .3f) * i, tr = b + new Vector2(.8f, .3f) * i, br = b + new Vector2(.55f, -.3f) * i, bl = b + new Vector2(-.55f, -.3f) * i;
            if (!openTop) Line(ref ctx, tl, tr, w, tint);
            else
            {
                Line(ref ctx, tl, tl + new Vector2(.42f * i, 0f), w, tint);
                Line(ref ctx, tr - new Vector2(.42f * i, 0f), tr, w, tint);
            }
            Line(ref ctx, tr, br, w, tint);
            Line(ref ctx, br, bl, w, tint);
            Line(ref ctx, bl, tl, w, tint);
        }
        float ws = Mathf.Max(1.6f, i * .3f);
        AddClipped(ref ctx, CenteredRect(c + new Vector2(-.36f * i, -.42f * i), ws), tint);
        AddClipped(ref ctx, CenteredRect(c + new Vector2(.36f * i, -.42f * i), ws), tint);
    }

    // 빈 정차 틀: 레일 + 양쪽 완충기.
    private static void BerthGlyph(ref Ctx ctx, Vector2 c, float i, Color32 tint)
    {
        float w = Mathf.Max(1.2f, i * .2f), y = c.y - .5f * i;
        AddClipped(ref ctx, Rect.MinMaxRect(c.x - .8f * i, y - w * .5f, c.x + .8f * i, y + w * .5f), tint);
        AddClipped(ref ctx, Rect.MinMaxRect(c.x - .66f * i - w * .5f, y, c.x - .66f * i + w * .5f, c.y + .25f * i), tint);
        AddClipped(ref ctx, Rect.MinMaxRect(c.x + .66f * i - w * .5f, y, c.x + .66f * i + w * .5f, c.y + .25f * i), tint);
    }

    // 체크 표시(크기 s — 가운데 c).
    private static void CheckGlyph(ref Ctx ctx, Vector2 c, float s, Color32 tint)
    {
        float w = Mathf.Max(1.2f, s * .32f);
        var knee = c + new Vector2(-.12f * s, -.42f * s);
        Line(ref ctx, c + new Vector2(-.55f * s, 0f), knee, w, tint);
        Line(ref ctx, knee, c + new Vector2(.6f * s, .48f * s), w, tint);
    }

    // 배지 램프 줄(출구 배지와 같은 자리 규칙): total칸 중 on칸을 켠다.
    private static void MineLampRow(ref Ctx ctx, Vector2 c, float side, int total, int on, Color32 onTint, Style style, ref int lamps, ref int lit)
    {
        int n = Mathf.Clamp(total, 0, MaxExitLamps);
        if (n <= 0) return;
        ExitLampRow(ctx.area, c, side, n, out float ls, out float gap, out float x0, out float y);
        for (int k = 0; k < n; k++)
        {
            bool isOn = k < on;
            if (AddClipped(ref ctx, CenteredRect(new Vector2(x0 + ls * .5f + k * (ls + gap), y), ls), isOn ? onTint : style.lampOff))
            {
                lamps++;
                if (isOn) lit++;
            }
        }
    }

    private static Color32 Faded(Color32 c, float alpha) => alpha >= 1f ? c : new Color32(c.r, c.g, c.b, (byte)Mathf.RoundToInt(c.a * Mathf.Clamp01(alpha)));

    // 광차 표식 한 개(가운데 c, 높이 h — 폭 1.5h).
    private static void MineCartMarker(ref Ctx ctx, Vector2 c, float h, DungeonMineMapCartState state, bool cargo, int facing, Style style)
    {
        float a = state == DungeonMineMapCartState.Waiting ? style.mineWaitingAlpha : 1f;
        float r = h * .75f;
        var body = c + new Vector2(0f, h * .02f);
        var outline = Faded(cargo ? style.mineCartDanger : style.mineCartEmpty, a);
        FillPoly(ref ctx, body, r + 1.5f, MarkerBodyShape, Faded(style.badgeEdge, a));   // 어두운 대비 테
        FillPoly(ref ctx, body, r, MarkerBodyShape, outline);
        if (cargo)
        {
            FillPoly(ref ctx, body, r * .66f, MarkerBodyShape, Faded(style.mineCartCargo, a));
            float top = body.y + .42f * r;
            AddClipped(ref ctx, Rect.MinMaxRect(c.x - .36f * h, top, c.x + .36f * h, top + .2f * h), Faded(style.mineCartCargo, a));
        }
        float bottom = body.y - .3f * r, ws = Mathf.Max(2f, h * .24f);
        AddClipped(ref ctx, CenteredRect(new Vector2(c.x - .46f * h, bottom - ws * .35f), ws), outline);
        AddClipped(ref ctx, CenteredRect(new Vector2(c.x + .46f * h, bottom - ws * .35f), ws), outline);
        if (state != DungeonMineMapCartState.Running && state != DungeonMineMapCartState.Riding) return;
        // 진행 방향 꺾쇠(D36): 탑승 = 흰색, 무인 주행 = 청록.
        float dir = facing < 0 ? -1f : 1f, tipX = c.x + dir * (r + .42f * h), w = Mathf.Max(1.4f, h * .13f);
        var tip = new Vector2(tipX, body.y);
        var tint = Faded(state == DungeonMineMapCartState.Riding ? style.player : style.mineCartEmpty, a);
        Line(ref ctx, new Vector2(tipX - dir * .24f * h, body.y + .24f * h), tip, w, tint);
        Line(ref ctx, new Vector2(tipX - dir * .24f * h, body.y - .24f * h), tip, w, tint);
    }

    /// <summary>
    /// 큰 지도 광차 층: 원본의 광차 표식 중 그릴 수 있는 방(알게 됐거나 들어가 본 방)에 있는 것만 view.LocalToScreen 자리에 그린다. 그린 수.
    /// 원본이 제자리 정박 광차·파손·퇴역은 내지 않는다. 터널 대기는 알파 55%.
    /// </summary>
    public static int WriteMineCartMarkers(VertexHelper vh, FloorModel model, FloorView view, Rect area, IDungeonMineMapSource source, Style style = null)
    {
        style ??= Style.Default;
        if (vh == null || model == null || source == null || !source.HasMineMap || view.pitch <= 0f) return 0;
        var ctx = new Ctx(vh, area, default);
        int drawn = 0, count = source.MapCartCount;
        for (int j = 0; j < count; j++)
        {
            if (!source.TryGetMapCart(j, out var cart)) continue;
            var entry = model.Find(cart.room);
            if (entry == null || !IsDrawable(entry.room, false)) continue;
            var p = view.LocalToScreen(area, entry, cart.local);
            if (!area.Contains(p)) continue;
            int before = vh.currentVertCount;
            MineCartMarker(ref ctx, p, style.mineCartFloor, cart.state, cart.cargo, cart.facing, style);
            if (vh.currentVertCount > before) drawn++;
        }
        return drawn;
    }

    /// <summary>광차 표식 한 개를 c에 그린다(미니맵 광차 층·범례 — 높이 h, 정점은 area 안만). 그린 정점 수.</summary>
    public static int WriteMineCart(VertexHelper vh, Rect area, Vector2 c, float h, DungeonMineMapCartState state, bool cargo, int facing, Style style = null)
    {
        style ??= Style.Default;
        if (vh == null || h < 4f) return 0;
        int start = vh.currentVertCount;
        var ctx = new Ctx(vh, area, default);
        MineCartMarker(ref ctx, c, h, state, cargo, facing, style);
        return vh.currentVertCount - start;
    }

    /// <summary>폐광 배지 하나를 c에 그린다(단말기·검사용 공개 감싸기 — 지도와 같은 기하·색). 그린 정점 수.</summary>
    public static int WriteMineSiteBadge(VertexHelper vh, Rect area, Vector2 c, float side, DungeonDetailMarkerKind kind, DungeonMineSiteInfo info, Style style = null)
    {
        style ??= Style.Default;
        if (vh == null || side < 4f || !IsMineSite(kind)) return 0;
        int start = vh.currentVertCount;
        var ctx = new Ctx(vh, area, default);
        int lamps = 0, lit = 0;
        switch (kind)
        {
            case DungeonDetailMarkerKind.MineSummon: SummonBadge(ref ctx, c, side, info.state, style); break;
            case DungeonDetailMarkerKind.MineWaypoint: HopperBadge(ref ctx, c, side, info, style, ref lamps, ref lit); break;
            default: UnloadBadge(ref ctx, c, side, info, style, ref lamps, ref lit); break;
        }
        return vh.currentVertCount - start;
    }

    // 범례 폐광 칸(11~14 — 상태는 휴면·진행 모양, 램프 줄 없음).
    private static bool MineLegendChip(ref Ctx ctx, int i, Vector2 c, float s, Style style)
    {
        switch (i)
        {
            case LegendMineCart:
            {
                int before = ctx.vh.currentVertCount;
                MineCartMarker(ref ctx, c, s * .62f, DungeonMineMapCartState.Idle, false, 1, style);
                return ctx.vh.currentVertCount > before;
            }
            case LegendMineSummon: return SummonBadge(ref ctx, c, s, DungeonMineSiteState.Ready, style);
            case LegendMineWaypoint:
            {
                int lamps = 0, lit = 0;
                return HopperBadge(ref ctx, c, s, new DungeonMineSiteInfo(DungeonMineSiteState.Ready, 0, 0), style, ref lamps, ref lit);
            }
            case LegendMineUnload:
            {
                int lamps = 0, lit = 0;
                return UnloadBadge(ref ctx, c, s, new DungeonMineSiteInfo(DungeonMineSiteState.Ready, 0, 0), style, ref lamps, ref lit);
            }
        }
        return false;
    }
}
