using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// 연구소(Lab 테마) 템플릿 규칙 — 2026-11-30 광학병기훈련 연구소 리메이크,
// 2차 2026-12-01(DESIGN_V2.md §3·§7 — 광자 다리·방어판·샘플 목표 자리 삭제, 방마다 경로 크레인 1개, 방어 필드·포탑 3×3·레이저 수/간격, 서버 = 출구 자리),
// 3차 같은 날(DESIGN_V3.md §3·§7 — 귀환 송신기 삭제 → 원격 방어 콘솔 LabRemoteConsole, 서버 홀 방어 장치 LabDefenseGatling·LabDefenseLaser, 텔레포트 LabTeleportPad),
// 7차 2026-12-02(사용자 '수류탄 방어시설은 이제 삭제하고, 그 자리를 게틀링건이나 레이져포로' — 전격 수류탄 발사기 LabDefenseEmp·전격 원격 consoleKind 2 삭제, 방어 장치 2종).
// 테마 폴더 'Lab'(Assets/Data/Dungeon/Templates/Lab)의 템플릿에 더하는 규칙(규칙 이름 'Lab …'). 금지 Prop(경로 크레인·텔레포트 원본 DungeonPropCraneHook·DungeonTeleportPad·기본 고정 크레인·레버·
// 목표 자리 표식·공장 장식/파괴형/함정·피스톤·톱날·증기·분쇄기·낙석·컨베이어 등)은 카탈로그 테마 규칙 'Lab'(DungeonPropCatalogSO.LabForbiddenPrefabs — ThemeRules 'T6 테마 금지')이 본다.
//  L1 경로 크레인·이동 장치: 경로 크레인(연구소 외형 LabPathCrane — DungeonPropCraneHook Variant)이 정확히 1개(방의 한쪽 끝에서 반대쪽 끝까지 — 엄격이면 오류,
//     예외 꼬리표 NoCrane = DungeonTemplateMeta.NoCraneAllowedNames의 LabTestArena), 경로 크레인 말고 이동 장치(견인 광선·그래플 노드·점프대) 1개 이상(큰 방 오류·작은 방 경고),
//     경로가 방을 가로지르는 비율(가로·세로 중 큰 쪽)이 60% 미만이면 권장 알림. 경로 크레인 자체의 길이·쓸기 상자·출입구 앞 통과·끝 도크 붙기는 v4-3(CheckV2 CheckCranes),
//     함정과의 간격은 T10 크레인 경로(Rules6)가 그대로 본다.
//  L2 그래플 노드: 템플릿당 0~2개(고정 크레인만 센다 — 경로 크레인은 L1).
//  L3 견인 광선 경로: 광선 칸(발사기 옆부터 beamLength칸, 폭 = 발사기 긴 변)이 실내 빈 칸이고 고체(지형·고체 Prop)와 겹치지 않음(오류), 출입구 앞·시작 위치를 지나면 경고.
//  L4 원격 방어 콘솔(3차 — 2차 귀환 송신기 규칙 자리): 서버 홀에는 두지 않음(홀은 방어 장치를 직접 씀), 출입구 높이 띠에서는 실내 벽면과 3칸 이상
//     (자리 표식과 같은 값), 배치 설정 consoleKind 0·1·3·4(그 밖은 오류 — 7차: 2 전격 수류탄 원격은 지운 값이라 '게틀링·레이저포로 바꾸라'는 오류를 따로 낸다),
//     싸움 없는 방이면 경고(방을 제압한 뒤에만 쓰임). 서는 면 위는 카탈로그 설치면(Floor — v4 배치)이 본다.
//     6차(2026-12-02 사용자 '서버를 지키는 원격 조종 콘솔을 템플릿 방에 최소 하나씩'): W1 방마다 무기 원격 콘솔(consoleKind 0 게틀링·1 레이저포 — 7차) 1개 이상
//     (없으면 엄격 오류 — 지원 콘솔 3 방어막 재생성·4 서버 회복은 1회용이라 세지 않는다), 템플릿당 2개까지(무기 1 + 지원 1 — 넘으면 엄격 오류, 3차는 1개).
//     W1 방 = 전투 템플릿(DungeonTemplateMeta.IsFightTemplate — 일반 방·출구 자리 없음·'휴식 + 시작 방 가능' 아님): 서버 홀(출구 자리 = 시작 전용)·W2 대기실 LabPrepRoom(휴식 + 시작 방)·
//     시험장 LabTestArena(보스)는 빠지고 휴식 방 LabMedBay(시작 방 아님 — 적이 나오고 제압 뒤 쓴다)는 든다. 템플릿 하나만 보는 검사라 던전 설정(W1·W2)을 찾지 않는다.
//     W1 전체의 종류 분포(7차 목표 게틀링 11·레이저포 10·방어막 1·회복 1 — W1 방 21곳, 6차의 전격 원격 5개는 게틀링·레이저포로)는 템플릿 하나로 볼 수 없어 빌더 CheckLab 요약이 알린다.
//     9차(2026-12-03 사용자 — '생성된 전체 방의 절반에만 원격 방어 시설'): 템플릿의 무기 원격 콘솔은 '자리'다 — 생성 때 서버 홀을 뺀 방의 절반만 골라 세우고
//     (DungeonGenerator.PlanRemoteConsoles) 나머지 방의 무기 콘솔은 세우지 않는다. 어느 방이 뽑혀도 세울 자리가 있게 W1 방마다 자리 1개 규칙은 그대로 둔다.
//     지원 콘솔(방어막 재생성·서버 회복)은 절반 규칙의 예외라 템플릿 자리에 늘 선다.
//  L5 상호작용 간격: 연구소 상호작용 Prop(카탈로그 Interactive·FacilityInteractPoint를 가진 Prop — 방어 필드·원격 콘솔·방어 장치 등)의 사용 지점이 다른 상호작용 지점(연구소 Prop·자리 표식·
//     수리대·텔레포트)과 3.5칸 이상(오류 — 크레인 붙기 중심(그래플 노드 매달림·경로 크레인 집·끝 도크)과는 경고), 출입구 서는 자리와 3.5칸 이상(오류).
//  L6 서버 홀: LabServerHall = 출구 자리 1(서버 겸 출구 문 LabServerGate가 선다 — DESIGN_V2 §3.2)·격리 해치 4개 이상·방어 장치 게틀링·레이저포 각 1개 이상(3차 — 완성도,
//     7차에 전격 수류탄 발사기 삭제), 지상 2·공중 2·출구 자리 홀 바닥 가운데·방어 필드 2~4(5차 — 4차 6~8을 3차 값으로)·게틀링 2·레이저포 2기(7차 — 전격 자리를 레이저포로)·
//     게틀링/레이저포가 서버를 고체 없는 사선으로 봄(5차: 장치가 360도로 돌아 조준 각도는 보지 않는다)·격리 해치마다 사선이 트인 장치 1기 이상은 권장.
//     9차(2026-12-03 사용자 — '게틀링건이 1층, 2층에 있고, 레이저포도 1, 2층에 나눠져 … 원격 방어 시설도 시설마다 연결된 방어 체계가 달라야'): 원격 콘솔은
//     생성 때 홀 장치 한 대에 묶이고(무기 교체 키 전환 삭제) 장치 이름은 층(선 높이 순위 — "1층 게틀링")이라, 같은 종류 2기 이상이 한 층에만 있으면 권장 알림.
//     2·3·7차에 지운 연구소 Prop(서버 코어·수신기·기밀문·송신기·전격 수류탄 발사기 등)이 남아 있으면 오류. 서버 홀 밖 격리 해치는 경고.
//     5차(사용자: '방어막과 서버방어시설을 한군데 모으지 말고 없는 방에도'): 방어 장치는 일반 방에도 둔다(Player가 직접 조종해 그 방의 적을 쏜다 — 4차까지의 '서버 홀 밖 오류'는 지웠다).
//     일반 전투 방(서버 홀·휴식 방 제외)에 방어 장치·방어 필드가 없으면 권장 알림(규칙 'Lab 방어 시설').
//  L7 포탑·방어 필드: 포탑(3차 받침 — 포탑 Enemy를 냄)이 있는데 방어 필드가 없으면 권장 알림, 전투 방의 방어 필드 3개 이상은 권장 알림. 방어 필드 돔(발생기 받침 가운데 바닥을 중심으로 반지름 fieldRadius
//     반구) 안에 고체가 있으면 경고, 돔 안 서는 칸(발생기 칸 제외)이 4칸 미만이면 경고(돔 안이 엄호 자리가 되게 — DESIGN_V2 §3.3·§7).
//  L8 레이저: 한 방 최대 2개·서로 10칸 이상(엄격이면 오류 — DESIGN_V2 §3.7 '공격 주기 느리게·배치 덜 촘촘히'), 대기(welderIdle) 4.5초 미만은 경고, 두 대의 시작 위상이 같으면 권장 알림.
//  L9 바닥 통로: 같은 바닥 줄에 선 바닥 Prop(파괴형·상호작용·바닥 함정·플랫폼·바닥 장식) 사이 틈이 1칸이면 권장 알림(붙이거나 2칸 이상 띄운다 — 몸 폭 2칸, DESIGN_V2 §2·§7).
// 도달성(v4-2)의 견인 광선(들어간 자리부터 끝까지 실어 나름 — 도중에 옆·점프로 이탈)은 테마와 무관하게 카탈로그 transit 항목(Beam)으로 탐색에 들어간다
// (Rules6 ReachRules — 이 파일의 TransitRoutes가 칸을 만든다). 경로 크레인은 도달성의 크레인 간선(양 끝 도크)이다.
// 3차: 원격 콘솔·방어 장치(5차: 일반 방의 장치도)의 사용 자리(차지 칸 아랫줄에 선 몸)도 도달성 대상이다(Rules6 ReachRules — IsLabStation). 텔레포트 LabTeleportPad는 Variant라
// 기본 텔레포트 규칙(CheckV2 — 꼬리표 TeleportHub·TeleportNode ↔ 시설, 받침·상호작용 간격·생성 구역)을 그대로 받는다.
public static partial class DungeonTemplateValidation
{
    /// <summary>연구소 서버 홀 템플릿 이름(DESIGN §7 — W1 고정 시작 방).</summary>
    public const string LabServerHallName = "LabServerHall";
    /// <summary>서버 홀 격리 해치 최소 수(L6 — 지상 2·공중 2, DESIGN_V2 §7).</summary>
    public const int LabHallHatchMin = 4;
    /// <summary>템플릿당 그래플 노드(고정 크레인) 상한(L2).</summary>
    public const int LabGrappleMax = 2;
    /// <summary>L8: 한 방 레이저 상한·서로 떨어질 거리(칸, 사출기 칸 중심 사이)·대기 하한(초) — DESIGN_V2 §3.7.</summary>
    public const int LabLaserMax = 2;
    public const float LabLaserGap = 10f, LabLaserIdleMin = 4.5f;
    /// <summary>L7: 방어 필드 돔 안 서는 칸 하한(발생기 칸 제외 — 엄호 자리).</summary>
    public const int LabFieldStandsMin = 4;
    /// <summary>L1: 경로 크레인이 실내를 가로지르는 비율(가로·세로 중 큰 쪽) 권장 하한 — '방의 끝과 끝'.</summary>
    public const float LabCraneSpanMin = .6f;
    /// <summary>L4: 템플릿당 원격 콘솔 상한(6차 2026-12-02 — 무기 원격 1 + 지원 1까지, 3차는 1개).</summary>
    public const int LabConsoleMax = 2, LabWeaponConsoleMax = 1, LabSupportConsoleMax = 1;
    /// <summary>
    /// L4: 원격 콘솔 consoleKind 값 — 무기 원격(0 게틀링·1 레이저포 — 서버 홀 장치를 원격 조종)과 1회용 지원(3 방어막 재생성·4 서버 회복, 6차).
    /// 7차(2026-12-02 사용자 — 전격 수류탄 방어 시설 삭제): 값 2(전격 수류탄 원격)는 지웠다. 템플릿 에셋에 consoleKind 정수로 저장되므로 3·4는 값 그대로 두고,
    /// 종류는 '3 미만' 같은 범위가 아니라 이 값 목록으로 가른다(2가 남아 있으면 엄격 오류).
    /// </summary>
    public static readonly int[] LabWeaponConsoleKindValues = { 0, 1 }, LabSupportConsoleKindValues = { 3, 4 };
    /// <summary>7차에 지운 consoleKind 값(전격 수류탄 원격). 이름·목표 표(<see cref="LabConsoleKindNames"/>·<see cref="LabConsoleKindTargets"/>)는 값으로 색인하므로 이 자리를 남겨 둔다.</summary>
    public const int LabRetiredConsoleKind = 2;
    public static bool IsLabWeaponConsoleKind(int kind) => Array.IndexOf(LabWeaponConsoleKindValues, kind) >= 0;
    public static bool IsLabSupportConsoleKind(int kind) => Array.IndexOf(LabSupportConsoleKindValues, kind) >= 0;
    /// <summary>지금 쓰는 consoleKind 값인지(0·1·3·4 — 7차).</summary>
    public static bool IsLabConsoleKind(int kind) => IsLabWeaponConsoleKind(kind) || IsLabSupportConsoleKind(kind);
    /// <summary>L6: 서버 홀 방어 장치 권장 수(7차 2026-12-02 — 전격 수류탄 발사기 자리를 레이저포로: 게틀링 2·레이저포 2, 5차는 3차 값 2·1·전격 1, 4차는 4·2·2).</summary>
    public const int LabHallGatlingAdvised = 2, LabHallLaserAdvised = 2;
    /// <summary>L6: 서버 홀 방어 필드 권장 범위(5차 — 3차 값 2~4로 되돌림, 4차는 6~8).</summary>
    public const int LabHallFieldMin = 2, LabHallFieldMax = 4;
    /// <summary>원격 콘솔 종류 이름(consoleKind 값으로 색인 0~4 — LabDefenseKind 값과 같다). 값 2는 7차에 지운 전격 수류탄 원격(색인이 어긋나지 않게 자리만 남김).</summary>
    public static readonly string[] LabConsoleKindNames = { "게틀링 원격", "레이저포 원격", "삭제된 전격 수류탄 원격(7차)", "방어막 즉시 재생성", "서버 회복" };
    /// <summary>W1 원격 콘솔 종류별 목표 수(consoleKind 값으로 색인 — 7차 2026-12-02: W1 방 21곳마다 무기 원격 1개 이상, 게틀링 11·레이저포 10·(삭제) 0·방어막 1·회복 1,
    /// 6차는 6·5·전격 5·1·1 — 템플릿 사양 요약이 쓴다).</summary>
    public static readonly int[] LabConsoleKindTargets = { 11, 10, 0, 1, 1 };
    /// <summary>방어 장치 종류 이름(0 게틀링·1 레이저포 — LabDefenseKind 앞 두 값, 7차에 전격 수류탄 발사기 삭제). 5차: 서버 홀 밖 일반 방에도 둔다.</summary>
    public static readonly string[] LabDefenseKindNames = { "게틀링", "레이저포" };
    // 약속한 Prefab 이름(DESIGN_V2·V3 §5)과 연구소 논리 컴포넌트 이름(Assets/Scripts/World/Props/Lab — 런타임 스크립트와 따로 컴파일·병합할 수 있게 타입 대신 이름으로 찾는다).
    const string LabHatch = "LabSiegeHatch", LabField = "LabShieldField", LabConsole = "LabRemoteConsole";
    const string HatchComponent = "PropSiegeHatch", FieldComponent = "PropShieldField", TurretComponent = "PropTurret", TurretMountComponent = "PropTurretMount";
    const string ConsoleComponent = "PropRemoteConsole", DefenseComponent = "PropDefenseWeapon";
    /// <summary>방어 장치 Prefab 이름(종류 순서 — DESIGN_V3 §5). 이름이 다르면 PropDefenseWeapon의 kind로 본다.
    /// 7차: 전격 수류탄 발사기 LabDefenseEmp는 지웠다(DungeonPropCatalogSO.LabRetiredPrefabs — 남은 배치는 L6 지운 Prop 검사가 알린다).</summary>
    static readonly string[] LabDefensePrefabs = { "LabDefenseGatling", "LabDefenseLaser" };
    /// <summary>2차에 지운 서버 홀 Prop(서버·수신기·출구 문은 출구 자리의 LabServerGate 하나로 합쳤다 — DESIGN_V2 §3.2).</summary>
    static readonly string[] LabRetiredHallProps = { "LabServerCore", "LabReturnReceiver", "LabExitGate" };
    /// <summary>배치 설정 키·기본값(격리 해치 hatchKind 0 지상·1 공중, 방어 필드 fieldRadius 2.5~5 기본 3.5, 레이저 대기 welderIdle — Prefab 기본 4.5, 원격 콘솔 consoleKind 0·1·3·4 — 7차에 2 삭제).</summary>
    const string HatchKindKey = "hatchKind", FieldRadiusKey = "fieldRadius", LaserIdleKey = "welderIdle", ConsoleKindKey = "consoleKind";
    const float FieldRadiusDefault = 3.5f, LaserIdleDefault = 4.5f;

    static bool IsLabTheme(Options options) => options != null && options.Theme == DungeonPropCatalogSO.LabTheme;
    static bool LabIs(GameObject prefab, string component, string prefabName) => prefab != null && (prefab.name == prefabName || prefab.GetComponent(component) != null);
    /// <summary>원격 방어 콘솔(3차 — LabRemoteConsole·PropRemoteConsole)인지.</summary>
    public static bool IsLabConsole(GameObject prefab) => LabIs(prefab, ConsoleComponent, LabConsole);
    /// <summary>방어 장치 종류(0 게틀링·1 레이저포) — Prefab 이름(DESIGN_V3 §5) 또는 PropDefenseWeapon의 kind. 방어 장치가 아니거나 지운 종류(7차 — 전격 2)면 -1.</summary>
    public static int LabDefenseKindOf(GameObject prefab)
    {
        if (prefab == null) return -1;
        int named = Array.IndexOf(LabDefensePrefabs, prefab.name);
        if (named >= 0) return named;
        var weapon = prefab.GetComponent(DefenseComponent);
        if (weapon == null) return -1;
        using var serialized = new SerializedObject(weapon);
        var kind = serialized.FindProperty("kind");
        // 7차: kind가 지금 종류(0·1) 밖이면(지운 전격 2 등) 다른 종류로 잘라 세지 않는다 — 이름이 지운 Prop이면 L6 지운 Prop 검사가 알린다.
        return kind != null && kind.intValue >= 0 && kind.intValue < LabDefensePrefabs.Length ? kind.intValue : -1;
    }
    /// <summary>사용 자리에 닿아야 하는 연구소 장치(원격 콘솔·방어 장치 — 서버 홀·일반 방 모두, 도달성 v4-2 ReachRules가 부른다, 3차·5차).</summary>
    static bool IsLabStation(Placed item) => item.Prefab != null && (IsLabConsole(item.Prefab) || LabDefenseKindOf(item.Prefab) >= 0);

    // 견인 광선 하나(카탈로그 transit Beam).
    //   Cells = 광선 칸(발사기 옆부터 길이만큼, 폭 = 발사기 긴 변),
    //   Points = 광선에 실려 가는 몸(2×2)의 발 위치(발사기 쪽 → 끝 — Explore hang 점, 발 = (몸 왼쪽 열 + 1, 몸 아랫줄)).
    sealed class TransitRoute
    {
        public Placed Item;
        public int Length;
        public Vector2Int Direction;
        public readonly HashSet<Vector2Int> Cells = new HashSet<Vector2Int>();
        public readonly List<Vector2> Points = new List<Vector2>();
        public string Label => Item.Label;
    }
    static List<TransitRoute> BeamRoutes(List<TransitRoute> transits) => transits.Where(t => t.Points.Count > 0).ToList();

    static List<TransitRoute> TransitRoutes(Model model)
    {
        var result = new List<TransitRoute>();
        foreach (var item in model.Items)
        {
            var entry = item.Entry;
            // 2차: 광자 다리(Transit.Bridge)는 지웠다 — 카탈로그에 옛 항목이 남아 있어도 이동 장치로 보지 않는다.
            if (entry == null || entry.transit != DungeonPropCatalogSO.Transit.Beam) continue;
            int length = Mathf.Clamp(Mathf.RoundToInt(SettingOr(item.Spawn, entry.transitKey, entry.transitDefault)), 1, 64);
            var area = item.Base;
            var route = new TransitRoute { Item = item, Length = length };
            // 견인 광선: 회전 0 위·1 왼쪽·2 아래·3 오른쪽(붙는 면은 반대쪽 — Mount.Rot과 같은 약속).
            var d = item.Rotation == 1 ? Vector2Int.left : item.Rotation == 2 ? Vector2Int.down : item.Rotation == 3 ? Vector2Int.right : Vector2Int.up;
            route.Direction = d;
            if (d.y != 0)
            {
                int startY = d.y > 0 ? area.yMax : area.yMin - 1;
                for (int i = 0; i < length; i++)
                    for (int x = area.xMin; x < area.xMax; x++) route.Cells.Add(new Vector2Int(x, startY + d.y * i));
                // 몸 아랫줄: 위로 = startY ~ startY + length − 2, 아래로 = startY − 1 ~ startY − length + 1(몸 2칸이 광선 안).
                for (int i = 0; i + 1 < length; i++) route.Points.Add(new Vector2(area.xMin + 1f, d.y > 0 ? startY + i : startY - 1 - i));
            }
            else
            {
                int startX = d.x > 0 ? area.xMax : area.xMin - 1;
                for (int i = 0; i < length; i++)
                    for (int y = area.yMin; y < area.yMax; y++) route.Cells.Add(new Vector2Int(startX + d.x * i, y));
                // 몸 왼쪽 열: 오른쪽으로 = startX ~ startX + length − 2, 왼쪽으로 = startX − 1 ~ startX − length + 1.
                for (int i = 0; i + 1 < length; i++) route.Points.Add(new Vector2((d.x > 0 ? startX + i : startX - 1 - i) + 1f, area.yMin));
            }
            result.Add(route);
        }
        return result;
    }

    // ───────────────────────────── 연구소 규칙 진입점(CheckRules6이 Lab 테마에서 부른다) ─────────────────────────────
    static void LabRules(DungeonRoomTemplateSO template, Model model, List<CraneRoute> cranes, List<Placed> traps, Sink sink)
    {
        var transits = TransitRoutes(model);
        bool noCrane = DungeonTemplateMeta.HasNoCraneTag(template);
        bool hall = template.name == LabServerHallName;
        var paths = cranes.Where(c => c.Path).ToList();
        var grapples = cranes.Where(c => !c.Path).ToList();

        // ── L1 경로 크레인 정확히 1개 + 이동 장치(크레인 1개 이상 규칙 v4-3 대신) ──
        sink.Rule = "Lab 경로 크레인";
        string exempt = "예외 꼬리표 NoCrane: " + string.Join("·", DungeonTemplateMeta.NoCraneAllowedNames.Where(n => n.StartsWith(DungeonPropCatalogSO.LabPrefix, StringComparison.Ordinal)));
        if (!noCrane && paths.Count == 0)
            sink.Firm($"경로 크레인(LabPathCrane)이 없습니다. 연구소 방은 방의 한쪽 끝(출입구 쪽)에서 반대쪽 끝까지 잇는 경로 크레인을 정확히 1개 둡니다(가로 방 좌↔우·세로 방 아래↔위·네모/L 대각 — DESIGN_V2 §3.8, {exempt}).");
        else if (!noCrane && paths.Count > 1)
            sink.Firm($"경로 크레인이 {paths.Count}개입니다. 연구소 방은 끝과 끝을 잇는 경로 크레인을 정확히 1개 둡니다(DESIGN_V2 §3.8).", 0, paths[1].Item.Index, paths[1].Item.Area.position);
        if (model.HasRegion)
            foreach (var path in paths.Where(p => p.Points.Count > 1))
            {
                float spanX = (path.Points.Max(p => p.x) - path.Points.Min(p => p.x)) / Mathf.Max(1, model.InteriorBox.width);
                float spanY = (path.Points.Max(p => p.y) - path.Points.Min(p => p.y)) / Mathf.Max(1, model.InteriorBox.height);
                if (Mathf.Max(spanX, spanY) < LabCraneSpanMin)
                    sink.Advice($"{path.Label}: 경로가 실내의 가로 {spanX * 100f:0}%·세로 {spanY * 100f:0}%만 가로지릅니다(방의 끝과 끝을 잇게 {LabCraneSpanMin * 100f:0}% 이상 권장 — DESIGN_V2 §3.8).",
                        0, path.Item.Index, path.Item.Area.position);
            }
        sink.Rule = "Lab 이동 장치";
        int pads = model.Items.Count(i => i.Entry != null && !string.IsNullOrEmpty(i.Entry.padHeightKey));
        if (!noCrane && transits.Count + grapples.Count + pads == 0)
        {
            string message = "경로 크레인 말고 이동 장치(견인 광선·그래플 노드·점프대)가 없습니다. 연구소 방은 층 이동 장치를 1개 이상 둡니다(광자 다리가 맡던 연결은 크레인·견인 광선·발판 — DESIGN_V2 §3.4, " + exempt + ").";
            if (template.sizeClass == DungeonRoomSize.Large) sink.Firm(message); else sink.Warn(message + "(작은 방이라 경고)");
        }

        // ── L2 그래플 노드 수 ──
        sink.Rule = "Lab 그래플 노드";
        if (grapples.Count > LabGrappleMax)
            sink.Firm($"그래플 노드(고정 크레인)가 {grapples.Count}개입니다. 연구소는 템플릿당 0~{LabGrappleMax}개로 줄입니다(층 이동은 경로 크레인·견인 광선·점프대 — DESIGN §7).",
                0, grapples[LabGrappleMax].Item.Index, grapples[LabGrappleMax].Item.Area.position);

        // ── L3 견인 광선 경로 ──
        sink.Rule = "Lab 광선";
        foreach (var t in transits)
        {
            Vector2Int? bad = null;
            foreach (var c in t.Cells.OrderBy(cell => cell.y).ThenBy(cell => cell.x))
                if (model.Blocked(c) || (model.HasRegion && !model.Region.Contains(c))) { bad = c; break; }
            if (bad is Vector2Int hit)
                sink.Firm($"{t.Label}: 견인 광선 칸 ({hit.x}, {hit.y})이 고체(지형·고체 Prop)·실내 밖입니다. 광선 길이(beamLength {t.Length})를 줄이거나 발사기를 옮기세요.", 0, t.Item.Index, hit, t.Cells);
            var front = t.Cells.Where(c => model.DoorZone.Contains(c) || model.StartBody.Contains(c)).OrderBy(c => c.y).ThenBy(c => c.x).Take(1).ToArray();
            if (front.Length > 0)
                sink.Warn($"{t.Label}: 광선 칸 ({front[0].x}, {front[0].y})이 출입구 앞·시작 위치를 지납니다(관에서 나오자마자 실려 갑니다).", 0, t.Item.Index, front[0]);
        }

        // ── L4 원격 방어 콘솔(3차 — 2차 귀환 송신기 규칙 자리, 6차: W1 방마다 무기 원격 콘솔 1개 이상·템플릿당 무기 1 + 지원 1까지, 7차: 전격 원격 2 삭제) ──
        sink.Rule = "Lab 원격 콘솔";
        var consoles = model.Items.Where(i => IsLabConsole(i.Prefab)).ToList();
        int ConsoleKindOf(Placed console) => Mathf.RoundToInt(SettingOr(console.Spawn, ConsoleKindKey, 0f));
        if (hall)
            foreach (var console in consoles)
                sink.Firm($"{console.Label}: 서버 홀에는 원격 콘솔을 두지 않습니다 — 홀에서는 방어 장치(게틀링·레이저포)를 ↑로 직접 씁니다(DESIGN_V3 §7).",
                    0, console.Index, console.Area.position);
        else
        {
            // 6차·7차: consoleKind 0·1 = 무기 원격 조종(서버 홀 장치), 3·4 = 1회용 지원(방어막 재생성·서버 회복) — 7차에 값 2를 지워 범위가 아니라 값 목록으로 가른다.
            // 지운 값 2·범위 밖 값은 어느 쪽에도 세지 않고 아래 종류 검사가 따로 알린다.
            var weapons = consoles.Where(c => IsLabWeaponConsoleKind(ConsoleKindOf(c))).ToList();
            var supports = consoles.Where(c => IsLabSupportConsoleKind(ConsoleKindOf(c))).ToList();
            bool w1 = DungeonTemplateMeta.IsFightTemplate(template);
            if (consoles.Count > LabConsoleMax)
                sink.Firm($"원격 콘솔이 {consoles.Count}개입니다. 템플릿당 최대 {LabConsoleMax}개(무기 원격 1 + 지원 1 — 6차).", 0, consoles[LabConsoleMax].Index, consoles[LabConsoleMax].Area.position);
            if (weapons.Count > LabWeaponConsoleMax)
                sink.Firm($"무기 원격 콘솔(게틀링·레이저포)이 {weapons.Count}개입니다. 템플릿당 {LabWeaponConsoleMax}개 — 다른 종류는 다른 방에 둡니다(6차).",
                    0, weapons[LabWeaponConsoleMax].Index, weapons[LabWeaponConsoleMax].Area.position);
            if (supports.Count > LabSupportConsoleMax)
                sink.Firm($"지원 콘솔(방어막 재생성·서버 회복)이 {supports.Count}개입니다. 템플릿당 {LabSupportConsoleMax}개(6차).",
                    0, supports[LabSupportConsoleMax].Index, supports[LabSupportConsoleMax].Area.position);
            if (w1 && weapons.Count == 0)
                sink.Firm($"W1 방에 무기 원격 콘솔 자리가 없습니다 — {LabConsole}(consoleKind 0 게틀링·1 레이저포 — 7차)을 1개 둡니다"
                    + "(9차: 생성 때 서버 홀을 뺀 방의 절반만 골라 실제로 세우는 자리라 어느 방이 뽑혀도 세울 수 있게 W1 방마다 하나 — 지원 콘솔 방어막·회복은 1회용이라 세지 않는다, "
                    + "출입구 띠에서 3칸 이상 떨어진 서는 면).");
            if (consoles.Count > 0 && !w1)
                sink.Warn($"{consoles[0].Label}: 원격 콘솔은 그 방을 제압한 뒤에만 쓰는 장치라 전투 방에 둡니다(시작 전용·보스 방에서는 쓰이지 않습니다).", 0, consoles[0].Index, consoles[0].Area.position);
        }
        string kindChoices = string.Join("·", Enumerable.Range(0, LabConsoleKindNames.Length).Where(IsLabConsoleKind).Select(k => $"{k} {LabConsoleKindNames[k]}"));
        foreach (var console in consoles)
        {
            int kind = ConsoleKindOf(console);
            // 7차(2026-12-02 사용자 — 전격 수류탄 방어 시설 삭제): 값 2는 지운 종류라 바꿀 값을 알려 준다(테마 폴더 템플릿·빌더는 엄격 오류).
            if (kind == LabRetiredConsoleKind)
                sink.Firm($"{console.Label}: 배치 설정 {ConsoleKindKey} {kind}는 7차에 삭제된 전격 수류탄 원격입니다 — 게틀링(0)·레이저포(1)로 바꾸세요(그 방의 무기 원격 콘솔).",
                    0, console.Index, console.Area.position);
            else if (!IsLabConsoleKind(kind))
                sink.Firm($"{console.Label}: 배치 설정 {ConsoleKindKey} {kind}가 쓸 수 있는 값({kindChoices})이 아닙니다.", 0, console.Index, console.Area.position);
            foreach (var door in model.Doors)
            {
                var area = console.Area;
                bool level = area.yMin <= door.floorY + DungeonDoor.Height && area.yMax - 1 >= door.floorY - 1;
                int gap = door.side == DungeonDoorSide.Right ? door.wallFaceX - area.xMax : area.xMin - door.wallFaceX;
                if (!level || gap < 0 || gap >= ObjectiveDoorClearance) continue;
                sink.Firm($"{console.Label}: 출입구 {door.spawnIndex + 1}번 앞({gap}칸)에 있습니다. 원격 콘솔은 출입구 실내 벽면에서 {ObjectiveDoorClearance}칸 이상 떨어진 서는 면에 둡니다(DESIGN_V3 §7).",
                    0, console.Index, area.position);
            }
        }

        // ── L5 상호작용 간격 ──
        LabInteractRules(model, sink);

        // ── L6 서버 홀 ──
        sink.Rule = "Lab 서버 홀";
        var hatches = model.Items.Where(i => LabIs(i.Prefab, HatchComponent, LabHatch)).ToList();
        var fields = model.Items.Where(i => LabIs(i.Prefab, FieldComponent, LabField)).ToList();
        var defenses = model.Items.Select(i => (item: i, kind: LabDefenseKindOf(i.Prefab))).Where(d => d.kind >= 0).ToList();
        foreach (var item in model.Items.Where(i => i.Prefab != null && Array.IndexOf(LabRetiredHallProps, i.Prefab.name) >= 0))
            sink.Firm($"{item.Label}: 2차에 지운 서버 홀 Prop입니다 — {DungeonPropCatalogSO.LabRetiredHint(item.Prefab.name)}(DESIGN_V2 §3.2·DESIGN_V3 §3.2).", 0, item.Index, item.Area.position);
        // 3차·7차: 그 밖의 지운 연구소 Prop(귀환 송신기·전격 수류탄 발사기 등)이 템플릿에 남아 있으면 무엇으로 바뀌었는지 알린다(카탈로그 항목은 Prefab을 지운 뒤 정리된다).
        foreach (var item in model.Items.Where(i => i.Prefab != null && Array.IndexOf(LabRetiredHallProps, i.Prefab.name) < 0 && Array.IndexOf(DungeonPropCatalogSO.LabRetiredPrefabs, i.Prefab.name) >= 0))
            sink.Firm($"{item.Label}: 연구소 2·3·7차에 지운 Prop입니다 — {DungeonPropCatalogSO.LabRetiredHint(item.Prefab.name)}.", 0, item.Index, item.Area.position);
        // 5차: 일반 전투 방(서버 홀·휴식 방 제외)에는 방어 장치·방어 필드를 1개쯤 둔다(Player가 직접 조종 — 없으면 권장 알림).
        if (!hall && DungeonTemplateMeta.IsFightTemplate(template) && !template.HasTag(DungeonRoomTags.Rest))
        {
            sink.Rule = "Lab 방어 시설";
            if (defenses.Count == 0)
                sink.Advice("방어 장치(게틀링 LabDefenseGatling·레이저포 LabDefenseLaser)가 없습니다 — 일반 전투 방마다 1개쯤(큰 방 2개까지, 종류는 방마다 섞어) 둡니다"
                    + "(5차 사용자 결정 — Player가 직접 조종해 그 방의 적을 쏜다).");
            if (fields.Count == 0)
                sink.Advice($"방어 필드({LabField})가 없습니다 — 일반 전투 방마다 1개쯤 둡니다(5차 사용자 결정 — 서버 홀에만 모으지 않는다).");
            sink.Rule = "Lab 서버 홀";
        }
        if (hall)
        {
            var exits = model.Items.Where(i => WavePrefabVisuals.IsDungeonExitSlot(i.Prefab)).ToList();
            if (exits.Count != 1) sink.Complete($"서버 홀에 출구 자리(DungeonExitSlot 5×6)가 {exits.Count}개입니다(1개 — 서버 겸 출구 문 LabServerGate가 서는 자리, DESIGN_V2 §3.2).");
            if (hatches.Count < LabHallHatchMin) sink.Complete($"서버 홀에 격리 해치({LabHatch})가 {hatches.Count}개입니다({LabHallHatchMin}개 이상 — 지상 2·공중 2, 습격대가 나오는 자리 DESIGN_V2 §7).");
            int ground = hatches.Count(h => Mathf.RoundToInt(SettingOr(h.Spawn, HatchKindKey, 0f)) == 0);
            if (hatches.Count > 0 && (ground < 2 || hatches.Count - ground < 2))
                sink.Advice($"서버 홀 격리 해치가 지상 {ground}·공중 {hatches.Count - ground}개입니다(배치 설정 {HatchKindKey} — 지상·공중 각 2개 이상 권장).");
            if (model.HasRegion)
                foreach (var exit in exits)
                {
                    float middle = model.InteriorBox.xMin + model.InteriorBox.width * .5f, center = exit.Area.xMin + exit.Area.width * .5f;
                    if (exit.Area.yMin != model.InteriorBox.yMin || Mathf.Abs(center - middle) > 3f)
                        sink.Advice($"{exit.Label}: 출구 자리(서버 겸 출구 문)는 홀 바닥 가운데 권장입니다(가운데 x {middle:0.#}, 지금 x {center:0.#} · 바닥 y {model.InteriorBox.yMin} — DESIGN_V2 §7).",
                            0, exit.Index, exit.Area.position);
                }
            if (fields.Count < LabHallFieldMin || fields.Count > LabHallFieldMax)
                sink.Advice($"서버 홀 방어 필드가 {fields.Count}개입니다(서버 둘레 엄호 돔 {LabHallFieldMin}~{LabHallFieldMax}개 권장 — 5차: 3차 값, 나머지는 일반 전투 방에 나눠 둔다).");
            // 3차: 서버 홀 방어 장치(DESIGN_V3 §3.3·§7) — 종류마다 1 이상(완성도), 사선은 권장. 7차(2026-12-02 사용자 — 전격 수류탄 방어 시설 삭제): 게틀링·레이저포 각 1 이상,
            // 권장 수는 전격 자리를 레이저포로 바꾼 게틀링 2·레이저포 2(5차 2·1·전격 1, 4차 4·2·2).
            var missing = Enumerable.Range(0, LabDefenseKindNames.Length).Where(k => defenses.All(d => d.kind != k)).Select(k => LabDefenseKindNames[k]).ToArray();
            if (missing.Length > 0)
                sink.Complete($"서버 홀 방어 장치가 모자랍니다: {string.Join("·", missing)} 없음(게틀링 LabDefenseGatling·레이저포 LabDefenseLaser 각 1개 이상 — "
                    + "원격 콘솔이 조종할 홀 장치, DESIGN_V3 §7·7차).");
            int[] advised = { LabHallGatlingAdvised, LabHallLaserAdvised };
            for (int k = 0; k < LabDefenseKindNames.Length; k++)
            {
                int count = defenses.Count(d => d.kind == k);
                if (count > 0 && count < advised[k])
                    sink.Advice($"서버 홀 방어 장치 {LabDefenseKindNames[k]}이(가) {count}기입니다({advised[k]}기 권장 — 7차: 전격 수류탄 발사기 자리를 레이저포로. "
                        + "9차: 원격 콘솔마다 홀 장치 한 대에 묶인다).");
                // 9차(2026-12-03 사용자 — 게틀링·레이저포를 1층·2층에 나눔): 장치 이름이 층(선 높이 순위 — DungeonGenerator.HallDevices, 1.5칸 넘게 높으면 다음 층)이라
                // 같은 종류 2기 이상이 한 층에만 있으면 원격 콘솔마다 연결된 장치를 층으로 구별할 수 없다.
                var rows = defenses.Where(d => d.kind == k).Select(d => d.item.Area.yMin).OrderBy(y => y).ToList();
                if (rows.Count >= 2 && rows[rows.Count - 1] - rows[0] <= 1)
                    sink.Advice($"서버 홀 {LabDefenseKindNames[k]} {rows.Count}기가 모두 같은 층(행 {rows[0]})입니다 — 종류마다 1층·2층에 나눠 둡니다"
                        + "(9차 사용자 결정 — 원격 콘솔마다 연결된 장치가 '1층 게틀링'처럼 층으로 구별된다).");
            }
            // 7차: 방어 장치가 모두 직선 사격(게틀링·레이저포)이라 전부 사선을 본다(포물선이던 전격 제외는 지웠다).
            if (model.HasRegion) LabDefenseSightRules(model, defenses.Select(d => d.item).ToList(), exits, hatches, sink);
        }
        else
            foreach (var item in hatches)
                sink.Warn($"{item.Label}: 격리 해치는 서버 홀 습격대 자리입니다(서버 홀 밖에서는 장식으로만 섭니다).", 0, item.Index, item.Area.position);

        // ── L7 포탑·방어 필드(포탑 묶음·간격은 v4-5·T10이 본다) ──
        sink.Rule = "Lab 포탑·방어 필드";
        var turrets = traps.Where(t => t.Prefab.GetComponent(TurretComponent) != null || t.Prefab.GetComponent(TurretMountComponent) != null || t.Name.StartsWith("LabTurret", StringComparison.Ordinal)).ToList();
        if (turrets.Count > 0 && fields.Count == 0)
            sink.Advice($"포탑 {turrets.Count}기가 있는데 방어 필드({LabField})가 없습니다. 포탑 사선에 방어 필드 엄호 자리를 1~2개 둡니다(DESIGN_V2 §7).", 0, turrets[0].Index, turrets[0].Area.position);
        if (!hall && fields.Count > 2)
            sink.Advice($"방어 필드가 {fields.Count}개입니다(일반 방 1~2개 권장 — DESIGN_V2 §7·5차).", 0, fields[2].Index, fields[2].Area.position);
        if (model.HasRegion)
            foreach (var field in fields)
            {
                float radius = SettingOr(field.Spawn, FieldRadiusKey, FieldRadiusDefault);
                var dome = FieldDome(field, radius);
                var solid = dome.Where(model.Blocked).OrderBy(c => c.y).ThenBy(c => c.x).ToList();
                if (solid.Count > 0)
                    sink.Warn($"{field.Label}: 방어 필드 돔(반지름 {radius:0.#}칸) 안 칸 ({solid[0].x}, {solid[0].y}) 등 {solid.Count}칸이 고체입니다 — 돔 안이 엄호 자리가 되게 비워 두세요(DESIGN_V2 §3.3).",
                        0, field.Index, solid[0], solid);
                int stands = dome.Count(c => !model.Blocked(c) && !model.Through(c) && model.Support(c + Vector2Int.down) && !field.Cells.Contains(c));
                if (stands < LabFieldStandsMin)
                    sink.Warn($"{field.Label}: 방어 필드 돔 안 서는 칸이 {stands}칸입니다({LabFieldStandsMin}칸 이상 — 발생기 양옆에 2칸씩 서는 바닥을 둡니다, DESIGN_V2 §7).",
                        0, field.Index, field.Area.position, dome);
            }

        // ── L8 레이저(광학 시험 사출기 — 공격 주기·간격) ──
        sink.Rule = "Lab 레이저";
        var lasers = traps.Where(t => t.Entry.danger == DungeonPropCatalogSO.Danger.Ray || t.Entry.danger == DungeonPropCatalogSO.Danger.WelderRows).ToList();
        if (lasers.Count > LabLaserMax)
            sink.Firm($"레이저가 {lasers.Count}개입니다. 연구소 방은 레이저를 최대 {LabLaserMax}개 둡니다(공격 주기 느리게·배치 덜 촘촘히 — DESIGN_V2 §3.7, 다른 위험은 포탑으로).",
                0, lasers[LabLaserMax].Index, lasers[LabLaserMax].Area.position, lasers.SelectMany(l => l.Cells));
        Vector2 Middle(Placed p) => new Vector2(p.Area.xMin + p.Area.width * .5f, p.Area.yMin + p.Area.height * .5f);
        for (int i = 0; i < lasers.Count; i++)
            for (int j = i + 1; j < lasers.Count; j++)
            {
                float distance = Vector2.Distance(Middle(lasers[i]), Middle(lasers[j]));
                if (distance >= LabLaserGap - 1e-4f) continue;
                sink.Firm($"레이저 {lasers[i].Label}와 {lasers[j].Label}가 {distance:0.#}칸 떨어져 있습니다({LabLaserGap:0}칸 이상 — DESIGN_V2 §3.7).",
                    0, lasers[j].Index, lasers[j].Area.position, lasers[i].Cells.Concat(lasers[j].Cells));
            }
        foreach (var laser in lasers)
        {
            float idle = SettingOr(laser.Spawn, LaserIdleKey, LaserIdleDefault);
            if (idle < LabLaserIdleMin - 1e-4f)
                sink.Warn($"{laser.Label}: 대기 시간({LaserIdleKey}) {idle:0.##}초 < {LabLaserIdleMin:0.#}초 — 연구소 레이저는 공격 주기를 느리게 둡니다(DESIGN_V2 §3.7).", 0, laser.Index, laser.Area.position);
        }
        if (lasers.Count == 2 && !string.IsNullOrEmpty(lasers[0].Entry.phaseKey) && lasers[0].Entry.phaseKey == lasers[1].Entry.phaseKey)
        {
            float a = SettingOr(lasers[0].Spawn, lasers[0].Entry.phaseKey, 0f), b = SettingOr(lasers[1].Spawn, lasers[1].Entry.phaseKey, 0f);
            if (Mathf.Abs(a - b) < .5f)
                sink.Advice($"레이저 두 대의 시작 위상({lasers[0].Entry.phaseKey} {a:0.##}·{b:0.##})이 거의 같습니다 — 엇갈려 쏘게 위상을 벌리세요(DESIGN_V2 §3.7).", 0, lasers[1].Index, lasers[1].Area.position);
        }

        // ── L9 바닥 Prop 사이 통로(권장 — DESIGN_V2 §2·§7) ──
        sink.Rule = "Lab 바닥 통로";
        foreach (var row in model.Items.Where(IsFloorBody).GroupBy(i => i.Area.yMin))
        {
            var sorted = row.OrderBy(i => i.Area.xMin).ToList();
            for (int k = 0; k + 1 < sorted.Count; k++)
            {
                var a = sorted[k];
                var b = sorted[k + 1];
                if (b.Area.xMin - a.Area.xMax != 1) continue;
                var gap = new Vector2Int(a.Area.xMax, a.Area.yMin);
                if (!model.Support(gap + Vector2Int.down)) continue;   // 낭떠러지 틈은 통로가 아니다
                sink.Advice($"{a.Label}와 {b.Label} 사이 바닥 틈이 1칸입니다(칸 {gap.x}, {gap.y}) — 바닥 Prop은 붙이거나 2칸 이상 띄워 통로를 둡니다(몸 폭 2칸, DESIGN_V2 §2).", 0, b.Index, gap);
            }
        }
    }

    // L6: 서버 홀 게틀링·레이저포의 사선(DESIGN_V3 §3.3) — 서버(출구 자리 가운데)를 장치마다, 격리 해치(차지 칸 가운데)를 장치 하나 이상이 고체(지형·고체 Prop) 없는 사선으로
    // 볼 수 있어야 한다(권장 — OneWay·장식은 사선을 막지 않는다). 5차: 장치가 360도로 돌아 조준 각도(휴식 방향 ±한계)는 보지 않는다.
    static void LabDefenseSightRules(Model model, List<Placed> aimed, List<Placed> exits, List<Placed> hatches, Sink sink)
    {
        if (aimed.Count == 0) return;
        var weapons = aimed.Select(item => (item, muzzle: LabDefenseMuzzle(item))).ToList();
        Vector2 Center(Placed p) => new Vector2(p.Area.xMin + p.Area.width * .5f, p.Area.yMin + p.Area.height * .5f);
        foreach (var exit in exits)
            foreach (var weapon in weapons)
            {
                if (LabSightClear(model, weapon.muzzle, Center(exit))) continue;
                sink.Advice($"{weapon.item.Label}: 서버(출구 자리 가운데)까지 사선이 고체에 막힙니다 — 게틀링·레이저포는 서버가 트여 보이는 자리에 둡니다(DESIGN_V3 §7).",
                    0, weapon.item.Index, weapon.item.Area.position);
            }
        foreach (var hatch in hatches)
        {
            if (weapons.Any(weapon => LabSightClear(model, weapon.muzzle, Center(hatch)))) continue;
            sink.Advice($"{hatch.Label}: 이 격리 해치까지 사선이 트인 게틀링·레이저포가 없습니다(고체에 막힘 — DESIGN_V3 §7 '습격 해치와 사선').",
                0, hatch.Index, hatch.Area.position);
        }
    }

    // 방어 장치의 총구(템플릿 좌표): Prefab Visual/Pivot/Muzzle을 배치 회전대로 돌린 점. 없으면(신규 장치 도구 실행 전) 차지 칸 윗줄 가운데(윗변 − 0.5).
    static Vector2 LabDefenseMuzzle(Placed item)
    {
        var prefab = item.Prefab;
        var tip = prefab.transform.Find("Visual/Pivot/Muzzle");
        if (tip == null) return new Vector2(item.Base.xMin + item.Base.width * .5f, item.Base.yMax - .5f);
        var rotation = Quaternion.Euler(0f, 0f, item.Rotation * 90f);
        return item.Root + (Vector2)(rotation * prefab.transform.worldToLocalMatrix.MultiplyPoint3x4(tip.position));
    }

    // 사선: 0.25칸 간격 표본(양 끝 제외)이 고체(지형·고체 Prop)에 막히지 않음(정적 검사기 sight_clear와 같다).
    static bool LabSightClear(Model model, Vector2 a, Vector2 b)
    {
        int n = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / .25f));
        for (int k = 1; k < n; k++)
            if (model.Blocked(Vector2Int.FloorToInt(Vector2.Lerp(a, b, k / (float)n)))) return false;
        return true;
    }

    // L9 바닥 Prop: 바닥 설치(Mount.Floor) 파괴형·상호작용·함정·플랫폼·장식(점프대 같은 장치·이동 장치·표식·자리 표식은 뺀다).
    static bool IsFloorBody(Placed item)
    {
        var entry = item.Entry;
        if (item.Marker || item.Objective || entry == null || entry.mount != DungeonPropCatalogSO.Mount.Floor) return false;
        return entry.kind == DungeonPropCatalogSO.Kind.Destructible || entry.kind == DungeonPropCatalogSO.Kind.Interactive || entry.kind == DungeonPropCatalogSO.Kind.Trap
            || entry.kind == DungeonPropCatalogSO.Kind.Platform || entry.kind == DungeonPropCatalogSO.Kind.Decoration;
    }

    // L7 방어 필드 돔 칸: 발생기 받침 가운데 바닥(아랫줄 아랫변)을 중심으로 반지름 radius 반구 — 칸 중심이 반지름 안인 칸(DESIGN_V2 §3.3 '발사기 위 바닥 가운데를 중심으로 반구 돔').
    static HashSet<Vector2Int> FieldDome(Placed field, float radius)
    {
        var center = new Vector2(field.Base.xMin + field.Base.width * .5f, field.Base.yMin);
        var cells = new HashSet<Vector2Int>();
        for (int x = Mathf.FloorToInt(center.x - radius) - 1; x <= Mathf.FloorToInt(center.x + radius) + 1; x++)
            for (int y = field.Base.yMin; y <= Mathf.FloorToInt(field.Base.yMin + radius); y++)
                if (Vector2.Distance(new Vector2(x + .5f, y + .5f), center) <= radius) cells.Add(new Vector2Int(x, y));
        return cells;
    }

    // ── L5: 연구소 상호작용 Prop의 사용 지점 간격(CheckV2의 기본 시설 간격 규칙과 같은 값 — 기본 시설·자리 표식끼리는 CheckV2가 본다) ──
    static void LabInteractRules(Model model, Sink sink)
    {
        sink.Rule = "Lab 상호작용 간격";
        var points = new List<(Placed owner, string what, Vector2 point, bool lab, bool crane)>();
        foreach (var item in model.Items)
        {
            var prefab = item.Prefab;
            if (item.Marker || prefab == null) continue;
            if (DungeonCranePaths.IsCrane(prefab))
            {
                points.Add((item, " 붙기 반경 중심", DungeonCranePaths.HangCenter(DungeonCranePaths.HangFeet(prefab, item.Root)), false, true));
                // 2차: 경로 크레인(LabPathCrane)은 끝 도크도 붙기·호출 지점이다(CheckV2 시설 간격과 같은 양 끝 도크).
                if (DungeonCranePaths.IsPathCrane(prefab))
                {
                    var feet = DungeonCranePaths.Feet(prefab, item.Root, item.Spawn.deviceSettings);
                    if (feet.Count >= 2) points.Add((item, " 끝 도크 붙기 반경 중심", DungeonCranePaths.HangCenter(feet[feet.Count - 1]), false, true));
                }
                continue;
            }
            if (item.Objective)
            {
                points.Add((item, "", new Vector2(item.Base.xMin + item.Base.width * .5f, item.Base.yMin + .75f), false, false));
                continue;
            }
            // 텔레포트(3차 연구소 Variant LabTeleportPad 포함 — 시설 컴포넌트 DungeonTeleporter)·수리대는 기본 시설 지점.
            string facility = WavePrefabVisuals.DungeonFacilityName(prefab);
            if (facility == Teleporter) { points.Add((item, "", item.Root + new Vector2(0f, TeleporterBodyLift), false, false)); continue; }
            if (facility == Repair) { points.Add((item, "", item.Root, false, false)); continue; }
            if (facility != null) continue;
            bool interactive = (item.Entry != null && item.Entry.kind == DungeonPropCatalogSO.Kind.Interactive) || prefab.GetComponentInChildren<FacilityInteractPoint>(true) != null;
            if (!interactive) continue;
            foreach (var (what, point) in LabInteractPoints(item)) points.Add((item, what, point, true, false));
        }
        var reported = new HashSet<(int, int)>();
        for (int i = 0; i < points.Count; i++)
            for (int j = i + 1; j < points.Count; j++)
            {
                var a = points[i];
                var b = points[j];
                if ((!a.lab && !b.lab) || a.owner == b.owner) continue;
                float distance = Vector2.Distance(a.point, b.point);
                if (distance >= InteractSpacing || !reported.Add((Mathf.Min(a.owner.Index, b.owner.Index), Mathf.Max(a.owner.Index, b.owner.Index)))) continue;
                string message = $"상호작용 {a.owner.Label}{a.what}와 {b.owner.Label}{b.what}의 사용 지점이 {distance:0.#}칸으로 가깝습니다({InteractSpacing:0.#}칸 이상).";
                if (a.crane || b.crane) sink.Warn(message + " 그 장치의 키 안내가 뜨는 동안에는 크레인에 붙지 않습니다.", 0, a.owner.Index, Vector2Int.FloorToInt(a.point));
                else sink.Firm(message + " 상호작용 키(↑)가 어느 장치를 잡을지 정해지지 않습니다.", 0, a.owner.Index, Vector2Int.FloorToInt(a.point));
            }
        foreach (var labPoint in points.Where(candidate => candidate.lab))
            foreach (var door in model.Doors)
            {
                float toStand = Vector2.Distance(labPoint.point, new Vector2(DoorStandX(door), door.floorY + DungeonCranePaths.BodyLift));
                if (toStand >= InteractSpacing) continue;
                sink.Firm($"{labPoint.owner.Label}{labPoint.what}: 사용 지점이 출입구 {door.spawnIndex + 1}번 서는 자리와 {toStand:0.#}칸입니다({InteractSpacing:0.#}칸 이상 — 관에서 나오자마자 키가 잡히지 않게).",
                    0, labPoint.owner.Index, Vector2Int.FloorToInt(labPoint.point));
            }
    }

    // 연구소 상호작용 Prop의 사용 지점: Prefab 안 FacilityInteractPoint(트리거 상자 중심)를 배치 회전대로 돌린 점(CheckV2 InteractPoints + 회전).
    // 없으면(아트 도구가 아직 Interact를 만들지 않음) 점유 칸 바닥에 선 몸 중심(아랫줄 가운데 + 0.75).
    static List<(string what, Vector2 point)> LabInteractPoints(Placed item)
    {
        var result = new List<(string, Vector2)>();
        var prefab = item.Prefab;
        var toRoot = prefab.transform.worldToLocalMatrix;
        var rotation = Quaternion.Euler(0f, 0f, item.Rotation * 90f);
        foreach (var point in prefab.GetComponentsInChildren<FacilityInteractPoint>(true))
        {
            var world = point.TryGetComponent<BoxCollider2D>(out var area) ? point.transform.TransformPoint(area.offset) : point.transform.position;
            Vector2 local = rotation * toRoot.MultiplyPoint3x4(world);
            result.Add((point.gameObject == prefab ? "" : " " + point.name, item.Root + local));
        }
        if (result.Count == 0) result.Add(("", new Vector2(item.Base.xMin + item.Base.width * .5f, item.Base.yMin + .75f)));
        return result;
    }
}
