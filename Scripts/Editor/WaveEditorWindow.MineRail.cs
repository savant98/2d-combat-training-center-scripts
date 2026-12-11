using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// 2026-12-08 광차 P2: 폐광 레일 경로 편집(상세 패널 · 격자 클릭 점 추가)과 광차 도크·하역 단말기 안내.
// 경로 크레인 패널(WaveEditorWindow.Dungeon.cs DungeonCranePathPanel)과 같은 방식이다 — 값은 배치 설정 키(railPointCount·railPoint{i}X·Y·railCurveRadius)로 저장하고
// Mutate 경로(Undo 기록)를 쓴다. 키·그림 규칙은 DungeonMineRailPaths.
// 2026-12-10 곡선 레일: '곡선 레일' 토글(끄면 곡선 키를 지운다)·반경, 점 한도 MineRailPath.MaxPoints, 정보 줄(편집 점·표본·걷는 면 조각·걸을 수 없는 구간),
// 줄어든 반경·곡선 때문에 끊긴 합류 경고. 점 키(railPoint*)는 세부 설정 목록에서 숨기고 이 패널에서만 편집한다(DeviceSettingsFields).
public partial class WaveEditorWindow
{
    // 격자 클릭으로 레일 점을 더하는 중인지(대상 = 지금 선택한 레일). Esc·다른 항목 선택·모드 변경이면 끝난다.
    [SerializeField] private bool dungeonRailPicking;
    // 곡선 토글을 다시 켤 때 쓸 마지막 반경(칸).
    [SerializeField] private float dungeonRailCurveMemory = 2f;
    private readonly List<(int index, float actual)> dungeonRailShrunk = new List<(int index, float actual)>();

    /// <summary>레일 점 한도 알림 문구(격자 클릭 추가가 한도에 닿을 때).</summary>
    internal static string DungeonRailLimitMessage => $"레일 점은 {MineRailPath.MaxPoints}개까지입니다.";

    private void DungeonMineRailPanel()
    {
        var spawns = Current?.spawnObjects;
        if (spawns == null || selected < 0 || selected >= spawns.Length || spawns[selected]?.prefab == null) { dungeonRailPicking = false; return; }
        var spawn = spawns[selected];
        if (!DungeonMineRailPaths.IsMineDevice(spawn.prefab)) { dungeonRailPicking = false; return; }
        int index = selected;
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            if (!DungeonMineRailPaths.IsRail(spawn.prefab))
            {
                dungeonRailPicking = false;
                bool dock = DungeonMineRailPaths.IsDock(spawn.prefab);
                bool hopper = dock && spawn.prefab.TryGetComponent<PropMineCartDock>(out var hopperDock) && hopperDock.IsHopper;
                GUILayout.Label($"{(hopper ? "적재 호퍼" : dock ? "광차 도크" : "광차 하역 단말기")} #{index + 1} {spawn.prefab.name}", EditorStyles.miniBoldLabel);
                EditorGUILayout.HelpBox(hopper
                    ? "레일의 막다른 끝을 왼쪽이나 오른쪽 파란 고리(완충기 자리, 반지름 0.75칸) 안에 두세요 — 실행할 때 레일 끝이 닿은 쪽을 스스로 완충기로 고릅니다(배치 설정 없음). "
                      + "광차를 내지 않고, 빈 광차가 와서 서면 슈트 문을 열어 화물을 싣습니다. 화물을 실은 광차가 부서지면 화물이 돌아옵니다. 던전에서는 화물 목표 슬롯에 목표 SO가 세웁니다."
                    : dock
                    ? "레일의 막다른 끝을 파란 고리(완충기 자리, 반지름 0.75칸) 안에 두세요. 방이 세워지면 그 끝에 광차가 서고, Player가 ↑로 타면 화살 방향으로 출발합니다. "
                      + "광차가 부서지면 도크 앞에서 상호작용 키로 다시 조립합니다. 방향·적재물·재출고(하역장 출발대 — 거둔 빈 광차 대신 새 빈 광차를 저절로 조립)는 위 세부 설정에서 바꿉니다."
                    : "레일의 막다른 끝을 파란 고리(완충기 자리, 반지름 0.75칸) 안에 두세요. 화물을 실은 광차가 화살 방향으로 들어와 서면 화물을 내립니다(던전 시작 방 = 하역장).",
                    MessageType.None);
                // 폐광 3차 G10: 이 시설을 지나는 광차의 규칙(속도·제동 등 — 공유 에셋)을 바로 고친다.
                DrawMineCartRules(dock && !hopper ? spawn.prefab : null);
                return;
            }
            GUILayout.Label($"폐광 레일 #{index + 1} {spawn.prefab.name}", EditorStyles.miniBoldLabel);
            var points = DungeonMineRailPaths.Offsets(spawn.prefab, spawn.deviceSettings).Skip(1).ToList();
            bool changed = false;
            int remove = -1, insert = -1;
            EditorGUILayout.LabelField(new GUIContent("점 0 (시작)", "시작점 = 놓은 칸의 바닥선(레일 윗면). 아래 점은 시작점 기준 칸 오프셋이며 눈금 0.5칸으로 맞춥니다."), new GUIContent("(0, 0)"));
            for (int i = 0; i < points.Count; i++)
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(i == points.Count - 1 ? $"점 {i + 1} (끝)" : $"점 {i + 1}", GUILayout.Width(62));
                    int indent = EditorGUI.indentLevel; EditorGUI.indentLevel = 0;
                    float x = EditorGUILayout.DelayedFloatField(points[i].x, GUILayout.MinWidth(36));
                    float y = EditorGUILayout.DelayedFloatField(points[i].y, GUILayout.MinWidth(36));
                    EditorGUI.indentLevel = indent;
                    var next = DungeonMineRailPaths.SnapOffset(new Vector2(x, y));
                    if (next != points[i]) { points[i] = next; changed = true; }
                    using (new EditorGUI.DisabledScope(points.Count + 1 >= MineRailPath.MaxPoints))
                        if (GUILayout.Button(new GUIContent("+", "이 점 뒤(다음 점과의 가운데)에 점을 끼워 넣습니다."), EditorStyles.miniButton, GUILayout.Width(22))) insert = i;
                    using (new EditorGUI.DisabledScope(points.Count <= 1))
                        if (GUILayout.Button(new GUIContent("삭제", "이 점을 지웁니다(뒤 점이 한 칸씩 당겨짐). 점은 2개(시작 + 1) 이상이어야 합니다."), EditorStyles.miniButton, GUILayout.Width(38))) remove = i;
                }
            if (insert >= 0)
            {
                var from = points[insert];
                var to = insert + 1 < points.Count ? points[insert + 1] : from + new Vector2(4f, 0f);
                var middle = DungeonMineRailPaths.SnapOffset((from + to) * .5f);
                points.Insert(insert + 1, middle == from ? from + new Vector2(MineRailPath.PointStep, 0f) : middle);
                changed = true;
            }
            if (remove >= 0) { points.RemoveAt(remove); changed = true; }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(points.Count + 1 >= MineRailPath.MaxPoints))
                    if (GUILayout.Button(new GUIContent("+ 끝에 점 추가", $"마지막 점에서 오른쪽 4칸에 점을 더합니다(최대 {MineRailPath.MaxPoints}점)."), EditorStyles.miniButton))
                    {
                        points.Add((points.Count > 0 ? points[points.Count - 1] : Vector2.zero) + new Vector2(4f, 0f));
                        changed = true;
                    }
                using (new EditorGUI.DisabledScope(points.Count + 1 >= MineRailPath.MaxPoints && !dungeonRailPicking))
                {
                    bool picking = GUILayout.Toggle(dungeonRailPicking, new GUIContent("격자 클릭으로 점 추가", "켜면 격자를 누른 자리(레일 윗면)를 끝 점으로 더합니다. Esc·다시 누르기로 끝냅니다(선택 / 이동 모드)."), EditorStyles.miniButton);
                    if (picking != dungeonRailPicking)
                    {
                        dungeonRailPicking = picking;
                        if (picking) { dungeonPathPicking = false; mode = 0; ResetGesture(); }
                    }
                }
            }
            if (dungeonRailPicking) EditorGUILayout.HelpBox("격자를 누르면 그 자리(레일 윗면 — 광차 바퀴 바닥)를 끝 점으로 더합니다. 눈금 0.5칸. Esc로 끝냅니다.", MessageType.Info);
            if (changed)
            {
                DungeonSetRailPath(index, points);
                GUIUtility.ExitGUI();
            }

            // 곡선(2026-12-10): 켜면 꺾이는 점을 원호로 둥글린다. 끄면 곡선 키를 지워 예전 저장값과 같아진다.
            float curve = DungeonMineRailPaths.CurveRadius(spawn.prefab, spawn.deviceSettings);
            using (new EditorGUILayout.HorizontalScope())
            {
                string curveTip = $"꺾이는 점을 원호로 둥글립니다(끝에서 {MineRailPath.EndKeep:0}칸은 곧게 남고, 짧은 구간에서는 반경이 줄어듭니다). 광차는 원호를 따라 달리고, "
                    + $"{MineRailPath.SurfaceMaxAngle:0}° 이하 구간은 Player·지상 적이 레일 위에 섭니다. 끄면 꺾은선(예전과 같은 모양)입니다.";
                bool curved = GUILayout.Toggle(curve > 0f, new GUIContent("곡선 레일", curveTip), GUILayout.Width(80));
                if (curved != curve > 0f)
                {
                    DungeonSetRailCurve(index, curved ? dungeonRailCurveMemory : 0f);
                    GUIUtility.ExitGUI();
                }
                if (curved)
                {
                    GUILayout.Label(new GUIContent("반경(칸)", $"원호 반경({MineRailPath.CurveStep}~{MineRailPath.CurveLimit}칸, 눈금 {MineRailPath.CurveStep}칸)."), GUILayout.Width(52));
                    int indent = EditorGUI.indentLevel; EditorGUI.indentLevel = 0;
                    float typed = EditorGUILayout.DelayedFloatField(curve, GUILayout.MinWidth(36));
                    EditorGUI.indentLevel = indent;
                    float next = Mathf.Clamp(MineRailPath.SnapCurve(typed), MineRailPath.CurveStep, MineRailPath.CurveLimit);
                    if (!Mathf.Approximately(next, curve))
                    {
                        DungeonSetRailCurve(index, next);
                        GUIUtility.ExitGUI();
                    }
                }
            }

            var root = spawn.spawnPosition + Offset;
            var world = DungeonMineRailPaths.Points(spawn.prefab, root, spawn.deviceSettings);
            var control = DungeonMineRailPaths.ControlPoints(spawn.prefab, root, spawn.deviceSettings);
            float length = MineRailPath.Length(world);
            int pieces = MineRailPath.WalkableRuns(world);
            MineRailPath.SteepLength(world, out int stretches);
            string info = $"편집 점 {control.Count}개 · 레일 표본 {world.Count}점 · 길이 {length:0.#}칸 · 걷는 면 {pieces}조각 · 걸을 수 없는 구간 {stretches}곳"
                + (stretches > 0 ? $"({MineRailPath.SurfaceMaxAngle:0}° 초과 — Player·지상 적이 지나감)" : "");
            EditorGUILayout.LabelField(new GUIContent(info,
                $"광차 최고 속도 21칸/초로 약 {length / 21f:0.#}초. 레일 끝이 다른 레일 위(0.3칸 안)에 닿으면 갈림길·합류가 되고, 탑승자가 ↑/↓로 갈래를 고릅니다(무인 광차는 곧은 쪽). "
                + "도크·하역 단말기가 붙지 않은 끝은 끊긴 레일이라 광차가 그대로 튀어 나가고, 다른 레일 위에 위에서 내려앉으면 계속 달립니다. "
                + "레일 위 3칸(호박색 띠)은 비워 두세요 — 광차가 지형·고체 Prop에 닿으면 즉시 폭발합니다. "
                + $"걷는 면: 레일 윗면은 Player·지상 적이 서는 통과 발판입니다(아래·옆에서는 지나감). {MineRailPath.SurfaceMaxAngle:0}°보다 가파른 구간(격자의 빨간 선)에는 서지 못합니다."),
                EditorStyles.wordWrappedMiniLabel);
            if (curve > 0f)
            {
                DungeonMineRailPaths.ShrunkCorners(control, curve, dungeonRailShrunk);
                if (dungeonRailShrunk.Count > 0)
                    EditorGUILayout.HelpBox("곡선 반경이 줄어든 모서리: "
                        + string.Join(", ", dungeonRailShrunk.Select(c => c.actual > 0f ? $"점 {c.index} {curve:0.#} → {c.actual:0.##}칸" : $"점 {c.index} 둥글리지 못함"))
                        + $" — 이웃 점이 가깝습니다(안쪽 구간은 길이의 절반까지, 끝 구간은 끝에서 {MineRailPath.EndKeep:0}칸을 곧게 남김).", MessageType.Warning);
            }
            var broken = DungeonRailBrokenJoins(index);
            if (broken.Count > 0)
                EditorGUILayout.HelpBox("곡선 때문에 합류가 끊깁니다(편집 꺾은선에는 닿지만 실제 레일 모양에서는 0.3칸 밖): " + string.Join(", ", broken)
                    + " — 반경을 줄이거나 합류 점을 곧은 구간에 두세요.", MessageType.Warning);
        }
    }

    // 레일 index의 점(시작점 제외, 시작점 기준 오프셋)을 통째로 바꾼다(Undo 기록). 회귀 도구도 이 경로로 바꾼다.
    private void DungeonSetRailPath(int index, List<Vector2> points)
    {
        if (Current?.spawnObjects == null || index < 0 || index >= Current.spawnObjects.Length) return;
        var spawn = Current.spawnObjects[index];
        if (spawn?.prefab == null) return;
        serialized?.ApplyModifiedProperties();
        var next = DungeonMineRailPaths.WithOffsets(spawn.prefab, spawn.deviceSettings, points ?? new List<Vector2>());
        Mutate(() => Current.spawnObjects[index].deviceSettings = next);
    }

    // 레일 index의 곡선 반경을 바꾼다(0 이하 = 곡선 끔 — 곡선 키를 지운다, 그 밖은 눈금 0.5칸·0.5~16칸으로 맞춤). Undo 기록. 회귀 도구도 이 경로로 바꾼다.
    private void DungeonSetRailCurve(int index, float radius)
    {
        if (Current?.spawnObjects == null || index < 0 || index >= Current.spawnObjects.Length) return;
        var spawn = Current.spawnObjects[index];
        if (spawn?.prefab == null || !DungeonMineRailPaths.IsRail(spawn.prefab)) return;
        serialized?.ApplyModifiedProperties();
        radius = MineRailPath.SnapCurve(radius);
        if (radius > 0f) dungeonRailCurveMemory = radius;
        var next = radius > 0f
            ? DungeonCranePaths.With(spawn.prefab, spawn.deviceSettings, MineRailPath.CurveKey, radius)
            : DungeonCranePaths.Without(spawn.deviceSettings, MineRailPath.CurveKey);
        Mutate(() => Current.spawnObjects[index].deviceSettings = next);
    }

    // 곡선 때문에 끊긴 합류(같은 Wave의 레일끼리): 이 레일 끝이 다른 레일의 편집 꺾은선에는 닿는데 실제 모양에서는 벗어남, 또는 다른 레일 끝이 이 레일에서 그렇게 됨.
    private List<string> DungeonRailBrokenJoins(int index)
    {
        var result = new List<string>();
        var spawns = Current?.spawnObjects;
        if (spawns == null || index < 0 || index >= spawns.Length || !DungeonMineRailPaths.IsRail(spawns[index]?.prefab)) return result;
        List<Vector2> Control(int i) => DungeonMineRailPaths.ControlPoints(spawns[i].prefab, spawns[i].spawnPosition + Offset, spawns[i].deviceSettings);
        List<Vector2> Samples(int i) => DungeonMineRailPaths.Points(spawns[i].prefab, spawns[i].spawnPosition + Offset, spawns[i].deviceSettings);
        var mineControl = Control(index);
        var mineSamples = Samples(index);
        if (mineControl.Count < 2) return result;
        for (int other = 0; other < spawns.Length; other++)
        {
            if (other == index || !DungeonMineRailPaths.IsRail(spawns[other]?.prefab)) continue;
            var otherControl = Control(other);
            if (otherControl.Count < 2) continue;
            var otherSamples = Samples(other);
            foreach (var end in new[] { mineControl[0], mineControl[mineControl.Count - 1] })
                if (DungeonMineRailPaths.CurveBreaksJoin(end, otherControl, otherSamples)) result.Add($"이 레일 끝 ({end.x:0.#}, {end.y:0.#}) → 레일 #{other + 1}");
            foreach (var end in new[] { otherControl[0], otherControl[otherControl.Count - 1] })
                if (DungeonMineRailPaths.CurveBreaksJoin(end, mineControl, mineSamples)) result.Add($"레일 #{other + 1} 끝 ({end.x:0.#}, {end.y:0.#}) → 이 레일");
        }
        return result;
    }

    // 레일 index의 끝에 월드(Room 좌표) 점 point를 더한다(최대 MineRailPath.MaxPoints점이면 false). 격자 클릭이 부른다.
    private bool DungeonAddRailPoint(int index, Vector2 point)
    {
        if (Current?.spawnObjects == null || index < 0 || index >= Current.spawnObjects.Length) return false;
        var spawn = Current.spawnObjects[index];
        if (spawn?.prefab == null || !DungeonMineRailPaths.IsRail(spawn.prefab)) return false;
        var points = DungeonMineRailPaths.Offsets(spawn.prefab, spawn.deviceSettings).Skip(1).ToList();
        if (points.Count + 1 >= MineRailPath.MaxPoints) return false;
        var start = DungeonMineRailPaths.Start(spawn.spawnPosition + Offset);
        points.Add(DungeonMineRailPaths.SnapOffset(point - start));
        DungeonSetRailPath(index, points);
        return true;
    }

    // 격자 클릭 점 추가: DrawGrid의 GUI.BeginClip(canvas) 안(GridInput보다 먼저)에서 부른다. 처리한 클릭은 Use해 선택·배치로 넘어가지 않게 한다.
    private void DungeonMineRailPickInput()
    {
        if (!dungeonRailPicking) return;
        var e = Event.current;
        var spawns = Current?.spawnObjects;
        if (mode != 0 || spawns == null || selected < 0 || selected >= spawns.Length || !DungeonMineRailPaths.IsRail(spawns[selected]?.prefab)) { dungeonRailPicking = false; return; }
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { dungeonRailPicking = false; e.Use(); Repaint(); return; }
        if (e.type != EventType.MouseDown || e.button != 0 || !new Rect(Vector2.zero, canvas.size).Contains(e.mousePosition)) return;
        if (!DungeonAddRailPoint(selected, World(e.mousePosition + canvas.position))) { dungeonRailPicking = false; ShowNotification(new GUIContent(DungeonRailLimitMessage)); }
        e.Use();
    }
}
