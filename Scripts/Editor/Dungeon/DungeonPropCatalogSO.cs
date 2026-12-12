using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 던전 Prop 규칙 카탈로그(6차 T17 — Editor 전용 SO 하나, 정본 에셋 <see cref="AssetPath"/>).
/// Wave 격자 Tool·던전 템플릿 편집기(팔레트 한글 이름·종류 묶음·허용 회전·설치면·길이 설정형 칸 점유)와
/// 단일 검사기(DungeonTemplateValidation)·템플릿 빌더(DungeonTemplateBuilder)가 같은 표를 읽는다.
/// 예전에는 빌더 PropRules·편집기 TrapPrefabNames·작업 폴더 check_templates.py PROPS에 같은 표가 나뉘어 있었다.
/// - 열쇠는 Prefab 이름(빌더 사양의 prefab 문자열과 같다). prefab 참조는 생성 도구(tools/Unity/DungeonPropCatalogSetup.cs)가 이름으로 채운다.
/// - 에셋이 아직 없으면 <see cref="DefaultEntries"/>(초기값)로 만든 메모리 사본을 쓴다(검사·Tool은 그대로 동작한다). 초기값은 생성 도구가 에셋을 처음 만들 때만 쓰며,
///   그 뒤의 정본은 에셋이다(Inspector에서 고친다).
/// - 새 Prop을 만들면 Prefab(루트 DungeonProp + WaveEnvironmentTool) 다음에 이 카탈로그에 한 줄을 더한다(생성 도구 Run이 없는 항목을 추정값으로 더하고 알린다).
/// - 연구소(Lab 테마, 2026-11-30 광학병기훈련 연구소 리메이크): 연구소 Prop 시드(<see cref="LabEntries"/>),
///   Lab 테마 금지 목록(<see cref="LabForbiddenPrefabs"/>), 도달성 검사의 이동 장치(<see cref="Transit"/> — 견인 광선), 받침 고체 줄 수(baseRows).
///   옛 광학 테마(OpticalLab)의 '목표 자리 생략' 특례(omitObjectiveSlots)는 없앴다.
///   2차(2026-12-01, DESIGN_V2.md §3·§7): 서버 코어·귀환 수신기·연구동 기밀문·방어판·광자 다리·샘플 보관 장치 항목을 지우고(<see cref="LabRetiredPrefabs"/> — 생성 도구가 에셋에서 정리),
///   서버 겸 출구 문 LabServerGate(출구 자리 전용 실물 — 템플릿에 직접 두지 않음)·방어 필드 LabShieldField(2×1)·연구소 경로 크레인 LabPathCrane(경로 크레인 Variant — 방마다 1개)을 더했다.
///   포탑은 3×3, 목표 자리 표식은 Lab 테마 금지(W1 목표 = 방 제압).
///   3차(2026-12-01, DESIGN_V3.md §3·§5·§7): 귀환 송신기 LabReturnBeacon을 지우고(<see cref="LabRetiredPrefabs"/>), 원격 방어 콘솔 LabRemoteConsole(2×2 바닥 — consoleKind)·
///   서버 홀 방어 장치 LabDefenseGatling·LabDefenseLaser(3×3)·LabDefenseEmp(3×2 — 7차에 삭제)·연구소 텔레포트 중계기 LabTeleportPad(6×4 — DungeonTeleportPad Variant,
///   Lab 테마는 원본 텔레포트를 금지)를 더했다. 포탑은 받침(PropTurretMount — 포탑 Enemy를 냄)이라 배치 설정·위상 키가 없다.
///   4차(2026-12-02): 파괴형 충돌 None(사용자 결정), 방어 필드 토글(배치 키 fieldRadius만)·방어 장치 무한 사용·서버 홀 권장 수(게틀링 4·레이저포 2·전격 2·방어 필드 6~8)를 안내 문구에 반영했다.
///   5차(같은 날 — 사용자: '방어막과 서버 방어 시설을 한군데 모으지 말고 없는 방에도'): 방어 장치 3종은 서버 홀 전용이 아니다(일반 전투 방마다 1개쯤 — Player가 장치에서 직접 조종,
///   360도 회전) — 표시 이름에서 '(서버 홀)'을 빼고, 서버 홀 권장 수를 3차 값(게틀링 2·레이저포 1·전격 1·방어 필드 2~4)으로 되돌린 안내 문구로 바꿨다.
///   6차(같은 날 — 사용자: '서버를 지키는 원격 조종 콘솔을 템플릿 방에 최소 하나씩'): 원격 콘솔 안내를 W1 방마다 무기 원격 1개 이상·템플릿당 2개(무기 1 + 지원 1)·
///   W1 분포 게틀링 6·레이저 5·전격 5·방어막 1·회복 1로 바꿨다(검사 규칙 L4).
///   7차(같은 날 — 사용자: '수류탄 방어시설은 이제 삭제하고, 그 자리를 게틀링건이나 레이져포로'): 전격 수류탄 발사기 LabDefenseEmp 시드를 지우고 <see cref="LabRetiredPrefabs"/>에 넣었다
///   (생성 도구가 Prefab이 지워진 항목을 에셋에서 정리하고, 빌더·검사기는 남은 배치를 게틀링·레이저포로 바꾸라고 알린다). 원격 콘솔 안내에서 전격 원격(consoleKind 2)을 빼고
///   W1 분포를 게틀링 11·레이저포 10·방어막 1·회복 1로, 레이저포 안내의 서버 홀 수를 2기로 바꿨다.
/// - 폐광(Mine 테마, 2026-12-09 폐광 2차 재설계 R5): 폐광 템플릿은 폐광 Variant(경로·고정 크레인·갱도 출입구)를 쓰므로 원본 크레인·관 출입구와 연구소 Prop을 금지한다
///   (<see cref="MineForbiddenPrefabs"/> — 템플릿 편집기 팔레트에서도 숨는다). 폐광 Prop은 Lab 금지 목록(기본 테마 시드 전부)에 이미 든다.
/// - 최종훈련(Summit 테마, 2026-12-08 — 시설 최상층): 최종훈련 Prop 시드(<see cref="SummitEntries"/> — 이동·고정 크레인·텔레포트·출구 문은 원본 Variant,
///   출구 문·샘플 보관 장치 실물은 템플릿에 두지 않음. 2차 2026-12-10: 장식·파괴형을 훈련 시설 Prop으로 바꾸고 옛 4종은 <see cref="SummitRetiredPrefabs"/>)와 Summit 테마 금지 목록(<see cref="SummitForbiddenPrefabs"/> — Summit Prop·공용 항목·목표 자리 표식(샘플 자리)·공용 함정만 허용)을 더했다.
/// </summary>
public sealed class DungeonPropCatalogSO : ScriptableObject
{
    public const string AssetPath = "Assets/Data/Dungeon/DungeonPropCatalog.asset";

    /// <summary>빌더 종류(검사 규칙이 쓴다). 순서를 바꾸지 않는다(직렬화 값).</summary>
    public enum Kind { Decoration, Platform, Destructible, Trap, Anchor, Mobility, Interactive, Objective, Marker, Device, Door }
    /// <summary>설치면: Floor 아래 받침 · Wall 옆 벽 · Ceiling 위 지형 · Span 한쪽 끝 이상 천장 · Any · Back 뒤 벽(아랫줄 밑 가운데 2칸 받침) · Rot 회전으로 면(0 바닥·2 천장·1/3 벽).</summary>
    public enum Mount { Floor, Wall, Ceiling, Span, Any, Back, Rot }
    /// <summary>검사용 충돌: None · Solid(차지 칸 전부 고체) · OneWay(윗줄 통과 발판) · Base(아랫줄 고체 받침).</summary>
    public enum Collision { None, Solid, OneWay, Base }
    /// <summary>
    /// 함정 위험 범위 모양(빌더 DangerCells와 같은 계산). 순서·값을 바꾸지 않는다(에셋에 int로 저장).
    /// 7차(DESIGN_V7 V1): 값 5는 옛 폐자재 슈트 ChuteDown(열마다 아래로 광선)의 이름만 DropBlock으로 바꿨다 — 낙석 구조물의 강체 블록(가장 높은 고체 받침에서 모든 열이 멈춤, OneWay는 받침이 아님).
    /// 값 7 OreDrop(폐광 3차 누락 보완 A5): 폐광 낙석의 광석 덩이 — 차지 열 ± 1열이 열마다 첫 고체 칸 앞 또는 레일 칸까지(OneWay는 지나감).
    /// </summary>
    public enum Danger { None, Circle, Ray, Stroke, WelderRows, DropBlock, TopRow, OreDrop }
    /// <summary>팔레트 묶음(장식·플랫폼·파괴·함정·시설·표식).</summary>
    public enum Group { Decoration, Platform, Breakable, Trap, Facility, Marker, Other }
    public static readonly string[] GroupLabels = { "장식", "플랫폼", "파괴", "함정", "시설", "표식", "기타" };
    public const int Rotation0 = 1, Rotation0And180 = 1 | 4, RotationAll = 15;
    /// <summary>
    /// 도달성 검사(DungeonTemplateValidation 도달성 v4-2)에서 장치가 만드는 이동. 순서·값을 바꾸지 않는다(에셋에 int로 저장).
    /// Beam = 견인 광선(회전 방향 0 위·1 왼쪽·2 아래·3 오른쪽으로 발사기 옆 칸부터 길이만큼, 폭 = 발사기 긴 변 — 들어간 몸을 끝까지 실어 나름). 차지 칸은 늘지 않는다.
    /// Bridge(값 2) = 옛 광자 다리 — 연구소 2차(2026-12-01)에 장치를 지웠다. 값만 남기고(에셋 int 호환) 검사는 이동 장치로 보지 않는다(다시 쓰지 않는다).
    /// </summary>
    public enum Transit { None, Beam, Bridge }
    /// <summary>연구소 테마 폴더 이름(Assets/Data/Dungeon/Templates/Lab)과 연구소 Prefab 이름 머리.</summary>
    public const string LabTheme = "Lab", LabPrefix = "Lab";

    [Serializable]
    public sealed class Entry
    {
        [Tooltip("Prefab 이름(빌더 사양·검사의 열쇠). Prefab 이름을 바꾸면 함께 고친다.")] public string prefabName = "";
        [Tooltip("생성 도구가 이름으로 채우는 Prefab 참조(확인용).")] public GameObject prefab;
        [Tooltip("격자 Tool 팔레트에 보일 한글 이름.")] public string displayName = "";
        public Kind kind;
        public Mount mount = Mount.Any;
        public Collision collision;
        [Tooltip("차지 칸(회전 전). 생성 도구가 Prefab의 WaveEnvironmentTool 점유 칸과 맞춘다.")] public Vector2Int size = Vector2Int.one;
        [Tooltip("허용 회전 비트(1 = 0°, 2 = 90°, 4 = 180°, 8 = 270° — 0이면 제한 없음). R 키는 허용 회전만 돈다.")] public int allowedRotations = Rotation0;
        [Tooltip("빌더 문자 지도 글자.")] public string letter = "?";
        [Tooltip("길이 설정 키(왼쪽 변 고정 · 오른쪽으로 늘어남 — 늘어난 칸도 같은 칸 규칙에 든다). 없으면 비움.")] public string lengthKey = "";
        [Tooltip("중력형 파괴 Prop(중력형 위에 쌓지 않는다).")] public bool gravity;
        public Danger danger;
        [Tooltip("위험 범위 설정 키(톱날 length · 피스톤 stroke). 비면 기본값만 쓴다.")] public string dangerKey = "";
        [Tooltip("위험 범위 기본값(설정 키 값이 없을 때) — 원 반지름·뻗는 칸 수.")] public float dangerBase;
        [Tooltip("위험 원에 더하는 값(톱날 날 반지름).")] public float dangerExtra;
        [Tooltip("함정 묶음 위상 설정 키(일정하게 늘어야 한다 — 파도).")] public string phaseKey = "";
        [Tooltip("레이저 예고(충전) 설정 키. 던전 템플릿은 0.5초 이상.")] public string warningKey = "";
        public float warningDefault;
        [Tooltip("점프대 높이 배율 설정 키(도달성 검사).")] public string padHeightKey = "";
        public float padHeightDefault;
        [Tooltip("천장 설치(Mount.Ceiling)를 차지 칸 윗줄 위로 최대 몇 칸까지 찾는지(사슬로 매다는 Prop — 사이 칸은 비어 있어야 함). 0이면 바로 위(기존).")]
        public int ceilingReach;
        [Tooltip("끄면 템플릿에 직접 두지 않는 실물(목표 SO가 세운다 — 검사 오류·템플릿 편집기 팔레트에서 숨김).")] public bool templateAllowed = true;
        [Tooltip("충돌 Base의 고체 줄 수(아랫줄부터 — 0·1 = 1줄).")] public int baseRows;
        [Tooltip("도달성 검사의 이동 장치(견인 광선 Beam — Bridge는 지운 광자 다리라 쓰지 않는다). 차지 칸은 늘지 않는다.")] public Transit transit;
        [Tooltip("이동 길이 설정 키(견인 광선 beamLength).")] public string transitKey = "";
        [Tooltip("이동 길이 기본값(설정 키 값이 없을 때, 칸).")] public float transitDefault;
        [TextArea(1, 3)] public string note = "";

        public Group Group => kind switch
        {
            Kind.Decoration or Kind.Anchor => Group.Decoration,
            Kind.Platform => Group.Platform,
            Kind.Destructible => Group.Breakable,
            Kind.Trap => Group.Trap,
            Kind.Mobility or Kind.Interactive or Kind.Device or Kind.Door => Group.Facility,
            Kind.Objective or Kind.Marker => Group.Marker,
            _ => Group.Other,
        };
        public char Letter => string.IsNullOrEmpty(letter) ? '?' : letter[0];
        public bool HasLength => !string.IsNullOrEmpty(lengthKey);
        /// <summary>충돌 Base의 고체 줄 수(최소 1).</summary>
        public int BaseRows => Mathf.Max(1, baseRows);
        public bool Allows(int rotation) => (allowedRotations & (1 << Normalize(rotation))) != 0 || allowedRotations == 0;
        /// <summary>허용 회전 중 from 다음(반시계 90°씩) 회전. 허용 회전이 하나뿐이면 그것.</summary>
        public int NextAllowed(int from)
        {
            for (int step = 1; step <= 4; step++)
            {
                int next = Normalize(from + step);
                if (Allows(next)) return next;
            }
            return Normalize(from);
        }
        public int FirstAllowed(int preferred)
        {
            if (Allows(preferred)) return Normalize(preferred);
            for (int r = 0; r < 4; r++) if (Allows(r)) return r;
            return 0;
        }
        public Entry Clone() => (Entry)MemberwiseClone();
    }

    [Serializable]
    public sealed class ThemeRule
    {
        [Tooltip("템플릿 폴더 이름(Assets/Data/Dungeon/Templates/<테마>).")] public string theme = "";
        [Tooltip("이 테마 템플릿에 둘 수 없는 Prefab 이름(검사 오류·템플릿 편집기 팔레트에서 숨김).")] public string[] forbiddenPrefabs = Array.Empty<string>();
        [TextArea(1, 3)] public string reason = "";
    }

    public List<Entry> entries = new List<Entry>();
    public List<ThemeRule> themes = new List<ThemeRule>();
    [Tooltip("던전 템플릿 편집기 팔레트에서 숨길 Prefab 이름(템플릿에 쓰지 않는 Wave 장치·튜토리얼 부품).")]
    public string[] hiddenInTemplateTool = Array.Empty<string>();

    [NonSerialized] private Dictionary<string, Entry> byName;
    private void OnEnable() => byName = null;
    private void OnValidate() => byName = null;

    public static int Normalize(int rotation) => ((rotation % 4) + 4) % 4;

    public Entry Find(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (byName == null)
        {
            byName = new Dictionary<string, Entry>(StringComparer.Ordinal);
            foreach (var entry in entries ?? new List<Entry>())
                if (entry != null && !string.IsNullOrEmpty(entry.prefabName) && !byName.ContainsKey(entry.prefabName)) byName[entry.prefabName] = entry;
        }
        return byName.TryGetValue(name, out var found) ? found : null;
    }
    public Entry Find(GameObject prefab) => prefab == null ? null : Find(prefab.name);
    /// <summary>테마 금지 목록에 있으면 true(이유 포함).</summary>
    public bool Forbidden(string theme, string prefabName, out string reason)
    {
        reason = null;
        if (string.IsNullOrEmpty(theme) || string.IsNullOrEmpty(prefabName)) return false;
        foreach (var rule in themes ?? new List<ThemeRule>())
        {
            if (rule == null || !string.Equals(rule.theme, theme, StringComparison.Ordinal) || rule.forbiddenPrefabs == null) continue;
            if (Array.IndexOf(rule.forbiddenPrefabs, prefabName) < 0) continue;
            reason = string.IsNullOrWhiteSpace(rule.reason) ? $"{theme} 테마 금지 목록" : rule.reason.Trim();
            return true;
        }
        return false;
    }
    public bool HiddenInTemplateTool(GameObject prefab) => prefab != null && hiddenInTemplateTool != null && Array.IndexOf(hiddenInTemplateTool, prefab.name) >= 0;
    public IEnumerable<string> Names(Kind kind) => (entries ?? new List<Entry>()).Where(e => e != null && e.kind == kind).Select(e => e.prefabName);

    // ───────── 공용 접근 ─────────
    private static DungeonPropCatalogSO asset, fallback;
    /// <summary>정본 에셋(없으면 초기값 메모리 사본).</summary>
    public static DungeonPropCatalogSO Active
    {
        get
        {
            if (asset == null) asset = AssetDatabase.LoadAssetAtPath<DungeonPropCatalogSO>(AssetPath);
            if (asset != null) return asset;
            if (fallback == null)
            {
                fallback = CreateDefault();
                fallback.hideFlags = HideFlags.HideAndDontSave;
            }
            return fallback;
        }
    }
    /// <summary>에셋이 없어 초기값 사본을 쓰는 중이면 true(생성 도구 DungeonPropCatalogSetup.Run을 아직 돌리지 않음).</summary>
    public static bool UsingFallback => Active == fallback;
    /// <summary>프로젝트가 바뀌면(에셋 생성·재가져오기) 다시 읽는다.</summary>
    public static void Invalidate()
    {
        if (asset != null) asset.byName = null;
        asset = null;
    }
    public static Entry Lookup(GameObject prefab) => Active.Find(prefab);
    public static Entry Lookup(string name) => Active.Find(name);
    /// <summary>prefab을 rotation으로 둘 수 있는지(카탈로그에 없으면 모든 회전).</summary>
    public static bool RotationAllowed(GameObject prefab, int rotation) => Lookup(prefab)?.Allows(rotation) ?? true;
    /// <summary>R 키: 허용 회전 중 다음 회전(카탈로그에 없으면 +1).</summary>
    public static int NextRotation(GameObject prefab, int from) => Lookup(prefab)?.NextAllowed(from) ?? Normalize(from + 1);
    /// <summary>브러시를 바꿀 때 지금 회전이 허용되지 않으면 첫 허용 회전.</summary>
    public static int FitRotation(GameObject prefab, int rotation) => Lookup(prefab)?.FirstAllowed(rotation) ?? Normalize(rotation);
    /// <summary>팔레트·상세에 보일 이름(한글 이름 · 없으면 Prefab 이름).</summary>
    public static string DisplayName(GameObject prefab)
    {
        if (prefab == null) return "참조 없음";
        var entry = Lookup(prefab);
        return entry != null && !string.IsNullOrWhiteSpace(entry.displayName) ? entry.displayName : prefab.name;
    }
    public static Group GroupOf(GameObject prefab) => Lookup(prefab)?.Group ?? Group.Other;

    /// <summary>
    /// 설치면 판정(빌더 Inspect의 Mount 규칙과 같은 정의). cells = 차지 칸(늘어난 칸 포함), terrainSolid = 지형 고체, blocked = 지형 + 고체 Prop,
    /// support = 받침(지형·고체 Prop·지형 OneWay·Prop 윗면). 문제가 없으면 null. 뒤 벽(Back)은 자리 표식 검사가 따로 본다(여기서도 같은 규칙).
    /// </summary>
    public static string MountProblem(Entry entry, RectInt cells, int rotation, Func<Vector2Int, bool> terrainSolid, Func<Vector2Int, bool> blocked, Func<Vector2Int, bool> support)
    {
        if (entry == null) return null;
        int x0 = cells.xMin, y0 = cells.yMin, w = cells.width, h = cells.height;
        int steps = Normalize(rotation);
        switch (entry.mount)
        {
            case Mount.Floor:
                for (int x = x0; x < x0 + w; x++)
                    if (!support(new Vector2Int(x, y0 - 1))) return $"바닥에 서는 Prop인데 아래 칸 ({x}, {y0 - 1})이 받침(지형·고체 Prop·OneWay)이 아닙니다";
                return null;
            case Mount.Wall:
            {
                char side = MountSide(cells, terrainSolid);
                if (side == '\0') return "벽에 붙는 Prop인데 옆이 벽(지형)이 아닙니다";
                if (entry.danger == Danger.WelderRows && (side == 'L' && steps != 0 || side == 'R' && steps != 2))
                    return "용접 팔은 왼쪽 벽이면 회전 0(오른쪽으로 발사), 오른쪽 벽이면 회전 2(왼쪽으로 발사)입니다";
                return null;
            }
            case Mount.Ceiling:
                if (entry.ceilingReach > 0)
                {
                    // 7차 V1: 사슬로 매다는 Prop(낙석 구조물) — 차지 칸 윗줄 위로 최대 ceilingReach칸 안에서 열마다 천장(지형)을 찾는다.
                    // 모든 열이 같은 높이에서 만나야 하고(평평한 천장 — 호이스트 레일), 그 사이(사슬 칸)가 고체 Prop이 아니어야 하며, 사슬 칸이 1칸 이상이어야 한다.
                    // 사슬 칸의 OneWay·다른 Prop 차지 칸은 검사기 규칙 'v7 낙석'(DungeonTemplateValidation.Rules7)이 따로 본다.
                    int ceiling = int.MinValue;
                    for (int x = x0; x < x0 + w; x++)
                    {
                        int found = int.MinValue;
                        for (int k = 0; k <= entry.ceilingReach; k++)
                        {
                            var c = new Vector2Int(x, y0 + h + k);
                            if (terrainSolid(c)) { found = c.y; break; }
                            if (blocked(c)) return $"사슬 칸 ({x}, {c.y})이 고체 Prop에 막혔습니다(천장 호이스트까지 사슬이 지나는 칸은 비워 둡니다)";
                        }
                        if (found == int.MinValue) return $"사슬로 매다는 Prop인데 열 x {x}의 위 {entry.ceilingReach + 1}칸 안(y {y0 + h}~{y0 + h + entry.ceilingReach})에 천장(지형)이 없습니다";
                        if (ceiling != int.MinValue && found != ceiling) return $"천장 높이가 열마다 다릅니다(x {x}: y {found}, 앞 열: y {ceiling}) — 호이스트 레일은 평평한 천장 아래에 겁니다";
                        ceiling = found;
                    }
                    if (ceiling == y0 + h) return "차지 칸 윗줄 바로 위가 천장입니다(사슬·호이스트를 걸 빈 칸이 1칸 이상 필요 — 1칸 이상 내리세요)";
                    return null;
                }
                for (int x = x0; x < x0 + w; x++)
                    if (!terrainSolid(new Vector2Int(x, y0 + h))) return $"천장에 매다는 Prop인데 위 칸 ({x}, {y0 + h})이 지형이 아닙니다";
                return null;
            case Mount.Span:
                return terrainSolid(new Vector2Int(x0, y0 + h)) || terrainSolid(new Vector2Int(x0 + w - 1, y0 + h)) ? null : "레일 양 끝 모두 위가 지형이 아닙니다(한쪽 끝은 천장에 겁니다)";
            case Mount.Back:
            {
                int mid = Mathf.FloorToInt(x0 + w * .5f - .5f);
                return support(new Vector2Int(mid, y0 - 1)) && support(new Vector2Int(mid + 1, y0 - 1)) ? null : $"뒤 벽 패널 아랫줄 밑 가운데 2칸(x {mid}~{mid + 1}, y {y0 - 1})이 서는 면(받침)이 아닙니다";
            }
            case Mount.Rot:
            {
                // 회전 설치 함정(소형 레이저·피스톤·증기 배출구·가시): 실행은 Z 회전을 따르므로 뻗는/쏘는 방향은 0 위·1 왼쪽·2 아래·3 오른쪽이고
                // 붙는 면은 그 반대쪽이다(laser6 — 6차 검토로 레이저 밖 Rot 함정도 같은 규칙).
                bool Column(int x) => Enumerable.Range(y0, h).All(y => terrainSolid(new Vector2Int(x, y)));
                bool mounted = steps switch
                {
                    0 => Enumerable.Range(x0, w).All(x => blocked(new Vector2Int(x, y0 - 1))),
                    2 => Enumerable.Range(x0, w).All(x => blocked(new Vector2Int(x, y0 + h))),
                    1 => Column(x0 + w),   // 왼쪽으로 뻗음 → 오른쪽 열이 벽
                    _ => Column(x0 - 1),   // 3: 오른쪽으로 뻗음 → 왼쪽 열이 벽
                };
                return mounted ? null : $"회전 {steps}의 설치 면({(steps == 0 ? "바닥" : steps == 2 ? "천장" : steps == 1 ? "오른쪽 벽" : "왼쪽 벽")})이 고체가 아닙니다";
            }
            default: return null;
        }
    }
    /// <summary>벽 옆 설치면: 'L'(왼쪽 열 전부 지형) · 'R' · '\0'(빌더 MountSide와 같다).</summary>
    public static char MountSide(RectInt cells, Func<Vector2Int, bool> terrainSolid)
    {
        bool Column(int x)
        {
            for (int y = cells.yMin; y < cells.yMax; y++) if (!terrainSolid(new Vector2Int(x, y))) return false;
            return true;
        }
        if (Column(cells.xMin - 1)) return 'L';
        if (Column(cells.xMax)) return 'R';
        return '\0';
    }
    /// <summary>위험을 뻗는 방향(회전 0 위 · 2 아래 · 1/3 벽 반대쪽 — 빌더 TrapDirection).</summary>
    public static Vector2Int Direction(RectInt cells, int rotation, Func<Vector2Int, bool> terrainSolid)
    {
        int steps = Normalize(rotation);
        if (steps == 0) return Vector2Int.up;
        if (steps == 2) return Vector2Int.down;
        return MountSide(cells, terrainSolid) == 'L' ? Vector2Int.right : Vector2Int.left;
    }
    /// <summary>항목별 방향: 회전 설치(Mount.Rot — 소형 레이저·피스톤·증기·가시)는 회전만으로(0 위 · 1 왼쪽 · 2 아래 · 3 오른쪽), 그 밖은 벽 설치면 기준(위 오버로드).</summary>
    public static Vector2Int Direction(Entry entry, RectInt cells, int rotation, Func<Vector2Int, bool> terrainSolid)
    {
        if (entry != null && (entry.mount == Mount.Rot || entry.danger == Danger.Ray))
            switch (Normalize(rotation)) { case 1: return Vector2Int.left; case 2: return Vector2Int.down; case 3: return Vector2Int.right; default: return Vector2Int.up; }
        return Direction(cells, rotation, terrainSolid);
    }

    // ───────── 초기값(빌더 PropRules · 4차 이름표 + 6차 변경) ─────────
    public static DungeonPropCatalogSO CreateDefault()
    {
        var catalog = CreateInstance<DungeonPropCatalogSO>();
        catalog.name = "DungeonPropCatalog(초기값)";
        catalog.entries = DefaultEntries();
        catalog.themes = DefaultThemes();
        catalog.hiddenInTemplateTool = DefaultHidden();
        return catalog;
    }
    public static string[] DefaultHidden() => new[] { "ChasingGrinder", "GuideArrowField", "TutorialWallPanel", "WaveGoal", "PlayerContainment", "LaserEmitterCell" };
    public static List<ThemeRule> DefaultThemes() => new List<ThemeRule>
    {
        new ThemeRule
        {
            theme = "Combat",
            forbiddenPrefabs = new[] { "DungeonPropLaserWelderArm", "DungeonPropLaserEmitter", "LaserEmitterCell" },
            reason = "전투 훈련(Combat 테마) 템플릿에는 레이저(소형 레이저·용접 팔·옛 사출기)를 두지 않습니다(6차 T6 — 피스톤·증기·접속함 등으로 대체).",
        },
        new ThemeRule
        {
            theme = LabTheme,
            forbiddenPrefabs = LabForbiddenPrefabs(),
            reason = LabThemeReason,
        },
        new ThemeRule
        {
            theme = MineTheme,
            forbiddenPrefabs = MineForbiddenPrefabs(),
            reason = MineThemeReason,
        },
        new ThemeRule
        {
            theme = SummitTheme,
            forbiddenPrefabs = SummitForbiddenPrefabs(),
            reason = SummitThemeReason,
        },
    };
    /// <summary>Lab 테마 규칙 이유(3차 시드 — DungeonPropCatalogSetup이 2차 시드 문구 그대로인 규칙을 이 값으로 바꾼다).</summary>
    public const string LabThemeReason = "연구소(Lab 테마) 템플릿에는 연구소 Prop과 공용 던전 항목(출입구·출구/도착 자리·생성 구역·수리대·점프대)만 둡니다 — 경로 크레인은 LabPathCrane(방마다 1개), "
        + "고정 크레인은 LabGrappleNode, 레이저는 LabLaserEmitter, 텔레포트는 LabTeleportPad(원본 DungeonTeleportPad의 연구소 Variant)를 씁니다. 목표 자리 표식(W1 목표가 방 제압이라 쓰지 않음)·"
        + "레버·공장 장식·플랫폼·파괴형·함정(피스톤·톱날·가시·증기·분쇄기·낙석·용접 팔)·컨베이어는 두지 않습니다(DESIGN_V3 §7).";
    /// <summary>
    /// 연구소(Lab 테마)에서도 쓰는 공용 던전 항목. 나머지 기본 테마 시드 항목은 Lab 금지 목록에 든다(2차: 목표 자리 표식 DungeonObjectiveSlot은 금지 — W1 목표가 방 제압,
    /// 3차: 텔레포트 원본 DungeonTeleportPad도 금지 — 연구소 Variant LabTeleportPad를 쓴다).
    /// </summary>
    public static readonly string[] LabNeutralPrefabs = { "DungeonPipeDoor", "DungeonExitSlot", "DungeonArrivalSlot", "DungeonSpawnZone", "DungeonPropRepairStation", "JumpPadCell" };
    /// <summary>
    /// 연구소(Lab 테마) 금지 목록(DESIGN §7·DESIGN_V2 §7·DESIGN_V3 §7): 기본 테마 시드 항목 중 공용 항목(<see cref="LabNeutralPrefabs"/>)을 뺀 전부 — 경로 크레인 원본(Lab은 LabPathCrane)·텔레포트 원본(Lab은 LabTeleportPad)·
    /// 기본 고정 크레인(Lab은 LabGrappleNode)·목표 자리 표식·레버·출구 문 실물(Lab은 목표 SO가 출구 자리에 LabServerGate를 세움)·공장 장식·플랫폼·파괴형·
    /// 함정(피스톤·톱날·가시·증기·분쇄기·낙석·용접 팔·기본 소형 레이저 — Lab은 LabLaserEmitter)·컨베이어·장식 레일 + 옛 사출기 LaserEmitterCell.
    /// </summary>
    public static string[] LabForbiddenPrefabs() => DefaultEntries().Select(e => e.prefabName)
        .Where(name => !name.StartsWith(LabPrefix, StringComparison.Ordinal) && Array.IndexOf(LabNeutralPrefabs, name) < 0)
        .Append("LaserEmitterCell").Distinct().ToArray();
    /// <summary>폐광 테마 폴더 이름(<see cref="DungeonTemplateValidation.MineTheme"/>와 같다).</summary>
    public const string MineTheme = DungeonTemplateValidation.MineTheme;
    /// <summary>
    /// 폐광에서 Variant로 바꿔 쓰는 원본(경로 크레인·고정 크레인·관 출입구 — 2차 재설계 R5, 공용 파괴형 6·장식 3·컨베이어·수리대·피스톤·가시 —
    /// 3차 누락 보완 B2 2026-12-12: 폐광 템플릿은 외형만 바꾼 <see cref="MineEntries"/>의 Variant를 쓴다).
    /// </summary>
    public static readonly string[] MineReplacedPrefabs =
    {
        "DungeonPropCraneHook", "DungeonPropCraneAnchor", "DungeonPipeDoor",
        "DungeonPropScrapCrate", "DungeonPropPartsBin", "DungeonPropToolCabinet", "DungeonPropPalletStack", "DungeonPropReinforcedCrate", "DungeonPropGlassPartition",
        "DungeonPropGearDrive", "DungeonPropWarningSign", "DungeonPropConsole", "DungeonPropConveyorBelt", "DungeonPropRepairStation", "PistonTrapCell", "SpikeTrapCell",
    };
    /// <summary>Mine 테마 규칙 이유(2차 재설계 R5 시드 + 3차 누락 보완 B2).</summary>
    public const string MineThemeReason = "폐광(Mine 테마) 템플릿은 폐광 Variant를 씁니다 — 경로 크레인은 DungeonPropMinePathCrane, 고정 크레인은 DungeonPropMineFixedCrane, "
        + "출입구는 DungeonPropMineTunnelDoor(템플릿 빌더·편집기가 자동으로 고름). 원본 크레인·관 출입구와 연구소(Lab) Prop은 두지 않습니다(2차 재설계 R5). "
        + "공용 파괴형·장식·컨베이어·수리대·피스톤·가시도 폐광 Variant(DungeonPropMine*·MinePistonTrapCell·MineSpikeTrapCell — 외형만 폐광 최종 아트, 기능 동일)를 씁니다(3차 누락 보완 B2).";
    /// <summary>폐광(Mine 테마) 금지 목록: Variant로 바꿔 쓰는 원본(<see cref="MineReplacedPrefabs"/>) + 연구소 Prop 시드 전부(이름 머리 Lab).</summary>
    public static string[] MineForbiddenPrefabs() => MineReplacedPrefabs
        .Concat(DefaultEntries().Select(e => e.prefabName).Where(name => name.StartsWith(LabPrefix, StringComparison.Ordinal))).Distinct().ToArray();
    static Entry E(string name, string display, Kind kind, Mount mount, Collision collision, int w, int h, int rotations, char letter)
        => new Entry { prefabName = name, displayName = display, kind = kind, mount = mount, collision = collision, size = new Vector2Int(w, h), allowedRotations = rotations, letter = letter.ToString() };
    public static List<Entry> DefaultEntries()
    {
        const int R0 = Rotation0, R02 = Rotation0And180, RA = RotationAll;
        var list = new List<Entry>
        {
            // 장식(Decoration·Anchor)
            E("DungeonPropConsole", "콘솔", Kind.Decoration, Mount.Floor, Collision.None, 2, 2, R0, 'C'),
            E("DungeonPropPipeBundle", "배관 다발", Kind.Decoration, Mount.Wall, Collision.None, 1, 4, R02, 'P'),
            E("DungeonPropGearDrive", "기어 구동부", Kind.Decoration, Mount.Any, Collision.None, 3, 3, RA, 'G'),
            E("DungeonPropWarningSign", "경고 표지판", Kind.Decoration, Mount.Any, Collision.None, 1, 1, RA, '!'),
            E("DungeonPropShredderHousing", "분쇄기 하우징", Kind.Decoration, Mount.Wall, Collision.None, 2, 3, R02, 'Z'),
            E("DungeonPropCableTrunk", "전선 다발", Kind.Decoration, Mount.Wall, Collision.None, 1, 6, R02, 'Y'),
            E("DungeonPropDuctFan", "덕트 팬", Kind.Decoration, Mount.Any, Collision.None, 2, 2, RA, 'u'),
            E("DungeonPropSortingArm", "분류 팔", Kind.Decoration, Mount.Ceiling, Collision.None, 2, 3, R0, 'a'),
            E("DungeonPropInspectionTrolley", "점검 트롤리", Kind.Decoration, Mount.Ceiling, Collision.None, 2, 1, R0, 't'),
            E("DungeonPropCraneRail", "장식 레일", Kind.Decoration, Mount.Span, Collision.None, 4, 1, R0, 'H'),
            E("DungeonPropFabricatorBooth", "제작 부스", Kind.Anchor, Mount.Floor, Collision.None, 3, 4, R0, 'F'),
            E("DungeonPropRepairCradle", "수리 거치대", Kind.Anchor, Mount.Floor, Collision.None, 3, 3, R0, 'c'),
            E("DungeonPropRelayBeacon", "중계 비컨", Kind.Anchor, Mount.Floor, Collision.None, 1, 3, R0, 'b'),
            // 플랫폼
            E("DungeonPropCargoContainer", "화물 컨테이너", Kind.Platform, Mount.Floor, Collision.Solid, 2, 2, R0, 'K'),
            E("DungeonPropServiceGantry", "정비 발판", Kind.Platform, Mount.Any, Collision.OneWay, 4, 1, R0, '~'),
            E("DungeonPropHangingCargo", "매달린 화물", Kind.Platform, Mount.Any, Collision.Solid, 2, 2, R0, 'A'),
            E("DungeonPropBulkheadCover", "차폐벽", Kind.Platform, Mount.Floor, Collision.Solid, 1, 3, R0, 'q'),
            E("DungeonPropControlDesk", "관제 책상", Kind.Platform, Mount.Floor, Collision.Solid, 3, 1, R0, 'd'),
            E("DungeonPropScrapHeap", "폐자재 더미", Kind.Platform, Mount.Any, Collision.Solid, 3, 2, R0, 'n'),
            E("DungeonPropShutterGate", "셔터", Kind.Platform, Mount.Floor, Collision.Solid, 1, 3, R0, 'I'),
            // 파괴(중력형은 중력형 위에 쌓지 않는다 — 4차 2026-12-02 사용자 결정: 부서지는 Prop은 서거나 막히는 충돌이 없다 → 충돌 None)
            E("DungeonPropScrapCrate", "폐자재 상자", Kind.Destructible, Mount.Floor, Collision.None, 1, 1, R0, 'X'),
            E("DungeonPropSupplyRack", "보급 랙", Kind.Destructible, Mount.Floor, Collision.None, 2, 2, R0, 'R'),
            E("DungeonPropReinforcedCrate", "강화 상자", Kind.Destructible, Mount.Floor, Collision.None, 2, 2, R0, 'x'),
            E("DungeonPropPalletStack", "팔레트 더미", Kind.Destructible, Mount.Floor, Collision.None, 2, 1, R0, 'l'),
            E("DungeonPropPartsBin", "부품 통", Kind.Destructible, Mount.Floor, Collision.None, 1, 1, R0, 'o'),
            E("DungeonPropToolCabinet", "공구 캐비닛", Kind.Destructible, Mount.Floor, Collision.None, 1, 2, R0, 'i'),
            E("DungeonPropGlassPartition", "유리 칸막이", Kind.Destructible, Mount.Floor, Collision.None, 1, 3, R0, '|'),
            E("DungeonPropBreakableGrate", "파괴 격자", Kind.Destructible, Mount.Any, Collision.None, 2, 1, R0, 'g'),
            // 함정
            E("DungeonPropSteamVent", "증기 배출구", Kind.Trap, Mount.Rot, Collision.None, 1, 1, RA, 'S'),
            E("DungeonPropShredderIntake", "분쇄 투입구", Kind.Trap, Mount.Floor, Collision.None, 2, 2, R0, 'w'),
            E("DungeonPropRockfall", "낙석 구조물", Kind.Trap, Mount.Ceiling, Collision.None, 4, 4, R0, 'r'),   // 7차 V1: 옛 폐자재 슈트(k)를 대신함
            E("DungeonPropLaserWelderArm", "레이저 용접 팔", Kind.Trap, Mount.Wall, Collision.None, 2, 2, R02, 'Q'),
            E("DungeonPropLaserEmitter", "소형 레이저 사출기", Kind.Trap, Mount.Rot, Collision.None, 1, 1, RA, '+'),
            E("DungeonPropCableJunction", "전기 접속함", Kind.Decoration, Mount.Any, Collision.None, 1, 1, RA, 'e'),
            E("RotatingSawCell", "회전 톱날", Kind.Trap, Mount.Any, Collision.None, 1, 1, RA, '*'),
            E("RotatingSawLargeCell", "큰 회전 톱날", Kind.Trap, Mount.Any, Collision.None, 1, 1, RA, '&'),
            E("PistonTrapCell", "피스톤", Kind.Trap, Mount.Rot, Collision.None, 1, 1, RA, 'm'),
            E("PistonTrapLargeCell", "큰 피스톤", Kind.Trap, Mount.Rot, Collision.None, 2, 2, RA, 'p'),
            E("SpikeTrapCell", "가시 함정", Kind.Trap, Mount.Rot, Collision.None, 1, 1, RA, '^'),
            // 시설(이동·상호작용·장치·출입구)
            E("DungeonPropConveyorBelt", "컨베이어", Kind.Mobility, Mount.Any, Collision.Solid, 4, 1, R0, '>'),   // 0°만: 180°는 운반 기준(윗면)·늘어나는 쪽이 실행과 맞지 않는다(방향은 배치 설정으로)
            E("DungeonPropCraneHook", "경로 크레인", Kind.Mobility, Mount.Any, Collision.None, 2, 4, R0, 'h'),
            E("DungeonPropCraneAnchor", "고정 크레인", Kind.Mobility, Mount.Any, Collision.None, 2, 4, R0, 'N'),
            E("DungeonPropRepairStation", "수리대", Kind.Interactive, Mount.Floor, Collision.None, 2, 2, R0, 'M'),
            E("DungeonTeleportPad", "텔레포트 중계기", Kind.Interactive, Mount.Floor, Collision.Base, 6, 4, R0, 'T'),
            E("JumpPadCell", "점프대", Kind.Device, Mount.Floor, Collision.None, 1, 1, R0, 'J'),
            E("DungeonPipeDoor", "관 출입구", Kind.Door, Mount.Any, Collision.None, 2, 3, R02, 'D'),
            E("DungeonPropObjectiveLever", "목표 레버(실물)", Kind.Interactive, Mount.Back, Collision.None, 4, 6, R0, 'L'),
            E("DungeonPropExitGate", "출구 문(실물)", Kind.Interactive, Mount.Back, Collision.None, 5, 6, R0, 'V'),
            // 표식(실행 때 세우지 않는다)
            E("DungeonObjectiveSlot", "목표 자리 표식", Kind.Objective, Mount.Back, Collision.None, 4, 6, R0, 'O'),
            E("DungeonExitSlot", "출구 자리 표식", Kind.Objective, Mount.Back, Collision.None, 5, 6, R0, 'E'),
            E("DungeonArrivalSlot", "도착 자리 표식", Kind.Objective, Mount.Back, Collision.None, 5, 6, R0, 'U'),
            E("DungeonSpawnZone", "생성 구역", Kind.Marker, Mount.Any, Collision.None, 1, 1, R0, 'z'),
        };
        Entry Of(string name) => list.First(e => e.prefabName == name);
        // 중력형 파괴 Prop
        foreach (var name in new[] { "DungeonPropScrapCrate", "DungeonPropSupplyRack", "DungeonPropReinforcedCrate", "DungeonPropPalletStack", "DungeonPropPartsBin", "DungeonPropToolCabinet" }) Of(name).gravity = true;
        // 길이 설정형(왼쪽 변 고정 · 오른쪽으로 늘어남)
        Of("DungeonPropConveyorBelt").lengthKey = "conveyorLength";
        Of("DungeonPropCraneRail").lengthKey = "railLength";
        Of("DungeonPropShredderIntake").lengthKey = "shredderWidth";
        Of("DungeonPropBreakableGrate").lengthKey = "grateLength";
        // 함정 위험 범위·위상·예고(빌더 DangerCells·PhaseKeys·LaserWarnings)
        void Trap(string name, Danger danger, string dangerKey, float dangerBase, float extra, string phase)
        {
            var e = Of(name); e.danger = danger; e.dangerKey = dangerKey ?? ""; e.dangerBase = dangerBase; e.dangerExtra = extra; e.phaseKey = phase ?? "";
        }
        Trap("DungeonPropSteamVent", Danger.Stroke, "", 2f, 0f, "ventOffset");
        Trap("DungeonPropShredderIntake", Danger.TopRow, "", 0f, 0f, "");
        Trap("DungeonPropRockfall", Danger.DropBlock, "", 0f, 0f, "");   // 7차 V1: 한 번만 떨어짐 — 위상 키 없음
        Trap("DungeonPropLaserWelderArm", Danger.WelderRows, "", 0f, 0f, "welderOffset");
        Trap("DungeonPropLaserEmitter", Danger.Ray, "", 0f, 0f, "welderOffset");
        Trap("RotatingSawCell", Danger.Circle, "length", 3f, .4f, "sawStartAngle");
        Trap("RotatingSawLargeCell", Danger.Circle, "length", 3f, .8f, "sawStartAngle");
        Trap("PistonTrapCell", Danger.Stroke, "stroke", 2f, 0f, "pistonOffset");
        Trap("PistonTrapLargeCell", Danger.None, "", 0f, 0f, "pistonOffset");
        Trap("SpikeTrapCell", Danger.None, "", 0f, 0f, "");
        // 예고(충전) 키 — Prefab 기본값을 먼저 쓴다(laser6: 소형 0.2초·용접 팔 0.9초). 템플릿 규칙은 0.5초 이상(전투 훈련은 레이저 금지가 먼저 걸린다).
        Of("DungeonPropLaserWelderArm").warningKey = "welderCharge"; Of("DungeonPropLaserWelderArm").warningDefault = .9f;
        Of("DungeonPropLaserEmitter").warningKey = "welderCharge"; Of("DungeonPropLaserEmitter").warningDefault = .2f;
        var pad = Of("JumpPadCell"); pad.padHeightKey = "height"; pad.padHeightDefault = 3.5f;
        // 7차 V1 낙석 구조물: 천장 호이스트까지 사슬 칸(블록 윗변 위 1~14칸)을 찾는다(PropRockfall.ceilingReach와 같은 값).
        Of("DungeonPropRockfall").ceilingReach = 14;
        Of("DungeonPropRockfall").note = "7차 V1: 한 번만 떨어지는 4×4 압축 고철 블록(천장 호이스트 사슬). 고체 바닥에만 — 낙하 열에 OneWay 금지, 낙하 높이 3칸 권장(시야).";
        // 템플릿에 직접 두지 않는 실물(목표 SO가 자리 표식에 세운다)
        Of("DungeonPropObjectiveLever").templateAllowed = false;
        Of("DungeonPropObjectiveLever").note = "레버 실물은 목표 SO가 세웁니다 — DungeonObjectiveSlot(4×6)을 놓으세요.";
        Of("DungeonPropExitGate").templateAllowed = false;
        Of("DungeonPropExitGate").note = "출구 문 실물은 목표 SO가 세웁니다 — DungeonExitSlot(5×6)을 놓으세요(W2 도착 문은 DungeonArrivalSlot).";
        Of("DungeonArrivalSlot").note = "6차 T11: 다음 Wave 시작 방의 도착 문 자리(출구 자리와 같은 5×6 뒤 벽 규격 · 시작 방 템플릿에 1개).";
        Of("DungeonPropLaserEmitter").note = "6차 T6: 1칸 소형 Prop 레이저(회전 0 위 · 1 왼쪽 · 2 아래 · 3 오른쪽으로 쏨 — 붙는 면은 반대쪽). 전투 훈련 테마에서는 금지.";
        Of("DungeonPipeDoor").note = "좌우 바깥 벽 3칸 중 안쪽 2칸(회전 0 = 오른쪽 벽, 180° = 왼쪽 벽).";
        list.AddRange(SummitEntries());
        list.AddRange(LabEntries());
        list.AddRange(MineEntries());
        return list;
    }

    /// <summary>
    /// 폐광 광차 장치(2026-12-08 광차 P2 — 구 로비 첫 훈련 '폐광 던전'). 레일은 배치 설정 다각선(railPointCount·railPoint{i}X·Y — 크레인 키와 다름)이라 차지 칸은 시작 칸 1칸이고
    /// 칸을 차지하지 않는다(갈림길에서 다른 레일 시작점과 같은 칸에 놓을 수 있다). 도크·하역 단말기는 레일 막다른 끝을 완충기 자리(0.75칸 안)에 맞춘다.
    /// 광차 실물은 도크가 풀에서 내므로 템플릿에 직접 두지 않는다. 기본·연구소 테마에서는 Lab 금지 목록(시드 이름 전부)에 든다.
    /// </summary>
    public static List<Entry> MineEntries()
    {
        const int R0 = Rotation0, R02 = Rotation0And180, RA = RotationAll;
        var list = new List<Entry>
        {
            E("DungeonPropMineRail", "폐광 레일", Kind.Mobility, Mount.Any, Collision.None, 1, 1, R0, 'v'),
            // 폐광 3차 G9: 조합 광차 6.89칸(앞 3.44·뒤 3.45) — 광차 7×3, 도크·호퍼 8×3, 하역 단말기 8×4(완충기 ±3.5·핀 = 가운데).
            E("DungeonPropMineCartDock", "광차 도크", Kind.Interactive, Mount.Any, Collision.None, 8, 3, R0, ')'),
            E("DungeonPropMineCartTerminal", "광차 하역 단말기", Kind.Interactive, Mount.Any, Collision.None, 8, 4, R0, '?'),
            E("DungeonPropMineCartHopper", "적재 호퍼", Kind.Interactive, Mount.Any, Collision.None, 8, 3, R0, ']'),
            E("DungeonPropMineCart", "광차(실물)", Kind.Mobility, Mount.Any, Collision.None, 7, 3, R0, '`'),
            E("DungeonPropMineGrinderFloor", "분쇄기 바닥", Kind.Trap, Mount.Floor, Collision.None, 2, 2, R0, 's'),   // 2차 재설계 R2(12-09)
            E("DungeonPropMineLamp", "폐광 전등", Kind.Interactive, Mount.Floor, Collision.None, 2, 4, R0, 'B'),           // 2차 재설계 R3(12-09)
            E("DungeonPropMineFlareBeacon", "조명탄 발사대", Kind.Interactive, Mount.Floor, Collision.None, 2, 3, R0, 'W'),  // 2차 재설계 R3(12-09)
            // 2차 재설계 R4d(12-09): 폐광 외형 Prefab Variant(기능·배치 설정 키·판정은 기준 그대로 — 지도 글자도 기준 장치와 같게 둔다)
            E("DungeonPropMinePathCrane", "폐광 경로 크레인", Kind.Mobility, Mount.Any, Collision.None, 2, 4, R0, 'h'),
            E("DungeonPropMineFixedCrane", "폐광 고정 크레인", Kind.Mobility, Mount.Any, Collision.None, 2, 4, R0, 'N'),
            E("DungeonPropMineTunnelDoor", "갱도 출입구", Kind.Door, Mount.Any, Collision.None, 2, 3, R02, 'D'),
            // 폐광 3차 B5: 회전 톱날 폐광 Variant(받침·기어·팔·허브만 최종 아트 — 기능·설정 키·판정·지도 글자는 RotatingSawCell 그대로).
            E("MineRotatingSawCell", "폐광 회전 톱날", Kind.Trap, Mount.Any, Collision.None, 1, 1, RA, '*'),
            // 폐광 3차 G5a: 출입구 잔해 — 루프 운송 목표(MineHaulObjectiveSO)가 잠긴 출입구 홈에 세운다(체력제 — 고체는 출입구 blocker, 서거나 막히는 충돌체 없음).
            E("DungeonPropMineDoorRubble", "출입구 잔해", Kind.Destructible, Mount.Any, Collision.None, 2, 3, R0, '#'),
            // 폐광 3차 누락 보완(2026-12-11 — 4차 승인 시안): 벽걸이 전등(전등 Variant — 지도 글자는 기준 장치와 같게)·폐광 낙석(천장 광석 빈).
            E("DungeonPropMineWallLamp", "폐광 벽걸이 전등", Kind.Interactive, Mount.Floor, Collision.None, 2, 3, R0, 'B'),
            E("DungeonPropMineRockfall", "폐광 낙석", Kind.Trap, Mount.Ceiling, Collision.None, 3, 1, R0, 'j'),
            // 폐광 3차 누락 보완 B2(2026-12-12 — P5 시안 승인, 사용자 결정 '흰 발광 전면 취소·함정 붉은 발광 유지'): 템플릿 공용 물체의 폐광 Variant.
            // 기능·배치 설정 키·판정·차지 칸·지도 글자는 기준 장치 그대로이고 외형만 폐광 최종 아트 Sprite다(흰 외곽·흰 기능선 없음).
            E("DungeonPropMineOreCrate", "광석 나무 상자", Kind.Destructible, Mount.Floor, Collision.None, 1, 1, R0, 'X'),
            E("DungeonPropMineOreTub", "광석 통", Kind.Destructible, Mount.Floor, Collision.None, 1, 1, R0, 'o'),
            E("DungeonPropMineLocker", "광부 공구함", Kind.Destructible, Mount.Floor, Collision.None, 1, 2, R0, 'i'),
            E("DungeonPropMineTieStack", "침목 더미", Kind.Destructible, Mount.Floor, Collision.None, 2, 1, R0, 'l'),
            E("DungeonPropMineBlastCrate", "발파 자재 상자", Kind.Destructible, Mount.Floor, Collision.None, 2, 2, R0, 'x'),
            E("DungeonPropMineGlassPartition", "폐연구실 유리 칸막이", Kind.Destructible, Mount.Floor, Collision.None, 1, 3, R0, '|'),
            E("DungeonPropMineWinchDrive", "권양 기어 구동부", Kind.Decoration, Mount.Any, Collision.None, 3, 3, RA, 'G'),
            E("DungeonPropMineSign", "갱내 경고판", Kind.Decoration, Mount.Any, Collision.None, 1, 1, RA, '!'),
            E("DungeonPropMineConsole", "폐연구실 콘솔", Kind.Decoration, Mount.Floor, Collision.None, 2, 2, R0, 'C'),
            E("DungeonPropMineConveyor", "폐광 컨베이어", Kind.Mobility, Mount.Any, Collision.Solid, 4, 1, R0, '>'),
            E("DungeonPropMineRepairStation", "폐연구실 수리대", Kind.Interactive, Mount.Floor, Collision.None, 2, 2, R0, 'M'),
            E("MinePistonTrapCell", "폐광 피스톤", Kind.Trap, Mount.Rot, Collision.None, 1, 1, RA, 'm'),
            E("MineSpikeTrapCell", "폐광 가시 함정", Kind.Trap, Mount.Rot, Collision.None, 1, 1, RA, '^'),
        };
        Entry Of(string name) => list.First(e => e.prefabName == name);
        Of("DungeonPropMineRail").note = "점 0 = 놓은 칸의 바닥선(레일 윗면). 레일 끝이 다른 레일 위(0.3칸 안)에 닿으면 갈림길·합류(탑승자 ↑/↓로 선택), 장치 없는 끝은 끊긴 레일(광차가 튀어 나감). "
            + "레일 위 3칸은 비운다 — 광차가 지형·고체 Prop에 닿으면 즉시 폭발한다. 위로 쏘는 점프대 위를 지나면 광차도 튀어 오른다.";
        Of("DungeonPropMineCartDock").note = "레일 막다른 끝을 완충기 자리(파란 고리)에 맞춘다. 방이 세워지면 광차를 세우고, 부서지면 상호작용 키로 다시 조립한다. 방향(dockSide)·적재물(dockCargo)·재출고(dockRespawn) 설정 "
            + "— 재출고 = 하역장 출발대: 빈 광차가 하역 뒤 승강기로 거둬지면 잠시 뒤 새 빈 광차를 스스로 조립한다(부서지면 상호작용으로 다시 조립, 화물 목표를 다 채우면 멈춤).";
        Of("DungeonPropMineCartHopper").note = "화물 목표 슬롯에 서는 적재 호퍼(목표 SO가 세움 — 시험 Wave에는 직접 둬도 된다). 빈 광차가 완충기 앞에 서면 화물을 싣고, "
            + "화물을 실은 광차가 부서지면 화물이 호퍼로 돌아온다. 레일 막다른 끝을 완충기 자리에 맞추고 슈트 위 2칸은 비운다. 배치 설정 없음(방향은 레일 쪽을 스스로 찾음).";
        Of("DungeonPropMineCartTerminal").note = "던전 시작 방(하역장)에 둔다. 화물 광차가 완충기 앞에 서면 화물을 내린다. 방향(terminalSide) 설정.";
        Of("DungeonPropMineCart").templateAllowed = false;
        Of("DungeonPropMineDoorRubble").note = "루프 운송 목표가 층을 만들 때 잠긴 출입구 홈에 세운다(템플릿에 직접 두지 않음). 체력은 목표 SO의 rubbleHealth(Tool에서 편집)이고 Player 출처 피해만 깎인다.";
        Of("DungeonPropMineDoorRubble").templateAllowed = false;
        // 2차 재설계 R2(사용자 결정 2026-12-09 '피해 + 위로 튕김'): 금고 갱도 바닥을 채우는 분쇄 띠(폭 4~48 — 왼쪽 변 고정·오른쪽으로 늘어남, 윗줄이 위험).
        var grinder = Of("DungeonPropMineGrinderFloor");
        grinder.lengthKey = "grinderWidth";
        grinder.danger = Danger.TopRow;
        grinder.note = "2차 재설계 R2: 금고 갱도 바닥을 채우는 분쇄 띠(폭 grinderWidth 4~48칸, 높이 2칸 — 바닥을 2칸 파고 그 안에 둔다). 닿은 Player는 피해(0.9초 간격 재시도)와 함께 약 9칸 튕겨 오르고 "
            + "1.4초 동안 붙기 반경 ×1.8(크레인·광차). 적은 갈리고, 공중 광차는 폭발한다. 방 클리어에 멈추지 않는다 — 튕김 정점에서 닿는 크레인·발판을 둔다. 레일은 띠 위에.";
        Of("DungeonPropMineCart").note = "광차 실물은 광차 도크(DungeonPropMineCartDock)가 풀에서 낸다 — 템플릿에는 도크를 놓으세요.";
        // 2차 재설계 R3(사용자 요청 '일정 시간 밝혀 주거나 영구적으로 켜는 전등 같은 오브젝트'): 어둠 조명 장치 2종.
        Of("DungeonPropMineLamp").note = "2차 재설계 R3: 역(발판 섬)마다 둔다. 꺼져 있으면 붉은 대기 점이 깜박이고, 상호작용 키로 켜면 반경 11칸을 밝힌다. "
            + "한 번 켜면 끄지 않고 방 기록에 남는다(다시 들어와도 켜짐). 처음 상태(lampLit) 설정 — 하역장·시작 역은 켜짐. 큰 방은 2개 이상.";
        Of("DungeonPropMineFlareBeacon").note = "2차 재설계 R3: 상호작용 키로 조명탄을 쏘아 Player 시야를 20초 동안 2배로 넓힌다(재충전 45초 — 방 기록에 남는다). "
            + "조명탄 높이(flareHeight 4~16칸)는 천장 아래에서 터지게 맞춘다(조명탄 자체도 반경 7칸을 비춘다). 큰 방마다 1개 이상.";
        // 2차 재설계 R4d(사용자 요청 '모든 배경과 platform을 컨셉에 맞게 — 검은색에 흰 테두리 발광·속 빔·붉은 발광 점'): 크레인 2종·출입구의 폐광 외형 Variant.
        Of("DungeonPropMinePathCrane").note = "DungeonPropCraneHook Variant(2차 재설계 R4d — 기능·설정 키 동일: cranePathCount·cranePath{i}X/Y·craneSpeed·zipRadius). "
            + "호이스트 트롤리·속 빈 트러스 스프레더·붉은 고리 점(비컨)·고리 빛 3.5칸. 광차 길을 따라 높거나 낮은 곳에 두어 전투하며 광차를 지킨다.";
        Of("DungeonPropMineFixedCrane").note = "DungeonPropCraneAnchor Variant(2차 재설계 R4d — 기능 동일). 검은 고리·흰 테두리·붉은 잠금등·고리 빛 3.5칸. "
            + "분쇄기 바닥 위 구조용 — 튕김 정점에서 닿는 높이에 둔다.";
        Of("DungeonPropMineTunnelDoor").note = "DungeonPipeDoor Variant(2차 재설계 R4d — 갱도 입구 문, 기능 동일). 폐광 템플릿 빌더가 출입구로 자동 선택한다. "
            + "좌우 바깥 벽 3칸 중 안쪽 2칸(회전 0 = 오른쪽 벽, 180° = 왼쪽 벽).";
        var saw = Of("MineRotatingSawCell");
        saw.danger = Danger.Circle; saw.dangerKey = "length"; saw.dangerBase = 3f; saw.dangerExtra = .4f; saw.phaseKey = "sawStartAngle";
        saw.note = "RotatingSawCell Variant(폐광 3차 B5 — 기능·설정 키 동일: length·sawStartAngle). 받침·구동 기어·팔·허브만 폐광 최종 아트 Sprite로 바꿨다(칼날·원판 그대로). "
            + "팔 길이에 맞춰 팔 타일·팔 끝이 늘고 줄며, 팔 1칸이면 받침 발광이 짧은 그림으로 바뀐다.";
        Of("DungeonPropMineWallLamp").note = "폐광 전등 Variant(폐광 3차 누락 보완 A6 — 4차 승인 벽걸이 시안): 좁은 갱도용, 반경 10칸. 바닥에 닿지 않고 암벽에 매달린다(차지 2×3 — 아랫줄은 서는 자리). "
            + "기능·설정 키(lampLit)·방 기록은 바닥 전등과 같다. 바닥 전등(13칸)을 둘 높이가 없는 보행로·짧은 역에 둔다.";
        // 폐광 3차 누락 보완 B2: 기준 장치와 같은 중력형·길이 설정형·함정 위험 범위(유리 칸막이는 기준도 중력형이 아니다).
        foreach (var name in new[] { "DungeonPropMineOreCrate", "DungeonPropMineOreTub", "DungeonPropMineLocker", "DungeonPropMineTieStack", "DungeonPropMineBlastCrate" }) Of(name).gravity = true;
        Of("DungeonPropMineConveyor").lengthKey = "conveyorLength";
        var piston = Of("MinePistonTrapCell");
        piston.danger = Danger.Stroke; piston.dangerKey = "stroke"; piston.dangerBase = 2f; piston.dangerExtra = 0f; piston.phaseKey = "pistonOffset";
        Of("MineSpikeTrapCell").danger = Danger.None;
        const string B2Note = "폐광 3차 누락 보완 B2 Variant — 기능·배치 설정 키·판정·차지 칸은 기준 {0} 그대로, 외형만 폐광 최종 아트(흰 외곽·흰 기능선 없음{1}).";
        Of("DungeonPropMineOreCrate").note = string.Format(B2Note, "DungeonPropScrapCrate", " · 부서지면 판재가 부러진 잔해");
        Of("DungeonPropMineOreTub").note = string.Format(B2Note, "DungeonPropPartsBin", " · 부서지면 찢긴 통 잔해");
        Of("DungeonPropMineLocker").note = string.Format(B2Note, "DungeonPropToolCabinet", " · 부서지면 구겨진 함 잔해");
        Of("DungeonPropMineTieStack").note = string.Format(B2Note, "DungeonPropPalletStack", " · 부서지면 부러진 침목");
        Of("DungeonPropMineBlastCrate").note = string.Format(B2Note, "DungeonPropReinforcedCrate", " · 경고 도장은 칠이라 빛나지 않음");
        Of("DungeonPropMineGlassPartition").note = string.Format(B2Note, "DungeonPropGlassPartition", " · 금 간 회색 유리");
        Of("DungeonPropMineWinchDrive").note = string.Format(B2Note, "DungeonPropGearDrive", " · 큰 기어·피니언·로프 드럼이 돈다, 붉은 모터등 없음");
        Of("DungeonPropMineSign").note = string.Format(B2Note, "DungeonPropWarningSign", " · 경고 도장은 칠 — 붉은 점멸 없음");
        Of("DungeonPropMineConsole").note = string.Format(B2Note, "DungeonPropConsole", " · 꺼진 콘솔(깨진 화면 — 깜박임·흐름 없음)");
        Of("DungeonPropMineConveyor").note = string.Format(B2Note, "DungeonPropConveyorBelt", " · 진행 방향 갈매기는 칠, 길이 conveyorLength·방향은 기준과 같음");
        Of("DungeonPropMineRepairStation").note = string.Format(B2Note, "DungeonPropRepairStation", " · '+' 표시는 칠, 수리 팔·상호작용 강조는 기준과 같음");
        Of("MinePistonTrapCell").note = string.Format(B2Note, "PistonTrapCell", " · 받침만 강철 — 작동부·붉은 가시 그대로, 흰 세부 선은 어두운 강철");
        Of("MineSpikeTrapCell").note = string.Format(B2Note, "SpikeTrapCell", " · 받침만 강철 — 붉은 칼날 그대로, 흰 작동 봉은 어두운 강철");
        var ore = Of("DungeonPropMineRockfall");
        ore.danger = Danger.OreDrop;
        ore.note = "폐광 낙석(폐광 3차 누락 보완 A5 — 4차 승인 시안: 광석 빈 출구 + 이중 클램셸 게이트 + 걸쇠 폴). 천장 면에 붙인다(차지 3×1). "
            + "Player 몸통이 감지 구역(천장 아래 0.9~감지 깊이 oreTriggerDepth 기본 6칸 · 폭 2.2칸)에 들면 0.8초 경고(폴 들림·붉은 끝 깜박임·먼지·작은 돌) 뒤 광석 덩이 3개가 흩어지며 떨어진다. "
            + "덩이는 고체 받침이나 레일 윗면에서 부서진다(OneWay는 지나감 — 보행로 위에는 두지 않는다). 한 번만 쏟아지고 방 기록에 남는다. 레일이 천장 가까이 오르는 구간·좁은 갱도에 둔다.";
        return list;
    }

    /// <summary>
    /// 연구소 2차(2026-12-01 — DESIGN_V2 §5)에 지운 Prop: 서버 코어·귀환 수신기·연구동 기밀문(→ 서버 겸 출구 문 LabServerGate), 방어판(→ 방어 필드 LabShieldField),
    /// 광자 다리·샘플 보관 장치(삭제). 3차(DESIGN_V3 §3.2): 귀환 송신기(송신기·수신기 이동 삭제 — 원격 콘솔·텔레포트로).
    /// 7차(2026-12-02 사용자 — 전격 수류탄 방어 시설 삭제): 전격 수류탄 발사기 LabDefenseEmp(→ 그 자리는 방어 게틀링·방어 레이저포).
    /// 생성 도구(DungeonPropCatalogSetup.Run)가 Prefab이 지워진 항목을 에셋에서 정리하고, 빌더·검사기는 사양·템플릿에 남은 이름을 <see cref="LabRetiredHint"/>와 함께 오류로 알린다.
    /// </summary>
    public static readonly string[] LabRetiredPrefabs = { "LabServerCore", "LabReturnReceiver", "LabExitGate", "LabShieldPanel", "LabLightBridge", "LabSampleContainment", "LabReturnBeacon", "LabDefenseEmp" };
    /// <summary>지운 연구소 Prop이 무엇으로 바뀌었는지(빌더·검사기 안내 — DESIGN_V2 §3·§5, DESIGN_V3 §3.2, 7차).</summary>
    public static string LabRetiredHint(string prefabName) => prefabName switch
    {
        "LabShieldPanel" => "방어 필드 LabShieldField(2×1 — 반구 돔)로 바꾸세요",
        "LabLightBridge" => "지우고 그 연결은 경로 크레인(LabPathCrane)·견인 광선·발판으로 잇으세요",
        "LabSampleContainment" => "지우세요(W1 목표는 방 제압 — 목표 자리 표식도 두지 않습니다)",
        "LabReturnBeacon" => "지우세요(3차 — 송신기·수신기 이동을 없앴습니다). 서버 방어는 원격 콘솔 LabRemoteConsole(consoleKind)과 서버 홀 방어 장치가 맡고, "
            + "방 사이 지름길은 텔레포트 LabTeleportPad(꼬리표 TeleportHub·TeleportNode)입니다",
        "LabReturnReceiver" => "지우세요(3차 — 서버 문의 수신기도 없앴습니다)",
        "LabDefenseEmp" => "지우고 그 자리에 방어 게틀링 LabDefenseGatling 또는 방어 레이저포 LabDefenseLaser를 두세요(7차 2026-12-02 사용자 — 전격 수류탄 방어 시설 삭제)",
        _ => "서버·출구 문은 서버 홀 출구 자리(DungeonExitSlot)에 서는 서버 겸 출구 문 LabServerGate 하나로 합쳤습니다 — 지우고 출구 자리를 홀 바닥 가운데 놓으세요",
    };

    /// <summary>
    /// 연구소(Lab 테마) Prop 시드(2026-11-30 — DESIGN §4, 2차 2026-12-01 — DESIGN_V2 §3, 3차 같은 날 — DESIGN_V3 §3·§5: 한글 이름·종류·설치면·충돌·크기·허용 회전·위험 범위·이동 장치).
    /// Prefab은 Assets/Prefabs/Environment/DungeonProps/Lab/.
    /// 크기는 생성 도구 Run이 Prefab의 WaveEnvironmentTool 점유 칸과 맞춘다(Prefab이 정본).
    /// </summary>
    public static List<Entry> LabEntries()
    {
        const int R0 = Rotation0, RA = RotationAll;
        var list = new List<Entry>
        {
            // 시설(상호작용·이동)
            E("LabServerGate", "서버 게이트(실물)", Kind.Interactive, Mount.Back, Collision.None, 5, 6, R0, ']'),
            E("LabShieldField", "방어 필드 발생기", Kind.Interactive, Mount.Floor, Collision.None, 2, 1, R0, '['),
            // 3차(DESIGN_V3 §3.3·§3.4·§5): 원격 방어 콘솔·연구소 텔레포트 중계기(DungeonTeleportPad Variant — 같은 성질)·방어 장치(5차: 서버 홀 전용이 아니다 — 표시 이름에서 '(서버 홀)'을 뺐다,
            // 7차 2026-12-02: 전격 수류탄 발사기 LabDefenseEmp를 지워 게틀링·레이저포 2종 — LabRetiredPrefabs)
            E("LabRemoteConsole", "원격 방어 콘솔", Kind.Interactive, Mount.Floor, Collision.None, 2, 2, R0, '$'),
            E("LabTeleportPad", "연구소 텔레포트 중계기", Kind.Interactive, Mount.Floor, Collision.Base, 6, 4, R0, 'T'),
            E("LabDefenseGatling", "방어 게틀링", Kind.Interactive, Mount.Floor, Collision.None, 3, 3, R0, '%'),
            E("LabDefenseLaser", "방어 레이저포", Kind.Interactive, Mount.Floor, Collision.None, 3, 3, R0, '{'),
            E("LabTractorBeam", "견인 광선 발사기", Kind.Mobility, Mount.Rot, Collision.None, 2, 1, RA, '}'),
            E("LabPathCrane", "연구소 경로 크레인", Kind.Mobility, Mount.Any, Collision.None, 2, 4, R0, 'y'),
            E("LabGrappleNode", "자기 그래플 노드", Kind.Mobility, Mount.Any, Collision.None, 2, 4, R0, 'k'),
            // 함정(포탑 받침 3×3 — 3차: 포탑 Enemy를 낸다 · 광학 시험 사출기)
            E("LabTurretFloor", "지상 포탑", Kind.Trap, Mount.Floor, Collision.None, 3, 3, R0, 'f'),
            E("LabTurretCeiling", "천장 포탑", Kind.Trap, Mount.Ceiling, Collision.None, 3, 3, R0, ';'),
            E("LabLaserEmitter", "광학 시험 사출기", Kind.Trap, Mount.Rot, Collision.None, 1, 1, RA, '/'),
            // 파괴형(적재 구역 — 4차 2026-12-02: 충돌 None, 그냥 부서지는 Prop)
            E("LabStorageCrate", "보관 상자", Kind.Destructible, Mount.Floor, Collision.None, 1, 1, R0, '1'),
            E("LabEquipmentCase", "장비 케이스", Kind.Destructible, Mount.Floor, Collision.None, 2, 2, R0, '2'),
            E("LabSpecimenTank", "표본 수조", Kind.Destructible, Mount.Floor, Collision.None, 1, 3, R0, '3'),
            E("LabServerRack", "서버 랙", Kind.Destructible, Mount.Floor, Collision.None, 1, 2, R0, '4'),
            E("LabSupplyCart", "장비 카트", Kind.Destructible, Mount.Floor, Collision.None, 2, 1, R0, '5'),
            // 플랫폼
            E("LabPanelPlatform", "패널 발판", Kind.Platform, Mount.Any, Collision.OneWay, 3, 1, R0, '_'),
            E("LabLabBench", "실험대", Kind.Platform, Mount.Floor, Collision.Solid, 3, 2, R0, '('),
            // 장식
            E("LabSiegeHatch", "격리 해치", Kind.Decoration, Mount.Any, Collision.None, 3, 3, R0, '<'),
            E("LabSecurityCamera", "감시 카메라", Kind.Decoration, Mount.Any, Collision.None, 1, 1, RA, ':'),
            E("LabMonitorWall", "모니터 벽", Kind.Decoration, Mount.Any, Collision.None, 4, 3, R0, '6'),
            E("LabObservationWindow", "관측창", Kind.Decoration, Mount.Any, Collision.None, 6, 4, R0, '7'),
            E("LabOpticsBench", "광학 실험대", Kind.Decoration, Mount.Floor, Collision.None, 4, 2, R0, '8'),
            E("LabWarningSign", "경고 표지", Kind.Decoration, Mount.Any, Collision.None, 2, 2, R0, '9'),
            E("LabCableTray", "케이블 트레이", Kind.Decoration, Mount.Any, Collision.None, 4, 1, R0, '0'),
        };
        Entry Of(string name) => list.First(e => e.prefabName == name);
        // 중력형 파괴 Prop(표본 수조는 고정)
        foreach (var name in new[] { "LabStorageCrate", "LabEquipmentCase", "LabServerRack", "LabSupplyCart" }) Of(name).gravity = true;
        // 포탑 받침: 조준 사격이라 고정 위험 모양은 없다(차지 칸만 — v4-5 묶음·T10 간격은 그대로 받는다). 3차: 받침(PropTurretMount)은 배치 설정이 없어 위상 키도 없다
        // (포탑 Enemy의 사격 박자는 패턴 SO — 묶음 안전 경로는 사이 안전 칸 4로).
        foreach (var name in new[] { "LabTurretFloor", "LabTurretCeiling" }) { var turret = Of(name); turret.danger = Danger.None; turret.phaseKey = ""; }
        // 광학 시험 사출기 = 소형 레이저 사출기 Variant(흰 하우징): 광선 위험·위상·예고(Prefab 기본 0.2초 — 템플릿은 0.5초 이상으로 둔다).
        var laser = Of("LabLaserEmitter"); laser.danger = Danger.Ray; laser.phaseKey = "welderOffset"; laser.warningKey = "welderCharge"; laser.warningDefault = .2f;
        // 이동 장치(도달성 검사 — 차지 칸은 늘지 않는다). 경로 크레인(LabPathCrane)은 컴포넌트(PropCraneHook)로 크레인 간선이 된다.
        var beam = Of("LabTractorBeam"); beam.transit = Transit.Beam; beam.transitKey = "beamLength"; beam.transitDefault = 12f;
        // 템플릿에 직접 두지 않는 실물(목표 SO가 출구 자리에 세운다)
        Of("LabServerGate").templateAllowed = false;
        Of("LabServerGate").note = "서버 겸 출구 문(DungeonPropExitGate Variant) 실물은 목표 SO(LabRoomClearObjective exitPrefab)가 서버 홀 출구 자리에 세웁니다 — "
            + "템플릿에는 DungeonExitSlot(5×6)을 홀 바닥 가운데 놓으세요(맵 층 직접 배치 금지).";
        Of("LabShieldField").note = "↑로 펴는 반구 방어 필드(5차 사용자 결정 — 예전처럼 fieldHold(기본 8초) 동안 서 있다가 접히고 fieldCooldown(기본 3초) 재사용 대기, 받침 게이지 8칸이 남은 유지 시간·대기 진행을 보인다; 반지름 fieldRadius 2.5~5·기본 3.5칸): "
            + "발생기 위 바닥 가운데를 중심으로 펼쳐져 모든 적 공격(탄·레이저·Bomber 폭탄 — DESIGN_V3 §3.7)을 막는다. "
            + "돔 안이 엄호 자리가 되게 양옆 2칸씩 서는 바닥을 두고 돔 안에 고체를 두지 않는다. "
            + "서버 홀 2~4개(5차 — 3차 값으로 되돌림), 일반 전투 방마다 1~2개(5차 사용자 결정 — 서버 홀에만 모으지 않는다, 없으면 권장 알림).";
        Of("LabTractorBeam").note = "회전 0 위·1 왼쪽·2 아래·3 오른쪽으로 쏜다(붙는 면은 반대쪽). 광선 칸(발사기 옆부터 beamLength칸, 폭 2)은 고체와 겹치지 않게.";
        Of("LabPathCrane").note = "DungeonPropCraneHook Variant(기능·설정 키 동일 — cranePathCount·cranePath{i}X/Y·craneSpeed·zipRadius, 경로 규칙 v4-3·T10도 같다). "
            + "연구소 방마다 정확히 1개(관리자 시험장 제외) — 방의 한쪽 끝(출입구 쪽)에서 반대쪽 끝까지(가로 방 좌↔우·세로 방 아래↔위·네모/L 대각).";
        Of("LabGrappleNode").note = "DungeonPropCraneAnchor Variant(기능 동일) — 템플릿당 0~2개, 일부 템플릿에만. 방의 끝과 끝을 잇는 이동은 LabPathCrane.";
        Of("LabTurretFloor").note = "포탑 받침 3×3(PropTurretMount — 방을 세우면 포탑 Enemy LabSentryFloor(체력 90)를 등장 연출 없이 즉시 낸다, 방 클리어 조건에서 빠짐 — DESIGN_V3 §3.6). "
            + "배치 설정 없음. 같은 받침 2~5기를 한 줄 등간격으로, 사이 안전 칸 4(간격 7칸), 방어 필드 엄호와 짝.";
        Of("LabTurretCeiling").note = "포탑 받침 3×3(천장 — 포탑 Enemy LabSentryCeiling(체력 70)을 즉시 낸다, DESIGN_V3 §3.6). 천장 위 칸이 지형. 배치 설정 없음. "
            + "같은 받침 2~5기를 한 줄 등간격으로, 차지 칸 사이 4칸.";
        Of("LabLaserEmitter").note = "DungeonPropLaserEmitter Variant(흰 하우징) — 회전 0 위·1 왼쪽·2 아래·3 오른쪽으로 쏜다. 한 방 최대 2개·서로 10칸 이상, 대기 welderIdle 4.5초 이상·"
            + "welderOffset으로 엇갈림, 예고 welderCharge 0.5초 이상. 광선이 고체에서 끝나게 두어 경로 크레인 길을 남긴다.";
        Of("LabSiegeHatch").note = "서버 홀 습격대 출현 자리(hatchKind 0 지상 = 뒤 벽 · 1 공중 = 천장). 서버 홀 밖에서는 장식으로만 선다.";
        Of("LabRemoteConsole").note = "원격 방어 콘솔(DESIGN_V3 §3.3) — 그 방을 제압한 뒤 ↑: consoleKind 0 게틀링·1 레이저포는 서버 홀 장치를 원격 조종(Player는 그 자리 — 4차: 무한히 쏜다, "
            + "같은 종류 장치가 여럿이면 무기 교체 키로 바꾼다), 3 방어막 즉시 재생성·4 서버 회복은 바로 작동(이 둘만 콘솔마다 던전당 1회). "
            + "7차(사용자 — 전격 수류탄 방어 시설 삭제): 값 2(전격 수류탄 원격)는 지웠다 — 남아 있으면 검사 오류(게틀링 0·레이저포 1로). "
            + "W1 방마다(일반 방 + 휴식 방 — 서버 홀·W2 대기실·시험장 제외) 무기 원격 콘솔(0·1) 1개 이상(없으면 오류 — 6차), "
            + "템플릿당 2개까지(무기 1 + 지원 1), W1 분포 게틀링 11·레이저포 10·방어막 1·회복 1(7차). 출입구 띠에서 3칸 이상 떨어진 서는 면, 서버 홀 금지.";
        Of("LabTeleportPad").note = "DungeonTeleportPad Variant(연구소 외형 — 기능·크기 6×4·받침 1줄 고체·소리 같음). 꼬리표 TeleportHub(큰 방)·TeleportNode(작은 방 — 덧붙는 중계 노드)와 함께 "
            + "맵 층에 둔다(전투훈련 텔레포트와 같은 배치·검사 규칙 — 위는 비우고, 생성 구역과 겹치지 않고, 다른 상호작용 지점과 3.5칸). Lab 테마는 원본 DungeonTeleportPad 금지.";
        Of("LabDefenseGatling").note = "방어 게틀링(3×3 — 받침 고정, 머리가 360도로 돈다(5차), 과열 없이 무한 연사): 장치에서 ↑로 직접 조종(서버 홀 장치는 원격 콘솔(게틀링 원격)로도). "
            + "서버 홀 바닥 좌우 2기(5차 — 3차 값) · 일반 전투 방마다 방어 장치 1개쯤(큰 방 2개까지, 종류는 방마다 섞어 — 5차 사용자 결정, 없으면 권장 알림). "
            + "방을 넓게 보는 가운데·높은 서는 면이 좋다 — 서버 홀에서는 서버·격리 해치와 고체 없는 사선.";
        Of("LabDefenseLaser").note = "방어 레이저포(3×3 — 충전 → 관통 사격, 머리가 360도로 돈다(5차), 재사용 대기 없음): 장치에서 ↑로 직접 조종(서버 홀 장치는 원격 콘솔(레이저포 원격)로도). "
            + "서버 홀 2기(7차 — 지운 전격 수류탄 발사기 자리까지) · 일반 전투 방마다 방어 장치 1개쯤(종류는 방마다 섞어 — 5차 사용자 결정). "
            + "관통이라 긴 통로·협곡·세로 갱도를 길게 보는 자리가 좋다 — 서버 홀에서는 서버·격리 해치와 고체 없는 사선.";
        return list;
    }

    // ───────── 최종훈련(Summit 테마 — 2026-12-08 시설 최상층) ─────────
    /// <summary>최종훈련 테마 폴더 이름(Assets/Data/Dungeon/Templates/Summit)과 최종훈련 Prefab 이름 머리.</summary>
    public const string SummitTheme = "Summit", SummitPrefix = "Summit";
    /// <summary>Summit 테마 규칙 이유(시드 — DungeonPropCatalogSetup이 규칙이 없으면 더하고, 있으면 시드 금지 이름 중 빠진 것만 더한다).</summary>
    public const string SummitThemeReason = "최종훈련(Summit 테마) 템플릿에는 최종훈련 Prop(Summit*)과 공용 던전 항목(출입구·출구/도착 자리·생성 구역·수리대·점프대·목표 자리 표식 — 샘플 자리)·"
        + "공용 함정(피스톤·톱날·가시·증기·소형 레이저 등 — 재스킨 없이)만 둡니다 — 이동 크레인은 SummitPathCrane, 고정 크레인은 SummitGrappleNode, "
        + "텔레포트는 SummitTeleportPad(원본 DungeonTeleportPad의 최상층 Variant)를 씁니다. 원본 크레인·원본 텔레포트·레버·출구 문 실물·연구소 Prop·공장 장식·발판·파괴형·컨베이어는 두지 않습니다.";
    /// <summary>
    /// 최종훈련(Summit 테마)에서도 쓰는 공용 항목: 연구소 공용 항목(<see cref="LabNeutralPrefabs"/>) + 목표 자리 표식 DungeonObjectiveSlot(샘플 보관 장치가 서는 샘플 자리 — Lab과 달리 허용).
    /// 공용 함정(기본 시드의 Kind.Trap — 연구소 Lab* 제외)도 재스킨 없이 그대로 쓴다(<see cref="SummitForbiddenPrefabs"/>가 금지하지 않는다 — 템플릿 검사 규칙 'Summit 외형'과 같은 기준).
    /// </summary>
    public static readonly string[] SummitNeutralPrefabs = LabNeutralPrefabs.Append("DungeonObjectiveSlot").ToArray();
    /// <summary>
    /// 최종훈련(Summit 테마) 금지 목록: 기본 테마 시드 항목 중 Summit Prop·공용 항목(<see cref="SummitNeutralPrefabs"/>)·공용 함정을 뺀 전부 — 원본 크레인 2종(Summit은 SummitPathCrane·
    /// SummitGrappleNode)·원본 텔레포트(SummitTeleportPad)·레버·출구 문 실물(목표 SO가 출구 자리에 SummitExitGate를 세움)·연구소 Prop·공장 장식·발판·파괴형·컨베이어·장식 레일
    /// + 옛 사출기 LaserEmitterCell. 출구 문·샘플 보관 장치 실물(SummitExitGate·SummitSamplePod)은 금지 목록 대신 templateAllowed = false로 숨긴다.
    /// </summary>
    public static string[] SummitForbiddenPrefabs() => DefaultEntries()
        .Where(e => !e.prefabName.StartsWith(SummitPrefix, StringComparison.Ordinal) && Array.IndexOf(SummitNeutralPrefabs, e.prefabName) < 0
            && !(e.kind == Kind.Trap && !e.prefabName.StartsWith(LabPrefix, StringComparison.Ordinal)))
        .Select(e => e.prefabName).Append("LaserEmitterCell").Distinct().ToArray();

    /// <summary>
    /// 최종훈련 2차(2026-12-10)에서 지운 Summit Prop — 대리석 기둥·시안 표시 기둥·테라스 화단·유리 진열장. 생성 도구(SummitPropSetup)가 Prefab을 지우고,
    /// DungeonPropCatalogSetup이 Prefab이 없어진 항목을 카탈로그 에셋에서 지운다(Prefab이 남아 있으면 남기고 알린다).
    /// </summary>
    public static readonly string[] SummitRetiredPrefabs = { "SummitMarbleColumn", "SummitCyanPylon", "SummitPlanter", "SummitGlassCase" };

    /// <summary>
    /// 최종훈련(Summit 테마) Prop 시드(2026-12-08 — 카탈로그 계약: 한글 이름·종류·설치면·충돌·크기). Prefab은 Assets/Prefabs/Environment/DungeonProps/Summit/
    /// (생성 도구 tools/Unity/SummitPropSetup.cs). 이동 크레인·고정 크레인·텔레포트·출구 문은 원본 Prefab Variant(기능·설정 키·크기가 같다 — 외형만 SummitSkin)이고,
    /// 출구 문·샘플 보관 장치 실물은 목표 SO가 자리 표식에 세워 템플릿에 직접 두지 않는다. 크기는 생성 도구 Run이 Prefab의 WaveEnvironmentTool 점유 칸과 맞춘다(Prefab이 정본).
    /// </summary>
    public static List<Entry> SummitEntries()
    {
        const int R0 = Rotation0;
        var list = new List<Entry>
        {
            // 시설(이동·상호작용 — 원본 Variant)
            E("SummitPathCrane", "최상층 이동 크레인", Kind.Mobility, Mount.Any, Collision.None, 2, 4, R0, 'π'),
            E("SummitGrappleNode", "최상층 고정 크레인", Kind.Mobility, Mount.Any, Collision.None, 2, 4, R0, 'γ'),
            E("SummitTeleportPad", "최상층 텔레포트 중계기", Kind.Interactive, Mount.Floor, Collision.Base, 6, 4, R0, 'T'),
            // 플랫폼
            E("SummitMarblePlatform", "대리석 발판", Kind.Platform, Mount.Any, Collision.OneWay, 3, 1, R0, 'μ'),
            // 장식(2차 2026-12-10 — 훈련 시설 장식 7종, 대리석 기둥·시안 표시 기둥·테라스 화단은 SummitRetiredPrefabs)
            E("SummitObservationWindow", "하층 관측 통창", Kind.Decoration, Mount.Any, Collision.None, 6, 4, R0, 'ω'),
            E("SummitScoreBoard", "훈련 기록 전광판", Kind.Decoration, Mount.Any, Collision.None, 4, 2, R0, 'ζ'),
            E("SummitTargetRail", "이동 표적 레일", Kind.Decoration, Mount.Any, Collision.None, 6, 2, R0, 'ρ'),
            E("SummitHoloTarget", "홀로그램 표적대", Kind.Decoration, Mount.Floor, Collision.None, 2, 3, R0, 'η'),
            E("SummitArmoryRack", "훈련 무장 거치대", Kind.Decoration, Mount.Floor, Collision.None, 3, 3, R0, 'α'),
            E("SummitDroneDock", "드론 정비 거치대", Kind.Decoration, Mount.Ceiling, Collision.None, 2, 3, R0, 'δ'),
            E("SummitZonePillar", "구역 번호 기둥", Kind.Decoration, Mount.Floor, Collision.None, 1, 6, R0, 'ι'),
            E("SummitSensorMast", "계측 센서 기둥", Kind.Decoration, Mount.Floor, Collision.None, 1, 4, R0, 'ψ'),
            // 파괴형(충돌 None — 4차 사용자 결정과 같다. 유리 진열장은 SummitRetiredPrefabs)
            E("SummitSafetyGlass", "유리 방호판", Kind.Destructible, Mount.Floor, Collision.None, 1, 3, R0, 'θ'),
            E("SummitSupplyCrate", "보급 상자", Kind.Destructible, Mount.Floor, Collision.None, 1, 1, R0, 'σ'),
            E("SummitTargetDummy", "훈련 표적 더미", Kind.Destructible, Mount.Floor, Collision.None, 1, 2, R0, 'φ'),
            // 실물(목표 SO가 자리 표식에 세운다 — 템플릿에 두지 않음)
            E("SummitExitGate", "최상층 출구 문(실물)", Kind.Interactive, Mount.Back, Collision.None, 5, 6, R0, 'Ξ'),
            E("SummitSamplePod", "샘플 보관 장치(실물)", Kind.Interactive, Mount.Back, Collision.None, 4, 6, R0, 'Σ'),
        };
        Entry Of(string name) => list.First(e => e.prefabName == name);
        // 중력형 파괴 Prop(유리 방호판·표적 더미는 고정)
        Of("SummitSupplyCrate").gravity = true;
        // 템플릿에 직접 두지 않는 실물(목표 SO가 자리 표식에 세운다)
        Of("SummitExitGate").templateAllowed = false;
        Of("SummitExitGate").note = "최상층 출구 문(DungeonPropExitGate Variant) 실물은 목표 SO(SummitSamples exitPrefab)가 시작 방 출구 자리에 세웁니다 — "
            + "템플릿에는 DungeonExitSlot(5×6)을 놓으세요(맵 층 직접 배치 금지).";
        Of("SummitSamplePod").templateAllowed = false;
        Of("SummitSamplePod").note = "샘플 보관 장치(PropSummitSamplePod — 방을 클리어하면 열리고 ↑로 샘플을 집는다) 실물은 목표 SO(SummitSamples — SampleObjectiveSO samplePrefab)가 "
            + "목표 자리에 세웁니다 — 템플릿에는 DungeonObjectiveSlot(4×6, 샘플 자리)을 놓으세요(맵 층 직접 배치 금지).";
        // 이동 장치(원본 Variant — 설정 키·검사 규칙이 원본과 같다)
        Of("SummitPathCrane").note = "DungeonPropCraneHook Variant(기능·설정 키 동일 — cranePathCount·cranePath{i}X/Y·craneSpeed·zipRadius, 경로 규칙 v4-3·T10도 같다). "
            + "큰 방의 절반 이상에 둔다 — 방의 한쪽 끝(출입구 쪽)에서 반대쪽 끝까지(승강 통로·격납고 등).";
        Of("SummitGrappleNode").note = "DungeonPropCraneAnchor Variant(기능·설정 키 동일). 최상층 방은 작은 방도 크레인(이동 또는 고정) 1개 이상(NoCrane 꼬리표 제외).";
        Of("SummitTeleportPad").note = "DungeonTeleportPad Variant(최상층 외형 — 기능·크기 6×4·받침 1줄 고체·소리 같음). 꼬리표 TeleportHub(큰 방)·TeleportNode(작은 방)와 함께 "
            + "맵 층에 둔다(전투훈련 텔레포트와 같은 배치·검사 규칙 — 위는 비우고, 생성 구역과 겹치지 않고, 다른 상호작용 지점과 3.5칸). Summit 테마는 원본 DungeonTeleportPad 금지.";
        Of("SummitMarblePlatform").note = "대리석 OneWay 발판(윗줄 통과 — 윗면 시안 선은 Summit 보행판과 같은 규칙, LabPanelPlatform 선례).";
        Of("SummitObservationWindow").note = "뒤 벽 하층 관측 통창(충돌 없음 — 노을 하늘 아래 기존 훈련동이 내려다보인다, 탑·갠트리 불빛 깜박임). 주로 작은 방 뒤 벽 높은 곳.";
        Of("SummitScoreBoard").note = "훈련 기록 전광판(충돌 없음) — 실제 값만 보인다: 층 경과 시간 mm:ss와 운반 중인 샘플 수(캡슐 3칸). 가짜 기록·순위는 없다.";
        Of("SummitTargetRail").note = "이동 표적 레일(충돌 없음 — 표적이 레일을 따라 약 4초에 한 번 왕복). 벽 높은 곳.";
        Of("SummitHoloTarget").note = "홀로그램 표적대(충돌 없음 — 바닥 투사기 + 투사 원뿔 + 표적 고리, 눈금이 돌고 주사선이 깜박인다).";
        Of("SummitArmoryRack").note = "훈련 무장 거치대(충돌 없음 — 해머·검·발사기 칸 3, 칸마다 시안 점).";
        Of("SummitDroneDock").note = "천장에 매단 드론 정비 거치대(충돌 없음 — 드론이 위아래로 살짝 뜨고 흰 표시등이 깜박인다).";
        Of("SummitZonePillar").note = "구역 번호 기둥(충돌 없음 — 시안 상감을 따라 빛 조각이 위로 흐른다).";
        Of("SummitSensorMast").note = "계측 센서 기둥(충돌 없음 — 높이 눈금 1·2·3, 머리 라이다 창의 시안 점이 좌우로 훑는다).";
        Of("SummitSafetyGlass").note = "부서지는 유리 방호판(고정형 — 중력 없음, 충돌 없음, 흰 발광 외곽 없음).";
        Of("SummitSupplyCrate").note = "부서지는 보급 상자(중력형 — 중력형 위에 쌓지 않는다, 충돌 없음).";
        Of("SummitTargetDummy").note = "부서지는 훈련 표적 더미(고정형 — 부서지면 표적판이 떨어져 눕는다, 충돌 없음).";
        return list;
    }
}
