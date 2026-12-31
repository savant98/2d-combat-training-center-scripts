using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 파괴자 추격전 코스의 원본. 지형·동선·보스 길·장치·특수 구간 자리를 여기서 고치고 메뉴로 코스 에셋을 다시 만든다.
/// 단위는 칸, y 위가 +. 방 Prefab도 같은 좌표를 쓴다.
/// 원칙: 한번 부서진 칸은 되살아나지 않는다. 길은 부서진 뒤에도 이어지고, 몇 곳은 보스가 뚫은 굴이 그대로 다음 길이 된다.
/// 낙석과 무너지는 덩어리는 천장이 높은 방에서만 떨어진다.
/// </summary>
public static class DestroyerChaseCourseAuthoring
{
    public const string AssetPath = "Assets/Data/Waves/DestroyerChase/DestroyerChaseCourse.asset";
    private const int Width = 84, Height = 256;
    private const int RoofTop = 216;

    [MenuItem("Tools/Training/파괴자 추격전 코스 다시 만들기")]
    public static void Rebuild()
    {
        var asset = AssetDatabase.LoadAssetAtPath<DestroyerChaseCourseSO>(AssetPath);
        if (asset == null)
        {
            Debug.LogError($"파괴자 추격전 코스 에셋이 없습니다: {AssetPath}");
            return;
        }
        asset.course = Build();
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssetIfDirty(asset);
        Debug.Log($"파괴자 추격전 코스를 다시 만들었습니다: {AssetPath}");
    }

    public static DestroyerChaseCourse Build()
    {
        var shape = new Shape();
        BuildScrapyard(shape);
        BuildMine(shape);
        BuildLobby(shape);
        BuildCombat(shape);
        BuildLab(shape);
        BuildSummit(shape);
        BuildRoof(shape);
        var course = new DestroyerChaseCourse
        {
            width = Width, height = Height, roof = RoofTop, cells = shape.cells,
            zones = shape.zones.ToArray(), crumbles = shape.crumbles.ToArray(), plugs = shape.plugs.ToArray(),
            pads = shape.pads.ToArray(), hooks = shape.hooks.ToArray(), saws = shape.saws.ToArray(), levers = shape.levers.ToArray(),
            tractorBeams = shape.tractorBeams.ToArray(), conveyors = shape.conveyors.ToArray(), pits = shape.pits.ToArray(),
            route = Points(
                26, 6.5, 62, 6.5, 62, 18.5, 41, 18.5, 50, 18.5, 50, 30.5, 65, 30.5, 65, 25.5, 72, 25.5, 72, 40.5,
                10, 40.5, 10, 58.5, 34, 58.5, 34, 52.5, 74, 52.5, 74, 72.5,
                19.5, 72.5, 6, 86, 20.5, 100.5, 27.5, 100.5, 27.5, 96.5, 54, 96.5, 54, 105.5,
                77, 105.5, 77, 115.5, 26, 115.5, 26, 129.5, 47, 129.5, 47, 124.5, 77, 124.5, 77, 136.5,
                12, 136.5, 12, 156.5, 33, 156.5, 33, 151.5, 55, 151.5, 55, 171.5,
                77, 171.5, 77, 186.5, 37, 186.5, 37, 181.5, 14, 181.5, 8.5, 187, 18.5, 197, 30, 200.5, 30, 218.5, 82, 218.5),
            turnBackVertex = 3,
            // 넓은 굴은 옆으로 많이 벗어나도 길 안이다.
            wideSegments = new[] { new ChaseWideSegment { segment = 35, lostDistance = 10 } },
            laneBefore = Points(-10, 6.5, 62, 6.5, 62, 18.5, 20, 18.5),
            laneAfter = Points(
                20, 18.5, 50, 18.5, 50, 30.5, 60, 30.5, 72, 25.5, 72, 40.5,
                10, 40.5, 10, 58.5, 28, 58.5, 40, 52.5, 74, 52.5, 74, 72.5,
                19.5, 72.5, 6, 86, 20.5, 100.5, 25, 100.5, 36, 96.5, 54, 96.5, 54, 105.5,
                77, 105.5, 77, 115.5, 26, 115.5, 26, 129.5, 41, 129.5, 53, 124.5, 77, 124.5, 77, 136.5,
                12, 136.5, 12, 156.5, 26, 156.5, 38, 151.5, 55, 151.5, 55, 171.5,
                77, 171.5, 77, 186.5, 44, 186.5, 32, 181.5, 18, 181.5, 8, 188.5, 18, 198.5, 24, 200.5, 30, 203, 30, 219.5, 60, 219.5),
            incidents = BuildIncidents(),
            checkpoints = BuildCheckpoints(),
        };
        BuildSequences(course);
        return course;
    }

    // ------------------------------------------------------------------ 층별 지형

    private static void BuildScrapyard(Shape s)
    {
        s.Zone("scrap", "쓰레기장", 0);
        s.Open(6, 4, 28, 13);                       // 시작 홀(보스 등장)
        s.Open(34, 4, 32, 5);                       // 통로 1 →
        s.conveyors.Add(new ChaseConveyor { x = 35, y = 4, width = 6, speed = -2.5 }); // 거꾸로 도는 벨트: 뛰어넘는 편이 빠르다
        s.Block(43, 4, 2, 2, ChaseCellSkin.Crate);
        s.Open(47, 1, 8, 3);                        // 분쇄 구덩이(두 번 뛰거나 뛰고 대시)
        s.Open(58, 4, 8, 17);                       // 굴 1
        s.Ledges(4, 62, 7, 58, 10, 62, 13);
        s.Open(14, 16, 52, 5);                      // 통로 2 ←(왼쪽 끝까지 이어져 보인다)
        s.Ledges(4, 58, 16);
        s.pads.Add(new ChaseAnchor(50, 16, 6));     // 올 때는 천장이 막혀 쓸모없다가, 되돌아왔을 때 탈출구가 된다
        s.Open(46, 24, 8, 9);                       // 굴 2(처음엔 천장이 막혀 있다)
        s.Plug("scrap-ceiling", 46, 21, 8, 3, ChaseCellSkin.Plug);
        s.Ledges(3, 46, 25);
        s.Open(46, 28, 22, 5);                      // 통로 3 →
        s.Block(56, 28, 1, 2, ChaseCellSkin.Crate);
        s.Open(62, 23, 6, 10);                      // 낙하 1
        s.Open(62, 23, 14, 5);
        s.Open(68, 23, 8, 20);                      // 굴 3(발판 둘 → 크레인)
        s.Ledges(4, 72, 26, 72, 29);
        s.Hook(70.5, 36.5);
    }

    private static void BuildMine(Shape s)
    {
        s.Zone("mine", "구 로비 광산 지하", 37);
        s.Open(48, 38, 28, 5);                      // 통로 4 ←(여기서부터 레이저가 쫓아온다)
        s.Open(56, 35, 6, 3);
        for (int x = 60; x >= 56; x -= 2) s.Crumble(x, 37, 2, ChaseCellSkin.Plank);
        s.Open(10, 34, 40, 13);                     // 다리 홀
        s.Block(45, 34, 5, 4, ChaseCellSkin.Rock);
        s.Deck(38, 38, 4, ChaseCellSkin.Plank);
        s.Deck(33, 38, 2, ChaseCellSkin.Plank);
        s.Block(33, 40, 7, 7, ChaseCellSkin.Rock);  // 낮은 들보: 밑의 구멍은 대시로
        s.Deck(23, 38, 7, ChaseCellSkin.Plank);
        s.Block(26, 38, 1, 1, ChaseCellSkin.Crate);
        s.Block(10, 34, 7, 4, ChaseCellSkin.Rock);  // 웅덩이에 빠져도 턱을 딛고 나온다
        s.Block(17, 34, 2, 2, ChaseCellSkin.Rock);
        s.Open(6, 38, 8, 23);                       // 굴 4
        s.Ledges(4, 6, 41, 10, 45);
        s.Hook(8.5, 52.5);
        s.Open(6, 56, 40, 5);                       // 통로 5 →(끝까지 이어져 보인다)
        s.Open(14, 54, 3, 2);                       // 크레인에서 뛰어 디디는 턱(대시로 높이를 잃어도 닿는다)
        s.Block(21, 56, 2, 2, ChaseCellSkin.Rock);
        s.Open(33, 56, 10, 12);                     // 천장이 높은 방: 매달려 있던 바윗덩어리가 떨어져 길을 막는다
        s.Block(39, 62, 4, 6, ChaseCellSkin.Rock);
        s.Open(31, 50, 47, 5);                      // 통로 6 →
        s.Deck(32, 56, 5, ChaseCellSkin.Plank);     // 무너질 바닥
        s.Block(43, 50, 2, 2, ChaseCellSkin.Cart);
        s.Crawl(50, 8, 50, 55, 53, 3, 4);
        s.Open(62, 47, 5, 3);
        s.Crumble(62, 49, 2, ChaseCellSkin.Plank);
        s.Crumble(64, 49, 3, ChaseCellSkin.Plank);
        s.Open(70, 50, 8, 25);                      // 굴 5
        s.Ledges(4, 74, 53);
        s.CrumbleLedge(70, 55, 4, ChaseCellSkin.Plank, 0.5);
        s.Hook(74.5, 64);
        s.Ledges(4, 70, 66);
    }

    private static void BuildLobby(Shape s)
    {
        s.Zone("lobby", "Lobby", 69);
        s.Open(22, 70, 56, 5);                      // 통로 7 ←(통로 가르기 1)
        s.Block(60, 70, 1, 2, ChaseCellSkin.Crate);
        s.Block(49, 70, 2, 2, ChaseCellSkin.Crate);
        s.Open(22, 70, 13, 10);                     // 막다른 방: 크레인에 매달려 돌진을 피한다. 왼쪽 벽은 보스가 뚫는다
        s.Hook(28.5, 77.5);
        s.Open(20, 82, 38, 20);                     // 다리 홀(아래는 떨어지면 끝인 톱날 바닥)
        s.Block(20, 96, 5, 2, ChaseCellSkin.Ledge); // 보스가 뚫은 굴은 홀 위쪽으로 나온다 → 다리로 뛰어내린다
        s.Deck(24, 94, 9);
        s.Deck(36, 94, 3);
        s.Hook(43.5, 99);
        s.Deck(48, 94, 2);
        s.Block(50, 92, 8, 2, ChaseCellSkin.Ledge);
        s.pits.Add(new ChasePit { x = 20, y = 82, width = 38, height = 2.5 });
        s.Open(50, 94, 8, 14);                      // 굴 7
        s.Ledges(4, 54, 97, 50, 100);
    }

    private static void BuildCombat(Shape s)
    {
        s.Zone("combat", "전투훈련장", 102);
        s.Open(50, 103, 31, 5);                     // 통로 9 →
        s.Block(61, 103, 1, 2, ChaseCellSkin.Hurdle);
        s.Block(69, 103, 2, 5, ChaseCellSkin.Shutter);
        s.levers.Add(new ChaseLever { x = 64.8, y = 103, radius = 2.4, gate = new ChaseRect(69, 103, 2, 5), at = At(22, 14) });
        s.Open(73, 103, 8, 15);                     // 굴 8(점프대)
        s.pads.Add(new ChaseAnchor(77, 103, 6));
        s.Ledges(4, 73, 109);
        s.Open(30, 113, 51, 5);                     // 통로 10 ←
        s.Block(68, 113, 1, 2, ChaseCellSkin.Hurdle);
        s.Open(57, 110, 8, 3);                      // 훈련 구덩이
        s.Crawl(43, 8, 113, 118, 45, 3, 4);
        s.Open(33, 118, 9, 6);                      // 막다른 방 앞은 천장이 높다: 벽이 터질 때 바위가 떨어진다
        s.Block(29, 113, 1, 5, ChaseCellSkin.Shutter); // 막다른 셔터(뒤는 벽)
        s.Steels(3, 27, 113, 22, 116, 27, 119, 22, 122, 27, 125); // 벽 속에 박힌 철골: 벽이 무너지면 드러난다
        s.Open(26, 127, 24, 5);                     // 통로 11 →(왼쪽 끝은 벽 속 — 보스가 뚫은 굴과 만난다)
        s.Block(38, 127, 1, 2, ChaseCellSkin.Hurdle);
        s.Open(44, 122, 6, 10);                     // 낙하
        s.Open(44, 122, 37, 5);                     // 통로 12 →
        s.saws.Add(new ChaseAnchor(56, 122, 1.25));
        s.saws.Add(new ChaseAnchor(63.5, 127, 1.9));
        s.saws.Add(new ChaseAnchor(69, 122, 1.25));
        s.Open(73, 122, 8, 17);                     // 굴 9
        s.Ledges(4, 77, 125);
        s.Hook(75, 132.5);
    }

    private static void BuildLab(Shape s)
    {
        s.Zone("lab", "광학병기훈련장", 133);
        s.Open(8, 134, 73, 5);                      // 통로 13 ←(통로 가르기 2)
        s.Block(55, 134, 1, 2, ChaseCellSkin.Machine);
        s.Block(41, 134, 1, 2, ChaseCellSkin.Machine);
        s.Block(27, 134, 2, 2, ChaseCellSkin.Machine);
        s.Open(8, 134, 8, 25);                      // 굴 10(견인 광선)
        s.tractorBeams.Add(new ChaseTractorBeam { x = 12, y = 134, length = 21, speed = 12 });
        s.Open(8, 154, 28, 5);                      // 통로 14 →
        s.Open(26, 149, 24, 5);                     // 통로 15 →(앞쪽 천장은 통로 14의 유리 바닥)
        s.Crumble(26, 153, 2, ChaseCellSkin.Glass, 0.35);
        s.Crumble(28, 153, 2, ChaseCellSkin.Glass, 0.35);
        s.Crumble(30, 153, 3, ChaseCellSkin.Glass, 0.3);
        s.Crumble(33, 153, 3, ChaseCellSkin.Glass, 0.3);
        s.Block(41, 149, 1, 2, ChaseCellSkin.Machine);
        s.Open(38, 149, 8, 17);                     // 실험 홀: 왼쪽 아래에서 쏘는 레이저가 홀을 비스듬히 가로지른다
        s.Open(46, 149, 14, 31);                    // 굴 11(오른쪽 벽을 훑어 올리는 레이저를 앞질러 오른다)
        s.Ledges(5, 55, 152);
        s.Ledges(4, 50, 155, 56, 158, 51, 161, 56, 164, 51, 167);
    }

    private static void BuildSummit(Shape s)
    {
        s.Zone("summit", "최종훈련장", 168);
        s.Open(60, 169, 21, 5);                     // 통로 16 →
        s.Block(66, 169, 1, 2, ChaseCellSkin.Crate);
        s.Open(73, 169, 8, 20);                     // 굴 12(크레인에서 크레인으로)
        s.Ledges(4, 77, 172);
        s.Hook(74.8, 177.5);
        s.Hook(79, 184.8, 8.6);
        s.Open(34, 184, 47, 5);                     // 통로 17 ←
        s.Open(60, 180, 9, 3);                      // 유리 다리 아래
        for (int x = 60; x <= 66; x += 3) s.Crumble(x, 183, 3, ChaseCellSkin.Glass, 0.4);
        s.Crawl(45, 8, 184, 189, 48, 3, 4);
        s.Open(34, 179, 6, 10);                     // 낙하
        s.Open(10, 179, 30, 5);                     // 통로 18 ←(막다른 길 — 보스가 뚫고 올라간 굴이 다음 길)
        s.Open(19, 184, 13, 7);                     // 가운데는 천장이 높은 홀: 보스가 밑을 파는 동안 바위가 떨어진다
        s.Open(10, 198, 24, 5);                     // 통로 19 →
    }

    private static void BuildRoof(Shape s)
    {
        s.Zone("roof", "옥상", RoofTop - 1);
        s.Open(0, RoofTop, Width, Height - RoofTop); // 밤하늘
        s.Block(22, RoofTop, 18, 8, ChaseCellSkin.Wall); // 옥탑
        s.Open(26, 198, 8, 24);                     // 옥탑 굴(점프대로 단숨에)
        s.pads.Add(new ChaseAnchor(30, 198, 6));
        s.Open(26, RoofTop, 12, 6);
        s.Block(38, RoofTop, 2, 3, ChaseCellSkin.Door);
        s.Ledges(8, 26, 209);                       // 솟은 꼭대기에서 어느 쪽으로 쏠려도 밟히고, 한 번 더 뛰면 위 발판에 닿는다
        s.Ledges(4, 30, 212);
        byte frame = ChaseCell.Code(ChaseCellKind.Frame, ChaseCellSkin.Wall);
        s.Fill(0, 0, 2, RoofTop, frame);
        s.Fill(Width - 2, 0, 2, RoofTop, frame);
        // 보스가 꿰뚫은 구멍과 굴 바닥: 빠지면 끝이다(그 길을 지나는 동안에만).
        s.pits.Add(new ChasePit { x = 18, y = 40, width = 62, height = 25.5, ranged = true, from = At(15, 4), to = At(16, 0) });
        s.pits.Add(new ChasePit { x = 6, y = 100, width = 76, height = 29.5, ranged = true, from = At(30, 4), to = At(31, 0) });
        s.pits.Add(new ChasePit { x = 20, y = 96, width = 11, height = 12, ranged = true, from = At(24, 40), to = At(26, 0) });
    }

    // ------------------------------------------------------------------ 사건 · 되돌아올 자리

    private static ChaseIncident[] BuildIncidents() => new[]
    {
        // 매달린 바윗덩어리가 떨어져 길을 막고, 옆 바닥이 꺼져 아래로 길이 열린다.
        new ChaseIncident { kind = ChaseIncidentKind.Fall, at = At(11, 13), area = new ChaseRect(39, 62, 4, 6), delay = 0.55, landing = 56 },
        new ChaseIncident { kind = ChaseIncidentKind.Break, at = At(11, 13), area = new ChaseRect(32, 55, 5, 1), delay = 0.95 },
        new ChaseIncident { kind = ChaseIncidentKind.Door, at = At(45, 1), area = new ChaseRect(38, RoofTop, 2, 3), delay = 0.28, near = new ChasePoint(36.6, RoofTop + 1), nearRadius = 2.6 },
    };

    private static ChaseCheckpoint[] BuildCheckpoints() => new[]
    {
        Checkpoint("1층 쓰레기장", At(0, 0), 29, 4),
        Checkpoint("솟아 막음 앞", At(2, 1), 57.5, 16, "cutoff"),
        Checkpoint("통로 3", At(5, 5), 55, 28),
        Checkpoint("2층 구 로비 광산 지하", At(9, 5), 67, 38),
        Checkpoint("폐광 위 통로", At(11, 5), 18.5, 56),
        Checkpoint("폐광 아래 통로", At(13, 4), 38.5, 50),
        Checkpoint("3층 Lobby", At(15, 5), 69, 70),
        Checkpoint("막다른 방 앞", At(15, 37), 37, 70),
        Checkpoint("다리 홀", At(18, 2), 22.9, 98, "beam-bridge"),
        Checkpoint("4층 전투훈련장", At(22, 5), 59, 103),
        Checkpoint("훈련 통로", At(24, 6), 71, 113),
        Checkpoint("훈련장 위 통로", At(26, 6), 33, 127),
        Checkpoint("5층 광학병기훈련장", At(30, 5), 71.5, 134),
        Checkpoint("연구소 위 통로", At(32, 5), 17.5, 154),
        Checkpoint("실험 홀 앞", At(34, 5), 38, 149),
        Checkpoint("6층 최종훈련장", At(36, 8), 63.5, 169),
        Checkpoint("유리 다리 앞", At(38, 6), 71, 184),
        Checkpoint("꼭대기 통로", At(43, 5), 23.5, 198),
    };

    // ------------------------------------------------------------------ 특수 구간(층과 무관하게 알맞은 간격)

    private static void BuildSequences(DestroyerChaseCourse course)
    {
        course.cutoffs = new[]
        {
            new ChaseCutoffData
            {
                id = "cutoff", displayName = "솟아 막음 · 되돌아 달리기 · 점프대 탈출", at = At(1, 5), plug = "scrap-ceiling", floor = 16, from = 56, lead = 0.8,
                hint = "바닥 밑으로 앞질러 간다 — 솟아오르면 되돌아 달리기", viewBottom = 10.5, viewTop = 27,
            },
        };
        course.floorBeams = new[]
        {
            new ChaseFloorBeamData
            {
                id = "beam-chase", displayName = "훑는 레이저 1 (통로 끝에서 바닥을 태우며)", at = At(9, 8.5), message = "멈추지 마!",
                hint = "레이저가 바닥을 끝까지 훑어 온다 — 앞질러 달리기",
                seat = new ChasePoint(67.2, 43), facing = System.Math.PI, from = new ChasePoint(59, 37.7), to = new ChasePoint(14.5, 37.7), speed = 7,
                burnFloor = 38, join = At(9, 17),
            },
        };
        course.bridgeBeams = new[]
        {
            new ChaseBridgeBeamData
            {
                id = "beam-bridge", displayName = "훑는 레이저 2 (앞질러 아래에서 다리를 자르며)", at = At(18, -14), message = "다리가 끊긴다 — 달려!",
                hint = "레이저가 다리를 자르며 훑어 온다 — 앞질러 건너기",
                floor = 94, seat = new ChasePoint(55.5, 84), emerge = new ChasePoint(66, 73.5), triggerX = 27.5,
                from = new ChasePoint(23.5, 93.5), to = new ChasePoint(50.2, 93.5), speed = 6, join = At(21, 4),
            },
        };
        course.wallBeams = new[]
        {
            new ChaseWallBeamData
            {
                id = "beam-shaft", displayName = "훑는 레이저 3 (벽을 훑어 올리며)", at = At(34, 9), message = "발판이 타들어 온다 — 올라가!",
                hint = "레이저가 벽을 훑어 올라온다 — 앞질러 오르기",
                floor = 149, seat = new ChasePoint(33.5, 151.2), facing = 0.35, triggerX = 49,
                from = new ChasePoint(60, 146), to = new ChasePoint(60, 168.3), speed = 3.2, join = At(35, 7),
            },
        };
        course.threads = new[]
        {
            new ChaseThreadData
            {
                id = "thread-lobby", displayName = "통로 가르기 1", at = At(15, 8), floor = 70, height = 5, center = 72.5,
                hint = "붉은 자리를 뚫고 지나간다 — 뚫린 구멍은 그대로 남는다", viewBottom = 65, viewTop = 80,
                interval = 0.85, lead = 1.0, offsets = new[] { -4.6, 2.1, 6 }, limit = -38,
            },
            new ChaseThreadData
            {
                id = "thread-lab", displayName = "통로 가르기 2", at = At(30, 13), floor = 134, height = 5, center = 136.5,
                hint = "붉은 자리를 뚫고 지나간다 — 뚫린 구멍은 그대로 남는다", viewBottom = 129, viewTop = 144,
                interval = 0.9, lead = 1.1, offsets = new[] { -6.5, -2.5, 1.9, 5, 5 }, spacingAbove = 9.6, limit = -20,
            },
        };
        course.rams = new[]
        {
            new ChaseRamData
            {
                id = "ram", displayName = "막다른 방 · 매달려 피하기 · 보스가 뚫은 굴로", at = At(15, 40), floor = 70, center = 72.5, stopX = 46, wallX = 22,
                hint = "돌진한다 — 천장 크레인에 매달려 피하기",
                radius = 2.6, dig = Points(22, 72.5, 19.5, 72.5, 6, 86, 20.5, 100.5, 32, 112), vanishY = 102.5,
            },
        };
        course.wallBreaches = new[]
        {
            new ChaseWallBreachData
            {
                id = "wall-breach", displayName = "벽을 뚫고 솟구침 · 뚫린 굴로 오르기", at = At(24, 26), floor = 113, top = 129, columnX = 26, burrowY = 106.5, radius = 3.6,
                hint = "막다른 길 — 붉은 자리에서 물러나 있다가, 꼬리가 지나가면 뚫린 굴로 오르기", viewBottom = 107, viewTop = 127,
                hallMin = 34, hallMax = 41, passed = At(26, 5), joinFrom = At(26, 0), joinTo = At(27, 0),
            },
        };
        course.tailDigs = new[]
        {
            new ChaseTailDigData
            {
                id = "tail-dig", displayName = "꼬리를 쫓아 · 보스가 뚫은 굴로 오르기", at = At(40, 0.5), floor = 179, radius = 2.6,
                hint = "앞길을 뚫고 올라간다 — 꼬리가 다 지나간 뒤 그 굴로 오르기",
                dig = Points(41, 175.5, 21, 175.5, 8.5, 187.5, 20, 199, 20, 207, 2, 207), vanishX = 10,
                rocksFrom = At(40, 0), rocksTo = At(41, -5), climbed = At(43, 0), emerge = TopHallway(),
            },
        };
        course.rooftop = new ChaseRooftopData
        {
            id = "rooftop", displayName = "옥상 벽 파괴 · 전투 진입", at = At(45, 0.5), triggerX = 53, waitFrom = At(43, 0), emerge = TopHallway(),
            hint = "문으로!",
        };
    }

    /// <summary>꼭대기 통로 왼쪽 벽에서 다시 나오는 길.</summary>
    private static ChaseEmergeData TopHallway() => new ChaseEmergeData
    {
        path = Points(-9, 200.6, 18, 200.6, 23, 200.8), cornerRadius = 4.5, join = new ChasePoint(29, 202), joinFrom = At(43, 0), joinTo = At(45, 0),
    };

    private static ChaseCheckpoint Checkpoint(string name, ChaseMark at, double x, double y, string sequence = "") =>
        new ChaseCheckpoint { displayName = name, at = at, feet = new ChasePoint(x, y), sequence = sequence };

    /// <summary>동선의 vertex번 꼭짓점에서 offset칸 더 간 자리.</summary>
    private static ChaseMark At(int vertex, double offset) => new ChaseMark(vertex, offset);

    private static ChasePoint[] Points(params double[] values)
    {
        var points = new ChasePoint[values.Length / 2];
        for (int i = 0; i < points.Length; i++) points[i] = new ChasePoint(values[i * 2], values[i * 2 + 1]);
        return points;
    }

    /// <summary>꽉 찬 바위에서 길을 파내며 지형을 쌓는다. 나중에 부른 것이 앞의 것을 덮는다.</summary>
    private sealed class Shape
    {
        public readonly byte[] cells = new byte[Width * Height];
        public readonly List<ChaseZone> zones = new List<ChaseZone>();
        public readonly List<ChaseCrumble> crumbles = new List<ChaseCrumble>();
        public readonly List<ChasePlug> plugs = new List<ChasePlug>();
        public readonly List<ChaseAnchor> pads = new List<ChaseAnchor>(), hooks = new List<ChaseAnchor>(), saws = new List<ChaseAnchor>();
        public readonly List<ChaseLever> levers = new List<ChaseLever>();
        public readonly List<ChaseTractorBeam> tractorBeams = new List<ChaseTractorBeam>();
        public readonly List<ChaseConveyor> conveyors = new List<ChaseConveyor>();
        public readonly List<ChasePit> pits = new List<ChasePit>();

        public Shape() => Fill(0, 0, Width, Height, ChaseCell.Code(ChaseCellKind.Solid, ChaseCellSkin.Wall));

        public void Fill(int x, int y, int width, int height, byte code)
        {
            for (int j = System.Math.Max(0, y); j < System.Math.Min(Height, y + height); j++)
                for (int i = System.Math.Max(0, x); i < System.Math.Min(Width, x + width); i++) cells[j * Width + i] = code;
        }

        public void Zone(string id, string displayName, int bottom) => zones.Add(new ChaseZone { id = id, displayName = displayName, bottom = bottom });
        public void Open(int x, int y, int width, int height) => Fill(x, y, width, height, 0);
        public void Block(int x, int y, int width, int height, ChaseCellSkin skin) => Fill(x, y, width, height, ChaseCell.Code(ChaseCellKind.Solid, skin));

        /// <summary>폭이 같은 통과 발판 여러 개. 자리는 (왼쪽 칸, 윗면 높이) 순서로 준다.</summary>
        public void Ledges(int width, params int[] places) => Platforms(ChaseCellSkin.Ledge, width, places);
        /// <summary>벽 속에 박힌 철골. 벽이 무너지면 드러나 딛고 오른다.</summary>
        public void Steels(int width, params int[] places) => Platforms(ChaseCellSkin.Steel, width, places);

        private void Platforms(ChaseCellSkin skin, int width, int[] places)
        {
            for (int i = 0; i < places.Length; i += 2) Fill(places[i], places[i + 1] - 1, width, 1, ChaseCell.Code(ChaseCellKind.Platform, skin));
        }

        /// <summary>윗면이 top인 얇은 다리(레이저가 자른다).</summary>
        public void Deck(int x, int top, int width, ChaseCellSkin skin = ChaseCellSkin.Deck) => Block(x, top - 1, width, 1, skin);

        /// <summary>낮은 천장(바닥 위 2칸)과 그 밑의 구멍 — 뛰지 못하므로 대시로 건넌다.</summary>
        public void Crawl(int x, int width, int floor, int ceiling, int holeX, int holeWidth, int depth)
        {
            Block(x, floor + 2, width, ceiling - floor - 2, ChaseCellSkin.Rock);
            Open(holeX, floor - depth, holeWidth, depth);
        }

        public void Hook(double x, double y, double radius = 8) => hooks.Add(new ChaseAnchor(x, y, radius));

        public void Crumble(int x, int y, int width, ChaseCellSkin skin, double delay = 0.42)
        {
            crumbles.Add(new ChaseCrumble { area = new ChaseRect(x, y, width, 1), delay = delay });
            Block(x, y, width, 1, skin);
        }

        /// <summary>아래에서 뚫고 올라가는, 밟으면 무너지는 발판.</summary>
        public void CrumbleLedge(int x, int y, int width, ChaseCellSkin skin, double delay)
        {
            crumbles.Add(new ChaseCrumble { area = new ChaseRect(x, y, width, 1), delay = delay });
            Fill(x, y, width, 1, ChaseCell.Code(ChaseCellKind.Platform, skin));
        }

        public void Plug(string id, int x, int y, int width, int height, ChaseCellSkin skin)
        {
            plugs.Add(new ChasePlug { id = id, area = new ChaseRect(x, y, width, height) });
            Block(x, y, width, height, skin);
        }
    }
}
