#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// 엘리트 속성 설정 Tool(2026-12-15). 모든 적에 공통으로 쓰는 엘리트 수치(티어 배율·속성 값·오오라), 적별 몸통(오오라 중심·반경),
/// 훈련(동적 구성 규칙 SO)별 엘리트 출현 규칙을 한곳에서 고친다. 값은 바로 에셋에 반영(Undo 가능)되고 '저장'으로 고친 에셋만 저장한다.
/// </summary>
public sealed class EliteAffixWindow : EditorWindow
{
    public const string SettingsPath = "Assets/Resources/Enemies/EliteAffixSettings.asset";
    private static readonly string[] TabLabels = { "공통 수치", "적별 몸통", "훈련별 출현" };
    private static readonly string[] LevelLabels = { "입문", "하급", "중급", "상급", "특급" };

    private sealed class EnemyRow
    {
        public string Path;
        public EnemyController Prefab;
        public bool Boss;
        public bool ShieldAffix;
        public bool Eligible;
    }

    private sealed class RulesRow
    {
        public DungeonEncounterRulesSO Rules;
        public string Users;
        public bool Open;
    }

    [SerializeField] private int tab;
    [SerializeField] private string enemySearch = string.Empty;
    private Vector2 scroll;
    private EliteAffixSettingsSO settings;
    private SerializedObject serialized;
    private readonly List<EnemyRow> enemies = new List<EnemyRow>();
    private readonly List<RulesRow> rulesRows = new List<RulesRow>();
    private readonly Dictionary<Object, SerializedObject> rulesSerialized = new Dictionary<Object, SerializedObject>();
    private readonly HashSet<Object> edited = new HashSet<Object>();
    private bool showMineLinks;

    [MenuItem("Tools/Enemy/엘리트 속성 설정")]
    public static void Open()
    {
        var window = GetWindow<EliteAffixWindow>("엘리트 속성");
        window.minSize = new Vector2(640, 480);
        window.Show();
    }

    private void OnEnable()
    {
        Refresh();
        Undo.undoRedoPerformed += OnUndo;
    }

    private void OnDisable()
    {
        Undo.undoRedoPerformed -= OnUndo;
        DisposeSerialized();
    }

    private void OnUndo()
    {
        if (settings != null) settings.InvalidateBodies();
        Repaint();
    }

    private void DisposeSerialized()
    {
        serialized?.Dispose();
        serialized = null;
        foreach (var item in rulesSerialized.Values) item.Dispose();
        rulesSerialized.Clear();
    }

    /// <summary>설정 SO·적 Prefab·동적 구성 규칙 목록을 다시 읽는다.</summary>
    public void Refresh()
    {
        DisposeSerialized();
        settings = AssetDatabase.LoadAssetAtPath<EliteAffixSettingsSO>(SettingsPath);
        serialized = settings != null ? new SerializedObject(settings) : null;
        enemies.Clear();
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Enemies" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var enemy = root != null ? root.GetComponent<EnemyController>() : null;
            if (enemy == null) continue;
            enemies.Add(new EnemyRow
            {
                Path = path,
                Prefab = enemy,
                Boss = EnemyEliteAffix.IsBossClass(enemy),
                ShieldAffix = EnemyEliteAffix.CanTakeShieldAffix(enemy),
                Eligible = EnemyEliteAffix.CanBeElite(enemy),
            });
        }
        enemies.Sort((a, b) => string.CompareOrdinal(a.Prefab.name, b.Prefab.name));
        var open = new HashSet<Object>(rulesRows.Where(r => r.Open).Select(r => (Object)r.Rules));
        rulesRows.Clear();
        var users = RulesUsers();
        foreach (string guid in AssetDatabase.FindAssets("t:DungeonEncounterRulesSO"))
        {
            var rules = AssetDatabase.LoadAssetAtPath<DungeonEncounterRulesSO>(AssetDatabase.GUIDToAssetPath(guid));
            if (rules == null) continue;
            rulesRows.Add(new RulesRow
            {
                Rules = rules,
                Users = users.TryGetValue(rules, out var list) ? string.Join(", ", list.Distinct()) : "쓰는 Wave 없음",
                Open = open.Contains(rules) || rules.elite != null && rules.elite.Enabled,
            });
        }
        // 엘리트가 켜진 규칙을 먼저, 그다음 이름 순.
        rulesRows.Sort((a, b) =>
        {
            int ea = a.Rules.elite != null && a.Rules.elite.Enabled ? 0 : 1, eb = b.Rules.elite != null && b.Rules.elite.Enabled ? 0 : 1;
            return ea != eb ? ea.CompareTo(eb) : string.CompareOrdinal(a.Rules.name, b.Rules.name);
        });
    }

    // 규칙 SO → 그 규칙을 쓰는 훈련 이름(훈련 목록 제목, 없으면 WaveData 이름).
    private static Dictionary<DungeonEncounterRulesSO, List<string>> RulesUsers()
    {
        var titles = new Dictionary<WaveDataSO, string>();
        var catalog = TrainingCatalogSO.Load();
        if (catalog != null && catalog.entries != null)
            foreach (var entry in catalog.entries)
                if (entry != null && entry.waveData != null && !string.IsNullOrEmpty(entry.title)) titles[entry.waveData] = entry.title;
        var result = new Dictionary<DungeonEncounterRulesSO, List<string>>();
        foreach (string guid in AssetDatabase.FindAssets("t:WaveDataSO"))
        {
            var data = AssetDatabase.LoadAssetAtPath<WaveDataSO>(AssetDatabase.GUIDToAssetPath(guid));
            if (data == null || data.waves == null) continue;
            foreach (var wave in data.waves)
            {
                var rules = wave?.dungeon != null && wave.dungeon.UsesDynamicEncounters ? wave.dungeon.encounterRules : null;
                if (rules == null) continue;
                if (!result.TryGetValue(rules, out var list)) result[rules] = list = new List<string>();
                list.Add(titles.TryGetValue(data, out var title) ? $"{title}({data.name})" : data.name);
            }
        }
        return result;
    }

    private void OnGUI()
    {
        if (settings == null || serialized == null)
        {
            EditorGUILayout.HelpBox("엘리트 설정 SO가 없습니다: " + SettingsPath, MessageType.Error);
            if (GUILayout.Button("다시 읽기")) Refresh();
            return;
        }
        serialized.Update();
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            tab = GUILayout.Toolbar(tab, TabLabels, EditorStyles.toolbarButton, GUILayout.Width(300));
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Project에서 선택", EditorStyles.toolbarButton, GUILayout.Width(100))) EditorGUIUtility.PingObject(settings);
            if (GUILayout.Button("다시 읽기", EditorStyles.toolbarButton, GUILayout.Width(64))) { Refresh(); GUIUtility.ExitGUI(); }
            using (new EditorGUI.DisabledScope(!HasUnsaved))
                if (GUILayout.Button("저장", EditorStyles.toolbarButton, GUILayout.Width(48))) Save();
        }
        EditorGUILayout.HelpBox(tab switch
        {
            0 => "모든 적에 공통으로 쓰는 엘리트 수치입니다. 값은 바로 반영되고(Undo 가능) '저장'을 눌러 에셋에 씁니다.",
            1 => "오오라·폭발·자기장·회복 장판의 중심(코어)과 몸통 반경 rb입니다. 오오라 반경 R = rb + 오오라 여유. 피격 판정과는 따로입니다(오오라는 보이는 요소).",
            _ => "동적 구성 규칙 SO(훈련)마다 난이도 단계별 엘리트 비율·속성 가중치·속성 수를 정합니다. 비율은 그 방 구성의 전체 적 수 대비이고, 기본 쉴드 적을 빼면 그만큼 다른 적에서 채웁니다.",
        }, MessageType.None);
        scroll = EditorGUILayout.BeginScrollView(scroll);
        if (tab == 0) CommonTab();
        else if (tab == 1) BodyTab();
        else RulesTab();
        EditorGUILayout.EndScrollView();
        if (serialized.ApplyModifiedProperties())
        {
            settings.InvalidateBodies();
            edited.Add(settings);
        }
    }

    private bool HasUnsaved => edited.Any(o => o != null && EditorUtility.IsDirty(o));

    /// <summary>이 Tool에서 고친 에셋만 저장한다(SaveAssetIfDirty — 다른 에셋은 저장하지 않는다).</summary>
    public void Save()
    {
        serialized?.ApplyModifiedPropertiesWithoutUndo();
        foreach (var item in rulesSerialized.Values) item.ApplyModifiedPropertiesWithoutUndo();
        foreach (var asset in edited.ToArray())
            if (asset != null && EditorUtility.IsDirty(asset)) AssetDatabase.SaveAssetIfDirty(asset);
        edited.Clear();
    }

    // ───────── 공통 수치 ─────────

    private void CommonTab()
    {
        Section("티어 배율 (켜진 속성 중 가장 높은 티어 기준 — 체력·쉴드 용량 × 체력 배율, 모든 공격 × 공격 배율)");
        var tiers = serialized.FindProperty("tiers");
        if (tiers != null)
        {
            if (tiers.arraySize < 4) tiers.arraySize = 4;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("", GUILayout.Width(150));
                GUILayout.Label("체력 ×", EditorStyles.miniBoldLabel, GUILayout.Width(80));
                GUILayout.Label("공격 ×", EditorStyles.miniBoldLabel, GUILayout.Width(80));
            }
            for (int i = 0; i < 4; i++)
            {
                var tier = tiers.GetArrayElementAtIndex(i);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label($"티어 {i + 1} · {EliteAffixFlagsUtility.Label(EliteAffixFlagsUtility.Ordered[i])}", GUILayout.Width(150));
                    FloatCell(tier.FindPropertyRelative("health"), .01f);
                    FloatCell(tier.FindPropertyRelative("damage"), 0f);
                }
            }
        }
        Field("affixDamageUsesEliteScale", "폭발·과전하 피해에도 공격 배율");

        Section("자가치유 — 코어 자리에 원형 회복 장판");
        Field("healFirstDelay", "첫 장판까지 (초)");
        Field("healInterval", "장판 간격 (초)");
        Field("healDuration", "장판 지속 (초)");
        Field("healRadius", "장판 최소 반경 (칸)");
        Field("healTickInterval", "치유 틱 간격 (초)");
        var percent = serialized.FindProperty("healPercent");
        if (percent != null)
        {
            float shown = EditorGUILayout.Slider(new GUIContent("틱당 치유 (최대 체력 %)", percent.tooltip), percent.floatValue * 100f, 0f, 100f);
            if (!Mathf.Approximately(shown, percent.floatValue * 100f)) percent.floatValue = shown / 100f;
        }
        Field("healDeploySound", "장판 설치 소리");
        Field("healPulseSound", "치유 틱 소리");

        Section("쉴드");
        EditorGUILayout.HelpBox("쉴드 속성은 적마다 기본으로 꺼져 있는 쉴드 프리셋(최대 체력 40%·재생 0)을 켜고, 용량에 티어 체력 배율을 곱합니다. "
            + "프리셋 값은 적마다 다르므로 Tools/Enemy/밸런스 및 AI 설정(Enemy 밸런스)의 쉴드 항목에서 고칩니다. 기본 쉴드가 있는 적에는 쉴드 속성이 붙지 않습니다.", MessageType.None);

        Section("폭발 — 코어 중심, StomperLandMine과 같은 범위 표시·폭발");
        Field("explodeFirstDelay", "첫 폭발까지 (초)");
        Field("explodeInterval", "폭발 간격 (초)");
        Field("explodeWarning", "경고 시간 (초)");
        Field("explodeRadius", "폭발 반경 (칸)");
        Field("explodeDamage", "폭발 피해");
        showMineLinks = EditorGUILayout.Foldout(showMineLinks, "지뢰 연결(피드백·경고음·범위 표시)", true);
        if (showMineLinks)
        {
            using (new EditorGUI.IndentLevelScope())
            {
                Field("explosionFeedback", "폭발 피드백");
                Field("explosionWarningSound", "경고음");
                Field("rangeSprite", "범위 원 Sprite");
                Field("rangeOverlaySprite", "경고 무늬 Sprite");
                Field("rangeMaterial", "범위 표시 Material");
                Field("rangeScalePerRadius", "반경 1칸당 표시 크기");
            }
        }

        Section("과전하 — 코어 주위 자기장(겹쳐도 플레이어 타이머 하나)");
        Field("overchargeRadius", "자기장 최소 반경 (칸)");
        Field("overchargeThreshold", "방전까지 누적 (초)");
        Field("overchargeDecay", "밖에서 초당 감소 (초)");
        Field("overchargeDamage", "방전 피해");
        Field("overchargeCooldown", "방전 뒤 대기 (초)");
        Field("overchargeLoopSound", "충전 소리(반복)");
        Field("overchargeZapSound", "방전 소리");

        Section("오오라·범위 기준");
        Field("auraMargin", "오오라 여유 (칸) — R = rb + 여유");
        Field("fieldPadding", "범위 여유 (칸) — 장판·자기장 ≥ R + 여유");
        Field("auraIntensity", "오오라 밝기");
        Field("auraMaterial", "오오라 Material");
        Field("healColor", "자가치유 색");
        Field("shieldColor", "쉴드 색");
        Field("explodeColor", "폭발 색");
        Field("explodeDeepColor", "폭발 짙은 색");
        Field("overchargeColor", "과전하 색");
        Field("overchargeDeepColor", "과전하 짙은 색");
        Field("healDeepColor", "자가치유 짙은 색(예비)");
        Field("shieldDeepColor", "쉴드 짙은 색(예비)");
    }

    private void Field(string name, string label)
    {
        var property = serialized.FindProperty(name);
        if (property != null) EditorGUILayout.PropertyField(property, new GUIContent(label, property.tooltip), true);
    }

    private static void FloatCell(SerializedProperty property, float min)
    {
        if (property == null) return;
        float value = EditorGUILayout.FloatField(property.floatValue, GUILayout.Width(80));
        value = Mathf.Max(min, value);
        if (!Mathf.Approximately(value, property.floatValue)) property.floatValue = value;
    }

    private static void Section(string title)
    {
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
    }

    // ───────── 적별 몸통 ─────────

    private void BodyTab()
    {
        var bodies = serialized.FindProperty("bodies");
        if (bodies == null) return;
        enemySearch = EditorGUILayout.TextField("이름 찾기", enemySearch ?? string.Empty);
        using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
        {
            GUILayout.Label("적", EditorStyles.miniBoldLabel, GUILayout.Width(120));
            GUILayout.Label("코어 경로(비면 판정 중심)", EditorStyles.miniBoldLabel, GUILayout.MinWidth(180));
            GUILayout.Label("rb", EditorStyles.miniBoldLabel, GUILayout.Width(56));
            GUILayout.Label("오오라 R · 장판 · 자기장", EditorStyles.miniBoldLabel, GUILayout.Width(150));
            GUILayout.Label("", GUILayout.Width(70));
        }
        foreach (var row in enemies)
        {
            if (!string.IsNullOrEmpty(enemySearch) && row.Prefab.name.IndexOf(enemySearch, StringComparison.OrdinalIgnoreCase) < 0) continue;
            int index = IndexOf(bodies, row.Prefab);
            using (new EditorGUILayout.HorizontalScope())
            {
                // 강적(기본 쉴드·추적자)·보스급(체력 2000 이상)은 속성을 받지 않는다(2026-12-16 사용자 규칙).
                string badge = !row.Eligible ? (row.Boss ? " (보스급, 속성 불가)" : " (강적, 속성 불가)") : row.ShieldAffix ? "" : " (쉴드 속성 불가)";
                if (GUILayout.Button(new GUIContent(row.Prefab.name + badge, row.Path), EditorStyles.label, GUILayout.Width(120))) EditorGUIUtility.PingObject(row.Prefab);
                float rb;
                if (index >= 0)
                {
                    var entry = bodies.GetArrayElementAtIndex(index);
                    var core = entry.FindPropertyRelative("corePath");
                    var radius = entry.FindPropertyRelative("bodyRadius");
                    string path = EditorGUILayout.TextField(core.stringValue, GUILayout.MinWidth(180));
                    if (path != core.stringValue) core.stringValue = path;
                    float value = Mathf.Max(.05f, EditorGUILayout.FloatField(radius.floatValue, GUILayout.Width(56)));
                    if (!Mathf.Approximately(value, radius.floatValue)) radius.floatValue = value;
                    rb = value;
                    bool missing = !string.IsNullOrEmpty(path) && row.Prefab.transform.Find(path) == null;
                    if (missing) GUILayout.Label(new GUIContent("!", "코어 경로를 찾지 못했습니다 — 실행 때는 피격 판정 중심을 씁니다."), EditorStyles.boldLabel, GUILayout.Width(10));
                }
                else
                {
                    var core = EnemyEliteAffix.FindCore(row.Prefab.transform);
                    rb = Estimate(row.Prefab, core);
                    GUILayout.Label(new GUIContent($"표 없음 — 추정({(core != null ? PathOf(core, row.Prefab.transform) : "판정 중심")})",
                        "표에 없는 적은 실행 때 켜진 Core Transform(없으면 피격 판정 중심)과 피격 판정 모양으로 몸통을 추정합니다."), EditorStyles.miniLabel, GUILayout.MinWidth(180));
                    GUILayout.Label(rb.ToString("0.###"), GUILayout.Width(56));
                }
                float aura = settings.AuraRadius(rb);
                GUILayout.Label($"{aura:0.##} · {settings.HealZoneRadius(aura):0.##} · {settings.FieldRadius(aura):0.##}", GUILayout.Width(150));
                if (index >= 0)
                {
                    if (GUILayout.Button(new GUIContent("판정 추정", "피격 판정 모양으로 rb를 다시 추정합니다(무기·날개를 덮는 판정이면 크게 나옵니다)."), EditorStyles.miniButton, GUILayout.Width(62)))
                    {
                        var entry = bodies.GetArrayElementAtIndex(index);
                        var coreNode = string.IsNullOrEmpty(entry.FindPropertyRelative("corePath").stringValue) ? null : row.Prefab.transform.Find(entry.FindPropertyRelative("corePath").stringValue);
                        entry.FindPropertyRelative("bodyRadius").floatValue = Estimate(row.Prefab, coreNode);
                    }
                    if (GUILayout.Button(new GUIContent("−", "표에서 뺍니다(실행 때 추정값을 씁니다)."), EditorStyles.miniButton, GUILayout.Width(22)))
                    {
                        bodies.DeleteArrayElementAtIndex(index);
                        // ExitGUI는 OnGUI 끝의 적용을 건너뛰므로 여기서 먼저 적용한다(안 하면 다음 Update가 삭제를 되돌린다).
                        if (serialized.ApplyModifiedProperties())
                        {
                            settings.InvalidateBodies();
                            edited.Add(settings);
                        }
                        GUIUtility.ExitGUI();
                    }
                }
                else if (GUILayout.Button(new GUIContent("표에 추가", "추정한 코어·rb로 표에 넣습니다. 그 뒤 rb를 몸통에 맞게 고칩니다."), EditorStyles.miniButton, GUILayout.Width(88)))
                {
                    var core = EnemyEliteAffix.FindCore(row.Prefab.transform);
                    int at = bodies.arraySize;
                    bodies.InsertArrayElementAtIndex(at);
                    var entry = bodies.GetArrayElementAtIndex(at);
                    entry.FindPropertyRelative("prefab").objectReferenceValue = row.Prefab;
                    entry.FindPropertyRelative("corePath").stringValue = core != null ? PathOf(core, row.Prefab.transform) : string.Empty;
                    entry.FindPropertyRelative("bodyRadius").floatValue = Estimate(row.Prefab, core);
                }
            }
        }
        int orphans = 0;
        for (int i = 0; i < bodies.arraySize; i++) if (bodies.GetArrayElementAtIndex(i).FindPropertyRelative("prefab").objectReferenceValue == null) orphans++;
        if (orphans > 0) EditorGUILayout.HelpBox($"Prefab이 비어 있는 표 항목 {orphans}개는 쓰이지 않습니다.", MessageType.Warning);
    }

    private static int IndexOf(SerializedProperty bodies, EnemyController prefab)
    {
        for (int i = 0; i < bodies.arraySize; i++)
            if (bodies.GetArrayElementAtIndex(i).FindPropertyRelative("prefab").objectReferenceValue == prefab) return i;
        return -1;
    }

    private static float Estimate(EnemyController prefab, Transform core)
    {
        var hit = EnemyEliteAffix.HitCollider(prefab);
        Vector2 center = core != null ? (Vector2)core.position : hit != null ? EnemyEliteAffix.ShapeCenter(hit) : (Vector2)prefab.transform.position;
        return (float)Math.Round(EnemyEliteAffix.EstimateBodyRadius(prefab, center), 3);
    }

    /// <summary>root 기준 Transform 경로(root.Find로 다시 찾을 수 있는 형식).</summary>
    public static string PathOf(Transform node, Transform root)
    {
        var names = new List<string>();
        for (var t = node; t != null && t != root; t = t.parent) names.Add(t.name);
        names.Reverse();
        return string.Join("/", names);
    }

    // ───────── 훈련별 출현 ─────────

    private void RulesTab()
    {
        if (rulesRows.Count == 0)
        {
            EditorGUILayout.HelpBox("동적 구성 규칙 SO(DungeonEncounterRulesSO)가 없습니다.", MessageType.Info);
            return;
        }
        foreach (var row in rulesRows)
        {
            if (row.Rules == null) continue;
            if (!rulesSerialized.TryGetValue(row.Rules, out var so))
                rulesSerialized[row.Rules] = so = new SerializedObject(row.Rules);
            so.Update();
            var elite = so.FindProperty("elite");
            if (elite == null) continue;
            bool enabled = row.Rules.elite != null && row.Rules.elite.Enabled;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                row.Open = EditorGUILayout.Foldout(row.Open, $"{row.Rules.name} · {(enabled ? "엘리트 켜짐" : "꺼짐")} · {row.Users}", true);
                if (row.Open) EliteRuleGui(elite, row.Rules);
            }
            if (so.ApplyModifiedProperties()) edited.Add(row.Rules);
        }
    }

    private void EliteRuleGui(SerializedProperty elite, DungeonEncounterRulesSO rules)
    {
        var ratios = elite.FindPropertyRelative("ratios");
        var weights = elite.FindPropertyRelative("affixWeights");
        if (ratios.arraySize < LevelLabels.Length) ratios.arraySize = LevelLabels.Length;
        if (weights.arraySize < LevelLabels.Length) weights.arraySize = LevelLabels.Length;
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label("단계", EditorStyles.miniBoldLabel, GUILayout.Width(48));
            GUILayout.Label("엘리트 %", EditorStyles.miniBoldLabel, GUILayout.Width(64));
            foreach (var affix in EliteAffixFlagsUtility.Ordered)
                GUILayout.Label(EliteAffixFlagsUtility.Label(affix) + " 가중치", EditorStyles.miniBoldLabel, GUILayout.Width(84));
        }
        string[] weightFields = { "heal", "shield", "explode", "overcharge" };
        for (int level = 0; level < LevelLabels.Length; level++)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var color = GUI.contentColor;
                GUI.contentColor = DungeonThreatText.Color((DungeonThreatLevel)level);
                GUILayout.Label(LevelLabels[level], GUILayout.Width(48));
                GUI.contentColor = color;
                var ratio = ratios.GetArrayElementAtIndex(level);
                float percent = Mathf.Clamp(EditorGUILayout.FloatField(ratio.floatValue * 100f, GUILayout.Width(64)), 0f, 100f);
                if (!Mathf.Approximately(percent, ratio.floatValue * 100f)) ratio.floatValue = percent / 100f;
                var weight = weights.GetArrayElementAtIndex(level);
                foreach (string field in weightFields)
                {
                    var w = weight.FindPropertyRelative(field);
                    float value = Mathf.Max(0f, EditorGUILayout.FloatField(w.floatValue, GUILayout.Width(84)));
                    if (!Mathf.Approximately(value, w.floatValue)) w.floatValue = value;
                }
            }
        }
        var min = elite.FindPropertyRelative("minAffixes");
        var max = elite.FindPropertyRelative("maxAffixes");
        EditorGUILayout.IntSlider(min, 1, 4, new GUIContent("속성 수 최소", min.tooltip));
        EditorGUILayout.IntSlider(max, 1, 4, new GUIContent("속성 수 최대", max.tooltip));
        if (max.intValue < min.intValue) max.intValue = min.intValue;
        EditorGUILayout.LabelField("강적(기본 쉴드·추적자)·보스급(체력 " + EnemyEliteAffix.BossHealthThreshold.ToString("0") + " 이상)은 항상 제외", EditorStyles.miniLabel);
        var patrol = elite.FindPropertyRelative("includePatrol");
        EditorGUILayout.PropertyField(patrol, new GUIContent("재입장 순찰에도 출현", patrol.tooltip));
        var preview = new List<string>();
        for (int level = 0; level < LevelLabels.Length; level++)
            preview.Add($"{LevelLabels[level]} {20f * ratios.GetArrayElementAtIndex(level).floatValue:0.#}");
        EditorGUILayout.LabelField("방 20마리 기준 엘리트 수(기대값): " + string.Join(" · ", preview), EditorStyles.wordWrappedMiniLabel);
        var species = rules.species != null ? rules.species.Where(s => s != null && s.prefab != null).Select(s => s.prefab.GetComponent<EnemyController>()).ToList() : new List<EnemyController>();
        if (rules.bulwark != null && rules.bulwark.prefab != null) species.Add(rules.bulwark.prefab.GetComponent<EnemyController>());
        var excluded = species.Where(s => s != null && !EnemyEliteAffix.CanBeElite(s)).Select(s => s.name).Distinct().ToArray();
        var candidates = species.Where(s => s != null && !excluded.Contains(s.name)).Select(s => s.name).Distinct().ToArray();
        EditorGUILayout.LabelField("엘리트 후보: " + (candidates.Length > 0 ? string.Join(", ", candidates) : "없음")
            + (excluded.Length > 0 ? " · 제외(강적·보스급): " + string.Join(", ", excluded) : ""), EditorStyles.wordWrappedMiniLabel);
    }
}
#endif
