using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// 최상층(Summit 테마) 템플릿 규칙 — 2026-12-08 최종훈련(흰 대리석 + 시안 최상층 던전, 샘플 3개·추적자·W2 Nightmare 결전).
// 2026-12-10 2차: 시설 훈련장 컨셉으로 템플릿 24종을 새로 짰다(넓음 8·보통 8·좁음 8 — 사용자 결정 1:1:1). 옛 1차 템플릿 21종·옛 Prop 7종은 퇴역.
// 테마 폴더 'Summit'(Assets/Data/Dungeon/Templates/Summit)의 템플릿에 더하는 규칙(규칙 이름 'Summit …'). 목표 자리 1~2(전투 후보 — v4-7)·큰 방 크레인(v4-3)·
// 출입구·도달성·함정·생성 구역 등 기본 규칙은 기본 테마(Combat)와 같은 경로로 받는다(연구소처럼 끄는 규칙은 없다).
//  S1 크레인: 작은 방도 크레인(이동 크레인 SummitPathCrane·고정 크레인 SummitGrappleNode) 1개 이상(엄격이면 오류 — 기본 규칙은 작은 방 경고). NoCrane 꼬리표는 예외.
//  S2 외형·금지 Prop: 경로 크레인·고정 크레인·텔레포트는 최상층 Variant(SummitPathCrane·SummitGrappleNode·SummitTeleportPad)를 쓴다(원본 DungeonPropCraneHook·
//     DungeonPropCraneAnchor·DungeonTeleportPad는 오류). 출구 문 SummitExitGate·샘플 보관 장치 SummitSamplePod는 런타임이 자리 표식(출구 자리·목표 자리)에 세우는 실물이라
//     템플릿에 두지 않는다(오류). 그 밖에는 최상층 Prop(Summit*)·공용 Prop(출입구·출구/도착/목표 자리·생성 구역·수리대·점프대)·공용 함정(카탈로그 Trap — 연구소 Lab* 제외)만 쓴다.
//     카탈로그 테마 규칙 'Summit'(DungeonPropCatalogSO ThemeRule — T6 테마 금지)이 이미 금지한 Prefab은 그쪽이 알리므로 여기서 다시 알리지 않는다.
//     2차 퇴역 Prop(SummitRetiredProps — 대리석 기둥·시안 기둥·화단·유리 진열장과 시안 임시 이름)은 대체 Prop을 알리는 오류로 본다.
//  S3 시작 방: 출구 자리(DungeonExitSlot)는 템플릿당 0~1개. SummitStartAtrium = 출구 자리 1·allowAsStart·NoCrane 아님(샘플 3개를 모아 돌아오는 출구 — 출구 문이 그 자리에 선다).
//  S4 W2 대기실·휴식: 도착 자리(DungeonArrivalSlot)는 템플릿당 0~1개. SummitPrepVestibule = 도착 자리 1·수리대·Rest·allowAsStart.
//     휴식(Rest) 방은 수리대 필수(엄격이면 오류 — 기본 규칙은 경고, 최상층 휴식 방은 추적자를 피하는 안전 방이라 정비가 본래 기능).
//  S5 보스 방: 역할 Boss 템플릿은 보스 표시 적 구성에 Nightmare가 있고, 실내 외접 사각형이 가로 40·세로 20 이상, NoStart 꼬리표(엄격이면 오류).
//  S6 배경 변형(2차): backdropVariant — 설계 목록의 넓은 방 1(A 관제 갤러리)·보통·좁은 큰 방 2(C 시험 홀)·작은 방(정적 벽면) 0(엄격이면 오류).
//     설계 목록 밖 방은 정적 벽면인데 0이 아니면 오류, 시차 배경인데 1·2가 아니면 권장 알림.
//  S7 원형 코어(2차): 원형 방(SummitSparringRing·SummitCentrifugeCell) 가운데 코어 칸이 모두 지형 고체, 코어 위·아래 3칸(코어 가로 범위)에 지형 고체 없음
//     (거미 추적자가 비행 길찾기로 원 가운데를 질러 오지 못하게 하고, 코어를 돌아 나가는 길은 남긴다).
//  S8 좁은 통로(2차): 좁은 방 8종은 모든 실내 빈 칸(지형·고체 Prop 제외)이 3×3 빈 칸 창 하나에 들어간다(통로 높이·폭 3칸 이상 — 추적자를 피할 최소 공간).
//  S9 방 역할(2차): 휴식 SummitRecoveryBay = Rest, 허브 SparringRing·DroneDome = TeleportHub, 끝점 SummitTransitPod = TeleportNode·DeadEnd·NoStart(엄격이면 오류).
//     고정 방(시작·대기실·보스)과 휴식 방에는 샘플 자리(DungeonObjectiveSlot)를 두지 않는다(오류). 큰 방(보스 제외)은 이동 크레인·전망 유리창을 권장(알림).
// 던전 전체 구성(24종·크기 무리 8/8/8·큰 방 이동 크레인 비율·텔레포트 허브/끝점·W1 휴식 방·출구 자리 = 도착 자리 좌표)은 템플릿 하나로 볼 수 없어
// 빌더(tools/Unity/DungeonTemplateBuilder.cs) CheckSummit 요약이 아래 공개 상수로 알린다.
public static partial class DungeonTemplateValidation
{
    /// <summary>최상층 테마 이름(템플릿 폴더 이름)·Prop 이름 머리.</summary>
    public const string SummitTheme = "Summit", SummitPrefix = "Summit";
    /// <summary>W1 고정 시작 방(출구 자리)·W2 대기실(도착 자리)·보스 방 템플릿 이름.</summary>
    public const string SummitStartName = "SummitStartAtrium", SummitPrepName = "SummitPrepVestibule", SummitBossName = "SummitBossSkyDeck";
    /// <summary>2차: W1 휴식 방(Rest)·텔레포트 끝점(TeleportNode·DeadEnd·NoStart) 템플릿 이름.</summary>
    public const string SummitRestName = "SummitRecoveryBay", SummitNodeName = "SummitTransitPod";
    /// <summary>2차: 텔레포트 허브(TeleportHub) 템플릿 이름.</summary>
    public static readonly string[] SummitHubNames = { "SummitSparringRing", "SummitDroneDome" };
    /// <summary>최상층 Variant 이름(이동 크레인·고정 크레인·텔레포트 중계기).</summary>
    public const string SummitPathCraneName = "SummitPathCrane", SummitGrappleName = "SummitGrappleNode", SummitTeleportPadName = "SummitTeleportPad";
    /// <summary>2차 S9: 큰 방 높이 체감 장식(하층 관측 통창).</summary>
    public const string SummitWindowName = "SummitObservationWindow";
    /// <summary>S5: 보스 방 보스·실내 최소 크기(칸).</summary>
    public const string SummitBossEnemyName = "Nightmare";
    public const int SummitBossMinWidth = 40, SummitBossMinHeight = 20;
    /// <summary>빌더 요약: 큰 방 가운데 이동 크레인이 있는 방의 비율 하한(절반 이상).</summary>
    public const float SummitPathCraneShareMin = .5f;
    /// <summary>S2: 런타임이 자리 표식에 세우는 실물(템플릿 배치 금지).</summary>
    public static readonly string[] SummitRuntimeOnly = { "SummitExitGate", "SummitSamplePod" };
    /// <summary>2차: 넓은 방 8종(배경 변형 1 — A 관제 갤러리).</summary>
    public static readonly string[] SummitWideNames =
    {
        SummitStartName, SummitPrepName, SummitBossName, "SummitGrandStair", "SummitFiringRange", "SummitObservationGallery", "SummitSparringRing", "SummitDroneDome",
    };
    /// <summary>2차: 보통 방 8종(큰 방은 배경 변형 2 — C 시험 홀, 작은 방은 정적 벽면 0).</summary>
    public static readonly string[] SummitMediumNames =
    {
        SummitRestName, SummitNodeName, "SummitCentrifugeCell", "SummitReflexRange", "SummitObstacleCourse", "SummitTierTower", "SummitClimbWall", "SummitTerraceDescent",
    };
    /// <summary>2차: 좁은 방 8종(큰 방은 배경 변형 2, 작은 방은 0 — S8 통로 3칸 이상).</summary>
    public static readonly string[] SummitNarrowNames =
    {
        "SummitLaserCorridor", "SummitCrawlDuct", "SummitStepTunnel", "SummitVentRiser", "SummitHourglass", "SummitTwinDeck", "SummitZigzagShaft", "SummitKillHouse",
    };
    /// <summary>최상층 템플릿 24종 이름(설계 목록 — 넓음·보통·좁음 순. 빌더 요약이 빠진 이름을 알린다).</summary>
    public static readonly string[] SummitTemplateNames = SummitWideNames.Concat(SummitMediumNames).Concat(SummitNarrowNames).ToArray();
    /// <summary>2차에 퇴역한 1차 템플릿 21종(빌더가 Summit 폴더의 남은 에셋을 지우고, 던전 설정 도구가 W1 후보에서 뺀다).</summary>
    public static readonly string[] SummitRetiredTemplateNames =
    {
        "SummitRestSanctum", "SummitRelayNode", "SummitSkyBridge", "SummitColonnade", "SummitObservatoryDome", "SummitLiftShaft", "SummitBellTower",
        "SummitGrandGallery", "SummitCistern", "SummitTerraceGarden", "SummitArchiveStacks", "SummitWindTunnel", "SummitCouncilHall", "SummitSpireStair",
        "SummitSolarArray", "SummitMaintenanceRing", "SummitReliquary", "SummitSignalMast", "SummitSkyHangar", "SummitPressureLock", "SummitCrossroads",
    };
    /// <summary>2차 퇴역 Prop(지운 Prop과 시안 임시 이름) → 대체 안내. 빌더 사양 검사와 S2가 오류로 알린다.</summary>
    public static readonly Dictionary<string, string> SummitRetiredProps = new Dictionary<string, string>
    {
        { "SummitMarbleColumn", "SummitZonePillar(구역 번호 기둥)" },
        { "SummitCyanPylon", "SummitZonePillar(구역 번호 기둥)" },
        { "SummitPlanter", "대체 없음(장식은 SummitArmoryRack·SummitSensorMast 등 훈련 장식)" },
        { "SummitGlassCase", "SummitSafetyGlass(유리 방호판)" },
        { "SummitTargetStand", "SummitHoloTarget(홀로그램 표적대 2×3)" },
        { "SummitTrainingDummy", "SummitTargetDummy(표적 더미 1×2)" },
        { "SummitTrainingScreen", "SummitScoreBoard(훈련 진행 전광판 4×2)" },
    };
    /// <summary>2차 S6: 배경 변형 번호 — 1 = A 관제 갤러리(넓은 방), 2 = C 시험 홀(보통·좁은 큰 방). 0 = 배경 Prefab 기본 변형(정적 벽면 방).</summary>
    public const int SummitVariantWide = 1, SummitVariantHall = 2;
    /// <summary>2차 S7: 원형 방 가운데 코어(템플릿 좌표 — 왼쪽 아래 칸·가로·세로)와 코어 위·아래에 비워 둘 칸 수.</summary>
    public static readonly Dictionary<string, RectInt> SummitCores = new Dictionary<string, RectInt>
    {
        { "SummitSparringRing", new RectInt(15, 9, 7, 5) },
        { "SummitCentrifugeCell", new RectInt(8, 3, 5, 3) },
    };
    public const int SummitCoreMargin = 3;
    /// <summary>2차 S8: 좁은 방 통로 높이·폭 하한(칸).</summary>
    public const int SummitPassageMin = 3;
    // S2: 원본 → 최상층 Variant.
    static readonly Dictionary<string, string> SummitVariantOf = new Dictionary<string, string>
    {
        { "DungeonPropCraneHook", SummitPathCraneName }, { "DungeonPropCraneAnchor", SummitGrappleName }, { "DungeonTeleportPad", SummitTeleportPadName },
    };
    // S2: 테마와 무관한 공용 Prop(연구소 중립 목록 + 목표 자리 표식 — 최상층은 샘플 자리로 쓴다).
    static readonly HashSet<string> SummitNeutral = new HashSet<string>
    {
        "DungeonPipeDoor", "DungeonExitSlot", "DungeonArrivalSlot", "DungeonObjectiveSlot", "DungeonSpawnZone", "DungeonPropRepairStation", "JumpPadCell",
    };
    const string SummitExitSlot = "DungeonExitSlot", SummitArrivalSlot = "DungeonArrivalSlot", SummitObjectiveSlot = "DungeonObjectiveSlot", SummitRepair = "DungeonPropRepairStation";

    public static bool IsSummitTheme(Options options) => options != null && options.Theme == SummitTheme;

    /// <summary>S2: 최상층 템플릿에 둘 수 없는 Prop인지(카탈로그 테마 규칙과 별개 — 최상층 Prop·공용 Prop·공용 함정만 허용). 카탈로그 밖 Prefab은 다른 규칙이 본다.</summary>
    public static bool SummitForbiddenProp(string prefabName, DungeonPropCatalogSO.Entry entry)
    {
        if (string.IsNullOrEmpty(prefabName) || entry == null) return false;
        if (prefabName.StartsWith(SummitPrefix, StringComparison.Ordinal) || SummitNeutral.Contains(prefabName)) return false;
        return prefabName.StartsWith(DungeonPropCatalogSO.LabPrefix, StringComparison.Ordinal) || entry.kind != DungeonPropCatalogSO.Kind.Trap;
    }

    /// <summary>2차 S6: 설계 목록 방의 기대 배경 변형 번호(목록 밖이면 null). 정적 벽면 방 0·넓은 방 1·그 밖의 시차 배경 방 2.</summary>
    public static int? SummitVariantFor(string templateName, DungeonBackdropMode resolved)
    {
        if (string.IsNullOrEmpty(templateName) || Array.IndexOf(SummitTemplateNames, templateName) < 0) return null;
        if (resolved != DungeonBackdropMode.Parallax) return 0;
        return Array.IndexOf(SummitWideNames, templateName) >= 0 ? SummitVariantWide : SummitVariantHall;
    }

    /// <summary>2차 S9: 설계상 반드시 있어야 하는 생성 규칙 꼬리표(없으면 None).</summary>
    public static DungeonRoomTags SummitRequiredTags(string templateName)
    {
        if (templateName == SummitPrepName || templateName == SummitRestName) return DungeonRoomTags.Rest;
        if (templateName == SummitBossName) return DungeonRoomTags.NoStart;
        if (templateName == SummitNodeName) return DungeonRoomTags.TeleportNode | DungeonRoomTags.DeadEnd | DungeonRoomTags.NoStart;
        if (Array.IndexOf(SummitHubNames, templateName) >= 0) return DungeonRoomTags.TeleportHub;
        return DungeonRoomTags.None;
    }

    static void SummitRules(DungeonRoomTemplateSO template, Model model, List<CraneRoute> cranes, List<Placed> traps, Sink sink)
    {
        var items = model.Items;
        bool noCrane = template.HasTag(DungeonRoomTags.NoCrane);

        // S1 크레인(작은 방도 — 큰 방은 기본 v4-3이 오류로 본다).
        sink.Rule = "Summit 크레인";
        if (cranes.Count == 0 && !noCrane && template.sizeClass == DungeonRoomSize.Small)
            sink.Firm($"크레인이 없습니다. 최상층 방은 작은 방도 크레인 1개 이상(이동 크레인 {SummitPathCraneName} 또는 고정 크레인 {SummitGrappleName})을 둡니다.");

        // S2 외형·금지 Prop.
        sink.Rule = "Summit 외형";
        var catalog = DungeonPropCatalogSO.Active;
        foreach (var item in items)
        {
            if (item.Prefab == null) continue;
            string prefabName = item.Prefab.name;
            if (SummitVariantOf.TryGetValue(prefabName, out string variant))
            {
                sink.Firm($"{item.Label}: 최상층 템플릿은 원본 {prefabName} 대신 최상층 외형 {variant}(Variant)를 씁니다.", 0, item.Index, item.Area.position);
                continue;
            }
            if (Array.IndexOf(SummitRuntimeOnly, prefabName) >= 0)
            {
                string slot = prefabName == SummitRuntimeOnly[0] ? $"출구 자리 {SummitExitSlot}" : $"목표 자리 {SummitObjectiveSlot}";
                sink.Firm($"{item.Label}: {prefabName}은 런타임이 자리 표식에 세우는 실물입니다 — 템플릿에는 {slot}을 둡니다.", 0, item.Index, item.Area.position);
                continue;
            }
            if (SummitRetiredProps.TryGetValue(prefabName, out string replacement))
            {
                sink.Firm($"{item.Label}: {prefabName}은 2차에 퇴역한 Prop입니다 — 대체: {replacement}.", 0, item.Index, item.Area.position);
                continue;
            }
            if (catalog != null && catalog.Forbidden(SummitTheme, prefabName, out _)) continue;   // 카탈로그 테마 규칙(T6 테마 금지)이 이미 알린다
            if (SummitForbiddenProp(prefabName, item.Entry))
                sink.Firm($"{item.Label}: 최상층 템플릿에 둘 수 없는 Prop입니다 — 최상층 Prop(Summit*)·공용 Prop(출입구·자리 표식·생성 구역·수리대·점프대)·공용 함정만 씁니다.",
                    0, item.Index, item.Area.position);
        }

        // S3 시작 방(출구 자리).
        sink.Rule = "Summit 시작 방";
        var exits = items.Where(i => i.Name == SummitExitSlot).ToList();
        if (exits.Count > 1)
            sink.Firm($"출구 자리({SummitExitSlot})가 {exits.Count}개입니다. 최상층 출구 자리는 시작 방({SummitStartName})에 1개만 둡니다.", 0, exits[1].Index, exits[1].Area.position);
        if (template.name == SummitStartName)
        {
            if (exits.Count != 1) sink.Firm($"최상층 시작 방은 출구 자리({SummitExitSlot}) 1개를 둡니다 — 샘플 3개를 모아 돌아오면 출구 문이 그 자리에 섭니다.");
            if (!template.allowAsStart) sink.Firm("최상층 시작 방은 allowAsStart를 켭니다(W1 고정 시작 방).");
            if (noCrane) sink.Firm("최상층 시작 방에는 NoCrane 꼬리표를 쓰지 않습니다(이동 크레인으로 위 출입구에 오른다).");
        }

        // S4 W2 대기실·휴식 방.
        sink.Rule = "Summit 대기실";
        var arrivals = items.Where(i => i.Name == SummitArrivalSlot).ToList();
        bool repair = items.Any(i => i.Name == SummitRepair);
        if (arrivals.Count > 1)
            sink.Firm($"도착 자리({SummitArrivalSlot})가 {arrivals.Count}개입니다. 최상층 도착 자리는 W2 대기실({SummitPrepName})에 1개만 둡니다.", 0, arrivals[1].Index, arrivals[1].Area.position);
        if (template.name == SummitPrepName)
        {
            if (arrivals.Count != 1) sink.Firm($"W2 대기실은 도착 자리({SummitArrivalSlot}) 1개를 둡니다(시작 방 출구 자리와 같은 좌표 — 정렬 전환).");
            if (!repair) sink.Firm($"W2 대기실에 수리대({SummitRepair})를 둡니다(결전 전 정비).");
            if (!template.HasTag(DungeonRoomTags.Rest)) sink.Firm("W2 대기실은 Rest 꼬리표를 씁니다.");
            if (!template.allowAsStart) sink.Firm("W2 대기실은 allowAsStart를 켭니다(W2 고정 시작 방).");
        }
        if (template.HasTag(DungeonRoomTags.Rest) && !repair)
            sink.Firm($"휴식(Rest) 방인데 수리대({SummitRepair})가 없습니다. 최상층 휴식 방은 추적자를 피해 정비하는 안전 방이라 수리대가 필수입니다.");

        // S5 보스 방(Nightmare 결전장).
        if (template.role == DungeonRoomRole.Boss)
        {
            sink.Rule = "Summit 보스 방";
            bool nightmare = false;
            for (int w = 1; w < (template.waves?.Length ?? 0); w++)
                nightmare |= (template.waves[w]?.spawnObjects ?? Array.Empty<WaveSpawnInfo>())
                    .Any(s => s != null && s.isBossEnemy && s.prefab != null && s.prefab.name == SummitBossEnemyName);
            if (!nightmare) sink.Firm($"보스 방 적 구성에 보스 표시 {SummitBossEnemyName}가 없습니다(최상층 결전 보스).");
            if (model.HasRegion && (model.InteriorBox.width < SummitBossMinWidth || model.InteriorBox.height < SummitBossMinHeight))
                sink.Firm($"보스 방 실내가 {model.InteriorBox.width}×{model.InteriorBox.height}칸입니다 — 가로 {SummitBossMinWidth}·세로 {SummitBossMinHeight} 이상으로 둡니다({SummitBossEnemyName} 결전장).");
            if (!template.HasTag(DungeonRoomTags.NoStart)) sink.Firm("보스 방은 NoStart 꼬리표를 씁니다.");
        }

        // S6 배경 변형(2차 — 넓은 방 1·보통·좁은 큰 방 2·정적 벽면 방 0).
        sink.Rule = "Summit 배경 변형";
        var resolved = template.ResolvedBackdrop;
        int? want = SummitVariantFor(template.name, resolved);
        if (want.HasValue && template.backdropVariant != want.Value)
            sink.Firm($"backdropVariant {template.backdropVariant} ≠ {want.Value}("
                + (want.Value == SummitVariantWide ? "넓은 방 = A 관제 갤러리" : want.Value == SummitVariantHall ? "보통·좁은 큰 방 = C 시험 홀" : "정적 벽면 방은 변형 없음") + ").");
        else if (!want.HasValue && resolved != DungeonBackdropMode.Parallax && template.backdropVariant != 0)
            sink.Firm($"정적 벽면 방인데 backdropVariant가 {template.backdropVariant}입니다 — 배경 변형은 시차 배경 방에만 씁니다(0).");
        else if (!want.HasValue && resolved == DungeonBackdropMode.Parallax && template.backdropVariant != SummitVariantWide && template.backdropVariant != SummitVariantHall)
            sink.Advice($"설계 목록 밖 시차 배경 방의 backdropVariant {template.backdropVariant} — 1(넓은 방 A 관제 갤러리)·2(보통 방 C 시험 홀) 중 하나를 권장합니다(0은 기본 변형).");

        // S7 원형 방 코어(2차).
        if (SummitCores.TryGetValue(template.name, out var core))
        {
            sink.Rule = "Summit 원형 코어";
            var missing = new List<Vector2Int>();
            for (int x = core.xMin; x < core.xMax; x++)
                for (int y = core.yMin; y < core.yMax; y++)
                    if (!model.Solids.Contains(new Vector2Int(x, y))) missing.Add(new Vector2Int(x, y));
            if (missing.Count > 0)
                sink.Firm($"가운데 코어 {core.width}×{core.height}(({core.x}, {core.y}))에 지형 고체가 아닌 칸 {missing.Count}개 — 거미 추적자가 원 가운데를 질러 옵니다.", 0, -1, missing[0], missing);
            foreach (var (label, y0) in new[] { ("위", core.yMax), ("아래", core.yMin - SummitCoreMargin) })
            {
                var hit = new List<Vector2Int>();
                for (int x = core.xMin; x < core.xMax; x++)
                    for (int y = y0; y < y0 + SummitCoreMargin; y++)
                        if (model.Solids.Contains(new Vector2Int(x, y))) hit.Add(new Vector2Int(x, y));
                if (hit.Count > 0)
                    sink.Firm($"코어 {label} {SummitCoreMargin}칸에 지형 고체 {hit.Count}칸 — 코어를 돌아 나가는 길이 막힙니다.", 0, -1, hit[0], hit);
            }
        }

        // S8 좁은 방 통로(2차): 모든 실내 빈 칸이 3×3 빈 칸 창에 든다.
        if (model.HasRegion && Array.IndexOf(SummitNarrowNames, template.name) >= 0)
        {
            sink.Rule = "Summit 좁은 통로";
            var narrow = SummitNarrowCells(model);
            if (narrow.Count > 0)
            {
                var first = narrow.OrderBy(c => c.y).ThenBy(c => c.x).First();
                sink.Firm($"통로 높이·폭 {SummitPassageMin}칸 미만인 빈 칸 {narrow.Count}개 — 예 ({first.x}, {first.y}). 좁은 방도 통로는 {SummitPassageMin}×{SummitPassageMin} 이상으로 둡니다.",
                    0, -1, first, narrow);
            }
        }

        // S9 방 역할·구성(2차).
        sink.Rule = "Summit 방 역할";
        var required = SummitRequiredTags(template.name);
        if (required != DungeonRoomTags.None && (template.tags & required) != required)
            sink.Firm($"{template.name}에 꼬리표 {required}가 모두 있어야 합니다(지금 {template.tags}).");
        int slots = items.Count(i => i.Name == SummitObjectiveSlot);
        bool fixedRoom = template.name == SummitStartName || template.name == SummitPrepName || template.name == SummitBossName;
        if (slots > 0 && (fixedRoom || template.HasTag(DungeonRoomTags.Rest)))
        {
            var slot = items.First(i => i.Name == SummitObjectiveSlot);
            sink.Firm($"고정 방·휴식 방에 샘플 자리({SummitObjectiveSlot}) {slots}개 — 샘플은 W1 전투 방에만 둡니다.", 0, slot.Index, slot.Area.position);
        }
        if (template.sizeClass == DungeonRoomSize.Large && template.role != DungeonRoomRole.Boss)
        {
            if (!cranes.Any(c => c.Path)) sink.Advice($"이동 크레인({SummitPathCraneName})이 없습니다 — 큰 방 절반 이상에 권장(빌더 구성 요약이 비율을 봅니다).");
            if (!items.Any(i => i.Name == SummitWindowName)) sink.Advice($"하층 관측 통창({SummitWindowName})이 없습니다 — 높이 체감을 위해 권장합니다.");
        }
    }

    /// <summary>2차 S8: 실내 빈 칸(지형·고체 Prop 제외 — OneWay는 지나갈 수 있어 빈 칸) 중 어떤 3×3 빈 칸 창에도 들지 않는 칸.</summary>
    static List<Vector2Int> SummitNarrowCells(Model model)
    {
        int n = SummitPassageMin;
        var free = new HashSet<Vector2Int>(model.Region.Where(c => !model.Blocked(c)));
        var covered = new HashSet<Vector2Int>();
        foreach (var c in free)
        {
            // c를 왼쪽 아래로 하는 창이 모두 빈 칸이면 그 창의 칸을 덮는다.
            bool open = true;
            for (int dx = 0; dx < n && open; dx++)
                for (int dy = 0; dy < n && open; dy++)
                    open = free.Contains(new Vector2Int(c.x + dx, c.y + dy));
            if (!open) continue;
            for (int dx = 0; dx < n; dx++)
                for (int dy = 0; dy < n; dy++) covered.Add(new Vector2Int(c.x + dx, c.y + dy));
        }
        return free.Where(c => !covered.Contains(c)).ToList();
    }
}
